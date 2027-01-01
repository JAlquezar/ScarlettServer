using System.Security.Cryptography;

namespace ScarlettServer.Services.Meet;

/// <summary>
/// The code with which people enter a server without its address: three groups of four, as K7M2-P9QX-4TRC. It comes from the key of the server, so it is
/// always the same one, and who uses it notices if another server answers in its place. The last letter is for noticing a mistake when writing it.
/// The same class is in the server, in the launcher and in the hub, with the same example in the tests of the three.
/// </summary>
public static class InviteCode
{
    private const string Letters = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"; // without I, L, O and U, that are mistaken for others
    private const int Length = 12;

    /// <summary>Empty when that is not a key.</summary>
    public static string Of(string? serverKeyHex)
    {
        string key = serverKeyHex?.Trim() ?? "";
        if (key.Length != 64 || !key.All(char.IsAsciiHexDigit)) return "";
        byte[] hash = SHA256.HashData([.. "scarlett-invite-v1"u8, .. Convert.FromHexString(key)]);
        ulong bits = BitConverter.ToUInt64(hash);
        var code = new char[Length];
        for (int i = 0; i < Length - 1; i++, bits >>= 5) code[i] = Letters[(int)(bits & 31)];
        code[^1] = CheckOf(code);
        return $"{new string(code, 0, 4)}-{new string(code, 4, 4)}-{new string(code, 8, 4)}";
    }

    /// <summary>The code as it is written, whatever way somebody wrote it. Empty when it is not one: an address, or a code with a mistake.</summary>
    public static string Clean(string? text)
    {
        string raw = text?.Trim().ToUpperInvariant() ?? "";
        // With its groups, or all together. Anything else is the name of a computer.
        if (raw.Length != Length && !(raw.Length == Length + 2 && raw[4] is '-' or ' ' && raw[9] is '-' or ' ')) return "";
        char[] code = [.. raw.Where(c => c is not ('-' or ' ')).Select(c => c switch { 'O' => '0', 'I' or 'L' => '1', _ => c })];
        if (code.Length != Length || code.Any(c => !Letters.Contains(c)) || code[^1] != CheckOf(code)) return "";
        return $"{new string(code, 0, 4)}-{new string(code, 4, 4)}-{new string(code, 8, 4)}";
    }

    private static char CheckOf(char[] code)
    {
        int sum = 7;
        for (int i = 0; i < Length - 1; i++) sum = (sum * 3 + Letters.IndexOf(code[i]) + i) % 31;
        return Letters[sum];
    }
}
