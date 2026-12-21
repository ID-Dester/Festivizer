using System.Windows.Threading;
namespace GarlandForWindows;

internal sealed class WpfFrameSurface : IFrameSurface
{
    private readonly GarlandOverlay overlay;
    internal WpfFrameSurface(IntPtr owner) { overlay = new GarlandOverlay(true, owner); overlay.OverlayDpiChanged += () => DpiChanged?.Invoke(); }
    public IntPtr Handle => overlay.Handle;
    public bool IsVisible => overlay.IsVisible;
    public bool HasLiveHandle => overlay.HasLiveHandle;
    public event Action? DpiChanged;
    public void Configure(Settings settings) => overlay.Configure(settings);
    public void Animate(double phase) => overlay.Animate(phase);
    public void Place(FrameLayout layout, bool preserveZOrder) => overlay.PlaceFrame(layout, preserveZOrder);
    public void Hide() => overlay.Hide();
    public void Close() => overlay.Close();
}

internal sealed class WpfFrameEnvironment(Dispatcher dispatcher) : IFrameEnvironment
{
    public DateTime UtcNow => DateTime.UtcNow;
    public bool StillCurrent(WindowSnapshot snapshot, bool checkObstacles)
    {
        var hwnd = snapshot.Handle;
        uint pid = snapshot.ProcessId;
        if (hwnd == IntPtr.Zero || pid == 0 || !Native.IsWindow(hwnd) || !Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd) || Native.IsZoomed(hwnd) != snapshot.Maximized || Native.GetForegroundWindow() != hwnd || Native.GetWindowThreadProcessId(hwnd, out uint currentPid) == 0 || currentPid != pid) return false;
        if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_CLOAKED, out int cloaked, sizeof(int)) != 0 || cloaked != 0) return false;
        if (!Native.IsWindowEnabled(hwnd) || Native.GetAncestor(hwnd, 2) != hwnd || Native.GetWindow(hwnd, Native.GW_OWNER) != IntPtr.Zero)
            return false;
        if (snapshot.Maximized && (!Native.TryGetWindowLongPtr(hwnd, Native.GWL_STYLE, out long current) ||
            !FullscreenPolicy.StandardMaximized(current) || !Native.Bounds(hwnd, out var rect, out var source) ||
            source != "DWM" || !rect.Equals(snapshot.Bounds))) return false;
        if (checkObstacles && (!VisibilityPolicy.ClosedFor(new MenuStateTracker(new MenuNative()).Read(), snapshot) ||
            HasObstruction(hwnd, snapshot.Bounds))) return false;
        return Native.TryGetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, out long style) && (style & (Native.WS_EX_TOPMOST | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW)) == 0;
    }
    private static bool HasObstruction(IntPtr owner, Native.Rect bounds)
    {
        // Only inspect windows above this owner. Never reorder a dialog to make room.
        var h = owner;
        for (int i = 0; i < 4096; i++) {
            h = Native.GetWindow(h, Native.GW_HWNDPREV);
            if (h == IntPtr.Zero) return false;
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) continue;
            if (Native.GetWindowThreadProcessId(h, out uint pid) == 0) return true;
            if (pid == Environment.ProcessId) continue;
            bool owned = Native.GetAncestor(h, 3) == owner; // GA_ROOTOWNER
            if (!owned && Native.ClassName(h) is not ("#32768" or "MultitaskingViewFrame" or
                "XamlExplorerHostIslandWindow" or "SnapBar" or "SnapAssistFlyout")) continue;
            if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out int cloaked, sizeof(int)) != 0) return true;
            if (cloaked != 0) continue;
            if (!Native.GetWindowRect(h, out var r) || (r.Left < bounds.Right && r.Right > bounds.Left &&
                r.Top < bounds.Bottom && r.Bottom > bounds.Top)) return true;
        }
        return true;
    }
    public IFrameSurface Create(IntPtr owner) => new WpfFrameSurface(owner);
    public bool IsSafeAndOwned(IntPtr frame, IntPtr owner)
    {
        const long required = Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
        return Native.GetWindowThreadProcessId(frame, out uint pid) != 0 && pid == Environment.ProcessId && Native.IsWindow(frame) && Native.IsWindowVisible(frame) && Native.IsWindow(owner) && Native.GetWindow(frame, Native.GW_OWNER) == owner &&
            Native.TryGetWindowLongPtr(frame, Native.GWL_EXSTYLE, out long style) && (style & required) == required && (style & Native.WS_EX_TOPMOST) == 0;
    }
    public bool IsAbove(IntPtr frame, IntPtr owner) => FrameOrder.IsAbove(frame, owner, Native.IsWindow, h => Native.GetWindow(h, Native.GW_HWNDPREV));
    public void Post(Action action) => dispatcher.BeginInvoke(action, DispatcherPriority.Loaded);
    public void Write(string message) => Diagnostics.Write(message);
    public void Error(string key, string message) => Diagnostics.Error(key, message);
}
