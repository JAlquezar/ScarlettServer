using System.IO;
using ScarlettServer.Services.Import;

namespace ScarlettServer.Services;

public sealed partial class ServerApiHost
{
    private int _analyzing;

    /// <summary>Reads the folder of a server of FiveM or VI-MP and leaves a report beside the configuration. Nothing of that folder runs. See /import.</summary>
    public void AnalyzeServer(string folder)
    {
        if (Interlocked.Exchange(ref _analyzing, 1) == 1) { EmitLog("WARN", "import", I18n.T("str.import.busy")); return; }
        _ = Task.Run(() =>
        {
            try
            {
                ImportAnalysis a = ServerImport.Analyze(folder.Trim().Trim('"'));
                foreach (ImportedResource r in a.Resources.Where(r => r.Verdict != ImportVerdict.Works).Take(20)) EmitLog("INFO", "import", $"{r.Id}: {ImportReport.Name(r.Verdict)}");
                EmitLog("INFO", "import", ImportReport.Summary(a));
                EmitLog("INFO", "import", I18n.F("str.import.saved", ImportReport.Save(a, Path.Combine(BaseDirectory, "reports"))));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Text.RegularExpressions.RegexMatchTimeoutException)
            {
                EmitLog("ERROR", "import", I18n.F("str.import.failed", ex.Message));
            }
            finally { Interlocked.Exchange(ref _analyzing, 0); }
        });
    }
}
