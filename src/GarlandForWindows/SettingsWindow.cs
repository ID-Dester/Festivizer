using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CheckBox = System.Windows.Controls.CheckBox;
using Button = System.Windows.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;
using ComboBox = System.Windows.Controls.ComboBox;

namespace GarlandForWindows;

internal sealed class SettingsWindow : Window
{
    private readonly GarlandVisual preview = new(false) { Height = 32 };
    private readonly ComboBox mode = new() { Margin = new Thickness(0,4,0,8) };
    private readonly Slider density = new() { Minimum = 50, Maximum = 150, TickFrequency = 5, IsSnapToTickEnabled = true };
    private readonly Slider wire = new() { Minimum = .5, Maximum = 3, TickFrequency = .5, IsSnapToTickEnabled = true, SmallChange = .5, LargeChange = .5 };
    private Settings appearance = new();
    internal event Action? PreviewChanged;
    internal Settings? PreviewSettings => IsVisible && WindowState != WindowState.Minimized ? appearance : null;
    internal void DrawPreview(double seconds)
    {
        preview.Phase = seconds;
        preview.InvalidateVisual();
    }

    private void UpdatePreview()
    {
        speed.IsEnabled = mode.SelectedIndex != 0;
        appearance = current with {
            Theme = Settings.Themes[Math.Max(0, theme.SelectedIndex)],
            AnimationMode = Settings.Modes[Math.Max(0, mode.SelectedIndex)],
            BrightnessPercent = (int)brightness.Value, SpeedPercent = (int)speed.Value,
            BulbDensityPercent = (int)density.Value, WireThicknessDip = wire.Value
        };
        preview.Configure(appearance);
        PreviewChanged?.Invoke();
    }

