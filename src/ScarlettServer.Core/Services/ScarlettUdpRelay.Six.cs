using System.Net;
using System.Net.Sockets;

namespace ScarlettServer.Services;

/// <summary>
/// The port of the game by IPv6, beside the one of always and with the same number. By it come the players of a launcher: with a code, when one of the two
/// has no address of IPv4 of its own, or with the address of IPv6 written by hand. What comes by IPv4 does not notice it.
/// </summary>
public sealed partial class ScarlettUdpRelay
{
    private readonly SemaphoreSlim _turn = new(1, 1);
    private volatile UdpClient? _six;

    /// <summary>Whether this system has IPv6 and the port was free there too.</summary>
    public bool HasSix => _six is not null;

    private void OpenSix(int port)
    {
        if (!Socket.OSSupportsIPv6) return;
        var six = new UdpClient(AddressFamily.InterNetworkV6);
        try
        {
            six.Client.DualMode = false;
            six.Client.Bind(new IPEndPoint(IPAddress.IPv6Any, port));
            Prepare(six.Client);
            _six = six;
        }
        catch (SocketException) { six.Dispose(); }  // it is played by IPv4, as always
    }

    private void CloseSix()
    {
        _six?.Dispose();
        _six = null;
    }

    private UdpClient By(UdpClient usual, IPEndPoint to) => to.AddressFamily == AddressFamily.InterNetworkV6 && _six is { } six ? six : usual;

    private static void Prepare(Socket socket)
    {
        socket.ReceiveBufferSize = SocketBufferBytes; // the system default holds a few milliseconds of a full server
        socket.SendBufferSize = SocketBufferBytes;
        // Without this, a player who closes the game makes the next read fail in Windows.
        if (OperatingSystem.IsWindows()) socket.IOControl((IOControlCode)(-1744830452), new byte[4], null);
    }
}
