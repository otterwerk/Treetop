using Avalonia;
using Avalonia.Threading;
using Avalonia.Controls.Primitives;
using OtterKit;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using static Treetop.Look;

namespace Treetop;

/// <summary>All products, one product's builds, setting one up, and Treetop's own settings.</summary>
internal enum Page { Home, Versions, Product, Setup }

internal sealed partial class MainWindow : Window
{
    private readonly Grove _grove;
    private readonly Control _trunk;
    private readonly Control _crown, _plainName, _bar;
    /// <summary>The product whose rules, order and changes the pages show.</summary>
    private Workbench _bench;
    private readonly StackPanel _nav = new() { Spacing = 4 };
    /// <summary>What can still be added, cut into the foot of the trunk above Buildegard.</summary>
    private readonly StackPanel _carved = new()
    {
        Spacing = 8, Width = 100, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
        Margin = new(Tree.Middle - 50, 0, 0, 180),
    };
    private readonly ContentControl _page = new();
    private readonly ScrollViewer _scroll;
    private Page _shown;
    /// <summary>The release line the builds are narrowed to, or empty for all.</summary>
    private string _filter = "";
    /// <summary>The way to Treetop's own settings: in the title bar, or under the tree where there is none.</summary>
    private readonly Button _appTop, _appSide;
    /// <summary>The name, which leads home: in the crown, or above the branches where there is no title bar.</summary>
    private readonly Button _homeTop, _homeSide;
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

