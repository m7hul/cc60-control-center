using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using CC60.Core.Hardware;
using CC60.Core.Lighting;
using CC60.Core.Storage;
using Microsoft.Win32;

namespace CC60.App.Services;

/// <summary>
/// Owns the hardware thread, current lighting state, presets and settings for
/// the lifetime of the application. All members are safe to call from the UI
/// thread; hardware access stays on the worker thread.
/// </summary>
public sealed class LightingRuntime : IDisposable
{
    private readonly AppPaths _paths;
    private readonly object _gate = new();
    private readonly AutoResetEvent _wake = new(false);

    private Thread? _worker;
    private volatile bool _stopRequested;
    private volatile bool _invalidateRequested;
    private volatile KeyboardDevice? _device;

    private AppSettings _settings;
    private LightingSettings _lighting;
    private List<Preset> _presets;
    private long _generation;
    private DateTimeOffset _effectStartUtc = DateTimeOffset.UtcNow;
    private bool _started;
    private bool _disposed;

    public AppPaths Paths => _paths;

    public bool IsHealthy => _device?.IsHealthy ?? false;
    public string? LastError => _device?.LastError;
    public int LastNativeResult => _device?.LastNativeResult ?? 0;
    public string EffectiveDllPath => _device?.DllPath ?? Settings.DllPath;

    public event Action? Changed;

    public LightingRuntime(AppPaths paths)
    {
        _paths = paths;
        _settings = SettingsStore.Load(paths.SettingsPath);
        _lighting = StateStore.LoadLighting(paths.StatePath);
        NormalizeLightingForSettings(_lighting, _settings);
        _presets = PresetStore.Load(paths.PresetsPath);
    }

    public AppSettings Settings
    {
        get
        {
            lock (_gate)
            {
                return _settings.Clone();
            }
        }
    }

    public LightingSettings Lighting
    {
        get
        {
            lock (_gate)
            {
                return _lighting.Clone();
            }
        }
    }

    public List<Preset> GetPresets()
    {
        lock (_gate)
        {
            return _presets.Select(ClonePreset).ToList();
        }
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_started || _disposed)
            {
                return;
            }

