using System.Diagnostics;
using System.IO;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace GarlandForWindows;

internal sealed class ApplicationHost : IDisposable
{
    private readonly Dispatcher dispatcher;
    private sealed class PanelState { internal readonly GarlandOverlay Overlay = new(false); internal readonly PanelConfirmation<TaskbarObservation> Confirmation = new(); internal TaskbarObservation Observation; internal bool Retired; }
    private readonly Dictionary<string, PanelState> panels = new(StringComparer.Ordinal);
    private readonly FrameOverlayController frame;
    private readonly DispatcherTimer reconcile, moveReconcile, panelConfirmation;
    private readonly RefreshScheduler refreshScheduler, motionScheduler;
    private FrameMotion? motion;
    private long lastDesktopCheck;
    private readonly MenuStateTracker menuState = new(new MenuNative());
    private IntPtr movingWindow;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly SettingsService settingsService = SettingsService.CreateDefault();
    private Settings settings = new();
    private SettingsWindow? settingsWindow;
    private Forms.ToolStripMenuItem? taskbarItem, frameItem;
    private readonly AnimationTimer animation;
    private System.Drawing.Icon? trayIcon;
    private readonly Native.WinEventProc callback;
    private readonly HookRegistry hooks = new(Native.UnhookWinEvent, Diagnostics.Write);
    private HwndSource? messages;
    private Forms.NotifyIcon? tray;
    private Forms.ToolStripMenuItem? toggle;
    private bool disposed;
    private bool trayMenuOpen;
    private IntPtr lastForeground;
    private uint taskbarCreated;
    private long generation;