    private readonly CheckBox taskbar = new() { Content = "Панель задач", Margin = new Thickness(0,4,0,4) };
    private readonly CheckBox frame = new() { Content = "Рамка активного окна", Margin = new Thickness(0,4,0,4) };
    private readonly CheckBox maximized = new() {
        Content = "Показывать рамку на развёрнутых окнах", Margin = new Thickness(16, 0, 0, 8),
        ToolTip = "Для обычных развёрнутых окон. В полноэкранном режиме гирлянда скрывается"
    };
    private readonly CheckBox updatePath = new() { Content = "Обновить путь автозапуска" };
    private readonly CheckBox startup = new() { Content = "Запускать при входе в Windows", Margin = new Thickness(0,8,0,4) };
    private readonly ComboBox theme = new() { Margin = new Thickness(0,4,0,8) };
    private readonly ComboBox scope = new() { Margin = new Thickness(0,4,0,8) };
    private readonly System.Windows.Controls.TextBox excluded = new() { AcceptsReturn = true, Height = 65, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly Slider brightness = new() { Minimum = 10, Maximum = 100, TickFrequency = 5, IsSnapToTickEnabled = true };
    private readonly Slider speed = new() { Minimum = 25, Maximum = 200, TickFrequency = 5, IsSnapToTickEnabled = true };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8,0,4) };
    private readonly Func<Settings, bool, bool?, string?> apply;
    private Settings current;
    private Settings applied;
    private bool reset, startupInitial, startupAvailable, moved;
    private static readonly string[] Names = ["Классическая", "Тёплый белый", "Холодный белый", "Разноцветная"];
    internal SettingsWindow(Settings settings, bool future, Func<Settings, bool, bool?, string?> apply,
        Func<(bool Enabled, bool Moved, string? Error)>? readStartup = null)
    {
        applied = current = settings; this.apply = apply; Title = "Festivizer — Настройки"; Width = 448;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Festivizer.ico"));
        readStartup ??= AutoStartService.Read;
        IsVisibleChanged += (_, _) => PreviewChanged?.Invoke();
        StateChanged += (_, _) => PreviewChanged?.Invoke();
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; ResizeMode = ResizeMode.CanMinimize; ShowInTaskbar = true;
        var panel = new StackPanel { Margin = new Thickness(20) };
        var root = new DockPanel(); Content = root;
        void LimitHeight()
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var info = new Native.MonitorInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf<Native.MonitorInfo>() };
            uint dpi = Native.GetDpiForWindow(handle);
            if (dpi > 0 && Native.GetMonitorInfo(Native.MonitorFromWindow(handle, 2), ref info))
                MaxHeight = Math.Max(180, info.Work.Height * 96.0 / dpi - 16);
        }
        SourceInitialized += (_, _) => LimitHeight();
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(LimitHeight);
        LocationChanged += (_, _) => LimitHeight();
        void Heading(string text) => panel.Children.Add(new TextBlock {
            Text = text, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,10,0,6)
        });
        void Range(Slider slider, string name, string unit)
        {
            var label = new TextBlock { Margin = new Thickness(0,6,0,0) };
            void Caption() => label.Text = $"{name}  {slider.Value:0.#} {unit}";
            System.Windows.Automation.AutomationProperties.SetName(slider, name);
            slider.ValueChanged += (_, _) => { Caption(); UpdatePreview(); };
            Caption();
            panel.Children.Add(label);
            panel.Children.Add(slider);
        }
        Heading("Оформление");
        panel.Children.Add(new TextBlock { Text = "Режим" });
        mode.ItemsSource = new[] { "Постоянное свечение", "Мерцание", "Волна", "Смена цветов" };
        panel.Children.Add(mode);
        panel.Children.Add(new TextBlock { Text = "Тема" });
        theme.ItemsSource = Names;
        panel.Children.Add(theme);
        mode.SelectionChanged += (_, _) => UpdatePreview();
        theme.SelectionChanged += (_, _) => UpdatePreview();
        Range(brightness, "Яркость", "%");
        Range(speed, "Скорость", "%");
        Range(density, "Плотность ламп", "%");
        Range(wire, "Толщина провода", "DIP");
        Heading("Панели и рамка");
        panel.Children.Add(taskbar); panel.Children.Add(frame); panel.Children.Add(maximized);
        frame.Checked += (_, _) => maximized.IsEnabled = true;
        frame.Unchecked += (_, _) => maximized.IsEnabled = false;
        panel.Children.Add(new TextBlock { Text = "Панели задач" }); scope.Items.Add("Все доступные панели"); scope.Items.Add("Только основная"); panel.Children.Add(scope);
        Heading("Исключения и запуск");
        panel.Children.Add(new TextBlock { Text = "Не показывать рамку для приложений (одно имя .exe в строке). Правило действует на все процессы с этим именем.", TextWrapping = TextWrapping.Wrap }); panel.Children.Add(excluded);
        var state = readStartup(); startupInitial = state.Enabled; startupAvailable = state.Error == null; moved = state.Moved;
        startup.IsChecked = state.Enabled; startup.IsEnabled = startupAvailable; panel.Children.Add(startup);
        if (state.Error != null) status.Text = "Автозапуск недоступен: " + state.Error;
        else if (moved) { status.Text = "Путь автозапуска отличается."; panel.Children.Add(updatePath); }
        if (future) status.Text += "\nФайл настроек создан более новой версией. Для сброса выберите «По умолчанию» и примените.";

        var buttons = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0,10,0,0) };
        Button defaults = new() { Content = "По умолчанию", Padding = new Thickness(8,4,8,4), Margin = new Thickness(0,0,8,0) };
        Button ok = new() { Content = "Применить", Padding = new Thickness(8,4,8,4), Margin = new Thickness(0,0,8,0) };
        Button cancel = new() { Content = "Отмена", Padding = new Thickness(8,4,8,4) };
        buttons.Children.Add(defaults); buttons.Children.Add(ok); buttons.Children.Add(cancel); buttons.Margin = new Thickness(8);
        DockPanel.SetDock(buttons, Dock.Bottom); root.Children.Add(buttons);
        DockPanel.SetDock(status, Dock.Bottom);
        status.Margin = new Thickness(14,0,14,0);
        root.Children.Add(status);
        var sample = new Border {
            Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(16,38,60)),
            CornerRadius = new CornerRadius(8), Margin = new Thickness(16,12,16,0), Padding = new Thickness(4,6,4,0),
            Child = preview
        };
        DockPanel.SetDock(sample, Dock.Top);
        root.Children.Add(sample);
        root.Children.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        defaults.Click += (_, _) => { current = new Settings(); Load(current); startup.IsChecked = startupInitial; updatePath.IsChecked = false; reset = true; };
        cancel.IsCancel = true;
        ok.IsDefault = true;
        cancel.Click += (_, _) => Close();
        ok.Click += (_, _) => {
            var lines = excluded.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (!ExecutableRules.TryNormalize(lines, out var names)) { status.Text = "Введите только имена файлов .exe без путей, масок и аргументов."; return; }
            UpdatePreview();
            var draft = appearance with { DecorateMaximizedWindows = maximized.IsChecked == true, TaskbarEnabled = taskbar.IsChecked == true, WindowFrameEnabled = frame.IsChecked == true, TaskbarScope = scope.SelectedIndex == 1 ? "primary" : "all", ExcludedExecutables = names };
            bool desired = startup.IsChecked == true;
            bool? change = startupAvailable && (desired != startupInitial || (desired && moved && updatePath.IsChecked == true)) ? desired : null;
            string? error = apply(draft, reset, change);
            if (error != null) { status.Text = error; var now = readStartup(); if (now.Error == null) { startupInitial = now.Enabled; moved = now.Moved; } return; }
            applied = current = draft; reset = false; startupInitial = desired;
            if (change.HasValue) { moved = false; updatePath.Visibility = Visibility.Collapsed; } status.Text = "Настройки применены.";
        };
        Load(settings);
    }
    private void Load(Settings s)
    {
        mode.SelectedIndex = Array.IndexOf(Settings.Modes, s.AnimationMode);
        density.Value = s.BulbDensityPercent;
        wire.Value = s.WireThicknessDip;
        maximized.IsChecked = s.DecorateMaximizedWindows; maximized.IsEnabled = s.WindowFrameEnabled; taskbar.IsChecked = s.TaskbarEnabled; frame.IsChecked = s.WindowFrameEnabled; scope.SelectedIndex = s.TaskbarScope == "primary" ? 1 : 0; excluded.Text = string.Join(Environment.NewLine, s.ExcludedExecutables); theme.SelectedIndex = Math.Max(0, Array.IndexOf(Settings.Themes, s.Theme)); brightness.Value = s.BrightnessPercent; speed.Value = s.SpeedPercent;
        UpdatePreview();
    }
    internal void SyncTray(Settings s)
    {
        if (applied.TaskbarEnabled != s.TaskbarEnabled) taskbar.IsChecked = s.TaskbarEnabled;
        if (applied.WindowFrameEnabled != s.WindowFrameEnabled) frame.IsChecked = s.WindowFrameEnabled;
        applied = s;
        current = current with { GarlandsEnabled = s.GarlandsEnabled };
    }
}
