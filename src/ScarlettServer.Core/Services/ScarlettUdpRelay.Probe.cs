using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using ScarlettServer.Services.Ports;

namespace ScarlettServer.Services;

/// <summary>The hub asks at the port of the game whether somebody is there. See <see cref="UdpProbe"/>.</summary>
public sealed partial class ScarlettUdpRelay
{
    private const int MostProbesEachSecond = 20;
    private DateTimeOffset _probeWindowStartUtc = DateTimeOffset.UtcNow;
    private int _probesInWindow;
    private long _probesAnswered;

    /// <summary>Only the hub gets it, and it is another one in each run.</summary>
    public byte[] ProbeKey { get; } = RandomNumberGenerator.GetBytes(UdpProbe.KeyLength);
    public long ProbesAnswered => Interlocked.Read(ref _probesAnswered);

    private async Task AnswerProbeAsync(UdpClient udp, IPEndPoint remote, byte[] data, CancellationToken ct)
    {
        if (UdpProbe.AnswerTo(data, ProbeKey) is not { } answer || !ConsumeWindowQuota(ref _probeWindowStartUtc, ref _probesInWindow, DateTimeOffset.UtcNow, MostProbesEachSecond)) return;
        Interlocked.Increment(ref _probesAnswered);
        await SendPacketSafeAsync(udp, remote, answer, ct);
    }
}
