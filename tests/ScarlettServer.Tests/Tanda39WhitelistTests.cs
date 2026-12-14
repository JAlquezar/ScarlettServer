using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class Tanda39WhitelistTests
{
    [Fact]
    public void WhitelistRequestService_PersistsAcrossRestartAndResolves()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-t39-wl-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string file = Path.Combine(tmp, "whitelist_requests.json");

        try
        {
            var svc1 = new WhitelistRequestService(file);
            WhitelistRequestRecord entry1 = svc1.SubmitRequest("p-req-1", "Valkyrie", "Roleplay test", "abcd1234");
            Assert.Equal("pending", entry1.Status);

            // Duplicate pending updates idempotently keeping same request id
            WhitelistRequestRecord entryDup = svc1.SubmitRequest("p-req-1", "Valkyrie", "Second try", "abcd1234");
            Assert.Equal(entry1.Id, entryDup.Id);

            // Reload from disk
            var svc2 = new WhitelistRequestService(file);
            WhitelistRequestRecord? loaded = svc2.GetLatestForPlayer("p-req-1");
            Assert.NotNull(loaded);
            Assert.Equal(entry1.Id, loaded!.Id);

            WhitelistRequestRecord? resolved = svc2.Resolve(entry1.Id, approve: true, "Admin", "Welcome aboard");
            Assert.NotNull(resolved);
            Assert.Equal("approved", resolved!.Status);

            var svc3 = new WhitelistRequestService(file);
            Assert.Equal("approved", svc3.GetLatestForPlayer("p-req-1")!.Status);
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task WhitelistHttpWorkflow_RequestAdminApproveAndJoin_Succeeds()
    {
        string tmp = Path.Combine(Path.GetTempPath(), $"srv-t39-wl-http-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        string cfgPath = Path.Combine(tmp, "server-config.json");
        int httpPort = GetFreeTcpPort();

        var cfg = new ServerConfig
        {
            InfoPort = httpPort,
            RelayPort = GetFreeUdpPort(),
            AdminApiKey = "t39-admin-secret",
            EnableWhitelist = true,
            EnableMasterDirectory = false,
            AutoBackupEnabled = false,
        };
        ServerConfigStore.Save(cfg, cfgPath);

        using var host = new ServerApiHost(cfgPath);
        host.Start(cfg);
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://localhost:{httpPort}") };

            // 1. Join denied when not whitelisted (403)
            using HttpResponseMessage joinDenied = await http.PostAsJsonAsync("/api/join", new
            {
                playerId = "p-applicant-1",
                playerName = "LuciaCandidate",
                installedModIds = Array.Empty<string>(),
            });
            Assert.Equal(HttpStatusCode.Forbidden, joinDenied.StatusCode);

            // 2. Submit whitelist request
            using HttpResponseMessage reqRes = await http.PostAsJsonAsync("/api/whitelist/request", new
            {
                playerId = "p-applicant-1",
                playerName = "LuciaCandidate",
                note = "Co-op RP",
                publicKeyHex = "deadbeef",
            });
            Assert.Equal(HttpStatusCode.OK, reqRes.StatusCode);
            using JsonDocument reqDoc = JsonDocument.Parse(await reqRes.Content.ReadAsStringAsync());
            Assert.Equal("pending", reqDoc.RootElement.GetProperty("status").GetString());
            string requestId = reqDoc.RootElement.GetProperty("request").GetProperty("id").GetString()!;

            // 3. Status check reflects pending
            using JsonDocument statusDoc = JsonDocument.Parse(await http.GetStringAsync("/api/whitelist/status?playerId=p-applicant-1"));
            Assert.False(statusDoc.RootElement.GetProperty("whitelisted").GetBoolean());
            Assert.Equal("pending", statusDoc.RootElement.GetProperty("status").GetString());

            // 4. Admin routes enforce X-Admin-Key
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/admin/whitelist/requests")).StatusCode);

            using var adminListReq = new HttpRequestMessage(HttpMethod.Get, "/api/admin/whitelist/requests?status=pending");
            adminListReq.Headers.Add("X-Admin-Key", "t39-admin-secret");
            using HttpResponseMessage adminListRes = await http.SendAsync(adminListReq);
            Assert.Equal(HttpStatusCode.OK, adminListRes.StatusCode);

            // 5. Admin approves request -> automatically whitelists player
            using var resolveReq = new HttpRequestMessage(HttpMethod.Post, "/api/admin/whitelist/requests/resolve")
            {
                Content = JsonContent.Create(new { id = requestId, approve = true, actor = "Admin", reason = "Verified applicant" }),
            };
            resolveReq.Headers.Add("X-Admin-Key", "t39-admin-secret");
            using HttpResponseMessage resolveRes = await http.SendAsync(resolveReq);
            Assert.Equal(HttpStatusCode.OK, resolveRes.StatusCode);
            Assert.True(host.Access.IsWhitelisted("p-applicant-1"));

            // 6. Player can now join!
            using HttpResponseMessage joinAllowed = await http.PostAsJsonAsync("/api/join", new
            {
                playerId = "p-applicant-1",
                playerName = "LuciaCandidate",
                installedModIds = Array.Empty<string>(),
            });
            Assert.Equal(HttpStatusCode.OK, joinAllowed.StatusCode);
        }
        finally
        {
            host.Stop();
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    private static int GetFreeTcpPort()
    {
        using var sock = new TcpListener(IPAddress.Loopback, 0);
        sock.Start();
        return ((IPEndPoint)sock.LocalEndpoint).Port;
    }

    private static int GetFreeUdpPort()
    {
        using var sock = new UdpClient(0);
        return ((IPEndPoint)sock.Client.LocalEndPoint!).Port;
    }
}
