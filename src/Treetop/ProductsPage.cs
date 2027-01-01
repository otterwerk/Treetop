using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Path = Avalonia.Controls.Shapes.Path;
using static Treetop.Look;

namespace Treetop;

/// <summary>The product that heads the menu, and its own settings.</summary>
internal sealed partial class MainWindow
{
    private Workbench? _removing;

    private Button? _picker;

    /// <summary>The chosen product as a card at the head of the menu, opening the others.</summary>
    private Button ProductPick()
    {
        var list = new StackPanel { Spacing = 2, MinWidth = 230 };
        var flyout = new Flyout { Content = list, Placement = PlacementMode.BottomEdgeAlignedLeft };
        var chevron = new Path { Data = Geometry.Parse("M0 0L5 5L10 0"), StrokeThickness = 1.6, VerticalAlignment = VerticalAlignment.Center }.Paint(Shape.StrokeProperty, "NavInk");
        var face = new DockPanel();
        DockPanel.SetDock(chevron, Dock.Right);
        face.Children.AddRange([chevron, Entry(_bench, "NavInk", 104)]);
        var picker = new Button
        {
            Name = "ProductPick", Content = face, Flyout = flyout, CornerRadius = new(12), Padding = new(9, 8),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = Look.Paint("#33000000"), BorderBrush = Look.Paint("#30FFFFFF"), BorderThickness = new(1),
            Margin = new(0, 0, 0, 10),
        };
        picker.Say(Texts.T($"Product: {_bench.Product.Name}", $"Produkt: {_bench.Product.Name}"));

        var i = 0;
        foreach (var bench in _grove.Benches)
        {
            var other = bench;
            var row = Button("Pick" + i++, "", () =>
            {
                flyout.Hide();
                // The list is closing right now, so the page is drawn a moment later.
                Dispatcher.UIThread.Post(() =>
                {
                    Choose(other);
                    Show(_shown);
                });
            });
            row.Content = Entry(other, "Ink", 180);
            row.HorizontalAlignment = HorizontalAlignment.Stretch;
            row.HorizontalContentAlignment = HorizontalAlignment.Left;
            row.BorderThickness = new(0);
            row.Background = Brushes.Transparent;
            if (other == _bench)
                row.Paint(BackgroundProperty, "Sel");
            list.Children.Add(row);
        }
        var line = new Border { Height = 1, Margin = new(4, 4) }.Paint(Border.BackgroundProperty, "Line");
        var add = Button("PickAdd", Texts.T("+  Add a product…", "+  Produkt hinzufügen…"), () =>
        {
            flyout.Hide();
            Dispatcher.UIThread.Post(() => StartWizard(adding: true));
        });
        add.HorizontalAlignment = HorizontalAlignment.Stretch;
        add.HorizontalContentAlignment = HorizontalAlignment.Left;
        add.BorderThickness = new(0);
        add.Background = Brushes.Transparent;
        list.Children.AddRange([line, add]);
        return _picker = picker;
    }

