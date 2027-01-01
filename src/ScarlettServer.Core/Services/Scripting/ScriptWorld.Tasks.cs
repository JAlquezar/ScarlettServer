// SPDX-License-Identifier: Apache-2.0
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// What the characters of a resource do: a list of tasks for each one, kept here. The game that moves it does them (ScriptWorldTasks.h of
/// ScarlettLauncher) and says when each one is over, so another game goes on where the previous one left it, and with nobody near it waits.
/// </summary>
public sealed partial class ScriptWorld
{
    /// <summary>In the state of a character, as PedTaskStep.Write leaves it. Only the server writes these four.</summary>
    public const string TasksKey = "scarlett:tasks";
    /// <summary>{series, how many steps it has finished}. Apart, so that the whole list does not travel again at each one.</summary>
    public const string TaskStepKey = "scarlett:step";
    /// <summary>Who attacks whoever it protects, as in PedTaskStep.Who.</summary>
    public const string TaskFoeKey = "scarlett:foe";
    /// <summary>{weapon, rounds} that it was given: whoever moves it next gives it again.</summary>
    public const string ArmedKey = "scarlett:armed";
    /// <summary>From the game that moves it: {its number, series, step, whether it is done, why not}. It never reaches a resource.</summary>
    public const string TaskSaidEvent = "scarlett:taskSaid";
    private const int MostSteps = 32, TaskRepeats = 1, TaskReacts = 2;
    /// <summary>Between what the game sees and what it has told the server so far, a vehicle has gone on for some metres.</summary>
    private const double ArriveSlack = 10;
    private const ulong TasksMs = 250, FoeMs = 20_000;

    private sealed class Chain
    {
        public required string Resource { get; init; }
        public required int Series { get; init; }
        public required PedTaskStep[] Steps { get; init; }
        public required int Marks { get; init; }
        /// <summary>How many it has finished, also in the previous rounds.</summary>
        public int Done { get; set; }
        public ulong SpentMs { get; set; }
        public ulong SeenMs { get; set; }
        public string? Company { get; set; }
        public long Foe { get; set; }
        public ulong FoeUntilMs { get; set; }
        public int Index => Done % Steps.Length;
        public PedTaskStep Step => Steps[Index];
    }

    private readonly Dictionary<uint, Chain> _chains = [];
    private int _lastSeries;
    private ulong _tasksLookedAt;
    /// <summary>Somebody is protected. The relay asks it in its thread for each blow.</summary>
    private volatile bool _someoneGuarded;

    private void DefineTasks()
    {
        // (character, { step, ... } or one step, { loop, reacts }). True, or false and why. An empty list: it stops.
        Define("ScarlettPedTasks", (ResourceVm vm, ref MpReader a) =>
        {
            EntityView? e = EntityAt(ref a);
            if (e is not { Kind: Snet2EntityKind.Ped }) return NotDone("there is no such character");
            var steps = new List<PedTaskStep>();
            if (a.NextIsArray)
                for (int n = a.ReadArrayHeader(); n > 0; n--)
                {
                    if (ReadStep(ref a, e.NetId, out PedTaskStep? one) is { } no) return NotDone($"step {steps.Count + 1}: {no}");
                    steps.Add(one!);
                }
            else if (ReadStep(ref a, e.NetId, out PedTaskStep? only) is { } no) return NotDone(no);
            else steps.Add(only!);
            int marks = 0;
            if (!a.End && a.TryReadMapHeader(out int options))
                for (int i = 0; i < options; i++)
                {
                    int mark = a.ReadAsText() switch { "loop" => TaskRepeats, "reacts" => TaskReacts, _ => 0 };
                    if (a.ReadTruth()) marks |= mark;
                }
            if (steps.Count > MostSteps) return NotDone($"{MostSteps} steps for each character");
            if (steps.Count > 0 && WhyNotHold(vm.Name, e) is { } held) return NotDone(held);
            if (steps.Count == 0) StopTasks(e.NetId); else GiveTasks(vm.Name, e, [.. steps], marks);
            return MpWriter.One(true);
        });
        // What it does now, which step it is and how many there are. Nothing: nil.
        Define("ScarlettGetPedTask", (ResourceVm _, ref MpReader a) => EntityAt(ref a) is { } e && _chains.GetValueOrDefault(e.NetId) is { } c
            ? new MpWriter().Array(3).Text(c.Step.Word).Int(c.Index + 1).Int(c.Steps.Length).ToArray() : MpWriter.OneRaw(MpWriter.Nil));
        DefineTaskNames();
        DefineStreetPeople();
    }

