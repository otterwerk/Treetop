using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace OtterKit.Ui;

/// <summary>The app's own colours for everything about updates. Asked for again when light changes to dark.</summary>
/// <param name="Go">The main button, with <paramref name="GoInk"/> on it.</param>
/// <param name="Pill">Behind the line that says there is a new version.</param>
public sealed record UpdateColors(IBrush Card, IBrush Ink, IBrush Dim, IBrush Line, IBrush Soft, IBrush Go, IBrush GoOver, IBrush GoInk, IBrush Link, IBrush Pill, IBrush PillOver, IBrush PillInk);

/// <summary>What an app says about itself. The rest is the same in every app.</summary>
/// <param name="T">The text in the language of the app.</param>
/// <param name="Keeps">What stays as it is, such as "Your times stay where they are."</param>
/// <param name="Who">The otter who brings the parcel, or null when the person sent him away.</param>
/// <param name="Here">Hears when he comes and goes, so that he is not in two places.</param>
public sealed record UpdateLook(string App, Func<string, string, string> T, Func<UpdateColors> Colors, Func<string> Keeps, Func<Otter?> Who, double Corner = 10, Action<bool>? Here = null);

/// <summary>Watches an <see cref="Updates"/> for as long as it is in a window, and builds its content anew when needed.</summary>
public abstract class UpdateView : Panel
{
    protected UpdateView(Updates updates, UpdateLook look)
    {
        (Updates, Look) = (updates, look);
        AttachedToVisualTree += (_, _) => { Updates.Changed += OnChanged; Show(); };
        DetachedFromVisualTree += (_, _) => Updates.Changed -= OnChanged;
        ActualThemeVariantChanged += (_, _) => { Forget(); Show(); };
    }

    protected Updates Updates { get; }
    protected UpdateLook Look { get; }

    private void OnChanged() => Dispatcher.UIThread.Post(() => { if (this.GetVisualRootOrNull() is not null) Show(); });

    protected abstract void Show();
    protected virtual void Forget() { }

    /// <summary>Call it when the language changed, or when something else decides whether this may be seen.</summary>
    public void Again()
    {
        Forget();
        Show();
    }

    protected string T(string english, string german) => Look.T(english, german);

    protected static TextBlock Text(string text, IBrush color, double size = 15, FontWeight weight = FontWeight.Normal) =>
        new() { Text = text, Foreground = color, FontSize = size, FontWeight = weight, TextWrapping = TextWrapping.Wrap };

    protected Button Press(string name, string text, Action click, IBrush? back = null, IBrush? over = null, IBrush? ink = null, bool edge = true)
    {
        var c = Look.Colors();
        return Plain(name, Text(text, ink ?? c.Ink), click, back ?? c.Card, over ?? c.Soft, edge ? c.Line : null, new(Look.Corner), new(16, 8));
    }

    /// <summary>A button in the app's colours, whatever theme the app has. Its part has a name of its own, as themes colour a PART_ContentPresenter.</summary>
    protected internal static Button Plain(string name, Control content, Action click, IBrush back, IBrush over, IBrush? edge, CornerRadius corner, Thickness padding)
    {
        var box = new Border { Background = back, BorderBrush = edge ?? back, BorderThickness = new(1), CornerRadius = corner, Padding = padding };
        var button = new Button
        {
            Name = name, Content = content, Cursor = new Cursor(StandardCursorType.Hand),
            Template = new FuncControlTemplate<Button>((_, _) =>
            {
                box.Child = new ContentPresenter { Name = "Words", [~ContentPresenter.ContentProperty] = new TemplateBinding(ContentControl.ContentProperty) };
                return box;
            }),
        };
        button.PointerEntered += (_, _) => (box.Background, box.BorderBrush) = (over, edge ?? over);
        button.PointerExited += (_, _) => (box.Background, box.BorderBrush) = (back, edge ?? back);
        button.Click += (_, _) => click();
        return button;
    }

