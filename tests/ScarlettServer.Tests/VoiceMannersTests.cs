using System.IO;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>Who hears whom: how loud each one speaks, the radio, the calls and the crowds.</summary>
public sealed class VoiceMannersTests
{
    [Fact]
    public void TheByteOfAPacket_IsTheOneOfThePlugin()
    {
        // The same pairs are in selfcheck_voice.cpp.
        Assert.Equal(0x00, VoiceManners.Byte(VoiceWay.Near, VoiceReach.Normal));
        Assert.Equal(0x10, VoiceManners.Byte(VoiceWay.Near, VoiceReach.Whisper));
        Assert.Equal(0x20, VoiceManners.Byte(VoiceWay.Near, VoiceReach.Shout));
        Assert.Equal(0x01, VoiceManners.Byte(VoiceWay.Radio, VoiceReach.Normal));
        Assert.Equal(0x02, VoiceManners.Byte(VoiceWay.Call, VoiceReach.Normal));
        Assert.Equal((VoiceWay.Radio, VoiceReach.Normal), VoiceManners.Said(0x01));
        Assert.Equal((VoiceWay.Near, VoiceReach.Shout), VoiceManners.Said(0x20));
        Assert.Equal((VoiceWay.Near, VoiceReach.Normal), VoiceManners.Said(0x02));  // nobody says by themselves that it is a call
        Assert.Equal((VoiceWay.Near, VoiceReach.Normal), VoiceManners.Said(0xFF));
        Assert.Equal((8.75, 35, 70), (VoiceManners.Metres(VoiceReach.Whisper, 35), VoiceManners.Metres(VoiceReach.Normal, 35), VoiceManners.Metres(VoiceReach.Shout, 35)));
    }

    [Fact]
    public void InACrowd_EightAreHeard_TheNearestOnes()
    {
        var room = new VoiceRoom();
        for (int i = 0; i < 8; i++) Assert.True(room.Enter($"p{i}", 10 + i, 1000));
        Assert.True(room.Enter("P3", 13, 1010));          // it is already in
        Assert.False(room.Enter("far", 30, 1010));
        Assert.False(room.Enter("same", 15, 1010));       // two metres nearer is not enough to cut somebody
        Assert.True(room.Enter("near", 4, 1010));         // takes the place of the farthest, p7
        Assert.False(room.Enter("p7", 17, 1020));
        Assert.True(room.Enter("call", -2, 1020));        // a call goes before all of them
        Assert.False(room.Enter("p6", 16, 1020));
        Assert.True(room.Enter("far", 30, 1500));         // the others have stopped
    }

    /// <summary>A server whose players run scripts, with a resource that does nothing.</summary>
    private static UdpTestServer Open() => new(null, prepare: host =>
    {
        string folder = Directory.CreateDirectory(Path.Combine(host.Resources.DirectoryPath, "quiet")).FullName;
        File.WriteAllText(Path.Combine(folder, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta5'\nserver_script 's.lua'\n");
        File.WriteAllText(Path.Combine(folder, "s.lua"), "");
    });

    private sealed class Talk(UdpTestServer srv)
    {
        private readonly Dictionary<string, ScriptClient> _all = [];
        private readonly Dictionary<string, List<Snet2VoiceFrame>> _heard = [];
        private uint _sequence;

        public async Task<Talk> With(string id, double x)
        {
            ScriptClient c = await ScriptClient.EnterAsync(srv, id, id, x: x);
            var heard = _heard[id] = [];
            c.Other += t => { if (t.Tag == (byte)Snet2Tag.VoiceOpusFrame && Snet2NodeCodecs.TryDecodeVoiceFrame(t.Payload, out Snet2VoiceFrame f)) heard.Add(f); };
            _all[id] = c;
            return this;
        }

        /// <summary>Who hears it, and how it comes to them.</summary>
        public async Task<string> Say(string who, VoiceWay way = VoiceWay.Near, VoiceReach reach = VoiceReach.Normal)
        {
            foreach (List<Snet2VoiceFrame> h in _heard.Values) h.Clear();
            uint first = _sequence + 1;
            for (int i = 0; i < 12; i++)
            {
                await _all[who].Udp.SendAsync([(new Snet2Tlv((byte)Snet2Tag.VoiceOpusFrame, Snet2NodeCodecs.EncodeVoiceFrame(new Snet2VoiceFrame(who, ++_sequence, VoiceManners.Byte(way, reach), 1, [1, 2, 3]))), false)]);
                foreach (ScriptClient c in _all.Values) await c.Pump();
                await Task.Delay(20);
            }
            return string.Join(' ', _heard.Where(h => h.Value.Any(f => f.Sequence >= first)).OrderBy(h => h.Key).Select(h => $"{h.Key}:{h.Value[^1].Channel:x2}"));
        }
    }

    [Fact]
    public async Task AWhisperStaysClose_AndAShoutGoesFar()
    {
        await using UdpTestServer srv = Open();
        Talk talk = await (await (await (await new Talk(srv).With("a", 0)).With("b", 6)).With("c", 30)).With("d", 62);
        Assert.Equal("b:00 c:00", await talk.Say("a"));
        Assert.Equal("b:10", await talk.Say("a", reach: VoiceReach.Whisper));
        Assert.Equal("b:20 c:20 d:20", await talk.Say("a", reach: VoiceReach.Shout));
    }

    [Fact]
    public async Task TheRadio_IsOnlyForItsChannel_AndForWhoeverIsBeside()
    {
        await using UdpTestServer srv = Open();
        Talk talk = await (await (await (await new Talk(srv).With("a", 0)).With("b", 6)).With("c", 3000)).With("d", 5000);
        srv.Relay.SetRadio("a", 7);
        srv.Relay.SetRadio("b", 0);
        srv.Relay.SetRadio("c", 7);
        srv.Relay.SetRadio("d", 2, [9]);
        Assert.Equal("b:00 c:01", await talk.Say("a", VoiceWay.Radio));
        srv.Relay.SetRadio("d", 2, [7]);  // it hears it, besides its own
        Assert.Equal("b:00 c:01 d:01", await talk.Say("a", VoiceWay.Radio));
        srv.Relay.SetRadio("a", 0);       // without a channel, the key is as speaking
        Assert.Equal("b:00", await talk.Say("a", VoiceWay.Radio));
        srv.Relay.MuteVoice("a");
        Assert.Equal("", await talk.Say("a", VoiceWay.Radio));
    }

    [Fact]
    public async Task ACall_IsHeardFromAnywhere_AndOnlyByWhoIsInIt()
    {
        await using UdpTestServer srv = Open();
        Talk talk = await (await (await new Talk(srv).With("a", 0)).With("b", 6)).With("c", 3000);
        srv.Relay.SetCall("a", 41);
        srv.Relay.SetCall("c", 41);
        srv.Relay.SetPlayerRoutingBucket("c", 5);  // also from inside of a house of its own
        Assert.Equal("b:00 c:02", await talk.Say("a"));
        Assert.Equal("a:02", await talk.Say("c"));
        srv.Relay.SetCall("c", 0);
        Assert.Equal("b:00", await talk.Say("a"));
    }

}
