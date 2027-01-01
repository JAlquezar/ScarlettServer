using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// The shops of the game, for the resources: whether they are open, what things cost in them, and what each player eats and drinks.
/// The game of each player has the shops; what the resources want goes in the shared states that it reads.
/// </summary>
public sealed partial class ScriptWorld
{
    /// <summary>In the state of everybody and in the one of a player. Only the server writes it.</summary>
    public const string ShopsClosedKey = "scarlett:shopsClosed";
    /// <summary>{thing, dollars, ...}</summary>
    public const string ShopPricesKey = "scarlett:shopPrices";
    /// <summary>What a client sends for each bite, and what the resources of the server get with the player in front.</summary>
    public const string ConsumedEvent = "scarlett:itemConsumed";
    private const int MostPrices = 2000, ConsumedEveryMs = 400;
    private const long MostDollars = 1_000_000_000;

    private readonly HashSet<(string Resource, int Number)> _shopsClosed = [];
    private readonly SortedDictionary<uint, (string Resource, long Dollars)> _shopPrices = [];
    private readonly Dictionary<int, long> _ateMs = [];

    private void DefineShops()
    {
        // (player, closed). -1 is everybody. They stay closed while one resource says so.
        Define("ScarlettCloseGameShops", (ResourceVm vm, ref MpReader a) =>
        {
            if (NumberOrAll(ref a) is not { } number) return MpWriter.One(false);
            if (a.End || a.ReadTruth()) _shopsClosed.Add((vm.Name, number)); else _shopsClosed.Remove((vm.Name, number));
            TellShopsClosed(number);
            return MpWriter.One(true);
        });
        // (thing, dollars). Without the dollars it costs what the game says.
        Define("ScarlettSetShopPrice", (ResourceVm vm, ref MpReader a) =>
        {
            uint item = a.NextIsText ? ItemFrom(a.ReadString()) : unchecked((uint)a.ReadInt());
            bool mine = !_shopPrices.TryGetValue(item, out var was) || was.Resource == vm.Name;
            if (!mine) return MpWriter.One(false);
            if (a.End || a.NextIsNil) _shopPrices.Remove(item);
            else
            {
                double dollars = a.ReadNumber();
                if (!(dollars >= 0 && dollars <= MostDollars)) return MpWriter.One(false);
                if (was.Resource is null && _shopPrices.Count >= MostPrices)
                {
                    _s.Log("WARN", $"script:{vm.Name}", $"ScarlettSetShopPrice: {MostPrices} prices in all");
                    return MpWriter.One(false);
                }
                _shopPrices[item] = (vm.Name, (long)dollars);
            }
            PricesChanged();
            return MpWriter.One(true);
        });
    }

    /// <summary>The number of a player, or zero for -1, which is everybody. Nothing if there is nobody with it.</summary>
    private int? NumberOrAll(ref MpReader a)
    {
        MpReader again = a;
        return PlayerAt(ref a) is { } m ? m.Number : again.ReadAsText() == "-1" ? 0 : null;
    }

    /// <summary>Eight hexadecimal digits, or a name.</summary>
    private static uint ItemFrom(string text)
    {
        string digits = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text;
        return digits.Length == 8 && uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint hex) ? hex : HashOfName(text);
    }
    /// <summary>The number that the game gives to a name.</summary>
    public static uint HashOfName(string name)
    {
        uint h = 0;
        foreach (byte b in System.Text.Encoding.UTF8.GetBytes(name.ToLowerInvariant())) { h += b; h += h << 10; h ^= h >> 6; }
        h += h << 3;
        h ^= h >> 11;
        return h + (h << 15);
    }

    private static string BagOf(int number) => number == 0 ? GlobalBag : PlayerBag + number.ToString(CultureInfo.InvariantCulture);

    private void TellShopsClosed(int number) =>
        BagSet(BagOf(number), ShopsClosedKey, _shopsClosed.Any(s => s.Number == number) ? new MpWriter().Bool(true).ToArray() : [0xC0], replicated: true);

    /// <summary>Told once at the end of the turn: a resource puts hundreds of them one by one.</summary>
    private void PricesChanged()
    {
        if (_pricesChanged) return;
        _pricesChanged = true;
        Post(TellShopPrices);
    }
    private bool _pricesChanged;
    private void TellShopPrices()
    {
        _pricesChanged = false;
        MpWriter w = new MpWriter().Array(_shopPrices.Count * 2);
        foreach ((uint item, (_, long dollars)) in _shopPrices) w.Int(item).Int(dollars);
        BagSet(GlobalBag, ShopPricesKey, _shopPrices.Count == 0 ? [0xC0] : w.ToArray(), replicated: true);
    }

    private void ShopsWithout(string resource)
    {
        foreach ((string Resource, int Number) key in _shopsClosed.Where(k => k.Resource == resource).ToArray()) { _shopsClosed.Remove(key); TellShopsClosed(key.Number); }
        foreach (uint item in _shopPrices.Where(p => p.Value.Resource == resource).Select(p => p.Key).ToArray()) { _shopPrices.Remove(item); PricesChanged(); }
    }

    private void ForgetShopsOf(int number)
    {
        _ateMs.Remove(number);
        _shopsClosed.RemoveWhere(k => k.Number == number);
    }

    /// <summary>The game of that player says so: a bite or a sip of something. It is as true as its game, so it is good for hunger and not for money.</summary>
    private void Consumed(Member m, byte[] data)
    {
        string kind, item;
        try { var r = new MpReader(data); if (r.ReadArrayHeader() != 2) return; kind = r.ReadString(); item = r.ReadString(); }
        catch (FormatException) { return; }
        long now = (long)Now;
        if (kind is not ("food" or "drink" or "alcohol") || item.Length != 8 || !item.All(char.IsAsciiHexDigitLower)) return;
        if (_ateMs.TryGetValue(m.Number, out long last) && now - last < ConsumedEveryMs) return;
        _ateMs[m.Number] = now;
        Emit(ConsumedEvent, new MpWriter().Array(3).Int(m.Number).Text(kind).Text(item).ToArray());
    }
}
