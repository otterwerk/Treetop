using Avalonia.Controls;
using Avalonia.Platform.Storage;
using static Treetop.Look;

namespace Treetop;

internal sealed partial class MainWindow
{
    private StackPanel ChangesPage()
    {
        var page = Column(10, _wizard is null
            ? Head(Texts.T("Before start", "Vor dem Start"),
                Texts.T("What Treetop changes each time a version starts, from top to bottom.", "Was Treetop bei jedem Start einer Version ändert, von oben nach unten."))
            : Head(Texts.T("Change settings before each start?", "Vor jedem Start Einstellungen ändern?"),
                Texts.T("A fresh build comes with default settings. If yours needs other values to run on this PC, such as your test database, Treetop can set them every time before it starts a version. If not, skip this.",
                    "Ein frischer Build bringt Standardeinstellungen mit. Braucht deiner auf diesem PC andere Werte, etwa deine Testdatenbank, setzt Treetop sie vor jedem Start. Wenn nicht, überspring das.")));
        if (_wizard is null)
            page.Children.Add(LineTabs());
        foreach (var (change, origin, i) in Rows(_bench.Product.Changes, _bench.ChangesOf))
            page.Children.Add(origin is Origin.Default or Origin.Off && _line.Length > 0
                ? Inherited(change, origin, i, KindName(change.Kind), Sentence(change))
                : ChangeCard(change, origin, i));
        if (_picking)
            page.Children.Add(SettingsEditor());
        else
        {
            var add = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
            foreach (var (kind, text) in new[]
            {
                (ChangeKind.JsonValue, Texts.T("A value in a settings file", "Ein Wert in einer Einstellungsdatei")),
                (ChangeKind.Registry, Texts.T("A Windows registry value", "Ein Wert in der Windows-Registry")),
                (ChangeKind.Text, Texts.T("Some text in a file", "Ein Text in einer Datei")),
                (ChangeKind.Script, Texts.T("Run your own script", "Ein eigenes Skript ausführen")),
            })
                add.Children.Add(Button("Add" + kind, text, () =>
                {
                    if (kind == ChangeKind.JsonValue)
                        Pick("");
                    else
                        _open.Add(Put(new Change { Kind = kind }).Id);
                    Draw();
                }));
            page.Children.Add(add);
        }
        if (_wizard is null)
            page.Children.Add(Card(Column(8, Heading(Texts.T("Your own files", "Deine eigenen Dateien"), 15),
            Label(Texts.T("Whole files put here are copied over a build first. \"all\" counts for every version, a folder named like a rule's folder for that release line.",
                "Ganze Dateien, die du hier ablegst, werden zuerst über den Build kopiert. „all“ gilt für jede Version, ein Ordner mit dem Ordnernamen einer Regel für diese Release-Linie."), 14, color: "Dim"),
            Left(Button("MyFiles", Texts.T("Open the folder", "Ordner öffnen"), () => _ = OpenMyFiles())))));
        return page;
    }

    private static string KindName(ChangeKind kind) => kind switch
    {
        ChangeKind.JsonValue => Texts.T("JSON setting", "JSON-Einstellung"),
        ChangeKind.Text => Texts.T("Text replacement", "Text ersetzen"),
        ChangeKind.Registry => Texts.T("Registry value", "Registry-Wert"),
        _ => Texts.T("Script", "Skript"),
    };

    /// <summary>The changes whose fields are shown. The others are only their sentence.</summary>
    private readonly HashSet<string> _open = [];

    private Change Put(Change change)
    {
        if (_line.Length == 0)
            _bench.Add(change);
        else
            _bench.AddFor(_line, change);
        return change;
    }

    /// <summary>What a change does, in one sentence.</summary>
    private string Sentence(Change change)
    {
        var when = _line.Length == 0
            ? Texts.T("Before every start", "Vor jedem Start")
            : Texts.T($"Before every start of {_line}", $"Vor jedem Start von {_line}");
        if (change.Target.Trim().Length == 0)
            return Texts.T("Not filled in yet.", "Noch nicht ausgefüllt.");
        return change.Kind switch
        {
            ChangeKind.JsonValue => Texts.T($"{when}, {change.Key} in {change.Target} becomes “{change.Value}”.", $"{when} wird {change.Key} in {change.Target} zu „{change.Value}“."),
            ChangeKind.Text => Texts.T($"{when}, “{change.Key}” in {change.Target} is replaced with “{change.Value}”.", $"{when} wird „{change.Key}“ in {change.Target} durch „{change.Value}“ ersetzt."),
            ChangeKind.Registry => Texts.T($"{when}, the registry value {change.Key} in {change.Target} becomes “{change.Value}”.", $"{when} wird der Registry-Wert {change.Key} in {change.Target} zu „{change.Value}“."),
            _ => Texts.T($"{when}, {change.Target} runs", $"{when} läuft {change.Target}")
                + (change.Value.Trim().Length > 0 ? Texts.T($" with {change.Value}.", $" mit {change.Value}.") : "."),
        };
    }

