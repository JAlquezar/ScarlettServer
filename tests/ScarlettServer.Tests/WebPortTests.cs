using System.Net;
using System.Net.Sockets;
using ScarlettServer.Services;
using Xunit;

namespace ScarlettServer.Tests;

public sealed class WebPortTests
{
    /// <summary>Somebody who asks without rest while the server starts. In Linux, .NET alone fails here several times a second.</summary>
    [Fact]
    public async Task ItOpens_AlthoughSomebodyIsAlreadyAsking()
    {
        const int first = 14500, many = 400;
        int port = first, opened = 0;
        using var stop = new CancellationTokenSource();
        Task[] asking = [.. Enumerable.Range(0, 3).Select(_ => Task.Factory.StartNew(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                using var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                try { s.Connect(IPAddress.Loopback, Volatile.Read(ref port)); }
                catch (SocketException) { /* closed for now */ }
            }
        }, TaskCreationOptions.LongRunning))];
        try
        {
            for (DateTime end = DateTime.UtcNow.AddSeconds(OperatingSystem.IsLinux() ? 3 : 0.3); DateTime.UtcNow < end; opened++)
            {
                Volatile.Write(ref port, first + opened % many);
                WebPort.Open($"http://localhost:{port}/").Close();
            }
        }
        finally { await stop.CancelAsync(); await Task.WhenAll(asking); }
        Assert.True(opened > 0);
    }

    [Fact]
    public void APortThatIsTaken_SaysSo()
    {
        using HttpListener one = WebPort.Open("http://localhost:14499/");
        Assert.Throws<HttpListenerException>(() => WebPort.Open("http://localhost:14499/"));
    }
}
