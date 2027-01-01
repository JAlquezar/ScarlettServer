namespace ScarlettServer.Services.Net;

/// <summary>Parts that can be switched off one by one, for when one of them misbehaves in the game.</summary>
[Flags]
public enum LiveParts : ulong { None = 0, Dents = 1, Blows = 2, Objects = 4, Riding = 8, Marks = 16, Rooms = 32, Crashes = 64, Glass = 128, Running = 256, Posture = 512, Faces = 1024, Boarding = 2048, Contact = 4096, Cabin = 8192, Fuel = 16384, Papers = 32768, Craft = 65536, Share = 131072, Guards = 262144, Lights = 524288, Police = 1048576, Shops = 2097152, Story = 4194304, Doors = 8388608, Sky = 16777216, Jams = 33554432, Population = 67108864, Placed = 134217728, Ties = 268435456, Arms = 536870912, Tasks = 1073741824, Radio = 2147483648, People = 4294967296, Crashcam = 8589934592 }

/// <summary>Offer of the server, and the answer of the client. Without the answer nothing else is sent.</summary>
public readonly record struct LiveHello(bool On, uint Generation, LiveParts Off = LiveParts.None, byte Version = Snet2LiveWire.Version);

/// <summary>The short number of a player. What a later version adds goes behind, and the earlier ones do not look at it.</summary>
/// <param name="Revision">Zero when it only says whose the number is. The rest is what the short movements leave out.</param>
/// <param name="VehModel">Of the last vehicle.</param>
public readonly record struct LivePlayerCard(ushort Slot, string Player, byte Revision = 0, string Name = "", ulong PedModel = 0, ulong VehModel = 0);

/// <summary>What the body of a player does. Only one at a time.</summary>
public enum LiveMove : byte { Normal, Jump, Climb, Ladder, Fall, Ragdoll, Swim, Dive, FreeFall, Parachute, Cover }

/// <summary>At the door of a vehicle.</summary>
public enum LiveBoard : byte { None, In, Out }

[Flags]
public enum LivePlayerFlags : ushort { None = 0, Crouch = 1, Reload = 2, DriveBy = 4, Strike = 8, Horn = 16, Firing = 32, Burning = 64, Bloody = 128, Torch = 256, Indoors = 512 }

