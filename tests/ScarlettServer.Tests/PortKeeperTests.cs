using System.IO;
using System.Net;
using Xunit;
using ScarlettServer.Services.Ports;

namespace ScarlettServer.Tests;

/// <summary>The server asks the router to open its ports. The router is always one of these tests: none of them speaks with the one of the house.</summary>
public sealed class PortKeeperTests
{
    private const string Mine = "Scarlett abc";

    private static PortKeeper Keeper(FakeRouter? router, int renewMs = 60_000, int retryMs = 60_000) => new()
    {
        Ways = () => router is null ? [] : [router.Way],
        Patience = TimeSpan.FromMilliseconds(700), Renewal = TimeSpan.FromMilliseconds(renewMs), Retry = TimeSpan.FromMilliseconds(retryMs),
    };

    private static async Task<RouterReport> AskAsync(PortKeeper keeper, string name = Mine)
    {
        keeper.Start(27020, 27019, name);
        await UntilAsync(() => keeper.Report.State != RouterState.Looking);
        return keeper.Report;
    }

    private static async Task UntilAsync(Func<bool> done)
    {
        for (int i = 0; i < 400 && !done(); i++) await Task.Delay(25);
        Assert.True(done());
    }

    [Fact]
    public async Task ThePorts_OpenForAnHour_AndCloseWithTheServer()
    {
        using var router = new FakeRouter();
        using PortKeeper keeper = Keeper(router);

        RouterReport report = await AskAsync(keeper);

        Assert.Equal((RouterState.Open, AddressKind.Public), (report.State, report.OutsideKind));
        Assert.Equal(new("127.0.0.1", "27020", Mine, 3600), router.Entries["TCP 27020"]);
        Assert.Equal(new("127.0.0.1", "27019", Mine, 3600), router.Entries["UDP 27019"]);
        await keeper.StopAsync();
        Assert.Empty(router.Entries);
        Assert.Equal(RouterState.Off, keeper.Report.State);
    }

    [Fact]
    public async Task WithoutNetworks_NothingIsAsked()
    {
        using var keeper = new PortKeeper();
        keeper.Start(27020, 27019, Mine);
        Assert.Equal(RouterState.Off, keeper.Report.State);

        using PortKeeper alone = Keeper(null);
        Assert.Equal(RouterState.NoNetwork, (await AskAsync(alone)).State);
    }

    [Fact]
    public async Task WhatTheOwnerOpenedByHand_StaysWhenTheServerCloses()
    {
        using var router = new FakeRouter();
        var byHand = new FakeRouter.Entry("127.0.0.1", "27020", "my server", 0);
        router.Entries["TCP 27020"] = byHand;
        using PortKeeper keeper = Keeper(router);

        Assert.Equal(RouterState.Open, (await AskAsync(keeper)).State);
        Assert.DoesNotContain("AddPortMapping TCP 27020", router.Orders);
        await keeper.StopAsync();

        Assert.Equal(byHand, Assert.Single(router.Entries).Value);
    }

    [Fact]
    public async Task ThePortOfAnotherPc_IsNotTakenFromIt()
    {
        using var router = new FakeRouter();
        var other = new FakeRouter.Entry("192.168.1.40", "27019", "console", 0);
        router.Entries["UDP 27019"] = other;
        using PortKeeper keeper = Keeper(router);

        RouterReport report = await AskAsync(keeper);

        Assert.Equal((RouterState.Taken, "UDP 27019 > 192.168.1.40"), (report.State, report.Detail));
        await keeper.StopAsync();
        Assert.Equal(other, Assert.Single(router.Entries).Value);  // and the TCP that was opened is given back
    }

    [Fact]
    public async Task WhenThisPcChangesItsAddress_TheOldRuleOfTheServerGoes()
    {
        using var router = new FakeRouter();
        router.Entries["TCP 27020"] = new("192.168.1.9", "27020", Mine, 0);
        using PortKeeper keeper = Keeper(router);

        Assert.Equal(RouterState.Open, (await AskAsync(keeper)).State);
        Assert.Equal("127.0.0.1", router.Entries["TCP 27020"].Client);
    }

    [Fact]
    public async Task ARouterThatOnlyOpensForever_IsAlsoClosed()
    {
        using var router = new FakeRouter { OnlyForever = true };
        using PortKeeper keeper = Keeper(router);

        Assert.Equal(RouterState.Open, (await AskAsync(keeper)).State);
        Assert.Equal(0, router.Entries["UDP 27019"].Seconds);
        await keeper.StopAsync();
        Assert.Empty(router.Entries);
    }

    [Fact]
    public async Task ARouterThatSaysNo_IsToldWithItsWords_OnOneLine()
    {
        using var router = new FakeRouter { RefusesWith = 606 };
        using PortKeeper keeper = Keeper(router);

        RouterReport report = await AskAsync(keeper);

        Assert.Equal((RouterState.Refused, "TCP 27020: 606 Not authorized here"), (report.State, report.Detail));
    }

    [Fact]
    public async Task ARouterThatSaysYesAndDoesNothing_IsFoundOut()
    {
        using var router = new FakeRouter { SaysYesAndDoesNothing = true };
        using PortKeeper keeper = Keeper(router);
        Assert.Equal(RouterState.Refused, (await AskAsync(keeper)).State);
    }

