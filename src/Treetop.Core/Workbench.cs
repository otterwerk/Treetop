namespace Treetop.Core;

/// <summary>
/// The builds on this PC and what can be done with them. It is used from one thread only, the window's.
/// </summary>
public sealed class Workbench(Product product, IProcesses processes)
{
    private readonly SemaphoreSlim _oneAtATime = new(1);
    private readonly Dictionary<Build, CancellationTokenSource> _loading = [];
    private bool _checking;

    public Product Product { get; } = product;
    public List<Build> Builds => Product.Builds;
    public List<Rule> Rules => Product.Rules;
    public List<Step> Steps => Product.Steps;

    /// <summary>Stops the products that can't run beside this one. False when one of them didn't end.</summary>
    public Func<Task<bool>>? MakeRoom { get; set; }
    private bool _makingRoom;

    /// <summary>Set once Azure DevOps is connected.</summary>
    public IBuildSource? Source { get; set; }

    /// <summary>Only one build runs at a time, because all of them use the same ports.</summary>
    public Build? Running => Builds.FirstOrDefault(b => b.Line == Product.RunningLine && b.Name == Product.RunningName);

    /// <summary>Starting or stopping is under way.</summary>
    public bool Busy { get; private set; }

    public bool IsAlive(Step step) => Product.Programs.Any(p => p.Step == step.Name && processes.Alive(p));

    /// <summary>Programs that did not end when asked to.</summary>
    public bool Stuck { get; private set; }

    /// <summary>How long a program gets to end, and a port to open.</summary>
    public TimeSpan Patience { get; set; } = TimeSpan.FromSeconds(20);
    public TimeSpan PortPatience { get; set; } = TimeSpan.FromMinutes(2);

    private CancellationTokenSource? _starting;

    /// <summary>What went wrong last, in the app's language.</summary>
    public string? Problem { get; private set; }

    public DateTimeOffset? Checked { get; private set; }

    /// <summary>Something that is worth saving changed.</summary>
    public event Action? Changed;

    /// <summary>A download got further.</summary>
    public event Action? Progressed;

    public string FolderOf(Build build) => Folders.Of(Product.Folder, build.Line, build.Name);

    /// <summary>Makes the list match the disk, after a start of the app: folders may be gone.</summary>
    public void Look()
    {
        foreach (var build in Builds.Where(b => !_loading.ContainsKey(b)))
            build.State = Folders.IsOurs(FolderOf(build)) ? State.Ready : State.NotHere;
        Changed?.Invoke();
    }

    /// <summary>The release lines: the rules' folders and whatever builds are there.</summary>
    public List<string> Lines =>
        [.. Rules.Select(r => r.Folder).Concat(Builds.Select(b => b.Line)).Where(l => Folders.Safe(l) is not null).Distinct()];

    public LineSettings? Differences(string line) => Product.Lines.GetValueOrDefault(line);

    public List<(Step Item, Origin Origin)> StepsOf(string line) => Items.Of(Steps, Differences(line)?.Steps);

    public List<(Change Item, Origin Origin)> ChangesOf(string line) => Items.Of(Product.Changes, Differences(line)?.Changes);

    private LineSettings Line(string line) => Product.Lines.TryGetValue(line, out var found) ? found : Product.Lines[line] = new();

    private static Differences<T> Part<T>(LineSettings line) where T : class, IItem =>
        (Differences<T>)(typeof(T) == typeof(Step) ? (object)line.Steps : line.Changes);

    private List<T> Default<T>() where T : class, IItem => (List<T>)(typeof(T) == typeof(Step) ? (object)Steps : Product.Changes);

    /// <summary>Gives a line its own copy of a default item, to be changed.</summary>
    public void ChangeFor<T>(string line, T item) where T : class, IItem
    {
        var part = Part<T>(Line(line));
        part.Off.Remove(item.Id);
        if (part.Own.All(o => o.Id != item.Id))
            part.Own.Add(Copy(item));
        Changed?.Invoke();
    }

    public void OffFor<T>(string line, T item) where T : class, IItem
    {
        var part = Part<T>(Line(line));
        part.Own.RemoveAll(o => o.Id == item.Id);
        if (!part.Off.Contains(item.Id))
            part.Off.Add(item.Id);
        Changed?.Invoke();
    }

