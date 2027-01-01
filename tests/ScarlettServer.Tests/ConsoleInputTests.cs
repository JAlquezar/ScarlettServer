using System.IO;
using System.Text;
using System.Text.Json;
using ScarlettServer.Headless;
using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>Completion of the server console: the same one in the panel and in the terminal.</summary>
public sealed class ConsoleInputTests
{
    private static readonly ConsoleSources Sources = new()
    {
        Online = () => [new ConsoleOption("Ana", Note: "p-ana"), new ConsoleOption("p-luis", Note: "Luis Miguel")],
        KnownPlayers = () => [new ConsoleOption("p-ana", Note: "Ana"), new ConsoleOption("p-old", Note: "Old")],
        Resources = running => running ? [new ConsoleOption("core")] : [new ConsoleOption("garage"), new ConsoleOption("gang")],
        Shifts = () => [new ConsoleOption("p-ana", Note: "mod")],
    };

    private static ConsoleCompletion At(string text) => ConsoleCompleter.Complete(text, text.Length, Sources)!;
    private static string[] Offered(string text) => At(text).Items.Select(i => i.Value).ToArray();

    [Theory]
    [InlineData("/we", "weather,web,webhooks")]
    [InlineData("/entites", "entities")]          // the slip of the first session
    [InlineData("/weather ", "clear,clouds,rain,thunder,fog,sunset,sunny,overcast,drizzle,hurricane,cycle")]
    [InlineData("/weather cl", "clear,clouds")]
    [InlineData("/weather CL", "clear,clouds")]
    [InlineData("/entities ", "off,vehicles,traffic,all")]
    [InlineData("/livemenus ", "on,off")]
    [InlineData("/cipher ", "chacha,aes")]
    [InlineData("/netbatch ", "on,off")]
    [InlineData("/worldlog ", "on,off")]
    [InlineData("/carsteal ", "on,off")]
    [InlineData("/synchz ", "low,normal,high,max,foot,cars,traffic")]
    [InlineData("/nui ", "on,window,off")]
    [InlineData("/dialect g", "gta6")]
    [InlineData("/bot c", "convoy,combat,clear")]
    [InlineData("/bot squad ", "")]
    [InlineData("/traffic ", "off,low,normal")]
    [InlineData("/traffic 0.7", "")]
    [InlineData("/kick ", "Ana,p-luis")]
    [InlineData("/kick a", "Ana")]
    [InlineData("/kick Ana ", "")]
    [InlineData("/creator ", "on,off,Ana,p-luis")]
    [InlineData("/resetkey ", "p-ana,p-old")]
    [InlineData("/resource ", "reload,start,restart,stop,test,usage,new")]
    [InlineData("/resource start ga", "garage,gang")]
    [InlineData("/resource stop ", "core")]
    [InlineData("/staffshift end ", "p-ana")]
    [InlineData("/help wea", "weather")]
    [InlineData("/announce hello ", "")]
    public void Offers_WhatFitsInThatPlace(string text, string expected) =>
        Assert.Equal(expected.Length == 0 ? [] : expected.Split(','), Offered(text));

    [Theory]
    [InlineData("/weather clear", false)]
    [InlineData("/weather snow", true)]
    [InlineData("/weather cle", false)]            // on its way to a valid one
    [InlineData("/time 25", true)]
    [InlineData("/time 23 59", false)]
    [InlineData("/time 23 60", true)]
    [InlineData("/traffic 1.5", false)]
    [InlineData("/traffic 2", true)]
    [InlineData("/netstats x", true)]
    [InlineData("/cipher", false)]
    [InlineData("/cipher rot13", true)]
    [InlineData("/synchz cars 30", false)]
    [InlineData("/synchz cars 90", true)]
    [InlineData("/trafficlimit 200", true)]
    [InlineData("/nonsense x", true)]
    [InlineData("/weather snow x", true)]
    [InlineData("/announce anything goes here", false)]
    [InlineData("/staffshift Ana admin 60", false)]
    public void SaysWhatIsWrong(string text, bool wrong) => Assert.Equal(wrong, At(text).Problem.Length > 0);

