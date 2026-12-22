using System.ComponentModel;
using System.Diagnostics;

namespace Praxelyr;

internal static class SystemProcessFilter
{
    private static readonly HashSet<string> ProtectedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Idle", "System", "Registry", "smss", "csrss", "wininit", "winlogon",
        "services", "lsass", "svchost", "dwm", "audiodg", "explorer", "fontdrvhost",
        "sihost", "ctfmon", "conhost", "dashost", "wlanext", "MsMpEng",
        "SecurityHealthService", "SearchHost", "StartMenuExperienceHost",
        "ShellExperienceHost", "TextInputHost", "Praxelyr"
    };

    public static bool IsProtectedProcessName(string? name) =>
        string.IsNullOrWhiteSpace(name) || ProtectedNames.Contains(name);
}

internal readonly record struct ProcessCpuReading(
    int Pid,
    long StartTimeTicks,
    string Name,
    long TotalProcessorMs,
    ProcessPriorityClass Priority,
    bool IsTrackedByUser);

internal readonly record struct CpuGuardAction(
    int Pid,
    long StartTimeTicks,
    ProcessPriorityClass TargetPriority,
    bool IsRestrain);

internal sealed class CpuGuardEngine
{
    public const double RestrainThresholdPercent = 22.0;
    public const double ReleaseThresholdPercent = 10.0;
    public const int HighTicksToRestrain = 2;
    public const int LowTicksToRelease = 2;

    private sealed class SampleState(long startTimeTicks, long totalProcessorMs, long wallTickMs)
    {
        public long StartTimeTicks { get; set; } = startTimeTicks;
        public long TotalProcessorMs { get; set; } = totalProcessorMs;
        public long WallTickMs { get; set; } = wallTickMs;
        public int HighStreak { get; set; }
        public int LowStreak { get; set; }
    }

    private readonly record struct RestrainedEntry(long StartTimeTicks, ProcessPriorityClass OriginalPriority);

    private readonly Dictionary<int, SampleState> samples = [];
    private readonly Dictionary<int, RestrainedEntry> restrained = [];

    public int RestrainedCount => restrained.Count;

