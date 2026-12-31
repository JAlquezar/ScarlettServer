namespace ScarlettServer.Services.Scripting;

/// <summary>The money of the players, that the server keeps. Only the scripts of the server reach it, and each movement says who did it and why.</summary>
public sealed partial class ScriptWorld
{
    /// <summary>After each movement: (player, cash, bank, why, resource, the other player or nil). The first two are what changed.</summary>
    public const string MoneyEvent = "scarlett:moneyMoved";
    private const long MostMoney = 1_000_000_000;

    private void DefineMoney()
    {
        // Cash and bank, or nothing when the server does not know this player.
        Define("GetPlayerMoney", (ResourceVm _, ref MpReader a) =>
            PlayerAt(ref a) is { } m && _s.MoneyOf(m.Id) is { } has ? new MpWriter().Array(2).Int(has.Cash).Int(has.Bank).ToArray() : Nothing);
        // From the cash first and the rest from the bank. All of it or nothing.
        Define("TakePlayerMoney", (ResourceVm vm, ref MpReader a) => MoveMoney(vm, PlayerAt(ref a), ref a, (m, n, why) => _s.MoveMoney(m.Id, -n, vm.Name, why)));
        Define("GivePlayerMoney", (ResourceVm vm, ref MpReader a) => MoveMoney(vm, PlayerAt(ref a), ref a, (m, n, why) => _s.MoveMoney(m.Id, n, vm.Name, why)));
        Define("GivePlayerBankMoney", (ResourceVm vm, ref MpReader a) => MoveMoney(vm, PlayerAt(ref a), ref a, (m, n, why) => _s.GiveBank(m.Id, n, vm.Name, why)));
        // Between the cash and the bank of the same player.
        Define("DepositPlayerMoney", (ResourceVm vm, ref MpReader a) => MoveMoney(vm, PlayerAt(ref a), ref a, (m, n, why) => _s.BankMoney(m.Id, n, vm.Name, why)));
        Define("WithdrawPlayerMoney", (ResourceVm vm, ref MpReader a) => MoveMoney(vm, PlayerAt(ref a), ref a, (m, n, why) => _s.BankMoney(m.Id, -n, vm.Name, why)));
        // (from, to, amount, why). From bank to bank, in one step.
        Define("SendPlayerMoney", (ResourceVm vm, ref MpReader a) =>
        {
            Member? from = PlayerAt(ref a), to = PlayerAt(ref a);
            return MoveMoney(vm, from, ref a, (m, n, why) => to is not null && _s.SendMoney(m.Id, to.Id, n, vm.Name, why), to);
        });
    }

    private byte[] MoveMoney(ResourceVm vm, Member? m, ref MpReader a, Func<Member, long, string, bool> move, Member? other = null)
    {
        double amount = a.ReadNumber();
        string why = a.End ? "" : a.ReadString();
        if (amount is not (>= 1 and <= MostMoney) || amount != Math.Floor(amount)) throw new ScriptCallException($"the amount is a whole number from 1 to {MostMoney}");
        if (why.Length > 80) why = why[..80];
        if (m is null) return MpWriter.One(false);
        (long Cash, long Bank)? mine = _s.MoneyOf(m.Id), theirs = other is null ? null : _s.MoneyOf(other.Id);
        if (!move(m, (long)amount, why)) return MpWriter.One(false);
        TellMoney(m, mine, why, vm.Name, other);
        if (other is not null) TellMoney(other, theirs, why, vm.Name, m);
        return MpWriter.One(true);
    }

    private void TellMoney(Member m, (long Cash, long Bank)? before, string why, string resource, Member? other)
    {
        if (before is not { } was || _s.MoneyOf(m.Id) is not { } now) return;
        MpWriter w = new MpWriter().Array(6).Int(m.Number).Int(now.Cash - was.Cash).Int(now.Bank - was.Bank).Text(why).Text(resource);
        Emit(MoneyEvent, (other is null ? w.Raw(MpWriter.Nil) : w.Int(other.Number)).ToArray());
    }
}
