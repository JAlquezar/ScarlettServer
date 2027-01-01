using ScarlettServer.Services.Testing;

namespace ScarlettServer.Services;

public static partial class ConsoleCommandProcessor
{
    private static int _testing;

    /// <summary>It takes some seconds, in a world of its own: the server goes on meanwhile, and the answer comes at the end.</summary>
    private static void TestResource(string name, ServerApiHost apiHost)
    {
        if (apiHost.Resources.Find(name) is null) { apiHost.EmitLog("WARN", "cmd", I18n.F("str.rtest.unknown", name)); return; }
        if (Interlocked.Exchange(ref _testing, 1) == 1) { apiHost.EmitLog("WARN", "cmd", I18n.T("str.rtest.busy")); return; }
        apiHost.EmitLog("ADMIN", "cmd", I18n.F("str.rtest.begin", name));
        _ = Task.Run(async () =>
        {
            try
            {
                ResourceTestReport report = await ResourceTest.RunAsync(name, apiHost.Resources.Find).ConfigureAwait(false);
                foreach ((bool bad, string text) in ResourceTest.Lines(report)) apiHost.EmitLog(bad ? "WARN" : "ADMIN", "cmd", text);
            }
            catch (Exception ex) { apiHost.EmitLog("ERROR", "cmd", $"/resource test {name}: {ex.GetType().Name}: {ex.Message}"); }
            finally { Volatile.Write(ref _testing, 0); }
        });
    }
}
