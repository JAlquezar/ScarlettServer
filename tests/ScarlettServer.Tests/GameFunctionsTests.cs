using ScarlettServer.Services;
using ScarlettServer.Services.Net;
using ScarlettServer.Services.Scripting;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>Which functions of the game the resources can call: all from the start, and the server closes them while people play.</summary>
public sealed class GameFunctionsTests
{
    private static void Do(UdpTestServer srv, string line) => Assert.True(ConsoleCommandProcessor.TryExecute(line, srv.Host, srv.Config), line);
    private static string? Last(ScriptClient c, string convar) => c.Of(ScriptMessageKind.Convar).LastOrDefault(m => m.Name == convar)?.Text;

    [Fact]
    public async Task AllOfThem_UntilSomebodyClosesOne()
    {
        await using var srv = new UdpTestServer(c => c.BaseResources = "off");
        ScriptClient a = await ScriptClient.EnterAsync(srv, "a", "Ana");
        await a.Until(() => Last(a, GameFunctionOption.Convar) == "all" && Last(a, GameFunctionOption.OffConvar) == "", "all of them from the start");

        Do(srv, "/natives off SetEntityLodDist");
        Do(srv, "/natives off AddExplosion");
        await a.Until(() => Last(a, GameFunctionOption.OffConvar) == "AddExplosion,SetEntityLodDist", "two closed");
        Do(srv, "/natives on addexplosion");
        await a.Until(() => Last(a, GameFunctionOption.OffConvar) == "SetEntityLodDist", "one open again");
        Do(srv, "/natives checked");
        await a.Until(() => Last(a, GameFunctionOption.Convar) == "checked", "only the reviewed ones");
        Assert.Equal(("checked", "SetEntityLodDist"), (srv.Config.Natives, srv.Config.NativesOff));

        ScriptClient b = await ScriptClient.EnterAsync(srv, "b", "Bea");
        await b.Until(() => Last(b, GameFunctionOption.Convar) == "checked" && Last(b, GameFunctionOption.OffConvar) == "SetEntityLodDist", "whoever enters later has the same");
        Do(srv, "/natives");
        Do(srv, "/natives all");
        await a.Until(() => Last(a, GameFunctionOption.Convar) == "all", "all again");
    }

    [Theory]
    [InlineData("A,B", "c", false, "A,B,c")]
    [InlineData("A,B", "b", false, "A,b")]
    [InlineData("A,B", "a", true, "B")]
    [InlineData("A", "bad name;", false, "A")]
    [InlineData(null, "A", false, "A")]
    public void TheListOfClosedOnes(string? list, string name, bool open, string expected) => Assert.Equal(expected, GameFunctionOption.With(list, name, open));
}
