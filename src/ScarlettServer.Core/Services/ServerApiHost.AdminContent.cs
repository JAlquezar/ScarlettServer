using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using ScarlettServer.Services.Bazaar;
using ScarlettServer.Services.Resources;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services;

internal sealed record AdminBazaarInput(string? Action, string? Id);
internal sealed record AdminModuleInput(string? Id, bool? On, bool Copy = false);
internal sealed record AdminNewResourceInput(string? Kind, string? Name, bool Js = false);
internal sealed record AdminFrameworkInput(string? Id, bool Running);
internal sealed record AdminModInput(string? Id, string? Name, string? Version, string? Url, string? Sha256, bool? Required);

/// <summary>What the server has to play, from outside: its resources, its modules, the bazaar and the mods that the players download.</summary>
public sealed partial class ServerApiHost
{
    /// <summary>Something that takes its time. The panel asks how it goes.</summary>
    private sealed class Work : IProgress<double>
    {
        public required string Id { get; init; }
        public required string What { get; init; }
        public DateTimeOffset Since { get; } = DateTimeOffset.UtcNow;
        public double Progress { get; private set; }
        public bool? Ok { get; private set; }
        public string Message { get; private set; } = "";
        public void Report(double value) => Progress = Math.Clamp(value, 0, 1);
        public void End(bool ok, string message) => (Message, Progress, Ok) = (message, 1, ok);
    }

    private readonly ConcurrentDictionary<string, Work> _works = new();

    private async Task<AdminReply?> AnswerBazaarAsync(AdminAsk ask)
    {
        if (ask.Gets("/api/admin/bazaar/work"))
            return _works.TryGetValue(ask.Text("id"), out Work? work) ? AdminReply.Ok(new { ok = true, work.Id, work.What, work.Progress, done = work.Ok is not null, success = work.Ok == true, work.Message }) : AdminReply.Missing(I18n.T("str.api.not_there"));
        if (ask.Gets("/api/admin/bazaar"))
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            BazaarView view = await ListBazaarAsync(limit.Token);
            string language = ask.Text("language") is { Length: 2 } asked ? asked : _config.Language;
            object Show(BazaarRow r, bool set) => new
            {
                r.Item.Id, r.Item.Title, r.Item.Version, r.Item.Authors, r.Item.License, r.Item.Homepage, summary = r.Item.Summary(language), limits = r.Item.Limits(language), r.Item.Tags, r.Item.Needs, r.Item.Size, r.Item.Tested,
                r.Installed, r.CanUpdate, framework = set, running = r.Installed is not null && (set ? CoreOf(r.Item.Id)?.Running == true : Resources.IsRunning(r.Item.Id)),
            };
            return AdminReply.Ok(new { ok = true, state = view.State.ToString(), view.Reason, rows = view.Rows.Select(r => Show(r, false)), frameworks = view.Frameworks.Select(r => Show(r, true)), others = view.Others.Select(o => new { id = o.Id, version = o.Version }) });
        }
        if (ask.Posts("/api/admin/bazaar/trust"))
        {
            await TrustBazaarAsync(CancellationToken.None);
            return AdminReply.Done;
        }
        if (ask.Posts("/api/admin/bazaar/framework"))
        {
            AdminFrameworkInput which = ask.Read<AdminFrameworkInput>();
            return await SetFrameworkWantedAsync(which.Id ?? "", which.Running) ? AdminReply.Done : AdminReply.Missing(I18n.T("str.api.not_there"));
        }
        if (!ask.Posts("/api/admin/bazaar")) return null;

