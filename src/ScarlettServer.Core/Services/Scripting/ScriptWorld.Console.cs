using System.Text;
using System.Text.RegularExpressions;

namespace ScarlettServer.Services.Scripting;

/// <summary>What the console of the server prints, for the resources that show it somewhere else, and the orders that others give through a script.</summary>
public sealed partial class ScriptWorld
{
    private const int MaxConsoleBytes = 64 << 10, MaxLinesWaiting = 200;
    private static readonly Regex SecretName = new("password|passwd|key|token|secret|connection|webhook|license", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly HashSet<uint> _readers = [];
    private readonly Queue<string> _console = new();
    private int _consoleChars, _linesWaiting;
    private bool _reading;

    /// <summary>A line of the console, from any thread. What a resource prints while it reads one is not told again.</summary>
    public void ConsoleSaid(string channel, string line)
    {
        if (Interlocked.Increment(ref _linesWaiting) > MaxLinesWaiting) { Interlocked.Decrement(ref _linesWaiting); return; }
        bool echo = Thread.CurrentThread == _thread && _reading;
        Post(() =>
        {
            Interlocked.Decrement(ref _linesWaiting);
            string shown = HideSecrets(line);
            _console.Enqueue(shown);
            for (_consoleChars += shown.Length + 1; _consoleChars > MaxConsoleBytes;) _consoleChars -= _console.Dequeue().Length + 1;
            if (echo) return;
            _reading = true;
            try { foreach (uint instance in _readers.ToArray()) if (Find(instance) is { } r) Whisper(r, "#console", new MpWriter().Array(2).Text(channel).Text(shown)); }
            finally { _reading = false; }
        });
    }

    private string HideSecrets(string line)
    {
        foreach ((string name, (string value, _)) in _convars)
            if (value.Length > 3 && line.Contains(value, StringComparison.Ordinal) && SecretName.IsMatch(name)) line = line.Replace(value, "***", StringComparison.Ordinal);
        return line;
    }

    private void DefineConsole()
    {
        Define("ScarlettReadConsole", (ResourceVm vm, ref MpReader a) => { if (a.ReadTruth()) _readers.Add(vm.Instance); else _readers.Remove(vm.Instance); return Nothing; });
        Define("GetConsoleBuffer", (ResourceVm _, ref MpReader _) => MpWriter.One(string.Join('\n', _console)));
        // With the permissions of that player: it is what they could write themselves in the chat.
        Define("ExecutePlayerCommand", (ResourceVm _, ref MpReader a) =>
        {
            Member? m = PlayerAt(ref a);
            string line = a.ReadString();
            return MpWriter.One(m is not null && RunCommand(line, m.Number, m));
        });
        Define("GetResourceCommands", (ResourceVm _, ref MpReader a) => ListCommands(Find(a.ReadString())?.Vm.Instance ?? 0));
        Define("GetRegisteredCommands", (ResourceVm _, ref MpReader _) => ListCommands(null));
    }

    private byte[] ListCommands(uint? of)
    {
        Command[] all = _commands.Values.Where(c => of is null || c.Instance == of).OrderBy(c => c.Name, StringComparer.Ordinal).ToArray();
        var w = new MpWriter().Array(1).Array(all.Length);
        foreach (Command c in all) w.Map(3).Text("name").Text(c.Name).Text("resource").Text(Find(c.Instance)?.Vm.Name ?? "").Text("arity").Int(-1);
        return w.ToArray();
    }
}