    public List<CpuGuardAction> EvaluateTick(
        IReadOnlyList<ProcessCpuReading> readings,
        int foregroundPid,
        int selfPid,
        int processorCount,
        long nowTickMs)
    {
        var actions = new List<CpuGuardAction>();
        var livePids = new HashSet<int>(readings.Count);
        var cpus = Math.Max(1, processorCount);

        foreach (var r in readings)
        {
            livePids.Add(r.Pid);
            if (r.StartTimeTicks == 0)
            {
                samples.Remove(r.Pid);
                restrained.Remove(r.Pid);
                continue;
            }

            if (restrained.TryGetValue(r.Pid, out var existingRestrained) && existingRestrained.StartTimeTicks != r.StartTimeTicks)
            {
                restrained.Remove(r.Pid);
                existingRestrained = default;
            }

            var hasSample = samples.TryGetValue(r.Pid, out var sample) && sample.StartTimeTicks == r.StartTimeTicks;
            double? cpuPercent = null;
            if (hasSample)
            {
                var deltaWallMs = nowTickMs - sample!.WallTickMs;
                if (deltaWallMs >= 200)
                {
                    var deltaProcMs = Math.Max(0, r.TotalProcessorMs - sample.TotalProcessorMs);
                    cpuPercent = deltaProcMs / (deltaWallMs * (double)cpus) * 100.0;
                    sample.TotalProcessorMs = r.TotalProcessorMs;
                    sample.WallTickMs = nowTickMs;
                }
            }
            else
            {
                sample = new SampleState(r.StartTimeTicks, r.TotalProcessorMs, nowTickMs);
                samples[r.Pid] = sample;
            }

            if (restrained.TryGetValue(r.Pid, out var active))
            {
                if (r.Pid == foregroundPid || r.IsTrackedByUser || SystemProcessFilter.IsProtectedProcessName(r.Name))
                {
                    restrained.Remove(r.Pid);
                    sample!.HighStreak = 0;
                    sample.LowStreak = 0;
                    actions.Add(new CpuGuardAction(r.Pid, r.StartTimeTicks, active.OriginalPriority, IsRestrain: false));
                    continue;
                }

                if (cpuPercent.HasValue)
                {
                    if (cpuPercent.Value < ReleaseThresholdPercent)
                    {
                        sample!.LowStreak++;
                        if (sample.LowStreak >= LowTicksToRelease)
                        {
                            restrained.Remove(r.Pid);
                            sample.HighStreak = 0;
                            sample.LowStreak = 0;
                            actions.Add(new CpuGuardAction(r.Pid, r.StartTimeTicks, active.OriginalPriority, IsRestrain: false));
                        }
                    }
                    else
                    {
                        sample!.LowStreak = 0;
                    }
                }
                continue;
            }

            if (r.Pid is 0 or 4 ||
                r.Pid == selfPid ||
                r.Pid == foregroundPid ||
                r.IsTrackedByUser ||
                SystemProcessFilter.IsProtectedProcessName(r.Name) ||
                r.Priority != ProcessPriorityClass.Normal)
            {
                sample!.HighStreak = 0;
                continue;
            }

            if (!cpuPercent.HasValue) continue;

            if (cpuPercent.Value >= RestrainThresholdPercent)
            {
                sample!.HighStreak++;
                if (sample.HighStreak >= HighTicksToRestrain)
                {
                    restrained[r.Pid] = new RestrainedEntry(r.StartTimeTicks, r.Priority);
                    sample.HighStreak = 0;
                    sample.LowStreak = 0;
                    actions.Add(new CpuGuardAction(r.Pid, r.StartTimeTicks, ProcessPriorityClass.BelowNormal, IsRestrain: true));
                }
            }
            else
            {
                sample!.HighStreak = 0;
            }
        }

        if (samples.Count > livePids.Count)
        {
            foreach (var pid in samples.Keys.ToList())
            {
                if (!livePids.Contains(pid)) samples.Remove(pid);
            }
        }
        if (restrained.Count > 0)
        {
            foreach (var pid in restrained.Keys.ToList())
            {
                if (!livePids.Contains(pid)) restrained.Remove(pid);
            }
        }

        return actions;
    }

    public bool TryReleasePid(int pid, out CpuGuardAction action)
    {
        if (restrained.TryGetValue(pid, out var entry))
        {
            restrained.Remove(pid);
            if (samples.TryGetValue(pid, out var sample))
            {
                sample.HighStreak = 0;
                sample.LowStreak = 0;
            }
            action = new CpuGuardAction(pid, entry.StartTimeTicks, entry.OriginalPriority, IsRestrain: false);
            return true;
        }
        action = default;
        return false;
    }

    public List<(int Pid, long StartTimeTicks, ProcessPriorityClass OriginalPriority)> GetRestrainedSnapshot()
    {
        var snapshot = new List<(int, long, ProcessPriorityClass)>(restrained.Count);
        foreach (var (pid, entry) in restrained)
        {
            snapshot.Add((pid, entry.StartTimeTicks, entry.OriginalPriority));
        }
        return snapshot;
    }

    public List<CpuGuardAction> ReleaseAll()
    {
        var actions = new List<CpuGuardAction>(restrained.Count);
        foreach (var (pid, entry) in restrained)
        {
            actions.Add(new CpuGuardAction(pid, entry.StartTimeTicks, entry.OriginalPriority, IsRestrain: false));
        }
        restrained.Clear();
        samples.Clear();
        return actions;
    }
}

internal sealed class SystemTuner
{
    private readonly record struct EcoDampenedEntry(
        long StartTimeTicks,
        ProcessPriorityClass OriginalPriority,
        int? OriginalIo,
        uint? ThrottleControl,
        uint? ThrottleState);

