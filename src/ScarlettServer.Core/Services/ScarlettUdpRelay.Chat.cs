using System.Collections.Concurrent;
using System.Text;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services;

/// <summary>The chat that the game of each player draws, and who may hurt whom.</summary>
public sealed partial class ScarlettUdpRelay
{
    /// <summary>A client that knows the resources sends its lines here, and shows them when they come back.</summary>
    public const string ChatEvent = "scarlett:chat";
    private const int MaxChatLength = 180, ChatsPerSecond = 5;

    private readonly ConcurrentDictionary<string, bool> _chatMuted = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The rule for the damage between players. Null: everybody may.</summary>
    public PvpService? Pvp { get; set; }

    public void SetChatMuted(string playerId, bool muted) { if (muted) _chatMuted[playerId] = true; else _chatMuted.TryRemove(playerId, out _); }

    public bool IsChatMuted(string playerId) => _chatMuted.ContainsKey(playerId);

    /// <summary>The first value of a list. Empty when there is none, or it is not a text.</summary>
    private static string FirstText(byte[] data)
    {
        try
        {
            var r = new MpReader(data);
            return r.ReadArrayHeader() < 1 ? "" : r.ReadString();
        }
        catch (FormatException) { return ""; }
    }

    private void HandleChat(PeerEntry sender, string line, bool echo)
    {
        string text = new string(line.Select(c => c == '|' || char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        if (text.Length == 0 || !ConsumeWindowQuota(ref sender.ChatWindowStartUtc, ref sender.ChatsInWindow, DateTimeOffset.UtcNow, ChatsPerSecond)) return;
        if (_chatMuted.ContainsKey(sender.PlayerId)) return;
        if (text.Length > MaxChatLength) text = text[..MaxChatLength];
        if (_scripts?.ChatSaid(sender.PlayerId, text, echo) != true) SayInChat(sender.PlayerId, sender.DisplayName, text, echo);
    }

    /// <summary>To everybody who is in the same instance of the world.</summary>
    public void SayInChat(string playerId, string name, string text, bool echo)
    {
        Line?.Invoke($"[chat] {name}: {text}");
        if (_udp is not { } udp) return;
        int bucket = FindPeerByPlayerId(playerId)?.BucketId ?? 0;
        byte[] wire = Encoding.UTF8.GetBytes($"CHAT:{name}|{text}");
        foreach (PeerEntry peer in _peers.Values)
            if (peer.BucketId == bucket && (echo || !peer.PlayerId.Equals(playerId, StringComparison.OrdinalIgnoreCase)))
                _ = DeliverPeerDatagramAsync(udp, peer, wire, CancellationToken.None);
    }
}
