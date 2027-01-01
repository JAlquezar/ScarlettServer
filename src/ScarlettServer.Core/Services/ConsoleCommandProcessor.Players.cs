namespace ScarlettServer.Services;

/// <summary>What the panel does to a player with its buttons, written: /god, /heal, /fix, /car, /give, /nopolice, /wanted, /ban and /unban.</summary>
public static partial class ConsoleCommandProcessor
{
    /// <summary>For a script: an order about a player is given at once, and it knows whether it was. Nothing if it is another order.</summary>
    public static bool? TryOrderPlayer(string line, ServerApiHost apiHost)
    {
        string[] words = line.Trim().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        string cmd = words.Length > 0 ? words[0].ToLowerInvariant() : "";
        return IsAboutAPlayer(cmd) ? OrderPlayer(cmd, words.ElementAtOrDefault(1) ?? "", words.ElementAtOrDefault(2) ?? "", apiHost) : null;
    }

    private static bool IsAboutAPlayer(string cmd) => cmd is "god" or "heal" or "fix" or "car" or "give" or "nopolice" or "wanted";

    private static void Ban(string who, string reason, ServerApiHost apiHost)
    {
        // Also one who has already gone, by the id.
        (string Id, string Name)? found = FindOnline(apiHost, who) is { } here ? (here.PlayerId, here.Username) : apiHost.Players.GetById(who) is { } known ? (known.PlayerId, known.Username) : null;
        if (found is not { } target)
        {
            apiHost.EmitLog("WARN", "cmd", who.Length == 0 ? "Usage: /ban <player> [30m|2h|7d|perm] [reason]" : $"Player '{who}' is not online. One who has gone is banned by the id, that the panel shows.");
            return;
        }
        string[] words = reason.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        TimeSpan? time = ModerationService.TryParseTime(words.FirstOrDefault(), out TimeSpan asked) ? asked : null;
        if (time is not null || words.FirstOrDefault() == "perm") reason = words.ElementAtOrDefault(1) ?? "";
        apiHost.BanPlayer(target.Id, target.Name, null, string.IsNullOrWhiteSpace(reason) ? "Banned from the server console." : reason, time, includeIp: false, actor: "Console");
    }

    private static void Unban(string who, ServerApiHost apiHost)
    {
        if (who.Length == 0) { apiHost.EmitLog("WARN", "cmd", "Usage: /unban <ban, player or address>. /bans shows them."); return; }
        (IReadOnlyList<BanRecord> lifted, bool several) = apiHost.Unban(who, "Console");
        if (lifted.Count == 0) apiHost.EmitLog("WARN", "cmd", several ? $"Several bans have the name '{who}'. Use the number that /bans shows." : $"There is no ban of '{who}'. /bans shows them.");
    }

    private static void TestAce(string who, string ace, ServerApiHost apiHost)
    {
        ace = ace.Trim().ToLowerInvariant();
        if (who.Length == 0 || ace.Length == 0 || ace.Contains(' ')) { apiHost.EmitLog("WARN", "cmd", "Usage: /test_ace <player, group.mod or resource.name> <permission, such as command.kick>"); return; }
        (string Id, string Name)? player = FindOnline(apiHost, who) is { } here ? (here.PlayerId, here.Username) : apiHost.Players.GetById(who) is { } known ? (known.PlayerId, known.Username) : null;
        if (player is null && !who.Contains('.')) { apiHost.EmitLog("WARN", "cmd", $"Player '{who}' is not online. One who has gone is asked about by the id, that the panel shows."); return; }
        apiHost.EmitLog("ADMIN", "cmd", apiHost.ExplainPermission(player?.Name ?? who, player?.Id, ace));
    }

    private static bool OrderPlayer(string cmd, string who, string rest, ServerApiHost apiHost)
    {
        // In the game the stars go first, because the player may be left out. Here both ways are the same.
        if (cmd == "wanted" && who.Length == 1 && who[0] is >= '0' and <= '6' && rest.Length > 0 && !int.TryParse(rest, out _)) (who, rest) = (rest, who);
        if (FindOnline(apiHost, who) is not { } target)
        {
            apiHost.EmitLog("WARN", "cmd", who.Length == 0 ? $"Say who: /{cmd} <player>" : $"Player '{who}' is not online.");
            return false;
        }
        string[] words = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string first = words.Length > 0 ? words[0] : "";
        bool stars = int.TryParse(first, out int level) && level is >= 0 and <= 6;
        string? usage = cmd switch
        {
            "car" when first.Length == 0 => "/car <player> <model>",
            "give" when first.Length == 0 => "/give <player> <item> [quantity]",
            "wanted" when !stars => "/wanted <player> <0-6>",
            _ => null,
        };
        if (usage is not null)
        {
            apiHost.EmitLog("WARN", "cmd", "Usage: " + usage);
            return false;
        }
        string on = first.Equals("off", StringComparison.OrdinalIgnoreCase) ? "false" : "true";
        string quantity = words.Length > 1 && int.TryParse(words[1], out int n) ? Math.Clamp(n, 1, 9999).ToString(System.Globalization.CultureInfo.InvariantCulture) : "1";
        (string type, Dictionary<string, string> payload) = cmd switch
        {
            "god" => ("godmode", new Dictionary<string, string> { ["enabled"] = on }),
            "nopolice" => ("never_wanted", new() { ["enabled"] = on }),
            "wanted" => ("wanted", new() { ["level"] = first }),
            "heal" => ("heal", []),
            "fix" => ("repair_vehicle", []),
            "car" => ("spawn_entity", new() { ["entity"] = first, ["warpInto"] = "true" }),
            _ => ("give_item", new() { ["itemId"] = first, ["name"] = first, ["quantity"] = quantity }),
        };
        return apiHost.ExecuteAdminAction(target.PlayerId, type, payload, "Console");
    }
}
