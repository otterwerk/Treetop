using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using static Treetop.Look;

namespace Treetop;

/// <summary>The product that heads the menu, and its own settings.</summary>
internal sealed partial class MainWindow
{
    private Workbench? _removing;

    private ComboBox ProductPick()
    {
        var benches = _grove.Benches.ToList();
        var names = benches.Select(b => (b.Running is null ? "" : "● ") + b.Product.Name)
            .Append(Texts.T("Add a product…", "Produkt hinzufügen…"));
        var box = Choice("ProductPick", [.. names], benches.IndexOf(_bench), v =>
        {
            if (v < 0 || v < benches.Count && benches[v] == _bench)
                return;
            // The list is closing right now, so the page is drawn a moment later.
            Dispatcher.UIThread.Post(() =>
            {
                if (v == benches.Count)
                    StartWizard(adding: true);
                else
                {
                    Choose(benches[v]);
                    Show(_shown);
                }
            });
        }, 170);
        box.Margin = new(0, 0, 0, 8);
        box.Say(Texts.T("Product", "Produkt"));
        return box;
    }

    /// <summary>Shows another product on the pages that are about one.</summary>
    private void Choose(Workbench bench)
    {
        _bench = bench;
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
