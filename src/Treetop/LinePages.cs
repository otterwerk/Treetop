using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static Treetop.Look;

namespace Treetop;

/// <summary>What "Start order" and "Before start" share: the default and, per release line, what differs.</summary>
internal sealed partial class MainWindow
{
    /// <summary>The release line shown, or empty for the default.</summary>
    private string _line = "";

    private WrapPanel LineTabs()
    {
        var lines = _bench.Lines;
        if (!lines.Contains(_line))
            _line = "";
        var tabs = new WrapPanel { ItemSpacing = 6, LineSpacing = 6, IsVisible = lines.Count > 0 };
        var at = 0;
        foreach (var line in lines.Prepend(""))
        {
            var differs = _bench.Differences(line) is { Any: true };
            var name = line.Length == 0 ? Texts.T("Default", "Standard") : line;
            var tab = Button("Line" + at++, differs ? name + " •" : name, () => { _line = line; Draw(); });
            tab.CornerRadius = new(20);
            if (line == _line)
                tab.Paint(BackgroundProperty, "Sel").Paint(BorderBrushProperty, "Accent");
            if (differs)
                tab.Say(Texts.T($"{name}, differs from the default", $"{name}, weicht vom Standard ab"));
            tabs.Children.Add(tab);
        }
        return tabs;
    }

    private IEnumerable<(T Item, Origin Origin, int Index)> Rows<T>(List<T> defaults, Func<string, List<(T Item, Origin Origin)>> of) where T : class, IItem =>
        (_line.Length == 0 ? defaults.Select(d => (d, Origin.Default)) : of(_line)).ToList().Select((x, i) => (x.Item1, x.Item2, i));

    /// <summary>An item the line takes from the default, or leaves out.</summary>
    private Border Inherited<T>(T item, Origin origin, int i, string name, string detail, bool sortable = false) where T : class, IItem
    {
        var off = origin == Origin.Off;
        var buttons = off
            ? Row(6, Button("UseDefault" + i, Texts.T("Use default", "Wie Standard"), () => { _bench.UseDefault(_line, item); Draw(); }))
            : Row(6, Button("Edit" + i, Texts.T("Change", "Ändern"), () => { _bench.ChangeFor(_line, item); Draw(); }),
                Button("Off" + i, Texts.T("Switch off", "Ausschalten"), () => { _bench.OffFor(_line, item); Draw(); }));
        if (sortable)
            buttons.Children.Insert(0, UpFor(item, i));
        var title = Label(name, 15, FontWeight.Medium, "Dim");
        var line = Label(detail, 13, color: "Dim");
        if (off)
            title.TextDecorations = line.TextDecorations = TextDecorations.Strikethrough;
        var row = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Right);
        row.Children.AddRange([buttons, Column(4, Marked(origin, title), line)]);
        return Card(row);
    }

    /// <summary>Puts where an item comes from next to it, on a release line.</summary>
    private Control Marked(Origin origin, Control what)
    {
        if (_line.Length == 0)
            return what;
        var tag = Label(origin switch
        {
            Origin.Changed => Texts.T($"Changed for {_line}", $"Für {_line} geändert"),
            Origin.Added => Texts.T($"Only {_line}", $"Nur {_line}"),
            Origin.Off => Texts.T($"Off for {_line}", $"Für {_line} aus"),
            _ => Texts.T("From default", "Aus dem Standard"),
        }, 12, color: origin == Origin.Default ? "Dim" : "Accent");
        tag.HorizontalAlignment = HorizontalAlignment.Left;
        return Column(4, tag, what);
    }

    private Button UpFor<T>(T item, int i) where T : class, IItem => Up(i, () => _bench.MoveUpFor(_line, item));

    private Button Up(int i, Action move)
    {
        var button = Button("Up" + i, "↑", () => { move(); Draw(); }).Say(Texts.T("Move up", "Nach oben"));
        button.IsEnabled = i > 0;
        return button;
    }

    private StackPanel ItemButtons<T>(T item, Origin origin, int i, string kind, Action? up, Action remove) where T : class, IItem
    {
        var buttons = Row(6);
        if (up is not null)
            buttons.Children.Add(_line.Length == 0 ? Up(i, up) : UpFor(item, i));
        if (_line.Length > 0 && origin == Origin.Changed)
        {
            buttons.Children.Add(Button("UseDefault" + i, Texts.T("Use default", "Wie Standard"), () => { _bench.UseDefault(_line, item); Draw(); }));
            buttons.Children.Add(Button("Off" + i, Texts.T("Switch off", "Ausschalten"), () => { _bench.OffFor(_line, item); Draw(); }));
            return buttons;
        }
        buttons.Children.Add(Button("Remove" + kind + i, Texts.T("Remove", "Entfernen"), () =>
        {
            if (_line.Length == 0)
                remove();
            else
                _bench.UseDefault(_line, item);
            Draw();
        }));
        return buttons;
    }
}
