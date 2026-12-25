namespace CC60.Core.Lighting;

public static class EffectRenderer
{
    private static readonly (double Temperature, RgbColor Color)[] TemperatureStops =
    [
        (30.0, RgbColor.FromHex("38bdf8")),
        (45.0, RgbColor.FromHex("22c55e")),
        (60.0, RgbColor.FromHex("eab308")),
        (75.0, RgbColor.FromHex("f97316")),
        (90.0, RgbColor.FromHex("ef4444"))
    ];

    public static double BreathingPeriod(int speed) => 5.0 - (0.04 * speed);

    public static double RainbowPeriod(int speed) => 20.0 - (0.17 * speed);

    public static double RandomInterval(int speed) => 4.0 - (0.03 * speed);

    public static RgbColor BreathingColor(RgbColor baseColor, double elapsed, int speed)
    {
        double factor = 0.5 + (0.5 * Math.Cos(2.0 * Math.PI * elapsed / BreathingPeriod(speed)));
        return RgbColor.Mix(RgbColor.Black, baseColor, factor);
    }

    public static RgbColor RainbowColor(RgbColor baseColor, double elapsed, int speed)
    {
        (double hue, _, _) = baseColor.ToHsv();
        return RgbColor.FromHsv(hue + (elapsed / RainbowPeriod(speed)));
    }

    public static RgbColor TemperatureColor(double temperature)
    {
        if (temperature <= TemperatureStops[0].Temperature)
        {
            return TemperatureStops[0].Color;
        }

        for (int i = 0; i < TemperatureStops.Length - 1; i++)
        {
            (double lowTemp, RgbColor lowColor) = TemperatureStops[i];
            (double highTemp, RgbColor highColor) = TemperatureStops[i + 1];
            if (temperature <= highTemp)
            {
                return RgbColor.Mix(lowColor, highColor, (temperature - lowTemp) / (highTemp - lowTemp));
            }
        }

        return TemperatureStops[^1].Color;
    }

    public static RgbColor SequenceAt(IReadOnlyList<SequenceStep> steps, bool smooth, double elapsed)
    {
        if (steps is null || steps.Count == 0)
        {
            throw new ArgumentException("sequence needs at least one step", nameof(steps));
        }

        int totalMs = 0;
        foreach (SequenceStep step in steps)
        {
            totalMs += step.DurationMs;
        }

        double position = ((elapsed * 1000.0) % totalMs + totalMs) % totalMs;
        double start = 0.0;
        int index = 0;

        for (int i = 0; i < steps.Count; i++)
        {
            if (position < start + steps[i].DurationMs)
            {
                index = i;
                break;
            }

            start += steps[i].DurationMs;
        }

        RgbColor current = RgbColor.FromHex(steps[index].Color);
        if (!smooth)
        {
            return current;
        }

        RgbColor previous = RgbColor.FromHex(steps[index > 0 ? index - 1 : steps.Count - 1].Color);
        double fraction = (position - start) / steps[index].DurationMs;
        return RgbColor.Mix(previous, current, fraction);
    }
}

/// <summary>
/// Pure lighting frame evaluator. Keep one instance per active lighting
/// configuration so the random effect can interpolate smoothly between picks.
/// </summary>
public sealed class LightingEffectEngine
{
    private readonly Random _random;
    private readonly List<RgbColor> _randomColors = [];
    private RgbColor? _randomBaseColor;

    public LightingEffectEngine(int? seed = null)
    {
        _random = seed.HasValue ? new Random(seed.Value) : new Random();
    }

    public LightFrame? Evaluate(LightingSettings settings, double elapsedSeconds, double? temperatureCelsius = null)
    {
        LightingSettings cfg = settings.Normalize();

        if (cfg.Effect == LightingEffects.Off)
        {
            return LightFrame.Off;
        }

        if (cfg.Brightness <= 0)
        {
            return LightFrame.Off;
        }

        RgbColor baseColor = RgbColor.FromHex(cfg.Color);
        byte brightness = (byte)cfg.Brightness;

        switch (cfg.Effect)
        {
            case LightingEffects.Static:
                return LightFrame.Software(baseColor, brightness);

            case LightingEffects.Breathing:
                return LightFrame.Software(
                    EffectRenderer.BreathingColor(baseColor, elapsedSeconds, cfg.Speed),
                    brightness);

            case LightingEffects.Rainbow:
                return LightFrame.Software(
                    EffectRenderer.RainbowColor(baseColor, elapsedSeconds, cfg.Speed),
                    brightness);

            case LightingEffects.Random:
                return LightFrame.Software(
                    RandomColor(baseColor, elapsedSeconds, cfg.Speed),
                    brightness);

            case LightingEffects.Sequence:
                return LightFrame.Software(
                    EffectRenderer.SequenceAt(cfg.Sequence, cfg.Smooth, elapsedSeconds),
                    brightness);

            case LightingEffects.Temperature:
                if (!temperatureCelsius.HasValue)
                {
                    return null;
                }

                return LightFrame.Software(
                    EffectRenderer.TemperatureColor(temperatureCelsius.Value),
                    brightness);

            case LightingEffects.Firmware:
                if (!FirmwareEffectParser.TryParse(cfg.Firmware, out FirmwareEffect effect))
                {
                    throw new LightingValidationException(
                        $"firmware effect '{cfg.Firmware}' is not supported by the Windows lighting app");
                }

                return LightFrame.Hardware(effect);

            default:
                throw new LightingValidationException($"unknown effect '{cfg.Effect}'");
        }
    }

    private RgbColor RandomColor(RgbColor baseColor, double elapsed, int speed)
    {
        double interval = EffectRenderer.RandomInterval(speed);
        if (_randomBaseColor != baseColor)
        {
            _randomBaseColor = baseColor;
            _randomColors.Clear();
            _randomColors.Add(baseColor);
        }

        if (_randomColors.Count == 0)
        {
            _randomColors.Add(baseColor);
        }

        int index = (int)(elapsed / interval);
        while (_randomColors.Count <= index + 1)
        {
            _randomColors.Add(RgbColor.FromHsv(_random.NextDouble()));
        }

        double fraction = (elapsed % interval) / interval;
        return RgbColor.Mix(_randomColors[index], _randomColors[index + 1], fraction);
    }
}
