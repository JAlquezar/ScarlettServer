using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace ScarlettServer.Services;

public sealed record RconExecutionResult(bool Ok, string Command, IReadOnlyList<string> OutputLines);

/// <summary>
/// Clean-room HTTP and optional TCP RCON command runner with constant-time auth
/// and per-IP brute-force lockout (5 failures -> 60s block).
/// </summary>
public sealed class RconService : IDisposable
{
    public const int MaxAuthFailures = 5;
    public const int LockoutSeconds = 60;

    private sealed class AuthFailureBucket
    {
        public int Count;
        public DateTimeOffset BlockedUntilUtc = DateTimeOffset.MinValue;
    }

    private readonly ConcurrentDictionary<string, AuthFailureBucket> _authFailures = new(StringComparer.Ordinal);
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;

    public bool IsListening => _listener is not null;
    public int ListeningPort { get; private set; }

    public RconExecutionResult ExecuteCommand(
        string rawCommand,
        ServerApiHost apiHost,
        ServerConfig config,
        string? configPath = null,
        string actor = "RCON",
        Action? onUiRefresh = null)
    {
        string cmd = (rawCommand ?? "").Trim();
        if (string.IsNullOrWhiteSpace(cmd))
            return new RconExecutionResult(false, "", ["Empty command."]);

        if (!cmd.StartsWith('/'))
            cmd = "/" + cmd;

        var captured = new List<string>();
        void OnLog(string line)
        {
            lock (captured) captured.Add(line);
        }

        apiHost.Log += OnLog;
        try
        {
            bool handled = ConsoleCommandProcessor.TryExecute(cmd, apiHost, config, configPath, onUiRefresh);
            apiHost.Logs.WriteAudit(actor, "rcon", "*", cmd);
            return new RconExecutionResult(handled, cmd, captured);
        }
        finally
        {
            apiHost.Log -= OnLog;
        }
    }

    public void StartTcp(ServerApiHost apiHost, ServerConfig config, string? configPath = null)
    {
        StopTcp();
        if (!config.RconEnabled || string.IsNullOrWhiteSpace(config.RconPassword))
            return;

        IPAddress bindIp = IPAddress.TryParse(config.RconBindAddress, out IPAddress? parsed)
            ? parsed
            : IPAddress.Loopback;

        _listener = new TcpListener(bindIp, config.RconPort);
        _listener.Start();
        ListeningPort = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _cts = new CancellationTokenSource();
        _ = AcceptLoopAsync(_listener, apiHost, config, configPath, _cts.Token);
        apiHost.EmitLog("INFO", "rcon", $"TCP RCON listening on {bindIp}:{ListeningPort}");
    }

    public void StopTcp()
    {
        _cts?.Cancel();
        try { _listener?.Stop(); } catch { /* closing */ }
        _listener = null;
        _cts?.Dispose();
        _cts = null;
        ListeningPort = 0;
    }

    private async Task AcceptLoopAsync(
        TcpListener listener,
        ServerApiHost apiHost,
        ServerConfig config,
        string? configPath,
        CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(ct); }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch { continue; }

            _ = Task.Run(() => HandleClientAsync(client, apiHost, config, configPath, ct), ct);
        }
    }

    private async Task HandleClientAsync(
        TcpClient client,
        ServerApiHost apiHost,
        ServerConfig config,
        string? configPath,
        CancellationToken ct)
    {
        using (client)
        {
            string remoteIp = (client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "unknown";
            using NetworkStream stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            await using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };

            await writer.WriteLineAsync("SCARLETT RCON v2.1.0 - SEND: AUTH <password>");
            bool authed = false;

            while (!ct.IsCancellationRequested && client.Connected)
            {
                string? line = await reader.ReadLineAsync(ct);
                if (line is null) break;
                string trimmed = line.Trim();
                if (trimmed.Length == 0) continue;

                if (trimmed.Equals("QUIT", StringComparison.OrdinalIgnoreCase) ||
                    trimmed.Equals("EXIT", StringComparison.OrdinalIgnoreCase))
                {
                    await writer.WriteLineAsync("BYE");
                    break;
                }

                if (!authed)
                {
                    if (IsIpLocked(remoteIp))
                    {
                        await writer.WriteLineAsync("ERR LOCKED");
                        break;
                    }

                    if (trimmed.StartsWith("AUTH ", StringComparison.OrdinalIgnoreCase))
                    {
                        string supplied = trimmed[5..];
                        if (ConstantTimeEquals(config.RconPassword, supplied))
                        {
                            _authFailures.TryRemove(remoteIp, out _);
                            authed = true;
                            await writer.WriteLineAsync("OK AUTHENTICATED");
                            continue;
                        }
                    }

                    bool lockedNow = RecordAuthFailure(remoteIp);
                    await writer.WriteLineAsync(lockedNow ? "ERR LOCKED" : "ERR AUTH_FAILED");
                    if (lockedNow) break;
                    continue;
                }

                RconExecutionResult res = ExecuteCommand(trimmed, apiHost, config, configPath, $"RCON:{remoteIp}");
                foreach (string outLine in res.OutputLines)
                    await writer.WriteLineAsync(outLine);
                await writer.WriteLineAsync(res.Ok ? "OK END" : "ERR UNKNOWN_COMMAND");
            }
        }
    }

    public bool IsIpLocked(string ip)
    {
        if (!_authFailures.TryGetValue(ip, out AuthFailureBucket? b)) return false;
        lock (b)
        {
            if (b.BlockedUntilUtc > DateTimeOffset.UtcNow) return true;
            if (b.BlockedUntilUtc != DateTimeOffset.MinValue) { b.BlockedUntilUtc = DateTimeOffset.MinValue; b.Count = 0; }
            return false;
        }
    }

    private bool RecordAuthFailure(string ip)
    {
        AuthFailureBucket b = _authFailures.GetOrAdd(ip, _ => new AuthFailureBucket());
        lock (b)
        {
            b.Count++;
            if (b.Count >= MaxAuthFailures)
            {
                b.BlockedUntilUtc = DateTimeOffset.UtcNow.AddSeconds(LockoutSeconds);
                return true;
            }
            return false;
        }
    }

    private static bool ConstantTimeEquals(string expected, string supplied) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(supplied));

    public void Dispose() => StopTcp();
}
