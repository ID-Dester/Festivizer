using System.IO;

namespace GarlandForWindows;

internal static class Diagnostics
{
    private static readonly Dictionary<string, DateTime> RecentErrors = new();
    private static readonly Dictionary<string, (string Value, DateTime Time)> RecentStates = new();
    private static readonly string PathName = typeof(Diagnostics).Assembly.GetName().Name != "GarlandForWindows"
        ? Path.Combine(AppContext.BaseDirectory, "test-diagnostics.log")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GarlandForWindows", "diagnostics.log");
    internal static string Describe(Exception error) => $"{error.GetType().Name} 0x{error.HResult:X8}";

    internal static void WriteBuildIdentity()
    {
        try {
            var assembly = typeof(Diagnostics).Assembly;
            string exe = Environment.ProcessPath ?? "unknown";
            string dll = assembly.Location;
            string Hash(string path) => File.Exists(path) ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))) : "unavailable";
            Write($"Start version={assembly.GetName().Version} pid={Environment.ProcessId} exeSha256={Hash(exe)} assemblySha256={Hash(dll)}");
        } catch (Exception e) { Write($"Start identity unavailable: {Diagnostics.Describe(e)}"); }
    }
    internal static void Write(string message)
    {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);
            string line = $"{DateTime.Now:O} {message}{Environment.NewLine}";
            int bytes = System.Text.Encoding.UTF8.GetByteCount(line);
            const int limit = 256 * 1024;
            if (bytes > limit) return;
            if (File.Exists(PathName) && new FileInfo(PathName).Length + bytes > limit)
                File.WriteAllText(PathName, line);
            else File.AppendAllText(PathName, line);
        } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
    internal static void Error(string key, string message)
    {
        lock (RecentErrors) {
            DateTime now = DateTime.UtcNow;
            if (RecentErrors.TryGetValue(key, out var last) && now - last < TimeSpan.FromSeconds(30)) return;
            RecentErrors[key] = now;
        }
        Write(message);
    }
    internal static void State(string key, string message)
    {
        lock (RecentStates) {
            var now = DateTime.UtcNow;
            if (RecentStates.TryGetValue(key, out var last) && last.Value == message && now - last.Time < TimeSpan.FromSeconds(30)) return;
            RecentStates[key] = (message, now);
        }
        Write(message);
    }
}