public sealed record LivePlayerAct
{
    /// <summary>Written by the server.</summary>
    public string Player { get; init; } = "";
    public uint Seq { get; init; }
    public LiveMove Move { get; init; }
    public LivePlayerFlags Flags { get; init; }
    /// <summary>Each one adds one: a lost message does not lose the action.</summary>
    public byte Jumps { get; init; }
    public byte Climbs { get; init; }
    public byte Reloads { get; init; }
    public byte Strikes { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    public double Heading { get; init; }
    public uint Strike { get; init; }
    /// <summary>The animations of the blow. 0 until the game of whoever gives it chose them.</summary>
    public uint StrikeSet { get; init; }
    public string TargetPlayer { get; init; } = "";
    public uint TargetNet { get; init; }
    public uint Scenario { get; init; }
    public double AimX { get; init; }
    public double AimY { get; init; }
    public double AimZ { get; init; }
    /// <summary>How wet, 0 to 255.</summary>
    public byte Wet { get; init; }
    /// <summary>The vehicle it stands on, and where on it: to the right, forward, up, and turned.</summary>
    public uint Ride { get; init; }
    public double RideX { get; init; }
    public double RideY { get; init; }
    public double RideZ { get; init; }
    public double RideTurn { get; init; }
    /// <summary>Behind the rest: who does not know it does not read it. The seat 0 is the driver.</summary>
    public LiveBoard Board { get; init; }
    public uint BoardCar { get; init; }
    public byte BoardSeat { get; init; }
}

public enum LiveEventKind : byte { Blast = 1, Thrown = 2, ObjectBroken = 3 }

public sealed record LiveWorldEvent
{
    public string Player { get; init; } = "";
    public uint Id { get; init; }
    public LiveEventKind Kind { get; init; }
    /// <summary>Type of the explosion, or weapon.</summary>
    public uint What { get; init; }
    public ulong Model { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    public double VelX { get; init; }
    public double VelY { get; init; }
    public double VelZ { get; init; }
}

[Flags]
public enum LiveNpcFlags : ushort { None = 0, Aiming = 1, Firing = 2, Strike = 4, Reload = 8, Cover = 16 }

public sealed record LiveNpcAct
{
    public uint NetId { get; init; }
    public uint Seq { get; init; }
    public LiveNpcFlags Flags { get; init; }
    public byte Shots { get; init; }
    public byte Strikes { get; init; }
    public uint Weapon { get; init; }
    public uint Strike { get; init; }
    public uint StrikeSet { get; init; }
    public string TargetPlayer { get; init; } = "";
    public uint TargetNet { get; init; }
    public double AimX { get; init; }
    public double AimY { get; init; }
    public double AimZ { get; init; }
}

/// <summary>A character that the sender simulates hurt another player.</summary>
public readonly record struct LiveNpcHit(uint NetId, string Victim, uint Weapon, ushort Amount);

[Flags]
public enum LiveVehicleFlags : uint
{
    None = 0, Left = 1, Right = 2, Lights = 4, HighBeam = 8, SirenAudio = 32, RoofDown = 64, Fire = 128, Wreck = 256, Alarm = 512,
    /// <summary>The light inside, and the searchlight of a helicopter or a boat.</summary>
    Cabin = 1024, Searchlight = 2048,
    /// <summary>A number from 0 to 5: how the lights of its siren turn.</summary>
    Pattern = 7 << 12,
    /// <summary>One bit for each of the four windows that are down.</summary>
    Rolled = 15 << 16,
    /// <summary>The number that the game has for how its doors are shut. Up to 1 they open.</summary>
    Lock = 15 << 20,
    /// <summary>The wheels of an aircraft are inside.</summary>
    GearUp = 1 << 24,
}

public sealed record LiveVehicleAct
{
    public const int DoorCount = 6;

    public uint NetId { get; init; }
    public uint Seq { get; init; }
    public LiveVehicleFlags Flags { get; init; }
    /// <summary>How open each one is, 0 to 255.</summary>
    public byte[] Doors { get; init; } = new byte[DoorCount];
    /// <summary>One bit for each window that is gone.</summary>
    public ushort Windows { get; init; }
    public byte Dirt { get; init; }
    public byte Tank { get; init; } = 255;
    public const byte NoFuel = 255;
    /// <summary>From 0 to 254, and 255 when it has no tank or its game does not say it.</summary>
    public byte Fuel { get; init; } = NoFuel;
    public const int PlateLetters = 8;
    /// <summary>The eight places as the game shows them, or nothing when it is not known.</summary>
    public string Plate { get; init; } = "";
    /// <summary>What having it turned off is called. It is one more name of a station.</summary>
    public const uint RadioOff = 0x077E9145;
    /// <summary>The name of the station that its radio plays. Zero when it is not known, or nobody has been at its wheel.</summary>
    public uint Station { get; init; }
    public uint SongList { get; init; }
    public uint Song { get; init; }
    /// <summary>When the song was at its beginning: the last 32 bits of the milliseconds of this server.</summary>
    public uint SongBegan { get; init; }
}

/// <summary>Messages of the full synchronization. Same layout as LiveWire.h in the client; both sides share test vectors.</summary>
public static partial class Snet2LiveWire
{
    public const byte Version = 3;
    public const int MostSeats = 16;

    public static bool IsLive(byte tag) => tag is (>= (byte)Snet2Tag.LiveHello and <= (byte)Snet2Tag.ObjectMove) or (byte)Snet2Tag.Posture or (byte)Snet2Tag.NpcPosture;

