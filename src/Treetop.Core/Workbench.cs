namespace Treetop.Core;

/// <summary>
/// The builds on this PC and what can be done with them. It is used from one thread only, the window's. Starting and
/// stopping only pretend for now.
/// </summary>
public sealed class Workbench(Setup setup)
{
    private readonly SemaphoreSlim _oneAtATime = new(1);
    private readonly Dictionary<Build, CancellationTokenSource> _loading = [];
    private bool _checking;

    public Setup Setup { get; } = setup;
    public List<Build> Builds => Setup.Builds;
    public List<Rule> Rules => Setup.Rules;
    public List<Step> Steps => Setup.Steps;

    /// <summary>Set once Azure DevOps is connected.</summary>
    public IBuildSource? Source { get; set; }

    /// <summary>Only one build runs at a time, because all of them use the same ports.</summary>
    public Build? Running { get; private set; }

    /// <summary>What went wrong last, in the app's language.</summary>
    public string? Problem { get; private set; }

    public DateTimeOffset? Checked { get; private set; }

    /// <summary>Something that is worth saving changed.</summary>
    public event Action? Changed;

    /// <summary>A download got further.</summary>
    public event Action? Progressed;

    public string FolderOf(Build build) => Folders.Of(Setup.Folder, build.Line, build.Name);

    /// <summary>Makes the list match the disk, after a start of the app: folders may be gone.</summary>
    public void Look()
    {
        foreach (var build in Builds.Where(b => !_loading.ContainsKey(b)))
            build.State = Folders.IsOurs(FolderOf(build)) ? State.Ready : State.NotHere;
        Changed?.Invoke();
    }

    public void Start(Build build)
    {
        if (build.State != State.Ready || Steps.Count == 0)
            return;
        Running = build;
        Changed?.Invoke();
    }

    public void Stop()
    {
        Running = null;
        Changed?.Invoke();
    }

    /// <summary>Looks for new runs of every rule and downloads those that are wanted.</summary>
    public async Task Check()
    {
        if (Source is not { } source || _checking)
            return;
        _checking = true;
        Problem = null;
        Changed?.Invoke();
        var wanted = new List<Build>();
        try
        {
            foreach (var rule in Rules.Where(r => Folders.Safe(r.Folder) is not null && r.Pipeline.Trim().Length > 0).ToList())
            {
                try
                {
                    var runs = await source.Find(rule, CancellationToken.None);
                    // Oldest first, each put on top, so the newest is at the top of the list.
                    foreach (var (run, name) in runs.Reverse())
                    {
                        var build = Builds.FirstOrDefault(b => b.Line == rule.Folder && b.Name == name);
                        if (build is null)
                            Builds.Insert(0, build = new() { Line = rule.Folder, Name = name, Run = run, State = State.NotHere });
                        if (rule.Download && build is { State: State.NotHere, Deleted: false })
                            wanted.Add(build);
                    }
                }
                catch (Exception e) when (e is AzureException or ArgumentException)
                {
                    Problem = e.Message;
                }
            }
            Checked = DateTimeOffset.Now;
            Changed?.Invoke();
            foreach (var build in wanted)
                await Download(build);
        }
        finally
        {
            _checking = false;
            Changed?.Invoke();
        }
    }

    public bool Checking => _checking;

    public async Task Download(Build build)
    {
        if (build.State != State.NotHere || Source is not { } source || Rules.FirstOrDefault(r => r.Folder == build.Line) is not { } rule)
            return;
        var stop = new CancellationTokenSource();
        _loading[build] = stop;
        (build.State, build.Percent, build.Deleted) = (State.Downloading, 0, false);
        Changed?.Invoke();
        var percent = new Progress<int>(now =>
        {
            build.Percent = now;
            Progressed?.Invoke();
        });
        var done = false;
        try
        {
            await _oneAtATime.WaitAsync(stop.Token);
            try
            {
                await Folders.Make(FolderOf(build), folder => source.Fetch(build.Run, rule, folder, percent, stop.Token));
                done = true;
            }
            finally
            {
                _oneAtATime.Release();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e) when (e is AzureException or IOException or UnauthorizedAccessException or InvalidDataException or HttpRequestException)
        {
            Problem = $"{build.Name}: {e.Message}";
        }
        finally
        {
            _loading.Remove(build);
            build.State = done ? State.Ready : State.NotHere;
        }
        if (done)
            Trim(rule);
        Changed?.Invoke();
    }

    public void Cancel(Build build)
    {
        if (!_loading.TryGetValue(build, out var stop))
            return;
        build.Deleted = true; // or the next check would start it again
        stop.Cancel();
    }

    /// <summary>Takes the files off this PC. The build stays in the list and can be downloaded again.</summary>
    public void Delete(Build build)
    {
        if (build == Running || build.State != State.Ready || !Remove(build))
            return;
        build.Deleted = true;
        Changed?.Invoke();
    }

    private bool Remove(Build build)
    {
        try
        {
            Folders.Remove(FolderOf(build));
            build.State = State.NotHere;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A program of it may still be open.
            Problem = $"{build.Name}: {e.Message}";
            Changed?.Invoke();
            return false;
        }
    }

    /// <summary>Keeps the newest builds of a release line, as many as its rule says. The running one is never removed.</summary>
    private void Trim(Rule rule)
    {
        var here = Builds.Where(b => b.Line == rule.Folder && b.State == State.Ready).OrderByDescending(b => b.Run).ToList();
        foreach (var old in here.Skip(Math.Max(1, rule.Keep)).Where(b => b != Running))
            Remove(old);
    }

    public void MoveUp(Step step)
    {
        var at = Steps.IndexOf(step);
        if (at <= 0)
            return;
        Steps.RemoveAt(at);
        Steps.Insert(at - 1, step);
        Changed?.Invoke();
    }

    public void Add(Step step) { Steps.Add(step); Changed?.Invoke(); }

    public void Remove(Step step) { Steps.Remove(step); Changed?.Invoke(); }

    public void Add(Rule rule) { Rules.Add(rule); Changed?.Invoke(); }

    public void Remove(Rule rule) { Rules.Remove(rule); Changed?.Invoke(); }

    /// <summary>A text field changed. It is saved without drawing the page again.</summary>
    public void Edited() => Edit?.Invoke();

    public event Action? Edit;
}
