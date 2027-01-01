// SPDX-License-Identifier: Apache-2.0
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>How a resource asks for a task: as one of the steps of ScarlettPedTasks, or with the names of FiveM, that are a list of only one.</summary>
public sealed partial class ScriptWorld
{
    private const double WalkNear = 1.5, DriveNear = 8, BehindNear = 2.5, SafeFrom = 100, UsualDrive = 15, LeastNear = 0.5, MostNear = 500, MostSpeed = 90;
    private const int LookMs = 2000, MostTaskMs = 86_400_000, MostTaskText = 128, AnySeat = -2;

    /// <summary>{ go = where, run = true }: the word says what, its value with whom or where, and the rest how. Gives why not.</summary>
    private string? ReadStep(ref MpReader a, uint self, out PedTaskStep? step)
    {
        step = null;
        if (!a.TryReadMapHeader(out int many)) { a.ReadRaw(); return "a step is a table like { go = vector3(0.0, 0.0, 0.0) }"; }
        var kind = PedTask.None;
        byte[] value = [];
        double? speed = null, near = null;
        int? seat = null, mode = null, ms = null;
        long car = 0;
        bool also = false, run = false, sprint = false, warp = false;
        for (int i = 0; i < many; i++)
        {
            string key = a.ReadAsText();
            switch (key)
            {
                case "speed": speed = a.ReadNumber(); break;
                case "near" or "distance": near = a.ReadNumber(); break;
                case "seat": seat = (int)Math.Clamp(a.ReadInt(), AnySeat, 15); break;
                case "mode": mode = unchecked((int)a.ReadInt()); break;
                case "ms": ms = Limit(a.ReadNumber()); break;
                case "car": car = a.ReadInt(); break;
                case "ride" or "loop": also = a.ReadTruth(); break;
                case "run": run = a.ReadTruth(); break;
                case "sprint": sprint = a.ReadTruth(); break;
                case "warp": warp = a.ReadTruth(); break;
                default:
                    if (!Enum.TryParse(key, ignoreCase: true, out PedTask said) || said == PedTask.None || char.IsAsciiDigit(key[0])) return $"'{key}' is not something that a character does";
                    if (kind != PedTask.None) return $"'{key}' and '{kind.ToString().ToLowerInvariant()}' are two steps";
                    (kind, value) = (said, a.ReadRaw().ToArray());
                    break;
            }
        }
        if (kind == PedTask.None) return "it does not say what to do";
        var s = new PedTaskStep(kind, Ms: ms ?? 0);
        var v = new MpReader(value);
        bool place = IsVector(v), number = !place && !v.NextIsText && !v.NextIsArray && value[0] is not (0xC0 or 0xC2 or 0xC3);
        switch (kind)
        {
            case PedTask.Go or PedTask.Drive or PedTask.Look or PedTask.Flee when place: (double x, double y, double z) = v.ReadVector(); s = s with { X = x, Y = y, Z = z }; break;
            case PedTask.Go or PedTask.Drive or PedTask.Look or PedTask.Flee or PedTask.Follow or PedTask.Protect or PedTask.Attack:
                if (!number) return $"'{s.Word}' needs somebody{(kind is PedTask.Follow or PedTask.Protect or PedTask.Attack ? "" : " or a place")}";
                s = s with { Who = WhoOf(v.ReadInt()) };
                break;
            case PedTask.Enter or PedTask.Cruise or PedTask.Pull when number: car = v.ReadInt(); break;
            case PedTask.Scenario: s = s with { Name = v.ReadAsText() }; break;
            case PedTask.Clip:
                if (!v.NextIsArray || v.ReadArrayHeader() < 2) return "a clip is { 'dictionary', 'clip' }";
                s = s with { Name = v.ReadAsText(), Clip = v.ReadAsText() };
                break;
            case PedTask.Stay or PedTask.Hands or PedTask.Cower or PedTask.Wander when number: s = s with { Ms = Limit(v.ReadNumber()) }; break;
        }
        s = kind switch
        {
            PedTask.Go => s with { Speed = speed ?? (sprint ? 3 : run ? 2 : 1), Near = near ?? WalkNear },
            PedTask.Drive => s with { Speed = speed ?? UsualDrive, Near = near ?? DriveNear, Number = mode ?? 0 },
            PedTask.Cruise => s with { Speed = speed ?? UsualDrive, Number = mode ?? 0 },
            PedTask.Follow or PedTask.Protect => s with { Near = near ?? BehindNear, Number = also ? 1 : 0 },
            PedTask.Enter => s with { Speed = warp ? 0 : speed ?? (sprint ? 3 : run ? 2 : 1), Number = seat ?? AnySeat },
            PedTask.Look => s with { Ms = ms ?? LookMs },
            PedTask.Flee => s with { Near = near ?? SafeFrom },
            PedTask.Clip => s with { Number = also ? 1 : 0 },
            _ => s,
        };
        if (car == 0 && kind is PedTask.Drive or PedTask.Cruise or PedTask.Pull) car = _s.Entities?.Find(self)?.ParentNetId ?? 0;  // the one where it is
        if (car is > 0 and <= uint.MaxValue) s = s with { Car = (uint)car };
        if (WhyNotStep(s, self) is { } no) return no;
        step = s;
        return null;
    }

