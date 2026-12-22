using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using GarlandForWindows;

internal sealed class ScenarioException(string status, string phase, string detail) : Exception(detail)
{ internal string Status { get; } = status; internal string Phase { get; } = phase; }

internal static class Program
{
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr h, IntPtr region, bool redraw);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, Native.WindowEnumProc callback, IntPtr data);
    [STAThread]
    private static int Main(string[] args)
    {
        GarlandOverlay.ConfigureRendering();
        using var record = new RunRecord(args);
        if (args.Contains("--supervisor-test-hangwindow")) {
            var hung = new Window { ShowInTaskbar = false, ShowActivated = false };
            var handle = new WindowInteropHelper(hung).EnsureHandle();
            record.Mark("hung-window", "PASS", $"HWND={handle}");
            Thread.Sleep(Timeout.Infinite);
        }
        if (args.Contains("--supervisor-test-hang")) { record.Mark("supervisor-test", "PASS", "intentional hang without windows"); Thread.Sleep(Timeout.Infinite); }
        if (args.Contains("--supervisor-test-crash")) return 9;
        if (args.Contains("--supervisor-test-pass")) { foreach (var key in record.Results.Keys.ToArray()) record.Mark(key, "PASS", "supervisor self-test"); record.Complete(0); return 0; }
        if (args.Contains("--supervisor-test-mismatch")) { foreach (var key in record.Results.Keys.ToArray()) record.Mark(key, "PASS", "intentional supervisor self-test mismatch"); record.Complete(0); return 2; }
        if (args.Contains("--supervisor-test-partial")) { record.Mark("desktop", "PASS", "intentional incomplete supervisor self-test"); record.Complete(0); return 0; }
        if (args.Contains("--supervisor-test-contradiction")) { record.Mark("desktop", "FAIL", "intentional failure"); record.Mark("foreground", "BLOCKED", "intentional block"); record.Complete(3); return 3; }
        if (args.Contains("--supervisor-test-invalidstatus")) { record.Mark("desktop", "UNRECOGNIZED", "intentional invalid status"); record.Complete(3); return 3; }
        if (args.Contains("--region-smoke")) {
            Window? target = null; IntPtr region = IntPtr.Zero;
            try {
                _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                target = new Window { Width = 200, Height = 200, ShowActivated = false, ShowInTaskbar = false }; target.Show();
                var h = new WindowInteropHelper(target).Handle;
                region = CreateRectRgn(0, 0, 100, 100);
                if (region == IntPtr.Zero || SetWindowRgn(h, region, true) == 0) throw new InvalidOperationException("Could not apply test region.");
                region = IntPtr.Zero; // Windows owns the region after successful SetWindowRgn.
                int kind = Native.GetWindowRgnBox(h, out var box);
                bool ok = kind > 0 && !FullscreenPolicy.MayOcclude(0, kind) && box.Right == 100 && box.Bottom == 100;
                target.Close(); target = null;
                record.Mark("region-smoke", ok ? "PASS" : "FAIL", $"regionType={kind} bounds={box.Left},{box.Top},{box.Right},{box.Bottom}");
                record.Complete(ok ? 2 : 1); return ok ? 2 : 1;
            } catch (Exception e) { record.Mark("region-smoke", "BLOCKED", e.Message); record.Complete(3); return 3; }
            finally { if (region != IntPtr.Zero) DeleteObject(region); target?.Close(); }
        }
        if (args.Contains("--snapshot")) {
            try {
                var monitors = MonitorProvider.Read(); var taskbars = TaskbarTracker.Read(monitors); var occupied = FullscreenTracker.Occupied(monitors);
                var rawBars = new List<object>();
                bool enumerated = Native.EnumWindows((h, context) => {
                    string cls = Native.ClassName(h);
                    if (cls is not ("Shell_TrayWnd" or "Shell_SecondaryTrayWnd")) return true;
                    bool rectOk = Native.GetWindowRect(h, out var actual);
                    int dwmResult = Native.DwmGetWindowAttribute(h, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out Native.Rect dwm, System.Runtime.InteropServices.Marshal.SizeOf<Native.Rect>());
                    var children = new List<object>();
                    EnumChildWindows(h, (child, data) => {
                        if (Native.GetWindowRect(child, out var childRect)) children.Add(new { windowClass = Native.ClassName(child), visible = Native.IsWindowVisible(child), bounds = new[] { childRect.Left, childRect.Top, childRect.Right, childRect.Bottom } });
                        return true;
                    }, IntPtr.Zero);
                    var input = TaskbarTracker.ExposureAt(h, actual, Native.GetDpiForWindow(h));
                    rawBars.Add(new { windowClass = cls, input = input.ToString(), visible = Native.IsWindowVisible(h), windowRect = rectOk ? new[] { actual.Left, actual.Top, actual.Right, actual.Bottom } : null, dwmResult, dwmRect = dwmResult == 0 ? new[] { dwm.Left, dwm.Top, dwm.Right, dwm.Bottom } : null, children });
                    return true;
                }, IntPtr.Zero);
                if (!enumerated) throw new InvalidOperationException("Raw taskbar enumeration failed.");
                record.Mark("snapshot", "PASS", $"monitors={monitors.Count} taskbars={taskbars.Count} occupied={occupied.Count}");
                record.Details["snapshot"] = new { monitors = monitors.Select(m => new { m.Key, m.Primary, m.Dpi, bounds = new[] { m.Bounds.Left, m.Bounds.Top, m.Bounds.Right, m.Bounds.Bottom }, occupied = occupied.Contains(m.Key) }).ToArray(), rawTaskbars = rawBars, taskbars = taskbars.Select(t => {
                    bool rectOk = Native.GetWindowRect(t.Handle, out var actual);
                    int dwmResult = Native.DwmGetWindowAttribute(t.Handle, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out Native.Rect dwm, System.Runtime.InteropServices.Marshal.SizeOf<Native.Rect>());
                    return new { t.MonitorKey, t.Dpi, t.AutoHide, windowRect = rectOk ? new[] { actual.Left, actual.Top, actual.Right, actual.Bottom } : null, dwmResult, dwmRect = dwmResult == 0 ? new[] { dwm.Left, dwm.Top, dwm.Right, dwm.Bottom } : null, overlay = new[] { t.Bounds.Left, t.Bounds.Top, t.Bounds.Right, t.Bounds.Bottom } };
                }).ToArray() };
                record.Complete(2); return 2; // The regular desktop scenarios were not run.
            } catch (Exception e) { record.Mark("snapshot", "BLOCKED", e.Message); record.Complete(3); return 3; }
        }
        if (args.Contains("--panel-smoke")) {
            GarlandOverlay? panel = null;
            try {
                var monitors = MonitorProvider.Read(); var occupied = FullscreenTracker.Occupied(monitors);
                var candidates = TaskbarTracker.Read(monitors).Where(t => !occupied.Contains(t.MonitorKey)).ToArray();
                if (candidates.Length == 0) { record.Mark("panel-smoke", "BLOCKED", "No unoccupied supported panel."); record.Complete(3); return 3; }
                _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var expected = candidates[0]; panel = new GarlandOverlay(false); panel.Configure(new Settings()); panel.Place(expected.Bounds, new IntPtr(-1));
                const long required = Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
                bool ok = panel.HasLiveHandle && panel.IsVisible && Native.GetWindowRect(panel.Handle, out var actual) && actual.Left == expected.Bounds.Left && actual.Top == expected.Bounds.Top && actual.Right == expected.Bounds.Right && actual.Bottom == expected.Bounds.Bottom && Native.TryGetWindowLongPtr(panel.Handle, Native.GWL_EXSTYLE, out long style) && (style & required) == required && Native.GetForegroundWindow() != panel.Handle;
                panel.Hide(); panel.Close(); bool released = !panel.HasLiveHandle; panel = null;
                record.Mark("panel-smoke", ok && released ? "PASS" : "FAIL", $"placement={ok} released={released}");
                record.Complete(ok && released ? 2 : 1); return ok && released ? 2 : 1;
            } catch (Exception e) { record.Mark("panel-smoke", "BLOCKED", e.Message); record.Complete(3); return 3; }
            finally { panel?.Close(); }
        }
        if (!Environment.UserInteractive || !NativeMenu.HasDefaultInputDesktop()) {
            record.Mark("desktop", "SKIP", "default input desktop unavailable");
            int skipped = ValidationWait.ExitCode(record.Results.Values); record.Complete(skipped); return skipped;
        }
        record.Mark("desktop", "PASS");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += (_, _) => app.Dispatcher.BeginInvoke(async () => {
            Window? target = null; GarlandOverlay? overlay = null; FrameOverlayController? controller = null; ObservingEnvironment? env = null;
            DispatcherTimer? timer = null; IntPtr popup = IntPtr.Zero, owner = IntPtr.Zero, frame = IntPtr.Zero, second = IntPtr.Zero;
            string phase = "low_level"; string cleanupError = ""; bool popupActive = false;
            void Check(bool condition, string checkPhase, string label) {
                string id = checkPhase + ":" + label;
                record.Mark(id, condition ? "PASS" : "FAIL");
                if (!condition) throw new ScenarioException("FAIL", checkPhase, label);
            }
            try {
                AcceptanceScenarios.SettingsDraft();
                Check(true, phase, "W-T1 settings draft, tray, defaults and cancel");
                AppearanceTests.Render();
                Check(true, phase, "V-T2 bitmap DPI and limits");
                await AppearanceTests.Preview();
                await AppearanceTests.Lifecycle();
                Check(true, phase, "S03 isolated settings lifecycle");
                Check(true, phase, "V-T3 V-T4 preview, tray and timer");
                RenderScenarios.Run();
                Check(true, phase, "G-T3 bitmap clipping, corners and cache");
                target = new Window { Title = "Garland validation target", Width = 400, Height = 250, WindowStartupLocation = WindowStartupLocation.CenterScreen };
                target.Show(); owner = new WindowInteropHelper(target).Handle;
                Check(WindowTracker.Read(owner, 0).Eligible, phase, "normal HWND eligible");
                const int styleOnly = 0x0001 | 0x0002 | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER;
                Check(Native.SetWindowPos(owner, new IntPtr(-1), 0, 0, 0, 0, styleOnly), phase, "set test window topmost");
                var styleWait = Stopwatch.StartNew();
                while (styleWait.ElapsedMilliseconds < 1500 &&
                    (!Native.TryGetWindowLongPtr(owner, Native.GWL_EXSTYLE, out long ex) || (ex & Native.WS_EX_TOPMOST) == 0))
                    await Task.Delay(30);
                Check(Native.TryGetWindowLongPtr(owner, Native.GWL_EXSTYLE, out long appliedStyle) &&
                    (appliedStyle & Native.WS_EX_TOPMOST) != 0, phase, "topmost style applied");
                Check(!WindowTracker.Read(owner, 0).Eligible, phase, "topmost HWND rejected");
                Check(Native.SetWindowPos(owner, new IntPtr(-2), 0, 0, 0, 0, styleOnly), phase, "clear test window topmost");
                target.WindowState = WindowState.Maximized;
                Check(Native.IsZoomed(owner) && WindowTracker.Read(owner, 0).Maximized &&
                    FrameLayoutPolicy.Calculate(WindowTracker.Read(owner, 0), MonitorProvider.Read(), null, new HashSet<string>()).Mode == FrameMode.Hidden,
                    phase, "maximized HWND rejected");
                target.WindowState = WindowState.Normal;
                await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                Check(!Native.IsZoomed(owner), phase, "normal before minimize");
                target.WindowState = WindowState.Minimized;
                Check(Native.IsIconic(owner) && !WindowTracker.Read(owner, 0).Eligible, phase, "minimized HWND rejected");
                target.WindowState = WindowState.Normal;
                var restoreWait = Stopwatch.StartNew();
                while (!WindowTracker.Read(owner, 0).Eligible && restoreWait.ElapsedMilliseconds < 2000) await Task.Delay(40);
                Check(WindowTracker.Read(owner, 0).Eligible, phase, "restored HWND eligible");
                overlay = new GarlandOverlay(true, owner);
                Check(Native.Bounds(owner, out var rect), phase, "target bounds");
                var initial = FrameLayoutPolicy.Calculate(WindowTracker.Read(owner, 0), MonitorProvider.Read(), null, new HashSet<string>());
                rect = initial.Bounds;
                overlay.PlaceFrame(initial, false); frame = overlay.Handle;
                bool Above() => FrameOrder.IsAbove(frame, owner, Native.IsWindow, h => Native.GetWindow(h, Native.GW_HWNDPREV));
                Check(Native.IsWindow(frame) && Native.GetWindow(frame, Native.GW_OWNER) == owner, phase, "owner relation");
                Check(Native.IsWindowVisible(frame) && Above(), phase, "frame above target");
                Check(Native.GetForegroundWindow() != frame, phase, "frame not foreground");
                Check(Native.SetWindowPos(frame, new IntPtr(1), rect.Left, rect.Top, rect.Width, rect.Height, Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER), phase, "change z-order");
                overlay.PlaceFrame(initial, false); Check(Native.IsWindowVisible(frame) && Above(), phase, "frame above after order change");
                overlay.Hide(); Check(!Native.IsWindowVisible(frame), phase, "hide");
                overlay.PlaceFrame(initial, false); Check(Native.IsWindowVisible(frame) && Above(), phase, "reshow");
                target.Close(); target = null; Check(!Native.IsWindow(owner), phase, "target handle destroyed");
                Check(!Native.IsWindow(frame) || !Native.IsWindowVisible(frame), phase, "frame hidden after owner close");
                overlay.Close(); overlay = null; record.Mark(phase, "PASS");

                phase = "foreground";
                target = new Window { Title = args.Contains("--interactive") ? "Garland test: select this window" : "Garland controller test target", Width = 400, Height = 250, WindowStartupLocation = WindowStartupLocation.CenterScreen };
                target.Show(); second = new WindowInteropHelper(target).Handle;
                Native.GetWindowThreadProcessId(second, out uint expectedPid);
                uint expectedThread = Native.GetWindowThreadProcessId(second, out _);
                bool? activated = args.Contains("--interactive") ? null : target.Activate();
                if (activated == null) Console.WriteLine("Select the Garland test window to begin (up to 60 seconds).");
                var watch = Stopwatch.StartNew();
                FocusState Probe() => ValidationWait.Classify(NativeMenu.HasDefaultInputDesktop(), second, Native.GetForegroundWindow(), IntPtr.Zero);
                var focus = await ValidationWait.UntilAsync(Probe, () => watch.ElapsedMilliseconds, () => Task.Delay(40), activated == null ? 60000 : 5000);
                IntPtr observed = Native.GetForegroundWindow(); Native.GetWindowThreadProcessId(observed, out uint observedPid);
                var evidence = new FocusEvidence(activated, focus, watch.ElapsedMilliseconds);
                record.Details["foreground"] = new { phase, activateResult = evidence.ActivateResult, expectedHwnd = $"0x{second.ToInt64():X}", expectedPid, expectedThread, observedHwnd = $"0x{observed.ToInt64():X}", observedPid, elapsedMs = evidence.ElapsedMs, result = evidence.Result.ToString() };
                if (focus != FocusState.Ready) throw new ScenarioException(focus == FocusState.Fail ? "FAIL" : "BLOCKED", phase, "foreground prerequisite not obtained");
                record.Mark(phase, "PASS", $"activate={activated} elapsedMs={watch.ElapsedMilliseconds}");
                env = new ObservingEnvironment(app.Dispatcher);
                void RequireFocus(string at) {
                    var state = ValidationWait.Classify(NativeMenu.HasDefaultInputDesktop(), second, Native.GetForegroundWindow(), env?.Last?.Handle ?? IntPtr.Zero);
                    if (state != FocusState.Ready) {
                        IntPtr actual = Native.GetForegroundWindow(); Native.GetWindowThreadProcessId(actual, out uint pid);
                        record.Details["focusLoss"] = new { phase = at, expectedHwnd = $"0x{second.ToInt64():X}", observedHwnd = $"0x{actual.ToInt64():X}", observedPid = pid, state = state.ToString() };
                        throw new ScenarioException(state == FocusState.Fail ? "FAIL" : "BLOCKED", at, "foreground lost");
                    }
                }
                controller = new FrameOverlayController(env, () => { });
                var popupScreens = MonitorProvider.Read();
                string? popupScreen = null;
                void SyncMenu(MenuSnapshot state) => VisibilityPolicy.ApplyFrame(controller, new Settings(),
                    WindowTracker.Read(second, 0), state, false, popupScreens, new HashSet<string>(), ref popupScreen, false, true);
                phase = "popup"; RequireFocus(phase);
                var menu = new MenuStateTracker(new MenuNative()).Read(); Check(menu.Context.Foreground == second && menu.State == MenuState.Closed, phase, "initial menu closed");
                SyncMenu(menu);
                Check(controller.IsVisible, phase, "Z-T2 frame before popup");
                var beforePopup = env.Last!;
                popup = NativeMenu.CreatePopupMenu(); Check(popup != IntPtr.Zero && NativeMenu.AppendMenu(popup, 0, new UIntPtr(1), "Test item"), phase, "popup creation");
                bool endMenuFailed = false; FocusState popupFocus = FocusState.Ready; IntPtr popupLostFocus = IntPtr.Zero; uint popupLostPid = 0; var menuWatch = Stopwatch.StartNew();
                var expectedContext = new MenuContext(second, expectedPid, expectedThread);
                var opening = new MenuObservation(MenuState.Open, expectedContext);
                timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
                timer.Tick += (_, _) => {
                    popupFocus = ValidationWait.Classify(NativeMenu.HasDefaultInputDesktop(), second, Native.GetForegroundWindow(), env?.Last?.Handle ?? IntPtr.Zero);
                    var reading = new MenuStateTracker(new MenuNative()).Read();
                    if (reading.State == MenuState.Open) SyncMenu(reading);
                    opening.Observe(popupFocus, reading, menuWatch.ElapsedMilliseconds, menuWatch.ElapsedMilliseconds >= 5000);
                    if (popupFocus != FocusState.Ready) { popupLostFocus = Native.GetForegroundWindow(); Native.GetWindowThreadProcessId(popupLostFocus, out popupLostPid); }
                    if (opening.Status != null) { timer.Stop(); endMenuFailed = !NativeMenu.EndMenu(); record.Details["endMenu"] = new { attempted = true, success = !endMenuFailed, elapsedMs = menuWatch.ElapsedMilliseconds, target = $"0x{second.ToInt64():X}", pid = expectedPid }; }
                };
                using var watchdog = new CancellationTokenSource();
                object fallback = new { attempted = false, reason = "cancelled before deadline" };
                var watchdogTask = Task.Run(async () => {
                    try { await Task.Delay(5500, watchdog.Token); }
                    catch (OperationCanceledException) when (watchdog.IsCancellationRequested) { return; }
                    var result = ValidationWait.CancelPopup(expectedPid,
                        () => Native.GetWindowThreadProcessId(second, out uint pid) == 0 ? 0 : pid,
                        () => NativeMenu.PostCancelMode(second), System.Runtime.InteropServices.Marshal.GetLastPInvokeError);
                    fallback = new { result, target = $"0x{second.ToInt64():X}", expectedPid, elapsedMs = menuWatch.ElapsedMilliseconds };
                });
                timer.Start(); popupActive = true;
                try { NativeMenu.TrackPopupMenu(popup, 0x0100, 100, 100, 0, second, IntPtr.Zero); popupActive = false; }
                finally { timer.Stop(); watchdog.Cancel(); try { await watchdogTask; record.Details["cancelFallback"] = fallback; } catch (Exception e) { record.Details["cancelFallback"] = new { error = e.ToString() }; throw; } }
                if (popupFocus != FocusState.Ready) {
                    record.Details["focusLoss"] = new { phase, expectedHwnd = $"0x{second.ToInt64():X}", observedHwnd = $"0x{popupLostFocus.ToInt64():X}", observedPid = popupLostPid, state = popupFocus.ToString(), elapsedMs = menuWatch.ElapsedMilliseconds };
                    throw new ScenarioException(popupFocus == FocusState.Fail ? "FAIL" : "BLOCKED", phase, "foreground lost while menu open");
                }
                Check(!endMenuFailed, phase, "EndMenu succeeded");
                record.Details["opening"] = new { opening.Status, opening.Reason, opening.History };
                if (opening.Status != "PASS") throw new ScenarioException(opening.Status ?? "BLOCKED", phase, opening.Reason);
                RequireFocus(phase); Check(true, phase, "popup confirmed open before deadline");
                var closedWatch = Stopwatch.StartNew();
                var closing = new MenuObservation(MenuState.Closed, expectedContext);
                while (closing.Status == null) {
                    var f = ValidationWait.Classify(NativeMenu.HasDefaultInputDesktop(), second, Native.GetForegroundWindow(), env?.Last?.Handle ?? IntPtr.Zero);
                    closing.Observe(f, new MenuStateTracker(new MenuNative()).Read(), closedWatch.ElapsedMilliseconds, closedWatch.ElapsedMilliseconds >= 5000);
                    if (closing.Status == null) await Task.Delay(40);
                }
                record.Details["closing"] = new { closing.Status, closing.Reason, closing.History };
                if (closing.Status != "PASS") throw new ScenarioException(closing.Status!, phase, closing.Reason);
                Check(NativeMenu.DestroyMenu(popup), phase, "popup destroyed"); popup = IntPtr.Zero; record.Mark(phase, "PASS", $"openMs={menuWatch.ElapsedMilliseconds} closeMs={closedWatch.ElapsedMilliseconds}");

                phase = "controller"; RequireFocus(phase);
                Check(Native.GetWindowRect(second, out var secondRect), phase, "target bounds");
                var snapshot = WindowTracker.Read(second, 0);
                var screens = MonitorProvider.Read();
                var layout = FrameLayoutPolicy.Calculate(snapshot, screens, null, new HashSet<string>());
                Check(!controller.IsVisible && !beforePopup.HasLiveHandle, phase, "Z-T2 popup released frame");
                controller.Update(snapshot, layout, true); RequireFocus(phase); Check(controller.IsVisible, phase, "controller shows target");
                controller.Clear("test hide"); RequireFocus(phase); Check(!controller.IsVisible, phase, "controller clears target");
                controller.Update(snapshot, layout, true); RequireFocus(phase); Check(controller.IsVisible, phase, "controller restores target");
                var motion = new FrameMotion(snapshot, screens, [], Environment.TickCount64);
                var originalFrame = env!.Last!.Handle;
                string? currentScreen = null;
                var work = screens.Single(m => m.Key == layout.MonitorKey).Work;
                int edgeLeft = secondRect.Left + work.Left - snapshot.Bounds.Left;
                foreach (var mode in new[] { FrameMode.Fitted, FrameMode.Restored }) {
                    int left = mode == FrameMode.Fitted ? edgeLeft : secondRect.Left;
                    Check(Native.SetWindowPos(second, IntPtr.Zero, left, secondRect.Top, secondRect.Width, secondRect.Height,
                        Native.SWP_NOZORDER | Native.SWP_NOACTIVATE), phase, $"G-T4 position test target for {mode}");
                    var moved = WindowTracker.Read(second, 0);
                    var closed = new MenuStateTracker(new MenuNative()).Read();
                    motion.Follow(controller, new Settings(), moved, closed, false, ref currentScreen);
                    var expected = mode == FrameMode.Fitted ? moved.Bounds : layout.Bounds;
                    bool MatchesFrame() => controller.IsVisible && env.Last.Handle == originalFrame &&
                        Native.GetWindowRect(originalFrame, out var actual) && actual.Equals(expected);
                    Check(MatchesFrame(), phase, $"G-T4 motion {mode} preserves HWND and bounds");
                    VisibilityPolicy.ApplyFrame(controller, new Settings(), moved, closed, false, screens,
                        new HashSet<string>(), ref currentScreen, false, true);
                    Check(MatchesFrame(), phase, $"G-T4 full refresh agrees for {mode}");
                    RequireFocus(phase);
                }
                var timings = new List<double>();
                for (int step = 0; step < 24; step++) {
                    target.Left += step < 12 ? 9 : -9;
                    RequireFocus(phase);
                    var start = Stopwatch.GetTimestamp();
                    var moved = WindowTracker.Read(second, 0, logFacts: false);
                    motion.Follow(controller, new Settings(), moved, new MenuStateTracker(new MenuNative()).Read(), false, ref currentScreen);
                    timings.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                    var expected = FrameLayoutPolicy.Calculate(moved, screens, currentScreen, new HashSet<string>()).Bounds;
                    if (env.Last.Handle != originalFrame || !Native.GetWindowRect(originalFrame, out var actual) ||
                        actual.Left != expected.Left || actual.Top != expected.Top || actual.Right != expected.Right || actual.Bottom != expected.Bottom)
                        throw new ScenarioException("FAIL", phase, $"motion geometry mismatch at {step}");
                }
                record.Details["motion"] = new { samples = timings.Count, meanMs = timings.Average(), maxMs = timings.Max() };
                Check(controller.IsVisible, phase, "24 motion steps preserve native frame and geometry");
                await AcceptanceScenarios.Windows(target, controller, env, Check);
                target.Close(); target = null; controller.Update(snapshot, layout, true); Check(!controller.IsVisible, phase, "controller clears destroyed target");
                record.Mark(phase, "PASS");
            } catch (ScenarioException e) { record.Mark(e.Phase, e.Status, e.Message); Console.Error.WriteLine($"{e.Status} {e.Phase}: {e.Message}"); }
            catch (Exception e) { record.Mark(phase, "FAIL", e.Message); Console.Error.WriteLine($"FAIL {phase}: {e}"); }
            finally {
                cleanupError = ValidationWait.Cleanup(
                    ("timer", () => { timer?.Stop(); return true; }),
                    ("EndMenu", () => !popupActive || NativeMenu.EndMenu()),
                    ("DestroyMenu", () => popup == IntPtr.Zero || NativeMenu.DestroyMenu(popup)),
                    ("controller", () => { controller?.Dispose(); return true; }),
                    ("overlay", () => { overlay?.Close(); return true; }),
                    ("target", () => { target?.Close(); return true; }));
                bool targetAlive = second != IntPtr.Zero && Native.IsWindow(second); bool ownerAlive = owner != IntPtr.Zero && Native.IsWindow(owner);
                bool frameAlive = frame != IntPtr.Zero && Native.IsWindow(frame); bool controllerFrameAlive = env?.Last is { HasLiveHandle: true };
                record.Details["cleanup"] = new { targetAlive, ownerAlive, frameAlive, controllerFrameAlive, popupRemaining = popup != IntPtr.Zero && cleanupError.Contains("DestroyMenu"), errors = cleanupError };
                if (targetAlive || ownerAlive || frameAlive || controllerFrameAlive || cleanupError.Length != 0) record.Mark("cleanup", "FAIL", cleanupError + $" targetAlive={targetAlive} ownerAlive={ownerAlive} frameAlive={frameAlive} controllerFrameAlive={controllerFrameAlive}");
                else record.Mark("cleanup", "PASS");
                app.Shutdown();
            }
        }, DispatcherPriority.ApplicationIdle);
        try { app.Run(); }
        catch (Exception e) { record.Mark("cleanup", "FAIL", "dispatcher exception"); Console.Error.WriteLine(e); }
        int code = ValidationWait.ExitCode(record.Results.Values); record.Complete(code); return code;
    }
}

internal sealed class ObservingEnvironment(Dispatcher dispatcher) : IFrameEnvironment
{
    private readonly WpfFrameEnvironment inner = new(dispatcher);
    internal IFrameSurface? Last;
    public DateTime UtcNow => inner.UtcNow;
    public bool StillCurrent(WindowSnapshot snapshot, bool checkObstacles) => inner.StillCurrent(snapshot, checkObstacles);
    public IFrameSurface Create(IntPtr owner) => Last = inner.Create(owner);
    public bool IsSafeAndOwned(IntPtr frame, IntPtr owner) => inner.IsSafeAndOwned(frame, owner);
    public bool IsAbove(IntPtr frame, IntPtr owner) => inner.IsAbove(frame, owner);
    public void Post(Action action) => inner.Post(action);
    public void Write(string message) => inner.Write(message);
    public void Error(string key, string message) => inner.Error(key, message);
}
