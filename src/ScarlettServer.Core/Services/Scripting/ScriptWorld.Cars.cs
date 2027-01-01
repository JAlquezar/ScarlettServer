// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>The papers of a vehicle: its plate, who has its keys, and how much fuel it has.</summary>
public sealed partial class ScriptWorld
{
    /// <summary>The game does not have the text that a script gives to a plate, so it lives in the state of the vehicle, and each game writes it on it.</summary>
    public const string PlateKey = "scarlett:plate";
    /// <summary>{closed = true, keys = {3, 7}}: shut for everybody but those players. Only the server writes it.</summary>
    public const string LockKey = "scarlett:lock";
    private const int PlateLetters = 8, MaxKeys = 64;
    /// <summary>What the game calls open and shut.</summary>
    private const int DoorsOpen = 1, DoorsShut = 2;

    private sealed class CarLock
    {
        public bool Closed { get; set; }
        public SortedSet<int> Keys { get; } = [];
    }

    private readonly Dictionary<string, CarLock> _carLocks = new(StringComparer.Ordinal);
    /// <summary>Bags of the vehicles whose plate was set by the server: nobody else changes it.</summary>
    private readonly HashSet<string> _platesOfServer = new(StringComparer.Ordinal);

    private EntityView? CarAt(ref MpReader a) => EntityAt(ref a) is { Kind: Snet2EntityKind.Vehicle } e ? e : null;

    private void DefineCars()
    {
        Define("GetVehicleNumberPlateText", (ResourceVm _, ref MpReader a) =>
        {
            if (CarAt(ref a) is not { } e) return MpWriter.OneRaw(MpWriter.Nil);
            ReadOnlySpan<byte> given = BagGet(BagOf(e), PlateKey);
            return given.SequenceEqual(MpWriter.Nil) && _s.Entities?.StateOf(e.NetId)?.Plate.Trim() is { Length: > 0 } own ? MpWriter.One(own) : MpWriter.OneRaw(given);
        });
        Define("SetVehicleNumberPlateText", (ResourceVm _, ref MpReader a) =>
        {
            if (CarAt(ref a) is not { } e) return MpWriter.One(false);
            SetPlate(BagOf(e), a.ReadAsText());
            return MpWriter.One(true);
        });
        // While nobody moves it there is no game to ask: it waits here for whoever comes.
        Define("SetVehicleFuelLevel", (ResourceVm _, ref MpReader a) =>
        {
            MpReader again = a;
            if (CarAt(ref again) is { Owner.Length: 0 } e) _s.Entities!.SetFuel(e.NetId, again.ReadNumber());
            else Order("SetVehicleFuelLevel", 1, ref a);
            return Nothing;
        });
        // A hundred is full. One that nobody has driven yet is as the game makes them.
        Define("GetVehicleFuelLevel", (ResourceVm _, ref MpReader a) =>
            MpWriter.One(CarAt(ref a) is not { } e ? 0.0 : _s.Entities?.StateOf(e.NetId) is { Fuel: < LiveVehicleAct.NoFuel } s ? s.Fuel / 2.54 : 100.0));
        // Its paint and its parts, in one text that is kept as it is and given back to another one of the same model.
        Define("ScarlettGetVehicleLook", (ResourceVm _, ref MpReader a) =>
            CarAt(ref a) is { } e && _s.Entities!.LookOf(e.NetId) is { Length: > 0 } look ? MpWriter.One(Convert.ToBase64String(look)) : MpWriter.OneRaw(MpWriter.Nil));
        Define("ScarlettSetVehicleLook", (ResourceVm _, ref MpReader a) =>
        {
            EntityView? e = CarAt(ref a);
            string text = a.End || a.NextIsNil ? "" : a.ReadAsText();
            byte[] look = new byte[Snet2EntityCodecs.MaxMetadataBytes];
            return MpWriter.One(e is not null && Convert.TryFromBase64String(text, look, out int length) && _s.Entities!.SetLook(e.NetId, look[..length]));
        });
        Define("GetVehicleDoorLockStatus", (ResourceVm _, ref MpReader a) =>
        {
            if (CarAt(ref a) is not { } e) return MpWriter.One(0L);
            if (_carLocks.GetValueOrDefault(BagOf(e)) is { Closed: true }) return MpWriter.One((long)DoorsShut);
            return MpWriter.One(Math.Max(DoorsOpen, (long)((uint)((_s.Entities?.StateOf(e.NetId)?.Flags ?? 0) & LiveVehicleFlags.Lock) >> 20)));
        });
        Define("ScarlettLockVehicle", (ResourceVm _, ref MpReader a) =>
        {
            if (CarAt(ref a) is not { } e) return MpWriter.One(false);
            bool closed = a.ReadTruth();
            return Relock(BagOf(e), l => l.Closed = closed);
        });
        Define("ScarlettGiveVehicleKey", (ResourceVm _, ref MpReader a) =>
        {
            EntityView? e = CarAt(ref a);
            return e is not null && PlayerAt(ref a) is { } m ? Relock(BagOf(e), l => { if (l.Keys.Count < MaxKeys) l.Keys.Add(m.Number); }) : MpWriter.One(false);
        });
        Define("ScarlettTakeVehicleKey", (ResourceVm _, ref MpReader a) =>
        {
            EntityView? e = CarAt(ref a);
            return e is not null && PlayerAt(ref a) is { } m ? Relock(BagOf(e), l => l.Keys.Remove(m.Number)) : MpWriter.One(false);
        });
        Define("ScarlettHasVehicleKey", (ResourceVm _, ref MpReader a) =>
        {
            EntityView? e = CarAt(ref a);
            return MpWriter.One(e is not null && PlayerAt(ref a) is { } m && _carLocks.GetValueOrDefault(BagOf(e)) is { } l && l.Keys.Contains(m.Number));
        });
    }

    private void SetPlate(string bag, string text)
    {
        BagSet(bag, PlateKey, new MpWriter().Text(text.Length > PlateLetters ? text[..PlateLetters] : text).ToArray(), replicated: true);
        _platesOfServer.Add(bag);
    }

    private byte[] Relock(string bag, Action<CarLock> change)
    {
        if (!_carLocks.TryGetValue(bag, out CarLock? l)) _carLocks[bag] = l = new CarLock();
        change(l);
        TellLock(bag, l);
        return MpWriter.One(true);
    }

    private void TellLock(string bag, CarLock l)
    {
        MpWriter w = new MpWriter().Map(2).Text("closed").Bool(l.Closed).Text("keys").Array(l.Keys.Count);
        foreach (int number in l.Keys) w.Int(number);
        BagSet(bag, LockKey, w.ToArray(), replicated: true);
    }

    /// <summary>Somebody else may come in later with the number of whoever leaves.</summary>
    private void ForgetKeysOf(int number)
    {
        foreach ((string bag, CarLock l) in _carLocks.ToArray()) if (l.Keys.Remove(number)) TellLock(bag, l);
    }

    /// <summary>What a game may not write, although it moves that vehicle.</summary>
    private bool OnlyServer(string bag, string key) => key is LockKey or MaxStarsKey or ShopsClosedKey or WorldSystemsKey or DoorRulesKey or BucketKey or WornKey or TiedKey or TasksKey or TaskStepKey or TaskFoeKey or ArmedKey or SeatKey || (key == PlateKey && _platesOfServer.Contains(bag));

    private static string BagOf(EntityView e) => EntityBag + e.NetId.ToString(CultureInfo.InvariantCulture);
}
