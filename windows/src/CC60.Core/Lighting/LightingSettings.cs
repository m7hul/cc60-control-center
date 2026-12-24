using System.Text.Json.Serialization;

namespace CC60.Core.Lighting;

public sealed class LightingValidationException : Exception
{
    public LightingValidationException(string message) : base(message)
    {
    }
}

public static class LightingEffects
{
    public const string Static = "static";
    public const string Breathing = "breathing";
    public const string Rainbow = "rainbow";
    public const string Random = "random";
    public const string Temperature = "temperature";
    public const string Sequence = "sequence";
    public const string Firmware = "firmware";
    public const string Off = "off";

    public static IReadOnlyList<string> All { get; } =
    [
        Static, Breathing, Rainbow, Random, Temperature, Sequence, Firmware, Off
    ];
}

public static class FirmwareModes
{
    public const string Breathe = "breathe";
    public const string Cycle = "cycle";
    public const string Flash = "flash";

    public static IReadOnlyList<string> All { get; } =
    [
        "breathe", "cycle", "dance", "flash", "random", "tempo", "wave"
    ];

    /// <summary>Firmware commands verified for the NP50RNA keyboard in user mode.</summary>
    public static IReadOnlyList<string> WindowsSupported { get; } =
    [
        Breathe, Cycle, Flash
    ];
}

public sealed class LightingSettings
{
    [JsonPropertyName("effect")]
    public string Effect { get; set; } = LightingEffects.Static;

    [JsonPropertyName("color")]
    public string Color { get; set; } = "ffffff";

    [JsonPropertyName("brightness")]
    public int Brightness { get; set; } = 180;

    [JsonPropertyName("speed")]
    public int Speed { get; set; } = 50;

    [JsonPropertyName("firmware")]
    public string Firmware { get; set; } = FirmwareModes.Breathe;

    [JsonPropertyName("sequence")]
    [JsonConverter(typeof(SequenceStepListJsonConverter))]
    public List<SequenceStep> Sequence { get; set; } =
    [
        new("ff0000", 600),
        new("0000ff", 600)
    ];

    [JsonPropertyName("smooth")]
    public bool Smooth { get; set; } = true;

    public static LightingSettings Default => new();

    public LightingSettings Clone()
    {
        return new LightingSettings
        {
            Effect = Effect,
            Color = Color,
            Brightness = Brightness,
            Speed = Speed,
            Firmware = Firmware,
            Sequence = Sequence?.Select(step => step.Clone()).ToList() ?? [],
            Smooth = Smooth
        };
    }

    public LightingSettings Normalize()
    {
        string effect = NormalizeToken(Effect, "effect");
        if (!LightingEffects.All.Contains(effect))
        {
            throw new LightingValidationException("unknown effect");
        }

        string color = NormalizeColor(Color, "colour");

        if (Brightness < 0 || Brightness > 255)
        {
            throw new LightingValidationException("brightness must be 0-255");
        }

        if (Speed < 1 || Speed > 100)
        {
            throw new LightingValidationException("speed must be 1-100");
        }

        string firmware = NormalizeToken(Firmware, "firmware effect");
        if (!FirmwareModes.All.Contains(firmware))
        {
            throw new LightingValidationException("unknown firmware effect");
        }

        if (Sequence is null || Sequence.Count < 1 || Sequence.Count > 16)
        {
            throw new LightingValidationException("sequence needs 1-16 steps");
        }

        var steps = new List<SequenceStep>(Sequence.Count);
        foreach (SequenceStep? step in Sequence)
        {
            if (step is null)
            {
                throw new LightingValidationException("each step needs a colour and duration");
            }

            string stepColor = NormalizeColor(step.Color, "step colour");
            if (step.DurationMs < 200 || step.DurationMs > 10000)
            {
                throw new LightingValidationException("step duration must be 200-10000 ms");
            }

            steps.Add(new SequenceStep(stepColor, step.DurationMs));
        }

        return new LightingSettings
        {
            Effect = effect,
            Color = color,
            Brightness = Brightness,
            Speed = Speed,
            Firmware = firmware,
            Sequence = steps,
            Smooth = Smooth
        };
    }

    public static string NormalizeColor(string? value, string fieldName = "colour")
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new LightingValidationException($"{fieldName} must be RRGGBB");
        }

        string text = value.Trim().ToLowerInvariant();
        if (text.StartsWith('#'))
        {
            text = text[1..];
        }

        if (text.Length != 6 || !text.All(Uri.IsHexDigit))
        {
            throw new LightingValidationException($"{fieldName} must be RRGGBB");
        }

        return text;
    }

    private static string NormalizeToken(string? value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new LightingValidationException($"{fieldName} is required");
        }

        return value.Trim().ToLowerInvariant();
    }
}
