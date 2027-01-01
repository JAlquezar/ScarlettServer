// SPDX-License-Identifier: Apache-2.0
using System.Collections.Generic;
using System.Linq;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// Functions of FiveM that a script of the server calls on somebody or something. Here nobody simulates in the server: the order goes to
/// the computer that moves it, as FiveM does too. And the ones that do nothing here, with the answer that lets their script go on.
/// </summary>
public sealed partial class ScriptWorld
{
    /// <summary>What a client obeys, by its name (ScriptWorldFiveM.h of ScarlettLauncher). An event of this name never reaches a resource.</summary>
    public const string OrderEvent = "scarlett:order";

    /// <summary>What comes back: "0" zero, "f" false, "l" an empty list, "" nothing. Why, in the log, once for each resource.</summary>
    private static readonly (string Back, string Why, string Names)[] Idle =
    [
        ("", "the animations of GTA V are not in this game", "TaskPlayAnim TaskPlayAnimAdvanced"),
        ("", "the parts of the weapons have no function that is verified", "GiveWeaponComponentToPed RemoveWeaponComponentFromPed"),
        ("0", "the server only keeps vehicles and people: an object is made by a script of the client", "CreateObject CreateObjectNoOffset"),
        ("0", "the server makes people on the street: TaskWarpPedIntoVehicle puts one in a vehicle", "CreatePedInsideVehicle"),
        ("l", "the server only keeps vehicles and people: an object is made by a script of the client", "GetAllObjects"),
        ("", "each group of players is a world apart already, and its people of the street are the ones of its players", "SetRoutingBucketPopulationEnabled"),
        ("", "what a player may make is decided for the whole server, not for each group", "SetRoutingBucketEntityLockdownMode"),
        ("", "nobody has verified this function in this game", "SetPedToRagdoll SetPedComponentVariation SetPedPropIndex SetPedHairColor SetPedHeadBlendData"),
    ];

    private readonly HashSet<(uint, string)> _idleTold = [];

    /// <summary>Those names, each with its reason, for docs/compat/functions-idle-server.txt.</summary>
    public static IEnumerable<(string Name, string Why)> IdleNames => Idle.SelectMany(i => i.Names.Split(' ').Select(n => (n, i.Why)));

    private void DefineFiveM()
    {
        // e: somebody or something. Everything else goes as it is.
        foreach ((string name, int entities) in new[]
        {
            ("SetEntityCoords", 1), ("SetEntityHeading", 1), ("FreezeEntityPosition", 1), ("SetPedArmour", 1), ("GiveWeaponToPed", 1), ("RemoveWeaponFromPed", 1), ("RemoveAllPedWeapons", 1), ("SetPedAmmo", 1), ("ClearPedTasks", 1),
            ("ClearPedTasksImmediately", 1), ("TaskWarpPedIntoVehicle", 2), ("SetPedIntoVehicle", 2), ("SetVehicleDoorsLocked", 1),
            ("SetVehicleColours", 1), ("SetVehicleCustomPrimaryColour", 1), ("SetVehicleCustomSecondaryColour", 1),
        })
            Define(name, (ResourceVm _, ref MpReader a) => { Order(name, entities, ref a); return Nothing; });

        // What the game of each player tells of itself. Of the people on the street, nothing.
        Define("GetPedArmour", (ResourceVm _, ref MpReader a) => MpWriter.One((long)(OfPed(a.ReadInt())?.Armour ?? 0)));
        foreach (string name in new[] { "GetSelectedPedWeapon", "GetCurrentPedWeapon" })
            Define(name, (ResourceVm _, ref MpReader a) => MpWriter.One((long)(int)(OfPed(a.ReadInt())?.WeaponHash ?? 0)));

        Define("GetPlayerTimeOnline", (ResourceVm _, ref MpReader a) => MpWriter.One(PlayerAt(ref a) is { } m ? ((long)Now - m.Since) / 1000 : 0L));
        Define("GetPlayerLastMsg", (ResourceVm _, ref MpReader a) => MpWriter.One((long)(PlayerAt(ref a) is { } m ? _s.FindPlayer(m.Id)?.SilentMs ?? 0 : 0)));

        foreach ((string back, string why, string names) in Idle)
            foreach (string name in names.Split(' '))
                _idleIds[name] = AddFunction((ResourceVm vm, ref MpReader _) =>
                {
                    if (_idleTold.Add((vm.Instance, name))) _s.Log("INFO", $"script:{vm.Name}", $"{name} does nothing here: {why}");
                    return back switch { "0" => MpWriter.One(0L), "f" => MpWriter.One(false), "l" => new MpWriter().Array(1).Array(0).ToArray(), _ => Nothing };
                });
    }

    private readonly Dictionary<string, int> _idleIds = new(System.StringComparer.Ordinal);

    /// <summary>To the player whose character it is, or to the one who moves it. Nobody near it: nothing can be done.</summary>
    private void Order(string name, int entities, ref MpReader a)
    {
        var rest = new List<byte[]>();
        Member? to = null;
        for (int i = 0; !a.End; i++)
        {
            if (i >= entities) { rest.Add(a.ReadRaw().ToArray()); continue; }
            long id = a.NextIsNil ? 0 : a.ReadInt();
            bool person = id >= PlayerPeds;
            if (i == 0) to = person ? Numbered(id - PlayerPeds) : id > 0 && _s.Entities?.Find((uint)id) is { Owner.Length: > 0 } e ? _members.GetValueOrDefault(e.Owner) : null;
            // Zero and a player, or one and the number that everybody has for that thing.
            rest.Add(new MpWriter().Array(2).Int(person ? 0 : 1).Int(person ? id - PlayerPeds : id).ToArray());
        }
        if (to is not { Listening: true }) return;
        MpWriter w = new MpWriter().Array(rest.Count + 1).Text(name);
        foreach (byte[] one in rest) w.Raw(one);
        Send(to, new ScriptMessage(ScriptMessageKind.Event, OrderEvent) { Data = w.ToArray() });
    }
}
