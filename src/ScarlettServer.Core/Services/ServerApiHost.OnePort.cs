using System.Net;

namespace ScarlettServer.Services;

/// <summary>Who comes by the port of the game, inside a passage. For the web server they are all this same computer. See /oneport.</summary>
public sealed partial class ServerApiHost
{
    private static readonly IPEndPoint Nobody = new(IPAddress.Loopback, 0);

    public string OnePortStatus => UdpRelay?.Passage is { } p ? p.Status : "the server is stopped";

    /// <summary>The address of the player, and not the one of the passage: bans, limits and logs are about people.</summary>
    private IPEndPoint WhoAsks(HttpListenerContext ctx)
    {
        IPEndPoint who = UdpRelay?.Passage?.WhoIs(ctx.Request.RemoteEndPoint) ?? ctx.Request.RemoteEndPoint ?? Nobody;
        return Hosted is null ? who : new IPEndPoint(Hosted.Veil(who.Address), who.Port);
    }

    private bool CameByThePortOfTheGame(HttpListenerContext ctx) => UdpRelay?.Passage?.WhoIs(ctx.Request.RemoteEndPoint) is not null;
}
