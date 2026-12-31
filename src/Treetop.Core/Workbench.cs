namespace Treetop.Core;

/// <summary>
/// The builds on this PC and what can be done with them. For now it only pretends: nothing is downloaded,
/// started or deleted outside the app.
/// </summary>
public sealed class Workbench
{
    public List<Build> Builds { get; } = [];
    public List<Rule> Rules { get; } = [];
    public List<Step> Steps { get; } = [];
    public string Folder { get; set; } = @"D:\Versions";

    /// <summary>Only one build runs at a time, because all of them use the same ports.</summary>
    public Build? Running { get; private set; }

    public event Action? Changed;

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

    public void Download(Build build)
    {
        if (build.State != State.NotHere)
            return;
        (build.State, build.Percent) = (State.Downloading, 0);
        Changed?.Invoke();
    }

    public void Cancel(Build build)
    {
        if (build.State != State.Downloading)
            return;
        build.State = State.NotHere;
        Changed?.Invoke();
    }

    /// <summary>Takes the files off this PC. The build stays in the list and can be downloaded again.</summary>
    public void Delete(Build build)
    {
        if (build == Running || build.State != State.Ready)
            return;
        build.State = State.NotHere;
        Changed?.Invoke();
    }

    /// <summary>Lets running downloads get further.</summary>
    public void Tick(int percent = 7)
    {
        var loading = Builds.Where(b => b.State == State.Downloading).ToList();
        if (loading.Count == 0)
            return;
        foreach (var build in loading)
        {
            build.Percent = Math.Min(100, build.Percent + percent);
            if (build.Percent < 100)
                continue;
            build.State = State.Ready;
            Trim(build.Line);
        }
        Changed?.Invoke();
    }

    /// <summary>Keeps the newest builds of a release line, as many as its rule says. The running one is never removed.</summary>
    private void Trim(string line)
    {
        if (Rules.FirstOrDefault(r => r.Folder == line) is not { } rule)
            return;
        // The list has the newest first.
        foreach (var old in Builds.Where(b => b.Line == line && b.State == State.Ready).Skip(Math.Max(1, rule.Keep)))
            if (old != Running)
                old.State = State.NotHere;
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
}
