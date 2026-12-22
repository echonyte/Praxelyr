using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;

namespace Praxelyr;

[Flags]
internal enum DeniedTuningOps : byte
{
    None = 0,
    Priority = 1 << 0,
    Efficiency = 1 << 1,
    IoPriority = 1 << 2,
    Affinity = 1 << 3,
}

internal readonly record struct DeniedProcessEntry(long StartTimeTicks, DeniedTuningOps Ops, long ExpiresAtTickMs = 0);

internal static class ProcessMonitor
{
    private const long UnknownStartTimeBackoffMs = 30_000;

    private static DeniedTuningOps GetActiveDeniedOps(
        ConcurrentDictionary<int, DeniedProcessEntry> deniedPids,
        int pid,
        long startTicks)
    {
        if (!deniedPids.TryGetValue(pid, out var entry)) return DeniedTuningOps.None;
        if (entry.StartTimeTicks == 0)
        {
            if (startTicks != 0 || Environment.TickCount64 >= entry.ExpiresAtTickMs)
            {
                deniedPids.TryRemove(new KeyValuePair<int, DeniedProcessEntry>(pid, entry));
                return DeniedTuningOps.None;
            }
            return entry.Ops;
        }
        if (entry.StartTimeTicks != startTicks)
        {
            deniedPids.TryRemove(new KeyValuePair<int, DeniedProcessEntry>(pid, entry));
            return DeniedTuningOps.None;
        }
        return entry.Ops;
    }

    private static void RecordDeniedOps(
        ConcurrentDictionary<int, DeniedProcessEntry> deniedPids,
        int pid,
        long startTicks,
        DeniedTuningOps ops)
    {
        if (ops == DeniedTuningOps.None)
        {
            deniedPids.TryRemove(pid, out _);
            return;
        }

        if (startTicks == 0)
        {
            var now = Environment.TickCount64;
            var expiresAt = now + UnknownStartTimeBackoffMs;
            deniedPids.AddOrUpdate(
                pid,
                _ => new DeniedProcessEntry(0, ops, expiresAt),
                (_, existing) => existing.StartTimeTicks == 0 && now < existing.ExpiresAtTickMs
                    ? new DeniedProcessEntry(0, existing.Ops | ops, expiresAt)
                    : new DeniedProcessEntry(0, ops, expiresAt));
            return;
        }

        deniedPids.AddOrUpdate(
            pid,
            _ => new DeniedProcessEntry(startTicks, ops),
            (_, existing) => existing.StartTimeTicks == startTicks
                ? new DeniedProcessEntry(startTicks, existing.Ops | ops)
                : new DeniedProcessEntry(startTicks, ops));
    }

    private static void SetDeniedOps(
        ConcurrentDictionary<int, DeniedProcessEntry> deniedPids,
        int pid,
        long startTicks,
        DeniedTuningOps ops)
    {
        if (ops == DeniedTuningOps.None)
        {
            deniedPids.TryRemove(pid, out _);
            return;
        }

        deniedPids[pid] = startTicks != 0
            ? new DeniedProcessEntry(startTicks, ops)
            : new DeniedProcessEntry(0, ops, Environment.TickCount64 + UnknownStartTimeBackoffMs);
    }

    public static string? TryReadCurrentPriority(string exeName, string trackedPath)
    {
        Process[] processes;
        try
        {
            processes = Process.GetProcessesByName(exeName);
        }
        catch (Exception ex)
        {
            AppLog.Warn("TryReadCurrentPriority", $"TryReadCurrentPriority({exeName}) failed: {ex.Message}");
            return null;
        }

        try
        {
            foreach (var proc in processes)
            {
                try
                {
                    if (!ProcessRules.MatchesTrackedPath(ProcessInterop.TryGetImagePath(proc.Id), trackedPath)) continue;
                    var actual = ProcessRules.FromPriorityClass(proc.PriorityClass);
                    return actual == "Real-time" ? "High" : actual;
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException) { }
            }
            return null;
        }
        finally
        {
            foreach (var proc in processes) proc.Dispose();
        }
    }

