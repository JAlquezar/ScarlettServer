using System.IO;
using System.Text.Json;
using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>bazaar/scarlett-lab.</summary>
public sealed class OfficialLabTests
{
    private static string? Shown(ScriptClient c) => c.Got.Where(m => m.Kind == ScriptMessageKind.Event && m.Name == "scarlett-lab:show").Select(m => OfficialScript.Words(m.Data)).LastOrDefault();
    private static string[] Reports(OfficialScript s) => Directory.Exists(Path.Combine(s.Folder, "reports")) ? Directory.GetFiles(Path.Combine(s.Folder, "reports"), "*.md") : [];

    private static async Task Say(ScriptClient c, string order, string shows)
    {
        c.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: order));
        await c.Until(() => Shown(c)?.EndsWith('|' + shows) == true, $"'{order}' does not show '{shows}' but '{Shown(c)}'");
    }

    /// <summary>Ana and Bea may, and the report is in English in any computer.</summary>
    private static OfficialScript Open(string entities = "vehicles") => new("scarlett-lab", c => c.EntityAuthority = entities, prepare: host => File.WriteAllText(Path.Combine(host.BaseDirectory, "server.cfg"),
        "setr scarlett_language en\nadd_ace identifier.a command.lab allow\nadd_ace identifier.b command.lab allow\n"));

    [Fact]
    public async Task WithoutPermission_NothingBegins()
    {
        await using var s = new OfficialScript("scarlett-lab");
        ScriptClient a = await s.EnterAsync("a", "Ana");
        a.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "lab start"));
        await a.Quiet(400);
        Assert.Null(Shown(a));
    }

    [Fact]
    public async Task TheReport_HasTheAnswers_WhatWasSeen_AndWhatTheGameNoticed()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        await s.Ask(a, "lab yes", "not_started");
        await s.Ask(a, "lab start nothing", "no_test");
        await Say(a, "lab start", "draw");
        await s.Ask(a, "lab start", "already");
        await Say(a, "lab yes", "map");
        await Say(a, "lab no the mark | is not there", "page");
        await Say(a, "lab saltar", "key");
        a.Emit("scarlett-lab:note", new MpWriter().Array(2).Text("key").Text("key_came"));
        a.Emit("scarlett-lab:note", new MpWriter().Array(2).Text("car").Text("key_came"));  // it is not the one that is on
        a.Emit("scarlett-lab:note", new MpWriter().Array(2).Text("key").Text("title"));     // nor is this a note
        await Say(a, "lab sí", "car");
        Assert.Single(s.Server.Relay.Entities.GetAll());
        await Say(a, "lab yes", "thing");
        Assert.Empty(s.Server.Relay.Entities.GetAll());
        await Say(a, "lab back", "car");
        await Say(a, "lab yes", "thing");
        string saved = await s.Ask(a, "lab stop", "saved");
        Assert.StartsWith("saved|3|1|1|reports/", saved);
        string text = File.ReadAllText(Assert.Single(Reports(s)));
        foreach (string line in new[] { "| draw | Yes |  |  |", "| map | No | the mark   is not there |  |", "| page | Skipped |  |  |", "| key | Yes |  | the key arrived |", "| person | Not reached |", "| garage | Not possible | it needs scarlett-garage |", "version " + ServerApiHost.CurrentServerVersion })
            Assert.Contains(line, text);
        Assert.Empty(s.Complaints);
    }

    /// <summary>What the game says about its phone is long, and it is why the test exists.</summary>
    [Fact]
    public async Task ThePhone_TellsWhatItKnows_InThreeSteps()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        string state = "on 542x1174, texture found, " + new string('x', 300) + " end";
        await Say(a, "lab start phone", "phone");
        a.Emit("scarlett-lab:note", new MpWriter().Array(3).Text("phone").Text("phone_info").Text("state 9"));
        await Say(a, "lab yes", "screen");
        a.Emit("scarlett-lab:note", new MpWriter().Array(3).Text("screen").Text("phone_failed").Text("the game does not give a texture"));
        await Say(a, "lab no", "picture");
        a.Emit("scarlett-lab:note", new MpWriter().Array(3).Text("picture").Text("phone_info").Text(state));
        await Say(a, "lab yes", "ground");
        await s.Ask(a, "lab stop", "saved");
        string text = File.ReadAllText(Assert.Single(Reports(s)));
        foreach (string line in new[] { "| phone | Yes |  | phone: state 9 |", "| screen | No |  | the phone failed: the game does not give a texture |", $"| picture | Yes |  | phone: {state} |" })
            Assert.Contains(line, text);
        Assert.Empty(s.Complaints);
    }

    /// <summary>The icons in the phone of the game. The answers go back to the player too, so that one log has it all.</summary>
    [Fact]
    public async Task TheIconsOfThePhone_AreInTheReportAndInTheLogOfThePlayer()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        await Say(a, "lab start apps", "apps");
        a.Emit("scarlett-lab:note", new MpWriter().Array(3).Text("apps").Text("apps_info").Text("15 icons"));
        a.Emit("scarlett-lab:note", new MpWriter().Array(2).Text("apps").Text("apps_touched"));
        await Say(a, "lab yes", "icons");
        a.Emit("scarlett-lab:note", new MpWriter().Array(3).Text("icons").Text("apps_gone").Text("Phone (0x0000000B)"));
        a.Emit("scarlett-lab:note", new MpWriter().Array(3).Text("icons").Text("apps_locked").Text("Map (0x0000000C)"));
        await Say(a, "lab no it opens", "phone");
        await a.Until(() => a.Of(ScriptMessageKind.Event).Count(m => m.Name == "scarlett-lab:answered") == 2, "the answers do not go back to the player");
        await s.Ask(a, "lab stop", "saved");
        string text = File.ReadAllText(Assert.Single(Reports(s)));
        foreach (string line in new[] { "| apps | Yes |  | icons: 15 icons; the icon was touched |", "| icons | No | it opens | this icon goes away: Phone (0x0000000B); this icon is locked: Map (0x0000000C) |" })
            Assert.Contains(line, text);
        Assert.Empty(s.Complaints);
    }

    [Fact]
    public async Task LeavingHalfWay_KeepsWhatWasDone()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        await Say(a, "lab start", "draw");
        await Say(a, "lab yes", "map");
        s.Server.Host.KickPlayer("a", "bye");
        await b.Until(() => Reports(s).Length == 1, "the report is lost");
        Assert.Contains("| draw | Yes |", File.ReadAllText(Reports(s)[0]));
        await Say(b, "lab start person", "person");
        await s.Ask(b, "lab stop", "nothing");
        Assert.Single(Reports(s));
        await Say(b, "lab start", "draw");
        await Say(b, "lab no", "map");
        s.Do("/resource stop scarlett-lab");
        await b.Until(() => Reports(s).Length == 2, "stopping loses the report");
        Assert.Empty(s.Complaints);
    }

    /// <summary>What somebody wears can be asked at any time, also in the middle of a test, and it does not change the test.</summary>
    [Fact]
    public async Task TheClothes_AreAskedForInTheGameOfWhoeverAsks()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana"), b = await s.EnterAsync("b", "Bea", 5);
        string[] Asked(ScriptClient c) => [.. c.Got.Where(m => m.Kind == ScriptMessageKind.Event && m.Name == "scarlett-lab:clothes").Select(m => OfficialScript.Words(m.Data))];
        a.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "lab clothes"));
        await a.Until(() => Asked(a).Length == 1, "nobody asks the game");
        await Say(a, "lab start", "draw");
        a.Send(new ScriptMessage(ScriptMessageKind.ClientCommand, Text: "lab ropa pants 12"));
        await a.Until(() => Asked(a).Length == 2, "nobody asks the game in the middle of a test");
        Assert.Equal(["|", "pants|12"], Asked(a));
        Assert.Empty(Asked(b));
        await Say(a, "lab yes", "map");
        Assert.Empty(s.Complaints);
    }

    private static string Known(OfficialScript s) => Path.Combine(s.Folder, "reports", "functions.json");
    private static JsonElement Of(OfficialScript s, string side, string name) => JsonDocument.Parse(File.ReadAllText(Known(s))).RootElement.GetProperty(side).GetProperty(name);

    /// <summary>What somebody answers about a function is kept at once, and the next time it goes on with the ones that nobody has seen.</summary>
    [Fact]
    public async Task TheFunctions_AreKeptOneByOne_AndTheNextTimeItGoesOn()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        Assert.StartsWith("no_look|nothing|car, things", await s.Ask(a, "lab functions nothing", "no_look"));
        await Say(a, "lab functions", "client:CreateVehicle");
        await Say(a, "lab yes", "client:SetVehicleCustomPrimaryColour");
        Assert.Equal("seen", Of(s, "client", "CreateVehicle").GetProperty("result").GetString());
        Assert.Equal("CreateVehicle DeleteVehicle", Of(s, "client", "DeleteVehicle").GetProperty("with").GetString());
        await Say(a, "lab no it is | blue", "client:SetVehicleNumberPlateText");
        a.Emit("scarlett-lab:note", new MpWriter().Array(3).Text("client:SetVehicleNumberPlateText").Text("failed").Text("the game did not make the car"));
        await Say(a, "lab skip", "client:SetVehicleDirtLevel");
        JsonElement paint = Of(s, "client", "SetVehicleCustomPrimaryColour");
        Assert.Equal("fails", paint.GetProperty("result").GetString());
        Assert.Equal("it is | blue", paint.GetProperty("words").GetString());
        Assert.Equal(ServerApiHost.CurrentServerVersion, paint.GetProperty("version").GetString());
        Assert.DoesNotContain("SetVehicleNumberPlateText", File.ReadAllText(Known(s)));  // leaving it for another day is not having seen it
        Assert.StartsWith("saved|1|1|1|", await s.Ask(a, "lab stop", "saved"));
        Assert.StartsWith("progress|2|1|", await s.Hear(a, "progress", a.Got.Count - 3));
        string text = File.ReadAllText(Assert.Single(Reports(s)));
        Assert.Contains("| client:SetVehicleNumberPlateText | Skipped |  | the script failed: the game did not make the car |", text);
        Assert.DoesNotContain("SetVehicleDirtLevel", text);

        // It was seen in another turn, and what failed is looked at again. A group is gone over whole, and a name is where it begins.
        s.Do("/resource restart scarlett-lab");
        await a.Quiet(400);
        await Say(a, "lab functions", "client:SetVehicleCustomPrimaryColour");
        await s.Ask(a, "lab stop", "nothing");
        await Say(a, "lab functions car", "client:CreateVehicle");
        await s.Ask(a, "lab stop", "nothing");
        await Say(a, "lab functions rollupwindow", "client:RollDownWindow");
        await s.Ask(a, "lab stop", "nothing");
        Assert.Empty(s.Complaints);
    }

    /// <summary>A yes to a test of always also says that its functions were seen.</summary>
    [Fact]
    public async Task TheTests_AlsoCountForTheirFunctions()
    {
        await using OfficialScript s = Open();
        ScriptClient a = await s.EnterAsync("a", "Ana");
        await Say(a, "lab start", "draw");
        await Say(a, "lab yes", "map");
        Assert.Equal("seen", Of(s, "client", "DrawVimpText").GetProperty("result").GetString());
        Assert.Empty(s.Complaints);
    }

    /// <summary>The ones of the server, with what they leave behind taken away: a car, somebody that cannot walk, a star of the police.</summary>
    [Fact]
    public async Task TheFunctionsOfTheServer_AreDone_AndUndone()
    {
        await using OfficialScript s = Open("all");
        ScriptClient a = await s.EnterAsync("a", "Ana", 5);
        int Orders(string name) => a.Got.Count(m => m.Kind == ScriptMessageKind.Event && m.Name == ScriptWorld.OrderEvent && OfficialScript.Words(m.Data).StartsWith(name, StringComparison.Ordinal));
        await Say(a, "lab functions server", "server:SetEntityCoords");
        await a.Until(() => Orders("SetEntityCoords") == 1, "nobody was moved");
        await Say(a, "lab yes", "server:SetEntityHeading");
        await Say(a, "lab yes", "server:FreezeEntityPosition");
        await a.Until(() => Orders("FreezeEntityPosition") == 1, "they can walk");
        await Say(a, "lab yes", "server:SetPlayerWantedLevel");
        await a.Until(() => Orders("FreezeEntityPosition") == 2 && Orders("SetPlayerWantedLevel") == 1, "they still cannot walk");
        await Say(a, "lab yes", "server:CreateVehicle");
        await a.Until(() => Orders("SetPlayerWantedLevel") == 2, "the police still looks for them");
        Assert.Single(s.Server.Relay.Entities.GetAll());
        await Say(a, "lab no", "server:SetVehicleDoorsLocked");
        await Say(a, "lab yes", "server:SetPedIntoVehicle");
        Assert.Single(s.Server.Relay.Entities.GetAll());
        await Say(a, "lab yes", "server:CreatePed");
        await Say(a, "lab yes", "server:ScarlettPedTasks");
        Assert.Equal(2, s.Server.Relay.Entities.GetAll().Count);  // the guard, and the car that they go to
        await Say(a, "lab yes", "server:ScarlettStopStreetCar");
        Assert.Empty(s.Server.Relay.Entities.GetAll());
        await a.Until(() => s.Server.Host.ScriptWorld!.StreetWatched, "the street is not looked at");
        await Say(a, "lab yes", "server:TaskCombatPed");
        Assert.False(s.Server.Host.ScriptWorld!.StreetWatched);
        Assert.Equal(2, s.Server.Relay.Entities.GetAll().Count);
        await s.Ask(a, "lab yes", "saved");  // that was the last one
        Assert.Empty(s.Server.Relay.Entities.GetAll());
        Assert.Equal("fails", Of(s, "server", "SetVehicleCustomPrimaryColour").GetProperty("result").GetString());
        Assert.Equal("seen", Of(s, "server", "SetPedIntoVehicle").GetProperty("result").GetString());
        Assert.Empty(s.Complaints);
    }
}
