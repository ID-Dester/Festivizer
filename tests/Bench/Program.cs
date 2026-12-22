using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using GarlandForWindows;

internal static partial class Program
{
    [STAThread]
    static void Main(string[] args)
    {
#if !BASELINE
        if (args[0] != "target" && args[0] != "control") GarlandOverlay.ConfigureRendering();
#endif
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) => {
            try {
                if (args[0] == "control") {
                    using var p = Process.GetCurrentProcess();
                    for (int batch = 0; batch < 12; batch++) {
                        if (batch < 7)
                            for (int i = 0; i < 50; i++) {
                                var window = new Window { Width = 100, Height = 100, ShowActivated = false, ShowInTaskbar = false };
                                window.Show();
                                window.Close();
                                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                            }
                        await Task.Delay(batch < 7 ? 400 : 2000);
                        GC.Collect(); GC.WaitForPendingFinalizers();
                        p.Refresh();
                        Console.WriteLine($"{batch} {p.HandleCount} {p.PrivateMemorySize64}");
                    }
                }
                else if (args[0] == "target") await Target();
                else if (args[0] == "motion") await Motion(args[1]);
                else await Resources(args[0], args[1]);
                app.Shutdown();
            } catch (Exception e) { Console.Error.WriteLine(e); app.Shutdown(1); }
        };
        app.Run();
    }

    static async Task Resources(string mode, string marker)
    {
        var settings = new Settings { AnimationMode = mode == "hidden" ? "twinkle" : mode,
            BrightnessPercent = mode == "colorCycle" ? 50 : 100,
            BulbDensityPercent = mode == "wave" ? 150 : 100 };
        var frame = new GarlandOverlay(true);
        var panel = new GarlandOverlay(false);
        var screens = MonitorProvider.Read();
        var primary = screens.Single(m => m.Primary);
        var r = new Native.Rect { Left = 80, Top = 80, Right = 1040, Bottom = 620 };
        var layout = FrameLayoutPolicy.Calculate(new(1, r, false, true, 1), screens, null, new HashSet<string>());
        frame.Configure(settings);
        panel.Configure(settings);
        frame.PlaceFrame(layout, false);
        panel.Place(new() { Left = 0, Top = 20, Right = primary.Bounds.Right, Bottom = 60 }, Native.HWND_TOP);
        bool visible = mode != "hidden";
        if (!visible) { frame.Hide(); panel.Hide(); }
        var watch = Stopwatch.StartNew();
        int ticks = 0;
        AnimationTimer timer = null!;
        timer = new AnimationTimer(Dispatcher.CurrentDispatcher, Tick);
        void Draw(double phase) { frame.Animate(phase); panel.Animate(phase); ticks++; }
        void Tick() => timer.Update(watch.Elapsed.TotalSeconds, settings, visible, Draw, null);
        Tick();
        File.WriteAllText(marker, "ready");
        while (File.Exists(marker) && watch.Elapsed.TotalSeconds < 120) await Task.Delay(500);
        timer.Stop();
        if (frame.IsVisible != visible || panel.IsVisible != visible ||
            (ticks > 0) != (visible && mode != "static")) throw new Exception("Invalid animation state");
        File.WriteAllText(marker + ".ticks", ticks.ToString());
        frame.Close();
        panel.Close();
    }
}
