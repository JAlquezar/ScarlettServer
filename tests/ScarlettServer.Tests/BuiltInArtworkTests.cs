using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Xunit;

namespace ScarlettServer.Tests;

/// <summary>The picture inside the program: a wrong name only shows when the window opens.</summary>
public sealed class BuiltInArtworkTests
{
    [Fact]
    public void TheBackdropLoadsFromTheProgram()
    {
        using Stream file = Application.GetResourceStream(new Uri("/ScarlettServer;component/assets/backdrop.jpg", UriKind.Relative)).Stream;
        BitmapFrame picture = BitmapDecoder.Create(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];

        Assert.Equal((2400, 1350), (picture.PixelWidth, picture.PixelHeight));
    }
}
