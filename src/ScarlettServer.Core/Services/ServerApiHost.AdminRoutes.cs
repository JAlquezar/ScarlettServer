using System.Globalization;
using System.Net;
using System.Text;

namespace ScarlettServer.Services;

internal sealed record AdminRestartInput(int Seconds = 0, bool Cancel = false);
internal sealed record AdminCompleteInput(string? Text, int Caret = -1);

/// <summary>What a panel on another computer needs to do all that the window does. Each group of routes is in its own file, ServerApiHost.Admin*.cs.</summary>
public sealed partial class ServerApiHost
{
    private const int MostBodyBytes = 256 << 10;
    private static readonly TimeSpan BodyLimit = TimeSpan.FromSeconds(30);

    /// <summary>What was sent, as a text. There is a limit: without one, a single question from anybody could take all the memory.</summary>
    private static async Task<string> BodyOf(HttpListenerContext ctx, int most = MostBodyBytes)
    {
        if (!ctx.Request.HasEntityBody) return "";
        if (ctx.Request.ContentLength64 > most) throw new TooBigException();
        using var limit = new CancellationTokenSource(BodyLimit);
        byte[] body = await Scripting.ScriptWorld.ReadUpToAsync(ctx.Request.InputStream, most, limit.Token) ?? throw new TooBigException();
        int from = body.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? 3 : 0;
        return Encoding.UTF8.GetString(body, from, body.Length - from);
    }

    private async Task<AdminReply?> AnswerAdminAsync(AdminAsk ask)
    {
        string group = ask.Path["/api/admin/".Length..].Split('/', 2)[0];
        return group switch
        {
            "config" => AnswerConfig(ask),
            "players" or "roles" => AnswerPlayers(ask),
            "whitelist" when ask.Gets("/api/admin/whitelist") => AdminReply.Ok(new { ok = true, enabled = _config.EnableWhitelist, players = Access.GetWhitelist() }),
            "bots" => AnswerBots(ask),
            "items" or "waypoints" => AnswerCatalog(ask),
            "mods" => await AnswerModsAsync(ask),
            "bazaar" => await AnswerBazaarAsync(ask),
            "modules" => AnswerModules(ask),
            "resources" => await AnswerResourcesAsync(ask),
            "files" => AnswerFiles(ask),
            "backups" => await AnswerBackupsAsync(ask),
            "restart" when ask.Method == "POST" => AnswerRestart(ask.Read<AdminRestartInput>()),
            "webhooks" when ask.Posts("/api/admin/webhooks/test") => await TestWebhookAsync(),
            "console" when ask.Posts("/api/admin/console/complete") => Complete(ask.Read<AdminCompleteInput>()),
            "logs" when ask.Gets("/api/admin/logs/live") => await FollowLogAsync(ask),
            "audit" when ask.Gets("/api/admin/audit") => AdminReply.Ok(new { ok = true, lines = ReadAudit(ask.Number("lines", 200, 1, 2000)) }),
            _ => null,
        };
    }

    /// <summary>The same as an order of the console does: it changes, it is kept in the file, and it works from now.</summary>
    private void ChangeFromOutside(Action apply)
    {
        lock (_settingsGate)
        {
            apply();
            Hosted?.Apply(_config);
            ServerConfigStore.Save(_config, ConfigFilePath);
            UpdateConfig(_config);
        }
        StateChanged?.Invoke();
    }

    private AdminReply AnswerRestart(AdminRestartInput want)
    {
        if (InMaintenance) return AdminReply.Conflict(I18n.T("str.hosted.closed"));
        if (want.Cancel) return AdminReply.Ok(new { ok = true, cancelled = CancelRestart(RemoteActor), restart = _restart.At });
        RestartIn(TimeSpan.FromSeconds(Math.Clamp(want.Seconds, 0, 86_400)), RemoteActor);
        return AdminReply.Ok(new { ok = true, restart = _restart.At });
    }

    private async Task<AdminReply> TestWebhookAsync()
    {
        (bool ok, string message) = await DiscordWebhookService.SendTestAsync(_config);
        return new AdminReply(ok ? 200 : 502, new { ok, message });
    }

    private AdminReply Complete(AdminCompleteInput typed)
    {
        string text = typed.Text ?? "";
        if (text.Length > 1000) return AdminReply.Wrong(I18n.T("str.api.payload_wrong"));
        ConsoleCompletion? found = ConsoleCompleter.Complete(text, typed.Caret < 0 ? text.Length : typed.Caret, ConsoleSources.From(this));
        return AdminReply.Ok(new
        {
            ok = true,
            start = found?.Start ?? 0,
            length = found?.Length ?? 0,
            help = found?.Help ?? "",
            problem = found?.Problem ?? "",
            settled = found?.Settled ?? false,
            items = found?.Items.Take(50).Select(i => new { value = i.Value, help = i.Help }) ?? [],
        });
    }

    /// <summary>The lines after the last one that the panel has. Without anything new it waits a little, so that they arrive when they are written.</summary>
    private async Task<AdminReply> FollowLogAsync(AdminAsk ask)
    {
        long after = long.TryParse(ask.Text("after"), NumberStyles.None, CultureInfo.InvariantCulture, out long n) ? n : 0;
        int most = ask.Number("max", 300, 1, 1000);
        DateTimeOffset until = DateTimeOffset.UtcNow.AddSeconds(ask.Number("wait", 0, 0, 25));
        while (true)
        {
            (IReadOnlyList<LogEntry> lines, long last) = Logs.Since(after, most);
            if (lines.Count > 0 || DateTimeOffset.UtcNow >= until || _cts is not { IsCancellationRequested: false })
                return AdminReply.Ok(new { ok = true, last, lines = lines.Select(l => new { at = l.Timestamp.ToUniversalTime(), level = l.Level, category = l.Category, text = l.Message }) });
            await Task.Delay(250);
        }
    }

    /// <summary>The newest first, already in pieces.</summary>
    private IEnumerable<object> ReadAudit(int most) =>
        Logs.ReadRecentAudit(most).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Reverse().Select(line =>
        {
            System.Text.RegularExpressions.Match m = AuditLine().Match(line);
            return (object)new { at = m.Groups["at"].Value, actor = m.Groups["actor"].Value, action = m.Groups["action"].Value, target = m.Groups["target"].Value, detail = m.Success ? m.Groups["detail"].Value : line };
        });

    [System.Text.RegularExpressions.GeneratedRegex(@"^\[(?<at>[^\]]+?) UTC\] actor=(?<actor>.*?) action=(?<action>.*?) target=(?<target>.*?)(?: \| (?<detail>.*))?$")]
    private static partial System.Text.RegularExpressions.Regex AuditLine();
}