    // Explicit Apply also resets defaults (EcoQoS off, I/O Normal, affinity reset);
    // the periodic snapshot only enforces non-default values.
    public static (int Applied, bool Denied, bool Failed) ApplyAppTuning(
        TrackedApplication app,
        ConcurrentDictionary<int, DeniedProcessEntry> deniedPids)
    {
        var applied = 0;
        var anyDenied = false;
        var anyFailed = false;

        Process[] processes;
        try
        {
            processes = Process.GetProcessesByName(app.GetExeName());
        }
        catch (Exception ex)
        {
            AppLog.Warn("ApplyAppTuning", $"ApplyAppTuning({app.Name}) failed: {ex.Message}");
            return (0, false, false);
        }

        var targetPriority = ProcessRules.ToPriorityClass(app.Priority);
        var ioVal = ProcessRules.ToIoPriorityValue(app.IoPriority);

        try
        {
            foreach (var proc in processes)
            {
                try
                {
                    var pid = proc.Id;
                    if (!ProcessRules.MatchesTrackedPath(ProcessInterop.TryGetImagePath(pid), app.Path)) continue;

                    var startTicks = ProcessRules.TryGetStartTimeTicks(proc);
                    var deniedOps = DeniedTuningOps.None;

                    try
                    {
                        var current = proc.PriorityClass;
                        if (current != targetPriority && !(current == ProcessPriorityClass.RealTime && targetPriority == ProcessPriorityClass.High))
                        {
                            proc.PriorityClass = targetPriority;
                        }
                    }
                    catch (Win32Exception ex) when (ex.NativeErrorCode == ProcessInterop.ErrorAccessDenied)
                    {
                        deniedOps |= DeniedTuningOps.Priority;
                    }
                    catch (UnauthorizedAccessException)
                    {
                        deniedOps |= DeniedTuningOps.Priority;
                    }

                    var ecoOk = ProcessInterop.TrySetEfficiencyMode(pid, app.EfficiencyMode, out var ecoDenied);
                    var ioOk = ProcessInterop.TrySetIoPriority(pid, ioVal, out var ioDenied);
                    var affOk = ProcessInterop.TryApplyAffinity(pid, app.AffinityMask, resetWhenNull: true, out var affDenied);

                    if (ecoDenied) deniedOps |= DeniedTuningOps.Efficiency;
                    if (ioDenied) deniedOps |= DeniedTuningOps.IoPriority;
                    if (affDenied) deniedOps |= DeniedTuningOps.Affinity;

                    var opFailed = (!ecoOk && !ecoDenied) || (!ioOk && !ioDenied) || (!affOk && !affDenied);
                    if (opFailed) anyFailed = true;

                    if (deniedOps != DeniedTuningOps.None)
                    {
                        anyDenied = true;
                        SetDeniedOps(deniedPids, pid, startTicks, deniedOps);
                    }
                    else
                    {
                        SetDeniedOps(deniedPids, pid, startTicks, DeniedTuningOps.None);
                        if (!opFailed) applied++;
                    }
                }
                catch (Win32Exception ex) when (ex.NativeErrorCode == ProcessInterop.ErrorAccessDenied)
                {
                    anyDenied = true;
                }
                catch (UnauthorizedAccessException)
                {
                    anyDenied = true;
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    AppLog.Warn("ApplyAppTuning", $"ApplyAppTuning({app.Name}) process step failed: {ex.Message}");
                }
            }
        }
        finally
        {
            foreach (var proc in processes) proc.Dispose();
        }

        return (applied, anyDenied, anyFailed);
    }

