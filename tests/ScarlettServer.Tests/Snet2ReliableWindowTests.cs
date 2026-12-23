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
