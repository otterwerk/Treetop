using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace OtterKit.Ui;

public static class IconArt
{
    /// <summary>An icon as crisp vector strokes, or as a filled shape for a logo.</summary>
    public static Control Draw(KitIcon icon, double size, IBrush brush)
    {
        var path = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(icon.PathData), Width = 24, Height = 24 };
        if (icon.IsBrand)
            path.Fill = brush;
        else
            (path.Stroke, path.StrokeThickness, path.StrokeLineCap, path.StrokeJoin) = (brush, 2, PenLineCap.Round, PenLineJoin.Round);
        return new Viewbox { Child = new Canvas { Width = 24, Height = 24, Children = { path } }, Width = size, Height = size };
    }
}

/// <summary>How the icon menu looks in an app.</summary>
/// <param name="T">The text in the language of the app.</param>
/// <param name="Brush">The colour an icon has in the menu.</param>
/// <param name="Style">Gives every button the look of the app.</param>
/// <param name="Sections">What is offered before a search: by name alone, the first of 6,000 icons are arrows nobody looks for.</param>
/// <param name="None">The words for going without an icon.</param>
public sealed record IconLook(Func<string, string, string> T, Func<KitIcon, IBrush> Brush, IBrush Dim, Action<Button> Style, Func<IEnumerable<(string Title, IReadOnlyList<KitIcon> Icons)>> Sections, string None);

/// <summary>The icons to choose from: a search over all of them, the likely ones before that, and a picture of your own.</summary>
public sealed class IconMenu : StackPanel
{
    private const int Most = 80;
    private readonly IconLook _look;
    private readonly TextBox _search;
    private readonly StackPanel _found = new() { Name = "IconsFound", Spacing = 8, Width = 340 };

    /// <summary>The name of an icon, the path of a picture, or "" for none.</summary>
    public event Action<string>? Picked;

    public IconMenu(IconLook look)
    {
        _look = look;
        (Spacing, Margin) = (10, new(2));
        _search = new() { Name = "IconSearch", Width = 340, PlaceholderText = T("Search icons and brands: mic, folder, spotify…", "Symbole und Marken suchen: mic, folder, spotify…") };
        AutomationProperties.SetName(_search, T("Search icons and brands", "Symbole und Marken suchen"));
        _search.TextChanged += (_, _) => Fill();

        var own = Button("IconOwn", T("Your own picture…", "Eigenes Bild…"));
        ToolTip.SetTip(own, T("A PNG, JPEG or GIF from your computer", "Ein PNG, JPEG oder GIF von deinem Computer"));
        own.Click += async (_, _) =>
        {
            if (await Browse(own) is { } path)
                Picked?.Invoke(path);
        };
        var none = Button("IconNone", look.None);
        none.Click += (_, _) => Picked?.Invoke("");

        Children.Add(_search);
        Children.Add(new ScrollViewer { Content = _found, MaxHeight = 340 });
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { own, none } });
    }

    /// <summary>Starts over with the likely icons, ready to type. Call it when the menu opens, before that it is empty.</summary>
    public void Begin()
    {
        _search.Text = "";
        Fill();
        Dispatcher.UIThread.Post(() => _search.Focus());
    }

    private string T(string english, string german) => _look.T(english, german);

    private Button Button(string name, object content)
    {
        var button = new Button { Name = name, Content = content };
        _look.Style(button);
        return button;
    }

    private async Task<string?> Browse(Control from)
    {
        if (TopLevel.GetTopLevel(from)?.StorageProvider is not { } storage)
            return null;
        var picked = await storage.OpenFilePickerAsync(new()
        {
            Title = T("Your own picture", "Eigenes Bild"), AllowMultiple = false,
            FileTypeFilter = [new(T("Pictures", "Bilder")) { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.gif"], MimeTypes = ["image/png", "image/jpeg", "image/gif"] }],
        });
        return picked.Count > 0 ? picked[0].TryGetLocalPath() : null;
    }

    private void Fill()
    {
        _found.Children.Clear();
        if (string.IsNullOrWhiteSpace(_search.Text))
        {
            foreach (var (title, icons) in _look.Sections())
                Add(title, icons);
            return;
        }
        var query = _search.Text.Trim();
        var results = KitIcons.Search(query, Most);
        Add(null, results);
        if (results.Count is 0 or Most)
            _found.Children.Add(Text(results.Count == 0
                ? T($"Nothing called “{query}”. Try another word, or use a picture of your own.", $"Nichts mit dem Namen „{query}“. Versuch ein anderes Wort (die Namen sind englisch) oder nimm ein eigenes Bild.")
                : T("These are the first 80. Type more to narrow it down.", "Das sind die ersten 80. Tipp mehr, um die Auswahl einzugrenzen.")));
    }

    private TextBlock Text(string text) => new() { Text = text, Foreground = _look.Dim, FontSize = 12.5, TextWrapping = TextWrapping.Wrap };

    private void Add(string? title, IReadOnlyList<KitIcon> icons)
    {
        if (icons.Count == 0)
            return;
        if (title is not null)
            _found.Children.Add(Text(title));
        var grid = new WrapPanel();
        foreach (var icon in icons)
        {
            var button = Button("Icon_" + icon.Name, IconArt.Draw(icon, 22, _look.Brush(icon)));
            (button.Width, button.Height, button.Padding, button.Margin) = (42, 42, new(0), new(0, 0, 4, 4));
            (button.HorizontalContentAlignment, button.VerticalContentAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
            ToolTip.SetTip(button, icon.Title);
            AutomationProperties.SetName(button, icon.Title);
            button.Click += (_, _) => Picked?.Invoke(icon.Name);
            grid.Children.Add(button);
        }
        _found.Children.Add(grid);
    }
}