    public static Dictionary<string, ProcessMatchSnapshot> SnapshotRunningProcesses(
        IReadOnlyList<TrackedApplication> tracked,
        ConcurrentDictionary<int, DeniedProcessEntry> deniedPids,
        Func<bool> isStale,
        bool applyTuning = true,
        SystemTuner? systemTuner = null,
        bool runCpuGuard = false,
        bool runEcoMode = false)
    {
        var result = new Dictionary<string, ProcessMatchSnapshot>(StringComparer.OrdinalIgnoreCase);
        if (tracked.Count == 0)
        {
            deniedPids.Clear();
            if (!runCpuGuard && !runEcoMode) return result;
        }

        Process[] allProcesses;
        try
        {
            allProcesses = Process.GetProcesses();
        }
        catch (Exception ex)
        {
            AppLog.Warn("SnapshotRunningProcesses", $"SnapshotRunningProcesses failed: {ex.Message}");
            return result;
        }

        var byName = new Dictionary<string, List<Process>>(StringComparer.OrdinalIgnoreCase);
        var processInfoCache = new Dictionary<int, (string? ImagePath, long? PrivateWorkingSet)>();
        var livePids = new HashSet<int>();
        var matchedTrackedPids = new HashSet<int>();

        try
        {
            foreach (var proc in allProcesses)
            {
                try
                {
                    if (proc.Id is 0 or 4) continue;
                    livePids.Add(proc.Id);

                    var name = proc.ProcessName;
                    if (string.IsNullOrEmpty(name)) continue;

                    if (!byName.TryGetValue(name, out var bucket))
                    {
                        bucket = [];
                        byName[name] = bucket;
                    }
                    bucket.Add(proc);
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
            }

            foreach (var pid in deniedPids.Keys)
            {
                if (!livePids.Contains(pid)) deniedPids.TryRemove(pid, out _);
            }

            foreach (var app in tracked)
            {
                if (isStale()) break;

                var key = app.GetKey();
                if (!byName.TryGetValue(app.GetExeName(), out var candidates))
                {
                    result[key] = new ProcessMatchSnapshot([], 0, null, false);
                    continue;
                }

                var pids = new List<int>();
                long workingSet = 0;
                string? actualPriority = null;
                var anyDenied = false;
                var targetPriorityClass = ProcessRules.ToPriorityClass(app.Priority);
                var ioNormalized = ProcessRules.NormalizeIoPriority(app.IoPriority);
                var ioVal = ProcessRules.ToIoPriorityValue(ioNormalized);

                foreach (var proc in candidates)
                {
                    if (isStale()) break;

                    try
                    {
                        var pid = proc.Id;
                        if (!processInfoCache.TryGetValue(pid, out var procInfo))
                        {
                            ProcessInterop.TryQueryProcessBasics(pid, out var queriedPath, out var queriedPrivateWs);
                            procInfo = (queriedPath, queriedPrivateWs);
                            processInfoCache[pid] = procInfo;
                        }

                        if (!ProcessRules.MatchesTrackedPath(procInfo.ImagePath, app.Path)) continue;

                        pids.Add(pid);
                        matchedTrackedPids.Add(pid);
                        workingSet += procInfo.PrivateWorkingSet ?? proc.WorkingSet64;

                        if (!applyTuning)
                        {
                            try
                            {
                                actualPriority ??= ProcessRules.FromPriorityClass(proc.PriorityClass);
                            }
                            catch (Win32Exception ex) when (ex.NativeErrorCode == ProcessInterop.ErrorAccessDenied)
                            {
                                anyDenied = true;
                            }
                            catch (UnauthorizedAccessException)
                            {
                                anyDenied = true;
                            }
                            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException) { }
                            continue;
                        }

                        var startTicks = ProcessRules.TryGetStartTimeTicks(proc);
                        var deniedOps = GetActiveDeniedOps(deniedPids, pid, startTicks);
                        var newDeniedOps = DeniedTuningOps.None;

                        try
                        {
                            if ((deniedOps & DeniedTuningOps.Priority) != 0)
                            {
                                anyDenied = true;
                            }
                            else
                            {
                                try
                                {
                                    var current = proc.PriorityClass;
                                    if (current != targetPriorityClass && !(current == ProcessPriorityClass.RealTime && targetPriorityClass == ProcessPriorityClass.High))
                                    {
                                        if (isStale()) break;
                                        proc.PriorityClass = targetPriorityClass;
                                        current = targetPriorityClass;
                                    }
                                    actualPriority ??= ProcessRules.FromPriorityClass(current);
                                }
                                catch (Win32Exception ex) when (ex.NativeErrorCode == ProcessInterop.ErrorAccessDenied)
                                {
                                    newDeniedOps |= DeniedTuningOps.Priority;
                                    anyDenied = true;
                                }
                                catch (UnauthorizedAccessException)
                                {
                                    newDeniedOps |= DeniedTuningOps.Priority;
                                    anyDenied = true;
                                }
                            }

                            if (!isStale())
                            {
                                if (app.EfficiencyMode)
                                {
                                    if ((deniedOps & DeniedTuningOps.Efficiency) != 0)
                                    {
                                        anyDenied = true;
                                    }
                                    else
                                    {
                                        _ = ProcessInterop.TrySetEfficiencyMode(pid, true, out var ecoDenied);
                                        if (ecoDenied)
                                        {
                                            newDeniedOps |= DeniedTuningOps.Efficiency;
                                            anyDenied = true;
                                        }
                                    }
                                }

                                if (!string.Equals(ioNormalized, "Normal", StringComparison.Ordinal))
                                {
                                    if ((deniedOps & DeniedTuningOps.IoPriority) != 0)
                                    {
                                        anyDenied = true;
                                    }
                                    else
                                    {
                                        _ = ProcessInterop.TrySetIoPriority(pid, ioVal, out var ioDenied);
                                        if (ioDenied)
                                        {
                                            newDeniedOps |= DeniedTuningOps.IoPriority;
                                            anyDenied = true;
                                        }
                                    }
                                }

                                if (app.AffinityMask is not null)
                                {
                                    if ((deniedOps & DeniedTuningOps.Affinity) != 0)
                                    {
                                        anyDenied = true;
                                    }
                                    else
                                    {
                                        _ = ProcessInterop.TryApplyAffinity(pid, app.AffinityMask, resetWhenNull: false, out var affDenied);
                                        if (affDenied)
                                        {
                                            newDeniedOps |= DeniedTuningOps.Affinity;
                                            anyDenied = true;
                                        }
                                    }
                                }
                            }

                            if (!isStale() && newDeniedOps != DeniedTuningOps.None)
                            {
                                RecordDeniedOps(deniedPids, pid, startTicks, newDeniedOps);
                            }
                        }
                        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
                        {
                            AppLog.Warn("SnapshotRunningProcesses", $"SnapshotRunningProcesses({app.Name}) priority step failed: {ex.Message}");
                        }
                    }
                    catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
                }

                result[key] = new ProcessMatchSnapshot([.. pids], workingSet, actualPriority, anyDenied);
            }

            if (systemTuner is not null && (runCpuGuard || runEcoMode) && !isStale())
            {
                systemTuner.ProcessTick(allProcesses, matchedTrackedPids, runCpuGuard, runEcoMode);
            }
        }
        finally
        {
            foreach (var proc in allProcesses) proc.Dispose();
        }

        return result;
    }

