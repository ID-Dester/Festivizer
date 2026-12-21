namespace GarlandForWindows;

internal static class TaskbarPolicy
{
    internal static MonitorSurface Reserve(MonitorSurface screen, int? barTop, int? decorationTop)
    {
        int? limit = decorationTop is int y ? Math.Min(y, barTop ?? y) : barTop;
        return screen with { FrameBottom = limit };
    }

    internal enum Exposure { Unknown, Hidden, Transition, Open }

    // Hidden Windows 11 taskbars can retain full HWND bounds. Sample input
    // ownership below the decoration and above the edge activation strip.
    internal static Exposure Probe(Native.Rect rect, uint dpi, IntPtr bar, Func<int,int,IntPtr> rootAt)
    {
        int upper = rect.Top + VisibilityPolicy.DipToPixels(21, dpi);
        int lower = rect.Bottom - VisibilityPolicy.DipToPixels(6, dpi);
        if (bar == IntPtr.Zero || dpi == 0 || rect.Width < 8 || upper >= lower) return Exposure.Unknown;
        int hits = 0;
        for (int i = 1; i <= 3; i++) {
            int x = rect.Left + (int)((long)rect.Width * i / 4);
            var a = rootAt(x, upper);
            var b = rootAt(x, lower);
            if (a == IntPtr.Zero || b == IntPtr.Zero) return Exposure.Unknown;
            if ((a == bar) != (b == bar)) return Exposure.Transition;
            if (a == bar) hits++;
        }
        return hits switch { 0 => Exposure.Hidden, >= 2 => Exposure.Open, _ => Exposure.Transition };
    }

    internal static bool TryOverlay(Native.Rect actual, Native.Rect screen, uint dpi, out Native.Rect overlay, int? expectedHeight = null)
    {
        overlay = default;
        if (dpi == 0 || actual.Height < VisibilityPolicy.DipToPixels(10, dpi) || (expectedHeight.HasValue && (expectedHeight <= 0 || Math.Abs((long)actual.Height - expectedHeight.Value) > 2)) || Math.Abs((long)actual.Bottom - screen.Bottom) > 2 || Math.Abs((long)actual.Left - screen.Left) > 2 || Math.Abs((long)actual.Right - screen.Right) > 2 || actual.Top <= screen.Top) return false;
        overlay = new Native.Rect { Left = screen.Left, Right = screen.Right, Top = Math.Max(screen.Top, actual.Top - VisibilityPolicy.DipToPixels(16, dpi)), Bottom = Math.Min(screen.Bottom, actual.Top + VisibilityPolicy.DipToPixels(20, dpi)) };
        return overlay.Height > 0 && overlay.Width > 0;
    }
}