    public static byte[] Encode(LivePlayerCard m)
    {
        var w = new Snet2EntityCodecs.Writer();
        w.U16(m.Slot); w.PeerId(m.Player);
        if (m.Revision != 0) { w.U8(m.Revision); w.PeerId(m.Name); w.U64(m.PedModel); w.U64(m.VehModel); }
        return w.ToArray();
    }

    public static byte[] Encode(LiveHello m)
    {
        var w = new Snet2EntityCodecs.Writer();
        w.U8(m.Version); w.U8(m.On ? (byte)1 : (byte)0); w.U32(m.Generation); w.U32((uint)m.Off);
        if ((ulong)m.Off >> 32 is var more and not 0) w.U32((uint)more);  // whoever does not know these parts does not read them
        return w.ToArray();
    }

    public static byte[] Encode(LivePlayerAct m)
    {
        var w = new Snet2EntityCodecs.Writer();
        w.PeerId(m.Player); w.U32(m.Seq); w.U8((byte)m.Move); w.U16((ushort)m.Flags);
        w.U8(m.Jumps); w.U8(m.Climbs); w.U8(m.Reloads); w.U8(m.Strikes);
        Place(w, m.X, m.Y, m.Z); w.U16(Snet2EntityCodecs.QuantHeading(m.Heading));
        w.U32(m.Strike); w.U32(m.StrikeSet); w.PeerId(m.TargetPlayer); w.U32(m.TargetNet); w.U32(m.Scenario);
        Place(w, m.AimX, m.AimY, m.AimZ);
        w.U8(m.Wet); w.U32(m.Ride);
        if (m.Ride != 0)
        {
            w.I16(Snet2EntityCodecs.QuantCms(m.RideX)); w.I16(Snet2EntityCodecs.QuantCms(m.RideY)); w.I16(Snet2EntityCodecs.QuantCms(m.RideZ));
            w.U16(Snet2EntityCodecs.QuantHeading(m.RideTurn));
        }
        if (m.Board != LiveBoard.None) { w.U8((byte)m.Board); w.U32(m.BoardCar); w.U8(m.BoardSeat); }
        return w.ToArray();
    }

    public static byte[] Encode(LiveWorldEvent m)
    {
        var w = new Snet2EntityCodecs.Writer();
        w.PeerId(m.Player); w.U32(m.Id); w.U8((byte)m.Kind); w.U32(m.What); w.U64(m.Model);
        Place(w, m.X, m.Y, m.Z);
        w.I16(Snet2EntityCodecs.QuantCms(m.VelX)); w.I16(Snet2EntityCodecs.QuantCms(m.VelY)); w.I16(Snet2EntityCodecs.QuantCms(m.VelZ));
        return w.ToArray();
    }

    public static byte[] Encode(LiveNpcAct m)
    {
        var w = new Snet2EntityCodecs.Writer();
        w.U32(m.NetId); w.U32(m.Seq); w.U16((ushort)m.Flags); w.U8(m.Shots); w.U8(m.Strikes); w.U32(m.Weapon); w.U32(m.Strike); w.U32(m.StrikeSet);
        w.PeerId(m.TargetPlayer); w.U32(m.TargetNet);
        Place(w, m.AimX, m.AimY, m.AimZ);
        return w.ToArray();
    }

    public static byte[] Encode(LiveNpcHit m)
    {
        var w = new Snet2EntityCodecs.Writer();
        w.U32(m.NetId); w.PeerId(m.Victim); w.U32(m.Weapon); w.U16(m.Amount);
        return w.ToArray();
    }

    public static byte[] Encode(LiveVehicleAct m)
    {
        var w = new Snet2EntityCodecs.Writer();
        w.U32(m.NetId); w.U32(m.Seq); w.U32((uint)m.Flags);
        for (int i = 0; i < LiveVehicleAct.DoorCount; i++) w.U8(i < m.Doors.Length ? m.Doors[i] : (byte)0);
        w.U16(m.Windows); w.U8(m.Dirt); w.U8(m.Tank);
        // Behind the rest: a game that does not know them does not read them.
        w.U8(m.Fuel);
        for (int i = 0; i < LiveVehicleAct.PlateLetters; i++) w.U8(m.Plate.Length == LiveVehicleAct.PlateLetters ? (byte)m.Plate[i] : (byte)0);
        if (m.Station != 0) w.U32(m.Station);
        if (m.Station != 0 && m.Song != 0) { w.U32(m.SongList); w.U32(m.Song); w.U32(m.SongBegan); }
        return w.ToArray();
    }

