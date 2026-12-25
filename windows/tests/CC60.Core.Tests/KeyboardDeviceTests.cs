using CC60.Core.Hardware;
using CC60.Core.Interop;
using CC60.Core.Lighting;
using Xunit;

namespace CC60.Core.Tests;

public class KeyboardDeviceTests
{
    private sealed class RecordingBackend : IDchuBackend
    {
        private readonly List<byte[]> _packets = [];

        public List<byte[]> Packets => _packets;
        public string Description => "recording";
        public Exception? ThrowOnSend { get; set; }
        public bool Disposed { get; private set; }

        public int SetData(int command, ReadOnlySpan<byte> data)
        {
            Assert.Equal(InsydeDchu.KeyboardCommand, command);
            if (ThrowOnSend is not null)
            {
                throw ThrowOnSend;
            }

            _packets.Add(data.ToArray());
            return 0;
        }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    [Fact]
    public void StaticColorUsesGrbOrderAndExpectedPackets()
    {
        var backend = new RecordingBackend();
        using var device = new KeyboardDevice(backend);

        bool ok = device.Apply(LightFrame.Software(new RgbColor(0x12, 0x34, 0x56), 255));

        Assert.True(ok);
        Assert.Equal(
            [
                new byte[] { 0x00, 0x10, 0x00, 0x00 },
                new byte[] { 0xFF, 0x00, 0x00, 0xF4 },
                new byte[] { 0x34, 0x12, 0x56, 0xF0 }
            ],
            backend.Packets);
        Assert.True(device.IsHealthy);
        Assert.Null(device.LastError);
    }

    [Fact]
    public void BrightnessIsFoldedIntoColor()
    {
        var backend = new RecordingBackend();
        using var device = new KeyboardDevice(backend);

        Assert.True(device.Apply(LightFrame.Software(RgbColor.FromHex("ff0000"), 128)));

        Assert.Equal(new byte[] { 0x00, 0x10, 0x00, 0x00 }, backend.Packets[0]);
        Assert.Equal(new byte[] { 0xFF, 0x00, 0x00, 0xF4 }, backend.Packets[1]);
        Assert.Equal(new byte[] { 0x00, 0x80, 0x00, 0xF0 }, backend.Packets[2]);
    }

    [Fact]
    public void OffIsSentOnceAndSoftwareTurnsPowerBackOn()
    {
        var backend = new RecordingBackend();
        using var device = new KeyboardDevice(backend);

        Assert.True(device.Apply(LightFrame.Off));
        Assert.True(device.Apply(LightFrame.Off));
        Assert.Single(backend.Packets);
        Assert.Equal(new byte[] { 0x00, 0xA0, 0x00, 0x00 }, backend.Packets[0]);

        Assert.True(device.Apply(LightFrame.Software(RgbColor.FromHex("ff0000"), 255)));
        Assert.Contains(backend.Packets, packet => packet.SequenceEqual(new byte[] { 0x00, 0x10, 0x00, 0x00 }));
        Assert.Contains(backend.Packets, packet => packet.SequenceEqual(new byte[] { 0x00, 0xFF, 0x00, 0xF0 }));
    }

    [Fact]
    public void DuplicateStaticColorIsSkipped()
    {
        var backend = new RecordingBackend();
        using var device = new KeyboardDevice(backend);
        LightFrame frame = LightFrame.Software(RgbColor.FromHex("ff0000"), 255);

        Assert.True(device.Apply(frame));
        int count = backend.Packets.Count;
        Assert.True(device.Apply(frame));
        Assert.Equal(count, backend.Packets.Count);
    }

    [Fact]
    public void HardwareFirmwareSendsEffectAndBrightnessOnlyWhenChanged()
    {
        var backend = new RecordingBackend();
        using var device = new KeyboardDevice(backend);

        Assert.True(device.Apply(LightFrame.Hardware(FirmwareEffect.Breathe), 180));
        Assert.Equal(
            [
                new byte[] { 0x00, 0x10, 0x00, 0x00 },
                new byte[] { 0x00, 0x00, 0x00, 0x30 },
                new byte[] { 0xB4, 0x00, 0x00, 0xF4 }
            ],
            backend.Packets);

        backend.Packets.Clear();
        Assert.True(device.Apply(LightFrame.Hardware(FirmwareEffect.Breathe), 180));
        Assert.Empty(backend.Packets);

        Assert.True(device.Apply(LightFrame.Hardware(FirmwareEffect.Cycle), 180));
        Assert.Equal(
            [
                new byte[] { 0x00, 0x00, 0x00, 0x90 },
                new byte[] { 0xB4, 0x00, 0x00, 0xF4 }
            ],
            backend.Packets);

        backend.Packets.Clear();
        Assert.True(device.Apply(LightFrame.Hardware(FirmwareEffect.Flash), 255));
        Assert.Equal(
            [
                new byte[] { 0x00, 0x00, 0x00, 0xA0 },
                new byte[] { 0xFF, 0x00, 0x00, 0xF4 }
            ],
            backend.Packets);
    }

    [Fact]
    public void BackendFailureSetsErrorAndBackoffCanBeReset()
    {
        var backend = new RecordingBackend { ThrowOnSend = new InvalidOperationException("controller busy") };
        using var device = new KeyboardDevice(backend);

        Assert.False(device.Apply(LightFrame.Off));
        Assert.False(device.IsHealthy);
        Assert.Contains("InvalidOperationException", device.LastError);
        Assert.Contains("controller busy", device.LastError);

        backend.ThrowOnSend = null;
        Assert.False(device.Apply(LightFrame.Off));

        device.ResetBackoff();
        Assert.True(device.Apply(LightFrame.Off));
        Assert.True(device.IsHealthy);
        Assert.Null(device.LastError);
    }

    [Fact]
    public void MissingDllFailsCleanly()
    {
        using var device = new KeyboardDevice(Path.Combine(Path.GetTempPath(), "does-not-exist", "InsydeDCHU.dll"));

        Assert.False(device.Apply(LightFrame.Off));
        Assert.False(device.IsHealthy);
        Assert.Contains("InsydeDCHU.dll was not found", device.LastError);
    }

    [Fact]
    public void DisposeDisposesBackend()
    {
        var backend = new RecordingBackend();
        var device = new KeyboardDevice(backend);

        device.Dispose();

        Assert.True(backend.Disposed);
    }
}
