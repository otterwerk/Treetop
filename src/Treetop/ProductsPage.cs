using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Layout;
using Avalonia.Media;
using static Treetop.Look;

namespace Treetop;

/// <summary>The menu that grows on the tree, and setting up a product.</summary>
internal sealed partial class MainWindow
{
    private Workbench? _removing;

    /// <summary>The release lines of a product: those with a rule, then any others a build came from.</summary>
    private static List<string> LinesOf(Workbench bench) =>
        bench.Rules.Select(r => r.Folder).Concat(bench.Builds.Select(b => b.Line)).Where(l => l.Length > 0).Distinct().ToList();

    /// <summary>The branches on the tree: the release lines while there is one product, else the products.</summary>
    private void Menu()
    {
        if (_wizard is not null)
            return;
        _nav.Children.Clear();
        var one = _grove.Benches.Count == 1;
        _nav.Children.Add(_homeSide);
        var at = 0;
        if (one)
        {
            foreach (var line in LinesOf(_bench))
            {
                var builds = _bench.Builds.Where(b => b.Line == line).ToList();
                var state = _bench.Running is { } running && running.Line == line ? "● " + running.Name
                    : builds.MaxBy(b => b.Run)?.Name ?? Texts.T("No builds yet", "Noch keine Builds");
                _nav.Children.Add(Branch("Branch" + at, line, state, _shown == Page.Versions && _filter == line, () =>
                {
                    _filter = line;
                    Show(Page.Versions);
                }, at));
                at++;
            }
            _nav.Children.Add(Bud("AddBranch", Texts.T("+ Release line", "+ Release-Linie"), () => OpenSetUp("builds")));
        }
        else
        {
            foreach (var bench in _grove.Benches)
            {
                var other = bench;
                var state = bench.Running is { } running ? "● " + running.Name : Texts.T("Not running", "Läuft nicht");
                _nav.Children.Add(Branch("Product" + at, bench.Product.Name, state, bench == _bench && _shown is Page.Versions or Page.Product, () =>
                {
                    Choose(other);
                    Show(Page.Versions);
                }, at));
                at++;
            }
        }
        _nav.Children.Add(Bud("AddProduct", Texts.T("+ Add a product", "+ Produkt dazu"), () => StartWizard(adding: true)));
    }

    /// <summary>A clump of leaves, drawn in a box of 100 by 40 and stretched over its words.</summary>
    private static readonly Geometry Clump = Geometry.Parse(
        "M13 7C17 0 31 -2 39 4C46 -2 63 -3 71 4C82 0 97 6 95 15C103 19 101 32 89 33C87 41 70 43 61 37C53 44 36 43 30 36C19 42 3 36 6 27C-3 22 0 8 13 7Z");

    /// <summary>A branch that forks from the trunk and carries a clump of leaves with its name.</summary>
    private static Panel Branch(string name, string title, string? state, bool on, Action go, int at)
    {
        const double Wide = 106;
        const double high = 66;
        var left = at % 2 == 0 ? 0d : 10d;

        // From the trunk, which stands at 126, up into the leaves: thick where it starts.
        var middle = high / 2 + 2;
        var wood = new Path
        {
            Data = Geometry.Parse(FormattableString.Invariant(
                $"M138 {high - 6}C124 {high - 16} 118 {middle + 2} {left + 70} {middle - 2}L{left + 70} {middle + 8}C108 {middle + 14} 118 {high + 4} 138 {high + 20}Z")),
        }.Paint(Shape.FillProperty, "BarkLit");
        var behind = Leaves(on ? "Leaf" : "LeafLit", left - 3, 0);
        var front = Leaves(on ? "NavOn" : "Leaf", left + 1, 3);

        var ink = on ? Look.Paint("#132A1E") : Look.Paint("#F4F9F1");
        var words = Column(0, new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeight.Bold, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center });
        if (state is not null)
            words.Children.Add(new TextBlock { Text = state, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center });
        var button = Button(name, "", go);
        button.Content = words;
        (button.Width, button.Height, button.Padding, button.MinHeight) = (Wide - 8, high - 10, new(6, 0), 0);
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.VerticalAlignment = VerticalAlignment.Top;
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        button.Margin = new(left + 4, 4, 0, 0);
        (button.Background, button.BorderThickness, button.Foreground) = (Brushes.Transparent, new(0), ink);
        foreach (var key in new[] { "PointerOver", "Pressed" })
        {
            button.Resources["ButtonBackground" + key] = Brushes.Transparent;
            button.Resources["ButtonBorderBrush" + key] = Brushes.Transparent;
            button.Resources["ButtonForeground" + key] = ink;
        }
        // The leaves light up instead.
        if (!on)
        {
            button.PointerEntered += (_, _) => front.Paint(Shape.FillProperty, "LeafLit");
            button.PointerExited += (_, _) => front.Paint(Shape.FillProperty, "Leaf");
        }
        button.Say(state is null ? title : $"{title}, {state}");
        return new Panel { Height = high, Children = { wood, behind, front, button } };