    private static int Limit(double ms) => ms > 0 ? (int)Math.Min(ms, MostTaskMs) : 0;
    /// <summary>The number of a body for the scripts, as it travels: below zero, a player.</summary>
    private static long WhoOf(long id) => id >= PlayerPeds ? -(id - PlayerPeds) : Math.Max(0, id);

    private string? WhyNotStep(PedTaskStep s, uint self)
    {
        if (!InTheMap(s.X, s.Y, s.Z)) return "that place is outside of the map";
        bool drives = s.Kind is PedTask.Drive or PedTask.Cruise;
        if (!(s.Speed is >= 0 and <= MostSpeed) || (!drives && s.Speed > 3) || (s.Speed < 0.1 && (drives || s.Kind == PedTask.Go))) return "that speed is too much, or nothing";
        if (!(s.Near is >= 0 and <= MostNear) || (s.Near < LeastNear && s.Kind is PedTask.Go or PedTask.Drive or PedTask.Follow or PedTask.Protect or PedTask.Flee)) return FormattableString.Invariant($"the distance goes from {LeastNear} to {MostNear} metres");
        if (s.Who == self) return "it cannot do that with itself";
        if ((s.Who != 0 || s.Kind is PedTask.Follow or PedTask.Protect or PedTask.Attack) && (s.Who == 0 || !IsThere(s.Who))) return "there is nobody with that number";
        if ((s.Car != 0 || drives || s.Kind is PedTask.Enter or PedTask.Pull) && (s.Car == 0 || _s.Entities?.Find(s.Car) is not { Kind: Snet2EntityKind.Vehicle })) return "there is no vehicle with that number";
        if (s.Name.Length > MostTaskText || s.Clip.Length > MostTaskText || (s.Kind is PedTask.Scenario or PedTask.Clip && s.Name.Length == 0) || (s.Kind == PedTask.Clip && s.Clip.Length == 0)) return "that name is empty or too long";
        return null;
    }

    // ---------------------------------------------------------------- with the names of FiveM

    private delegate PedTaskStep? StepReader(ref MpReader a);

    /// <summary>The ones that a game also obeys when they are for the body of its player, and how many bodies or vehicles they begin with.</summary>
    private static readonly Dictionary<string, int> OfPlayers = new(StringComparer.Ordinal)
    {
        ["TaskGoToCoordAnyMeans"] = 1, ["TaskGoToEntity"] = 2, ["TaskEnterVehicle"] = 2, ["TaskLeaveAnyVehicle"] = 1, ["TaskCombatPed"] = 2, ["TaskStandStill"] = 1, ["TaskHandsUp"] = 1,
        ["TaskTurnPedToFaceEntity"] = 2, ["TaskTurnPedToFaceCoord"] = 1, ["TaskVehicleDriveToCoord"] = 2, ["TaskVehicleDriveWander"] = 2,
        ["TaskWarpPedIntoVehicle"] = 2, ["SetPedIntoVehicle"] = 2,
    };

