using System.Net;

namespace ScarlettServer.Services;

/// <summary>Opens the port of the web.</summary>
public static class WebPort
{
    private const int Tries = 50;

    /// <summary>
    /// In Linux, .NET starts to accept before its own list of connections exists: if somebody connects in that instant, Start fails with an
    /// ArgumentNullException and the server did not open. It happens when a launcher, or the node of a host, is asking while the server starts.
    /// The port stays taken by what was left half made, so that goes first, and then it is opened again.
    /// </summary>
    public static HttpListener Open(string prefix)
    {
        for (int left = Tries; ; left--)
        {
            var listener = new HttpListener();
            try
            {
                listener.Prefixes.Add(prefix);
                listener.Start();
                return listener;
            }
            catch (ArgumentNullException) when (left > 0)
            {
                listener.Close();
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            catch
            {
                listener.Close();
                throw;
            }
        }
    }
}
