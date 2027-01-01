using System.IO;
using System.Net;
using System.Security.Cryptography;
using ScarlettServer.Services.Bazaar;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class BazaarClientTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ss-bz-{Guid.NewGuid():N}");
    private readonly FakeHub _hub = new();
    private string Keys => Path.Combine(_dir, "hubs.json");

    public BazaarClientTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => TestFolder.Delete(_dir);

    private BazaarClient Client() => new(Keys, _hub.Http());
    private Task<BazaarCatalog> Fetch() => Client().FetchAsync(FakeHub.Url, default);

    [Fact]
    public async Task Catalog_WithGoodSignature_IsRead()
    {
        _hub.Put("notes", "1.2.0", [("fxmanifest.lua", "x")], needs: ["chat"], starts: false);
        BazaarCatalog got = await Fetch();
        Assert.Equal(BazaarState.Ok, got.State);
        BazaarItem item = Assert.Single(got.Items);
        Assert.Equal(("notes", "1.2.0", "MIT", false, false), (item.Id, item.Version, item.License, item.Starts, item.Tested));
        Assert.Equal(["chat"], item.Needs);
        Assert.Equal(("Does it.", "Lo hace.", "Does it."), (item.Summary("en"), item.Summary("es"), item.Summary("pt")));  // a hub from before the Portuguese
    }

    [Fact]
    public async Task ChangedText_IsBadSignature()
    {
        _hub.Put("notes", "1.0.0", [("fxmanifest.lua", "x")]);
        _hub.Tamper = c => c.Replace("MIT", "GPL");
        BazaarCatalog got = await Fetch();
        Assert.Equal(BazaarState.BadSignature, got.State);
        Assert.Empty(got.Items);
        Assert.False(File.Exists(Keys));  // nobody trusts the key of a text that does not hold
    }

    [Fact]
    public async Task AnItemThatIsNotWellMade_IsLeftOut_AndTheRestStay()
    {
        _hub.Put("good", "1.0.0", [("fxmanifest.lua", "x")]);
        _hub.Put("short", "1.0.0", [("fxmanifest.lua", "x")], sha: "abc");
        _hub.Put("..", "1.0.0", [("fxmanifest.lua", "x")]);
        _hub.Put("path", "../1", [("fxmanifest.lua", "x")]);
        Assert.Equal("good", Assert.Single((await Fetch()).Items).Id);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, BazaarState.NoBazaar)]
    [InlineData(HttpStatusCode.BadGateway, BazaarState.Unreachable)]
    public async Task Hub_ThatDoesNotHaveIt_IsNotTheSameAsOneThatFails(HttpStatusCode answer, BazaarState state)
    {
        _hub.Answer = answer;
        BazaarCatalog got = await Fetch();
        Assert.Equal(state, got.State);
        if (state == BazaarState.Unreachable) Assert.Contains("502", got.Reason);
    }

    [Fact]
    public async Task NoNetwork_IsUnreachableWithReason_AndCancellingIsNot()
    {
        _hub.Offline = true;
        BazaarCatalog got = await Fetch();
        Assert.Equal(BazaarState.Unreachable, got.State);
        Assert.NotEmpty(got.Reason);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Client().FetchAsync(FakeHub.Url, new CancellationToken(true)));
    }

    [Fact]
    public async Task AnotherKeyLater_IsRefused_UntilItIsTrusted()
    {
        _hub.Put("notes", "1.0.0", [("fxmanifest.lua", "x")]);
        Assert.Equal(BazaarState.Ok, (await Fetch()).State);
        _hub.Seed = RandomNumberGenerator.GetBytes(32);
        BazaarCatalog other = await Fetch();
        Assert.Equal(BazaarState.BadSignature, other.State);
        Assert.Contains("/bazaar trust", other.Reason);
        Assert.Equal(BazaarState.BadSignature, (await Fetch()).State);

        Client().ForgetKey(FakeHub.Url);
        Assert.Equal(BazaarState.Ok, (await Fetch()).State);
    }

    [Fact]
    public async Task Download_TellsHowFarItIs_AndOneWithAnotherDigestLeavesNoFile()
    {
        BazaarItem good = _hub.Put("good", "1.0.0", [("a.lua", new string('a', 5000))]);
        string to = Path.Combine(_dir, "in", "good.zip");
        var seen = new List<double>();
        await Client().DownloadAsync(FakeHub.Url, good, to, new Now(seen.Add), default);
        Assert.Equal(good.Size, new FileInfo(to).Length);
        Assert.Equal(1, seen[^1]);

        BazaarItem bad = _hub.Put("bad", "1.0.0", [("a.lua", "a")], sha: new string('0', 64));
        await Assert.ThrowsAsync<InvalidDataException>(() => Client().DownloadAsync(FakeHub.Url, bad, Path.Combine(_dir, "in", "bad.zip"), null, default));
        Assert.Equal([to], Directory.GetFiles(Path.Combine(_dir, "in")));
    }

    private sealed class Now(Action<double> tell) : IProgress<double> { public void Report(double value) => tell(value); }
}
