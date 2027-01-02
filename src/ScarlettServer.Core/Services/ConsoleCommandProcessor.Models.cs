using ScarlettServer.Services.OwnModels;

namespace ScarlettServer.Services;

/// <summary>/model: from a scene of Blender to something that scripts and maps can put in the game.</summary>
public static partial class ConsoleCommandProcessor
{
    private static int _modelling;

    private static void Model(string what, string value, ServerApiHost host, Action? onUiRefresh)
    {
        string resources = host.Resources.DirectoryPath;
        switch (what.ToLowerInvariant())
        {
            case "add" when value.Length > 0: AddModel(value, host, onUiRefresh); return;
            case "list" or "":
                IReadOnlyList<string> names = OwnModelFolder.Names(resources);
                host.EmitLog("ADMIN", "cmd", names.Count == 0 ? I18n.T("str.model.none") : I18n.F("str.model.list", names.Count, OwnModelFolder.Resource, string.Join(", ", names)));
                return;
            case "remove" when value.Length > 0:
                bool gone = OwnModelFolder.Remove(resources, value.ToLowerInvariant());
                host.EmitLog(gone ? "ADMIN" : "WARN", "cmd", I18n.F(gone ? "str.model.removed" : "str.model.unknown", value));
                if (!gone) return;
                host.Logs.WriteAudit("Console", "model remove", value, "");
                RestartModels(host, onUiRefresh);
                return;
            default: host.EmitLog("WARN", "cmd", "Usage: /model [add <file.glb> [solid]|list|remove <name>]"); return;
        }
    }

    /// <summary>A large scene takes a while: the server goes on meanwhile, and the answer comes at the end.</summary>
    private static void AddModel(string typed, ServerApiHost host, Action? onUiRefresh)
    {
        if (Interlocked.Exchange(ref _modelling, 1) == 1) { host.EmitLog("WARN", "cmd", I18n.T("str.model.busy")); return; }
        _ = Task.Run(() =>
        {
            try
            {
                (string path, bool solid) = ModelConverter.Asked(typed);
                ConvertedModel model = ModelConverter.Convert(host.MayRead(FileOf(path, host.Resources.DirectoryPath)) ?? throw new ModelException("not_here"), solid: solid);
                string file = OwnModelFolder.Save(host.Resources.DirectoryPath, model);
                host.EmitLog("ADMIN", "cmd", I18n.F("str.model.made", model.Name, ModelConverter.Metres(model.Size), model.Faces, model.Boxes, file));
                foreach (string note in model.Notes) host.EmitLog("WARN", "cmd", "  " + note);
                host.EmitLog("ADMIN", "cmd", I18n.F("str.model.use", model.Name));
                host.Logs.WriteAudit("Console", "model add", model.Name, typed);
                RestartModels(host, onUiRefresh);
            }
            catch (ModelException ex) { host.EmitLog("WARN", "cmd", $"/model add: {ex.Message}"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { host.EmitLog("ERROR", "cmd", $"/model add: {ex.Message}"); }
            catch (Exception ex) { host.EmitLog("ERROR", "cmd", $"/model add: {ex.GetType().Name}: {ex.Message}"); }
            finally { Volatile.Write(ref _modelling, 0); }
        });
    }

    /// <summary>As it is written, or from the folder of the server, where its resources are.</summary>
    private static string FileOf(string typed, string resources)
    {
        if (File.Exists(typed) || Path.IsPathRooted(typed)) return typed;
        string beside = Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(resources)) ?? "", typed);
        return File.Exists(beside) ? beside : typed;
    }

    private static void RestartModels(ServerApiHost host, Action? onUiRefresh)
    {
        host.Resources.ScanAndReload();
        host.SetResourceWanted(OwnModelFolder.Resource, true);  // one that is running starts again
        onUiRefresh?.Invoke();
    }
}
