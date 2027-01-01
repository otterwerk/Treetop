using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using OtterKit.App;
using static Treetop.Look;
using Path = Avalonia.Controls.Shapes.Path;

namespace Treetop;

/// <summary>
/// The first start, and the same steps for a further product without the first two. The pages are drawn where the
/// others are, and the tree in the sidebar grows with each step.
/// </summary>
internal sealed partial class MainWindow
{
    /// <summary>The step shown, from 0 (welcome) to 6 (done), or null outside of it.</summary>
    private int? _wizard;
    private bool _adding;
    private string _organization = "", _secret = "", _from = Own, _typedSecret = "";
    private bool? _mayRead;
    private bool _checkedToken;
    private string? _wizardProblem, _newest;
    private string _branch = "main", _pipeline = "", _tag = "", _artifact = "", _lineName = "";
    /// <summary>Further release lines beside the first one.</summary>
    private readonly List<Rule> _more = [];

    /// <summary>The release line a branch stands for: "release/4.2" is line 4.2.</summary>
    private static string LineOf(string branch) => Folders.Safe(branch.Trim()[(branch.Trim().LastIndexOf('/') + 1)..]) ?? "main";

    private Rule WizardRule() => new()
    {
        Folder = _lineName.Trim().Length > 0 ? _lineName.Trim() : LineOf(_branch),
        Pipeline = _pipeline.Trim(), Branch = _branch.Trim(), Tag = _tag.Trim(), Artifact = _artifact.Trim(),
    };

    private void StartWizard(bool adding)
    {
        (_adding, _wizard, _wizardProblem, _newest) = (adding, adding ? 2 : 0, null, null);
        (_pipeline, _branch, _tag, _artifact, _lineName) = ("", "main", "", "", "");
        _more.Clear();
        if (adding)
        {
            var from = _bench.Product;
            var n = _grove.Benches.Count + 1;
            var bench = _grove.Add(Texts.T($"Product {n}", $"Produkt {n}"));
            (bench.Product.Project, bench.Product.Organization) = (from.Project, from.Organization);
            Choose(bench);
            (_organization, _from) = (_grove.Setup.OrganizationOf(bench.Product), _grove.Setup.TokenFrom);
            _secret = _organization.Length > 0 ? _access.Read(new(_from, _organization)) ?? "" : "";
            // Without an organization yet, that is asked first.
            if (_organization.Length == 0)
                _wizard = 1;
            _ = ConnectWizard();
        }
        Pose();
        Draw();
        _scroll.Offset = default;
    }

    private void Step(int to)
    {
        (_wizard, _wizardProblem, _picking) = (to, null, false);
        Pose();
        Draw();
        _scroll.Offset = default;
    }

    private void EndWizard(Page to)
    {
        _wizard = null;
        _grove.Setup.Welcomed = true;
        _grove.Edited();
        Pose();
        Show(to);
    }

    /// <summary>A further product that was not finished is forgotten again.</summary>
    private void CancelWizard()
    {
        var bench = _bench;
        if (_adding && _grove.Remove(bench))
            Choose(_grove.Benches[0]);
        EndWizard(_adding ? Page.Home : Page.Versions);
    }

    private void DrawWizard()
    {
        var at = _wizard!.Value;
        string[] names =
        [
            Texts.T("Welcome", "Willkommen"), "Azure DevOps", Texts.T("Your product", "Dein Produkt"), Texts.T("First build", "Erster Build"),
            Texts.T("Start order", "Startreihenfolge"), Texts.T("Before start", "Vor dem Start"), Texts.T("Done", "Fertig"),
        ];
        for (var i = _adding ? 2 : 0; i < names.Length; i++)
        {
            var number = (_adding ? i - 1 : i + 1).ToString();
            var text = new TextBlock
            {
                Text = (i < at ? "✓" : number) + "   " + names[i],
                FontSize = 13, Opacity = i <= at ? 1 : .65, Padding = new(8, 6),
            }.Paint(TextBlock.ForegroundProperty, "NavInk");
            var line = new Border { Child = text, CornerRadius = new(8), Background = i == at ? Look.Paint("#40000000") : Brushes.Transparent };
            _nav.Children.Add(line);
        }
        var page = at switch
        {
            0 => Welcome(),
            1 => WhereBuilds(),
            2 => YourProduct(),
            3 => FirstBuild(),
            4 => WizardOrder(),
            5 => WizardChanges(),
            _ => Done(),
        };
        page.Margin = new(28, 20);
        _page.Content = page;
    }

