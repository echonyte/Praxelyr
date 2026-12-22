using Xunit;

namespace Praxelyr.Tests;

public sealed class AppTrackerTests
{
    private static SettingsStore CreateInMemorySettings() =>
        new(Path.Combine(Path.GetTempPath(), "PraxelyrTrackerTest_" + Guid.NewGuid().ToString("N") + ".json"));

    [Fact]
    public void AddApplication_AddsNormalizesAndDeduplicates()
    {
        var settings = CreateInMemorySettings();
        var tracker = new AppTracker(settings, fileExists: _ => true);

        var r1 = tracker.AddApplication("MyApp", @"C:\Tools\..\Tools\MyApp.exe", "high", true, out var key1);
        Assert.Equal(AddResult.Added, r1);
        Assert.Equal(@"C:\Tools\MyApp.exe", key1);

        var dup = tracker.AddApplication("MyApp", @"c:\tools\myapp.exe", "Normal", true, out _);
        Assert.Equal(AddResult.AlreadyTracked, dup);

        var nameDup = tracker.AddApplication("MyApp", "", "Normal", false, out _);
        Assert.Equal(AddResult.AlreadyTracked, nameDup);

        Assert.Single(settings.Applications);
        Assert.Equal("High", settings.Applications[0].Priority);
    }

    [Fact]
    public void AddApplication_PreventsNameOnlyConflictWithRenamedPathEntry()
    {
        var settings = CreateInMemorySettings();
        settings.Applications.Add(new TrackedApplication
        {
            Name = "My Custom Label",
            Path = @"C:\Tools\TargetExe.exe",
            Priority = "Normal"
        });
        var tracker = new AppTracker(settings, fileExists: _ => true);

        var result = tracker.AddApplication("TargetExe", "", "Normal", false, out _);
        Assert.Equal(AddResult.AlreadyTracked, result);
        Assert.Single(settings.Applications);
    }

    [Fact]
    public void AddApplication_UpgradesNameOnlyToFullPath()
    {
        var settings = CreateInMemorySettings();
        var tracker = new AppTracker(settings, fileExists: _ => true);

        var added = tracker.AddApplication("vgc", "", "Below normal", false, out _);
        Assert.Equal(AddResult.Added, added);

        var upgraded = tracker.AddApplication("vgc", @"C:\Program Files\Riot Vanguard\vgc.exe", "Normal", true, out var key);
        Assert.Equal(AddResult.UpdatedPath, upgraded);
        Assert.Equal(@"C:\Program Files\Riot Vanguard\vgc.exe", key);
        Assert.Single(settings.Applications);
        Assert.Equal("Below normal", settings.Applications[0].Priority);
    }

    [Fact]
    public void AddApplication_RejectsMissingFileWhenRequired()
    {
        var settings = CreateInMemorySettings();
        var tracker = new AppTracker(settings, fileExists: _ => false);

        var result = tracker.AddApplication("Missing", @"C:\DoesNotExist\Missing.exe", "Normal", requireFileExists: true, out _);
        Assert.Equal(AddResult.InvalidPath, result);
        Assert.Empty(settings.Applications);

        var liveUwp = tracker.AddApplication("Terminal", @"C:\Program Files\WindowsApps\wt.exe", "Normal", requireFileExists: false, out _);
        Assert.Equal(AddResult.Added, liveUwp);
    }

    [Fact]
    public void SyncRows_PreservesLiveSnapshotForUntouchedApps()
    {
        var settings = CreateInMemorySettings();
        var app = new TrackedApplication { Name = "App", Path = @"C:\App.exe" };
        settings.Applications.Add(app);

        var tracker = new AppTracker(settings);
        tracker.SyncRows();
        var changed = tracker.ApplySnapshotResults(new Dictionary<string, ProcessMatchSnapshot>
        {
            [app.GetKey()] = new ProcessMatchSnapshot([100, 200], 4096, "High", false)
        });
        Assert.True(changed);

        settings.Applications.Add(new TrackedApplication { Name = "Other", Path = @"C:\Other.exe" });
        tracker.SyncRows();

        Assert.Equal(2, tracker.Rows.Count);
        Assert.True(tracker.Rows[0].IsRunning);
        Assert.Equal(4096, tracker.Rows[0].WorkingSetBytes);
        Assert.False(tracker.Rows[1].IsRunning);
    }

