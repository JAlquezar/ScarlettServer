using System.Globalization;

namespace ScarlettServer.Services;

/// <summary>What the resources that come with the server need from it: the rule of the fights and the settings that any server has.</summary>
public sealed partial class ServerApiHost
{
    /// <summary>Who may hurt whom.</summary>
    public PvpService Pvp { get; } = new();

    /// <summary>What the resources of FiveM ask any server for. The ones of server.cfg win.</summary>
    private IEnumerable<(string Name, string Value, bool Replicated)> StandardConvars()
    {
        (string, string, bool)[] all =
        [
            ("sv_maxclients", _config.MaxPlayers.ToString(CultureInfo.InvariantCulture), true),
            ("sv_hostname", _config.ServerName, true),
            ("sv_projectName", _config.ServerName, true),
            ("sv_projectDesc", _config.Description, true),
            ("onesync", "on", true),
            // Some read the name of the database from here. The scripts reach ours without it.
            ("mysql_connection_string", "mysql://scarlett@localhost/scarlett", false),
            ("gamename", "gta6", true),
            ("scarlett_language", I18n.CurrentCode, true),
            // ESX and QBCore speak the language of the server.
            ("esx:locale", I18n.CurrentCode, true),
            ("qb_locale", QbLanguage, true),
            ("scarlett_version", CurrentServerVersion, true),
            (GameFunctionOption.Convar, GameFunctionOption.Normalize(_config.Natives), true),
            (GameFunctionOption.OffConvar, _config.NativesOff, true),
            (PvpService.Setting, PvpService.NameOf(Pvp.Rule), true),
        ];
        return all.Where(c => !_serverConvars.ContainsKey(c.Item1));
    }

    /// <summary>The Portuguese of QBCore that is like ours is the one of Brazil, and it has another name.</summary>
    internal static string QbLanguage => I18n.CurrentCode == "pt" ? "pt-br" : I18n.CurrentCode;

    /// <summary>Tells the players inside which functions of the game are open now.</summary>
    public void ApplyGameFunctions()
    {
        if (_world is not { } world) return;
        foreach ((string name, string value) in new[] { (GameFunctionOption.Convar, GameFunctionOption.Normalize(_config.Natives)), (GameFunctionOption.OffConvar, _config.NativesOff) })
            world.Post(() => world.SetConvar(name, value, true));
    }

    /// <summary>At the start: the one of server.cfg wins over the one that was left with /pvp.</summary>
    private void LoadPvpRule()
    {
        Pvp.Rule = PvpService.Parse(_config.Pvp) ?? PvpRule.On;
        foreach (string name in new[] { PvpService.SettingOfViMp, PvpService.Setting })
            if (_serverConvars.TryGetValue(name, out var set) && PvpService.Parse(set.Value) is { } rule) Pvp.Rule = rule;
    }

    /// <summary>Now, and for the next times.</summary>
    public void SetPvpRule(PvpRule rule)
    {
        _config.Pvp = PvpService.NameOf(Pvp.Rule = rule);
        foreach (string name in new[] { PvpService.SettingOfViMp, PvpService.Setting })
            if (_serverConvars.TryGetValue(name, out var set)) _serverConvars[name] = (_config.Pvp, set.Replicated);
        if (_world is { } world) world.Post(() => world.SetConvar(PvpService.Setting, _config.Pvp, true));
    }
}
