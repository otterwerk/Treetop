using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Treetop;

/// <summary>
/// Words etched into bark with a small knife. Every stroke is one or two straight slashes, pointed where the blade goes
/// in and out, never quite where a ruler would put them. Only the capitals the two carvings need, in English and German.
/// </summary>
internal sealed class Carved : Control
{
    private const double Size = 1.2, Gap = 2.6, Space = 1.5;

    /// <summary>Each letter's width and its slashes, four numbers each, on a grid 10 high.</summary>
    private static readonly Dictionary<char, (double Width, double[] Slashes)> Letters = new()
    {
        ['+'] = (5, [0, 5.6, 5.2, 5, 2.6, 2.4, 2.4, 8.2]),
        ['A'] = (6, [0, 10, 3.1, 0, 2.8, 0, 6, 10, 1, 6.8, 5, 6.2]),
        ['B'] = (5, [0, 0, .2, 10, 0, .2, 4.2, 1.4, 4.2, 1.4, .2, 4.8, .2, 4.8, 5, 6.8, 5, 6.8, 0, 10]),
        ['C'] = (5.5, [5.5, 1.2, 2.6, 0, 2.8, 0, 0, 3.2, 0, 3, .3, 7.4, .2, 7.2, 2.8, 10, 2.6, 10, 5.5, 8.4]),
        ['D'] = (5.5, [0, 0, .2, 10, 0, .2, 4, 1.6, 4, 1.4, 5.5, 5.2, 5.5, 4.8, 3.8, 8.8, 4, 8.8, 0, 10]),
        ['H'] = (5, [0, 0, .2, 10, 5, 0, 4.8, 10, 0, 5.6, 5, 4.4]),
        ['K'] = (5.5, [0, 0, .2, 10, 5, 0, .2, 6.2, 1.8, 4.6, 5.5, 10]),
        ['N'] = (5.5, [0, 10, .2, 0, .2, 0, 5.4, 10, 5.4, 10, 5.5, 0]),
        ['O'] = (6, [1.8, .3, 4.6, .4, 4.4, .2, 6, 3.6, 6, 3.4, 5.4, 8, 5.6, 7.8, 3.4, 10, 3.6, 10, 1, 8.8, 1.1, 9, 0, 5.6, 0, 6, .6, 2, .5, 2.2, 2.4, 0]),
        ['P'] = (5, [0, 0, .2, 10, 0, .3, 4.6, .9, 4.4, .6, 5, 3.6, 5, 3.4, .1, 5.8]),
        ['R'] = (5.5, [0, 0, .2, 10, 0, .3, 4.6, .9, 4.4, .6, 5, 3.4, 5, 3.2, .1, 5.6, 1.4, 5.2, 5.5, 10]),
        ['S'] = (5.5, [5.5, 1.2, 2.6, 0, 2.8, 0, 0, 2.6, 0, 2.4, 5, 6.4, 5, 6.2, 5, 8.6, 5.2, 8.4, 2.4, 10, 2.6, 10, 0, 8.8]),
        ['T'] = (6, [0, .8, 6, 0, 3, .2, 3.2, 10]),
        ['U'] = (5.5, [0, 0, .2, 7.6, .1, 7.4, 2.6, 10, 2.4, 10, 5, 8, 5, 8.4, 5.5, 0]),
    };

    private static readonly IBrush Lip = Look.Paint("#B4835A"), Edge = Look.Paint("#2B1809"), Wood = Look.Paint("#EBCB9C"), Bright = Look.Paint("#FFF0D4");

    private readonly string _words;
    private readonly Geometry _cuts;

    public Carved(string words)
    {
        _words = words.ToUpperInvariant();
        _cuts = Etch(_words);
        IsHitTestVisible = false;
    }

    /// <summary>Under the mouse the cut shows fresher wood.</summary>
    public bool Fresh
    {
        get;
        set
        {
            field = value;
            InvalidateVisual();
        }
    }

    private static double Wide(char letter) => Letters.TryGetValue(letter, out var found) ? found.Width : Space;

    private static Geometry Etch(string words)
    {
        var geometry = new StreamGeometry();
        using var path = geometry.Open();
        path.SetFillRule(FillRule.NonZero);
        var (x, count) = (0d, 0);
        foreach (var letter in words)
        {
            if (Letters.TryGetValue(letter, out var found))
            {
                var s = found.Slashes;
                for (var i = 0; i < s.Length; i += 4)
                {
                    var from = new Point(x + s[i], s[i + 1]) * Size;
                    var to = new Point(x + s[i + 2], s[i + 3]) * Size;
                    // A deep slash, and beside it a thin one where the blade caught.
                    Slash(from, to, 1.9, ++count);
                    Slash(from + new Point(.8, .3), to + new Point(.2, -.5), .8, ++count * 7);
                }
            }
            x += Wide(letter) + Gap;
        }
        return geometry;

        // A sliver from one point to the other: pointed ends that run a little too far, widest off the middle.
        void Slash(Point from, Point to, double wide, int seed)
        {
            var along = to - from;
            var length = Math.Sqrt(along.X * along.X + along.Y * along.Y);
            if (length < .1)
                return;
            var unit = along / length;
            var across = new Point(-unit.Y, unit.X);
            double Wobble(int n) => (seed * n % 11 - 5) / 10.0;
            var start = from - unit * (1 + Wobble(3));
            var end = to + unit * (1 + Wobble(5));
            var belly = .35 + Wobble(7) * .3;
            var middle = start + (end - start) * belly;
            path.BeginFigure(start, true);
            path.LineTo(middle + across * (wide / 2 + Wobble(2) * .4));
            path.LineTo(end);
            path.LineTo(middle - across * (wide / 2 - Wobble(9) * .3));
            path.EndFigure(true);
        }
    }

    protected override Size MeasureOverride(Size available) =>
        new((_words.Sum(c => Wide(c) + Gap) - Gap) * Size + 8, 10 * Size + 8);

    public override void Render(DrawingContext context)
    {
        // The lit lower lip, the shadow under the upper edge, then the bare wood.
        Pass(Lip, new Pen(Lip, .5), .9);
        Pass(Edge, new Pen(Edge, .9), -.8);
        Pass(Fresh ? Bright : Wood, null, 0);

        void Pass(IBrush brush, Pen? pen, double down)
        {
            using (context.PushTransform(Matrix.CreateTranslation(4, 4 + down)))
                context.DrawGeometry(brush, pen, _cuts);
        }
    }
}