    public void AddFor<T>(string line, T item) where T : class, IItem
    {
        Part<T>(Line(line)).Own.Add(item);
        Changed?.Invoke();
    }

    /// <summary>Back to the default for a changed or switched off item; an item only this line has is removed.</summary>
    public void UseDefault<T>(string line, T item) where T : class, IItem
    {
        if (Differences(line) is not { } settings)
            return;
        var part = Part<T>(settings);
        part.Own.RemoveAll(o => o.Id == item.Id);
        part.Off.Remove(item.Id);
        Tidy<T>(line);
        Changed?.Invoke();
    }

    /// <summary>Moves an item one place up on this line only. The default and the other lines stay as they are.</summary>
    public void MoveUpFor<T>(string line, T item) where T : class, IItem
    {
        var part = Part<T>(Line(line));
        var ids = Items.Of(Default<T>(), part).Select(x => x.Item.Id).ToList();
        var at = ids.IndexOf(item.Id);
        if (at > 0)
        {
            (ids[at - 1], ids[at]) = (ids[at], ids[at - 1]);
            part.Order = ids;
        }
        Tidy<T>(line);
        Changed?.Invoke();
    }

    /// <summary>The line starts in the order of the default again. Its other differences stay.</summary>
    public void DefaultOrder<T>(string line) where T : class, IItem
    {
        if (Differences(line) is not { } settings)
            return;
        Part<T>(settings).Order.Clear();
        Tidy<T>(line);
        Changed?.Invoke();
    }

    /// <summary>Forgets an order that says nothing anymore, and a line that differs in nothing.</summary>
    private void Tidy<T>(string line) where T : class, IItem
    {
        if (Differences(line) is not { } settings)
            return;
        var part = Part<T>(settings);
        if (part.Order.Count > 0)
        {
            var natural = Items.Of(Default<T>(), new Differences<T> { Own = part.Own, Off = part.Off }).Select(x => x.Item.Id).ToList();
            part.Order.RemoveAll(id => !natural.Contains(id));
            if (Items.Of(Default<T>(), part).Select(x => x.Item.Id).SequenceEqual(natural))
                part.Order.Clear();
        }
        if (!settings.Any)
            Product.Lines.Remove(line);
    }

    /// <summary>A default item is gone, so no line can differ on it any more.</summary>
    private void Dropped<T>(T item, T? next) where T : class, IItem
    {
        foreach (var (name, settings) in Product.Lines.ToList())
        {
            var part = Part<T>(settings);
            part.Own.RemoveAll(o => o.Id == item.Id);
            part.Off.Remove(item.Id);
            foreach (var added in part.Own.Where(o => o.Before == item.Id))
                added.Before = next?.Id ?? "";
            Tidy<T>(name);
        }
    }

    private static T Copy<T>(T item) => System.Text.Json.JsonSerializer.Deserialize<T>(System.Text.Json.JsonSerializer.Serialize(item))!;

