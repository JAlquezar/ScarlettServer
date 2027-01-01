using System.IO;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-contacts: the phone book and the messages.</summary>
public sealed class OfficialContactsTests
{
    private const int Pause = 520;

    private static OfficialScript Open(string change = "", string to = "") => new("scarlett-contacts", c => c.BaseResources = "", host =>
    {
        string config = Path.Combine(host.Resources.DirectoryPath, "scarlett-contacts", "config.lua");
        if (change != "") { string text = File.ReadAllText(config); Assert.Contains(change, text); File.WriteAllText(config, text.Replace(change, to)); }
        string other = Path.Combine(host.Resources.DirectoryPath, "other");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "fxmanifest.lua"), "fx_version 'cerulean'\ngame 'gta6'\nserver_script 's.lua'");
        File.WriteAllText(Path.Combine(other, "s.lua"), """
            RegisterCommand('hush', function(_, a) SetPlayerChatMuted(tonumber(a[1]), a[2] ~= 'off') end)
            RegisterCommand('text', function(_, a) print('text', exports['scarlett-contacts']:SendMessage(tonumber(a[1]), a[2], a[3])) end)
            """);
    });

    private static Action<MpWriter> To(string number, string text) => w => w.Map(2).Text("to").Text(number).Text("text").Text(text);
    private static Action<MpWriter> Of(string number) => w => w.Map(1).Text("number").Text(number);
    private static Action<MpWriter> Chat(string number) => w => w.Map(1).Text("chat").Text(number);
    private static Action<MpWriter> Named(string number, string name) => w => w.Map(2).Text("number").Text(number).Text("name").Text(name);
    private static IEnumerable<string> Events(ScriptClient c, string name) => c.Got.Where(m => m.Kind == ScriptMessageKind.Event && m.Name == "scarlett-contacts:" + name).Select(m => OfficialScript.Words(m.Data));
    private static string? Dot(ScriptClient c) => Events(c, "count").LastOrDefault();

    /// <summary>Two players that are far from each other, with the page open, and their numbers.</summary>
    private static async Task<(ScriptClient A, ScriptClient B, string Ana, string Bea)> Two(OfficialScript s, double between = 500)
    {
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", between);
        return (a, b, await OfficialBankTests.Number(s, a), await OfficialBankTests.Number(s, b));
    }

    [Fact]
    public async Task ThePhoneBook_IsKept_AndIsOnlyOfWhoWroteIt()
    {
        await using OfficialScript s = Open();
        (ScriptClient a, ScriptClient b, string ana, string bea) = await Two(s);
        Assert.Contains("contacts:[]", await s.State(a, "look"));
        string state = await s.State(a, "keep", Named(bea, "  Bea \n of the port "));
        Assert.Contains("contacts:[{", state);
        Assert.Contains("name:Bea   of the port", state);
        Assert.Contains("name:B2", await s.State(a, "keep", Named(bea, "B2"), wait: Pause));  // the same number changes its name
        await s.State(a, "keep", Named(ana, "Me"), wait: Pause);
        await s.Hear(a, "yourself");
        await s.State(a, "keep", Named("1234567", "Ghost"), wait: Pause);
        await s.Hear(a, "bad_number");
        await s.State(a, "keep", Named(bea, " \t "), wait: Pause);
        await s.Hear(a, "bad_name");
        Assert.Contains("contacts:[]", await s.State(b, "look"));

        await s.Server.RestartAsync(s.Listen);
        a = await s.EnterAsync("a", "Ana");
        state = await s.State(a, "look");
        Assert.Contains("number:" + ana, state);
        Assert.Contains("name:B2", state);
        Assert.Contains("here:false", state);
        state = await s.State(a, "remove", Of(bea));
        Assert.Contains("contacts:[]", state);
        Assert.Equal("removed|true|B2", await s.Hear(a, "removed"));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task AMessage_WaitsForWhoIsNotHere()
    {
        await using OfficialScript s = Open();
        (ScriptClient a, ScriptClient b, string ana, string bea) = await Two(s);
        s.Server.Host.KickPlayer("b", "bye");
        await a.Until(() => s.Server.Host.WorldSync.GetSnapshot().Entities.All(e => e.PlayerId != "b"), "Bea is still here");
        await s.State(a, "look", Chat(bea));
        string state = await s.State(a, "send", To(bea, "Are you there?"));
        Assert.Contains("x:Are you there?", state);
        Assert.Contains("mine:true", state);
        await s.State(a, "send", To(bea, "<b>Call me</b><img src=x onerror=alert(1)>"), wait: Pause);

        await s.Server.RestartAsync(s.Listen);
        b = await s.EnterAsync("b", "Bea");
        s.Order(b, "count");
        await b.Until(() => Dot(b) == "2", $"the icon does not say that there are two: {Dot(b)}");
        state = await s.State(b, "look");
        Assert.Contains("unread:2", state);
        // Of who writes only the number is known, until they are in the phone book or playing.
        Assert.DoesNotContain("name:Ana", state);
        Assert.Contains("number:" + ana, state);
        state = await s.State(b, "look", Chat(ana));
        Assert.Contains("x:<b>Call me</b><img src=x onerror=alert(1)>", state);  // the same letters: the page writes them as a text
        Assert.Contains("unread:0", state);
        Assert.Equal("0", Dot(b));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task WhoIsHere_HearsIt_AndWhoReadsIt_HasNoDot()
    {
        await using OfficialScript s = Open();
        (ScriptClient a, ScriptClient b, string ana, string bea) = await Two(s);
        s.Order(b, "closed");
        await s.State(a, "look", Chat(bea));
        await s.State(a, "send", To(bea, "Hello"));
        await b.Until(() => Events(b, "arrived").Any() && Dot(b) == "1", "the message does not arrive");
        Assert.Equal($"Ana|{ana}||Hello", Events(b, "arrived").Last().Replace("nil", ""));
        int before = b.Got.Count;
        await s.State(b, "look", Chat(ana));
        await s.State(a, "send", To(bea, "Now you see it"), wait: Pause);
        await b.Until(() => b.Got.Skip(before).Count(m => m.Name == "scarlett-contacts:page:state") >= 2, "the open conversation does not move");
        Assert.Equal("0", Dot(b));
        Assert.Single(Events(b, "arrived"));  // with the conversation open there is no line in the chat
        Assert.Contains("x:Now you see it", await s.State(b, "look", Chat(ana)));

        // Deleting it is only for who deletes it.
        Assert.Contains("chats:[]", await s.State(b, "clear", Of(ana)));
        Assert.Contains("x:Hello", await s.State(a, "look", Chat(bea)));
        await s.State(a, "send", To(bea, "Again"), wait: Pause);
        string state = await s.State(b, "look", Chat(ana));
        Assert.Contains("x:Again", state);
        Assert.DoesNotContain("x:Hello", state);
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task TheLimits_AreOfTheServer()
    {
        await using OfficialScript s = Open("most_contacts = 100, most_chats = 60, most_messages = 100", "most_contacts = 1, most_chats = 1, most_messages = 3");
        (ScriptClient a, ScriptClient b, string ana, string bea) = await Two(s);
        ScriptClient c = await s.EnterAsync("c", "Carl", 900);
        string carl = await OfficialBankTests.Number(s, c);
        await s.State(a, "look", Chat(bea));

        // Longer than it may be: cut by letters and not by bytes. Nothing, or only spaces: not sent.
        string state = await s.State(a, "send", To(bea, new string('\u00f1', 5000)));
        Assert.Contains("x:" + new string('\u00f1', 240) + ",", state.Replace("}", ","));
        await s.State(a, "send", To(bea, " \n\t "), wait: Pause);
        await s.Hear(a, "empty_text");
        // Two at once: the second one waits for nobody. The same one twice is one.
        await Task.Delay(Pause);
        int before = a.Got.Count;
        s.Order(a, "send", To(bea, "one"), "same");
        s.Order(a, "send", To(bea, "one"), "same");
        s.Order(a, "send", To(bea, "two"));
        await s.Hear(a, "later", before);
        state = await s.State(a, "look", Chat(bea));
        Assert.Equal(2, state.Split("x:one").Length);  // in the conversation, once. The summary of the list says "text"
        Assert.DoesNotContain("x:two", state);
        for (int i = 0; i < 4; i++) await s.State(a, "send", To(bea, "n" + i), wait: Pause);
        state = await s.State(a, "look", Chat(bea));
        Assert.DoesNotContain("x:n0", state);
        Assert.Contains("x:n1", state);

        await s.State(a, "keep", Named(bea, "Bea"), wait: Pause);
        await s.State(a, "keep", Named(carl, "Carl"), wait: Pause);
        await s.Hear(a, "full");
        await s.State(a, "send", To(carl, "only this one stays"), wait: Pause);
        state = await s.State(a, "look");
        Assert.DoesNotContain("text:n3", state);
        Assert.Contains("text:only this one stays", state);

        // What a page may invent.
        before = c.Got.Count;
        Action<MpWriter>[] wrong =
        [
            To("", "x"), To("9999999", "x"), To("chats:" + bea, "x"), To(ana, "x"), w => w.Map(1).Text("to").Text(bea), w => w.Map(2).Text("to").Int(5).Text("text").Text("x"),
            w => w.Map(2).Text("to").Text(bea).Text("text").Map(0), w => w.Map(2).Text("to").Text(bea).Text("text").Int(5), w => w.Array(0), w => w.Raw(MpWriter.Nil),
        ];
        foreach (Action<MpWriter> about in wrong) await s.State(a, "send", about, wait: Pause);
        foreach (string order in new[] { "place", "keep", "remove", "block", "clear" }) await s.State(a, order, w => w.Raw(MpWriter.Nil), wait: Pause);
        foreach (Action<MpWriter> about in new[] { Chat(new string('5', 3000)), Chat("*"), w => w.Map(1).Text("chat").Map(0), w => w.Raw(MpWriter.Nil) }) await s.State(a, "look", about);
        Assert.DoesNotContain(c.Got.Skip(before), m => m.Name == "scarlett-contacts:arrived");
        Assert.Contains("text:only this one stays", await s.State(a, "look"));
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task Silenced_AndBlocked()
    {
        await using OfficialScript s = Open();
        (ScriptClient a, ScriptClient b, string ana, string bea) = await Two(s);
        s.Do($"/hush {a.Number}");
        await Task.Delay(100);
        await s.State(a, "send", To(bea, "from the silence"));
        await s.Hear(a, "muted");
        await s.State(a, "place", w => w.Map(1).Text("to").Text(bea), wait: Pause);
        await s.State(a, "share", wait: Pause);
        Assert.Contains("chats:[]", await s.State(b, "look"));
        s.Do($"/hush {a.Number} off");

        await s.State(b, "block", w => w.Map(2).Text("number").Text(ana).Text("on").Bool(true));
        Assert.Contains("blocked:[" + ana, await s.State(b, "look"));
        await s.State(a, "send", To(bea, "can you hear me"), wait: Pause);  // who is blocked is not told
        Assert.Contains("chats:[]", await s.State(b, "look"));
        Assert.DoesNotContain("can you hear me", await s.State(b, "look", Chat(ana)));
        await s.State(b, "block", w => w.Map(2).Text("number").Text(ana).Text("on").Bool(false), wait: Pause);
        await s.State(a, "send", To(bea, "and now"), wait: Pause);
        string state = await s.State(b, "look", Chat(ana));
        Assert.Contains("x:and now", state);
        Assert.DoesNotContain("can you hear me", state);
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task APlace_IsTheOneOfTheServer_AndTheNumberGoesToWhoIsNear()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana", 120), b = await s.EnterAsync("b", "Bea", 124), c = await s.EnterAsync("c", "Carl", 900);
        string ana = await OfficialBankTests.Number(s, a), bea = await OfficialBankTests.Number(s, b), carl = await OfficialBankTests.Number(s, c);
        await s.State(a, "place", w => w.Map(3).Text("to").Text(carl).Text("x").Int(-5000).Text("p").Array(3).Int(1).Int(2).Int(3));
        string state = await s.State(c, "look", Chat(ana));
        Assert.Contains("k:place", state);
        Assert.Contains("d:780", state);  // how far it is, and not where
        Assert.DoesNotContain("p:[", state);
        string i = state.Split("{i:").Length > 1 ? state.Split("{i:")[1].Split(',', '}')[0] : "1";
        s.Order(c, "mark", w => w.Map(2).Text("number").Text(ana).Text("i").Int(long.Parse(i)));
        await c.Until(() => Events(c, "mark").Any(), "the place does not go to the map");
        Assert.StartsWith("120|0|", Events(c, "mark").Last());
        s.Order(b, "mark", w => w.Map(2).Text("number").Text(ana).Text("i").Int(long.Parse(i)));  // one of a conversation of others
        await b.Quiet(200);
        Assert.Empty(Events(b, "mark"));

        await s.State(a, "share", wait: Pause);
        Assert.Equal("shared|true|Bea", await s.Hear(a, "shared"));
        Assert.Contains("k:card", await s.State(b, "look", Chat(ana)));
        Assert.DoesNotContain("k:card", await s.State(c, "look", Chat(ana)));
        await s.State(c, "share");
        await s.Hear(c, "shared_none");

        s.Do($"/text {b.Number} {carl} hello");
        await c.Until(() => Events(c, "arrived").Any(e => e.EndsWith("hello")), "another resource cannot send");
        s.Do($"/text {b.Number} 0000000 hello");
        await c.Until(() => s.Log.Any(l => l.Contains("text\tfalse")), "a number of nobody");
        Assert.Empty(s.Complaints);
    }

    /// <summary>One calls, the other answers, and only then they are in the same call. Who hangs up ends it for the two.</summary>
    [Fact]
    public async Task ACall_JoinsTheTwo_UntilOneHangsUp()
    {
        await using OfficialScript s = Open("rings = 30", "rings = 1");
        (ScriptClient a, ScriptClient b, string ana, string bea) = await Two(s);
        int Call(string id) => s.Server.Relay.CallOf(id);
        string? Said(ScriptClient c) => Events(c, "call").LastOrDefault();
        await s.State(b, "look");
        Assert.Contains("talking:false", await s.State(a, "call", Of(bea)));
        await b.Until(() => Said(b)?.StartsWith("asks|" + ana, StringComparison.Ordinal) == true, $"it rings: {Said(b)}");
        Assert.StartsWith("rings|" + bea, Said(a), StringComparison.Ordinal);
        Assert.Equal((0, 0), (Call("a"), Call("b")));
        await s.State(a, "answer");  // who calls cannot answer for the other one
        Assert.Equal((0, 0), (Call("a"), Call("b")));

        Assert.Contains("talking:true", await s.State(b, "answer"));
        await a.Until(() => Said(a)?.StartsWith("talks|", StringComparison.Ordinal) == true, "they answered");
        Assert.True(Call("a") > 0 && Call("a") == Call("b"));
        await s.State(a, "call", Of(bea), wait: Pause);
        await s.Hear(a, "calling");
        await Task.Delay(1100);
        Assert.True(Call("a") > 0, "the time of the ringing does not cut who is talking");
        b.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "hang"));
        await b.Pump();
        await a.Until(() => Said(a)?.StartsWith("ends|", StringComparison.Ordinal) == true, "they hung up");
        Assert.Equal((0, 0), (Call("a"), Call("b")));
        Assert.DoesNotContain("missed", await s.State(b, "look", Chat(ana)));

        // Nobody answers: the one who called is told, and the other one finds it later.
        await s.State(a, "call", Of(bea), wait: Pause);
        await a.Until(() => Said(a)?.StartsWith("nobody|", StringComparison.Ordinal) == true, "nobody answered");
        Assert.Contains("k:missed", await s.State(b, "look", Chat(ana)));

        // Somebody who blocked them hears nothing, and who calls is not told why.
        await s.State(b, "block", w => w.Map(2).Text("number").Text(ana).Text("on").Bool(true), wait: Pause);
        int before = Events(b, "call").Count();
        await s.State(a, "call", Of(bea), wait: Pause);
        await a.Until(() => Events(a, "call").Count(e => e.StartsWith("nobody|", StringComparison.Ordinal)) == 2, "it only rings");
        await b.Quiet();
        Assert.Equal(before, Events(b, "call").Count());

        // The one who leaves hangs up.
        await s.State(b, "block", w => w.Map(2).Text("number").Text(ana).Text("on").Bool(false), wait: Pause);
        await s.State(a, "call", Of(bea), wait: Pause);
        await s.State(b, "answer");
        Assert.True(Call("a") > 0);
        s.Server.Host.KickPlayer("b", "bye");
        await a.Until(() => Call("a") == 0, "the other one left");
        await s.State(a, "call", Of(bea), wait: Pause);
        await s.Hear(a, "not_here");
        Assert.Empty(s.Complaints);
    }
}
