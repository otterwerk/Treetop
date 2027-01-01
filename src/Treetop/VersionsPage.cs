using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Layout;
using Avalonia.Media;
using static Treetop.Look;

namespace Treetop;

internal sealed partial class MainWindow
{
    private StackPanel Versions()
    {
        var bench = _bench;
        var check = Button("Check", bench.Checking ? Texts.T("Checking…", "Prüft…") : Texts.T("Check now", "Jetzt prüfen"), () => _ = bench.Check());
        check.IsEnabled = bench.Source is not null && !bench.Checking;
        var line1 = Texts.T("One version runs at a time.", "Es läuft immer nur eine Version.");
        if (bench.Checked is { } at)
            line1 += " " + Texts.T($"Checked at {at:HH:mm}.", $"Geprüft um {at:HH:mm}.");
        var one = _grove.Benches.Count == 1;
        var lines = LinesOf(bench);
        if (!lines.Contains(_filter))
            _filter = "";
        var setUp = Button("SetUp", Texts.T("⚙  Set up", "⚙  Einrichten"), () => OpenSetUp(""));
        var page = Column(10, Head(one && _filter.Length > 0 ? _filter : bench.Product.Name, line1, Row(8, check, setUp)));
        // With one product the lines are branches on the tree. With more, they are chosen here.
        if (!one && lines.Count > 1)
        {
            var chips = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
            var i = 0;
            foreach (var line in lines.Prepend(""))
            {
                var chip = Button("Filter" + i++, line.Length == 0 ? Texts.T("All", "Alle") : line, () => { _filter = line; Draw(); });
                chip.CornerRadius = new(20);
                if (line == _filter)
                    chip.Paint(BackgroundProperty, "Sel").Paint(BorderBrushProperty, "Accent");
                chips.Children.Add(chip);
            }
            page.Children.Add(chips);
        }
        if (_grove.Note is { } note)
            page.Children.Add(Card(Label(note, 14)));
        if (bench.Problem is { } problem)
            page.Children.Add(Card(Label(problem, 14, color: "Warn"), "Bg", "Warn"));
        if (bench.Source is null)
            page.Children.Add(Empty(Texts.T("Connect to Azure DevOps to get your builds.", "Verbinde Azure DevOps, um deine Builds zu bekommen."), "builds", Texts.T("Connect", "Verbinden")));
        else if (bench.Rules.Count == 0)
            page.Children.Add(Empty(Texts.T("Say which pipeline runs you want.", "Sag, welche Pipeline-Läufe du willst."), "builds", Texts.T("Add a release line", "Release-Linie anlegen")));
        if (bench.Running is { } running)
            page.Children.Add(Now(bench, running));
        // Release lines in the order of their rules, the newest run first.
        foreach (var line in bench.Builds.Where(b => _filter.Length == 0 || b.Line == _filter).OrderByDescending(b => b.Run).GroupBy(b => b.Line).OrderBy(g => bench.Rules.FindIndex(r => r.Folder == g.Key)))
        {
            var rows = Column(0);
            foreach (var build in line)
                rows.Children.Add(BuildRow(bench, build, bench.Builds.IndexOf(build), rows.Children.Count > 0));
            var card = Card(rows);
            card.Padding = new(14, 2);
            var title = Heading(line.Key, 14);
            title.Margin = new(2, 8, 0, 0);
            page.Children.Add(title);
            page.Children.Add(card);
        }
        return page;
    }

    private Border Empty(string text, string section, string button) =>
        Card(Column(8, Label(text), Left(Button("Empty", button, () => OpenSetUp(section), main: true))));

    /// <summary>The version picked on the home page, per product.</summary>
    private readonly Dictionary<Workbench, Build> _wanted = [];

    private bool Choosing() => _shown == Page.Home && _page.Content is StackPanel page
        && page.GetLogicalDescendants().OfType<ComboBox>().Any(c => c.IsDropDownOpen);

