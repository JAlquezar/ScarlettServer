using System.Globalization;
using System.IO;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services.Scripting;

/// <summary>
/// What the game of each player draws by itself: chat, list, names, marks and voice. Each one is on while a resource with that name runs,
/// so that turning one off, or putting another in its place, is a matter of resources.
/// </summary>
public sealed partial class ScriptWorld
{
    public const string HudConvar = "scarlett_hud";
    /// <summary>A resource with this in its manifest does not draw its own: it only adds to the one of the game.</summary>
    public const string KeepsNative = "scarlett_native_hud";
    public static readonly string[] HudParts = ["chat", "playerlist", "playernames", "playerblips", "voice"];
    /// <summary>Resources that bring the voice of other platforms with another name.</summary>
    private static readonly string[] Voices = ["voice", "pma-voice", "mumble-voip", "saltychat", "tokovoip"];

    /// <summary>Resources that look after the money of the players. With one of them, the old shop of the launcher (F11), that has another money, is not drawn.</summary>
    private static readonly string[] Purses = ["scarlett", "es_extended", "qb-core"];
    public const string WithoutShop = "-shop";

    private volatile string _hud = "";

    /// <summary>From any thread. Without the resources of the server everything is drawn, as before they existed.</summary>
    public bool Draws(string part) => _s.AllHud() || _hud.Split(',').Contains(part);

    /// <summary>The owner has changed which resources of the server wants. From the thread of the scripts.</summary>
    public void RefreshHud() => ChooseHud();

    private void ChooseHud()
    {
        string now = _s.AllHud() ? string.Join(',', HudParts) : string.Join(',', HudParts.Where(IsNative)) is { Length: > 0 } some ? some : "none";
        if (!_s.AllHud() && Purses.Any(p => Find(p) is not null)) now += "," + WithoutShop;
        if (now == _hud) return;
        _hud = now;
        SetConvar(HudConvar, now, replicated: true);
    }

    /// <summary>The channel of the radio of whoever was not put in one. From any thread. With the voice of another resource there is none: it brings its own.</summary>
    public int UsualRadio() => _usualRadio;

