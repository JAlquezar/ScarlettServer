namespace ScarlettServer.Services;

/// <summary>How a voice comes to somebody: from the mouth of who speaks, by the radio or by a call.</summary>
public enum VoiceWay : byte { Near = 0, Radio = 1, Call = 2 }

/// <summary>How loud somebody speaks, that is how far it goes.</summary>
public enum VoiceReach : byte { Normal = 0, Whisper = 1, Shout = 2 }

/// <summary>
/// The byte of a voice packet that says how it was spoken: the way in the four low bits, and how loud in the two above. The same as
/// VoiceManners.h of the plugin. A client without <see cref="Net.Snet2Caps.VoiceManners"/> only knows 0 and 1, whole.
/// </summary>
public static class VoiceManners
{
    public static byte Byte(VoiceWay way, VoiceReach reach) => (byte)((byte)way | ((byte)reach << 4));
    /// <summary>Nobody chooses to speak by a call: who is in one, is.</summary>
    public static (VoiceWay Way, VoiceReach Reach) Said(byte channel) =>
        ((channel & 15) == (byte)VoiceWay.Radio ? VoiceWay.Radio : VoiceWay.Near, (VoiceReach)((channel >> 4) & 3) is var r && r <= VoiceReach.Shout ? r : VoiceReach.Normal);
    public static byte ForOldClient(VoiceWay way) => way == VoiceWay.Near ? (byte)0 : (byte)1;

    /// <summary>A whisper goes a quarter as far as the usual voice of this server, and a shout twice.</summary>
    public static double Metres(VoiceReach reach, double usual) => reach switch { VoiceReach.Whisper => usual * 0.25, VoiceReach.Shout => usual * 2, _ => usual };
}

/// <summary>
/// The voices that one player hears at once. In a crowd nobody understands more, and each one takes some 40 kbps of their line.
/// Whoever is speaking keeps the place until they stop; somebody clearly nearer takes it from the farthest one.
/// </summary>
public sealed class VoiceRoom
{
    public const int Most = 8;
    private const int HeldMs = 400;
    private const double Nearer = 3;
    private readonly (string Id, long Until, double Metres)[] _places = new (string, long, double)[Most];

    /// <summary>With the distance, or less than zero for a call or the radio, that go first.</summary>
    public bool Enter(string id, double metres, long nowMs)
    {
        lock (_places)
        {
            int free = -1, far = 0;
            for (int i = 0; i < Most; i++)
            {
                bool taken = _places[i].Id is not null && _places[i].Until > nowMs;
                if (taken && string.Equals(_places[i].Id, id, StringComparison.OrdinalIgnoreCase)) { free = i; break; }
                if (!taken && free < 0) free = i;
                if (_places[i].Metres > _places[far].Metres) far = i;
            }
            if (free < 0 && metres + Nearer < _places[far].Metres) free = far;
            if (free < 0) return false;
            _places[free] = (id, nowMs + HeldMs, metres);
            return true;
        }
    }
}
