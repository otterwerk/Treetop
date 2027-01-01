using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using static Treetop.Look;

namespace Treetop;

/// <summary>The products, and which of them may run at the same time.</summary>
internal sealed partial class MainWindow
{
    private Workbench? _removing;

    private ComboBox ProductPick()
    {
        var benches = _grove.Benches.ToList();
        var box = Choice("ProductPick", [.. benches.Select(b => b.Product.Name)], benches.IndexOf(_bench), v =>
        {
            if (v < 0 || benches[v] == _bench)
                return;
            Choose(benches[v]);
            // The list is closing right now, so the page is drawn a moment later.
            Dispatcher.UIThread.Post(Draw);
        }, 170);
        box.Margin = new(0, 0, 0, 10);
        return box;
    }

    /// <summary>Shows another product on the pages that are about one.</summary>
    private void Choose(Workbench bench)
    {
        _bench = bench;
        _picking = false;
        (_line, _typedPlace, _typedToken, _connectProblem, _picked, _shared) = ("", "", "", null, null, null);
    }

    private StackPanel Products()
    {
        var page = Column(10, Head(Texts.T("Products", "Produkte"),
            Texts.T("Each one has its own builds, start order and changes.", "Jedes hat eigene Builds, Startreihenfolge und Änderungen.")));
        var benches = _grove.Benches.ToList();
        for (var i = 0; i < benches.Count; i++)
            page.Children.Add(ProductCard(benches, i));
        page.Children.Add(Left(Button("AddProduct", Texts.T("Add a product", "Produkt hinzufügen"), () =>
        {
            var project = _bench.Product.Project;
            var organization = _bench.Product.Organization;
            var n = _grove.Benches.Count + 1;
            var bench = _grove.Add(Texts.T($"Product {n}", $"Produkt {n}"));
            (bench.Product.Project, bench.Product.Organization) = (project, organization);
            Choose(bench);
            Draw();
            _ = Reconnect();
        }, main: true)));
        return page;
    }

    private Border ProductCard(List<Workbench> benches, int i)
    {
        var bench = benches[i];
        var product = bench.Product;
        var card = Column(10,
            Field(Texts.T("Name", "Name"), Input("Name" + i, product.Name, v => { product.Name = v; _grove.Edited(); }, 300)),
            Field(Texts.T("Azure DevOps project", "Azure-DevOps-Projekt"), Suggest("Project" + i, product.Project, v => product.Project = v.Trim(), 300, () => OfferProjects(product))));
        if (benches.Count > 1)
        {
            var others = Column(2, Label(Texts.T($"Can {product.Name} run at the same time as these?", $"Darf {product.Name} gleichzeitig mit diesen laufen?"), 14));
            for (var j = 0; j < benches.Count; j++)
            {
                if (j == i)
                    continue;
                var other = benches[j].Product;
                var box = new CheckBox { Name = $"Together{i}_{j}", Content = other.Name, IsChecked = _grove.Together(product, other) };
                box.IsCheckedChanged += (_, _) =>
                {
                    _grove.SetTogether(product, other, box.IsChecked == true);
                    Dispatcher.UIThread.Post(Draw);
                };
                others.Children.Add(box);
            }
            others.Children.Add(Label(Texts.T("Starting one stops those it can't run with.", "Beim Start werden die beendet, mit denen es nicht zusammen läuft."), 13, color: "Dim"));
            card.Children.Add(others);
            if (_removing == bench)
                card.Children.Add(Row(8,
                    Label(Texts.T("Forget this product? Its files stay on this PC.", "Dieses Produkt vergessen? Seine Dateien bleiben auf diesem PC."), 14, color: "Warn"),
                    Button("YesRemove" + i, Texts.T("Remove", "Entfernen"), () =>
                    {
                        _removing = null;
                        if (_grove.Remove(bench) && _bench == bench)
                            Choose(_grove.Benches[0]);
                        Draw();
                    }),
                    Button("NoRemove" + i, Texts.T("Keep", "Behalten"), () => { _removing = null; Draw(); })));
            else
            {
                var remove = Button("RemoveProduct" + i, Texts.T("Remove", "Entfernen"), () => { _removing = bench; Draw(); });
                remove.IsEnabled = bench.Running is null && !bench.Busy;
                card.Children.Add(Left(remove));
            }
        }
        return Card(card);
    }
}
