using System.Text;

namespace ScarlettServer.Services.Net;

/// <summary>
/// The loading screen of the server. It goes as soon as the player connects, because the game takes a long time until its scripts run.
/// </summary>
/// <param name="Digest">The package of the resource, the same one that it downloads later to run it.</param>
/// <param name="Facts">A JSON object with what the page may show about the server.</param>
public sealed record Snet2LoadScreen(string Resource, byte[] Digest, bool Manual, bool Cursor, string Facts);

/// <summary>Same layout as LoadScreen in ScriptWire.h. It travels cut in the same parts as the messages of the scripts, in lane 0.</summary>
public static class Snet2LoadScreenWire
{
    private const byte Version = 1, ManualFlag = 1, CursorFlag = 2;

    public static byte[] Encode(Snet2LoadScreen s)
    {
        byte[] name = Encoding.UTF8.GetBytes(s.Resource), facts = Encoding.UTF8.GetBytes(s.Facts);
        if (name.Length is 0 or > byte.MaxValue || s.Digest.Length != Snet2ScriptWire.DigestBytes) throw new ArgumentException("not a loading screen", nameof(s));
        return [Version, (byte)((s.Manual ? ManualFlag : 0) | (s.Cursor ? CursorFlag : 0)), .. s.Digest, (byte)name.Length, .. name, .. facts];
    }

    public static bool TryDecode(ReadOnlySpan<byte> b, out Snet2LoadScreen? s)
    {
        s = null;
        const int head = 3 + Snet2ScriptWire.DigestBytes;
        if (b.Length < head || b[0] == 0 || b[head - 1] == 0 || b.Length < head + b[head - 1]) return false;
        int name = b[head - 1];
        s = new Snet2LoadScreen(Encoding.UTF8.GetString(b.Slice(head, name)), b.Slice(2, Snet2ScriptWire.DigestBytes).ToArray(),
            (b[1] & ManualFlag) != 0, (b[1] & CursorFlag) != 0, Encoding.UTF8.GetString(b[(head + name)..]));
        return true;
    }
}
