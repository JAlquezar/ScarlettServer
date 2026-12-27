using System.Globalization;
using System.Text;

namespace ScarlettServer.Services.Net;

/// <summary>What the registry writes down in the log of the world.</summary>
public sealed partial class EntityRegistry
{
    private const int ViewMs = 1000, SlowViewMs = 5000, CrowdedView = 400;
    private long _nextViewMs;

    /// <summary>Null: nothing is written.</summary>
    public EntityJournal? Journal { get; set; }

    private static string TagOf(Snet2EntityKind kind) => kind == Snet2EntityKind.Vehicle ? "car" : "npc";

    /// <param name="who">The player that it is about: the distance is the one to them.</param>
    private EntityJournal.Line? Note(string what, Entity e, Peer? who = null)
    {
        if (Journal is not { } j) return null;
        EntityJournal.Line l = j.Begin(TagOf(e.Kind), what).Hex("net", e.NetId).Hex("m", e.ModelHash);
        if (e.Owner.Length > 0) l.Id("own", e.Owner);
        if (!e.IsAmbient) l.Int("o", (int)e.Origin);
        Place(l, e.X, e.Y, e.Z, who);
        return l;
    }

    private static void Place(EntityJournal.Line l, double x, double y, double z, Peer? who)
    {
        l.Num("x", x).Num("y", y).Num("z", z);
        if (who is null) return;
        l.Id("who", who.Id).Num("d", Distance(x, y, z, who.X, who.Y, who.Z));
        double speed = who.Speed;
        // Meters ahead of that player, negative behind.
        if (speed > 2) l.Num("ahead", ((x - who.X) * who.VelX + (y - who.Y) * who.VelY) / speed, "F0").Num("v", speed);
    }

    private void Tell(EntityJournal.Line? line) { if (line is not null) Journal?.Write(line); }

    private void NoteRequest(Peer p, Snet2EntitySpawnReq req, Snet2SpawnPermitResult result, Entity? e)
    {
        if (Journal is not { } j) return;
        EntityJournal.Line l = j.Begin(TagOf(req.Kind), result == Snet2SpawnPermitResult.Granted ? "registered" : "refused").Int("rq", req.RequestId);
        if (e is not null) l.Hex("net", e.NetId);
        else l.Text("why", result.ToString());
        l.Hex("m", req.ModelHash);
        if (req.Origin != Snet2EntityOrigin.Ambient) l.Int("o", (int)req.Origin);
        Place(l, req.X, req.Y, req.Z, p);
        j.Write(l);
    }

    /// <summary>Everything at one moment, with the same shape as the "view" of each game. With a crowd, less often.</summary>
    private void NoteView(long nowMs)
    {
        if (Journal is not { } j || (nowMs < _nextViewMs && _nextViewMs - nowMs <= SlowViewMs)) return;
        _nextViewMs = nowMs + (_entities.Count > CrowdedView ? SlowViewMs : ViewMs);
        if (_peers.Count == 0) return;
        var owners = new List<string>();
        var all = new Dictionary<Snet2EntityKind, StringBuilder> { [Snet2EntityKind.Vehicle] = new(), [Snet2EntityKind.Ped] = new() };
        foreach (Entity e in _entities.Values)
        {
            int owner = owners.IndexOf(e.Owner);
            if (owner < 0) { owner = owners.Count; owners.Add(e.Owner); }
            StringBuilder to = all[e.Kind];
            to.Append(to.Length == 0 ? "" : ",").Append(CultureInfo.InvariantCulture, $"[{e.NetId & 0xFFFFF},{owner},{e.X:F1},{e.Y:F1},{e.Z:F1}]");
        }
        string players = string.Join(",", _peers.Values.Where(p => !p.IsBot).Select(p =>
            string.Create(CultureInfo.InvariantCulture, $"[\"{EntityJournal.Short(p.Id)}\",{p.X:F1},{p.Y:F1},{p.Z:F1},{p.Speed:F1}]")));
        j.Write(j.Begin("server", "view")
            .Raw("players", $"[{players}]").Raw("owners", $"[{string.Join(",", owners.Select(o => $"\"{EntityJournal.Short(o)}\""))}]")
            .Raw("hz", $"[{_rates.Foot},{_rates.Cars},{_rates.Traffic}]")
            .Raw("cars", $"[{all[Snet2EntityKind.Vehicle]}]").Raw("npcs", $"[{all[Snet2EntityKind.Ped]}]"));
    }
}
