using System.Globalization;

namespace CC60.Core.Lighting;

public readonly record struct RgbColor(byte R, byte G, byte B)
{
    public static RgbColor Black => new(0, 0, 0);
    public static RgbColor White => new(255, 255, 255);

    public static RgbColor FromHex(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new FormatException("colour must be RRGGBB");
        }

        string text = value.Trim();
        if (text.StartsWith('#'))
        {
            text = text[1..];
        }

        if (text.Length != 6 || !text.All(Uri.IsHexDigit))
        {
            throw new FormatException("colour must be RRGGBB");
        }

        return new RgbColor(
            byte.Parse(text.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(text.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(text.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    public string ToHex() => $"{R:x2}{G:x2}{B:x2}";

    public static RgbColor Mix(RgbColor first, RgbColor second, double amount)
    {
        amount = Math.Clamp(amount, 0.0, 1.0);
        return new RgbColor(
            MixChannel(first.R, second.R, amount),
            MixChannel(first.G, second.G, amount),
            MixChannel(first.B, second.B, amount));
    }

    private static byte MixChannel(byte first, byte second, double amount)
    {
        return RoundByte(first * (1.0 - amount) + second * amount);
    }

    public static byte RoundByte(double value)
    {
        return (byte)Math.Clamp((int)Math.Round(value, MidpointRounding.ToEven), 0, 255);
    }

    public (double H, double S, double V) ToHsv()
    {
        double r = R / 255.0;
        double g = G / 255.0;
        double b = B / 255.0;

        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;

        double hue = 0.0;
        if (delta > 0.0)
        {
            if (max == r)
            {
                hue = ((g - b) / delta) % 6.0;
            }
            else if (max == g)
            {
                hue = ((b - r) / delta) + 2.0;
            }
            else
            {
                hue = ((r - g) / delta) + 4.0;
            }

            hue /= 6.0;
            if (hue < 0.0)
            {
                hue += 1.0;
            }
        }

        double saturation = max == 0.0 ? 0.0 : delta / max;
        return (hue, saturation, max);
    }

    public static RgbColor FromHsv(double hue, double saturation = 1.0, double value = 1.0)
    {
        hue %= 1.0;
        if (hue < 0.0)
        {
            hue += 1.0;
        }

        saturation = Math.Clamp(saturation, 0.0, 1.0);
        value = Math.Clamp(value, 0.0, 1.0);

        double r;
        double g;
        double b;

        if (saturation == 0.0)
        {
            r = g = b = value;
        }
        else
        {
            double scaled = hue * 6.0;
            int sector = (int)Math.Floor(scaled);
            double fraction = scaled - sector;
            double p = value * (1.0 - saturation);
            double q = value * (1.0 - (saturation * fraction));
            double t = value * (1.0 - (saturation * (1.0 - fraction)));

            switch (sector % 6)
            {
                case 0:
                    r = value; g = t; b = p;
                    break;
                case 1:
                    r = q; g = value; b = p;
                    break;
                case 2:
                    r = p; g = value; b = t;
                    break;
                case 3:
                    r = p; g = q; b = value;
                    break;
                case 4:
                    r = t; g = p; b = value;
                    break;
                default:
                    r = value; g = p; b = q;
                    break;
            }
        }

        return new RgbColor(RoundByte(r * 255.0), RoundByte(g * 255.0), RoundByte(b * 255.0));
    }
}
