using GarlandForWindows;

internal static class AppearanceScenarios
{
    internal static void Run(Action<bool,string> check, SettingsService service, string path)
    {
        foreach (var theme in Settings.Themes)
        foreach (var mode in Settings.Modes) {
            var s = new Settings { Theme = theme, AnimationMode = mode, BrightnessPercent = 70 };
            double At(double t, double d = 0) => Animation.Intensity(s, t, 0, 0, d);
            var samples = Enumerable.Range(0, 1201).Select(i => At(i / 100.0)).ToArray();
            double min = mode switch { "twinkle" => .55, "wave" => .35, _ => 1 };
            bool ok = Math.Abs(samples.Min() - .7 * min) < .00001 && Math.Abs(samples.Max() - .7) < .00001;
            var palette = Animation.Palette(s);
            ok &= mode switch {
                "twinkle" => Math.Abs(At(0) - At(Math.Tau / 1.7)) < 1e-10 &&
                    At(0) != Animation.Intensity(s, 0, 1, 0, 0),
                "wave" => At(0) == At(6) && At(0) == At(1.5, .25) && At(3) < At(0) &&
                    Math.Abs(At(2, 1) - At(2)) < 1e-10,
                "colorCycle" => palette.Length >= 3 && palette[0] != palette[1] &&
                    Animation.Cycle(palette, 0, 12) == palette[0] &&
                    Animation.Cycle(palette, 0, 11.99999) == palette[0] &&
                    Animation.Cycle(palette, 0, 12.0 / palette.Length) == palette[1] &&
                    !palette.Contains(Animation.Cycle(palette, 0, 6.0 / palette.Length)),
                _ => samples.All(v => v == .7)
            };
            check(ok, $"V-T1 {theme} {mode}");
        }
        var phase = new AnimationPhase();
        phase.Update(1, 100, true);
        phase.Update(3, 25, true);
        phase.Update(7, 200, true);
        phase.Update(8, 200, false);
        phase.Update(100, 100, true);
        check(phase.Seconds == 5, "V-T1 speed changes and hidden interval");

        string legacy = """{"schemaVersion":3,"taskbarScope":"primary","excludedExecutables":["X.exe"],"decorateMaximizedWindows":true,"theme":"coldWhite"}""";
        File.WriteAllText(path, legacy);
        var old = service.Load();
        check(old is { SchemaVersion: 4, TaskbarScope: "primary", DecorateMaximizedWindows: true, Theme: "coldWhite",
            AnimationMode: "twinkle", BulbDensityPercent: 100, WireThicknessDip: 1.5 } &&
            old.ExcludedExecutables.SequenceEqual(["X.exe"]) && File.ReadAllText(path) == legacy, "V-T3 schema 3 read only");
        File.WriteAllText(path, """{"schemaVersion":4,"animationMode":"bad","wireThicknessDip":false,"bulbDensityPercent":[],"theme":"multicolor"}""");
        check(service.Load() is { AnimationMode: "twinkle", WireThicknessDip: 1.5, BulbDensityPercent: 100, Theme: "multicolor" }, "V-T3 isolated fallback");
        File.WriteAllText(path, """{"schemaVersion":4,"animationMode":42,"wireThicknessDip":2.25,"bulbDensityPercent":72.5}""");
        check(service.Load() is { AnimationMode: "twinkle", WireThicknessDip: 2.5, BulbDensityPercent: 75 }, "V-T3 nearest step");
        File.WriteAllText(path, """{"schemaVersion":4,"animationMode":"wave","wireThicknessDip":0,"bulbDensityPercent":200}""");
        var tray = service.Load() with { GarlandsEnabled = false };
        service.Save(tray);
        check(service.Load() is { AnimationMode: "wave", WireThicknessDip: .5, BulbDensityPercent: 150, GarlandsEnabled: false }, "V-T3 tray preserves appearance");
    }
}
