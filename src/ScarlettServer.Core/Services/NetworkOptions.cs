using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>The pages of the resources in the game of each player. It travels as a replicated convar, that the client looks at in every frame.</summary>
public static class NuiOption
{
    public const string On = "on", Window = "window", Off = "off", Convar = "scarlett_pages";
    /// <summary>Anything unknown in the file means on, as everything else.</summary>
    public static string Normalize(string? text) => text?.Trim().ToLowerInvariant() switch { Off => Off, Window => Window, _ => On };
}

/// <summary>Which functions of the game a client script can call. The plugin has two lists: the ones that were gone over one by one, and
/// the ones that only the executable was asked about.</summary>
public static class GameFunctionOption
{
    public const string All = "all", Checked = "checked", Convar = "scarlett_natives", OffConvar = "scarlett_natives_off";

    /// <summary>Anything unknown in the file means all, as everything else.</summary>
    public static string Normalize(string? text) => text?.Trim().Equals(Checked, StringComparison.OrdinalIgnoreCase) == true ? Checked : All;

    public static string[] Names(string? list) => (list ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The list of closed functions with one more or one less. A name is letters, numbers and "_"; anything else changes nothing.</summary>
    public static string With(string? list, string name, bool open)
    {
        IEnumerable<string> rest = Names(list).Where(n => !n.Equals(name, StringComparison.OrdinalIgnoreCase));
        bool valid = name.Length is > 0 and <= 96 && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        return string.Join(',', (open || !valid ? rest : rest.Append(name)).Order(StringComparer.OrdinalIgnoreCase));
    }
}

/// <summary>Text form of the Cipher option, shared by the configuration file and the console.</summary>
public static class CipherOption
{
    public const string ChaCha = "chacha";
    public const string Aes = "aes";

    public static Snet2Cipher Parse(string? text) =>
        string.Equals(text?.Trim(), Aes, StringComparison.OrdinalIgnoreCase) ? Snet2Cipher.AesGcm : Snet2Cipher.ChaCha20;

    /// <summary>Anything unknown in the file means the cipher that every client has.</summary>
    public static string Normalize(string? text) => Parse(text) == Snet2Cipher.AesGcm ? Aes : ChaCha;
}

/// <summary>Text form of the AntiCheat option. What is done about it is another one: AntiCheatPenalties.</summary>
public static class AntiCheatOption
{
    public const string Off = "off";
    public const string Record = "record";

    public static bool IsRecording(string? text) => string.Equals(text?.Trim(), Record, StringComparison.OrdinalIgnoreCase);
    public static string Normalize(string? text) => IsRecording(text) ? Record : Off;
}
