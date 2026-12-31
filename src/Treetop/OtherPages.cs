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
            Texts.T("New pipeline runs that match a rule are downloaded on their own.", "Neue Pipeline-Läufe, die zu einer Regel passen, werden von selbst geladen.")));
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
                Field("Pipeline", Input("Pipeline" + i, rule.Pipeline, v => rule.Pipeline = v, 170)),
                Field("Branch", Input("Branch" + i, rule.Branch, v => rule.Branch = v, 140)),
                Field(Texts.T("Run tag", "Tag des Laufs"), Input("Tag" + i, rule.Tag, v => rule.Tag = v, 80)),
                Field(Texts.T("Artifact", "Artefakt"), Input("Artifact" + i, rule.Artifact, v => rule.Artifact = v, 90)),
                Field(Texts.T("Keep newest", "Neueste behalten"), keep),
            ]);
            page.Children.Add(Card(Column(10, fields, bottom)));
        }
        var mine = Column(8, Heading(Texts.T("Your own files", "Deine eigenen Dateien"), 15),
            Label(Texts.T("Files you put here are copied over a build after the download and at every start. \"all\" counts for every version, a folder named like a rule's folder for that release line.",
                "Dateien, die du hier ablegst, werden nach dem Laden und bei jedem Start über den Build kopiert. „all“ gilt für jede Version, ein Ordner mit dem Ordnernamen einer Regel für diese Release-Linie."), 14, color: "Dim"),
            Left(Button("MyFiles", Texts.T("Open the folder", "Ordner öffnen"), () => _ = OpenMyFiles())));
        page.Children.Add(Left(Button("AddRule", Texts.T("Add rule", "Regel hinzufügen"), () => { _bench.Add(new Rule()); Draw(); })));
        page.Children.Add(Card(mine));
        return page;
    }

    private async Task OpenMyFiles()
    {
        try
        {
            var root = _bench.Setup.Folder;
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
        var at = 0;
        foreach (var step in _bench.Steps)
        {
            var i = at++;
            var shows = Choice("Shows" + i, [Texts.T("Command line", "Konsole"), Texts.T("Window", "Fenster")], (int)step.Shows, v => { step.Shows = (Shows)v; _bench.Edited(); }, 130);
            var number = Input("WaitFor" + i, step.WaitFor.ToString(), v => step.WaitFor = int.TryParse(v, out var n) ? n : 0, 70);
            var numberField = Field("", number);
            void Number() => numberField.IsVisible = step.Wait != Wait.None;
            var wait = Choice("Wait" + i, [Texts.T("Do not wait", "Nicht warten"), Texts.T("Wait seconds", "Sekunden warten"), Texts.T("Wait for port", "Auf Port warten")],
                (int)step.Wait, v => { step.Wait = (Wait)v; Number(); _bench.Edited(); }, 160);
            Number();
            var admin = new CheckBox { Name = "Admin" + i, Content = Texts.T("As administrator (Windows asks at start and stop)", "Als Administrator (Windows fragt bei Start und Ende)"), IsChecked = step.AsAdmin };
            admin.IsCheckedChanged += (_, _) => { step.AsAdmin = admin.IsChecked == true; _bench.Edited(); };
            var up = Button("Up" + i, "↑", () => { _bench.MoveUp(step); Draw(); }).Say(Texts.T("Move up", "Nach oben"));
            up.IsEnabled = i > 0;
            var buttons = Row(6, up, Button("RemoveStep" + i, Texts.T("Remove", "Entfernen"), () => { _bench.Remove(step); Draw(); }));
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
            page.Children.Add(Card(Column(10, fields, bottom)));
        }
        page.Children.Add(Left(Button("AddStep", Texts.T("Add step", "Schritt hinzufügen"), () => { _bench.Add(new Step()); Draw(); })));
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
