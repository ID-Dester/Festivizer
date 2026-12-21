using System.Runtime.InteropServices;
namespace GarlandForWindows;

internal readonly record struct TaskbarObservation(string MonitorKey, IntPtr Handle, Native.Rect Bounds, uint Dpi, bool? AutoHide);

internal static class TaskbarTracker
{
    internal static TaskbarPolicy.Exposure ExposureAt(IntPtr h, Native.Rect bounds, uint dpi)
    {
        if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out int cloaked, sizeof(int)) != 0)
            return TaskbarPolicy.Exposure.Unknown;
        if (cloaked != 0) return TaskbarPolicy.Exposure.Hidden;
        return TaskbarPolicy.Probe(bounds, dpi, h, static (x, y) => {
            var hit = Native.WindowFromPoint(new Native.ScreenPoint(x, y));
            return hit == IntPtr.Zero ? IntPtr.Zero : Native.GetAncestor(hit, 2);
        });
    }

    internal static IReadOnlyList<TaskbarObservation> Read(IReadOnlyList<MonitorSurface> monitors, Dictionary<string, int>? reserved = null)
    {
        var result = new Dictionary<string, TaskbarObservation>(StringComparer.Ordinal);
        var state = new Native.AppBarData { Size = Marshal.SizeOf<Native.AppBarData>() };
        bool globalAutoHide = (Native.SHAppBarMessage(Native.ABM_GETSTATE, ref state).ToUInt64() & Native.ABS_AUTOHIDE) != 0;
        IntPtr shell = Native.GetShellWindow();
        if (shell == IntPtr.Zero || Native.GetWindowThreadProcessId(shell, out uint shellPid) == 0) throw new InvalidOperationException("Explorer identity unavailable.");
        if (!Native.EnumWindows((h, _) => {
            string name = Native.ClassName(h);
            if (name is not ("Shell_TrayWnd" or "Shell_SecondaryTrayWnd")) return true;
            if (Native.GetWindowThreadProcessId(h, out uint pid) == 0 || pid != shellPid || !Native.IsWindowVisible(h) || !Native.GetWindowRect(h, out var actual)) return true;
            var surface = MonitorSelection.ForWindow(actual, monitors, null);
            if (surface is not { } m || result.ContainsKey(m.Key)) return true;
            // Even a partially revealed bar can overlap a maximized window before
            // it is eligible for decoration. Reserve it independently of the tray settings.
            if (reserved != null && actual.Top > m.Bounds.Top && actual.Top < m.Bounds.Bottom)
                reserved[m.Key] = actual.Top;
            int? expectedHeight = null;
            if (name == "Shell_TrayWnd") {
                var appbar = new Native.AppBarData { Size = Marshal.SizeOf<Native.AppBarData>(), Hwnd = h };
                if (Native.SHAppBarMessage(Native.ABM_GETTASKBARPOS, ref appbar) == UIntPtr.Zero || appbar.Edge != 3) return true;
                expectedHeight = appbar.Rect.Height;
            }
            if (!TaskbarPolicy.TryOverlay(actual, m.Bounds, m.Dpi, out var overlay, expectedHeight)) return true;
            var autoBar = new Native.AppBarData { Size = Marshal.SizeOf<Native.AppBarData>(), Hwnd = h, Edge = 3, Rect = m.Bounds };
            UIntPtr autoHandle = Native.SHAppBarMessage(Native.ABM_GETAUTOHIDEBAREX, ref autoBar);
            bool? autoHide = autoHandle == UIntPtr.Zero ? null : autoHandle.ToUInt64() == unchecked((ulong)h.ToInt64());
            bool automatic = globalAutoHide || autoHide == true;
            // Secondary bars can lack an appbar registration. An unreserved
            // bottom edge needs the same input check even with no global flag.
            var exposure = automatic || m.Work.Bottom > actual.Top + 2
                ? ExposureAt(h, actual, m.Dpi) : TaskbarPolicy.Exposure.Open;
            Diagnostics.State("panel-input-" + m.Key, $"PanelInput monitor={m.Key} global={globalAutoHide} registered={autoHide} exposure={exposure}");
            if (exposure == TaskbarPolicy.Exposure.Hidden) reserved?.Remove(m.Key);
            if (exposure == TaskbarPolicy.Exposure.Open)
                result[m.Key] = new(m.Key, h, overlay, m.Dpi, automatic);
            return true;
        }, IntPtr.Zero)) throw new InvalidOperationException("Taskbar enumeration failed.");
        return result.Values.ToArray();
    }
}
