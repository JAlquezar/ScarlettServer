using ScarlettServer.Services.Bazaar;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services;

/// <summary>/bazaar, for the servers without a window. It asks the hub, so its answers come a moment later.</summary>
public static partial class ConsoleCommandProcessor
{
    /// <summary>/resource usage: what each resource spends on the server, the one that works most first.</summary>
    private static void SayUsage(ServerApiHost apiHost)
    {
        if (apiHost.ScriptWorld is not { } world) { apiHost.EmitLog("WARN", "cmd", "Resources: the new engine is off, and it is the one that counts."); return; }
        _ = Task.Run(async () =>
        {
            try
            {
                IReadOnlyList<ResourceUsage> all = await world.Ask(world.Usage);
                apiHost.EmitLog("ADMIN", "cmd", $"Resources: {all.Count}, {all.Sum(u => u.CpuMs):0.0} ms of each second, {all.Sum(u => (double)u.MemoryBytes) / (1 << 20):0.0} MB");
                foreach (ResourceUsage u in all)
                    apiHost.EmitLog("ADMIN", "cmd", $"  {u.Name,-26} {u.CpuMs,7:0.00} ms/s {u.MemoryBytes / 1024.0,8:0} KB {u.Threads,4} threads{(u.Cuts > 0 ? $", cut {u.Cuts} times" : "")}{(u.Errors > 0 ? $", {u.Errors} errors" : "")}");
            }
            catch (OperationCanceledException) { apiHost.EmitLog("WARN", "cmd", "Resources: the engine is closing."); }
        });
    }

    /// <summary>/resource new empty|page|phone name [js]</summary>
    private static void NewResource(string about, ServerApiHost apiHost, Action? onUiRefresh)
    {
        string[] words = about.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length is not (2 or 3) || (words.Length == 3 && words[2].ToLowerInvariant() is not ("js" or "lua")))
        {
            apiHost.EmitLog("WARN", "cmd", "Usage: /resource new <empty|page|phone> <name> [js]");
            return;
        }
        string kind = words[0].ToLowerInvariant(), name = words[1];
        if (Resources.ResourceTemplates.Create(apiHost.Resources.DirectoryPath, kind, name, words.Length == 3 && words[2].Equals("js", StringComparison.OrdinalIgnoreCase)) is { } why)
        {
            apiHost.EmitLog("WARN", "cmd", why);
            return;
        }
        apiHost.Resources.ScanAndReload();
        apiHost.SetResourceWanted(name, true);
        apiHost.Logs.WriteAudit("Console", "resource new", name, kind);
        apiHost.EmitLog("ADMIN", "cmd", $"Made {Path.Combine(apiHost.Resources.DirectoryPath, name)}. {(kind == "phone" ? "It has an icon in the phone" : $"Write /{name} in the game")}. When a file is saved, it starts again by itself");
        onUiRefresh?.Invoke();
    }

    private static void Bazaar(string what, string value, ServerApiHost host, Action? onUiRefresh)
    {
        BazaarAction? action = what.ToLowerInvariant() switch { "install" => BazaarAction.Install, "update" => BazaarAction.Update, "remove" => BazaarAction.Remove, _ => null };
        bool lists = what.Length == 0 || (value.Length > 0 && what.ToLowerInvariant() is "find" or "info");
        if (!lists && !what.Equals("trust", StringComparison.OrdinalIgnoreCase) && (action is null || value.Length == 0))
        {
            host.EmitLog("WARN", "cmd", "Usage: /bazaar [find <text>|info <id>|install <id>|update <id|all>|remove <id>|trust]");
            return;
        }
        _ = Task.Run(async () =>
        {
            try
            {
                if (what.Equals("trust", StringComparison.OrdinalIgnoreCase)) await host.TrustBazaarAsync(CancellationToken.None);
                if (action is null) Show(await host.ListBazaarAsync(CancellationToken.None), what, value, host);
                else if (action == BazaarAction.Update && value.Equals("all", StringComparison.OrdinalIgnoreCase)) await UpdateAllAsync(host);
                else await host.ChangeBazaarAsync(action.Value, value, null, CancellationToken.None);  // it says itself how it went
                onUiRefresh?.Invoke();
            }
            catch (Exception ex) { host.EmitLog("ERROR", "bazaar", $"[bazaar] {ex.Message}"); }
        });
    }

    private static async Task UpdateAllAsync(ServerApiHost host)
    {
        BazaarView view = await host.ListBazaarAsync(CancellationToken.None);
        BazaarRow[] old = [.. view.Frameworks.Concat(view.Rows).Where(r => r.CanUpdate)];
        if (old.Length == 0) host.EmitLog("ADMIN", "bazaar", "[bazaar] " + (view.State == BazaarState.Ok ? I18n.T("str.bz.all_updated") : view.Reason));
        foreach (BazaarRow row in old) await host.ChangeBazaarAsync(BazaarAction.Update, row.Item.Id, null, CancellationToken.None);
    }

    private static void Show(BazaarView view, string what, string value, ServerApiHost host)
    {
        void Say(string text) => host.EmitLog("ADMIN", "bazaar", "[bazaar] " + text);
        if (view.State != BazaarState.Ok) host.EmitLog("WARN", "bazaar", "[bazaar] " + view.Reason);
        BazaarRow[] all = [.. view.Frameworks, .. view.Rows];
        string language = I18n.CurrentCode;
        if (what.Equals("info", StringComparison.OrdinalIgnoreCase))
        {
            if (all.FirstOrDefault(r => r.Item.Id.Equals(value, StringComparison.OrdinalIgnoreCase)) is not { Item: var i } row) { Say(I18n.F("str.bz.no_notoffered_fmt", value)); return; }
            Say($"{i.Id} {i.Version} · {i.Title} · {string.Join(", ", i.Authors)} · {i.License}{State(row)}");
            Say(i.Summary(language));
            if (i.Limits(language).Length > 0) Say(I18n.F("str.bz.limits_fmt", i.Limits(language)));
            if (i.Homepage.Length > 0) Say(i.Homepage);
            return;
        }
        BazaarRow[] rows = all.Where(r => value.Length == 0 || $"{r.Item.Id} {r.Item.Title} {r.Item.Summary(language)} {string.Join(' ', r.Item.Tags)}".Contains(value, StringComparison.OrdinalIgnoreCase)).ToArray();
        foreach (BazaarRow r in rows) Say($"{r.Item.Id} {r.Item.Version} · {r.Item.Summary(language)}{State(r)}");
        foreach ((string id, string version) in view.Others.Where(_ => value.Length == 0)) Say($"{id} {version} · {I18n.T("str.bz.withdrawn")}");
        if (rows.Length == 0) Say(I18n.T("str.bz.nothing"));

        static string State(BazaarRow r) => r.Installed is null ? "" : r.CanUpdate ? $" · {I18n.F("str.bz.has_update_fmt", r.Installed)}" : $" · {I18n.T("str.bz.is_installed")}";
    }
}
