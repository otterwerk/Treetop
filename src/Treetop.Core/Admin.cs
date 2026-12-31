using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;

namespace Treetop.Core;

/// <summary>
/// One Treetop that runs as administrator for as long as the normal one does, so Windows asks once and not at every start
/// and stop. The normal one owns the channel and starts the other; the other takes orders from nobody else.
/// </summary>
public sealed partial class Admin(Func<Stream> connect)
{
    private sealed record Order(string What, Step? Step = null, string? Path = null, Started? Program = null, bool Hard = false, List<Change>? Changes = null);

    private sealed record Answer(Started? Program = null, string? Problem = null, int Code = 0);

    private readonly object _one = new();
    private Stream? _channel;

    public Started Start(Step step, string path) => Ask(new("start", Step: step, Path: path)).Program
        ?? throw new IOException(Texts.T($"{step.Name} didn't start.", $"{step.Name} ist nicht gestartet."));

    public Task Stop(Started program, bool hard) => Task.Run(() => Ask(new("stop", Program: program, Hard: hard)));

    public Task ApplyAsAdmin(IReadOnlyList<Change> changes) => Task.Run(() => Ask(new("apply", Changes: [.. changes])));

    private Answer Ask(Order order)
    {
        lock (_one)
        {
            // Throws when you say no to Windows, and asks again the next time.
            _channel ??= connect();
            Answer? answer = null;
            try
            {
                Send(_channel, order);
                answer = Receive<Answer>(_channel);
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or JsonException)
            {
            }
            if (answer is null)
            {
                // The other one is gone. A new one is started next time.
                _channel.Dispose();
                _channel = null;
                throw new IOException(Texts.T("The helper with administrator rights has ended. Try again.", "Der Helfer mit Administratorrechten wurde beendet. Versuch es noch einmal."));
            }
            if (answer.Problem is { } problem)
                throw answer.Code != 0 ? new Win32Exception(answer.Code, problem) : new IOException(problem);
            return answer;
        }
    }

    /// <summary>What the administrator's Treetop does until the channel closes.</summary>
    public static void Serve(Stream channel, IProcesses processes)
    {
        while (Receive<Order>(channel) is { } order)
        {
            Answer answer = new();
            try
            {
                switch (order.What)
                {
                    case "start":
                        answer = new(processes.Start(order.Step!, order.Path!));
                        break;
                    case "stop":
                        processes.Stop(order.Program!, order.Hard).GetAwaiter().GetResult();
                        break;
                    case "apply":
                        var failed = 0;
                        foreach (var change in order.Changes!)
                        {
                            try { Changes.Apply(change); }
                            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { failed++; }
                        }
                        if (failed > 0)
                            answer = new(Problem: Texts.T("Some changes failed, also as administrator.", "Einige Änderungen sind auch als Administrator fehlgeschlagen."));
                        break;
                }
            }
            catch (Win32Exception e)
            {
                answer = new(Problem: e.Message, Code: e.NativeErrorCode);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                answer = new(Problem: e.Message);
            }
            Send(channel, answer);
        }
    }

    /// <summary>One message: its length, then JSON.</summary>
    private static void Send<T>(Stream channel, T message)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(message);
        channel.Write(BitConverter.GetBytes(bytes.Length));
        channel.Write(bytes);
        channel.Flush();
    }

    /// <summary>Null when the other side has closed the channel.</summary>
    private static T? Receive<T>(Stream channel) where T : class
    {
        var length = new byte[4];
        if (channel.ReadAtLeast(length, 4, throwOnEndOfStream: false) < 4)
            return null;
        var bytes = new byte[BitConverter.ToInt32(length)];
        channel.ReadExactly(bytes);
        return JsonSerializer.Deserialize<T>(bytes);
    }

    /// <summary>Starts <paramref name="helper"/> as administrator and waits for it to come to the channel.</summary>
    public static Func<Stream> Launch(string helper) => () =>
    {
        if (!OperatingSystem.IsWindows())
            throw new IOException("Only Windows has administrators.");
        var name = "Treetop.Admin." + Guid.NewGuid().ToString("N");
        var server = Channel(name);
        try
        {
            var info = new ProcessStartInfo(helper, $"--admin {name} {Environment.ProcessId}") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
            using var process = Process.Start(info) ?? throw new IOException("Treetop didn't start.");
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            server.WaitForConnectionAsync(limit.Token).GetAwaiter().GetResult();
            // Only the one just started may answer.
            if (!GetNamedPipeClientProcessId(server.SafePipeHandle.DangerousGetHandle(), out var id) || id != process.Id)
                throw new IOException("Something else answered instead of Treetop's helper.");
            return server;
        }
        catch (Exception e)
        {
            server.Dispose();
            if (e is OperationCanceledException)
                throw new IOException(Texts.T("The helper with administrator rights didn't answer.", "Der Helfer mit Administratorrechten hat nicht geantwortet."));
            throw;
        }
    };

    /// <summary>For this user, and for administrators: Windows may ask for another account's password.</summary>
    [SupportedOSPlatform("windows")]
    public static NamedPipeServerStream Channel(string name)
    {
        var who = new PipeSecurity();
        using var me = WindowsIdentity.GetCurrent();
        foreach (var sid in new[] { me.User!, new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null) })
            who.AddAccessRule(new(sid, PipeAccessRights.FullControl, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, who);
    }

    /// <summary>The other side of <see cref="Launch"/>: the process that was started as administrator.</summary>
    [SupportedOSPlatform("windows")]
    public static int RunHelper(string name, int parent, IProcesses processes)
    {
        using var channel = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.None);
        try
        {
            channel.Connect(10000);
            // Only the Treetop that asked for this one gives orders.
            if (!GetNamedPipeServerProcessId(channel.SafePipeHandle.DangerousGetHandle(), out var id) || id != parent)
                return 1;
            Serve(channel, processes);
            return 0;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException or JsonException)
        {
            return 1;
        }
    }

    [LibraryImport("kernel32")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetNamedPipeClientProcessId(nint pipe, out uint id);
    [LibraryImport("kernel32")][return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetNamedPipeServerProcessId(nint pipe, out uint id);
}
