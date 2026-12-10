using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace ScarlettServer.Services;

/// <summary>
/// Built-in zero-NuGet 3D test player simulator for solo testing of ScarlettNet.asi multiplayer sync.
/// Joins as an online session, tracks the first active human player's coordinates, and emits 20 Hz UDP SYNC packets.
/// </summary>
public sealed class BotSimulatorService : IDisposable
{
    public const string DefaultBotPlayerId = "scarlett-bot-1";

    private readonly object _gate = new();
    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private double _orbitRadius = 3.8;
    private double _angularStep = 0.022;
    private string _modelHashHex = "0x0";
    private long _packetsSent;

    public bool IsRunning => _cts is { IsCancellationRequested: false };
    public string BotPlayerId { get; private set; } = DefaultBotPlayerId;
    public string BotName { get; private set; } = "ScarlettBot";
    public string FollowingPlayerId { get; private set; } = "";
    public string LastCoordsSummary { get; private set; } = "";
    public long PacketsSent => Interlocked.Read(ref _packetsSent);

    public void Start(
        ServerApiHost apiHost,
        ServerConfig config,
        string? customName = null,
        double orbitRadius = 3.8,
        double angularStep = 0.022,
        string? modelHashHex = null)
    {
        Stop(apiHost);

        lock (_gate)
        {
            BotPlayerId = DefaultBotPlayerId;
            string cleanName = string.IsNullOrWhiteSpace(customName) ? "ScarlettBot" : customName.Trim();
            cleanName = cleanName.Replace('|', '_').Replace('\r', ' ').Replace('\n', ' ');
            BotName = cleanName.Length > 28 ? cleanName[..28] : cleanName;
            _orbitRadius = Math.Clamp(orbitRadius, 2.0, 15.0);
            _angularStep = Math.Clamp(angularStep, 0.005, 0.08);
            _modelHashHex = string.IsNullOrWhiteSpace(modelHashHex) ? "0x0" : modelHashHex.Trim();
            FollowingPlayerId = "";
            LastCoordsSummary = "";
            Interlocked.Exchange(ref _packetsSent, 0);

            _cts = new CancellationTokenSource();
            CancellationToken ct = _cts.Token;
            _loopTask = Task.Run(() => RunLoopAsync(apiHost, config.RelayPort, ct), ct);
        }
    }

    public void Stop(ServerApiHost? apiHost = null)
    {
        CancellationTokenSource? cts;
        lock (_gate)
        {
            cts = _cts;
            _cts = null;
        }

        if (cts is not null)
        {
            cts.Cancel();
            cts.Dispose();
        }

        if (apiHost is not null)
        {
            apiHost.UnregisterInternalSession(BotPlayerId);
            apiHost.WorldSync.RemoveEntity(BotPlayerId);
        }

        FollowingPlayerId = "";
        LastCoordsSummary = "";
    }

    private async Task RunLoopAsync(ServerApiHost apiHost, int relayPort, CancellationToken ct)
    {
        string token = apiHost.RegisterInternalSession(BotPlayerId, BotName);
        using var udp = new UdpClient();
        udp.Connect("127.0.0.1", relayPort);

        byte[] helloBytes = Encoding.UTF8.GetBytes($"HELLO:{token}");
        try { await udp.SendAsync(helloBytes, helloBytes.Length); } catch { /* ignore */ }

        apiHost.EmitLog("INFO", "bot", $"Test bot '{BotName}' ({BotPlayerId}) activo -> UDP 127.0.0.1:{relayPort}");

        double angle = 0.0;
        long tick = 0;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (tick > 0 && tick % 200 == 0)
                {
                    await udp.SendAsync(helloBytes, helloBytes.Length);
                }

                (double anchorX, double anchorY, double anchorZ, string targetId) = ResolveAnchor(apiHost);
                FollowingPlayerId = targetId;

                angle += _angularStep;
                if (angle >= Math.PI * 2.0) angle -= Math.PI * 2.0;

                double radius = _orbitRadius;
                double x = anchorX + Math.Cos(angle) * radius;
                double y = anchorY + Math.Sin(angle) * radius;
                double z = anchorZ;

                // Tangent vector of circle walk: (-sin, cos), converted to RAGE 9 heading radians [0, 2*pi).
                double vx = -Math.Sin(angle);
                double vy = Math.Cos(angle);
                double headingRad = Math.Atan2(-vx, vy);
                if (headingRad < 0.0) headingRad += Math.PI * 2.0;

                string pkt = string.Format(
                    CultureInfo.InvariantCulture,
                    "SYNC:{0}|{1:0.00}|{2:0.00}|{3:0.00}|{4:0.00}|0x0|{5}|{6}",
                    BotPlayerId, x, y, z, headingRad, _modelHashHex, BotName);
                byte[] bytes = Encoding.UTF8.GetBytes(pkt);
                await udp.SendAsync(bytes, bytes.Length);

                LastCoordsSummary = string.Format(CultureInfo.InvariantCulture, "{0:0.0}, {1:0.0}, {2:0.0}", x, y, z);
                Interlocked.Increment(ref _packetsSent);
                tick++;

                await Task.Delay(50, ct);
            }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (Exception ex)
            {
                apiHost.EmitLog("WARN", "bot", $"Bot loop warning: {ex.Message}");
                try { await Task.Delay(250, ct); } catch (OperationCanceledException) { break; }
            }
        }

        apiHost.UnregisterInternalSession(BotPlayerId);
        apiHost.WorldSync.RemoveEntity(BotPlayerId);
        apiHost.EmitLog("INFO", "bot", $"Test bot '{BotName}' detenido.");
    }

    private static (double X, double Y, double Z, string TargetId) ResolveAnchor(ServerApiHost apiHost)
    {
        WorldStateSnapshot snap = apiHost.WorldSync.GetSnapshot();
        EntitySyncState? human = snap.Entities.FirstOrDefault(
            e => !e.PlayerId.StartsWith("scarlett-bot-", StringComparison.OrdinalIgnoreCase));
        if (human is not null)
        {
            return (human.X, human.Y, human.Z, human.PlayerId);
        }

        WaypointEntry? wp = apiHost.World.GetWaypoints().FirstOrDefault();
        if (wp is not null)
        {
            return (wp.X, wp.Y, wp.Z, wp.Name);
        }

        return (0.0, 0.0, 20.0, "origin");
    }

    public void Dispose() => Stop();
}
