using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static Treetop.Look;

namespace Treetop;

internal sealed partial class MainWindow
{
    private StackPanel Versions()
    {
        var check = Button("Check", _bench.Checking ? Texts.T("Checking…", "Prüft…") : Texts.T("Check now", "Jetzt prüfen"), () => _ = _bench.Check());
        check.IsEnabled = _bench.Source is not null && !_bench.Checking;
        var line1 = Texts.T("One version runs at a time.", "Es läuft immer nur eine Version.");
        if (_bench.Checked is { } at)
            line1 += " " + Texts.T($"Checked at {at:HH:mm}.", $"Geprüft um {at:HH:mm}.");
        var page = Column(10, Head(Texts.T("Versions", "Versionen"), line1, check));
        if (_bench.Problem is { } problem)
            page.Children.Add(Card(Label(problem, 14, color: "Warn"), "Bg", "Warn"));
        if (_bench.Source is null)
            page.Children.Add(Empty(Texts.T("Connect to Azure DevOps to get your builds.", "Verbinde Azure DevOps, um deine Builds zu bekommen."), Page.Setup, Texts.T("Open settings", "Einstellungen öffnen")));
        else if (_bench.Rules.Count == 0)
            page.Children.Add(Empty(Texts.T("Say which pipeline runs you want.", "Sag, welche Pipeline-Läufe du willst."), Page.Rules, Texts.T("Add a rule", "Regel anlegen")));
        if (_bench.Running is { } running)
            page.Children.Add(Now(running));
        // Release lines in the order of their rules, the newest run first.
        foreach (var line in _bench.Builds.OrderByDescending(b => b.Run).GroupBy(b => b.Line).OrderBy(g => _bench.Rules.FindIndex(r => r.Folder == g.Key)))
        {
            var rows = Column(0);
            foreach (var build in line)
                rows.Children.Add(BuildRow(build, _bench.Builds.IndexOf(build), rows.Children.Count > 0));
            var card = Card(rows);
            card.Padding = new(14, 2);
            var title = Heading(line.Key, 14);
            title.Margin = new(2, 8, 0, 0);
            page.Children.Add(title);
            page.Children.Add(card);
        }
        return page;
    }

    private Border Empty(string text, Page to, string button) =>
        Card(Column(8, Label(text), Left(Button("Empty", button, () => Show(to), main: true))));

    private Border Now(Build running)
    {
        var buttons = Row(8,
            Button("Restart", Texts.T("Restart", "Neu starten"), () => _ = _bench.Start(running)),
            Button("StopAll", Texts.T("Stop all", "Alle beenden"), () => _ = _bench.Stop()));
        buttons.Children[0].IsEnabled = !_bench.Busy;
        if (_bench.Stuck)
            buttons.Children.Add(Button("ForceStop", Texts.T("Force stop", "Hart beenden"), () => _ = _bench.Stop(hard: true)));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        var parts = new WrapPanel { ItemSpacing = 16, LineSpacing = 4 };
        foreach (var step in _bench.StepsOf(_bench.Setup.RunningLine).Where(s => s.Origin != Origin.Off).Select(s => s.Item).Where(s => s.Name.Length > 0))
        {
            var alive = _bench.IsAlive(step);
            parts.Children.Add(Label((alive ? "● " : "○ ") + step.Name, 14, color: alive ? "Accent" : "Dim"));
        }
        var top = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Right);
        top.Children.AddRange([buttons, Column(2, Label(_bench.Busy ? Texts.T("Working…", "Arbeitet…") : Texts.T("Now running", "Läuft gerade"), 13, color: "Dim"), Heading(running.Name, 17))]);
        return Card(Column(8, top, parts), "Bg", "Go");
    }

    private DockPanel BuildRow(Build build, int at, bool lineAbove)
    {
        var running = build == _bench.Running;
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
                Button("Yes" + at, Texts.T("Delete", "Löschen"), () => { _deleting = null; _bench.Delete(build); }),
                Button("No" + at, Texts.T("Keep", "Behalten"), () => { _deleting = null; Draw(); }),
            ]);
        }
        else if (build.State == State.Downloading)
            actions.Children.Add(Button("Cancel" + at, Texts.T("Cancel", "Abbrechen"), () => _bench.Cancel(build)));
        else if (build.State == State.NotHere)
            actions.Children.Add(Button("Download" + at, Texts.T("Download", "Laden"), () => _ = _bench.Download(build)));
        else if (running)
            actions.Children.Add(Button("Stop" + at, Texts.T("Stop", "Beenden"), () => _ = _bench.Stop()));
        else
            actions.Children.AddRange(
            [
                Button("Delete" + at, Texts.T("Delete", "Löschen"), () => { _deleting = build; Draw(); }),
                Button("Start" + at, _bench.Running is null ? Texts.T("Start", "Starten") : Texts.T("Switch to", "Wechseln"), () => _ = _bench.Start(build), main: true),
            ]);
        actions.IsEnabled = !_bench.Busy || build.State != State.Ready;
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
