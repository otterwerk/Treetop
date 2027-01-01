using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Treetop.Core;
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
            void Open()
            {
                window.Show();
                if (window.WindowState == WindowState.Minimized)
                    window.WindowState = WindowState.Normal;
                window.Activate();
            }
            _ = Program.ListenForSecondStart(() => Dispatcher.UIThread.Post(Open));
            // The product is Windows only, and not every Linux desktop has a place for the icon.
            if (OperatingSystem.IsWindows())
                KeepInTray(desktop, window, bench, Open);
            store.Save(setup);
            desktop.MainWindow = window;
            var clock = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
            clock.Tick += async (_, _) => await bench.Check();
            clock.Start();
            var watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            watch.Tick += (_, _) => bench.Watch();
            watch.Start();
            var connected = false;
            window.Opened += async (_, _) =>
            {
                // Opened comes again each time the window returns from the tray.
                if (!connected)
                {
                    connected = true;
                    await window.Reconnect();
                }
            };
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void KeepInTray(IClassicDesktopStyleApplicationLifetime desktop, Window window, Workbench bench, Action open)
    {
        var show = new NativeMenuItem();
        var quit = new NativeMenuItem();
        show.Click += (_, _) => open();
        quit.Click += (_, _) => desktop.Shutdown();
        var icon = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Treetop/Assets/treetop-mark.png"))),
            ToolTipText = "Treetop",
            Menu = [show, quit],
        };
        icon.Clicked += (_, _) => open();
        TrayIcon.SetIcons(this, [icon]);
        void Follow()
        {
            (show.Header, quit.Header) = (Texts.T("Open Treetop", "Treetop öffnen"), Texts.T("Quit", "Beenden"));
            icon.IsVisible = bench.Setup.Tray;
        }
        bench.Edit += Follow;
        Follow();
        window.Closing += (_, e) =>
        {
            // Only your own close button hides it: an update, Quit and shutting down Windows really end it.
            if (bench.Setup.Tray && e.CloseReason == WindowCloseReason.WindowClosing)
            {
                e.Cancel = true;
                window.Hide();
            }
        };
    }
}
