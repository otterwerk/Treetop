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
        _carved.Children.Clear();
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
                }));
                at++;
            }
            _carved.Children.Add(Carving("AddBranch", Texts.T("+ release\nline", "+ Release-\nLinie"), Texts.T("Add a release line", "Release-Linie hinzufügen"), () => OpenSetUp("builds")));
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
                }));
                at++;
            }
        }
        _carved.Children.Add(Carving("AddProduct", Texts.T("+ add a\nproduct", "+ Produkt\ndazu"), Texts.T("Add a product", "Produkt hinzufügen"), () => StartWizard(adding: true)));
    }

    /// <summary>A branch that grows out of the trunk, with a leaf at its tip that carries the name.</summary>
    private static Panel Branch(string name, string title, string? state, bool on, Action go)
    {
        const double Wide = 102;
        var high = state is null ? 34d : 44d;
        var mid = high / 2;
        // The side menu starts 10 in from the edge of the tree.
        const double Trunk = Tree.Middle - 10;
        var wood = new Path
        {
            IsHitTestVisible = false,
            Data = Geometry.Parse(FormattableString.Invariant(
                $"M{Trunk} {mid + 20}C{Trunk - 30} {mid + 18} {Trunk - 44} {mid - 4} {Wide - 14} {mid - 5}L{Wide - 14} {mid + 5}C{Trunk - 54} {mid + 9} {Trunk - 38} {mid + 32} {Trunk} {mid + 40}Z")),
        }.Paint(Shape.FillProperty, "Bark");

        var words = Column(0, new TextBlock { Text = title, FontSize = 14, FontWeight = on ? FontWeight.Bold : FontWeight.Medium, TextTrimming = TextTrimming.CharacterEllipsis });
        if (state is not null)
            words.Children.Add(new TextBlock { Text = state, FontSize = 11.5, Opacity = .8, TextTrimming = TextTrimming.CharacterEllipsis });
        var leaf = Button(name, "", go);
        leaf.Content = words;
        (leaf.Width, leaf.Height, leaf.MinHeight) = (Wide, high, 0);
        leaf.HorizontalAlignment = HorizontalAlignment.Left;
        leaf.VerticalAlignment = VerticalAlignment.Top;
        leaf.HorizontalContentAlignment = HorizontalAlignment.Left;
        (leaf.CornerRadius, leaf.Padding, leaf.BorderThickness) = (new(16, 5, 16, 5), new(11, 3), new(0));
        leaf.Say(state is null ? title : $"{title}, {state}");
        ToolTip.SetTip(leaf, state is null ? title : $"{title}\n{state}");
        if (on)
            leaf.Paint(BackgroundProperty, "NavOn").Foreground = Look.Paint("#132A1E");
        else
            leaf.Paint(BackgroundProperty, "Leaf").Foreground = Look.Paint("#F4F9F1");
        return new Panel { Height = high + 6, Children = { wood, leaf } };
    }

    /// <summary>Words cut into the bark: pale wood shows, with a dark edge above it.</summary>
    private static Button Carving(string name, string text, string says, Action go)
    {
        TextBlock Cut(string color, double down) => new()
        {
            Text = text, FontSize = 13, LineHeight = 15, FontWeight = FontWeight.Bold, TextAlignment = TextAlignment.Center,
            Foreground = Look.Paint(color), RenderTransform = new TranslateTransform(0, down),
        };
        var pale = Cut("#E6C9A0", 0);
        var carving = Button(name, "", go);
        carving.Content = new Panel { Children = { Cut("#2A170A", -1.2), pale } };
        carving.HorizontalAlignment = HorizontalAlignment.Stretch;
        (carving.Background, carving.BorderThickness, carving.Padding, carving.MinHeight) = (Brushes.Transparent, new(0), new(0, 4), 0);
        foreach (var key in new[] { "PointerOver", "Pressed" })
        {
            carving.Resources["ButtonBackground" + key] = Brushes.Transparent;
            carving.Resources["ButtonBorderBrush" + key] = Brushes.Transparent;
        }
        // The cut brightens under the mouse.
        carving.PointerEntered += (_, _) => pale.Foreground = Look.Paint("#FFF3DF");
        carving.PointerExited += (_, _) => pale.Foreground = Look.Paint("#E6C9A0");
        ToolTip.SetTip(carving, says);
        return carving.Say(says);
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
