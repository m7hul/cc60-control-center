using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using CC60.App.Services;
using CC60.Core.Lighting;
using CC60.Core.Storage;

namespace CC60.App;

public partial class MainWindow : Window
{
    private static readonly string[] WindowsEffects =
        LightingEffects.All.Where(effect => effect != LightingEffects.Temperature).ToArray();

    private readonly LightingRuntime _runtime;
    private readonly DispatcherTimer _statusTimer;
    private bool _loading = true;
    private bool _allowClose;
    private List<Preset> _presets = new();
    private List<SequenceStep> _sequenceSteps = new();
    private int _selectedStepIndex = -1;

    public MainWindow(LightingRuntime runtime)
    {
        _runtime = runtime;
        InitializeComponent();
        _loading = false;

        _runtime.Changed += OnRuntimeChanged;
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _statusTimer.Tick += (_, _) => UpdateStatus();
        _statusTimer.Start();
        RefreshAll();
    }

    public void ShowFromTray()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(ShowFromTray));
            return;
        }

        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    public void ExitApplication()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(ExitApplication));
            return;
        }

        _allowClose = true;
        Application.Current.Shutdown();
    }

    public void RefreshLightingFromRuntime()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(RefreshLightingFromRuntime));
            return;
        }

        if (_allowClose)
        {
            return;
        }

        LoadLightingControls(_runtime.Lighting);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        _statusTimer.Stop();
        _runtime.Changed -= OnRuntimeChanged;
        base.OnClosing(e);
    }

    private void RefreshAll()
    {
        _presets = _runtime.GetPresets();
        PopulatePresetList();
        LoadLightingControls(_runtime.Lighting);
        LoadSettingsControls(_runtime.Settings);
        UpdateStatus();
    }

    private void OnRuntimeChanged()
    {
        if (_allowClose)
        {
            return;
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_allowClose)
            {
                return;
            }

            RefreshPresetsFromRuntime();
            UpdateStatus();
        }));
    }

    private void RefreshPresetsFromRuntime()
    {
        _presets = _runtime.GetPresets();
        PopulatePresetList();
    }

    private void PopulatePresetList()
    {
        int selected = PresetList.SelectedIndex;
        PresetList.Items.Clear();
        foreach (Preset preset in _presets)
        {
            PresetList.Items.Add(preset.Name);
        }

        if (selected >= 0 && selected < _presets.Count)
        {
            PresetList.SelectedIndex = selected;
        }
    }

    private void LoadLightingControls(LightingSettings lighting)
    {
        _loading = true;
        try
        {
            AppSettings settings = _runtime.Settings;
            List<string> effects = new(WindowsEffects);
            if (settings.FirmwareEffects.Count == 0)
            {
                effects.Remove(LightingEffects.Firmware);
            }

            EffectCombo.Items.Clear();
            foreach (string effect in effects)
            {
                EffectCombo.Items.Add(effect);
            }

            EffectCombo.SelectedItem = effects.Contains(lighting.Effect) ? lighting.Effect : LightingEffects.Static;
            ColorBox.Text = lighting.Color;
            UpdateColorPreview(lighting.Color);
            BrightnessSlider.Value = Math.Clamp(lighting.Brightness, 0, 255);
            SpeedSlider.Value = Math.Clamp(lighting.Speed, 1, 100);
            BrightnessLabel.Text = ((int)Math.Round(BrightnessSlider.Value)).ToString();
            SpeedLabel.Text = ((int)Math.Round(SpeedSlider.Value)).ToString();

            FirmwareCombo.Items.Clear();
            foreach (string firmware in settings.FirmwareEffects)
            {
                FirmwareCombo.Items.Add(firmware);
            }

            FirmwareCombo.SelectedItem = settings.FirmwareEffects.FirstOrDefault(
                item => string.Equals(item, lighting.Firmware, StringComparison.OrdinalIgnoreCase))
                ?? settings.FirmwareEffects.FirstOrDefault();

            UpdateEffectPanels(EffectCombo.SelectedItem as string);
            _sequenceSteps = lighting.Sequence.Select(step => step.Clone()).ToList();
            SmoothCheck.IsChecked = lighting.Smooth;
            RefreshSequenceList();
        }
        finally
        {
            _loading = false;
        }
    }

    private void LoadSettingsControls(AppSettings settings)
    {
        _loading = true;
        try
        {
            DllPathBox.Text = settings.DllPath;
            BreatheCheck.IsChecked = settings.FirmwareEffects.Contains(FirmwareModes.Breathe, StringComparer.OrdinalIgnoreCase);
            CycleCheck.IsChecked = settings.FirmwareEffects.Contains(FirmwareModes.Cycle, StringComparer.OrdinalIgnoreCase);
            FlashCheck.IsChecked = settings.FirmwareEffects.Contains(FirmwareModes.Flash, StringComparer.OrdinalIgnoreCase);
            StartAtLoginCheck.IsChecked = settings.StartAtLogin;
            IdleOffBox.Text = settings.IdleOffMinutes.ToString();
        }
        finally
        {
            _loading = false;
        }
    }

    private LightingSettings ReadLightingFromControls()
    {
        return new LightingSettings
        {
            Effect = EffectCombo.SelectedItem as string ?? LightingEffects.Static,
            Color = ColorBox.Text.Trim(),
            Brightness = (int)Math.Round(BrightnessSlider.Value),
            Speed = (int)Math.Round(SpeedSlider.Value),
            Firmware = FirmwareCombo.SelectedItem as string ?? FirmwareModes.Breathe,
            Sequence = _sequenceSteps.Select(step => step.Clone()).ToList(),
            Smooth = SmoothCheck.IsChecked == true
        };
    }

    private void ApplyLightingFromControls(bool showErrors)
    {
        if (_loading)
        {
            return;
        }

        try
        {
            LightingSettings lighting = ReadLightingFromControls();
            _runtime.SetLighting(lighting);
            if (showErrors)
            {
                LightingStatusText.Text = string.Empty;
            }
        }
        catch (Exception ex) when (ex is LightingValidationException or InvalidOperationException or ArgumentException or FormatException)
        {
            if (showErrors)
            {
                LightingStatusText.Text = ex.Message;
            }
        }
    }

    private void UpdateEffectPanels(string? effect)
    {
        if (FirmwarePanel is null || SequencePanel is null)
        {
            return;
        }

        FirmwarePanel.Visibility = effect == LightingEffects.Firmware ? Visibility.Visible : Visibility.Collapsed;
        SequencePanel.Visibility = effect == LightingEffects.Sequence ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateColorPreview(string color)
    {
        try
        {
            RgbColor parsed = RgbColor.FromHex(color);
            ColorPreview.Background = new SolidColorBrush(Color.FromRgb(parsed.R, parsed.G, parsed.B));
        }
        catch (FormatException)
        {
            ColorPreview.Background = Brushes.Transparent;
        }
    }

    private void LightingSelector_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        UpdateEffectPanels(EffectCombo.SelectedItem as string);
        ApplyLightingFromControls(showErrors: true);
    }

    private void FirmwareCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        ApplyLightingFromControls(showErrors: false);
    }

    private void ColorBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        try
        {
            string color = LightingSettings.NormalizeColor(ColorBox.Text);
            UpdateColorPreview(color);
        }
        catch (LightingValidationException)
        {
            return;
        }

        ApplyLightingFromControls(showErrors: false);
    }

    private void ColorBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        try
        {
            string color = LightingSettings.NormalizeColor(ColorBox.Text);
            if (!string.Equals(color, ColorBox.Text, StringComparison.Ordinal))
            {
                _loading = true;
                ColorBox.Text = color;
                _loading = false;
            }

            UpdateColorPreview(color);
        }
        catch (LightingValidationException)
        {
            _loading = true;
            ColorBox.Text = _runtime.Lighting.Color;
            _loading = false;
            UpdateColorPreview(ColorBox.Text);
        }
    }

    private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (BrightnessLabel is null || SpeedLabel is null)
        {
            return;
        }

        BrightnessLabel.Text = ((int)Math.Round(BrightnessSlider.Value)).ToString();
        SpeedLabel.Text = ((int)Math.Round(SpeedSlider.Value)).ToString();

        if (_loading)
        {
            return;
        }

        ApplyLightingFromControls(showErrors: false);
    }

    private void SmoothCheck_Click(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        ApplyLightingFromControls(showErrors: true);
    }

    private void RefreshSequenceList()
    {
        int previous = _selectedStepIndex;
        SequenceList.Items.Clear();

        foreach (SequenceStep step in _sequenceSteps)
        {
            SequenceList.Items.Add($"{step.Color} — {step.DurationMs} ms");
        }

        if (_sequenceSteps.Count == 0)
        {
            _selectedStepIndex = -1;
            StepColorBox.Text = string.Empty;
            StepDurationBox.Text = string.Empty;
            return;
        }

        if (previous < 0 || previous >= _sequenceSteps.Count)
        {
            previous = _sequenceSteps.Count - 1;
        }

        SequenceList.SelectedIndex = previous;
        _selectedStepIndex = previous;
        StepColorBox.Text = _sequenceSteps[previous].Color;
        StepDurationBox.Text = _sequenceSteps[previous].DurationMs.ToString();
    }

    private void SequenceList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        int index = SequenceList.SelectedIndex;
        if (index < 0 || index >= _sequenceSteps.Count)
        {
            return;
        }

        _selectedStepIndex = index;
        StepColorBox.Text = _sequenceSteps[index].Color;
        StepDurationBox.Text = _sequenceSteps[index].DurationMs.ToString();
    }

    private void UpdateStep_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedStepIndex < 0 || _selectedStepIndex >= _sequenceSteps.Count)
        {
            LightingStatusText.Text = "Select a macro step first.";
            return;
        }

        try
        {
            string color = LightingSettings.NormalizeColor(StepColorBox.Text, "step colour");
            if (!int.TryParse(StepDurationBox.Text.Trim(), out int duration) || duration < 200 || duration > 10000)
            {
                throw new LightingValidationException("Step duration must be 200-10000 ms.");
            }

            _sequenceSteps[_selectedStepIndex] = new SequenceStep(color, duration);
            RefreshSequenceList();
            ApplyLightingFromControls(showErrors: true);
        }
        catch (LightingValidationException ex)
        {
            LightingStatusText.Text = ex.Message;
        }
    }

    private void AddStep_Click(object sender, RoutedEventArgs e)
    {
        if (_sequenceSteps.Count >= 16)
        {
            LightingStatusText.Text = "A macro can have at most 16 steps.";
            return;
        }

        _sequenceSteps.Add(new SequenceStep("ffffff", 600));
        _selectedStepIndex = _sequenceSteps.Count - 1;
        RefreshSequenceList();
        ApplyLightingFromControls(showErrors: true);
    }

    private void RemoveStep_Click(object sender, RoutedEventArgs e)
    {
        if (_sequenceSteps.Count <= 1)
        {
            LightingStatusText.Text = "A macro needs at least one step.";
            return;
        }

        int index = _selectedStepIndex;
        if (index < 0 || index >= _sequenceSteps.Count)
        {
            index = _sequenceSteps.Count - 1;
        }

        _sequenceSteps.RemoveAt(index);
        _selectedStepIndex = Math.Min(index, _sequenceSteps.Count - 1);
        RefreshSequenceList();
        ApplyLightingFromControls(showErrors: true);
    }

    private void SavePreset_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _runtime.SavePreset(PresetNameBox.Text);
            PresetStatusText.Text = "Preset saved.";
            RefreshPresetsFromRuntime();
        }
        catch (Exception ex) when (ex is LightingValidationException or InvalidOperationException or ArgumentException)
        {
            PresetStatusText.Text = ex.Message;
        }
    }

    private void ApplyPreset_Click(object sender, RoutedEventArgs e)
    {
        int index = PresetList.SelectedIndex;
        if (index < 0 || index >= _presets.Count)
        {
            PresetStatusText.Text = "Select a preset first.";
            return;
        }

        try
        {
            _runtime.ApplyPreset(index);
            LoadLightingControls(_runtime.Lighting);
            PresetStatusText.Text = string.Empty;
        }
        catch (Exception ex) when (ex is LightingValidationException or InvalidOperationException or ArgumentException)
        {
            PresetStatusText.Text = ex.Message;
        }
    }

    private void DeletePreset_Click(object sender, RoutedEventArgs e)
    {
        int index = PresetList.SelectedIndex;
        if (index < 0 || index >= _presets.Count)
        {
            PresetStatusText.Text = "Select a preset first.";
            return;
        }

        MessageBoxResult answer = MessageBox.Show(
            this,
            $"Delete preset \"{_presets[index].Name}\"?",
            "CC60 Control Center",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            _runtime.DeletePreset(index);
            PresetStatusText.Text = "Preset deleted.";
            RefreshPresetsFromRuntime();
        }
        catch (Exception ex) when (ex is LightingValidationException or InvalidOperationException or ArgumentException)
        {
            PresetStatusText.Text = ex.Message;
        }
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(IdleOffBox.Text.Trim(), out int idleMinutes) || idleMinutes < 0 || idleMinutes > 1440)
        {
            SettingsStatusText.Text = "Idle auto-off must be 0-1440 minutes.";
            return;
        }

        List<string> effects = new();
        if (BreatheCheck.IsChecked == true)
        {
            effects.Add(FirmwareModes.Breathe);
        }

        if (CycleCheck.IsChecked == true)
        {
            effects.Add(FirmwareModes.Cycle);
        }

        if (FlashCheck.IsChecked == true)
        {
            effects.Add(FirmwareModes.Flash);
        }

        var settings = new AppSettings
        {
            FirmwareEffects = effects,
            DllPath = DllPathBox.Text,
            StartAtLogin = StartAtLoginCheck.IsChecked == true,
            IdleOffMinutes = idleMinutes
        };

        try
        {
            _runtime.ApplySettings(settings);
            StartupManager.Apply(settings.StartAtLogin);
            LoadLightingControls(_runtime.Lighting);
            LoadSettingsControls(_runtime.Settings);
            SettingsStatusText.Text = "Settings saved.";
        }
        catch (Exception ex) when (ex is LightingValidationException or InvalidOperationException or ArgumentException)
        {
            SettingsStatusText.Text = ex.Message;
        }
    }

    private void UpdateStatus()
    {
        if (_allowClose || DiagnosticsText is null || FooterStatusText is null)
        {
            return;
        }

        bool healthy = _runtime.IsHealthy;
        string? error = _runtime.LastError;
        DiagnosticsText.Text =
            $"Controller: {(healthy ? "OK" : "not connected")}\n" +
            $"DLL: {_runtime.EffectiveDllPath}\n" +
            $"Last error: {error ?? "(none)"}\n" +
            $"Last native result: {_runtime.LastNativeResult}\n" +
            $"Presets file: {_runtime.Paths.PresetsPath}\n" +
            $"Settings file: {_runtime.Paths.SettingsPath}\n" +
            $"State file: {_runtime.Paths.StatePath}";
        FooterStatusText.Text = healthy ? "Controller: OK" : $"Controller: {error ?? "unavailable"}";
    }
}