        AdminBazaarInput want = ask.Read<AdminBazaarInput>();
        if (!Enum.TryParse(want.Action, ignoreCase: true, out BazaarAction action) || !Enum.IsDefined(action)) return AdminReply.Needs("action");
        if (!BazaarItem.IsName(want.Id)) return AdminReply.Needs("id");
        foreach (Work old in _works.Values.Where(w => w.Ok is not null && w.Since < DateTimeOffset.UtcNow.AddMinutes(-30)).ToList()) _works.TryRemove(old.Id, out _);
        if (_works.Values.Count(w => w.Ok is null) >= 8) return new AdminReply(429, new { ok = false, message = I18n.T("str.files.busy") });
        var mine = new Work { Id = Guid.NewGuid().ToString("N"), What = $"{action} {want.Id}" };
        _works[mine.Id] = mine;
        _ = Task.Run(async () =>
        {
            try
            {
                BazaarOutcome end = await ChangeBazaarAsync(action, want.Id!, mine, _cts?.Token ?? CancellationToken.None);
                mine.End(end.Ok, end.Message);
            }
            catch (Exception ex)
            {
                mine.End(false, I18n.T("str.api.failed"));
                if (ex is not OperationCanceledException) EmitLog("ERROR", "bazaar", $"[bazaar] {want.Id}: {ex.GetType().Name}: {ex.Message}");
            }
        });
        return new AdminReply(202, new { ok = true, work = mine.Id });
    }

    private AdminReply? AnswerModules(AdminAsk ask)
    {
        if (ask.Gets("/api/admin/modules"))
            return AdminReply.Ok(new
            {
                ok = true,
                modules = BaseResources.Modules.Select(m => new { m.Id, on = m.Parts.Any(p => BaseResources.IsOn(_config, p)), parts = m.Parts.Select(p => new { id = p, state = StateOfBase(p), copied = IsCopy(p) }) }),
                others = BaseResources.Names.Except(BaseResources.Modules.SelectMany(m => m.Parts)).Select(n => new { id = n, on = BaseResources.IsOn(_config, n), state = StateOfBase(n) }),
            });
        if (!ask.Posts("/api/admin/modules")) return null;
        AdminModuleInput want = ask.Read<AdminModuleInput>();
        if (want.Copy)
        {
            if (CopyBaseResource(want.Id ?? "", ChangeFromOutside) is not { } copy) return AdminReply.Missing(I18n.T("str.api.not_there"));
            Logs.WriteAudit(RemoteActor, "module_copy", want.Id ?? "", string.Join(", ", copy.Copied));
            return AdminReply.Ok(new { ok = true, copied = copy.Copied, already = copy.Already });
        }
        if (want.On is not { } on) return AdminReply.Needs("on");
        if (!SetBaseResource(string.IsNullOrWhiteSpace(want.Id) ? null : want.Id, on, ChangeFromOutside)) return AdminReply.Missing(I18n.T("str.api.not_there"));
        Logs.WriteAudit(RemoteActor, on ? "module_on" : "module_off", want.Id ?? "*");
        return AdminReply.Done;
    }

    private async Task<AdminReply?> AnswerResourcesAsync(AdminAsk ask)
    {
        if (ask.Gets("/api/admin/resources"))
        {
            if (InMaintenance) Resources.ScanAndReload();
            HashSet<string> bought = FromBazaar();
            Dictionary<string, string> sets = FromFrameworks();
            return AdminReply.Ok(new
            {
                ok = true,
                kinds = ResourceTemplates.Kinds.Select(k => new { id = k, js = ResourceTemplates.HasJs(k) }),
                resources = Resources.GetAll().Select(r => new
                {
                    r.Id, r.Name, r.Version, r.Author, r.Description, r.SizeBytes, r.ClientDistribute, r.Running,
                    from = Resources.IsBase(r.Id) ? "scarlett" : sets.ContainsKey(r.Id) ? "framework" : bought.Contains(r.Id) ? "bazaar" : "own",
                    framework = sets.GetValueOrDefault(r.Id),
                    path = Resources.Find(r.Id) is { } f && !Resources.IsBase(r.Id) ? Path.GetRelativePath(BaseDirectory, f.Directory).Replace('\\', '/') : null,
                }),
            });
        }
        if (ask.Posts("/api/admin/resources/new"))
        {
            AdminNewResourceInput want = ask.Read<AdminNewResourceInput>();
            if (ResourceTemplates.Create(Resources.DirectoryPath, want.Kind ?? "", want.Name ?? "", want.Js) is { } why) return AdminReply.Wrong(why);
            Resources.ScanAndReload();
            SetResourceWanted(want.Name!, true);
            Logs.WriteAudit(RemoteActor, "resource_new", want.Name!, want.Kind!);
            return AdminReply.Ok(new { ok = true, path = $"{ServerFiles.Resources}/{want.Name}" });
        }
        if (ask.Posts("/api/admin/resources/restart"))
        {
            string id = ask.Read<AdminResourceStateRequest>().Id?.Trim() ?? "";
            if (Resources.Find(id) is null) return AdminReply.Missing(I18n.T("str.api.not_there"));
            if (Resources.IsRunning(id)) await StopAndWaitAsync(id);
            SetResourceWanted(id, true);
            Logs.WriteAudit(RemoteActor, "resource_restart", id);
            return AdminReply.Done;
        }
        return null;
    }

    private async Task<AdminReply?> AnswerModsAsync(AdminAsk ask)
    {
        if (ask.Gets("/api/admin/mods")) return AdminReply.Ok(new { ok = true, enforce = _config.EnforceRequiredMods, mods = _config.RequiredMods, template = SaveTemplate.GetInfo() });
        if (ask.Method != "POST") return null;
        string what = ask.Path["/api/admin/mods".Length..];
        switch (what)
        {
            case "/scan":
                ScanMods();
                break;
            case "/catalog":
                using (var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
                {
                    try
                    {
                        string hub = await HubUrlAsync(limit.Token);
                        IReadOnlyList<ServerModEntry> offered = string.IsNullOrWhiteSpace(hub) ? [] : await MasterBackendClient.FetchBackendModsCatalogAsync(hub, limit.Token);
                        ChangeFromOutside(() => _config.RequiredMods.AddRange(offered.Where(o => _config.RequiredMods.All(m => !m.Id.Equals(o.Id, StringComparison.OrdinalIgnoreCase)))));
                    }
                    catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or OperationCanceledException or System.Text.Json.JsonException) { return new AdminReply(502, new { ok = false, message = I18n.T("str.srv.master_none_err") }); }
                }
                break;
            case "/add":
                AdminModInput add = ask.Read<AdminModInput>();
                if (Hosted is not null) return new AdminReply(403, new { ok = false, message = I18n.T("str.hosted.no_programs") });
                if (string.IsNullOrWhiteSpace(add.Name) || add.Name.Length > 80) return AdminReply.Needs("name");
                if (!Uri.TryCreate(add.Url, UriKind.Absolute, out Uri? from) || from.Scheme != Uri.UriSchemeHttps) return AdminReply.Needs("url (https)");
                if (add.Sha256 is not { Length: 64 } sha || !sha.All(char.IsAsciiHexDigit)) return AdminReply.Needs("sha256");
                string id = add.Name.Trim().ToLowerInvariant().Replace(' ', '-');
                ChangeFromOutside(() =>
                {
                    _config.RequiredMods.RemoveAll(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
                    _config.RequiredMods.Add(new ServerModEntry { Id = id, Name = add.Name.Trim(), Version = string.IsNullOrWhiteSpace(add.Version) ? "1.0.0" : add.Version.Trim(), DownloadUrl = from.AbsoluteUri, Sha256 = sha.ToLowerInvariant(), Required = add.Required ?? true });
                });
                break;
            case "/change" or "/remove":
                AdminModInput which = ask.Read<AdminModInput>();
                if (_config.RequiredMods.FirstOrDefault(m => m.Id.Equals(which.Id, StringComparison.OrdinalIgnoreCase)) is not { } mod) return AdminReply.Missing(I18n.T("str.api.mod_unknown"));
                if (what == "/remove" && ServerModsService.ResolveSafeModFile(_modsDir, mod.FileName) is { } file) File.Delete(file);
                ChangeFromOutside(() =>
                {
                    if (what == "/remove") { _config.RequiredMods.Remove(mod); return; }
                    if (!string.IsNullOrWhiteSpace(which.Name)) mod.Name = which.Name.Trim();
                    if (!string.IsNullOrWhiteSpace(which.Version)) mod.Version = which.Version.Trim();
                    mod.Required = which.Required ?? mod.Required;
                });
                break;
            case "/template/clear":
                SaveTemplate.ClearTemplate();
                break;
            default:
                return null;
        }
        Logs.WriteAudit(RemoteActor, "mods" + what.Replace('/', '_'), "*");
        return AdminReply.Ok(new { ok = true, mods = _config.RequiredMods, template = SaveTemplate.GetInfo() });
    }

    private void ScanMods()
    {
        List<ServerModEntry> found = ServerModsService.ScanLocalModsFolder(_modsDir, _config.RequiredMods);
        ChangeFromOutside(() => _config.RequiredMods = found);
    }

    private AdminReply KeepMod(string sent, string name)
    {
        string kind = Path.GetExtension(name).ToLowerInvariant();
        if (name.Length is 0 or > 120 || name != Path.GetFileName(name) || name.StartsWith('.') || name.Any(l => char.IsControl(l) || "<>:\"|?*\\/".Contains(l)) || !ServerModsService.IsMod(name)) throw new FileRefusedException(400, I18n.T("str.files.bad_name"));
        // Whoever runs the servers would be the one who gives programs of somebody that they do not know to the players.
        if (Hosted is not null && (kind != ".zip" ? IsProgram(name) : HasPrograms(sent))) throw new FileRefusedException(403, I18n.T("str.hosted.no_programs"));
        Directory.CreateDirectory(_modsDir);
        File.Move(sent, Path.Combine(_modsDir, name), overwrite: true);
        ScanMods();
        Logs.WriteAudit(RemoteActor, "mods_upload", name);
        return AdminReply.Ok(new { ok = true, mods = _config.RequiredMods });
    }

    private static bool IsProgram(string name) => Path.GetExtension(name).ToLowerInvariant() is ".asi" or ".dll" or ".exe" or ".bat" or ".cmd" or ".com" or ".ps1" or ".vbs" or ".js" or ".jse" or ".wsf" or ".msi" or ".scr" or ".lnk" or ".hta" or ".reg" or ".cpl" or ".sys" or ".zip" or ".7z" or ".rar";

    private static bool HasPrograms(string zip)
    {
        try
        {
            using ZipArchive archive = ZipFile.OpenRead(zip);
            return archive.Entries.Any(e => IsProgram(e.Name.TrimEnd('.', ' ')));
        }
        catch (InvalidDataException) { throw new FileRefusedException(400, I18n.T("str.files.bad_zip")); }
    }

    private AdminReply KeepTemplate(string sent, string name)
    {
        string named = Path.Combine(UploadsDirectory, Path.GetFileName(sent) + "-" + (Path.GetFileName(name) is { Length: > 0 and < 100 } given ? given : "template.zip"));
        File.Move(sent, named);
        try
        {
            (bool ok, string message, SaveTemplateInfo info) = SaveTemplate.SetTemplateFromFile(named);
            if (ok) Logs.WriteAudit(RemoteActor, "mods_template", info.FileName);
            return new AdminReply(ok ? 200 : 400, new { ok, message, template = info });
        }
        finally { File.Delete(named); }
    }
}
