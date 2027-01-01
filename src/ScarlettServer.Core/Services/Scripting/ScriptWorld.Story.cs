using System;
using System.Collections.Generic;
using System.Linq;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// The systems with a name that the story of the game turns on: cash machines, hired cars, the cars of the player, collectibles...
/// A resource turns them off or on, for a player or for everybody. That no mission begins is decided in the game of each player.
/// </summary>
public sealed partial class ScriptWorld
{
    /// <summary>In the state of everybody and in the one of a player: {system, whether it is on, ...}. Only the server writes it.</summary>
    public const string WorldSystemsKey = "scarlett:worldSystems";
    private const int MostSystems = 64;

    private readonly Dictionary<(string Resource, int Number, uint System), bool> _systems = [];

    private void DefineStory() =>
        // (player, name, on). -1 is everybody. Without the last one this resource no longer says anything about it. Between two, off wins.
        Define("ScarlettSetWorldSystem", (ResourceVm vm, ref MpReader a) =>
        {
            if (NumberOrAll(ref a) is not { } number || a.End) return MpWriter.One(false);
            uint system = a.NextIsText ? ItemFrom(a.ReadString()) : unchecked((uint)a.ReadInt());
            var key = (vm.Name, number, system);
            if (a.End || a.NextIsNil) _systems.Remove(key);
            else if (!_systems.ContainsKey(key) && _systems.Keys.Count(k => k.Number == number) >= MostSystems)
            {
                _s.Log("WARN", $"script:{vm.Name}", $"ScarlettSetWorldSystem: {MostSystems} systems for a player, and for everybody");
                return MpWriter.One(false);
            }
            else _systems[key] = a.ReadTruth();
            TellSystems(number);
            return MpWriter.One(true);
        });

    private void TellSystems(int number)
    {
        (uint System, bool On)[] said = [.. _systems.Where(s => s.Key.Number == number).GroupBy(s => s.Key.System).OrderBy(g => g.Key).Select(g => (g.Key, g.All(s => s.Value)))];
        MpWriter w = new MpWriter().Array(said.Length * 2);
        foreach ((uint system, bool on) in said) w.Int(system).Bool(on);
        BagSet(BagOf(number), WorldSystemsKey, said.Length == 0 ? [0xC0] : w.ToArray(), replicated: true);
    }

    private void StoryWithout(string resource)
    {
        var gone = _systems.Keys.Where(k => k.Resource == resource).ToArray();
        foreach (var key in gone) _systems.Remove(key);
        foreach (int number in gone.Select(k => k.Number).Distinct()) TellSystems(number);
    }

    private void ForgetSystemsOf(int number)
    {
        foreach (var key in _systems.Keys.Where(k => k.Number == number).ToArray()) _systems.Remove(key);
    }
}
