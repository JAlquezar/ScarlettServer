namespace ScarlettServer.Services.Restart;

/// <summary>Closes the server and opens it again in the same program. Nobody is watching: if a port is still taken it tries again.</summary>
public static class RestartSteps
{
    /// <summary>What a program that is started again by another one answers when it ends to restart. systemd and Docker take it as a reason to open it.</summary>
    public const int ExitCode = 75;

    public static async Task<bool> RunAsync(Action stop, Action start, Action<string> say, TimeSpan between, int tries = 5)
    {
        for (int i = 1; ; i++)
        {
            stop();
            try
            {
                start();
                return true;
            }
            catch (Exception ex)
            {
                say($"[restart] it did not open (try {i} of {tries}): {ex.Message}");
            }
            if (i >= tries) { stop(); return false; }  // half of it may have opened
            await Task.Delay(between);
        }
    }
}