    /// <summary>Back on the left, what leads on on the right.</summary>
    private DockPanel Foot(Button next, Button? skip = null)
    {
        var at = _wizard!.Value;
        var back = _adding && (at == 1 || at == 2 && _grove.Setup.OrganizationOf(_bench.Product).Length > 0)
            ? Button("WizardCancel", Texts.T("Cancel", "Abbrechen"), CancelWizard)
            : Button("WizardBack", Texts.T("Back", "Zurück"), () => Step(at - 1));
        back.IsVisible = at > 0;
        var right = Row(8);
        if (skip is not null)
            right.Children.Add(skip);
        right.Children.Add(next);
        right.HorizontalAlignment = HorizontalAlignment.Right;
        var foot = new DockPanel { Margin = new(0, 12, 0, 0) };
        DockPanel.SetDock(back, Dock.Left);
        foot.Children.AddRange([back, right]);
        return foot;
    }

    private Button Next(Action go, string? text = null) => Button("WizardNext", text ?? Texts.T("Next", "Weiter"), go, main: true);

    private Button Skip(string? text = null)
    {
        var at = _wizard!.Value;
        var skip = Button("WizardSkip", text ?? Texts.T("Skip for now", "Vorerst überspringen"), () => Step(at + 1));
        skip.Background = Brushes.Transparent;
        return skip;
    }