    [Fact]
    public void Usage_MarksTheCurrentWord()
    {
        ConsoleUsage usage = Assert.Single(At("/tp Ana 10 ").Usages);
        Assert.Equal(5, usage.Parts.Count);
        Assert.Equal(3, usage.Active);
        Assert.Equal(0, Assert.Single(At("/weather").Usages).Active);
        Assert.Null(ConsoleCompleter.Complete("hello everybody", 5, Sources));
        Assert.Null(ConsoleCompleter.Complete("", 0, Sources));
    }

    [Fact]
    public void Tab_WritesTheFirst_ThenTheNext_AndGoesAround()
    {
        var input = new ConsoleInputSession(Sources);
        input.Edited("/weather cl", 11);
        Assert.Equal("/weather clear", input.Tab()!.Value.Text);
        Assert.Equal("/weather clouds", input.Tab()!.Value.Text);
        Assert.Equal("/weather clear", input.Tab()!.Value.Text);
        Assert.Equal("/weather clouds", input.Tab(back: true)!.Value.Text);
        Assert.False(input.HasPending);
    }

    [Fact]
    public void Tab_WithASingleOption_GoesOnToTheNextWord()
    {
        var input = new ConsoleInputSession(Sources);
        input.Edited("/entites", 8);
        Assert.Equal(new ConsoleLine("/entities ", 10), input.Tab());
        Assert.Equal(4, input.Current!.Items.Count);
        input.Edited("/netst", 6);
        Assert.Equal(new ConsoleLine("/netstats", 9), input.Tab());  // it takes nothing else
        input.Edited("hello", 5);
        Assert.Null(input.Tab());
    }

    [Fact]
    public void Tab_InTheMiddle_ChangesThatWordOnly()
    {
        var input = new ConsoleInputSession(Sources);
        input.Edited("/kick an too much noise", 8);
        ConsoleLine line = input.Tab()!.Value;
        Assert.Equal("/kick Ana too much noise", line.Text);
        Assert.Equal(10, line.Caret);
    }

    [Fact]
    public void Arrows_ChooseWithoutWriting()
    {
        var input = new ConsoleInputSession(Sources);
        input.Edited("/bot ", 5);
        Assert.True(input.Move(-1));
        Assert.Equal(input.Current!.Items.Count - 1, input.Selected);
        Assert.True(input.Move(1));
        Assert.True(input.Move(1));
        Assert.True(input.HasPending);
        Assert.Equal("/bot drive", input.Accept(input.Selected)!.Value.Text);
        Assert.False(input.HasPending);
        Assert.True(input.Current!.Settled);  // so the arrows go through the history again
        Assert.False(input.Move(1));
    }

