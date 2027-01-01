using System.IO.Compression;

namespace Treetop.Tests;

public sealed class WorkbenchTests
{
    private readonly FakeSource _source = new();
    private readonly Workbench _bench;
    private readonly FakeProcesses _processes = new();

    public WorkbenchTests() => _bench = Samples.Workbench(_source, _processes);

    private Build Build(string name) => _bench.Builds.Single(b => b.Name == name);

    [Fact]
    public async Task A_check_downloads_what_the_rules_match()
    {
        await _bench.Check();
        Assert.Equal(["4.2.7", "4.2.6", "20261230.3", "20261229.1"], _bench.Builds.Select(b => b.Name));
        Assert.All(_bench.Builds, b => Assert.Equal(State.Ready, b.State));
        Assert.True(File.Exists(Path.Combine(_bench.FolderOf(Build("4.2.7")), "Server", "Server.exe")));
    }

    [Fact]
    public async Task A_newer_build_pushes_out_the_oldest_but_not_the_running_one()
    {
        await _bench.Check();
        await _bench.Start(Build("4.2.6"));
        _source.Runs["4.2"].Insert(0, (9, "4.2.8"));
        await _bench.Check();
        Assert.Equal(State.Ready, Build("4.2.8").State);
        Assert.Equal(State.Ready, Build("4.2.6").State);

        await _bench.Stop();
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
        var mine = Path.Combine(_bench.Product.Folder, "4.2", "4.2.7");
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
        Assert.Empty(Directory.EnumerateDirectories(Path.Combine(_bench.Product.Folder, "4.2")));
    }

    [Fact]
    public async Task Switching_stops_from_bottom_to_top_and_starts_from_top_to_bottom()
    {
        await _bench.Check();
        await _bench.Start(Build("4.2.7"));
        await _bench.Start(Build("4.2.6"));
        Assert.Equal(["start Server", "start Worker", "start Client", "stop Client", "stop Worker", "stop Server", "start Server", "start Worker", "start Client"], _processes.Log);
        Assert.Equal("4.2.6", _bench.Running?.Name);
    }

    [Fact]
    public async Task A_program_that_does_not_end_keeps_the_others_below_it_stopped_and_can_be_ended()
    {
        await _bench.Check();
        await _bench.Start(Build("4.2.7"));
        _processes.Stubborn.Add("Worker");
        await _bench.Start(Build("4.2.6"));
        Assert.Equal("4.2.7", _bench.Running?.Name);
        Assert.True(_bench.Stuck);
        Assert.True(await _bench.Stop(hard: true));
        Assert.Null(_bench.Running);
    }

    [Fact]
    public async Task Programs_that_end_on_their_own_are_noticed()
    {
        await _bench.Check();
        await _bench.Start(Build("4.2.7"));
        _processes.Running.Clear();
        _bench.Watch();
        Assert.Null(_bench.Running);
    }

    [Fact]
    public async Task A_build_without_the_program_is_not_started()
    {
        await _bench.Check();
        _bench.Steps[0].Program = "Missing.exe";
        await _bench.Start(Build("4.2.7"));
        Assert.Null(_bench.Running);
        Assert.Contains("Missing.exe", _bench.Problem);
    }