    private void DefineTaskNames()
    {
        foreach (string name in new[] { "TaskGoToCoordAnyMeans", "TaskGoStraightToCoord", "TaskFollowNavMeshToCoord" })
            One(name, (ref MpReader a) =>
            {
                (double x, double y, double z) = PlaceAt(ref a);
                double pace = Number(ref a, 1);
                // (speed, vehicle) in the first one, and (speed, how long, and where it looks or how near it stops) in the others.
                long next = Whole(ref a);
                double last = Number(ref a, 0);
                if (name == "TaskGoToCoordAnyMeans" && next > 0) return new PedTaskStep(PedTask.Drive, Car: (uint)Math.Min(next, uint.MaxValue), X: x, Y: y, Z: z, Speed: UsualDrive, Near: DriveNear);
                return new PedTaskStep(PedTask.Go, X: x, Y: y, Z: z, Speed: Pace(pace), Near: name == "TaskFollowNavMeshToCoord" ? NearOr(last, WalkNear) : WalkNear, Ms: name == "TaskGoToCoordAnyMeans" ? 0 : Limit(next));
            });
        One("TaskGoToEntity", (ref MpReader a) => { long who = Whole(ref a); double ms = Number(ref a, 0), near = Number(ref a, 0); return new PedTaskStep(PedTask.Go, WhoOf(who), Speed: Pace(Number(ref a, 1)), Near: NearOr(near, BehindNear), Ms: Limit(ms)); });
        One("TaskFollowToOffsetOfEntity", (ref MpReader a) =>
        {
            long who = Whole(ref a);
            _ = PlaceAt(ref a);
            _ = Number(ref a, 1);  // it goes as fast as whoever it follows
            double ms = Number(ref a, 0);
            return new PedTaskStep(PedTask.Follow, WhoOf(who), Near: NearOr(Number(ref a, 0), BehindNear), Ms: Limit(ms));
        });
        One("TaskEnterVehicle", (ref MpReader a) => { long car = Whole(ref a); double ms = Number(ref a, 0); int seat = (int)Math.Clamp(Number(ref a, -1), AnySeat, 15); return new PedTaskStep(PedTask.Enter, Car: CarOf(car), Speed: Pace(Number(ref a, 2)), Number: seat, Ms: Limit(ms)); });
        foreach (string name in new[] { "TaskWarpPedIntoVehicle", "SetPedIntoVehicle" })
            One(name, (ref MpReader a) => { long car = Whole(ref a); return new PedTaskStep(PedTask.Enter, Car: CarOf(car), Number: (int)Math.Clamp(Number(ref a, AnySeat), AnySeat, 15)); });
        foreach (string name in new[] { "TaskLeaveVehicle", "TaskLeaveAnyVehicle" }) One(name, (ref MpReader _) => new PedTaskStep(PedTask.Leave));
        foreach (string name in new[] { "TaskVehicleDriveToCoord", "TaskVehicleDriveToCoordLongrange" })
            One(name, (ref MpReader a) =>
            {
                long car = Whole(ref a);
                (double x, double y, double z) = PlaceAt(ref a);
                double speed = Number(ref a, UsualDrive);
                // The way of driving is the one of this game: the numbers of GTA V are others. Then, how near it stops.
                for (int i = name == "TaskVehicleDriveToCoord" ? 3 : 1; i > 0; i--) a.ReadRaw();
                return new PedTaskStep(PedTask.Drive, Car: CarOf(car), X: x, Y: y, Z: z, Speed: Math.Clamp(speed, 1, MostSpeed), Near: NearOr(Number(ref a, 0), DriveNear));
            });
        One("TaskVehicleDriveWander", (ref MpReader a) => { long car = Whole(ref a); return new PedTaskStep(PedTask.Cruise, Car: CarOf(car), Speed: Math.Clamp(Number(ref a, UsualDrive), 1, MostSpeed)); });
        One("TaskCombatPed", (ref MpReader a) => new PedTaskStep(PedTask.Attack, WhoOf(Whole(ref a))));
        One("TaskStandStill", (ref MpReader a) => new PedTaskStep(PedTask.Stay, Ms: Limit(Number(ref a, 0))));
        One("TaskWanderStandard", (ref MpReader _) => new PedTaskStep(PedTask.Wander));
        One("TaskSmartFleePed", (ref MpReader a) => { long who = Whole(ref a); double far = Number(ref a, 0); return new PedTaskStep(PedTask.Flee, WhoOf(who), Near: NearOr(far, SafeFrom), Ms: Limit(Number(ref a, 0))); });
        One("TaskReactAndFleePed", (ref MpReader a) => new PedTaskStep(PedTask.Flee, WhoOf(Whole(ref a)), Near: SafeFrom));
        One("TaskSmartFleeCoord", (ref MpReader a) =>
        {
            (double x, double y, double z) = PlaceAt(ref a);
            double far = Number(ref a, 0);
            return new PedTaskStep(PedTask.Flee, X: x, Y: y, Z: z, Near: NearOr(far, SafeFrom), Ms: Limit(Number(ref a, 0)));
        });
        One("TaskStartScenarioInPlace", (ref MpReader a) => new PedTaskStep(PedTask.Scenario, Name: a.ReadAsText()));
        One("TaskTurnPedToFaceEntity", (ref MpReader a) => { long who = Whole(ref a); return new PedTaskStep(PedTask.Look, WhoOf(who), Ms: Limit(Number(ref a, LookMs))); });
        One("TaskTurnPedToFaceCoord", (ref MpReader a) => { (double x, double y, double z) = PlaceAt(ref a); return new PedTaskStep(PedTask.Look, X: x, Y: y, Z: z, Ms: Limit(Number(ref a, LookMs))); });
        One("TaskHandsUp", (ref MpReader a) => new PedTaskStep(PedTask.Hands, Ms: Limit(Number(ref a, 0))));
        One("TaskCower", (ref MpReader a) => new PedTaskStep(PedTask.Cower, Ms: Limit(Number(ref a, 0))));
        // (dictionary, clip, in, out, how long, marks): of the marks, the first one repeats it.
        One("TaskPlayAnim", (ref MpReader a) =>
        {
            string set = a.ReadAsText(), clip = a.ReadAsText();
            _ = (Number(ref a, 0), Number(ref a, 0));
            double ms = Number(ref a, 0);
            return new PedTaskStep(PedTask.Clip, Name: set, Clip: clip, Ms: Limit(ms), Number: (Whole(ref a) & 1) != 0 ? 1 : 0);
        });

        // (vehicle, kind, model, seat). It appears beside the vehicle, and whoever moves it sits it down.
        Define("CreatePedInsideVehicle", (ResourceVm vm, ref MpReader a) =>
        {
            if (CarAt(ref a) is not { } car) return MpWriter.One(0L);
            a.ReadRaw();
            ulong model = ModelAt(ref a);
            int seat = (int)Math.Clamp(Number(ref a, -1), AnySeat, 15);
            uint id = _s.Entities!.Create(vm.Name, Snet2EntityKind.Ped, model, car.X + 2, car.Y, car.Z, 0, car.Bucket);
            if (id != 0 && _s.Entities.Find(id) is { } e) GiveTasks(vm.Name, e, [new PedTaskStep(PedTask.Enter, Car: car.NetId, Number: seat)], 0);
            return MpWriter.One((long)id);
        });
        foreach (string name in new[] { "ClearPedTasks", "ClearPedTasksImmediately" })
            Define(name, (ResourceVm _, ref MpReader a) => { MpReader again = a; if (EntityAt(ref again) is { } e) StopTasks(e.NetId); Order(name, 1, ref a); return Nothing; });
        // Whoever moves it next gives it the same one.
        foreach (string name in new[] { "GiveWeaponToPed", "RemoveWeaponFromPed", "RemoveAllPedWeapons" })
            Define(name, (ResourceVm _, ref MpReader a) =>
            {
                MpReader again = a;
                if (EntityAt(ref again) is { Kind: Snet2EntityKind.Ped } e)
                {
                    MpWriter w = new MpWriter().Array(2);
                    if (name == "GiveWeaponToPed") w.Raw(again.ReadRaw()).Int((int)Math.Clamp(Number(ref again, 250), 0, 9999));
                    BagSet(BagOf(e), ArmedKey, name == "GiveWeaponToPed" ? w.ToArray() : [0xC0], replicated: true);
                }
                Order(name, 1, ref a);
                return Nothing;
            });

        // As FiveM tells them: the task by the hash of its name, and how it goes, 0 waiting, 1 doing it and 3 none.
        Define("GetPedScriptTaskCommand", (ResourceVm _, ref MpReader a) =>
            MpWriter.One((long)unchecked((int)RageHashHelper.JoaatLower(EntityAt(ref a) is { } e && _chains.GetValueOrDefault(e.NetId) is { } c ? NameOfFiveM(c.Step.Kind) : "SCRIPT_TASK_INVALID"))));
        Define("GetPedScriptTaskStage", (ResourceVm _, ref MpReader a) => MpWriter.One(EntityAt(ref a) is { } e && _chains.ContainsKey(e.NetId) ? e.Owner.Length == 0 ? 0L : 1L : 3L));

        void One(string name, StepReader read) => Define(name, (ResourceVm vm, ref MpReader a) =>
        {
            MpReader again = a;
            long id = Whole(ref a);
            if (id >= PlayerPeds && OfPlayers.TryGetValue(name, out int bodies)) { Order(name, bodies, ref again); return Nothing; }
            string? no = id >= PlayerPeds ? "it is only for the characters that are not of a player" : null;
            if (no is null && _s.Entities?.Find((uint)Math.Clamp(id, 0, uint.MaxValue)) is not { Kind: Snet2EntityKind.Ped }) return Nothing;  // nil or one that is gone, as in FiveM
            if (no is null && read(ref a) is { } step && (no = WhyNotStep(step, (uint)id)) is null && _s.Entities?.Find((uint)id) is { } e && (no = WhyNotHold(vm.Name, e)) is null) GiveTasks(vm.Name, e, [step], 0);
            if (no is not null) _s.Log("WARN", $"script:{vm.Name}", $"{name}: {no}");
            return Nothing;
        });

        static long Whole(ref MpReader a) => (long)Math.Clamp(Number(ref a, 0), -1e15, 1e15);
        // A truth is 1 or 0, as in FiveM: the scripts write one where a number goes, and the other way round.
        static double Number(ref MpReader a, double usual)
        {
            if (a.End || a.NextIsNil) { NilIsZero(ref a); return usual; }
            MpReader look = a;
            if (look.ReadRaw()[0] is not (0xC2 or 0xC3)) return a.ReadNumber();
            return a.ReadTruth() ? 1 : 0;
        }
        static uint CarOf(long id) => id is > 0 and <= uint.MaxValue ? (uint)id : 0;
        static double NearOr(double said, double usual) => said >= LeastNear && said <= MostNear ? said : usual;
        // The scripts of GTA V ask for more than 3 to run as fast as possible.
        static double Pace(double said) => double.IsFinite(said) && said > 0.1 ? Math.Min(said, 3) : 1;
    }

    private static string NameOfFiveM(PedTask kind) => "SCRIPT_TASK_" + kind switch
    {
        PedTask.Go => "GO_TO_COORD_ANY_MEANS", PedTask.Drive => "VEHICLE_DRIVE_TO_COORD", PedTask.Cruise => "VEHICLE_DRIVE_WANDER", PedTask.Follow or PedTask.Protect => "FOLLOW_TO_OFFSET_OF_ENTITY",
        PedTask.Enter => "ENTER_VEHICLE", PedTask.Leave => "LEAVE_ANY_VEHICLE", PedTask.Stay => "STAND_STILL", PedTask.Look => "TURN_PED_TO_FACE_ENTITY", PedTask.Attack => "COMBAT", PedTask.Flee => "SMART_FLEE_PED",
        PedTask.Scenario => "START_SCENARIO_IN_PLACE", PedTask.Clip => "PLAY_ANIM", PedTask.Hands => "HANDS_UP", PedTask.Cower => "COWER", PedTask.Pull => "VEHICLE_PARK", _ => "WANDER_STANDARD",
    };
}
