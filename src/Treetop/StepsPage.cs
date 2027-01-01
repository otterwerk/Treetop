using Avalonia.Controls;
using Avalonia.Input;
using static Treetop.Look;

namespace Treetop;

/// <summary>The start order, put together by dragging the programs of the newest build into place.</summary>
internal sealed partial class MainWindow
{
    private StackPanel Steps()
    {
        var page = Column(10, _wizard is null
            ? Head(Texts.T("Start order", "Startreihenfolge"),
                Texts.T("Drag to sort. Started from top to bottom, stopped from bottom to top.",
                    "Zum Sortieren ziehen. Gestartet von oben nach unten, beendet von unten nach oben."))
            : Head(Texts.T("What should start?", "Was soll starten?"),
                Texts.T("Drag programs into the order they should start in. Drag one back up to leave it out.",
                    "Zieh die Programme in die Reihenfolge, in der sie starten sollen. Zurück nach oben gezogen, bleibt eines draußen.")));
        if (_wizard is null)
            page.Children.Add(LineTabs());
        if (_line.Length > 0 && _bench.Differences(_line) is { Steps.Order.Count: > 0 })
            page.Children.Add(Row(8, Label(Texts.T($"{_line} has its own order.", $"{_line} hat eine eigene Reihenfolge."), 14, color: "Dim"),
                Button("DefaultOrder", Texts.T("Use default order", "Reihenfolge wie Standard"), () => { _bench.DefaultOrder<Step>(_line); Draw(); })));
        page.Children.Add(Unused());
        foreach (var (item, origin, i) in Rows(_bench.Steps, _bench.StepsOf))
        {
            var row = origin is Origin.Default or Origin.Off && _line.Length > 0
                ? Inherited(item, origin, i, item.Name, item.Program, sortable: true)
                : StepCard(item, origin, i);
            Takes(row, what => Place(what, i));
            page.Children.Add(row);
        }
        var end = Card(Label(Texts.T("Drop a program here to start it last.", "Zieh ein Programm hierher, um es zuletzt zu starten."), 13, color: "Dim"), "Bg");
        Takes(end, what => Place(what, int.MaxValue));
        page.Children.Add(end);
        page.Children.Add(Left(Button("AddStep", _line.Length == 0 ? Texts.T("Add by hand", "Von Hand hinzufügen") : Texts.T($"Add for {_line} only", $"Nur für {_line} hinzufügen"),
            () => { Put(new Step()); Draw(); })));
        return page;
    }

    private Step Put(Step step)
    {
        if (_line.Length == 0)
            _bench.Add(step);
        else
            _bench.AddFor(_line, step);
        return step;
    }

    private List<Step> Order() => _line.Length == 0 ? [.. _bench.Steps] : [.. _bench.StepsOf(_line).Select(s => s.Item)];

    /// <summary>What was dragged goes to this place: a step by its id ("step:…") or a program of the build ("exe:…").</summary>
    internal void Place(string what, int at)
    {
        Step? step = null;
        if (what.StartsWith("exe:"))
        {
            var program = what[4..];
            step = Put(new Step { Name = Path.GetFileNameWithoutExtension(program.Replace('\\', '/')), Program = program });
        }
        else if (what.StartsWith("step:"))
            step = Order().FirstOrDefault(s => s.Id == what[5..]);
        if (step is null)
            return;
        var order = Order();
        var from = order.FindIndex(s => s.Id == step.Id);
        var to = Math.Min(at, order.Count - 1);
        // Down means behind the one it was dropped on, up means before it. Both are its place.
        for (; from > to; from--)
        {
            if (_line.Length == 0)
                _bench.MoveUp(step);
            else
                _bench.MoveUpFor(_line, step);
        }
        for (; from < to; from++)
        {
            var below = Order()[from + 1];
            if (_line.Length == 0)
                _bench.MoveUp(below);
            else
                _bench.MoveUpFor(_line, below);
        }
        Draw();
    }

