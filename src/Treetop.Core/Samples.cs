namespace Treetop.Core;

/// <summary>Made-up builds of a made-up product, to try the window with.</summary>
public static class Samples
{
    public static Workbench Workbench()
    {
        var bench = new Workbench();
        bench.Builds.AddRange(
        [
            new() { Line = "main", Name = "20261230.3", State = State.Downloading, Percent = 40 },
            new() { Line = "main", Name = "20261229.1" },
            new() { Line = "4.3", Name = "4.3.0-rc2" },
            new() { Line = "4.2", Name = "4.2.7" },
            new() { Line = "4.2", Name = "4.2.6" },
            new() { Line = "4.1", Name = "4.1.12", State = State.NotHere },
        ]);
        bench.Rules.AddRange(
        [
            new() { Folder = "main", Pipeline = "Product CI", Branch = "main", Artifact = "drop" },
            new() { Folder = "4.3", Pipeline = "Product Release", Branch = "release/4.3", Tag = "rc", Artifact = "drop", Keep = 2 },
            new() { Folder = "4.2", Pipeline = "Product Release", Branch = "release/4.2", Artifact = "drop", Keep = 2 },
            new() { Folder = "4.1", Pipeline = "Product Release", Branch = "release/4.1", Artifact = "drop", Keep = 1, Download = false },
        ]);
        bench.Steps.AddRange(
        [
            new() { Name = "Server", Program = @"Server\Server.exe", Wait = Wait.Port, WaitFor = 8080, AsAdmin = true },
            new() { Name = "Worker", Program = @"Worker\Worker.exe", Wait = Wait.Seconds, WaitFor = 5 },
            new() { Name = "Client", Program = @"Client\Client.exe", Shows = Shows.Window },
            new() { Name = "Admin", Program = @"Admin\Admin.exe", Shows = Shows.Window },
        ]);
        bench.Start(bench.Builds[3]);
        return bench;
    }
}
