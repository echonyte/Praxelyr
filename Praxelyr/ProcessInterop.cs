using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace Praxelyr;

internal readonly record struct PowerPlanInfo(Guid Id, string Name);

internal delegate void WinEventDelegate(
    IntPtr hWinEventHook,
    uint eventType,
    IntPtr hwnd,
    int idObject,
    int idChild,
    uint dwEventThread,
    uint dwmsEventTime);

internal sealed record EcoPowerBackup(
    Guid PreviousScheme,
    bool SwitchedScheme,
    uint? SavedAcThrottle,
    uint? SavedDcThrottle,
    uint? SavedAcBoost,
    uint? SavedDcBoost);

internal static class ProcessInterop
{
    internal const int ErrorAccessDenied = 5;
    private const int ErrorInsufficientBuffer = 122;
    private const int ErrorMoreData = 234;
    private const int ErrorNoMoreItems = 259;
    private const int ErrorCancelled = 1223;
    private const int ProcessSetInformation = 0x0200;
    private const int ProcessSuspendResume = 0x0800;
    private const int ProcessQueryLimitedInformation = 0x1000;
    private const int ProcessSetQuota = 0x0100;
    private const int ProcessPowerThrottling = 4;
    private const int ProcessIoPriority = 33;
    private const uint PowerThrottlingExecutionSpeed = 0x1;
    private const uint StatusAccessDenied = 0xC0000022;
    private const uint StatusPrivilegeNotHeld = 0xC0000061;
    private const uint TokenAdjustPrivileges = 0x0020;
    private const uint TokenQuery = 0x0008;
    private const uint SePrivilegeEnabled = 0x00000002;
    private const uint EsContinuous = 0x80000000u;
    private const uint EsSystemRequired = 0x00000001u;
    private const int SystemMemoryListInformation = 80;
    private const int MemoryPurgeStandbyList = 4;
    private const uint AccessScheme = 16;
    private const int RelationProcessorCore = 0;
    private const int RelationCache = 2;
    private const int AsfwAny = -1;
    private const uint MsgfltAllow = 1;
    private const uint EventSystemForeground = 0x0003u;
    private const uint WinEventOutOfContext = 0x0000u;
    private const uint WinEventSkipOwnProcess = 0x0002u;
    private static readonly IntPtr HwndBroadcast = new(0xFFFF);
    private static readonly Guid PowerSaverSchemeGuid = new("a1841308-3541-4fab-bc81-f71556f20b4a");
    private static readonly Guid SubProcessorGuid = new("54533251-82be-4824-96c1-47b60b740d00");
    private static readonly Guid ProcThrottleMaxGuid = new("bc5038f7-23e0-4960-96da-33abaf5935ec");
    private static readonly Guid PerfBoostModeGuid = new("be337238-0d82-4146-a960-4f3749d470c7");
    private static readonly object PrivilegeLock = new();
    private static readonly Dictionary<string, bool> PrivilegeResults = new(StringComparer.Ordinal);
    private static readonly Lazy<CpuTopology> CachedCpuTopology = new(QueryCpuTopology);

