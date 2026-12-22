using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Point = System.Windows.Point;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Brushes = System.Windows.Media.Brushes;
using Brush = System.Windows.Media.Brush;

namespace GarlandForWindows;

internal sealed class GarlandOverlay : Window
{
    // Configure before the first HWND. Changing individual HwndTargets after creation
    // still retained native handles on repeated window creation (see Performance_0.9).
    internal static void ConfigureRendering() =>
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

    private readonly GarlandVisual visual;
    private IntPtr handle;
    private OverlaySafety? safety;
    internal event Action? OverlayDpiChanged;
    internal IntPtr Handle => handle;
    internal bool HasLiveHandle => handle != IntPtr.Zero && Native.IsWindow(handle);
    internal GarlandOverlay(bool frame, IntPtr owner = default)
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ShowInTaskbar = false; ShowActivated = false; Focusable = false; ResizeMode = ResizeMode.NoResize;
        visual = new GarlandVisual(frame); Content = visual;
        visual.RenderFailed += error => {
            Diagnostics.Error(frame ? "frame-render" : "taskbar-render", $"Overlay render error: {Diagnostics.Describe(error)}");
            Dispatcher.BeginInvoke(() => { if (IsVisible) Hide(); });
        };
        DpiChanged += (_, _) => { visual.InvalidateCache(); OverlayDpiChanged?.Invoke(); };
        if (owner != IntPtr.Zero) new WindowInteropHelper(this).Owner = owner;
        SourceInitialized += (_, _) => {
            handle = new WindowInteropHelper(this).Handle;
            safety = new OverlaySafety(new OverlayInterop(frame), handle);
            safety.Prepare();
        };
    }
    internal void PlaceFrame(FrameLayout layout, bool preserveZOrder)
    {
        visual.SetDrawing(layout.Drawing);
        Place(layout.Bounds, Native.HWND_TOP, preserveZOrder);
    }
    internal void Place(Native.Rect r, IntPtr insertAfter, bool preserveZOrder = false)
    {
        if (r.Width <= 0 || r.Height <= 0) { Hide(); return; }
        if (handle == IntPtr.Zero) new WindowInteropHelper(this).EnsureHandle();
        if (safety == null) { Hide(); throw new InvalidOperationException("Overlay handle was not initialized."); }
        safety.Place(r, insertAfter, () => { if (IsVisible) return false; Show(); return true; }, Hide, preserveZOrder);
    }
    internal void Configure(Settings s) => visual.Configure(s);
    internal void Animate(double phase) => visual.Animate(phase);
}

internal sealed class GarlandVisual(bool frame) : FrameworkElement
{
    private readonly record struct Bulb(Point Position, int Index, int Side, double Distance, ImageBrush Lamp);
    private sealed class Light
    {
        internal readonly SolidColorBrush Fill = new();
        internal readonly RadialGradientBrush Glow = new(Colors.Transparent, Colors.Transparent);

        private ImageSource? sprite;
        internal ImageSource Sprite()
        {
            if (sprite != null) return sprite;
            var drawing = new DrawingVisual();
            using (var context = drawing.RenderOpen()) {
                context.DrawEllipse(Glow, null, new Point(10, 10), 9, 9);
                context.DrawEllipse(Fill, null, new Point(10, 10), 3.5, 4.5);
            }
            var image = new System.Windows.Media.Imaging.RenderTargetBitmap(40, 40, 192, 192, PixelFormats.Pbgra32);
            image.Render(drawing);
            image.Freeze();
            return sprite = image;
        }

        internal void Set(int rgb)
        {
            var c = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            if (Fill.Color == c) return;
            sprite = null;
            Fill.Color = c;
            Glow.GradientStops[0].Color = Color.FromArgb(75, c.R, c.G, c.B);
            Glow.GradientStops[1].Color = Color.FromArgb(0, c.R, c.G, c.B);
        }
    }
    private readonly Light[] lights = Enumerable.Range(0, 6).Select(_ => new Light()).ToArray();
    internal int BulbCount => bulbs.Count;
    private readonly List<Bulb> bulbs = [];
    private readonly List<StreamGeometry> wires = [];
    private Pen wire = MakeWire(1.5);
    private FrameDrawing drawing;
    private Geometry? clip;
    internal void SetDrawing(FrameDrawing value)
    {
        if (drawing == value) return;
        drawing = value;
        InvalidateCache();
    }
    private double cachedWidth = -1, cachedHeight = -1;
    private Settings settings = new();
    internal double Phase { get; set; }
    internal void Animate(double phase)
    {
        Phase = phase;
        // WPF retains the drawing. Only brush properties vary between layout changes.
        if (settings.AnimationMode == "colorCycle") UpdateColors();
        else if (settings.AnimationMode is "twinkle" or "wave") {
            foreach (var b in bulbs)
                b.Lamp.Opacity = Animation.Intensity(settings, phase, b.Index, b.Side, b.Distance);
        }
    }

