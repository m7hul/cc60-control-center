namespace CC60.Core.Lighting;

public enum FrameKind
{
    Off,
    Software,
    Hardware
}

public enum FirmwareEffect
{
    None,
    Breathe,
    Cycle,
    Flash
}

public static class FirmwareEffectParser
{
    public static bool TryParse(string? name, out FirmwareEffect effect)
    {
        switch (name?.Trim().ToLowerInvariant())
        {
            case FirmwareModes.Breathe:
                effect = FirmwareEffect.Breathe;
                return true;
            case FirmwareModes.Cycle:
                effect = FirmwareEffect.Cycle;
                return true;
            case FirmwareModes.Flash:
                effect = FirmwareEffect.Flash;
                return true;
            default:
                effect = FirmwareEffect.None;
                return false;
        }
    }

    public static string ToName(FirmwareEffect effect)
    {
        return effect switch
        {
            FirmwareEffect.Breathe => FirmwareModes.Breathe,
            FirmwareEffect.Cycle => FirmwareModes.Cycle,
            FirmwareEffect.Flash => FirmwareModes.Flash,
            _ => string.Empty
        };
    }
}

public readonly record struct LightFrame(FrameKind Kind, RgbColor Color, byte Brightness, FirmwareEffect Firmware)
{
    public static LightFrame Off => new(FrameKind.Off, RgbColor.Black, 0, FirmwareEffect.None);

    public static LightFrame Software(RgbColor color, byte brightness)
    {
        return new LightFrame(FrameKind.Software, color, brightness, FirmwareEffect.None);
    }

    public static LightFrame Hardware(FirmwareEffect effect)
    {
        return new LightFrame(FrameKind.Hardware, RgbColor.Black, 255, effect);
    }
}