    public static bool TryDecode(ReadOnlySpan<byte> b, out LiveHello m)
    {
        var r = new Snet2EntityCodecs.Reader(b);
        bool ok = r.U8(out byte version) & r.U8(out byte on) & r.U32(out uint generation) && version != 0;
        uint off = 0, more = 0;
        ok = ok && (version < 2 || r.U32(out off));
        if (ok && r.Left >= 4) r.U32(out more);
        m = new LiveHello(on == 1, generation, (LiveParts)(off | (ulong)more << 32), version);
        return ok;
    }

    public static bool TryDecode(ReadOnlySpan<byte> b, out LivePlayerAct m)
    {
        var r = new Snet2EntityCodecs.Reader(b);
        bool ok = r.PeerId(out string player) & r.U32(out uint seq) & r.U8(out byte move) & r.U16(out ushort flags)
            & r.U8(out byte jumps) & r.U8(out byte climbs) & r.U8(out byte reloads) & r.U8(out byte strikes)
            & Place(ref r, out double x, out double y, out double z) & r.U16(out ushort heading)
            & r.U32(out uint strike) & r.U32(out uint set) & r.PeerId(out string target) & r.U32(out uint targetNet) & r.U32(out uint scenario)
            & Place(ref r, out double ax, out double ay, out double az) & r.U8(out byte wet) & r.U32(out uint ride) && move <= (byte)LiveMove.Cover;
        short rx = 0, ry = 0, rz = 0;
        ushort turn = 0;
        if (ok && ride != 0) ok = r.I16(out rx) & r.I16(out ry) & r.I16(out rz) & r.U16(out turn);
        bool boards = r.U8(out byte way) & r.U32(out uint car) & r.U8(out byte seat) && way <= (byte)LiveBoard.Out && seat < MostSeats;
        m = new LivePlayerAct
        {
            Player = player, Seq = seq, Move = (LiveMove)move, Flags = (LivePlayerFlags)flags, Jumps = jumps, Climbs = climbs, Reloads = reloads,
            Strikes = strikes, X = x, Y = y, Z = z, Heading = heading * (Math.Tau / 65536.0), Strike = strike, StrikeSet = set, TargetPlayer = target,
            TargetNet = targetNet, Scenario = scenario, AimX = ax, AimY = ay, AimZ = az, Wet = wet, Ride = ride,
            RideX = rx * 0.01, RideY = ry * 0.01, RideZ = rz * 0.01, RideTurn = turn * (Math.Tau / 65536.0),
            Board = boards ? (LiveBoard)way : LiveBoard.None, BoardCar = boards ? car : 0, BoardSeat = boards ? seat : (byte)0,
        };
        return ok;
    }

    public static bool TryDecode(ReadOnlySpan<byte> b, out LiveWorldEvent m)
    {
        var r = new Snet2EntityCodecs.Reader(b);
        bool ok = r.PeerId(out string player) & r.U32(out uint id) & r.U8(out byte kind) & r.U32(out uint what) & r.U64(out ulong model)
            & Place(ref r, out double x, out double y, out double z) & r.I16(out short vx) & r.I16(out short vy) & r.I16(out short vz)
            && kind is >= (byte)LiveEventKind.Blast and <= (byte)LiveEventKind.ObjectBroken;
        m = new LiveWorldEvent
        {
            Player = player, Id = id, Kind = (LiveEventKind)kind, What = what, Model = model, X = x, Y = y, Z = z,
            VelX = vx * 0.01, VelY = vy * 0.01, VelZ = vz * 0.01,
        };
        return ok;
    }

