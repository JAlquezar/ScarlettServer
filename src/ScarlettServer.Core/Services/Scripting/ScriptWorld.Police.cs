using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// The police of the game, for the resources: who has how many stars, how many there may be, where there are none, and who is arrested.
/// The game of each player gives the stars and arrests; here it is told, and what the resources want goes in the shared states that it reads.
/// </summary>
public sealed partial class ScriptWorld
{
    /// <summary>In the state of everybody and in the one of a player: the most stars that there may be. Only the server writes it.</summary>
    public const string MaxStarsKey = "scarlett:maxStars";
    /// <summary>{{x, y, z, metres, stars}, ...}</summary>
    public const string PoliceAreasKey = "scarlett:policeAreas";
    /// <summary>What a client sends when the game arrests its player (ScriptWorldPolice.h). It never reaches a resource with this name.</summary>
    public const string ArrestedEvent = "scarlett:arrested";
    public const int MostStars = 6;
    private const int AreasPerResource = 64, MostAreas = 256, StarsKeptMs = 15_000, ArrestEveryMs = 2000;

    private sealed record PoliceArea(string Resource, double X, double Y, double Z, double Metres, int Stars);
    /// <summary>Paid: they have already been arrested for the ones that they have, or had.</summary>
    private sealed class Stars { public int Now, Last; public long LastMs = long.MinValue / 2, ArrestMs = long.MinValue / 2; public bool Paid; }

    private readonly SortedDictionary<int, PoliceArea> _policeAreas = [];
    /// <summary>(resource, number of the player or zero for everybody) -> the most that it lets them have.</summary>
    private readonly Dictionary<(string Resource, int Number), int> _maxStars = [];
    private readonly Dictionary<int, Stars> _stars = [];
    private int _lastArea;

    private void DefinePolice()
    {
        Define("GetPlayerWantedLevel", (ResourceVm _, ref MpReader a) => MpWriter.One((long)(PlayerAt(ref a) is { } m ? SeenOf(m)?.Stars ?? 0 : 0)));
        Define("SetPlayerWantedLevel", (ResourceVm _, ref MpReader a) =>
        {
            Member? m = PlayerAt(ref a);
            GiveStars(m, Math.Clamp((int)a.ReadNumber(), 0, MostStars));
            return Nothing;
        });
        Define("SetPlayerWantedLevelNow", (ResourceVm _, ref MpReader _) => Nothing);
        Define("ClearPlayerWantedLevel", (ResourceVm _, ref MpReader a) => { GiveStars(PlayerAt(ref a), 0); return Nothing; });

        // (player, stars). -1 is everybody. Without the stars, this resource no longer says anything about them.
        Define("ScarlettSetMaxStars", (ResourceVm vm, ref MpReader a) =>
        {
            MpReader again = a;
            Member? m = PlayerAt(ref a);
            int number = m?.Number ?? 0;
            if (m is null && again.ReadAsText() != "-1") return MpWriter.One(false);
            if (a.End || a.NextIsNil) _maxStars.Remove((vm.Name, number));
            else _maxStars[(vm.Name, number)] = Math.Clamp((int)a.ReadNumber(), 0, MostStars);
            TellMaxStars(number);
            return MpWriter.One(true);
        });
        // (x, y, z, metres, stars), and zero stars if it does not say.
        Define("ScarlettAddPoliceArea", (ResourceVm vm, ref MpReader a) =>
        {
            double x, y, z;
            if (IsVector(a)) (x, y, z) = a.ReadVector();
            else { x = a.ReadNumber(); y = a.ReadNumber(); z = a.ReadNumber(); }
            double metres = a.ReadNumber();
            int stars = a.End || a.NextIsNil ? 0 : Math.Clamp((int)a.ReadNumber(), 0, MostStars);
            if (!double.IsFinite(x + y + z + metres) || metres <= 0) return MpWriter.One(0L);
            if (_policeAreas.Count >= MostAreas || _policeAreas.Values.Count(p => p.Resource == vm.Name) >= AreasPerResource)
            {
                _s.Log("WARN", $"script:{vm.Name}", $"ScarlettAddPoliceArea: {AreasPerResource} areas for each resource, and {MostAreas} in all");
                return MpWriter.One(0L);
            }
            _policeAreas[++_lastArea] = new PoliceArea(vm.Name, x, y, z, metres, stars);
            TellPoliceAreas();
            return MpWriter.One((long)_lastArea);
        });
        Define("ScarlettRemovePoliceArea", (ResourceVm vm, ref MpReader a) =>
        {
            int id = (int)a.ReadInt();
            if (_policeAreas.GetValueOrDefault(id)?.Resource != vm.Name) return MpWriter.One(false);
            _policeAreas.Remove(id);
            TellPoliceAreas();
            return MpWriter.One(true);
        });
    }