            _started = true;
        }

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        StartWorker();
        RaiseChanged();
    }

    public void SetLighting(LightingSettings lighting)
    {
        LightingSettings normalized = lighting.Normalize();

        lock (_gate)
        {
            if (normalized.Effect == LightingEffects.Temperature)
            {
                throw new LightingValidationException("temperature effect is not available on Windows");
            }

            if (normalized.Effect == LightingEffects.Firmware
                && (!_settings.FirmwareEffects.Contains(normalized.Firmware)
                    || !FirmwareEffectParser.TryParse(normalized.Firmware, out _)))
            {
                throw new LightingValidationException("that firmware effect is not enabled in settings");
            }

            try
            {
                StateStore.SaveLighting(_paths.StatePath, normalized);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException($"could not save lighting state: {ex.Message}", ex);
            }

            _lighting = normalized;
            _generation++;
            _effectStartUtc = DateTimeOffset.UtcNow;
        }

        _wake.Set();
        RaiseChanged();
    }

    public void ApplyPreset(int index)
    {
        LightingSettings lighting;
        lock (_gate)
        {
            if (index < 0 || index >= _presets.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            lighting = _presets[index].Lighting.Clone();
        }

        SetLighting(lighting);
    }

    public void SavePreset(string name)
    {
        string trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length > PresetStore.MaxNameLength)
        {
            trimmed = trimmed[..PresetStore.MaxNameLength].Trim();
        }

        if (trimmed.Length == 0)
        {
            throw new LightingValidationException("preset name is required");
        }

        LightingSettings current = Lighting;
        List<Preset> presets = GetPresets();
        int existing = presets.FindIndex(p => string.Equals(p.Name, trimmed, StringComparison.Ordinal));

        if (existing >= 0)
        {
            presets[existing] = new Preset { Name = trimmed, Lighting = current };
        }
        else
        {
            if (presets.Count >= PresetStore.MaxPresets)
            {
                throw new LightingValidationException($"you can save at most {PresetStore.MaxPresets} presets");
            }

            presets.Add(new Preset { Name = trimmed, Lighting = current });
        }

        try
        {
            PresetStore.Save(_paths.PresetsPath, presets);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"could not save presets: {ex.Message}", ex);
        }

        lock (_gate)
        {
            _presets = presets;
        }

        RaiseChanged();
    }

    public void DeletePreset(int index)
    {
        List<Preset> presets = GetPresets();
        if (index < 0 || index >= presets.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        presets.RemoveAt(index);

        try
        {
            PresetStore.Save(_paths.PresetsPath, presets);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"could not save presets: {ex.Message}", ex);
        }

        lock (_gate)
        {
            _presets = presets;
        }

        RaiseChanged();
    }

    public void ApplySettings(AppSettings settings)
    {
        AppSettings normalized = settings.Normalize();
        bool restart;

        lock (_gate)
        {
            restart = !string.Equals(_settings.DllPath, normalized.DllPath, StringComparison.OrdinalIgnoreCase);
            _settings = normalized;

            LightingSettings updated = _lighting.Clone();
            NormalizeLightingForSettings(updated, _settings);
            _lighting = updated;
            _generation++;
            _effectStartUtc = DateTimeOffset.UtcNow;

            try
            {
                SettingsStore.Save(_paths.SettingsPath, normalized);
                StateStore.SaveLighting(_paths.StatePath, updated);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException($"could not save settings: {ex.Message}", ex);
            }
        }

        if (restart && _started)
        {
            StopWorker();
            DisposeDevice();
            StartWorker();
        }

        _wake.Set();
        RaiseChanged();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (_started)
        {
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            StopWorker();
        }

        DisposeDevice();
        _wake.Dispose();
    }

    private void StartWorker()
    {
        _stopRequested = false;
        _worker = new Thread(WorkerLoop)
        {
            IsBackground = true,
            Name = "CC60 lighting"
        };
        _worker.Start();
    }

    private void StopWorker()
    {
        _stopRequested = true;
        _wake.Set();

        Thread? worker = _worker;
        if (worker is not null && worker != Thread.CurrentThread)
        {
            worker.Join(3000);
        }

        _worker = null;
        _stopRequested = false;
    }

    private void WorkerLoop()
    {
        LightingEffectEngine engine = new();
        long seenGeneration = -1;

        while (!_stopRequested)
        {
            AppSettings settings;
            LightingSettings lighting;
            long generation;
            DateTimeOffset start;

            lock (_gate)
            {
                settings = _settings.Clone();
                lighting = _lighting.Clone();
                generation = _generation;
                start = _effectStartUtc;
            }

            if (_stopRequested)
            {
                break;
            }

            if (generation != seenGeneration)
            {
                engine = new LightingEffectEngine();
                seenGeneration = generation;
            }

            if (_invalidateRequested)
            {
                _invalidateRequested = false;
                _device?.Invalidate();
            }

            EnsureDevice(settings);

            LightFrame? frame;
            double elapsed = (DateTimeOffset.UtcNow - start).TotalSeconds;

            if (settings.IdleOffMinutes > 0
                && IdleMonitor.GetIdleTime() >= TimeSpan.FromMinutes(settings.IdleOffMinutes))
            {
                frame = LightFrame.Off;
            }
            else
            {
                try
                {
                    frame = engine.Evaluate(lighting, elapsed);
                }
                catch (LightingValidationException)
                {
                    frame = LightFrame.Software(
                        RgbColor.FromHex(lighting.Color),
                        (byte)Math.Clamp(lighting.Brightness, 0, 255));
                }
            }

            if (frame.HasValue)
            {
                byte hardwareBrightness = (byte)Math.Clamp(lighting.Brightness, 0, 255);
                _device?.Apply(frame.Value, hardwareBrightness);
            }

            _wake.WaitOne(50);
        }
    }

    private void EnsureDevice(AppSettings settings)
    {
        if (_device is not null)
        {
            return;
        }

        KeyboardDevice device = new(settings.DllPath);
        device.HealthChanged += OnDeviceHealthChanged;
        _device = device;
    }

    private void DisposeDevice()
    {
        KeyboardDevice? device = _device;
        _device = null;
        if (device is not null)
        {
            device.HealthChanged -= OnDeviceHealthChanged;
            device.Dispose();
        }
    }

    private void OnDeviceHealthChanged(string? _)
    {
        RaiseChanged();
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            RequestInvalidate();
        }
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.SessionLogon)
        {
            RequestInvalidate();
        }
    }

    private void RequestInvalidate()
    {
        _invalidateRequested = true;
        _wake.Set();
    }

    private static void NormalizeLightingForSettings(LightingSettings lighting, AppSettings settings)
    {
        if (lighting.Effect == LightingEffects.Temperature)
        {
            lighting.Effect = LightingEffects.Static;
            return;
        }

        if (lighting.Effect != LightingEffects.Firmware)
        {
            return;
        }

        bool enabled = settings.FirmwareEffects.Contains(lighting.Firmware, StringComparer.OrdinalIgnoreCase);
        if (!enabled || !FirmwareEffectParser.TryParse(lighting.Firmware, out _))
        {
            lighting.Effect = LightingEffects.Static;
        }
    }

    private static Preset ClonePreset(Preset preset)
    {
        return new Preset
        {
            Name = preset.Name,
            Lighting = preset.Lighting.Clone()
        };
    }

    private void RaiseChanged()
    {
        Changed?.Invoke();
    }
}
