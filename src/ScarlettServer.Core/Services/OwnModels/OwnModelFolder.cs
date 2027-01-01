using System.Text;
using ScarlettServer.Services.Scripting;

namespace ScarlettServer.Services.OwnModels;

/// <summary>
/// The resource where /model add leaves what it makes. It is a resource as any other: its owner can copy it, or move a model to another one.
/// </summary>
public static class OwnModelFolder
{
    public const string Resource = "my-models", Folder = "models", Ending = ".model";

    private const string Manifest = """
        fx_version 'cerulean'
        game 'gta6'
        -- Made by /model add. Each file of the folder models is a model: its name is the one of the file.
        scarlett_models { 'models/*.model' }

        """;

    /// <summary>Writes a model and its picture. What there was with that name goes.</summary>
    /// <returns>Where the model is.</returns>
    public static string Save(string resources, ConvertedModel model)
    {
        string home = Path.Combine(resources, Resource), folder = Path.Combine(home, Folder), file = Path.Combine(folder, model.Name + Ending), picture = Path.Combine(folder, model.Name + ".png");
        string[] others = [.. Names(resources).Where(n => n != model.Name)];
        if (others.Length >= ModelFile.MostOfResource) throw new ModelException("full", ModelFile.MostOfResource, Resource);
        Directory.CreateDirectory(folder);
        string manifest = Path.Combine(home, "fxmanifest.lua");
        if (!File.Exists(manifest)) File.WriteAllText(manifest, Manifest.ReplaceLineEndings("\n"), new UTF8Encoding(false));
        // The picture first: a resource that starts in between finds it.
        if (model.Picture is not null) File.WriteAllBytes(picture, model.Picture);
        File.WriteAllBytes(file, model.Text);
        if (model.Picture is null) File.Delete(picture);
        return file;
    }

    public static bool Remove(string resources, string name)
    {
        if (!Names(resources).Contains(name)) return false;
        string folder = Path.Combine(resources, Resource, Folder);
        File.Delete(Path.Combine(folder, name + Ending));
        File.Delete(Path.Combine(folder, name + ".png"));
        return true;
    }

    public static IReadOnlyList<string> Names(string resources)
    {
        string folder = Path.Combine(resources, Resource, Folder);
        return !Directory.Exists(folder) ? [] : [.. Directory.EnumerateFiles(folder, "*" + Ending).Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.Ordinal)];
    }
}
