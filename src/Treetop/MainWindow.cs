using Avalonia;
using Avalonia.Threading;
using Avalonia.Controls.Primitives;
using OtterKit;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using static Treetop.Look;

namespace Treetop;

internal enum Page { Versions, Rules, Changes, Steps, Product, Setup }

internal sealed partial class MainWindow : Window
{
    private readonly Grove _grove;
    private readonly Control _trunk;
    private readonly Control _crown, _plainName, _bar;
    /// <summary>The product whose rules, order and changes the pages show.</summary>
    private Workbench _bench;
    private readonly StackPanel _nav = new() { Spacing = 4 };
    private readonly ContentControl _page = new();
    private readonly ScrollViewer _scroll;
    private Page _shown;
    private readonly Updates? _updates;
    /// <summary>The build whose Delete was pressed and waits for a yes.</summary>
    private Build? _deleting;

    public MainWindow(Grove grove, IAccess access, Updates? updates = null)
    {
        (_grove, _access, _updates) = (grove, access, updates);
        // Treetop opens on the product you had last.
        _bench = grove.Benches.FirstOrDefault(b => b.Product.Id == grove.Setup.Chosen) ?? grove.Benches[0];
        Title = "Treetop";
        (Width, Height, MinWidth, MinHeight) = (1040, 700, 860, 560);
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Treetop/Assets/treetop-mark.png")));
        this.Paint(BackgroundProperty, "Page");

        var side = new DockPanel { Width = 190, Margin = new(10, 12, 10, 4) };
        DockPanel.SetDock(_nav, Dock.Top);
        side.Children.Add(_nav);
        if (updates is not null)
        {
            var news = new UpdateLine(updates, Kit(), PlacementMode.RightEdgeAlignedBottom, stretch: true) { Margin = new(0, 0, 0, 8) };
            DockPanel.SetDock(news, Dock.Bottom);
            side.Children.Add(news);
        }
        side.Children.Add(_otter);
        _trunk = Tree.Trunk();
        var nav = new Border { Child = new Panel { Children = { _trunk, side } } }.Paint(Border.BackgroundProperty, "Nav");

        _scroll = new ScrollViewer { Content = _page, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        DockPanel.SetDock(nav, Dock.Left);
        var body = new DockPanel { Children = { nav, _scroll } };
        var whole = new Panel { Children = { body } };
        if (updates is not null)
            whole.Children.Add(new WhatsNewView(updates, Kit()));
        // The crown is the title bar: the kit's bar stays underneath and keeps dragging and double clicks.
        var (bar, inside) = TitleBar.Add(this, whole, new Panel());
        inside.Paint(Panel.BackgroundProperty, "Page");
        // A bar with nothing painted is not there for the mouse, and Windows then can't drag the window by it.
        bar.Background = Brushes.Transparent;
        var crown = Tree.Crown();
        Content = null;
        var plain = new TextBlock { Text = "Treetop", FontFamily = Look.Head, FontSize = 16, Margin = new(208, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, IsVisible = false };
        Content = new Panel { Children = { inside, crown, plain } };
        (_crown, _plainName) = (crown, plain);
        // Where the desktop draws its own title bar there is no crown, and the menu starts at the top.
        _bar = bar;
        bar.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
                Crowned();
        };
        crown[!MarginProperty] = inside[!MarginProperty]; // on Linux the window includes its shadow
        bar.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
                Under();
        };
        Under();
        void Under()
        {
            side.Margin = new(10, bar.IsVisible ? 64 : 12, 10, 4);
            _scroll.Margin = new(0, bar.IsVisible ? 16 : 0, 0, 0);
        }

        // Only the list of versions changes on its own. Other pages are not drawn again while you type in them.
        _grove.Changed += Redraw;
        _grove.Changed += Picked;
        _grove.Changed += Pose;
        _grove.Progressed += Redraw;
        Closed += (_, _) =>
        {
            _grove.Changed -= Redraw;
            _grove.Changed -= Picked;
            _grove.Changed -= Pose;
            _grove.Progressed -= Redraw;
        };
        if (!_grove.Setup.Welcomed && _grove.Setup.Organization.Length == 0 && _grove.Benches is [{ } only]
            && only.Rules.Count == 0 && only.Steps.Count == 0 && only.Builds.Count == 0)
            StartWizard(adding: false);
        else
        {
            Pose();
            Draw();
        }
    }

