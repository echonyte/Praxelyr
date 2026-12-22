using System.Diagnostics;
using Xunit;

namespace Praxelyr.Tests;

public sealed class CoreTests : IDisposable
{
    private readonly string tempDir = Path.Combine(Path.GetTempPath(), "PraxelyrTests_" + Guid.NewGuid().ToString("N"));

    public CoreTests()
    {
        Directory.CreateDirectory(tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(tempDir, recursive: true); }
        catch { }
    }

    [Theory]
    [InlineData(@"C:\Apps\Foo.exe", @"C:\Apps\Foo.exe", true)]
    [InlineData(@"c:\apps\foo.exe", @"C:\Apps\Foo.exe", true)]
    [InlineData(@"C:\Other\Foo.exe", @"C:\Apps\Foo.exe", false)]
    [InlineData(null, @"C:\Apps\Foo.exe", false)]
    [InlineData("", @"C:\Apps\Foo.exe", false)]
    [InlineData(null, "", true)]
    [InlineData(@"C:\Any\vgc.exe", "", true)]
    public void MatchesTrackedPath_HandlesPathAndRestrictedEntries(string? imagePath, string trackedPath, bool expected)
    {
        Assert.Equal(expected, ProcessRules.MatchesTrackedPath(imagePath, trackedPath));
    }

    [Theory]
    [InlineData("high", "High")]
    [InlineData("  Below Normal ", "Below normal")]
    [InlineData("unknown", "Normal")]
    [InlineData(null, "Normal")]
    public void NormalizePriority_NormalizesAndDefaults(string? input, string expected)
    {
        Assert.Equal(expected, ProcessRules.NormalizePriority(input));
    }

    [Theory]
    [InlineData("Idle", ProcessPriorityClass.Idle)]
    [InlineData("Below normal", ProcessPriorityClass.BelowNormal)]
    [InlineData("Normal", ProcessPriorityClass.Normal)]
    [InlineData("Above normal", ProcessPriorityClass.AboveNormal)]
    [InlineData("High", ProcessPriorityClass.High)]
    public void PriorityClass_RoundTrips(string label, ProcessPriorityClass expectedClass)
    {
        Assert.Equal(expectedClass, ProcessRules.ToPriorityClass(label));
        Assert.Equal(label, ProcessRules.FromPriorityClass(expectedClass));
    }

    [Fact]
    public void FromPriorityClass_PreservesRealTimeLabel()
    {
        Assert.Equal("Real-time", ProcessRules.FromPriorityClass(ProcessPriorityClass.RealTime));
    }

    [Theory]
    [InlineData(-100L, "0 KB")]
    [InlineData(0L, "0 KB")]
    [InlineData(512_000L, "500 KB")]
    [InlineData(1_048_500L, "1 MB")]
    [InlineData(10_485_760L, "10 MB")]
    [InlineData(1_073_600_000L, "1.0 GB")]
    [InlineData(2_147_483_648L, "2.0 GB")]
    public void FormatBytes_FormatsBinaryUnitsWithout1024Artifacts(long bytes, string expected)
    {
        Assert.Equal(expected, ProcessRules.FormatBytes(bytes));
    }

    [Fact]
    public void TrackedApplication_KeyAndExeNameHandlePathAndNameOnly()
    {
        var withPath = new TrackedApplication { Name = "CustomName", Path = @"C:\Tools\MyApp.exe" };
        Assert.Equal(@"C:\Tools\MyApp.exe", withPath.GetKey());
        Assert.Equal("MyApp", withPath.GetExeName());

        var nameOnly = new TrackedApplication { Name = "vgc", Path = "" };
        Assert.Equal("vgc", nameOnly.GetKey());
        Assert.Equal("vgc", nameOnly.GetExeName());
    }

