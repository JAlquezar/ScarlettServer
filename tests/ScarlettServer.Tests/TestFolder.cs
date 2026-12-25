using System.IO;
using Xunit;

namespace ScarlettServer.Tests;

internal static class TestFolder
{
    /// <summary>
    /// Deletes the folder of a test. A server that has just stopped may still be writing its last line of log, and Windows does
    /// not delete an open file: it waits for it up to two seconds. If the file is still open after that, the test fails.
    /// </summary>
    public static void Delete(string path)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 40)
            {
                Thread.Sleep(50);
            }
        }
    }
}

public sealed class TestFolderTests
{
    [Fact]
    public async Task Delete_WaitsForAFileThatIsStillOpen()
    {
        string folder = Path.Combine(Path.GetTempPath(), "scarlett-folder-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        FileStream open = File.Open(Path.Combine(folder, "server.log"), FileMode.Create, FileAccess.Write, FileShare.Read);
        Task closes = Task.Run(async () => { await Task.Delay(300); await open.DisposeAsync(); });

        TestFolder.Delete(folder);

        await closes;
        Assert.False(Directory.Exists(folder));
    }
}
