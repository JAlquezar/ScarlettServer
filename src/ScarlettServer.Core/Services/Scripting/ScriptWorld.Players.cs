using System.Collections.Concurrent;
using System.Globalization;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>Players, what they send, what they receive and the state that they share.</summary>
public sealed partial class ScriptWorld
{
    public const string GlobalBag = "global", PlayerBag = "player:", PrivateBag = "private:", EntityBag = "entity:";
    private const int ClientBytesPerSecond = 128 << 10, ClientBurstBytes = 256 << 10;
    private const int MaxEventBytes = 1 << 20, MaxStateBytes = 256 << 10, MaxClientValue = 8 << 10, MaxClientKeys = 64, MaxKeyBytes = 128;

    private sealed class Member
    {
        public required int Number { get; init; }
        public required string Id { get; init; }
        /// <summary>When it came in, by the clock of the scripts.</summary>
        public long Since { get; init; }
        public string Name { get; set; } = "";
        public string Ip { get; set; } = "";
        public bool Listening { get; set; }
        public bool Joined { get; set; }
        /// <summary>How it was when it left.</summary>
        public RelayPlayer? Last { get; set; }
        private double _bytes = ClientBurstBytes;
        private long _bytesAt = Environment.TickCount64, _saidAt = long.MinValue / 2;

        /// <summary>What it sends in total. The limiter counts by event, and there may be many events.</summary>
        public bool Spend(int size, long now)
        {
            _bytes = Math.Min(ClientBurstBytes, _bytes + (now - _bytesAt) * (double)ClientBytesPerSecond / 1000);
            _bytesAt = now;
            if (_bytes < size) return false;
            _bytes -= size;
            return true;
        }
        public bool MaySay(long now) { if (now - _saidAt < 60_000) return false; _saidAt = now; return true; }
    }

    private sealed record BagValue(byte[] Data, bool Replicated);

    private readonly ConcurrentDictionary<string, Member> _members = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _numberGate = new();
    private readonly Dictionary<string, Dictionary<string, BagValue>> _bags = new(StringComparer.Ordinal);
    private readonly HashSet<uint> _bagWatchers = [];
    private ushort _lastNumber;

    // ---------------------------------------------------------------- from the relay, in its thread

    public ushort PlayerSeen(string playerId, string name)
    {
        Member m;
        lock (_numberGate)
        {
            if (!_members.TryGetValue(playerId, out Member? known))
            {
                do { if (++_lastNumber == 0) _lastNumber = 1; } while (_members.Values.Any(x => x.Number == _lastNumber));
                _members[playerId] = known = new Member { Number = _lastNumber, Id = playerId, Since = (long)Now };
            }
            m = known;
            m.Name = name;
            m.Ip = _s.FindPlayer(playerId)?.Address ?? m.Ip;
        }
        Post(() =>
        {
            m.Listening = false;  // a new session knows nothing of the previous one
            if (m.Joined || !IsHere(m)) return;
            m.Joined = true;
            Broadcast(PlayerMessage(m), except: m);
            string before = _admitted.TryGetValue(playerId, out var door) ? door.Number.ToString(CultureInfo.InvariantCulture) : "";
            Deliver("playerJoining", MpWriter.One(before), m.Number, net: false);
        });
        return (ushort)m.Number;
    }

    public bool Knows(string playerId) => _members.ContainsKey(playerId);

    public void ChannelOpened(string playerId) => Post(() =>
    {
        if (!_members.TryGetValue(playerId, out Member? m)) return;
        // First what the scripts will ask about, and the scripts at the end.
        foreach (Member other in _members.Values.Where(x => x.Joined)) Send(m, PlayerMessage(other));
        foreach ((string name, (string value, bool replicated)) in _convars) if (replicated) Send(m, ConvarMessage(name, value));
        foreach ((string bag, Dictionary<string, BagValue> values) in _bags)
            foreach ((string key, BagValue v) in values) if (v.Replicated && MaySee(m, bag)) Send(m, BagMessage(bag, key, v.Data));
        foreach (Running r in _running) if (r.Package is { } p) Send(m, StartMessage(p));
        m.Listening = true;
    });

    public void PlayerGone(string playerId, RelayPlayer? last)
    {
        if (!_members.TryRemove(playerId, out Member? m)) return;
        _admitted.TryRemove(playerId, out _);
        Post(() =>
        {
            // While they are told, the scripts can still ask who it was, where it was and how: it is when they save it.
            m.Last = last;
            _leaving = m;
            if (m.Joined) Deliver("playerDropped", MpWriter.One(_s.WhyGone(playerId)), m.Number, net: false);
            _leaving = null;
            Broadcast(new ScriptMessage(ScriptMessageKind.PlayerOut, Number: (uint)m.Number));
            DropBag(PlayerBag + m.Number);
            ForgetKeysOf(m.Number);
            ForgetWorldOf(m.Number);
            if (_safe.RemoveWhere(s => s.Id == m.Id) > 0) _s.Pvp.SetSafe(m.Id, false);
            _bags.Remove(PrivateBag + m.Number);
            _s.Limiter.RemovePlayer(playerId);
        });
    }