    [Fact]
    public void SettingsStore_SaveRoundTripsAndCleansTempFile()
    {
        var path = Path.Combine(tempDir, "roundtrip.json");
        var store = new SettingsStore(path);
        store.Applications.Add(new TrackedApplication { Name = "Note", Path = @"C:\Windows\notepad.exe", Priority = "High" });
        store.Applications.Add(new TrackedApplication { Name = "vgc", Path = "", Priority = "Normal" });
        store.Save();

        Assert.False(File.Exists(path + ".tmp"));

        var reloaded = new SettingsStore(path);
        Assert.Null(reloaded.LoadWarning);
        Assert.Equal(2, reloaded.Applications.Count);
        Assert.Equal("High", reloaded.Applications[0].Priority);
        Assert.Equal("vgc", reloaded.Applications[1].Name);
    }

    [Fact]
    public void SettingsStore_SanitizesNullsDuplicatesAndNormalizesPriority()
    {
        var path = Path.Combine(tempDir, "settings.json");
        File.WriteAllText(path, """
        {
          "Applications": [
            null,
            { "Name": null, "Path": null, "Priority": "High" },
            { "Name": "AppOne", "Path": "C:\\Games\\..\\Games\\AppOne.exe", "Priority": "above normal" },
            { "Name": "AppOneDup", "Path": "c:\\games\\appone.exe", "Priority": "Idle" },
            { "Name": "InvalidPath", "Path": "C:\\Bad\u0000Path\\app.exe", "Priority": "Normal" },
            { "Name": "vgc", "Path": "", "Priority": "bogus" }
          ]
        }
        """);

        var store = new SettingsStore(path);
        Assert.Null(store.LoadWarning);
        Assert.Equal(3, store.Applications.Count);

        Assert.Equal("AppOne", store.Applications[0].Name);
        Assert.Equal(@"C:\Games\AppOne.exe", store.Applications[0].Path);
        Assert.Equal("Above normal", store.Applications[0].Priority);

        Assert.Equal("InvalidPath", store.Applications[1].Name);
        Assert.Equal(string.Empty, store.Applications[1].Path);

        Assert.Equal("vgc", store.Applications[2].Name);
        Assert.Equal(string.Empty, store.Applications[2].Path);
        Assert.Equal("Normal", store.Applications[2].Priority);
    }

    [Fact]
    public void SettingsStore_CorruptJsonCreatesBackupAndWarning()
    {
        var path = Path.Combine(tempDir, "settings.json");
        File.WriteAllText(path, "{ this is not valid json");

        var store = new SettingsStore(path);
        Assert.NotNull(store.LoadWarning);
        Assert.False(store.IsReadOnlyDueToLoadError);
        Assert.Empty(store.Applications);
        Assert.True(File.Exists(path + ".corrupt"));
        Assert.Equal("{ this is not valid json", File.ReadAllText(path + ".corrupt"));
    }

