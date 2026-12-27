namespace ScarlettServer.Services.Resources;

/// <summary>The resources that the owner stopped, "phone,notes": they stay so the next time. The ones that a script stops are not here.</summary>
public static class StoppedResources
{
    public static bool Has(string setting, string id) => Names(setting).Contains(id);

    public static string With(string setting, string id, bool stopped)
    {
        HashSet<string> names = Names(setting);
        if (stopped) names.Add(id); else names.Remove(id);
        return string.Join(',', names.Order(StringComparer.OrdinalIgnoreCase));
    }

    private static HashSet<string> Names(string setting) =>
        new(setting.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), StringComparer.OrdinalIgnoreCase);
}