    public void MessageArrived(string playerId, ScriptMessage message)
    {
        if (!_members.TryGetValue(playerId, out Member? m)) return;
        // Counted here, so that a flood never reaches the queue of the scripts.
        string rate = message.Kind == ScriptMessageKind.ClientEvent ? message.Name : "#" + message.Kind;
        int size = message.Data.Length + message.Text.Length;
        long now = Environment.TickCount64;
        lock (m)
        {
            if (!m.Spend(size, now) || !_s.Limiter.TryConsume(playerId, rate, size, now).Allowed)
            {
                // Silence would send whoever writes the resource to look for the fault somewhere else.
                if (m.MaySay(now)) _s.Log("WARN", "scripts", $"{m.Name} sends too much: '{rate}' ({size} bytes) was discarded. Next notice in a minute.");
                return;
            }
        }
        Post(() => { if (IsHere(m)) Handle(m, message); });
    }

    private bool IsHere(Member m) => _members.TryGetValue(m.Id, out Member? now) && ReferenceEquals(now, m);

    private void Handle(Member m, ScriptMessage message)
    {
        switch (message.Kind)
        {
            case ScriptMessageKind.ClientEvent:
                if (message.Name == ArrestedEvent) { Arrested(m); return; }
                if (message.Name == ConsumedEvent) { Consumed(m, message.Data); return; }
                if (message.Name == DoorMovedEvent) { DoorMoved(m, message.Data); return; }
                if (message.Name == TaskSaidEvent) { TaskSaid(m, message.Data); return; }
                if (message.Name == SeatAskedEvent) { SeatAsked(m, message.Data); return; }
                if (!IsList(message.Data)) return;
                Deliver(message.Name, message.Data, m.Number, net: true);
                break;
            case ScriptMessageKind.ClientCommand:
                if (!RunCommand(message.Text, m.Number, m)) UnknownCommand(m, message.Text);
                break;
            case ScriptMessageKind.ClientBagSet:
                if (MayWrite(m, message.Name) && !OnlyServer(message.Name, message.Key) && MaySay(m, message.Key, message.Data) && message.Key.Length is > 0 and <= MaxKeyBytes && message.Data.Length <= MaxClientValue && IsOneValue(message.Data)
                    && (_bags.GetValueOrDefault(message.Name) is not { } bag || bag.ContainsKey(message.Key) || bag.Count < MaxClientKeys))
                    BagSet(message.Name, message.Key, message.Data, replicated: true, from: m);
                break;
            case ScriptMessageKind.ResourceReport:
                _s.Log(message.Number == 0 ? "INFO" : "WARN", $"script:{message.Name}", message.Number == 0 ? $"running in {m.Name}" : $"{m.Name}: {message.Text}");
                break;
        }
    }

    /// <summary>A client only writes its own bag, and the ones of the entities that it simulates.</summary>
    private bool MayWrite(Member m, string bag) =>
        bag == PlayerBag + m.Number
        || (bag.StartsWith(EntityBag, StringComparison.Ordinal) && uint.TryParse(bag.AsSpan(EntityBag.Length), out uint id)
            && _s.Entities?.Find(id) is { } e && e.Owner.Equals(m.Id, StringComparison.OrdinalIgnoreCase));

    /// <summary>What is private is only for one player. The rest do not even know that it is there.</summary>
    private static bool MaySee(Member m, string bag) => !bag.StartsWith(PrivateBag, StringComparison.Ordinal) || bag == PrivateBag + m.Number;

    private static bool IsList(byte[] data)
    {
        try { var r = new MpReader(data); int n = r.ReadArrayHeader(); for (int i = 0; i < n; i++) r.ReadRaw(); return r.End; }
        catch (FormatException) { return false; }
    }
    private static bool IsOneValue(byte[] data)
    {
        try { var r = new MpReader(data); if (r.End) return false; r.ReadRaw(); return r.End; }
        catch (FormatException) { return false; }
    }

    // ---------------------------------------------------------------- to the clients

    private static ScriptMessage StartMessage(ScriptPackage p) => new(ScriptMessageKind.ResourceStart, p.Id) { Data = p.Digest };
    private static ScriptMessage PlayerMessage(Member m) => new(ScriptMessageKind.PlayerIn, m.Name, m.Id, Number: (uint)m.Number);
    private static ScriptMessage ConvarMessage(string name, string value) => new(ScriptMessageKind.Convar, name, Text: value);
    private static ScriptMessage BagMessage(string bag, string key, byte[] data) => new(ScriptMessageKind.BagSet, bag, key) { Data = data };

    private void Send(Member m, ScriptMessage message) => _s.Send(m.Id, Snet2ScriptWire.Encode(message));

