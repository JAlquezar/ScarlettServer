// SPDX-License-Identifier: Apache-2.0
namespace ScarlettServer.Services.Scripting;

/// <summary>What a character can be told to do. The numbers travel: ScriptWorldTasks.h of ScarlettLauncher has the same ones.</summary>
public enum PedTask : byte { None, Go, Drive, Cruise, Follow, Protect, Enter, Leave, Stay, Look, Attack, Flee, Scenario, Clip, Hands, Cower, Wander, Pull }

/// <summary>One thing to do. What does not apply to it is zero.</summary>
/// <param name="Who">Nobody, an entity of the network, or below zero a player by their number.</param>
/// <param name="Speed">On foot, from 1 that walks to 3 that runs as fast as it can. In a vehicle, metres each second. Zero to get in one: it is put there.</param>
/// <param name="Near">Metres: from where it has arrived, how near it stays, or from where it is safe.</param>
/// <param name="Number">A seat, how to drive, or 1: it also gets in the vehicle of whoever it follows, or it repeats the clip.</param>
/// <param name="Ms">For how long. Zero: without a limit.</param>
public sealed record PedTaskStep(PedTask Kind, long Who = 0, uint Car = 0, double X = 0, double Y = 0, double Z = 0, double Speed = 0, double Near = 0, int Number = 0, int Ms = 0, string Name = "", string Clip = "")
{
    /// <summary>What goes on until something else says so: its time is how long it lasts. For the rest it is how long it may take.</summary>
    public bool Lasts => Kind is PedTask.Cruise or PedTask.Follow or PedTask.Protect or PedTask.Stay or PedTask.Look or PedTask.Flee or PedTask.Scenario or PedTask.Clip or PedTask.Hands or PedTask.Cower or PedTask.Wander;
    /// <summary>The same word with which a resource asks for it.</summary>
    public string Word => Kind.ToString().ToLowerInvariant();

    /// <summary>A chain of them, as each game reads it: {series, marks, {{kind, who, car, x, y, z, speed, near, number, ms, name, clip}, ...}}.</summary>
    public static byte[] Write(int series, int marks, IReadOnlyCollection<PedTaskStep> steps)
    {
        MpWriter w = new MpWriter().Array(3).Int(series).Int(marks).Array(steps.Count);
        foreach (PedTaskStep s in steps)
            w.Array(12).Int((int)s.Kind).Int(s.Who).Int(s.Car).Number(s.X).Number(s.Y).Number(s.Z).Number(s.Speed).Number(s.Near).Int(s.Number).Int(s.Ms).Text(s.Name).Text(s.Clip);
        return w.ToArray();
    }
}
