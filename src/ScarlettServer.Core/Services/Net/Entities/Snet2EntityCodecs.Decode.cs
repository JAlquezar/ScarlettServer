namespace ScarlettServer.Services.Net;

public static partial class Snet2EntityCodecs
{
    public static bool TryDecodeEntitySpawnReq(ReadOnlySpan<byte> b, out Snet2EntitySpawnReq n)
    {
        n = default!;
        var r = new Reader(b);
        if (!r.U32(out uint requestId) || !r.U8(out byte kind) || !r.U8(out byte origin) ||
            !r.U16(out ushort flags) || !r.U64(out ulong model) ||
            !r.I32(out int x) || !r.I32(out int y) || !r.I32(out int z) ||
            !r.U16(out ushort heading) || !r.U16(out _) || !r.I32(out int health) ||
            !ReadMetadata(ref r, out byte[] metadata))
        {
            return false;
        }

        n = new Snet2EntitySpawnReq
        {
            RequestId = requestId,
            Kind = (Snet2EntityKind)kind,
            Origin = (Snet2EntityOrigin)origin,
            Flags = flags,
            ModelHash = model,
            X = x / 1000.0,
            Y = y / 1000.0,
            Z = z / 1000.0,
            HeadingRad = heading * (Math.PI * 2.0 / 65536.0),
            Health = health,
            Metadata = metadata,
        };
        return true;
    }

    public static bool TryDecodeSpawnPermit(ReadOnlySpan<byte> b, out Snet2SpawnPermit n)
    {
        n = default!;
        var r = new Reader(b);
        if (!r.U32(out uint requestId) || !r.U32(out uint netId) || !r.U32(out uint epoch) ||
            !r.U8(out byte result) || !r.U8(out byte kind) || !r.U8(out byte origin) || !r.U8(out _))
        {
            return false;
        }

        n = new Snet2SpawnPermit
        {
            RequestId = requestId,
            NetId = netId,
            OwnerEpoch = epoch,
            Result = (Snet2SpawnPermitResult)result,
            Kind = (Snet2EntityKind)kind,
            Origin = (Snet2EntityOrigin)origin,
        };
        return true;
    }

    public static bool TryDecodeEntityCreate(ReadOnlySpan<byte> b, out Snet2EntityCreate n)
    {
        n = default!;
        var r = new Reader(b);
        if (!r.U32(out uint netId) || !r.I32(out int bucket) || !r.U8(out byte schema) ||
            !r.U8(out byte kind) || !r.U8(out byte origin) || !r.U8(out byte flags) ||
            !r.U64(out ulong model) || !r.PeerId(out string owner) || !r.U32(out uint epoch) ||
            !r.I32(out int x) || !r.I32(out int y) || !r.I32(out int z) ||
            !r.U16(out ushort yaw) || !r.I16(out short pitch) || !r.I16(out short roll) ||
            !r.I16(out short vx) || !r.I16(out short vy) || !r.I16(out short vz) ||
            !r.I32(out int health) || !r.U32(out uint stateFlags) || !r.U32(out uint scenario) ||
            !r.I16(out short steer) || !r.I16(out short fwd) || !r.U32(out uint linked) ||
            !ReadSeats(ref r, out Snet2SeatOccupant[] seats) || !ReadMetadata(ref r, out byte[] meta))
        {
            return false;
        }

        Snet2VehicleDamageNode? damage = null;
        if ((flags & 1) != 0)
        {
            if (!ReadDamage(ref r, out Snet2VehicleDamageNode d))
                return false;
            damage = d;
        }

        n = new Snet2EntityCreate
        {
            NetId = netId,
            Bucket = bucket,
            SchemaVersion = schema,
            Kind = (Snet2EntityKind)kind,
            Origin = (Snet2EntityOrigin)origin,
            ModelHash = model,
            OwnerPeerId = owner,
            OwnerEpoch = epoch,
            X = x / 1000.0,
            Y = y / 1000.0,
            Z = z / 1000.0,
            YawRaw = yaw * (Math.PI * 2.0 / 65536.0),
            PitchDeg = pitch / 100.0,
            RollDeg = roll / 100.0,
            VelX = vx / 100.0,
            VelY = vy / 100.0,
            VelZ = vz / 100.0,
            Health = health,
            StateFlags = stateFlags,
            Scenario = scenario,
            Steer = steer / 32767f,
            FwdSpeed = fwd / 100f,
            LinkedNetId = linked,
            SeatOccupants = seats,
            Metadata = meta,
            Damage = damage,
            IsTrailer = (flags & 2) != 0,
            ServerOwned = (flags & 4) != 0,
        };
        return true;
    }

