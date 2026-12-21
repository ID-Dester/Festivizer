using System.Runtime.InteropServices;

namespace GarlandForWindows;

internal static class FullscreenTracker
{
    // Conservative: unknown observations block all displays until the next snapshot.
    internal static HashSet<string> Occupied(IReadOnlyList<MonitorSurface> monitors)
    {
        var windows = new List<FullscreenPolicy.Window>();
        bool unknown = false;
        bool ok = Native.EnumWindows((h, _) => {
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
            if (Native.GetWindowThreadProcessId(h, out uint pid) == 0) { unknown = true; Diagnostics.Error("fullscreen-identity", $"Fullscreen observation unknown: identity hwnd=0x{h.ToInt64():X}"); return true; }
            if (pid == Environment.ProcessId || Native.ClassName(h) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW" or "XamlExplorerHostIslandWindow" or "NotifyIconOverflowWindow") return true;
            if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out int cloaked, sizeof(int)) != 0) { unknown = true; Diagnostics.Error("fullscreen-cloak", $"Fullscreen observation unknown: cloak hwnd=0x{h.ToInt64():X} pid={pid}"); return true; }
            if (cloaked != 0) return true;
            if (!Native.Bounds(h, out var bounds) || !Native.TryGetWindowLongPtr(h, Native.GWL_STYLE, out long style)) { unknown = true; Diagnostics.Error("fullscreen-bounds", $"Fullscreen observation unknown: bounds/style hwnd=0x{h.ToInt64():X} pid={pid}"); return true; }
            if (!Native.TryGetWindowLongPtr(h, Native.GWL_EXSTYLE, out long exStyle)) { unknown = true; Diagnostics.Error("fullscreen-exstyle", $"Fullscreen observation unknown: exstyle hwnd=0x{h.ToInt64():X} pid={pid}"); return true; }
            string windowClass = Native.ClassName(h);
            if (windowClass is "CodexComputerUseCursorOverlay" or "CEF-OSC-WIDGET") {
                try { using var process = System.Diagnostics.Process.GetProcessById(checked((int)pid)); if (FullscreenPolicy.IsKnownNonFullscreenOverlay(windowClass, process.ProcessName, exStyle)) return true; }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or OverflowException) { /* Unknown identity stays conservative. */ }
            }
            bool zoomed = Native.IsZoomed(h);
            string? processName = null; bool identityUnknown = false;
            if (!zoomed && style == 0x96CA0000L && monitors.Any(m => GeometryPolicy.CoversMonitor(bounds, m.Bounds))) {
                try { using var process = System.Diagnostics.Process.GetProcessById(checked((int)pid)); processName = process.ProcessName; }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or OverflowException) { identityUnknown = true; }
            }
            int regionType = Native.GetWindowRgnBox(h, out var regionBounds);
            windows.Add(new(bounds, style, zoomed, processName, identityUnknown, FullscreenPolicy.MayOcclude(exStyle, regionType)));
            foreach (var m in monitors) if (FullscreenPolicy.IsFullscreenOn(bounds, m.Bounds, style, zoomed, processName, identityUnknown, monitors.Count(x => FullscreenPolicy.Covers(bounds, x.Bounds)))) Diagnostics.State("fullscreen-" + m.Key + "-" + h.ToInt64().ToString("X"), $"Fullscreen candidate hwnd=0x{h.ToInt64():X} pid={pid} monitor={m.Key} class={Native.ClassName(h)} bounds={bounds.Left},{bounds.Top},{bounds.Right},{bounds.Bottom} style=0x{style:X} exstyle=0x{exStyle:X} zoomed={zoomed} identityUnknown={identityUnknown}");
            return true;
        }, IntPtr.Zero);
        return FullscreenPolicy.Occupied(monitors, windows, !ok || unknown);
    }
}
