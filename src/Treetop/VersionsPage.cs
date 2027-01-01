using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static Treetop.Look;

namespace Treetop;

internal sealed partial class MainWindow
{
    private StackPanel Versions()
    {
        var checking = _grove.Benches.Any(b => b.Checking);
        var check = Button("Check", checking ? Texts.T("Checking…", "Prüft…") : Texts.T("Check now", "Jetzt prüfen"), () => _ = _grove.Check());
        check.IsEnabled = _grove.Benches.Any(b => b.Source is not null) && !checking;
        var several = _grove.Benches.Count > 1;
        var line1 = several
            ? Texts.T("One version of each product runs at a time.", "Von jedem Produkt läuft immer nur eine Version.")
            : Texts.T("One version runs at a time.", "Es läuft immer nur eine Version.");
        if (_grove.Benches.Max(b => b.Checked) is { } at)
            line1 += " " + Texts.T($"Checked at {at:HH:mm}.", $"Geprüft um {at:HH:mm}.");
        var page = Column(10, Head(Texts.T("Versions", "Versionen"), line1, check));
        if (_grove.Note is { } note)
            page.Children.Add(Card(Label(note, 14)));
        for (var p = 0; p < _grove.Benches.Count; p++)
            Of(page, _grove.Benches[p], p);
        return page;
    }

    /// <summary>One product on the list of versions. Control names of further products start with their number.</summary>
    private void Of(StackPanel page, Workbench bench, int p)
    {
        var tag = p == 0 ? "" : $"{p}_";
        if (_grove.Benches.Count > 1)
        {
            var name = Heading(bench.Product.Name, 18);
            name.Margin = new(2, 10, 0, 0);
            page.Children.Add(name);
        }
        if (bench.Problem is { } problem)
            page.Children.Add(Card(Label(problem, 14, color: "Warn"), "Bg", "Warn"));
        if (bench.Source is null)
            page.Children.Add(Empty(tag, Texts.T("Connect to Azure DevOps to get your builds.", "Verbinde Azure DevOps, um deine Builds zu bekommen."), bench, Page.Setup, Texts.T("Open settings", "Einstellungen öffnen")));
        else if (bench.Rules.Count == 0)
            page.Children.Add(Empty(tag, Texts.T("Say which pipeline runs you want.", "Sag, welche Pipeline-Läufe du willst."), bench, Page.Rules, Texts.T("Add a release line", "Release-Linie anlegen")));
        if (bench.Running is { } running)
            page.Children.Add(Now(bench, running, tag));
        // Release lines in the order of their rules, the newest run first.
        foreach (var line in bench.Builds.OrderByDescending(b => b.Run).GroupBy(b => b.Line).OrderBy(g => bench.Rules.FindIndex(r => r.Folder == g.Key)))
        {
            var rows = Column(0);
            foreach (var build in line)
                rows.Children.Add(BuildRow(bench, build, tag + bench.Builds.IndexOf(build), rows.Children.Count > 0));
            var card = Card(rows);
            card.Padding = new(14, 2);
            var title = Heading(line.Key, 14);
            title.Margin = new(2, 8, 0, 0);
            page.Children.Add(title);
            page.Children.Add(card);
        }
    }

    private Border Empty(string tag, string text, Workbench bench, Page to, string button) =>
        Card(Column(8, Label(text), Left(Button(tag + "Empty", button, () => { _bench = bench; Show(to); }, main: true))));

    private Border Now(Workbench bench, Build running, string tag)
    {
        var buttons = Row(8,
            Button(tag + "Restart", Texts.T(tag + "Restart", "Neu starten"), () => _ = bench.Start(running)),
            Button(tag + "StopAll", Texts.T("Stop all", "Alle beenden"), () => _ = bench.Stop()));
        buttons.Children[0].IsEnabled = !bench.Busy;
        if (bench.Stuck)
            buttons.Children.Add(Button(tag + "ForceStop", Texts.T("Force stop", "Hart beenden"), () => _ = bench.Stop(hard: true)));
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

    private DockPanel BuildRow(Workbench bench, Build build, string at, bool lineAbove)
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
