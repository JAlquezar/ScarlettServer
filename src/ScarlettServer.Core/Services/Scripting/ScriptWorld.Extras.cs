using System.Globalization;
using System.IO;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>Functions of FiveM and VI-MP that are less asked for: files, bags, plates, seats, distances and the ones that begin with Vimp.</summary>
public sealed partial class ScriptWorld
{
    /// <summary>What the colshapes of VI-MP call each thing.</summary>
    private const int TypePlayer = 11, TypePerson = 6, TypeVehicle = 0;

    private readonly HashSet<uint> _convarWatchers = [];

    private void Alias(string name, string of) => _functionIds[name] = _functionIds[of];

    private void DefineExtras()
    {
        Define("ScarlettDialect", (ResourceVm vm, ref MpReader _) => MpWriter.One(ResourceDialect.NameOf(vm.Dialect)));
        Define("ScarlettWatchConvars", (ResourceVm vm, ref MpReader a) => { if (a.ReadTruth()) _convarWatchers.Add(vm.Instance); else _convarWatchers.Remove(vm.Instance); return Nothing; });
        Define("ScarlettEntitiesNow", (ResourceVm _, ref MpReader _) => EntitiesNow());
        Define("GetModelKey", (ResourceVm _, ref MpReader a) => MpWriter.One(unchecked((long)ModelAt(ref a))));
        Define("GetGameBuildNumber", (ResourceVm _, ref MpReader _) => MpWriter.One(1021L));
        Define("GetVimpServerTime", (ResourceVm _, ref MpReader _) => MpWriter.One(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        // In FiveM these are only of the game. A script that runs in both sides finds them here too, with the clock of the server.
        Define("GetCloudTimeAsInt", (ResourceVm _, ref MpReader _) => MpWriter.One(DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
        Define("GetClockHours", (ResourceVm _, ref MpReader _) => MpWriter.One((long)_s.Clock().Hour));
        Define("GetClockMinutes", (ResourceVm _, ref MpReader _) => MpWriter.One((long)_s.Clock().Minute));
        Define("GetClockSeconds", (ResourceVm _, ref MpReader _) => MpWriter.One((long)_s.Clock().Second));
        Define("GetLocalTime", (ResourceVm _, ref MpReader _) =>
        {
            DateTime now = DateTime.Now;
            return new MpWriter().Array(6).Int(now.Year).Int(now.Month).Int(now.Day).Int(now.Hour).Int(now.Minute).Int(now.Second).ToArray();
        });
        // What the server says that it is, as in FiveM: settings that everybody reads.
        foreach ((string name, string setting) in new[] { ("SetMapName", "mapname"), ("SetGameType", "gametype") })
            Define(name, (ResourceVm _, ref MpReader a) => { SetConvar(setting, a.ReadString(), replicated: true); return Nothing; });
        Alias("GetPlayerEP", "GetPlayerEndpoint");
        Alias("SetConvarServerInfo", "SetConvar");
        Alias("DeleteVehicle", "DeleteEntity");
        Alias("DeletePed", "DeleteEntity");
        Define("NetworkDoesNetworkIdExist", (ResourceVm _, ref MpReader a) => MpWriter.One(EntityAt(ref a) is not null));
        Define("GetPlayerGuid", (ResourceVm _, ref MpReader a) => MpWriter.One(PlayerAt(ref a) is { } m ? "license:" + m.Id : null));
        Define("GetPlayerLastMsg", (ResourceVm _, ref MpReader a) => MpWriter.One((long)(PlayerAt(ref a) is { } m ? _s.FindPlayer(m.Id)?.SilentMs ?? 0 : 0)));
        Define("TempBanPlayer", (ResourceVm vm, ref MpReader a) =>
        {
            Member? m = PlayerAt(ref a);
            string reason = a.End || a.NextIsNil ? $"by {vm.Name}" : a.ReadString();
            if (m is not null) _s.TempBan(m.Id, reason);
            return Nothing;
        });
        Define("MumbleSetPlayerMuted", (ResourceVm _, ref MpReader a) => { Member? m = PlayerAt(ref a); bool on = a.ReadTruth(); if (m is not null) _s.MuteVoice(m.Id, on); return Nothing; });
        Define("MumbleIsPlayerMuted", (ResourceVm _, ref MpReader a) => MpWriter.One(PlayerAt(ref a) is { } m && _s.IsVoiceMuted(m.Id)));
        DefineFiles();
        DefineBags();
        DefineCars();
        DefineParking();
        DefineCharacter();
        DefinePolice();
        DefineShops();
        DefineStory();
        DefineDoors();
        DefineSky();
        DefinePopulation();
        DefinePlaced();
        DefineTies();
        DefineTasks();
        DefineSeats();
        DefineSight();
    }

    /// <summary>A resource stopped, and what it said about the world of the game goes with it.</summary>
    private void WorldWithout(string resource)
    {
        PoliceWithout(resource);
        ShopsWithout(resource);
        StoryWithout(resource);
        DoorsWithoutResource(resource);
        SkyWithout(resource);
        PopulationWithout(resource);
        PlacedWithout(resource);
        TiesWithout(resource);
        TasksWithout(resource);
        foreach (string id in _hiders.Where(h => h.Value == resource).Select(h => h.Key).ToArray()) { _hiders.Remove(id); _s.Hide(id, false); }
        SafeWithout(resource);
    }
    private void ForgetWorldOf(int number)
    {
        ForgetStarsOf(number);
        ForgetShopsOf(number);
        ForgetSystemsOf(number);
        ForgetDoorsOf(number);
        ForgetWornBy(PlayerBag + number.ToString(CultureInfo.InvariantCulture));
        ForgetTiesOf(number);
        ForgetSeatOf(number);
    }
    private ulong WorldTurn()
    {
        TellWeather();
        return new[] { FiresTurn(), TiesTurn(), TasksTurn(), ParkingTurn(), DoorsTurn(), SeatsTurn() }.Min();
    }

    private byte[] EntitiesNow()
    {
        List<(long Id, int Type, double X, double Y, double Z)> all = [];
        foreach (Member m in _members.Values)
            if (m.Joined && _s.FindPlayer(m.Id) is { } p) all.Add((PlayerPeds + m.Number, TypePlayer, p.X, p.Y, p.Z));
        foreach (EntityView e in _s.Entities?.All() ?? []) all.Add((e.NetId, e.Kind == Snet2EntityKind.Vehicle ? TypeVehicle : TypePerson, e.X, e.Y, e.Z));
        var w = new MpWriter().Array(1).Array(all.Count * 5);
        foreach ((long id, int type, double x, double y, double z) in all) w.Int(id).Int(type).Number(x).Number(y).Number(z);
        return w.ToArray();
    }

    // ---------------------------------------------------------------- bags

    private void DefineBags()
    {
        Define("GetStateBagKeys", (ResourceVm _, ref MpReader a) =>
        {
            string[] keys = _bags.GetValueOrDefault(a.ReadString())?.Keys.Order(StringComparer.Ordinal).ToArray() ?? [];
            var w = new MpWriter().Array(1).Array(keys.Length);
            foreach (string key in keys) w.Text(key);
            return w.ToArray();
        });
        Define("GetPlayerFromStateBagName", (ResourceVm _, ref MpReader a) =>
        {
            string bag = a.ReadString();
            return MpWriter.One(bag.StartsWith(PlayerBag, StringComparison.Ordinal) && long.TryParse(bag.AsSpan(PlayerBag.Length), NumberStyles.None, CultureInfo.InvariantCulture, out long n) && Numbered(n) is not null ? n : 0L);
        });
    }

    // ---------------------------------------------------------------- seats

    private void DefineSeats()
    {
        Define("IsPedAPlayer", (ResourceVm _, ref MpReader a) => MpWriter.One(a.ReadInt() is >= PlayerPeds and var id && Numbered(id - PlayerPeds) is not null));
        Define("IsPedInAnyVehicle", (ResourceVm _, ref MpReader a) =>
        {
            long id = a.ReadInt();
            if (id >= PlayerPeds) return MpWriter.One(OfPed(id) is { Seat: >= 0 });
            return MpWriter.One(id > 0 && _s.Entities?.Find((uint)id) is { Kind: Snet2EntityKind.Ped, ParentNetId: > 0 });
        });
        // The driver is -1 for the scripts and 0 in the network.
        Define("GetPedInVehicleSeat", (ResourceVm _, ref MpReader a) =>
        {
            EntityView? e = EntityAt(ref a);
            int seat = (int)a.ReadInt() + 1;
            if (e is null) return MpWriter.One(0L);
            if (e.Players.TryGetValue(seat, out string? player) && _members.TryGetValue(player, out Member? m)) return MpWriter.One(PlayerPeds + m.Number);
            // Who has just sat down, or a game that does not take part in the registry: what their own movement says.
            m = _members.Values.FirstOrDefault(o => SeenOf(o) is { } seen && seen.Seat == seat && seen.VehicleNetId == e.NetId);
            if (m is not null) return MpWriter.One(PlayerPeds + m.Number);
            return MpWriter.One((long)(e.PedSeats.FirstOrDefault(s => s.Seat == seat)?.EntityNetId ?? 0));
        });
        Define("GetEntityRotation", (ResourceVm vm, ref MpReader a) =>
        {
            EntityView? e = EntityAt(ref a);
            double unit = vm.Dialect == ScriptDialect.Gta6 ? 1 : 180 / Math.PI;
            return new MpWriter().Array(1).Vector((e?.Pitch ?? 0) * unit, (e?.Roll ?? 0) * unit, (e?.Yaw ?? 0) * unit).ToArray();
        });
    }

    // ---------------------------------------------------------------- who sees what

    /// <summary>Who was hidden, and by which resource: when it stops they are seen again.</summary>
    private readonly Dictionary<string, string> _hiders = new(StringComparer.OrdinalIgnoreCase);

    private void DefineSight()
    {
        Define("SetEntityRoutingBucket", (ResourceVm _, ref MpReader a) =>
        {
            EntityView? e = EntityAt(ref a);
            long bucket = a.ReadInt();
            if (e is not null && bucket is >= 0 and <= int.MaxValue) _s.Entities!.SetBucket(e.NetId, (int)bucket);
            return Nothing;
        });
        Define("SetEntityOrphanMode", (ResourceVm _, ref MpReader a) =>
        {
            EntityView? e = EntityAt(ref a);
            long mode = a.ReadInt();
            if (e is not null && Enum.IsDefined((EntityOrphanMode)mode)) _s.Entities!.SetOrphanMode(e.NetId, (EntityOrphanMode)mode);
            return Nothing;
        });
        Define("GetEntityOrphanMode", (ResourceVm _, ref MpReader a) => MpWriter.One((long)(EntityAt(ref a) is { } e ? _s.Entities!.OrphanModeOf(e.NetId) : 0)));
        Define("SetEntityDistanceCullingRadius", (ResourceVm _, ref MpReader a) => { EntityView? e = EntityAt(ref a); double metres = a.ReadNumber(); if (e is not null) _s.Entities!.SetEntitySight(e.NetId, metres); return Nothing; });
        Define("SetPlayerCullingRadius", (ResourceVm _, ref MpReader a) => { Member? m = PlayerAt(ref a); double metres = a.ReadNumber(); if (m is not null) _s.Entities?.SetPlayerSight(m.Id, metres); return Nothing; });
        Define("VimpSpectate", (ResourceVm _, ref MpReader a) =>
        {
            Member? m = PlayerAt(ref a), watched = a.End || a.NextIsNil ? null : PlayerAt(ref a);
            if (m is not null) _s.Watch(m.Id, ReferenceEquals(m, watched) ? null : watched?.Id);
            return Nothing;
        });
        Define("ScarlettHidePlayer", (ResourceVm vm, ref MpReader a) =>
        {
            Member? m = PlayerAt(ref a);
            if (m is null) return MpWriter.One(false);
            bool hidden = a.End || a.ReadTruth();
            if (hidden) _hiders[m.Id] = vm.Name; else _hiders.Remove(m.Id);
            _s.Hide(m.Id, hidden);
            return MpWriter.One(true);
        });
        Define("ScarlettIsPlayerHidden", (ResourceVm _, ref MpReader a) => MpWriter.One(PlayerAt(ref a) is { } m && _s.IsHidden(m.Id)));
        Define("VimpAllowTeleport", (ResourceVm _, ref MpReader a) =>
        {
            Member? m = PlayerAt(ref a);
            long ms = a.ReadInt();
            if (m is null || ms is < 1 or > 60_000) return NotDone(m is null ? "there is no such player" : "the time must be from 1 to 60000 milliseconds");
            _s.AllowJumps(m.Id, (int)ms);
            return MpWriter.One(true);
        });
        Define("VimpModeratePlayerChat", (ResourceVm vm, ref MpReader a) =>
        {
            Member? by = PlayerAt(ref a), m = PlayerAt(ref a);
            bool muted = a.ReadTruth();
            if (m is null) return NotDone("there is no such player");
            _s.MuteChat(m.Id, muted);
            _s.Log("INFO", $"script:{vm.Name}", $"{by?.Name ?? "console"} {(muted ? "muted" : "unmuted")} {m.Name} in the chat");
            return MpWriter.One(true);
        });
        Define("VimpSetGlobalBlips", (ResourceVm _, ref MpReader a) => { SetConvar("playerblips_global", a.ReadTruth() ? "true" : "false", replicated: false); return Nothing; });
    }

    /// <summary>false, and why.</summary>
    private static byte[] NotDone(string why) => new MpWriter().Array(2).Bool(false).Text(why).ToArray();
}
