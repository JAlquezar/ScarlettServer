namespace ScarlettServer.Services;

public sealed partial class PlayerDatabase
{
    public PlayerRecord? SaveAppearance(string playerId, CharacterAppearance incoming, bool markCompleted = true)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            return null;

        lock (_gate)
        {
            if (!_players.TryGetValue(playerId.Trim(), out PlayerRecord? rec))
                return null;

            CharacterAppearance clean = CharacterAppearance.Sanitize(incoming, markCompleted);
            rec.Appearance = clean;
            if (!string.IsNullOrWhiteSpace(clean.ModelHash))
                rec.CharacterModel = clean.ModelHash;
            else if (clean.BaseType is "jason" or "lucia")
                rec.CharacterModel = clean.BaseType;

            rec.LastSeenUtc = DateTimeOffset.UtcNow;
            SaveUnlocked();
            return Clone(rec);
        }
    }

    public PlayerRecord? ResetCharacterCreation(string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            return null;

        lock (_gate)
        {
            if (!_players.TryGetValue(playerId.Trim(), out PlayerRecord? rec))
                return null;

            rec.Appearance ??= new CharacterAppearance();
            rec.Appearance.Completed = false;
            rec.Appearance.UpdatedUtc = DateTimeOffset.UtcNow;
            SaveUnlocked();
            return Clone(rec);
        }
    }

    public PlayerRecord? SaveCharacterSlot(string playerId, string slotName, CharacterAppearance incoming)
    {
        if (string.IsNullOrWhiteSpace(playerId))
            return null;

        lock (_gate)
        {
            if (!_players.TryGetValue(playerId.Trim(), out PlayerRecord? rec))
                return null;

            rec.CharacterSlots ??= new List<SavedCharacterSlot>();
            string cleanName = string.IsNullOrWhiteSpace(slotName) ? $"Look #{rec.CharacterSlots.Count + 1}" : slotName.Trim();
            if (cleanName.Length > 28) cleanName = cleanName[..28];

            rec.CharacterSlots.RemoveAll(s => s.Name.Equals(cleanName, StringComparison.OrdinalIgnoreCase));
            rec.CharacterSlots.Insert(0, new SavedCharacterSlot
            {
                Name = cleanName,
                Appearance = CharacterAppearance.Sanitize(incoming, markCompleted: true),
            });
            if (rec.CharacterSlots.Count > 5)
                rec.CharacterSlots.RemoveRange(5, rec.CharacterSlots.Count - 5);

            SaveUnlocked();
            return Clone(rec);
        }
    }
}
