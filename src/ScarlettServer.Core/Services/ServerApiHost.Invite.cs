using System.Net;
using System.Net.Http;
using ScarlettServer.Services.Meet;
using ScarlettServer.Services.Ports;

namespace ScarlettServer.Services;

/// <summary>The code with which friends enter without the address and without opening ports. See /invite and <see cref="InviteKeeper"/>.</summary>
public sealed partial class ServerApiHost
{
    private static readonly HttpClient MeetHttp = new(Ipv6.Handler()) { Timeout = TimeSpan.FromSeconds(60) };
    private InviteKeeper? _invite;
    private InviteState? _toldInvite;

    /// <summary>Always the same one, because it comes from the key of the server.</summary>
    public string InviteText => _config.InviteCode ? InviteCode.Of(HubIntegration.ServerPublicKeyHex) : "";
    public InviteState InviteState => _invite?.State ?? InviteState.Off;

    /// <summary>One line: whether the code works now, and if not, why.</summary>
    public string InviteAdvice => !_config.InviteCode ? I18n.T("str.invite.off") : !IsRunning ? I18n.T("str.invite.stopped") : InviteState switch
    {
        InviteState.Ready when _invite is { Outside: null } => I18n.T("str.invite.blind"),
        InviteState.Ready when _invite is { OtherPortForEach: true } => I18n.F("str.invite.hard", _config.RelayPort),
        InviteState.Ready => I18n.T("str.invite.ready"),
        InviteState.NoHub => I18n.T("str.invite.nohub"),
        InviteState.NotAlone => I18n.T("str.invite.notalone"),
        InviteState.Off => I18n.T("str.invite.off"),
        _ => I18n.T("str.invite.starting"),
    };

    /// <summary>When the server starts, and after /invite on or off. Only the programs use the network: a test that does not give <see cref="PortKeeper.Ways"/> asks nobody.</summary>
    public void ApplyInvite()
    {
        _invite?.Dispose();
        (_invite, _toldInvite) = (null, null);
        if (!_config.InviteCode || !IsRunning || Ports.Ways is not { } ways || string.Equals(_config.TransportMode, "external-relay", StringComparison.OrdinalIgnoreCase)) return;
        var keeper = new InviteKeeper(new InviteSide
        {
            ServerKeyHex = HubIntegration.ServerPublicKeyHex,
            Sign = HubIntegration.Sign,
            Name = () => _config.ServerName,
            Hub = ct => MasterBackendClient.ResolveEffectiveBackendUrlAsync(_config.MasterServerUrl, ct),
            Http = MeetHttp,
            Port = _config.RelayPort,
            Inside = () => [.. ways().Select(w => w.Local)],
            Six = () => UdpRelay is { HasSix: true } ? Ipv6.OfThisComputer() : null,
            AskOutside = (server, ct) => UdpRelay?.AskOutsideAsync(server, ct) ?? Task.FromResult<IPEndPoint?>(null),
            OpenTo = to => UdpRelay?.SendOpener(to),
            Stun = [.. _config.StunServers.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)],
        });
        keeper.Changed += state => TellInvite(keeper, state);
        _invite = keeper;
    }

    private void TellInvite(InviteKeeper keeper, InviteState state)
    {
        if (_invite != keeper || state is InviteState.Starting or InviteState.Off) return;
        if (_toldInvite != state && (state == InviteState.Ready || _toldInvite is not null || state == InviteState.NotAlone))
            EmitLog(state == InviteState.Ready ? "INFO" : "WARN", "invite", $"{InviteText} | {InviteAdvice}");
        _toldInvite = state;
        StateChanged?.Invoke();
    }
}
