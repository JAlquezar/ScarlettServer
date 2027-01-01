using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using ScarlettServer.Services;
using Xunit;
using Ed25519 = ScarlettServer.Services.Net.Snet2Ed25519;

namespace ScarlettServer.Tests;

public sealed class ReleaseSignatureTests
{
    // The same in the three repositories: what one signs, the others understand.
    private const string VectorPublic = "scarlett-public:03a107bff3ce10be1d70dd18e74bc09967e4d6309ba50d5f1ddc8664125531b8";
    private const string Vector = """{"manifest":"{\"repo\":\"Scarlett\",\"version\":\"v1.2.3\",\"files\":[{\"name\":\"Scarlett-v1.2.3.zip\",\"size\":1234567,\"sha256\":\"0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\"}]}","signatureHex":"76d41a02beed2beba7a736d885946cbdc21e46b4c01cc9113eaccaa781f14d40b95e2640b685f007c5f853673683608de9c5cd624f68a83597331ef540341904"}""";

    private static readonly (byte[] Seed, byte[] PublicKey) Ours = Ed25519.GenerateKeyPair(), Other = Ed25519.GenerateKeyPair();
    private static readonly SignedFile File1 = new("a.zip", 10, new string('a', 64));

    private static SignatureVerdict Check(string? signed, string version = "v99.0.0", string? newerThan = "v1.0.0", string repo = "ScarlettServer", string file = "a.zip") =>
        ReleaseSignature.Check(signed, [Ours.PublicKey], repo, version, newerThan, file, out _);

    [Fact]
    public void Vector_IsTheSameInTheThreeRepositories()
    {
        byte[] seed = [.. Enumerable.Range(0, 32).Select(i => (byte)i)];
        var file = new SignedFile("Scarlett-v1.2.3.zip", 1234567, string.Concat(Enumerable.Repeat("0123456789abcdef", 4)));
        Assert.Equal(Vector, ReleaseSignature.Sign(seed, "Scarlett", "v1.2.3", [file]));
        byte[] key = ReleaseSignature.ParseKey(VectorPublic, ReleaseSignature.PublicPrefix);
        Assert.Equal(SignatureVerdict.Good, ReleaseSignature.Check(Vector, [key], "Scarlett", "v1.2.3", "v1.2.2", file.Name, out SignedFile? found));
        Assert.Equal(file, found);
    }

    [Fact]
    public void Signature_GoodOrNot()
    {
        string good = ReleaseSignature.Sign(Ours.Seed, "ScarlettServer", "v99.0.0", [File1]);
        Assert.Equal(SignatureVerdict.Good, Check(good));
        Assert.Equal(SignatureVerdict.Missing, Check(null));
        Assert.Equal(SignatureVerdict.Bad, Check(good.Replace("aaaa", "aaab")));                                       // another checksum
        Assert.Equal(SignatureVerdict.Bad, Check(ReleaseSignature.Sign(Other.Seed, "ScarlettServer", "v99.0.0", [File1]))); // another key
        Assert.Equal(SignatureVerdict.Bad, Check("<html>not found</html>"));
        Assert.Equal(SignatureVerdict.Bad, Check("{}"));
        Assert.Equal(SignatureVerdict.AnotherRelease, Check(good, repo: "Another"));
        Assert.Equal(SignatureVerdict.AnotherRelease, Check(good, file: "b.zip"));
    }

    [Fact]
    public void OldVersion_IsNotAnUpdate()
    {
        string old = ReleaseSignature.Sign(Ours.Seed, "ScarlettServer", "v2.0.0", [File1]);
        Assert.Equal(SignatureVerdict.AnotherRelease, Check(old, version: "v99.0.0", newerThan: "v3.0.0")); // it is called new
        Assert.Equal(SignatureVerdict.AnotherRelease, Check(old, version: "v2.0.0", newerThan: "v3.0.0"));
        Assert.Equal(SignatureVerdict.AnotherRelease, Check(old, version: "v2.0.0", newerThan: "v2.0.0"));
        Assert.Equal(SignatureVerdict.Good, Check(old, version: "v2.0.0", newerThan: "v1.9.9"));
    }