    public static (int Changed, bool Denied) SetProcessesSuspended(TrackedApplication app, bool suspend)
    {
        Process[] processes;
        try
        {
            processes = Process.GetProcessesByName(app.GetExeName());
        }
        catch (Exception ex)
        {
            AppLog.Warn("SetProcessesSuspended", $"SetProcessesSuspended({app.Name}, {suspend}) failed: {ex.Message}");
            return (0, false);
        }

        var selfPid = Environment.ProcessId;
        var changed = 0;
        var anyDenied = false;
        try
        {
            foreach (var proc in processes)
            {
                try
                {
                    var pid = proc.Id;
                    if (pid is 0 or 4 || pid == selfPid) continue;
                    if (!ProcessRules.MatchesTrackedPath(ProcessInterop.TryGetImagePath(pid), app.Path)) continue;

                    var ok = suspend
                        ? ProcessInterop.TrySuspendProcess(pid, out var denied)
                        : ProcessInterop.TryResumeProcess(pid, out denied);
                    if (ok) changed++;
                    else if (denied) anyDenied = true;
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
            }
        }
        finally
        {
            foreach (var proc in processes) proc.Dispose();
        }
        return (changed, anyDenied);
    }

    public static int TrimProcessesForApp(TrackedApplication app)
    {
        Process[] processes;
        try
        {
            processes = Process.GetProcessesByName(app.GetExeName());
        }
        catch (Exception ex)
        {
            AppLog.Warn("TrimProcessesForApp", $"TrimProcessesForApp({app.Name}) failed: {ex.Message}");
            return 0;
        }

        var cleaned = 0;
        try
        {
            foreach (var proc in processes)
            {
                try
                {
                    if (!ProcessRules.MatchesTrackedPath(ProcessInterop.TryGetImagePath(proc.Id), app.Path)) continue;
                    if (ProcessInterop.TryTrimWorkingSet(proc.Id)) cleaned++;
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
            }
        }
        finally
        {
            foreach (var proc in processes) proc.Dispose();
        }
        return cleaned;
    }

    public static (int Trimmed, bool StandbyPurged) TrimAllProcesses()
    {
        // Purge stale standby cache BEFORE trimming so active pages trimmed from background apps
        // can still soft-fault back from RAM instead of hitting disk.
        var standbyPurged = ProcessInterop.TryPurgeStandbyList();

        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch (Exception ex)
        {
            AppLog.Warn("TrimAllProcesses", $"TrimAllProcesses failed: {ex.Message}");
            return (0, standbyPurged);
        }

        var selfPid = Environment.ProcessId;
        var foregroundPid = ProcessInterop.GetForegroundProcessId();
        int selfSessionId;
        try
        {
            using var self = Process.GetCurrentProcess();
            selfSessionId = self.SessionId;
        }
        catch (Exception ex)
        {
            AppLog.Warn("TrimAllProcesses", $"TrimAllProcesses failed to read self SessionId: {ex.Message}");
            selfSessionId = -1;
        }

        var cleaned = 0;
        try
        {
            foreach (var proc in processes)
            {
                try
                {
                    var pid = proc.Id;
                    if (pid is 0 or 4 || pid == selfPid || pid == foregroundPid) continue;
                    if (proc.SessionId == 0 || (selfSessionId > 0 && proc.SessionId != selfSessionId)) continue;
                    if (SystemProcessFilter.IsProtectedProcessName(proc.ProcessName)) continue;

                    var priority = proc.PriorityClass;
                    if (priority is ProcessPriorityClass.AboveNormal or ProcessPriorityClass.High or ProcessPriorityClass.RealTime) continue;

                    if (ProcessInterop.TryTrimWorkingSet(pid)) cleaned++;
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException) { }
            }
        }
        finally
        {
            foreach (var proc in processes) proc.Dispose();
        }

        return (cleaned, standbyPurged);
    }

    public static List<ProcessChoice> EnumerateRunningChoices(CancellationToken ct)
    {
        var entries = new Dictionary<string, (string Name, string Path, int Count)>(StringComparer.OrdinalIgnoreCase);

        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch (Exception ex)
        {
            AppLog.Warn("EnumerateRunningChoices", $"EnumerateRunningChoices failed: {ex.Message}");
            return [];
        }

        try
        {
            foreach (var proc in processes)
            {
                if (ct.IsCancellationRequested) break;
                try
                {
                    if (proc.Id is 0 or 4) continue;
                    var name = proc.ProcessName;
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    var path = ProcessInterop.TryGetImagePath(proc.Id) ?? string.Empty;
                    var key = !string.IsNullOrEmpty(path) ? path : "name:" + name;

                    if (entries.TryGetValue(key, out var existing))
                    {
                        entries[key] = (existing.Name, existing.Path, existing.Count + 1);
                    }
                    else
                    {
                        entries[key] = (name, path, 1);
                    }
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
            }
        }
        finally
        {
            foreach (var proc in processes) proc.Dispose();
        }

        return entries.Values
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Path, StringComparer.OrdinalIgnoreCase)
            .Select(x => new ProcessChoice(x.Name, x.Path, x.Count))
            .ToList();
    }
}