    [Fact]
    public void SettingsStore_LockedFileMarksReadOnlyWithoutCorruptBackup()
    {
        var path = Path.Combine(tempDir, "locked.json");
        File.WriteAllText(path, "{\"Applications\":[]}");

        using var lockStream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var store = new SettingsStore(path);

        Assert.True(store.IsReadOnlyDueToLoadError);
        Assert.NotNull(store.LoadWarning);
        Assert.False(File.Exists(path + ".corrupt"));
        Assert.Throws<IOException>(() => store.Save());
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\Praxelyr\\Praxelyr.exe\" --minimized", @"C:\Program Files\Praxelyr\Praxelyr.exe", true)]
    [InlineData("c:\\program files\\praxelyr\\praxelyr.exe", @"C:\Program Files\Praxelyr\Praxelyr.exe", true)]
    [InlineData("C:\\Program Files\\Praxelyr\\Praxelyr.exe --minimized", @"C:\Program Files\Praxelyr\Praxelyr.exe", true)]
    [InlineData("\"C:\\Program Files\\Praxelyr\\Praxelyr.exe", @"C:\Program Files\Praxelyr\Praxelyr.exe", false)]
    [InlineData("C:\\Apps\\PraxelyrBin --minimized", @"C:\Apps\PraxelyrBin", true)]
    [InlineData("\"C:\\Bad\0Path\\Praxelyr.exe\"", @"C:\Apps\Praxelyr.exe", false)]
    [InlineData("\"D:\\Old\\Praxelyr.exe\" --minimized", @"C:\Program Files\Praxelyr\Praxelyr.exe", false)]
    [InlineData(null, @"C:\Program Files\Praxelyr\Praxelyr.exe", false)]
    public void StartupRegistry_MatchesExecutablePathCorrectly(string? regValue, string exePath, bool expected)
    {
        Assert.Equal(expected, StartupRegistry.MatchesExecutablePath(regValue, exePath));
    }

    [Fact]
    public void IconFactory_CreatesOwnedIconsAtStandardSizes()
    {
        using var small = IconFactory.Create(16);
        using var large = IconFactory.Create(32);

        Assert.Equal(16, small.Width);
        Assert.Equal(16, small.Height);
        Assert.Equal(32, large.Width);
        Assert.Equal(32, large.Height);
    }

    [Fact]
    public void SettingsStore_DerivesNameFromPathWhenNameMissing()
    {
        var path = Path.Combine(tempDir, "derive.json");
        File.WriteAllText(path, """
        {
          "Applications": [
            { "Name": "", "Path": "C:\\Tools\\SampleApp.exe", "Priority": "High" }
          ]
        }
        """);

        var store = new SettingsStore(path);
        Assert.Single(store.Applications);
        Assert.Equal("SampleApp", store.Applications[0].Name);
        Assert.Equal("High", store.Applications[0].Priority);
    }

    [Theory]
    [InlineData("very low", "Very low", 0)]
    [InlineData("LOW", "Low", 1)]
    [InlineData("normal", "Normal", 2)]
    [InlineData("high", "High", 3)]
    [InlineData("invalid", "Normal", 2)]
    [InlineData(null, "Normal", 2)]
    public void IoPriority_NormalizesAndMapsValue(string? input, string expectedLabel, int expectedValue)
    {
        Assert.Equal(expectedLabel, ProcessRules.NormalizeIoPriority(input));
        Assert.Equal(expectedValue, ProcessRules.ToIoPriorityValue(input));
    }

    [Theory]
    [InlineData(null, 8, null, "All")]
    [InlineData(0L, 8, null, "All")]
    [InlineData(0b1111_1111L, 8, null, "All")]
    [InlineData(0b0000_1111L, 8, 0b0000_1111L, "0-3")]
    [InlineData(0b0001_0101L, 8, 0b0001_0101L, "0, 2, 4")]
    [InlineData(0b1_0000_0000L, 8, null, "All")]
    [InlineData(unchecked((long)(1UL << 63)), 64, unchecked((long)(1UL << 63)), "63")]
    [InlineData(-1L, 64, null, "All")]
    [InlineData(0b01L, 0, null, "All")]
    [InlineData(0b01L, 1, null, "All")]
    [InlineData(0b11L, 128, 0b11L, "0-1")]
    public void Affinity_NormalizesAndFormatsCorrectly(long? mask, int cpuCount, long? expectedMask, string expectedLabel)
    {
        Assert.Equal(expectedMask, ProcessRules.NormalizeAffinityMask(mask, cpuCount));
        Assert.Equal(expectedLabel, ProcessRules.FormatAffinity(mask, cpuCount));
    }

    [Fact]
    public void FormatAffinity_UsesCoreCountSummaryWhenRangeStringExceedsLimit()
    {
        // Even cores 0, 2, 4, ..., 30 -> long comma-separated string > 18 chars
        var mask = 0x5555_5555L;
        Assert.Equal("16 / 32 cores", ProcessRules.FormatAffinity(mask, 32));
    }

    [Theory]
    [InlineData(null, 85)]
    [InlineData(10, 50)]
    [InlineData(60, 60)]
    [InlineData(62, 60)]
    [InlineData(78, 80)]
    [InlineData(999, 95)]
    public void NormalizeAutoTrimThreshold_SnapsToSharedChoices(int? input, int expected)
    {
        Assert.Equal(expected, ProcessRules.NormalizeAutoTrimThreshold(input));
        Assert.Contains(expected, ProcessRules.AutoTrimThresholds);
    }

    [Theory]
    [InlineData(-100, 0, "Off")]
    [InlineData(0, 0, "Off")]
    [InlineData(128, 256, "256 MB")]
    [InlineData(512, 512, "512 MB")]
    [InlineData(900, 1024, "1 GB")]
    [InlineData(2048, 2048, "2 GB")]
    [InlineData(5000, 4096, "4 GB")]
    [InlineData(16384, 8192, "8 GB")]
    public void AppAutoTrimMb_NormalizesAndFormats(int input, int expectedMb, string expectedLabel)
    {
        Assert.Equal(expectedMb, ProcessRules.NormalizeAppAutoTrimMb(input));
        Assert.Equal(expectedLabel, ProcessRules.FormatAppAutoTrimMb(expectedMb));
    }

    [Fact]
    public void SettingsStore_PersistsTuningAndAutoTrimSettings()
    {
        var path = Path.Combine(tempDir, "tuning.json");
        var affinityMask = ProcessRules.LogicalProcessorCount > 1 ? 0b1L : (long?)null;
        var store = new SettingsStore(path)
        {
            AutoTrimEnabled = true,
            AutoTrimThresholdPercent = 60
        };
        store.Applications.Add(new TrackedApplication
        {
            Name = "Discord",
            Path = @"C:\Apps\Discord.exe",
            Priority = "Below normal",
            IoPriority = "Low",
            EfficiencyMode = true,
            AffinityMask = affinityMask,
            PreventSleep = true,
            AutoTrimMb = 1024
        });
        store.Save();

        var reloaded = new SettingsStore(path);
        Assert.True(reloaded.AutoTrimEnabled);
        Assert.Equal(60, reloaded.AutoTrimThresholdPercent);
        Assert.Single(reloaded.Applications);
        Assert.Equal("Low", reloaded.Applications[0].IoPriority);
        Assert.True(reloaded.Applications[0].EfficiencyMode);
        Assert.Equal(affinityMask, reloaded.Applications[0].AffinityMask);
        Assert.True(reloaded.Applications[0].PreventSleep);
        Assert.Equal(1024, reloaded.Applications[0].AutoTrimMb);
    }

    [Theory]
    [InlineData(10, 50)]
    [InlineData(999, 95)]
    public void SettingsStore_ClampsOutOfRangeAutoTrimThresholdOnLoadAndSave(int rawValue, int expected)
    {
        var path = Path.Combine(tempDir, $"clamp_{rawValue}.json");
        File.WriteAllText(path, $$"""
        {
          "AutoTrimEnabled": true,
          "AutoTrimThresholdPercent": {{rawValue}}
        }
        """);

        var store = new SettingsStore(path);
        Assert.Equal(expected, store.AutoTrimThresholdPercent);

        store.AutoTrimThresholdPercent = rawValue;
        store.Save();
        var reloaded = new SettingsStore(path);
        Assert.Equal(expected, reloaded.AutoTrimThresholdPercent);
    }

    [Fact]
    public void ProcessInterop_TryQueryProcessBasics_ReadsCurrentProcessPathAndMemory()
    {
        ProcessInterop.TryQueryProcessBasics(Environment.ProcessId, out var imagePath, out var privateWorkingSet);

        Assert.False(string.IsNullOrEmpty(imagePath));
        Assert.True(privateWorkingSet.HasValue && privateWorkingSet.Value > 0);
    }

    [Fact]
    public void ProcessInterop_GetCpuTopology_ReturnsValidMasks()
    {
        var topology = ProcessInterop.GetCpuTopology();

        Assert.Equal(ProcessRules.LogicalProcessorCount, topology.CpuCount);
        Assert.NotEqual(0, topology.PhysicalMask);
        if (topology.PCoreMask.HasValue && topology.ECoreMask.HasValue)
        {
            Assert.Equal(0, topology.PCoreMask.Value & topology.ECoreMask.Value);
        }
    }

    [Fact]
    public void SettingsStore_PersistsCpuGuardEnabled()
    {
        var path = Path.Combine(tempDir, "cpuguard.json");
        var store = new SettingsStore(path) { CpuGuardEnabled = true };
        store.Save();

        var reloaded = new SettingsStore(path);
        Assert.True(reloaded.CpuGuardEnabled);
    }

    [Fact]
    public void CpuGuardEngine_RestrainsSustainedBackgroundCpuAndReleasesCleanly()
    {
        var engine = new CpuGuardEngine();
        const int cpus = 4;
        const int pid = 1234;
        const long startTicks = 99999;

        // Baseline sample
        Assert.Empty(engine.EvaluateTick([new ProcessCpuReading(pid, startTicks, "compiler", 0, ProcessPriorityClass.Normal, false)], 999, 1, cpus, 0));

        // First high tick (~50% total CPU across 4 cores): not yet restrained
        Assert.Empty(engine.EvaluateTick([new ProcessCpuReading(pid, startTicks, "compiler", 4000, ProcessPriorityClass.Normal, false)], 999, 1, cpus, 2000));

        // Second consecutive high tick: restrained to BelowNormal
        var restrain = engine.EvaluateTick([new ProcessCpuReading(pid, startTicks, "compiler", 8000, ProcessPriorityClass.Normal, false)], 999, 1, cpus, 4000);
        Assert.Single(restrain);
        Assert.True(restrain[0].IsRestrain);
        Assert.Equal(ProcessPriorityClass.BelowNormal, restrain[0].TargetPriority);
        Assert.Equal(1, engine.RestrainedCount);

        // First low tick: still restrained (hysteresis)
        Assert.Empty(engine.EvaluateTick([new ProcessCpuReading(pid, startTicks, "compiler", 8100, ProcessPriorityClass.BelowNormal, false)], 999, 1, cpus, 6000));

        // Second low tick: restored to Normal
        var release = engine.EvaluateTick([new ProcessCpuReading(pid, startTicks, "compiler", 8200, ProcessPriorityClass.BelowNormal, false)], 999, 1, cpus, 8000);
        Assert.Single(release);
        Assert.False(release[0].IsRestrain);
        Assert.Equal(ProcessPriorityClass.Normal, release[0].TargetPriority);
        Assert.Equal(0, engine.RestrainedCount);
    }

    [Fact]
    public void CpuGuardEngine_ReleasesImmediatelyOnForegroundAndSkipsProtectedProcesses()
    {
        var engine = new CpuGuardEngine();
        const int cpus = 2;

        // Protected & tracked processes must never be restrained
        for (long t = 0; t <= 6000; t += 2000)
        {
            var actions = engine.EvaluateTick([
                new ProcessCpuReading(10, 100, "dwm", t * 2, ProcessPriorityClass.Normal, false),
                new ProcessCpuReading(20, 200, "game", t * 2, ProcessPriorityClass.Normal, true),
                new ProcessCpuReading(30, 300, "worker", t * 2, ProcessPriorityClass.High, false)
            ], foregroundPid: 999, selfPid: 1, cpus, t);
            Assert.Empty(actions);
        }

        // Restrain normal background process, then bring to foreground -> immediate release
        Assert.Empty(engine.EvaluateTick([new ProcessCpuReading(50, 500, "archiver", 0, ProcessPriorityClass.Normal, false)], 999, 1, cpus, 0));
        Assert.Empty(engine.EvaluateTick([new ProcessCpuReading(50, 500, "archiver", 2000, ProcessPriorityClass.Normal, false)], 999, 1, cpus, 2000));
        Assert.Single(engine.EvaluateTick([new ProcessCpuReading(50, 500, "archiver", 4000, ProcessPriorityClass.Normal, false)], 999, 1, cpus, 4000));

        var fgRelease = engine.EvaluateTick([new ProcessCpuReading(50, 500, "archiver", 6000, ProcessPriorityClass.BelowNormal, false)], foregroundPid: 50, selfPid: 1, cpus, 6000);
        Assert.Single(fgRelease);
        Assert.False(fgRelease[0].IsRestrain);
        Assert.Equal(0, engine.RestrainedCount);
    }

    [Fact]
    public void CpuGuardEngine_HandlesPidReuseAndReleaseAll()
    {
        var engine = new CpuGuardEngine();
        const int cpus = 2;

        // Restrain PID 70 with startTicks=700
        engine.EvaluateTick([new ProcessCpuReading(70, 700, "jobA", 0, ProcessPriorityClass.Normal, false)], 999, 1, cpus, 0);
        engine.EvaluateTick([new ProcessCpuReading(70, 700, "jobA", 2000, ProcessPriorityClass.Normal, false)], 999, 1, cpus, 2000);
        Assert.Single(engine.EvaluateTick([new ProcessCpuReading(70, 700, "jobA", 4000, ProcessPriorityClass.Normal, false)], 999, 1, cpus, 4000));
        Assert.Equal(1, engine.RestrainedCount);

        // PID 70 reused with different startTicks=701 -> old restraint evicted, no false release emitted
        Assert.Empty(engine.EvaluateTick([new ProcessCpuReading(70, 701, "jobB", 0, ProcessPriorityClass.Normal, false)], 999, 1, cpus, 6000));
        Assert.Equal(0, engine.RestrainedCount);

        // Restrain again and verify ReleaseAll
        engine.EvaluateTick([new ProcessCpuReading(70, 701, "jobB", 2000, ProcessPriorityClass.Normal, false)], 999, 1, cpus, 8000);
        engine.EvaluateTick([new ProcessCpuReading(70, 701, "jobB", 4000, ProcessPriorityClass.Normal, false)], 999, 1, cpus, 10000);
        var released = engine.ReleaseAll();
        Assert.Single(released);
        Assert.Equal(ProcessPriorityClass.Normal, released[0].TargetPriority);
        Assert.Equal(0, engine.RestrainedCount);
    }

    [Fact]
    public void EcoPowerBackupStore_RoundTripsAndDeletes()
    {
        var path = Path.Combine(tempDir, "eco-backup.json");
        var backup = new EcoPowerBackup(Guid.NewGuid(), SwitchedScheme: false, 100, 100, 2, 1);

        Assert.Null(EcoPowerBackupStore.TryLoad(path));

        EcoPowerBackupStore.Save(backup, path);
        var loaded = EcoPowerBackupStore.TryLoad(path);
        Assert.NotNull(loaded);
        Assert.Equal(backup, loaded);
        Assert.False(File.Exists(path + ".tmp"));

        EcoPowerBackupStore.Delete(path);
        Assert.Null(EcoPowerBackupStore.TryLoad(path));
    }

    [Fact]
    public void AppLog_WritesEntryToFile()
    {
        var path = Path.Combine(tempDir, "logs", "error.log");
        AppLog.Error("TestContext", "boom", path);

        Assert.True(File.Exists(path));
        var content = File.ReadAllText(path);
        Assert.Contains("TestContext: boom", content);
    }

    [Fact]
    public void CpuGuardEngine_TryReleasePid_ReleasesSingleProcessOnly()
    {
        var engine = new CpuGuardEngine();
        const int cpus = 2;

        engine.EvaluateTick([
            new ProcessCpuReading(10, 100, "job1", 0, ProcessPriorityClass.Normal, false),
            new ProcessCpuReading(20, 200, "job2", 0, ProcessPriorityClass.Normal, false)
        ], 999, 1, cpus, 0);
        engine.EvaluateTick([
            new ProcessCpuReading(10, 100, "job1", 2000, ProcessPriorityClass.Normal, false),
            new ProcessCpuReading(20, 200, "job2", 2000, ProcessPriorityClass.Normal, false)
        ], 999, 1, cpus, 2000);
        var restrained = engine.EvaluateTick([
            new ProcessCpuReading(10, 100, "job1", 4000, ProcessPriorityClass.Normal, false),
            new ProcessCpuReading(20, 200, "job2", 4000, ProcessPriorityClass.Normal, false)
        ], 999, 1, cpus, 4000);
        Assert.Equal(2, restrained.Count);
        Assert.Equal(2, engine.RestrainedCount);

        Assert.True(engine.TryReleasePid(10, out var released));
        Assert.Equal(10, released.Pid);
        Assert.False(released.IsRestrain);
        Assert.Equal(ProcessPriorityClass.Normal, released.TargetPriority);
        Assert.Equal(1, engine.RestrainedCount);
        Assert.False(engine.TryReleasePid(10, out _));
    }

    [Fact]
    public void DampenedProcessStore_RoundTripsDeletesAndHandlesCorrupt()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"praxelyr-damp-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "dampened.json");
        try
        {
            var input = new List<DampenedProcessRecord>
            {
                new(1234, 999_001, (int)ProcessPriorityClass.Normal, 2, 1u, 0u, IsEco: true),
                new(5678, 999_002, (int)ProcessPriorityClass.Normal, null, null, null, IsEco: false)
            };

            DampenedProcessStore.Save(input, path);
            Assert.True(File.Exists(path));

            var loaded = DampenedProcessStore.TryLoad(path);
            Assert.Equal(2, loaded.Count);
            Assert.Equal(input[0], loaded[0]);
            Assert.Equal(input[1], loaded[1]);

            DampenedProcessStore.Save([], path);
            Assert.False(File.Exists(path));

            File.WriteAllText(path, "{ broken json");
            Assert.Empty(DampenedProcessStore.TryLoad(path));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void CpuGuard_GetRestrainedSnapshot_ReturnsActiveEntries()
    {
        var engine = new CpuGuardEngine();
        ProcessCpuReading[] tick0 = [new(42, 555_000, "ffmpeg", 1000, ProcessPriorityClass.Normal, false)];
        ProcessCpuReading[] tick1 = [new(42, 555_000, "ffmpeg", 2000, ProcessPriorityClass.Normal, false)];
        ProcessCpuReading[] tick2 = [new(42, 555_000, "ffmpeg", 3000, ProcessPriorityClass.Normal, false)];

        Assert.Empty(engine.EvaluateTick(tick0, foregroundPid: 0, selfPid: 99, processorCount: 4, nowTickMs: 0));
        Assert.Empty(engine.EvaluateTick(tick1, foregroundPid: 0, selfPid: 99, processorCount: 4, nowTickMs: 1000));
        Assert.Single(engine.EvaluateTick(tick2, foregroundPid: 0, selfPid: 99, processorCount: 4, nowTickMs: 2000));

        var snapshot = engine.GetRestrainedSnapshot();
        var item = Assert.Single(snapshot);
        Assert.Equal(42, item.Pid);
        Assert.Equal(555_000, item.StartTimeTicks);
        Assert.Equal(ProcessPriorityClass.Normal, item.OriginalPriority);
    }

    [Fact]
    public void StartupTask_BuildAndParseXml_EscapesSpecialCharacters()
    {
        const string exePath = @"C:\Program Files\R&D Tools\Praxelyr.exe";
        var xml = StartupTask.BuildTaskXml(exePath, @"PC\User");

        Assert.Contains("HighestAvailable", xml);
        Assert.Contains("InteractiveToken", xml);
        Assert.Contains("--minimized", xml);
        Assert.Contains("&amp;", xml);
        Assert.Equal(exePath, StartupTask.TryParseCommand(xml));
    }

    [Fact]
    public void AppLog_Warn_ThrottlesDuplicateKeys()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"praxelyr-log-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "error.log");
        var keyA = $"WarnTestA-{Guid.NewGuid():N}";
        var keyB = $"WarnTestB-{Guid.NewGuid():N}";
        try
        {
            AppLog.Warn(keyA, "first", path);
            AppLog.Warn(keyA, "second (should be suppressed)", path);
            Assert.Single(File.ReadAllLines(path));

            AppLog.Warn(keyB, "other key", path);
            var lines = File.ReadAllLines(path);
            Assert.Equal(2, lines.Length);
            Assert.Contains("WARN " + keyA, lines[0]);
            Assert.Contains("WARN " + keyB, lines[1]);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