    private void GiveTasks(string resource, EntityView e, PedTaskStep[] steps, int marks)
    {
        string bag = BagOf(e);
        marks |= Hold(resource, e);
        var c = new Chain { Resource = resource, Series = ++_lastSeries, Steps = steps, Marks = marks, SeenMs = Now };
        bool had = _chains.ContainsKey(e.NetId);
        _chains[e.NetId] = c;
        if (had) foreach (string key in new[] { TaskStepKey, TaskFoeKey }) BagSet(bag, key, [0xC0], replicated: true);
        BagSet(bag, TasksKey, PedTaskStep.Write(c.Series, marks, steps), replicated: true);
        KeepCompany(e.NetId, c);
        _someoneGuarded |= steps.Any(s => s.Kind == PedTask.Protect);
        _tasksLookedAt = 0;
    }

    /// <summary>It is left with nothing to do, without telling anybody.</summary>
    private bool StopTasks(uint netId)
    {
        LetGoOfStreet(netId);
        if (!_chains.Remove(netId)) return false;
        if (_chains.Count == 0) _someoneGuarded = false;
        string bag = EntityBag + netId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (_bags.ContainsKey(bag)) foreach (string key in new[] { TasksKey, TaskStepKey, TaskFoeKey }) BagSet(bag, key, [0xC0], replicated: true);
        _s.Entities?.SetCompany(netId, null);
        return true;
    }

    /// <param name="what">For the resources: step, done, failed or dead.</param>
    /// <param name="why">Only when it failed: gone, time, or what the game says.</param>
    private void TellTask(uint netId, string what, int step, string word, string why = "") =>
        Emit("scarlett:task", new MpWriter().Array(5).Int(netId).Text(what).Int(step).Text(word).Text(why.Length == 0 ? null : why).ToArray());

    private void EndTasks(uint netId, Chain c, string what, string why = "")
    {
        if (!ReferenceEquals(_chains.GetValueOrDefault(netId), c)) return;
        StopTasks(netId);
        TellTask(netId, what, c.Index + 1, c.Step.Word, why);
    }

    private void NextTask(uint netId, Chain c)
    {
        (int step, string word) = (c.Index + 1, c.Step.Word);
        if (step == c.Steps.Length && (c.Marks & TaskRepeats) == 0) { EndTasks(netId, c, "done"); return; }
        c.Done++;
        c.SpentMs = 0;
        string bag = EntityBag + netId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        SetFoe(bag, c, 0);
        BagSet(bag, TaskStepKey, new MpWriter().Array(2).Int(c.Series).Int(c.Done).ToArray(), replicated: true);
        KeepCompany(netId, c);
        TellTask(netId, "step", step, word);
    }

    private void SetFoe(string bag, Chain c, long who)
    {
        if (who != 0) c.FoeUntilMs = Now + FoeMs;
        if (c.Foe == who) return;
        c.Foe = who;
        BagSet(bag, TaskFoeKey, who == 0 ? [0xC0] : new MpWriter().Int(who).ToArray(), replicated: true);
    }

    /// <summary>Whoever moves its vehicle, or the one that it follows, is who should move it too.</summary>
    private void KeepCompany(uint netId, Chain c)
    {
        PedTaskStep s = c.Step;
        string? with = s.Car != 0 && _s.Entities?.Find(s.Car) is { Owner.Length: > 0 } car ? car.Owner
            : s.Kind is PedTask.Flee or PedTask.Look ? null
            : s.Who < 0 ? Numbered(-s.Who)?.Id : s.Who > 0 && _s.Entities?.Find((uint)s.Who) is { Owner.Length: > 0 } other ? other.Owner : null;
        if (with == c.Company) return;
        c.Company = with;
        _s.Entities?.SetCompany(netId, with);
    }

