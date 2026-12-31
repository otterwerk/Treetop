using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

namespace Treetop;

/// <summary>Colours, fonts and the few controls everything is built from. Forest green, with leaf and bark.</summary>
internal static class Look
{
    public static readonly FontFamily Text = new("avares://Treetop/Assets/Fonts#Figtree");
    public static readonly FontFamily Head = new("avares://Treetop/Assets/Fonts#Unbounded");

    private static readonly Dictionary<string, (string Light, string Dark)> Palette = new()
    {
        ["Bg"] = ("#FFFFFF", "#1C2720"),
        ["Button"] = ("#FFFFFF", "#27362D"),
        ["Input"] = ("#FFFFFF", "#141C17"),
        ["Page"] = ("#F3F6F1", "#0F1511"),
        ["Ink"] = ("#132A1E", "#E8F0EA"),
        ["Dim"] = ("#55695D", "#AFC1B4"),
        ["Line"] = ("#DAE4DA", "#35473B"),
        ["Soft"] = ("#EEF4EB", "#26352C"),
        ["Field"] = ("#809487", "#7C9586"),
        ["Accent"] = ("#2F7A4B", "#8FD3A6"),
        ["Go"] = ("#2F7A4B", "#2F8550"),
        ["GoOver"] = ("#38905A", "#38905A"),
        ["Sel"] = ("#E8F3E4", "#234231"),
        ["Nav"] = ("#1F3B2B", "#193324"),
        ["NavInk"] = ("#EAF4E6", "#EAF4E6"),
        ["NavOn"] = ("#C5E3B8", "#C5E3B8"),
        ["Warn"] = ("#A4431F", "#FF9C86"),
        // The tree
        ["Leaf"] = ("#2C6B42", "#234F33"),
        ["LeafLit"] = ("#3F8A4E", "#2F6B3F"),
        ["Bark"] = ("#6E4A2E", "#57391F"),
        ["BarkLit"] = ("#8A5F3C", "#6F4B2E"),
    };

    public static IBrush Paint(string color) => new ImmutableSolidColorBrush(Color.Parse(color));

    public static void Apply(Application app)
    {
        ResourceDictionary light = [], dark = [];
        foreach (var (name, (l, d)) in Palette)
            (light[name], dark[name]) = (Paint(l), Paint(d));
        // The Fluent theme's own controls in the same colours
        foreach (var (key, name) in new[]
        {
            ("ButtonBackground", "Button"), ("ButtonBackgroundPointerOver", "Sel"), ("ButtonBackgroundPressed", "Line"), ("ButtonBackgroundDisabled", "Button"),
            ("ButtonBorderBrush", "Line"), ("ButtonBorderBrushPointerOver", "Field"), ("ButtonBorderBrushPressed", "Field"),
            ("ButtonForeground", "Ink"), ("ButtonForegroundPointerOver", "Ink"), ("ButtonForegroundPressed", "Ink"),
            ("TextControlBackground", "Input"), ("TextControlBackgroundPointerOver", "Input"), ("TextControlBackgroundFocused", "Input"),
            ("ComboBoxBackground", "Input"),
            ("TextControlBorderBrush", "Field"), ("TextControlBorderBrushFocused", "Go"), ("ComboBoxBorderBrush", "Field"),
            ("TextControlForeground", "Ink"), ("TextControlForegroundPointerOver", "Ink"), ("TextControlForegroundFocused", "Ink"),
        })
            (light[key], dark[key]) = (light[name], dark[name]);
        app.Resources.ThemeDictionaries[ThemeVariant.Light] = light;
        app.Resources.ThemeDictionaries[ThemeVariant.Dark] = dark;
        app.Resources["SystemAccentColor"] = Color.Parse("#2F7A4B");
        app.Resources["ContentControlThemeFontFamily"] = Text;
        app.Resources["ControlCornerRadius"] = new CornerRadius(9);
        app.Resources["OverlayCornerRadius"] = new CornerRadius(12);
        app.Styles.Add(new Style(x => x.Is<Window>()) { Setters = { new Setter(Window.FontFamilyProperty, Text), new Setter(Window.FontSizeProperty, 15d) } });
        app.Styles.Add(new Style(x => x.OfType<Button>()) { Setters = { new Setter(Layoutable.MinHeightProperty, 34d), new Setter(Avalonia.Controls.Button.PaddingProperty, new Thickness(12, 4)), new Setter(Avalonia.Controls.Button.BorderThicknessProperty, new Thickness(1)) } });
        // The buttons stand on the leaves of the crown, in both themes.
        TitleBar.Style(app, Paint("#F4F9F1"), Paint("#33FFFFFF"), Paint("#22FFFFFF"));
    }

    /// <summary>Binds a brush property to one of the colours above.</summary>
    public static T Paint<T>(this T control, AvaloniaProperty property, string color) where T : Control
    {
        control[!property] = new DynamicResourceExtension(color);
        return control;
    }

    /// <summary>What a screen reader says.</summary>
    public static T Say<T>(this T control, string text) where T : Control
    {
        AutomationProperties.SetName(control, text);
        return control;
    }

    public static TextBlock Label(string text, double size = 15, FontWeight weight = FontWeight.Normal, string color = "Ink") =>
        new TextBlock { Text = text, FontSize = size, FontWeight = weight, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }.Paint(TextBlock.ForegroundProperty, color);

    public static TextBlock Heading(string text, double size) =>
        new TextBlock { Text = text, FontSize = size, FontFamily = Head, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap }.Paint(TextBlock.ForegroundProperty, "Ink");

    public static Button Button(string name, string text, Action click, bool main = false)
    {
        var button = new Button { Name = name, Content = text, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (main)
        {
            button.Paint(Avalonia.Controls.Button.BackgroundProperty, "Go");
            button.Foreground = Brushes.White;
            button.Classes.Add("accent");
        }
        button.Click += (_, _) => click();
        return button;
    }

    public static StackPanel Row(double spacing, params Control[] children)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
        row.Children.AddRange(children);
        return row;
    }

    public static StackPanel Column(double spacing, params Control[] children)
    {
        var column = new StackPanel { Spacing = spacing };
        column.Children.AddRange(children);
        return column;
    }

    public static Border Card(Control content, string background = "Bg", string border = "Line") =>
        new Border { Child = content, CornerRadius = new(11), BorderThickness = new(1), Padding = new(14, 10) }
            .Paint(Border.BackgroundProperty, background).Paint(Border.BorderBrushProperty, border);
}
