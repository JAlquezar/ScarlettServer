namespace ScarlettServer.Services;

public sealed record WorldPresetInfo(
    string Id,
    string Name,
    string Description,
    string GameMode,
    bool FriendlyFire,
    double TrafficDensity,
    double PedDensity,
    bool RandomCops,
    bool SharedAmbient,
    bool RequireCreator,
    bool RequireRulesAcceptance);

/// <summary>
/// Curated world presets (freeroam, rp-starter, sandbox) configuring rules, population,
/// creator onboarding, and rules-gate defaults atomically.
/// </summary>
public static class WorldPresetService
{
    public static IReadOnlyList<WorldPresetInfo> Presets { get; } =
    [
        new(
            "freeroam",
            "Freeroam Standard",
            "Open world with live ambient traffic/peds, PvP allowed, and full multiplayer sync.",
            "freeroam",
            FriendlyFire: true,
            TrafficDensity: 1.0,
            PedDensity: 1.0,
            RandomCops: true,
            SharedAmbient: true,
            RequireCreator: true,
            RequireRulesAcceptance: false),
        new(
            "rp-starter",
            "Roleplay Starter",
            "Structured RP with reduced random police chaos, mandatory Character Studio & Rules Gate, and disabled RDM.",
            "freeroam",
            FriendlyFire: false,
            TrafficDensity: 0.75,
            PedDensity: 0.8,
            RandomCops: false,
            SharedAmbient: true,
            RequireCreator: true,
            RequireRulesAcceptance: true),
        new(
            "sandbox",
            "Sandbox / Testing",
            "Zero ambient traffic/cops, instant world spawn without forced Character Studio, optimized for dev & racing.",
            "freeroam",
            FriendlyFire: true,
            TrafficDensity: 0.0,
            PedDensity: 0.0,
            RandomCops: false,
            SharedAmbient: false,
            RequireCreator: false,
            RequireRulesAcceptance: false),
    ];

    public static WorldPresetInfo? Find(string? presetId)
    {
        if (string.IsNullOrWhiteSpace(presetId)) return null;
        string id = presetId.Trim();
        return Presets.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
    }

    public static bool TryApply(
        string? presetId,
        ServerConfig config,
        WorldSyncService worldSync,
        string? configPath,
        out WorldPresetInfo? applied)
    {
        applied = Find(presetId);
        if (applied is null)
            return false;

        config.GameMode = applied.GameMode;
        config.FriendlyFire = applied.FriendlyFire;
        config.TrafficDensity = applied.TrafficDensity;
        config.PedDensity = applied.PedDensity;
        config.RandomCopsEnabled = applied.RandomCops;
        config.SharedAmbientSync = applied.SharedAmbient;
        config.RequireInitialCharacterCreator = applied.RequireCreator;
        config.RequireRulesAcceptance = applied.RequireRulesAcceptance;

        if (applied.Id == "rp-starter" && string.IsNullOrWhiteSpace(config.RulesText))
        {
            config.RulesText = "1. Respect all players and staff.\n2. No RDM / VDM.\n3. Stay in character inside RP zones.";
        }

        if (applied.Id == "freeroam") config.Tags = "scarlett,freeroam,coop";
        else if (applied.Id == "rp-starter") config.Tags = "scarlett,rp,roleplay";
        else if (applied.Id == "sandbox") config.Tags = "scarlett,sandbox,test";

        worldSync.SetRules(config.GameMode, config.FriendlyFire, config.ScopeRadiusMeters);
        worldSync.SetPopulation(config.TrafficDensity, config.PedDensity, config.RandomCopsEnabled, config.SharedAmbientSync);

        if (!string.IsNullOrWhiteSpace(configPath))
            ServerConfigStore.Save(config, configPath);

        return true;
    }
}
