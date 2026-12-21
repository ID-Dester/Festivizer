using System.Runtime.InteropServices;

namespace GarlandForWindows;

internal static class MonitorProvider
{
    internal static IReadOnlyList<MonitorSurface> Read()
    {
        var result = new List<MonitorSurface>();
        bool ok = Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr handle, IntPtr dc, ref Native.Rect rect, IntPtr data) => {
            var info = new Native.MonitorInfo { Size = Marshal.SizeOf<Native.MonitorInfo>() };
            if (!Native.GetMonitorInfo(handle, ref info)) return false;
            if (Native.GetDpiForMonitor(handle, 0, out uint dpi, out _) != 0 || dpi == 0) return false;
            var surface = new MonitorSurface(handle.ToInt64().ToString("X"), info.Monitor, dpi, (info.Flags & 1) != 0, info.Work);
            int duplicate = result.FindIndex(m => SameBounds(m.Bounds, info.Monitor));
            if (duplicate < 0) result.Add(surface);
            else if (surface.Primary) result[duplicate] = surface;
            return true;
        }, IntPtr.Zero);
        if (!ok || result.Count == 0) throw new InvalidOperationException("Monitor snapshot unavailable.");
        return result;
    }
    private static bool SameBounds(Native.Rect a, Native.Rect b) => a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;
}
