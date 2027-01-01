using Xunit;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Tests;

public sealed class Snet2ReliableWindowTests
{
    /// <summary>An acknowledgement covers 32 messages. Losing several in a row must not leave older ones pending for ever.</summary>
    [Fact]
    public void LosingManyAcks_NeverBlocksTheLane()
    {
        var tx = new Snet2ReliableChannel();
        var rx = new Snet2ReliableChannel();
        for (int i = 0; i < 200; i++) tx.EnqueueSend(1, [(byte)i]);

        long now = 1000;
        var got = new List<byte>();
        for (int step = 0; step < 400 && (got.Count < 200 || tx.PollOutgoingFrames(now, 1).Count > 0); step++)
        {
            now += 50;
            bool ackLost = step < 12;
            foreach (Snet2Tlv frame in tx.PollOutgoingFrames(now))
            {
                got.AddRange(rx.OnIncomingFrame(frame.Payload, out Snet2Tlv ack).Select(d => d.Payload[0]));
                if (!ackLost) tx.OnIncomingAck(ack.Payload, now);
            }
        }
        Assert.Equal(Enumerable.Range(0, 200).Select(i => (byte)i), got);
        Assert.Empty(tx.PollOutgoingFrames(now + 60_000));
    }

    /// <summary>The seconds at which a lane sends again a message that nobody confirms.</summary>
    private static List<long> Retries(Snet2ReliableChannel lane, long until)
    {
        var at = new List<long>();
        for (long now = 1000; now <= 1000 + until; now += 5)
            if (lane.PollOutgoingFrames(now).Any(f => BitConverter.ToUInt32(f.Payload, 1) == 1)) at.Add(now - 1000);
        return at;
    }

    /// <summary>With little on its way there is no jam to avoid: two or three losses in a row must not become seconds.</summary>
    [Fact]
    public void FewMessages_AreTriedAgainAtASteadyPace_AndManyMakeWay()
    {
        var few = new Snet2ReliableChannel();
        few.EnqueueSend(1, [1]);
        int rto = few.CurrentRtoMs;
        List<long> steady = Retries(few, rto * 12);
        Assert.Equal([0, rto, rto * 2, rto * 3, rto * 4], steady.Take(5));
        Assert.True(steady[6] - steady[5] > rto, "it slows down when nobody answers");

        var many = new Snet2ReliableChannel();
        for (int i = 0; i < 32; i++) many.EnqueueSend(1, [1]);
        List<long> growing = Retries(many, rto * 12);
        Assert.True(growing[3] - growing[2] > growing[2] - growing[1]);
    }

    [Fact]
    public void WhenLaterOnesArrive_TheMissingOneGoesAgainAtOnce_AndOnlyOnce()
    {
        var tx = new Snet2ReliableChannel();
        var rx = new Snet2ReliableChannel();
        for (int i = 0; i < 4; i++) tx.EnqueueSend(1, [(byte)i]);
        List<Snet2Tlv> sent = tx.PollOutgoingFrames(1000);
        long soon = 1000 + (long)tx.SrttMs + 1;
        Assert.True(soon < 1000 + tx.CurrentRtoMs);

        foreach (Snet2Tlv f in sent.Skip(1).Take(2)) { Assert.Empty(rx.OnIncomingFrame(f.Payload, out Snet2Tlv ack)); tx.OnIncomingAck(ack.Payload, soon); }
        Assert.Empty(tx.PollOutgoingFrames(soon));  // two may be only out of order

        rx.OnIncomingFrame(sent[3].Payload, out Snet2Tlv third);
        tx.OnIncomingAck(third.Payload, soon);
        Snet2Tlv again = Assert.Single(tx.PollOutgoingFrames(soon));
        tx.OnIncomingAck(third.Payload, soon + 5);
        Assert.Empty(tx.PollOutgoingFrames(soon + 5));
        Assert.Equal([0, 1, 2, 3], rx.OnIncomingFrame(again.Payload, out _).Select(d => (int)d.Payload[0]));
    }

    /// <summary>How long each message takes to get there, in order, and how many times each one was sent, in a line that loses.</summary>
    private static (long Half, long Slow, double Times) Trip(int lossPermille, int delayMs, bool told, int bytes = 40)
    {
        var random = new Random(7);
        var tx = new Snet2ReliableChannel();
        var rx = new Snet2ReliableChannel();
        var way = new PriorityQueue<(bool Ack, byte[] Data), long>();
        var took = new List<long>();
        var at = new Dictionary<int, long>();
        int sent = 0, frames = 0;
        void Go(bool ack, byte[] data, long now) { if (random.Next(1000) >= lossPermille) way.Enqueue((ack, data), now + delayMs + random.Next(30)); }
        for (long now = 1000; took.Count < 3000 && now < 2_000_000; now += 10)
        {
            if (now % 200 == 0 && sent < 3000) { byte[] data = new byte[bytes]; BitConverter.TryWriteBytes(data, sent); at[sent++] = now; tx.EnqueueSend(1, data); }
            if (told && now % 1000 == 0) tx.NoteLoss(lossPermille, now);
            foreach (Snet2Tlv f in tx.PollOutgoingFrames(now)) { frames++; Go(false, f.Payload, now); }
            while (way.TryPeek(out var next, out long when) && when <= now)
            {
                way.Dequeue();
                if (next.Ack) { tx.OnIncomingAck(next.Data, now); continue; }
                List<(byte Tag, byte[] Payload)> got = rx.OnIncomingFrame(next.Data, out Snet2Tlv ack);
                took.AddRange(got.Select(g => now - at[BitConverter.ToInt32(g.Payload)]));
                Go(true, ack.Payload, now);
            }
        }
        Assert.Equal(3000, took.Count);
        took.Sort();
        return (took[1500], took[2970], frames / 3000.0);
    }

    /// <summary>One of each hundred took 660 ms in the first line, and 1680 in the second: a shot that lands when nobody remembers it.</summary>
    [Theory]
    [InlineData(100, 100)]
    [InlineData(200, 150)]
    public void InALineThatLoses_AMessageDoesNotWaitAWholeTripForEachLoss(int lossPermille, int delayMs)
    {
        (long half, long slow, double times) = Trip(lossPermille, delayMs, told: true);
        Assert.True(half < delayMs + 60 && slow < delayMs + 450, $"half in {half} ms, one of each hundred in {slow} ms, sent {times:0.00} times");
        Assert.True(times < 3.6, $"sent {times:0.00} times");
    }

    [Fact]
    public void WithoutLosses_OrBig_AMessageGoesOnce()
    {
        Assert.InRange(Trip(0, 100, told: true).Times, 1, 1.01);
        Assert.InRange(Trip(200, 100, told: true, bytes: 600).Times, 1.2, 1.9);
    }

    [Fact]
    public void Unbounded_SendsUpTo64_LikeBeforeTheRegistry()
    {
        int Sent(bool bounded)
        {
            var lane = new Snet2ReliableChannel { Bounded = bounded };
            for (int i = 0; i < 100; i++) lane.EnqueueSend(0x20, [1]);
            return Enumerable.Range(0, 10).Sum(_ => lane.PollOutgoingFrames(1000, 16).Count);
        }
        Assert.Equal(64, Sent(bounded: false));
        Assert.Equal(32, Sent(bounded: true));
    }
}
