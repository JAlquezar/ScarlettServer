using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Ed25519 = ScarlettServer.Services.Net.Snet2Ed25519;

namespace ScarlettServer.Services;

public sealed record SignedFile(string Name, long Size, string Sha256);

public enum SignatureVerdict { Good, Missing, Bad, AnotherRelease }

/// <summary>
/// The signature of a release. SIGNED.json travels beside the package and says which files the version has, with
/// the size and the checksum of each one. The same file is in the three repositories, and so is its test.
/// </summary>
public static class ReleaseSignature
{
    public const string FileName = "SIGNED.json";
    public const string PublicPrefix = "scarlett-public:";
    public const string PrivatePrefix = "scarlett-private:";
    private const string Context = "SCARLETT-RELEASE-V1\n"; // what this key signs here is good for nothing else

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private sealed record Envelope(string Manifest, string SignatureHex);
    private sealed record Manifest(string Repo, string Version, SignedFile[] Files);

    /// <summary>The ones of tools/signing/public-keys.txt. While there are none, no signature is asked for.</summary>
    public static IReadOnlyList<byte[]> TrustedKeys { get; } = ReadTrustedKeys();

    private static List<byte[]> ReadTrustedKeys()
    {
        using Stream file = Assembly.GetExecutingAssembly().GetManifestResourceStream("signing/public-keys.txt")
            ?? throw new InvalidOperationException("The public keys are not inside the program.");
        using var reader = new StreamReader(file);
        return ParsePublicKeys(reader.ReadToEnd());
    }

    /// <summary>A line that is not a key is an error and not an absence: otherwise a slip would turn the check off.</summary>
    public static List<byte[]> ParsePublicKeys(string text)
    {
        var keys = new List<byte[]>();
        foreach (string line in text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            if (line[0] != '#') keys.Add(ParseKey(line, PublicPrefix));
        return keys;
    }

    public static byte[] ParseKey(string text, string prefix)
    {
        string clean = text.Trim();
        if (!clean.StartsWith(prefix, StringComparison.Ordinal) || clean.Length != prefix.Length + 64)
            throw new FormatException($"A key that starts with {prefix} was expected.");
        return Convert.FromHexString(clean[prefix.Length..]);
    }

    public static string Sign(ReadOnlySpan<byte> privateKey, string repo, string version, IEnumerable<SignedFile> files)
    {
        string manifest = JsonSerializer.Serialize(new Manifest(repo, version, files.ToArray()), Json);
        byte[] signature = Ed25519.Sign(privateKey, Encoding.UTF8.GetBytes(Context + manifest));
        return JsonSerializer.Serialize(new Envelope(manifest, Convert.ToHexString(signature).ToLowerInvariant()), Json);
    }

    /// <summary>
    /// <paramref name="file"/> is what the package has to be. The version that was offered has to be the signed one, and
    /// newer than <paramref name="newerThan"/>: an old release with its good signature is not an update.
    /// </summary>
    public static SignatureVerdict Check(
        string? signed, IReadOnlyList<byte[]> keys, string repo, string version, string? newerThan, string fileName, out SignedFile? file)
    {
        file = null;
        if (string.IsNullOrWhiteSpace(signed)) return SignatureVerdict.Missing;
        try
        {
            if (JsonSerializer.Deserialize<Envelope>(signed, Json) is not { Manifest: { } text, SignatureHex: { } hex }) return SignatureVerdict.Bad;
            byte[] message = Encoding.UTF8.GetBytes(Context + text), signature = Convert.FromHexString(hex);
            if (!keys.Any(key => Ed25519.Verify(key, message, signature))) return SignatureVerdict.Bad;

            if (JsonSerializer.Deserialize<Manifest>(text, Json) is not { Files: { } files } manifest
                || manifest.Repo != repo || manifest.Version != version
                || (newerThan is not null && !(Number(version) > Number(newerThan)))) return SignatureVerdict.AnotherRelease;
            file = files.FirstOrDefault(f => f.Name == fileName && f.Size > 0 && f.Sha256 is { Length: 64 });
            return file is null ? SignatureVerdict.AnotherRelease : SignatureVerdict.Good;
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            return SignatureVerdict.Bad;
        }
    }

    private static Version? Number(string tag) => System.Version.TryParse(tag.TrimStart('v', 'V').Split('-')[0], out Version? number) ? number : null;
}
