using System.Globalization;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>The entity registry, as the scripts see it.</summary>
public interface IScriptEntities
{
    /// <summary>Zero when it cannot be: registry off, too many, or a place that makes no sense.</summary>
    uint Create(string resource, Snet2EntityKind kind, ulong model, double x, double y, double z, double headingDegrees, int bucket, bool parked = false);
    bool Delete(uint netId);
    /// <summary>It stops being of its resource: now it is like the car of any player.</summary>
    bool LetGo(uint netId);
    /// <summary>From 0 to 100, of a vehicle that nobody moves.</summary>
    void SetFuel(uint netId, double level);
    /// <summary>The paint and the parts of a vehicle, as its game says them. Empty when nobody has.</summary>
    byte[] LookOf(uint netId);
    bool SetLook(uint netId, byte[] look);
    void DeleteAllOf(string resource);
    EntityView? Find(uint netId);
    IReadOnlyList<EntityView> All();
    /// <summary>To another instance of the world, with whoever it carries.</summary>
    void SetBucket(uint netId, int bucket);
    /// <summary>A dimension without what the games make by themselves.</summary>
    void SetEmpty(int bucket, bool traffic, bool people) { }
    /// <summary>And all the places that are like that.</summary>
    void SetEmptyAreas(IEnumerable<StreetArea> areas) { }
    /// <summary>From how far others see it. Zero gives back the distance of always. The one of an entity wins over the one of a player.</summary>
    void SetEntitySight(uint netId, double metres);
    void SetPlayerSight(string playerId, double metres);
    void SetOrphanMode(uint netId, EntityOrphanMode mode);
    EntityOrphanMode OrphanModeOf(uint netId);
    /// <summary>Its fuel, its plate and its doors, as the one who moves it says. Null when nobody has said it.</summary>
    LiveVehicleAct? StateOf(uint netId) => null;
    /// <summary>Also what is in the street of a player who has nobody near, which otherwise only their game knows.</summary>
    void ShareAlone(bool on) { }
    /// <summary>Which player should move it while they are near, or nobody in particular.</summary>
    void SetCompany(uint netId, string? playerId);
}

/// <summary>
/// Entities for the scripts of the server. Its number is the one of the network, and players have one of their own:
/// a script can ask where a player is without knowing the difference.
/// </summary>
public sealed partial class ScriptWorld
{
    private const long PlayerPeds = 0x1_0000_0000;

    /// <summary>The registry removed it, for any reason. From any thread.</summary>
    public void EntityRemoved(uint netId) => Post(() =>
    {
        Emit("entityRemoved", MpWriter.One((long)netId));
        StopTasks(netId);
        ForgetWornBy(EntityBag + netId.ToString(CultureInfo.InvariantCulture));
        DropBag(EntityBag + netId.ToString(CultureInfo.InvariantCulture));
    });

    private EntityView? EntityAt(ref MpReader a) => a.ReadInt() is > 0 and <= uint.MaxValue and long id ? _s.Entities?.Find((uint)id) : null;

    /// <summary>Models of this game have 64 bits. The 32 of GetHashKey, or a name of another game, do not identify any.</summary>
    private static ulong ModelAt(ref MpReader a)
    {
        ReadOnlySpan<byte> raw = a.ReadRaw();
        var one = new MpReader(raw);
        bool text = (raw[0] & 0xE0) == 0xA0 || raw[0] == 0xD9;
        ulong model = 0;
        if (text)
        {
            string name = one.ReadString();
            bool digits = name.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || (name.Length == 16 && name.All(char.IsAsciiHexDigit));
            model = digits ? RageHashHelper.TryParseVehicleModel(name, out ulong written) ? written : 0 : RageHashHelper.ModelKey(name.Trim());
        }
        bool ok = text ? model > uint.MaxValue : (model = (ulong)one.ReadInt()) is > uint.MaxValue and < ulong.MaxValue - uint.MaxValue;
        return ok ? model : throw new ScriptCallException("a model of this game is its name, or a number of 64 bits like 0xE35F4C932B2E9C3F: GetHashKey does not work here");
    }

