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

    private static Task On(Action<MainWindow, Workbench> test, Language language = Language.English) => Session.Dispatch(() =>
    {
        Texts.Use(language);
        var bench = Samples.Workbench();
        var window = new MainWindow(bench);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            test(window, bench);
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
        Shot(w, "versions");
        Click(w, "Start2");
        Assert.Equal("4.3.0-rc2", bench.Running?.Name);
        Click(w, "Delete3");
        Assert.Contains("Delete the files?", Words(w));
        Click(w, "Yes3");
        Assert.Equal(State.NotHere, bench.Builds[3].State);
        Click(w, "StopAll");
        Assert.Null(bench.Running);
    });

    [Fact]
    public Task Every_page_opens_in_both_languages() => On((w, bench) =>
    {
        foreach (var page in new[] { "Rules", "Steps", "Setup" })
        {
            Click(w, "Nav" + page);
            Shot(w, page.ToLowerInvariant());
        }
        Assert.Contains("Einstellungen", Words(w));
        Click(w, "NavSteps");
        Click(w, "Up1");
        Assert.Equal("Worker", bench.Steps[0].Name);
        Click(w, "AddStep");
        Assert.Equal(5, bench.Steps.Count);
        Click(w, "NavRules");
        Click(w, "RemoveRule3");
        Assert.Equal(3, bench.Rules.Count);
        Click(w, "NavVersions");
        Shot(w, "versions-de");
        Assert.Contains("Läuft gerade", Words(w));
    }, Language.German);
}
