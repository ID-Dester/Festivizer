using System.Runtime.InteropServices;

namespace GarlandForWindows;

internal readonly record struct WindowSnapshot(IntPtr Handle, Native.Rect Bounds, bool Fullscreen, bool Eligible, uint ProcessId = 0,
    bool Maximized = false, string BoundsSource = "DWM", bool SquareCorners = false, Native.Rect CaptionButtons = default,
    long Style = 0);

internal static class WindowEligibilityPolicy
{
    internal static bool IsEligible(bool hasBounds, bool hasStyle, bool root, bool owned, long exStyle, int width, int height) =>
        hasBounds && hasStyle && root && !owned &&
        (exStyle & (Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST | Native.WS_EX_NOACTIVATE)) == 0 && width >= 150 && height >= 100;
}

internal static class WindowTracker
{
    internal static WindowSnapshot Read(IntPtr h) => Read(h, Environment.ProcessId);
    internal static WindowSnapshot Read(IntPtr h, int ownProcessId, bool logFacts = true)
    {
        if (h == IntPtr.Zero || !Native.IsWindow(h) || !Native.IsWindowVisible(h) || Native.IsIconic(h)) return new(h, default, false, false);
        uint thread = Native.GetWindowThreadProcessId(h, out uint pid);
        if (thread == 0) return new(h, default, true, false);
        if (pid == ownProcessId || IsShellSurface(Native.ClassName(h)) || !Native.IsWindowEnabled(h)) return new(h, default, false, false);
        int cloakedResult = Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out int cloaked, sizeof(int));
        if (cloakedResult != 0) { Diagnostics.Error("cloaked", $"DWM cloaked query failed: 0x{cloakedResult:X8}"); return new(h, default, true, false); }
        if (cloaked != 0) return new(h, default, false, false);
        bool hasBounds = Native.Bounds(h, out var bounds, out string boundsSource);
        var info = new Native.MonitorInfo { Size = Marshal.SizeOf<Native.MonitorInfo>() };
        bool hasMonitor = Native.GetMonitorInfo(Native.MonitorFromWindow(h, 2), ref info);
        bool hasNormalStyle = Native.TryGetWindowLongPtr(h, Native.GWL_STYLE, out long normalStyle);
        bool zoomed = Native.IsZoomed(h);
        string? processName = null; bool processIdentityUnknown = false;
        if (hasBounds && hasMonitor && hasNormalStyle && !zoomed && normalStyle == 0x96CA0000L && GeometryPolicy.CoversMonitor(bounds, info.Monitor)) {
            try { using var process = System.Diagnostics.Process.GetProcessById((int)pid); processName = process.ProcessName; }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { processIdentityUnknown = true; Diagnostics.Error("fullscreen-process", $"Fullscreen process identity unavailable pid={pid}: {Diagnostics.Describe(e)}"); }
        }
        bool cs2Fullscreen = GeometryPolicy.IsObservedCs2Fullscreen(bounds, info.Monitor, normalStyle, zoomed, processName);
        bool fullscreen = !hasBounds || !hasMonitor || !hasNormalStyle || processIdentityUnknown || GeometryPolicy.IsFullscreen(bounds, info.Monitor, normalStyle) || cs2Fullscreen;
        bool hasStyle = Native.TryGetWindowLongPtr(h, Native.GWL_EXSTYLE, out long style);
        bool eligible = WindowEligibilityPolicy.IsEligible(hasBounds, hasStyle, Native.GetAncestor(h, 2) == h,
            Native.GetWindow(h, 4) != IntPtr.Zero, style, bounds.Width, bounds.Height);
        if (logFacts) {
            static string Rect(Native.Rect r) => $"{r.Left},{r.Top},{r.Right},{r.Bottom}";
            Diagnostics.State("foreground-facts", $"ForegroundFacts hwnd=0x{h.ToInt64():X} pid={pid} thread={thread} boundsOk={hasBounds} boundsSource={boundsSource} bounds={Rect(bounds)} monitorOk={hasMonitor} monitor={Rect(info.Monitor)} work={Rect(info.Work)} primary={(info.Flags & 1) != 0} dpi={Native.GetDpiForWindow(h)} styleOk={hasNormalStyle} style=0x{normalStyle:X} exStyleOk={hasStyle} exStyle=0x{style:X} zoomed={zoomed} topmost={(style & Native.WS_EX_TOPMOST) != 0} cloakResult={cloakedResult} cloaked={cloaked} cs2Rule={cs2Fullscreen} fullscreen={fullscreen} eligible={eligible}");
        }
        bool square = Native.DwmGetWindowAttribute(h, Native.DWMWA_WINDOW_CORNER_PREFERENCE,
            out int preference, sizeof(int)) == 0 && preference == 1; // DWMWCP_DONOTROUND
        Native.Rect buttons = default;
        if (eligible && Native.DwmGetWindowAttribute(h, Native.DWMWA_CAPTION_BUTTON_BOUNDS,
            out Native.Rect relative, Marshal.SizeOf<Native.Rect>()) == 0 && relative.Width > 0 && relative.Height > 0 &&
            Native.GetWindowRect(h, out var outer)) {
            // DWM reports button coordinates relative to the outer window, including invisible borders.
            buttons = new() { Left = outer.Left + relative.Left, Right = outer.Left + relative.Right,
                Top = outer.Top + relative.Top, Bottom = outer.Top + relative.Bottom };
        }
        return new(h, bounds, fullscreen, eligible, pid, zoomed, boundsSource, square, buttons, normalStyle);
    }
    internal static bool IsShellSurface(string name) => name is "" or "#32770" or "#32768" or "MultitaskingViewFrame" or "XamlExplorerHostIslandWindow_Desktop" or "Windows.UI.Core.CoreWindow" or "SnapAssistFlyout" or "SnapBar" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Progman" or "WorkerW" or "XamlExplorerHostIslandWindow" or "NotifyIconOverflowWindow";
}