    private void UpdateColors()
    {
        var colors = Animation.Palette(settings);
        for (int i = 0; i < colors.Length; i++)
            lights[i].Set(settings.AnimationMode == "colorCycle" ? Animation.Cycle(colors, i, Phase) : colors[i]);
    }
    internal event Action<Exception>? RenderFailed;
    internal void InvalidateCache() { cachedWidth = -1; InvalidateVisual(); }
    private static Pen MakeWire(double width) { var pen = new Pen(new SolidColorBrush(Color.FromRgb(20,65,40)), width); pen.Freeze(); return pen; }
    internal void Configure(Settings s)
    {
        if (settings.BulbDensityPercent != s.BulbDensityPercent) cachedWidth = -1;
        if (settings.WireThicknessDip != s.WireThicknessDip) wire = MakeWire(s.WireThicknessDip);
        settings = s;
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        try { DrawGarland(dc); }
        catch (Exception error) { RenderFailed?.Invoke(error); }
    }
    private void DrawGarland(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (frame ? drawing.Mode == FrameMode.Hidden : w < 24 || h < 24) return;
        if (w != cachedWidth || h != cachedHeight) Rebuild(w, h);
        if (clip != null) dc.PushClip(clip);
        foreach (var path in wires) dc.DrawGeometry(null, wire, path);
        var colors = Animation.Palette(settings);
        UpdateColors();
        // Static and cycle use the same brightness across all lights. One layer
        // avoids a full software opacity surface per bulb and leaves the wire alone.
        bool pulse = settings.AnimationMode is "twinkle" or "wave";
        bool dim = !pulse && settings.BrightnessPercent < 100;
        if (dim) dc.PushOpacity(settings.BrightnessPercent / 100.0);
        foreach (var b in bulbs) {
            var light = lights[(b.Index + b.Side) % colors.Length];
            if (pulse) {
                b.Lamp.ImageSource = light.Sprite();
                b.Lamp.Opacity = Animation.Intensity(settings, Phase, b.Index, b.Side, b.Distance);
                dc.DrawRectangle(b.Lamp, null, new Rect(b.Position.X - 10, b.Position.Y - 10, 20, 20));
            } else {
                dc.DrawEllipse(light.Glow, null, b.Position, 9, 9);
                dc.DrawEllipse(light.Fill, null, b.Position, 3.5, 4.5);
            }
        }
        if (dim) dc.Pop();
        if (clip != null) dc.Pop();
    }
    private void Rebuild(double w, double h)
    {
        cachedWidth = w; cachedHeight = h; wires.Clear(); bulbs.Clear();
        var path = new StreamGeometry();
        using (var ctx = path.Open()) {
            if (!frame) {
                ctx.BeginFigure(new Point(12, 12), false, false);
                AddSide(ctx, new Point(12, 12), new Point(w - 12, 12), 0, 0, w - 24);
            } else {
                var dpi = VisualTreeHelper.GetDpi(this);
                Rect Dip(Native.Rect r) => new(r.Left / dpi.DpiScaleX, r.Top / dpi.DpiScaleY,
                    r.Width / dpi.DpiScaleX, r.Height / dpi.DpiScaleY);
                clip = new CombinedGeometry(GeometryCombineMode.Exclude,
                    new RectangleGeometry(Dip(drawing.Clip)), new RectangleGeometry(Dip(drawing.Buttons)));
                clip.Freeze();
                // The right leg runs inside the reserved scrollbar strip's inner edge.
                // Keep the bottom leg at the window edge so clipping cannot create a second taskbar row.
                if (drawing.Mode == FrameMode.Maximized) w = Math.Min(w, Dip(drawing.Clip).Right);
                double i = drawing.InsetDip;
                if (Math.Min(w, h) <= 2 * i) return;
                double r = Math.Min(drawing.RadiusDip, Math.Min(w, h) / 2 - i);
                Point[] corners = [new(i, i), new(w-i, i), new(w-i, h-i), new(i, h-i)];
                Vector[] directions = [new(1,0), new(0,1), new(-1,0), new(0,-1)];
                double arc = Math.PI * r / 2;
                double total = 2 * (w + h - 4 * i - 4 * r) + 4 * arc;
                double offset = 0;
                ctx.BeginFigure(corners[0] + directions[0] * r, false, true);
                for (int side = 0; side < 4; side++) {
                    int next = (side + 1) % 4;
                    AddSide(ctx, corners[side] + directions[side] * r,
                        corners[next] - directions[side] * r, side, offset, total);
                    offset += (corners[next] - corners[side]).Length - 2 * r + arc;
                    if (r > 0) ctx.ArcTo(corners[next] + directions[next] * r, new(r, r),
                        0, false, SweepDirection.Clockwise, true, true);
                }
            }
        }
        path.Freeze(); wires.Add(path);
    }
    private void AddSide(StreamGeometryContext ctx, Point a, Point b, int side, double offset, double total)
    {
        Vector d = b - a; double length = d.Length;
        if (length < 24) { ctx.LineTo(b, true, false); return; }
        d.Normalize(); Vector normal = new(-d.Y, d.X); int count = Math.Max(1, (int)(length / (4200.0 / settings.BulbDensityPercent)));
        for (int i = 0; i < count; i++) {
            double middle = length * (i + .5) / count;
            Point center = a + d * middle;
            ctx.QuadraticBezierTo(center + normal * 3, a + d * (length * (i + 1) / count), true, false);
            // The curve passes through half the control point displacement at t = 0.5.
            var position = center + normal * 1.5;
            bulbs.Add(new Bulb(position, i, side, (offset + middle) / total, new ImageBrush()));
        }
    }
}
