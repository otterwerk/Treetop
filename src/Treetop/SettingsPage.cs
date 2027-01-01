using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Win32;
using OtterKit;
using OtterKit.App;
using static Treetop.Look;

namespace Treetop;

internal sealed partial class MainWindow
{
    private const string Own = "Treetop";
    private readonly IAccess _access;
    private string _typedPlace = "", _typedToken = "";
    private string? _connectProblem;
    private bool _connecting;

    /// <summary>What each workbench's source was made for, so that a changed project gets a new one.</summary>
    private readonly Dictionary<Workbench, (string, string)> _connected = [];

    /// <summary>Connects every product with what is saved, where it isn't yet.</summary>
    public async Task Reconnect()
    {
        var setup = _grove.Setup;
        foreach (var bench in _grove.Benches.ToList())
        {
            var (organization, project) = (setup.OrganizationOf(bench.Product), bench.Product.Project);
            if (organization.Length == 0 || project.Length == 0
                || bench.Source is not null && (!_connected.TryGetValue(bench, out var was) || was == (organization, project))
                || _access.Read(new(setup.TokenFrom, organization)) is not { } secret)
                continue;
            await Connect(bench, organization, project, secret, setup.TokenFrom);
        }
    }

    private async Task Connect(Workbench bench, string organization, string project, string secret, string from, bool save = false)
    {
        (_connecting, _connectProblem) = (true, null);
        Draw();
        try
        {
            var source = await _access.Connect(organization, project, secret);
            if (save && !_access.Save(new(from, organization), secret))
                _connectProblem = Texts.T("Connected, but the token couldn't be saved. It is gone after closing Treetop.",
                    "Verbunden, aber der Token konnte nicht gespeichert werden. Er ist nach dem Schließen weg.");
            var setup = _grove.Setup;
            if (setup.Organization.Length == 0 || _grove.Benches.Count == 1)
                setup.Organization = organization;
            bench.Product.Organization = string.Equals(organization, setup.Organization, StringComparison.OrdinalIgnoreCase) ? "" : organization;
            (bench.Product.Project, setup.TokenFrom) = (project, from);
            (bench.Source, _connected[bench]) = (source, (organization, project));
            _typedToken = "";
            bench.Edited();
        }
        catch (Exception e) when (e is AzureException or ArgumentException)
        {
            _connectProblem = e.Message;
        }
        _connecting = false;
        Draw();
        await bench.Check();
    }

    private StackPanel Setup()
    {
        var setup = _grove.Setup;
        var language = Choice("Language", [Texts.T("Like Windows", "Wie Windows"), "English", "Deutsch"], (int)setup.Language, v =>
        {
            setup.Language = (Language)v;
            Texts.Use(setup.Language);
            _grove.Edited();
            // The list is closing right now, so the page is drawn a moment later.
            Dispatcher.UIThread.Post(Draw);
        });
        var theme = Choice("Theme", [Texts.T("Like Windows", "Wie Windows"), Texts.T("Light", "Hell"), Texts.T("Dark", "Dunkel")],
            Application.Current!.RequestedThemeVariant == ThemeVariant.Light ? 1 : Application.Current.RequestedThemeVariant == ThemeVariant.Dark ? 2 : 0,
            v => Application.Current.RequestedThemeVariant = v == 1 ? ThemeVariant.Light : v == 2 ? ThemeVariant.Dark : ThemeVariant.Default);
        return Column(10, Head(Texts.T("Settings", "Einstellungen"), Texts.T("Where your builds come from and where they go.", "Woher deine Builds kommen und wohin sie gehen.")),
            Azure(),
            Card(Column(10,
                Field(Several(Texts.T("Versions are kept in", "Versionen liegen in")), FolderInput("VersionsFolder", _bench.Product.Folder, v => _bench.Product.Folder = v)),
                FixedFolder(),
                Field(Texts.T("Language", "Sprache"), language),
                Field(Texts.T("Appearance", "Aussehen"), theme),
                InTray(),
                AtSignIn())),
            Sharing(),
            NewVersions(),
            new MadeByOtters(Kit()));
    }

    /// <summary>With more than one product, what belongs to one of them says which.</summary>
    private string Several(string title) => _grove.Benches.Count > 1 ? $"{title}: {_bench.Product.Name}" : title;