        var side = new DockPanel { Width = 212, Margin = new(10, 12, 10, 4) };
        if (updates is not null)
        {
            var news = new UpdateLine(updates, Kit(), PlacementMode.RightEdgeAlignedBottom, stretch: true) { Margin = new(0, 0, 0, 8) };
            DockPanel.SetDock(news, Dock.Bottom);
            side.Children.Add(news);
        }
        _appSide = AppButton("NavSetupSide");
        _appSide.HorizontalAlignment = HorizontalAlignment.Left;
        DockPanel.SetDock(_appSide, Dock.Bottom);
        side.Children.Add(_appSide);
        DockPanel.SetDock(_otter, Dock.Bottom);
        side.Children.Add(_otter);
        side.Children.Add(new ScrollViewer { Content = _nav, VerticalAlignment = VerticalAlignment.Top, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        _appTop = AppButton("NavSetup");
        (_appTop.HorizontalAlignment, _appTop.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Top);
        _homeTop = HomeButton("NavHome", 19);
        (_homeTop.HorizontalAlignment, _homeTop.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
        _homeSide = HomeButton("NavHomeSide", 16);
        _homeSide.HorizontalAlignment = HorizontalAlignment.Left;
        _trunk = Tree.Trunk();
        var nav = new Border { Child = new Panel { Children = { _trunk, side, _carved } } }.Paint(Border.BackgroundProperty, "Nav");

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
        var plain = new TextBlock { Text = "Treetop", FontFamily = Look.Head, FontSize = 16, Margin = new(230, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, IsVisible = false };
        // Left of the window's own buttons, wherever the window has its edge.
        inside.PropertyChanged += (_, e) =>
        {
            if (e.Property == MarginProperty)
                Place();
        };
        Place();
        void Place()
        {
            _appTop.Margin = new(0, inside.Margin.Top + 4, inside.Margin.Right + 150, 0);
            _homeTop.Margin = new(inside.Margin.Left + 12, inside.Margin.Top + 7, 0, 0);
        }
        Content = new Panel { Children = { inside, crown, plain, _homeTop, _appTop } };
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
            side.Margin = new(10, bar.IsVisible ? 96 : 12, 10, 4);
            _scroll.Margin = new(0, bar.IsVisible ? 16 : 0, 0, 0);
        }

        // Only the list of versions changes on its own. Other pages are not drawn again while you type in them.
        _grove.Changed += Redraw;
        _grove.Changed += Menu;
        _grove.Changed += Pose;
        _grove.Progressed += Redraw;
        Closed += (_, _) =>
        {
            _grove.Changed -= Redraw;
            _grove.Changed -= Menu;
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
        _appTop.IsVisible = _bar.IsVisible && _wizard is null;
        _appSide.IsVisible = !_bar.IsVisible && _wizard is null;
        _homeTop.IsVisible = _crown.IsVisible;
        _homeTop.IsHitTestVisible = _wizard is null;
        _homeSide.IsVisible = !_bar.IsVisible;
        _carved.IsVisible = _wizard is null;
    }

    private void Redraw()
    {
        // A list of versions that is open stays open.
        if (_wizard is { } step ? step == 3 : _shown is Page.Home or Page.Versions && !Choosing())
            Draw();
    }

    private static Image Picture(string name, double height) =>
        new() { Source = new Bitmap(AssetLoader.Open(new Uri($"avares://Treetop/Assets/{name}.png"))), Height = height };

    private void Show(Page page)
    {
        (_shown, _deleting, _picking) = (page, null, false);
        // The folder for the versions or a product's project may have been changed.
        if (page is Page.Home or Page.Versions)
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
        if (_shown == Page.Home && _grove.Benches.Count == 1)
            _shown = Page.Versions;
        Menu();
        var content = _shown switch
        {
            Page.Home => Home(),
            Page.Versions => Versions(),
            Page.Product => ProductPage(),
            _ => Setup(),
        };
        content.Margin = new(24, 20);
        _page.Content = content;
    }

    /// <summary>The cogwheel that leads to Treetop's own settings.</summary>
    private Button AppButton(string name)
    {
        var words = Texts.T("Treetop settings", "Treetop-Einstellungen");
        var button = Button(name, "", () => Show(Page.Setup));
        button.Content = new Path { Data = Cog, Width = 17, Height = 17, Stretch = Stretch.Uniform, Fill = Look.Paint("#F4F9F1") };
        (button.MinHeight, button.Width, button.Height, button.Padding) = (0, 34, 30, default);
        OnTheCrown(button);
        ToolTip.SetTip(button, words);
        return button.Say(words);
    }

    private Button HomeButton(string name, double size)
    {
        var button = Button(name, "", GoHome);
        button.Content = new TextBlock { Text = "Treetop", FontFamily = Look.Head, FontSize = size, FontWeight = FontWeight.Bold, Foreground = Look.Paint("#F4F9F1") };
        (button.MinHeight, button.Padding) = (0, new(10, 3));
        OnTheCrown(button);
        var words = Texts.T("Home", "Start");
        ToolTip.SetTip(button, words);
        return button.Say($"Treetop, {words}");
    }

    /// <summary>White on green: no face of its own, and only a light one under the mouse.</summary>
    private static void OnTheCrown(Button button)
    {
        (button.Background, button.BorderThickness) = (Brushes.Transparent, new(0));
        foreach (var (key, color) in new[] { ("PointerOver", "#26FFFFFF"), ("Pressed", "#40FFFFFF") })
        {
            button.Resources["ButtonBackground" + key] = Look.Paint(color);
            button.Resources["ButtonBorderBrush" + key] = Brushes.Transparent;
        }
    }

    private void GoHome()
    {
        _filter = "";
        Show(_grove.Benches.Count == 1 ? Page.Versions : Page.Home);
    }

    /// <summary>Eight teeth around a ring.</summary>
    private static readonly Geometry Cog = MakeCog();

    private static Geometry MakeCog()
    {
        var path = new System.Text.StringBuilder("F0 ");
        for (var i = 0; i < 32; i++)
        {
            // Two points out and two points in for each tooth.
            var radius = i % 4 < 2 ? 12.0 : 9.0;
            var angle = (i + (i % 2 == 0 ? .2 : -.2)) * Math.PI / 16;
            path.Append(FormattableString.Invariant($"{(i == 0 ? 'M' : 'L')}{12 + radius * Math.Cos(angle):0.##} {12 + radius * Math.Sin(angle):0.##} "));
        }
        path.Append("Z M8.5 12a3.5 3.5 0 1 0 7 0a3.5 3.5 0 1 0 -7 0Z");
        return Geometry.Parse(path.ToString());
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
