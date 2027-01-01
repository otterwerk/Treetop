using System.Diagnostics;
using System.IO.Pipes;
using Avalonia;
using Treetop.Core;

namespace Treetop;

internal static class Program
{
    /// <summary>TREETOP_DATA points the app at another folder, for trying things out.</summary>
    public static string DataFolder { get; } = Environment.GetEnvironmentVariable("TREETOP_DATA") is { Length: > 0 } folder
        ? folder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Treetop");

    private const string PipeName = "Treetop.Show";

    /// <summary>The version typed into the Release workflow, which hands it to the build.</summary>
    public static Version Version { get; } = typeof(Program).Assembly.GetName().Version ?? new();

    [STAThread]
    public static int Main(string[] args)
    {
        if (Processes.Helper(args))
            return 0;
        if (args is ["--admin", var channel, var parent] && int.TryParse(parent, out var asked) && OperatingSystem.IsWindows())
            return Admin.RunHelper(channel, asked, new Processes(Environment.ProcessPath!));
        // Started by the installer: on its own, because the installer waits for this process to end.
        if (args.Contains("--installed"))
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true });
            return 0;
        }
        // Two of them would download into the same folders.
        Directory.CreateDirectory(DataFolder);
        FileStream only;
        try
        {
            only = new(Path.Combine(DataFolder, "running.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            // It runs already: show that window instead.
            ShowTheOther();
            return 0;
        }
        using var held = only;
#pragma warning disable AVALONIA_X11_CSD // The title bar needs it on Linux, where the app is only tried out.
        return AppBuilder.Configure<App>().UsePlatformDetect().With(new X11PlatformOptions { EnableDrawnDecorations = true }).StartWithClassicDesktopLifetime(args);
#pragma warning restore AVALONIA_X11_CSD
    }

    private static void ShowTheOther()
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(2000);
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
        {
            // Then there is nothing to show.
        }
    }

    /// <summary>Calls <paramref name="show"/> whenever the app is started a second time.</summary>
    public static async Task ListenForSecondStart(Action show)
    {
        while (true)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync();
                show();
            }
            catch (IOException)
            {
                await Task.Delay(5000);
            }
        }
    }
}
