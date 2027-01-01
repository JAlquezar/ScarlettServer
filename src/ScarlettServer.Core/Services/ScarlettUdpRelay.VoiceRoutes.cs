using System.Collections.Concurrent;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services;

/// <summary>
/// Who hears somebody who is far away: what the resources of radio and phone set up with the Mumble functions. The game of each player
/// says it with one event, and the server decides. Whoever is near always hears, as when nobody sets anything.
/// </summary>
public sealed record VoiceRoute(int Channel, IReadOnlySet<int> Listens, IReadOnlySet<int> Channels, IReadOnlySet<int> Players)
{
    /// <summary>Its value is a list: channel, channels that it listens to, channels that it speaks to, numbers of players that it speaks to.</summary>
    public const string Event = "scarlett:voice";
    private const int Most = 256;

    public static VoiceRoute? Read(byte[] data)
    {
        try
        {
            var r = new MpReader(data);
            if (r.ReadArrayHeader() < 4) return null;
            int channel = (int)Math.Clamp(r.ReadInt(), 0, int.MaxValue);
            var sets = new HashSet<int>[3];
            for (int i = 0; i < sets.Length; i++)
            {
                sets[i] = [];
                for (int left = r.ReadArrayHeader(); left > 0; left--)
                    if (r.ReadInt() is > 0 and <= int.MaxValue and var n && sets[i].Count < Most) sets[i].Add((int)n);
            }
            return new VoiceRoute(channel, sets[0], sets[1], sets[2]);
        }
        catch (FormatException) { return null; }
    }

    /// <summary>To a player with this number and this route, that may be null.</summary>
    public bool Reaches(int number, VoiceRoute? other)
    {
        if (number > 0 && Players.Contains(number)) return true;
        if (other is null) return false;
        if (Channel > 0 && (other.Channel == Channel || other.Listens.Contains(Channel))) return true;
        return Channels.Contains(other.Channel) || Channels.Overlaps(other.Listens);
    }
}

public sealed partial class ScarlettUdpRelay
{
    private readonly ConcurrentDictionary<string, VoiceRoute> _voiceRoutes = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, int> _numbers = new(StringComparer.OrdinalIgnoreCase);

    private void SetVoiceRoute(string playerId, byte[] data) { if (VoiceRoute.Read(data) is { } route) _voiceRoutes[playerId] = route; }

    private bool HasLine(string senderId, string targetId) =>
        _voiceRoutes.TryGetValue(senderId, out VoiceRoute? route) && route.Reaches(_numbers.GetValueOrDefault(targetId), _voiceRoutes.GetValueOrDefault(targetId));

    private void ForgetLines(string playerId)
    {
        _voiceRoutes.TryRemove(playerId, out _);
        _numbers.TryRemove(playerId, out _);
        _watching.TryRemove(playerId, out _);
        ForgetVoice(playerId);
    }
}