    public static bool TryDecodeEntitySnapshot(ReadOnlySpan<byte> b, out Snet2EntitySnapshot n)
    {
        n = default!;
        var r = new Reader(b);
        if (!r.U32(out uint netId) || !r.U32(out uint epoch) || !r.U32(out uint sequence) ||
            !r.U16(out ushort flags) || !r.U16(out ushort sentMs) ||
            !r.I32(out int x) || !r.I32(out int y) || !r.I32(out int z) ||
            !r.U16(out ushort yaw) || !r.I16(out short pitch) || !r.I16(out short roll) ||
            !r.I16(out short vx) || !r.I16(out short vy) || !r.I16(out short vz) ||
            !r.I32(out int health) || !r.U32(out uint stateFlags) || !r.U32(out uint scenario) ||
            !r.I16(out short steer) || !r.I16(out short fwd) || !r.U32(out uint linked))
        {
            return false;
        }

        Snet2SeatOccupant[]? seats = null;
        byte[]? meta = null;
        Snet2VehicleDamageNode? damage = null;
        if ((flags & 1) != 0 && !ReadSeats(ref r, out seats)) return false;
        if ((flags & 2) != 0 && !ReadMetadata(ref r, out meta)) return false;
        if ((flags & 4) != 0)
        {
            if (!ReadDamage(ref r, out Snet2VehicleDamageNode d)) return false;
            damage = d;
        }

        n = new Snet2EntitySnapshot
        {
            NetId = netId,
            OwnerEpoch = epoch,
            Sequence = sequence,
            SentMs = sentMs,
            X = x / 1000.0,
            Y = y / 1000.0,
            Z = z / 1000.0,
            YawRaw = yaw * (Math.PI * 2.0 / 65536.0),
            PitchDeg = pitch / 100.0,
            RollDeg = roll / 100.0,
            VelX = vx / 100.0,
            VelY = vy / 100.0,
            VelZ = vz / 100.0,
            Health = health,
            StateFlags = stateFlags,
            Scenario = scenario,
            Steer = steer / 32767f,
            FwdSpeed = fwd / 100f,
            LinkedNetId = linked,
            SeatOccupants = seats,
            Metadata = meta,
            Damage = damage,
        };
        return true;
    }

    public static bool TryDecodeEntityDespawn(ReadOnlySpan<byte> b, out Snet2EntityDespawn n)
    {
        n = default!;
        var r = new Reader(b);
        if (!r.U32(out uint netId) || !r.U8(out byte reason) || !r.U8(out _) || !r.U8(out _) || !r.U8(out _))
            return false;
        n = new Snet2EntityDespawn { NetId = netId, Reason = (Snet2EntityDespawnReason)reason };
        return true;
    }

    public static bool TryDecodeOwnerClaimReq(ReadOnlySpan<byte> b, out Snet2OwnerClaimReq n)
    {
        n = default!;
        var r = new Reader(b);
        if (!r.U32(out uint netId) || !r.U32(out uint requestId) || !r.U8(out byte reason) ||
            !r.I8(out sbyte seat) || !r.U16(out _))
        {
            return false;
        }
        n = new Snet2OwnerClaimReq
        {
            NetId = netId,
            RequestId = requestId,
            Reason = (Snet2OwnerClaimReason)reason,
            RequestedSeat = seat,
        };
        return true;
    }

    public static bool TryDecodeOwnerTransfer(ReadOnlySpan<byte> b, out Snet2OwnerTransfer n)
    {
        n = default!;
        var r = new Reader(b);
        if (!r.U32(out uint netId) || !r.U32(out uint epoch) || !r.U8(out byte origin) ||
            !r.U8(out byte reason) || !r.U16(out ushort flags) || !r.PeerId(out string owner))
        {
            return false;
        }
        n = new Snet2OwnerTransfer
        {
            NetId = netId,
            OwnerEpoch = epoch,
            Origin = (Snet2EntityOrigin)origin,
            Reason = (Snet2OwnerTransferReason)reason,
            Flags = flags,
            OwnerPeerId = owner,
        };
        return true;
    }

