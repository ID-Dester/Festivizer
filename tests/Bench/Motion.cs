using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using GarlandForWindows;

internal static partial class Program
{
    static async Task Target()
    {
        var window = new Window { Width = 480, Height = 300, Left = 80, Top = 100, ShowActivated = false };
        window.Show();
        Console.WriteLine(new WindowInteropHelper(window).Handle);
        await Task.WhenAny(Task.Run(Console.ReadLine), Task.Delay(30000));
        window.Close();
    }

    // Only the child is eligible. Keep the user's foreground window out of this workload.
    sealed class EnvironmentAdapter(nint target, uint pid, Dispatcher dispatcher) : IFrameEnvironment
    {
        readonly WpfFrameEnvironment native = new(dispatcher);
        public IFrameSurface? Surface;
        public DateTime UtcNow => DateTime.UtcNow;
        public bool StillCurrent(WindowSnapshot s, bool obstacles) => s.Handle == target && s.ProcessId == pid &&
            Native.IsWindowVisible(target) && Native.GetWindowThreadProcessId(target, out var current) != 0 && current == pid;
        public IFrameSurface Create(nint owner) => Surface = native.Create(owner);
        public bool IsSafeAndOwned(nint frame, nint owner) => native.IsSafeAndOwned(frame, owner);
        public bool IsAbove(nint frame, nint owner) => native.IsAbove(frame, owner);
        public void Post(Action action) => native.Post(action);
        public void Write(string message) { }
        public void Error(string key, string message) => Console.Error.WriteLine(message);
    }

    static async Task Motion(string path)
    {
        using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "target") {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardInput = true
        })!;
        try {
            var h = (nint)long.Parse((await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)))!);
            uint thread = Native.GetWindowThreadProcessId(h, out uint pid);
            if (pid != child.Id) throw new Exception("Target mismatch");
            await Task.Delay(250);
            var dispatcher = Dispatcher.CurrentDispatcher;
            var env = new EnvironmentAdapter(h, pid, dispatcher);
            using var frame = new FrameOverlayController(env, () => { });
            var screens = MonitorProvider.Read();
            var occupied = new HashSet<string>();
            var settings = new Settings();
            var menu = new MenuSnapshot(new(h, pid, thread), MenuState.Closed, 0, 0);
            string? previous = null;
            WindowSnapshot Read() => WindowTracker.Read(h, Environment.ProcessId, false);
            FrameLayout Layout(WindowSnapshot s) => FrameLayoutPolicy.Calculate(s, screens, previous, occupied);
            var initial = Read();
            frame.Update(initial, Layout(initial), true);
            if (!frame.IsVisible) throw new Exception("No initial frame");
            var motion = new FrameMotion(initial, screens, occupied, Environment.TickCount64);
            await Task.Delay(150);
            for (int i = 0; i < 1000; i++) Layout(initial);
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++)
                if (Layout(initial).Mode == FrameMode.Hidden) throw new Exception("Invalid layout");
            double layoutBytes = (GC.GetAllocatedBytesForCurrentThread() - allocated) / 10000.0;
            var rows = new List<object>();
            var clock = Stopwatch.StartNew();
            double Now() => clock.Elapsed.TotalMilliseconds;
            int seq = 0, events = 0, processed = 0, confirmed = 0;
            double batch = 0, command = 0, received = 0, settled = 0;
            int Error(Native.Rect expected) {
                if (!frame.IsVisible || !Native.GetWindowRect(env.Surface!.Handle, out var actual))
                    throw new Exception("Frame disappeared");
                return new[] { actual.Left - expected.Left, actual.Right - expected.Right,
                    actual.Top - expected.Top, actual.Bottom - expected.Bottom }.Max(x => Math.Abs(x));
            }
            void Follow() {
                processed++;
                double start = Now();
                long before = GC.GetAllocatedBytesForCurrentThread();
                var current = Read();
                bool refresh = !motion.Matches(h, Environment.TickCount64);
                if (refresh) {
                    screens = MonitorProvider.Read();
                    VisibilityPolicy.ApplyFrame(frame, settings, current, menu, false, screens, occupied, ref previous, false, true);
                    motion = new FrameMotion(current, screens, occupied, Environment.TickCount64);
                } else motion.Follow(frame, settings, current, menu, false, ref previous);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                double placed = Now();
                int error = Error(Layout(Read()).Bounds);
                double end = Now();
                if (error <= 1 && confirmed != seq) { confirmed = seq; settled = end - command; }
                rows.Add(new { seq, batch, command, received, start, placed, end, bytes, error, refresh });
            }
            using var scheduler = new RefreshScheduler(a => dispatcher.BeginInvoke(a, DispatcherPriority.Render), Follow);
            Native.WinEventProc callback = (_, ev, hwnd, obj, id, _, _) => {
                if (hwnd != h || !WinEventRouter.IsWindowObject(obj, id) || seq == 0) return;
                events++;
                received = Now();
                scheduler.Request();
            };
            const uint location = Native.EVENT_OBJECT_LOCATIONCHANGE;
            var hook = Native.SetWinEventHook(location, location, 0, callback, pid, thread, Native.WINEVENT_OUTOFCONTEXT);
            if (hook == 0) throw new Exception("Hook failed");
            try {
                var other = screens.FirstOrDefault(m => !m.Primary);
                int x = screens.Count > 1 ? other.Work.Left + 70 : 740;
                int y = screens.Count > 1 ? other.Work.Top + 100 : 240;
                for (seq = 1; seq <= 120; seq++) {
                    double t = 1 - Math.Abs(60 - seq) / 60.0;
                    if (child.HasExited) throw new Exception("Target exited");
                    command = Now();
                    if (seq % 3 == 1) batch = command;
                    if (!Native.SetWindowPos(h, 0, 80 + (int)((x-80)*t), 100 + (int)((y-100)*t),
                        seq is >= 46 and <= 76 ? 580 : 480, 300, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE))
                        throw new Exception("Move failed");
                    // Three commands per dispatcher turn exercise coalescing.
                    if (seq % 3 == 0) await Task.Delay(16);
                }
                seq = 120;
                await Task.Delay(250);
                int finalError = Error(Layout(Read()).Bounds);
                if (confirmed != seq || finalError > 1 || Application.Current.Windows.OfType<GarlandOverlay>().Count() != 1 ||
                    Native.GetForegroundWindow() == env.Surface!.Handle) throw new Exception("Unstable frame");
                scheduler.Request();
                scheduler.Dispose();
                frame.Dispose();
                int count = processed;
                await Task.Delay(100);
                if (count != processed || env.Surface.HasLiveHandle) throw new Exception("Stale callback or frame");
                File.WriteAllText(path, JsonSerializer.Serialize(new { layoutBytes, screens, events, processed, settled, finalError, rows },
                    new JsonSerializerOptions { IncludeFields = true }));
            } finally { Native.UnhookWinEvent(hook); GC.KeepAlive(callback); }
        } finally {
            child.StandardInput.Close();
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
        }
    }
}
