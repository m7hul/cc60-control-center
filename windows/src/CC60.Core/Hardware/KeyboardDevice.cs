using System.Runtime.InteropServices;
using CC60.Core.Interop;
using CC60.Core.Lighting;

namespace CC60.Core.Hardware;

public enum ColorOrder
{
    GRB,
    RGB,
    RBG,
    GBR,
    BRG,
    BGR
}

/// <summary>
/// Translates light frames into the 4-byte DCHU keyboard packets, caches the
/// last hardware state to avoid redundant DLL calls, and backs off on errors.
/// Drive one instance from a single background thread.
/// </summary>
public sealed class KeyboardDevice : IDisposable
{
    private static readonly byte[] PacketOn = [0x00, 0x10, 0x00, 0x00];
    private static readonly byte[] PacketOff = [0x00, 0xA0, 0x00, 0x00];

    private readonly byte[] _buffer = new byte[4];
    private readonly Func<IDchuBackend>? _backendFactory;
    private IDchuBackend? _backend;
    private string? _dllPath;
    private long _nextLoadAttempt;
    private long _backoffUntil;
    private int _failures;
    private long _lastColorSend;

    private bool? _power;
    private RgbColor? _color;
    private byte? _brightness;
    private FirmwareEffect? _mode;

    public ColorOrder ColorOrder { get; set; } = ColorOrder.GRB;

    public string? LastError { get; private set; }
    public bool IsHealthy => _backend is not null && LastError is null;
    public int LastNativeResult { get; private set; }

    public string DllPath => _dllPath ?? InsydeDchu.DefaultDllPath;

    public event Action<string?>? HealthChanged;

