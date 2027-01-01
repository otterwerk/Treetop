using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Treetop;

/// <summary>
/// Words scratched into bark with a knife: pale wood in each stroke, the shadow of its upper edge, and light on the
/// lower one. The lettering is Rock Salt, which looks cut by hand.
/// </summary>
internal sealed class Carved : Control
{
    private static readonly FontFamily Hand = new("avares://Treetop/Assets/Fonts#Rock Salt");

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

    private FormattedText Words() => new(_words, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Hand), 11.5, Brushes.Black);

    private static Pen Knife(string color, double width) => new(Look.Paint(color), width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    protected override Size MeasureOverride(Size available)
    {
        var words = Words();
        return new(Math.Ceiling(words.Width) + 6, 22);
    }

    public override void Render(DrawingContext context)
    {
        var words = Words();
        // The hand's letters stand in a tall line. They are set by what they really cover.
        if (words.BuildGeometry(default) is not { } letters)
            return;
        var covered = letters.Bounds;
        var at = new Point((Bounds.Width - covered.Width) / 2 - covered.X, (Bounds.Height - covered.Height) / 2 - covered.Y);
        // From the back: the lit lower lip, the dark upper edge, and the bare wood.
        Pass(Knife("#C0915F", 1.8), null, 1.1);
        Pass(Knife("#2B1809", 2), null, -.6);
        var wood = Look.Paint(Fresh ? "#FBE6C2" : "#E6C494");
        Pass(Knife(Fresh ? "#FBE6C2" : "#E6C494", .5), wood, .2);

        void Pass(Pen pen, IBrush? fill, double down)
        {
            using (context.PushTransform(Matrix.CreateTranslation(at.X, at.Y + down)))
                context.DrawGeometry(fill, pen, letters);
        }
    }
}
