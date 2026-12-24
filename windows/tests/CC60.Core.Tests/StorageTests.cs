using System.Text.Json;
using CC60.Core.Lighting;
using CC60.Core.Storage;
using Xunit;

namespace CC60.Core.Tests;

public class StorageTests : IDisposable
{
    private readonly string _root;

    public StorageTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "cc60-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }

    [Fact]
    public void SharedJsonSchemaRoundTrips()
    {
        LightingSettings original = LightingSettings.Default;
        original.Effect = "sequence";
        original.Color = "ffb070";
        original.Brightness = 120;
        original.Speed = 75;
        original.Sequence = [new("ff0000", 300), new("0000ff", 700)];
        original.Smooth = false;

        string json = JsonSerializer.Serialize(original, new JsonSerializerOptions { WriteIndented = true });
        Assert.Contains("\"effect\": \"sequence\"", json);
        Assert.Contains("\"color\": \"ffb070\"", json);
        Assert.Contains("\"firmware\"", json);
        Assert.Contains("\"sequence\"", json);
        Assert.Contains("\"ff0000\"", json);

        LightingSettings? restored = JsonSerializer.Deserialize<LightingSettings>(json);
        Assert.NotNull(restored);
        Assert.Equal("sequence", restored!.Effect);
        Assert.Equal("ffb070", restored.Color);
        Assert.Equal(120, restored.Brightness);
        Assert.Equal(75, restored.Speed);
        Assert.Equal(2, restored.Sequence.Count);
        Assert.Equal(300, restored.Sequence[0].DurationMs);
        Assert.Equal("0000ff", restored.Sequence[1].Color);
        Assert.False(restored.Smooth);
    }

    [Fact]
    public void LinuxPresetFileLoadsAndInvalidEntriesAreSkipped()
    {
        string path = Path.Combine(_root, "presets.json");
        File.WriteAllText(path, """
        {
          "version": 1,
          "presets": [
            {
              "name": "  Warm desk  ",
              "lighting": {
                "effect": "static",
                "color": "#FFB070",
                "brightness": 180,
                "speed": 50,
                "firmware": "breathe",
                "sequence": [["ff0000", 600], ["0000ff", 600]],
                "smooth": true
              }
            },
            { "name": "Warm desk", "lighting": { "effect": "static" } },
            { "name": "Bad effect", "lighting": { "effect": "nope" } },
            { "name": "Bad sequence", "lighting": { "effect": "sequence", "sequence": [["ff0000", 100]] } }
          ]
        }
        """);

        List<Preset> presets = PresetStore.Load(path);
        Assert.Single(presets);
        Assert.Equal("Warm desk", presets[0].Name);
        Assert.Equal("ffb070", presets[0].Lighting.Color);
        Assert.Equal("static", presets[0].Lighting.Effect);
    }

    [Fact]
    public void PresetStoreMissingAndCorruptFilesReturnEmpty()
    {
        Assert.Empty(PresetStore.Load(Path.Combine(_root, "missing.json")));

        string corrupt = Path.Combine(_root, "corrupt.json");
        File.WriteAllText(corrupt, "{broken");
        Assert.Empty(PresetStore.Load(corrupt));
    }

    [Fact]
    public void PresetStoreSanitizesNamesAndLimitsCount()
    {
        var presets = new List<Preset>();
        for (int i = 0; i < 60; i++)
        {
            presets.Add(new Preset
            {
                Name = $"Preset {i:D2}",
                Lighting = LightingSettings.Default
            });
        }

        string path = Path.Combine(_root, "many.json");
        PresetStore.Save(path, presets);
        List<Preset> loaded = PresetStore.Load(path);

        Assert.Equal(PresetStore.MaxPresets, loaded.Count);
        Assert.All(loaded, preset => Assert.True(preset.Name.Length <= PresetStore.MaxNameLength));

        var longNames = new List<Preset>
        {
            new() { Name = "  " + new string('a', 45) + "  ", Lighting = LightingSettings.Default }
        };
        PresetStore.Save(path, longNames);
        List<Preset> truncated = PresetStore.Load(path);
        Assert.Single(truncated);
        Assert.Equal(PresetStore.MaxNameLength, truncated[0].Name.Length);
    }

    [Fact]
    public void StateStoreRoundTripsAndFallsBackOnInvalidData()
    {
        string path = Path.Combine(_root, "state.json");
        Assert.Equal("static", StateStore.LoadLighting(path).Effect);

        LightingSettings lighting = LightingSettings.Default;
        lighting.Effect = "breathing";
        lighting.Color = "00ff00";
        StateStore.SaveLighting(path, lighting);
        Assert.Equal(lighting.Color, StateStore.LoadLighting(path).Color);
        Assert.Equal("breathing", StateStore.LoadLighting(path).Effect);

        if (!OperatingSystem.IsWindows())
        {
            UnixFileMode mode = File.GetUnixFileMode(path);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, mode);
        }

        File.WriteAllText(path, "{broken");
        Assert.Equal("static", StateStore.LoadLighting(path).Effect);
    }

    [Fact]
    public void SettingsStoreFiltersUnsupportedFirmwareAndDefaultsOnErrors()
    {
        string path = Path.Combine(_root, "settings.json");
        File.WriteAllText(path, """
        {
          "firmware_effects": ["breathe", "cycle", "strobe", "bogus", "flash"],
          "dll_path": "  C:\\Custom\\InsydeDCHU.dll  ",
          "start_at_login": false,
          "idle_off_minutes": 15
        }
        """);

        AppSettings settings = SettingsStore.Load(path);
        Assert.Equal(["breathe", "cycle", "flash"], settings.FirmwareEffects);
        Assert.Equal(@"C:\Custom\InsydeDCHU.dll", settings.DllPath);
        Assert.False(settings.StartAtLogin);
        Assert.Equal(15, settings.IdleOffMinutes);

        File.WriteAllText(path, "{broken");
        AppSettings fallback = SettingsStore.Load(path);
        Assert.Equal(["breathe"], fallback.FirmwareEffects);
        Assert.True(fallback.StartAtLogin);
        Assert.Equal(0, fallback.IdleOffMinutes);
    }

    [Fact]
    public void AppPathsUseExpectedFileNamesAndOverrideDirectory()
    {
        string? old = Environment.GetEnvironmentVariable("CC60_DATA_DIR");
        try
        {
            string overrideDir = Path.Combine(_root, "override");
            Environment.SetEnvironmentVariable("CC60_DATA_DIR", overrideDir);
            AppPaths paths = AppPaths.ForCurrentUser();

            Assert.Equal(Path.Combine(overrideDir, "roaming"), paths.RoamingDirectory);
            Assert.Equal(Path.Combine(overrideDir, "local"), paths.LocalDirectory);
            Assert.Equal(Path.Combine(paths.RoamingDirectory, "presets.json"), paths.PresetsPath);
            Assert.Equal(Path.Combine(paths.RoamingDirectory, "settings.json"), paths.SettingsPath);
            Assert.Equal(Path.Combine(paths.LocalDirectory, "state.json"), paths.StatePath);
            Assert.Equal(Path.Combine(paths.LocalDirectory, "logs"), paths.LogsDirectory);
        }
        finally
        {
            Environment.SetEnvironmentVariable("CC60_DATA_DIR", old);
        }
    }
}