    /// <summary>Stops what runs and starts the programs of <paramref name="build"/> from top to bottom.</summary>
    public async Task Start(Build build)
    {
        if (Busy || build.State != State.Ready)
            return;
        var mine = StepsOf(build.Line).Where(s => s.Origin != Origin.Off).Select(s => s.Item).ToList();
        if (mine.Count == 0)
            return;
        if (_makingRoom)
            return;
        _makingRoom = true;
        try
        {
            if (MakeRoom is not null && !await MakeRoom())
                return;
            if (Running is not null && !await Stop())
                return;
        }
        finally
        {
            _makingRoom = false;
        }
        var folder = FolderOf(build);
        var steps = mine.Where(s => s.Program.Trim().Length > 0).ToList();
        // A setup file may come from somebody else, so only programs inside the build are started.
        var outside = steps.FirstOrDefault(s => !Path.GetFullPath(ProgramOf(folder, s)).StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        if (outside is not null)
        {
            Problem = Texts.T($"{outside.Program} is not inside the version's folder.", $"{outside.Program} liegt nicht im Ordner der Version.");
            Changed?.Invoke();
            return;
        }
        var missing = steps.FirstOrDefault(s => !File.Exists(ProgramOf(folder, s)));
        if (steps.Count == 0 || missing is not null)
        {
            Problem = missing is null
                ? Texts.T("Add your programs under Start order first.", "Trage zuerst deine Programme unter Startreihenfolge ein.")
                : Texts.T($"{build.Name} has no {missing.Program}.", $"{build.Name} hat kein {missing.Program}.");
            Changed?.Invoke();
            return;
        }
        (Busy, Problem, Stuck) = (true, null, false);
        (Product.RunningLine, Product.RunningName) = (build.Line, build.Name);
        Product.Programs.Clear();
        _starting = new();
        Changed?.Invoke();
        try
        {
            // Again at every start, so a change to your files counts right away.
            Folders.CopyMyFiles(Product.Folder, build.Line, folder);
            if (Product.FixedFolder.Trim() is { Length: > 0 } fixedFolder)
            {
                // From here on the build is used through the fixed folder, also in {build}.
                var link = Path.GetFullPath(Environment.ExpandEnvironmentVariables(fixedFolder), Product.Folder);
                Folders.Link(link, Path.GetFullPath(folder));
                folder = link;
            }
            await MakeChanges(build, folder, _starting.Token);
            foreach (var step in steps)
            {
                Product.Programs.Add(processes.Start(step, ProgramOf(folder, step)));
                Changed?.Invoke();
                await WaitFor(step, Product.Programs[^1], _starting.Token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Problem = e.Message;
        }
        finally
        {
            Busy = false;
            Forget();
            Changed?.Invoke();
        }
    }

    private async Task MakeChanges(Build build, string folder, CancellationToken stop)
    {
        var admin = new List<Change>();
        foreach (var change in Changes.For(ChangesOf(build.Line).Where(c => c.Origin != Origin.Off).Select(c => c.Item), folder, build.Line, build.Name, Product.Name))
        {
            stop.ThrowIfCancellationRequested();
            if (change.Kind == ChangeKind.Script)
            {
                await Changes.Run(change.Target, change.Value, folder, build.Line, build.Name, Product.Name, stop);
                continue;
            }
            try
            {
                Changes.Apply(change);
            }
            catch (UnauthorizedAccessException)
            {
                // ProgramData and HKLM often need an administrator. They are done together, with one question.
                admin.Add(change);
            }
        }
        if (admin.Count > 0)
            await processes.ApplyAsAdmin(admin);
    }

    private static string ProgramOf(string folder, Step step) =>
        Path.Combine(folder, step.Program.Trim().Replace('\\', Path.DirectorySeparatorChar));

    private async Task WaitFor(Step step, Started program, CancellationToken stop)
    {
        if (step.Wait == Wait.Seconds)
            await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(step.WaitFor, 0, 600)), stop);
        if (step.Wait != Wait.Port)
            return;
        var until = DateTime.UtcNow + PortPatience;
        while (!await processes.PortOpen(step.WaitFor))
        {
            stop.ThrowIfCancellationRequested();
            if (!processes.Alive(program))
                throw new IOException(Texts.T($"{step.Name} ended before port {step.WaitFor} opened.", $"{step.Name} wurde beendet, bevor Port {step.WaitFor} offen war."));
            if (DateTime.UtcNow > until)
                throw new IOException(Texts.T($"Port {step.WaitFor} of {step.Name} didn't open.", $"Port {step.WaitFor} von {step.Name} ging nicht auf."));
            await Task.Delay(500, stop);
        }
    }

    /// <summary>Ends the programs from bottom to top. False when one is still running.</summary>
    public async Task<bool> Stop(bool hard = false)
    {
        // Stopping while a start waits ends the start first.
        _starting?.Cancel();
        (Problem, Stuck) = (null, false);
        var wasBusy = Busy;
        Busy = true;
        Changed?.Invoke();
        try
        {
            foreach (var program in Enumerable.Reverse(Product.Programs.ToList()))
            {
                if (!processes.Alive(program))
                    continue;
                try
                {
                    await processes.Stop(program, hard);
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
                {
                    // Such as a "no" to the question of Windows.
                    Problem = $"{program.Step}: {e.Message}";
                }
                var until = DateTime.UtcNow + Patience;
                while (processes.Alive(program) && DateTime.UtcNow < until)
                    await Task.Delay(100);
                if (processes.Alive(program))
                {
                    Problem ??= Texts.T($"{program.Step} is still running.", $"{program.Step} läuft noch.");
                    Stuck = true;
                    return false;
                }
            }
            return true;
        }
        finally
        {
            Busy = wasBusy && _starting is { IsCancellationRequested: false };
            Forget();
            Changed?.Invoke();
        }
    }

    /// <summary>Sees whether programs have ended on their own. Draws again when something changed.</summary>
    public void Watch()
    {
        if (Busy || Product.Programs.Count == 0)
            return;
        var alive = Product.Programs.Count(processes.Alive);
        if (alive == Product.Programs.Count)
            return;
        Forget();
        Changed?.Invoke();
    }

    private void Forget()
    {
        Product.Programs.RemoveAll(p => !processes.Alive(p));
        if (Product.Programs.Count == 0 && !Busy)
            (Product.RunningLine, Product.RunningName, Stuck) = ("", "", false);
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
                await Download(build, byHand: false);
        }
        finally
        {
            _checking = false;
            Changed?.Invoke();
        }
    }

    public bool Checking => _checking;

    public async Task Download(Build build, bool byHand = true)
    {
        if (build.State != State.NotHere || Source is not { } source || Rules.FirstOrDefault(r => r.Folder == build.Line) is not { } rule)
            return;
        // An empty or half typed folder in the settings must not put builds wherever Treetop happens to run.
        if (!Path.IsPathFullyQualified(Product.Folder))
        {
            Problem = Texts.T("Under Settings, give a whole path for the versions, like C:\\Treetop.", "Gib in den Einstellungen einen ganzen Pfad für die Versionen an, etwa C:\\Treetop.");
            Changed?.Invoke();
            return;
        }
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
                await Folders.Make(FolderOf(build), async folder =>
                {
                    await source.Fetch(build.Run, rule, folder, percent, stop.Token);
                    await Task.Run(() => Folders.Unwrap(folder), stop.Token);
                    Folders.CopyMyFiles(Product.Folder, build.Line, folder);
                });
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
        {
            build.ByHand = byHand;
            Trim(rule);
        }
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
        (build.Deleted, build.ByHand) = (true, false);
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
        var here = Builds.Where(b => b.Line == rule.Folder && b.State == State.Ready && !b.ByHand).OrderByDescending(b => b.Run).ToList();
        foreach (var old in here.Skip(Math.Max(1, rule.Keep)).Where(b => b != Running))
            Remove(old);
    }

    /// <summary>Takes rules and start order from a setup file. What you had is replaced.</summary>
    public void Take(SetupFile file)
    {
        Product.Rules = file.Rules;
        Product.Steps = file.Steps;
        // Changes from somebody else stay off until you have looked at them.
        foreach (var change in file.Changes.Concat(file.Lines.Values.SelectMany(l => l.Changes.Own)))
            change.On = false;
        Product.Changes = file.Changes;
        Product.Lines = file.Lines;
        Changed?.Invoke();
    }

    public void Add(Change change) { Product.Changes.Add(change); Changed?.Invoke(); }

    public void Remove(Change change)
    {
        var at = Product.Changes.IndexOf(change);
        if (at < 0)
            return;
        Product.Changes.RemoveAt(at);
        Dropped(change, Product.Changes.ElementAtOrDefault(at));
        Changed?.Invoke();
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

    public void Remove(Step step)
    {
        var at = Steps.IndexOf(step);
        if (at < 0)
            return;
        Steps.RemoveAt(at);
        Dropped(step, Steps.ElementAtOrDefault(at));
        Changed?.Invoke();
    }

    public void Add(Rule rule) { Rules.Add(rule); Changed?.Invoke(); }

    public void Remove(Rule rule) { Rules.Remove(rule); Changed?.Invoke(); }

    /// <summary>A text field changed. It is saved without drawing the page again.</summary>
    public void Edited() => Edit?.Invoke();

    public event Action? Edit;
}
