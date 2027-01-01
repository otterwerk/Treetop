using Avalonia.Controls;
using static Treetop.Look;

namespace Treetop;

internal sealed partial class MainWindow
{
    private StackPanel ChangesPage()
    {
        var page = Column(10, Head(Texts.T("Before start", "Vor dem Start"),
            Texts.T("Made from top to bottom each time a version starts. {build}, {line} and {version} are filled in. A * in a text to find stands for anything on its line.",
                "Bei jedem Start von oben nach unten ausgeführt. {build}, {line} und {version} werden eingesetzt. Ein * im Suchtext steht für alles bis zum Zeilenende.")));
        page.Children.Add(LineTabs());
        foreach (var (change, origin, i) in Rows(_bench.Product.Changes, _bench.ChangesOf))
            page.Children.Add(origin is Origin.Default or Origin.Off && _line.Length > 0
                ? Inherited(change, origin, i, KindName(change.Kind), change.Target + (change.Key.Length > 0 ? " · " + change.Key : ""))
                : ChangeCard(change, origin, i));
        var add = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        foreach (var (kind, text) in new[]
        {
            (ChangeKind.JsonValue, Texts.T("Add JSON setting", "JSON-Einstellung")),
            (ChangeKind.Text, Texts.T("Add text replacement", "Text ersetzen")),
            (ChangeKind.Registry, Texts.T("Add registry value", "Registry-Wert")),
            (ChangeKind.Script, Texts.T("Add script", "Skript")),
        })
            add.Children.Add(Button("Add" + kind, text, () => { if (_line.Length == 0) _bench.Add(new Change { Kind = kind }); else _bench.AddFor(_line, new Change { Kind = kind }); Draw(); }));
        page.Children.Add(add);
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

    private Border ChangeCard(Change change, Origin origin, int i)
    {
        var (target, example, key) = change.Kind switch
        {
            ChangeKind.JsonValue => (Texts.T("File", "Datei"), @"Server\appsettings.json", Texts.T("Setting", "Einstellung")),
            ChangeKind.Text => (Texts.T("File", "Datei"), @"%ProgramData%\Product\global.config", Texts.T("Find this text", "Diesen Text suchen")),
            ChangeKind.Registry => (Texts.T("Key", "Schlüssel"), @"HKLM\SOFTWARE\Product", Texts.T("Name", "Name")),
            _ => (Texts.T("Script file (.ps1, .cmd, .exe)", "Skriptdatei (.ps1, .cmd, .exe)"), @"C:\Scripts\prepare.ps1", ""),
        };
        var fields = new WrapPanel { ItemSpacing = 10, LineSpacing = 8 };
        var where = Input("Target" + i, change.Target, v => change.Target = v, change.Kind == ChangeKind.Script ? 440 : 340);
        where.PlaceholderText = example;
        fields.Children.Add(Field(target, where));
        if (change.Kind != ChangeKind.Script)
        {
            var name = Input("Key" + i, change.Key, v => change.Key = v, 250);
            if (change.Kind == ChangeKind.Text)
                name.PlaceholderText = "<Path>*</Path>";
            if (change.Kind == ChangeKind.JsonValue)
                name.PlaceholderText = "ConnectionStrings:Default";
            fields.Children.Add(Field(key, name));
            fields.Children.Add(Field(change.Kind == ChangeKind.Text ? Texts.T("Replace with", "Ersetzen durch") : Texts.T("Value", "Wert"),
                Input("Value" + i, change.Value, v => change.Value = v, 340)));
        }
        var on = new CheckBox { Name = "On" + i, Content = Texts.T("On", "An"), IsChecked = change.On };
        on.IsCheckedChanged += (_, _) => { change.On = on.IsChecked == true; _bench.Edited(); };
        var checks = Row(16, on);
        if (change.Kind != ChangeKind.Script)
        {
            var share = new CheckBox { Name = "Share" + i, Content = Texts.T("Put the value into the setup file", "Wert in die Einrichtungsdatei"), IsChecked = change.ShareValue };
            share.IsCheckedChanged += (_, _) => { change.ShareValue = share.IsChecked == true; _bench.Edited(); };
            checks.Children.Add(share);
        }
        var remove = ItemButtons(change, origin, i, "Change", null, () => _bench.Remove(change));
        var bottom = new DockPanel();
        DockPanel.SetDock(remove, Dock.Right);
        bottom.Children.AddRange([remove, checks]);
        return Card(Column(10, Marked(origin, Heading(KindName(change.Kind), 13)), fields, bottom));
    }
}
