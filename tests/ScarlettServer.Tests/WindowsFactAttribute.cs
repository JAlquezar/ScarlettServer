using Xunit;

namespace ScarlettServer.Tests;

/// <summary>A test of something that only Windows does. In Linux it says that it was skipped, and why.</summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute(string why)
    {
        if (!OperatingSystem.IsWindows()) Skip = why;
    }
}