    private void GiveStars(Member? m, int stars)
    {
        if (m is { Listening: true })
            Send(m, new ScriptMessage(ScriptMessageKind.Event, OrderEvent) { Data = new MpWriter().Array(4).Text("SetPlayerWantedLevel").Int(m.Number).Int(stars).Bool(false).ToArray() });
    }

    private void TellMaxStars(int number)
    {
        int[] said = _maxStars.Where(s => s.Key.Number == number).Select(s => s.Value).ToArray();
        BagSet(number == 0 ? GlobalBag : PlayerBag + number.ToString(CultureInfo.InvariantCulture), MaxStarsKey, said.Length == 0 ? [0xC0] : new MpWriter().Int(said.Min()).ToArray(), replicated: true);
    }

    private void TellPoliceAreas()
    {
        MpWriter w = new MpWriter().Array(_policeAreas.Count);
        foreach (PoliceArea p in _policeAreas.Values) w.Array(5).Number(p.X).Number(p.Y).Number(p.Z).Number(p.Metres).Int(p.Stars);
        BagSet(GlobalBag, PoliceAreasKey, _policeAreas.Count == 0 ? [0xC0] : w.ToArray(), replicated: true);
    }

    private void PoliceWithout(string resource)
    {
        foreach ((string Resource, int Number) key in _maxStars.Keys.Where(k => k.Resource == resource).ToArray()) { _maxStars.Remove(key); TellMaxStars(key.Number); }
        int[] areas = _policeAreas.Where(p => p.Value.Resource == resource).Select(p => p.Key).ToArray();
        foreach (int id in areas) _policeAreas.Remove(id);
        if (areas.Length > 0) TellPoliceAreas();
    }

    private void ForgetStarsOf(int number)
    {
        _stars.Remove(number);
        foreach ((string, int Number) key in _maxStars.Keys.Where(k => k.Number == number).ToArray()) _maxStars.Remove(key);
    }

    /// <summary>scarlett:playerKilled, with the other player or nil. From the relay, in its thread.</summary>
    public void PlayerDied(string playerId, string? killerId)
    {
        if (!_members.TryGetValue(playerId, out Member? m)) return;
        Member? by = killerId is not null && _members.TryGetValue(killerId, out Member? k) ? k : null;
        Post(() =>
        {
            if (!IsHere(m)) return;
            MpWriter args = new MpWriter().Array(2).Int(m.Number);
            Emit("scarlett:playerKilled", (by is not null && IsHere(by) ? args.Int(by.Number) : args.Text(null)).ToArray());
        });
    }

    /// <summary>The stars of a player are others. From the relay, in its thread.</summary>
    public void StarsSeen(string playerId, int stars)
    {
        if (!_members.TryGetValue(playerId, out Member? m)) return;
        Post(() =>
        {
            if (!IsHere(m)) return;
            if (!_stars.TryGetValue(m.Number, out Stars? s)) _stars[m.Number] = s = new Stars();
            int before = s.Now;
            if (before == stars) return;
            (s.Now, s.Last, s.LastMs) = (stars, Math.Max(before, stars), (long)Now);
            if (stars > before) s.Paid = false;
            Emit("scarlett:starsChanged", new MpWriter().Array(3).Int(m.Number).Int(stars).Int(before).ToArray());
        });
    }

    /// <summary>
    /// The game of that player says so. How many stars they had is what was seen here, and without any of them it was no arrest. It arrests them
    /// again every few seconds while its agents are near: for the same stars, only the first one counts.
    /// </summary>
    private void Arrested(Member m)
    {
        long now = (long)Now;
        if (_stars.GetValueOrDefault(m.Number) is not { } s || (s.Now == 0 && now - s.LastMs > StarsKeptMs) || s.Last == 0 || s.Paid || now - s.ArrestMs < ArrestEveryMs) return;
        (s.ArrestMs, s.Paid) = (now, true);
        int stars = s.Now > 0 ? s.Now : s.Last;
        Emit("scarlett:playerArrested", new MpWriter().Array(2).Int(m.Number).Int(stars).ToArray());
    }
}
