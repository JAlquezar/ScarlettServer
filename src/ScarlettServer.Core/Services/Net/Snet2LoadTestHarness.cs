using System.Net;

namespace ScarlettServer.Services.Net;

public sealed record Snet2StressReport(
    int ClientCount,
    int HandshakesOk,
    long EncryptedPacketsSent,
    long EncryptedPacketsDelivered,
    long MovementsRelayed,
    long MovementsDelivered,
    long ReplayDrops,
    long ParkedThrottleSkips,
    double MaxBackwardStepMeters,
    double MaxJumpMeters,
    int RubberBandViolations,
    int DiscontinuityViolations);

/// <summary>
/// Clean-room simulated SNET2 client (Ed25519 identity + X25519 FS + TOFU + ChaCha20-Poly1305 AEAD
/// + adaptive render clock + rubber-banding detector) and 16/32/60-client stress runner.
/// </summary>
public sealed class Snet2LoadTestHarness
{
    public sealed class SimClient
    {
        private readonly Snet2ClientSession _session;
        private readonly string _playerId;
        private readonly IPEndPoint _ep;
        private uint _moveSeq;
        private readonly Dictionary<string, (uint Seq, double X, double Y, double Z, double Vx, double Vy, long RxMs, bool Init, double RenderX, double RenderY)> _peers = new(StringComparer.Ordinal);

        public Snet2ReliableChannel Lane0 => _session.Lane0;
        public Snet2Caps NegotiatedCaps => _session.NegotiatedCaps;
        public Snet2SessionGrant Grant { get; }
        public int AssignedBucket { get; private set; }
        public bool IsConnected => _session.IsConnected;
        public string PlayerId => _playerId;
        public IPEndPoint EndPoint => _ep;
        public long PacketsSent { get; private set; }
        public long MovementsReceived { get; private set; }
        public double MaxBackwardMeters { get; private set; }
        public double MaxJumpMeters { get; private set; }
        public int RubberBandCount { get; private set; }
        public int DiscontinuityCount { get; private set; }
        public readonly List<Snet2VehicleDamageNode> ReceivedDamages = new();

        public SimClient(string playerId, int port)
        {
            _playerId = playerId;
            _ep = new IPEndPoint(IPAddress.Loopback, port);
            (byte[] seed, byte[] pub) = Snet2Ed25519.GenerateKeyPair();
            Grant = new Snet2SessionGrant($"tok-{playerId}", playerId, playerId, pub);
            _session = new Snet2ClientSession(playerId, Grant.Token, seed);
        }

        public byte[] BuildHello() => _session.BuildHello();

        public bool OnReceive(ReadOnlySpan<byte> raw, ImpairedUdpTransport net, IPEndPoint serverEp, long nowMs)
        {
            var replies = new List<byte[]>();
            List<Snet2Tlv> delivered = _session.OnDatagram(raw, nowMs, replies);
            foreach (byte[] reply in replies) net.Enqueue(_ep, serverEp, reply, nowMs);
            foreach (Snet2Tlv tlv in delivered) ProcessInner(tlv.Tag, tlv.Payload, nowMs);
            return delivered.Count > 0 || replies.Count > 0;
        }

        public void SendOrbitStep(ImpairedUdpTransport net, IPEndPoint serverEp, int clientIndex, long nowMs, double simTimeSec)
        {
            if (!IsConnected) return;
            double angle = simTimeSec * 0.25 + (clientIndex * 0.10);
            double r = 40.0 + (clientIndex % 5) * 4.0;
            double x = Math.Cos(angle) * r;
            double y = Math.Sin(angle) * r;
            double vx = -Math.Sin(angle) * r * 0.25;
            double vy = Math.Cos(angle) * r * 0.25;
            double hdg = Math.Atan2(-vx, vy);

            var mv = new Snet2MovementNode(
                _playerId, ++_moveSeq, x, y, 5.0, hdg, vx, vy, 0.0,
                MathF.Cos((float)(hdg * 0.5)), 0f, 0f, MathF.Sin((float)(hdg * 0.5)),
                -1, 0, 0, 0x072B3FF4UL, 0, 200, 0, 0, 0f, 0f, 0, AssignedBucket);
            SendEncrypted(net, serverEp, [new Snet2Tlv((byte)Snet2Tag.NodeMovement, Snet2NodeCodecs.EncodeMovement(mv))]);
        }