    public static bool TryDecodeEntityRules(ReadOnlySpan<byte> b, out Snet2EntityRules n)
    {
        n = default!;
        var r = new Reader(b);
        if (!r.U8(out byte mode) || mode > (byte)EntityAuthorityMode.All || !r.U8(out byte flags) ||
            !r.U16(out ushort cell) || !r.U32(out uint generation) || !r.U8(out byte count) || count > MaxRulesCells)
        {
            return false;
        }
        var cells = new Snet2EntityCell[count];
        for (int i = 0; i < count; i++)
        {
            if (!r.I16(out short x) || !r.I16(out short y)) return false;
            cells[i] = new Snet2EntityCell(x, y);
        }
        SyncRates rates = default;
        if (r.U8(out byte foot))
        {
            if (!r.U8(out byte cars) || !r.U8(out byte traffic)) return false;
            rates = new SyncRates(foot, cars, traffic).Valid;
        }
        n = new Snet2EntityRules
        {
            Mode = (EntityAuthorityMode)mode, Flags = flags, CellSizeMeters = cell, Generation = generation, OwnCells = cells, Rates = rates,
        };
        return true;
    }

    public static bool TryDecodeEntityState(ReadOnlySpan<byte> b, out Snet2EntityStateItem[] items)
    {
        items = [];
        var r = new Reader(b);
        if (!r.U8(out byte count) || count > MaxStateItems) return false;
        var list = new Snet2EntityStateItem[count];
        for (int i = 0; i < count; i++)
        {
            if (!r.U32(out uint netId) || !r.U32(out uint epoch) || !r.U8(out byte state) || state is < 1 or > 3)
                return false;
            list[i] = new Snet2EntityStateItem(netId, epoch, (Snet2EntityStateKind)state);
        }
        items = list;
        return true;
    }

    public static bool TryDecodeEntityDamage(ReadOnlySpan<byte> b, out Snet2EntityDamage n)
    {
        n = default!;
        var r = new Reader(b);
        if (!r.U32(out uint netId) || !r.U32(out uint weapon) || !r.U16(out ushort amount) ||
            !r.U8(out byte kind) || kind is < 1 or > (byte)Snet2EntityDamageKind.Wreck || !r.U8(out byte component) || !r.PeerId(out string attacker))
        {
            return false;
        }
        n = new Snet2EntityDamage
        {
            NetId = netId, WeaponHash = weapon, Amount = amount,
            Kind = (Snet2EntityDamageKind)kind, Component = component, AttackerId = attacker,
        };
        return true;
    }

    private static bool ReadSeats(ref Reader r, out Snet2SeatOccupant[] seats)
    {
        seats = Array.Empty<Snet2SeatOccupant>();
        if (!r.U8(out byte count) || count > MaxSeats) return false;
        var list = new Snet2SeatOccupant[count];
        for (int i = 0; i < count; i++)
        {
            if (!r.I8(out sbyte seat) || !r.U8(out byte kind)) return false;
            uint entityNetId = 0;
            string peerId = "";
            if (kind == 1)
            {
                if (!r.U32(out entityNetId)) return false;
            }
            else if (kind == 2)
            {
                if (!r.PeerId(out peerId)) return false;
            }
            else
            {
                return false;
            }
            list[i] = new Snet2SeatOccupant
            {
                Seat = seat,
                OccupantKind = kind,
                EntityNetId = entityNetId,
                PeerId = peerId,
            };
        }
        seats = list;
        return true;
    }

    private static bool ReadMetadata(ref Reader r, out byte[] metadata)
    {
        metadata = Array.Empty<byte>();
        if (!r.U16(out ushort len) || len > MaxMetadataBytes) return false;
        if (!r.Bytes(len, out byte[] bytes)) return false;
        metadata = bytes;
        return true;
    }

    private static bool ReadDamage(ref Reader r, out Snet2VehicleDamageNode d)
    {
        d = default!;
        if (!r.I16(out short eng) || !r.I16(out short body) ||
            !r.U8(out byte tyres) || !r.U8(out byte doors) || !r.U8(out byte windows))
        {
            return false;
        }
        byte[] zones = new byte[8];
        for (int i = 0; i < 8; i++)
        {
            if (!r.U8(out zones[i])) return false;
        }
        d = new Snet2VehicleDamageNode(0, eng, body, tyres, doors, windows, zones);
        return true;
    }
}
