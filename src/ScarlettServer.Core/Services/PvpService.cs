using System.Collections.Concurrent;

namespace ScarlettServer.Services;

public enum PvpRule { Off, OptIn, On, Teams }

/// <summary>
/// Who may hurt whom. The owner chooses a rule, and each player can stay out of the fights with /passive. Nobody escapes from one that
/// way: after hurting somebody it takes a while, and coming back is not at once either. The state belongs to the identity of the
/// player, so leaving and entering again changes nothing.
/// </summary>
public sealed class PvpService(Func<long>? clock = null)
{
    public const string Setting = "scarlett_pvp", SettingOfViMp = "vimp_pvp";
    public const int TeamCount = 8;
    public static readonly TimeSpan AfterHurting = TimeSpan.FromSeconds(60), ToComeBack = TimeSpan.FromSeconds(10);

    private sealed class Fighter
    {
        /// <summary>Null: what the rule says for somebody who has not chosen.</summary>
        public bool? Passive;
        public long ActiveAt, LockedUntil;
        public int Team;
        public volatile bool Safe;
    }

    private readonly Func<long> _now = clock ?? (() => Environment.TickCount64);
    private readonly ConcurrentDictionary<string, Fighter> _fighters = new(StringComparer.OrdinalIgnoreCase);

    public PvpRule Rule { get; set; } = PvpRule.On;

    public static PvpRule? Parse(string text) => text.Trim().ToLowerInvariant() switch
    {
        "off" or "0" or "false" => PvpRule.Off,
        "opt-in" or "optin" => PvpRule.OptIn,
        "on" or "1" or "true" => PvpRule.On,
        "teams" => PvpRule.Teams,
        _ => null,
    };

    public static string NameOf(PvpRule rule) => rule switch { PvpRule.Off => "off", PvpRule.OptIn => "opt-in", PvpRule.Teams => "teams", _ => "on" };

    private Fighter Of(string id) => _fighters.GetOrAdd(id, _ => new Fighter());

    public bool IsPassive(string id)
    {
        if (!_fighters.TryGetValue(id, out Fighter? f)) return Rule == PvpRule.OptIn;
        lock (f) return PassiveNow(f);
    }

    private bool PassiveNow(Fighter f)
    {
        if (f.ActiveAt != 0 && _now() >= f.ActiveAt) (f.Passive, f.ActiveAt) = (false, 0);
        return f.Passive ?? Rule == PvpRule.OptIn;
    }

    /// <summary>In a place without fights, as a resource says. Nobody hurts from there, and nobody runs there from a fight of their own.</summary>
    public void SetSafe(string id, bool safe) { if (safe || _fighters.ContainsKey(id)) Of(id).Safe = safe; }
    public bool IsSafe(string id) => _fighters.TryGetValue(id, out Fighter? f) && f.Safe;
    private bool Sheltered(string id)
    {
        if (!_fighters.TryGetValue(id, out Fighter? f) || !f.Safe) return false;
        lock (f) return f.LockedUntil <= _now();
    }

    public int TeamOf(string id) => _fighters.TryGetValue(id, out Fighter? f) ? f.Team : 0;
    public void SetTeam(string id, int team) { if (team is >= 0 and <= TeamCount) Of(id).Team = team; }
    public void SetPassive(string id, bool passive) { Fighter f = Of(id); lock (f) (f.Passive, f.ActiveAt) = (passive, 0); }

    /// <summary>From the thread of the relay, with each hit.</summary>
    public bool MayHurt(string attacker, string victim)
    {
        if (Rule == PvpRule.Off || IsPassive(attacker) || IsPassive(victim) || IsSafe(attacker) || Sheltered(victim)) return false;
        int team = Rule == PvpRule.Teams ? TeamOf(attacker) : 0;
        return team == 0 || team != TeamOf(victim);
    }

    public void Hurt(string attacker) { Fighter f = Of(attacker); lock (f) f.LockedUntil = _now() + (long)AfterHurting.TotalMilliseconds; }

    /// <summary>"passive [on|off|status]", "pvp [status]" or "team N", from a player. Returns what to answer.</summary>
    public string Order(string id, string line)
    {
        string[] words = line.TrimStart('/').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string what = words.ElementAtOrDefault(0)?.ToLowerInvariant() ?? "", how = words.ElementAtOrDefault(1)?.ToLowerInvariant() ?? "";
        if (Rule == PvpRule.Off) return I18n.T("str.pvp.off");
        Fighter f = Of(id);
        lock (f)
        {
            bool passive = PassiveNow(f);
            if (what == "team")
            {
                if (Rule != PvpRule.Teams) return I18n.T("str.pvp.noteams");
                if (!int.TryParse(how, out int team) || team is < 0 or > TeamCount) return I18n.F("str.pvp.team_usage", TeamCount);
                f.Team = team;
                return team == 0 ? I18n.T("str.pvp.team_none") : I18n.F("str.pvp.team", team);
            }
            bool? wanted = (what, how) switch
            {
                (_, "status") => null,
                ("passive", "off") or ("pvp", "" or "on") => false,
                ("passive", _) or ("pvp", "off") => true,
                _ => null,
            };
            long now = _now();
            if (wanted == true && !passive)
            {
                if (f.LockedUntil > now) return I18n.F("str.pvp.locked", (f.LockedUntil - now + 999) / 1000);
                (f.Passive, f.ActiveAt) = (true, 0);
                return I18n.T("str.pvp.passive");
            }
            if (wanted == true) f.ActiveAt = 0;  // it was coming back, and has thought better of it
            if (wanted == false && passive && f.ActiveAt == 0) (f.Passive, f.ActiveAt) = (true, now + (long)ToComeBack.TotalMilliseconds);
            if (f.ActiveAt != 0) return I18n.F("str.pvp.coming", (f.ActiveAt - now + 999) / 1000);
            return PassiveNow(f) ? I18n.T("str.pvp.passive") : I18n.T("str.pvp.active");
        }
    }
}
