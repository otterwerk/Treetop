using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static Treetop.Look;

namespace Treetop;

internal sealed partial class MainWindow
{
    private StackPanel Versions()
    {
        var page = Column(10, Head(Texts.T("Versions", "Versionen"),
            Texts.T("One version runs at a time.", "Es läuft immer nur eine Version.")));
        page.Children.Add(Card(Label(Texts.T("Sample data. Nothing is downloaded, started or deleted yet.",
            "Beispieldaten. Noch wird nichts geladen, gestartet oder gelöscht."), 14), "Sel"));
        if (_bench.Running is { } running)
            page.Children.Add(Now(running));
        foreach (var line in _bench.Builds.GroupBy(b => b.Line))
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

    private Border Now(Build running)
    {
        var buttons = Row(8,
            Button("Restart", Texts.T("Restart", "Neu starten"), () => { _bench.Stop(); _bench.Start(running); }),
            Button("StopAll", Texts.T("Stop all", "Alle beenden"), _bench.Stop));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        var parts = new WrapPanel { ItemSpacing = 16, LineSpacing = 4 };
        foreach (var step in _bench.Steps.Where(s => s.Name.Length > 0))
            parts.Children.Add(Label("● " + step.Name, 14, color: "Accent"));
        var top = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Right);
        top.Children.AddRange([buttons, Column(2, Label(Texts.T("Now running", "Läuft gerade"), 13, color: "Dim"), Heading(running.Name, 17))]);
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
            actions.Children.Add(Button("Download" + at, Texts.T("Download", "Laden"), () => _bench.Download(build)));
        else if (running)
            actions.Children.Add(Button("Stop" + at, Texts.T("Stop", "Beenden"), _bench.Stop));
        else
            actions.Children.AddRange(
            [
                Button("Delete" + at, Texts.T("Delete", "Löschen"), () => { _deleting = build; Draw(); }),
                Button("Start" + at, _bench.Running is null ? Texts.T("Start", "Starten") : Texts.T("Switch to", "Wechseln"), () => _bench.Start(build), main: true),
            ]);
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
