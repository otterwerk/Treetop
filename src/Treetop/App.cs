using Avalonia;
using Avalonia.Controls;
using OtterKit;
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
            var used = File.Exists(Path.Combine(Program.DataFolder, "treetop.json"));
            var setup = store.Load();
            Texts.Use(setup.Language);
            var bench = new Workbench(setup, new Processes(Environment.ProcessPath!));
            bench.Look();
            bench.Changed += () => store.Save(setup);
            bench.Edit += () => store.Save(setup);
            var updates = new Updates("otterwerk/Treetop", Program.Version, Program.DataFolder, known: used);
            // The new version takes over from here.
            updates.Leave += () => Dispatcher.UIThread.Post(() => desktop.Shutdown());
            var window = new MainWindow(bench, new Access(), updates);
            _ = updates.KeepLookingAsync();
            _ = Program.ListenForSecondStart(() => Dispatcher.UIThread.Post(() =>
            {
                if (window.WindowState == WindowState.Minimized)
                    window.WindowState = WindowState.Normal;
                window.Activate();
            }));
            store.Save(setup);
            desktop.MainWindow = window;
            var clock = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
            clock.Tick += async (_, _) => await bench.Check();
            clock.Start();
            var watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            watch.Tick += (_, _) => bench.Watch();
            watch.Start();
            window.Opened += async (_, _) => await window.Reconnect();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
