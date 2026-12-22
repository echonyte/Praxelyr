using System.Diagnostics;

namespace Praxelyr;

internal static class AppLog
{
    private const long MaxBytes = 256 * 1024;
    private const long WarnThrottleMs = 10 * 60 * 1000;
    private static readonly object Sync = new();
    private static readonly Dictionary<string, long> LastWarnByKey = new(StringComparer.Ordinal);
    private static readonly string DefaultLogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Praxelyr",
        "logs",
        "error.log");

    public static void Error(string context, Exception ex, string? customPath = null) =>
        Error(context, ex.Message, customPath);

    public static void Error(string context, string message, string? customPath = null) =>
        WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}: {message}", customPath);

    public static void Warn(string key, string message, string? customPath = null)
    {
        var now = Environment.TickCount64;
        var throttleKey = customPath is null ? key : $"{customPath}\0{key}";
        lock (Sync)
        {
            if (LastWarnByKey.TryGetValue(throttleKey, out var last) && now - last < WarnThrottleMs)
            {
                return;
            }
            LastWarnByKey[throttleKey] = now;
        }

        WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] WARN {key}: {message}", customPath);
    }

    private static void WriteLine(string line, string? customPath)
    {
        Debug.WriteLine(line);

        var path = customPath ?? DefaultLogPath;
        lock (Sync)
        {
            try
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                if (File.Exists(path) && new FileInfo(path).Length >= MaxBytes)
                {
                    File.Move(path, path + ".old", overwrite: true);
                }

                File.AppendAllText(path, line + Environment.NewLine);
            }
            catch
            {
                // Logging must never crash the app.
            }
        }
    }
}
