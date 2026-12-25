using System.Runtime.InteropServices;

namespace CC60.Core.Interop;

public interface IDchuBackend : IDisposable
{
    string Description { get; }
    int SetData(int command, ReadOnlySpan<byte> data);
}

public sealed class DchuException : Exception
{
    public DchuException(string message) : base(message)
    {
    }

    public DchuException(string message, Exception innerException) : base(message, innerException)
    {
    }
}

/// <summary>
/// Thin binding over Clevo's InsydeDCHU.dll, which forwards commands to the
/// embedded controller through the vendor AcpiBridge driver.
/// </summary>
public sealed unsafe class InsydeDchu : IDchuBackend
{
    public const string DefaultDllPath = @"C:\Program Files (x86)\ControlCenter\InsydeDCHU.dll";
    public const int KeyboardCommand = 0x67;

    private readonly nint _module;
    private readonly delegate* unmanaged[Cdecl]<int, byte*, int, int> _setData;

    public string Path { get; }
    public string Description => Path;

    private InsydeDchu(string path, nint module, delegate* unmanaged[Cdecl]<int, byte*, int, int> setData)
    {
        Path = path;
        _module = module;
        _setData = setData;
    }

    public static InsydeDchu Load(string? path = null)
    {
        path ??= DefaultDllPath;

        if (!Environment.Is64BitProcess)
        {
            throw new DchuException("CC60 must run as a 64-bit process because InsydeDCHU.dll is an x64 image.");
        }

        if (!File.Exists(path))
        {
            throw new DchuException(
                $"InsydeDCHU.dll was not found at '{path}'. Install the Acer/Clevo Control Center or DCHU driver package first.");
        }

        nint module;
        try
        {
            module = NativeLibrary.Load(path);
        }
        catch (BadImageFormatException ex)
        {
            throw new DchuException("InsydeDCHU.dll could not be loaded because of an architecture mismatch.", ex);
        }
        catch (DllNotFoundException ex)
        {
            throw new DchuException($"InsydeDCHU.dll or one of its dependencies failed to load: {ex.Message}", ex);
        }

        if (!NativeLibrary.TryGetExport(module, "SetDCHU_Data", out nint function))
        {
            NativeLibrary.Free(module);
            throw new DchuException("InsydeDCHU.dll does not export SetDCHU_Data.");
        }

        return new InsydeDchu(
            path,
            module,
            (delegate* unmanaged[Cdecl]<int, byte*, int, int>)function);
    }

    public int SetData(int command, ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            throw new ArgumentException("DCHU packet must not be empty.", nameof(data));
        }

        fixed (byte* pointer = data)
        {
            return _setData(command, pointer, data.Length);
        }
    }

    public void Dispose()
    {
        if (_module != 0)
        {
            NativeLibrary.Free(_module);
        }
    }
}
