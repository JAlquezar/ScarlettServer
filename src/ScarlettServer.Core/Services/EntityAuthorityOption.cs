using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>Text form of the EntityAuthority option, shared by the configuration file and the console.</summary>
public static class EntityAuthorityOption
{
    public const string Off = "off";
    public const string All = "all";
    public const string Usage = "off | vehicles | traffic | all";

    public static bool TryParse(string? text, out EntityAuthorityMode mode)
    {
        EntityAuthorityMode? found = (text ?? "").Trim().ToLowerInvariant() switch
        {
            Off => EntityAuthorityMode.Off,
            "vehicles" => EntityAuthorityMode.Vehicles,
            "traffic" => EntityAuthorityMode.Traffic,
            All => EntityAuthorityMode.All,
            _ => null,
        };
        mode = found ?? EntityAuthorityMode.Off;
        return found is not null;
    }

    /// <summary>Anything unknown in the file means off.</summary>
    public static string Normalize(string? text) => Format(TryParse(text, out EntityAuthorityMode mode) ? mode : EntityAuthorityMode.Off);

    public static string Format(EntityAuthorityMode mode) => mode.ToString().ToLowerInvariant();
}
