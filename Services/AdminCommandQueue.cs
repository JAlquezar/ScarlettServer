using System.Collections.Concurrent;

namespace ScarlettServer.Services;

public sealed record AdminCommand(
    string Id,
    string PlayerId,
    string Type,
    Dictionary<string, string> Payload,
    DateTimeOffset CreatedUtc);

/// <summary>
/// Thread-safe queue of live administrative commands (money, items, teleport, spawn, kick, announce)
/// dispatched by the host UI and polled by authenticated clients.
/// </summary>
public sealed class AdminCommandQueue
{
    // A double click on "Teleport to waypoint" used to enqueue the exact same command twice
    // (two different ids ~250 ms apart), producing a duplicated in-game teleport. Collapse them.
    private static readonly TimeSpan TeleportDedupeWindow = TimeSpan.FromMilliseconds(1200);

    private readonly ConcurrentDictionary<string, ConcurrentQueue<AdminCommand>> _queues = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, (string Key, DateTimeOffset At)> _lastTeleport = new(StringComparer.OrdinalIgnoreCase);

    public void Enqueue(string playerId, string type, Dictionary<string, string>? payload = null)
    {
        if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(type))
            return;

        var cmd = new AdminCommand(
            Guid.NewGuid().ToString("N")[..12],
            playerId.Trim(),
            type.Trim(),
            payload ?? new Dictionary<string, string>(),
            DateTimeOffset.UtcNow);

        if (string.Equals(cmd.Type, "teleport", StringComparison.OrdinalIgnoreCase))
        {
            string key = string.Join(
                "|",
                cmd.Payload.GetValueOrDefault("x") ?? "",
                cmd.Payload.GetValueOrDefault("y") ?? "",
                cmd.Payload.GetValueOrDefault("z") ?? "");
            if (_lastTeleport.TryGetValue(cmd.PlayerId, out var last)
                && string.Equals(last.Key, key, StringComparison.Ordinal)
                && cmd.CreatedUtc - last.At < TeleportDedupeWindow)
            {
                return;
            }
            _lastTeleport[cmd.PlayerId] = (key, cmd.CreatedUtc);
        }

        ConcurrentQueue<AdminCommand> q = _queues.GetOrAdd(cmd.PlayerId, _ => new ConcurrentQueue<AdminCommand>());
        q.Enqueue(cmd);
    }

    public void Broadcast(IEnumerable<string> playerIds, string type, Dictionary<string, string>? payload = null)
    {
        foreach (string id in playerIds)
            Enqueue(id, type, payload);
    }

    public IReadOnlyList<AdminCommand> PollForPlayer(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId) || !_queues.TryGetValue(playerId.Trim(), out var q))
            return Array.Empty<AdminCommand>();

        var result = new List<AdminCommand>();
        while (q.TryDequeue(out AdminCommand? cmd))
            result.Add(cmd);

        return result;
    }
}