    private StackPanel Welcome()
    {
        var setup = _grove.Setup;
        var languages = Row(8);
        foreach (var (language, name, icon) in new[]
        {
            (Language.System, Texts.T("Like Windows", "Wie Windows"), Screen()),
            (Language.English, "English", UnitedKingdom()),
            (Language.German, "Deutsch", Germany()),
        })
        {
            var button = Button("Speak" + language, "", () =>
            {
                setup.Language = language;
                Texts.Use(language);
                _grove.Edited();
                Draw();
            });
            button.Content = Row(8, icon, new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            button.Say(name);
            if (setup.Language == language)
                button.Paint(BackgroundProperty, "Sel").Paint(BorderBrushProperty, "Accent");
            languages.Children.Add(button);
        }
        var file = Column(6, Heading(Texts.T("A colleague gave you a setup file?", "Eine Einrichtungsdatei bekommen?"), 15),
            Label(Texts.T("It fills in the rules, the start order and the changes.", "Sie füllt Regeln, Startreihenfolge und Änderungen aus."), 14, color: "Dim"),
            Left(Button("Import", Texts.T("Load a file…", "Datei laden…"), () => _ = Load())));
        if (_shared is { } said)
            file.Children.Add(Label(said, 14));
        var skip = Button("WizardSkip", Texts.T("Skip the setup", "Einrichtung überspringen"), () => EndWizard(Page.Versions));
        skip.Background = Brushes.Transparent;
        return Column(10, Head(Texts.T("Hi, I'm Buildegard", "Hallo, ich bin Buildegard"),
                Texts.T("I'll set up your first product with you. It takes a few minutes, and you can change everything later.",
                    "Wir richten zusammen dein erstes Produkt ein. Das dauert ein paar Minuten, und du kannst alles später ändern.")),
            Card(Column(8, Heading(Texts.T("Language", "Sprache"), 15), languages)),
            Card(Column(8, Heading(Texts.T("Treetop on this PC", "Treetop auf diesem PC"), 15), InTray(), AtSignIn())),
            Card(file),
            Foot(Next(() => Step(1), Texts.T("Start", "Los geht’s")), skip));

        async Task Load()
        {
            await Import();
            // A new product has nothing to lose, so there is nothing to ask.
            if (_picked is { } picked)
            {
                _picked = null;
                _bench.Take(picked);
                if (_bench.Rules.FirstOrDefault() is { } rule)
                    (_pipeline, _branch, _tag, _artifact, _lineName) = (rule.Pipeline, rule.Branch, rule.Tag, rule.Artifact, rule.Folder);
                _more.Clear();
                _more.AddRange(_bench.Rules.Skip(1));
                Tell(Texts.T("Taken over.", "Übernommen."));
            }
        }
    }

    private static Control Flag(params Control[] parts)
    {
        var flag = new Canvas { Width = 24, Height = 16, ClipToBounds = true };
        flag.Children.AddRange(parts);
        return flag;
    }

    private static Path Line(string data, string color, double thickness) =>
        new() { Data = Geometry.Parse(data), Stroke = Look.Paint(color), StrokeThickness = thickness };

    private static Rectangle Block(double top, double height, string color)
    {
        var block = new Rectangle { Width = 24, Height = height, Fill = Look.Paint(color) };
        Canvas.SetTop(block, top);
        return block;
    }

    private static Control Screen()
    {
        var screen = new Path { Data = Geometry.Parse("M4 1H20V12H4Z M12 12V15 M8 15H16"), StrokeThickness = 1.6 };
        screen.Paint(Shape.StrokeProperty, "Ink");
        return Flag(screen);
    }

    private static Control UnitedKingdom() => Flag(Block(0, 16, "#012169"),
        Line("M0 0L24 16M24 0L0 16", "#FFFFFF", 3.2), Line("M0 0L24 16M24 0L0 16", "#C8102E", 1.4),
        Line("M12 0V16M0 8H24", "#FFFFFF", 5), Line("M12 0V16M0 8H24", "#C8102E", 3));

    private static Control Germany() => Flag(Block(0, 16, "#FFCE00"), Block(0, 10.7, "#DD0000"), Block(0, 5.3, "#000000"));

    /// <summary>Takes the organization and the token, and looks whether the token is enough.</summary>
    private async Task CheckToken()
    {
        var organization = AzureClient.Organization(_organization);
        var secret = _from == Own && _typedSecret.Length > 0 ? _typedSecret.Trim()
            : organization is null ? "" : _access.Read(new(_from, organization)) ?? "";
        if (organization is null || secret.Length == 0)
        {
            (_checkedToken, _secret) = (false, "");
            Draw();
            return;
        }
        var answer = await _access.MayReadBuilds(organization, secret);
        (_secret, _mayRead, _checkedToken) = (secret, answer, true);
        if (_wizard == 1)
            Draw();
    }

    private StackPanel WhereBuilds()
    {
        var address = Input("Organization", _organization, v => { (_organization, _checkedToken) = (v, false); }, 420);
        address.PlaceholderText = "https://dev.azure.com/your-company";
        address.LostFocus += (_, _) => { if (!_checkedToken && (_typedSecret.Length > 0 || _from != Own)) _ = CheckToken(); };
        var choices = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        var i = 0;
        foreach (var app in _access.Saved().Where(s => s.App != Own).GroupBy(s => s.App))
        {
            var button = Button("WizardUse" + i++, Texts.T($"Use {app.Key}'s token", $"Token von {app.Key} nehmen"), () =>
            {
                (_from, _typedSecret, _checkedToken) = (app.Key, "", false);
                if (_organization.Length == 0)
                    _organization = "https://dev.azure.com/" + app.First().Organization;
                _ = CheckToken();
            });
            if (_from == app.Key)
                button.Paint(BackgroundProperty, "Sel").Paint(BorderBrushProperty, "Accent");
            choices.Children.Add(button);
        }
        var own = Button("WizardOwn", Texts.T("Enter a token", "Token eingeben"), () => { (_from, _checkedToken) = (Own, false); Draw(); });
        if (_from == Own)
            own.Paint(BackgroundProperty, "Sel").Paint(BorderBrushProperty, "Accent");
        choices.Children.Add(own);
        var token = Column(8, Heading(Texts.T("2. Access token", "2. Zugriffstoken"), 15), choices);
        if (_from == Own)
        {
            var box = Input("WizardToken", _typedSecret, v => { (_typedSecret, _checkedToken) = (v, false); }, 420);
            box.PasswordChar = '•';
            box.LostFocus += (_, _) => { if (!_checkedToken && _typedSecret.Length > 0) _ = CheckToken(); };
            token.Children.Add(Field(Texts.T("Personal access token", "Persönlicher Zugriffstoken"), box));
            token.Children.Add(Label(Texts.T("Create one in Azure DevOps under User settings → Personal access tokens.", "Du erstellst ihn in Azure DevOps unter Benutzereinstellungen → Persönliche Zugriffstoken."), 13, color: "Dim"));
        }
        var (state, color) = !_checkedToken ? (Texts.T("Not checked yet", "Noch nicht geprüft"), "Dim")
            : _mayRead switch
            {
                true => (Texts.T("✓ This token has it", "✓ Dieser Token hat es"), "Accent"),
                false => (Texts.T("✗ This token doesn't have it. Add it in Azure DevOps, or use another token.", "✗ Diesem Token fehlt es. Ergänze es in Azure DevOps oder nimm einen anderen Token."), "Warn"),
                _ => (Texts.T("Can't be told yet. It is checked with your project on the next step.", "Noch nicht feststellbar. Im nächsten Schritt wird es mit deinem Projekt geprüft."), "Dim"),
            };
        var check = Button("CheckToken", Texts.T("Check", "Prüfen"), () => _ = CheckToken());
        token.Children.Add(Card(Column(6, Label(Texts.T("Treetop needs Build: Read", "Treetop braucht Build: Read"), 14, FontWeight.Medium), Label(state, 14, color: color), Left(check)), "Bg"));
        var next = Next(() =>
        {
            var organization = AzureClient.Organization(_organization)!;
            (_grove.Setup.Organization, _grove.Setup.TokenFrom, _bench.Product.Organization) = (organization, _from, "");
            if (_from == Own && _typedSecret.Length > 0 && !_access.Save(new(Own, organization), _secret))
                _shared = Texts.T("The token couldn't be saved. It is gone after closing Treetop.", "Der Token konnte nicht gespeichert werden. Er ist nach dem Schließen weg.");
            _grove.Edited();
            Step(2);
        });
        next.IsEnabled = _checkedToken && _mayRead != false;
        return Column(10, Head(Texts.T("Where are your builds?", "Wo liegen deine Builds?"), Texts.T("Treetop only reads there.", "Treetop liest dort nur.")),
            Card(Field(Texts.T("1. Your Azure DevOps organization", "1. Deine Azure-DevOps-Organisation"), address)),
            Card(token),
            Foot(next));
    }

    /// <summary>Connects the new product to its project, without drawing the page under someone's hands.</summary>
    private async Task<bool> ConnectWizard()
    {
        var bench = _bench;
        var organization = _grove.Setup.OrganizationOf(bench.Product);
        var project = bench.Product.Project;
        if (organization.Length == 0 || project.Length == 0 || _secret.Length == 0)
            return bench.Source is not null;
        if (bench.Source is not null && _connected.TryGetValue(bench, out var was) && was == (organization, project))
            return true;
        try
        {
            (bench.Source, _connected[bench]) = (await _access.Connect(organization, project, _secret), (organization, project));
            return true;
        }
        catch (Exception e) when (e is AzureException or ArgumentException)
        {
            bench.Source = null;
            _wizardProblem = e.Message;
            return false;
        }
    }

    private StackPanel YourProduct()
    {
        var product = _bench.Product;
        var problem = Label(_wizardProblem ?? "", 14, color: "Warn");
        var newest = Label("", 13, color: "Dim");
        void Told() => (problem.Text, newest.Text) = (_wizardProblem ?? "", _newest ?? "");
        async Task Look()
        {
            (_wizardProblem, _newest) = (null, null);
            if (await ConnectWizard() && _pipeline.Length > 0 && _bench.Source is { } source)
            {
                try
                {
                    var rule = WizardRule();
                    rule.Keep = 1;
                    var runs = await source.Find(rule, CancellationToken.None);
                    _newest = runs.Count > 0
                        ? Texts.T($"Newest matching run: {runs[0].Name}", $"Neuester passender Lauf: {runs[0].Name}")
                        : Texts.T("No run matches this yet.", "Dazu passt noch kein Lauf.");
                }
                catch (AzureException e)
                {
                    _wizardProblem = e.Message;
                }
            }
            Told();
        }
        var name = Input("ProductName", product.Name, v => product.Name = v, 300);
        var project = Suggest("WizardProject", product.Project, v => product.Project = v.Trim(), 300, () => OfferProjects(product));
        var pipeline = Suggest("WizardPipeline", _pipeline, v => _pipeline = v, 300, () => Offer("pipelines", "", (s, stop) => s.Pipelines(stop))(), onlyListed: true);
        var branch = Suggest("WizardBranch", _branch, v => _branch = v, 200, () => Offer("branches", _pipeline, (s, stop) => s.Branches(_pipeline, stop))());
        var tag = Suggest("WizardTag", _tag, v => _tag = v, 150, () => Offer("tags", _pipeline, (s, stop) => s.Tags(_pipeline, stop))());
        var artifact = Suggest("WizardArtifact", _artifact, v => _artifact = v, 150, () => Offer("artifacts", _pipeline, (s, stop) => s.Artifacts(_pipeline, stop))());
        foreach (var field in new[] { project, pipeline, branch, tag, artifact })
            field.LostFocus += (_, _) => { if (!field.IsKeyboardFocusWithin && !field.IsDropDownOpen) _ = Look(); };
        var rule = new WrapPanel { ItemSpacing = 10, LineSpacing = 8 };
        rule.Children.AddRange(
        [
            Field("Pipeline", pipeline), Field("Git branch", branch),
            Field(Texts.T("Run tag (optional)", "Tag des Laufs (optional)"), tag), Field(Texts.T("Artifact", "Artefakt"), artifact),
        ]);
        var lineName = Input("WizardLine", _lineName, v => _lineName = v, 110);
        lineName.PlaceholderText = LineOf(_branch);
        branch.TextChanged += (_, _) => lineName.PlaceholderText = LineOf(branch.Text ?? "");
        rule.Children.Insert(0, Field(Texts.T("Branch on the tree", "Ast am Baum"), lineName));
        var lines = Column(10, Label(Texts.T("Your tree gets one branch for each release of your product you work with, such as main or 4.2. A branch follows a Git branch or a run tag, downloads its own builds and can start differently.",
            "Dein Baum bekommt einen Ast für jeden Stand deines Produkts, mit dem du arbeitest, etwa main oder 4.2. Ein Ast folgt einem Git-Branch oder einem Lauf-Tag, lädt seine eigenen Builds und kann anders starten."), 13, color: "Dim"));
        for (var i = 0; i < _more.Count; i++)
            lines.Children.Add(FurtherLine(_more[i], i));
        lines.Children.Add(Left(Button("AddLine", Texts.T("Add another branch", "Weiteren Ast hinzufügen"), () =>
        {
            // The same pipeline and artifact as the first. The branch is what differs.
            _more.Add(new Rule { Pipeline = _pipeline, Artifact = _artifact, Tag = _tag });
            Draw();
        })));
        Told();
        var next = Next(async () =>
        {
            (_wizardProblem, _newest) = (null, null);
            foreach (var further in _more.Where(r => r.Folder.Trim().Length == 0 && r.Branch.Trim().Length > 0))
                further.Folder = LineOf(further.Branch);
            var names = _more.Select(r => r.Folder.Trim()).Prepend(WizardRule().Folder).ToList();
            if (product.Name.Trim().Length == 0 || _pipeline.Length == 0)
                _wizardProblem = Texts.T("Give it a name and pick a pipeline.", "Gib ihm einen Namen und wähl eine Pipeline.");
            else if (_more.Any(r => r.Pipeline.Length == 0 || Folders.Safe(r.Folder) is null))
                _wizardProblem = Texts.T("Each branch needs a pipeline, and a name or a Git branch.", "Jeder Ast braucht eine Pipeline und einen Namen oder Git-Branch.");
            else if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
                _wizardProblem = Texts.T("Two branches have the same name.", "Zwei Äste haben denselben Namen.");
            else if (await ConnectWizard())
            {
                var bench = _bench;
                // Rules from a setup file, or from going back, stay. The first one is what was picked here.
                var wanted = WizardRule();
                if (bench.Rules.FirstOrDefault() is { } first)
                    (first.Folder, first.Pipeline, first.Branch, first.Tag, first.Artifact) = (wanted.Folder, wanted.Pipeline, wanted.Branch, wanted.Tag, wanted.Artifact);
                else
                    bench.Add(wanted);
                foreach (var old in bench.Rules.Skip(1).ToList())
                    bench.Remove(old);
                foreach (var further in _more)
                    bench.Add(further);
                Step(3);
                await bench.Check();
                return;
            }
            else
                _wizardProblem ??= Texts.T("Pick the project first.", "Wähl zuerst das Projekt.");
            Told();
        }, Texts.T("Download the newest build", "Neuesten Build laden"));
        var folder = FolderInput("WizardFolder", product.Folder, v => product.Folder = v);
        return Column(10, Head(Texts.T("Your product", "Dein Produkt"), Texts.T("Pick what a build you want looks like.", "Wähl, wie ein gewünschter Build aussieht.")),
            Card(Column(10, Field("Name", name), Field(Texts.T("Azure DevOps project", "Azure-DevOps-Projekt"), project), rule, newest, lines)),
            Card(Field(Texts.T("Keep its versions in", "Seine Versionen liegen in"), folder)),
            problem,
            Foot(next, Skip()));
    }

    private Border FurtherLine(Rule rule, int i)
    {
        var name = Input("LineName" + i, rule.Folder, v => rule.Folder = v, 110);
        name.PlaceholderText = LineOf(rule.Branch);
        var pipeline = Suggest("LinePipeline" + i, rule.Pipeline, v => rule.Pipeline = v, 240, () => Offer("pipelines", "", (s, stop) => s.Pipelines(stop))(), onlyListed: true);
        var branch = Suggest("LineBranch" + i, rule.Branch, v => rule.Branch = v, 200, () => Offer("branches", rule.Pipeline, (s, stop) => s.Branches(rule.Pipeline, stop))());
        branch.TextChanged += (_, _) => name.PlaceholderText = LineOf(branch.Text ?? "");
        var tag = Suggest("LineTag" + i, rule.Tag, v => rule.Tag = v, 150, () => Offer("tags", rule.Pipeline, (s, stop) => s.Tags(rule.Pipeline, stop))());
        var artifact = Suggest("LineArtifact" + i, rule.Artifact, v => rule.Artifact = v, 150, () => Offer("artifacts", rule.Pipeline, (s, stop) => s.Artifacts(rule.Pipeline, stop))());
        var fields = new WrapPanel { ItemSpacing = 10, LineSpacing = 8 };
        fields.Children.AddRange(
        [
            Field(Texts.T("Branch on the tree", "Ast am Baum"), name), Field("Pipeline", pipeline), Field("Git branch", branch),
            Field(Texts.T("Run tag (optional)", "Tag des Laufs (optional)"), tag), Field(Texts.T("Artifact", "Artefakt"), artifact),
        ]);
        var remove = Button("RemoveLine" + i, Texts.T("Remove", "Entfernen"), () => { _more.Remove(rule); Draw(); });
        remove.HorizontalAlignment = HorizontalAlignment.Right;
        return Card(Column(8, fields, remove), "Bg");
    }

    private StackPanel FirstBuild()
    {
        var build = _bench.Builds.MaxBy(b => b.Run);
        var page = Column(10, Head(Texts.T("Your first build", "Dein erster Build"),
            Texts.T("With it on your PC, I can show you which programs are inside.", "Liegt er auf deinem PC, zeige ich dir die Programme darin.")));
        if (_bench.Problem is { } problem)
            page.Children.Add(Card(Label(problem, 14, color: "Warn"), "Bg", "Warn"));
        if (build is null)
            page.Children.Add(Card(Label(_bench.Checking ? Texts.T("Looking for it…", "Wird gesucht…") : Texts.T("No run matches yet.", "Noch passt kein Lauf."))));
        else
        {
            var state = build.State switch
            {
                State.Ready => Texts.T("Ready", "Fertig"),
                State.Downloading => Texts.T($"Downloading {build.Percent} %", $"Lädt {build.Percent} %"),
                _ => Texts.T("Not downloaded", "Nicht geladen"),
            };
            page.Children.Add(Card(Column(8, Row(12, Heading(build.Name, 17), Label(state, 14, color: "Dim")),
                new ProgressBar { Maximum = 100, Value = build.State == State.Ready ? 100 : build.Percent })));
            if (build.State == State.NotHere)
                page.Children.Add(Left(Button("WizardDownload", Texts.T("Try again", "Noch einmal"), () => _ = _bench.Download(build))));
        }
        var next = Next(() => Step(4));
        next.IsEnabled = build?.State == State.Ready;
        page.Children.Add(Foot(next, build?.State == State.Ready ? null : Skip()));
        return page;
    }

    private StackPanel WizardOrder()
    {
        _line = "";
        var page = Steps();
        if (_grove.Benches.Count > 1)
        {
            var product = _bench.Product;
            var boxes = Row(16);
            var i = 0;
            foreach (var other in _grove.Benches.Where(b => b != _bench).Select(b => b.Product))
            {
                var box = new CheckBox { Name = "Beside" + i++, Content = other.Name, IsChecked = _grove.Together(product, other) };
                box.IsCheckedChanged += (_, _) => _grove.SetTogether(product, other, box.IsChecked == true);
                boxes.Children.Add(box);
            }
            page.Children.Add(Card(Column(6,
                Heading(Texts.T($"Can {product.Name} run at the same time as your other products?", $"Darf {product.Name} gleichzeitig mit deinen anderen Produkten laufen?"), 15),
                Label(Texts.T("Starting one stops those it can't run with. Tick the ones that may stay open.", "Beim Start werden die beendet, mit denen es nicht läuft. Hak an, was offen bleiben darf."), 14, color: "Dim"),
                boxes)));
        }
        page.Children.Add(Foot(Next(() => Step(5))));
        return page;
    }

    private StackPanel WizardChanges()
    {
        _line = "";
        var page = ChangesPage();
        page.Children.Add(Foot(Next(() => Step(6), _bench.Product.Changes.Count > 0 ? null : Texts.T("Skip, nothing to change", "Überspringen, nichts ändern"))));
        return page;
    }

    private StackPanel Done()
    {
        var bench = _bench;
        var product = bench.Product;
        var build = bench.Builds.MaxBy(b => b.Run);
        var newest = Column(4, Heading(Texts.T("Newest build", "Neuester Build"), 15), Heading(build?.Name ?? "–", 20));
        if (bench.Rules.Count > 0)
            newest.Children.Add(Label(product.Project + "\n"
                + string.Join("\n", bench.Rules.Select(r => Texts.T($"Branch {r.Folder}: ", $"Ast {r.Folder}: ") + $"{r.Pipeline} · {r.Branch}"))
                + "\n" + Texts.T("New runs download on their own.", "Neue Läufe werden von selbst geladen."), 14, color: "Dim"));
        newest.Children.Add(Label(product.Folder, 12, color: "Dim"));
        var order = Column(4, Heading(Texts.T("Starts in this order", "Startet in dieser Reihenfolge"), 15));
        var n = 1;
        var steps = bench.Steps.Where(s => s.Program.Trim().Length > 0).ToList();
        foreach (var step in steps)
            order.Children.Add(Label($"{n++}. {(step.Name.Length > 0 ? step.Name : step.Program)}" + (step.AsAdmin ? Texts.T(" · as administrator", " · als Administrator") : "") + step.Wait switch
            {
                Wait.Port => Texts.T(" · then waits for its port", " · dann wird auf den Port gewartet"),
                Wait.Seconds => Texts.T(" · then waits a few seconds", " · dann wird kurz gewartet"),
                _ => "",
            }));
        if (steps.Count == 0)
            order.Children.Add(Label(Texts.T("Nothing yet. Add programs under Start order.", "Noch nichts. Programme kommen unter Startreihenfolge dazu."), 14, color: "Dim"));
        var changes = Column(4, Heading(Texts.T("Before each start", "Vor jedem Start"), 15));
        foreach (var change in product.Changes)
            changes.Children.Add(Label("✓ " + Sentence(change), 14));
        if (product.Changes.Count == 0)
            changes.Children.Add(Label(Texts.T("Nothing is changed.", "Nichts wird geändert."), 14, color: "Dim"));
        var page = Column(10, Head(Texts.T($"{product.Name} is ready", $"{product.Name} ist bereit"),
                Texts.T("Here is what I set up. You can change all of it later under \"Set up\".", "Das habe ich eingerichtet. Ändern kannst du alles später unter „Einrichten“.")),
            Card(newest), Card(order));
        if (_grove.Benches.Count > 1)
        {
            var beside = _grove.Benches.Where(b => b != bench && _grove.Together(product, b.Product)).Select(b => b.Product.Name).ToList();
            page.Children.Add(Card(Column(4, Heading(Texts.T("Runs together with", "Läuft zusammen mit"), 15),
                Label(beside.Count > 0 ? string.Join(", ", beside) : Texts.T("None. The others are stopped first.", "Keinem. Die anderen werden vorher beendet.")))));
        }
        page.Children.Add(Card(changes));
        var ready = build?.State == State.Ready && steps.Count > 0;
        var start = Next(() =>
        {
            EndWizard(Page.Versions);
            if (ready)
                _ = bench.Start(build!);
        }, ready ? Texts.T($"Start {product.Name}", $"{product.Name} starten") : Texts.T("Open versions", "Zu den Versionen"));
        var another = Button("AnotherProduct", Texts.T("Add another product", "Weiteres Produkt hinzufügen"), () =>
        {
            _grove.Setup.Welcomed = true;
            StartWizard(adding: true);
        });
        page.Children.Add(Foot(start, another));
        return page;
    }
}
