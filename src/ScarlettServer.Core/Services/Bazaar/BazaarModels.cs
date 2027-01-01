namespace ScarlettServer.Services.Bazaar;

/// <summary>A reviewed resource, as the hub offers it. With <paramref name="Starts"/> false it is installed stopped: once running it would close the door of the server.</summary>
public sealed record BazaarItem(
    string Id, string Title, string Version, string[] Authors, string License, string Homepage,
    string SummaryEn, string SummaryEs, string LimitsEn, string LimitsEs, string[] Tags, string[] Needs, bool Starts,
    string Sha256, long Size, bool Tested, string? SummaryPt = null, string? LimitsPt = null)
{
    public const long MostBytes = 64 * 1024 * 1024;

    /// <summary>A hub from before does not send the Portuguese: then it is read in English.</summary>
    public string Summary(string language) => language switch { "es" => SummaryEs, "pt" => SummaryPt ?? SummaryEn, _ => SummaryEn };
    /// <summary>What does not work here, or empty.</summary>
    public string Limits(string language) => language switch { "es" => LimitsEs, "pt" => LimitsPt ?? LimitsEn, _ => LimitsEn };

    /// <summary>What a name or a version may be: never a path.</summary>
    public static bool IsName(string? text) =>
        text is { Length: > 0 and <= 64 } && char.IsAsciiLetterOrDigit(text[0]) && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') && !text.Contains("..");

    /// <summary>A hub that is newer, or wrong, may send something that this version does not understand.</summary>
    public bool IsWellMade =>
        IsName(Id) && IsName(Version) && Sha256 is { Length: 64 } && Sha256.All(char.IsAsciiHexDigit) && Size is > 0 and <= MostBytes
        && Title is not null && Authors is not null && License is not null && Homepage is not null && Tags is not null && Needs is not null && Needs.All(IsName)
        && SummaryEn is not null && SummaryEs is not null && LimitsEn is not null && LimitsEs is not null;
}

public enum BazaarState { Ok, NoBazaar, Unreachable, BadSignature }

/// <summary><paramref name="Reason"/> is for a person, in their language. Empty when all went well.</summary>
public sealed record BazaarCatalog(BazaarState State, IReadOnlyList<BazaarItem> Items, string Reason);

/// <summary><paramref name="KeptFiles"/> are the ones that the owner had changed: the new ones are beside, ending in ".new".</summary>
public sealed record BazaarChange(string Id, string Version, IReadOnlyList<string> KeptFiles, string? BackupFolder);

public enum BazaarRefusal { NameTaken, NeedsMissing, NeededBy, BadPackage, NotInstalled, NotOffered, NoCatalog, OneFramework }

/// <summary>Something that was not done, and nothing changed. Its message is for the owner of the server.</summary>
public sealed class BazaarRefusedException(BazaarRefusal why, string id, string detail = "", Exception? inner = null)
    : Exception(I18n.F($"str.bz.no_{why.ToString().ToLowerInvariant()}_fmt", id, detail), inner)
{
    public BazaarRefusal Why => why;
}
