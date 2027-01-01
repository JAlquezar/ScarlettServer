using System.Globalization;
using System.IO;
using System.Text;

namespace ScarlettServer.Services.Import;

/// <summary>The analysis as a document that a person reads, in the language of the server.</summary>
public static class ImportReport
{
    public static string Name(ImportVerdict v) => I18n.T(v switch { ImportVerdict.Works => "str.import.works", ImportVerdict.Partly => "str.import.partly", _ => "str.import.no" });

    public static string Summary(ImportAnalysis a) => I18n.F("str.import.summary", a.Resources.Count, a.Count(ImportVerdict.Works), a.Count(ImportVerdict.Partly), a.Count(ImportVerdict.No));

    public static string Write(ImportAnalysis a)
    {
        var o = new StringBuilder();
        o.Append("# ").AppendLine(I18n.T("str.import.title")).AppendLine();
        o.AppendLine(Summary(a)).AppendLine();
        o.AppendLine(I18n.T("str.import.howRead")).AppendLine();
        o.AppendLine(I18n.T("str.import.world")).AppendLine();
        if (a.Server.Count + a.Absent.Count > 0)
        {
            o.Append("## ").AppendLine(I18n.T("str.import.server")).AppendLine();
            foreach (ImportNote n in a.Server) o.Append("- ").AppendLine(Say(n));
            if (a.Absent.Count > 0) o.Append("- ").AppendLine(I18n.F("str.import.absent", string.Join(", ", a.Absent.Select(Code))));
            o.AppendLine();
        }
        o.Append("## ").AppendLine(I18n.T("str.import.resources")).AppendLine();
        o.AppendLine(I18n.T("str.import.columns")).AppendLine("|---|---|---|---|");
        foreach (ImportedResource r in a.Resources)
        {
            string on = r.Started is null ? "-" : I18n.T(r.Started.Value ? "str.import.yes" : "str.import.noWord");
            o.Append(CultureInfo.InvariantCulture, $"| {Code(r.Id)} | {on} | {Name(r.Verdict)} | {Notes(r)} |").AppendLine();
        }
        return o.ToString();
    }

    private static string Notes(ImportedResource r)
    {
        // The functions go together: one line for each would hide the rest.
        var lines = new List<string>();
        lines.AddRange(r.Notes.Where(n => !IsFunction(n)).Select(Say));
        foreach (var group in r.Notes.Where(IsFunction).GroupBy(n => (n.Key, Why: n.Args[1])))
        {
            string[] names = [.. group.Select(n => Code(n.Args[0]))];
            string list = string.Join(", ", names.Take(12)) + (names.Length > 12 ? $" (+{names.Length - 12})" : "");
            lines.Add(I18n.F(group.Key.Key, list, group.Key.Why.Length > 0 ? group.Key.Why : I18n.T("str.import.nobody")));
        }
        if (r.SqlFiles.Count > 0) lines.Add(I18n.F("str.import.sql", string.Join(", ", r.SqlFiles.Select(Code))));
        return lines.Count == 0 ? "-" : string.Join(" ", lines);
    }

    /// <summary>One note on its own, as it goes in a line of the console.</summary>
    public static string Tell(ImportNote n) => I18n.F(n.Key, [.. n.Args.Select((a, i) => IsFunction(n) && i == 1 && a.Length == 0 ? I18n.T("str.import.nobody") : a)]).TrimEnd();

    private static bool IsFunction(ImportNote n) => n.Key is "str.import.function" or "str.import.functionAsked" or "str.import.functionIdle";
    private static string Say(ImportNote n) => n.Args.Length == 0 ? I18n.T(n.Key) : I18n.F(n.Key, [.. n.Args.Select(Code)]);

    /// <summary>Names come from files of others: nothing in them may become a link, a heading or another cell.</summary>
    private static string Code(string text) => "`" + new string([.. text.Where(c => c is not ('`' or '|') && !char.IsControl(c)).Take(120)]) + "`";

    public static string Save(ImportAnalysis a, string folder)
    {
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, $"import-{DateTime.Now:yyyyMMdd-HHmmss}.md");
        File.WriteAllText(file, Write(a), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return file;
    }
}
