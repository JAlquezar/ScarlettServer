using System.IO;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>What the tests of scarlett-races have in common: the tracks are driven, sailed and flown by clients that say where they are.</summary>
internal static class RaceBench
{
    /// <summary>Everybody records, a race starts a second after it is opened, and the first one wins 500.</summary>
    public static OfficialScript Open(string after = "120", string wait = "1", params (string From, string To)[] more) => new("scarlett-races", prepare: host =>
    {
        string config = Path.Combine(host.Resources.DirectoryPath, "scarlett-races", "config.lua");
        string text = File.ReadAllText(config);
        foreach ((string from, string to) in new[] { ("anybody_records = false", "anybody_records = true"), ("wait = 30", "wait = " + wait), ("prizes = { 0,", "prizes = { 500,"), ("after = 120", "after = " + after) }.Concat(more))
        {
            Assert.Contains(from, text);
            text = text.Replace(from, to);
        }
        File.WriteAllText(config, text);
    });

    /// <summary>What the game of a player was told with this name, the last time.</summary>
    public static string Told(ScriptClient c, string name) => OfficialScript.Whole(c.Got.Last(m => m.Kind == ScriptMessageKind.Event && m.Name == "scarlett-races:" + name).Data);
    public static int Times(ScriptClient c, string name) => c.Got.Count(m => m.Kind == ScriptMessageKind.Event && m.Name == "scarlett-races:" + name);

    public static async Task<string> Back(ScriptClient c)
    {
        int before = c.Got.Count;
        c.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "race back"));
        await c.Until(() => c.Got.Skip(before).Any(m => m.Name == "scarlett-races:back"), "it was not taken back");
        return Told(c, "back");
    }

    public static void Pass(ScriptClient c, long point) => c.Emit("scarlett-races:passed", new MpWriter().Array(1).Int(point));
    public static int Passed(ScriptClient c) => c.Got.Where(m => m.Kind == ScriptMessageKind.Event && m.Name == "scarlett-races:state").Select(m => int.Parse(OfficialScript.Words(m.Data).Split('|')[0])).LastOrDefault();

    /// <summary>The game says what they go in only when it is not the same as before.</summary>
    public static async Task Rides(ScriptClient c, string kind)
    {
        c.Emit("scarlett-races:riding", new MpWriter().Array(1).Text(kind));
        await c.Quiet(60);
    }

    /// <summary>There at once, as nothing goes: to record it is enough, because the server only looks where they are five times each second.</summary>
    public static async Task Go(OfficialScript s, ScriptClient c, OfficialScript.Driver car, double x, double y, double z = 0)
    {
        (car.X, car.Y, car.Z) = (x, y, z);
        await c.Quiet(280);
    }

    /// <summary>The whole way, at so many metres per second.</summary>
    public static async Task Drive(ScriptClient c, OfficialScript.Driver car, double x, double y, double z = 0, double speed = 90)
    {
        while (true)
        {
            (double dx, double dy, double dz) = (x - car.X, y - car.Y, z - car.Z);
            double left = Math.Sqrt(dx * dx + dy * dy + dz * dz), step = speed / 10;
            if (left < 0.01) break;
            double part = Math.Min(1, step / left);
            (car.X, car.Y, car.Z) = part == 1 ? (x, y, z) : (car.X + dx * part, car.Y + dy * part, car.Z + dz * part);
            await c.Quiet(100);
        }
        await c.Quiet(60);  // the last position arrives before what is said from there
    }

    /// <summary>Records a square of 100 meters, that is a circuit.</summary>
    public static async Task Square(OfficialScript s, ScriptClient c, OfficialScript.Driver car, string name)
    {
        await c.Quiet(200);
        await s.Ask(c, "race record " + name, "recording");
        foreach ((double x, double y) in new[] { (100.0, 0.0), (100, 100), (0, 100) }) await Go(s, c, car, x, y);
        await Go(s, c, car, 0, 0);  // 100 meters more: the start again
        Assert.StartsWith($"saved|{name}|4|", await s.Ask(c, "race save", "saved"));
    }

    /// <summary>The game says it again until the server counts it: on a busy computer the position may arrive after it.</summary>
    public static async Task Counts(ScriptClient c, int point)
    {
        for (int times = 0; times < 6 && Passed(c) != point; times++)
        {
            Pass(c, point);
            for (int i = 0; i < 10 && Passed(c) != point; i++) await c.Quiet(60);
        }
        Assert.True(Passed(c) == point, $"the point {point} did not count");
    }

    public static async Task DoesNotCount(ScriptClient c, int point)
    {
        int was = Passed(c);
        Pass(c, point);
        await c.Quiet(250);
        Assert.Equal(was, Passed(c));
    }
}
