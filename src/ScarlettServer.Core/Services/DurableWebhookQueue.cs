using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace ScarlettServer.Services;

public sealed class WebhookJob
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string EventKind { get; set; } = "";
    public string WebhookUrl { get; set; } = "";
    public string ServerName { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public int ColorDecimal { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset NextAttemptUtc { get; set; } = DateTimeOffset.UtcNow;
    public string LastError { get; set; } = "";
}

public sealed record WebhookDeliveryResult(
    bool Success,
    int StatusCode,
    int RetryAfterSeconds = 0,
    string Error = "");

/// <summary>
/// Disk-backed durable webhook queue with exponential backoff retries (HTTP 429/5xx safe)
/// surviving server restarts and testable without live Discord endpoints.
/// </summary>
public sealed class DurableWebhookQueue : IDisposable
{
    public const int MaxQueueSize = 200;
    public const int MaxAttempts = 6;
    private static readonly int[] BackoffSeconds = [2, 5, 15, 45, 120, 300];
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly HttpClient DefaultHttp = new() { Timeout = TimeSpan.FromSeconds(5) };

    private readonly object _gate = new();
    private readonly string _queueFile;
    private readonly Func<WebhookJob, CancellationToken, Task<WebhookDeliveryResult>> _sender;
    private readonly List<WebhookJob> _pending = new();
    private CancellationTokenSource? _cts;

    public int PendingCount { get { lock (_gate) return _pending.Count; } }
    public long DeliveredCount { get; private set; }
    public long DeadLetterCount { get; private set; }
    public long FailedAttemptCount { get; private set; }

    public DurableWebhookQueue(
        string queueFile,
        Func<WebhookJob, CancellationToken, Task<WebhookDeliveryResult>>? customSender = null)
    {
        _queueFile = queueFile;
        _sender = customSender ?? SendViaHttpAsync;
        Load();
    }

    public void StartWorker()
    {
        if (_cts is { IsCancellationRequested: false }) return;
        _cts = new CancellationTokenSource();
        CancellationToken ct = _cts.Token;
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try { await DrainDueOnceAsync(ct); }
                catch (OperationCanceledException) { break; }
                catch { /* keep worker alive */ }
                try { await Task.Delay(1000, ct); }
                catch (OperationCanceledException) { break; }
            }
        }, ct);
    }

    public void StopWorker()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    public bool Enqueue(ServerConfig config, string eventKind, string title, string description, int colorDecimal)
    {
        if (!DiscordWebhookService.IsValidWebhookUrl(config.DiscordWebhookUrl))
            return false;

        bool allowed = eventKind switch
        {
            "join" => config.WebhookOnJoin,
            "kick" or "ban" or "admin" or "staff" => config.WebhookOnModeration,
            _ => true,
        };
        if (!allowed) return false;

        var job = new WebhookJob
        {
            EventKind = eventKind,
            WebhookUrl = config.DiscordWebhookUrl.Trim(),
            ServerName = string.IsNullOrWhiteSpace(config.ServerName) ? "Scarlett Server Host" : config.ServerName,
            Title = title,
            Description = description,
            ColorDecimal = colorDecimal,
        };

        lock (_gate)
        {
            if (_pending.Count >= MaxQueueSize)
                _pending.RemoveAt(0);
            _pending.Add(job);
            SaveUnlocked();
        }
        return true;
    }

    public async Task<int> DrainDueOnceAsync(CancellationToken ct, DateTimeOffset? nowOverride = null)
    {
        List<WebhookJob> due;
        DateTimeOffset now = nowOverride ?? DateTimeOffset.UtcNow;
        lock (_gate)
        {
            due = _pending.Where(j => j.NextAttemptUtc <= now).Take(10).ToList();
        }
        if (due.Count == 0) return 0;

        int handled = 0;
        foreach (WebhookJob job in due)
        {
            WebhookDeliveryResult res;
            try
            {
                res = await _sender(job, ct);
            }
            catch (Exception ex)
            {
                res = new WebhookDeliveryResult(false, 0, 0, ex.Message);
            }

            lock (_gate)
            {
                if (res.Success)
                {
                    _pending.Remove(job);
                    DeliveredCount++;
                }
                else
                {
                    FailedAttemptCount++;
                    job.Attempts++;
                    job.LastError = string.IsNullOrWhiteSpace(res.Error) ? $"HTTP {res.StatusCode}" : res.Error;
                    if (job.Attempts >= MaxAttempts)
                    {
                        _pending.Remove(job);
                        DeadLetterCount++;
                    }
                    else
                    {
                        int delaySec = res.RetryAfterSeconds > 0
                            ? Math.Clamp(res.RetryAfterSeconds, 1, 600)
                            : BackoffSeconds[Math.Clamp(job.Attempts - 1, 0, BackoffSeconds.Length - 1)];
                        job.NextAttemptUtc = now.AddSeconds(delaySec);
                    }
                }
                SaveUnlocked();
            }
            handled++;
        }
        return handled;
    }

    public object GetStatsSnapshot()
    {
        lock (_gate)
        {
            return new
            {
                pending = _pending.Count,
                delivered = DeliveredCount,
                failedAttempts = FailedAttemptCount,
                deadLetter = DeadLetterCount,
                jobs = _pending.Select(j => new { j.Id, j.EventKind, j.Title, j.Attempts, j.NextAttemptUtc, j.LastError }).ToList(),
            };
        }
    }

    public void Load()
    {
        lock (_gate)
        {
            _pending.Clear();
            try
            {
                if (!File.Exists(_queueFile)) return;
                var loaded = JsonSerializer.Deserialize<List<WebhookJob>>(File.ReadAllText(_queueFile), JsonOptions);
                if (loaded is not null)
                    _pending.AddRange(loaded.Where(j => !string.IsNullOrWhiteSpace(j.WebhookUrl)));
            }
            catch
            {
                // Ignore corrupt queue file.
            }
        }
    }

    private void SaveUnlocked()
    {
        string? dir = Path.GetDirectoryName(_queueFile);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = _queueFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_pending, JsonOptions));
        File.Move(tmp, _queueFile, overwrite: true);
    }

    private static async Task<WebhookDeliveryResult> SendViaHttpAsync(WebhookJob job, CancellationToken ct)
    {
        var payload = DiscordWebhookService.BuildEmbedPayload(job.ServerName, job.Title, job.Description, job.ColorDecimal);
        using HttpResponseMessage res = await DefaultHttp.PostAsJsonAsync(job.WebhookUrl, payload, ct);
        if (res.IsSuccessStatusCode)
            return new WebhookDeliveryResult(true, (int)res.StatusCode);

        int retryAfter = 0;
        if (res.Headers.RetryAfter?.Delta is TimeSpan delta)
            retryAfter = (int)Math.Ceiling(delta.TotalSeconds);
        return new WebhookDeliveryResult(false, (int)res.StatusCode, retryAfter, $"HTTP {(int)res.StatusCode}");
    }

    public void Dispose() => StopWorker();
}
