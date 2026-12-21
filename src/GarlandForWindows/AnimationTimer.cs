using System.Windows.Threading;

namespace GarlandForWindows;

internal sealed class AnimationTimer
{
    private readonly DispatcherTimer timer;
    private readonly AnimationPhase live = new(), preview = new();
    internal bool Running => timer.IsEnabled;

    internal AnimationTimer(Dispatcher dispatcher, Action tick)
    {
        timer = new DispatcherTimer(DispatcherPriority.Render, dispatcher) { Interval = TimeSpan.FromMilliseconds(34) };
        timer.Tick += (_, _) => tick();
    }

    internal void Update(double now, Settings settings, bool visible, Action<double> draw,
        SettingsWindow? window, bool align = false)
    {
        bool animate = visible && settings.AnimationMode != "static";
        var draft = window?.PreviewSettings;
        bool showPreview = draft != null && draft.AnimationMode != "static";
        live.Update(now, settings.SpeedPercent, animate);
        preview.Update(now, draft?.SpeedPercent ?? 0, showPreview);
        if (align) preview.Align(live.Seconds);
        if (animate) draw(live.Seconds);
        if (showPreview) window!.DrawPreview(preview.Seconds);
        timer.IsEnabled = animate || showPreview;
    }

    internal void Stop() => timer.Stop();
}
