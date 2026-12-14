using System.IO;
using System.Text.Json;

namespace ScarlettServer.Services;

public sealed record ItemDefinition(
    string Id,
    string Name,
    string Category,
    double Weight,
    int MaxStack);

public sealed record WaypointEntry(
    string Id,
    string Name,
    double X,
    double Y,
    double Z,
    string Category);

/// <summary>
/// Manages persistent server item catalog (data/items.json) and saved teleport waypoints (data/waypoints.json).
/// </summary>
public sealed class WorldCatalogService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _itemsPath;
    private readonly string _waypointsPath;
    private readonly object _gate = new();
    private List<ItemDefinition> _items = new();
    private List<WaypointEntry> _waypoints = new();

    public WorldCatalogService(string dataDirectory)
    {
        _itemsPath = Path.Combine(dataDirectory, "items.json");
        _waypointsPath = Path.Combine(dataDirectory, "waypoints.json");
        Load();
    }

    public void Load()
    {
        lock (_gate)
        {
            _items = LoadOrSeed(_itemsPath, DefaultItems);
            _waypoints = LoadOrSeed(_waypointsPath, DefaultWaypoints);
            if (MigrateLegacyAirportWaypoint(_waypoints))
                SaveAtomic(_waypointsPath, _waypoints);
        }
    }

    private static bool MigrateLegacyAirportWaypoint(List<WaypointEntry> list)
    {
        int idx = list.FindIndex(w =>
            string.Equals(w.Id, "airport_runway", StringComparison.OrdinalIgnoreCase) &&
            Math.Abs(w.X - (-1042.0)) < 0.01 &&
            Math.Abs(w.Y - (-2745.0)) < 0.01 &&
            Math.Abs(w.Z - 21.3) < 0.01);
        if (idx < 0) return false;
        list[idx] = list[idx] with { Z = 3.6 };
        return true;
    }

    public IReadOnlyList<ItemDefinition> GetItems()
    {
        lock (_gate)
            return _items.OrderBy(i => i.Category).ThenBy(i => i.Name).ToList();
    }

    public static IReadOnlyList<ItemDefinition> GetBuiltInPresets() => DefaultItems();

    public static IReadOnlyList<(string Id, string Label)> VerifiedVehicles { get; } =
    [
        ("banshee", "Sport · Bravado Banshee"),
        ("cheetah2", "Classic · '95 Grotti Cheetah"),
        ("infernus2", "Classic · '96 Pegassi Infernus"),
        ("coquette4", "Sport · Invetero Coquette D10"),
        ("coquette", "Sport · Invetero Coquette"),
        ("dominator9", "Muscle · Vapid Dominator GT"),
        ("gauntlet4", "Muscle · Bravado Gauntlet Hellfire"),
        ("buffalo6", "Sedan · '19 Bravado Buffalo"),
        ("elegy", "Sport · '90 Annis Elegy"),
        ("sultan", "Sport · Emperor Sultan"),
        ("comet", "Sport · Pfister Comet"),
        ("sanchez", "Bike · Maibatsu Sanchez"),
        ("bmx", "Bike · Tuff BMX"),
        ("eboost", "Bike · Shift-E FAN-E"),
        ("swamp", "Airboat · Bravado Swamp Blaster"),
        ("sandking_4dr", "Offroad · Vapid Sandking XL"),
        ("buzzard", "Heli · Bottcher Buzzard"),
        ("polmav", "Heli · Police Maverick"),
        ("lazer", "Jet · P-996 LAZER"),
        ("jetmax", "Boat · Jetmax"),
        ("fbi", "Law · FIB Cruiser"),
        ("riot", "Law · Brute Police Riot"),
        ("ambulance", "Emergency · Declasse Ambulance"),
        ("insurgent", "Armored · HVY Insurgent"),
        ("apc", "Armored · Hauners APC"),
        ("rhino", "Tank · Hauners Rhino"),
    ];

    public ItemDefinition UpsertItem(string? id, string name, string category, double weight, int maxStack)
    {
        string cleanName = string.IsNullOrWhiteSpace(name) ? "Item" : name.Trim();
        string cleanId = string.IsNullOrWhiteSpace(id)
            ? cleanName.ToLowerInvariant().Replace(' ', '_')
            : id.Trim().ToLowerInvariant();
        string cleanCat = string.IsNullOrWhiteSpace(category) ? "general" : category.Trim().ToLowerInvariant();

        var item = new ItemDefinition(
            cleanId,
            cleanName,
            cleanCat,
            Math.Max(0, Math.Round(weight, 2)),
            Math.Clamp(maxStack, 1, 9999));

        lock (_gate)
        {
            _items.RemoveAll(i => i.Id.Equals(cleanId, StringComparison.OrdinalIgnoreCase));
            _items.Add(item);
            SaveAtomic(_itemsPath, _items);
        }
        return item;
    }

    public bool RemoveItem(string id)
    {
        lock (_gate)
        {
            int removed = _items.RemoveAll(i => i.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (removed > 0) SaveAtomic(_itemsPath, _items);
            return removed > 0;
        }
    }

    public IReadOnlyList<WaypointEntry> GetWaypoints()
    {
        lock (_gate)
            return _waypoints.OrderBy(w => w.Category).ThenBy(w => w.Name).ToList();
    }

    public WaypointEntry UpsertWaypoint(string? id, string name, double x, double y, double z, string category = "spawn")
    {
        string cleanName = string.IsNullOrWhiteSpace(name) ? "Waypoint" : name.Trim();
        string cleanId = string.IsNullOrWhiteSpace(id) ? $"wp-{Guid.NewGuid():N}"[..10] : id.Trim().ToLowerInvariant();
        var wp = new WaypointEntry(
            cleanId,
            cleanName,
            Math.Round(x, 2),
            Math.Round(y, 2),
            Math.Round(z, 2),
            string.IsNullOrWhiteSpace(category) ? "spawn" : category.Trim().ToLowerInvariant());

        lock (_gate)
        {
            _waypoints.RemoveAll(w => w.Id.Equals(cleanId, StringComparison.OrdinalIgnoreCase));
            _waypoints.Add(wp);
            SaveAtomic(_waypointsPath, _waypoints);
        }
        return wp;
    }

    public bool RemoveWaypoint(string id)
    {
        lock (_gate)
        {
            int removed = _waypoints.RemoveAll(w => w.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (removed > 0) SaveAtomic(_waypointsPath, _waypoints);
            return removed > 0;
        }
    }

    private static List<T> LoadOrSeed<T>(string path, Func<List<T>> seedFactory)
    {
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<List<T>>(File.ReadAllText(path), JsonOptions) ?? seedFactory();
        }
        catch { /* corrupt catalog -> reseed cleanly */ }

        List<T> seeded = seedFactory();
        SaveAtomic(path, seeded);
        return seeded;
    }

    private static void SaveAtomic<T>(string path, List<T> list)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(list, JsonOptions));
        File.Move(tmp, path, overwrite: true);
    }

    private static List<ItemDefinition> DefaultItems() =>
    [
        new("medkit", "Heal (First Aid Kit)", "medical", 1.2, 5),
        new("armour_vest", "Full Armor Vest", "combat", 2.8, 2),
        new("repair_kit", "Vehicle Repair Kit", "tools", 3.5, 3),
        new("ammo", "Refill Equipped Weapon Ammo", "ammo", 0.5, 10),
        new("infinite_ammo", "Infinite Ammo Toggle (ON)", "perk", 0.0, 1),
        new("pistol", "Weapon · Pistol", "weapon", 1.0, 250),
        new("carbine", "Weapon · Carbine Rifle", "weapon", 3.2, 250),
        new("shotgun", "Weapon · Pump Shotgun", "weapon", 3.6, 120),
        new("smg", "Weapon · SMG", "weapon", 2.4, 250),
        new("sniper", "Weapon · Sniper Rifle", "weapon", 4.5, 60),
        new("rpg", "Weapon · RPG Launcher", "weapon", 6.5, 20),
        new("WEAPON_MINIGUN", "Weapon · Minigun", "weapon", 9.0, 500),
        new("WEAPON_MELEE_KNIFE", "Weapon · Combat Knife", "weapon", 0.4, 1),
        new("WEAPON_FIREEXTINGUISHER", "Tool · Fire Extinguisher", "gear", 3.0, 200),
        new("WEAPON_PETROLCAN", "Tool · Jerry Can", "gear", 4.0, 100),
        new("WEAPON_SNOWBALL", "Fun · Snowball", "gear", 0.2, 10),
    ];

    private static List<WaypointEntry> DefaultWaypoints() =>
    [
        new("vice_beach", "Vice Beach Pier", 1124.5, -1480.2, 12.4, "landmark"),
        new("downtown_plaza", "Downtown Plaza", 215.0, -810.5, 30.8, "spawn"),
        new("airport_runway", "International Airport", -1042.0, -2745.0, 3.6, "transport"),
        new("harbor_docks", "Port Vice Docks", 795.0, -2988.0, 6.2, "trade"),
    ];
}