    /// <summary>Every product at a glance, each with one click to switch its version.</summary>
    private StackPanel Home()
    {
        var page = Column(10, Head(Texts.T("What's running", "Was läuft"), Texts.T("All your products.", "Alle deine Produkte.")));
        if (_grove.Note is { } note)
            page.Children.Add(Card(Label(note, 14)));
        var at = 0;
        foreach (var bench in _grove.Benches)
            page.Children.Add(Overview(bench, at++));
        return page;
    }

    private Border Overview(Workbench bench, int at)
    {
        var name = bench.Product.Name.Trim();
        var letter = new Border
        {
            Width = 38, Height = 38, CornerRadius = new(11), VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0),
            Background = Look.Paint("#C5E3B8"),
            Child = new TextBlock
            {
                Text = name.Length > 0 ? name[..1].ToUpperInvariant() : "?", FontFamily = Look.Head, FontSize = 17,
                Foreground = Look.Paint("#132A1E"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var open = Button("Open" + at, name + "  ›", () => { Choose(bench); Show(Page.Versions); });
        (open.FontFamily, open.FontSize, open.FontWeight, open.MinHeight) = (Look.Head, 14, FontWeight.Bold, 0);
        (open.Background, open.BorderThickness, open.Padding) = (Brushes.Transparent, new(0), default);
        open.HorizontalAlignment = HorizontalAlignment.Left;
        var ready = bench.Builds.Where(b => b.State == State.Ready).OrderByDescending(b => b.Run).ToList();
        var running = bench.Running;
        var state = Label(bench.Busy ? Texts.T("Working…", "Arbeitet…")
            : running is not null ? "● " + Texts.T($"Running {running.Name}", $"{running.Name} läuft")
            : Texts.T("Nothing running", "Läuft nichts"), 14, color: running is not null ? "Accent" : "Dim");
        var words = Column(2, open, state);
        if (bench.Problem is { } problem)
            words.Children.Add(Label(problem, 13, color: "Warn"));

        var actions = Row(8);
        actions.VerticalAlignment = VerticalAlignment.Center;
        if (ready.Count > 0)
        {
            var wanted = _wanted.TryGetValue(bench, out var w) && ready.Contains(w) ? w : running is not null && ready.Contains(running) ? running : ready[0];
            var pick = new ComboBox { Name = "Version" + at, ItemsSource = ready.Select(b => b.Name).ToList(), SelectedIndex = ready.IndexOf(wanted), MinWidth = 150 };
            pick.Say(Texts.T($"Version of {name}", $"Version von {name}"));
            var start = Button("HomeStart" + at, running is null ? Texts.T("Start", "Starten") : Texts.T("Switch", "Wechseln"), () => _ = bench.Start(ready[pick.SelectedIndex]), main: true);
            start.IsEnabled = !bench.Busy && wanted != running;
            pick.SelectionChanged += (_, _) =>
            {
                if (pick.SelectedIndex < 0)
                    return;
                _wanted[bench] = ready[pick.SelectedIndex];
                start.IsEnabled = !bench.Busy && ready[pick.SelectedIndex] != bench.Running;
            };
            actions.Children.AddRange([pick, start]);
        }
        // Nothing to start yet: the way to get there.
        if (ready.Count == 0 && running is null)
            actions.Children.Add(Button("HomeSetUp" + at, Texts.T("⚙  Set up", "⚙  Einrichten"), () => { Choose(bench); OpenSetUp(""); }));
        if (running is not null)
        {
            var stop = Button("HomeStop" + at, Texts.T("Stop", "Beenden"), () => _ = bench.Stop());
            actions.Children.Add(stop);
            if (bench.Stuck)
                actions.Children.Add(Button("HomeForce" + at, Texts.T("Force stop", "Hart beenden"), () => _ = bench.Stop(hard: true)));
        }
        var row = new DockPanel();
        DockPanel.SetDock(letter, Dock.Left);
        DockPanel.SetDock(actions, Dock.Right);
        row.Children.AddRange([letter, actions, words]);
        return Card(row);
    }

    private Border Now(Workbench bench, Build running)
    {
        var buttons = Row(8,
            Button("Restart", Texts.T("Restart", "Neu starten"), () => _ = bench.Start(running)),
            Button("StopAll", Texts.T("Stop all", "Alle beenden"), () => _ = bench.Stop()));
        buttons.Children[0].IsEnabled = !bench.Busy;
        if (bench.Stuck)
            buttons.Children.Add(Button("ForceStop", Texts.T("Force stop", "Hart beenden"), () => _ = bench.Stop(hard: true)));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        var parts = new WrapPanel { ItemSpacing = 16, LineSpacing = 4 };
        foreach (var step in bench.StepsOf(bench.Product.RunningLine).Where(s => s.Origin != Origin.Off).Select(s => s.Item).Where(s => s.Name.Length > 0))
        {
            var alive = bench.IsAlive(step);
            parts.Children.Add(Label((alive ? "● " : "○ ") + step.Name, 14, color: alive ? "Accent" : "Dim"));
        }
        var top = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Right);
        top.Children.AddRange([buttons, Column(2, Label(bench.Busy ? Texts.T("Working…", "Arbeitet…") : Texts.T("Now running", "Läuft gerade"), 13, color: "Dim"), Heading(running.Name, 17))]);
        return Card(Column(8, top, parts), "Bg", "Go");
    }

    private DockPanel BuildRow(Workbench bench, Build build, int at, bool lineAbove)
    {
        var running = build == bench.Running;
        var status = build.State switch
        {
            State.Downloading => Texts.T($"Downloading {build.Percent} %", $"Lädt {build.Percent} %"),
            State.NotHere => Texts.T("Not on this PC", "Nicht auf diesem PC"),
            _ => running ? Texts.T("Running", "Läuft") : Texts.T("Ready to start", "Startbereit"),
        };
        var name = Label(build.Name, 15, FontWeight.Medium);
        name.Width = 130;
        var row = new DockPanel { MinHeight = 46, Name = "Row" + at };
        var actions = Row(6);
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        if (_deleting == build)
        {
            actions.Children.AddRange(
            [
                Label(Texts.T("Delete the files?", "Dateien löschen?"), 14, color: "Warn"),
                Button("Yes" + at, Texts.T("Delete", "Löschen"), () => { _deleting = null; bench.Delete(build); }),
                Button("No" + at, Texts.T("Keep", "Behalten"), () => { _deleting = null; Draw(); }),
            ]);
        }
        else if (build.State == State.Downloading)
            actions.Children.Add(Button("Cancel" + at, Texts.T("Cancel", "Abbrechen"), () => bench.Cancel(build)));
        else if (build.State == State.NotHere)
            actions.Children.Add(Button("Download" + at, Texts.T("Download", "Laden"), () => _ = bench.Download(build)));
        else if (running)
            actions.Children.Add(Button("Stop" + at, Texts.T("Stop", "Beenden"), () => _ = bench.Stop()));
        else
            actions.Children.AddRange(
            [
                Button("Delete" + at, Texts.T("Delete", "Löschen"), () => { _deleting = build; Draw(); }),
                Button("Start" + at, bench.Running is null ? Texts.T("Start", "Starten") : Texts.T("Switch to", "Wechseln"), () => _ = bench.Start(build), main: true),
            ]);
        actions.IsEnabled = !bench.Busy || build.State != State.Ready;
        DockPanel.SetDock(actions, Dock.Right);
        row.Children.AddRange([actions, Row(10, name, Label(status, 14, color: running ? "Accent" : "Dim"))]);
        // The line between two builds of a release line
        if (lineAbove)
        {
            var line = new Border { Height = 1 }.Paint(Border.BackgroundProperty, "Line");
            DockPanel.SetDock(line, Dock.Top);
            row.Children.Insert(0, line);
        }
        return row;
    }
}