    [Fact]
    public void PublicKeys_AMistakeIsNotAnAbsence()
    {
        Assert.NotNull(ReleaseSignature.TrustedKeys); // the file of this repository can be read
        string line = ReleaseSignature.PublicPrefix + Convert.ToHexString(Ours.PublicKey);
        Assert.Empty(ReleaseSignature.ParsePublicKeys("# nothing yet\r\n\r\n"));
        Assert.Equal(2, ReleaseSignature.ParsePublicKeys($"# two, for the change from one to the other\r\n{line}\r\n{line}\n").Count);
        Assert.Throws<FormatException>(() => ReleaseSignature.ParsePublicKeys(line[..^1]));
        Assert.Throws<FormatException>(() => ReleaseSignature.ParsePublicKeys(Convert.ToHexString(Ours.PublicKey)));
        Assert.Throws<FormatException>(() => ReleaseSignature.ParsePublicKeys(ReleaseSignature.PrivatePrefix + Convert.ToHexString(Ours.Seed)));
    }

    public enum Served { Good, Nothing, AnotherKey, ChangedPackage, OldManifest, OldPackage }

    [Theory]
    [InlineData(Served.Good, true, true)]
    [InlineData(Served.Nothing, true, false)]
    [InlineData(Served.AnotherKey, true, false)]
    [InlineData(Served.ChangedPackage, true, false)] // with its checksum changed too, as whoever holds the page could do
    [InlineData(Served.OldManifest, true, false)]
    [InlineData(Served.OldPackage, true, false)]
    [InlineData(Served.Nothing, false, true)]        // without a key, as always
    [InlineData(Served.AnotherKey, false, true)]
    public async Task Update_IsInstalledOnlyIfItIsTheSignedOne(Served served, bool withKey, bool installed)
    {
        string dir = Directory.CreateTempSubdirectory("scarlett-signed-").FullName;
        try
        {
            byte[] package = Package("new"), changed = Package("changed");
            SignedFile file = Describe(Asset, package);
            string? signed = served switch
            {
                Served.Nothing => null,
                Served.AnotherKey => ReleaseSignature.Sign(Other.Seed, "ScarlettServer", Tag, [file]),
                Served.OldManifest => ReleaseSignature.Sign(Ours.Seed, "ScarlettServer", "v0.0.1", [file]),
                Served.OldPackage => ReleaseSignature.Sign(Ours.Seed, "ScarlettServer", "v0.0.1", [file with { Name = Asset.Replace(Tag, "v0.0.1") }]),
                _ => ReleaseSignature.Sign(Ours.Seed, "ScarlettServer", Tag, [file]),
            };
            byte[] sent = served == Served.ChangedPackage ? changed : package;
            using var http = new HttpClient(new Wire(request => request.RequestUri!.AbsoluteUri switch
            {
                PackageUrl => new(HttpStatusCode.OK) { Content = new ByteArrayContent(sent) },
                SignedUrl when signed is not null => new(HttpStatusCode.OK) { Content = new StringContent(signed) },
                _ => new(HttpStatusCode.NotFound),
            }));
            string exe = Path.Combine(dir, "ScarlettServer.exe");
            await File.WriteAllTextAsync(exe, "old");

            Task install = InstallAsync(http, sent, withKey ? [Ours.PublicKey] : [], dir);
            if (installed) await install;
            else await Assert.ThrowsAsync<InvalidDataException>(() => install);
            Assert.Equal(installed ? "new" : "old", await File.ReadAllTextAsync(exe));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    private const string Tag = "v99.0.0";
    private const string Asset = "ScarlettServer-v99.0.0-win-x64.zip";
    private const string PackageUrl = "https://files.example/package.zip";
    private const string SignedUrl = $"https://github.com/JAlquezar/ScarlettServer/releases/download/{Tag}/SIGNED.json";

    private static Task InstallAsync(HttpClient http, byte[] sent, byte[][] keys, string dir) => ServerUpdater.DownloadAndApplyAsync(
        new HostReleaseInfo(Tag, Asset, PackageUrl, Describe(Asset, sent).Sha256, sent.Length, "", true), keys: keys, http: http, installDir: dir);

    private static byte[] Package(string text)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create))
        using (var w = new StreamWriter(zip.CreateEntry("ScarlettServer.exe").Open())) w.Write(text);
        return ms.ToArray();
    }

    private static SignedFile Describe(string name, byte[] bytes) => new(name, bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());

    private sealed class Wire(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(answer(request));
    }
}
