namespace Treetop.Core;

/// <summary>All products, each with its own workbench, and which of them may run at the same time.</summary>
public sealed class Grove
{
    private readonly IProcesses _processes;
    private readonly List<Workbench> _benches = [];

    public Grove(Setup setup, IProcesses processes)
    {
        (Setup, _processes) = (setup, processes);
        foreach (var product in setup.Products)
            Tend(product);
    }

    public Setup Setup { get; }
    public IReadOnlyList<Workbench> Benches => _benches;

    /// <summary>The products that were stopped to make room, until the next start.</summary>
    public string? Note { get; private set; }

    /// <summary>Something that is worth saving changed.</summary>
    public event Action? Changed;
    /// <summary>A download got further.</summary>
    public event Action? Progressed;
    /// <summary>A setting was edited. It is saved without drawing the page again.</summary>
    public event Action? Edit;

    public void Edited() => Edit?.Invoke();

    private Workbench Tend(Product product)
    {
        var bench = new Workbench(product, _processes);
        bench.Changed += () => Changed?.Invoke();
        bench.Progressed += () => Progressed?.Invoke();
        bench.Edit += Edited;
        bench.MakeRoom = () => MakeRoom(bench);
        _benches.Add(bench);
        return bench;
    }

    /// <summary>A new product, whose versions go into a folder that no other product uses.</summary>
    public Workbench Add(string name, string? folder = null)
    {
        var product = new Product { Name = name };
        product.Folder = folder ?? FreeFolder(name);
        Setup.Products.Add(product);
        var bench = Tend(product);
        Changed?.Invoke();
        return bench;
    }

    private string FreeFolder(string name)
    {
        var root = Path.Combine(Store.Home, "_products", Folders.Safe(name) ?? "product");
        var folder = root;
        for (var n = 2; Setup.Products.Any(p => string.Equals(p.Folder, folder, StringComparison.OrdinalIgnoreCase)); n++)
            folder = $"{root}-{n}";
        return folder;
    }

    /// <summary>Forgets a product. Its versions stay on the disk. The last one and a running one stay.</summary>
    public bool Remove(Workbench bench)
    {
        if (_benches.Count < 2 || bench.Busy || bench.Product.Programs.Count > 0)
            return false;
        foreach (var build in bench.Builds.ToList())
            bench.Cancel(build);
        _benches.Remove(bench);
        Setup.Products.Remove(bench.Product);
        Setup.Together.RemoveAll(pair => pair.Split('|').Contains(bench.Product.Id));
        Changed?.Invoke();
        return true;
    }

    private static string Pair(Product a, Product b) =>
        string.CompareOrdinal(a.Id, b.Id) < 0 ? $"{a.Id}|{b.Id}" : $"{b.Id}|{a.Id}";

    public bool Together(Product a, Product b) => Setup.Together.Contains(Pair(a, b));

    public void SetTogether(Product a, Product b, bool together)
    {
        Setup.Together.Remove(Pair(a, b));
        if (together)
            Setup.Together.Add(Pair(a, b));
        Edited();
    }

    private async Task<bool> MakeRoom(Workbench starting)
    {
        Note = null;
        var stopped = new List<string>();
        foreach (var other in _benches.Where(b => b != starting && !Together(starting.Product, b.Product)).ToList())
        {
            if (!other.Busy && other.Product.Programs.Count == 0)
                continue;
            if (!await other.Stop())
            {
                Note = Texts.T($"{other.Product.Name} is still running, so {starting.Product.Name} wasn't started.",
                    $"{other.Product.Name} läuft noch, deshalb wurde {starting.Product.Name} nicht gestartet.");
                Changed?.Invoke();
                return false;
            }
            stopped.Add(other.Product.Name);
        }
        if (stopped.Count > 0)
        {
            var names = string.Join(", ", stopped);
            Note = Texts.T($"Stopped {names}, which can't run together with {starting.Product.Name}. You can change that under Products.",
                $"{names} beendet, weil es nicht zusammen mit {starting.Product.Name} läuft. Das änderst du unter Produkte.");
            Changed?.Invoke();
        }
        return true;
    }

    public void Look()
    {
        foreach (var bench in _benches)
            bench.Look();
    }

    public void Watch()
    {
        foreach (var bench in _benches)
            bench.Watch();
    }

    public async Task Check()
    {
        foreach (var bench in _benches.ToList())
            await bench.Check();
    }
}