    [Fact]
    public async Task Ctrl_C_ends_a_command_line_on_Windows()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Skip("Windows only");
        var processes = new Processes(Path.Combine(AppContext.BaseDirectory, "Treetop.exe"));
        var ping = new Step { Name = "Ping", Arguments = "-t 127.0.0.1" };
        var started = processes.Start(ping, Path.Combine(Environment.SystemDirectory, "ping.exe"));
        try
        {
            await Task.Delay(2000);
            Assert.True(processes.Alive(started));
            await processes.Stop(started, hard: false);
            for (var i = 0; i < 100 && processes.Alive(started); i++)
                await Task.Delay(100);
            Assert.False(processes.Alive(started));
        }
        finally
        {
            await processes.Stop(started, hard: true);
        }
    }

    [Fact]
    public async Task Your_own_files_are_copied_over_a_build()
    {
        var mine = Folders.MyFiles(_bench.Product.Folder, "4.2");
        Directory.CreateDirectory(Path.Combine(mine, "Server"));
        File.WriteAllText(Path.Combine(mine, "Server", "app.config"), "mine");
        await _bench.Check();
        var config = Path.Combine(_bench.FolderOf(Build("4.2.7")), "Server", "app.config");
        Assert.Equal("mine", File.ReadAllText(config));
        File.WriteAllText(Path.Combine(mine, "Server", "app.config"), "changed");
        await _bench.Start(Build("4.2.7"));
        Assert.Equal("changed", File.ReadAllText(config));
    }

    [Theory]
    [InlineData(@"..\..\evil.exe")]
    [InlineData("/bin/sh")]
    public async Task A_program_outside_the_build_is_not_started(string program)
    {
        await _bench.Check();
        _bench.Steps[0].Program = program;
        await _bench.Start(Build("4.2.7"));
        Assert.Null(_bench.Running);
        Assert.Empty(_processes.Log);
    }

    [Fact]
    public void A_setup_file_carries_rules_and_start_order_and_nothing_personal()
    {
        _bench.Product.Organization = "contoso";
        var text = SetupFile.Write(_bench.Product);
        Assert.DoesNotContain("contoso", text);
        Assert.DoesNotContain("treetop-", text);
        var file = SetupFile.Read(text)!;
        Assert.Equal(["Server", "Worker", "Client"], file.Steps.Select(s => s.Name));
        Assert.Null(SetupFile.Read("{}"));
        Assert.Null(SetupFile.Read("not json"));
    }

    [Fact]
    public async Task Changes_are_made_before_the_programs_start()
    {
        await _bench.Check();
        var folder = _bench.FolderOf(Build("4.2.7"));
        var settings = Path.Combine(folder, "Server", "appsettings.json");
        File.WriteAllText(settings, "{ // comment\n \"Port\": 80, \"ConnectionStrings\": { \"Default\": \"old\" } }");
        var global = Path.Combine(_bench.Product.Folder, "global.config");
        File.WriteAllText(global, "<path>X</path>");
        _bench.Product.Changes.AddRange(
        [
            new() { Target = @"Server\appsettings.json", Key = "ConnectionStrings:Default", Value = "db_{line}" },
            new() { Target = @"Server\appsettings.json", Key = "Port", Value = "8080" },
            new() { Kind = ChangeKind.Text, Target = global, Key = "X", Value = "{build}" },
        ]);
        _bench.AddFor("main", new Change { Kind = ChangeKind.Text, Target = global, Key = "path", Value = "never" });
        await _bench.Start(Build("4.2.7"));
        Assert.Null(_bench.Problem);
        var json = File.ReadAllText(settings);
        Assert.Contains("\"db_4.2\"", json);
        Assert.Contains("\"Port\": 8080", json);
        Assert.Equal($"<path>{folder}</path>", File.ReadAllText(global));
        Assert.Equal("<path>X</path>", File.ReadAllText(global + ".before-treetop"));
    }

    [Fact]
    public async Task A_change_that_fails_keeps_the_programs_from_starting()
    {
        await _bench.Check();
        _bench.Product.Changes.Add(new() { Target = "missing.json", Key = "A", Value = "B" });
        await _bench.Start(Build("4.2.7"));
        Assert.Null(_bench.Running);
        Assert.Empty(_processes.Log);
        Assert.Contains("missing.json", _bench.Problem);
    }

    [Fact]
    public void Zips_in_zips_are_unpacked_and_wrapping_folders_taken_away()
    {
        var work = Directory.CreateTempSubdirectory("treetop-nest-").FullName;
        var inner = Path.Combine(work, "inner");
        Directory.CreateDirectory(Path.Combine(inner, "Product", "Server"));
        File.WriteAllText(Path.Combine(inner, "Product", "Server", "Server.exe"), "x");
        Directory.CreateDirectory(Path.Combine(inner, "Product", "Client"));
        var build = Path.Combine(work, "build");
        Directory.CreateDirectory(Path.Combine(build, "wrap"));
        ZipFile.CreateFromDirectory(inner, Path.Combine(build, "wrap", "all.zip"));
        Folders.Unwrap(build);
        Assert.True(File.Exists(Path.Combine(build, "Server", "Server.exe")));
        Assert.True(Directory.Exists(Path.Combine(build, "Client")));
    }

    [Fact]
    public void A_setup_file_leaves_values_out_and_brings_changes_switched_off()
    {
        _bench.Product.Changes.AddRange(
        [
            new() { Target = "a.json", Key = "Password", Value = "secret" },
            new() { Target = "a.json", Key = "Port", Value = "shared", ShareValue = true },
            new() { Kind = ChangeKind.Script, Target = @"C:\me\script.ps1" },
        ]);
        var text = SetupFile.Write(_bench.Product);
        Assert.DoesNotContain("secret", text);
        Assert.DoesNotContain("script.ps1", text);
        _bench.Take(SetupFile.Read(text)!);
        Assert.Equal(["", "shared"], _bench.Product.Changes.Select(c => c.Value));
        Assert.All(_bench.Product.Changes, c => Assert.False(c.On));
    }

    [Theory]
    [InlineData("<Path>old</Path>", "<Path>*</Path>", "<Path>new</Path>", "<Path>new</Path>")]
    [InlineData("a=1\nb=2", "a=*", "a=3", "a=3\nb=2")]
    [InlineData("server=db", "db", "db_test", "server=db_test")]
    [InlineData("server=db_test", "db", "db_test", "server=db_test")]
    public void Replacing_a_text_twice_changes_nothing_more(string text, string find, string value, string result)
    {
        Assert.Equal(result, Changes.Replace(text, find, value));
        Assert.Equal(result, Changes.Replace(result, find, value));
    }

    [Fact]
    public async Task The_fixed_folder_leads_to_the_version_that_was_started()
    {
        await _bench.Check();
        var link = Path.Combine(_bench.Product.Folder, "current");
        _bench.Product.FixedFolder = link;
        await _bench.Start(Build("4.2.7"));
        Assert.Equal("8", File.ReadAllText(Path.Combine(link, "Server", "Server.exe")));
        await _bench.Start(Build("4.2.6"));
        Assert.Null(_bench.Problem);
        Assert.Equal("7", File.ReadAllText(Path.Combine(link, "Server", "Server.exe")));
        // The older one is still whole.
        Assert.True(File.Exists(Path.Combine(_bench.FolderOf(Build("4.2.7")), "Server", "Server.exe")));
    }

    [Fact]
    public async Task A_real_folder_is_not_replaced_by_the_link()
    {
        await _bench.Check();
        var mine = Path.Combine(_bench.Product.Folder, "mine");
        Directory.CreateDirectory(mine);
        File.WriteAllText(Path.Combine(mine, "notes.txt"), "keep me");
        _bench.Product.FixedFolder = mine;
        await _bench.Start(Build("4.2.7"));
        Assert.Null(_bench.Running);
        Assert.Equal("keep me", File.ReadAllText(Path.Combine(mine, "notes.txt")));
    }

    [Fact]
    public async Task A_release_line_starts_with_its_own_differences()
    {
        await _bench.Check();
        var (worker, client) = (_bench.Steps[1], _bench.Steps[2]);
        _bench.OffFor("4.2", client);
        _bench.ChangeFor("4.2", worker);
        _bench.StepsOf("4.2")[1].Item.Arguments = "--old";
        var extra = new Step { Name = "Bridge", Program = "Server/Server.exe" };
        _bench.AddFor("4.2", extra);
        _bench.MoveUpFor("4.2", extra);
        _bench.MoveUpFor("4.2", extra);

        Assert.Equal([("Server", Origin.Default), ("Bridge", Origin.Added), ("Worker", Origin.Changed), ("Client", Origin.Off)],
            _bench.StepsOf("4.2").Select(s => (s.Item.Name, s.Origin)));
        // The default and the other lines are as before.
        Assert.Equal("", worker.Arguments);
        Assert.Equal(["Server", "Worker", "Client"], _bench.StepsOf("main").Select(s => s.Item.Name));

        await _bench.Start(Build("4.2.7"));
        Assert.Null(_bench.Problem);
        Assert.Equal(["Server", "Bridge", "Worker"], _bench.Product.Programs.Select(p => p.Step));
    }

    [Fact]
    public void A_line_keeps_following_the_default_where_it_does_not_differ()
    {
        var (server, worker) = (_bench.Steps[0], _bench.Steps[1]);
        var extra = new Step { Name = "Bridge" };
        _bench.ChangeFor("4.2", server);
        _bench.AddFor("4.2", extra);
        _bench.MoveUpFor("4.2", extra);
        _bench.MoveUpFor("4.2", extra);
        worker.Arguments = "--new";
        Assert.Equal("--new", _bench.StepsOf("4.2").Single(s => s.Item.Name == "Worker").Item.Arguments);
        // Before the worker, which now goes away: it stays in the same place.
        _bench.Remove(worker);
        Assert.Equal(["Server", "Bridge", "Client"], _bench.StepsOf("4.2").Select(s => s.Item.Name));
        _bench.Remove(server);
        _bench.UseDefault("4.2", extra);
        Assert.Empty(_bench.Product.Lines);
    }

    [Fact]
    public void A_line_can_have_its_own_order()
    {
        _bench.MoveUpFor("4.2", _bench.Steps[2]);
        Assert.Equal(["Server", "Client", "Worker"], _bench.StepsOf("4.2").Select(s => s.Item.Name));
        Assert.Equal(["Server", "Worker", "Client"], _bench.StepsOf("main").Select(s => s.Item.Name));

        // A program added to the default later follows its neighbour.
        _bench.Steps.Insert(1, new Step { Name = "Bridge" });
        Assert.Equal(["Server", "Bridge", "Client", "Worker"], _bench.StepsOf("4.2").Select(s => s.Item.Name));
        Assert.Equal(_bench.StepsOf("4.2").Select(s => s.Item.Name),
            Items.Of(_bench.Steps, SetupFile.Read(SetupFile.Write(_bench.Product))!.Lines["4.2"].Steps).Select(s => s.Item.Name));

        _bench.DefaultOrder<Step>("4.2");
        Assert.Empty(_bench.Product.Lines);
    }

    [Fact]
    public void Moving_back_forgets_the_own_order()
    {
        _bench.MoveUpFor("4.2", _bench.Steps[2]);
        _bench.MoveUpFor("4.2", _bench.Steps[1]);
        Assert.Empty(_bench.Product.Lines);
    }

    [Fact]
    public void Lines_go_along_in_the_setup_file_and_imported_changes_stay_off()
    {
        var change = new Change { Target = "a.json", Key = "A", Value = "secret" };
        _bench.Add(change);
        _bench.ChangeFor("4.2", change);
        _bench.OffFor("4.2", _bench.Steps[2]);
        _bench.AddFor("4.2", new Change { Kind = ChangeKind.Script, Target = "mine.ps1" });
        var other = Samples.Workbench();
        other.Take(SetupFile.Read(SetupFile.Write(_bench.Product))!);
        var (item, origin) = Assert.Single(other.ChangesOf("4.2"));
        Assert.Equal((Origin.Changed, "", false), (origin, item.Value, item.On));
        Assert.Equal(Origin.Off, other.StepsOf("4.2")[2].Origin);
    }

    [Fact]
    public async Task An_old_build_you_download_by_hand_stays()
    {
        await _bench.Check();
        var (newer, old) = (Build("4.2.7"), Build("4.2.6"));
        _bench.Delete(old);
        _bench.Rules[1].Keep = 1;
        await _bench.Download(old);
        Assert.Equal(State.Ready, old.State);
        await _bench.Check();
        Assert.Equal((State.Ready, State.Ready), (old.State, newer.State));
    }

    [Fact]
    public async Task Nothing_is_downloaded_without_a_full_folder_for_it()
    {
        _bench.Product.Folder = "";
        await _bench.Check();
        Assert.All(_bench.Builds, b => Assert.Equal(State.NotHere, b.State));
        Assert.NotNull(_bench.Problem);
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
    public void Parameters_keep_a_folder_with_a_space_in_one_piece()
    {
        Assert.Equal(["-path", @"C:\My Builds\1.0", "-name", "Shop 1.0", ""],
            Changes.Parameters("-path {folder}  -name \"{product} {version}\" \"\"", @"C:\My Builds\1.0", "main", "1.0", "Shop"));
    }

    [Fact]
    public void The_setup_comes_back_as_it_was()
    {
        var store = new Store(Directory.CreateTempSubdirectory("treetop-data-").FullName);
        var setup = new Setup { Language = Language.German, Products = [_bench.Product] };
        store.Save(setup);
        var back = store.Load();
        Assert.Equal(Language.German, back.Language);
        var product = Assert.Single(back.Products);
        Assert.Equal(Wait.Port, product.Steps[0].Wait);
        Assert.Equal(2, product.Rules[1].Keep);
    }

    [Fact]
    public void A_setup_of_version_0_1_becomes_one_product()
    {
        var folder = Directory.CreateTempSubdirectory("treetop-data-").FullName;
        File.WriteAllText(Path.Combine(folder, "treetop.json"), """
            {"Organization":"contoso","Project":"Shop","TokenFrom":"Treetop","Folder":"C:\\builds","Tray":false,
             "Rules":[{"Folder":"main","Pipeline":"CI"}],"Steps":[{"Name":"Server","Program":"s.exe"}],
             "Builds":[{"Line":"main","Name":"1.0","Run":7,"State":"Ready"}]}
            """);
        var setup = new Store(folder).Load();
        Assert.Equal(("contoso", false), (setup.Organization, setup.Tray));
        var product = Assert.Single(setup.Products);
        Assert.Equal(("Shop", "Shop", @"C:\builds"), (product.Name, product.Project, product.Folder));
        Assert.Equal("CI", Assert.Single(product.Rules).Pipeline);
        Assert.Equal("Server", Assert.Single(product.Steps).Name);
        Assert.Equal(7, Assert.Single(product.Builds).Run);
    }
}
