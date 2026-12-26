using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// Who asks to come in: playerConnecting with its deferrals. Any resource may keep the player waiting, tell it something, show it a
/// form or refuse it, and the player only comes in when all of those that asked for time are done.
/// </summary>
public sealed partial class ScriptWorld
{
    public const int MaxCardBytes = 256 << 10, MaxAnswerBytes = 16 << 10;
    /// <summary>Above every number of a player that is in, as in FiveM.</summary>
    private const int FirstVisitor = 0x1_0000;
    private const string Refused = "The server did not let you in.";

    private sealed record Card(int Id, string Owner, string Json);

    private sealed class Visitor
    {
        public required Member Who { get; init; }
        public required Door Door { get; init; }
        public bool Asked { get; set; }
        public string Reason { get; set; } = "";
        /// <summary>What each resource that asked for time says, in the order in which they asked.</summary>
        public List<(string Resource, string Text)> Waiting { get; } = [];
        public List<Card> Cards { get; } = [];
        public JsonObject Handover { get; } = [];
    }

    private readonly Dictionary<long, Visitor> _visitors = [];
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (int Number, string Handover)> _admitted = new(StringComparer.OrdinalIgnoreCase);
    private int _lastVisitor = FirstVisitor - 1, _lastCard;

    /// <summary>Asks the resources about a player. From any thread.</summary>
    public Door Knock(string playerId, string name, string ip)
    {
        int number = Interlocked.Increment(ref _lastVisitor);
        var door = new Door(number);
        Post(() =>
        {
            var v = new Visitor { Who = new Member { Number = number, Id = playerId, Name = name, Ip = ip }, Door = door };
            _visitors[number] = v;
            bool allowed = Deliver("playerConnecting", MpWriter.One(name), number, net: false);
            v.Asked = true;
            if (!allowed) Finish(v, false, v.Reason);
            else Settle(v);
        });
        return door;
    }

    /// <summary>The player went away, or took too long.</summary>
    public void Leave(Door door, string reason) => Post(() => { if (_visitors.TryGetValue(door.Number, out Visitor? v)) Finish(v, false, reason); });

    /// <summary>What the player wrote in the form. It comes from its computer: the resource has to check it.</summary>
    public void Answer(Door door, int cardId, string json) => Post(() =>
    {
        if (!_visitors.TryGetValue(door.Number, out Visitor? v) || v.Cards.FirstOrDefault(c => c.Id == cardId) is not { } card || Find(card.Owner) is not { } r) return;
        byte[] args = new MpWriter().Array(2).Int(door.Number).Text(json).ToArray();
        Enter(r, VmEntry.Event, new MpWriter().Array(4).Text("#card").Int(door.Number).Bool(false).TextBytes(args).ToArray());
        if (r.Js is null) return;
        r.Js.DispatchEvent("#card", door.Number.ToString(CultureInfo.InvariantCulture), args, out string error);
        Complain(r, error);
    });

    /// <summary>What the resources gave to deferrals.handover goes with the rest that the loading screen finds in window.nuiHandoverData.</summary>
    private string WithHandover(string facts, string playerId)
    {
        if (!_admitted.TryGetValue(playerId, out var a) || JsonNode.Parse(a.Handover) is not JsonObject { Count: > 0 } given) return facts;
        JsonObject all = JsonNode.Parse(facts)!.AsObject();
        if (all["handover"] is not JsonObject handover) all["handover"] = handover = [];
        foreach ((string key, JsonNode? value) in given) handover[key] = value?.DeepClone();
        return all.ToJsonString();
    }

    private void Settle(Visitor v)
    {
        if (!v.Asked) return;
        if (v.Waiting.Count == 0) { Finish(v, true, ""); return; }
        Card? card = v.Cards.LastOrDefault();
        v.Door.Show(string.Join('\n', v.Waiting.Select(w => w.Text).Where(t => t.Length > 0)), card?.Id ?? 0, card?.Json ?? "");
    }

    private void Finish(Visitor v, bool allowed, string reason)
    {
        if (!_visitors.Remove(v.Who.Number)) return;
        if (allowed) _admitted[v.Who.Id] = (v.Who.Number, v.Handover.ToJsonString());
        else _s.Log("INFO", "scripts", $"{v.Who.Name} was not let in: {(reason.Length > 0 ? reason : Refused)}");
        v.Door.Decide(allowed, allowed ? "" : reason.Trim().Length > 0 ? reason.Trim() : Refused);
    }

    /// <summary>A resource that stops cannot answer any more, and letting the player in would skip what it was checking.</summary>
    private void DoorsWithout(string resource)
    {
        foreach (Visitor v in _visitors.Values.Where(v => v.Waiting.Any(w => w.Resource == resource)).ToArray()) Finish(v, false, $"'{resource}' stopped while it was deciding.");
    }

    private void DefineDoor() => Define("ScarlettDoor", (ResourceVm vm, ref MpReader a) =>
    {
        long number = a.ReadInt();
        string what = a.ReadString();
        string? value = a.End || a.NextIsNil ? null : a.ReadString();
        if (!_visitors.TryGetValue(number, out Visitor? v)) return MpWriter.One(false);
        int mine = v.Waiting.FindIndex(w => w.Resource == vm.Name);
        switch (what)
        {
            case "reason": v.Reason = value ?? ""; return MpWriter.One(true);
            case "defer":
                if (mine < 0) v.Waiting.Add((vm.Name, ""));
                return MpWriter.One(true);
            case "handover":
                try { if (JsonNode.Parse(value ?? "") is JsonObject o) foreach ((string key, JsonNode? one) in o) v.Handover[key] = one?.DeepClone(); }
                catch (JsonException) { throw new ScriptCallException("handover needs a table with names"); }
                return MpWriter.One(true);
        }
        if (what == "done" && value is not null) { Finish(v, false, value); return MpWriter.One(true); }
        if (mine < 0) throw new ScriptCallException($"deferrals.{what} needs deferrals.defer() before");
        v.Cards.RemoveAll(c => c.Owner == vm.Name);
        switch (what)
        {
            case "done": v.Waiting.RemoveAt(mine); break;
            case "update": v.Waiting[mine] = (vm.Name, value ?? ""); break;
            case "card":
                if (value is null || Encoding.UTF8.GetByteCount(value) > MaxCardBytes) throw new ScriptCallException($"a card is a table, or its JSON, of up to {MaxCardBytes >> 10} KB");
                v.Waiting[mine] = (vm.Name, "");
                v.Cards.Add(new Card(++_lastCard, vm.Name, value));
                break;
            default: throw new ScriptCallException("unknown action");
        }
        Settle(v);
        return MpWriter.One(true);
    });
}
