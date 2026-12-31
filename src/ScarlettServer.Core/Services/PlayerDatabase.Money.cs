namespace ScarlettServer.Services;

/// <summary>The movements of money that the scripts ask for. Each one is whole or it is nothing, also between two players.</summary>
public sealed partial class PlayerDatabase
{
    /// <summary>For the scripts. Giving goes to the cash; taking uses the cash and then the bank, and takes nothing when there is not enough.</summary>
    public bool TryMoveMoney(string playerId, long amount)
    {
        lock (_gate)
        {
            if (!_players.TryGetValue(playerId, out PlayerRecord? rec)) return false;
            long cash = Math.Max(0, rec.Stats.Money), bank = Math.Max(0, rec.Stats.Bank);
            if (amount < 0 && cash + bank < -amount) return false;
            long fromCash = amount < 0 ? Math.Min(cash, -amount) : 0;
            rec.Stats.Money = amount < 0 ? cash - fromCash : cash + amount;
            rec.Stats.Bank = amount < 0 ? bank - (-amount - fromCash) : bank;
            SaveUnlocked();
            return true;
        }
    }

    /// <summary>From the bank of one to the bank of the other, in one step: nobody can see it half done.</summary>
    public bool TrySendMoney(string fromId, string toId, long amount)
    {
        lock (_gate)
        {
            if (amount < 1 || !_players.TryGetValue(fromId, out PlayerRecord? from) || !_players.TryGetValue(toId, out PlayerRecord? to) || ReferenceEquals(from, to)) return false;
            if (from.Stats.Bank < amount) return false;
            from.Stats.Bank -= amount;
            to.Stats.Bank = Math.Max(0, to.Stats.Bank) + amount;
            SaveUnlocked();
            return true;
        }
    }

    /// <summary>From the cash to the bank, or back when it is below zero.</summary>
    public bool TryBankMoney(string playerId, long amount)
    {
        lock (_gate)
        {
            if (amount == 0 || !_players.TryGetValue(playerId, out PlayerRecord? rec)) return false;
            if (amount > 0 ? rec.Stats.Money < amount : rec.Stats.Bank < -amount) return false;
            rec.Stats.Money -= amount;
            rec.Stats.Bank += amount;
            SaveUnlocked();
            return true;
        }
    }

    /// <summary>A wage, that is not seen in cash.</summary>
    public bool TryGiveBank(string playerId, long amount)
    {
        lock (_gate)
        {
            if (amount < 1 || !_players.TryGetValue(playerId, out PlayerRecord? rec)) return false;
            rec.Stats.Bank = Math.Max(0, rec.Stats.Bank) + amount;
            SaveUnlocked();
            return true;
        }
    }
}