    // Lock ordering: always acquire lifecycleLock BEFORE sync.
    // RestrainedCount/IsEcoActive only touch sync so UI reads never block on Win32 calls.
    private readonly object lifecycleLock = new();
    private readonly object sync = new();
    private readonly CpuGuardEngine cpuGuard = new();
    private readonly Dictionary<int, EcoDampenedEntry> ecoDampened = [];
    private readonly string? dampenedStorePath;
    private EcoPowerBackup? ecoPowerBackup;
    private bool ecoActive;
    private bool shuttingDown;
    private bool dampenedDirty;
    private int cpuGuardEpoch;

    public SystemTuner(string? dampenedStorePath = null)
    {
        this.dampenedStorePath = dampenedStorePath;
    }

    public int RestrainedCount
    {
        get { lock (sync) return cpuGuard.RestrainedCount; }
    }

    public bool IsEcoActive
    {
        get { lock (sync) return ecoActive; }
    }

    public void ProcessTick(
        Process[] allProcesses,
        IReadOnlySet<int> trackedPids,
        bool runCpuGuard,
        bool runEcoMode)
    {
        lock (lifecycleLock)
        {
            lock (sync)
            {
                if (shuttingDown) return;
            }
            ProcessTickCore(allProcesses, trackedPids, runCpuGuard, runEcoMode);
        }
    }

    private void ProcessTickCore(
        Process[] allProcesses,
        IReadOnlySet<int> trackedPids,
        bool runCpuGuard,
        bool runEcoMode)
    {
        var foregroundPid = ProcessInterop.GetForegroundProcessId();
        var selfPid = Environment.ProcessId;
        int selfSessionId;
        try
        {
            using var self = Process.GetCurrentProcess();
            selfSessionId = self.SessionId;
        }
        catch (Exception ex)
        {
            AppLog.Warn("SystemTuner", $"SystemTuner failed to read self SessionId: {ex.Message}");
            selfSessionId = -1;
        }

        if (runCpuGuard)
        {
            var readings = new List<ProcessCpuReading>(allProcesses.Length);
            var procByPid = new Dictionary<int, Process>(allProcesses.Length);

            foreach (var proc in allProcesses)
            {
                try
                {
                    var pid = proc.Id;
                    if (pid is 0 or 4) continue;
                    var name = proc.ProcessName;
                    if (string.IsNullOrEmpty(name)) continue;

                    var startTicks = ProcessRules.TryGetStartTimeTicks(proc);
                    if (startTicks == 0) continue;

                    var totalMs = (long)proc.TotalProcessorTime.TotalMilliseconds;
                    var priority = proc.PriorityClass;
                    readings.Add(new ProcessCpuReading(pid, startTicks, name, totalMs, priority, trackedPids.Contains(pid)));
                    procByPid[pid] = proc;
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException) { }
            }

            List<CpuGuardAction> actions;
            int capturedEpoch;
            lock (sync)
            {
                if (shuttingDown) return;
                capturedEpoch = cpuGuardEpoch;
                actions = cpuGuard.EvaluateTick(
                    readings,
                    foregroundPid,
                    selfPid,
                    Environment.ProcessorCount,
                    Environment.TickCount64);
            }

            foreach (var action in actions)
            {
                if (action.IsRestrain)
                {
                    lock (sync)
                    {
                        if (shuttingDown || cpuGuardEpoch != capturedEpoch) continue;
                    }
                }
                if (!procByPid.TryGetValue(action.Pid, out var proc)) continue;
                try
                {
                    if (ProcessRules.TryGetStartTimeTicks(proc) != action.StartTimeTicks) continue;
                    if (proc.PriorityClass != action.TargetPriority)
                    {
                        proc.PriorityClass = action.TargetPriority;
                    }
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException or UnauthorizedAccessException) { }
            }

            if (actions.Count > 0)
            {
                lock (sync) dampenedDirty = true;
            }
        }

        if (runEcoMode && selfSessionId > 0)
        {
            ProcessEcoTick(allProcesses, foregroundPid, selfPid, selfSessionId, trackedPids);
        }

        PersistDampenedStateIfDirty();
    }