    /// <summary>What no game can say, or what has to be known also while nobody moves it. Gives when to look again.</summary>
    private ulong TasksTurn()
    {
        if (_chains.Count == 0) return ulong.MaxValue;
        ulong now = Now;
        if (now < _tasksLookedAt + TasksMs) return _tasksLookedAt + TasksMs;
        _tasksLookedAt = now;
        bool on = _s.TasksOn();
        foreach ((uint id, Chain c) in _chains.ToArray())
        {
            if (!ReferenceEquals(_chains.GetValueOrDefault(id), c)) continue;  // a resource changed it just now
            ulong passed = now - c.SeenMs;
            c.SeenMs = now;
            if (_s.Entities?.Find(id) is not { } e) { _chains.Remove(id); _held.Remove(id); continue; }
            if (e.Dead) { EndTasks(id, c, "dead"); continue; }
            if (StreetIsOver(id, e, now) is { } over) { EndTasks(id, c, "failed", over); continue; }
            PedTaskStep s = c.Step;
            if (s.Kind == PedTask.Attack && Fell(s.Who)) { NextTask(id, c); continue; }
            if ((s.Who != 0 && !IsThere(s.Who)) || (s.Car != 0 && _s.Entities.Find(s.Car) is not { Dead: false })) { EndTasks(id, c, "failed", "gone"); continue; }
            if (c.Foe != 0 && (now >= c.FoeUntilMs || Fell(c.Foe) || !IsThere(c.Foe))) SetFoe(BagOf(e), c, 0);
            KeepCompany(id, c);
            if (!on || e.Owner.Length == 0) continue;
            c.SpentMs += passed;
            if (s.Ms == 0 || c.SpentMs < (ulong)s.Ms) continue;
            if (s.Lasts) NextTask(id, c); else EndTasks(id, c, "failed", "time");
        }
        return _chains.Count == 0 ? ulong.MaxValue : now + TasksMs;
    }

    private bool IsThere(long who) => who < 0 ? Numbered(-who) is { } m && SeenOf(m) is not null : _s.Entities?.Find((uint)who) is not null;
    /// <summary>The body of a character that has died goes away after a while: one that is not there any more is not attacked either.</summary>
    private bool Fell(long who) => who < 0 ? Numbered(-who) is { } m && SeenOf(m) is { Health: <= 0 } : _s.Entities?.Find((uint)who) is not { Dead: false };

    /// <summary>The game that moves it says that a step is over, or that it cannot be done. What can be seen from here has to agree.</summary>
    private void TaskSaid(Member m, byte[] data)
    {
        uint id;
        long series, at;
        bool done;
        string why;
        try
        {
            var a = new MpReader(data);
            if (a.ReadArrayHeader() < 5) return;
            (id, series, at, done, why) = ((uint)a.ReadInt(), a.ReadInt(), a.ReadInt(), a.ReadTruth(), a.ReadAsText());
        }
        catch (FormatException) { return; }
        if (_chains.GetValueOrDefault(id) is not { } c || c.Series != series || c.Done != at) return;
        if (_s.Entities?.Find(id) is not { } e || !e.Owner.Equals(m.Id, StringComparison.OrdinalIgnoreCase)) return;
        if (!done) EndTasks(id, c, "failed", why.Length is > 0 and <= 16 && why.All(char.IsAsciiLetterLower) ? why : "blocked");
        else if (IsOver(e, c.Step)) NextTask(id, c);
    }

    private bool IsOver(EntityView e, PedTaskStep s)
    {
        double away = PlaceOf(s) is { } at ? Away(at.X - e.X, at.Y - e.Y, at.Z - e.Z) : double.MaxValue;
        return s.Kind switch
        {
            PedTask.Go or PedTask.Drive => away <= s.Near + ArriveSlack,
            PedTask.Flee => away >= s.Near - ArriveSlack,
            PedTask.Enter => e.ParentNetId == s.Car,
            PedTask.Leave => e.ParentNetId == 0,
            PedTask.Pull => e.ParentNetId != 0,
            PedTask.Attack => Fell(s.Who),
            PedTask.Look or PedTask.Scenario or PedTask.Clip => true,
            _ => false,
        };
    }

    private (double X, double Y, double Z)? PlaceOf(PedTaskStep s)
    {
        if (s.Who == 0) return (s.X, s.Y, s.Z);
        if (s.Who < 0) return Numbered(-s.Who) is { } m && SeenOf(m) is { } p ? (p.X, p.Y, p.Z) : null;
        return _s.Entities?.Find((uint)s.Who) is { } e ? (e.X, e.Y, e.Z) : null;
    }

    /// <summary>A blow between players that counts: who protects the one that was hit goes for the other. From the relay, in its thread.</summary>
    public void PlayerHurt(string playerId, string byId)
    {
        if (!_someoneGuarded || !_members.TryGetValue(playerId, out Member? m) || !_members.TryGetValue(byId, out Member? by)) return;
        Post(() =>
        {
            if (!IsHere(m) || !IsHere(by)) return;
            foreach ((uint id, Chain c) in _chains.ToArray())
                if (c.Step is { Kind: PedTask.Protect } s && s.Who == -m.Number) SetFoe(EntityBag + id.ToString(System.Globalization.CultureInfo.InvariantCulture), c, -by.Number);
        });
    }

    private void TasksWithout(string resource)
    {
        WatchStreet(resource, false);
        foreach (uint id in _chains.Where(c => c.Value.Resource == resource).Select(c => c.Key).ToArray()) StopTasks(id);
    }
}