    /// <summary>The crown is there with the title bar, once the tree is grown.</summary>
    private void Crowned()
    {
        var grown = _wizard is null or 6;
        _crown.IsVisible = _bar.IsVisible && grown;
        _plainName.IsVisible = _bar.IsVisible && !grown;
    }

    private void Redraw()
    {
        if (_wizard is { } step ? step == 3 : _shown == Page.Versions)
            Draw();
    }

    private static Image Picture(string name, double height) =>
        new() { Source = new Bitmap(AssetLoader.Open(new Uri($"avares://Treetop/Assets/{name}.png"))), Height = height };

    private void Show(Page page)
    {
        (_shown, _deleting, _picking) = (page, null, false);
        // The folder for the versions or a product's project may have been changed.
        if (page == Page.Versions)
        {
            _grove.Look();
            _ = Reconnect();
        }
        Draw();
        _scroll.Offset = default;
    }

    private void Draw()
    {
        _nav.Children.Clear();
        Tree.Grow(_trunk, _wizard);
        Crowned();
        if (_wizard is not null)
        {
            DrawWizard();
            return;
        }
        // The product heads the menu: what stands under it is about that one. Treetop's own settings are apart.
        _nav.Children.Add(ProductPick());
        foreach (var (page, text) in new[]
        {
            (Page.Versions, Texts.T("Versions", "Versionen")),
            (Page.Rules, Texts.T("Auto download", "Automatisch laden")),
            (Page.Changes, Texts.T("Before start", "Vor dem Start")),
            (Page.Steps, Texts.T("Start order", "Startreihenfolge")),
            (Page.Product, Texts.T("Product settings", "Produkteinstellungen")),
        })
            _nav.Children.Add(NavButton(page, text));
        var apart = new Border { Height = 1, Margin = new(8, 8), Opacity = .35 }.Paint(Border.BackgroundProperty, "NavInk");
        _nav.Children.Add(apart);
        _nav.Children.Add(NavButton(Page.Setup, Texts.T("Treetop settings", "Treetop-Einstellungen")));
        var content = _shown switch
        {
            Page.Versions => Versions(),
            Page.Rules => Rules(),
            Page.Changes => ChangesPage(),
            Page.Steps => Steps(),
            Page.Product => ProductPage(),
            _ => Setup(),
        };
        content.Margin = new(24, 20);
        _page.Content = content;
    }

    private Button NavButton(Page page, string text)
    {
        var on = page == _shown;
        var button = Button("Nav" + page, text, () => Show(page));
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        button.BorderThickness = new(0);
        if (on)
            button.Paint(BackgroundProperty, "NavOn").Foreground = Look.Paint("#132A1E");
        else
        {
            button.Background = Brushes.Transparent;
            button.Paint(ForegroundProperty, "NavInk");
        }
        button.FontWeight = on ? FontWeight.Medium : FontWeight.Normal;
        return button;
    }

    /// <summary>The heading of a page, one line under it and what stands on the right.</summary>
    private static DockPanel Head(string title, string line, Control? right = null)
    {
        var head = new DockPanel { Margin = new(0, 0, 0, 6) };
        if (right is not null)
        {
            DockPanel.SetDock(right, Dock.Right);
            head.Children.Add(right);
        }
        head.Children.Add(Column(4, Heading(title, 22), Label(line, 14, color: "Dim")));
        return head;
    }
}