    private void ProcessEcoTick(
        Process[] allProcesses,
        int foregroundPid,
        int selfPid,
        int selfSessionId,
        IReadOnlySet<int> trackedPids)
    {
        var livePids = new HashSet<int>(allProcesses.Length);
        foreach (var proc in allProcesses)
        {
            try
            {
                var pid = proc.Id;
                if (pid is 0 or 4) continue;
                livePids.Add(pid);

                var startTicks = ProcessRules.TryGetStartTimeTicks(proc);
                if (startTicks == 0) continue;

                EcoDampenedEntry? existing;
                lock (sync)
                {
                    if (!ecoActive) return;
                    if (ecoDampened.TryGetValue(pid, out var entry))
                    {
                        if (entry.StartTimeTicks != startTicks)
                        {
                            ecoDampened.Remove(pid);
                            dampenedDirty = true;
                            existing = null;
                        }
                        else
                        {
                            existing = entry;
                        }
                    }
                    else
                    {
                        existing = null;
                    }
                }

                if (existing.HasValue)
                {
                    if (pid == foregroundPid || trackedPids.Contains(pid))
                    {
                        RestoreProcessEco(proc, pid, existing.Value);
                        lock (sync)
                        {
                            ecoDampened.Remove(pid);
                            dampenedDirty = true;
                        }
                    }
                    continue;
                }

                if (pid == selfPid || pid == foregroundPid || trackedPids.Contains(pid)) continue;
                if (proc.SessionId != selfSessionId) continue;

                var name = proc.ProcessName;
                if (SystemProcessFilter.IsProtectedProcessName(name)) continue;

                var currentPriority = proc.PriorityClass;
                if (currentPriority != ProcessPriorityClass.Normal) continue;

                int? originalIo = ProcessInterop.TryGetIoPriority(pid, out var readIo) ? readIo : null;
                uint? throttleControl = null;
                uint? throttleState = null;
                if (ProcessInterop.TryGetPowerThrottling(pid, out var readControl, out var readState))
                {
                    throttleControl = readControl;
                    throttleState = readState;
                }

                proc.PriorityClass = ProcessPriorityClass.BelowNormal;
                _ = ProcessInterop.TrySetEfficiencyMode(pid, true, out _);
                _ = ProcessInterop.TrySetIoPriority(pid, 1, out _);

                var newEntry = new EcoDampenedEntry(startTicks, currentPriority, originalIo, throttleControl, throttleState);
                lock (sync)
                {
                    if (ecoActive)
                    {
                        ecoDampened[pid] = newEntry;
                        dampenedDirty = true;
                    }
                    else
                    {
                        RestoreProcessEco(proc, pid, newEntry);
                        return;
                    }
                }
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException or UnauthorizedAccessException) { }
        }

        lock (sync)
        {
            foreach (var pid in ecoDampened.Keys.ToList())
            {
                if (!livePids.Contains(pid))
                {
                    ecoDampened.Remove(pid);
                    dampenedDirty = true;
                }
            }
        }
    }

