using System.Diagnostics;
using System.IO;
using System.Text;

namespace ScarlettServer.Services;

/// <summary>
/// Manages the external <c>menyoo-relay.exe</c> UDP process on the host machine.
/// </summary>
public sealed class RelayProcess : IDisposable
{
    private readonly object _gate = new();
    private Process? _process;

    public event Action<string>? Line;
    public event Action<int?>? Exited;

    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                try { return _process is { HasExited: false }; }
                catch { return false; }
            }
        }
    }

    public void Start(string relayExe, int port)
    {
        lock (_gate)
        {
            if (_process is { HasExited: false })
                return;

            if (!File.Exists(relayExe))
                throw new FileNotFoundException("No se encontró menyoo-relay.exe.", relayExe);

            var info = new ProcessStartInfo(relayExe)
            {
                WorkingDirectory = Path.GetDirectoryName(relayExe) ?? AppContext.BaseDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            info.ArgumentList.Add("--bind");
            info.ArgumentList.Add($"0.0.0.0:{port}");

            var proc = new Process { StartInfo = info, EnableRaisingEvents = true };
            proc.OutputDataReceived += (_, e) => { if (!string.IsNullOrEmpty(e.Data)) Line?.Invoke(e.Data); };
            proc.ErrorDataReceived += (_, e) => { if (!string.IsNullOrEmpty(e.Data)) Line?.Invoke(e.Data); };
            proc.Exited += (_, _) =>
            {
                int? code = null;
                try { code = proc.ExitCode; } catch { /* exited */ }
                lock (_gate) { if (ReferenceEquals(_process, proc)) _process = null; }
                proc.Dispose();
                Exited?.Invoke(code);
            };

            if (!proc.Start())
            {
                proc.Dispose();
                throw new InvalidOperationException("No se pudo iniciar menyoo-relay.exe.");
            }

            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            _process = proc;
        }
    }

    public void Stop()
    {
        Process? target;
        lock (_gate) { target = _process; }
        try
        {
            if (target is { HasExited: false })
                target.Kill(entireProcessTree: true);
        }
        catch (Exception ex)
        {
            Line?.Invoke($"[server] relay stop failed: {ex.Message}");
        }
    }

    public void Dispose()
    {
        Stop();
        lock (_gate) { _process?.Dispose(); _process = null; }
    }
}