        public void StepAdaptiveInterpolation(long nowMs, double dtSec)
        {
            foreach (string id in _peers.Keys.ToList())
            {
                var st = _peers[id];
                if (!st.Init) continue;
                double lead = Math.Clamp((nowMs - st.RxMs) / 1000.0, 0.0, 0.14);
                double targetX = st.X + st.Vx * lead;
                double targetY = st.Y + st.Vy * lead;
                double alpha = 1.0 - Math.Exp(-dtSec * 14.0);
                double nextX = st.RenderX + (targetX - st.RenderX) * alpha;
                double nextY = st.RenderY + (targetY - st.RenderY) * alpha;

                double stepX = nextX - st.RenderX;
                double stepY = nextY - st.RenderY;
                double jump = Math.Sqrt(stepX * stepX + stepY * stepY);
                if (jump > MaxJumpMeters) MaxJumpMeters = jump;
                if (jump > 3.0) DiscontinuityCount++;

                double speed = Math.Sqrt(st.Vx * st.Vx + st.Vy * st.Vy);
                if (speed > 0.5)
                {
                    double forwardDot = (stepX * st.Vx + stepY * st.Vy) / speed;
                    if (forwardDot < 0)
                    {
                        double back = -forwardDot;
                        if (back > MaxBackwardMeters) MaxBackwardMeters = back;
                        if (back > 0.5) RubberBandCount++;
                    }
                }
                _peers[id] = st with { RenderX = nextX, RenderY = nextY };
            }
        }

        public void SendEncrypted(ImpairedUdpTransport net, IPEndPoint serverEp, IReadOnlyList<Snet2Tlv> tlvs)
        {
            if (!IsConnected) return;
            PacketsSent++;
            byte[] pkt = _session.Seal(tlvs);
            net.Enqueue(_ep, serverEp, pkt, 0);
        }

        private void ProcessInner(byte tag, ReadOnlySpan<byte> payload, long nowMs)
        {
            if (tag == (byte)Snet2Tag.NodeMovement && Snet2NodeCodecs.TryDecodeMovement(payload, out Snet2MovementNode mv))
            {
                MovementsReceived++;
                if (_peers.TryGetValue(mv.PlayerId, out var prev))
                {
                    if (mv.Sequence != 0 && prev.Seq != 0 && mv.Sequence <= prev.Seq) return;
                    _peers[mv.PlayerId] = prev with { Seq = mv.Sequence, X = mv.X, Y = mv.Y, Z = mv.Z, Vx = mv.VelX, Vy = mv.VelY, RxMs = nowMs };
                }
                else
                {
                    _peers[mv.PlayerId] = (mv.Sequence, mv.X, mv.Y, mv.Z, mv.VelX, mv.VelY, nowMs, true, mv.X, mv.Y);
                }
            }
            else if (tag == (byte)Snet2Tag.BucketAssign && Snet2NodeCodecs.TryDecodeBucketAssign(payload, out Snet2BucketAssign ba))
            {
                AssignedBucket = ba.BucketId;
            }
            else if (tag == (byte)Snet2Tag.NodeVehicleDamage && Snet2NodeCodecs.TryDecodeVehicleDamage(payload, out Snet2VehicleDamageNode vd))
            {
                ReceivedDamages.Add(vd);
            }
        }
    }

    private sealed class HarnessSink(ImpairedUdpTransport net, IPEndPoint srvEp, Func<long> nowFn) : ISnet2PacketSink
    {
        public void SendRaw(IPEndPoint remote, ReadOnlyMemory<byte> datagram) =>
            net.Enqueue(srvEp, remote, datagram.Span, nowFn());
    }