    private const string RadioSetting = "voice_radio";
    private volatile int _usualRadio = 1;
    private void ChooseRadio()
    {
        bool other = Voices.Skip(1).Any(v => Find(v) is { } r && !r.Vm.Name.Equals("voice", StringComparison.OrdinalIgnoreCase));
        _usualRadio = other ? 0 : _convars.TryGetValue(RadioSetting, out var v) && int.TryParse(v.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? Math.Clamp(n, 0, VoiceRadio.MostChannel) : 1;
    }

    private bool IsNative(string part)
    {
        // Whoever brings a voice only decides who hears whom: the microphone is always the one of the game.
        if (part == "voice") return Voices.Any(v => Find(v) is not null);
        if (Find(part) is not { } r) return false;
        if (r.Manifest.Metadata.Says(KeepsNative)) return true;
        return r.Manifest.Metadata.First("ui_page").Length == 0 && (part == "chat" || r.Manifest.ClientScripts.Count == 0);
    }

    // ---------------------------------------------------------------- the chat

    /// <summary>Somebody wrote in the chat of the game. With echo, whoever wrote it is waiting to see it too.</summary>
    public bool ChatSaid(string playerId, string text, bool echo)
    {
        if (!_members.TryGetValue(playerId, out Member? m)) return false;
        Post(() =>
        {
            bool goes = Deliver("chatMessage", new MpWriter().Array(3).Int(m.Number).Text(m.Name).Text(text).ToArray(), m.Number, net: false);
            if (goes && Draws("chat")) _s.SayInChat(m.Id, m.Name, text, echo);
            else if (goes && Find("chat") is not null) EmitNet("chat:addMessage", -1, ChatLine(m.Name, text));  // from a client that does not know the chat of this server
        });
        return true;
    }

    private static byte[] ChatLine(string? author, string text)
    {
        var w = new MpWriter().Array(1).Map(1).Text("args").Array(author is null ? 1 : 2);
        if (author is not null) w.Text(author);
        return w.Text(text).ToArray();
    }

    /// <summary>The resources that were written before RegisterCommand look for their orders in the chat.</summary>
    private void UnknownCommand(Member m, string line)
    {
        if (!Deliver("chatMessage", new MpWriter().Array(3).Int(m.Number).Text(m.Name).Text("/" + line).ToArray(), m.Number, net: false)) return;
        _s.Log("INFO", "scripts", $"{m.Name}: unknown command '{line}'");
        Answer(m, I18n.F("str.chat.unknown", line.Split(' ')[0]));
    }

    /// <summary>What the server itself says to somebody about what they wrote.</summary>
    private void Answer(Member m, string text)
    {
        if (m.Listening) Send(m, new ScriptMessage(ScriptMessageKind.Event, "chat:addMessage") { Data = ChatLine(null, text) });
    }

    private void DefineHud()
    {
        Define("SetPlayerChatMuted", (ResourceVm _, ref MpReader a) =>
        {
            Member? m = PlayerAt(ref a);
            bool muted = a.ReadTruth();
            if (m is not null) _s.MuteChat(m.Id, muted);
            return MpWriter.One(m is not null);
        });
        // For a chat that a resource makes with its own command, so that who was silenced does not talk there either.
        Define("IsPlayerChatMuted", (ResourceVm _, ref MpReader a) => MpWriter.One(PlayerAt(ref a) is { } m && _s.ChatMuted(m.Id)));
        foreach (string name in new[] { "PlayerPvpCommand", "VimpPvpCommand" })
            Define(name, (ResourceVm _, ref MpReader a) =>
            {
                Member? m = PlayerAt(ref a);
                string line = a.ReadString();
                if (m is not null) EmitNet("chat:addMessage", m.Number, ChatLine(null, _s.Pvp.Order(m.Id, line)));
                return Nothing;
            });
        // The radio and the calls: who hears whom is decided here, and not in the game of each one.
        Define("SetPlayerRadio", (ResourceVm _, ref MpReader a) =>
        {
            Member? m = PlayerAt(ref a);
            long talks = a.ReadInt();
            var hears = new List<int>();
            if (!a.End && !a.NextIsNil) for (int left = a.ReadArrayHeader(); left > 0; left--) hears.Add((int)Math.Clamp(a.ReadInt(), 0, int.MaxValue));
            if (m is not null) _s.SetRadio(m.Id, (int)Math.Clamp(talks, 0, VoiceRadio.MostChannel), [.. hears]);
            return MpWriter.One(m is not null);
        });
        Define("GetPlayerRadio", (ResourceVm _, ref MpReader a) => MpWriter.One((long)(PlayerAt(ref a) is { } m ? _s.RadioOf(m.Id) : 0)));
        Define("SetPlayerCall", (ResourceVm _, ref MpReader a) => { Member? m = PlayerAt(ref a); long call = a.ReadInt(); if (m is not null) _s.SetCall(m.Id, (int)Math.Clamp(call, 0, int.MaxValue)); return MpWriter.One(m is not null); });
        Define("GetPlayerCall", (ResourceVm _, ref MpReader a) => MpWriter.One((long)(PlayerAt(ref a) is { } m ? _s.CallOf(m.Id) : 0)));
        Define("IsPlayerPassive", (ResourceVm _, ref MpReader a) => MpWriter.One(PlayerAt(ref a) is { } m && _s.Pvp.IsPassive(m.Id)));
        Define("SetPlayerPassive", (ResourceVm _, ref MpReader a) => { Member? m = PlayerAt(ref a); bool on = a.ReadTruth(); if (m is not null) _s.Pvp.SetPassive(m.Id, on); return Nothing; });
        Define("ScarlettSetPlayerSafe", (ResourceVm vm, ref MpReader a) =>
        {
            Member? m = PlayerAt(ref a);
            bool safe = a.ReadTruth();
            if (m is not null) KeepSafe(vm.Name, m, safe);
            return MpWriter.One(m is not null);
        });
        Define("ScarlettIsPlayerSafe", (ResourceVm _, ref MpReader a) => MpWriter.One(PlayerAt(ref a) is { } m && _s.Pvp.IsSafe(m.Id)));
        Define("GetPlayerPvpTeam", (ResourceVm _, ref MpReader a) => MpWriter.One((long)(PlayerAt(ref a) is { } m ? _s.Pvp.TeamOf(m.Id) : 0)));
        Define("SetPlayerPvpTeam", (ResourceVm _, ref MpReader a) => { Member? m = PlayerAt(ref a); long team = a.ReadInt(); if (m is not null) _s.Pvp.SetTeam(m.Id, (int)Math.Clamp(team, 0, PvpService.TeamCount)); return Nothing; });
        // An order of the console of this server. The resources that come with it may give them; the others need permission.
        Define("RunServerCommand", (ResourceVm vm, ref MpReader a) =>
        {
            string line = a.ReadString().TrimStart('/');
            return MpWriter.One(MayOrder(vm, line.Split(' ', 2)[0], "RunServerCommand") && _s.RunConsole(line));
        });
    }

    /// <summary>(resource, player): while one of them wants it, that player is safe.</summary>
    private readonly HashSet<(string Resource, string Id)> _safe = [];

    private void KeepSafe(string resource, Member m, bool safe)
    {
        if (safe && !ReferenceEquals(m, _leaving)) _safe.Add((resource, m.Id)); else _safe.Remove((resource, m.Id));
        _s.Pvp.SetSafe(m.Id, _safe.Any(s => s.Id == m.Id));
    }

    private void SafeWithout(string resource)
    {
        string[] theirs = [.. _safe.Where(s => s.Resource == resource).Select(s => s.Id)];
        _safe.RemoveWhere(s => s.Resource == resource);
        foreach (string id in theirs) _s.Pvp.SetSafe(id, _safe.Any(s => s.Id == id));
    }

    private bool MayOrder(ResourceVm vm, string name, string how)
    {
        if (Find(vm.Instance) is { MayOrder: true } || _s.Ace.IsAllowed($"resource.{vm.Name}", $"command.{name}")) return true;
        _s.Log("WARN", $"script:{vm.Name}", $"{how}('{name}') needs: add_ace resource.{vm.Name} command.{name} allow");
        return false;
    }

    /// <summary>The orders of the console of FiveM that its resources give with ExecuteCommand.</summary>
    private bool RunFiveMOrder(string line)
    {
        List<string> w = ServerCfgParser.TokenizeLine(line.TrimStart('/').Trim());
        string name = w.Count == 0 ? "" : w[0].ToLowerInvariant();
        switch (name)
        {
            case "ensure" or "start" or "restart" when w.Count > 1: return _s.ControlResource(w[1], true);
            case "stop" when w.Count > 1: return _s.ControlResource(w[1], false);
            case "refresh": return _s.RunConsole("resource reload");
            case "set" or "setr" or "sets" when w.Count > 2: SetConvar(w[1], w[2], name == "setr"); return true;
            default: return ConsoleCatalog.Find(name) is not null && _s.RunConsole(line);
        }
    }
}
