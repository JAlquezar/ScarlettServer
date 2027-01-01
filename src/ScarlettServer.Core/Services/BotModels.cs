using System.Globalization;

namespace ScarlettServer.Services;

public enum BotBehavior
{
    FootOrbit,
    DriveVehicle,
    RidePlayerVehicle,
    PickupDriver,
    CombatDuel,
    /// <summary>Drives behind the player along the player's own path.</summary>
    Convoy,
    /// <summary>Parks a car near the player and gets out, so that the player can take it.</summary>
    Handoff,
    /// <summary>Shows next to the player a copy of what the player's game registers.</summary>
    Mirror,
    /// <summary>Does the same as the player a few meters to the side.</summary>
    Double,
    /// <summary>Stays close and revives the player shortly after a death.</summary>
    Medic,
    /// <summary>Collapses from time to time, so that the player can revive it.</summary>
    Patient,
    /// <summary>Does again what a player did while it was recorded.</summary>
    Replay,
}

public sealed record BotSpawnRequest(
    string? Name,
    BotBehavior Behavior = BotBehavior.FootOrbit,
    string VehicleId = "banshee",
    string WeaponId = "none",
    double OrbitRadius = 4.2,
    double AngularStep = 0.022,
    string ModelHashHex = "0x0",
    int SeatPreference = 1)
{
    public BotReplay? Replay { get; init; }
}

public sealed record BotInstanceInfo(
    string BotId,
    string Name,
    BotBehavior Behavior,
    string VehicleId,
    string WeaponId,
    string FollowingPlayerId,
    string LastCoordsSummary,
    long PacketsSent,
    bool IsDowned,
    int ActiveSeat,
    uint VehicleNetId);

/// <summary>
/// Clean-room RAGE 9 JOAAT hash helper, curated GTA VI weapon/outfit test presets,
/// and 26-field SYNC v3 wire builder for multi-bot simulation.
/// </summary>
public static class RageHashHelper
{
    public static IReadOnlyList<(string Id, string Label)> WeaponPresets { get; } =
    [
        ("none", "Unarmed"),
        ("WEAPON_PISTOL_M1899", "M1899 Pistol"),
        ("WEAPON_RIFLE_CARBINE", "Carbine Rifle"),
        ("WEAPON_SHOTGUN_PUMP", "Pump Shotgun"),
        ("WEAPON_SMG", "SMG"),
    ];

    /// <summary>Vehicles that game build 1.0.2.1 created correctly in our own sessions.</summary>
    public static IReadOnlyList<ulong> KnownVehicleModels { get; } =
    [
        0x370BE17E0B6B7ED5, 0xC5DFEB180225A12A, 0xE35F4C932B2E9C3F, 0xE10EC77986103679, 0x2C53994D504CB073, 0x233129AD7F008CCF,
    ];

    /// <summary>Real models have 64 bits. A short name such as "banshee" does not identify any vehicle of this game.</summary>
    public static bool TryParseVehicleModel(string? text, out ulong model)
    {
        string s = (text ?? "").Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        return ulong.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out model) && model > uint.MaxValue;
    }

    /// <summary>The number of 64 bits by which this game knows a model: MurmurHash3 of its name, in lower case. The same as ModelKey.h of the plugin.</summary>
    public static ulong ModelKey(string name)
    {
        byte[] text = System.Text.Encoding.UTF8.GetBytes(name);
        if (text.Length > 256) Array.Resize(ref text, 256);
        for (int i = 0; i < text.Length; i++) text[i] = text[i] switch { >= (byte)'A' and <= (byte)'Z' => (byte)(text[i] + 32), (byte)'\\' => (byte)'/', _ => text[i] };
        if (text.Length == 0) return 0;
        const ulong c1 = 0x87C37B91114253D5, c2 = 0x4CF5AD432745937F;
        static ulong Turn(ulong x, int by) => System.Numerics.BitOperations.RotateLeft(x, by);
        static ulong Last(ulong k) { k = (k ^ k >> 33) * 0xFF51AFD7ED558CCD; k = (k ^ k >> 33) * 0xC4CEB9FE1A85EC53; return k ^ k >> 33; }
        ulong a = 0, b = 0;
        Span<byte> tail = stackalloc byte[16];
        for (int at = 0; at < text.Length; at += 16)
        {
            bool whole = text.Length - at >= 16;
            tail.Clear();
            text.AsSpan(at, Math.Min(16, text.Length - at)).CopyTo(tail);
            a ^= Turn(System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(tail) * c1, 31) * c2;
            if (whole) a = (Turn(a, 27) + b) * 5 + 0x52DCE729;
            b ^= Turn(System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(tail[8..]) * c2, 33) * c1;
            if (whole) b = (Turn(b, 31) + a) * 5 + 0x38495AB5;
        }
        a ^= (ulong)text.Length; b ^= (ulong)text.Length;
        a += b; b += a;
        a = Last(a); b = Last(b);
        return a + b;
    }

    public static string[] MorphPoolHashes { get; } =
    [
        "0x0",
        "0x3D4B2FC9141785F8",
        "0x912C4A0B12904411",
    ];

    public static string[] OutfitPoolHashes { get; } =
    [
        "0xA14F843D",
        "0x3E8C1B20",
        "0x5B219E04",
    ];

    public static uint JoaatLower(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return 0;

        string s = input.Trim().ToLowerInvariant();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && uint.TryParse(s[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint hex))
        {
            return hex;
        }

        uint hash = 0;
        foreach (char c in s)
        {
            hash += (byte)c;
            hash += hash << 10;
            hash ^= hash >> 6;
        }
        hash += hash << 3;
        hash ^= hash >> 11;
        hash += hash << 15;
        return hash;
    }

    public static string ResolveWeaponHex(string? weaponId) =>
        string.IsNullOrWhiteSpace(weaponId) || weaponId.Equals("none", StringComparison.OrdinalIgnoreCase)
            ? "0x0"
            : $"0x{JoaatLower(weaponId):X}";

    public static string ResolveVehicleHex(string? vehicleId) =>
        string.IsNullOrWhiteSpace(vehicleId) || vehicleId.Equals("0x0", StringComparison.OrdinalIgnoreCase)
            ? "0x0"
            : $"0x{JoaatLower(vehicleId):X}";

    public static string BuildSyncV3Packet(
        string botId,
        double x,
        double y,
        double z,
        double headingRad,
        string vehModelHex,
        string pedModelHex,
        string displayName,
        long tickMs,
        double vx,
        double vy,
        int seat,
        uint vehNetId,
        string weaponHex,
        int health,
        bool isShooting,
        int armour)
    {
        double qw = Math.Cos(headingRad * 0.5);
        double qy = Math.Sin(headingRad * 0.5);
        double yawDeg = headingRad * (180.0 / Math.PI);
        string netHex = vehNetId == 0 ? "0" : $"0x{vehNetId:X}";
        int flags = isShooting ? 1 : 0;

        return string.Format(
            CultureInfo.InvariantCulture,
            "SYNC:{0}|{1:0.00}|{2:0.00}|{3:0.00}|{4:0.00}|{5}|{6}|{7}|0|{8}|{9:0.00}|{10:0.00}|0|{11:0.000}|0|{12:0.000}|0|{13}|{14}|{15}|{16}|0|0|{17:0.0}|{18}|{19}",
            botId, x, y, z, headingRad, vehModelHex, pedModelHex, displayName,
            tickMs, vx, vy, qw, qy, seat, netHex, weaponHex, health, yawDeg, flags, armour);
    }
}
