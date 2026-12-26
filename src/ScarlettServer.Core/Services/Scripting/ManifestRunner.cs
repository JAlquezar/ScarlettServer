namespace ScarlettServer.Services.Scripting;

/// <summary>
/// Runs a manifest written in Lua. It gets a machine of its own that lives only for this, with little memory and little time. It has
/// the libraries that only calculate, and any other name is a field of the manifest: calling it writes the field down.
/// </summary>
public static class ManifestRunner
{
    public sealed record Entry(string Key, string Value, bool FromList);
    public sealed record Result(IReadOnlyList<Entry> Entries, IReadOnlyList<string> Said, string Error);

    private const int MaxEntries = 20_000;
    private static readonly ResourceVmLimits Limits = new(MemoryBytes: 16UL << 20, SliceMs: 200, LoadMs: 1000, Threads: 4);

    private const string Reader = """
        local text, name, write = ManifestText(), ManifestName(), ManifestField
        local scope = {}
        for _, known in ipairs { "table", "string", "math", "utf8", "json", "pairs", "ipairs", "next", "select", "type", "tostring",
                                 "tonumber", "pcall", "xpcall", "error", "assert", "print", "setmetatable", "getmetatable", "rawget", "rawset" } do
            scope[known] = _G[known]
        end
        scope._G = scope
        local function said(value) return type(value) == "table" and json.encode(value) or tostring(value) end
        local function field(key)
            return function(value)
                if type(value) == "table" then
                    for _, one in ipairs(value) do write(key, said(one), true) end
                elseif value ~= nil then
                    write(key, said(value), false)
                end
                -- "data_file 'KIND' 'path'": what follows belongs to the same field.
                return function(more) if more ~= nil then write(key .. "_extra", json.encode(more), false) end end
            end
        end
        local run, problem = load(text, "@" .. name, "t", setmetatable(scope, { __index = function(_, key) return field(key) end }))
        if not run then error(problem, 0) end
        run()
        """;

    /// <summary>Null when the script library is not there.</summary>
    public static Result? Run(string content, string resource, string file)
    {
        if (!ResourceVm.Available(out _)) return null;
        if (content.StartsWith('\uFEFF')) content = content[1..];
        var host = new Host(content, file);
        using var vm = new ResourceVm(resource, 0, true, Limits, host);
        vm.Load("@manifest", System.Text.Encoding.UTF8.GetBytes(Reader), 0, out string error);
        // The machine tells the reason to its host, and to whoever loads only that it did not finish.
        return new Result(host.Entries, host.Said, host.Failure.Length > 0 ? host.Failure.Split('\n')[0].TrimEnd('\r', '.') : error);
    }

    private sealed class Host(string content, string file) : IResourceVmHost
    {
        private static readonly string[] Functions = ["ManifestText", "ManifestName", "ManifestField"];
        public List<Entry> Entries { get; } = [];
        public List<string> Said { get; } = [];
        public string Failure { get; private set; } = "";

        public byte[] OnHostCall(ResourceVm vm, HostCall call, byte[] args)
        {
            var a = new MpReader(args);
            a.ReadArrayHeader();
            switch (call)
            {
                case HostCall.Find:
                    int number = Array.IndexOf(Functions, a.ReadString());
                    return number < 0 ? MpWriter.OneRaw(MpWriter.Nil) : MpWriter.One((long)number);
                case HostCall.Invoke:
                    long function = a.ReadInt();
                    if (function == 0) return MpWriter.One(content);
                    if (function == 1) return MpWriter.One(file);
                    if (Entries.Count >= MaxEntries) throw new ScriptCallException("the manifest never ends");
                    Entries.Add(new Entry(a.ReadString(), a.ReadString(), a.ReadTruth()));
                    return MpWriter.Nothing;
                case HostCall.Log:
                    long level = a.ReadInt();
                    string text = a.ReadString();
                    if (level == 2) { if (Failure.Length == 0) Failure = text; }
                    else if (Said.Count < 20) Said.Add(text);
                    return MpWriter.Nothing;
                default: throw new ScriptCallException("a manifest only describes its resource");
            }
        }
    }
}