    public static readonly uint WakeMessage = RegisterWindowMessage("Praxelyr.WakeWindow");

    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static bool TryRestartAsAdministrator()
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = Application.ExecutablePath,
                Arguments = "--wait-restart",
                UseShellExecute = true,
                Verb = "runas"
            };
            Process.Start(startInfo)?.Dispose();
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return false;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            AppLog.Warn("TryRestartAsAdministrator", $"TryRestartAsAdministrator failed: {ex.Message}");
            return false;
        }
    }

    public static void SignalExistingInstance()
    {
        _ = AllowSetForegroundWindow(AsfwAny);
        if (WakeMessage != 0)
        {
            _ = PostMessage(HwndBroadcast, WakeMessage, IntPtr.Zero, IntPtr.Zero);
        }
    }

    public static void AllowWakeMessage(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero && WakeMessage != 0)
        {
            _ = ChangeWindowMessageFilterEx(hwnd, WakeMessage, MsgfltAllow, IntPtr.Zero);
        }
    }

    public static void BringToForeground(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero)
        {
            _ = SetForegroundWindow(hwnd);
        }
    }

    public static int GetForegroundProcessId()
    {
        var hwnd = GetForegroundWindow();
        return GetWindowProcessId(hwnd);
    }

    public static int GetWindowProcessId(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return 0;
        _ = GetWindowThreadProcessId(hwnd, out var pid);
        return (int)pid;
    }

    public static IntPtr HookForegroundWindow(WinEventDelegate callback) =>
        SetWinEventHook(
            EventSystemForeground,
            EventSystemForeground,
            IntPtr.Zero,
            callback,
            0,
            0,
            WinEventOutOfContext | WinEventSkipOwnProcess);

    public static void UnhookForegroundWindow(IntPtr hook)
    {
        if (hook != IntPtr.Zero) _ = UnhookWinEvent(hook);
    }

    public static string? TryGetImagePath(int pid)
    {
        var handle = IntPtr.Zero;
        try
        {
            handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
            return handle != IntPtr.Zero ? ReadImagePathFromHandle(handle) : null;
        }
        catch (Exception ex)
        {
            AppLog.Warn("TryGetImagePath", $"TryGetImagePath({pid}) failed: {ex.Message}");
            return null;
        }
        finally
        {
            if (handle != IntPtr.Zero) CloseHandle(handle);
        }
    }

    public static void TryQueryProcessBasics(int pid, out string? imagePath, out long? privateWorkingSet)
    {
        imagePath = null;
        privateWorkingSet = null;
        var handle = IntPtr.Zero;
        try
        {
            handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
            if (handle == IntPtr.Zero) return;

            imagePath = ReadImagePathFromHandle(handle);

            var mem = new ProcessMemoryCountersEx2 { Cb = (uint)Marshal.SizeOf<ProcessMemoryCountersEx2>() };
            if (K32GetProcessMemoryInfo(handle, ref mem, mem.Cb) && mem.PrivateWorkingSetSize > 0)
            {
                privateWorkingSet = (long)mem.PrivateWorkingSetSize;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("TryQueryProcessBasics", $"TryQueryProcessBasics({pid}) failed: {ex.Message}");
        }
        finally
        {
            if (handle != IntPtr.Zero) CloseHandle(handle);
        }
    }

    private static string? ReadImagePathFromHandle(IntPtr handle)
    {
        var capacity = 1024;
        while (capacity <= 32768)
        {
            var buffer = new char[capacity];
            var length = (uint)buffer.Length;
            if (QueryFullProcessImageName(handle, 0, buffer, ref length))
            {
                return length > 0 ? new string(buffer, 0, (int)length) : null;
            }

            if (Marshal.GetLastWin32Error() != ErrorInsufficientBuffer) return null;
            capacity *= 2;
        }
        return null;
    }

    public static bool TryTrimWorkingSet(int pid)
    {
        var handle = IntPtr.Zero;
        try
        {
            handle = OpenProcess(ProcessQueryLimitedInformation | ProcessSetQuota, false, pid);
            return handle != IntPtr.Zero && K32EmptyWorkingSet(handle);
        }
        catch (Exception ex)
        {
            AppLog.Warn("TryTrimWorkingSet", $"TryTrimWorkingSet({pid}) failed: {ex.Message}");
            return false;
        }
        finally
        {
            if (handle != IntPtr.Zero) CloseHandle(handle);
        }
    }

    public static bool TryGetMemoryStatus(out MemorySnapshot snapshot)
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (!GlobalMemoryStatusEx(ref status) || status.TotalPhys == 0)
        {
            snapshot = default;
            return false;
        }

        var usedBytes = status.TotalPhys > status.AvailPhys ? status.TotalPhys - status.AvailPhys : 0UL;
        var usedPercent = (int)Math.Clamp(Math.Round((usedBytes * 100.0) / status.TotalPhys), 0, 100);
        snapshot = new MemorySnapshot((long)status.TotalPhys, (long)status.AvailPhys, usedPercent);
        return true;
    }

    public static bool TrySetEfficiencyMode(int pid, bool enabled, out bool accessDenied)
    {
        accessDenied = false;
        var handle = IntPtr.Zero;
        try
        {
            handle = OpenProcess(ProcessSetInformation, false, pid);
            if (handle == IntPtr.Zero)
            {
                accessDenied = Marshal.GetLastWin32Error() == ErrorAccessDenied;
                return false;
            }

            // ControlMask = 0 restores OS-managed throttling instead of forcing HighQoS.
            var state = new ProcessPowerThrottlingState
            {
                Version = 1,
                ControlMask = enabled ? PowerThrottlingExecutionSpeed : 0u,
                StateMask = enabled ? PowerThrottlingExecutionSpeed : 0u
            };
            if (!SetProcessInformation(handle, ProcessPowerThrottling, ref state, (uint)Marshal.SizeOf<ProcessPowerThrottlingState>()))
            {
                accessDenied = Marshal.GetLastWin32Error() == ErrorAccessDenied;
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("TrySetEfficiencyMode", $"TrySetEfficiencyMode({pid}) failed: {ex.Message}");
            return false;
        }
        finally
        {
            if (handle != IntPtr.Zero) CloseHandle(handle);
        }
    }

    public static bool TryGetPowerThrottling(int pid, out uint controlMask, out uint stateMask)
    {
        controlMask = 0;
        stateMask = 0;
        var handle = IntPtr.Zero;
        try
        {
            handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
            if (handle == IntPtr.Zero) return false;

            var state = new ProcessPowerThrottlingState { Version = 1 };
            if (!GetProcessInformation(handle, ProcessPowerThrottling, ref state, (uint)Marshal.SizeOf<ProcessPowerThrottlingState>()))
            {
                return false;
            }
            controlMask = state.ControlMask;
            stateMask = state.StateMask;
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("TryGetPowerThrottling", $"TryGetPowerThrottling({pid}) failed: {ex.Message}");
            return false;
        }
        finally
        {
            if (handle != IntPtr.Zero) CloseHandle(handle);
        }
    }

    public static bool TrySetPowerThrottlingRaw(int pid, uint controlMask, uint stateMask)
    {
        var handle = IntPtr.Zero;
        try
        {
            handle = OpenProcess(ProcessSetInformation, false, pid);
            if (handle == IntPtr.Zero) return false;

            var state = new ProcessPowerThrottlingState
            {
                Version = 1,
                ControlMask = controlMask,
                StateMask = stateMask
            };
            return SetProcessInformation(handle, ProcessPowerThrottling, ref state, (uint)Marshal.SizeOf<ProcessPowerThrottlingState>());
        }
        catch (Exception ex)
        {
            AppLog.Warn("TrySetPowerThrottlingRaw", $"TrySetPowerThrottlingRaw({pid}) failed: {ex.Message}");
            return false;
        }
        finally
        {
            if (handle != IntPtr.Zero) CloseHandle(handle);
        }
    }

    public static bool TryGetIoPriority(int pid, out int ioPriority)
    {
        ioPriority = 0;
        var handle = IntPtr.Zero;
        try
        {
            handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
            if (handle == IntPtr.Zero) return false;

            return NtQueryInformationProcess(handle, ProcessIoPriority, out ioPriority, sizeof(int), out _) == 0;
        }
        catch (Exception ex)
        {
            AppLog.Warn("TryGetIoPriority", $"TryGetIoPriority({pid}) failed: {ex.Message}");
            return false;
        }
        finally
        {
            if (handle != IntPtr.Zero) CloseHandle(handle);
        }
    }

    public static bool TryPurgeStandbyList()
    {
        if (!TryEnablePrivilege("SeProfileSingleProcessPrivilege")) return false;
        try
        {
            var command = MemoryPurgeStandbyList;
            return NtSetSystemInformation(SystemMemoryListInformation, ref command, sizeof(int)) == 0;
        }
        catch (Exception ex)
        {
            AppLog.Warn("TryPurgeStandbyList", $"TryPurgeStandbyList failed: {ex.Message}");
            return false;
        }
    }

    public static bool TrySetIoPriority(int pid, int ioPriority, out bool accessDenied)
    {
        accessDenied = false;
        if (ioPriority >= 3)
        {
            _ = TryEnablePrivilege("SeIncreaseBasePriorityPrivilege");
        }

        var handle = IntPtr.Zero;
        try
        {
            handle = OpenProcess(ProcessQueryLimitedInformation | ProcessSetInformation, false, pid);
            if (handle == IntPtr.Zero)
            {
                handle = OpenProcess(ProcessSetInformation, false, pid);
            }
            if (handle == IntPtr.Zero)
            {
                accessDenied = Marshal.GetLastWin32Error() == ErrorAccessDenied;
                return false;
            }

            if (NtQueryInformationProcess(handle, ProcessIoPriority, out var currentIo, sizeof(int), out _) == 0 &&
                currentIo == ioPriority)
            {
                return true;
            }

            var status = NtSetInformationProcess(handle, ProcessIoPriority, ref ioPriority, sizeof(int));
            if (status is StatusAccessDenied or StatusPrivilegeNotHeld)
            {
                accessDenied = true;
                return false;
            }
            return status == 0;
        }
        catch (Exception ex)
        {
            AppLog.Warn("TrySetIoPriority", $"TrySetIoPriority({pid}) failed: {ex.Message}");
            return false;
        }
        finally
        {
            if (handle != IntPtr.Zero) CloseHandle(handle);
        }
    }

    public static bool TryApplyAffinity(int pid, long? mask, bool resetWhenNull, out bool accessDenied)
    {
        accessDenied = false;
        if (mask is null && !resetWhenNull) return true;

        var handle = IntPtr.Zero;
        try
        {
            handle = OpenProcess(ProcessQueryLimitedInformation | ProcessSetInformation, false, pid);
            if (handle == IntPtr.Zero)
            {
                accessDenied = Marshal.GetLastWin32Error() == ErrorAccessDenied;
                return false;
            }

            if (!GetProcessAffinityMask(handle, out var procAffinity, out var sysAffinity))
            {
                accessDenied = Marshal.GetLastWin32Error() == ErrorAccessDenied;
                return false;
            }

            nint target;
            if (mask is null)
            {
                target = sysAffinity;
            }
            else
            {
                var masked = (ulong)mask.Value & (ulong)(nuint)sysAffinity;
                if (masked == 0) return false;
                target = (nint)masked;
            }

            if (procAffinity != target && !SetProcessAffinityMask(handle, target))
            {
                accessDenied = Marshal.GetLastWin32Error() == ErrorAccessDenied;
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("TryApplyAffinity", $"TryApplyAffinity({pid}) failed: {ex.Message}");
            return false;
        }
        finally
        {
            if (handle != IntPtr.Zero) CloseHandle(handle);
        }
    }

    public static bool TrySuspendProcess(int pid, out bool accessDenied) =>
        TrySetProcessSuspended(pid, suspend: true, out accessDenied);

    public static bool TryResumeProcess(int pid, out bool accessDenied) =>
        TrySetProcessSuspended(pid, suspend: false, out accessDenied);

    private static bool TrySetProcessSuspended(int pid, bool suspend, out bool accessDenied)
    {
        accessDenied = false;
        var handle = IntPtr.Zero;
        try
        {
            handle = OpenProcess(ProcessSuspendResume, false, pid);
            if (handle == IntPtr.Zero)
            {
                accessDenied = Marshal.GetLastWin32Error() == ErrorAccessDenied;
                return false;
            }

            var status = suspend ? NtSuspendProcess(handle) : NtResumeProcess(handle);
            if (status is StatusAccessDenied or StatusPrivilegeNotHeld)
            {
                accessDenied = true;
                return false;
            }
            return status == 0;
        }
        catch (Exception ex)
        {
            AppLog.Warn("TrySetProcessSuspended", $"TrySetProcessSuspended({pid}, {suspend}) failed: {ex.Message}");
            return false;
        }
        finally
        {
            if (handle != IntPtr.Zero) CloseHandle(handle);
        }
    }

    public static void SetKeepAwake(bool keepAwake)
    {
        try
        {
            _ = SetThreadExecutionState(keepAwake ? EsContinuous | EsSystemRequired : EsContinuous);
        }
        catch (Exception ex)
        {
            AppLog.Warn("SetKeepAwake", $"SetKeepAwake({keepAwake}) failed: {ex.Message}");
        }
    }

    public static List<PowerPlanInfo> GetPowerPlans(out Guid activeScheme)
    {
        activeScheme = Guid.Empty;
        var plans = new List<PowerPlanInfo>();
        var seen = new HashSet<Guid>();

        var activePtr = IntPtr.Zero;
        try
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out activePtr) == 0 && activePtr != IntPtr.Zero)
            {
                activeScheme = Marshal.PtrToStructure<Guid>(activePtr);
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("PowerGetActiveScheme", $"PowerGetActiveScheme failed: {ex.Message}");
        }
        finally
        {
            if (activePtr != IntPtr.Zero) _ = LocalFree(activePtr);
        }

        var guidSize = (uint)Marshal.SizeOf<Guid>();
        var guidBuffer = Marshal.AllocHGlobal((int)guidSize);
        var nameCapacity = 512u;
        var nameBuffer = Marshal.AllocHGlobal((int)nameCapacity);
        try
        {
            for (uint index = 0; ; index++)
            {
                var size = guidSize;
                var err = PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, AccessScheme, index, guidBuffer, ref size);
                if (err == ErrorNoMoreItems) break;
                if (err != 0) break;

                var guid = Marshal.PtrToStructure<Guid>(guidBuffer);
                if (!seen.Add(guid)) continue;

                var nameSize = nameCapacity;
                var nameErr = PowerReadFriendlyName(IntPtr.Zero, ref guid, IntPtr.Zero, IntPtr.Zero, nameBuffer, ref nameSize);
                if (nameErr == ErrorMoreData && nameSize > nameCapacity)
                {
                    Marshal.FreeHGlobal(nameBuffer);
                    nameBuffer = IntPtr.Zero;
                    nameCapacity = nameSize;
                    nameBuffer = Marshal.AllocHGlobal((int)nameCapacity);
                    nameErr = PowerReadFriendlyName(IntPtr.Zero, ref guid, IntPtr.Zero, IntPtr.Zero, nameBuffer, ref nameSize);
                }

                var name = nameErr == 0 && nameSize > 0
                    ? Marshal.PtrToStringUni(nameBuffer, (int)(nameSize / 2))?.TrimEnd('\0')
                    : null;
                if (string.IsNullOrWhiteSpace(name)) name = guid.ToString();
                plans.Add(new PowerPlanInfo(guid, name));
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("GetPowerPlans", $"GetPowerPlans failed: {ex.Message}");
        }
        finally
        {
            Marshal.FreeHGlobal(guidBuffer);
            if (nameBuffer != IntPtr.Zero) Marshal.FreeHGlobal(nameBuffer);
        }

        return plans;
    }

    public static bool TrySetPowerPlan(Guid schemeGuid)
    {
        try
        {
            return PowerSetActiveScheme(IntPtr.Zero, ref schemeGuid) == 0;
        }
        catch (Exception ex)
        {
            AppLog.Warn("TrySetPowerPlan", $"TrySetPowerPlan({schemeGuid}) failed: {ex.Message}");
            return false;
        }
    }

    public static EcoPowerBackup? TryApplyEcoPower()
    {
        var plans = GetPowerPlans(out var activeScheme);
        if (activeScheme == Guid.Empty) return null;

        if (plans.Any(p => p.Id == PowerSaverSchemeGuid))
        {
            if (activeScheme != PowerSaverSchemeGuid)
            {
                var schemeBackup = new EcoPowerBackup(activeScheme, SwitchedScheme: true, null, null, null, null);
                EcoPowerBackupStore.Save(schemeBackup);
                if (TrySetPowerPlan(PowerSaverSchemeGuid)) return schemeBackup;
                EcoPowerBackupStore.Delete();
            }
            return new EcoPowerBackup(activeScheme, SwitchedScheme: false, null, null, null, null);
        }

        // Modern Standby systems often lack a Power Saver scheme; cap max CPU & disable boost directly.
        // Persist original values to disk before modifying the scheme so a crash/kill can recover on next launch.
        uint? savedAcThrottle = null;
        uint? savedDcThrottle = null;
        uint? savedAcBoost = null;
        uint? savedDcBoost = null;
        try
        {
            var sub = SubProcessorGuid;
            var throttle = ProcThrottleMaxGuid;
            var boost = PerfBoostModeGuid;

            if (PowerReadACValueIndex(IntPtr.Zero, ref activeScheme, ref sub, ref throttle, out var acThr) == 0 && acThr > 70)
            {
                savedAcThrottle = acThr;
            }
            if (PowerReadDCValueIndex(IntPtr.Zero, ref activeScheme, ref sub, ref throttle, out var dcThr) == 0 && dcThr > 70)
            {
                savedDcThrottle = dcThr;
            }
            if (PowerReadACValueIndex(IntPtr.Zero, ref activeScheme, ref sub, ref boost, out var acBoost) == 0 && acBoost != 0)
            {
                savedAcBoost = acBoost;
            }
            if (PowerReadDCValueIndex(IntPtr.Zero, ref activeScheme, ref sub, ref boost, out var dcBoost) == 0 && dcBoost != 0)
            {
                savedDcBoost = dcBoost;
            }

            if (savedAcThrottle.HasValue || savedDcThrottle.HasValue || savedAcBoost.HasValue || savedDcBoost.HasValue)
            {
                var backup = new EcoPowerBackup(activeScheme, SwitchedScheme: false, savedAcThrottle, savedDcThrottle, savedAcBoost, savedDcBoost);
                EcoPowerBackupStore.Save(backup);

                if (savedAcThrottle.HasValue) _ = PowerWriteACValueIndex(IntPtr.Zero, ref activeScheme, ref sub, ref throttle, 70);
                if (savedDcThrottle.HasValue) _ = PowerWriteDCValueIndex(IntPtr.Zero, ref activeScheme, ref sub, ref throttle, 70);
                if (savedAcBoost.HasValue) _ = PowerWriteACValueIndex(IntPtr.Zero, ref activeScheme, ref sub, ref boost, 0);
                if (savedDcBoost.HasValue) _ = PowerWriteDCValueIndex(IntPtr.Zero, ref activeScheme, ref sub, ref boost, 0);
                _ = PowerSetActiveScheme(IntPtr.Zero, ref activeScheme);
                return backup;
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("TryApplyEcoPower", $"TryApplyEcoPower fallback failed: {ex.Message}");
        }

        return new EcoPowerBackup(activeScheme, SwitchedScheme: false, savedAcThrottle, savedDcThrottle, savedAcBoost, savedDcBoost);
    }

    public static void RestoreEcoPower(EcoPowerBackup? backup)
    {
        if (backup is null)
        {
            EcoPowerBackupStore.Delete();
            return;
        }

        if (backup.SwitchedScheme)
        {
            _ = TrySetPowerPlan(backup.PreviousScheme);
            EcoPowerBackupStore.Delete();
            return;
        }

        if (!backup.SavedAcThrottle.HasValue && !backup.SavedDcThrottle.HasValue &&
            !backup.SavedAcBoost.HasValue && !backup.SavedDcBoost.HasValue)
        {
            EcoPowerBackupStore.Delete();
            return;
        }

        try
        {
            var scheme = backup.PreviousScheme;
            var sub = SubProcessorGuid;
            var throttle = ProcThrottleMaxGuid;
            var boost = PerfBoostModeGuid;

            if (backup.SavedAcThrottle is uint acThr) _ = PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref throttle, acThr);
            if (backup.SavedDcThrottle is uint dcThr) _ = PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref throttle, dcThr);
            if (backup.SavedAcBoost is uint acBoost) _ = PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref boost, acBoost);
            if (backup.SavedDcBoost is uint dcBoost) _ = PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref boost, dcBoost);
            _ = PowerSetActiveScheme(IntPtr.Zero, ref scheme);
            EcoPowerBackupStore.Delete();
        }
        catch (Exception ex)
        {
            AppLog.Warn("RestoreEcoPower", $"RestoreEcoPower failed: {ex.Message}");
        }
    }

    public static CpuTopology GetCpuTopology() => CachedCpuTopology.Value;

    private static CpuTopology QueryCpuTopology()
    {
        var cpuCount = ProcessRules.LogicalProcessorCount;
        var validBits = cpuCount == 64 ? ulong.MaxValue : (1UL << cpuCount) - 1UL;
        var buffer = IntPtr.Zero;
        try
        {
            uint len = 0;
            _ = GetLogicalProcessorInformationEx(0xFFFF, IntPtr.Zero, ref len);
            if (len == 0 || Marshal.GetLastWin32Error() != ErrorInsufficientBuffer)
            {
                return new CpuTopology(cpuCount, 0, null, null, []);
            }

            buffer = Marshal.AllocHGlobal((int)len);
            if (!GetLogicalProcessorInformationEx(0xFFFF, buffer, ref len))
            {
                return new CpuTopology(cpuCount, 0, null, null, []);
            }

            var groupAffinitySize = IntPtr.Size + 8; // nuint Mask + ushort Group + ushort[3] Reserved
            var cores = new List<(byte EfficiencyClass, ulong Mask)>();
            var l3Masks = new HashSet<ulong>();

            var offset = 0;
            while (offset + 8 <= (int)len)
            {
                var relationship = Marshal.ReadInt32(buffer, offset);
                var size = Marshal.ReadInt32(buffer, offset + 4);
                if (size <= 8 || offset + size > (int)len) break;

                if (relationship == RelationProcessorCore && offset + 32 <= (int)len)
                {
                    var efficiencyClass = Marshal.ReadByte(buffer, offset + 9);
                    var groupCount = (ushort)Marshal.ReadInt16(buffer, offset + 30);
                    var gaOffset = offset + 32;
                    for (var g = 0; g < groupCount && gaOffset + groupAffinitySize <= offset + size; g++)
                    {
                        var group = (ushort)Marshal.ReadInt16(buffer, gaOffset + IntPtr.Size);
                        if (group == 0)
                        {
                            var mask = ReadAffinityMask(buffer, gaOffset) & validBits;
                            if (mask != 0) cores.Add((efficiencyClass, mask));
                        }
                        gaOffset += groupAffinitySize;
                    }
                }
                else if (relationship == RelationCache && offset + 40 + groupAffinitySize <= offset + size)
                {
                    var level = Marshal.ReadByte(buffer, offset + 8);
                    if (level == 3)
                    {
                        var group = (ushort)Marshal.ReadInt16(buffer, offset + 40 + IntPtr.Size);
                        if (group == 0)
                        {
                            var mask = ReadAffinityMask(buffer, offset + 40) & validBits;
                            if (mask != 0) l3Masks.Add(mask);
                        }
                    }
                }

                offset += size;
            }

            ulong physicalMask = 0;
            foreach (var (_, mask) in cores)
            {
                physicalMask |= mask & (0UL - mask); // isolate lowest set bit per physical core
            }

            long? pCoreMask = null;
            long? eCoreMask = null;
            if (cores.Count > 1)
            {
                var minEff = cores.Min(c => c.EfficiencyClass);
                var maxEff = cores.Max(c => c.EfficiencyClass);
                if (maxEff > minEff)
                {
                    ulong pMask = 0;
                    ulong eMask = 0;
                    foreach (var (eff, mask) in cores)
                    {
                        if (eff == maxEff) pMask |= mask;
                        else eMask |= mask;
                    }
                    if (pMask != 0 && eMask != 0)
                    {
                        pCoreMask = (long)pMask;
                        eCoreMask = (long)eMask;
                    }
                }
            }

            var ccdMasks = l3Masks.Count >= 2
                ? l3Masks.OrderBy(m => m & (0UL - m)).Select(m => (long)m).ToArray()
                : [];

            return new CpuTopology(cpuCount, (long)physicalMask, pCoreMask, eCoreMask, ccdMasks);
        }
        catch (Exception ex)
        {
            AppLog.Warn("QueryCpuTopology", $"QueryCpuTopology failed: {ex.Message}");
            return new CpuTopology(cpuCount, 0, null, null, []);
        }
        finally
        {
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
        }
    }

    private static ulong ReadAffinityMask(IntPtr buffer, int offset) =>
        IntPtr.Size == 8 ? (ulong)Marshal.ReadInt64(buffer, offset) : (uint)Marshal.ReadInt32(buffer, offset);

    private static bool TryEnablePrivilege(string privilegeName)
    {
        lock (PrivilegeLock)
        {
            if (PrivilegeResults.TryGetValue(privilegeName, out var cached)) return cached;

            var enabled = false;
            var token = IntPtr.Zero;
            try
            {
                if (OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out token) &&
                    LookupPrivilegeValue(null, privilegeName, out var luid))
                {
                    var tp = new TokenPrivileges
                    {
                        PrivilegeCount = 1,
                        Luid = luid,
                        Attributes = SePrivilegeEnabled
                    };
                    enabled = AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero) &&
                              Marshal.GetLastWin32Error() == 0;
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("TryEnablePrivilege", $"TryEnablePrivilege({privilegeName}) failed: {ex.Message}");
            }
            finally
            {
                if (token != IntPtr.Zero) CloseHandle(token);
            }

            PrivilegeResults[privilegeName] = enabled;
            return enabled;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessMemoryCountersEx2
    {
        public uint Cb;
        public uint PageFaultCount;
        public nuint PeakWorkingSetSize;
        public nuint WorkingSetSize;
        public nuint QuotaPeakPagedPoolUsage;
        public nuint QuotaPagedPoolUsage;
        public nuint QuotaPeakNonPagedPoolUsage;
        public nuint QuotaNonPagedPoolUsage;
        public nuint PagefileUsage;
        public nuint PeakPagefileUsage;
        public nuint PrivateUsage;
        public nuint PrivateWorkingSetSize;
        public ulong SharedCommitUsage;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenPrivileges
    {
        public uint PrivilegeCount;
        public Luid Luid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessPowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LookupPrivilegeValue(string? lpSystemName, string lpName, out Luid lpLuid);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(IntPtr tokenHandle, bool disableAllPrivileges, ref TokenPrivileges newState, uint bufferLength, IntPtr previousState, IntPtr returnLength);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, [Out] char[] exeName, ref uint size);

    [DllImport("kernel32.dll")]
    private static extern bool K32EmptyWorkingSet(IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool K32GetProcessMemoryInfo(IntPtr process, ref ProcessMemoryCountersEx2 counters, uint cb);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessInformation(IntPtr hProcess, int processInformationClass, ref ProcessPowerThrottlingState processInformation, uint processInformationSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(IntPtr hProcess, int processInformationClass, ref ProcessPowerThrottlingState processInformation, uint processInformationSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessAffinityMask(IntPtr hProcess, out nint lpProcessAffinityMask, out nint lpSystemAffinityMask);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessAffinityMask(IntPtr hProcess, nint dwProcessAffinityMask);

    [DllImport("ntdll.dll")]
    private static extern uint NtQueryInformationProcess(IntPtr processHandle, int processInformationClass, out int processInformation, int processInformationLength, out int returnLength);

    [DllImport("ntdll.dll")]
    private static extern uint NtSetInformationProcess(IntPtr processHandle, int processInformationClass, ref int processInformation, int processInformationLength);

    [DllImport("ntdll.dll")]
    private static extern uint NtSetSystemInformation(int systemInformationClass, ref int systemInformation, int systemInformationLength);

    [DllImport("ntdll.dll")]
    private static extern uint NtSuspendProcess(IntPtr processHandle);

    [DllImport("ntdll.dll")]
    private static extern uint NtResumeProcess(IntPtr processHandle);

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint esFlags);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetLogicalProcessorInformationEx(int relationshipType, IntPtr buffer, ref uint returnedLength);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid schemeGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerEnumerate(IntPtr rootPowerKey, IntPtr schemeGuid, IntPtr subGroupOfPowerSettingsGuid, uint accessFlags, uint index, IntPtr buffer, ref uint bufferSize);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadFriendlyName(IntPtr rootPowerKey, ref Guid schemeGuid, IntPtr subGroupOfPowerSettingsGuid, IntPtr powerSettingGuid, IntPtr buffer, ref uint bufferSize);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadACValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid, ref Guid powerSettingGuid, out uint acValueIndex);

    [DllImport("powrprof.dll")]
    private static extern uint PowerWriteACValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid, ref Guid powerSettingGuid, uint acValueIndex);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadDCValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid, ref Guid powerSettingGuid, out uint dcValueIndex);

    [DllImport("powrprof.dll")]
    private static extern uint PowerWriteDCValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupOfPowerSettingsGuid, ref Guid powerSettingGuid, uint dcValueIndex);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(int access, bool inheritHandle, int processId);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string lpString);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int dwProcessId);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint message, uint action, IntPtr pChangeFilterStruct);
}