    private void Broadcast(ScriptMessage message, Member? except = null)
    {
        byte[]? bytes = null;
        foreach (Member m in _members.Values)
            if (m.Listening && !ReferenceEquals(m, except)) _s.Send(m.Id, bytes ??= Snet2ScriptWire.Encode(message));
    }

    private byte[] EmitNet(string name, long target, byte[] args)
    {
        if (args.Length > MaxEventBytes) throw new ScriptCallException($"an event may carry up to {MaxEventBytes >> 10} KB, and this one has {args.Length >> 10}");
        var message = new ScriptMessage(ScriptMessageKind.Event, name) { Data = args };
        if (target == -1) Broadcast(message);
        else if (Numbered(target) is { Listening: true } m) Send(m, message);
        return Nothing;
    }

    /// <summary>Somebody who is in, who is leaving right now or who is at the door.</summary>
    private Member? Numbered(long number) => _members.Values.FirstOrDefault(m => m.Number == number)
        ?? (_leaving?.Number == number ? _leaving : _visitors.GetValueOrDefault(number)?.Who);
    private Member? _leaving;

    /// <summary>Where it is and how. Of who is leaving, the last that was known: it may already be coming in again.</summary>
    private RelayPlayer? SeenOf(Member m) => ReferenceEquals(m, _leaving) ? m.Last : _s.FindPlayer(m.Id);
    private RelayPlayer? OfPed(long id) => id >= PlayerPeds && Numbered(id - PlayerPeds) is { } m ? SeenOf(m) : null;

    /// <summary>The number that the scripts give it, or zero when it is not in.</summary>
    public int NumberOf(string playerId) => _members.TryGetValue(playerId, out Member? m) ? m.Number : 0;

    private bool May(Member m, string ace) => _s.Ace.IsAllowed(PrincipalsOf(m.Number, m.Id, _s.FindPlayer(m.Id)?.Address ?? m.Ip, _s.RoleOf(m.Id)), ace);

    /// <summary>Everything that a rule may name to speak of a player. Without a number, one who is not in.</summary>
    public static IEnumerable<string> PrincipalsOf(int number, string id, string? address, string role) =>
        [.. number > 0 ? [$"player.{number}"] : Array.Empty<string>(), $"identifier.{id}", .. IdentifiersOf(id, address).Select(i => "identifier." + i), $"group.{role}"];

    // ---------------------------------------------------------------- state bags

    private ReadOnlySpan<byte> BagGet(string bag, string key) =>
        _bags.GetValueOrDefault(bag)?.GetValueOrDefault(key) is { } v ? v.Data : MpWriter.Nil;

    /// <summary>Tells the handlers first and keeps it afterwards, so that they can still read what there was.</summary>
    private void BagSet(string bag, string key, byte[] value, bool replicated, Member? from = null)
    {
        if (bag.Length is 0 or > MaxKeyBytes || key.Length is 0 or > MaxKeyBytes) throw new ScriptCallException("the name of a state is too long, or empty");
        if (value.Length > MaxStateBytes) throw new ScriptCallException($"a state may hold up to {MaxStateBytes >> 10} KB");
        bool secret = bag.StartsWith(PrivateBag, StringComparison.Ordinal);
        Member? only = secret && long.TryParse(bag.AsSpan(PrivateBag.Length), NumberStyles.None, CultureInfo.InvariantCulture, out long whose) ? Numbered(whose) : null;
        if (secret && only is null) return;  // they left while the script was waiting for something
        BagValue? old = _bags.GetValueOrDefault(bag)?.GetValueOrDefault(key);
        bool nil = value is [0xC0];
        if (old is null ? nil : old.Data.AsSpan().SequenceEqual(value) && (old.Replicated || !replicated)) return;

        if (_bagWatchers.Count > 0)
        {
            byte[] message = new MpWriter().Array(4).Text(bag).Text(key).Raw(value).Bool(replicated).ToArray();
            foreach (uint instance in _bagWatchers.ToArray()) if (Find(instance) is { } r) Enter(r, VmEntry.Bag, message);
        }
        if (!_bags.TryGetValue(bag, out Dictionary<string, BagValue>? values)) _bags[bag] = values = new(StringComparer.Ordinal);
        if (nil) values.Remove(key); else values[key] = new BagValue(value, replicated || (old?.Replicated ?? false));
        if (values.Count == 0) _bags.Remove(bag);
        if (!replicated && !(old?.Replicated ?? false)) return;
        if (!secret) Broadcast(BagMessage(bag, key, value), except: from);
        else if (only is { Listening: true }) Send(only, BagMessage(bag, key, value));
    }

    private void DropBag(string bag)
    {
        _platesOfServer.Remove(bag);
        _carLocks.Remove(bag);
        if (_bags.Remove(bag)) Broadcast(new ScriptMessage(ScriptMessageKind.BagDrop, bag));
    }
}
