using System.Collections.Concurrent;
using System.Globalization;

namespace OtterKit;

/// <summary>
/// The pictures of one otter. Its file (helpmut.txt) holds the colours, poses, the layers of the face and the hats. A file
/// that starts with "like helpmut" takes all of that from him and only names other colours. "brim" says where hats end: the row
/// when it sits, the row and the column of the middle when it walks. "size" is for pictures of another width: the width and
/// the middle. "under" says what a colour of his clothes covers: an otter like him has its own fur there.
/// </summary>
public sealed class Otter
{
    /// <summary>Room above the ears for a hat.</summary>
    public const int Above = 12;

    /// <summary>The size of a sitting otter, without that room.</summary>
    public const int Width = 56, Height = 56;

    public const string RainHat = "rain", SunHat = "sun", PartyHat = "party";

    private const int ArmsOut = 72; // the width with both arms in the air

    private static readonly ConcurrentDictionary<string, Otter> _all = new();

    private readonly Dictionary<char, uint> _colors = [];
    private readonly Dictionary<string, string[]> _poses = [], _face = [], _hats = [];
    private readonly ConcurrentDictionary<(string, string?, bool), PixelSheet> _made = new();
    private readonly (int Row, int WalkRow, int WalkMiddle) _brim = (11, 7, 49);
    private readonly (int Width, int Middle)? _size;
    private readonly List<(char Letter, char Under)> _clothes;

    /// <summary>Helpmut, called Heli. His home is Feierabend, and he visits Dockhand.</summary>
    public static Otter Helpmut { get; } = Named("helpmut");

    /// <summary>Dockmar, who works at the harbor. His home is Dockhand, and he visits Feierabend.</summary>
    public static Otter Dockmar { get; } = Named("dockmar");

    /// <summary>The others of his tribe. Frido, with the teal scarf, comes first.</summary>
    public static IReadOnlyList<Otter> Tribe { get; } = [Named("frido"), Named("grey"), Named("dark"), Named("sand")];

    public static Otter Named(string name) => _all.GetOrAdd(name, static n => new Otter(n));

    public string Name { get; }

    /// <summary>The same otter further away, 38 rows high, for a key where two of them stand. It only has the poses for that.</summary>
    public Otter Small => Named(Name + "-small");

    private Otter(string name)
    {
        Name = name;
        using var stream = typeof(Otter).Assembly.GetManifestResourceStream($"otter.{name}.txt") ?? throw new ArgumentException($"There is no otter called {name}.", nameof(name));
        using var reader = new StreamReader(stream);
        List<string>? rows = null;
        Action? done = null;
        List<(char Letter, char Under)> clothes = [], bare = [];
        while (reader.ReadLine() is { } line)
        {
            var words = line.Split(' ');
            if (words.Length == 1)
            {
                rows!.Add(line);
                continue;
            }
            done?.Invoke();
            done = null;
            if (words[0] == "like")
            {
                var other = Named(words[1]);
                foreach (var (letter, color) in other._colors)
                    _colors[letter] = color;
                bare = other._clothes;
                (_poses, _face, _hats) = (other._poses, other._face, other._hats);
                continue;
            }
            if (words[0] == "brim")
            {
                var at = words[1..].Select(n => int.Parse(n, CultureInfo.InvariantCulture)).ToArray();
                _brim = (at[0], at[1], at[2]);
                continue;
            }
            if (words[0] == "under")
            {
                clothes.Add((words[1][0], words[2][0]));
                continue;
            }
            if (words[0] == "size")
            {
                _size = (int.Parse(words[1], CultureInfo.InvariantCulture), int.Parse(words[2], CultureInfo.InvariantCulture));
                continue;
            }
            if (words[0] == "color")
            {
                _colors[words[1][0]] = PixelSheet.Color(words[2]);
                continue;
            }
            var (list, into, picture, wide) = (new List<string>(), words[0] == "pose" ? _poses : words[0] == "face" ? _face : _hats, words[1], int.Parse(words[2], CultureInfo.InvariantCulture));
            rows = list;
            done = () => into[picture] = [.. list.Select(r => r.PadRight(wide, '.'))]; // rows end with their last pixel
        }
        done?.Invoke();
        _clothes = clothes;
        foreach (var (letter, under) in bare) // it doesn't borrow his clothes
            _colors[letter] = _colors[under];
    }

