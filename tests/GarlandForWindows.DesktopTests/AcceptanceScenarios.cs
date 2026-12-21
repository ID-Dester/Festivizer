using GarlandForWindows;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

internal static class AcceptanceScenarios
{
    internal static void SettingsDraft()
    {
        Settings? saved = null;
        bool? startup = null;
        var original = new Settings();
        var window = new SettingsWindow(original, false, (s, _, change) => {
            saved = s; startup = change; return null;
        }, () => (true, false, null));
        var root = (DockPanel)window.Content;
        var fields = ((StackPanel)((ScrollViewer)root.Children.OfType<ScrollViewer>().Single()).Content).Children.OfType<CheckBox>();
        var option = fields.Single(c => c.Content.Equals("Показывать рамку на развёрнутых окнах"));
        void Click(string name) => ((StackPanel)root.Children[0]).Children.OfType<Button>()
            .Single(b => b.Content.Equals(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!option.IsEnabled || option.IsChecked != false) throw new Exception("Invalid default option");
        option.IsChecked = true;
        window.SyncTray(original with { WindowFrameEnabled = false });
        if (option.IsEnabled || option.IsChecked != true) throw new Exception("Tray erased draft");
        window.SyncTray(original);
        Click("Применить");
        if (!option.IsEnabled || saved?.DecorateMaximizedWindows != true || startup != null)
            throw new Exception("Unexpected settings or startup request");
        Click("По умолчанию");
        Click("Отмена");
        if (option.IsChecked != false || !saved.DecorateMaximizedWindows) throw new Exception("Cancel changed applied settings");
    }

    internal static async Task Windows(Window a, FrameOverlayController controller,
        ObservingEnvironment env, Action<bool,string,string> check)
    {
        const string phase = "controller";
        var first = new WindowInteropHelper(a).Handle;
        string? previous = null;
        void Sync(IntPtr h, bool enabled, FrameMode mode)
        {
            if (Native.GetForegroundWindow() != h)
                throw new ScenarioException("BLOCKED", phase, "foreground changed during window transitions");
            var snapshot = WindowTracker.Read(h, 0);
            var screens = MonitorProvider.Read();
            var options = new Settings { DecorateMaximizedWindows = enabled };
            controller.Configure(options);
            var layout = FrameLayoutPolicy.Calculate(snapshot, screens, previous, new HashSet<string>(), enabled);
            VisibilityPolicy.ApplyFrame(controller, options, snapshot, new MenuStateTracker(new MenuNative()).Read(),
                false, screens, new HashSet<string>(), ref previous, false, true);
            if (layout.Mode != mode || controller.IsVisible != (mode != FrameMode.Hidden))
                throw new Exception($"Expected {mode}, got {layout.Mode} {layout.Reason}, visible={controller.IsVisible}, style={snapshot.Style:X}, bounds={snapshot.Bounds.Left},{snapshot.Bounds.Top},{snapshot.Bounds.Right},{snapshot.Bounds.Bottom}");
            if (mode == FrameMode.Hidden) return;
            var frame = env.Last!.Handle;
            if (!env.IsSafeAndOwned(frame,h) || !env.IsAbove(frame,h) || Native.GetForegroundWindow() != h ||
                !Native.GetWindowRect(frame, out var actual) || !actual.Equals(layout.Bounds))
                throw new Exception("Wrong frame binding, position, order or focus");
        }
        async Task Change(WindowState state)
        {
            a.WindowState = state;
            await a.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            await Task.Delay(100);
        }
        var prior = env.Last!;
        await Change(WindowState.Maximized);
        Sync(first, false, FrameMode.Hidden);
        check(!prior.HasLiveHandle, phase, "Z-T2 maximize disabled releases previous HWND");
        Sync(first, true, FrameMode.Maximized);
        check(controller.IsVisible, phase, "Z-T2 maximize enabled confirms native bounds, owner, focus and order");
        var zoom = env.Last!;
        Sync(first, false, FrameMode.Hidden);
        check(!zoom.HasLiveHandle, phase, "Z-T2 disable in place");
        Sync(first, true, FrameMode.Maximized);
        await Change(WindowState.Normal);
        Sync(first, true, FrameMode.Restored);
        prior = env.Last!;
        var b = new Window { Width = 350, Height = 230, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        try {
            b.Show(); b.Activate();
            await Task.Delay(80);
            var second = new WindowInteropHelper(b).Handle;
            Sync(second, true, FrameMode.Restored);
            check(!prior.HasLiveHandle && first != second, phase, "Z-T2 A to B releases old owner");
            prior = env.Last!;
        } finally { b.Close(); }
        a.Activate();
        await Task.Delay(80);
        Sync(first, true, FrameMode.Restored);
        check(!prior.HasLiveHandle, phase, "Z-T2 B to A rebinds after close");
        prior = env.Last!;
        await Change(WindowState.Minimized);
        VisibilityPolicy.ApplyFrame(controller, new Settings(), WindowTracker.Read(first, 0),
            new MenuStateTracker(new MenuNative()).Read(), false, MonitorProvider.Read(), new HashSet<string>(),
            ref previous, false, true);
        check(!controller.IsVisible && !prior.HasLiveHandle, phase, "Z-T2 minimize clears frame");
        await Change(WindowState.Normal);
        a.Activate();
        Sync(first, false, FrameMode.Restored);
    }
}