    [Fact]
    public void ShouldAutoTrim_RespectsEnabledThresholdBusyAndCooldown()
    {
        var settings = CreateInMemorySettings();
        settings.AutoTrimEnabled = false;
        settings.AutoTrimThresholdPercent = 80;
        var tracker = new AppTracker(settings);

        Assert.False(tracker.ShouldAutoTrim(95, trimInProgress: false, nowTickMs: 0));

        settings.AutoTrimEnabled = true;
        Assert.False(tracker.ShouldAutoTrim(79, trimInProgress: false, nowTickMs: 0));
        Assert.False(tracker.ShouldAutoTrim(85, trimInProgress: true, nowTickMs: 0));
        Assert.True(tracker.ShouldAutoTrim(80, trimInProgress: false, nowTickMs: 0));

        tracker.MarkAutoTrimTriggered(1000);
        Assert.False(tracker.ShouldAutoTrim(95, trimInProgress: false, nowTickMs: 1000 + AppTracker.AutoTrimCooldownMs - 1));
        Assert.True(tracker.ShouldAutoTrim(95, trimInProgress: false, nowTickMs: 1000 + AppTracker.AutoTrimCooldownMs));
    }

    [Fact]
    public void ShouldAutoTrimApp_RespectsEnabledLimitRunningBusyAndCooldown()
    {
        var settings = CreateInMemorySettings();
        var app = new TrackedApplication { Name = "Browser", Path = @"C:\Browser.exe", AutoTrimMb = 512 };
        settings.Applications.Add(app);

        var tracker = new AppTracker(settings);
        tracker.SyncRows();
        var row = tracker.Rows[0];

        Assert.False(tracker.ShouldAutoTrimApp(row, trimInProgress: false, nowTickMs: 0));

        tracker.ApplySnapshotResults(new Dictionary<string, ProcessMatchSnapshot>
        {
            [app.GetKey()] = new ProcessMatchSnapshot([42], 512L * 1024 * 1024 - 1, "Normal", false)
        });
        Assert.False(tracker.ShouldAutoTrimApp(row, trimInProgress: false, nowTickMs: 0));

        tracker.ApplySnapshotResults(new Dictionary<string, ProcessMatchSnapshot>
        {
            [app.GetKey()] = new ProcessMatchSnapshot([42], 512L * 1024 * 1024, "Normal", false)
        });
        Assert.False(tracker.ShouldAutoTrimApp(row, trimInProgress: true, nowTickMs: 0));
        Assert.True(tracker.ShouldAutoTrimApp(row, trimInProgress: false, nowTickMs: 0));

        tracker.MarkAppAutoTrimTriggered(app.GetKey(), 1000);
        Assert.False(tracker.ShouldAutoTrimApp(row, trimInProgress: false, nowTickMs: 1000 + AppTracker.AutoTrimCooldownMs - 1));
        Assert.True(tracker.ShouldAutoTrimApp(row, trimInProgress: false, nowTickMs: 1000 + AppTracker.AutoTrimCooldownMs));

        app.AutoTrimMb = 0;
        Assert.False(tracker.ShouldAutoTrimApp(row, trimInProgress: false, nowTickMs: 1000 + AppTracker.AutoTrimCooldownMs));
    }

    [Fact]
    public void HasPendingChanges_DetectsAllTunableFields()
    {
        var app = new TrackedApplication
        {
            Name = "Discord",
            Path = @"C:\Discord.exe",
            Priority = "Normal",
            IoPriority = "Normal",
            EfficiencyMode = false,
            AffinityMask = null,
            PreventSleep = false,
            AutoTrimMb = 0
        };

        Assert.False(AppTracker.HasPendingChanges(app, "normal", "NORMAL", false, null, false, 0));
        Assert.True(AppTracker.HasPendingChanges(app, "High", "Normal", false, null, false, 0));
        Assert.True(AppTracker.HasPendingChanges(app, "Normal", "Low", false, null, false, 0));
        Assert.True(AppTracker.HasPendingChanges(app, "Normal", "Normal", true, null, false, 0));
        Assert.True(AppTracker.HasPendingChanges(app, "Normal", "Normal", false, 0b11L, false, 0));
        Assert.True(AppTracker.HasPendingChanges(app, "Normal", "Normal", false, null, true, 0));
        Assert.True(AppTracker.HasPendingChanges(app, "Normal", "Normal", false, null, false, 512));
    }
}
