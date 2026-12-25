using CC60.Core.Lighting;
using Xunit;

namespace CC60.Core.Tests;

public class LightingTests
{
    [Fact]
    public void ColourRoundTripAndMix()
    {
        Assert.Equal("ff00aa", RgbColor.FromHex("#FF00aa").ToHex());
        Assert.Equal(new RgbColor(0x10, 0x20, 0x30), RgbColor.FromHex("102030"));
        Assert.Equal("808080", RgbColor.Mix(RgbColor.Black, RgbColor.White, 0.5).ToHex());
    }

    [Theory]
    [InlineData("")]
    [InlineData("fff")]
    [InlineData("gggggg")]
    [InlineData("#1234567")]
    public void ColourRejectsBadValues(string value)
    {
        Assert.Throws<FormatException>(() => RgbColor.FromHex(value));
    }

    [Fact]
    public void BreathingStaysBoundedAndDoesNotJump()
    {
        foreach (int speed in new[] { 1, 50, 100 })
        {
            RgbColor red = RgbColor.FromHex("ff0000");
            Assert.Equal("ff0000", EffectRenderer.BreathingColor(red, 0.0, speed).ToHex());
            double period = EffectRenderer.BreathingPeriod(speed);
            Assert.Equal("ff0000", EffectRenderer.BreathingColor(red, period, speed).ToHex());
            Assert.Equal("000000", EffectRenderer.BreathingColor(red, period / 2.0, speed).ToHex());
            Assert.True(period >= 1.0);
        }
    }

    [Fact]
    public void RainbowPeriodAndColour()
    {
        foreach (int speed in new[] { 1, 50, 100 })
        {
            Assert.True(EffectRenderer.RainbowPeriod(speed) >= 3.0);
        }

        Assert.Equal("ff0000", EffectRenderer.RainbowColor(RgbColor.FromHex("ff0000"), 0.0, 50).ToHex());
        string changed = EffectRenderer.RainbowColor(RgbColor.FromHex("ff0000"), 2.0, 50).ToHex();
        Assert.Matches("^[0-9a-f]{6}$", changed);
    }

    [Fact]
    public void TemperatureMapStopsAndInterpolation()
    {
        Assert.Equal("38bdf8", EffectRenderer.TemperatureColor(20).ToHex());
        Assert.Equal("38bdf8", EffectRenderer.TemperatureColor(30).ToHex());
        Assert.Equal("ef4444", EffectRenderer.TemperatureColor(95).ToHex());
        Assert.NotEqual("38bdf8", EffectRenderer.TemperatureColor(35).ToHex());
        Assert.Matches("^[0-9a-f]{6}$", EffectRenderer.TemperatureColor(67.5).ToHex());
    }

    [Fact]
    public void SequenceInterpolationAndLoop()
    {
        List<SequenceStep> steps = [new("ff0000", 600), new("0000ff", 600)];

        Assert.Equal("0000ff", EffectRenderer.SequenceAt(steps, true, 0.0).ToHex());
        Assert.Equal("800080", EffectRenderer.SequenceAt(steps, true, 0.3).ToHex());
        Assert.Equal("ff0000", EffectRenderer.SequenceAt(steps, true, 0.6).ToHex());
        Assert.Equal("800080", EffectRenderer.SequenceAt(steps, true, 0.9).ToHex());
        Assert.Equal("0000ff", EffectRenderer.SequenceAt(steps, true, 1.2).ToHex());

        Assert.Equal("ff0000", EffectRenderer.SequenceAt(steps, false, 0.0).ToHex());
        Assert.Equal("ff0000", EffectRenderer.SequenceAt(steps, false, 0.599).ToHex());
        Assert.Equal("0000ff", EffectRenderer.SequenceAt(steps, false, 0.6).ToHex());
    }

