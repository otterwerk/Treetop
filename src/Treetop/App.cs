using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace Treetop;

internal sealed class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Look.Apply(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var store = new Store(Program.DataFolder);
            var setup = store.Load();
            Texts.Use(setup.Language);
            var bench = new Workbench(setup);
            bench.Look();
            bench.Changed += () => store.Save(setup);
            bench.Edit += () => store.Save(setup);
            var window = new MainWindow(bench, new Access());
            desktop.MainWindow = window;
            var clock = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
            clock.Tick += async (_, _) => await bench.Check();
            clock.Start();
            window.Opened += async (_, _) => await window.Reconnect();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
