namespace ScarlettServer.Services;

/// <summary>What the panel does to a player with its buttons, written: /god, /heal, /fix, /car and /give.</summary>
public static partial class ConsoleCommandProcessor
{
    private static void OrderPlayer(string cmd, string who, string rest, ServerApiHost apiHost)
    {
        if (FindOnline(apiHost, who) is not { } target)
        {
            apiHost.EmitLog("WARN", "cmd", who.Length == 0 ? $"Say who: /{cmd} <player>" : $"Player '{who}' is not online.");
            return;
        }
        string[] words = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string first = words.Length > 0 ? words[0] : "";
        if (cmd is "car" or "give" && first.Length == 0)
        {
            apiHost.EmitLog("WARN", "cmd", cmd == "car" ? "Usage: /car <player> <model>" : "Usage: /give <player> <item> [quantity]");
            return;
        }
        string quantity = words.Length > 1 && int.TryParse(words[1], out int n) ? Math.Clamp(n, 1, 9999).ToString(System.Globalization.CultureInfo.InvariantCulture) : "1";
        (string type, Dictionary<string, string> payload) = cmd switch
        {
            "god" => ("godmode", new Dictionary<string, string> { ["enabled"] = first.Equals("off", StringComparison.OrdinalIgnoreCase) ? "false" : "true" }),
            "heal" => ("heal", []),
            "fix" => ("repair_vehicle", []),
            "car" => ("spawn_entity", new() { ["entity"] = first, ["warpInto"] = "true" }),
            _ => ("give_item", new() { ["itemId"] = first, ["name"] = first, ["quantity"] = quantity }),
        };
        apiHost.ExecuteAdminAction(target.PlayerId, type, payload, "Console");
    }
}
