using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services;

internal sealed record JoinWaitPayload(string? Ticket, int Seen = -1, int CardId = 0, JsonElement? Answer = null, bool GiveUp = false);

/// <summary>
/// The resources have a say in who comes in. The launcher asks once; if they need time it gets a ticket, and with it asks again and
/// again what to show until they decide. Nothing of the player exists in the server before that.
/// </summary>
public sealed partial class ServerApiHost
{
    private static readonly TimeSpan AtOnce = TimeSpan.FromMilliseconds(400), LongPoll = TimeSpan.FromSeconds(1), OldLauncher = TimeSpan.FromSeconds(3.5);
    private static readonly TimeSpan ToDecide = TimeSpan.FromSeconds(120), ToFill = TimeSpan.FromSeconds(300), ToAskAgain = TimeSpan.FromSeconds(20);
    private const string DeferralSetting = "scarlett_deferral_timeout";

    private sealed class PendingJoin
    {
        public required string PlayerId { get; init; }
        public required string Ip { get; init; }
        public required ScriptWorld World { get; init; }
        public required Door Door { get; init; }
        public required Func<HttpListenerContext, Task> Admit { get; init; }
        public long AskedMs { get; set; } = Environment.TickCount64;
    }

    /// <summary>What a player was told when somebody put it out, for playerDropped.</summary>
    private readonly ConcurrentDictionary<string, string> _whyGone = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, PendingJoin> _atTheDoor = new(StringComparer.Ordinal);

    private async Task AskResourcesAsync(HttpListenerContext ctx, string playerId, string name, string ip, bool canWait, Func<HttpListenerContext, Task> admit)
    {
        if (_world is not { } world) { await admit(ctx); return; }
        foreach ((string old, PendingJoin p) in _atTheDoor)
            if (p.PlayerId.Equals(playerId, StringComparison.OrdinalIgnoreCase) && _atTheDoor.TryRemove(old, out _)) p.World.Leave(p.Door, "it asked again");

        Door door = world.Knock(playerId, name, ip);
        await Task.WhenAny(door.Verdict, Task.Delay(canWait ? AtOnce : OldLauncher));
        if (door.Verdict.IsCompleted) { await FinishJoinAsync(ctx, await door.Verdict, admit); return; }
        if (!canWait)
        {
            world.Leave(door, "its launcher cannot wait");
            string said = door.View.Message;
            await WriteJsonAsync(ctx.Response, 403, new { ok = false, code = "launcher_update_required", message = (said.Length > 0 ? said + "\n" : "") + "Este servidor necesita una versión más reciente de Scarlett Launcher. / This server needs a newer Scarlett Launcher." });
            return;
        }
        string ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        var pending = new PendingJoin { PlayerId = playerId, Ip = ip, World = world, Door = door, Admit = admit };
        _atTheDoor[ticket] = pending;
        _ = WatchDoorAsync(ticket, pending);
        await WriteWaitAsync(ctx, ticket, door.View);
    }

    private async Task HandleJoinWaitAsync(HttpListenerContext ctx)
    {
        byte[]? body = await ReadUpToAsync(ctx.Request.InputStream, ScriptWorld.MaxAnswerBytes + 1024);
        JoinWaitPayload? req = null;
        try { if (body is not null) req = JsonSerializer.Deserialize<JoinWaitPayload>(body, JsonOptions); }
        catch (JsonException) { /* answered below */ }
        string ip = ctx.Request.RemoteEndPoint?.Address.ToString() ?? "127.0.0.1";
        if (req?.Ticket is not { } ticket || !_atTheDoor.TryGetValue(ticket, out PendingJoin? p) || p.Ip != ip)
        {
            await WriteJsonAsync(ctx.Response, 410, new { ok = false, code = "wait_over", message = "La espera ha terminado. Vuelve a entrar. / The wait is over. Join again." });
            return;
        }
        p.AskedMs = Environment.TickCount64;
        if (req.GiveUp) p.World.Leave(p.Door, "it gave up");
        else if (req.CardId != 0 && req.Answer is { ValueKind: JsonValueKind.Object } answer) p.World.Answer(p.Door, req.CardId, answer.GetRawText());
        await p.Door.WaitAsync(req.Seen, LongPoll);
        p.AskedMs = Environment.TickCount64;
        if (!p.Door.Verdict.IsCompleted) { await WriteWaitAsync(ctx, ticket, p.Door.View); return; }
        if (_atTheDoor.TryRemove(ticket, out _)) await FinishJoinAsync(ctx, await p.Door.Verdict, p.Admit);
        else await WriteJsonAsync(ctx.Response, 410, new { ok = false, code = "wait_over", message = "La espera ha terminado. / The wait is over." });
    }

    private async Task FinishJoinAsync(HttpListenerContext ctx, DoorVerdict verdict, Func<HttpListenerContext, Task> admit)
    {
        if (verdict.Allowed) await admit(ctx);
        else await WriteJsonAsync(ctx.Response, 403, new { ok = false, code = "refused_by_resource", message = verdict.Reason });
    }

    private static Task WriteWaitAsync(HttpListenerContext ctx, string ticket, DoorView v) =>
        WriteJsonAsync(ctx.Response, 202, new { ok = false, code = "waiting", ticket, version = v.Version, message = v.Message, cardId = v.CardId, card = v.Card });

    /// <summary>A resource that never decides, or a launcher that was closed, does not leave a player at the door for ever.</summary>
    private async Task WatchDoorAsync(string ticket, PendingJoin p)
    {
        long since = Environment.TickCount64;
        int card = 0;
        while (!p.Door.Verdict.IsCompleted)
        {
            await Task.WhenAny(p.Door.Verdict, Task.Delay(500));
            long now = Environment.TickCount64;
            DoorView v = p.Door.View;
            if (v.CardId != card) { card = v.CardId; since = now; }  // the time of the player to write is not the one of the scripts to decide
            TimeSpan own = _serverConvars.TryGetValue(DeferralSetting, out var set) && int.TryParse(set.Value, out int s) && s is > 0 and <= 3600 ? TimeSpan.FromSeconds(s) : ToDecide;
            TimeSpan limit = card == 0 || own > ToFill ? own : ToFill;
            if (now - p.AskedMs > ToAskAgain.TotalMilliseconds) { p.World.Leave(p.Door, "it stopped asking"); break; }
            if (now - since > limit.TotalMilliseconds) { p.World.Leave(p.Door, "El servidor ha tardado demasiado en decidir. / The server took too long to decide."); break; }
        }
        // The verdict waits a little for the launcher to come for it.
        await Task.Delay(ToAskAgain);
        _atTheDoor.TryRemove(ticket, out _);
    }

    private static async Task<byte[]?> ReadUpToAsync(Stream from, int max)
    {
        using var all = new MemoryStream();
        byte[] chunk = new byte[4096];
        for (int n; (n = await from.ReadAsync(chunk)) > 0;)
        {
            if (all.Length + n > max) return null;
            all.Write(chunk, 0, n);
        }
        return all.ToArray();
    }
}