    public bool OnForegroundChanged(int foregroundPid)
    {
        lock (sync)
        {
            if (shuttingDown || foregroundPid <= 0 || (!ecoActive && cpuGuard.RestrainedCount == 0)) return false;
        }

        lock (lifecycleLock)
        {
            CpuGuardAction guardAction = default;
            var releaseGuard = false;
            EcoDampenedEntry? ecoEntry = null;

            lock (sync)
            {
                if (shuttingDown) return false;
                releaseGuard = cpuGuard.TryReleasePid(foregroundPid, out guardAction);
                if (ecoDampened.TryGetValue(foregroundPid, out var entry))
                {
                    ecoDampened.Remove(foregroundPid);
                    ecoEntry = entry;
                }
                if (releaseGuard || ecoEntry.HasValue) dampenedDirty = true;
            }

            if (!releaseGuard && !ecoEntry.HasValue) return false;

            try
            {
                using var proc = Process.GetProcessById(foregroundPid);
                var startTicks = ProcessRules.TryGetStartTimeTicks(proc);
                if (releaseGuard && startTicks == guardAction.StartTimeTicks && proc.PriorityClass != guardAction.TargetPriority)
                {
                    proc.PriorityClass = guardAction.TargetPriority;
                }
                if (ecoEntry.HasValue && startTicks == ecoEntry.Value.StartTimeTicks)
                {
                    RestoreProcessEco(proc, foregroundPid, ecoEntry.Value);
                }
            }
            catch (Exception ex) when (ex is ArgumentException or Win32Exception or InvalidOperationException or NotSupportedException or UnauthorizedAccessException) { }

            PersistDampenedStateIfDirty();
            return true;
        }
    }

    public void RecoverInterruptedEcoPower()
    {
        lock (lifecycleLock)
        {
            var pending = EcoPowerBackupStore.TryLoad();
            if (pending is not null)
            {
                ProcessInterop.RestoreEcoPower(pending);
            }
        }
    }

    public void RecoverInterruptedProcessTuning()
    {
        lock (lifecycleLock)
        {
            var records = DampenedProcessStore.TryLoad(dampenedStorePath);
            if (records.Count == 0) return;

            foreach (var rec in records)
            {
                try
                {
                    using var proc = Process.GetProcessById(rec.Pid);
                    if (ProcessRules.TryGetStartTimeTicks(proc) != rec.StartTimeTicks) continue;

                    var targetPriority = (ProcessPriorityClass)rec.OriginalPriority;
                    if (proc.PriorityClass == ProcessPriorityClass.BelowNormal && targetPriority != ProcessPriorityClass.BelowNormal)
                    {
                        proc.PriorityClass = targetPriority;
                    }

                    if (rec.IsEco)
                    {
                        if (ProcessInterop.TryGetIoPriority(rec.Pid, out var currentIo) && currentIo == 1)
                        {
                            _ = ProcessInterop.TrySetIoPriority(rec.Pid, rec.OriginalIo ?? 2, out _);
                        }

                        if (rec.ThrottleControl is uint control && rec.ThrottleState is uint state)
                        {
                            _ = ProcessInterop.TrySetPowerThrottlingRaw(rec.Pid, control, state);
                        }
                        else
                        {
                            _ = ProcessInterop.TrySetEfficiencyMode(rec.Pid, false, out _);
                        }
                    }
                }
                catch (Exception ex) when (ex is ArgumentException or Win32Exception or InvalidOperationException or NotSupportedException or UnauthorizedAccessException) { }
            }

            DampenedProcessStore.Delete(dampenedStorePath);
        }
    }

    public void EnableEcoMode()
    {
        lock (lifecycleLock)
        {
            lock (sync)
            {
                if (shuttingDown || ecoActive) return;
                ecoActive = true;
            }

            var backup = ProcessInterop.TryApplyEcoPower();
            lock (sync)
            {
                if (shuttingDown)
                {
                    ProcessInterop.RestoreEcoPower(backup);
                    ecoActive = false;
                    return;
                }
                ecoPowerBackup = backup;
            }
        }
    }

    public void DisableEcoMode()
    {
        lock (lifecycleLock)
        {
            DisableEcoModeCore();
            PersistDampenedStateIfDirty();
        }
    }