    private StackPanel FixedFolder()
    {
        var row = FolderInput("FixedFolder", _bench.Product.FixedFolder, v => _bench.Product.FixedFolder = v);
        ((TextBox)row.Children[0]).PlaceholderText = @"C:\Product";
        return Column(3,
            Field(Several(Texts.T("Fixed folder for the running version (optional)", "Fester Ordner für die laufende Version (optional)")), row),
            Label(Texts.T("A link that leads to whichever version you started. Programs start from there.",
                "Eine Verknüpfung zur gerade gestarteten Version. Die Programme starten von dort."), 13, color: "Dim"));
    }

    /// <summary>A folder, typed or picked.</summary>
    private StackPanel FolderInput(string name, string text, Action<string> set)
    {
        var box = Input(name, text, set, 420);
        return Row(8, box, Button("Browse" + name, Texts.T("Browse…", "Durchsuchen…"), () => _ = Pick(box)));
    }

    private async Task Pick(TextBox box)
    {
        var from = Path.IsPathFullyQualified(box.Text ?? "") ? await StorageProvider.TryGetFolderFromPathAsync(box.Text!) : null;
        var folders = await StorageProvider.OpenFolderPickerAsync(new() { SuggestedStartLocation = from });
        // Null for a place that isn't a folder on this computer, such as a phone.
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
            box.Text = path;
    }

    private CheckBox InTray()
    {
        var box = new CheckBox
        {
            Name = "Tray",
            Content = Texts.T("Tray icon (closing the window keeps Treetop running there)", "Symbol im Infobereich (beim Schließen läuft Treetop dort weiter)"),
            IsChecked = _grove.Setup.Tray,
        };
        box.IsCheckedChanged += (_, _) => { _grove.Setup.Tray = box.IsChecked == true; _grove.Edited(); };
        return box;
    }

