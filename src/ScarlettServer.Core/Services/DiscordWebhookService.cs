using System.Net.Http;
using System.Net.Http.Json;

namespace ScarlettServer.Services;

/// <summary>
/// Original zero-NuGet Discord Webhook emitter for lifecycle, join, and moderation alerts.
/// </summary>
public static class DiscordWebhookService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

    public static bool IsValidWebhookUrl(string? url) =>
        !string.IsNullOrWhiteSpace(url)
        && Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    public static Task SendEventFireAndForget(
        ServerConfig config,
        string eventKind,
        string title,
        string description,
        int colorDecimal)
    {
        if (!ShouldSend(config, eventKind))
            return Task.CompletedTask;

        return SendInternalAsync(config, title, description, colorDecimal);
    }

    public static async Task<(bool Ok, string Message)> SendTestAsync(ServerConfig config)
    {
        if (!IsValidWebhookUrl(config.DiscordWebhookUrl))
            return (false, "Invalid Discord Webhook URL (must start with https:// or http://).");

        try
        {
            await SendCoreAsync(
                config.DiscordWebhookUrl.Trim(),
                config.ServerName,
                "Webhook Test · Scarlett Server Host v2.1.0",
                $"Server `{config.ServerName}` ({config.Region}) is connected cleanly to Discord Webhooks.",
                0xE23B4E);
            return (true, "Webhook test embed sent (HTTP 2xx).");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static bool ShouldSend(ServerConfig config, string eventKind)
    {
        if (!IsValidWebhookUrl(config.DiscordWebhookUrl))
            return false;

        return eventKind switch
        {
            "join" => config.WebhookOnJoin,
            "kick" or "ban" or "admin" => config.WebhookOnModeration,
            _ => true,
        };
    }

    private static async Task SendInternalAsync(ServerConfig config, string title, string description, int colorDecimal)
    {
        try
        {
            await SendCoreAsync(config.DiscordWebhookUrl.Trim(), config.ServerName, title, description, colorDecimal);
        }
        catch
        {
            // Never disrupt server loop or UI on transient Discord network failures.
        }
    }

    internal static object BuildEmbedPayload(string serverName, string title, string description, int colorDecimal) => new
    {
        username = string.IsNullOrWhiteSpace(serverName) ? "Scarlett Server Host" : serverName,
        embeds = new[]
        {
            new
            {
                title,
                description,
                color = colorDecimal,
                timestamp = DateTimeOffset.UtcNow.ToString("O"),
                footer = new { text = "Scarlett Server Host v2.1.0 · Apache-2.0" },
            },
        },
    };

    private static async Task SendCoreAsync(
        string webhookUrl,
        string serverName,
        string title,
        string description,
        int colorDecimal)
    {
        object payload = BuildEmbedPayload(serverName, title, description, colorDecimal);
        using var res = await Http.PostAsJsonAsync(webhookUrl, payload);
        res.EnsureSuccessStatusCode();
    }
}
