namespace ScarlettServer.Services.Scripting;

/// <summary>Things that happen to the server, told to the resources with the names that they already listen to.</summary>
public sealed partial class ScriptWorld
{
    /// <param name="facts">Texts and whole numbers.</param>
    public void Happened(string name, Dictionary<string, object> facts) => Post(() =>
    {
        MpWriter w = new MpWriter().Array(1).Map(facts.Count);
        foreach ((string key, object value) in facts)
        {
            w.Text(key);
            if (value is long number) w.Int(number); else w.Text(value.ToString());
        }
        Emit(name, w.ToArray());
    });
}
