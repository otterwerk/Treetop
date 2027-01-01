namespace Treetop.Tests;

public sealed class GroveTests
{
    private readonly FakeProcesses _processes = new();
    private readonly Grove _grove;
    private readonly Workbench _shop;
    private readonly Workbench _till;

    public GroveTests()
    {
        _grove = Samples.Grove(processes: _processes);
        _shop = _grove.Benches[0];
        _till = _grove.Add("Till", Directory.CreateTempSubdirectory("treetop-").FullName);
        _till.Steps.Add(new() { Name = "Till", Program = "Till.exe" });
        _till.Source = new FakeSource();
        _till.Rules.Add(new() { Folder = "main", Pipeline = "Till CI", Branch = "main", Artifact = "drop" });
    }

    private static async Task<Build> Ready(Workbench bench)
    {
        await bench.Check();
        var build = bench.Builds.First(b => b.Line == "main");
        if (build.State != State.Ready)
            await bench.Download(build);
        foreach (var step in bench.Steps)
        {
            var file = Path.Combine(bench.FolderOf(build), step.Program.Replace('\\', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "");
        }
        return build;
    }

    [Fact]
    public async Task Starting_one_product_stops_those_it_cannot_run_with()
    {
        await _shop.Start(await Ready(_shop));
        Assert.NotNull(_shop.Running);
        await _till.Start(await Ready(_till));
        Assert.Null(_shop.Running);
        Assert.NotNull(_till.Running);
        Assert.Contains("Product", _grove.Note);
    }

    [Fact]
    public async Task Products_that_may_run_together_stay_running()
    {
        _grove.SetTogether(_shop.Product, _till.Product, true);
        Assert.True(_grove.Together(_till.Product, _shop.Product));
        await _shop.Start(await Ready(_shop));
        await _till.Start(await Ready(_till));
        Assert.NotNull(_shop.Running);
        Assert.NotNull(_till.Running);
        Assert.Null(_grove.Note);
    }

    [Fact]
    public async Task A_running_product_and_the_last_one_are_not_removed()
    {
        _grove.SetTogether(_shop.Product, _till.Product, true);
        await _till.Start(await Ready(_till));
        Assert.False(_grove.Remove(_till));
        await _till.Stop(hard: true);
        Assert.True(_grove.Remove(_till));
        Assert.Empty(_grove.Setup.Together);
        Assert.False(_grove.Remove(_shop));
    }

    [Fact]
    public void A_new_product_gets_a_folder_of_its_own()
    {
        var first = _grove.Add("Kiosk").Product.Folder;
        var second = _grove.Add("Kiosk").Product.Folder;
        Assert.NotEqual(first, second);
    }
}