    private Border ChangeCard(Change change, Origin origin, int i)
    {
        var sentence = Label("", 15);
        var on = new CheckBox { Name = "On" + i, IsChecked = change.On, MinWidth = 0 };
        on.Say(Texts.T("Make this change", "Diese Änderung machen"));
        on.IsCheckedChanged += (_, _) => { change.On = on.IsChecked == true; _bench.Edited(); };
        void Tell() => sentence.Text = Sentence(change);
        Tell();
        var shown = _open.Contains(change.Id) || change.Target.Length == 0;
        var buttons = Row(6,
            Button("Fields" + i, shown ? Texts.T("Close", "Schließen") : Texts.T("Edit", "Bearbeiten"), () =>
            {
                if (!_open.Remove(change.Id))
                    _open.Add(change.Id);
                Draw();
            }),
            ItemButtons(change, origin, i, "Change", null, () => _bench.Remove(change)));
        var top = new DockPanel();
        DockPanel.SetDock(on, Dock.Left);
        DockPanel.SetDock(buttons, Dock.Right);
        buttons.Margin = new(8, 0, 0, 0);
        top.Children.AddRange([on, buttons, sentence]);
        var card = Column(10, Marked(origin, Heading(KindName(change.Kind), 13)), top);
        if (shown)
            card.Children.Add(Fields(change, i, Tell));
        return Card(card);
    }

    private StackPanel Fields(Change change, int i, Action tell)
    {
        var script = change.Kind == ChangeKind.Script;
        var (target, example, key) = change.Kind switch
        {
            ChangeKind.JsonValue => (Texts.T("File", "Datei"), @"Server\appsettings.json", Texts.T("Setting", "Einstellung")),
            ChangeKind.Text => (Texts.T("File", "Datei"), @"%ProgramData%\Product\global.config", Texts.T("Find this text (* stands for the rest)", "Diesen Text suchen (* steht für den Rest)")),
            ChangeKind.Registry => (Texts.T("Key", "Schlüssel"), @"HKLM\SOFTWARE\Product", Texts.T("Name", "Name")),
            _ => (Texts.T("Script file (.ps1, .cmd, .exe)", "Skriptdatei (.ps1, .cmd, .exe)"), @"C:\Scripts\prepare.ps1", ""),
        };
        var fields = new WrapPanel { ItemSpacing = 10, LineSpacing = 8 };
        var where = Input("Target" + i, change.Target, v => { change.Target = v; tell(); }, script ? 440 : 340);
        where.PlaceholderText = example;
        fields.Children.Add(Field(target, script ? Row(8, where, Button("BrowseScript" + i, Texts.T("Browse…", "Durchsuchen…"), () => _ = PickFile(where))) : where));
        var column = Column(8, fields);
        if (!script)
        {
            var name = Input("Key" + i, change.Key, v => { change.Key = v; tell(); }, 250);
            if (change.Kind == ChangeKind.Text)
                name.PlaceholderText = "<Path>*</Path>";
            if (change.Kind == ChangeKind.JsonValue)
                name.PlaceholderText = "ConnectionStrings:Default";
            fields.Children.Add(Field(key, name));
            fields.Children.Add(Field(change.Kind == ChangeKind.Text ? Texts.T("Replace with", "Ersetzen durch") : Texts.T("Value", "Wert"),
                Input("Value" + i, change.Value, v => { change.Value = v; tell(); }, 340)));
            var share = new CheckBox { Name = "Share" + i, Content = Texts.T("Put the value into the setup file", "Wert in die Einrichtungsdatei"), IsChecked = change.ShareValue };
            share.IsCheckedChanged += (_, _) => { change.ShareValue = share.IsChecked == true; _bench.Edited(); };
            column.Children.Add(share);
            return column;
        }
        var parameters = Input("Value" + i, change.Value, v => change.Value = v, 440);
        var call = Label("", 13, color: "Dim");
        void Preview()
        {
            tell();
            var build = _bench.Builds.Where(b => b.State == State.Ready).MaxBy(b => b.Run);
            var folder = build is null ? _bench.Product.Folder : _bench.FolderOf(build);
            var filled = Changes.Parameters(change.Value, folder, build?.Line ?? "main", build?.Name ?? "1.0", _bench.Product.Name)
                .Select(p => p.Contains(' ') ? $"\"{p}\"" : p);
            call.Text = Texts.T("Treetop will call: ", "Treetop ruft auf: ") + string.Join(' ', filled.Prepend(Path.GetFileName(change.Target)));
        }
        parameters.TextChanged += (_, _) => Preview();
        where.TextChanged += (_, _) => Preview();
        var chips = Row(6, Label(Texts.T("Insert", "Einfügen"), 13, color: "Dim"));
        foreach (var (chip, n) in new[] { "{folder}", "{version}", "{product}" }.Select((c, n) => (c, n)))
            chips.Children.Add(Button($"Chip{i}_{n}", chip, () =>
            {
                var text = parameters.Text ?? "";
                parameters.Text = text.Length == 0 || text.EndsWith(' ') ? text + chip : text + " " + chip;
            }));
        column.Children.Add(Field(Texts.T("Parameters", "Parameter"), parameters));
        column.Children.Add(chips);
        column.Children.Add(call);
        Preview();
        return column;
    }

    private async Task PickFile(TextBox box)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new() { AllowMultiple = false });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            box.Text = path;
    }
}
