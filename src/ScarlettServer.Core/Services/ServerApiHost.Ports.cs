using System.Text.Json;
using ScarlettServer.Services.Ports;

namespace ScarlettServer.Services;

/// <summary>Whether people from the Internet can enter: the router, that is asked to open the ports, and the hub, that tries them from outside. See /ports.</summary>
public sealed partial class ServerApiHost
{
    private volatile OutsideView? _outside;
    private DateTimeOffset _routerChangedUtc;
    private PortVerdictKind? _toldVerdict;

    public PortKeeper Ports { get; } = new();

    public PortVerdict PortVerdict => PortVerdict.Of(Ports.Report, _outside, BoundPrefix.Contains("localhost", StringComparison.Ordinal), _config.InfoPort, _config.RelayPort, onePort: ByOnePort);

    /// <summary>What to do about the ports, and with what people enter until then.</summary>
    public string PortAdvice => PortVerdict is var v && v.IsBad && InviteState == Meet.InviteState.Ready && _invite is { Outside: not null, OtherPortForEach: false } ? $"{v.Advice} {I18n.F("str.invite.meanwhile", InviteText)}" : v.Advice;

    private bool ByOnePort => _config.OnePort && !string.Equals(_config.TransportMode, "external-relay", StringComparison.OrdinalIgnoreCase);

    /// <summary>The key with which the hub asks at the port of the game. Another program in that port would not understand the question.</summary>
    private string ProbeKeyHex => UdpRelay is { } relay && !string.Equals(_config.TransportMode, "external-relay", StringComparison.OrdinalIgnoreCase) ? Convert.ToHexString(relay.ProbeKey).ToLowerInvariant() : "";

    private void StartPorts()
    {
        (_outside, _toldVerdict, _routerChangedUtc) = (null, null, DateTimeOffset.UtcNow);
        Ports.Changed -= RouterChanged;
        Ports.Changed += RouterChanged;
        ApplyOpenPorts();
    }

    /// <summary>After /ports on or off.</summary>
    public void ApplyOpenPorts()
    {
        if (_config.OpenPorts && IsRunning) Ports.Start(_config.InfoPort, _config.RelayPort, $"Scarlett {new string([.. _config.ServerId.Where(char.IsAsciiLetterOrDigit).Take(24)])}");
        else _ = Ports.StopAsync();
    }

    private void RouterChanged(RouterReport report)
    {
        // What was seen from outside before the router changed is not true any more.
        (_outside, _routerChangedUtc) = (null, DateTimeOffset.UtcNow);
        if (report.State == RouterState.Open) EmitLog("INFO", "ports", I18n.F("str.ports.opened", $"TCP {_config.InfoPort}, UDP {_config.RelayPort}", $"{report.Router}", $"{report.Local}"));
        TellPorts();
    }

    /// <summary>What the hub answers to the notice of each half a minute.</summary>
    private void OutsideSaid(JsonElement answer)
    {
        if (!answer.TryGetProperty("portsCheckedSecondsAgo", out JsonElement ago) || ago.ValueKind != JsonValueKind.Number) return;  // not tried yet, or a hub from before
        bool? Read(string name) => answer.TryGetProperty(name, out JsonElement e) && e.ValueKind is JsonValueKind.True or JsonValueKind.False ? e.GetBoolean() : null;
        string Word(string name) => answer.TryGetProperty(name, out JsonElement e) && e.ValueKind == JsonValueKind.String ? e.GetString()! : "";
        SeenFromOutside(new(Read("httpReachable"), Read("udpReachable"), Word("seenAs"), Word("note"), DateTimeOffset.UtcNow.AddSeconds(-Math.Clamp(ago.GetDouble(), 0, 86400))));
    }

    private void SeenFromOutside(OutsideView view)
    {
        if (view.AtUtc < _routerChangedUtc) return;
        _outside = view;
        TellPorts();
    }

    /// <summary>Once for each thing that there is to say.</summary>
    private void TellPorts()
    {
        PortVerdict verdict = PortVerdict;
        if (verdict.Kind == PortVerdictKind.Looking || verdict.Kind == _toldVerdict) return;
        _toldVerdict = verdict.Kind;
        // Who plays with the people of the house does not need it.
        string level = verdict.IsBad && _config.Visibility.Equals("public", StringComparison.OrdinalIgnoreCase) ? "WARN" : "INFO";
        EmitLog(level, "ports", verdict.Title);
        if (!verdict.IsGood) EmitLog(level, "ports", PortAdvice);
        StateChanged?.Invoke();
    }

    /// <summary>Asks the hub to try the ports now. It tries them at the address from which this comes, and at no other.</summary>
    public async Task<PortVerdict> CheckPortsAsync(CancellationToken ct)
    {
        string hub = await MasterBackendClient.ResolveEffectiveBackendUrlAsync(_config.MasterServerUrl, ct);
        BackendPortProbeResult r = await MasterBackendClient.CheckPortsViaBackendAsync(hub, HubIntegration.BuildPortCheck(_config, ProbeKeyHex), ct);
        bool blind = r.Note is OutsideWhy.NoIpv4 or OutsideWhy.SameHouse or OutsideWhy.Inside;
        _outside = new(r.HttpReachable || !blind ? r.HttpReachable : null, r.UdpReachable, r.SeenAs ?? "", r.Note ?? "", DateTimeOffset.UtcNow);
        _toldVerdict = null;
        TellPorts();
        return PortVerdict;
    }
}
