using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

namespace OtterKit.Ui;

/// <summary>Who makes the app: the sleeping otter of Otterwerk and a line, for the end of the settings. A click opens the page.</summary>
public sealed class MadeByOtters : Panel
{
    public const string Page = "https://github.com/otterwerk";

    public MadeByOtters(UpdateLook look)
    {
        void Show()
        {
            var c = look.Colors();
            var line = new TextBlock
            {
                Text = look.T("An Otterwerk app. Made by otters, with love.", "Eine App von Otterwerk. Von Ottern gemacht, mit Liebe."),
                Foreground = c.Dim, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
            };
            var otter = new SleepingOtter { Margin = new(0, 0, 10, 0) };
            DockPanel.SetDock(otter, Dock.Left);
            var button = UpdateView.Plain("MadeByOtters", new DockPanel { Children = { otter, line } }, () => _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri(Page)),
                Brushes.Transparent, c.Soft, null, new(look.Corner), new(8, 6));
            button.HorizontalAlignment = HorizontalAlignment.Left;
            Children.Clear();
            Children.Add(button);
        }

        Margin = new(-9, 8, 0, 0); // the otter stands in line with the text above, not the button's edge
        ActualThemeVariantChanged += (_, _) => Show();
        Show();
    }
}

/// <summary>The otter of Otterwerk's logo, curled up as its O. Drawn from the same shapes as the logo's files.</summary>
public sealed class SleepingOtter : Control
{
    private static readonly IBrush Cream = Paint(0xF6E7CB), Ink = Paint(0x3F2617), Brown = Paint(0x8A5630), OnDark = Paint(0xB27A45);
    private static readonly IPen Eye = new ImmutablePen(Ink.ToImmutable(), 3.6, null, PenLineCap.Round), Ear = new ImmutablePen(Ink.ToImmutable(), 3.4, null, PenLineCap.Round);

    private static readonly Geometry Body = Geometry.Parse(
        "M74.3 21.9L77.8 24.9L80.9 28.4L83.6 32.2L85.8 36.3L87.5 40.6L88.7 45.1L89.4 49.7L89.5 54.4L89.0 59.0L88.1 63.6L86.6 68.0L84.5 72.1L82.1 76.1L79.1 79.7L75.8 82.9L72.1 85.7" +
        "L68.1 88.1L63.8 90.0L59.4 91.4L54.8 92.2L50.2 92.5L45.5 92.2L40.9 91.4L36.5 90.1L32.2 88.3L28.2 85.9L24.5 83.1L21.1 79.9L18.1 76.4L15.6 72.5L13.6 68.3L12.0 63.9L11.0 59.3" +
        "L10.5 54.7L10.6 50.1L11.2 45.5L12.4 41.0L14.1 36.6L16.2 32.5L18.9 28.7L19.3 29.1L17.9 33.5L17.1 38.0L16.9 42.4L17.1 46.6L17.9 50.6L19.1 54.4L20.6 57.8L22.6 60.9L24.7 63.6" +
        "L27.1 65.9L29.7 67.9L32.3 69.5L35.1 70.7L37.8 71.5L40.5 71.9L43.1 72.1L45.5 72.0L47.9 71.5L50.1 70.9L52.1 70.1L53.9 69.1L55.6 68.0L57.1 66.7L58.4 65.5L59.6 64.1L60.7 62.8" +
        "L61.8 61.5L62.7 60.0L63.4 58.5L64.0 56.9L64.3 55.2L64.5 53.5L64.5 51.8L64.2 50.1L63.8 48.5L63.1 46.9L62.3 45.4L61.3 44.0L60.2 42.7L58.9 41.6Z");
    private static readonly Geometry Neck = Geometry.Parse("M86.8 19.5C90.5 27 92 40 92 53L72 62L64.5 53C65.5 47 62 43 56 45L58 30Z");
    private static readonly Geometry Head = Geometry.Parse("M-27 5C-27 -4 -20 -8 -14 -11C-7 -14.5 0 -19 8 -18.5C19 -17.5 27 -8 27 5C27 17 12 20 -2 18C-16 18 -27 14 -27 5Z");
    private static readonly Geometry Cheek = Geometry.Parse("M-27 5C-24 0 -14 0 -8 3C0 7 3 12 -2 18C-16 18 -27 14 -27 5Z");
    private static readonly Geometry Nose = Geometry.Parse("M-28 1C-28 -4 -23 -6 -18 -5C-16 0 -20 5 -25 5Q-28 4 -28 1Z");
    private static readonly Geometry Lid = Geometry.Parse("M-5 -5Q0 .5 6 -4"), Curl = Geometry.Parse("M10.5 -8A4.6 4.6 0 1 1 15.5 -2");

    public SleepingOtter() => (Width, Height, VerticalAlignment) = (30, 30, VerticalAlignment.Center);

    private static IBrush Paint(uint color) => new SolidColorBrush(Color.FromUInt32(0xFF000000 | color)).ToImmutable();

    public override void Render(DrawingContext context)
    {
        var fur = ActualThemeVariant == ThemeVariant.Dark ? OnDark : Brown;
        using (context.PushTransform(Matrix.CreateTranslation(-6, -7) * Matrix.CreateScale(Bounds.Width / 90, Bounds.Height / 90)))
        {
            context.DrawGeometry(fur, new Pen(fur, 5, lineJoin: PenLineJoin.Round), Body);
            context.DrawGeometry(fur, null, Neck);
            using (context.PushTransform(Matrix.CreateScale(1.08, 1.08) * Matrix.CreateRotation(Math.PI / 15) * Matrix.CreateTranslation(62, 27)))
            {
                context.DrawGeometry(fur, null, Head);
                context.DrawGeometry(Cream, null, Cheek);
                context.DrawGeometry(Ink, null, Nose);
                context.DrawGeometry(null, Eye, Lid);
                context.DrawGeometry(null, Ear, Curl);
            }
        }
    }
}
