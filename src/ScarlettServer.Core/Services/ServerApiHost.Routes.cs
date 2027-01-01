using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>Routes that a bot repeats: recorded from a player, and kept in the data folder.</summary>
public sealed partial class ServerApiHost
{
    public BotRoutes Routes => new(Path.Combine(ServerConfigStore.DataDirectory(ConfigFilePath), "routes"));

    /// <summary>Writes the file of what was recorded, and says how it went.</summary>
    public bool SaveRoute(BotRouteRecorder recorded)
    {
        if (recorded.Finish() is not { } route) { EmitLog("WARN", "bot", I18n.F("str.route.empty", recorded.Name)); return false; }
        try
        {
            long bytes = Routes.Save(recorded.Name, route);
            EmitLog("ADMIN", "bot", I18n.F("str.route.saved", recorded.Name, route.LengthMs / 1000, Math.Max(1, bytes / 1024)));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            EmitLog("ERROR", "bot", I18n.F("str.route.nosave", recorded.Name, ex.Message));
            return false;
        }
    }

    private void OnRouteEnded(BotRouteRecorder recorded) => SaveRoute(recorded);

    private void OnPlayerLeft(string playerId, string displayName)
    {
        if (UdpRelay is { Route: { } route } relay && route.PlayerId.Equals(playerId, StringComparison.OrdinalIgnoreCase) && relay.EndRoute() is { } recorded) SaveRoute(recorded);
        AnnouncePlayerLeft(playerId, displayName);
    }
}