    protected void Open(string page) => _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri(page));

    protected static StackPanel Row(params Control[] parts)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.AddRange(parts);
        return row;
    }

    /// <summary>He on the left, the big line and the small one beside him.</summary>
    protected Control Head(Func<long, Act> does, string title, string small)
    {
        var c = Look.Colors();
        var text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Bottom, Children = { Text(title, c.Ink, 21, FontWeight.Medium), Text(small, c.Dim, 14) } };
        var head = new DockPanel { Margin = new(0, 0, 0, 14), Children = { text } };
        if (Look.Who() is { } who)
        {
            var otter = new OtterPlays(does, 1.75, who) { Margin = new(0, 0, 10, 0) };
            otter.AttachedToVisualTree += (_, _) => Look.Here?.Invoke(true);
            otter.DetachedFromVisualTree += (_, _) => Look.Here?.Invoke(false);
            DockPanel.SetDock(otter, Dock.Left);
            head.Children.Insert(0, otter);
        }
        return head;
    }

    protected Control News(Release release)
    {
        var c = Look.Colors();
        var list = new StackPanel { Name = "News", Spacing = 6, Margin = new(0, 0, 0, 16) };
        // Asked in both languages, so that it is clear which one the app speaks.
        var news = T("en", "de") == "de" ? release.NewsInGerman : release.News;
        foreach (var one in news.Take(3).DefaultIfEmpty(T("Small improvements and fixes.", "Kleine Verbesserungen und Korrekturen.")))
        {
            var dot = Text("•", c.Link);
            DockPanel.SetDock(dot, Dock.Left);
            dot.Margin = new(2, 0, 10, 0);
            list.Children.Add(new DockPanel { Children = { dot, Text(one, c.Ink) } });
        }
        return list;
    }

    protected static DockPanel Ends(Control left, Control right)
    {
        DockPanel.SetDock(right, Dock.Right);
        return new DockPanel { LastChildFill = false, Children = { right, left } };
    }

    protected Border Card(Control content)
    {
        var c = Look.Colors();
        return new()
        {
            Width = 430, Background = c.Card, BorderBrush = c.Line, BorderThickness = new(1), CornerRadius = new(Look.Corner + 6), Padding = new(24, 20), BoxShadow = BoxShadows.Parse("0 6 20 0 #330A1C24"),
            Child = content,
        };
    }
}

internal static class VisualRoots
{
    public static TopLevel? GetVisualRootOrNull(this Visual visual) => TopLevel.GetTopLevel(visual);
}

/// <summary>The quiet line that says there is a new version, and the panel it opens. Takes no room while there is none.</summary>
public sealed class UpdateLine : UpdateView
{
    private readonly Popup _popup = new() { IsLightDismissEnabled = true, ShouldUseOverlayLayer = true };
    private readonly Decorator _slot = new(), _card = new();
    private (bool Dot, string? Text) _line;
    private (UpdateStep Step, string? Tag) _panel;
    private TextBlock? _pillText, _amount;
    private Border? _done;

    /// <param name="stretch">As wide as its place, such as in a side bar.</param>
    public UpdateLine(Updates updates, UpdateLook look, PlacementMode panel, bool stretch = false) : base(updates, look)
    {
        (Name, IsVisible, Stretch) = ("UpdateLine", false, stretch);
        _popup.Placement = panel;
        _popup.PlacementTarget = this;
        _popup.Child = _card;
        Children.Add(_slot);
        Children.Add(_popup);
        // Room for the shadow, taken back by the offsets.
        const int shadow = 24;
        _card.Padding = new(shadow);
        (_popup.HorizontalOffset, _popup.VerticalOffset) = panel switch
        {
            PlacementMode.RightEdgeAlignedBottom => (18 - shadow, shadow), // out of the side bar
            PlacementMode.BottomEdgeAlignedRight => (shadow, 8 - shadow),
            _ => (-shadow, 8 - shadow),
        };
        _popup.Opened += (_, _) => { _panel = default; Show(); };
        _popup.Closed += (_, _) => { _panel = default; Show(); };
        _popup.KeyDown += (_, e) => { if (e.Key == Key.Escape) (_popup.IsOpen, e.Handled) = (false, true); };
    }

    private bool Stretch { get; }

    public void OpenPanel() => _popup.IsOpen = IsVisible;

    protected override void Forget() => (_line, _panel) = (default, default);

