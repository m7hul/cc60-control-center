using System;
using System.Windows;
using CC60.App.Services;
using CC60.Core.Storage;

namespace CC60.App;

public partial class App : Application
{
    private LightingRuntime? _runtime;
    private TrayIcon? _tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        bool startMinimized = Array.Exists(
            e.Args,
            arg => string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase)
                || string.Equals(arg, "--tray", StringComparison.OrdinalIgnoreCase));

        AppPaths paths = AppPaths.ForCurrentUser();
        _runtime = new LightingRuntime(paths);
        MainWindow window = new(_runtime);
        _tray = new TrayIcon(window, _runtime);

        _runtime.Start();
        StartupManager.Apply(_runtime.Settings.StartAtLogin);

        if (!startMinimized)
        {
            window.Show();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _runtime?.Dispose();
        _tray?.Dispose();
        base.OnExit(e);
    }
}
