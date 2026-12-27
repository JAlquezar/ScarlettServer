using System.Net;
using System.Net.Http;
using System.Text;
using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>"Could not check" is an answer of its own: it is never shown as "up to date".</summary>
public sealed class UpdateCheckTests
{
    private const string Hub = "https://hub.example";
    private const string Sha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [Fact]
    public async Task GitHub403_HubEmpty_IsUnreachable_NotUpToDate()
    {
        HostUpdateCheck check = await Check(github: _ => new(HttpStatusCode.Forbidden), hub: _ => new(HttpStatusCode.NotFound));
        Assert.Equal(UpdateCheckState.Unreachable, check.State);
        Assert.Contains("403", check.Reason);
        Assert.Null(check.Release);
    }

    [Fact]
    public async Task GitHub403_HubHasNewer_IsAvailable_FromHub()
    {
        HostUpdateCheck check = await Check(github: _ => new(HttpStatusCode.Forbidden), hub: _ => Json(HubRelease("v99.0.0")));
        Assert.Equal(UpdateCheckState.Available, check.State);
        Assert.True(check.Release!.FromHub);
        Assert.Equal("v99.0.0", check.Release.Tag);
    }

    /// <summary>The API answers 60 times an hour to a whole house. The page of the release has no such limit.</summary>
    [Fact]
    public async Task GitHub403_PageHasNewer_IsAvailable_AndCanBeInstalled()
    {
        HostUpdateCheck check = await Check(github: _ => new(HttpStatusCode.Forbidden), hub: _ => throw new InvalidOperationException("the hub was asked"), page: "v99.0.0");
        Assert.Equal(UpdateCheckState.Available, check.State);
        HostReleaseInfo release = check.Release!;
        Assert.False(release.FromHub);
        Assert.Equal("https://github.com/JAlquezar/ScarlettServer/releases/download/v99.0.0/ScarlettServer-v99.0.0-win-x64.zip", release.DownloadUrl);
        Assert.Equal(Sha, release.ExpectedSha256);
    }

    [Fact]
    public async Task GitHub403_PageHasSameVersion_IsUpToDate()
    {
        HostUpdateCheck check = await Check(github: _ => new(HttpStatusCode.Forbidden), hub: _ => throw new InvalidOperationException("the hub was asked"), page: ServerUpdater.CurrentTag);
        Assert.Equal(UpdateCheckState.UpToDate, check.State);
    }

    [Theory]
    [InlineData("nightly")]
    [InlineData("v1.0.0%2F..%2Fother")]
    public async Task PageWithAStrangeTag_IsNotUsed(string tag)
    {
        HostUpdateCheck check = await Check(github: _ => new(HttpStatusCode.Forbidden), hub: _ => new(HttpStatusCode.NotFound), page: tag);
        Assert.Equal(UpdateCheckState.Unreachable, check.State);
    }

    [Fact]
    public async Task GitHubSameVersion_IsUpToDate()
    {
        HostUpdateCheck check = await Check(github: _ => Json(GitHubRelease(ServerUpdater.CurrentTag)), hub: _ => throw new InvalidOperationException("the hub was asked"));
        Assert.Equal(UpdateCheckState.UpToDate, check.State);
    }

    [Fact]
    public async Task GitHubNewer_IsAvailable_NotFromHub()
    {
        HostUpdateCheck check = await Check(github: _ => Json(GitHubRelease("v99.0.0")), hub: _ => throw new InvalidOperationException("the hub was asked"));
        Assert.Equal(UpdateCheckState.Available, check.State);
        Assert.False(check.Release!.FromHub);
        Assert.Equal(Sha, check.Release.ExpectedSha256);
    }

    [Fact]
    public async Task NoNetwork_IsUnreachable()
    {
        HostUpdateCheck check = await Check(github: _ => throw new HttpRequestException("no such host"), hub: _ => throw new HttpRequestException("no such host"));
        Assert.Equal(UpdateCheckState.Unreachable, check.State);
        Assert.InRange(check.Reason.Length, 5, 60);  // it is read in a notice of one line
    }

    [Fact]
    public async Task GitHub404_IsUnreachable()
    {
        HostUpdateCheck check = await Check(github: _ => new(HttpStatusCode.NotFound), hub: _ => new(HttpStatusCode.NotFound));
        Assert.Equal(UpdateCheckState.Unreachable, check.State);
    }

    [Fact]
    public async Task AnswerThatIsNotJson_IsUnreachable()
    {
        HostUpdateCheck check = await Check(github: _ => Json("<html>log in to the wifi</html>"), hub: _ => Json("<html>"));
        Assert.Equal(UpdateCheckState.Unreachable, check.State);
    }

    [Fact]
    public async Task CallerCancels_Throws()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        using var http = new HttpClient(new Wire(_ => new(HttpStatusCode.OK), _ => new(HttpStatusCode.OK)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ServerUpdater.CheckAsync(Hub, cts.Token, http));
    }

    private static async Task<HostUpdateCheck> Check(Func<HttpRequestMessage, HttpResponseMessage> github, Func<HttpRequestMessage, HttpResponseMessage> hub, string? page = null)
    {
        using var http = new HttpClient(new Wire(github, hub, page));
        return await ServerUpdater.CheckAsync(Hub, CancellationToken.None, http);
    }

    private static HttpResponseMessage Json(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "application/json") };

    private static string GitHubRelease(string tag) => $$"""
        { "tag_name": "{{tag}}", "html_url": "https://github.example/r", "body": "notes",
          "assets": [ { "name": "ScarlettServer-{{tag}}-win-x64.zip", "browser_download_url": "https://github.example/z", "size": 10, "digest": "sha256:{{Sha}}" } ] }
        """;

    private static string HubRelease(string tag) => $$"""
        { "tag": "{{tag}}", "htmlUrl": "https://hub.example/r", "body": "notes",
          "assets": [ { "name": "ScarlettServer-{{tag}}-win-x64.zip", "url": "https://hub.example/z", "size": 10, "sha256": "{{Sha}}" } ] }
        """;

    private sealed class Wire(Func<HttpRequestMessage, HttpResponseMessage> github, Func<HttpRequestMessage, HttpResponseMessage> hub, string? page = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(request.RequestUri!.Host switch
            {
                "api.github.com" => github(request),
                "github.com" => Page(request.RequestUri.AbsolutePath),
                _ => hub(request),
            });
        }

        /// <summary>The real page answers with a jump to /releases/tag/(version), and HttpClient follows it.</summary>
        private HttpResponseMessage Page(string path)
        {
            if (page is null) return new(HttpStatusCode.NotFound);
            if (path.EndsWith("/SHA256SUMS.txt", StringComparison.Ordinal))
                return new(HttpStatusCode.OK) { Content = new StringContent($"{Sha}  ScarlettServer-{page}-win-x64.zip\n") };
            return new(HttpStatusCode.OK) { RequestMessage = new(HttpMethod.Head, $"https://github.com/JAlquezar/ScarlettServer/releases/tag/{page}") };
        }
    }
}
