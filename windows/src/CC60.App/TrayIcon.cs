using System;
using System.Drawing;
using System.Windows.Forms;
using CC60.App.Services;
using CC60.Core.Lighting;

namespace CC60.App;

public sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly MainWindow _window;
    private readonly LightingRuntime _runtime;

    public TrayIcon(MainWindow window, LightingRuntime runtime)
    {
        _window = window;
        _runtime = runtime;

        ContextMenuStrip menu = new();
        menu.Items.Add("Open CC60 Control Center", null, (_, _) => _window.ShowFromTray());
        menu.Items.Add("Turn lighting off", null, (_, _) => TurnOff());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => _window.ExitApplication());

        _icon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "CC60 Control Center",
            Visible = true,
            ContextMenuStrip = menu
        };
        _icon.DoubleClick += (_, _) => _window.ShowFromTray();
    }

    private void TurnOff()
    {
        try
        {
            LightingSettings lighting = _runtime.Lighting;
            lighting.Effect = LightingEffects.Off;
            _runtime.SetLighting(lighting);
            _window.RefreshLightingFromRuntime();
        }
        catch
        {
            // The UI shows controller and validation errors; tray actions are best effort.
        }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
