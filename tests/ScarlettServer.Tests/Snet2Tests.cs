using System.Net;
using System.Security.Cryptography;
using System.Text;
using ScarlettServer.Services.Net;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class Snet2Tests
{
    [Fact]
    public void Snet2Crypto_Rfc7748_X25519_OfficialTestVector()
    {
        // RFC 7748 Section 5.2 scalar * u-coordinate test vector #1
        byte[] scalar = Convert.FromHexString("a546e36bf0527c9d3b16154b82465edd62144c0ac1fc5a18506a2244ba449ac4");
        byte[] uCoord = Convert.FromHexString("e6db6867583030db3594c1a424b15f7c726624ec26b3353b10a903a6d0ab1c4c");
        byte[] expected = Convert.FromHexString("c3da55379de9c6908e94ea4df28d084f32eccf03491c71f754b4075577a28552");

        byte[] actual = Snet2Field25519.X25519ScalarMult(scalar, uCoord);
        Assert.Equal(expected, actual);

        // RFC 7748 Section 6.1 Diffie-Hellman shared secret check
        byte[] alicePriv = Convert.FromHexString("77076d0a7318a57d3c16c17251b26645df4c2f87ebc0992ab177fba51db92c2a");
        byte[] alicePubExp = Convert.FromHexString("8520f0098930a754748b7ddcb43ef75a0dbf3a0d26381af4eba4a98eaa9b4e6a");
        byte[] bobPriv = Convert.FromHexString("5dab087e624a8a4b79e17f8b83800ee66f3bb1292618b6fd1c2f8b27ff88e0eb");
        byte[] bobPubExp = Convert.FromHexString("de9edb7d7b7dc1b4d35b61c2ece435373f8343c85b78674dadfc7e146f882b4f");
        byte[] sharedExp = Convert.FromHexString("4a5d9d5ba4ce2de1728e3bf480350f25e07e21c947d19e3376f09b3c1e161742");

        Assert.Equal(alicePubExp, Snet2Field25519.X25519GetPublicKey(alicePriv));
        Assert.Equal(bobPubExp, Snet2Field25519.X25519GetPublicKey(bobPriv));
        Assert.Equal(sharedExp, Snet2Field25519.X25519ScalarMult(alicePriv, bobPubExp));
        Assert.Equal(sharedExp, Snet2Field25519.X25519ScalarMult(bobPriv, alicePubExp));
    }

    [Fact]
    public void Snet2Crypto_Rfc8032_Ed25519_OfficialTestVectors_1_2_3_AndTamperReject()
    {
        // TEST 1: empty message
        byte[] seed1 = Convert.FromHexString("9d61b19deffd5a60ba844af492ec2cc44449c5697b326919703bac031cae7f60");
        byte[] pub1Exp = Convert.FromHexString("d75a980182b10ab7d54bfed3c964073a0ee172f3daa62325af021a68f707511a");
        byte[] sig1Exp = Convert.FromHexString("e5564300c360ac729086e2cc806e828a84877f1eb8e5d974d873e065224901555fb8821590a33bacc61e39701cf9b46bd25bf5f0595bbe24655141438e7a100b");
        Assert.Equal(pub1Exp, Snet2Ed25519.GetPublicKey(seed1));
        byte[] sig1 = Snet2Ed25519.Sign(seed1, ReadOnlySpan<byte>.Empty);
        Assert.Equal(sig1Exp, sig1);
        Assert.True(Snet2Ed25519.Verify(pub1Exp, ReadOnlySpan<byte>.Empty, sig1));

        // TEST 2: 1-byte message 0x72
        byte[] seed2 = Convert.FromHexString("4ccd089b28ff96da9db6c346ec114e0f5b8a319f35aba624da8cf6ed4fb8a6fb");
        byte[] pub2Exp = Convert.FromHexString("3d4017c3e843895a92b70aa74d1b7ebc9c982ccf2ec4968cc0cd55f12af4660c");
        byte[] sig2Exp = Convert.FromHexString("92a009a9f0d4cab8720e820b5f642540a2b27b5416503f8fb3762223ebdb69da085ac1e43e15996e458f3613d0f11d8c387b2eaeb4302aeeb00d291612bb0c00");
        byte[] sig2 = Snet2Ed25519.Sign(seed2, [0x72]);
        Assert.Equal(pub2Exp, Snet2Ed25519.GetPublicKey(seed2));
        Assert.Equal(sig2Exp, sig2);
        Assert.True(Snet2Ed25519.Verify(pub2Exp, [0x72], sig2));
        Assert.False(Snet2Ed25519.Verify(pub2Exp, [0x73], sig2));

        // TEST 3: 2-byte message 0xaf82
        byte[] seed3 = Convert.FromHexString("c5aa8df43f9f837bedb7442f31dcb7b166d38535076f094b85ce3a2e0b4458f7");
        byte[] pub3Exp = Convert.FromHexString("fc51cd8e6218a1a38da47ed00230f0580816ed13ba3303ac5deb911548908025");
        byte[] sig3Exp = Convert.FromHexString("6291d657deec24024827e69c3abe01a30ce548a284743a445e3680d7db5ac3ac18ff9b538d16f290ae67f760984dc6594a7c15e9716ed28dc027beceea1ec40a");
        byte[] sig3 = Snet2Ed25519.Sign(seed3, [0xaf, 0x82]);
        Assert.Equal(pub3Exp, Snet2Ed25519.GetPublicKey(seed3));
        Assert.Equal(sig3Exp, sig3);
        Assert.True(Snet2Ed25519.Verify(pub3Exp, [0xaf, 0x82], sig3));

        sig3[10] ^= 0x01;
        Assert.False(Snet2Ed25519.Verify(pub3Exp, [0xaf, 0x82], sig3));
    }

    [Fact]
    public void Snet2Crypto_Rfc8439_ChaCha20Poly1305_OfficialTestVector_AndTamperReject()
    {
        // RFC 8439 Section 2.8.2 test vector
        byte[] key = Convert.FromHexString("808182838485868788898a8b8c8d8e8f909192939495969798999a9b9c9d9e9f");
        byte[] nonce = Convert.FromHexString("070000004041424344454647");
        byte[] aad = Convert.FromHexString("50515253c0c1c2c3c4c5c6c7");
        byte[] pt = Encoding.ASCII.GetBytes("Ladies and Gentlemen of the class of '99: If I could offer you only one tip for the future, sunscreen would be it.");
        byte[] expectedCtAndTag = Convert.FromHexString(
            "d31a8d34648e60db7b86afbc53ef7ec2a4aded51296e08fea9e2b5a736ee62d6" +
            "3dbea45e8ca9671282fafb69da92728b1a71de0a9e060b2905d6a5b67ecd3b36" +
            "92ddbd7f2d778b8c9803aee328091b58fab324e4fad675945585808b4831d7bc" +
            "3ff4def08e4b7a9de576d26586cec64b6116" +
            "1ae10b594f09e26a7e902ecbd0600691");

        byte[] actual = Snet2Aead.Seal(key, nonce, aad, pt);
        Assert.Equal(expectedCtAndTag, actual);

        Assert.True(Snet2Aead.TryOpen(key, nonce, aad, actual, out byte[] decoded));
        Assert.Equal(pt, decoded);

        actual[^1] ^= 0x80;
        Assert.False(Snet2Aead.TryOpen(key, nonce, aad, actual, out _));
    }

    [Fact]
    public void Snet2AntiReplayWindow256_OutOfOrderDuplicateAndTooOld()
    {
        var win = new AntiReplayWindow256();
        Assert.True(win.CanAccept(1)); win.RecordAccepted(1);
        Assert.True(win.CanAccept(10)); win.RecordAccepted(10);
        Assert.True(win.CanAccept(5)); win.RecordAccepted(5);
        Assert.False(win.CanAccept(10));
        Assert.False(win.CanAccept(5));

        Assert.True(win.CanAccept(300)); win.RecordAccepted(300);
        Assert.False(win.CanAccept(44));  // diff == 256 -> outside 256 window
        Assert.True(win.CanAccept(45));   // diff == 255 -> oldest valid slot
        win.RecordAccepted(45);
        Assert.False(win.CanAccept(45));
    }

    [Fact]
    public void Snet2Wire_GoldenVectors_SmallestThreeAndTolerantDecoding()
    {
        Span<byte> q5 = stackalloc byte[5];
        Snet2Wire.PackQuat40(0.70710678f, 0f, 0.5f, 0.5f, q5);
        (float w, float x, float y, float z) = Snet2Wire.UnpackQuat40(q5);
        Assert.InRange(Math.Abs(w - 0.70710678f), 0f, 0.002f);
        Assert.InRange(Math.Abs(x), 0f, 0.002f);
        Assert.InRange(Math.Abs(y - 0.5f), 0f, 0.002f);
        Assert.InRange(Math.Abs(z - 0.5f), 0f, 0.002f);

        var mv = new Snet2MovementNode(
            "pA", 42, -822.125, -676.250, 82.5, 1.5, 10.5, -2.25, 0.5,
            1f, 0f, 0f, 0f, 0, 0x5EED0001u, 0x1122334455667788UL, 0x072B3FF4UL,
            0x1B06D571u, 200, 50, 3u, -0.25f, 12.34f, 5u, 2);
        byte[] encMv = Snet2NodeCodecs.EncodeMovement(mv);
        Assert.Equal("0270412a0000009374f3ff66aef5ff444201001e3d1a041fff3200002000022000000100ed5e8877665544332211f43f2b070000000071d5061bc8000000320000000300000000e0d2040500000002000000", Convert.ToHexString(encMv).ToLowerInvariant());
        byte[] mvWithTrailingExtra = [.. encMv, 0xDE, 0xAD, 0xBE, 0xEF];
        Assert.True(Snet2NodeCodecs.TryDecodeMovement(mvWithTrailingExtra, out Snet2MovementNode decMv));
        Assert.Equal("pA", decMv.PlayerId);
        Assert.Equal(42u, decMv.Sequence);
        Assert.InRange(Math.Abs(decMv.X - (-822.125)), 0, 0.002);
        Assert.Equal(0x5EED0001u, decMv.VehNetId);
        Assert.Equal(2, decMv.BucketId);

        var richMv = new Snet2MovementNode(
            "pA", 99, 12.5, -7.25, 3.75, 1.25, 4.5, -1.5, 0.25,
            1f, 0f, 0f, 0f, 1, 0x5EED0042u, 0x1234567890UL, 0xABCDEFUL,
            0x1D073A89u, 173, 64, 7u, -0.45f, 18.5f, 7u, 0,
            "Jorge", 3, true, 4.5f, -2.25f, 71.5f, true, 42.5f, -18.5f, 5.5f);
        byte[] richEnc = [.. Snet2NodeCodecs.EncodeMovement(richMv), 0xFF, 0xEE];
        Assert.True(Snet2NodeCodecs.TryDecodeMovement(richEnc, out Snet2MovementNode richDec));
        Assert.Equal("Jorge", richDec.DisplayName);
        Assert.Equal((byte)3, richDec.WantedLevel);
        Assert.True(richDec.HasRot3);
        Assert.InRange(Math.Abs(richDec.RotPitch - 4.5f), 0f, 0.02f);
        Assert.InRange(Math.Abs(richDec.RotRoll - (-2.25f)), 0f, 0.02f);
        Assert.InRange(Math.Abs(richDec.RotYaw - 71.5f), 0f, 0.02f);
        Assert.True(richDec.HasAimTarget);
        Assert.InRange(Math.Abs(richDec.AimX - 42.5f), 0f, 0.01f);
        Assert.InRange(Math.Abs(richDec.AimY - (-18.5f)), 0f, 0.01f);
        Assert.InRange(Math.Abs(richDec.AimZ - 5.5f), 0f, 0.01f);

        // Golden ClientHello header vector (exact prefix)
        byte[] nonce = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();
        byte[] hello = Snet2Wire.BuildClientHello(3, 3, nonce, "v2");
        Assert.Equal("5332010303000300000102030405060708090a0b0c0d0e0f027632", Convert.ToHexString(hello).ToLowerInvariant());

        // Unknown TLV skipping test
        byte[] tlvStream = [0xFE, 0x03, 0x00, 0x01, 0x02, 0x03, (byte)Snet2Tag.BucketAssign, 0x05, 0x00, 0x07, 0x00, 0x00, 0x00, 0x00];
        var tlvs = Snet2Wire.ParseTlvs(tlvStream);
        Assert.Equal(2, tlvs.Count);
        Assert.Equal((byte)Snet2Tag.BucketAssign, tlvs[1].Tag);
        Assert.True(Snet2NodeCodecs.TryDecodeBucketAssign(tlvs[1].Payload, out Snet2BucketAssign ba));
        Assert.Equal(7, ba.BucketId);
    }

    [Fact]
    public void Snet2ReliableChannel_DegradedLossReorder_DeliversInOrderAndSkipsUnknownTags()
    {
        var sender = new Snet2ReliableChannel(0);
        var receiver = new Snet2ReliableChannel(0);

        sender.EnqueueSend((byte)Snet2Tag.NodeAppearance, [1, 2]);
        sender.EnqueueSend(0xFE, [0xAA, 0xBB]); // Unknown future tag -> must still ACK & keep lane moving
        sender.EnqueueSend((byte)Snet2Tag.BucketAssign, [9, 9]);

        List<Snet2Tlv> frames = sender.PollOutgoingFrames(1000, 10);
        Assert.Equal(3, frames.Count);

        // Deliver #3 first, then #2, then drop #1 initially and retransmit after RTO
        Assert.Empty(receiver.OnIncomingFrame(frames[2].Payload, out _));
        Assert.Empty(receiver.OnIncomingFrame(frames[1].Payload, out _));

        List<Snet2Tlv> retrans = sender.PollOutgoingFrames(1500, 10);
        Assert.Equal(3, retrans.Count);

        var delivered = receiver.OnIncomingFrame(retrans[0].Payload, out Snet2Tlv ack);
        Assert.Equal(3, delivered.Count);
        Assert.Equal((byte)Snet2Tag.NodeAppearance, delivered[0].Tag);
        Assert.Equal((byte)0xFE, delivered[1].Tag);
        Assert.Equal((byte)Snet2Tag.BucketAssign, delivered[2].Tag);

        sender.OnIncomingAck(ack.Payload, 1520);
        Assert.Empty(sender.PollOutgoingFrames(5000, 10));
    }

    [Fact]
    public void Snet2NodeStore_RoutingBuckets_ParkedThrottle1In15_OwnershipHysteresis_AndJoinPacing()
    {
        var store = new Snet2NodeStore();
        store.SetPlayerBucket("p1", new Snet2BucketAssign(0, "", -1, -1));
        store.SetPlayerBucket("p2", new Snet2BucketAssign(10, "", -1, -1));

        // 1. Parked vehicle emits on 1st tick, skips 14 ticks, emits again on 15th tick
        int emitted = 0;
        for (int i = 0; i < 16; i++)
        {
            if (store.ShouldEmitVehicleUpdate(0x5EED01u, 10.0, 20.0, 3.0, 0.0, 0.5, 1))
                emitted++;
        }
        Assert.Equal(2, emitted);
        Assert.Equal(14, store.ParkedThrottleSkips);
        // Combat/aim/weapon changes while parked must not wait for the 1/15 throttle.
        Assert.True(store.ShouldEmitVehicleUpdate(
            0x5EED01u, 10.0, 20.0, 3.0, 0.0, 0.5, 1,
            combatFlags: 2, weaponHash: 0x1234, health: 173, armour: 50));

        // 2. Ownership: seated driver always wins; moving far without observers transfers at > 200 m
        var o1 = store.EvaluateVehicleOwnership(0x777u, 0, 0, 0, 0, [
            new VehicleOwnershipCandidate("pA", 5, 0, 0, Seat: -1, BucketId: 0),
            new VehicleOwnershipCandidate("pB", 1, 0, 0, Seat: 0, BucketId: 0),
        ]);
        Assert.Equal("pB", o1.OwnerPlayerId);

        // 3. Join burst pacing (> 48 queued -> 48 immediate + drained <= 24/tick)
        for (int i = 0; i < 70; i++)
            store.UpsertVehicleDamage(new Snet2VehicleDamageNode((uint)(1000 + i), 900, 950, 0, 0, 0, new byte[8]));

        var firstBurst = store.QueueJoinSnapshots("lateJoiner", 0);
        Assert.Equal(48, firstBurst.Count);
        var tick1 = store.DrainJoinBurstTick("lateJoiner");
        var tick2 = store.DrainJoinBurstTick("lateJoiner");
        Assert.Equal(22, tick1.Count);
        Assert.Empty(tick2);
    }

    [Theory]
    [InlineData(16)]
    [InlineData(32)]
    [InlineData(60)]
    public void Snet2StressTest_EncryptedClientsOverDegradedUdp_ZeroRubberBanding(int clientCount)
    {
        Snet2StressReport report = Snet2LoadTestHarness.RunStress(clientCount, tickCount: 60);
        Assert.Equal(clientCount, report.HandshakesOk);
        // 3 % of the packets are lost in each direction, so both figures must be below the total and close to it.
        Assert.Equal(clientCount * 60, report.EncryptedPacketsSent);
        Assert.InRange(report.EncryptedPacketsDelivered / (double)report.EncryptedPacketsSent, 0.90, 0.995);
        Assert.Equal(report.EncryptedPacketsDelivered * (clientCount - 1), report.MovementsRelayed);
        Assert.InRange(report.MovementsDelivered / (double)report.MovementsRelayed, 0.90, 0.995);
        Assert.True(report.ReplayDrops > 0); // Anti-replay window actively rejects simulated UDP duplicates
        Assert.Equal(0, report.RubberBandViolations);
        Assert.Equal(0, report.DiscontinuityViolations);
        Assert.InRange(report.MaxBackwardStepMeters, 0.0, 0.5);
        Assert.InRange(report.MaxJumpMeters, 0.0, 3.0);
    }
}
