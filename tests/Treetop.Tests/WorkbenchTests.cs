using System.IO.Compression;

namespace Treetop.Tests;

public sealed class WorkbenchTests
{
    private readonly FakeSource _source = new();
    private readonly Workbench _bench;

    public WorkbenchTests() => _bench = Samples.Workbench(_source);

    private Build Build(string name) => _bench.Builds.Single(b => b.Name == name);

    [Fact]
    public async Task A_check_downloads_what_the_rules_match()
    {
        await _bench.Check();
        Assert.Equal(["4.2.7", "4.2.6", "20261230.3", "20261229.1"], _bench.Builds.Select(b => b.Name));
        Assert.All(_bench.Builds, b => Assert.Equal(State.Ready, b.State));
        Assert.True(File.Exists(Path.Combine(_bench.FolderOf(Build("4.2.7")), "Server.exe")));
    }

    [Fact]
    public async Task A_newer_build_pushes_out_the_oldest_but_not_the_running_one()
    {
        await _bench.Check();
        _bench.Start(Build("4.2.6"));
        _source.Runs["4.2"].Insert(0, (9, "4.2.8"));
        await _bench.Check();
        Assert.Equal(State.Ready, Build("4.2.8").State);
        Assert.Equal(State.Ready, Build("4.2.6").State);

        _bench.Stop();
        _source.Runs["4.2"].Insert(0, (10, "4.2.9"));
        await _bench.Check();
        Assert.Equal(State.NotHere, Build("4.2.6").State);
        Assert.False(Directory.Exists(_bench.FolderOf(Build("4.2.6"))));
    }

    [Fact]
    public async Task What_you_delete_is_not_downloaded_again_on_its_own()
    {
        await _bench.Check();
        _bench.Delete(Build("4.2.6"));
        await _bench.Check();
        Assert.Equal(State.NotHere, Build("4.2.6").State);
        await _bench.Download(Build("4.2.6"));
        Assert.Equal(State.Ready, Build("4.2.6").State);
    }

    [Fact]
    public async Task A_folder_Treetop_did_not_make_is_left_alone()
    {
        var mine = Path.Combine(_bench.Setup.Folder, "4.2", "4.2.7");
        Directory.CreateDirectory(mine);
        File.WriteAllText(Path.Combine(mine, "notes.txt"), "keep me");
        await _bench.Check();
        Assert.Equal("keep me", File.ReadAllText(Path.Combine(mine, "notes.txt")));
        Assert.Equal(State.NotHere, Build("4.2.7").State);
        Assert.NotNull(_bench.Problem);
    }

    [Fact]
    public async Task A_failed_download_leaves_nothing_behind()
    {
        _source.Breaks = new AzureException("Offline");
        await _bench.Check();
        Assert.All(_bench.Builds, b => Assert.Equal(State.NotHere, b.State));
        Assert.Empty(Directory.EnumerateDirectories(Path.Combine(_bench.Setup.Folder, "4.2")));
    }

    [Fact]
    public void A_step_moves_up()
    {
        _bench.MoveUp(_bench.Steps[1]);
        Assert.Equal(["Worker", "Server", "Client"], _bench.Steps.Select(s => s.Name));
    }

    [Theory]
    [InlineData("https://dev.azure.com/contoso/Product", "contoso", "Product")]
    [InlineData("https://dev.azure.com/contoso/My%20Product/_build?definitionId=4", "contoso", "My Product")]
    [InlineData("contoso.visualstudio.com/Product", "contoso", "Product")]
    [InlineData("contoso/Product", "contoso", "Product")]
    [InlineData("https://example.com/contoso/Product", null, null)]
    [InlineData("contoso", null, null)]
    public void The_address_says_organization_and_project(string text, string? organization, string? project)
    {
        var at = AzureClient.Place(text);
        Assert.Equal(organization, at?.Organization);
        Assert.Equal(project, at?.Project);
    }

    [Theory]
    [InlineData("4.2", "4.2")]
    [InlineData("..", null)]
    [InlineData(@"a\..\b", "a-..-b")]
    public void A_name_can_only_be_one_folder(string name, string? folder) => Assert.Equal(folder, Folders.Safe(name));

    [Fact]
    public void The_artifact_folder_is_left_out_and_nothing_leaves_the_folder()
    {
        var root = Directory.CreateTempSubdirectory("treetop-zip-").FullName;
        string Zip(string name, params string[] entries)
        {
            var path = Path.Combine(root, name);
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            foreach (var entry in entries)
                using (var writer = new StreamWriter(zip.CreateEntry(entry).Open()))
                    writer.Write("x");
            return path;
        }
        var into = Path.Combine(root, "out");
        AzureClient.Unpack(Zip("a.zip", "drop/Server/Server.exe"), into, "drop");
        Assert.True(File.Exists(Path.Combine(into, "Server", "Server.exe")));
        Assert.Throws<IOException>(() => AzureClient.Unpack(Zip("b.zip", "../evil.txt"), into, "drop"));
    }

    [Fact]
    public void The_setup_comes_back_as_it_was()
    {
        var store = new Store(Directory.CreateTempSubdirectory("treetop-data-").FullName);
        _bench.Setup.Language = Language.German;
        store.Save(_bench.Setup);
        var back = store.Load();
        Assert.Equal(Language.German, back.Language);
        Assert.Equal(Wait.Port, back.Steps[0].Wait);
        Assert.Equal(2, back.Rules[1].Keep);
    }
}