    [Fact]
    public void EveryCommand_IsUnderstoodByTheServer_AndHasItsTexts()
    {
        string root = Path.Combine(Path.GetTempPath(), "scarlett-console-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string cfgPath = Path.Combine(root, "server-config.json");
            var cfg = new ServerConfig();
            ServerConfigStore.Save(cfg, cfgPath);
            using var host = new ServerApiHost(cfgPath);
            var lines = new List<string>();
            host.Log += lines.Add;

            foreach (ConsoleCommand c in ConsoleCatalog.Commands.Where(c => !c.TerminalOnly))
            {
                lines.Clear();
                Assert.True(ConsoleCommandProcessor.TryExecute("/" + c.Name, host, cfg, cfgPath));
                Assert.DoesNotContain(lines, l => l.Contains("Unknown command") || l.Contains("does not work here"));
            }

            lines.Clear();
            ConsoleCommandProcessor.TryExecute("/entites traffic", host, cfg, cfgPath);
            Assert.Contains(lines, l => l.Contains("Did you mean /entities?"));
            lines.Clear();
            ConsoleCommandProcessor.TryExecute("/help", host, cfg, cfgPath);
            Assert.All(ConsoleCatalog.Commands.Where(c => !c.TerminalOnly), c => Assert.Contains(lines, l => l.Contains("/" + c.Name)));
        }
        finally { TestFolder.Delete(root); }

        string repo = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(repo, "locales", "en.json")) || !Directory.Exists(Path.Combine(repo, "src"))) repo = Path.GetDirectoryName(repo)!;
        foreach (string code in new[] { "en", "es", "pt" })
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(repo, "locales", code + ".json")));
            JsonElement strings = doc.RootElement.GetProperty("strings");
            foreach (ConsoleCommand c in ConsoleCatalog.Commands)
            {
                Assert.True(strings.TryGetProperty(c.HelpKey, out _), $"{code}: {c.HelpKey}");
                foreach (ConsoleArg a in c.Forms.SelectMany(f => f))
                {
                    if (!a.IsLiteral) Assert.True(strings.TryGetProperty("str.cmd.arg." + a.Name, out _), $"{code}: arg {a.Name}");
                    foreach (ConsoleOption o in a.Options(Sources).Where(o => o.HelpKey.Length > 0))
                        Assert.True(strings.TryGetProperty(o.HelpKey, out _), $"{code}: {o.HelpKey}");
                }
            }
        }
    }

    /// <summary>A terminal of one row: "\\r" goes back to the beginning and what is written replaces what was there.</summary>
    private sealed class Terminal
    {
        private readonly StringBuilder _row = new();
        public readonly List<string> Above = [];
        public int Column { get; private set; }
        public int Widest { get; private set; }
        public string Row => _row.ToString().TrimEnd();

        public void Write(string text, ConsoleColor? color)
        {
            foreach (char ch in text)
            {
                if (ch == '\r') { Column = 0; continue; }
                if (ch == '\n') { Above.Add(Row); _row.Clear(); Column = 0; continue; }
                if (Column < _row.Length) _row[Column] = ch; else _row.Append(ch);
                Widest = Math.Max(Widest, ++Column);
            }
        }
    }

    private static ConsoleKeyInfo Key(ConsoleKey key, char ch = '\0', bool shift = false) => new(ch, key, shift, false, false);

    [Fact]
    public void Terminal_CompletesInOneRow_AndKeepsTheLineWhenTheServerPrints()
    {
        var screen = new Terminal();
        var editor = new ConsoleLineEditor(Sources, () => 60, screen.Write);
        void Type(string text) { foreach (char ch in text) Assert.Null(editor.Press(Key(ConsoleKey.A, ch))); }

        editor.Start();
        Type("/bot m");
        Assert.StartsWith("> /bot m", screen.Row);
        Assert.Contains("mirror", screen.Row);
        Assert.Contains("medic", screen.Row);
        editor.Press(Key(ConsoleKey.Tab, '\t'));
        Assert.Equal("/bot mirror", editor.Text);
        editor.Press(Key(ConsoleKey.Tab, '\t'));
        Assert.Equal("/bot medic", editor.Text);
        Assert.Equal("> /bot medic".Length, screen.Column);

        editor.Print("somebody joined");
        Assert.Equal("somebody joined", screen.Above[^1]);
        Assert.StartsWith("> /bot medic", screen.Row);

        Assert.Equal("/bot medic", editor.Press(Key(ConsoleKey.Enter, '\r')));
        Assert.Equal("> /bot medic", screen.Above[^1]);
        Assert.Equal("", editor.Text);
        editor.Press(Key(ConsoleKey.UpArrow));
        Assert.Equal("/bot medic", editor.Text);

        editor.Press(Key(ConsoleKey.Escape));
        editor.Press(Key(ConsoleKey.Tab, '\t'));
        Assert.Equal("/", editor.Text);
        Type("announce " + new string('x', 200));
        editor.Press(Key(ConsoleKey.Backspace));
        Assert.Equal(1 + 9 + 199, editor.Text.Length);
        Assert.True(screen.Widest < 60, $"one row of 60, used {screen.Widest}");
    }
}
