using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>Writes down what one player does, for a bot that does it again later. Almost always there is nobody to write down.</summary>
public sealed partial class ScarlettUdpRelay
{
    private volatile BotRouteRecorder? _route;

    public BotRouteRecorder? Route => _route;
    /// <summary>It holds no more, or its player left.</summary>
    public event Action<BotRouteRecorder>? RouteEnded;

    public void BeginRoute(string name, string playerId) => _route = new BotRouteRecorder(name, playerId)
    {
        ModelOf = id => _entities.TryGet(id, out EntityView car) ? car.ModelHash : 0,
        StateOf = VehicleStateOf,
        Look = _looks.Of(playerId),
    };

    /// <summary>Null when nothing was being recorded.</summary>
    public BotRouteRecorder? EndRoute() => Interlocked.Exchange(ref _route, null);

    private void HearForRoute(string playerId, Snet2Tlv tlv, long nowMs)
    {
        if (_route is not { } route || !string.Equals(route.PlayerId, playerId, StringComparison.OrdinalIgnoreCase)) return;
        route.Hear(tlv, nowMs);
        if (route.Full) CloseRoute(route);
    }

    private void CloseRoute(BotRouteRecorder route)
    {
        if (Interlocked.CompareExchange(ref _route, null, route) == route) RouteEnded?.Invoke(route);
    }
}
