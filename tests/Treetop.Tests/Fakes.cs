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

    public Task<IReadOnlyList<(int Run, string Name)>> Find(Rule rule, CancellationToken stop) =>
        Task.FromResult<IReadOnlyList<(int, string)>>(Runs.TryGetValue(rule.Folder, out var runs) ? [.. runs.Take(rule.Keep)] : []);

    public Task Fetch(int run, Rule rule, string folder, IProgress<int> percent, CancellationToken stop)
    {
        if (Breaks is not null)
            throw Breaks;
        File.WriteAllText(Path.Combine(folder, "Server.exe"), run.ToString());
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
    public Task<IBuildSource> Connect(string organization, string project, string secret) =>
        secret == "wrong" ? throw new AzureException("The token doesn't work.") : Task.FromResult(source);
}

/// <summary>A workbench with rules and steps, whose folders are in a place of their own.</summary>
internal static class Samples
{
    public static Workbench Workbench(FakeSource? source = null) => new(new Setup
    {
        Folder = Directory.CreateTempSubdirectory("treetop-").FullName,
        Rules =
        [
            new() { Folder = "main", Pipeline = "Product CI", Branch = "main", Artifact = "drop" },
            new() { Folder = "4.2", Pipeline = "Product Release", Branch = "release/4.2", Artifact = "drop", Keep = 2 },
        ],
        Steps =
        [
            new() { Name = "Server", Program = @"Server\Server.exe", Wait = Wait.Port, WaitFor = 8080, AsAdmin = true },
            new() { Name = "Worker", Program = @"Worker\Worker.exe", Wait = Wait.Seconds, WaitFor = 5 },
            new() { Name = "Client", Program = @"Client\Client.exe", Shows = Shows.Window },
        ],
    })
    { Source = source ?? new FakeSource() };
}
