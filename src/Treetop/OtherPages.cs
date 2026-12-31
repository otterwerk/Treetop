using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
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
            on.IsCheckedChanged += (_, _) => rule.Download = on.IsChecked == true;
            var keep = new NumericUpDown { Name = "Keep" + i, Value = rule.Keep, Minimum = 1, Maximum = 50, Increment = 1, FormatString = "0", Width = 110 };
            keep.ValueChanged += (_, _) => rule.Keep = (int)(keep.Value ?? rule.Keep);
            var remove = Button("RemoveRule" + i, Texts.T("Remove", "Entfernen"), () => _bench.Remove(rule));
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
        page.Children.Add(Left(Button("AddRule", Texts.T("Add rule", "Regel hinzufügen"), () => _bench.Add(new Rule()))));
        return page;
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
            var shows = Choice("Shows" + i, [Texts.T("Command line", "Konsole"), Texts.T("Window", "Fenster")], (int)step.Shows, v => step.Shows = (Shows)v, 130);
            var number = Input("WaitFor" + i, step.WaitFor.ToString(), v => step.WaitFor = int.TryParse(v, out var n) ? n : 0, 70);
            var numberField = Field("", number);
            void Number() => numberField.IsVisible = step.Wait != Wait.None;
            var wait = Choice("Wait" + i, [Texts.T("Do not wait", "Nicht warten"), Texts.T("Wait seconds", "Sekunden warten"), Texts.T("Wait for port", "Auf Port warten")],
                (int)step.Wait, v => { step.Wait = (Wait)v; Number(); }, 160);
            Number();
            var admin = new CheckBox { Name = "Admin" + i, Content = Texts.T("As administrator", "Als Administrator"), IsChecked = step.AsAdmin };
            admin.IsCheckedChanged += (_, _) => step.AsAdmin = admin.IsChecked == true;
            var up = Button("Up" + i, "↑", () => _bench.MoveUp(step)).Say(Texts.T("Move up", "Nach oben"));
            up.IsEnabled = i > 0;
            var buttons = Row(6, up, Button("RemoveStep" + i, Texts.T("Remove", "Entfernen"), () => _bench.Remove(step)));
            var bottom = new DockPanel();
            DockPanel.SetDock(buttons, Dock.Right);
            bottom.Children.AddRange([buttons, admin]);
            var fields = new WrapPanel { ItemSpacing = 10, LineSpacing = 8 };
            fields.Children.AddRange(
            [
                Field("Name", Input("Name" + i, step.Name, v => step.Name = v, 110)),
                Field(Texts.T("Program in the version's folder", "Programm im Ordner der Version"), Input("Program" + i, step.Program, v => step.Program = v, 210)),
                Field(Texts.T("Shows as", "Läuft als"), shows),
                Field(Texts.T("Then", "Danach"), wait),
                numberField,
            ]);
            page.Children.Add(Card(Column(10, fields, bottom)));
        }
        page.Children.Add(Left(Button("AddStep", Texts.T("Add step", "Schritt hinzufügen"), () => _bench.Add(new Step()))));
        return page;
    }

    private StackPanel Setup()
    {
        var language = Choice("Language", [Texts.T("Like Windows", "Wie Windows"), "English", "Deutsch"], (int)_language, v =>
        {
            _language = (Language)v;
            Texts.Use(_language);
            // The list is closing right now, so the page is drawn a moment later.
            Avalonia.Threading.Dispatcher.UIThread.Post(Draw);
        });
        var theme = Choice("Theme", [Texts.T("Like Windows", "Wie Windows"), Texts.T("Light", "Hell"), Texts.T("Dark", "Dunkel")],
            Application.Current!.RequestedThemeVariant == ThemeVariant.Light ? 1 : Application.Current.RequestedThemeVariant == ThemeVariant.Dark ? 2 : 0,
            v => Application.Current.RequestedThemeVariant = v == 1 ? ThemeVariant.Light : v == 2 ? ThemeVariant.Dark : ThemeVariant.Default);
        return Column(10, Head(Texts.T("Settings", "Einstellungen"), Texts.T("Azure DevOps and saving come with the next steps.", "Azure DevOps und Speichern kommen mit den nächsten Schritten.")),
            Card(Column(10,
                Field(Texts.T("Versions are kept in", "Versionen liegen in"), Input("VersionsFolder", _bench.Folder, v => _bench.Folder = v, 320)),
                Field(Texts.T("Language", "Sprache"), language),
                Field(Texts.T("Appearance", "Aussehen"), theme))),
            new MadeByOtters(Kit()));
    }

    private Language _language = Language.System;

    private static UpdateLook Kit() => new("Treetop", Texts.T,
        () =>
        {
            IBrush Get(string key) => Application.Current!.TryGetResource(key, Application.Current.ActualThemeVariant, out var value) ? (IBrush)value! : Brushes.Gray;
            return new(Get("Bg"), Get("Ink"), Get("Dim"), Get("Line"), Get("Soft"), Get("Go"), Get("GoOver"), Brushes.White, Get("Accent"), Get("Sel"), Get("Soft"), Get("Ink"));
        },
        () => "", () => null);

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

    private static TextBox Input(string name, string text, Action<string> set, double width)
    {
        var box = new TextBox { Name = name, Text = text, Width = width };
        box.TextChanged += (_, _) => set(box.Text ?? "");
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
