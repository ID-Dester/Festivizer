using GarlandForWindows;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class AppearanceTests
{
    internal static void Render()
    {
        var icon = new IconBitmapDecoder(new Uri("pack://application:,,,/Festivizer.ico"),
            BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        foreach (int size in new[] { 16, 20, 24, 32, 48, 256 }) {
            var frame = icon.Frames.Single(f => f.PixelWidth == size && f.PixelHeight == size);
            var pixels = new byte[size * size * 4];
            new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, size * 4, 0);
            foreach (int background in new[] { 15, 245 }) {
                int contrast = 0;
                for (int i = 0; i < pixels.Length; i += 4) {
                    double luma = .0722 * pixels[i] + .7152 * pixels[i+1] + .2126 * pixels[i+2];
                    if (Math.Abs(luma - background) * pixels[i+3] / 255 > 85) contrast++;
                }
                if (contrast < size * size / 10) throw new Exception($"ICO contrast {size} {background}");
            }
        }
        foreach (int dpi in new[] { 96, 120, 144, 168, 192 })
        foreach (FrameMode? mode in new FrameMode?[] { null, FrameMode.Restored, FrameMode.Fitted, FrameMode.Maximized }) {
            double scale = dpi / 96.0;
            int w = (int)(400 * scale), h = (int)(180 * scale);
            var view = new GarlandVisual(mode.HasValue);
            view.RenderFailed += e => throw e;
            VisualTreeHelper.SetRootDpi(view, new DpiScale(scale, scale));
            int top = mode == FrameMode.Maximized ? (int)(48 * scale) : 0;
            int right = mode == FrameMode.Maximized ? w - (int)(20 * scale) : w;
            int bottom = mode == FrameMode.Maximized ? h - (int)(20 * scale) : h;
            if (mode.HasValue) view.SetDrawing(new(mode.Value, (uint)dpi,
                new() { Top = top, Right = right, Bottom = bottom },
                new() { Left = (int)(240 * scale), Right = w, Bottom = (int)(44 * scale) },
                mode == FrameMode.Restored ? 12 : 4, mode == FrameMode.Restored ? 8 : 0));
            int previous = 0, priorWire = 0;
            foreach (int density in new[] { 50, 100, 150 }) {
                view.Configure(new Settings { BulbDensityPercent = density, AnimationMode = "static",
                    WireThicknessDip = density == 50 ? .5 : density == 100 ? 1.5 : 3 });
                view.Measure(new Size(400,180));
                view.Arrange(new Rect(0,0,400,180));
                view.UpdateLayout();
                var bitmap = new RenderTargetBitmap(w,h,dpi,dpi,PixelFormats.Pbgra32);
                bitmap.Render(view);
                byte[] data = new byte[w*h*4];
                bitmap.CopyPixels(data,w*4,0);
                int bulbs = 0, wire = 0;
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) {
                    int i = (y*w+x)*4;
                    if (data[i+3] == 0) continue;
                    if (mode.HasValue && (y < top || y >= bottom || x >= right || (x >= 240*scale && y < 44*scale)))
                        throw new Exception($"V-T2 outside mask {mode} {dpi} {x},{y}");
                    if (data[i+2] > 160 || data[i+1] > 160 || data[i] > 160) bulbs++;
                    if (data[i+1] > data[i+2] && data[i+1] > data[i] && data[i+1] <= 65) wire++;
                }
                if (bulbs == 0 || wire <= priorWire || view.BulbCount <= previous ||
                    (!mode.HasValue && view.BulbCount != (int)(376 / (4200.0 / density))))
                    throw new Exception($"V-T2 {mode} {dpi} {density} pixels={bulbs}/{wire} prior={priorWire} count={view.BulbCount}");
                previous = view.BulbCount;
                priorWire = wire;
            }
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetGuiResources(IntPtr process, uint flags);

    internal static async Task Lifecycle()
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"festivizer-{Guid.NewGuid():N}.json");
        var store = new SettingsService(path);
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        var references = new List<WeakReference>();
        async Task Cycle() {
            var original = store.Load();
            int writes = 0;
            var window = new SettingsWindow(original, false, (s, reset, change) => {
                if (change.HasValue) throw new Exception("Unexpected Run request");
                store.Save(s, reset);
                writes++;
                return null;
            }, () => (true, false, null)) { ShowActivated = false, ShowInTaskbar = false };
            references.Add(new WeakReference(window));
            window.Show();
            await Task.Delay(16);
            var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            try {
                window.SyncTray(original with { TaskbarEnabled = !original.TaskbarEnabled });
                var root = (DockPanel)window.Content;
                root.Children.OfType<StackPanel>().Single().Children.OfType<Button>()
                    .Single(b => b.Content.Equals("Применить")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (writes != 1 || store.Load().TaskbarEnabled == original.TaskbarEnabled)
                    throw new Exception("Tray state lost or duplicate save");
            } finally { window.Close(); }
            if (Native.IsWindow(hwnd)) throw new Exception("Settings HWND survived close");
        }
        try {
            int previousHandles = 0;
            for (int batch = 0; batch <= 3; batch++) {
                for (int i = 0; i < (batch == 0 ? 2 : 30); i++) {
                    if (batch == 1) {
                        var w = new GarlandOverlay(false);
                        w.Place(new Native.Rect { Left = 80, Right = 500, Top = 80, Bottom = 120 }, Native.HWND_TOP);
                        await Task.Delay(16); w.Close();
                    } else await Cycle();
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                }
                await Task.Delay(150);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                await Task.Delay(350);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                process.Refresh();
                int alive = references.Count(r => r.IsAlive);
                Console.WriteLine($"LIFECYCLE {batch} alive={alive} gdi={GetGuiResources(process.Handle,0)} user={GetGuiResources(process.Handle,1)} handles={process.HandleCount} private={process.PrivateMemorySize64} ws={process.WorkingSet64}");
                if (batch == 3 && process.HandleCount > previousHandles + 30)
                    throw new Exception("Sustained handle growth during 30 settings cycles");
                previousHandles = process.HandleCount;
                if (alive > 1 || Application.Current.Windows.OfType<SettingsWindow>().Any())
                    throw new Exception("Retained settings windows");
            }
        } finally { System.IO.File.Delete(path); }
    }

    internal static async Task Preview()
    {
        int ticks = 0;
        var timer = new AnimationTimer(Application.Current.Dispatcher, () => ticks++);
        var live = new Settings { AnimationMode = "static", SpeedPercent = 125 };
        bool visible = true;
        double now = 0;
        int draws = 0;
        Settings? saved = null;
        for (int i = 0; i < 2; i++) {
            var window = new SettingsWindow(live, false, (s, _, change) => {
                if (change.HasValue) throw new Exception("V-T3 unexpected registry request");
                saved = s;
                return null;
            }, () => (true, true, null)) { ShowActivated = false, ShowInTaskbar = false };
            void Refresh() => timer.Update(now++, live, visible, _ => draws++, window);
            window.PreviewChanged += Refresh;
            try {
                window.Show();
                var root = (DockPanel)window.Content;
                var fields = ((StackPanel)root.Children.OfType<ScrollViewer>().Single().Content).Children;
                var mode = fields.OfType<ComboBox>().First();
                var speed = fields.OfType<Slider>().ElementAt(1);
                var preview = (GarlandVisual)root.Children.OfType<Border>().Single().Child;
                if (timer.Running || speed.IsEnabled || speed.Value != 125) throw new Exception("V-T4 static");
                mode.SelectedIndex = 2;
                fields.OfType<Slider>().ElementAt(2).Value = 150;
                window.UpdateLayout();
                if (!timer.Running || !speed.IsEnabled || saved != null || preview.BulbCount < 10)
                    throw new Exception("V-T4 draft or preview cache");
                int before = ticks;
                await Task.Delay(120);
                if (ticks == before) throw new Exception("V-T4 no tick");
                window.WindowState = WindowState.Minimized;
                if (timer.Running) throw new Exception("V-T4 minimized");
                window.WindowState = WindowState.Normal;
                window.SyncTray(live with { TaskbarEnabled = false });
                root.Children.OfType<StackPanel>().Single().Children.OfType<Button>().ElementAt(1)
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (saved is not { TaskbarEnabled: false, AnimationMode: "wave", BulbDensityPercent: 150 })
                    throw new Exception("V-T3 tray draft");
                saved = null;
                mode.SelectedIndex = 0;
                if (timer.Running || draws != 0) throw new Exception("V-T4 static transition");
                mode.SelectedIndex = 3;
            } finally { window.Close(); window.PreviewChanged -= Refresh; }
            if (timer.Running) throw new Exception("V-T4 closed");
        }
        live = live with { AnimationMode = "wave" };
        timer.Update(now++, live, true, _ => draws++, null);
        if (!timer.Running || draws != 1) throw new Exception("V-T4 live");
        timer.Update(now++, live, false, _ => draws++, null);
        if (timer.Running || draws != 1) throw new Exception("V-T4 hidden");
    }
}
