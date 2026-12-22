namespace ScarlettServer.Services;

/// <summary>Binds each player id to the identity key that first joined with it.</summary>
public sealed partial class PlayerDatabase
{
    /// <summary>True when the player has no key yet or it is this one.</summary>
    public bool IsIdentityAllowed(string playerId, string? identityKeyHex)
    {
        lock (_gate)
        {
            return !_players.TryGetValue(playerId.Trim(), out PlayerRecord? rec)
                || rec.IdentityKeyHex.Length == 0
                || string.Equals(rec.IdentityKeyHex, identityKeyHex, StringComparison.OrdinalIgnoreCase);
        }
    }

    public bool TryBindIdentity(string playerId, string identityKeyHex)
    {
        lock (_gate)
        {
            if (!_players.TryGetValue(playerId.Trim(), out PlayerRecord? rec)) return false;
            if (rec.IdentityKeyHex.Length > 0)
                return string.Equals(rec.IdentityKeyHex, identityKeyHex, StringComparison.OrdinalIgnoreCase);
            rec.IdentityKeyHex = identityKeyHex.ToLowerInvariant();
            SaveUnlocked();
            return true;
        }
    }

    /// <summary>Forgets the key so a player who lost it can bind a new one.</summary>
    public bool ResetIdentity(string playerId)
    {
        lock (_gate)
        {
            if (!_players.TryGetValue(playerId.Trim(), out PlayerRecord? rec) || rec.IdentityKeyHex.Length == 0) return false;
            rec.IdentityKeyHex = "";
            SaveUnlocked();
            return true;
        }
    }
}
