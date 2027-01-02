using System.IO;
using System.Net;
using ScarlettServer.Services.Resources;

namespace ScarlettServer.Services;

internal sealed record AdminFileInput(string? Path, string? Text, string? Version, string? To);
internal sealed record AdminBackupFileInput(string? File);

/// <summary>The files and the backups from outside. What is big comes and goes as it is, without being a text in the memory.</summary>
public sealed partial class ServerApiHost
{
    private const long MostUploadBytes = 1L << 30;
    private ServerFiles? _ownFiles;
    private ServerFiles OwnFiles => _ownFiles ??= new ServerFiles(BaseDirectory);
    private string UploadsDirectory => Path.Combine(BaseDirectory, ".uploads");

    /// <summary>What was being sent when the server closed.</summary>
    private void ForgetUploads()
    {
        try { if (Directory.Exists(UploadsDirectory)) Directory.Delete(UploadsDirectory, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { EmitLog("WARN", "files", $"{UploadsDirectory}: {ex.Message}"); }
    }

    private AdminReply? AnswerFiles(AdminAsk ask)
    {
        try
        {
            if (ask.Gets("/api/admin/files")) return AdminReply.Ok(new { ok = true, path = ask.Text("path"), entries = OwnFiles.List(ask.Text("path")) });
            if (ask.Gets("/api/admin/files/text"))
            {
                ServerFileText file = OwnFiles.Read(ask.Text("path"));
                return AdminReply.Ok(new { ok = true, path = ask.Text("path"), file.Text, file.Version, file.Binary, file.Size });
            }
            if (ask.Method != "POST") return null;
            AdminFileInput want = ask.Read<AdminFileInput>();
            string path = want.Path ?? "";
            object? more = null;
            switch (ask.Path)
            {
                case "/api/admin/files/text":
                    string version = OwnFiles.Write(path, want.Text ?? "", want.Version);
                    more = new { ok = true, version, issues = IssuesOf(path) };
                    break;
                case "/api/admin/files/folder": OwnFiles.MakeFolder(path); break;
                case "/api/admin/files/rename": StopInside(path); OwnFiles.Rename(path, want.To ?? ""); break;
                case "/api/admin/files/delete": StopInside(path); OwnFiles.Delete(path); break;
                default: return null;
            }
            Logs.WriteAudit(RemoteActor, "file_" + ask.Path[(ask.Path.LastIndexOf('/') + 1)..], path, want.To ?? "");
            if (ask.Path is not "/api/admin/files/text" || InMaintenance) Resources.ScanAndReload();
            return AdminReply.Ok(more ?? new { ok = true });
        }
        catch (FileRefusedException ex) { return new AdminReply(ex.Code, new { ok = false, message = ex.Message }); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            EmitLog("WARN", "files", $"{ask.Text("path")}: {ex.Message}");
            return AdminReply.Conflict(I18n.T("str.files.busy"));
        }
    }

    /// <summary>A resource that loses its files while it runs says errors without end.</summary>
    private void StopInside(string path)
    {
        string full = OwnFiles.Place(path, write: true);
        foreach (ResourceInfo r in Resources.GetAll().Where(r => r.Running && !Resources.IsBase(r.Id)))
            if (Resources.Find(r.Id) is { } found && (Path.GetFullPath(found.Directory) + Path.DirectorySeparatorChar).StartsWith(full + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) SetResourceRunning(r.Id, false);
    }

    /// <summary>What is wrong in the resource of the file that was just written.</summary>
    private IEnumerable<object> IssuesOf(string path)
    {
        string[] parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || parts[0] != ServerFiles.Resources) return [];
        return ResourceConflictDetector.ValidateDirectory(Resources.DirectoryPath).Issues.Where(i => parts.Contains(i.ResourceId, StringComparer.OrdinalIgnoreCase)).ToList();
    }

    private async Task<AdminReply?> AnswerBackupsAsync(AdminAsk ask)
    {
        if (ask.Gets("/api/admin/backups"))
            return AdminReply.Ok(new { ok = true, backups = ServerBackupService.ListBackups(BaseDirectory).Select(b => new { file = b.FileName, at = b.CreatedLocal.ToUniversalTime(), b.SizeBytes, b.Note }) });
        if (!ask.Posts("/api/admin/backups/restore") && !ask.Posts("/api/admin/backups/delete")) return null;
        if (BackupNamed(ask.Read<AdminBackupFileInput>().File) is not { } zip) return AdminReply.Missing(I18n.T("str.api.not_there"));
        if (ask.Path.EndsWith("/delete", StringComparison.Ordinal))
        {
            ServerBackupService.DeleteBackup(zip);
            Logs.WriteAudit(RemoteActor, "backup_delete", Path.GetFileName(zip));
            return AdminReply.Done;
        }
        try
        {
            string actor = RemoteActor;
            IReadOnlyList<string> problems = await Task.Run(() => RestoreBackup(zip, actor));
            TakeSettingsFromFile();
            return AdminReply.Ok(new { ok = true, problems, restart = !InMaintenance });
        }
        catch (InvalidDataException ex) { return AdminReply.Wrong(ex.Message); }
    }

    private string? BackupNamed(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name != Path.GetFileName(name) || !name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return null;
        string full = Path.Combine(ServerBackupService.BackupsDir(BaseDirectory), name);
        return File.Exists(full) ? full : null;
    }

    /// <summary>The ones that send a file or receive one: their body is not a text.</summary>
    private async Task<bool> HandleAdminStreamsAsync(HttpListenerContext ctx, string method, string path)
    {
        string Query(string name) => ctx.Request.QueryString[name]?.Trim() ?? "";
        AdminReply? reply;
        try
        {
            switch (method, path)
            {
                case ("GET", "/api/admin/backups/download"):
                    if (BackupNamed(Query("file")) is not { } backup) { reply = AdminReply.Missing(I18n.T("str.api.not_there")); break; }
                    Logs.WriteAudit(RemoteActor, "backup_download", Path.GetFileName(backup));
                    await SendFileAsync(ctx, backup, "application/zip", Path.GetFileName(backup));
                    return true;
                case ("GET", "/api/admin/files/download"):
                    await SendOwnFileAsync(ctx, Query("path"));
                    return true;
                case ("GET", "/api/admin/logs/export"):
                    await SendMadeAsync(ctx, folder => ServerLogExporter.ExportServerLogsZip(BaseDirectory, _config, Logs.GetFilteredText("ALL"), folder) is { Ok: true } made ? made.ZipPath : throw new FileRefusedException(409, I18n.T("str.files.busy")));
                    return true;
                case ("POST", "/api/admin/backups/upload"):
                    reply = await WithUploadAsync(ctx, MostUploadBytes, sent => KeepBackup(sent));
                    break;
                case ("POST", "/api/admin/files/upload"):
                    string folder = Query("path"), name = Query("name");
                    bool replace = Query("replace") == "1";
                    reply = await WithUploadAsync(ctx, MostUploadBytes, sent =>
                    {
                        IReadOnlyList<string> put;
                        if (Query("unpack") == "1") put = OwnFiles.Unpack(sent, folder, name, replace, sent + ".d");
                        else { OwnFiles.Receive($"{folder}/{name}", sent, replace); put = [name]; }
                        Logs.WriteAudit(RemoteActor, "file_upload", folder, string.Join(", ", put.Take(20)));
                        Resources.ScanAndReload();
                        return AdminReply.Ok(new { ok = true, put });
                    });
                    break;
                case ("POST", "/api/admin/mods/upload"):
                    reply = await WithUploadAsync(ctx, MostUploadBytes, sent => KeepMod(sent, Query("name")));
                    break;
                case ("POST", "/api/admin/mods/template"):
                    reply = await WithUploadAsync(ctx, 64L << 20, sent => KeepTemplate(sent, Query("name")));
                    break;
                default:
                    return false;
            }
        }
        catch (FileRefusedException ex) { reply = new AdminReply(ex.Code, new { ok = false, message = ex.Message }); }
        await WriteJsonAsync(ctx.Response, reply.Code, reply.Body);
        return true;
    }

    private async Task SendOwnFileAsync(HttpListenerContext ctx, string path)
    {
        string full = OwnFiles.Place(path, write: false);
        if (Directory.Exists(full)) { await SendMadeAsync(ctx, folder => { string zip = Path.Combine(folder, Path.GetFileName(full) + ".zip"); OwnFiles.Pack(path, zip); return zip; }); return; }
        if (!File.Exists(full)) throw new FileRefusedException(404, I18n.T("str.api.not_there"));
        await using var from = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        await SendContentAsync(ctx, from, "", fileName: Path.GetFileName(full));
    }

    private async Task SendMadeAsync(HttpListenerContext ctx, Func<string, string> make)
    {
        string apart = Path.Combine(UploadsDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(apart);
        try
        {
            string made = make(apart);
            await SendFileAsync(ctx, made, "application/zip", Path.GetFileName(made));
        }
        finally { Directory.Delete(apart, recursive: true); }
    }

    private async Task<AdminReply> WithUploadAsync(HttpListenerContext ctx, long most, Func<string, AdminReply> use)
    {
        if (ctx.Request.ContentLength64 > most) throw new TooBigException();
        Directory.CreateDirectory(UploadsDirectory);
        string file = Path.Combine(UploadsDirectory, Guid.NewGuid().ToString("N"));
        try
        {
            await using (var to = new FileStream(file, FileMode.CreateNew))
            {
                byte[] piece = new byte[64 << 10];
                for (int read; (read = await ctx.Request.InputStream.ReadAsync(piece)) > 0;)
                {
                    if (to.Length + read > most) throw new TooBigException();
                    await to.WriteAsync(piece.AsMemory(0, read));
                }
            }
            return use(file);
        }
        finally { File.Delete(file); }
    }

    private AdminReply KeepBackup(string sent)
    {
        if (!ServerBackupService.IsBackup(sent)) throw new FileRefusedException(400, I18n.T("str.files.bad_backup"));
        string folder = ServerBackupService.BackupsDir(BaseDirectory), name = $"server_backup_{DateTime.Now:yyyyMMdd_HHmmss}_uploaded.zip";
        Directory.CreateDirectory(folder);
        File.Move(sent, Path.Combine(folder, name), overwrite: true);
        Logs.WriteAudit(RemoteActor, "backup_upload", name);
        return AdminReply.Ok(new { ok = true, file = name });
    }
}