    public static bool TryDecode(ReadOnlySpan<byte> b, out LiveNpcAct m)
    {
        var r = new Snet2EntityCodecs.Reader(b);
        bool ok = r.U32(out uint netId) & r.U32(out uint seq) & r.U16(out ushort flags) & r.U8(out byte shots) & r.U8(out byte strikes)
            & r.U32(out uint weapon) & r.U32(out uint strike) & r.U32(out uint set) & r.PeerId(out string target) & r.U32(out uint targetNet)
            & Place(ref r, out double ax, out double ay, out double az);
        m = new LiveNpcAct
        {
            NetId = netId, Seq = seq, Flags = (LiveNpcFlags)flags, Shots = shots, Strikes = strikes, Weapon = weapon, Strike = strike, StrikeSet = set,
            TargetPlayer = target, TargetNet = targetNet, AimX = ax, AimY = ay, AimZ = az,
        };
        return ok;
    }

    public static bool TryDecode(ReadOnlySpan<byte> b, out LiveNpcHit m)
    {
        var r = new Snet2EntityCodecs.Reader(b);
        bool ok = r.U32(out uint netId) & r.PeerId(out string victim) & r.U32(out uint weapon) & r.U16(out ushort amount);
        m = new LiveNpcHit(netId, victim, weapon, amount);
        return ok;
    }

    public static bool TryDecode(ReadOnlySpan<byte> b, out LivePlayerCard m)
    {
        var r = new Snet2EntityCodecs.Reader(b);
        bool ok = r.U16(out ushort slot) & r.PeerId(out string player);
        m = new LivePlayerCard(slot, player);
        if (!ok || slot == 0 || player.Length == 0) return false;
        if (r.U8(out byte revision) & r.PeerId(out string name) & r.U64(out ulong ped) & r.U64(out ulong vehicle))
            m = new LivePlayerCard(slot, player, revision, name, ped, vehicle);
        return true;
    }

    public static bool TryDecode(ReadOnlySpan<byte> b, out LiveVehicleAct m)
    {
        var r = new Snet2EntityCodecs.Reader(b);
        bool ok = r.U32(out uint netId) & r.U32(out uint seq) & r.U32(out uint flags) & r.Bytes(LiveVehicleAct.DoorCount, out byte[] doors)
            & r.U16(out ushort windows) & r.U8(out byte dirt) & r.U8(out byte tank);
        bool more = r.U8(out byte fuel) & r.Bytes(LiveVehicleAct.PlateLetters, out byte[] plate);
        bool written = more && plate.All(c => c is (byte)' ' or >= (byte)'A' and <= (byte)'Z' or >= (byte)'0' and <= (byte)'9');
        uint list = 0, song = 0, began = 0;
        bool tuned = r.U32(out uint station), plays = tuned && r.U32(out list) & r.U32(out song) & r.U32(out began);
        m = new LiveVehicleAct
        {
            NetId = netId, Seq = seq, Flags = (LiveVehicleFlags)flags, Doors = doors, Windows = windows, Dirt = dirt, Tank = tank,
            Fuel = more ? fuel : LiveVehicleAct.NoFuel, Plate = written ? System.Text.Encoding.ASCII.GetString(plate) : "",
            Station = tuned ? station : 0, SongList = plays ? list : 0, Song = plays ? song : 0, SongBegan = plays ? began : 0,
        };
        return ok;
    }

    private static void Place(Snet2EntityCodecs.Writer w, double x, double y, double z)
    {
        w.I32(Snet2EntityCodecs.QuantMm(x)); w.I32(Snet2EntityCodecs.QuantMm(y)); w.I32(Snet2EntityCodecs.QuantMm(z));
    }

    private static bool Place(ref Snet2EntityCodecs.Reader r, out double x, out double y, out double z)
    {
        bool ok = r.I32(out int a) & r.I32(out int b) & r.I32(out int c);
        x = a * 0.001; y = b * 0.001; z = c * 0.001;
        return ok;
    }
}