        Path Leaves(string color, double x, double y) => new Path
        {
            Data = Clump, Stretch = Stretch.Fill, Width = Wide, Height = high - 8, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new(x + 2, y, 0, 0),
        }.Paint(Shape.FillProperty, color);
    }

    /// <summary>Something still to grow: a small bud below the branches.</summary>
    private static Button Bud(string name, string text, Action go)
    {
        var bud = Button(name, text, go);
        (bud.FontSize, bud.MinHeight, bud.Padding, bud.CornerRadius) = (13, 28, new(11, 2), new(14));
        bud.HorizontalAlignment = HorizontalAlignment.Left;
        bud.Margin = new(6, 6, 0, 0);
        (bud.Background, bud.BorderBrush, bud.Foreground) = (Look.Paint("#B3132A1E"), Look.Paint("#55FFFFFF"), Look.Paint("#F4F9F1"));
        foreach (var key in new[] { "PointerOver", "Pressed" })
        {
            bud.Resources["ButtonBackground" + key] = Look.Paint("#132A1E");
            bud.Resources["ButtonForeground" + key] = Look.Paint("#F4F9F1");
        }
        return bud;
    }

    /// <summary>The part of "Set up" that is open, or empty.</summary>
    private string _section = "";

    internal void OpenSetUp(string section)
    {
        _section = section;
        Show(Page.Product);
    }

    /// <summary>Shows another product on the pages that are about one.</summary>
    private void Choose(Workbench bench)
    {
        _bench = bench;
        _grove.Setup.Chosen = bench.Product.Id;
        _grove.Edited();
        _picking = false;
        _filter = "";
        (_line, _typedPlace, _typedToken, _connectProblem, _picked, _shared) = ("", "", "", null, null, null);
    }

    /// <summary>Everything that is set up once, as four lines that say what they hold. One is open at a time.</summary>
    private StackPanel ProductPage()
    {
        var bench = _bench;
        var product = bench.Product;
        var back = Left(Button("Back", "‹ " + product.Name, () => Show(Page.Versions)));
        var page = Column(10, back, Head(Texts.T($"Set up {product.Name}", $"{product.Name} einrichten"),
            Texts.T("Open only what you want to change.", "Öffne nur, was du ändern willst.")));
        var lines = LinesOf(bench);
        var changes = product.Changes.Count;
        var names = bench.Steps.Select(s => s.Name).Where(n => n.Length > 0).ToList();
        page.Children.Add(Section("builds", Texts.T("Where builds come from", "Woher die Builds kommen"),
            bench.Source is null ? Texts.T("Not connected", "Nicht verbunden")
                : lines.Count == 0 ? Texts.T("No release line yet", "Noch keine Release-Linie") : string.Join(", ", lines),
            () => Column(10, Field(Texts.T("Azure DevOps project", "Azure-DevOps-Projekt"), Suggest("Project", product.Project, v => product.Project = v.Trim(), 300, () => OfferProjects(product))), Azure(), Rules())));
        page.Children.Add(Section("before", Texts.T("Before each start", "Vor jedem Start"),
            changes == 0 ? Texts.T("Nothing is changed", "Nichts wird geändert") : changes == 1 ? Texts.T("1 change", "1 Änderung") : Texts.T($"{changes} changes", $"{changes} Änderungen"),
            ChangesPage));
        page.Children.Add(Section("order", Texts.T("What starts", "Was startet"),
            names.Count == 0 ? Texts.T("Nothing yet", "Noch nichts") : string.Join(" → ", names),
            Steps));
        page.Children.Add(Section("product", Texts.T("Name, folder, running alongside", "Name, Ordner, nebeneinander"), product.Folder, About));
        return page;
    }

    private Border Section(string key, string title, string summary, Func<Control> content)
    {
        var open = _section == key;
        var head = Button("Section" + key, "", () =>
        {
            (_section, _picking, _line) = (open ? "" : key, false, "");
            Draw();
        });
        var says = new TextBlock { Text = summary, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new(14, 0, 0, 0) }.Paint(TextBlock.ForegroundProperty, "Dim");
        var name = Heading(title, 14);
        name.VerticalAlignment = VerticalAlignment.Center;
        var face = new DockPanel();
        DockPanel.SetDock(name, Dock.Left);
        face.Children.AddRange([name, says]);
        head.Content = face;
        head.HorizontalAlignment = HorizontalAlignment.Stretch;
        head.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        (head.Background, head.BorderThickness, head.Padding) = (Brushes.Transparent, new(0), new(14, 10));
        head.Say($"{title}: {summary}");
        var all = Column(0, head);
        if (open)
        {
            var inside = content();
            inside.Margin = new(14, 2, 14, 14);
            all.Children.Add(inside);
        }
        var card = Card(all);
        card.Padding = default;
        return card;
    }

    /// <summary>Name, folders, which products may run beside it, and the setup file.</summary>
    private StackPanel About()
    {
        var bench = _bench;
        var product = bench.Product;
        var page = Column(10,
            Field("Name", Input("ProductName", product.Name, v => { product.Name = v; _grove.Edited(); }, 300)),
            Field(Texts.T("Versions are kept in", "Versionen liegen in"), FolderInput("VersionsFolder", product.Folder, v => product.Folder = v)),
            FixedFolder());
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
            page.Children.Add(beside);
        }
        page.Children.Add(Sharing());
        if (others.Count > 0 && _removing == bench)
            page.Children.Add(Row(8,
                Label(Texts.T($"Forget {product.Name}? Its files stay on this PC.", $"{product.Name} vergessen? Die Dateien bleiben auf diesem PC."), 14, color: "Warn"),
                Button("YesRemove", Texts.T("Remove", "Entfernen"), () =>
                {
                    _removing = null;
                    if (!_grove.Remove(bench))
                        return;
                    Choose(_grove.Benches[0]);
                    Show(Page.Home);
                }),
                Button("NoRemove", Texts.T("Keep", "Behalten"), () => { _removing = null; Draw(); })));
        else if (others.Count > 0)
        {
            var remove = Button("RemoveProduct", Texts.T("Remove this product", "Dieses Produkt entfernen"), () => { _removing = bench; Draw(); });
            remove.IsEnabled = bench.Running is null && !bench.Busy;
            page.Children.Add(Left(remove));
        }
        return page;
    }
}