    private static Control AtSignIn()
    {
        var box = new CheckBox { Name = "AtSignIn", Content = Texts.T("Start with the computer", "Mit dem Computer starten") };
        if (!OperatingSystem.IsWindows())
        {
            box.IsVisible = false;
            return box;
        }
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey))
            box.IsChecked = run?.GetValue(Own) is not null;
        box.IsCheckedChanged += (_, _) =>
        {
            if (!OperatingSystem.IsWindows())
                return;
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (box.IsChecked == true)
                run.SetValue(Own, AppStart.Command(alwaysQuoted: true));
            else
                run.DeleteValue(Own, throwOnMissingValue: false);
        };
        return box;
    }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private Control NewVersions()
    {
        if (_updates is null)
            return new Panel();
        return Card(Column(8, Heading("Updates", 15), new UpdateSetting(_updates, Kit(),
            (text, on, set) =>
            {
                var box = new CheckBox { Name = "LookForVersions", Content = text, IsChecked = on };
                box.IsCheckedChanged += (_, _) => set(box.IsChecked == true);
                return box;
            },
            (name, text, click) => Button(name, text, click))));
    }

    private static readonly FilePickerFileType SetupType = new("Treetop") { Patterns = ["*.treetop.json", "*.json"] };
    private string? _shared;
    /// <summary>A setup file that was picked and waits for a yes.</summary>
    private SetupFile? _picked;

    private Border Sharing()
    {
        var card = Column(10, Heading(Texts.T("Setup file", "Einrichtungsdatei"), 15),
            Label(Texts.T("Your download rules, start order and changes, for colleagues. No token, and values only where you said so.",
                "Deine Laderegeln, Startreihenfolge und Änderungen, für Kollegen. Ohne Token, und Werte nur, wo du es erlaubt hast."), 14, color: "Dim"));
        if (_shared is { } said)
            card.Children.Add(Label(said, 14));
        if (_picked is { } file)
            card.Children.Add(Row(8,
                Label(Texts.T($"Replace yours with {file.Rules.Count} rules, {file.Steps.Count} programs and {file.Changes.Count} changes?", $"Deine durch {file.Rules.Count} Regeln, {file.Steps.Count} Programme und {file.Changes.Count} Änderungen ersetzen?"), 14, color: "Warn"),
                Button("Replace", Texts.T("Replace", "Ersetzen"), () =>
                {
                    _picked = null;
                    _bench.Take(file);
                    Tell(Texts.T("Taken over. Look at the start order, and switch on the changes you want under Before start.", "Übernommen. Schau dir die Startreihenfolge an und schalte unter Vor dem Start die Änderungen ein, die du willst."));
                }),
                Button("Keep", Texts.T("Keep mine", "Meine behalten"), () => { _picked = null; Draw(); })));
        card.Children.Add(Row(8,
            Button("Export", Texts.T("Save to a file…", "In Datei speichern…"), () => _ = Export()),
            Button("Import", Texts.T("Load a file…", "Datei laden…"), () => _ = Import())));
        return Card(card);
    }

    private async Task Export()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new() { SuggestedFileName = "setup.treetop.json", FileTypeChoices = [SetupType] });
        if (file is null)
            return;
        try
        {
            await using var stream = await file.OpenWriteAsync();
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(SetupFile.Write(_bench.Product));
            Tell(Texts.T("Saved.", "Gespeichert."));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Tell(e.Message);
        }
    }

    private async Task Import()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new() { FileTypeFilter = [SetupType] });
        if (files.Count == 0)
            return;
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            using var reader = new StreamReader(stream);
            _picked = SetupFile.Read(await reader.ReadToEndAsync());
            Tell(_picked is null ? Texts.T("That is not a setup file of Treetop.", "Das ist keine Einrichtungsdatei von Treetop.") : null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Tell(e.Message);
        }
    }

    private void Tell(string? text)
    {
        _shared = text;
        Draw();
    }

    private Border Azure()
    {
        var setup = _grove.Setup;
        var organization = setup.OrganizationOf(_bench.Product);
        var card = Column(10, Heading(Several("Azure DevOps"), 15));
        if (_connectProblem is { } problem)
            card.Children.Add(Label(problem, 14, color: "Warn"));
        if (_bench.Source is not null)
        {
            var from = setup.TokenFrom == Own ? "" : Texts.T($" with {setup.TokenFrom}'s token", $" mit dem Token von {setup.TokenFrom}");
            card.Children.Add(Label(Texts.T($"Connected to {organization} / {_bench.Product.Project}{from}.", $"Verbunden mit {organization} / {_bench.Product.Project}{from}.")));
            card.Children.Add(Left(Button("Disconnect", Texts.T("Disconnect", "Trennen"), () =>
            {
                // Another app's token stays: it is that app's connection.
                if (setup.TokenFrom == Own)
                    _access.Forget(new(Own, organization));
                foreach (var bench in _grove.Benches.Where(b => setup.OrganizationOf(b.Product) == organization))
                    bench.Source = null;
                setup.TokenFrom = "";
                _bench.Edited();
                Draw();
            })));
            return Card(card);
        }
        if (_typedPlace.Length == 0 && organization.Length > 0)
            _typedPlace = $"https://dev.azure.com/{organization}/{_bench.Product.Project}";
        var place = Input("Place", _typedPlace, v => _typedPlace = v, 420);
        place.PlaceholderText = "https://dev.azure.com/organization/project";
        card.Children.Add(Field(Texts.T("Address of your project", "Adresse deines Projekts"), place));
        var token = Input("Token", _typedToken, v => _typedToken = v, 420);
        token.PasswordChar = '•';
        card.Children.Add(Field(Texts.T("Personal access token with \"Build: Read\"", "Persönlicher Zugriffstoken mit „Build: Read“"), token));
        var buttons = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        var connect = Button("Connect", _connecting ? Texts.T("Connecting…", "Verbindet…") : Texts.T("Connect", "Verbinden"), () =>
        {
            if (Where() is { } at && _typedToken.Trim().Length > 0)
                _ = Connect(_bench, at.Organization, at.Project, _typedToken, Own, save: true);
            else if (Where() is not null)
                Say(Texts.T("Paste your token first.", "Füge zuerst deinen Token ein."));
        }, main: true);
        connect.IsEnabled = !_connecting;
        buttons.Children.Add(connect);
        var i = 0;
        foreach (var saved in _access.Saved())
        {
            var use = saved;
            buttons.Children.Add(Button("Use" + i++, Texts.T($"Use {saved.App}'s token ({saved.Organization})", $"Token von {saved.App} nehmen ({saved.Organization})"), () =>
            {
                if (Where() is not { } at)
                    return;
                if (!string.Equals(at.Organization, use.Organization, StringComparison.OrdinalIgnoreCase))
                    Say(Texts.T($"That token is for {use.Organization}.", $"Dieser Token ist für {use.Organization}."));
                else if (_access.Read(use) is { } secret)
                    _ = Connect(_bench, at.Organization, at.Project, secret, use.App);
            }));
        }
        card.Children.Add(buttons);
        return Card(card);
    }

    private (string Organization, string Project)? Where()
    {
        var at = AzureClient.Place(_typedPlace);
        if (at is null)
            Say(Texts.T("Paste the address of your project, like https://dev.azure.com/organization/project.",
                "Füge die Adresse deines Projekts ein, etwa https://dev.azure.com/organisation/projekt."));
        return at;
    }

    private void Say(string problem)
    {
        _connectProblem = problem;
        Draw();
    }
}