    protected override void Show()
    {
        var text = Updates.Line(Look.T);
        IsVisible = text is not null;
        if (text is null)
        {
            _popup.IsOpen = false;
            Forget();
            return;
        }
        // While the panel is open the dot stays as wide as the line, or the panel would jump.
        var dot = Updates is { IsLater: true, Step: UpdateStep.Quiet } && !_popup.IsOpen;
        if (_line.Text is null || _line.Dot != dot)
            _slot.Child = dot ? Dot() : Pill();
        _line = (dot, text);
        if (!dot)
            _pillText!.Text = text;
        AutomationProperties.SetName(_slot.Child!, T($"New version: {text}", $"Neue Version: {text}"));
        if (!_popup.IsOpen)
            return;
        if (_panel != (Updates.Step, Updates.Newest!.Tag))
        {
            _panel = (Updates.Step, Updates.Newest.Tag);
            _card.Child = Card(Build(Updates.Newest));
        }
        if (Updates.Step == UpdateStep.Getting && _done is not null)
        {
            _done.Width = 380 * Updates.Share;
            _amount!.Text = T($"{Mb(Updates.Newest.Size * Updates.Share)} of {Mb(Updates.Newest.Size)} MB", $"{Mb(Updates.Newest.Size * Updates.Share)} von {Mb(Updates.Newest.Size)} MB");
        }
    }

    private static int Mb(double bytes) => (int)Math.Round(bytes / (1 << 20));

