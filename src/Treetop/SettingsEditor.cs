using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using static Treetop.Look;

namespace Treetop;

/// <summary>A settings file of a downloaded build, to click the values that should be different.</summary>
internal sealed partial class MainWindow
{
    private bool _picking, _typing;
    private string _file = "", _newKey = "", _newValue = "";
    private string? _clash;
    /// <summary>What was changed or added, by setting, in the order it was done.</summary>
    private readonly List<(string Key, string Value, bool New)> _values = [];

    private void Pick(string file)
    {
        (_picking, _typing, _file, _newKey, _newValue, _clash) = (true, false, file, "", "", null);
        _values.Clear();
    }

    private Build? Newest() => _bench.Builds.Where(b => b.State == State.Ready).MaxBy(b => b.Run);

    /// <summary>The JSON files of the newest build, the settings files first.</summary>
    private List<string> JsonFiles()
    {
        if (Newest() is not { } build)
            return [];
        var folder = _bench.FolderOf(build);
        try
        {
            return
            [
                .. Directory.EnumerateFiles(folder, "*.json", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                    .Select(f => Path.GetRelativePath(folder, f))
                    .Where(f => !f.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".runtimeconfig.json", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(f => !Path.GetFileName(f).StartsWith("appsettings", StringComparison.OrdinalIgnoreCase))
                    .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .Take(200),
            ];
        }
        catch (Exception e) when (e is IOException or ArgumentException)
        {
            return [];
        }
    }

    private List<(string Key, int Depth, string? Value)>? ReadSettings()
    {
        if (Newest() is not { } build || _file.Length == 0)
            return null;
        try
        {
            var path = Path.Combine(_bench.FolderOf(build), _file.Replace('\\', Path.DirectorySeparatorChar));
            return File.Exists(path) && new FileInfo(path).Length < 1 << 20 ? Changes.Settings(File.ReadAllText(path)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private Border SettingsEditor()
    {
        var files = JsonFiles();
        if (_file.Length == 0 && files.Count > 0 && !_typing)
            _file = files[0];
        var settings = ReadSettings();
        var card = Column(10, Heading(Texts.T("A value in a settings file", "Ein Wert in einer Einstellungsdatei"), 15));
        var add = Button("AddPicked", "", () =>
        {
            foreach (var (key, value, _) in _values)
                Put(new Change { Kind = ChangeKind.JsonValue, Target = _file.Trim(), Key = key, Value = value });
            _picking = false;
            Draw();
        }, main: true);
        void Count()
        {
            var n = _values.Count;
            add.Content = n == 1 ? Texts.T("Add 1 change", "1 Änderung hinzufügen") : Texts.T($"Add {n} changes", $"{n} Änderungen hinzufügen");
            add.IsEnabled = n > 0 && _file.Trim().Length > 0;
        }
        void Set(string key, string value, string? was)
        {
            var at = _values.FindIndex(p => p.Key == key);
            if (value == was)
            {
                if (at >= 0)
                    _values.RemoveAt(at);
            }
            else if (at >= 0)
                _values[at] = (key, value, was is null);
            else
                _values.Add((key, value, was is null));
            Count();
        }

        if (files.Count > 0 && !_typing)
        {
            var names = files.Append(Texts.T("Another file…", "Andere Datei…")).ToArray();
            var list = Choice("SettingsFile", names, files.IndexOf(_file), v =>
            {
                if (v < 0 || v < files.Count && files[v] == _file)
                    return;
                Pick(v < files.Count ? files[v] : "");
                _typing = v == files.Count;
                // The list is closing right now, so the page is drawn a moment later.
                Dispatcher.UIThread.Post(Draw);
            }, 440);
            card.Children.Add(Field(Texts.T("File in the newest build", "Datei im neuesten Build"), list));
        }
        else
        {
            var box = Input("SettingsPath", _file, v => { _file = v; Count(); }, 440);
            box.PlaceholderText = @"Server\appsettings.json";
            card.Children.Add(Field(Texts.T("File", "Datei"), box));
        }

        if (settings is null)
            card.Children.Add(Label(files.Count == 0
                ? Texts.T("Once a build is downloaded you can click through its settings here. Until then, type the setting below.", "Sobald ein Build geladen ist, klickst du hier durch seine Einstellungen. Bis dahin tippst du die Einstellung unten ein.")
                : Texts.T("This file can't be shown. Type the setting below.", "Diese Datei kann nicht gezeigt werden. Tipp die Einstellung unten ein."), 14, color: "Dim"));
        else
        {
            card.Children.Add(Label(Texts.T("Click a value to change it.", "Klick auf einen Wert, um ihn zu ändern."), 13, color: "Dim"));
            var tree = Column(4);
            var n = 0;
            foreach (var (key, depth, value) in settings.Take(400))
            {
                var name = Label(key[(key.LastIndexOf(':') + 1)..], 14, value is null ? FontWeight.Medium : FontWeight.Normal);
                name.Width = 220 - depth * 18;
                var row = Row(8, name);
                row.Margin = new(depth * 18, 0, 0, 0);
                if (value is not null)
                {
                    var i = n++;
                    var picked = _values.FirstOrDefault(p => p.Key == key);
                    var was = Label(Texts.T($"was {value}", $"war {value}"), 12, color: "Dim");
                    var box = Input("Setting" + i, picked.Key is null ? value : picked.Value, _ => { }, 320);
                    var undo = Button("Undo" + i, Texts.T("Undo", "Zurück"), () => box.Text = value);
                    void Mark()
                    {
                        var changed = box.Text != value;
                        was.IsVisible = undo.IsVisible = changed;
                        box.Paint(TextBox.BorderBrushProperty, changed ? "Accent" : "Line");
                    }
                    box.TextChanged += (_, _) => { Set(key, box.Text ?? "", value); Mark(); };
                    Mark();
                    row.Children.AddRange([box, was, undo]);
                }
                tree.Children.Add(row);
            }
            card.Children.Add(tree);
        }

        var added = Column(4);
        foreach (var (key, value, isNew) in _values.Where(p => p.New))
            added.Children.Add(Row(8, Label(Texts.T("new", "neu"), 12, color: "Accent"), Label($"{key} = {value}", 14),
                Button("Drop" + added.Children.Count, Texts.T("Remove", "Entfernen"), () => { _values.RemoveAll(p => p.Key == key); Draw(); })));
        card.Children.Add(added);
        var newKey = Input("NewKey", _newKey, v => _newKey = v, 260);
        newKey.PlaceholderText = "Section:Name";
        var newValue = Input("NewValue", _newValue, v => _newValue = v, 260);
        card.Children.Add(Field(Texts.T("Add a setting that isn't in the file", "Eine Einstellung hinzufügen, die nicht in der Datei steht"),
            Row(8, newKey, newValue, Button("AddKey", Texts.T("Add", "Hinzufügen"), () =>
            {
                var key = string.Join(':', _newKey.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                _clash = Clash(key, settings);
                if (_clash is null && key.Length > 0)
                {
                    Set(key, _newValue, null);
                    (_newKey, _newValue) = ("", "");
                }
                Draw();
            }))));
        if (_clash is { } clash)
            card.Children.Add(Label(clash, 14, color: "Warn"));
        Count();
        card.Children.Add(Row(8, add, Button("CancelPicked", Texts.T("Cancel", "Abbrechen"), () => { _picking = false; Draw(); })));
        return Card(card);
    }

    /// <summary>Why a setting can't be added under this name, or null.</summary>
    private static string? Clash(string key, List<(string Key, int Depth, string? Value)>? settings)
    {
        foreach (var (there, _, value) in settings ?? [])
        {
            if (there.Equals(key, StringComparison.Ordinal))
                return Texts.T($"{key} is already in the file. Change it above.", $"{key} steht schon in der Datei. Ändere es oben.");
            if (value is not null && key.StartsWith(there + ":", StringComparison.Ordinal))
                return Texts.T($"{there} is a value, so nothing can go under it.", $"{there} ist ein Wert, darunter kann nichts stehen.");
        }
        return null;
    }
}