    [Fact]
    public void LightingSettingsDefaultsAndNormalization()
    {
        LightingSettings value = LightingSettings.Default.Normalize();

        Assert.Equal("static", value.Effect);
        Assert.Equal("ffffff", value.Color);
        Assert.Equal(180, value.Brightness);
        Assert.Equal(50, value.Speed);
        Assert.Equal("breathe", value.Firmware);
        Assert.Equal(2, value.Sequence.Count);
        Assert.True(value.Smooth);

        value.Color = "#ABCdef";
        value.Effect = " STATIC ";
        value.Sequence = [new SequenceStep("#FF0000", 200)];
        LightingSettings normalized = value.Normalize();
        Assert.Equal("abcdef", normalized.Color);
        Assert.Equal("static", normalized.Effect);
        Assert.Equal("ff0000", normalized.Sequence[0].Color);
    }

    [Fact]
    public void LightingSettingsValidationRejectsBadFields()
    {
        Assert.Throws<LightingValidationException>(() =>
        {
            LightingSettings value = LightingSettings.Default;
            value.Effect = "unknown";
            value.Normalize();
        });

        Assert.Throws<LightingValidationException>(() =>
        {
            LightingSettings value = LightingSettings.Default;
            value.Brightness = 256;
            value.Normalize();
        });

        Assert.Throws<LightingValidationException>(() =>
        {
            LightingSettings value = LightingSettings.Default;
            value.Speed = 0;
            value.Normalize();
        });

        Assert.Throws<LightingValidationException>(() =>
        {
            LightingSettings value = LightingSettings.Default;
            value.Sequence = [];
            value.Normalize();
        });

        Assert.Throws<LightingValidationException>(() =>
        {
            LightingSettings value = LightingSettings.Default;
            value.Sequence = [new SequenceStep("ff0000", 199)];
            value.Normalize();
        });

        Assert.Throws<LightingValidationException>(() =>
        {
            LightingSettings value = LightingSettings.Default;
            value.Sequence = Enumerable.Range(0, 17).Select(_ => new SequenceStep("ff0000", 600)).ToList();
            value.Normalize();
        });

        Assert.Throws<LightingValidationException>(() =>
        {
            LightingSettings value = LightingSettings.Default;
            value.Firmware = "bogus";
            value.Normalize();
        });
    }

    [Fact]
    public void EffectEngineProducesFrames()
    {
        var engine = new LightingEffectEngine(seed: 42);

        LightFrame? off = engine.Evaluate(LightingSettings.Default, 0.0);
        Assert.NotNull(off);
        Assert.Equal(FrameKind.Software, off.Value.Kind);
        Assert.Equal(new RgbColor(255, 255, 255), off.Value.Color);
        Assert.Equal(180, off.Value.Brightness);

        LightingSettings dark = LightingSettings.Default;
        dark.Brightness = 0;
        Assert.Equal(FrameKind.Off, engine.Evaluate(dark, 0.0)!.Value.Kind);

        LightingSettings firmware = LightingSettings.Default;
        firmware.Effect = LightingEffects.Firmware;
        firmware.Firmware = "breathe";
        LightFrame? hardware = engine.Evaluate(firmware, 0.0);
        Assert.NotNull(hardware);
        Assert.Equal(FrameKind.Hardware, hardware.Value.Kind);
        Assert.Equal(FirmwareEffect.Breathe, hardware.Value.Firmware);

        LightingSettings sequence = LightingSettings.Default;
        sequence.Effect = LightingEffects.Sequence;
        LightFrame? sequenceFrame = engine.Evaluate(sequence, 0.3);
        Assert.Equal("800080", sequenceFrame!.Value.Color.ToHex());

        LightingSettings temperature = LightingSettings.Default;
        temperature.Effect = LightingEffects.Temperature;
        Assert.Null(engine.Evaluate(temperature, 0.0));
        Assert.Equal("38bdf8", engine.Evaluate(temperature, 0.0, 30.0)!.Value.Color.ToHex());

        LightingSettings random = LightingSettings.Default;
        random.Effect = LightingEffects.Random;
        Assert.Equal("ffffff", engine.Evaluate(random, 0.0)!.Value.Color.ToHex());
        Assert.Matches("^[0-9a-f]{6}$", engine.Evaluate(random, 1.5)!.Value.Color.ToHex());
    }
}
