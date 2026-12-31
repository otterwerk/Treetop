namespace Treetop.Tests;

public sealed class WorkbenchTests
{
    private readonly Workbench _bench = Samples.Workbench();

    private Build Build(string name) => _bench.Builds.Single(b => b.Name == name);

    [Fact]
    public void Starting_another_build_replaces_the_running_one()
    {
        _bench.Start(Build("4.3.0-rc2"));
        Assert.Equal("4.3.0-rc2", _bench.Running?.Name);
    }

    [Fact]
    public void A_build_that_is_not_here_cannot_start()
    {
        _bench.Start(Build("4.1.12"));
        Assert.Equal("4.2.7", _bench.Running?.Name);
    }

    [Fact]
    public void The_running_build_cannot_be_deleted()
    {
        _bench.Delete(Build("4.2.7"));
        Assert.Equal(State.Ready, Build("4.2.7").State);
        _bench.Delete(Build("4.2.6"));
        Assert.Equal(State.NotHere, Build("4.2.6").State);
    }

    [Fact]
    public void A_finished_download_removes_the_oldest_over_the_limit_but_not_the_running_one()
    {
        _bench.Rules.Single(r => r.Folder == "main").Keep = 1;
        _bench.Tick(100);
        Assert.Equal(State.Ready, Build("20261230.3").State);
        Assert.Equal(State.NotHere, Build("20261229.1").State);

        var old = Build("4.2.6");
        _bench.Rules.Single(r => r.Folder == "4.2").Keep = 1;
        _bench.Start(old);
        _bench.Delete(Build("4.2.7"));
        _bench.Download(Build("4.2.7"));
        _bench.Tick(100);
        Assert.Equal(State.Ready, old.State);
    }

    [Fact]
    public void A_step_moves_up()
    {
        _bench.MoveUp(_bench.Steps[1]);
        Assert.Equal(["Worker", "Server", "Client", "Admin"], _bench.Steps.Select(s => s.Name));
    }
}
