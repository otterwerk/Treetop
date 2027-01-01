namespace Treetop.Core;

/// <summary>A step or a change. The default has them in order, and a release line may differ.</summary>
public interface IItem
{
    /// <summary>A line's item with the id of a default item stands in its place.</summary>
    string Id { get; set; }
    /// <summary>For an item only one line has: the default item it comes before, or empty for the end.</summary>
    string Before { get; set; }
}

/// <summary>How one release line differs from the default.</summary>
public sealed class Differences<T> where T : class, IItem
{
    /// <summary>Changed default items and items only this line has.</summary>
    public List<T> Own { get; set; } = [];
    /// <summary>The ids of default items this line leaves out.</summary>
    public List<string> Off { get; set; } = [];
    /// <summary>The ids in this line's own order. Empty while the line follows the order of the default.</summary>
    public List<string> Order { get; set; } = [];
}

public sealed class LineSettings
{
    public Differences<Step> Steps { get; set; } = new();
    public Differences<Change> Changes { get; set; } = new();

    [System.Text.Json.Serialization.JsonIgnore]
    public bool Any => Steps.Own.Count + Steps.Off.Count + Changes.Own.Count + Changes.Off.Count + Steps.Order.Count + Changes.Order.Count > 0;
}

public enum Origin { Default, Changed, Added, Off }

public static class Items
{
    public static string NewId() => Guid.NewGuid().ToString("N")[..10];

    /// <summary>What a line has, in order: the default, with the line's differences.</summary>
    public static List<(T Item, Origin Origin)> Of<T>(IReadOnlyList<T> defaults, Differences<T>? line) where T : class, IItem
    {
        if (line is null)
            return [.. defaults.Select(d => (d, Origin.Default))];
        var ids = defaults.Select(d => d.Id).ToHashSet();
        var added = line.Own.Where(o => !ids.Contains(o.Id)).ToList();
        var result = new List<(T, Origin)>();
        foreach (var item in defaults)
        {
            result.AddRange(added.Where(a => a.Before == item.Id).Select(a => (a, Origin.Added)));
            if (line.Off.Contains(item.Id))
                result.Add((item, Origin.Off));
            else if (line.Own.FirstOrDefault(o => o.Id == item.Id) is { } own)
                result.Add((own, Origin.Changed));
            else
                result.Add((item, Origin.Default));
        }
        result.AddRange(added.Where(a => !ids.Contains(a.Before)).Select(a => (a, Origin.Added)));
        return line.Order.Count == 0 ? result : Sorted(result, line.Order);
    }

    /// <summary>The line's own order. What it doesn't name yet, such as a new default item, follows its neighbour.</summary>
    private static List<(T Item, Origin Origin)> Sorted<T>(List<(T Item, Origin Origin)> items, List<string> order) where T : class, IItem
    {
        var result = order.SelectMany(id => items.Where(x => x.Item.Id == id).Take(1)).ToList();
        for (var i = 0; i < items.Count; i++)
            if (!order.Contains(items[i].Item.Id))
                result.Insert(i == 0 ? 0 : result.FindIndex(x => x.Item.Id == items[i - 1].Item.Id) + 1, items[i]);
        return result;
    }
}
