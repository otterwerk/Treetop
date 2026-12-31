using System.IO.Compression;

namespace OtterKit;

/// <param name="Title">Display name ("Spotify"); the name itself for line icons.</param>
/// <param name="PathData">SVG path data on a 24-unit grid: lines to draw for a line icon, a shape to fill for a logo.</param>
/// <param name="BrandColor">The brand's colour as #RRGGBB, for logos only.</param>
public sealed record KitIcon(string Name, string Title, string[] Tags, string PathData, string? BrandColor)
{
    public bool IsBrand => BrandColor is not null;
}

/// <summary>
/// The icons that people choose from, shipped compressed inside the app and drawn as vectors:
/// <list type="bullet">
/// <item>Lucide line icons (ISC licence, Icons/Lucide-LICENSE.txt), about 2,500, named e.g. <c>"mic"</c>;</item>
/// <item>Simple Icons brand logos (CC0, Icons/SimpleIcons-*.md; the logos stay their owners' trademarks),
/// about 3,500, named e.g. <c>"brand:spotify"</c>.</item>
/// </list>
/// </summary>
public static class KitIcons
{
    public const string BrandPrefix = "brand:";

    private static readonly Lazy<Dictionary<string, KitIcon>> Loaded = new(Load);

    public static IReadOnlyCollection<KitIcon> All => Loaded.Value.Values;

    public static bool Contains(string? name) => Find(name) is not null;

    public static KitIcon? Find(string? name) => name is { Length: > 0 } && Loaded.Value.TryGetValue(name, out var icon) ? icon : null;

    /// <summary>The icons with these names. Unknown names are left out.</summary>
    public static IReadOnlyList<KitIcon> Named(IEnumerable<string> names) => [.. names.Select(Find).OfType<KitIcon>()];

    /// <summary>
    /// Icons whose name or tags contain every word of <paramref name="query"/>; name matches first.
    /// <paramref name="brands"/>: true for logos only, false for line icons only, null for both.
    /// </summary>
    public static IReadOnlyList<KitIcon> Search(string? query, int max = 200, bool? brands = null)
    {
        var words = (query ?? "").ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var pool = All.Where(e => brands is null || e.IsBrand == brands);
        if (words.Length == 0)
            return [.. pool.Take(max)];
        static string Key(KitIcon e) => e.IsBrand ? e.Name[BrandPrefix.Length..] + " " + e.Title.ToLowerInvariant() : e.Name;
        return
        [
            .. pool
                .Select(e => (Icon: e, Score: words.All(w => Key(e).Contains(w)) ? 0
                    : words.All(w => Key(e).Contains(w) || e.Tags.Any(t => t.Contains(w, StringComparison.OrdinalIgnoreCase))) ? 1 : 2))
                .Where(x => x.Score < 2)
                .OrderBy(x => x.Score).ThenBy(x => x.Icon.Name.Length).ThenBy(x => x.Icon.Name, StringComparer.Ordinal)
                .Take(max)
                .Select(x => x.Icon),
        ];
    }

    private static Dictionary<string, KitIcon> Load()
    {
        var result = new Dictionary<string, KitIcon>(StringComparer.OrdinalIgnoreCase);
        foreach (var parts in Lines("icons.lucide.txt.gz"))
        {
            if (parts.Length == 3)
                result[parts[0]] = new(parts[0], parts[0], parts[1].Length == 0 ? [] : parts[1].Split(','), parts[2], null);
        }
        foreach (var parts in Lines("icons.simple-icons.txt.gz"))
        {
            if (parts.Length == 4)
            {
                var names = parts[1].Split(',');
                result[BrandPrefix + parts[0]] = new(BrandPrefix + parts[0], names[0], names, parts[3], "#" + parts[2]);
            }
        }
        return result;
    }

    private static IEnumerable<string[]> Lines(string resource)
    {
        using var stream = typeof(KitIcons).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("Built-in icons are missing: " + resource);
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip);
        while (reader.ReadLine() is { } line)
            yield return line.Split('\t');
    }
}
