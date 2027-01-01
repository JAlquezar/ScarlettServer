using System.IO;

namespace ScarlettServer.Services.Scripting;

/// <summary>The models of a resource that its players can have, and the pictures that go with them.</summary>
internal sealed record ModelsToSend(IReadOnlyList<string> Good, IReadOnlyList<string> Pictures)
{
    /// <summary>What is wrong is told here, where the owner of the resource reads it. A model goes whole or not at all: half a shape is of no use.</summary>
    public static ModelsToSend Of(ParsedResourceManifest m, string directory, Action<string> warn)
    {
        var good = new List<string>();
        var pictures = new List<string>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (string path in m.Models)
        {
            if (Why(path, out string picture) is { } why) { warn($"{path}: {why}. It is not sent"); continue; }
            good.Add(path);
            if (picture.Length > 0 && !pictures.Contains(picture, StringComparer.OrdinalIgnoreCase)) pictures.Add(picture);
        }
        return new(good, pictures);

        string? Why(string path, out string picture)
        {
            picture = "";
            string name = ModelFile.NameOf(path);
            if (name.Length == 0) return "a model is called as its file, and that name has letters, numbers and _";
            if (good.Count == ModelFile.MostOfResource) return $"a resource has up to {ModelFile.MostOfResource} models";
            if (ManifestParser.SafePath(directory, path) is not { } full) return "not found";
            if (new FileInfo(full).Length > ModelFile.MostBytes) return $"it is over {ModelFile.MostBytes >> 20} MB";
            ModelFile.Found found = ModelFile.Check(File.ReadAllBytes(full));
            foreach (MapFile.Wrong w in found.Wrong) warn($"{path}: {w}");
            if (!found.Good) return "it has something wrong";
            if (!names.Add(name)) return $"there is already another model called '{name}'";
            if (found.Picture.Length > 0) picture = ModelFile.BesideOf(path, found.Picture);
            return null;
        }
    }
}
