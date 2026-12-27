namespace ScarlettServer.Services.Scripting;

/// <summary>The money of the players, that the server keeps. Only the scripts of the server reach it, and each movement says who did it and why.</summary>
public sealed partial class ScriptWorld
{
    private const long MostMoney = 1_000_000_000;

    private void DefineMoney()
    {
        // Cash and bank, or nothing when the server does not know this player.
        Define("GetPlayerMoney", (ResourceVm _, ref MpReader a) =>
            PlayerAt(ref a) is { } m && _s.MoneyOf(m.Id) is { } has ? new MpWriter().Array(2).Int(has.Cash).Int(has.Bank).ToArray() : Nothing);
        // From the cash first and the rest from the bank. All of it or nothing.
        Define("TakePlayerMoney", (ResourceVm vm, ref MpReader a) => MoveMoney(vm, ref a, -1));
        Define("GivePlayerMoney", (ResourceVm vm, ref MpReader a) => MoveMoney(vm, ref a, 1));
    }

    private byte[] MoveMoney(ResourceVm vm, ref MpReader a, int sign)
    {
        Member? m = PlayerAt(ref a);
        double amount = a.ReadNumber();
        string reason = a.End ? "" : a.ReadString();
        if (amount is not (>= 1 and <= MostMoney) || amount != Math.Floor(amount)) throw new ScriptCallException($"the amount is a whole number from 1 to {MostMoney}");
        return MpWriter.One(m is not null && _s.MoveMoney(m.Id, sign * (long)amount, vm.Name, reason.Length > 80 ? reason[..80] : reason));
    }
}
