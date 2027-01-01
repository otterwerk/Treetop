using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using static Treetop.Look;

namespace Treetop;

internal sealed partial class MainWindow
{
    private StackPanel Rules()
    {
        var page = Column(10, Head(Texts.T("Auto download", "Automatisch laden"),
            Texts.T("New pipeline runs that match a rule are downloaded on their own. Builds you download yourself stay until you delete them.",
                "Neue Pipeline-Läufe, die zu einer Regel passen, werden von selbst geladen. Selbst geladene Builds bleiben, bis du sie löschst.")));
        var at = 0;
        foreach (var rule in _bench.Rules)
        {
            var i = at++;
            var on = new CheckBox { Name = "Download" + i, Content = Texts.T("Download new builds", "Neue Builds laden"), IsChecked = rule.Download };
            on.IsCheckedChanged += (_, _) => { rule.Download = on.IsChecked == true; _bench.Edited(); };
            var keep = new NumericUpDown { Name = "Keep" + i, Value = rule.Keep, Minimum = 1, Maximum = 50, Increment = 1, FormatString = "0", Width = 110 };
            keep.ValueChanged += (_, _) => { rule.Keep = (int)(keep.Value ?? rule.Keep); _bench.Edited(); };
            var remove = Button("RemoveRule" + i, Texts.T("Remove", "Entfernen"), () => { _bench.Remove(rule); Draw(); });
            var bottom = new DockPanel();
            DockPanel.SetDock(remove, Dock.Right);
            bottom.Children.AddRange([remove, on]);
            var fields = new WrapPanel { ItemSpacing = 10, LineSpacing = 8 };
            fields.Children.AddRange(
            [
                Field(Texts.T("Folder name", "Ordnername"), Input("Folder" + i, rule.Folder, v => rule.Folder = v, 90)),
                Field("Pipeline", Suggest("Pipeline" + i, rule.Pipeline, v => rule.Pipeline = v, 170, Offer("pipelines", "", (s, stop) => s.Pipelines(stop)), onlyListed: true)),
                Field("Branch", Suggest("Branch" + i, rule.Branch, v => rule.Branch = v, 140, () => Offer("branches", rule.Pipeline, (s, stop) => s.Branches(rule.Pipeline, stop))())),
                Field(Texts.T("Run tag", "Tag des Laufs"), Suggest("Tag" + i, rule.Tag, v => rule.Tag = v, 110, () => Offer("tags", rule.Pipeline, (s, stop) => s.Tags(rule.Pipeline, stop))())),
                Field(Texts.T("Artifact", "Artefakt"), Suggest("Artifact" + i, rule.Artifact, v => rule.Artifact = v, 110, () => Offer("artifacts", rule.Pipeline, (s, stop) => s.Artifacts(rule.Pipeline, stop))())),
                Field(Texts.T("Keep newest", "Neueste behalten"), keep),
            ]);
            page.Children.Add(Card(Column(10, fields, bottom)));
        }
        page.Children.Add(Left(Button("AddRule", Texts.T("Add rule", "Regel hinzufügen"), () => { _bench.Add(new Rule()); Draw(); })));
        return page;
    }

