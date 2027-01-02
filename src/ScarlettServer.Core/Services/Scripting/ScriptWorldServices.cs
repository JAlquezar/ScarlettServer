using ScarlettServer.Services.State;

namespace ScarlettServer.Services.Scripting;

/// <summary>What the kit of /resource test asks for.</summary>
public delegate byte[] TestCall(ref MpReader args);

/// <summary>What the scripts need from the rest of the server. The defaults make a world on its own, for tests.</summary>
public sealed partial record ScriptWorldServices
{
    public required Action<string, string, string> Log { get; init; }
    public required AcePermissionService Ace { get; init; }
    public required KvpStoreService Kvp { get; init; }
    public EventRateLimiter Limiter { get; init; } = new();
    public Func<string, byte[], bool> Send { get; init; } = (_, _) => false;
    public Func<string, RelayPlayer?> FindPlayer { get; init; } = _ => null;
    public Func<string, string> RoleOf { get; init; } = _ => "";
    public Action<string, string> Drop { get; init; } = (_, _) => { };
    public Action<string, int> SetBucket { get; init; } = (_, _) => { };
    /// <summary>A script asks to start or stop another resource. It happens later, not inside the call.</summary>
    public Func<string, bool, bool> ControlResource { get; init; } = (_, _) => false;
    public Func<string, (ParsedResourceManifest Manifest, string Directory)?> FindResource { get; init; } = _ => null;
    public Func<IReadOnlyList<string>> ResourceNames { get; init; } = () => [];
    public IScriptEntities? Entities { get; init; }
    /// <summary>The games do what the characters are told. While they do not, the time of each task does not go on.</summary>
    public Func<bool> TasksOn { get; init; } = () => true;
    public Database.DatabaseService? Database { get; init; }
    /// <summary>The owner lets the resources use the web, in both directions. See /web.</summary>
    public Func<bool> Web { get; init; } = () => true;
    /// <summary>Only who asks from outside, where it is not the same.</summary>
    public Func<bool>? WebIn { get; init; }
    /// <summary>The places inside the network of the owner that the resources may ask, and the port where this server answers.</summary>
    public Func<string> WebAllow { get; init; } = () => "";
    public Func<int> WebPort { get; init; } = () => 0;
    /// <summary>The time of the game.</summary>
    public Func<(int Hour, int Minute, int Second)> Clock { get; init; } = () => default;
    /// <summary>What the owner chose with /dialect. It wins over the convar with the same name.</summary>
    public Func<string, string?> DialectSetting { get; init; } = _ => null;
    public Func<bool> JavaScript { get; init; } = () => true;
    /// <summary>What a loading screen may show to the player with that name, as a JSON object. Null: no loading screens.</summary>
    public Func<string, string?> LoadScreenFacts { get; init; } = _ => null;
    /// <summary>Why that player left, for playerDropped.</summary>
    public Func<string, string> WhyGone { get; init; } = _ => "disconnected";
    /// <summary>A line of the console, without its "/". It runs later. False when there is no console.</summary>
    public Func<string, bool> RunConsole { get; init; } = _ => false;
    /// <summary>Whether that resource came with the server.</summary>
    public Func<string, bool> IsBase { get; init; } = _ => false;
    /// <summary>The ones that may give any order of the console: ours, and the copies of them that the owner made with /base.</summary>
    public Func<string, bool> MayOrder { get; init; } = _ => false;
    /// <summary>True when the owner wants none of the resources of the server: then the game draws everything.</summary>
    public Func<bool> AllHud { get; init; } = () => false;
    /// <summary>(player, name, text, also to whoever wrote it).</summary>
    public Action<string, string, string, bool> SayInChat { get; init; } = (_, _, _, _) => { };
    public Action<string, bool> MuteChat { get; init; } = (_, _) => { };
    public Func<string, bool> ChatMuted { get; init; } = _ => false;
    public PvpService Pvp { get; init; } = new();
    public Action<string, bool> MuteVoice { get; init; } = (_, _) => { };
    public Func<string, bool> IsVoiceMuted { get; init; } = _ => false;
    /// <summary>(player, channel to speak, channels that they hear besides).</summary>
    public Action<string, int, int[]> SetRadio { get; init; } = (_, _, _) => { };
    public Func<string, int> RadioOf { get; init; } = _ => 0;
    /// <summary>(player, number of the call, or 0).</summary>
    public Action<string, int> SetCall { get; init; } = (_, _) => { };
    public Func<string, int> CallOf { get; init; } = _ => 0;
    /// <summary>(player, reason). For ten minutes, as in FiveM.</summary>
    public Action<string, string> TempBan { get; init; } = (_, _) => { };
    public Func<string, (long Cash, long Bank)?> MoneyOf { get; init; } = _ => null;
    /// <summary>(player, how much, which resource, why). Below zero it takes, and it is false when there is not enough.</summary>
    public Func<string, long, string, string, bool> MoveMoney { get; init; } = (_, _, _, _) => false;
    /// <summary>(from, to, how much, which resource, why), from bank to bank.</summary>
    public Func<string, string, long, string, string, bool> SendMoney { get; init; } = (_, _, _, _, _) => false;
    /// <summary>(player, how much, which resource, why). To the bank, or from it when it is below zero.</summary>
    public Func<string, long, string, string, bool> BankMoney { get; init; } = (_, _, _, _) => false;
    /// <summary>(player, how much, which resource, why). Money that comes from outside and goes to the bank.</summary>
    public Func<string, long, string, string, bool> GiveBank { get; init; } = (_, _, _, _) => false;
    public Func<string, CharacterAppearance?> CharacterOf { get; init; } = _ => null;
    /// <summary>(player, the character that they have made, which resource).</summary>
    public Func<string, CharacterAppearance, string, bool> SaveCharacter { get; init; } = (_, _, _) => false;
    /// <summary>Whether a new player has to make a character, where, and where they come out.</summary>
    public Func<(bool Asks, StandPoint Making, StandPoint World)> Creator { get; init; } = () => default;
    /// <summary>For so many milliseconds, where this player appears is not suspicious.</summary>
    public Action<string, int> AllowJumps { get; init; } = (_, _) => { };
    /// <summary>The rest stops seeing that player, or sees it again.</summary>
    public Action<string, bool> Hide { get; init; } = (_, _) => { };
    public Func<string, bool> IsHidden { get; init; } = _ => false;
    /// <summary>(player, the one that they watch or null).</summary>
    public Action<string, string?> Watch { get; init; } = (_, _) => { };
    /// <summary>A resource is about to write this file of its own: it is not a change of the owner that has to start it again.</summary>
    public Action<string> OwnWrite { get; init; } = _ => { };
    /// <summary>Changes the world of everybody until the server closes, without touching what the owner has saved.</summary>
    public Func<WorldWish, bool> ChangeWorld { get; init; } = _ => false;
    public Func<WorldWish> World { get; init; } = () => new();
    public ResourceVmLimits Limits { get; init; } = new();
    /// <summary>Only in the world of /resource test.</summary>
    public TestCall? Tester { get; init; }
}
