using Avalonia;

namespace Treetop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args) =>
#pragma warning disable AVALONIA_X11_CSD // The title bar needs it on Linux, where the app is only tried out.
        AppBuilder.Configure<App>().UsePlatformDetect().With(new X11PlatformOptions { EnableDrawnDecorations = true }).StartWithClassicDesktopLifetime(args);
#pragma warning restore AVALONIA_X11_CSD
}
