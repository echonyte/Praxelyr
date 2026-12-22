namespace Praxelyr;

internal enum AddResult
{
    Added,
    UpdatedPath,
    AlreadyTracked,
    InvalidPath
}

internal sealed class TrackedRow(TrackedApplication app)
{
    public TrackedApplication App { get; private set; } = app;
    public List<int> Pids { get; } = [];
    public long WorkingSetBytes { get; set; }
    public string? ActualPriority { get; private set; }
    public bool AccessDenied { get; private set; }
    public bool IsRunning => Pids.Count > 0;

    public void UpdateApp(TrackedApplication app) => App = app;

    public bool ApplySnapshot(ProcessMatchSnapshot snapshot)
    {
        var changed = WorkingSetBytes != snapshot.WorkingSetBytes
            || !string.Equals(ActualPriority, snapshot.ActualPriority, StringComparison.Ordinal)
            || AccessDenied != snapshot.AccessDenied
            || !Pids.SequenceEqual(snapshot.Pids);

        if (!changed) return false;

        Pids.Clear();
        Pids.AddRange(snapshot.Pids);
        WorkingSetBytes = snapshot.WorkingSetBytes;
        ActualPriority = snapshot.ActualPriority;
        AccessDenied = snapshot.AccessDenied;
        return true;
    }

    public bool ClearSnapshot()
    {
        if (Pids.Count == 0 && WorkingSetBytes == 0 && ActualPriority is null && !AccessDenied) return false;
        Pids.Clear();
        WorkingSetBytes = 0;
        ActualPriority = null;
        AccessDenied = false;
        return true;
    }
}

internal sealed class AppTracker
{
    public const long AutoTrimCooldownMs = 120_000;

    private readonly SettingsStore settings;
    private readonly Func<string, bool> fileExists;
    private readonly Dictionary<string, long> lastAppAutoTrimTicks = new(StringComparer.OrdinalIgnoreCase);
    private long lastAutoTrimTickMs = -AutoTrimCooldownMs;

    public List<TrackedRow> Rows { get; } = [];

    public AppTracker(SettingsStore settings, Func<string, bool>? fileExists = null)
    {
        this.settings = settings;
        this.fileExists = fileExists ?? File.Exists;
    }

    public void SyncRows()
    {
        var existingByKey = Rows.ToDictionary(r => r.App.GetKey(), StringComparer.OrdinalIgnoreCase);
        Rows.Clear();

        foreach (var app in settings.Applications)
        {
            if (existingByKey.TryGetValue(app.GetKey(), out var existing))
            {
                existing.UpdateApp(app);
                Rows.Add(existing);
            }
            else
            {
                Rows.Add(new TrackedRow(app));
            }
        }
    }

    public AddResult AddApplication(string name, string path, string priority, bool requireFileExists, out string? normalizedKey)
    {
        normalizedKey = null;
        var normalizedPriority = ProcessRules.NormalizePriority(priority);

        if (!string.IsNullOrEmpty(path))
        {
            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(path.Trim());
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return AddResult.InvalidPath;
            }

            if (requireFileExists && !fileExists(fullPath)) return AddResult.InvalidPath;

            var derivedName = !string.IsNullOrWhiteSpace(name) ? name.Trim() : Path.GetFileNameWithoutExtension(fullPath);
            if (string.IsNullOrWhiteSpace(derivedName)) return AddResult.InvalidPath;

            if (settings.Applications.Any(x => string.Equals(x.Path, fullPath, StringComparison.OrdinalIgnoreCase)))
            {
                return AddResult.AlreadyTracked;
            }

            var nameOnlyMatch = settings.Applications.FirstOrDefault(x =>
                string.IsNullOrEmpty(x.Path) && string.Equals(x.Name, derivedName, StringComparison.OrdinalIgnoreCase));
            if (nameOnlyMatch is not null)
            {
                nameOnlyMatch.Path = fullPath;
                normalizedKey = nameOnlyMatch.GetKey();
                return AddResult.UpdatedPath;
            }

            var app = new TrackedApplication
            {
                Name = derivedName,
                Path = fullPath,
                Priority = normalizedPriority
            };
            settings.Applications.Add(app);
            normalizedKey = app.GetKey();
            return AddResult.Added;
        }

        var trimmedName = name.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName)) return AddResult.InvalidPath;

        if (settings.Applications.Any(x =>
                string.Equals(x.Name, trimmedName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(x.GetExeName(), trimmedName, StringComparison.OrdinalIgnoreCase)))
        {
            return AddResult.AlreadyTracked;
        }

        var nameApp = new TrackedApplication
        {
            Name = trimmedName,
            Path = string.Empty,
            Priority = normalizedPriority
        };
        settings.Applications.Add(nameApp);
        normalizedKey = nameApp.GetKey();
        return AddResult.Added;
    }

    public string? RemoveByKey(string key)
    {
        var idx = settings.Applications.FindIndex(x => string.Equals(x.GetKey(), key, StringComparison.OrdinalIgnoreCase));
        if (idx < 0) return null;

        var removedName = settings.Applications[idx].Name;
        settings.Applications.RemoveAt(idx);
        lastAppAutoTrimTicks.Remove(key);
        return removedName;
    }

    public bool ApplySnapshotResults(IReadOnlyDictionary<string, ProcessMatchSnapshot> matches)
    {
        var anyChanged = false;
        foreach (var row in Rows)
        {
            if (matches.TryGetValue(row.App.GetKey(), out var match))
            {
                if (row.ApplySnapshot(match)) anyChanged = true;
            }
            else if (row.ClearSnapshot())
            {
                anyChanged = true;
            }
        }
        return anyChanged;
    }

    public bool ShouldAutoTrim(int usedPercent, bool trimInProgress, long nowTickMs) =>
        settings.AutoTrimEnabled &&
        !trimInProgress &&
        usedPercent >= settings.AutoTrimThresholdPercent &&
        (nowTickMs - lastAutoTrimTickMs >= AutoTrimCooldownMs);

    public void MarkAutoTrimTriggered(long nowTickMs) => lastAutoTrimTickMs = nowTickMs;

    public bool ShouldAutoTrimApp(TrackedRow row, bool trimInProgress, long nowTickMs)
    {
        if (!row.IsRunning || row.App.AutoTrimMb <= 0 || trimInProgress) return false;
        if (row.WorkingSetBytes < row.App.AutoTrimMb * 1024L * 1024L) return false;
        return !lastAppAutoTrimTicks.TryGetValue(row.App.GetKey(), out var lastTick)
            || (nowTickMs - lastTick >= AutoTrimCooldownMs);
    }

    public void MarkAppAutoTrimTriggered(string key, long nowTickMs) => lastAppAutoTrimTicks[key] = nowTickMs;

    public static bool HasPendingChanges(
        TrackedApplication app,
        string priority,
        string ioPriority,
        bool efficiencyMode,
        long? affinityMask,
        bool preventSleep,
        int autoTrimMb) =>
        !string.Equals(ProcessRules.NormalizePriority(app.Priority), ProcessRules.NormalizePriority(priority), StringComparison.Ordinal) ||
        !string.Equals(ProcessRules.NormalizeIoPriority(app.IoPriority), ProcessRules.NormalizeIoPriority(ioPriority), StringComparison.Ordinal) ||
        app.EfficiencyMode != efficiencyMode ||
        app.AffinityMask != affinityMask ||
        app.PreventSleep != preventSleep ||
        ProcessRules.NormalizeAppAutoTrimMb(app.AutoTrimMb) != ProcessRules.NormalizeAppAutoTrimMb(autoTrimMb);
}
