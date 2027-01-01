using Avalonia.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Treetop.Tests;

public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().UseHeadless(new() { UseHeadlessDrawing = false });
}

/// <summary>Clicks through the real window. With TREETOP_SHOTS set to a folder, it also saves pictures there.</summary>
public sealed class WindowTests
{
    private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));

    private static Task On(Func<MainWindow, Workbench, Task> test, Language language = Language.English, bool connected = true) => Session.Dispatch(async () =>
    {
        Texts.Use(language);
        var grove = Samples.Grove();
        var bench = grove.Benches[0];
        var access = new FakeAccess(bench.Source!);
        if (!connected)
            bench.Source = null;
        await bench.Check();
        var window = new MainWindow(grove, access);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            await test(window, bench);
        }
        finally
        {
            window.Close();
            Texts.Use(Language.English);
        }
        return true;
    }, CancellationToken.None);

    private static T Find<T>(Window w, string name) where T : Control
    {
        Dispatcher.UIThread.RunJobs();
        return w.GetVisualDescendants().OfType<T>().First(c => c.Name == name);
    }

    private static void Click(Window w, string name)
    {
        Find<Button>(w, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private static void Part(MainWindow w, string section)
    {
        w.OpenSetUp(section);
        Dispatcher.UIThread.RunJobs();
    }

    private static string Words(Window w)
    {
        Dispatcher.UIThread.RunJobs();
        return string.Join("\n", w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
    }

    private static void Shot(Window w, string name)
    {
        if (Environment.GetEnvironmentVariable("TREETOP_SHOTS") is not { Length: > 0 } folder)
            return;
        Directory.CreateDirectory(folder);
        foreach (var (theme, suffix) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
        {
            Application.Current!.RequestedThemeVariant = theme;
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            w.CaptureRenderedFrame()!.Save(Path.Combine(folder, $"{name}-{suffix}.png"), new PngBitmapEncoderOptions());
        }
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
    }

    [Fact]
    public Task Switching_and_deleting_from_the_list() => On((w, bench) =>
    {
        Click(w, "Start0");
        Assert.Equal("4.2.7", bench.Running?.Name);
        Shot(w, "versions");
        Click(w, "Delete1");
        Assert.Contains("Delete the files?", Words(w));
        Click(w, "Yes1");
        Assert.Equal(State.NotHere, bench.Builds[1].State);
        Click(w, "StopAll");
        Assert.Null(bench.Running);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Connecting_fetches_the_builds() => On((w, bench) =>
    {
        Assert.Contains("Connect to Azure DevOps", Words(w));
        Click(w, "Empty");
        Find<TextBox>(w, "Place").Text = "https://dev.azure.com/contoso/Product";
        Find<TextBox>(w, "Token").Text = "wrong";
        Click(w, "Connect");
        Assert.Contains("token doesn't work", Words(w));
        Find<TextBox>(w, "Token").Text = "good";
        Click(w, "Connect");
        Shot(w, "settings");
        Assert.Contains("Connected to contoso / Product.", Words(w));
        Click(w, "Back");
        Assert.Contains("4.2.7", Words(w));
        return Task.CompletedTask;
    }, connected: false);

    [Fact]
    public Task The_title_bar_can_be_taken_hold_of() => On((w, _) =>
    {
        var bar = Find<Border>(w, "TitleBar");
        // Headless has no window decorations, so the bar is shown by hand.
        bar.ClearValue(Visual.IsVisibleProperty);
        bar.IsVisible = true;
        Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame(); // hit testing asks what was last drawn
        var middle = bar.TranslatePoint(new(bar.Bounds.Width / 2, bar.Bounds.Height / 2), w)!.Value;
        Assert.Same(bar, w.InputHitTest(middle));
        // With the bar there, Treetop's settings are in it.
        Assert.True(Find<Button>(w, "NavSetup").IsVisible);
        Assert.False(Find<Button>(w, "NavSetupSide").IsVisible);
        Assert.True(Find<Button>(w, "NavHome").IsVisible);
        Assert.False(Find<Button>(w, "NavHomeSide").IsVisible);
        Shot(w, "title-bar");
        // What is carved into the trunk says more when pointed at.
        var carved = Find<Button>(w, "AddProduct");
        Assert.Equal("Add a product", ToolTip.GetTip(carved));
        ToolTip.SetIsOpen(carved, true);
        Dispatcher.UIThread.RunJobs();
        Shot(w, "carved-hover");
        ToolTip.SetIsOpen(carved, false);
        Click(w, "NavSetup");
        Assert.Contains("Language", Words(w));
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_second_product_is_added_and_listed() => On(async (w, bench) =>
    {
        bench.Product.Organization = "contoso";
        // One product: its release lines are the branches.
        Click(w, "Branch0");
        Assert.Contains("4.2", Words(w));
        Shot(w, "one-product-line");
        Click(w, "NavHome");
        Shot(w, "one-product");
        Click(w, "AddProduct");
        // Cancelled, it is forgotten again.
        Click(w, "WizardCancel");
        Assert.DoesNotContain("Product 2", Words(w));
        Click(w, "AddProduct");
        Click(w, "WizardSkip");
        Click(w, "WizardSkip");
        Click(w, "AddStep");
        Find<CheckBox>(w, "Beside0").IsChecked = true;
        Click(w, "WizardNext");
        Click(w, "WizardNext");
        Assert.Contains("Runs together with", Words(w));
        Shot(w, "wizard-done-second");
        Click(w, "WizardNext");
        // Now the products are the branches, and home shows them all.
        Assert.Contains("Product 2", Words(w));
        Part(w, "product");
        Assert.True(Find<CheckBox>(w, "Together0").IsChecked);
        Assert.Contains("Set up Product 2", Words(w));
        Shot(w, "product-settings");
        Click(w, "NavHome");
        Assert.Contains("What's running", Words(w));
        Shot(w, "home");
        var version = Find<ComboBox>(w, "Version0");
        version.SelectedIndex = 1;
        Click(w, "HomeStart0");
        Assert.NotNull(bench.Running);
        Shot(w, "home-running");
        Click(w, "Open0");
        Assert.Contains("4.2.7", Words(w));
        Shot(w, "versions-first-product");
        Click(w, "NavSetupSide");
        Shot(w, "app-settings");
        await Task.CompletedTask;
    });

    [Fact]
    public async Task The_first_start_goes_from_welcome_to_a_product() => await Session.Dispatch(async () =>
    {
        Texts.Use(Language.English);
        var folder = Directory.CreateTempSubdirectory("treetop-").FullName;
        var grove = new Grove(new Setup { Products = [new() { Name = "My product", Folder = folder }] }, new FakeProcesses());
        var access = new FakeAccess(new FakeSource());
        var w = new MainWindow(grove, access);
        w.Show();
        try
        {
            var bench = grove.Benches[0];
            Assert.Contains("Hi, I'm Buildegard", Words(w));
            Shot(w, "wizard-0");
            Click(w, "SpeakGerman");
            Assert.Contains("Hallo, ich bin Buildegard", Words(w));
            Click(w, "SpeakEnglish");
            Click(w, "WizardNext");
            Assert.False(Find<Button>(w, "WizardNext").IsEnabled);
            Find<TextBox>(w, "Organization").Text = "https://dev.azure.com/contoso";
            Find<TextBox>(w, "WizardToken").Text = "secret";
            access.MayRead = false;
            Click(w, "CheckToken");
            Assert.Contains("doesn't have it", Words(w));
            access.MayRead = true;
            Click(w, "CheckToken");
            Shot(w, "wizard-1");
            Click(w, "WizardNext");
            Assert.Equal("contoso", grove.Setup.Organization);
            Find<AutoCompleteBox>(w, "WizardProject").Text = "Shop";
            Find<AutoCompleteBox>(w, "WizardPipeline").Text = "Product CI";
            // A second release line, named after its branch.
            Click(w, "AddLine");
            Find<AutoCompleteBox>(w, "LineBranch0").Text = "release/4.2";
            Shot(w, "wizard-2");
            Click(w, "WizardNext");
            Assert.Equal(["main", "4.2"], bench.Rules.Select(r => r.Folder));
            Assert.All(bench.Rules, r => Assert.Equal("Product CI", r.Pipeline));
            // Going back and on again doesn't double it.
            Click(w, "WizardBack");
            Click(w, "WizardNext");
            Assert.Equal(2, bench.Rules.Count);
            Shot(w, "wizard-3");
            Click(w, "WizardNext");
            Click(w, "AddStep");
            Find<TextBox>(w, "Name0").Text = "Server";
            Find<TextBox>(w, "Program0").Text = @"Server\Server.exe";
            Shot(w, "wizard-4");
            Click(w, "WizardNext");
            Shot(w, "wizard-5");
            Click(w, "WizardNext");
            Assert.Contains("My product is ready", Words(w));
            Shot(w, "wizard-6");
            Click(w, "WizardNext");
            Assert.True(grove.Setup.Welcomed);
            Assert.NotNull(Find<Button>(w, "SetUp"));
        }
        finally
        {
            w.Close();
        }
        await Task.CompletedTask;
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task A_rule_offers_what_the_pipelines_have() => On(async (w, bench) =>
    {
        Part(w, "builds");
        var branch = Find<AutoCompleteBox>(w, "Branch0");
        branch.GetVisualDescendants().OfType<TextBox>().First().Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(branch.IsDropDownOpen);
        Assert.Equal(3, branch.ItemsSource!.Cast<string>().Count());
        Shot(w, "branch-list");
        branch.Text = "my/own";
        Assert.Equal("my/own", bench.Rules[0].Branch);
        // A pipeline has to be one of the list.
        var pipeline = Find<AutoCompleteBox>(w, "Pipeline0");
        pipeline.GetVisualDescendants().OfType<TextBox>().First().Focus();
        Dispatcher.UIThread.RunJobs();
        pipeline.Text = "Nonsense";
        Assert.Equal("Product CI", bench.Rules[0].Pipeline);
        pipeline.Text = "Product Nightly";
        Assert.Equal("Product Nightly", bench.Rules[0].Pipeline);
        await Task.CompletedTask;
    });

    [Fact]
    public Task A_value_is_clicked_in_a_settings_file_of_the_build() => On(async (w, bench) =>
    {
        var build = bench.Builds.MaxBy(b => b.Run)!;
        await bench.Download(build);
        var file = Path.Combine(bench.FolderOf(build), "Server", "appsettings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, """{"ConnectionStrings":{"Main":"Server=a","Port":5},"List":[1]}""");
        Part(w, "before");
        Click(w, "AddJsonValue");
        Find<TextBox>(w, "Setting0").Text = "Server=b";
        Find<TextBox>(w, "NewKey").Text = "ConnectionStrings:Port:Low";
        Click(w, "AddKey");
        Assert.Contains("nothing can go under it", Words(w));
        Find<TextBox>(w, "NewKey").Text = "Logging:Level";
        Find<TextBox>(w, "NewValue").Text = "Debug";
        Click(w, "AddKey");
        Shot(w, "settings-file");
        Click(w, "AddPicked");
        Assert.Equal(["ConnectionStrings:Main=Server=b", "Logging:Level=Debug"], bench.Product.Changes.Select(c => c.Key + "=" + c.Value));
        Assert.All(bench.Product.Changes, c => Assert.Equal(Path.Combine("Server", "appsettings.json"), c.Target));
        Click(w, "AddScript");
        Find<TextBox>(w, "Target2").Text = "prepare.ps1";
        Click(w, "Chip2_0");
        Assert.Equal("{folder}", bench.Product.Changes[2].Value);
        Assert.Contains("Treetop will call: prepare.ps1", Words(w));
        Shot(w, "before-start");
    });

    [Fact]
    public Task Programs_of_the_build_are_put_into_the_order() => On(async (w, bench) =>
    {
        var build = bench.Builds.MaxBy(b => b.Run)!;
        await bench.Download(build);
        Directory.CreateDirectory(Path.Combine(bench.FolderOf(build), "Bridge"));
        File.WriteAllText(Path.Combine(bench.FolderOf(build), "Bridge", "Bridge.exe"), "");
        Part(w, "order");
        Assert.Contains("Bridge\\Bridge.exe", Words(w));
        Click(w, "AddProgram0");
        Assert.Equal(["Server", "Worker", "Client", "Bridge"], bench.Steps.Select(s => s.Name));
        Shot(w, "start-order");
        // With the mouse: the third one's grip, dropped on the first.
        var grips = w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text == "⠿").ToList();
        Point At(Visual v) => v.TranslatePoint(new(v.Bounds.Width / 2, v.Bounds.Height / 2), w)!.Value;
        grips[2].BringIntoView();
        Dispatcher.UIThread.RunJobs();
        w.CaptureRenderedFrame();
        w.MouseDown(At(grips[2]), MouseButton.Left);
        w.MouseMove(At(grips[1]), RawInputModifiers.LeftMouseButton);
        w.MouseMove(At(grips[0]), RawInputModifiers.LeftMouseButton);
        w.MouseUp(At(grips[0]), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Client", "Server", "Worker", "Bridge"], bench.Steps.Select(s => s.Name));
        w.Place("step:" + bench.Steps[0].Id, 2);
        // Dropped on another one, it takes that place, from below and from above.
        w.Place("step:" + bench.Steps[3].Id, 1);
        Assert.Equal(["Server", "Bridge", "Worker", "Client"], bench.Steps.Select(s => s.Name));
        w.Place("step:" + bench.Steps[0].Id, 2);
        Assert.Equal(["Bridge", "Worker", "Server", "Client"], bench.Steps.Select(s => s.Name));
        Click(w, "Line1");
        w.Place("step:" + bench.Steps[3].Id, 0);
        Assert.Equal("Client", bench.StepsOf(bench.Lines[0])[0].Item.Name);
        Assert.Equal("Bridge", bench.Steps[0].Name);
    });

    [Fact]
    public Task Every_page_opens_in_both_languages() => On((w, bench) =>
    {
        Part(w, "before");
        Click(w, "AddJsonValue");
        Find<TextBox>(w, "SettingsPath").Text = "appsettings.json";
        Find<TextBox>(w, "NewKey").Text = "Logging:Level";
        Find<TextBox>(w, "NewValue").Text = "Debug";
        Click(w, "AddKey");
        Click(w, "AddPicked");
        foreach (var kind in Enum.GetValues<ChangeKind>().Where(k => k != ChangeKind.JsonValue))
            Click(w, "Add" + kind);
        Assert.Equal(4, bench.Product.Changes.Count);
        Part(w, "");
        Shot(w, "set-up");
        foreach (var part in new[] { "builds", "before", "order", "product" })
        {
            Part(w, part);
            Shot(w, part);
        }
        Click(w, "NavSetupSide");
        Shot(w, "setup");
        Assert.Contains("Einstellungen", Words(w));
        // She rakes until a build is on its way, then waters.
        var otter = w.GetVisualDescendants().OfType<Image>().Single(i => i.Name == "Buildegard");
        Assert.Equal("rake", otter.Tag);
        var build = bench.Builds[0];
        var before = build.State;
        build.State = State.Downloading;
        var nothing = new Rule();
        bench.Add(nothing); // any change makes her look again
        Assert.Equal("water", otter.Tag);
        build.State = before;
        bench.Remove(nothing);
        Assert.Equal("rake", otter.Tag);
        // A release line: one item switched off, one added, shown with where it comes from.
        Part(w, "order");
        Click(w, "Line1");
        Click(w, "Up2");
        Shot(w, "line-order");
        Click(w, "DefaultOrder");
        Click(w, "Off2");
        Click(w, "AddStep");
        Assert.Contains(Origin.Added, bench.StepsOf(bench.Lines[0]).Select(s => s.Origin));
        Assert.Contains(Origin.Off, bench.StepsOf(bench.Lines[0]).Select(s => s.Origin));
        Assert.Equal(3, bench.Steps.Count);
        Click(w, "UseDefault2");
        Click(w, "RemoveStep3");
        Assert.Empty(bench.Product.Lines);
        Click(w, "Line0");

        Part(w, "order");
        Click(w, "Up1");
        Assert.Equal("Worker", bench.Steps[0].Name);
        Click(w, "AddStep");
        Assert.Equal(4, bench.Steps.Count);
        Part(w, "builds");
        Click(w, "RemoveRule1");
        Assert.Single(bench.Rules);
        Click(w, "NavHome");
        Shot(w, "versions-de");
        return Task.CompletedTask;
    }, Language.German);
}
