using System.IO;
using System.Net;
using ScarlettServer.Services.Downloads;

namespace ScarlettServer.Services;

/// <summary>The files that the players download. A cut download goes on from where it was, and none takes the line from the people who play. See /downloads.</summary>
public sealed partial class ServerApiHost
{
    private const int PieceBytes = 32 * 1024;
    private readonly FileDigests _digests = new();
    private DownloadPacer? _pacer;
    private int _downloadsNow;
    private long _downloadedBytes, _downloadsResumed;

    private DownloadPacer Pacer => _pacer ??= new DownloadPacer(() => DownloadLimits.Of(_config, SomebodyPlays));
    private bool SomebodyPlays => UdpRelay?.SomebodyPlays == true;

    /// <summary>A player in this same PC does not use the line. The tests are, and ask for the limit.</summary>
    public bool LimitThisComputer { get; set; }

    public string DownloadStatus
    {
        get
        {
            string now = SomebodyPlays ? $", and {_config.DownloadPlayingPercent}% of it while people play, as now" : $", and {_config.DownloadPlayingPercent}% of it while people play";
            return $"{Say(_config.DownloadTotalMbps)} in all, {Say(_config.DownloadClientMbps)} each{now} | now={_downloadsNow} sent={Interlocked.Read(ref _downloadedBytes) >> 20}MB resumed={Interlocked.Read(ref _downloadsResumed)}";
            static string Say(int mbps) => mbps <= 0 ? "no limit" : $"{mbps} Mbps";
        }
    }

    private async Task SendFileAsync(HttpListenerContext ctx, string path, string type = "application/octet-stream", string? fileName = null)
    {
        await using FileStream file = FileDigests.Open(path);
        await SendContentAsync(ctx, file, _digests.Of(file), type, fileName);
    }

    /// <summary>The whole file, or the piece that is asked for. <paramref name="content"/> can be read from any place.</summary>
    private async Task SendContentAsync(HttpListenerContext ctx, Stream content, string sha, string type = "application/octet-stream", string? fileName = null)
    {
        HttpListenerResponse r = ctx.Response;
        string tag = $"\"{sha}\"";
        ByteRange range = ByteRange.Of(ctx.Request.Headers["Range"], ctx.Request.Headers["If-Range"], tag, content.Length);
        r.ContentType = type;
        r.Headers["X-Sha256"] = sha;
        r.Headers["ETag"] = tag;
        r.Headers["Accept-Ranges"] = "bytes";
        r.Headers["X-Content-Type-Options"] = "nosniff";
        if (!string.IsNullOrWhiteSpace(fileName)) r.Headers["Content-Disposition"] = $"attachment; filename=\"{fileName.Replace("\"", "")}\"";
        r.StatusCode = !range.IsValid ? 416 : range.IsPart ? 206 : 200;
        if (range.IsPart) r.Headers["Content-Range"] = range.IsValid ? $"bytes {range.From}-{range.From + range.Length - 1}/{content.Length}" : $"bytes */{content.Length}";
        r.ContentLength64 = range.Length;
        if (range is { IsPart: true, From: > 0 }) Interlocked.Increment(ref _downloadsResumed);

        IPAddress who = ctx.Request.RemoteEndPoint.Address;
        bool limited = LimitThisComputer || !IPAddress.IsLoopback(who);
        CancellationToken ct = _cts?.Token ?? CancellationToken.None;
        Interlocked.Increment(ref _downloadsNow);
        try
        {
            content.Position = range.From;
            var piece = new byte[PieceBytes];
            for (long left = range.Length; left > 0;)
            {
                int read = await content.ReadAsync(piece.AsMemory(0, (int)Math.Min(piece.Length, left)), ct);
                if (read == 0) throw new EndOfStreamException();
                if (limited && Pacer.Take(who, read) is var wait && wait > TimeSpan.Zero) await Task.Delay(wait, ct);
                await r.OutputStream.WriteAsync(piece.AsMemory(0, read), ct);
                Interlocked.Add(ref _downloadedBytes, read);
                left -= read;
            }
            r.Close();
        }
        catch (Exception ex) when (ex is HttpListenerException or IOException or OperationCanceledException or ObjectDisposedException)
        {
            r.Abort();  // the player went away, and comes back for the rest
        }
        finally { Interlocked.Decrement(ref _downloadsNow); }
    }
}
