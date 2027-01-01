using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Path = Avalonia.Controls.Shapes.Path;
using static Treetop.Look;

namespace Treetop;

/// <summary>
/// The tree around the window: its trunk stands in the sidebar behind Buildegard, and its crown is the title bar.
/// A few large, smooth shapes in two tones each.
/// </summary>
internal static class Tree
{
    /// <summary>Where the middle of the trunk stands, a little right of the sidebar's middle.</summary>
    private const double Middle = 136;

    private static Path Part(string color) => new Path().Paint(Shape.FillProperty, color);

    /// <summary>How far the tree is along at each step of the first start.</summary>
    private static readonly double[] Grown = [0, .24, .34, .46, .6, .76, 1];

    /// <summary>Fills the sidebar. The branches stay at the top and the roots at the bottom, however tall the window is.</summary>
    public static Control Trunk()
    {
        var (dark, light, ground) = (Part("Bark"), Part("BarkLit"), Part("Leaf"));
        var young = new Canvas { Name = "Young", IsVisible = false, Children = { Circle(82, 100, 66, "LeafLit"), Circle(194, 92, 62, "Leaf"), Circle(138, 54, 88, "LeafLit"), Circle(160, 106, 46, "Leaf") } };
        var grows = new Canvas { Name = "Grows", Children = { dark, light, young } };
        var sprout = new Canvas { Name = "Sprout", IsVisible = false };
        var tree = new Canvas { Name = "Trunk", ClipToBounds = true, IsHitTestVisible = false, Children = { grows, sprout, ground } };
        tree.SizeChanged += (_, e) =>
        {
            var height = e.NewSize.Height;
            // Drawn for a height of 700: everything from 300 down moves with the lower edge.
            double Y(double y) => y < 300 ? y : height - (700 - y);
            dark.Data = Draw(Middle, Y, "M-92 700C-60 682 -48 646 -46 590C-40 470 -38 300 -40 200C-42 130 -56 100 -84 74L-50 50C-24 72 -10 90 -4 112C4 84 22 62 56 48L80 78C52 96 40 130 40 200C38 300 40 470 46 590C48 646 62 682 96 700Z");
            light.Data = Draw(Middle, Y, "M6 98C16 76 32 60 56 48L80 78C52 96 40 130 40 200C38 300 40 470 46 590C48 646 62 682 96 700L26 700C14 660 8 590 8 500Z");
            ground.Data = Draw(0, Y, "M0 700L0 692C32 684 70 684 105 690C140 696 178 696 210 690L210 700Z");
            grows.RenderTransformOrigin = new(Middle, height, RelativeUnit.Absolute);
            sprout.Children.Clear();
            var stem = Part("LeafLit");
            stem.Data = Draw(Middle, y => height - (700 - y), "M-2 690L-2 664L2 664L2 690ZM0 668C-14 670 -20 662 -21 654C-9 652 -1 657 0 668ZM0 666C13 667 20 659 21 650C9 649 0 654 0 666Z");
            sprout.Children.Add(stem);
        };
        return tree;

        static Ellipse Circle(double x, double y, double radius, string color)
        {
            var circle = new Ellipse { Width = radius * 2, Height = radius * 2 }.Paint(Shape.FillProperty, color);
            Canvas.SetLeft(circle, x - radius);
            Canvas.SetTop(circle, y - radius);
            return circle;
        }
    }

    /// <summary>Lets the tree stand as tall as the step of the first start, or fully grown without one.</summary>
    public static void Grow(Control trunk, int? step)
    {
        var parts = (Canvas)trunk;
        var grows = (Canvas)parts.Children[0];
        grows.Transitions ??= [new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = TimeSpan.FromSeconds(.6) }];
        var size = step is { } at ? Grown[at] : 1;
        // No tree yet at the first step, only a sprout.
        grows.IsVisible = size > 0;
        parts.Children[1].IsVisible = step == 0;
        grows.Children[2].IsVisible = step is > 0 and < 6;
        grows.RenderTransform = TransformOperations.Parse(FormattableString.Invariant($"scale({(size > 0 ? size : .2)})"));
    }

    /// <summary>The crown over the whole title bar, with the app's name in it. It lets the mouse through.</summary>
    public static Control Crown()
    {
        var (dark, light) = (Part("Leaf"), Part("LeafLit"));
        dark.Name = "Crown";
        light.Data = Geometry.Parse("M0 0L300 0C300 26 270 42 240 36C232 58 196 66 170 54C150 74 108 74 90 56C66 70 30 66 20 48C12 52 4 52 0 50Z");
        var name = new TextBlock { Text = "Treetop", FontFamily = Head, FontSize = 19, FontWeight = FontWeight.Bold, Foreground = Look.Paint("#F4F9F1") };
        Canvas.SetLeft(name, 22);
        Canvas.SetTop(name, 12);
        var crown = new Canvas
        {
            Height = 96, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
            Children = { dark, light, name },
        };
        crown.SizeChanged += (_, e) => dark.Data = Geometry.Parse(Band(e.NewSize.Width));
        return crown;
    }

    /// <summary>A slim band from the right edge to the thick part of the crown over the trunk.</summary>
    private static string Band(double width)
    {
        const double Start = 370; // where the fixed part of the crown begins
        var parts = Math.Max(1, (int)Math.Round((width - Start) / 180));
        var step = Math.Max(0, width - Start) / parts;
        var path = FormattableString.Invariant($"M0 0L{Math.Max(width, Start)} 0L{Math.Max(width, Start)} 31");
        for (var x = Start + step * parts; x > Start + 1; x -= step)
            path += FormattableString.Invariant($"C{x - step * .3} 38 {x - step * .7} 38 {x - step} 32");
        return path + "C345 50 300 54 270 46C258 70 214 82 182 70C160 92 108 94 84 76C58 90 18 86 0 70Z";
    }

    /// <summary>A path with only M, C, L and Z, moved sideways and with its heights mapped.</summary>
    private static Geometry Draw(double left, Func<double, double> y, string path)
    {
        var result = new System.Text.StringBuilder();
        var isX = true;
        var number = "";
        foreach (var c in path)
        {
            if (char.IsAsciiDigit(c) || c is '-' or '.')
            {
                number += c;
                continue;
            }
            Flush();
            result.Append(c);
            if (c is not ' ')
                isX = true;
        }
        Flush();
        return Geometry.Parse(result.ToString());

        void Flush()
        {
            if (number.Length == 0)
                return;
            var value = double.Parse(number, CultureInfo.InvariantCulture);
            result.Append((isX ? value + left : y(value)).ToString("0.#", CultureInfo.InvariantCulture));
            isX = !isX;
            number = "";
        }
    }
}
