using System.Text.Json;
using System.IO;

namespace GarlandForWindows;

internal sealed record Settings
{
    public int SchemaVersion { get; init; } = 4;
    public string AnimationMode { get; init; } = "twinkle";
    public int BulbDensityPercent { get; init; } = 100;
    public double WireThicknessDip { get; init; } = 1.5;
    internal static readonly string[] Modes = ["static", "twinkle", "wave", "colorCycle"];
    public bool GarlandsEnabled { get; init; } = true;
    public bool TaskbarEnabled { get; init; } = true;
    public bool WindowFrameEnabled { get; init; } = true;
    public bool DecorateMaximizedWindows { get; init; }
    public string Theme { get; init; } = "classicChristmas";
    public int BrightnessPercent { get; init; } = 100;
    public int SpeedPercent { get; init; } = 100;
    public string TaskbarScope { get; init; } = "all";
    public string[] ExcludedExecutables { get; init; } = [];
    internal static readonly string[] Themes = ["classicChristmas", "warmWhite", "coldWhite", "multicolor"];
}

internal sealed class SettingsService(string path)
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
    internal bool FutureVersion { get; private set; }
    internal static SettingsService CreateDefault() => new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GarlandForWindows", "settings.json"));
    internal Settings Load()
    {
        if (!File.Exists(path)) return new();
        try {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new JsonException("Expected an object.");
            int version = root.TryGetProperty("schemaVersion", out var v) ? v.GetInt32() : 1;
            if (version > 4) { FutureVersion = true; return new(); }
            var fields = System.Text.Json.Nodes.JsonNode.Parse(root.GetRawText())!.AsObject();
            if (version < 2) {
                fields.Remove("taskbarScope");
                fields.Remove("excludedExecutables");
            }
            if (version < 3 || fields["decorateMaximizedWindows"]?.GetValueKind() != JsonValueKind.True)
                fields.Remove("decorateMaximizedWindows");
            double Number(string key, double fallback, double min, double max, double step)
            {
                if (version < 4 || !root.TryGetProperty(key, out var field) || field.ValueKind != JsonValueKind.Number)
                    return fallback;
                return Math.Round(Math.Clamp(field.GetDouble(), min, max) / step, MidpointRounding.AwayFromZero) * step;
            }
            if (version < 4 || fields["animationMode"]?.GetValueKind() != JsonValueKind.String ||
                !Settings.Modes.Contains(fields["animationMode"]!.GetValue<string>()))
                fields.Remove("animationMode");
            fields["bulbDensityPercent"] = (int)Number("bulbDensityPercent", 100, 50, 150, 5);
            fields["wireThicknessDip"] = Number("wireThicknessDip", 1.5, .5, 3, .5);
            var s = fields.Deserialize<Settings>(Options) ?? throw new JsonException("Empty settings.");
            if (!ExecutableRules.TryNormalize(s.ExcludedExecutables ?? [], out var excluded)) throw new JsonException("Invalid executable exclusion.");
            return s with { SchemaVersion = 4, TaskbarScope = version < 2 ? "primary" : s.TaskbarScope is "all" or "primary" ? s.TaskbarScope : "all", ExcludedExecutables = version < 2 ? [] : excluded, Theme = Settings.Themes.Contains(s.Theme) ? s.Theme : "classicChristmas", BrightnessPercent = Math.Clamp(s.BrightnessPercent, 10, 100), SpeedPercent = Math.Clamp(s.SpeedPercent, 25, 200) };
        } catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or OverflowException) {
            try { File.Copy(path, Path.Combine(Path.GetDirectoryName(path)!, "settings.invalid.json"), true); } catch (Exception copyError) when (copyError is IOException or UnauthorizedAccessException) { Diagnostics.Write($"Could not back up settings: {Diagnostics.Describe(copyError)}"); }
            Diagnostics.Write($"Invalid settings: {Diagnostics.Describe(ex)}"); return new();
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Diagnostics.Write($"Could not read settings: {Diagnostics.Describe(ex)}"); return new(); }
    }
    internal void Save(Settings value, bool allowReset = false)
    {
        if (FutureVersion && !allowReset) throw new InvalidOperationException("Файл настроек создан более новой версией. Для сохранения выберите «По умолчанию» и примените сброс.");
        if (value.TaskbarScope is not ("all" or "primary") || !ExecutableRules.TryNormalize(value.ExcludedExecutables, out var excluded)) throw new InvalidOperationException("Некорректный список исключений или выбор панелей.");
        value = value with { SchemaVersion = 4, ExcludedExecutables = excluded };
        string dir = Path.GetDirectoryName(path)!; Directory.CreateDirectory(dir);
        string temp = Path.Combine(dir, $"settings.{Guid.NewGuid():N}.tmp");
        try { File.WriteAllText(temp, JsonSerializer.Serialize(value, Options)); File.Move(temp, path, true); FutureVersion = false; }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

internal static class ExecutableRules
{
    internal static bool TryNormalize(IEnumerable<string> values, out string[] result)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string? item in values) {
            string name = item?.Trim() ?? "";
            if (name.Length <= 4 || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || name.Contains(".exe ", StringComparison.OrdinalIgnoreCase) || name.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) >= 0 || name.Any(char.IsControl)) { result = []; return false; }
            names.Add(name);
        }
        result = names.ToArray(); return true;
    }
}
