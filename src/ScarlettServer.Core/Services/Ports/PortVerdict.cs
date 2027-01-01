using System.Net;

namespace ScarlettServer.Services.Ports;

/// <summary>What the hub saw from outside. Null is that it was not tried, and <paramref name="Why"/> is one of the words of <see cref="OutsideWhy"/>.</summary>
public sealed record OutsideView(bool? Tcp, bool? Udp, string SeenAs, string Why, DateTimeOffset AtUtc);

/// <summary>Why the hub could not try everything, as it writes it.</summary>
public static class OutsideWhy
{
    /// <summary>The notice came by IPv6, and the game is played by IPv4.</summary>
    public const string NoIpv4 = "no-ipv4";
    /// <summary>The owner gives another address, as the one of a tunnel. The UDP is only tried where the notice came from.</summary>
    public const string OtherAddress = "other-address";
    /// <summary>The hub goes out to the Internet by the same router, and most of them do not turn back.</summary>
    public const string SameHouse = "same-house";
    /// <summary>The notice came from inside the network of the hub: it says nothing about the Internet.</summary>
    public const string Inside = "inside";
    /// <summary>At that port there is another server.</summary>
    public const string AnotherServer = "another-server";
}

public enum PortVerdictKind
{
    Looking, Good, ByOtherAddress, Untested, SameHouse, NotOpened,
    OnlyHere, AnotherServer, Taken, Provider, DoubleRouter, OtherWay, OnlyIpv6, Firewall, RouterClosed,
}

/// <summary>Whether people can enter from the Internet, what stops them, and what the owner has to do. The words are <c>str.ports.(kind)</c> and <c>str.ports.(kind).do</c>.</summary>
/// <param name="Ports">The ones that fail, or both.</param>
public sealed record PortVerdict(PortVerdictKind Kind, string Ports, RouterReport Router, OutsideView? Outside)
{
    public bool IsGood => Kind is PortVerdictKind.Good or PortVerdictKind.ByOtherAddress;
    /// <summary>It is known that nobody enters. The others may be all right.</summary>
    public bool IsBad => Kind >= PortVerdictKind.OnlyHere;

    public string Title => I18n.F($"str.ports.{Key}", Words);
    public string Advice => I18n.F($"str.ports.{Key}.do", Words).TrimEnd();

    private string Key => Kind.ToString().ToLowerInvariant();
    /// <summary>The address of the owner in the Internet is not among them: this goes to the log, and the log is shared.</summary>
    private object[] Words => [Ports, Router.Local?.ToString() ?? "?", Router.Router?.ToString() ?? "?", Router.Detail, Router.OutsideKind == AddressKind.Home ? $"{Router.Outside}" : "?"];

    /// <param name="onlyHere">Windows did not let the server listen to other PCs.</param>
    /// <param name="onePort">People enter by the port of the game too, so whether the other one is open does not matter. See /oneport.</param>
    public static PortVerdict Of(RouterReport router, OutsideView? outside, bool onlyHere, int tcp, int udp, bool onePort = false)
    {
        string both = $"TCP {tcp}, UDP {udp}";
        if (onePort && (onlyHere || outside?.Tcp != true))
        {
            (both, onlyHere) = ($"UDP {udp}", false);
            outside = outside is null ? null : outside with { Tcp = outside.Udp == true ? true : null };
        }
        PortVerdict Say(PortVerdictKind kind, string? ports = null) => new(kind, ports ?? both, router, outside);

        string why = outside?.Why ?? "";
        bool told = outside is not null && why != OutsideWhy.Inside;
        if (told && outside is { Tcp: true, Udp: true }) return Say(PortVerdictKind.Good);
        if (onlyHere && !(told && outside!.Tcp == true)) return Say(PortVerdictKind.OnlyHere);
        if (router.State == RouterState.Looking) return Say(PortVerdictKind.Looking);
        if (told && outside!.Tcp == true && why == OutsideWhy.OtherAddress) return Say(PortVerdictKind.ByOtherAddress);
        if (router.State == RouterState.Taken) return Say(PortVerdictKind.Taken);
        if (why == OutsideWhy.AnotherServer) return Say(PortVerdictKind.AnotherServer);
        if (router.OutsideKind == AddressKind.Provider) return Say(PortVerdictKind.Provider);
        if (router.OutsideKind == AddressKind.Home) return Say(PortVerdictKind.DoubleRouter);

        bool opened = router.State is RouterState.Open or RouterState.NotNeeded;
        if (!told || outside is not ({ Tcp: false } or { Udp: false }))
        {
            if (why == OutsideWhy.NoIpv4) return Say(PortVerdictKind.OnlyIpv6);
            if (!opened && router.State != RouterState.Off) return Say(PortVerdictKind.NotOpened);
            return Say(why is OutsideWhy.SameHouse or OutsideWhy.Inside ? PortVerdictKind.SameHouse : PortVerdictKind.Untested);
        }
        string closed = outside is { Tcp: false, Udp: false } ? both : outside.Tcp == false ? $"TCP {tcp}" : $"UDP {udp}";
        bool anotherWay = why == OutsideWhy.OtherAddress || (router.Outside is { } own && IPAddress.TryParse(outside.SeenAs, out IPAddress? seen) && NetworkWay.KindOf(seen) == AddressKind.Public && !seen.Equals(own));
        if (anotherWay) return Say(PortVerdictKind.OtherWay, closed);
        return Say(opened ? PortVerdictKind.Firewall : PortVerdictKind.RouterClosed, closed);
    }
}
