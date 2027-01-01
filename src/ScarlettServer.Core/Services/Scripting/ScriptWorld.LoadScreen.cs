namespace ScarlettServer.Services.Scripting;

/// <summary>Which loading screen the players see, among the ones that the resources bring.</summary>
public sealed partial class ScriptWorld
{
    private volatile Net.Snet2LoadScreen? _loadScreen;

    /// <summary>Which loading screen the owner wants, by the name of its resource: setr scarlett_loadscreen qb-loading.</summary>
    public const string LoadScreenSetting = "scarlett_loadscreen";

    /// <summary>
    /// The one that the owner named, or else the first one that they put, or else ours. The one that comes inside of a framework is the last:
    /// who installs ESX did not choose its loading screen. The thread of the relay reads it when a player arrives.
    /// </summary>
    private void ChooseLoadScreen()
    {
        string? named = _convars.TryGetValue(LoadScreenSetting, out var set) ? set.Value : null;
        int Turn(string id) => id.Equals(named, StringComparison.OrdinalIgnoreCase) ? 0 : ServerApiHost.IsFrameworkScreen(id) ? 3 : _s.IsBase(id) ? 2 : 1;
        Running? r = _running.Where(x => x.Package is not null && x.Manifest.Metadata.First("loadscreen").Length > 0).OrderBy(x => Turn(x.Vm.Name)).FirstOrDefault();
        if (r is not null && _loadScreen?.Resource != r.Vm.Name) _s.Log("INFO", $"script:{r.Vm.Name}", "its loading screen is the one of the server");
        _loadScreen = r is null ? null : new Net.Snet2LoadScreen(r.Vm.Name, r.Package!.Digest, Yes("loadscreen_manual_shutdown"), Yes("loadscreen_cursor"), "{}");
        bool Yes(string key) => r!.Manifest.Metadata.Says(key);
    }

    public Net.Snet2LoadScreen? LoadScreenFor(string playerId, string name) =>
        _loadScreen is { } s && _s.LoadScreenFacts(name) is { } facts ? s with { Facts = WithHandover(facts, playerId) } : null;
}
