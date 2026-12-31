using Avalonia;
using Treetop.Core;

namespace Treetop;

internal static class Program
{
    /// <summary>TREETOP_DATA points the app at another folder, for trying things out.</summary>
    public static string DataFolder { get; } = Environment.GetEnvironmentVariable("TREETOP_DATA") is { Length: > 0 } folder
        ? folder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Treetop");

    [STAThread]
    public static int Main(string[] args)
    {
        if (Processes.Helper(args))
            return 0;
#pragma warning disable AVALONIA_X11_CSD // The title bar needs it on Linux, where the app is only tried out.
        return AppBuilder.Configure<App>().UsePlatformDetect().With(new X11PlatformOptions { EnableDrawnDecorations = true }).StartWithClassicDesktopLifetime(args);
#pragma warning restore AVALONIA_X11_CSD
    }
}
