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
            Texts.T("Each rule is a release line: new pipeline runs that match it are downloaded on their own. A line can have its own start order and changes. Builds you download yourself stay until you delete them.",
                "Jede Regel ist eine Release-Linie: Neue Pipeline-Läufe, die zu ihr passen, werden von selbst geladen. Eine Linie kann eine eigene Startreihenfolge und eigene Änderungen haben. Selbst geladene Builds bleiben, bis du sie löschst.")));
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
                Field(Texts.T("Release line", "Release-Linie"), Input("Folder" + i, rule.Folder, v => rule.Folder = v, 90)),
                Field("Pipeline", Suggest("Pipeline" + i, rule.Pipeline, v => rule.Pipeline = v, 170, Offer("pipelines", "", (s, stop) => s.Pipelines(stop)), onlyListed: true)),
                Field("Branch", Suggest("Branch" + i, rule.Branch, v => rule.Branch = v, 140, () => Offer("branches", rule.Pipeline, (s, stop) => s.Branches(rule.Pipeline, stop))())),
                Field(Texts.T("Run tag", "Tag des Laufs"), Suggest("Tag" + i, rule.Tag, v => rule.Tag = v, 110, () => Offer("tags", rule.Pipeline, (s, stop) => s.Tags(rule.Pipeline, stop))())),
                Field(Texts.T("Artifact", "Artefakt"), Suggest("Artifact" + i, rule.Artifact, v => rule.Artifact = v, 110, () => Offer("artifacts", rule.Pipeline, (s, stop) => s.Artifacts(rule.Pipeline, stop))())),
                Field(Texts.T("Keep newest", "Neueste behalten"), keep),
            ]);
            page.Children.Add(Card(Column(10, fields, bottom)));
        }
        page.Children.Add(Left(Button("AddRule", Texts.T("Add release line", "Release-Linie hinzufügen"), () => { _bench.Add(new Rule()); Draw(); })));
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
