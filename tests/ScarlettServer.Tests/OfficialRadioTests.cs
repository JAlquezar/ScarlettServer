using System.IO;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-radio in the server: which songs there are and how long, who may tune a car, and who hears a speaker.</summary>
public sealed class OfficialRadioTests
{
    /// <summary>A WAV of silence: one channel, 8000 a second.</summary>
    private static byte[] Silence(double seconds)
    {
        using var all = new MemoryStream();
        using var w = new BinaryWriter(all);
        int bytes = (int)(seconds * 8000) * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(8000); w.Write(16000); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes); w.Write(new byte[bytes]);
        return all.ToArray();
    }

    private const string Rock = "a4726f636b";  // as it travels

    private static OfficialScript Open(params (string File, byte[] Data)[] songs) => new("scarlett-radio", c => c.BaseResources = "", host =>
    {
        // One after another, so that the order is known.
        string folder = Path.Combine(host.Resources.DirectoryPath, "scarlett-radio"), config = Path.Combine(folder, "config.lua");
        File.WriteAllText(config, File.ReadAllText(config).Replace("shuffle = true", "shuffle = false"));
        File.WriteAllText(Path.Combine(host.BaseDirectory, "server.cfg"), "setr scarlett_language en\n");
        foreach ((string file, byte[] data) in songs)
        {
            string path = Path.Combine(folder, "songs", file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, data);
        }
    });

    [Fact]
    public async Task TheSongsOfTheFolder_AreTheStations_AndTheCarRemembersTheOneItHas()
    {
        await using OfficialScript s = Open(("Ana - One.wav", Silence(3)), ("B_side.wav", Silence(4.5)), ("rock/Loud.wav", Silence(5)), ("jazz/broken.wav", [1, 2, 3]));
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 300);
        a.Emit("scarlett-radio:here", new MpWriter().Array(0));
        string told = await s.Event(a, "stations");
        Assert.Contains("name:Scarlett FM", told);
        Assert.Contains("title:Ana - One", told);
        Assert.Contains("title:B side", told);
        Assert.Contains("seconds:4.5", told);
        Assert.Contains("id:rock", told);
        Assert.Contains("name:Rock", told);
        Assert.DoesNotContain("jazz", told);  // the only one that it had cannot be heard, and the log says it
        Assert.Contains(s.Log, l => l.Contains("songs/jazz/broken.wav") && l.Contains("It is not sent"));
        Assert.True(told.IndexOf("id:radio", StringComparison.Ordinal) < told.IndexOf("id:rock", StringComparison.Ordinal), told);

        // On foot nobody tunes anything.
        var car = new OfficialScript.Driver(s, a, "a");
        b.Emit("scarlett-radio:tune", new MpWriter().Array(1).Text("rock"));
        await s.Seated((a, "a", car));
        string bag = $"entity:{car.Car}";
        a.Emit("scarlett-radio:tune", new MpWriter().Array(1).Text("nothing like that"));
        a.Emit("scarlett-radio:tune", new MpWriter().Array(1).Text("rock"));
        await a.Until(() => a.State(bag, "scarlettRadio") is not null, "the car is not tuned");
        Assert.Equal(Rock, a.State(bag, "scarlettRadio"));
        // Whoever comes later knows it too: it goes with the car.
        ScriptClient c = await s.EnterAsync("c", "Carl", 10);
        await c.Until(() => c.State(bag, "scarlettRadio") == Rock, "who comes later does not know it");
        a.Emit("scarlett-radio:tune", new MpWriter().Array(0));
        await a.Until(() => a.State(bag, "scarlettRadio") != Rock, "it is not turned off");
        Assert.Empty(s.Complaints.Where(l => !l.Contains("broken.wav")));
    }

    [Fact]
    public async Task WithoutSongs_ItSaysWhereTheyGo()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        Assert.Contains(s.Log, l => l.Contains("there are no songs yet") && l.Contains("restart scarlett-radio"));
        Assert.Empty(s.Complaints);
        Assert.NotNull(a);
    }

    [Fact]
    public async Task ASpeaker_IsHeardByWhoIsNear_AndPlaysTheNextStation()
    {
        string folder = Path.Combine(OfficialScript.Repo, "bazaar", "scarlett-radio");
        await using var s = new CoreBench("scarlett", null,
            [.. Directory.GetFiles(folder).Select(f => ("scarlett-radio/" + Path.GetFileName(f), File.ReadAllText(f))), ("scarlett-radio/songs/one.wav", Text(3)), ("scarlett-radio/songs/rock/two.wav", Text(3))]);
        CoreBench.Person boss = await s.EnterAsync("boss", "Boss", 10, admin: true), far = await s.EnterAsync("far", "Far", 500);
        await boss.Told("bar: here, 40 metres around you", "speaker add bar 40");
        Assert.True(await s.Until(() => boss.Events("scarlett-radio:speaker").Any()), "the one who is beside it does not hear it");
        var one = boss.Events("scarlett-radio:speaker").Last()[0]!;
        Assert.Equal(("bar", "radio", "40"), ($"{one["name"]}", $"{one["station"]}", $"{one["reach"]}"));
        await boss.Told("bar plays Rock", "speaker next bar");
        Assert.True(await s.Until(() => $"{boss.Events("scarlett-radio:speaker").Last()[0]!["station"]}" == "rock"), "it is the same one");
        Assert.Empty(far.Events("scarlett-radio:speaker"));
        await boss.Told("Removed: bar", "speaker remove bar");
        Assert.True(await s.Until(() => boss.Events("scarlett-radio:speaker").Last() is { Count: 0 } or [null]), "it is heard after it was removed");
        await far.Told("not allowed to use", () => { far.Type("speaker add mine"); return Task.CompletedTask; });
        Assert.Empty(s.Complaints);

        // The bench writes text: a WAV whose header says more than there is, with nothing in it that is not a letter for UTF-8.
        static string Text(int seconds) => "RIFF\x7f\x7f\x7f\x7fWAVEfmt \x10\0\0\0\x01\0\x01\0\x40\x1f\0\0\0\0\0\0\x02\0\x10\0data\x7f\x7f\x7f\x7f" + new string('\0', seconds * 16000);
    }
}
