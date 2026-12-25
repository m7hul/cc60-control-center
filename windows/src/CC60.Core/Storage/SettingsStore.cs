using System.Text.Json;
using System.Text.Json.Serialization;
using CC60.Core.Interop;
using CC60.Core.Lighting;

namespace CC60.Core.Storage;

public sealed class AppSettings
{
    [JsonPropertyName("firmware_effects")]
    public List<string> FirmwareEffects { get; set; } = [FirmwareModes.Breathe];

    [JsonPropertyName("dll_path")]
    public string DllPath { get; set; } = InsydeDchu.DefaultDllPath;

    [JsonPropertyName("start_at_login")]
    public bool StartAtLogin { get; set; } = true;

    [JsonPropertyName("idle_off_minutes")]
    public int IdleOffMinutes { get; set; }

    public static AppSettings Default => new();

    public AppSettings Clone()
    {
        return new AppSettings
        {
            FirmwareEffects = FirmwareEffects is null ? null! : [.. FirmwareEffects],
            DllPath = DllPath,
            StartAtLogin = StartAtLogin,
            IdleOffMinutes = IdleOffMinutes
        };
    }

    public AppSettings Normalize()
    {
        if (IdleOffMinutes < 0 || IdleOffMinutes > 1440)
        {
            throw new LightingValidationException("idle_off_minutes must be 0-1440");
        }

        List<string> source = FirmwareEffects ?? [FirmwareModes.Breathe];
        var requested = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string? entry in source)
        {
            if (!string.IsNullOrWhiteSpace(entry))
            {
                requested.Add(entry.Trim());
            }
        }

        return new AppSettings
        {
            FirmwareEffects = FirmwareModes.WindowsSupported.Where(requested.Contains).ToList(),
            DllPath = string.IsNullOrWhiteSpace(DllPath) ? InsydeDchu.DefaultDllPath : DllPath.Trim(),
            StartAtLogin = StartAtLogin,
            IdleOffMinutes = IdleOffMinutes
        };
    }
}

public static class SettingsStore
{
    public static AppSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return AppSettings.Default;
            }

            AppSettings? settings = JsonFile.Read<AppSettings>(path);
            return settings?.Normalize() ?? AppSettings.Default;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or LightingValidationException)
        {
            return AppSettings.Default;
        }
    }

    public static void Save(string path, AppSettings settings)
    {
        JsonFile.WriteAtomic(path, settings.Normalize());
    }
}
