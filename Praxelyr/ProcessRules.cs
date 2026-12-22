using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace Praxelyr;

internal readonly record struct MemorySnapshot(long TotalBytes, long AvailableBytes, int UsedPercent);

internal sealed record CpuTopology(int CpuCount, long PhysicalMask, long? PCoreMask, long? ECoreMask, long[] CcdMasks);

internal readonly record struct ProcessMatchSnapshot(int[] Pids, long WorkingSetBytes, string? ActualPriority, bool AccessDenied);

internal readonly record struct ProcessChoice(string Name, string Path, int Count)
{
    public override string ToString() => string.IsNullOrEmpty(Path) ? Name : $"{Name} - {Path}";
}

internal static class ProcessRules
{
    public const int DefaultAutoTrimThreshold = 85;
    public static readonly string[] ValidPriorities = ["Idle", "Below normal", "Normal", "Above normal", "High"];
    public static readonly string[] ValidIoPriorities = ["Very low", "Low", "Normal", "High"];
    public static readonly int[] AutoTrimThresholds = [50, 60, 70, 75, 80, 85, 90, 95];
    public static readonly int[] AppAutoTrimLimitsMb = [0, 256, 512, 1024, 2048, 4096, 8192];

    public static int LogicalProcessorCount => Math.Clamp(Environment.ProcessorCount, 1, 64);

    public static int NormalizeAppAutoTrimMb(int value)
    {
        if (value <= 0) return 0;
        var best = AppAutoTrimLimitsMb[1];
        var bestDiff = Math.Abs(value - best);
        for (var i = 2; i < AppAutoTrimLimitsMb.Length; i++)
        {
            var candidate = AppAutoTrimLimitsMb[i];
            var diff = Math.Abs(value - candidate);
            if (diff < bestDiff)
            {
                best = candidate;
                bestDiff = diff;
            }
        }
        return best;
    }

    public static string FormatAppAutoTrimMb(int mb)
    {
        if (mb <= 0) return "Off";
        if (mb >= 1024 && mb % 1024 == 0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{mb / 1024} GB");
        }
        return string.Create(CultureInfo.InvariantCulture, $"{mb} MB");
    }

    public static int NormalizeAutoTrimThreshold(int? value)
    {
        if (value is null) return DefaultAutoTrimThreshold;
        var v = value.Value;
        var best = AutoTrimThresholds[0];
        var bestDiff = Math.Abs(v - best);
        for (var i = 1; i < AutoTrimThresholds.Length; i++)
        {
            var candidate = AutoTrimThresholds[i];
            var diff = Math.Abs(v - candidate);
            if (diff < bestDiff)
            {
                best = candidate;
                bestDiff = diff;
            }
        }
        return best;
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 0) bytes = 0;
        const long gib = 1024L * 1024 * 1024;
        const long mib = 1024L * 1024;

        if (bytes >= gib || (bytes >= mib && Math.Round(bytes / (double)mib) >= 1024))
        {
            return string.Create(CultureInfo.InvariantCulture, $"{bytes / (double)gib:0.0} GB");
        }
        if (bytes >= mib || Math.Round(bytes / 1024d) >= 1024)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{bytes / (double)mib:0} MB");
        }
        return string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024d:0} KB");
    }

    public static string NormalizePriority(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "Normal";
        var trimmed = value.Trim();
        foreach (var valid in ValidPriorities)
        {
            if (string.Equals(valid, trimmed, StringComparison.OrdinalIgnoreCase)) return valid;
        }
        return "Normal";
    }

    public static string NormalizeIoPriority(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "Normal";
        var trimmed = value.Trim();
        foreach (var valid in ValidIoPriorities)
        {
            if (string.Equals(valid, trimmed, StringComparison.OrdinalIgnoreCase)) return valid;
        }
        return "Normal";
    }

    public static int ToIoPriorityValue(string? value) => NormalizeIoPriority(value) switch
    {
        "Very low" => 0,
        "Low" => 1,
        "High" => 3,
        _ => 2
    };

    public static ProcessPriorityClass ToPriorityClass(string? value) => NormalizePriority(value) switch
    {
        "Idle" => ProcessPriorityClass.Idle,
        "Below normal" => ProcessPriorityClass.BelowNormal,
        "Above normal" => ProcessPriorityClass.AboveNormal,
        "High" => ProcessPriorityClass.High,
        _ => ProcessPriorityClass.Normal
    };

    public static string FromPriorityClass(ProcessPriorityClass value) => value switch
    {
        ProcessPriorityClass.Idle => "Idle",
        ProcessPriorityClass.BelowNormal => "Below normal",
        ProcessPriorityClass.AboveNormal => "Above normal",
        ProcessPriorityClass.High => "High",
        ProcessPriorityClass.RealTime => "Real-time",
        _ => "Normal"
    };

    public static long? NormalizeAffinityMask(long? mask, int cpuCount)
    {
        if (mask is null or 0) return null;
        var clamped = Math.Clamp(cpuCount, 1, 64);
        var validBits = clamped == 64 ? ulong.MaxValue : (1UL << clamped) - 1UL;
        var effective = (ulong)mask.Value & validBits;
        if (effective == 0 || effective == validBits) return null;
        return (long)effective;
    }

    public static string FormatAffinity(long? mask, int cpuCount)
    {
        var clamped = Math.Clamp(cpuCount, 1, 64);
        var normalized = NormalizeAffinityMask(mask, clamped);
        if (normalized is null) return "All";

        var ranges = new List<string>();
        var selectedCount = 0;
        var i = 0;
        while (i < clamped)
        {
            if ((normalized.Value & (1L << i)) == 0)
            {
                i++;
                continue;
            }
            var start = i;
            while (i + 1 < clamped && (normalized.Value & (1L << (i + 1))) != 0)
            {
                i++;
            }
            selectedCount += (i - start) + 1;
            ranges.Add(start == i ? start.ToString(CultureInfo.InvariantCulture) : $"{start}-{i}");
            i++;
        }

        var joined = string.Join(", ", ranges);
        return joined.Length <= 18 ? joined : $"{selectedCount} / {clamped} cores";
    }

    public static bool MatchesTrackedPath(string? imagePath, string trackedPath)
    {
        if (string.IsNullOrEmpty(trackedPath)) return true;
        if (string.IsNullOrEmpty(imagePath)) return false;
        return string.Equals(imagePath, trackedPath, StringComparison.OrdinalIgnoreCase);
    }

    internal static long TryGetStartTimeTicks(Process proc)
    {
        try
        {
            return proc.StartTime.ToUniversalTime().Ticks;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            return 0;
        }
    }
}