    private async Task OpenMyFiles()
    {
        try
        {
            var root = _bench.Product.Folder;
            foreach (var folder in _bench.Rules.Where(r => Folders.Safe(r.Folder) is not null).Select(r => Folders.MyFiles(root, r.Folder)).Append(Folders.MyFiles(root)))
                Directory.CreateDirectory(folder);
            await Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(Path.GetDirectoryName(Folders.MyFiles(root))!));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // The folder for the versions is not usable. Settings says which one it is.
        }
    }

    private StackPanel Steps()
    {
        var page = Column(10, Head(Texts.T("Start order", "Startreihenfolge"),
            Texts.T("Started from top to bottom, stopped from bottom to top. Command lines get Ctrl+C.",
                "Gestartet von oben nach unten, beendet von unten nach oben. Konsolen bekommen Strg+C.")));
        page.Children.Add(LineTabs());
        if (_line.Length > 0 && _bench.Differences(_line) is { Steps.Order.Count: > 0 })
            page.Children.Add(Row(8, Label(Texts.T($"{_line} has its own order.", $"{_line} hat eine eigene Reihenfolge."), 14, color: "Dim"),
                Button("DefaultOrder", Texts.T("Use default order", "Reihenfolge wie Standard"), () => { _bench.DefaultOrder<Step>(_line); Draw(); })));
        foreach (var (item, origin, i) in Rows(_bench.Steps, _bench.StepsOf))
        {
            var step = item;
            if (origin is Origin.Default or Origin.Off && _line.Length > 0)
            {
                page.Children.Add(Inherited(step, origin, i, step.Name, step.Program, sortable: true));
                continue;
            }
            var shows = Choice("Shows" + i, [Texts.T("Command line", "Konsole"), Texts.T("Window", "Fenster")], (int)step.Shows, v => { step.Shows = (Shows)v; _bench.Edited(); }, 130);
            var number = Input("WaitFor" + i, step.WaitFor.ToString(), v => step.WaitFor = int.TryParse(v, out var n) ? n : 0, 70);
            var numberField = Field("", number);
            void Number() => numberField.IsVisible = step.Wait != Wait.None;
            var wait = Choice("Wait" + i, [Texts.T("Do not wait", "Nicht warten"), Texts.T("Wait seconds", "Sekunden warten"), Texts.T("Wait for port", "Auf Port warten")],
                (int)step.Wait, v => { step.Wait = (Wait)v; Number(); _bench.Edited(); }, 160);
            Number();
            var admin = new CheckBox { Name = "Admin" + i, Content = Texts.T("As administrator (Windows asks once while Treetop runs)", "Als Administrator (Windows fragt einmal, solange Treetop läuft)"), IsChecked = step.AsAdmin };
            admin.IsCheckedChanged += (_, _) => { step.AsAdmin = admin.IsChecked == true; _bench.Edited(); };
            var buttons = ItemButtons(step, origin, i, "Step", () => _bench.MoveUp(step), () => _bench.Remove(step));
            var bottom = new DockPanel();
            DockPanel.SetDock(buttons, Dock.Right);
            bottom.Children.AddRange([buttons, admin]);
            var fields = new WrapPanel { ItemSpacing = 10, LineSpacing = 8 };
            fields.Children.AddRange(
            [
                Field("Name", Input("Name" + i, step.Name, v => step.Name = v, 110)),
                Field(Texts.T("Program in the version's folder", "Programm im Ordner der Version"), Input("Program" + i, step.Program, v => step.Program = v, 210)),
                Field(Texts.T("Arguments", "Argumente"), Input("Arguments" + i, step.Arguments, v => step.Arguments = v, 140)),
                Field(Texts.T("Shows as", "Läuft als"), shows),
                Field(Texts.T("Then", "Danach"), wait),
                numberField,
            ]);
            page.Children.Add(Card(Column(10, Marked(origin, fields), bottom)));
        }
        page.Children.Add(Left(Button("AddStep", _line.Length == 0 ? Texts.T("Add step", "Schritt hinzufügen") : Texts.T($"Add step for {_line} only", $"Schritt nur für {_line}"),
            () => { if (_line.Length == 0) _bench.Add(new Step()); else _bench.AddFor(_line, new Step()); Draw(); })));
        return page;
    }

    private UpdateLook Kit() => new("Treetop", Texts.T,
        () =>
        {
            IBrush Get(string key) => Application.Current!.TryGetResource(key, ActualThemeVariant, out var value) ? (IBrush)value! : Brushes.Gray;
            return new(Get("Bg"), Get("Ink"), Get("Dim"), Get("Line"), Get("Soft"), Get("Go"), Get("GoOver"), Brushes.White, Get("Accent"), Get("Sel"), Get("Soft"), Get("Ink"));
        },
        () => Texts.T("Your setup and your versions stay where they are.", "Deine Einrichtung und deine Versionen bleiben, wo sie sind."), () => null);

    private static Control Left(Control control)
    {
        control.HorizontalAlignment = HorizontalAlignment.Left;
        return control;
    }

    private static StackPanel Field(string label, Control input)
    {
        var text = Label(label.Length > 0 ? label : " ", 13, color: "Dim");
        return Column(3, text, Left(input.Say(label)));
    }

    private TextBox Input(string name, string text, Action<string> set, double width)
    {
        var box = new TextBox { Name = name, Text = text, Width = width };
        box.TextChanged += (_, _) =>
        {
            if (box.Text == text)
                return;
            set(text = box.Text ?? "");
            _bench.Edited();
        };
        return box;
    }

    private static ComboBox Choice(string name, string[] items, int selected, Action<int> set, double width = 170)
    {
        var box = new ComboBox { Name = name, ItemsSource = items, SelectedIndex = selected, MinWidth = width };
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0)
                set(box.SelectedIndex);
        };
        return box;
    }
}
