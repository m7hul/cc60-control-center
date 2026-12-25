using System.Text.Json;
using System.Text.Json.Serialization;
using CC60.Core.Lighting;

namespace CC60.Core.Storage;

public sealed class SavedState
{
    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("lighting")]
    public LightingSettings Lighting { get; set; } = new();
}

public static class StateStore
{
    public static LightingSettings LoadLighting(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return LightingSettings.Default;
            }

            SavedState? state = JsonFile.Read<SavedState>(path);
            if (state?.Lighting is null)
            {
                return LightingSettings.Default;
            }

            return state.Lighting.Normalize();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or LightingValidationException)
        {
            return LightingSettings.Default;
        }
    }

    public static void SaveLighting(string path, LightingSettings lighting)
    {
        SavedState state = new()
        {
            Version = 1,
            Lighting = lighting.Normalize()
        };
        JsonFile.WriteAtomic(path, state);
    }
}
