using System;
using System.Runtime.InteropServices;

namespace CC60.App.Services;

internal static class IdleMonitor
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);

    public static TimeSpan GetIdleTime()
    {
        if (!OperatingSystem.IsWindows())
        {
            return TimeSpan.Zero;
        }

        LastInputInfo info = new()
        {
            Size = (uint)Marshal.SizeOf<LastInputInfo>()
        };

        if (!GetLastInputInfo(ref info))
        {
            return TimeSpan.Zero;
        }

        uint now = unchecked((uint)Environment.TickCount);
        uint elapsed = unchecked(now - info.Time);
        return TimeSpan.FromMilliseconds(elapsed);
    }
}