    public IReadOnlyCollection<string> Poses => _poses.Keys;

    public IReadOnlyCollection<string> Hats => _hats.Keys;

    private static bool Walks(string pose) => pose.StartsWith("walk", StringComparison.Ordinal);
    private static bool Lies(string pose) => pose.StartsWith("sleep", StringComparison.Ordinal);

    private int WidthOf(string pose) => pose[0] == '@' ? Width : _poses[pose][0].Length;

    /// <summary>
    /// The otter in one pose, with <see cref="Above"/> empty rows on top. <paramref name="middle"/> is the column to stand
    /// on a point with; the feet are on the last row.
    /// </summary>
    public PixelSheet Picture(string pose, out int middle, string? hat = null, bool left = false)
    {
        var wide = WidthOf(pose);
        var stands = wide == ArmsOut ? 33 : 25;
        middle = _size is { } own ? left ? wide - own.Middle : own.Middle : Walks(pose) || Lies(pose) ? wide / 2 : left ? wide - stands : stands;
        if (_made.Count > 160) // he can look in many directions
            _made.Clear();
        return _made.GetOrAdd((pose, hat, left), key =>
        {
            var (pose, hat, left) = key;
            var rows = pose[0] == '@' ? Looking(pose) : _poses[pose];
            var wide = WidthOf(pose);
            var sheet = new PixelSheet(wide, rows.Length + Above);
            void Art(string[] art, int x, int y)
            {
                for (var j = 0; j < art.Length; j++)
                    for (var i = 0; i < art[j].Length; i++)
                        if (_colors.TryGetValue(art[j][i], out var color))
                            sheet.Dot(left ? wide - 1 - i - x : i + x, Above + j + y, color);
            }
            Art(rows, 0, 0);
            if (hat is not null && !Lies(pose) && _hats.GetValueOrDefault(hat) is { } worn)
                Art(worn, (Walks(pose) ? _brim.WalkMiddle : _size?.Middle ?? (wide == ArmsOut ? 32 : 24)) - worn[0].Length / 2, (Walks(pose) ? _brim.WalkRow : _brim.Row + Bob(pose)) - worn.Length);
            return sheet;
        });
    }

    /// <summary>How much lower the head sits, so that a hat goes along.</summary>
    private static int Bob(string pose) => pose switch { "breath" or "paperd" or "parcel1" or "laugh" or "juice2" or "stretch" or "stretch2" => 1, "yawn" => -1, _ => 0 };

    private string[] Looking(string pose)
    {
        var at = pose[1..].Split(',').Select(n => int.Parse(n, CultureInfo.InvariantCulture)).ToArray();
        var (hx, hy) = (at[0], at[1]);
        var rows = _face["cream"].Length; // the head
        var bare = _face["bare"];
        var made = bare.Select(r => r.ToCharArray()).ToArray();
        void Lay(string layer, int dx, int dy)
        {
            var art = _face[layer];
            for (var j = 0; j < art.Length; j++)
                for (var i = 0; i < art[j].Length; i++)
                    if (art[j][i] != '.' && j + dy >= 0 && j + dy < rows && i + dx is >= 0 and < Width && bare[j + dy][i + dx] == 'f')
                        made[j + dy][i + dx] = art[j][i];
        }
        Lay("cream", hx, Math.Min(hy, 1));
        Lay("muzzle", hx, hy);
        Lay("cheeks", hx, hy);
        Lay("nose", (int)Math.Round(hx * 1.3), hy);
        Lay(at[4] == 1 ? "shut" : "eyes", at[2], at[3]);
        var whiskers = _face["whiskers"];
        for (var j = 0; j < whiskers.Length; j++)
            for (var i = 0; i < whiskers[j].Length; i++)
                if (whiskers[j][i] == 'w' && j + hy >= 0 && j + hy < made.Length && i + (int)Math.Round(hx * 0.4) is >= 0 and < Width and var x)
                    made[j + hy][x] = 'w';
        return [.. made.Select(r => new string(r))];
    }
}