    [Theory]
    [InlineData("192.168.0.14", AddressKind.Home)]
    [InlineData("100.72.3.1", AddressKind.Provider)]
    [InlineData("", AddressKind.None)]
    [InlineData("::1", AddressKind.None)]
    public async Task TheAddressOfTheRouter_TellsWhoElseIsInTheMiddle(string outside, AddressKind kind)
    {
        using var router = new FakeRouter { Outside = outside };
        using PortKeeper keeper = Keeper(router);
        RouterReport report = await AskAsync(keeper);
        Assert.Equal((RouterState.Open, kind), (report.State, report.OutsideKind));
    }

    [Theory]
    [InlineData("http://192.0.2.1/igd.xml")]
    [InlineData("https://127.0.0.1/igd.xml")]
    [InlineData("http://localhost/igd.xml")]
    [InlineData("file:///c:/windows/win.ini")]
    [InlineData("nothing")]
    public async Task ARouterThatSendsToAnotherPlace_IsNotFollowed(string location)
    {
        using var router = new FakeRouter { Location = location };
        using PortKeeper keeper = Keeper(router);
        Assert.Equal(RouterState.NoRouter, (await AskAsync(keeper)).State);
        Assert.Empty(router.Orders);
    }

    [Fact]
    public async Task OrdersForAnotherPlace_AreNotSent()
    {
        using var router = new FakeRouter { ControlUrl = "http://192.0.2.1/control" };
        using PortKeeper keeper = Keeper(router);
        Assert.Equal(RouterState.NoRouter, (await AskAsync(keeper)).State);
    }

    [Fact]
    public async Task SomebodyElseOfTheNetwork_IsNotTheRouter()
    {
        using var router = new FakeRouter { AnswersFrom = IPAddress.Parse("127.0.0.2") };
        using PortKeeper keeper = Keeper(router);
        Assert.Equal(RouterState.NoRouter, (await AskAsync(keeper)).State);
    }

    [Theory]
    [InlineData("<?xml version=\"1.0\"?><!DOCTYPE r [<!ENTITY a \"b\">]>")]
    [InlineData("endless")]
    public async Task AnAnswerThatIsNotOne_IsLeft(string before)
    {
        using var router = new FakeRouter { Before = before == "endless" ? $"<?xml version=\"1.0\"?><!--{new string('a', 2_000_000)}-->" : before };
        using PortKeeper keeper = Keeper(router);
        Assert.Equal(RouterState.NoRouter, (await AskAsync(keeper)).State);
    }

    [Fact]
    public async Task AfterTheRouterRestarts_ThePortsOpenAgain()
    {
        using var router = new FakeRouter();
        using PortKeeper keeper = Keeper(router, renewMs: 60);
        await AskAsync(keeper);

        router.Entries.Clear();

        await UntilAsync(() => router.Entries.Count == 2);
    }

    [Fact]
    public async Task ASlowRouter_HoldsNobody()
    {
        using var router = new FakeRouter { Slow = TimeSpan.FromSeconds(30) };
        using PortKeeper keeper = Keeper(router);
        long started = Environment.TickCount64;
        keeper.Start(27020, 27019, Mine);
        Assert.Equal(RouterState.Looking, keeper.Report.State);
        await Task.Delay(150);
        await keeper.CloseAsync();
        Assert.True(Environment.TickCount64 - started < 5000);
    }

    [Fact]
    public async Task ClosingAndOpeningInARow_LeavesThePortsOpen()
    {
        using var router = new FakeRouter();
        using PortKeeper keeper = Keeper(router);
        for (int i = 0; i < 5; i++)
        {
            keeper.Start(27020, 27019, Mine);
            _ = keeper.StopAsync();
        }
        Assert.Equal(RouterState.Open, (await AskAsync(keeper)).State);
        Assert.Equal(2, router.Entries.Count);
    }

    [Theory]
    [InlineData("8.8.8.8", AddressKind.Public)]
    [InlineData("172.15.0.1", AddressKind.Public)]
    [InlineData("172.31.9.9", AddressKind.Home)]
    [InlineData("10.0.0.1", AddressKind.Home)]
    [InlineData("169.254.1.1", AddressKind.Home)]
    [InlineData("100.63.255.255", AddressKind.Public)]
    [InlineData("100.64.0.0", AddressKind.Provider)]
    [InlineData("100.127.255.255", AddressKind.Provider)]
    [InlineData("100.128.0.0", AddressKind.Public)]
    [InlineData("192.0.0.2", AddressKind.Provider)]
    [InlineData("127.0.0.1", AddressKind.None)]
    [InlineData("239.255.255.250", AddressKind.None)]
    [InlineData("2001:db8::1", AddressKind.None)]
    public void EachAddress_IsOfItsKind(string address, AddressKind kind) => Assert.Equal(kind, NetworkWay.KindOf(IPAddress.Parse(address)));

    [Theory]
    [InlineData("192.168.1.5", "192.168.1.1", 24, true)]
    [InlineData("192.168.2.5", "192.168.1.1", 24, false)]
    [InlineData("10.1.2.3", "10.1.3.1", 23, true)]
    public void TheRouter_IsInTheSameNetwork(string a, string b, int prefix, bool same) => Assert.Equal(same, NetworkWay.SameNetwork(IPAddress.Parse(a), IPAddress.Parse(b), prefix));

    /// <summary>Only the programs speak with the router of the house. In a class that the tests also use, a test would open ports in it.</summary>
    [Fact]
    public void OnlyThePrograms_GiveTheRealNetworks()
    {
        string root = OfficialScript.Repo;
        string[] users = [.. Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}tests{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f).Contains("Ports.Ways = NetworkWay.OfThisComputer")).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal)];
        Assert.Equal(["App.xaml.cs", "MainWindow.xaml.cs", "Program.cs"], users);
    }
}
