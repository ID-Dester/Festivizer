using GarlandForWindows;
using Rect = GarlandForWindows.Native.Rect;

internal static class LayoutScenarios
{
    internal static void Run()
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new Exception(name);
            Console.WriteLine("PASS " + name);
        }
        static Rect R(int l, int t, int r, int b) => new() { Left = l, Top = t, Right = r, Bottom = b };
        var work = R(0, 0, 1920, 1032);
        var main = new MonitorSurface("M", R(0, 0, 1920, 1080), 96, true, work);
        var left = new MonitorSurface("L", R(-1920, -300, 0, 1080), 144, false, R(-1870, -300, 0, 1080));
        MonitorSurface[] screens = [left, main];
        var target = new WindowSnapshot(1, R(300, 180, 1200, 820), false, true, 12);
        var none = new HashSet<string>();
        var nextPrimary = left with { Primary = true };
        Check(MonitorSelection.ForWindow(left.Work, [nextPrimary], main.Key) == nextPrimary &&
            MonitorSelection.ForWindow(main.Work, [nextPrimary], main.Key) == null, "removed display and changed primary");
        for (int i = 0; i < 100; i++) FrameLayoutPolicy.Calculate(target, screens, null, none);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
            if (FrameLayoutPolicy.Calculate(target, screens, null, none).Mode != FrameMode.Restored)
                throw new Exception("Layout changed during allocation probe");
        Check(GC.GetAllocatedBytesForCurrentThread() - before < 16000, "layout allocates under 16 bytes per call");
        string sensitive = "private-user-name";
        Check(!Diagnostics.Describe(new IOException(sensitive)).Contains(sensitive), "diagnostic exception omits private text");
        string log = Path.Combine(AppContext.BaseDirectory, "test-diagnostics.log");
        File.WriteAllText(log, new string('x', 256 * 1024 - 10));
        string key = Guid.NewGuid().ToString();
        Diagnostics.Error(key, "once");
        Diagnostics.Error(key, "repeat");
        Check(new FileInfo(log).Length < 256 && File.ReadAllText(log).EndsWith("once" + Environment.NewLine),
            "diagnostic rotation and duplicate suppression");
        FrameLayout Place(Rect r, string? previous = null, HashSet<string>? busy = null) =>
            FrameLayoutPolicy.Calculate(target with { Bounds = r }, screens, previous, busy ?? none);
        foreach (var r in new[] { R(0,0,960,1032), R(960,0,1920,1032), R(0,0,960,516),
            R(960,0,1920,516), R(0,516,960,1032), R(960,516,1920,1032), R(640,0,1280,1032),
            R(11,60,815,821), R(222,222,711,1032) }) {
            var layout = Place(r);
            Check(layout.Mode == FrameMode.Fitted && layout.Bounds.Equals(r) &&
                layout.Drawing.Clip.Equals(R(0,0,r.Width,r.Height)) && layout.Drawing is { RadiusDip: 0, InsetDip: 4 },
                $"G-T1 fitted {r.Left},{r.Top},{r.Right},{r.Bottom}");
        }
        Check(Place(target.Bounds).Bounds.Equals(R(288,168,1212,832)) &&
            Place(R(12,100,972,900)).Mode == FrameMode.Restored, "G-T1 interior and exact margin");
        foreach (int d in new[] { -3,-2,-1,0,1,2,3 }) {
            var a = Place(R(-600,50,d,550));
            var b = Place(R(-d,50,600,550));
            var mode = d > 2 ? FrameMode.Restored : FrameMode.Fitted;
            Check(a.Mode == mode && b.Mode == mode && (d > 2 ||
                (a.Drawing.Clip.Right == Math.Min(600,600+d) && b.Drawing.Clip.Left == Math.Max(0,d))),
                $"G-T1 both sides of seam {d}");
        }
        foreach (uint dpi in new uint[] {96,120,144,168,192}) {
            screens[0] = left with { Dpi = dpi };
            var a = Place(R(-500,-200,-100,300));
            int margin = (int)dpi / 8;
            Check(a.Mode == FrameMode.Restored && a.Drawing.Dpi == dpi &&
                a.Bounds.Equals(R(-500-margin,-200-margin,-100+margin,300+margin)), $"G-T2 negative XY {dpi}");
        }
        var span = R(-200,100,200,600);
        Check(Place(span,"L").MonitorKey == "L" && Place(span,"M").MonitorKey == "M" &&
            Place(span,"L").Mode == FrameMode.Restored, "G-T2 tie and continuous frame");
        Check(Place(span,null,["L"]).Mode == FrameMode.Hidden &&
            Place(R(-2,100,400,600),null,["L"]).Mode == FrameMode.Fitted, "G-T2 occupancy after clipping");
        var partial = Place(R(-2020,-400,-1000,300));
        Check(partial.Bounds.Left == -2020 && partial.Drawing.Clip is { Left: 150, Top: 100 },
            "G-T2 off desktop and left taskbar clip without moving wire");
        foreach (var invalid in new[] { target with { Maximized = true }, target with { Fullscreen = true },
            target with { BoundsSource = "GetWindowRect" }, target with { Bounds = default },
            target with { Bounds = R(0,0,-1,100) }, target with { Bounds = R(3000,10,3600,400) } })
            Check(FrameLayoutPolicy.Calculate(invalid,screens,null,none).Mode == FrameMode.Hidden, "G-T2 unavailable " + invalid);
        Check(FrameLayoutPolicy.Calculate(target,[main with { Dpi = 0 }],null,none).Mode == FrameMode.Hidden &&
            FrameLayoutPolicy.Calculate(target,[main with { Work = default }],null,none).Mode == FrameMode.Hidden,
            "G-T2 missing DPI or Work");
        Check(FrameLayoutPolicy.Calculate(target with { SquareCorners = true },screens,null,none).Drawing.RadiusDip == 0 &&
            Place(target.Bounds).Drawing.RadiusDip == 8, "G-T3 square preference");
        Check(FrameLayoutPolicy.Calculate(target,[main with { Work = R(300,0,1920,1032) }],null,none).Mode == FrameMode.Fitted,
            "G-T3 Work changes mode at constant window size");
    }
}
