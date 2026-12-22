using GarlandForWindows;

internal static class ControllerScenarios
{
    internal static void Run()
    {
        void Check(bool value, string label) { if (!value) throw new Exception(label); Console.WriteLine("PASS " + label); }
        var menu = new FakeMenuNative(); var tracker = new MenuStateTracker(menu);
        bool lastReleased = false;
        Check(!ValidationWait.CancelPopup(11, () => 12, () => throw new Exception(), () => 0).Attempted, "changed PID prevents cancellation");
        Check(ValidationWait.CancelPopup(11, () => 11, () => false, () => 5).Error == 5, "PostCancelMode failure recorded");
        Check(ValidationWait.CancelPopup(11, () => 11, () => true, () => 0).Reason.Contains("unconfirmed"), "posted cancel does not imply handling");
        try { ValidationWait.CancelPopup(11, () => 11, () => throw new InvalidOperationException("cancel"), () => 0); Check(false, "lost cancellation error"); }
        catch (InvalidOperationException e) { Check(e.Message == "cancel", "cancellation exception propagated to watchdog"); }
        var cleanupErrors = ValidationWait.Cleanup(("EndMenu", () => false), ("DestroyMenu", () => false),
            ("Close", () => throw new InvalidOperationException("close error")), ("last", () => lastReleased = true));
        Check(lastReleased && cleanupErrors.Contains("EndMenu failed") && cleanupErrors.Contains("DestroyMenu failed") &&
            cleanupErrors.Contains("close error"), "all cleanup failures retained and independent cleanup continues");
        foreach (int id in new[] { Native.OBJID_WINDOW, Native.OBJID_MENU, Native.OBJID_SYSMENU }) foreach (uint ev in new[] { Native.EVENT_SYSTEM_MENUSTART, Native.EVENT_SYSTEM_MENUEND, Native.EVENT_SYSTEM_MENUPOPUPSTART, Native.EVENT_SYSTEM_MENUPOPUPEND }) Check(WinEventRouter.IsMenuEvent(ev, id, 0), $"menu event {ev:X}/{id}");
        Check(WinEventRouter.Route(Native.EVENT_SYSTEM_MENUPOPUPEND, Native.OBJID_MENU, 0) == WinEventRouter.Kind.Menu, "popup routed before object filter");
        Check(WinEventRouter.Route(Native.EVENT_SYSTEM_FOREGROUND, -99, 0) == WinEventRouter.Kind.Foreground, "foreground routed before object filter");
        Check(WinEventRouter.Route(Native.EVENT_OBJECT_LOCATIONCHANGE, Native.OBJID_MENU, 0) == WinEventRouter.Kind.Ignore, "object event remains filtered");
        Check(!WinEventRouter.IsMenuEvent(Native.EVENT_SYSTEM_MENUSTART, -100, 0) && !WinEventRouter.IsMenuEvent(Native.EVENT_SYSTEM_MENUSTART, Native.OBJID_MENU, 1) && !WinEventRouter.IsMenuEvent(Native.EVENT_SYSTEM_MENUSTART, 0, 1), "invalid menu event rejected");
        menu.Flags = Native.GUI_INMENUMODE; Check(tracker.Read().State == MenuState.Open, "menu start reflected by Windows");
        menu.Flags = Native.GUI_POPUPMENUMODE; Check(tracker.Read().State == MenuState.Open, "submenu end while menu remains open");
        menu.Flags = 0; Check(tracker.Read().State == MenuState.Closed, "lost menu end recovers on reconciliation");
        menu.Fail = true; Check(tracker.Read().State == MenuState.Unknown, "menu read failure is unknown"); menu.Fail = false;
        Check(tracker.Read().State == MenuState.Closed, "menu query recovers after failure");
        menu.ChangeDuringRead = true; Check(tracker.Read().State == MenuState.Unknown, "foreground change during menu query is unknown");
        menu.ChangeDuringRead = false; menu.Current = new(new IntPtr(2), 22, 222); menu.Flags = Native.GUI_SYSTEMMENUMODE;
        Check(tracker.Read().State == MenuState.Open, "new foreground menu remains open independently");
        menu.Flags = 0; Check(tracker.Read().State == MenuState.Closed, "new foreground can return to closed");
        var enabled = new Settings();
        Check(!VisibilityPolicy.MayUpdateFrame(enabled, true, false, MenuState.Open, false), "open menu hides frame");
        Check(!VisibilityPolicy.MayUpdateFrame(enabled, true, false, MenuState.Unknown, false), "unknown menu hides frame");
        Check(!VisibilityPolicy.MayUpdateFrame(enabled, true, false, MenuState.Closed, true), "tray open hides frame independently");
        Check(!VisibilityPolicy.MayUpdateFrame(enabled with { GarlandsEnabled = false }, true, false, MenuState.Closed, false), "closed menu does not re-enable disabled garlands");
        Check(VisibilityPolicy.MayUpdateFrame(enabled, true, false, MenuState.Closed, false), "closed menu permits eligible frame");

        var env = new FakeFrameEnvironment(); int refreshes = 0;
        var controller = new FrameOverlayController(env, () => refreshes++);
        var a = new WindowSnapshot(new IntPtr(1), new Native.Rect { Right = 500, Bottom = 400 }, false, true, 11);
        var b = new WindowSnapshot(new IntPtr(2), new Native.Rect { Left = 10, Right = 510, Bottom = 400 }, false, true, 22);
        var desktop = new Native.Rect { Left = -500, Top = -500, Right = 2000, Bottom = 1000 };
        MonitorSurface[] wide = [new("main", desktop, 144, true, desktop)];
        var layoutA = FrameLayoutPolicy.Calculate(a, wide, null, new HashSet<string>());
        var layoutB = FrameLayoutPolicy.Calculate(b, wide, null, new HashSet<string>());
        var switches = new FakeFrameEnvironment();
        using (var repeated = new FrameOverlayController(switches, () => throw new Exception("Stale DPI"))) {
            for (int i = 0; i <= 100; i++) {
                var next = i % 2 == 0 ? a : b;
                var oldFrame = switches.Last;
                oldFrame?.RaiseDpi();
                switches.Current = next.Handle;
                switches.CurrentPid = next.ProcessId;
                repeated.Update(next, i % 2 == 0 ? layoutA : layoutB, true);
                switches.Drain();
                if (oldFrame?.HasLiveHandle == true || !repeated.IsVisible || switches.Last?.Owner != next.Handle)
                    throw new Exception("A/B transition " + i);
            }
            var prior = switches.Last!;
            switches.CurrentPid = 77;
            repeated.Update(a with { ProcessId = 77 }, layoutA, true);
            Check(!prior.HasLiveHandle && repeated.IsVisible && switches.Created == 102, "100 A/B transitions and PID reuse");
            switches.Current = 0;
            repeated.Update(a with { ProcessId = 77 }, layoutA, true);
            repeated.Dispose();
            Check(!switches.Last!.HasLiveHandle && !repeated.IsVisible, "owner gone and repeated disposal");
        }
        var source = new FakeMenuNative();
        {
            var motionEnv = new FakeFrameEnvironment { Current = a.Handle, CurrentPid = a.ProcessId };
            using var moving = new FrameOverlayController(motionEnv, () => { });
            MonitorSurface[] monitors = [new("A", new Native.Rect { Right = 1000, Bottom = 900 }, 96, true),
                new("B", new Native.Rect { Left = 1000, Right = 2000, Bottom = 900 }, 144, false)];
            monitors = monitors.Select(m => m with { Work = m.Bounds }).ToArray();
            moving.Update(a, FrameLayoutPolicy.Calculate(a, monitors, null, new HashSet<string>()), true);
            var motion = new FrameMotion(a, monitors, [], 1000);
            string? screen = "A";
            var closed = new MenuStateTracker(source).Read();
            Check(motion.Matches(a.Handle, 1099) && !motion.Matches(a.Handle, 1100) && !motion.Matches(b.Handle, 1000), "motion snapshot expires or target changes");
            motion.Follow(moving, enabled, a, closed, false, ref screen);
            Check(motionEnv.Last!.Places == 1, "stationary drag does not reposition");
            var moved = a with { Bounds = new Native.Rect { Left = 1200, Right = 1700, Top = 80, Bottom = 480 } };
            motion.Follow(moving, enabled, moved, closed, false, ref screen);
            Check(screen == "B" && motionEnv.Last.Bounds.Left == 1182 && motionEnv.Created == 1, "move keeps frame and updates DPI");
            foreach (var next in new[] { a, moved }) {
                motion.Follow(moving, enabled, next, closed, false, ref screen);
                Check(motionEnv.Created == 1 && motionEnv.Last.Preserved &&
                    motionEnv.Last.Layout == FrameLayoutPolicy.Calculate(next, monitors, screen, new HashSet<string>()),
                    "G-T4 motion agrees with full layout without changing order " + screen);
            }
            motion.Follow(moving, enabled, moved, closed, true, ref screen);
            Check(!moving.IsVisible, "tray opening interrupts stationary drag");
            moving.Update(a, layoutA, true);
            var blocked = new FrameMotion(a, monitors, ["B"], 0);
            var edge = a with { Bounds = new Native.Rect { Left = 490, Right = 995, Bottom = 400 } };
            blocked.Follow(moving, enabled, edge, closed, false, ref screen);
            Check(moving.IsVisible && motionEnv.Last.Layout.Mode == FrameMode.Fitted, "fitted margin stays clear of occupied screen");
            blocked.Follow(moving, enabled, edge with { Bounds = edge.Bounds with { Right = 1003 } }, closed, false, ref screen);
            Check(!moving.IsVisible, "motion crossing occupied screen hides frame");
            moving.Update(a, layoutA, true);
            motion.Follow(moving, enabled, moved with { ProcessId = 99 }, closed, false, ref screen);
            Check(!moving.IsVisible, "motion rejects reused handle");
        }
        var routedWindow = a;
        var shell = new FakeFrameEnvironment { Current = a.Handle, CurrentPid = a.ProcessId };
        using var live = new FrameOverlayController(shell, () => { });
        var queue = new Queue<Action>();
        bool tray = false;
        var config = enabled;
        string? previous = null;
        void Reconcile() => VisibilityPolicy.ApplyFrame(live, config, routedWindow, new MenuStateTracker(source).Read(), tray, wide, new HashSet<string>(), ref previous, false, true);
        using var scheduler = new RefreshScheduler(queue.Enqueue, Reconcile);
        void Event(uint ev) { scheduler.Route(ev, Native.OBJID_MENU, 0); queue.Dequeue()(); }
        Event(Native.EVENT_SYSTEM_MENUEND);
        Check(live.IsVisible && shell.Last!.Bounds.Left == -18, "unpaired END uses current context and scaled margin");
        source.Flags = Native.GUI_INMENUMODE;
        Event(Native.EVENT_SYSTEM_MENUSTART); Event(Native.EVENT_SYSTEM_MENUSTART); Event(Native.EVENT_SYSTEM_MENUPOPUPEND);
        Check(!live.IsVisible, "duplicate starts and submenu end keep frame hidden");
        source.Flags = 0; Reconcile(); Check(live.IsVisible, "reconciliation recovers lost END");
        scheduler.Route(Native.EVENT_SYSTEM_MENUSTART, Native.OBJID_MENU, 0);
        routedWindow = b; shell.Current = b.Handle; shell.CurrentPid = b.ProcessId; source.Current = new(b.Handle, b.ProcessId, 222);
        scheduler.Route(Native.EVENT_SYSTEM_FOREGROUND, 0, 0); queue.Dequeue()();
        Check(queue.Count == 0 && live.IsVisible && shell.Last!.Owner == b.Handle, "queued A work reconciles B");
        source.Flags = Native.GUI_INMENUMODE; Event(Native.EVENT_SYSTEM_MENUEND);
        Check(!live.IsVisible, "late END from A cannot reopen over menu B");
        tray = true; source.Flags = 0; Event(Native.EVENT_SYSTEM_MENUEND); Check(!live.IsVisible, "tray survives menu close");
        tray = false; source.Fail = true; Reconcile(); Check(!live.IsVisible, "unknown menu suppresses B");
        source.Fail = false; Event(Native.EVENT_SYSTEM_MENUEND); Check(live.IsVisible, "closed B recovers after failure");
        source.ChangeDuringRead = true; Reconcile(); Check(!live.IsVisible, "context switch during read hides frame");
        source.ChangeDuringRead = false; source.Current = new(b.Handle, b.ProcessId, 222);
        config = enabled with { GarlandsEnabled = false }; Event(Native.EVENT_SYSTEM_MENUEND);
        Check(!live.IsVisible, "late close respects disabled state");
        env.Current = a.Handle; env.CurrentPid = a.ProcessId;
        controller.Update(a, layoutA, true); var old = env.Last!;
        Check(controller.IsVisible && old.Owner == a.Handle && old.Above && old.Safe, "controller first show A");
        controller.Update(a, layoutA, true); controller.Configure(new Settings { Theme = "warmWhite" });
        Check(env.Created == 1 && old.Settings.Theme == "warmWhite", "controller reuses A and configures");
        old.RaiseDpi(); env.Current = b.Handle; env.CurrentPid = b.ProcessId; controller.Update(b, layoutB, true); var current = env.Last!;
        Check(old.Closed && current.Owner == b.Handle && current.Layout == layoutB && controller.IsVisible, "controller A to B closes old and binds new");
        env.Drain(); Check(refreshes == 0 && controller.IsVisible && !current.Closed, "stale A DPI callback cannot alter B");
        current.RaiseDpi(); env.Drain(); Check(refreshes == 1 && controller.IsVisible, "current DPI callback requests refresh"); refreshes = 0;
        controller.Clear("settings"); Check(!controller.IsVisible && current.Closed, "controller clears for own settings");
        controller.Update(b, layoutB, true); Check(controller.IsVisible && env.Last!.Owner == b.Handle, "controller restores current B after settings");
        var dead = env.Last!; dead.Live = false; controller.Update(b, layoutB, true);
        Check(dead.Closed && controller.IsVisible && !ReferenceEquals(dead, env.Last), "destroyed native frame replaced");
        env.Current = IntPtr.Zero; controller.Update(b, layoutB, true); Check(!controller.IsVisible, "destroyed or nonforeground target clears frame");
        env.Current = b.Handle; env.CurrentPid = b.ProcessId; env.FailCreate = true; controller.Update(b, layoutB, true); int beforeRetry = env.Created;
        controller.Update(b, layoutB, true); Check(!controller.IsVisible && env.Created == beforeRetry, "creation failure delays retry");
        env.FailCreate = false; env.Now = env.Now.AddSeconds(5); controller.Update(b, layoutB, true); Check(controller.IsVisible, "creation recovers after delay");
        env.Last!.RaiseDpi(); controller.Dispose(); env.Drain(); Check(refreshes == 0 && !controller.IsVisible, "disposed controller ignores stale callback");
        controller.Update(b, layoutB, true); Check(!controller.IsVisible, "disposed controller refuses new target");
        var env2 = new FakeFrameEnvironment { Current = a.Handle, CurrentPid = a.ProcessId, WrongOrder = true };
        using var failing = new FrameOverlayController(env2, () => { }); failing.Update(a, layoutA, true);
        Check(!failing.IsVisible && env2.Last!.Closed && env2.Last.Places == 2, "wrong final order corrected once then hidden");
        failing.Update(a, layoutA, true);
        Check(env2.Created == 1, "Z-T1 failed correction delays retry");
        env2.Now = env2.Now.AddSeconds(5); env2.WrongOrder = false; env2.Obstructed = true;
        failing.Update(a, layoutA, true);
        Check(!failing.IsVisible, "Z-T1 dialog prevents promotion");
        env2.Obstructed = false; failing.Update(a, layoutA, true);
        Check(failing.IsVisible, "Z-T1 resume after dialog");
        var env3 = new FakeFrameEnvironment { Current = a.Handle, CurrentPid = a.ProcessId, FailPlacement = true };
        using var failingPlace = new FrameOverlayController(env3, () => { }); failingPlace.Update(a, layoutA, true);
        Check(!failingPlace.IsVisible && env3.Last!.Closed, "position failure closes frame");
        env3.Current = b.Handle; env3.CurrentPid = b.ProcessId; env3.FailPlacement = false; failingPlace.Update(b, layoutB, true);
        Check(failingPlace.IsVisible && env3.Last!.Owner == b.Handle, "failure A does not block B");
        var env4 = new FakeFrameEnvironment { Current = a.Handle, CurrentPid = a.ProcessId };
        using var cleanup = new FrameOverlayController(env4, () => { }); cleanup.Update(a, layoutA, true); var failedClose = env4.Last!;
        env4.FailClose = true; env4.Current = b.Handle; env4.CurrentPid = b.ProcessId; cleanup.Update(b, layoutB, true);
        Check(!failedClose.IsVisible && !cleanup.IsVisible && env4.Created == 1, "failed close hides old frame and blocks replacement");
        env4.FailClose = false; cleanup.Update(b, layoutB, true);
        Check(failedClose.Closed && cleanup.IsVisible && env4.Last!.Owner == b.Handle, "cleanup recovers before new target is shown");
        var silentEnv = new FakeFrameEnvironment { Current = a.Handle, CurrentPid = a.ProcessId };
        using var silentCleanup = new FrameOverlayController(silentEnv, () => { }); silentCleanup.Update(a, layoutA, true);
        silentEnv.KeepHandleOnClose = true; silentEnv.Current = b.Handle; silentEnv.CurrentPid = b.ProcessId; silentCleanup.Update(b, layoutB, true);
        Check(!silentCleanup.IsVisible && silentEnv.Created == 1, "close returning without release blocks a duplicate frame");
        silentCleanup.Update(b, layoutB, true); Check(silentEnv.Created == 1, "retry still blocks while old handle remains alive");
        silentEnv.KeepHandleOnClose = false; silentCleanup.Update(b, layoutB, true);
        Check(silentCleanup.IsVisible && silentEnv.Created == 2, "replacement waits for confirmed handle destruction");
        var env5 = new FakeFrameEnvironment { Current = a.Handle, CurrentPid = a.ProcessId, UnsafeOwnerOrStyle = true };
        using var badBinding = new FrameOverlayController(env5, () => { }); badBinding.Update(a, layoutA, true);
        Check(!badBinding.IsVisible && env5.Last!.Closed, "invalid owner or styles are hidden and released");
        env5.UnsafeOwnerOrStyle = false; env5.Now = env5.Now.AddSeconds(5); badBinding.Update(a, layoutA, true);
        Check(badBinding.IsVisible && env5.Last!.Owner == a.Handle, "owner and style failure can recover");
        var invalidSnapshot = a with { Eligible = false }; badBinding.Update(invalidSnapshot, layoutA, true);
        Check(!badBinding.IsVisible, "ineligible window hides frame");
        var fullSnapshot = a with { Fullscreen = true }; badBinding.Update(fullSnapshot, layoutA, true);
        Check(!badBinding.IsVisible, "fullscreen conflict hides frame");
        badBinding.Update(a with { ProcessId = 99 }, layoutA, true); Check(!badBinding.IsVisible, "invalid PID hides frame");
        badBinding.Update(a, layoutA, true); Check(badBinding.IsVisible, "valid restored window recovers frame");
        var env6 = new FakeFrameEnvironment { Current = a.Handle, CurrentPid = a.ProcessId };
        using var hideFailure = new FrameOverlayController(env6, () => { }); hideFailure.Update(a, layoutA, true); var hiding = env6.Last!;
        env6.FailHide = true; hideFailure.Clear("test");
        Check(hiding.Closed && !hideFailure.IsVisible, "close still attempted when hide fails");
        var env7 = new FakeFrameEnvironment { Current = a.Handle, CurrentPid = a.ProcessId };
        using var withMenu = new FrameOverlayController(env7, () => { }); var menuNative = new FakeMenuNative();
        menuNative.Current = new(a.Handle, a.ProcessId, 111); var menuTracker = new MenuStateTracker(menuNative); var choices = new Settings();
        void ReconcileMenu() {
            var state = menuTracker.Read();
            if (VisibilityPolicy.MayUpdateFrame(choices, true, false, state.State, false)) withMenu.Update(a, layoutA, true);
            else withMenu.Clear("menu or settings");
        }
        menuNative.Flags = Native.GUI_INMENUMODE; ReconcileMenu(); Check(!withMenu.IsVisible, "real controller hidden during menu mode");
        menuNative.Flags = 0; ReconcileMenu(); Check(withMenu.IsVisible, "real controller recovers without menu END");
        choices = choices with { GarlandsEnabled = false }; menuNative.Flags = Native.GUI_INMENUMODE; ReconcileMenu(); menuNative.Flags = 0; ReconcileMenu();
        Check(!withMenu.IsVisible, "menu closing cannot override disabled setting");
        long elapsed = 0; int polls = 0;
        Task Pause() { elapsed += 40; return Task.CompletedTask; }
        var immediate = ValidationWait.UntilAsync(() => FocusState.Ready, () => elapsed, Pause, 5000).GetAwaiter().GetResult();
        Check(immediate == FocusState.Ready && elapsed == 0, "validation waiter immediate foreground");
        elapsed = 0; var later = ValidationWait.UntilAsync(() => ++polls >= 4 ? FocusState.Ready : FocusState.Waiting, () => elapsed, Pause, 5000).GetAwaiter().GetResult();
        Check(later == FocusState.Ready && elapsed == 120, "validation waiter delayed foreground including false activation");
        var falseActivation = new FocusEvidence(false, later, elapsed);
        Check(falseActivation.ActivateResult == false && falseActivation.Result == FocusState.Ready, "false activation recorded while actual foreground can succeed");
        elapsed = 0; var missing = ValidationWait.UntilAsync(() => FocusState.Waiting, () => elapsed, Pause, 5000).GetAwaiter().GetResult();
        Check(missing == FocusState.Blocked && elapsed == 5000, "validation waiter deadline blocks missing foreground");
        Check(ValidationWait.Classify(false, new IntPtr(1), new IntPtr(1), IntPtr.Zero) == FocusState.Blocked, "desktop loss blocks foreground scenario");
        Check(ValidationWait.Classify(true, new IntPtr(1), new IntPtr(2), new IntPtr(2)) == FocusState.Fail, "overlay foreground is failure");
        Check(ValidationWait.ExitCode(new[] { "SKIP", "NOT_RUN" }) == 2, "desktop skip has separate exit code");
        Check(ValidationWait.ExitCode(new[] { "BLOCKED", "NOT_RUN" }) == 3 && ValidationWait.ExitCode(new[] { "FAIL", "BLOCKED" }) == 1, "validation result precedence");
        elapsed = 0; var popupTimeout = ValidationWait.UntilAsync(() => FocusState.Waiting, () => elapsed, Pause, 5000).GetAwaiter().GetResult();
        Check(popupTimeout == FocusState.Blocked && ValidationWait.ExitCode(new[] { "PASS", "BLOCKED", "NOT_RUN", "PASS" }) == 3, "unconfirmed popup deadline cannot pass run");
        Check(ValidationWait.ExitCode(new[] { "PASS", "FAIL", "BLOCKED" }) == 1, "cleanup failure cannot be masked by blocked prerequisite");
    }
}

