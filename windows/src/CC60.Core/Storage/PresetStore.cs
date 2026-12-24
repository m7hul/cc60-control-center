using System.Text.Json;
using System.Text.Json.Serialization;
using CC60.Core.Lighting;

namespace CC60.Core.Storage;

public sealed class Preset
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("lighting")]
    public LightingSettings Lighting { get; set; } = new();
}

public sealed class PresetFile
{
    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("presets")]
    public List<Preset> Presets { get; set; } = [];
}

public static class PresetStore
{
    public const int MaxPresets = 50;
    public const int MaxNameLength = 40;

    public static List<Preset> Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return [];
            }

            PresetFile? file = JsonFile.Read<PresetFile>(path);
            return file?.Presets is null ? [] : Sanitize(file.Presets);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    public static void Save(string path, IEnumerable<Preset> presets)
    {
        PresetFile file = new()
        {
            Version = 1,
            Presets = Sanitize(presets)
        };
        JsonFile.WriteAtomic(path, file);
    }

    public static List<Preset> Sanitize(IEnumerable<Preset> presets)
    {
        var result = new List<Preset>();
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (Preset? preset in presets)
        {
            if (preset is null || preset.Lighting is null)
            {
                continue;
            }

            string name = (preset.Name ?? string.Empty).Trim();
            if (name.Length > MaxNameLength)
            {
                name = name[..MaxNameLength].Trim();
            }

            if (name.Length == 0 || names.Contains(name))
            {
                continue;
            }

            LightingSettings lighting;
            try
            {
                lighting = preset.Lighting.Normalize();
            }
            catch (LightingValidationException)
            {
                continue;
            }

            result.Add(new Preset { Name = name, Lighting = lighting });
            names.Add(name);

            if (result.Count >= MaxPresets)
            {
                break;
            }
        }

        return result;
    }
}
