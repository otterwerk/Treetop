using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Treetop;

/// <summary>
/// Words cut into bark with a knife, stroke by stroke: pale wood in each groove, the shadow of its upper edge, and light
/// on the lower one. Only the letters the two carvings need, in English and German.
/// </summary>
internal sealed class Carved : Control
{
    private const double Size = 1.25, Gap = 2.6;

    /// <summary>Each letter as knife strokes on a grid with the baseline at 10, and its width.</summary>
    private static readonly Dictionary<char, (double Width, Geometry? Strokes)> Letters = new()
    {
        [' '] = (1.5, null),
        ['+'] = (6, Cut("M0 6.5L6 6.5M3 3.5L3 9.5")),
        ['c'] = (5, Cut("M5 4L3.5 3L1.5 3L0 4.5L0 8.5L1.5 10L3.5 10L5 9")),
        ['d'] = (5, Cut("M5 0L5 10M5 4L3.5 3L1.5 3L0 4.5L0 8.5L1.5 10L3.5 10L5 9")),
        ['e'] = (5, Cut("M0 6.5L5 6.5L5 4.5L3.5 3L1.5 3L0 4.5L0 8.5L1.5 10L4.5 10")),
        ['i'] = (.5, Cut("M0 3L0 10M0 0L0 .6")),
        ['k'] = (4.5, Cut("M0 0L0 10M4.5 3L0 7.2M1.6 6L4.5 10")),
        ['l'] = (.5, Cut("M0 0L0 10")),
        ['n'] = (5, Cut("M0 3L0 10M0 5L2 3L3.5 3L5 4.5L5 10")),
        ['o'] = (5, Cut("M1.5 3L3.5 3L5 4.5L5 8.5L3.5 10L1.5 10L0 8.5L0 4.5Z")),
        ['p'] = (5, Cut("M0 3L0 13M0 4L1.5 3L3.5 3L5 4.5L5 8.5L3.5 10L1.5 10L0 9")),
        ['r'] = (4, Cut("M0 3L0 10M0 5L2 3L4 3")),
        ['t'] = (4, Cut("M1.5 1L1.5 8.5L3 10L4.5 10M0 3L4 3")),
        ['u'] = (5, Cut("M0 3L0 8.5L1.5 10L3 10L5 8M5 3L5 10")),
        ['L'] = (5, Cut("M0 0L0 10L5 10")),
        ['P'] = (5, Cut("M0 10L0 0L3.5 0L5 1.5L5 4L3.5 5.5L0 5.5")),
    };

    private readonly string _words;

    public Carved(string words)
    {
        _words = words;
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

    private static Geometry Cut(string strokes) => Geometry.Parse(strokes);

    private static Pen Knife(string color, double width) => new(Look.Paint(color), width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    protected override Size MeasureOverride(Size available) =>
        new((_words.Sum(c => Letters.GetValueOrDefault(c).Width + Gap) - Gap) * Size + 6, 13 * Size + 6);

    public override void Render(DrawingContext context)
    {
        // From the back: the lit lower lip, the dark upper edge, the bare wood, and the shade that falls into the groove.
        Pass(Knife("#C0915F", 2.5), 1.1);
        Pass(Knife("#2B1809", 2.6), -.6);
        Pass(Knife(Fresh ? "#FBE6C2" : "#DDB887", 1.5), .2);

        void Pass(Pen pen, double down)
        {
            var x = 0d;
            foreach (var letter in _words)
            {
                var (width, strokes) = Letters.GetValueOrDefault(letter);
                if (strokes is not null)
                {
                    using (context.PushTransform(Matrix.CreateScale(Size, Size) * Matrix.CreateTranslation(3 + x * Size, 3 + down)))
                        context.DrawGeometry(null, pen, strokes);
                }
                x += width + Gap;
            }
        }
    }
}