    internal ApplicationHost(Dispatcher dispatcher)
    {
        this.dispatcher = dispatcher;
        frame = new FrameOverlayController(new WpfFrameEnvironment(dispatcher), QueueRefresh);
        refreshScheduler = new RefreshScheduler(action => dispatcher.BeginInvoke(action, DispatcherPriority.Render), Refresh);
        motionScheduler = new RefreshScheduler(action => dispatcher.BeginInvoke(action, DispatcherPriority.Render), FollowWindow);
        callback = OnWinEvent;
        reconcile = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => Refresh(), dispatcher);
        animation = new AnimationTimer(dispatcher, () => UpdateAnimation());
        panelConfirmation = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (_, _) => { panelConfirmation!.Stop(); Refresh(); }, dispatcher);
        moveReconcile = new DispatcherTimer(TimeSpan.FromMilliseconds(8), DispatcherPriority.Render, (_, _) => {
            if (disposed || movingWindow == IntPtr.Zero || movingWindow != Native.GetForegroundWindow() || !Native.IsWindow(movingWindow)) { StopMoveReconcile(); return; }
            motionScheduler.Request();
        }, dispatcher);
        moveReconcile.Stop();
    }
    internal void Start()
    {
        settings = settingsService.Load();
        frame.Configure(settings);
        var parameters = new HwndSourceParameters("Festivizer message receiver") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) };
        // A hidden top-level window receives the Explorer broadcast, unlike a message-only window.
        parameters.ParentWindow = IntPtr.Zero;
        messages = new HwndSource(parameters); messages.AddHook(MessageHook);
        taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
        if (taskbarCreated == 0) throw new InvalidOperationException("Could not register TaskbarCreated.");
        var menu = new Forms.ContextMenuStrip();
        menu.Opening += (_, _) => { trayMenuOpen = true; QueueRefresh(); };
        menu.Closed += (_, _) => { trayMenuOpen = false; QueueRefresh(); };
        toggle = new Forms.ToolStripMenuItem("Выключить гирлянды");
        toggle.Click += (_, _) => ApplyTray(settings with { GarlandsEnabled = !settings.GarlandsEnabled });
        taskbarItem = new Forms.ToolStripMenuItem("Панель задач"); taskbarItem.Click += (_, _) => ApplyTray(settings with { TaskbarEnabled = !settings.TaskbarEnabled });
        frameItem = new Forms.ToolStripMenuItem("Рамка активного окна"); frameItem.Click += (_, _) => ApplyTray(settings with { WindowFrameEnabled = !settings.WindowFrameEnabled });
        menu.Items.Add(toggle); menu.Items.Add(taskbarItem); menu.Items.Add(frameItem);
        menu.Items.Add("Настройки…", null, (_, _) => OpenSettings());
        menu.Items.Add("Выход", null, (_, _) => System.Windows.Application.Current.Shutdown());
        using var iconStream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Festivizer.ico")).Stream;
        using var icon = new System.Drawing.Icon(iconStream, Forms.SystemInformation.SmallIconSize);
        trayIcon = (System.Drawing.Icon)icon.Clone();
        tray = new Forms.NotifyIcon { Text = "Festivizer", Icon = trayIcon, ContextMenuStrip = menu, Visible = true };
        Hook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND);
        Hook(Native.EVENT_SYSTEM_MENUSTART, Native.EVENT_SYSTEM_MENUPOPUPEND);
        Hook(Native.EVENT_SYSTEM_MOVESIZESTART, Native.EVENT_SYSTEM_MOVESIZEEND);
        Hook(Native.EVENT_OBJECT_CREATE, Native.EVENT_OBJECT_HIDE);
        Hook(Native.EVENT_OBJECT_LOCATIONCHANGE, Native.EVENT_OBJECT_LOCATIONCHANGE);
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplayChanged;
        Microsoft.Win32.SystemEvents.PowerModeChanged += PowerChanged;
        UpdateMenu(); reconcile.Start(); Refresh();
        if (settingsService.FutureVersion) System.Windows.MessageBox.Show("Файл настроек создан более новой версией. Изменения заблокированы до явного сброса в настройках.", "Festivizer");
    }
    private void OpenSettings()
    {
        frame.Clear("settings opened");
        if (settingsWindow != null) { if (settingsWindow.WindowState == System.Windows.WindowState.Minimized) settingsWindow.WindowState = System.Windows.WindowState.Normal; settingsWindow.Activate(); return; }
        settingsWindow = new SettingsWindow(settings, settingsService.FutureVersion, ApplySettings);
        settingsWindow.PreviewChanged += PreviewChanged;
        settingsWindow.Activated += (_, _) => QueueRefresh();
        settingsWindow.Deactivated += (_, _) => QueueRefresh();
        settingsWindow.Closed += (_, _) => { settingsWindow!.PreviewChanged -= PreviewChanged; settingsWindow = null; UpdateAnimation(); QueueRefresh(); };
        settingsWindow.Show(); UpdateAnimation(true); QueueRefresh();
    }
    private void UpdateMenu()
    {
        if (toggle != null) toggle.Text = settings.GarlandsEnabled ? "Выключить гирлянды" : "Включить гирлянды";
        if (taskbarItem != null) taskbarItem.Checked = settings.TaskbarEnabled;
        if (frameItem != null) frameItem.Checked = settings.WindowFrameEnabled;
    }
    private void ApplyTray(Settings desired)
    {
        string? error = ApplySettings(desired, false, null);
        if (error != null) System.Windows.MessageBox.Show(error, "Не удалось сохранить настройки");
        else settingsWindow?.SyncTray(settings);
    }
    private string? ApplySettings(Settings desired, bool reset, bool? startup)
    {
        try { settingsService.Save(desired, reset); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException) { return "Настройки не сохранены: " + error.Message; }
        settings = desired; foreach (var panel in panels.Values) panel.Overlay.Configure(settings); frame.Configure(settings); UpdateMenu(); Refresh();
        if (startup.HasValue) {
            try { AutoStartService.Apply(startup.Value); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException) {
                var actual = AutoStartService.Read();
                return $"Настройки сохранены, но автозапуск не изменён: {error.Message}. Состояние: {(actual.Error != null ? "недоступно" : actual.Enabled ? "зарегистрирован" : "выключен")}.";
            }
        }
        return null;
    }
    private void Hook(uint min, uint max)
    {
        IntPtr hook = Native.SetWinEventHook(min, max, IntPtr.Zero, callback, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
        hooks.Add(hook);
    }
    private void DisplayChanged(object? sender, EventArgs e) => InvalidateConfiguration();
    private void PowerChanged(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e) { if (e.Mode == Microsoft.Win32.PowerModes.Resume) InvalidateConfiguration(); }
    private void InvalidateConfiguration()
    {
        dispatcher.BeginInvoke(() => {
            if (disposed) return;
            generation++; motion = null; panelConfirmation.Stop();
            foreach (var panel in panels.Values) { panel.Overlay.Hide(); panel.Confirmation.Reset(); panel.Observation = default; }
            frame.Clear("display configuration changed"); previousMonitor = null;
            Diagnostics.Write($"Display generation={generation}"); QueueRefresh();
        });
    }
    private void OnWinEvent(IntPtr hook, uint ev, IntPtr hwnd, int objectId, int childId, uint thread, uint time)
    {
        try {
            var kind = refreshScheduler.Route(ev, objectId, childId);
            if (kind is WinEventRouter.Kind.Foreground or WinEventRouter.Kind.Menu) return;
            if (kind == WinEventRouter.Kind.Ignore) return;
            Native.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == Environment.ProcessId) return;
            if (kind == WinEventRouter.Kind.MoveSize) {
                dispatcher.BeginInvoke(() => {
                    if (disposed) return;
                    if (ev == Native.EVENT_SYSTEM_MOVESIZESTART && hwnd == Native.GetForegroundWindow() && settings.GarlandsEnabled && settings.WindowFrameEnabled) { movingWindow = hwnd; moveReconcile.Start(); }
                    else if (ev == Native.EVENT_SYSTEM_MOVESIZEEND && movingWindow == hwnd) StopMoveReconcile();
                    QueueRefresh();
                }, DispatcherPriority.Send);
                return;
            }
            if (hwnd == Native.GetForegroundWindow()) {
                if (ev == Native.EVENT_OBJECT_LOCATIONCHANGE && frame.IsVisible) motionScheduler.Request();
                else QueueRefresh();
            } else if (Native.ClassName(hwnd) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "#32768" or "#32770" or "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame" ||
                       Native.GetWindow(hwnd, Native.GW_OWNER) == Native.GetForegroundWindow()) QueueRefresh();
        } catch (Exception ex) { Trace.WriteLine(ex); }
    }
    private void QueueRefresh()
    {
        try { refreshScheduler.Request(); }
        catch (InvalidOperationException) { /* Dispatcher is shutting down. */ }
    }
    private void StopMoveReconcile() { moveReconcile.Stop(); movingWindow = IntPtr.Zero; }
    private IntPtr MessageHook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if ((uint)msg == taskbarCreated && tray != null) { Diagnostics.Write("Explorer taskbar created"); tray.Visible = false; tray.Visible = true; InvalidateConfiguration(); }
        else if (msg == 0x001A && w == 0x002F) { motion = null; QueueRefresh(); } // WM_SETTINGCHANGE / SPI_SETWORKAREA
        else if (msg == 0x02E0 || msg == 0x007E) InvalidateConfiguration(); // WM_DPICHANGED / WM_DISPLAYCHANGE
        return IntPtr.Zero;
    }
    private void FollowWindow()
    {
        if (disposed || !settings.GarlandsEnabled || !settings.WindowFrameEnabled) return;
        var foreground = Native.GetForegroundWindow();
        long now = Environment.TickCount64;
        if (motion == null) {
            if (foreground != lastForeground || now - lastDesktopCheck >= 100) Refresh();
            return;
        }
        if (!motion.Matches(foreground, now)) { Refresh(); return; }
        if (!frame.IsVisible) return;
        try {
            var window = WindowTracker.Read(foreground, Environment.ProcessId, logFacts: false);
            if (window.ProcessId != motion.Pid) { Refresh(); return; }
            motion.Follow(frame, settings, window, menuState.Read(), trayMenuOpen, ref previousMonitor);
        } catch (Exception error) { frame.Clear("motion error"); Diagnostics.Error("motion", Diagnostics.Describe(error)); }
    }

    private void Refresh()
    {
        if (disposed) return;
        motion = null;
        lastDesktopCheck = Environment.TickCount64;
        if (!settings.GarlandsEnabled) { StopMoveReconcile(); foreach (var panel in panels.Values) panel.Overlay.Hide(); frame.Clear("disabled"); UpdateAnimation(); return; }
        IntPtr foreground = Native.GetForegroundWindow();
        if (foreground != lastForeground) { if (movingWindow != foreground) StopMoveReconcile(); frame.Clear("foreground changed"); previousMonitor = null; lastForeground = foreground; Diagnostics.Write($"Foreground HWND: 0x{foreground.ToInt64():X}"); }
        if (!settings.WindowFrameEnabled) StopMoveReconcile();
        IReadOnlyList<MonitorSurface> monitors;
        HashSet<string> occupied;
        try { monitors = MonitorProvider.Read(); occupied = FullscreenTracker.Occupied(monitors); }
        catch (Exception error) { monitors = []; occupied = []; Diagnostics.Error("desktop-snapshot", $"Desktop snapshot error: {Diagnostics.Describe(error)}"); }
        try { if (monitors.Count > 0) monitors = RefreshTaskbars(monitors, occupied); else foreach (var panel in panels.Values) panel.Overlay.Hide(); }
        catch (Exception error) {
            monitors = monitors.Select(m => m with { FrameBottom = m.Work.Top }).ToArray();
            foreach (var panel in panels.Values) panel.Overlay.Hide(); Diagnostics.Error("taskbar", $"Taskbar overlay error: {Diagnostics.Describe(error)}"); }
        // FrameOverlayController alone decides health after creation, owner, styles and order checks.
        // Read geometry last: enumerating the shell and other windows can take a frame.
        WindowSnapshot window = WindowTracker.Read(foreground, Environment.ProcessId, logFacts: movingWindow == IntPtr.Zero);
        MenuSnapshot menu = menuState.Read();
        bool menuClosed = VisibilityPolicy.ClosedFor(menu, window);
        if (menu.State == MenuState.Unknown) Diagnostics.Error("menu-unknown", $"Menu state unknown foreground=0x{foreground.ToInt64():X} error={menu.Error}");
        foreach (var m in monitors) Diagnostics.State("monitor-" + m.Key, $"Monitor generation={generation} key={m.Key} primary={m.Primary} dpi={m.Dpi} bounds={m.Bounds.Left},{m.Bounds.Top},{m.Bounds.Right},{m.Bounds.Bottom} fullscreen={occupied.Contains(m.Key)}");
        try {
            VisibilityPolicy.ApplyFrame(frame, settings, window, menu, trayMenuOpen, monitors, occupied,
                ref previousMonitor, window.Eligible && Excluded(window.ProcessId), true);
            if (frame.IsVisible) motion = new FrameMotion(window, monitors, occupied, Environment.TickCount64);
        } catch (Exception error) { frame.Clear("host error"); Diagnostics.Error("frame", $"Frame overlay error: {Diagnostics.Describe(error)}"); }
        Diagnostics.State("visibility", $"Visibility hwnd=0x{foreground.ToInt64():X} fullscreen={window.Fullscreen} eligible={window.Eligible} menu={menu.State} menuClosed={menuClosed} trayOpen={trayMenuOpen} panels={panels.Count} frameVisible={frame.IsVisible}");
        UpdateAnimation();
    }
    private bool Excluded(uint pid)
    {
        if (settings.ExcludedExecutables.Length == 0) return false;
        try { using var process = Process.GetProcessById(checked((int)pid)); return settings.ExcludedExecutables.Contains(process.ProcessName + ".exe", StringComparer.OrdinalIgnoreCase); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or OverflowException) { Diagnostics.Error("excluded-process", "Could not identify foreground process; frame hidden."); return true; }
    }
    private string? previousMonitor;
    private IReadOnlyList<MonitorSurface> RefreshTaskbars(IReadOnlyList<MonitorSurface> monitors, HashSet<string> occupied)
    {
        var reserved = new Dictionary<string, int>();
        var observations = TaskbarTracker.Read(monitors, reserved).Where(o => settings.TaskbarScope == "all" || monitors.Any(m => m.Key == o.MonitorKey && m.Primary)).ToDictionary(o => o.MonitorKey);
        foreach (var key in panels.Keys.Where(k => !observations.ContainsKey(k)).ToArray()) {
            var old = panels[key]; old.Retired = true;
            if (Release(old)) panels.Remove(key);
        }
        foreach (var pair in observations) {
          try {
            var observation = pair.Value;
            Diagnostics.State("panel-" + pair.Key, $"Panel generation={generation} monitor={pair.Key} dpi={observation.Dpi} autohide={observation.AutoHide?.ToString() ?? "unknown"} bounds={observation.Bounds.Left},{observation.Bounds.Top},{observation.Bounds.Right},{observation.Bounds.Bottom} blocked={occupied.Contains(pair.Key)}");
            if (!panels.TryGetValue(pair.Key, out var panel)) { panel = new PanelState(); panel.Overlay.Configure(settings); panels.Add(pair.Key, panel); }
            if (panel.Retired) {
                if (Release(panel)) { panels.Remove(pair.Key); QueueRefresh(); }
                continue;
            }
            if (!settings.TaskbarEnabled || occupied.Contains(pair.Key)) { panel.Confirmation.Reset(); panel.Overlay.Hide(); continue; }
            if (!panel.Observation.Equals(observation)) { panel.Overlay.Hide(); panel.Observation = observation; }
            if (!panel.Confirmation.Observe(observation, Environment.TickCount64)) { if (!panelConfirmation.IsEnabled) panelConfirmation.Start(); continue; }
            try { if (Native.IsWindow(observation.Handle)) panel.Overlay.Place(observation.Bounds, new IntPtr(-1)); else panel.Overlay.Hide(); }
            catch (Exception e) { panel.Overlay.Hide(); Diagnostics.Error("panel-place", Diagnostics.Describe(e)); }
            Diagnostics.State("panel-visibility-" + pair.Key, $"PanelVisibility generation={generation} monitor={pair.Key} visible={panel.Overlay.IsVisible} handle=0x{panel.Overlay.Handle.ToInt64():X}");
          } catch (Exception e) { if (panels.TryGetValue(pair.Key, out var failed)) try { failed.Overlay.Hide(); } catch (Exception hideError) { Diagnostics.Error("panel-hide", Diagnostics.Describe(hideError)); } Diagnostics.Error("panel-local", $"Panel {pair.Key}: {Diagnostics.Describe(e)}"); }
        }
        return monitors.Select(m => TaskbarPolicy.Reserve(m,
            reserved.TryGetValue(m.Key, out int top) ? top : null,
            panels.TryGetValue(m.Key, out var panel) && panel.Overlay.IsVisible ? panel.Observation.Bounds.Top : null)).ToArray();
    }
    private static bool Release(PanelState panel) => PanelRelease.TryRelease(panel.Overlay.Hide, panel.Overlay.Close, () => panel.Overlay.HasLiveHandle, e => Diagnostics.Error("panel-close", Diagnostics.Describe(e)));
    private void PreviewChanged() => UpdateAnimation();
    private void UpdateAnimation(bool align = false)
    {
        if (disposed) return;
        bool visible = settings.GarlandsEnabled && (panels.Values.Any(p => p.Overlay.IsVisible) || frame.IsVisible);
        animation.Update(clock.Elapsed.TotalSeconds, settings, visible, Animate, settingsWindow, align);
    }
    private void Animate(double phase)
    {
        foreach (var panel in panels.Values) {
            try { if (panel.Overlay.IsVisible) panel.Overlay.Animate(phase); }
            catch (Exception e) { panel.Overlay.Hide(); Diagnostics.Write($"Taskbar animation: {Diagnostics.Describe(e)}"); }
        }
        try { if (frame.IsVisible) frame.Animate(phase); }
        catch (Exception e) { frame.Clear("animation error"); Diagnostics.Write($"Frame animation: {Diagnostics.Describe(e)}"); }
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        motionScheduler.Dispose(); refreshScheduler.Dispose(); StopMoveReconcile(); reconcile.Stop(); animation.Stop(); panelConfirmation.Stop(); Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayChanged; Microsoft.Win32.SystemEvents.PowerModeChanged -= PowerChanged;
        hooks.Dispose();
        foreach (var panel in panels.Values) try { panel.Overlay.Close(); } catch (Exception e) { Diagnostics.Write($"Cleanup panel: {Diagnostics.Describe(e)}"); }
        foreach (Action close in new Action[] { () => settingsWindow?.Close(), () => tray?.Dispose(), () => trayIcon?.Dispose(), () => messages?.Dispose(), frame.Dispose }) { try { close(); } catch (Exception e) { Diagnostics.Write($"Cleanup: {Diagnostics.Describe(e)}"); } }
        GC.KeepAlive(callback);
    }
}
