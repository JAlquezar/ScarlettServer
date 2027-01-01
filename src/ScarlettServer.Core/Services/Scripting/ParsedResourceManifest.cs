using System.Collections;

namespace ScarlettServer.Services.Scripting;

public sealed record StreamAssetEntry(string RelativePath, string FileName, string Sha256, long SizeBytes);

/// <summary>Everything that a manifest says, in the order in which it says it. A field may appear many times: that is how FiveM keeps lists.</summary>
public sealed class ManifestMetadata : IEnumerable<KeyValuePair<string, string>>
{
    private readonly List<KeyValuePair<string, string>> _all = [];

    public void Add(string key, string value) => _all.Add(new(key, value));
    public IEnumerable<string> All(string key) => _all.Where(e => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Select(e => e.Value);
    public string? At(string key, long index) => index < 0 ? null : All(key).Skip((int)Math.Min(index, int.MaxValue)).FirstOrDefault();
    public int CountOf(string key) => All(key).Count();
    /// <summary>The first one, or an empty text.</summary>
    public string First(string key) => At(key, 0) ?? "";
    public bool Says(string key) => First(key).Trim().ToLowerInvariant() is "yes" or "true" or "1";

    public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => _all.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

public sealed class ParsedResourceManifest
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "1.0.0";
    public string Author { get; set; } = "";
    public string Description { get; set; } = "";
    public string SourceKind { get; set; } = "scarlett.toml";
    public bool AutoStart { get; set; } = true;
    public bool ClientDistribute { get; set; } = true;
    public string UiPage { get; set; } = "";
    public List<string> Dependencies { get; set; } = new();
    public List<string> Provides { get; set; } = new();
    /// <summary>A script written as "@other/file.lua" lives in the resource "other". See <see cref="ManifestParser.SplitForeign"/>.</summary>
    public List<string> SharedScripts { get; set; } = new();
    public List<string> ServerScripts { get; set; } = new();
    public List<string> ClientScripts { get; set; } = new();
    public List<string> Files { get; set; } = new();
    /// <summary>The maps of objects. They reach the players although its files do not name them, as the page does.</summary>
    public List<string> Maps { get; set; } = new();
    /// <summary>The sounds that its scripts play, that the server looks at before sending them: see SoundFile.</summary>
    public List<string> Sounds { get; set; } = new();
    /// <summary>The same with its drawings: see PictureFile.</summary>
    public List<string> Pictures { get; set; } = new();
    /// <summary>The models that it makes, each one called as its file: see ModelFile.</summary>
    public List<string> Models { get; set; } = new();
    public List<string> Exports { get; set; } = new();
    public List<string> ServerExports { get; set; } = new();
    public List<StreamAssetEntry> StreamAssets { get; set; } = new();
    /// <summary>For GetResourceMetadata, and for the fields that have no place of their own here.</summary>
    public ManifestMetadata Metadata { get; } = new();
    /// <summary>What was wrong in the manifest, for whoever starts the resource.</summary>
    public List<string> Problems { get; } = new();
    /// <summary>It comes from the resource catalogue of VI-MP: those are written for the units of GTA VI.</summary>
    public bool FromVimp { get; set; }
}
