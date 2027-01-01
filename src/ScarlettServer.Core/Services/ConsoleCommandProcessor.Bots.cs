using System.Globalization;

namespace ScarlettServer.Services;

public static partial class ConsoleCommandProcessor
{
    /// <summary>The ones that record what a player does, and have a bot do it again. False for any other word.</summary>
    private static bool TryRouteCommand(string what, string rest, ServerApiHost host, ServerConfig config)
    {
        void Say(string text, bool bad = false) => host.EmitLog(bad ? "WARN" : "ADMIN", "bot", text);
        string[] words = rest.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string more = words.Length > 1 ? words[1] : "";
        BotRoutes routes = host.Routes;
        switch (what)
        {
            case "save":
                if (host.UdpRelay?.EndRoute() is { } recorded) host.SaveRoute(recorded);
                else Say(I18n.T("str.route.nothing"), bad: true);
                return true;
            case "routes":
                IReadOnlyList<(string Name, long Bytes)> all = routes.All();
                Say(all.Count == 0 ? I18n.T("str.route.none") : string.Join(", ", all.Select(r => $"{r.Name} ({Math.Max(1, r.Bytes / 1024)} KB)")));
                return true;
            case not ("record" or "play" or "forget"):
                return false;
        }

        if (BotRoutes.NameOf(words.Length > 0 ? words[0] : "") is not { } name) { Say(I18n.T("str.route.name"), bad: true); return true; }
        if (what == "record")
        {
            ActiveSession? who = more.Length > 0 ? FindOnline(host, more) : host.GetOnlineSessions().FirstOrDefault(s => !BotSimulatorService.IsBotId(s.PlayerId));
            if (who is null || host.UdpRelay is not { } relay) { Say(I18n.T("str.route.nobody"), bad: true); return true; }
            if (relay.EndRoute() is { } before) host.SaveRoute(before);
            relay.BeginRoute(name, who.PlayerId);
            Say(I18n.F("str.route.begun", name, who.Username.Length > 0 ? who.Username : who.PlayerId, BotRoute.MostMs / 60_000));
            return true;
        }
        if (!routes.Has(name)) { Say(I18n.F("str.route.unknown", name), bad: true); return true; }
        if (what == "forget")
        {
            routes.Delete(name);
            Say(I18n.F("str.route.forgotten", name));
            return true;
        }
        if (routes.Load(name) is not { } route) { Say(I18n.F("str.route.damaged", name), bad: true); return true; }
        bool once = more.Equals("once", StringComparison.OrdinalIgnoreCase);
        if (host.Bot.Play(host, config, name, route, once) is null) { Say(I18n.F("str.route.full", BotSimulatorService.MaxActiveBots), bad: true); return true; }
        string F(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
        Say(I18n.F(once ? "str.route.once" : "str.route.plays", name, route.LengthMs / 1000, $"{F(route.Start.X)} {F(route.Start.Y)} {F(route.Start.Z)}"));
        return true;
    }
}