    private Button Pill()
    {
        var c = Look.Colors();
        _pillText = Text("", c.PillInk, 14, FontWeight.Medium);
        _pillText.TextWrapping = TextWrapping.NoWrap;
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, Children = { new Parcel(), _pillText } };
        _pillText.VerticalAlignment = VerticalAlignment.Center;
        var pill = Plain("UpdatePill", content, () => _popup.IsOpen = !_popup.IsOpen, c.Pill, c.PillOver, null, new(Stretch ? Look.Corner : 99), Stretch ? new(12, 9) : new(12, 6));
        pill.HorizontalAlignment = Stretch ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        return pill;
    }

    private Button Dot()
    {
        var c = Look.Colors();
        var dot = Plain("UpdateDot", new Border { Width = 10, Height = 10, CornerRadius = new(5), Background = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B)) }, () => _popup.IsOpen = true, Brushes.Transparent, c.PillOver, null, new(99), new(8));
        dot.HorizontalAlignment = HorizontalAlignment.Left;
        ToolTip.SetTip(dot, Updates.Line(Look.T));
        return dot;
    }

    private StackPanel Build(Release r)
    {
        var c = Look.Colors();
        Button Go(string name, string text, Action click) => Press(name, text, click, c.Go, c.GoOver, c.GoInk, edge: false);
        Button Again() => Go("TryAgain", T("Try again", "Noch einmal"), () => _ = Updates.GetAsync());
        Button NotNow() => Press("NotNow", T("Not now", "Nicht jetzt"), () => _popup.IsOpen = false);
        var all = Press("AllChanges", T("All changes", "Alle Änderungen"), () => Open(Updates.PageOf(r)), Brushes.Transparent, c.Soft, c.Link, edge: false);
        var panel = new StackPanel();
        void Add(params Control[] parts) => panel.Children.AddRange(parts);
        switch (Updates.Step)
        {
            case UpdateStep.Getting:
                _done = new() { Height = 8, CornerRadius = new(4), Background = c.Go, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
                _amount = Text("", c.Dim, 14);
                _amount.VerticalAlignment = VerticalAlignment.Center;
                Add(Head(ms => new(Moves.Bringing(ms)), T($"Getting {r.Name}", $"{r.Name} wird geholt"), T("Keep working, it takes a moment", "Arbeite ruhig weiter, es dauert einen Moment")),
                    new Border { Height = 8, CornerRadius = new(4), Background = c.Soft, Margin = new(0, 0, 0, 10), Child = _done }, Ends(_amount, Press("Cancel", T("Cancel", "Abbrechen"), Updates.Cancel)));
                break;
            case UpdateStep.Installing:
                Add(Head(ms => new(Moves.Bringing(ms)), T($"Installing {r.Name}", $"{r.Name} wird installiert"), T($"{Look.App} closes and opens again", $"{Look.App} schließt und öffnet sich wieder")));
                break;
            case UpdateStep.Failed:
                Add(Head(ms => new(Moves.Idle(ms)), T("That didn’t work", "Das hat nicht geklappt"), T($"{r.Name} is not installed", $"{r.Name} ist nicht installiert")),
                    // A software app wouldn't install the file over this Flatpak, so don't send people there.
                    Note(Updates.Kind == PackageKind.Flatpak ? T("Check your connection and try again.", "Prüf deine Verbindung und versuch es noch einmal.") : T("Check your connection and try again, or get the file from GitHub yourself.", "Prüf deine Verbindung und versuch es noch einmal, oder hol dir die Datei selbst von GitHub.")),
                    Updates.Kind == PackageKind.Flatpak ? Row(Again()) : Row(Again(), Press("OpenPage", T("Open GitHub", "GitHub öffnen"), () => Open(Updates.PageOf(r)))));
                break;
            case UpdateStep.Ready when Updates.Command is { } command:
                Add(Glad(T("One command installs it", "Ein Befehl installiert es")),
                    Note(T($"A Flatpak can’t update itself. Paste this into a terminal and press Enter. {Look.App} then closes and opens again.", $"Ein Flatpak kann sich nicht selbst aktualisieren. Füg das in ein Terminal ein und drück Enter. {Look.App} schließt und öffnet sich dann wieder.")),
                    new Border { Background = c.Soft, CornerRadius = new(8), Padding = new(12, 10), Margin = new(0, 0, 0, 14), Child = new SelectableTextBlock { Name = "Command", Text = command, Foreground = c.Ink, FontFamily = new("Cascadia Mono,Consolas,DejaVu Sans Mono,monospace"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap } },
                    Row(Copy(Go, command), NotNow()));
                break;
            case UpdateStep.Ready when Updates.Kind is PackageKind.Deb or PackageKind.Rpm:
                Add(Glad(T("Your system installs it", "Dein System installiert es")),
                    Note(T($"Your software app opens with the file and asks for your password. Then start {Look.App} again.", $"Deine Software-App öffnet sich mit der Datei und fragt nach deinem Passwort. Starte {Look.App} danach neu.") + " " + Look.Keeps()),
                    Row(Go("Install", T("Open it", "Öffnen"), () => _ = Updates.InstallAsync()), NotNow()));
                break;
            case UpdateStep.Ready:
                Add(Glad(T($"{Look.App} closes and opens again", $"{Look.App} schließt und öffnet sich wieder")), Note(Look.Keeps()), Row(Go("Install", T("Install now", "Jetzt installieren"), () => _ = Updates.InstallAsync()), NotNow()));
                break;
            default:
                var get = r.File is null
                    ? Go("OpenPage", T("Get it on GitHub", "Von GitHub holen"), () => Open(Updates.PageOf(r)))
                    : Go("Get", T($"Get it, {Mb(r.Size)} MB", $"Holen, {Mb(r.Size)} MB"), () => _ = Updates.GetAsync());
                Add(Head(ms => new(Moves.Bringing(ms)), T($"Version {r.Name} is here", $"Version {r.Name} ist da"), T($"You have {Updates.Current.ToString(3)}", $"Du hast {Updates.Current.ToString(3)}")), News(r),
                    Ends(Row(get, Press("Later", T("Later", "Später"), () => { _popup.IsOpen = false; Updates.Later(); })), all));
                break;
        }
        return panel;

        Control Glad(string small) => Head(ms => new(Moves.Bringing(ms, glad: true)), T($"{r.Name} is ready", $"{r.Name} ist bereit"), small);
        TextBlock Note(string text)
        {
            var note = Text(text, c.Ink);
            note.Margin = new(0, 0, 0, 14);
            return note;
        }
    }

    private Button Copy(Func<string, string, Action, Button> go, string command)
    {
        Button copy = null!;
        copy = go("Copy", T("Copy the command", "Befehl kopieren"), async () =>
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
                return;
            await clipboard.SetTextAsync(command);
            ((TextBlock)copy.Content!).Text = T("Copied", "Kopiert");
        });
        return copy;
    }
}

/// <summary>What is new, once after an update. It lies over the whole window, so it goes last into the window's panel.</summary>
/// <param name="may">False while something else has the window, such as the first start.</param>
public sealed class WhatsNewView : UpdateView
{
    private readonly Func<bool>? _may;
    private string? _shown;