    public static Snet2StressReport RunStress(int clientCount, int tickCount = 60, ImpairedUdpProfile? profile = null)
    {
        long nowMs = 1000;
        var net = new ImpairedUdpTransport(profile ?? new ImpairedUdpProfile(BaseLatencyMs: 20, JitterMs: 12, LossRate: 0.03, ReorderRate: 0.04, DuplicateRate: 0.02));
        var srvEp = new IPEndPoint(IPAddress.Loopback, 27019);
        var sessions = new InMemorySessionAuthority();
        var server = new Snet2ServerTransport(new byte[32]) { Authority = sessions };
        var sink = new HarnessSink(net, srvEp, () => nowMs);
        DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
        var counts = new RelayCounts();

        var clients = Enumerable.Range(0, clientCount).Select(i => new SimClient($"p-{i:D2}", 40000 + i)).ToList();
        foreach (SimClient c in clients)
        {
            sessions.Grant(c.Grant.Token, c.PlayerId, c.PlayerId, c.Grant.SessionPublicKey);
            net.Enqueue(c.EndPoint, srvEp, c.BuildHello(), nowMs);
        }

        // Handshake ticks
        for (int t = 0; t < 20; t++)
        {
            nowMs += 40;
            PumpStep(net, server, sink, clients, srvEp, nowMs, nowUtc, counts);
            foreach (SimClient c in clients.Where(x => !x.IsConnected && t % 6 == 5))
                net.Enqueue(c.EndPoint, srvEp, c.BuildHello(), nowMs);
        }

        // Orbit simulation at 25 Hz (40 ms/tick)
        for (int t = 0; t < tickCount; t++)
        {
            nowMs += 40;
            nowUtc = nowUtc.AddMilliseconds(40);
            double simSec = t * 0.04;
            foreach (int idx in Enumerable.Range(0, clients.Count))
            {
                SimClient c = clients[idx];
                c.SendOrbitStep(net, srvEp, idx, nowMs, simSec);
            }
            PumpStep(net, server, sink, clients, srvEp, nowMs, nowUtc, counts);
            server.PumpMaintenance(sink, nowMs);
            foreach (SimClient c in clients)
                c.StepAdaptiveInterpolation(nowMs, 0.04);
        }
        // What is still on its way counts too.
        for (int t = 0; t < 10; t++) PumpStep(net, server, sink, clients, srvEp, nowMs += 40, nowUtc, counts);

        long totalSent = clients.Sum(c => c.PacketsSent);
        return new Snet2StressReport(
            clientCount,
            clients.Count(c => c.IsConnected),
            totalSent,
            counts.Accepted,
            counts.Relayed,
            clients.Sum(c => c.MovementsReceived),
            Interlocked.Read(ref server.ReplayRejected),
            server.Nodes.ParkedThrottleSkips,
            clients.Max(c => c.MaxBackwardMeters),
            clients.Max(c => c.MaxJumpMeters),
            clients.Sum(c => c.RubberBandCount),
            clients.Sum(c => c.DiscontinuityCount));
    }

    private sealed class RelayCounts
    {
        public long Accepted;
        public long Relayed;
    }

    private static void PumpStep(
        ImpairedUdpTransport net, Snet2ServerTransport srv, HarnessSink sink,
        List<SimClient> clients, IPEndPoint srvEp, long nowMs, DateTimeOffset nowUtc, RelayCounts counts)
    {
        foreach (QueuedDatagram d in net.DrainDue(srvEp, nowMs))
        {
            if (srv.TryHandlePacket(d.Source, d.Payload, sink, nowMs, nowUtc, out Snet2InboundDispatch? disp) && disp is not null)
            {
                foreach (Snet2Tlv tlv in disp.Payloads)
                {
                    if (tlv.Tag == (byte)Snet2Tag.NodeMovement && Snet2NodeCodecs.TryDecodeMovement(tlv.Payload, out Snet2MovementNode mv))
                    {
                        counts.Accepted++;
                        srv.Nodes.UpsertMovement(mv);
                        byte[] rawMv = Snet2NodeCodecs.EncodeMovement(mv);
                        foreach (Snet2ServerSession target in srv.GetAllSessions())
                        {
                            if (!string.Equals(target.PlayerId, mv.PlayerId, StringComparison.OrdinalIgnoreCase) && target.BucketId == disp.BucketId)
                            {
                                counts.Relayed++;
                                srv.SendToSession(target, sink, [new Snet2Tlv((byte)Snet2Tag.NodeMovement, rawMv)], nowMs, false);
                            }
                        }
                    }
                }
            }
        }
        foreach (SimClient c in clients)
        {
            foreach (QueuedDatagram d in net.DrainDue(c.EndPoint, nowMs))
                c.OnReceive(d.Payload, net, srvEp, nowMs);
        }
    }
}
