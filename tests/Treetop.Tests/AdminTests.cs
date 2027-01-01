using System.IO.Pipes;
using Treetop.Core;

namespace Treetop.Tests;

public class AdminTests
{
    private readonly FakeProcesses _theirs = new();
    private int _asked;

    /// <summary>An admin helper that runs on a thread instead of with rights.</summary>
    private Stream Connect()
    {
        _asked++;
        var name = "treetop-test-" + Guid.NewGuid().ToString("N");
        var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var client = new NamedPipeClientStream(".", name, PipeDirection.InOut);
        _ = Task.Run(() =>
        {
            using (client)
            {
                client.Connect(5000);
                Admin.Serve(client, _theirs);
            }
        });
        server.WaitForConnection();
        return server;
    }

    [Fact]
    public async Task Start_stop_and_changes_go_to_one_helper()
    {
        var admin = new Admin(Connect);
        var started = admin.Start(new() { Name = "Server", AsAdmin = true }, "Server.exe");
        Assert.Contains(started.Id, _theirs.Running);
        var file = Path.Combine(Directory.CreateTempSubdirectory("treetop").FullName, "a.json");
        File.WriteAllText(file, """{"A":"old"}""");
        await admin.ApplyAsAdmin([new() { Kind = ChangeKind.JsonValue, Target = file, Key = "A", Value = "new" }]);
        await admin.Stop(started, hard: false);
        Assert.Contains("new", File.ReadAllText(file));
        Assert.Empty(_theirs.Running);
        Assert.Equal(1, _asked);
    }

    /// <summary>The real helper, on Windows with rights already, as on GitHub. Elsewhere Windows would have to ask.</summary>
    [Fact]
    public async Task The_real_helper_comes_to_the_channel_on_Windows()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess, "Needs Windows and administrator rights.");
        var admin = new Admin(Admin.Launch(Path.Combine(AppContext.BaseDirectory, "Treetop.exe")));
        var file = Path.Combine(Directory.CreateTempSubdirectory("treetop").FullName, "a.txt");
        File.WriteAllText(file, "old");
        await admin.ApplyAsAdmin([new() { Kind = ChangeKind.Text, Target = file, Key = "old", Value = "new" }]);
        Assert.Equal("new", File.ReadAllText(file));
    }

    [Fact]
    public async Task A_problem_of_the_helper_arrives_here()
    {
        var admin = new Admin(Connect);
        await Assert.ThrowsAsync<IOException>(() => admin.ApplyAsAdmin([new() { Kind = ChangeKind.Text, Target = "no/such/file", Key = "a" }]));
    }
}