    private void DefineEntities()
    {
        foreach ((string name, Snet2EntityKind kind, bool typed) in new[]
        {
            // CreateVehicleServerSetter(model, type, x, y, z, heading) · CreateVehicle(model, x, y, z, heading) · CreatePed(type, model, x, y, z, heading)
            ("CreateVehicleServerSetter", Snet2EntityKind.Vehicle, true), ("CreateVehicle", Snet2EntityKind.Vehicle, false), ("CreatePed", Snet2EntityKind.Ped, false),
        })
            Define(name, (ResourceVm vm, ref MpReader a) =>
            {
                if (kind == Snet2EntityKind.Ped) a.ReadRaw();
                ulong model = ModelAt(ref a);
                if (typed) a.ReadRaw();
                double x, y, z;
                if (IsVector(a)) (x, y, z) = a.ReadVector();
                else { x = a.ReadNumber(); y = a.ReadNumber(); z = a.ReadNumber(); }
                double heading = a.End || a.NextIsNil ? 0 : a.ReadNumber();
                // VI-MP asks for the heading of a vehicle in degrees, and for everything else in radians.
                if (vm.Dialect == ScriptDialect.Gta6 && kind == Snet2EntityKind.Ped) heading *= 180 / Math.PI;
                uint id = _s.Entities?.Create(vm.Name, kind, model, x, y, z, heading, 0) ?? 0;
                if (id == 0) _s.Log("WARN", $"script:{vm.Name}", $"{name}: not created. It needs /entities {(kind == Snet2EntityKind.Ped ? "all" : "vehicles or more")}, a place inside the map and room for one more");
                return MpWriter.One((long)id);
            });
        Define("DeleteEntity", (ResourceVm _, ref MpReader a) => { if (EntityAt(ref a) is { } e) _s.Entities!.Delete(e.NetId); return Nothing; });
        Define("DoesEntityExist", (ResourceVm _, ref MpReader a) =>
        {
            long id = a.ReadInt();
            return MpWriter.One(id >= PlayerPeds ? Numbered(id - PlayerPeds) is not null : id > 0 && _s.Entities?.Find((uint)id) is not null);
        });
        Define("GetPlayerPed", (ResourceVm _, ref MpReader a) => MpWriter.One(PlayerAt(ref a) is { } m ? PlayerPeds + m.Number : 0L));
        Define("GetEntityCoords", (ResourceVm _, ref MpReader a) =>
        {
            long id = a.ReadInt();
            if (OfPed(id) is { } p) return new MpWriter().Array(1).Vector(p.X, p.Y, p.Z).ToArray();
            EntityView? e = id > 0 ? _s.Entities?.Find((uint)id) : null;
            return new MpWriter().Array(1).Vector(e?.X ?? 0, e?.Y ?? 0, e?.Z ?? 0).ToArray();
        });
        Define("GetEntityHeading", (ResourceVm vm, ref MpReader a) =>
        {
            MpReader again = a;
            double turn = ((OfPed(again.ReadInt())?.Heading ?? EntityAt(ref a)?.Yaw ?? 0) % Math.Tau + Math.Tau) % Math.Tau;
            return MpWriter.One(vm.Dialect == ScriptDialect.Gta6 ? turn : turn * 180 / Math.PI);
        });
        Define("GetEntityModel", (ResourceVm _, ref MpReader a) => MpWriter.One(EntityAt(ref a) is { } e ? (long)e.ModelHash : 0L));
        Define("GetEntityHealth", (ResourceVm _, ref MpReader a) => { MpReader again = a; return MpWriter.One((long)(OfPed(again.ReadInt())?.Health ?? (EntityAt(ref a) is { } e ? e.Dead ? Math.Min(0, e.Health) : e.Health : 0))); });
        // As in FiveM: 5 what a game made by itself for the street, 7 what somebody asked for.
        Define("GetEntityPopulationType", (ResourceVm _, ref MpReader a) => { MpReader again = a; return MpWriter.One(OfPed(again.ReadInt()) is not null ? 7L : EntityAt(ref a) is { } e ? e.Origin == Snet2EntityOrigin.Ambient ? 5 : 7 : 0); });
        // As in FiveM: 1 a person, 2 a vehicle.
        Define("GetEntityType", (ResourceVm _, ref MpReader a) =>
        {
            long id = a.ReadInt();
            if (id >= PlayerPeds) return MpWriter.One(1L);
            return MpWriter.One(id > 0 && _s.Entities?.Find((uint)id) is { } e ? e.Kind == Snet2EntityKind.Vehicle ? 2L : 1L : 0L);
        });
        Define("GetEntityRoutingBucket", (ResourceVm _, ref MpReader a) => { MpReader again = a; return MpWriter.One((long)(OfPed(again.ReadInt())?.Bucket ?? EntityAt(ref a)?.Bucket ?? 0)); });
        Define("NetworkGetEntityOwner", (ResourceVm _, ref MpReader a) =>
        {
            MpReader again = a;
            if (again.ReadInt() is >= PlayerPeds and var id) return MpWriter.One(Numbered(id - PlayerPeds)?.Number ?? -1L);  // each one moves their own body
            return MpWriter.One(EntityAt(ref a) is { Owner.Length: > 0 } e && _members.TryGetValue(e.Owner, out Member? m) ? m.Number : -1L);
        });
        Define("NetworkGetNetworkIdFromEntity", (ResourceVm _, ref MpReader a) => MpWriter.One((long)(EntityAt(ref a)?.NetId ?? 0)));
        Define("NetworkGetEntityFromNetworkId", (ResourceVm _, ref MpReader a) => MpWriter.One((long)(EntityAt(ref a)?.NetId ?? 0)));
        Define("GetVehiclePedIsIn", (ResourceVm _, ref MpReader a) =>
        {
            RelayPlayer? p = OfPed(a.ReadInt());
            return MpWriter.One(p is { Seat: >= 0 } && _s.Entities?.Find(p.VehicleNetId) is { } e ? (long)e.NetId : 0L);
        });
        Define("GetStateBagNameForEntity", (ResourceVm _, ref MpReader a) =>
        {
            long id = a.ReadInt();
            return MpWriter.One(id >= PlayerPeds ? PlayerBag + (id - PlayerPeds) : EntityBag + id.ToString(CultureInfo.InvariantCulture));
        });
        Define("GetEntityFromStateBagName", (ResourceVm _, ref MpReader a) =>
        {
            string bag = a.ReadString();
            return MpWriter.One(bag.StartsWith(EntityBag, StringComparison.Ordinal) && uint.TryParse(bag.AsSpan(EntityBag.Length), out uint id) && _s.Entities?.Find(id) is not null ? id : 0L);
        });
        foreach ((string name, Snet2EntityKind kind) in new[] { ("GetAllVehicles", Snet2EntityKind.Vehicle), ("GetAllPeds", Snet2EntityKind.Ped) })
            Define(name, (ResourceVm _, ref MpReader _) =>
            {
                List<uint> ids = (_s.Entities?.All() ?? []).Where(e => e.Kind == kind).Select(e => e.NetId).ToList();
                var list = new MpWriter().Array(1).Array(ids.Count);
                foreach (uint id in ids) list.Int(id);
                return list.ToArray();
            });
    }

    private static bool IsVector(MpReader a) { ReadOnlySpan<byte> raw = a.ReadRaw(); return raw[0] is 0xC7 or 0xD8; }
}
