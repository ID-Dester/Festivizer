using GarlandForWindows;
using Rect = GarlandForWindows.Native.Rect;

internal static class MaximizedScenarios
{
    internal static void Run()
    {
        static void Check(bool ok, string id)
        {
            if (!ok) throw new Exception(id);
            Console.WriteLine("PASS " + id);
        }
        var bounds = new Rect { Left = -1920, Top = -100, Right = 0, Bottom = 980 };
        var work = bounds with { Bottom = 932 };
        var screen = new MonitorSurface("L", bounds, 96, false, work);
        var other = new MonitorSurface("R", new Rect { Right = 1920, Bottom = 1080 }, 144, true,
            new Rect { Right = 1920, Bottom = 1032 }, 1000);
        const long style = Native.WS_CAPTION | Native.WS_THICKFRAME;
        var target = new WindowSnapshot(1, work, false, true, 11, true, Style: style);
        FrameLayout Place(WindowSnapshot w, MonitorSurface m, bool enabled = true, params string[] busy) =>
            FrameLayoutPolicy.Calculate(w, [m, other], null, busy.ToHashSet(), enabled);
        Check(Place(target, screen, false).Mode == FrameMode.Hidden &&
            Place(target with { Maximized = false }, screen, false).Mode == FrameMode.Fitted, "W-T2 opt-in only");
        foreach (var delta in new[] { -3, -2, 0, 2, 3 }) {
            var r = work with { Left = work.Left + delta, Right = work.Right + delta,
                Top = work.Top + delta, Bottom = work.Bottom + delta };
            var result = Place(target with { Bounds = r }, screen);
            Check(result.Mode == (Math.Abs(delta) <= 2 ? FrameMode.Maximized : FrameMode.Hidden),
                $"W-T2 work tolerance {delta}");
        }
        foreach (long invalid in new[] { 0L, Native.WS_CAPTION, Native.WS_THICKFRAME, 0x80000000L | style })
            Check(Place(target with { Style = invalid }, screen).Mode == FrameMode.Hidden, $"W-T2 style {invalid:X}");
        Check(Place(target with { Fullscreen = true }, screen).Mode == FrameMode.Hidden &&
            Place(target, screen, true, "L").Mode == FrameMode.Hidden &&
            Place(target with { BoundsSource = "fallback" }, screen).Mode == FrameMode.Hidden,
            "W-T2 fullscreen, occupied and fallback");
        var auto = screen with { Work = bounds };
        var zoom = target with { Bounds = bounds };
        Check(FullscreenPolicy.Occupied([auto], [new(bounds,style,true,null,false)], false).Count == 0 &&
            FullscreenPolicy.Occupied([auto], [new(bounds,0,true,null,false)], false).Contains("L") &&
            Place(zoom with { Style = 0 }, auto).Mode == FrameMode.Hidden, "W-T2 Work=Bounds F11 vs ordinary");
        foreach (uint dpi in new uint[] {96,120,144,168,192}) {
            var m = auto with { Dpi = dpi };
            var hidden = Place(zoom, TaskbarPolicy.Reserve(m, null, null), true, "R");
            var opening = Place(zoom, TaskbarPolicy.Reserve(m, 970, null));
            var plain = Place(zoom, TaskbarPolicy.Reserve(m, 932, null));
            var decorated = Place(zoom, TaskbarPolicy.Reserve(m, 932, 900));
            Check(hidden.Mode == FrameMode.Maximized && hidden.Bounds.Equals(bounds) &&
                hidden.Drawing is { InsetDip: 4, RadiusDip: 0 } && hidden.Drawing.Clip.Bottom == 1080 &&
                opening.Drawing.Clip.Bottom == 1070 && plain.Drawing.Clip.Bottom == 1032 &&
                decorated.Drawing.Clip.Bottom == 1000 && decorated.Drawing.Clip.Top == 48 * dpi / 96 &&
                decorated.Drawing.Clip.Right == 1920 - 20 * dpi / 96, $"W-T3 taskbar and safe strips DPI {dpi}");
        }
        var env = new FakeFrameEnvironment { Current = 1, CurrentPid = 11 };
        int requests = 0;
        using var controller = new FrameOverlayController(env, () => requests++);
        string? previous = null;
        var menu = new MenuStateTracker(new FakeMenuNative()).Read();
        var on = new Settings { DecorateMaximizedWindows = true };
        void Apply(Settings s, bool excluded = false) {
            controller.Configure(s);
            VisibilityPolicy.ApplyFrame(controller, s, target, menu, false, [screen], new HashSet<string>(),
                ref previous, excluded, true);
        }
        foreach (var config in new[] { new Settings(), on with { GarlandsEnabled = false }, on with { WindowFrameEnabled = false } }) {
            Apply(config);
            Check(!controller.IsVisible, "W-T2 parent or option disabled");
        }
        Apply(on, true); Check(!controller.IsVisible, "W-T2 excluded");
        Apply(on); Check(controller.IsVisible, "W-T4 full reconcile");
        env.Last!.RaiseDpi();
        new FrameMotion(target, [screen], [], 0).Follow(controller, on, target with { Maximized = false },
            menu, false, ref previous);
        env.Drain();
        Check(!controller.IsVisible && requests == 1, "W-T4 discard old layout, single fresh request despite delayed DPI");
        Apply(on); env.CurrentPid = 12; Apply(on);
        Check(!controller.IsVisible, "W-T4 same HWND changed PID");
    }
}
