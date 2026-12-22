using Rect = GarlandForWindows.Native.Rect;

namespace GarlandForWindows;

internal enum FrameMode { Hidden, Restored, Fitted, Maximized }

// Clip and Buttons are local physical pixels. Moving the HWND alone does not invalidate the drawing.
internal readonly record struct FrameDrawing(FrameMode Mode, uint Dpi, Rect Clip, Rect Buttons,
    double InsetDip, double RadiusDip);
internal readonly record struct FrameLayout(string Reason, string? MonitorKey, Rect Bounds, FrameDrawing Drawing)
{
    internal FrameMode Mode => Drawing.Mode;
    internal static FrameLayout Hidden(string reason) => new(reason, null, default, default);
}

internal static class FrameLayoutPolicy
{
    private const int RestoredMargin = 12;
    private static bool Valid(Rect r) => r.Right > r.Left && r.Bottom > r.Top && r.Width > 0 && r.Height > 0;
    private static bool Contains(Rect outer, Rect inner, int tolerance = 0) =>
        (long)inner.Left >= (long)outer.Left - tolerance && (long)inner.Top >= (long)outer.Top - tolerance &&
        (long)inner.Right <= (long)outer.Right + tolerance && (long)inner.Bottom <= (long)outer.Bottom + tolerance;
    private static Rect Intersect(Rect a, Rect b) => new() {
        Left = Math.Max(a.Left, b.Left), Top = Math.Max(a.Top, b.Top),
        Right = Math.Min(a.Right, b.Right), Bottom = Math.Min(a.Bottom, b.Bottom)
    };
    private static Rect Local(Rect r, Rect origin) => new() {
        Left = r.Left - origin.Left, Top = r.Top - origin.Top,
        Right = r.Right - origin.Left, Bottom = r.Bottom - origin.Top
    };

    internal static FrameLayout Calculate(WindowSnapshot window, IReadOnlyList<MonitorSurface> screens,
        string? previous, IReadOnlySet<string> occupied, bool decorateMaximized = false)
    {
        var r = window.Bounds;
        if (!window.Eligible || window.Handle == 0 || window.ProcessId == 0 || window.Fullscreen ||
            window.BoundsSource != "DWM" || !Valid(r)) return FrameLayout.Hidden("unavailable target");
        if (MonitorSelection.ForWindow(r, screens, previous) is not { } screen ||
            !Valid(screen.Bounds) || !Valid(screen.Work) || !Contains(screen.Bounds, screen.Work) || screen.Dpi == 0)
            return FrameLayout.Hidden("unavailable screen");
        if (window.Maximized) {
            if (!decorateMaximized) return FrameLayout.Hidden("maximized disabled");
            if (!FullscreenPolicy.StandardMaximized(window.Style)) return FrameLayout.Hidden("ambiguous maximized style");
            if (!GeometryPolicy.CoversMonitor(r, screen.Work)) return FrameLayout.Hidden("maximized outside work tolerance");
        }

        bool spans = false;
        if (!Contains(screen.Bounds, r, 2)) {
            for (int i = 0; i < screens.Count; i++) {
                var other = screens[i];
                if (other.Key != screen.Key && Valid(Intersect(r, other.Bounds))) { spans = true; break; }
            }
        }
        int margin = VisibilityPolicy.DipToPixels(RestoredMargin, screen.Dpi);
        if (r.Left < int.MinValue + margin || r.Top < int.MinValue + margin ||
            r.Right > int.MaxValue - margin || r.Bottom > int.MaxValue - margin)
            return FrameLayout.Hidden("coordinate overflow");
        Rect expanded = new() { Left = r.Left - margin, Top = r.Top - margin,
            Right = r.Right + margin, Bottom = r.Bottom + margin };
        bool fitted = window.Maximized || (!spans && !Contains(screen.Work, expanded));
        var bounds = fitted ? r : expanded;
        // Never shrink the wire to the intersection. That would draw a new side at a desktop edge.
        var clip = fitted ? Intersect(r, screen.Work) : bounds;
        if (window.Maximized) {
            // Custom tabs and overlay scrollbars have no dependable Win32 bounds.
            // Leave their strips clear, including the glow.
            clip.Top = Math.Max(clip.Top, r.Top + VisibilityPolicy.DipToPixels(48, screen.Dpi));
            clip.Right = Math.Min(clip.Right, r.Right - VisibilityPolicy.DipToPixels(20, screen.Dpi));
            if (screen.FrameBottom is int bottom) clip.Bottom = Math.Min(clip.Bottom, bottom);
        }
        if (!Valid(bounds) || !Valid(clip)) return FrameLayout.Hidden("empty drawing");
        for (int i = 0; i < screens.Count; i++) {
            var m = screens[i];
            if (occupied.Contains(m.Key) && Valid(Intersect(clip, m.Bounds)))
                return FrameLayout.Hidden("fullscreen intersection");
        }

        var buttons = Intersect(window.CaptionButtons, r);
        if (!Valid(buttons)) {
            buttons = r;
            buttons.Left = r.Right - Math.Min(r.Width, VisibilityPolicy.DipToPixels(160, screen.Dpi));
            buttons.Bottom = r.Top + Math.Min(r.Height, VisibilityPolicy.DipToPixels(44, screen.Dpi));
        }
        double inset = fitted ? 4 : RestoredMargin;
        double side = Math.Min(bounds.Width, bounds.Height) * 96.0 / screen.Dpi - 2 * inset;
        if (side <= 0) return FrameLayout.Hidden("insufficient space");
        double radius = fitted || window.SquareCorners ? 0 : Math.Min(8, side / 2);
        return new(window.Maximized ? "maximized" : fitted ? "work edge" : spans ? "multiple screens" : "interior", screen.Key, bounds,
            new(window.Maximized ? FrameMode.Maximized : fitted ? FrameMode.Fitted : FrameMode.Restored, screen.Dpi, Local(clip, bounds),
                Local(buttons, bounds), inset, radius));
    }
}
