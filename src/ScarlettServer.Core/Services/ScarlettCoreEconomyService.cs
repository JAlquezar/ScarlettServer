using System.IO;
using System.Text.Json;

namespace ScarlettServer.Services;

/// <summary>
/// Economy catalog and configuration loaded dynamically from resources/scarlett-core/economy.json
/// and gated by the scarlett-core resource runtime state.
/// </summary>
public sealed class ScarlettCoreEconomyService
{
    public const string ResourceId = "scarlett-core";

    public static IReadOnlyList<ShopCatalogEntry> BuiltInDefaultCatalog { get; } =
    [
        new("cheetah2", "Grotti Cheetah Classic", "vehicle", 45000, true),
        new("coquette4", "Invetero Coquette D10", "vehicle", 65000, true),
        new("gauntlet4", "Bravado Gauntlet Hellfire", "vehicle", 38000, true),
        new("buffalo6", "Bravado Buffalo STX", "vehicle", 28000, true),
        new("sanchez", "Maibatsu Sanchez", "vehicle", 8000, true),
        new("buzzard", "Bottcher Buzzard", "vehicle", 150000, true),
        new("lazer", "P-996 LAZER", "vehicle", 350000, true),
        new("medkit_pack", "Medkit + Full Armor", "medical", 500, false),
        new("repair_kit", "Vehicle Repair Kit", "tools", 400, false),
        new("ammo", "Ammo Refill", "ammo", 200, false),
        new("WEAPON_MELEE_KNIFE", "Combat Knife", "weapon", 300, false),
        new("WEAPON_MINIGUN", "Minigun", "weapon", 25000, false),
    ];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly object _gate = new();
    private List<ShopCatalogEntry> _catalog = [.. BuiltInDefaultCatalog];

    public static void EnsureDefaultResourceFiles(string resourcesDir)
    {
        string coreDir = Path.Combine(resourcesDir, ResourceId);
        Directory.CreateDirectory(coreDir);

        string manifestPath = Path.Combine(coreDir, "manifest.json");
        if (!File.Exists(manifestPath))
        {
            var manifest = new ResourceManifest
            {
                Id = ResourceId,
                Name = "Scarlett Core Economy",
                Version = "2.1.0",
                Author = "Scarlett",
                Description = "Default modular shop, banking, and vehicle ownership catalog.",
                EntryFile = "economy.json",
                AutoStart = true,
                ClientDistribute = true,
            };
            File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, JsonOptions));
        }

        string tomlPath = Path.Combine(coreDir, "scarlett.toml");
        if (!File.Exists(tomlPath))
        {
            File.WriteAllText(tomlPath,
                "[resource]\nid = \"scarlett-core\"\nname = \"Scarlett Core Economy\"\nversion = \"2.1.0\"\nauthor = \"Scarlett\"\nlicense = \"Apache-2.0\"\nauto_start = true\nclient_distribute = true\nentry = \"economy.json\"\n");
        }

        string economyPath = Path.Combine(coreDir, "economy.json");
        if (!File.Exists(economyPath))
        {
            File.WriteAllText(economyPath, JsonSerializer.Serialize(BuiltInDefaultCatalog, JsonOptions));
        }
    }

    public IReadOnlyList<ShopCatalogEntry> GetCatalog()
    {
        lock (_gate) return _catalog.ToList();
    }

    public ShopCatalogEntry? FindItem(string? itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId)) return null;
        string clean = itemId.Trim();
        lock (_gate)
            return _catalog.FirstOrDefault(x => x.Id.Equals(clean, StringComparison.OrdinalIgnoreCase));
    }

    public void ReloadFromResources(ResourcePackService resources)
    {
        string? file = resources.ResolveResourceFile(ResourceId, "economy.json");
        if (file is null || !File.Exists(file))
        {
            lock (_gate) _catalog = [.. BuiltInDefaultCatalog];
            return;
        }

        try
        {
            List<ShopCatalogEntry>? loaded = JsonSerializer.Deserialize<List<ShopCatalogEntry>>(File.ReadAllText(file), JsonOptions);
            if (loaded is { Count: > 0 })
            {
                lock (_gate)
                    _catalog = loaded.Where(e => !string.IsNullOrWhiteSpace(e.Id)).ToList();
                return;
            }
        }
        catch
        {
            // Keep built-in defaults if custom economy.json is invalid.
        }

        lock (_gate) _catalog = [.. BuiltInDefaultCatalog];
    }
}
