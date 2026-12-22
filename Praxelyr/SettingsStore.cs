using System.Diagnostics;
using System.Security;
using System.Text.Json;
using Microsoft.Win32;

namespace Praxelyr;

public sealed class TrackedApplication
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public string Priority { get; set; } = "Normal";
    public string IoPriority { get; set; } = "Normal";
    public bool EfficiencyMode { get; set; }
    public long? AffinityMask { get; set; }
    public bool PreventSleep { get; set; }
    public int AutoTrimMb { get; set; }

    public string GetKey() => !string.IsNullOrEmpty(Path) ? Path : Name;
    public string GetExeName() => !string.IsNullOrEmpty(Path) ? System.IO.Path.GetFileNameWithoutExtension(Path) : Name;
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly string DefaultFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Praxelyr",
        "settings.json");

    private readonly string filePath;

    public List<TrackedApplication> Applications { get; } = [];
    public bool AutoTrimEnabled { get; set; }
    public int AutoTrimThresholdPercent { get; set; } = ProcessRules.DefaultAutoTrimThreshold;
    public bool CpuGuardEnabled { get; set; }
    public string? LoadWarning { get; private set; }
    public bool IsReadOnlyDueToLoadError { get; private set; }

    public SettingsStore(string? customFilePath = null)
    {
        filePath = customFilePath ?? DefaultFilePath;
        if (!File.Exists(filePath)) return;

        try
        {
            var data = JsonSerializer.Deserialize<SettingsData>(File.ReadAllText(filePath));
            if (data is null) return;

            AutoTrimEnabled = data.AutoTrimEnabled;
            AutoTrimThresholdPercent = ProcessRules.NormalizeAutoTrimThreshold(data.AutoTrimThresholdPercent);
            CpuGuardEnabled = data.CpuGuardEnabled;

            if (data.Applications is null) return;

            var cpuCount = ProcessRules.LogicalProcessorCount;
            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in data.Applications)
            {
                if (raw is null) continue;

                var normalizedPath = NormalizePath(raw.Path);
                var name = raw.Name?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(normalizedPath))
                {
                    name = Path.GetFileNameWithoutExtension(normalizedPath);
                }
                if (string.IsNullOrEmpty(name)) continue;

                var app = new TrackedApplication
                {
                    Name = name,
                    Path = normalizedPath,
                    Priority = ProcessRules.NormalizePriority(raw.Priority),
                    IoPriority = ProcessRules.NormalizeIoPriority(raw.IoPriority),
                    EfficiencyMode = raw.EfficiencyMode,
                    AffinityMask = ProcessRules.NormalizeAffinityMask(raw.AffinityMask, cpuCount),
                    PreventSleep = raw.PreventSleep,
                    AutoTrimMb = ProcessRules.NormalizeAppAutoTrimMb(raw.AutoTrimMb)
                };

                if (seenKeys.Add(app.GetKey()))
                {
                    Applications.Add(app);
                }
            }
        }
        catch (JsonException)
        {
            if (TryBackupCorruptFile())
            {
                LoadWarning = "Bad settings file, made backup";
            }
            else
            {
                IsReadOnlyDueToLoadError = true;
                LoadWarning = "Bad settings file, backup failed (save off)";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            IsReadOnlyDueToLoadError = true;
            LoadWarning = "Can't read settings file (save off)";
        }
    }

    public void Save()
    {
        if (IsReadOnlyDueToLoadError)
        {
            throw new IOException("Settings file could not be read on startup; refusing to overwrite.");
        }

        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        AutoTrimThresholdPercent = ProcessRules.NormalizeAutoTrimThreshold(AutoTrimThresholdPercent);
        var data = new SettingsData
        {
            Applications = [.. Applications],
            AutoTrimEnabled = AutoTrimEnabled,
            AutoTrimThresholdPercent = AutoTrimThresholdPercent,
            CpuGuardEnabled = CpuGuardEnabled
        };
        var temporaryPath = filePath + ".tmp";
        try
        {
            using (var fs = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(fs, data, JsonOptions);
                fs.Flush(flushToDisk: true);
            }
            File.Move(temporaryPath, filePath, true);
        }
        catch
        {
            try
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
            catch (Exception cleanupEx)
            {
                AppLog.Warn("SettingsStore.Save", $"Failed to delete temp settings file: {cleanupEx.Message}");
            }
            throw;
        }
    }

    private bool TryBackupCorruptFile()
    {
        try
        {
            File.Copy(filePath, filePath + ".corrupt", overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("TryBackupCorruptFile", $"TryBackupCorruptFile failed: {ex.Message}");
            return false;
        }
    }

    private static string NormalizePath(string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath)) return string.Empty;
        try
        {
            return Path.GetFullPath(rawPath.Trim());
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return string.Empty;
        }
    }

    private sealed class SettingsData
    {
        public List<TrackedApplication?>? Applications { get; set; }
        public bool AutoTrimEnabled { get; set; }
        public int? AutoTrimThresholdPercent { get; set; }
        public bool CpuGuardEnabled { get; set; }
    }
}

