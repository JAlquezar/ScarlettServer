using System.Globalization;

namespace ScarlettServer.Services;

public sealed class CharacterAppearance
{
    public bool Completed { get; set; }
    public string BaseType { get; set; } = "jason";
    public string ModelHash { get; set; } = "";
    public List<string> Items { get; set; } = new();
    public float Dirt { get; set; }
    public float Wetness { get; set; }
    public string PresetName { get; set; } = "";
    public DateTimeOffset UpdatedUtc { get; set; } = DateTimeOffset.UtcNow;

    public static CharacterAppearance Sanitize(CharacterAppearance? raw, bool markCompleted = true)
    {
        if (raw is null)
            return new CharacterAppearance { Completed = markCompleted };

        string baseType = (raw.BaseType ?? "jason").Trim().ToLowerInvariant();
        if (baseType is not ("jason" or "lucia" or "ped"))
            baseType = "jason";

        string modelHash = NormalizeHex(raw.ModelHash);
        var items = new List<string>(32);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (raw.Items is not null)
        {
            foreach (string item in raw.Items)
            {
                string clean = NormalizeHex(item);
                if (string.IsNullOrEmpty(clean) || !seen.Add(clean))
                    continue;
                items.Add(clean);
                if (items.Count >= 32)
                    break;
            }
        }

        float dirt = float.IsFinite(raw.Dirt) ? Math.Clamp(raw.Dirt, 0f, 1f) : 0f;
        float wetness = float.IsFinite(raw.Wetness) ? Math.Clamp(raw.Wetness, 0f, 1f) : 0f;
        string preset = (raw.PresetName ?? "").Trim();
        if (preset.Length > 32) preset = preset[..32];

        return new CharacterAppearance
        {
            Completed = markCompleted || raw.Completed,
            BaseType = baseType,
            ModelHash = modelHash,
            Items = items,
            Dirt = MathF.Round(dirt, 2),
            Wetness = MathF.Round(wetness, 2),
            PresetName = preset,
            UpdatedUtc = DateTimeOffset.UtcNow,
        };
    }

    public static string NormalizeHex(string? raw)
    {
        string s = (raw ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(s))
            return string.Empty;
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            s = s[2..];
        if (s.Length is 0 or > 16)
            return string.Empty;
        return ulong.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong val) && val != 0
            ? $"0x{val:X}"
            : string.Empty;
    }
}

public sealed class SavedCharacterSlot
{
    public string SlotId { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Preset";
    public CharacterAppearance Appearance { get; set; } = new();
}
