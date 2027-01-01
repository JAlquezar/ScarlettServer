using System.Collections.Concurrent;

namespace ScarlettServer.Services;

/// <summary>A channel to speak, 0 for none, and the ones that are heard besides that one.</summary>
public sealed record VoiceRadio(int Talks, IReadOnlySet<int> Hears)
{
    public static readonly VoiceRadio Off = new(0, new HashSet<int>());
    public const int MostChannel = 999_999, MostHeard = 8;
    public bool Has(int channel) => channel > 0 && (Talks == channel || Hears.Contains(channel));
}

/// <summary>
/// The radio and the calls. Only the resources of the server put somebody in them, so nobody hears the police by asking for it: the packets
/// of a channel are not sent to whoever is not in it.
/// </summary>
public sealed partial class ScarlettUdpRelay
{
    private readonly ConcurrentDictionary<string, VoiceRadio> _radios = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, int> _calls = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, VoiceRoom> _rooms = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The channel of whoever was not put in any. 1, all together, unless the voice of the server comes from another resource.</summary>
    public Func<int> UsualRadio { get; set; } = () => 1;

    public VoiceRadio RadioOf(string playerId) => _radios.TryGetValue(playerId, out VoiceRadio? r) ? r : UsualRadio() is > 0 and var n ? new VoiceRadio(n, VoiceRadio.Off.Hears) : VoiceRadio.Off;

    public void SetRadio(string playerId, int talks, IEnumerable<int>? hears = null) =>
        _radios[playerId] = new VoiceRadio(Math.Clamp(talks, 0, VoiceRadio.MostChannel),
            (hears ?? []).Where(c => c is > 0 and <= VoiceRadio.MostChannel).Distinct().Take(VoiceRadio.MostHeard).ToHashSet());

    /// <summary>Everybody with the same number hears each other from anywhere. 0: they hang up.</summary>
    public void SetCall(string playerId, int call) { if (call > 0) _calls[playerId] = call; else _calls.TryRemove(playerId, out _); }
    public int CallOf(string playerId) => _calls.GetValueOrDefault(playerId);

    /// <summary>How that voice comes to that player, or null when it does not. The metres are less than zero when they do not count.</summary>
    private (VoiceWay Way, double Metres)? HowItComes(PeerEntry sender, PeerEntry target, VoiceWay said, int step)
    {
        if (VoiceBlocks?.IsBlocked(target.PlayerId, sender.PlayerId) == true) return null;
        if (said == VoiceWay.Radio && RadioOf(sender.PlayerId).Talks is > 0 and var channel && RadioOf(target.PlayerId).Has(channel)) return (VoiceWay.Radio, -1);
        int call = CallOf(sender.PlayerId);
        if (call > 0 && CallOf(target.PlayerId) == call) return (VoiceWay.Call, -2);
        if (target.BucketId != sender.BucketId || IsHidden(sender.PlayerId)) return null;
        if (said == VoiceWay.Near && HasLine(sender.PlayerId, target.PlayerId)) return (VoiceWay.Near, -1);
        // A bit further than it is heard, because both move. Whoever speaks by the radio is also heard by the people who are beside.
        double metres = VoiceManners.Metres(step, _worldSync?.VoiceProximityMeters ?? 35.0);
        metres += Math.Clamp(metres / 3, 2, 12);
        if (IsFar(sender, target, metres * metres)) return null;
        return (VoiceWay.Near, sender.HasPos && target.HasPos ? Math.Sqrt(DistanceSq(sender, target)) : 0);
    }

    private bool HasRoom(string targetId, string senderId, double metres, long nowMs) => _rooms.GetOrAdd(targetId, _ => new VoiceRoom()).Enter(senderId, metres, nowMs);

    private void ForgetVoice(string playerId)
    {
        _radios.TryRemove(playerId, out _);
        _calls.TryRemove(playerId, out _);
        _rooms.TryRemove(playerId, out _);
    }
}
