namespace GarlandForWindows;

internal static class FullscreenPolicy
{
    internal static bool StandardMaximized(long style)
    {
        const long required = Native.WS_CAPTION | Native.WS_THICKFRAME;
        const long popupOrChild = 0xC0000000L;
        return (style & (required | popupOrChild)) == required;
    }

    // A custom window region can contain holes. Win32 returns zero both for no region and
    // on error, so the zero case cannot independently prove rectangular opacity.
    internal static bool MayOcclude(long exStyle, int regionType) =>
        (exStyle & (0x00080000L | Native.WS_EX_TRANSPARENT)) == 0 && regionType == 0;
    internal static bool IsKnownNonFullscreenOverlay(string windowClass, string? processName, long exStyle)
    {
        const long required = Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | 0x00080000L;
        if ((exStyle & required) != required) return false;
        return (windowClass == "CodexComputerUseCursorOverlay" && string.Equals(processName, "codex-computer-use", StringComparison.OrdinalIgnoreCase)) ||
            (windowClass == "CEF-OSC-WIDGET" && string.Equals(processName, "NVIDIA Overlay", StringComparison.OrdinalIgnoreCase));
    }
    internal readonly record struct Window(Native.Rect Bounds, long Style, bool Zoomed, string? ProcessName, bool IdentityUnknown, bool Opaque = true);

    // Windows are in top-to-bottom Z order. Unknown data cannot safely be localized.
    internal static HashSet<string> Occupied(IReadOnlyList<MonitorSurface> monitors, IEnumerable<Window> windows, bool unknown)
    {
        var blocked = new HashSet<string>(StringComparer.Ordinal);
        var uncovered = monitors.ToDictionary(m => m.Key, m => new List<Native.Rect> { m.Bounds }, StringComparer.Ordinal);
        foreach (var window in windows) {
            int fullyCovered = monitors.Count(m => Covers(window.Bounds, m.Bounds));
            foreach (var monitor in monitors) {
                if (uncovered[monitor.Key].Count == 0) continue;
                if (IsFullscreenOn(window.Bounds, monitor.Bounds, window.Style, window.Zoomed, window.ProcessName, window.IdentityUnknown, fullyCovered)) blocked.Add(monitor.Key);
                else if (window.Opaque && (window.Style & (Native.WS_CAPTION | Native.WS_THICKFRAME)) != 0) uncovered[monitor.Key] = Subtract(uncovered[monitor.Key], window.Bounds);
            }
        }
        if (unknown) foreach (var monitor in monitors) blocked.Add(monitor.Key);
        return blocked;
    }
    private static List<Native.Rect> Subtract(IEnumerable<Native.Rect> source, Native.Rect cover)
    {
        var result = new List<Native.Rect>();
        foreach (var r in source) {
            int left = Math.Max(r.Left, cover.Left), right = Math.Min(r.Right, cover.Right), top = Math.Max(r.Top, cover.Top), bottom = Math.Min(r.Bottom, cover.Bottom);
            if (left >= right || top >= bottom) { result.Add(r); continue; }
            void Add(int l, int t, int rr, int b) { if (l < rr && t < b) result.Add(new Native.Rect { Left = l, Top = t, Right = rr, Bottom = b }); }
            Add(r.Left, r.Top, r.Right, top); Add(r.Left, bottom, r.Right, r.Bottom);
            Add(r.Left, top, left, bottom); Add(right, top, r.Right, bottom);
            // Excessive fragmentation is treated conservatively as not fully covered.
            if (result.Count > 512) return source.ToList();
        }
        return result;
    }
    internal static bool IsFullscreenOn(Native.Rect bounds, Native.Rect monitor, long style, bool zoomed, string? processName, bool identityUnknown, int coveredMonitorCount)
    {
        if (GeometryPolicy.IsFullscreen(bounds, monitor, style)) return true;
        if (!zoomed && style == 0x96CA0000L && GeometryPolicy.CoversMonitor(bounds, monitor) && (identityUnknown || GeometryPolicy.IsObservedCs2Fullscreen(bounds, monitor, style, false, processName))) return true;
        return coveredMonitorCount > 1 && (style & (Native.WS_CAPTION | Native.WS_THICKFRAME)) == 0 && Covers(bounds, monitor);
    }
    internal static bool Covers(Native.Rect bounds, Native.Rect monitor) => bounds.Left <= (long)monitor.Left + 2 && bounds.Top <= (long)monitor.Top + 2 && bounds.Right >= (long)monitor.Right - 2 && bounds.Bottom >= (long)monitor.Bottom - 2;
}