    /// <summary>The programs of the newest build that are not in the order.</summary>
    private Control Unused()
    {
        var used = Order().Select(s => s.Program.Trim().Replace('/', '\\')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var free = Programs().Where(p => !used.Contains(p)).ToList();
        var chips = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        for (var i = 0; i < free.Count; i++)
        {
            var program = free[i];
            var grip = Label("⠿  " + program, 14);
            grip.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            var add = Button("AddProgram" + i, "+", () => Place("exe:" + program, int.MaxValue)).Say(Texts.T($"Add {program}", $"{program} hinzufügen"));
            var chip = Card(Row(8, grip, add), "Bg");
            chip.Padding = new(10, 4);
            Drags(grip, "exe:" + program);
            chips.Children.Add(chip);
        }
        if (free.Count == 0)
            chips.Children.Add(Label(Newest() is null
                ? Texts.T("Once a build is downloaded, its programs show up here to drag in.", "Sobald ein Build geladen ist, stehen hier seine Programme zum Hineinziehen.")
                : Texts.T("Every program of the newest build is in the order.", "Alle Programme des neuesten Builds sind eingeordnet."), 13, color: "Dim"));
        var box = Card(Column(8, Label(Texts.T("Also in the build", "Auch im Build"), 13, color: "Dim"), chips));
        // A step dragged back up here is left out.
        Takes(box, what =>
        {
            if (what.StartsWith("step:") && Order().FirstOrDefault(s => s.Id == what[5..]) is { } step)
            {
                if (_line.Length == 0)
                    _bench.Remove(step);
                else if (_bench.Steps.Any(s => s.Id == step.Id))
                    _bench.OffFor(_line, step);
                else
                    _bench.UseDefault(_line, step);
                Draw();
            }
        });
        return box;
    }

    private List<string> Programs()
    {
        if (Newest() is not { } build)
            return [];
        var folder = _bench.FolderOf(build);
        try
        {
            return
            [
                .. Directory.EnumerateFiles(folder, "*.exe", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                    .Select(f => Path.GetRelativePath(folder, f).Replace('/', '\\'))
                    .Order(StringComparer.OrdinalIgnoreCase)
                    .Take(60),
            ];
        }
        catch (Exception e) when (e is IOException or ArgumentException)
        {
            return [];
        }
    }

    private static void Drags(Control handle, string what)
    {
        handle.Cursor = new(StandardCursorType.Hand);
        handle.PointerPressed += async (_, e) =>
        {
            if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed)
                return;
            var data = new DataTransfer();
            data.Add(DataTransferItem.CreateText(what));
            await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Move);
        };
    }

    private static void Takes(Control target, Action<string> take)
    {
        DragDrop.SetAllowDrop(target, true);
        target.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (e.DataTransfer.TryGetText() is { } what)
            {
                e.Handled = true;
                take(what);
            }
        });
    }

    private Border StepCard(Step step, Origin origin, int i)
    {
        var shows = Choice("Shows" + i, [Texts.T("Command line", "Konsole"), Texts.T("Window", "Fenster")], (int)step.Shows, v => { step.Shows = (Shows)v; _bench.Edited(); }, 150);
        var number = Input("WaitFor" + i, step.WaitFor.ToString(), v => step.WaitFor = int.TryParse(v, out var n) ? n : 0, 80);
        var numberLabel = Label("", 13, color: "Dim");
        var numberField = Column(3, numberLabel, Left(number));
        void Number()
        {
            numberField.IsVisible = step.Wait != Wait.None;
            numberLabel.Text = step.Wait == Wait.Port ? "Port" : Texts.T("Seconds", "Sekunden");
            number.Say(numberLabel.Text);
        }
        var wait = Choice("Wait" + i,
            [
                Texts.T("start the next one right away", "gleich das nächste starten"),
                Texts.T("wait a few seconds, then start the next", "ein paar Sekunden warten, dann das nächste"),
                Texts.T("wait until this one answers on a port", "warten, bis es auf einem Port antwortet"),
            ],
            (int)step.Wait, v => { step.Wait = (Wait)v; Number(); _bench.Edited(); }, 320);
        Number();
        var admin = new CheckBox { Name = "Admin" + i, Content = Texts.T("Run as administrator", "Als Administrator ausführen"), IsChecked = step.AsAdmin };
        admin.IsCheckedChanged += (_, _) => { step.AsAdmin = admin.IsChecked == true; _bench.Edited(); };
        var grip = Label("⠿", 20, color: "Dim");
        grip.Say(Texts.T("Drag to sort", "Zum Sortieren ziehen"));
        Drags(grip, "step:" + step.Id);
        var buttons = ItemButtons(step, origin, i, "Step", () => _bench.MoveUp(step), () => _bench.Remove(step));
        var bottom = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Right);
        bottom.Children.AddRange([buttons, admin]);
        var fields = new WrapPanel { ItemSpacing = 10, LineSpacing = 8 };
        fields.Children.AddRange(
        [
            grip,
            Field("Name", Input("Name" + i, step.Name, v => step.Name = v, 130)),
            Field(Texts.T("Program in the version's folder", "Programm im Ordner der Version"), Input("Program" + i, step.Program, v => step.Program = v, 250)),
            Field(Texts.T("Arguments", "Argumente"), Input("Arguments" + i, step.Arguments, v => step.Arguments = v, 160)),
            Field(Texts.T("Shows as", "Läuft als"), shows),
            Field(Texts.T("Then", "Danach"), wait),
            numberField,
        ]);
        return Card(Column(10, Marked(origin, fields), bottom));
    }
}
