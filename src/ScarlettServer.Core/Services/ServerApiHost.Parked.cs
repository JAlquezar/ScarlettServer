using System.IO;
using ScarlettServer.Services.Net;

namespace ScarlettServer.Services;

/// <summary>The cars that players leave are written down now and then, and when the server closes, and put back when it starts. See /keepcars.</summary>
public sealed partial class ServerApiHost
{
    private static readonly TimeSpan ParkedEvery = TimeSpan.FromMinutes(1);
    private readonly object _parkedGate = new();
    private readonly string _parkedPath;
    private ScarlettUdpRelay? _parkedRead;
    private int _parkedWritten;

    /// <summary>With the cars of the players off in the registry nothing is read nor written: what the file says waits.</summary>
    private void TendParkedCars()
    {
        lock (_parkedGate)
        {
            if (UdpRelay is not { } relay || relay.Entities.Mode == EntityAuthorityMode.Off) return;
            if (!ReferenceEquals(_parkedRead, relay))
            {
                if (_config.KeepCarsMinutes == 0) return;
                _parkedRead = relay;
                int back = relay.Park(DataFile.Read<List<ParkedCar>>(_parkedPath) ?? []);
                if (back > 0) EmitLog("INFO", "cars", $"{back} cars that players left are where they were. /keepcars off turns it off");
                return;
            }
            List<ParkedCar> now = relay.ParkedCars();
            var print = new HashCode();
            foreach (ParkedCar c in now)
            {
                print.Add((c.Model, Math.Round(c.X, 1), Math.Round(c.Y, 1), Math.Round(c.Z, 1), Math.Round(c.Yaw, 2), c.Health, c.LastDriver, c.Look.Length));
                print.Add((c.State?.Seq, c.State?.Fuel, c.State?.Flags, c.Shape.Length));
            }
            int seen = print.ToHashCode();
            if (seen == _parkedWritten) return;
            try { DataFile.Write(_parkedPath, now); _parkedWritten = seen; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { EmitLog("WARN", "cars", $"the cars that players left could not be written down: {ex.Message}"); }
        }
    }

    private async Task ParkedCarsLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(ParkedEvery, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            try { TendParkedCars(); }
            catch (Exception ex) { EmitLog("WARN", "cars", $"{ex.GetType().Name}: {ex.Message}"); }
        }
    }
}
