using OtterKit.App;

namespace Treetop.Tests;

/// <summary>Builds of a made-up product, without Azure DevOps.</summary>
internal sealed class FakeSource : IBuildSource
{
    public Dictionary<string, List<(int, string)>> Runs { get; } = new()
    {
        ["main"] = [(12, "20261230.3"), (11, "20261229.1")],
        ["4.2"] = [(8, "4.2.7"), (7, "4.2.6")],
    };

    public Exception? Breaks { get; set; }

    public Task<IReadOnlyList<string>> Pipelines(CancellationToken stop) => Task.FromResult<IReadOnlyList<string>>(["Product CI", "Product Nightly", "Product Release"]);
    public Task<IReadOnlyList<string>> Branches(string pipeline, CancellationToken stop) => Task.FromResult<IReadOnlyList<string>>(["main", "release/4.2", "release/4.3"]);

    public Task<IReadOnlyList<(int Run, string Name)>> Find(Rule rule, CancellationToken stop) =>
        Task.FromResult<IReadOnlyList<(int, string)>>(Runs.TryGetValue(rule.Folder, out var runs) ? [.. runs.Take(rule.Keep)] : []);

    public Task Fetch(int run, Rule rule, string folder, IProgress<int> percent, CancellationToken stop)
    {
        if (Breaks is not null)
            throw Breaks;
        foreach (var program in new[] { "Server", "Worker", "Client" })
        {
            Directory.CreateDirectory(Path.Combine(folder, program));
            File.WriteAllText(Path.Combine(folder, program, program + ".exe"), run.ToString());
        }
        return Task.CompletedTask;
    }
}

internal sealed class FakeAccess(IBuildSource source) : IAccess
{
    public Dictionary<SavedToken, string> Tokens { get; } = [];
    public IReadOnlyList<SavedToken> Saved() => [.. Tokens.Keys];
    public string? Read(SavedToken token) => Tokens.GetValueOrDefault(token);
    public bool Save(SavedToken token, string secret) { Tokens[token] = secret; return true; }
    public void Forget(SavedToken token) => Tokens.Remove(token);
    public bool? MayRead { get; set; } = true;
    public Task<bool?> MayReadBuilds(string organization, string secret) => Task.FromResult(MayRead);
    public Task<IReadOnlyList<string>> Projects(string organization, string secret) => Task.FromResult<IReadOnlyList<string>>(["Shop", "Till"]);
    public Task<IBuildSource> Connect(string organization, string project, string secret) =>
        secret == "wrong" ? throw new AzureException("The token doesn't work.") : Task.FromResult(source);
}

/// <summary>A workbench with rules and steps, whose folders are in a place of their own.</summary>
/// <summary>Programs that only pretend to run.</summary>
internal sealed class FakeProcesses : IProcesses
{
    private int _next = 100;
    public List<string> Log { get; } = [];
    public HashSet<int> Running { get; } = [];
    public HashSet<string> Stubborn { get; } = [];

    public Started Start(Step step, string path)
    {
        Log.Add("start " + step.Name);
        Running.Add(++_next);
        return new() { Step = step.Name, Id = _next, Process = step.Name, Shows = step.Shows, AsAdmin = step.AsAdmin };
    }

    public bool Alive(Started program) => Running.Contains(program.Id);

    public Task Stop(Started program, bool hard)
    {
        Log.Add((hard ? "end " : "stop ") + program.Step);
        if (hard || !Stubborn.Contains(program.Step))
            Running.Remove(program.Id);
        return Task.CompletedTask;
    }

    public Task<bool> PortOpen(int port) => Task.FromResult(true);
    public List<Change> AsAdmin { get; } = [];
    public Task ApplyAsAdmin(IReadOnlyList<Change> changes) { AsAdmin.AddRange(changes); return Task.CompletedTask; }
}

internal static class Samples
{
    public static Workbench Workbench(FakeSource? source = null, FakeProcesses? processes = null) => Grove(source, processes).Benches[0];

    public static Grove Grove(FakeSource? source = null, FakeProcesses? processes = null)
    {
        var grove = new Grove(new Setup { Products = [Product()] }, processes ?? new FakeProcesses());
        grove.Benches[0].Patience = TimeSpan.FromMilliseconds(200);
        grove.Benches[0].Source = source ?? new FakeSource();
        return grove;
    }

    public static Product Product(string name = "Product") => new()
    {
        Name = name,
        Folder = Directory.CreateTempSubdirectory("treetop-").FullName,
        Rules =
        [
            new() { Folder = "main", Pipeline = "Product CI", Branch = "main", Artifact = "drop" },
            new() { Folder = "4.2", Pipeline = "Product Release", Branch = "release/4.2", Artifact = "drop", Keep = 2 },
        ],
        Steps =
        [
            new() { Name = "Server", Program = @"Server\Server.exe", Wait = Wait.Port, WaitFor = 8080, AsAdmin = true },
            new() { Name = "Worker", Program = @"Worker\Worker.exe" },
            new() { Name = "Client", Program = @"Client\Client.exe", Shows = Shows.Window },
        ],
    };
}
