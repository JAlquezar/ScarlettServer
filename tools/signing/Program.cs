using System.Security.Cryptography;
using ScarlettServer.Services;
using Ed25519 = ScarlettServer.Services.Net.Snet2Ed25519;

// What the signature of the releases needs. See docs/FIRMAR_VERSIONES.md of ScarlettLauncher.
//   new-key <file>                            makes the pair of keys; the private one only goes to that file
//   sign <repo> <version> <out> <file>...     signs the files with the key in SCARLETT_SIGNING_KEY
//   check <repo> <version> <signed> <file>... says whether they are the ones that were signed
const string Secret = "SCARLETT_SIGNING_KEY";

try
{
    return args switch
    {
        ["new-key", var file] => NewKey(Path.GetFullPath(file)),
        ["sign", var repo, var version, var output, _, ..] => SignFiles(repo, version, output, args[4..]),
        ["check", var repo, var version, var signed, _, ..] => CheckFiles(repo, version, signed, args[4..]),
        _ => Fail("Use: new-key <file> | sign <repo> <version> <out> <file>... | check <repo> <version> <signed> <file>..."),
    };
}
catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
{
    return Fail(ex.Message);
}

static int NewKey(string path)
{
    if (File.Exists(path)) return Fail($"{path} ya existe. No se sobrescribe: podría ser la clave que ya usas.");
    for (string? dir = Path.GetDirectoryName(path); dir is not null; dir = Path.GetDirectoryName(dir))
        if (Path.Exists(Path.Combine(dir, ".git"))) return Fail($"{dir} es un repositorio de Git. Elige una carpeta que no se suba a ningún sitio.");

    (byte[] seed, byte[] publicKey) = Ed25519.GenerateKeyPair();
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    using (var file = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write)))
        file.Write(ReleaseSignature.PrivatePrefix + Convert.ToHexString(seed).ToLowerInvariant());
    Console.WriteLine($"Clave privada guardada en {path}");
    Console.WriteLine("No la enseñes ni la envíes. Haz una copia en un USB: si la pierdes, nadie podrá actualizar solo.");
    Console.WriteLine();
    Console.WriteLine("Clave pública, para tools/signing/public-keys.txt de los tres repositorios:");
    Console.WriteLine(ReleaseSignature.PublicPrefix + Convert.ToHexString(publicKey).ToLowerInvariant());
    return 0;
}

static int SignFiles(string repo, string version, string output, string[] files)
{
    IReadOnlyList<byte[]> trusted = ReleaseSignature.TrustedKeys;
    string? secret = Environment.GetEnvironmentVariable(Secret);
    if (string.IsNullOrWhiteSpace(secret))
    {
        // Who already has the public key would refuse this release.
        if (trusted.Count > 0) return Fail($"public-keys.txt has a key, but the secret {Secret} is missing: nobody could install this release.");
        Console.WriteLine($"::warning::{version} is not signed: the secret {Secret} does not exist yet.");
        return 0;
    }

    byte[] seed = ReleaseSignature.ParseKey(secret, ReleaseSignature.PrivatePrefix);
    byte[] publicKey = Ed25519.GetPublicKey(seed);
    if (trusted.Count > 0 && !trusted.Any(key => key.AsSpan().SequenceEqual(publicKey)))
        return Fail($"The secret {Secret} is not the pair of any key in public-keys.txt: nobody could install this release.");

    string signed = ReleaseSignature.Sign(seed, repo, version, files.Select(Describe));
    File.WriteAllText(output, signed);
    Console.WriteLine($"{version} signed with {ReleaseSignature.PublicPrefix}{Convert.ToHexString(publicKey).ToLowerInvariant()}");
    return Compare(signed, [publicKey], repo, version, files);
}

static int CheckFiles(string repo, string version, string signed, string[] files) =>
    ReleaseSignature.TrustedKeys is { Count: > 0 } trusted
        ? Compare(File.ReadAllText(signed), trusted, repo, version, files)
        : Fail("public-keys.txt has no key yet.");

static int Compare(string signed, IReadOnlyList<byte[]> keys, string repo, string version, string[] files)
{
    foreach (string path in files)
    {
        SignedFile real = Describe(path);
        SignatureVerdict verdict = ReleaseSignature.Check(signed, keys, repo, version, null, real.Name, out SignedFile? expected);
        if (verdict != SignatureVerdict.Good) return Fail($"{real.Name}: {verdict}");
        if (expected != real) return Fail($"{real.Name}: it is not the file that was signed.");
        Console.WriteLine($"{real.Name}: good signature");
    }
    return 0;
}

static SignedFile Describe(string path)
{
    using FileStream file = File.OpenRead(path);
    return new SignedFile(Path.GetFileName(path), file.Length, Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant());
}

static int Fail(string why)
{
    Console.Error.WriteLine(Environment.GetEnvironmentVariable("GITHUB_ACTIONS") is null ? why : $"::error::{why}");
    return 1;
}
