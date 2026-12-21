namespace GarlandForWindows;

// Only an already validated frame may use the short-lived desktop snapshot.
internal sealed class FrameMotion(WindowSnapshot initial, IReadOnlyList<MonitorSurface> screens,
    HashSet<string> occupied, long sampledAt)
{
    private WindowSnapshot last = initial;
    internal uint Pid => last.ProcessId;
    internal bool Matches(IntPtr hwnd, long now) => hwnd == last.Handle && now - sampledAt is >= 0 and < 100;

    internal void Follow(FrameOverlayController frame, Settings settings, WindowSnapshot window,
        MenuSnapshot menu, bool trayOpen, ref string? previous)
    {
        if (!frame.IsVisible) return;
        if (window.Handle != last.Handle || window.ProcessId != Pid) {
            frame.Clear("motion target changed");
            return;
        }
        if (window.Maximized != last.Maximized || window.Fullscreen != last.Fullscreen ||
            (window.Maximized && window != last)) {
            frame.Clear("motion state changed");
            frame.RequestRecheck();
            return;
        }
        VisibilityPolicy.ApplyFrame(frame, settings, window, menu, trayOpen, screens, occupied,
            ref previous, excluded: false, verifyOrder: false, stationary: last == window);
        last = window;
    }
}

internal static class VisibilityPolicy
{
    internal static bool ClosedFor(MenuSnapshot menu, WindowSnapshot window) =>
        menu.State == MenuState.Closed && menu.Context.Foreground == window.Handle && menu.Context.ProcessId == window.ProcessId;

    internal static void ApplyFrame(FrameOverlayController frame, Settings settings, WindowSnapshot window,
        MenuSnapshot menu, bool trayOpen, IReadOnlyList<MonitorSurface> screens, IReadOnlySet<string> occupied,
        ref string? previous, bool excluded, bool verifyOrder, bool stationary = false)
    {
        if (excluded || !MayUpdateFrame(settings, window.Eligible, window.Fullscreen,
            ClosedFor(menu, window) ? MenuState.Closed : MenuState.Unknown, trayOpen)) {
            frame.Clear(excluded ? "excluded" : window.Fullscreen ? "fullscreen" :
                trayOpen || !ClosedFor(menu, window) ? "menu or unknown context" : "disabled or ineligible");
            return;
        }
        var layout = FrameLayoutPolicy.Calculate(window, screens, previous, occupied, settings.DecorateMaximizedWindows);
        if (layout.Mode == FrameMode.Hidden) { frame.Clear(layout.Reason); return; }
        previous = layout.MonitorKey;
        if (!stationary) frame.Update(window, layout, verifyOrder);
    }

    internal static bool Taskbar(Settings s, bool visible, bool fullscreen, bool healthy) => s.GarlandsEnabled && s.TaskbarEnabled && visible && !fullscreen && healthy;
    internal static bool Frame(Settings s, bool eligible, bool fullscreen, bool healthy) => s.GarlandsEnabled && s.WindowFrameEnabled && eligible && !fullscreen && healthy;
    // Health is checked by FrameOverlayController after this precondition permits an update.
    internal static bool MayUpdateFrame(Settings s, bool eligible, bool fullscreen, MenuState menu, bool trayOpen) =>
        s.GarlandsEnabled && s.WindowFrameEnabled && eligible && !fullscreen && menu == MenuState.Closed && !trayOpen;
    internal static int DipToPixels(int dip, uint dpi) => (int)Math.Ceiling((double)dip * (dpi == 0 ? 96 : dpi) / 96.0);
}
