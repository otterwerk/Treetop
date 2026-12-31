using System.ComponentModel;
using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Treetop.Core;

/// <summary>A started program, enough to find it again, also after Treetop was closed.</summary>
public sealed class Started
{
    public string Step { get; set; } = "";
    public int Id { get; set; }
    public string Process { get; set; } = "";
    public Shows Shows { get; set; }
    public bool AsAdmin { get; set; }
}

/// <summary>The programs of the computer. The tests have their own.</summary>
public interface IProcesses
{
    Started Start(Step step, string path);
    bool Alive(Started program);
    /// <summary>Asks it to end: Ctrl+C in a command line, closing a window. <paramref name="hard"/> just ends it.</summary>
    Task Stop(Started program, bool hard);
    Task<bool> PortOpen(int port);
    /// <summary>Makes the changes as administrator. Windows asks first.</summary>
    Task ApplyAsAdmin(IReadOnlyList<Change> changes);
}

/// <param name="helper">Treetop's own exe. It is started once more for what needs a process of its own.</param>
public sealed partial class Processes(string helper) : IProcesses
{
    public Started Start(Step step, string path)
    {
        // Through the shell, so a command line program gets a window of its own.
        var info = new ProcessStartInfo(path, step.Arguments) { UseShellExecute = OperatingSystem.IsWindows(), WorkingDirectory = Path.GetDirectoryName(path) };
        if (step.AsAdmin && OperatingSystem.IsWindows())
            info.Verb = "runas";
        using var process = System.Diagnostics.Process.Start(info) ?? throw new IOException(Texts.T($"{step.Name} didn't start.", $"{step.Name} ist nicht gestartet."));
        string name;
        try { name = process.ProcessName; }
        catch (InvalidOperationException) { name = Path.GetFileNameWithoutExtension(path); }
        return new() { Step = step.Name, Id = process.Id, Process = name, Shows = step.Shows, AsAdmin = step.AsAdmin };
    }

    public bool Alive(Started program)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(program.Id);
            // Windows gives numbers out again, so the name has to fit too.
            return string.Equals(process.ProcessName, program.Process, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    public async Task Stop(Started program, bool hard)
    {
        if (!OperatingSystem.IsWindows())
        {
            try { System.Diagnostics.Process.GetProcessById(program.Id).Kill(); }
            catch (ArgumentException) { }
            return;
        }
        var what = hard ? "--end" : program.Shows == Shows.CommandLine ? "--ctrl-c" : "--close";
        var info = new ProcessStartInfo(helper, $"{what} {program.Id}") { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden };
        // A program of an administrator only listens to an administrator.
        if (program.AsAdmin)
            info.Verb = "runas";
        using var started = System.Diagnostics.Process.Start(info);
        if (started is not null)
            await started.WaitForExitAsync();
    }

    public async Task ApplyAsAdmin(IReadOnlyList<Change> changes)
    {
        var info = new ProcessStartInfo(helper, "--apply " + Changes.Pack(changes)) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        using var process = System.Diagnostics.Process.Start(info) ?? throw new IOException("Treetop didn't start.");
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new IOException(Texts.T("Some changes failed, also as administrator.", "Einige Änderungen sind auch als Administrator fehlgeschlagen."));
    }

    public async Task<bool> PortOpen(int port)
    {
        using var client = new TcpClient();
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            await client.ConnectAsync("localhost", port, limit.Token);
            return true;
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException or ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    /// <summary>What the second start of Treetop does. Returns false when the arguments mean something else.</summary>
    public static bool Helper(string[] args)
    {
        if (args is not [var what, var number] || what is not ("--ctrl-c" or "--close" or "--end") || !int.TryParse(number, out var id))
            return false;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(id);
            if (what == "--end")
                process.Kill(entireProcessTree: true);
            else if (what == "--close")
                process.CloseMainWindow();
            else if (OperatingSystem.IsWindows())
            {
                // Ctrl+C goes to a whole console, so this process joins that one and ignores it itself.
                FreeConsole();
                if (AttachConsole((uint)id))
                {
                    SetConsoleCtrlHandler(0, true);
                    GenerateConsoleCtrlEvent(0, 0);
                    Thread.Sleep(200);
                    FreeConsole();
                }
            }
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // It has ended already, or may not be touched. Treetop sees which.
        }
        return true;
    }

    [LibraryImport("kernel32")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool FreeConsole();
    [LibraryImport("kernel32")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool AttachConsole(uint process);
    [LibraryImport("kernel32")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetConsoleCtrlHandler(nint handler, [MarshalAs(UnmanagedType.Bool)] bool add);
    [LibraryImport("kernel32")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool GenerateConsoleCtrlEvent(uint signal, uint group);
}