internal sealed class FakeMenuNative : IMenuNative
{
    internal MenuContext Current = new(new IntPtr(1), 11, 111);
    internal uint Flags; internal bool Fail, ChangeDuringRead;
    public MenuContext ReadContext() => Current;
    public bool TryGetMenuInfo(uint thread, out uint flags, out IntPtr owner, out int error) { flags = Flags; owner = new IntPtr(123); error = Fail ? 5 : 0; if (ChangeDuringRead) Current = new(new IntPtr(9), 99, 999); return !Fail; }
}
internal sealed class FakeFrameEnvironment : IFrameEnvironment
{
    internal IntPtr Current; internal uint CurrentPid; internal DateTime Now = new(2026,1,1,0,0,0,DateTimeKind.Utc);
    internal int Created; internal bool FailCreate, FailPlacement, FailClose, FailHide, WrongOrder, UnsafeOwnerOrStyle, KeepHandleOnClose; internal FakeFrameSurface? Last;
    private readonly Queue<Action> queue = new();
    public DateTime UtcNow => Now;
    internal bool Obstructed;
    public bool StillCurrent(WindowSnapshot snapshot, bool checkObstacles) =>
        Current == snapshot.Handle && CurrentPid == snapshot.ProcessId && Current != IntPtr.Zero && !(checkObstacles && Obstructed);
    public IFrameSurface Create(IntPtr owner) { if (FailCreate) throw new InvalidOperationException("create failed"); Created++; return Last = new FakeFrameSurface(this, owner, new IntPtr(100 + Created)); }
    public bool IsSafeAndOwned(IntPtr frame, IntPtr owner) => !UnsafeOwnerOrStyle && Last is { Live: true, Safe: true, Closed: false } && Last.Handle == frame && Last.Owner == owner;
    public bool IsAbove(IntPtr frame, IntPtr owner) => Last is { Above: true, Live: true, Closed: false } && Last.Handle == frame && Last.Owner == owner;
    public void Post(Action action) => queue.Enqueue(action);
    internal void Drain() { while (queue.TryDequeue(out var action)) action(); }
    public void Write(string message) { }
    public void Error(string key, string message) { }
}
internal sealed class FakeFrameSurface(FakeFrameEnvironment env, IntPtr owner, IntPtr handle) : IFrameSurface
{
    internal readonly IntPtr Owner = owner; internal bool Live = true, Safe = true, Above, Closed; internal int Places; internal Native.Rect Bounds; internal Settings Settings = new();
    public IntPtr Handle => handle; public bool IsVisible { get; private set; } public bool HasLiveHandle => Live && !Closed;
    public event Action? DpiChanged;
    internal void RaiseDpi() => DpiChanged?.Invoke();
    public void Configure(Settings settings) => Settings = settings;
    public void Animate(double phase) { }
    internal FrameLayout Layout;
    internal bool Preserved;
    public void Place(FrameLayout layout, bool preserveZOrder) { Layout = layout; Preserved = preserveZOrder; Places++; if (env.FailPlacement) throw new InvalidOperationException("position failed"); Bounds = layout.Bounds; IsVisible = true; Above = !env.WrongOrder; }
    public void Hide() { if (env.FailHide) throw new InvalidOperationException("hide failed"); IsVisible = false; }
    public void Close() { if (env.FailClose) throw new InvalidOperationException("close failed"); if (env.KeepHandleOnClose) return; Closed = true; IsVisible = false; Live = false; }
}