internal static class StartupRegistry
{
    private const string StartupKey = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run";

    public static bool IsEnabled(string appName, string executablePath)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupKey, false);
            return MatchesExecutablePath(key?.GetValue(appName) as string, executablePath);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            AppLog.Warn("StartupRegistry.IsEnabled", $"StartupRegistry.IsEnabled failed: {ex.Message}");
            return false;
        }
    }

    public static bool SetEnabled(string appName, string executablePath, bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupKey, true) ?? Registry.CurrentUser.CreateSubKey(StartupKey);
            if (key is null) return false;

            if (enabled) key.SetValue(appName, $"\"{executablePath}\" --minimized");
            else key.DeleteValue(appName, false);
            return true;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or InvalidOperationException or IOException)
        {
            AppLog.Warn("StartupRegistry.SetEnabled", $"StartupRegistry.SetEnabled failed: {ex.Message}");
            return false;
        }
    }

    public static bool MatchesExecutablePath(string? registryValue, string executablePath)
    {
        if (string.IsNullOrWhiteSpace(registryValue) || string.IsNullOrWhiteSpace(executablePath)) return false;

        var trimmed = registryValue.Trim();
        string extracted;
        if (trimmed.StartsWith('"'))
        {
            var endQuote = trimmed.IndexOf('"', 1);
            if (endQuote <= 1) return false;
            extracted = trimmed[1..endQuote];
        }
        else
        {
            var exeIdx = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx > 0 && (exeIdx + 4 == trimmed.Length || char.IsWhiteSpace(trimmed[exeIdx + 4])))
            {
                extracted = trimmed[..(exeIdx + 4)];
            }
            else
            {
                var space = trimmed.IndexOf(' ');
                extracted = space > 0 ? trimmed[..space] : trimmed;
            }
        }

        try
        {
            return string.Equals(Path.GetFullPath(extracted), Path.GetFullPath(executablePath), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}

internal static class EcoPowerBackupStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly string DefaultFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Praxelyr",
        "eco-backup.json");

    public static void Save(EcoPowerBackup backup, string? customPath = null)
    {
        var path = customPath ?? DefaultFilePath;
        var tempPath = path + ".tmp";
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(fs, backup, JsonOptions);
                fs.Flush(flushToDisk: true);
            }
            File.Move(tempPath, path, true);
        }
        catch (Exception ex)
        {
            AppLog.Error("EcoPowerBackupStore.Save", ex);
            try
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
            catch { }
        }
    }

    public static EcoPowerBackup? TryLoad(string? customPath = null)
    {
        var path = customPath ?? DefaultFilePath;
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<EcoPowerBackup>(File.ReadAllText(path));
        }
        catch (Exception ex)
        {
            AppLog.Error("EcoPowerBackupStore.TryLoad", ex);
            return null;
        }
    }

    public static void Delete(string? customPath = null)
    {
        var path = customPath ?? DefaultFilePath;
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex)
        {
            AppLog.Warn("EcoPowerBackupStore.Delete", $"EcoPowerBackupStore.Delete failed: {ex.Message}");
        }
    }
}

internal sealed record DampenedProcessRecord(
    int Pid,
    long StartTimeTicks,
    int OriginalPriority,
    int? OriginalIo,
    uint? ThrottleControl,
    uint? ThrottleState,
    bool IsEco);

internal static class DampenedProcessStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly string DefaultFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Praxelyr",
        "dampened.json");

    public static void Save(IReadOnlyList<DampenedProcessRecord> records, string? customPath = null)
    {
        var path = customPath ?? DefaultFilePath;
        if (records.Count == 0)
        {
            Delete(path);
            return;
        }

        var tempPath = path + ".tmp";
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(fs, records, JsonOptions);
                fs.Flush(flushToDisk: true);
            }
            File.Move(tempPath, path, true);
        }
        catch (Exception ex)
        {
            AppLog.Error("DampenedProcessStore.Save", ex);
            try
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
            catch { }
        }
    }

    public static List<DampenedProcessRecord> TryLoad(string? customPath = null)
    {
        var path = customPath ?? DefaultFilePath;
        if (!File.Exists(path)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<DampenedProcessRecord>>(File.ReadAllText(path)) ?? [];
        }
        catch (Exception ex)
        {
            AppLog.Error("DampenedProcessStore.TryLoad", ex);
            return [];
        }
    }

    public static void Delete(string? customPath = null)
    {
        var path = customPath ?? DefaultFilePath;
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex)
        {
            AppLog.Warn("DampenedProcessStore.Delete", $"DampenedProcessStore.Delete failed: {ex.Message}");
        }
    }
}