    private void DisableEcoModeCore()
    {
        List<KeyValuePair<int, EcoDampenedEntry>> toRestore;
        EcoPowerBackup? backup;
        lock (sync)
        {
            ecoActive = false;
            toRestore = ecoDampened.ToList();
            ecoDampened.Clear();
            if (toRestore.Count > 0) dampenedDirty = true;
            backup = ecoPowerBackup;
            ecoPowerBackup = null;
        }

        foreach (var (pid, entry) in toRestore)
        {
            try
            {
                using var proc = Process.GetProcessById(pid);
                if (ProcessRules.TryGetStartTimeTicks(proc) != entry.StartTimeTicks) continue;
                RestoreProcessEco(proc, pid, entry);
            }
            catch (Exception ex) when (ex is ArgumentException or Win32Exception or InvalidOperationException or NotSupportedException or UnauthorizedAccessException) { }
        }

        ProcessInterop.RestoreEcoPower(backup);
    }

    public void ReleaseAllCpuGuard()
    {
        lock (lifecycleLock)
        {
            ReleaseAllCpuGuardCore();
            PersistDampenedStateIfDirty();
        }
    }

    private void ReleaseAllCpuGuardCore()
    {
        List<CpuGuardAction> actions;
        lock (sync)
        {
            cpuGuardEpoch++;
            actions = cpuGuard.ReleaseAll();
            if (actions.Count > 0) dampenedDirty = true;
        }

        foreach (var action in actions)
        {
            try
            {
                using var proc = Process.GetProcessById(action.Pid);
                if (ProcessRules.TryGetStartTimeTicks(proc) != action.StartTimeTicks) continue;
                if (proc.PriorityClass != action.TargetPriority)
                {
                    proc.PriorityClass = action.TargetPriority;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or Win32Exception or InvalidOperationException or NotSupportedException or UnauthorizedAccessException) { }
        }
    }

    public void ShutdownAll()
    {
        lock (sync) shuttingDown = true;
        lock (lifecycleLock)
        {
            ReleaseAllCpuGuardCore();
            DisableEcoModeCore();
            lock (sync) dampenedDirty = true;
            PersistDampenedStateIfDirty();
        }
    }

    private void PersistDampenedStateIfDirty()
    {
        List<DampenedProcessRecord>? snapshot = null;
        lock (sync)
        {
            if (!dampenedDirty) return;
            dampenedDirty = false;

            var guardEntries = cpuGuard.GetRestrainedSnapshot();
            if (guardEntries.Count > 0 || ecoDampened.Count > 0)
            {
                snapshot = new List<DampenedProcessRecord>(guardEntries.Count + ecoDampened.Count);
                foreach (var (pid, startTicks, origPriority) in guardEntries)
                {
                    snapshot.Add(new DampenedProcessRecord(pid, startTicks, (int)origPriority, null, null, null, IsEco: false));
                }
                foreach (var (pid, entry) in ecoDampened)
                {
                    snapshot.Add(new DampenedProcessRecord(
                        pid,
                        entry.StartTimeTicks,
                        (int)entry.OriginalPriority,
                        entry.OriginalIo,
                        entry.ThrottleControl,
                        entry.ThrottleState,
                        IsEco: true));
                }
            }
        }

        DampenedProcessStore.Save(snapshot ?? [], dampenedStorePath);
    }

    private static void RestoreProcessEco(Process proc, int pid, EcoDampenedEntry entry)
    {
        try
        {
            if (proc.PriorityClass != entry.OriginalPriority)
            {
                proc.PriorityClass = entry.OriginalPriority;
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException or UnauthorizedAccessException) { }

        if (entry.ThrottleControl is uint control && entry.ThrottleState is uint state)
        {
            _ = ProcessInterop.TrySetPowerThrottlingRaw(pid, control, state);
        }
        else
        {
            _ = ProcessInterop.TrySetEfficiencyMode(pid, false, out _);
        }
        _ = ProcessInterop.TrySetIoPriority(pid, entry.OriginalIo ?? 2, out _);
    }
}