    public KeyboardDevice(IDchuBackend backend)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _dllPath = backend.Description;
    }

    public KeyboardDevice(string? dllPath = null)
    {
        _dllPath = string.IsNullOrWhiteSpace(dllPath) ? InsydeDchu.DefaultDllPath : dllPath;
        _backendFactory = () => InsydeDchu.Load(_dllPath);
    }

    public void Invalidate()
    {
        _power = null;
        _color = null;
        _brightness = null;
        _mode = null;
    }

    public void ResetBackoff()
    {
        _backoffUntil = 0;
        _nextLoadAttempt = 0;
    }

    /// <summary>
    /// Applies one frame. <paramref name="hardwareBrightness"/> is used when
    /// a built-in firmware effect is active.
    /// </summary>
    public bool Apply(LightFrame frame, byte hardwareBrightness = 255)
    {
        long now = Environment.TickCount64;
        if (now < _backoffUntil)
        {
            return false;
        }

        if (!EnsureLoaded(now))
        {
            return false;
        }

        try
        {
            switch (frame.Kind)
            {
                case FrameKind.Off:
                    if (_power != false)
                    {
                        Send(PacketOff);
                        _power = false;
                        _mode = null;
                    }

                    break;

                case FrameKind.Software:
                {
                    EnsurePowerOn();

                    bool leavingHardware = _mode != FirmwareEffect.None;
                    if (leavingHardware || _brightness != 255)
                    {
                        SendBrightness(255);
                        _brightness = 255;
                    }

                    RgbColor scaled = Scale(frame.Color, frame.Brightness);
                    if (leavingHardware || ShouldSendColor(scaled, now))
                    {
                        SendColor(scaled);
                        _color = scaled;
                        _lastColorSend = now;
                        _mode = FirmwareEffect.None;
                    }

                    break;
                }

                case FrameKind.Hardware:
                    EnsurePowerOn();

                    if (_mode != frame.Firmware)
                    {
                        SendFirmware(frame.Firmware);
                        _mode = frame.Firmware;
                        _color = null;
                        _brightness = null;
                    }

                    if (_brightness != hardwareBrightness)
                    {
                        SendBrightness(hardwareBrightness);
                        _brightness = hardwareBrightness;
                    }

                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(frame));
            }

            if (_failures > 0 || LastError is not null)
            {
                _failures = 0;
                SetError(null);
            }

            return true;
        }
        catch (Exception ex) when (IsBackendFailure(ex))
        {
            _failures++;
            Invalidate();

            double delayMs = Math.Min(10_000, 250 * Math.Pow(2, Math.Min(_failures - 1, 6)));
            _backoffUntil = now + (long)delayMs;
            SetError($"{ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    public int SendRaw(byte b0, byte b1, byte b2, byte b3)
    {
        if (!EnsureLoaded(Environment.TickCount64))
        {
            throw new DchuException(LastError ?? "InsydeDCHU.dll is not loaded.");
        }

        _buffer[0] = b0;
        _buffer[1] = b1;
        _buffer[2] = b2;
        _buffer[3] = b3;
        Send(_buffer);
        Invalidate();
        return LastNativeResult;
    }

    private static RgbColor Scale(RgbColor color, byte brightness)
    {
        return brightness == 255
            ? color
            : new RgbColor(
                (byte)((color.R * brightness + 127) / 255),
                (byte)((color.G * brightness + 127) / 255),
                (byte)((color.B * brightness + 127) / 255));
    }

    private bool ShouldSendColor(RgbColor target, long now)
    {
        if (_color is not RgbColor last)
        {
            return true;
        }

        if (last == target)
        {
            return false;
        }

        int delta = Math.Max(
            Math.Abs(last.R - target.R),
            Math.Max(Math.Abs(last.G - target.G), Math.Abs(last.B - target.B)));

        if (delta >= 2)
        {
            return true;
        }

        bool reachesBlack = target == RgbColor.Black;
        return reachesBlack || (now - _lastColorSend) >= 120;
    }

    private void EnsurePowerOn()
    {
        if (_power == true)
        {
            return;
        }

        Send(PacketOn);
        _power = true;
    }

    private void SendColor(RgbColor color)
    {
        (_buffer[0], _buffer[1], _buffer[2]) = ColorOrder switch
        {
            ColorOrder.RGB => (color.R, color.G, color.B),
            ColorOrder.RBG => (color.R, color.B, color.G),
            ColorOrder.GBR => (color.G, color.B, color.R),
            ColorOrder.BRG => (color.B, color.R, color.G),
            ColorOrder.BGR => (color.B, color.G, color.R),
            _ => (color.G, color.R, color.B)
        };
        _buffer[3] = 0xF0;
        Send(_buffer);
    }

    private void SendBrightness(byte level)
    {
        _buffer[0] = level;
        _buffer[1] = 0;
        _buffer[2] = 0;
        _buffer[3] = 0xF4;
        Send(_buffer);
    }

    private void SendFirmware(FirmwareEffect effect)
    {
        _buffer[0] = 0;
        _buffer[1] = 0;
        _buffer[2] = 0;
        _buffer[3] = effect switch
        {
            FirmwareEffect.Breathe => 0x30,
            FirmwareEffect.Cycle => 0x90,
            FirmwareEffect.Flash => 0xA0,
            _ => throw new LightingValidationException($"firmware mode {effect} cannot be sent")
        };
        Send(_buffer);
    }

    private void Send(ReadOnlySpan<byte> packet)
    {
        const int Attempts = 3;
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                LastNativeResult = _backend!.SetData(InsydeDchu.KeyboardCommand, packet);
                return;
            }
            catch (Exception) when (attempt < Attempts)
            {
                Thread.Sleep(8 * attempt);
            }
        }
    }

    private bool EnsureLoaded(long now)
    {
        if (_backend is not null)
        {
            return true;
        }

        if (_backendFactory is null || now < _nextLoadAttempt)
        {
            return false;
        }

        try
        {
            _backend = _backendFactory();
            Invalidate();
            SetError(null);
            return true;
        }
        catch (Exception ex) when (ex is DchuException or BadImageFormatException or DllNotFoundException)
        {
            _nextLoadAttempt = now + 10_000;
            SetError(ex.Message);
            return false;
        }
    }

    private static bool IsBackendFailure(Exception ex)
    {
        return ex is ExternalException
            or InvalidOperationException
            or EntryPointNotFoundException
            or DllNotFoundException
            or BadImageFormatException
            or DchuException
            or ObjectDisposedException;
    }

    private void SetError(string? message)
    {
        if (message == LastError)
        {
            return;
        }

        LastError = message;
        HealthChanged?.Invoke(message);
    }

    public void Dispose()
    {
        _backend?.Dispose();
        _backend = null;
    }
}