    /// <summary>A product with its letter, its name and what of it runs.</summary>
    private static StackPanel Entry(Workbench bench, string ink, double width)
    {
        var name = bench.Product.Name.Trim();
        var letter = new Border
        {
            Width = 30, Height = 30, CornerRadius = new(9),
            Child = new TextBlock
            {
                Text = name.Length > 0 ? name[..1].ToUpperInvariant() : "?", FontFamily = Look.Head, FontSize = 14,
                Foreground = Look.Paint("#132A1E"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
            Background = Look.Paint("#C5E3B8"),
        };
        var running = bench.Running;
        var title = new TextBlock { Text = name, FontSize = 14, FontWeight = FontWeight.Bold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = width }.Paint(TextBlock.ForegroundProperty, ink);
        var state = new TextBlock
        {
            Text = running is null ? Texts.T("Nothing running", "Läuft nichts") : "● " + running.Name,
            FontSize = 12, Opacity = .75, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = width,
        }.Paint(TextBlock.ForegroundProperty, ink);
        var words = Column(0, title, state);
        words.VerticalAlignment = VerticalAlignment.Center;
        return Row(9, letter, words);
    }

    /// <summary>The picker says what runs, on whichever page you are.</summary>
    private void Picked()
    {
        if (_wizard is null && _picker is { Flyout.IsOpen: false } old && _nav.Children.IndexOf(old) is var at and >= 0)
            _nav.Children[at] = ProductPick();
    }

    /// <summary>Shows another product on the pages that are about one.</summary>
    private void Choose(Workbench bench)
    {
        _bench = bench;
        _grove.Setup.Chosen = bench.Product.Id;
        _grove.Edited();
        _picking = false;
        (_line, _typedPlace, _typedToken, _connectProblem, _picked, _shared) = ("", "", "", null, null, null);
    }

    /// <summary>What belongs to the product that heads the menu.</summary>
    private StackPanel ProductPage()
    {
        var bench = _bench;
        var product = bench.Product;
        var page = Column(10, Head(Texts.T("Product settings", "Produkteinstellungen"),
            Texts.T($"Only for {product.Name}.", $"Nur für {product.Name}.")),
            Card(Column(10,
                Field("Name", Input("ProductName", product.Name, v => { product.Name = v; _grove.Edited(); }, 300)),
                Field(Texts.T("Azure DevOps project", "Azure-DevOps-Projekt"), Suggest("Project", product.Project, v => product.Project = v.Trim(), 300, () => OfferProjects(product))))),
            Azure(),
            Card(Column(10,
                Field(Texts.T("Versions are kept in", "Versionen liegen in"), FolderInput("VersionsFolder", product.Folder, v => product.Folder = v)),
                FixedFolder())));
        var others = _grove.Benches.Where(b => b != bench).Select(b => b.Product).ToList();
        if (others.Count > 0)
        {
            var beside = Column(2, Heading(Texts.T($"Can {product.Name} run at the same time as these?", $"Darf {product.Name} gleichzeitig mit diesen laufen?"), 15));
            for (var i = 0; i < others.Count; i++)
            {
                var other = others[i];
                var box = new CheckBox { Name = "Together" + i, Content = other.Name, IsChecked = _grove.Together(product, other) };
                box.IsCheckedChanged += (_, _) => _grove.SetTogether(product, other, box.IsChecked == true);
                beside.Children.Add(box);
            }
            beside.Children.Add(Label(Texts.T("Starting one stops those it can't run with.", "Beim Start werden die beendet, mit denen es nicht zusammen läuft."), 13, color: "Dim"));
            page.Children.Add(Card(beside));
        }
        page.Children.Add(Sharing());
        var buttons = Row(8, Button("AddProduct", Texts.T("Add a product", "Produkt hinzufügen"), () => StartWizard(adding: true)));
        if (others.Count > 0 && _removing == bench)
            page.Children.Add(Row(8,
                Label(Texts.T($"Forget {product.Name}? Its files stay on this PC.", $"{product.Name} vergessen? Die Dateien bleiben auf diesem PC."), 14, color: "Warn"),
                Button("YesRemove", Texts.T("Remove", "Entfernen"), () =>
                {
                    _removing = null;
                    if (_grove.Remove(bench))
                        Choose(_grove.Benches[0]);
                    Draw();
                }),
                Button("NoRemove", Texts.T("Keep", "Behalten"), () => { _removing = null; Draw(); })));
        else if (others.Count > 0)
        {
            var remove = Button("RemoveProduct", Texts.T("Remove this product", "Dieses Produkt entfernen"), () => { _removing = bench; Draw(); });
            remove.IsEnabled = bench.Running is null && !bench.Busy;
            buttons.Children.Add(remove);
        }
        page.Children.Add(buttons);
        return page;
    }
}
