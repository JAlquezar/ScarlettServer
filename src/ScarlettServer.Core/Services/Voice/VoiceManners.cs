namespace ScarlettServer.Services;

/// <summary>How a voice comes to somebody: from the mouth of who speaks, by the radio or by a call.</summary>
public enum VoiceWay : byte { Near = 0, Radio = 1, Call = 2 }

/// <summary>
/// The byte of a voice packet that says how it was spoken: the way in the four low bits, and how far it goes in the four above, as a place
/// in <see cref="Steps"/>. The same as VoiceManners.h of the plugin. A client without <see cref="Net.Snet2Caps.VoiceManners"/> only knows
/// 0 and 1, whole.
/// </summary>
public static class VoiceManners
{
    /// <summary>In metres. 0 is the usual of the server: what a client says when nobody has chosen another.</summary>
    public static readonly double[] Steps = [0, 2, 3, 4, 6, 8, 10, 13, 16, 20, 26, 35, 45, 60, 80, 100];

    public static byte Byte(VoiceWay way, int step) => (byte)((byte)way | ((step & 15) << 4));
    /// <summary>Nobody chooses to speak by a call: who is in one, is.</summary>
    public static (VoiceWay Way, int Step) Said(byte channel) => ((channel & 15) == (byte)VoiceWay.Radio ? VoiceWay.Radio : VoiceWay.Near, channel >> 4);
    public static byte ForOldClient(VoiceWay way) => way == VoiceWay.Near ? (byte)0 : (byte)1;

    /// <summary>How far it goes. Nobody shouts further than twice the usual of this server.</summary>
    public static double Metres(int step, double usual) => step is > 0 and < 16 ? Math.Min(Steps[step], usual * 2) : usual;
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