    public WhatsNewView(Updates updates, UpdateLook look, Func<bool>? may = null) : base(updates, look)
    {
        (_may, Name, IsVisible) = (may, "WhatsNew", false);
        Background = new SolidColorBrush(Color.FromArgb(0x66, 0x0A, 0x1C, 0x24));
        AddHandler(KeyDownEvent, (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Updates.SeenNews(); } });
    }

    protected override void Forget() => _shown = null;

    protected override void Show()
    {
        var release = _may?.Invoke() == false ? null : Updates.WhatsNew;
        IsVisible = release is not null;
        if (release?.Tag == _shown)
            return;
        _shown = release?.Tag;
        Children.Clear();
        if (release is null)
            return;
        var c = Look.Colors();
        var nice = Press("Nice", T("Nice", "Fein"), Updates.SeenNews, c.Go, c.GoOver, c.GoInk, edge: false);
        var all = Press("AllChanges", T("All changes", "Alle Änderungen"), () => Open(Updates.PageOf(release)), Brushes.Transparent, c.Soft, c.Link, edge: false);
        var card = Card(new StackPanel
        {
            Children = { Head(ms => Moves.Cheer(ms) ?? new(Moves.Idle(ms)), T($"Welcome to {release.Name}", $"Willkommen bei {release.Name}"), T("Here is what’s new", "Das ist neu")), News(release), Ends(nice, all) },
        });
        (card.HorizontalAlignment, card.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        Children.Add(card);
        Dispatcher.UIThread.Post(() => nice.Focus());
    }
}

/// <summary>The part for the settings: look once a day or not, which version this is, and look now.</summary>
/// <param name="check">Makes the app's own check box or switch from a text, a state and what to do.</param>
/// <param name="button">Makes the app's own button from a name, a text and what to do.</param>
public sealed class UpdateSetting : StackPanel
{
    public UpdateSetting(Updates updates, UpdateLook look, Func<string, bool, Action<bool>, Control> check, Func<string, string, Action, Control> button)
    {
        (Name, Spacing) = ("UpdateSetting", 6);
        var (t, c) = (look.T, look.Colors());
        var hint = new TextBlock { Text = t("Asks GitHub for the newest version number. Nothing about you is sent.", "Fragt GitHub nach der neuesten Versionsnummer. Über dich wird nichts gesendet."), Foreground = c.Dim, FontSize = 13, TextWrapping = TextWrapping.Wrap };
        var version = new TextBlock { Name = "Version", Text = $"{look.App} {updates.Current.ToString(3)}", Foreground = c.Ink, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        Control now = null!;
        now = button("LookNow", t("Look now", "Jetzt nachsehen"), async () =>
        {
            now.IsEnabled = false;
            var asked = await updates.LookAsync(now: true);
            now.IsEnabled = true;
            version.Text = $"{look.App} {updates.Current.ToString(3)}, " + (!asked ? t("GitHub didn’t answer", "GitHub hat nicht geantwortet") : updates.Newest is { } r ? t($"{r.Name} is here", $"{r.Name} ist da") : t("the newest one", "die neueste"));
        });
        DockPanel.SetDock(now, Dock.Right);
        Children.Add(check(t("Look for new versions once a day", "Einmal am Tag nach neuen Versionen sehen"), updates.On, on => updates.On = on));
        Children.Add(hint);
        Children.Add(new DockPanel { Margin = new(0, 6, 0, 0), Children = { now, version } });
    }
}

/// <summary>A small parcel, in pixels like his.</summary>
internal sealed class Parcel : Control
{
    private static readonly IBrush Ink = Paint(0x16333C), Box = Paint(0xCFA653), Light = Paint(0xF3D48A), Ribbon = Paint(0xF0603F);

    public Parcel() => (Width, Height, VerticalAlignment) = (21, 16.5, VerticalAlignment.Center);

    private static IBrush Paint(uint color) => new SolidColorBrush(Color.FromUInt32(0xFF000000 | color)).ToImmutable();

    public override void Render(DrawingContext context)
    {
        void Fill(IBrush brush, double x, double y, double w, double h) => context.FillRectangle(brush, new(x * 1.5, y * 1.5, w * 1.5, h * 1.5));
        Fill(Ink, 0, 3, 14, 7);
        Fill(Ink, 1, 2, 12, 9);
        Fill(Box, 1, 3, 12, 7);
        Fill(Light, 1, 3, 12, 1);
        Fill(Ribbon, 6, 2, 2, 8);
        Fill(Ribbon, 4, 0, 2, 2);
        Fill(Ribbon, 8, 0, 2, 2);
    }
}
