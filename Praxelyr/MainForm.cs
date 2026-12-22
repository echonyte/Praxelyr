using System.Collections.Concurrent;
using System.Diagnostics;

namespace Praxelyr;

public sealed partial class MainForm : Form
{
    private const string AppName = "Praxelyr";

    private readonly SettingsStore settings = new();
    private readonly AppTracker tracker;
    private readonly SystemTuner systemTuner = new();
    private readonly ConcurrentDictionary<int, DeniedProcessEntry> deniedPriorityPids = new();
    private readonly bool isAdmin = ProcessInterop.IsAdministrator();

    private readonly DarkListBox appList = new() { LogicalItemHeight = 32 };
    private readonly DarkButton addProcessButton = new() { Text = "Add process", ShowBorder = false, Dock = DockStyle.Fill };
    private readonly DarkButton addFileButton = new() { Text = "Add file", ShowBorder = false, Dock = DockStyle.Fill };
    private readonly DarkButton removeButton = new() { Text = "Remove", ShowBorder = false, Dock = DockStyle.Fill, Margin = Padding.Empty };

    private Label detailHeaderLabel = null!;
    private readonly Label statusValueLabel = new() { UseMnemonic = false };
    private readonly Label pidValueLabel = new() { UseMnemonic = false };
    private readonly Label memoryValueLabel = new() { UseMnemonic = false };
    private readonly Label pathValueLabel = new() { UseMnemonic = false };
    private readonly DarkComboBox priorityBox = new();
    private readonly DarkButton applyButton = new() { Text = "Apply", Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly DarkButton trimSelectedButton = new() { Text = "Clean", Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly DarkComboBox ioPriorityBox = new();
    private readonly DarkCheckBox efficiencyCheckBox = new() { Text = "Efficiency mode", Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly Label affinityValueLabel = new() { UseMnemonic = false };
    private readonly DarkButton affinityButton = new() { Text = "Set...", Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly DarkComboBox appAutoTrimBox = new();
    private readonly DarkCheckBox preventSleepCheckBox = new() { Text = "Keep awake", Dock = DockStyle.Fill, Margin = Padding.Empty };

    private readonly Label systemMemoryLabel = new() { UseMnemonic = false };
    private readonly MemoryBar memoryBar = new() { Dock = DockStyle.Fill };
    private readonly DarkButton trimAllButton = new() { Text = "Clean all RAM", Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly DarkCheckBox autoTrimCheckBox = new() { Text = "Auto-clean if RAM >=", Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly DarkComboBox autoTrimThresholdBox = new();
    private readonly DarkComboBox powerPlanBox = new();
    private readonly DarkCheckBox cpuGuardCheckBox = new() { Text = "CPU guard", Dock = DockStyle.Fill };
    private readonly DarkCheckBox ecoModeCheckBox = new() { Text = "Calm mode", Dock = DockStyle.Fill };
    private readonly Label systemModeHintLabel = new() { UseMnemonic = false };
    private readonly DarkCheckBox startupCheckBox = new() { Text = "Start with Windows", Dock = DockStyle.Fill };
    private readonly DarkButton adminButton = new() { Text = "Run as admin", Dock = DockStyle.Fill, Margin = Padding.Empty };

    private readonly Label statusLabel = new() { UseMnemonic = false };
    private readonly Label summaryLabel = new() { UseMnemonic = false };
    private readonly NotifyIcon trayIcon = new();
    private readonly ContextMenuStrip trayMenu = new() { ShowImageMargin = false };
    private readonly ContextMenuStrip listMenu = new() { ShowImageMargin = false };
    private ToolStripMenuItem trayTrimMenuItem = null!;
    private ToolStripMenuItem trayEcoMenuItem = null!;
    private ToolStripMenuItem trayPauseMenuItem = null!;
    private ToolStripMenuItem listTrimMenuItem = null!;
    private ToolStripMenuItem listSuspendMenuItem = null!;
    private ToolStripMenuItem listResumeMenuItem = null!;
    private ToolStripMenuItem listOpenLocationMenuItem = null!;
    private ToolStripMenuItem listRemoveMenuItem = null!;
    private readonly ToolTip toolTip = new();
    private readonly System.Windows.Forms.Timer refreshTimer = new() { Interval = 2000 };
    private readonly WinEventDelegate foregroundHookCallback;
    private IntPtr foregroundHook;
    private readonly Icon formIcon;
    private readonly Icon trayIconAsset;
    private Font smallRowFont;
    private List<PowerPlanInfo> powerPlans = [];

    private bool allowVisible;
    private bool initialized;
    private bool suppressStartupEvent;
    private bool suppressAutoTrimEvent;
    private bool suppressPowerPlanEvent;
    private bool suppressCpuGuardEvent;
    private bool suppressEcoModeEvent;
    private bool ecoTransitionInProgress;
    private bool suppressDirtyEvent;
    private bool tuningPaused;
    private bool keepAwakeActive;
    private bool listMenuOpenedByMouse;
    private bool modalOpen;
    private bool trimInProgress;
    private bool applyInProgress;
    private bool refreshInProgress;
    private bool refreshQueued;
    private bool exitRequested;
    private bool trayNoticeShown;
    private bool lastHasMem;
    private MemorySnapshot lastMem;
    private int configVersion;
    private long? pendingAffinityMask;
    private string? lastSelectedKey;
    private string? lastPathTooltip;
    private string? lastPidTooltip;

    public MainForm(bool startMinimized = false)
    {
        tracker = new AppTracker(settings);
        foregroundHookCallback = OnForegroundWindowChanged;
        allowVisible = !startMinimized;

        SuspendLayout();
        Text = AppName;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(this.S(780), this.S(618));
        MinimumSize = ClientToWindowSize(710, 618);
        BackColor = Theme.WindowBg;
        ForeColor = Theme.TextPrimary;
        Font = Theme.RegularFont;

        formIcon = IconFactory.Create(SystemInformation.IconSize.Width);
        trayIconAsset = IconFactory.Create(SystemInformation.SmallIconSize.Width);
        smallRowFont = appList.CreateSmallRowFont();
        Icon = formIcon;
        NativeTheme.ApplyWindowChrome(this);

        BuildLayout();
        AutoScaleDimensions = new SizeF(DeviceDpi, DeviceDpi);
        AutoScaleMode = AutoScaleMode.Dpi;
        ResumeLayout(false);

        ConfigureTray();
        ConfigureListContextMenu();
        SyncStartupCheckboxFromRegistry();
        SyncAutoTrimControls();
        SyncCpuGuardControl();
        systemTuner.RecoverInterruptedEcoPower();
        systemTuner.RecoverInterruptedProcessTuning();
        RefreshPowerPlans();

        Load += (_, _) => InitializeTracking();
        FormClosing += OnFormClosing;
        refreshTimer.Tick += async (_, _) => await RefreshStateAsync();

        if (startMinimized)
        {
            CreateHandle();
            InitializeTracking();
        }
    }

    protected override void SetVisibleCore(bool value)
    {
        base.SetVisibleCore(allowVisible && value);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ProcessInterop.AllowWakeMessage(Handle);
        if (foregroundHook == IntPtr.Zero)
        {
            foregroundHook = ProcessInterop.HookForegroundWindow(foregroundHookCallback);
        }
    }

    private void OnForegroundWindowChanged(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (IsDisposed || Disposing || exitRequested || hwnd == IntPtr.Zero) return;
        if (!systemTuner.IsEcoActive && systemTuner.RestrainedCount == 0) return;

        var pid = ProcessInterop.GetWindowProcessId(hwnd);
        if (pid <= 0) return;
        _ = ReleaseForegroundAsync(pid);
    }

    private async Task ReleaseForegroundAsync(int pid)
    {
        var released = await Task.Run(() => systemTuner.OnForegroundChanged(pid));
        if (released && Visible && !IsDisposed && !Disposing && !exitRequested && IsHandleCreated)
        {
            UpdateSystemModeHint();
        }
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        SuspendLayout();
        try
        {
            base.OnDpiChanged(e);
            this.ScaleLayoutOnDpiChange(e.DeviceDpiOld, e.DeviceDpiNew);
            MinimumSize = ClientToWindowSize(710, 618);
            var oldFont = smallRowFont;
            smallRowFont = appList.CreateSmallRowFont();
            oldFont.Dispose();
        }
        finally
        {
            ResumeLayout(true);
        }
    }

    private Size ClientToWindowSize(int clientWidth, int clientHeight) =>
        new(this.S(clientWidth) + (Width - ClientSize.Width), this.S(clientHeight) + (Height - ClientSize.Height));

    protected override void WndProc(ref Message m)
    {
        if (ProcessInterop.WakeMessage != 0 && m.Msg == (int)ProcessInterop.WakeMessage)
        {
            ShowFromTray();
            return;
        }
        base.WndProc(ref m);
    }

    private void InitializeTracking()
    {
        if (initialized || IsDisposed || Disposing || exitRequested) return;
        initialized = true;

        RebuildAppList();
        UpdateSelectionDetails(syncControls: true);
        if (settings.LoadWarning is not null) statusLabel.Text = settings.LoadWarning;
        refreshTimer.Start();
        _ = RefreshStateAsync();
    }

    private void OpenSelectedFileLocation()
    {
        var row = GetSelectedRow();
        if (row is null || string.IsNullOrEmpty(row.App.Path) || !File.Exists(row.App.Path)) return;
        try
        {
            var explorerPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            Process.Start(new ProcessStartInfo(explorerPath, $"/select,\"{row.App.Path}\"") { UseShellExecute = false })?.Dispose();
        }
        catch (Exception ex)
        {
            AppLog.Error("OpenSelectedFileLocation", ex);
            statusLabel.Text = "Can't open folder";
        }
    }

    private void RebuildAppList()
    {
        var selectedKey = GetSelectedRow()?.App.GetKey();
        tracker.SyncRows();

        appList.BeginUpdate();
        appList.Items.Clear();
        appList.ResetHover();
        for (var i = 0; i < tracker.Rows.Count; i++)
        {
            appList.Items.Add(tracker.Rows[i].App.Name);
        }
        if (selectedKey is not null)
        {
            var idx = tracker.Rows.FindIndex(r => string.Equals(r.App.GetKey(), selectedKey, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) appList.SelectedIndex = idx;
        }
        else if (tracker.Rows.Count > 0)
        {
            appList.SelectedIndex = 0;
        }
        appList.EndUpdate();

        summaryLabel.Text = FormatSummary(tracker.Rows.Count);
    }

    private async Task RefreshStateAsync()
    {
        if (IsDisposed || Disposing || exitRequested) return;
        if (refreshInProgress)
        {
            refreshQueued = true;
            return;
        }

        refreshInProgress = true;
        try
        {
            do
            {
                refreshQueued = false;
                if (IsDisposed || Disposing || exitRequested) break;
                var runCpuGuard = settings.CpuGuardEnabled && !tuningPaused;
                var runEcoMode = systemTuner.IsEcoActive;
                if (!Visible && tracker.Rows.Count == 0 && !settings.AutoTrimEnabled && !runCpuGuard && !runEcoMode) break;

                var capturedVersion = Volatile.Read(ref configVersion);
                var applyTuning = !tuningPaused;
                var snapshotInput = tracker.Rows.Select(r => new TrackedApplication
                {
                    Name = r.App.Name,
                    Path = r.App.Path,
                    Priority = r.App.Priority,
                    IoPriority = r.App.IoPriority,
                    EfficiencyMode = r.App.EfficiencyMode,
                    AffinityMask = r.App.AffinityMask,
                    PreventSleep = r.App.PreventSleep,
                    AutoTrimMb = r.App.AutoTrimMb
                }).ToList();

                var result = await Task.Run(() =>
                {
                    var matches = ProcessMonitor.SnapshotRunningProcesses(
                        snapshotInput,
                        deniedPriorityPids,
                        () => Volatile.Read(ref configVersion) != capturedVersion,
                        applyTuning,
                        systemTuner,
                        runCpuGuard,
                        runEcoMode);
                    var hasMem = ProcessInterop.TryGetMemoryStatus(out var mem);
                    return (matches, hasMem, mem);
                });

                if (IsDisposed || Disposing || exitRequested || !IsHandleCreated) break;

                if (Volatile.Read(ref configVersion) != capturedVersion)
                {
                    refreshQueued = true;
                    continue;
                }

                lastHasMem = result.hasMem;
                lastMem = result.mem;

                var anyRowChanged = tracker.ApplySnapshotResults(result.matches);
                UpdateKeepAwake();

                if (!tuningPaused)
                {
                    var nowTick = Environment.TickCount64;
                    if (result.hasMem && tracker.ShouldAutoTrim(result.mem.UsedPercent, trimInProgress, nowTick))
                    {
                        tracker.MarkAutoTrimTriggered(nowTick);
                        _ = TrimAllAsync(isAuto: true);
                    }
                    else if (!trimInProgress)
                    {
                        var appToTrim = tracker.Rows.FirstOrDefault(r => tracker.ShouldAutoTrimApp(r, trimInProgress, nowTick));
                        if (appToTrim is not null)
                        {
                            tracker.MarkAppAutoTrimTriggered(appToTrim.App.GetKey(), nowTick);
                            _ = TrimAppAutoAsync(appToTrim.App);
                        }
                    }
                }

                if (Visible)
                {
                    if (anyRowChanged) appList.Invalidate();
                    UpdateSelectionDetails(syncControls: false);
                    UpdateSystemMemory(result.hasMem, result.mem);
                    UpdateSystemModeHint();
                    summaryLabel.Text = FormatSummary(tracker.Rows.Count);
                }
            }
            while (refreshQueued);
        }
        catch (Exception ex)
        {
            AppLog.Error("RefreshStateAsync", ex);
        }
        finally
        {
            refreshInProgress = false;
        }
    }

    private void UpdateSelectionDetails(bool syncControls)
    {
        var row = GetSelectedRow();
        var hasSelection = row is not null;
        lastSelectedKey = row?.App.GetKey();

        removeButton.Enabled = hasSelection && !applyInProgress;
        priorityBox.Enabled = hasSelection && !applyInProgress;
        ioPriorityBox.Enabled = hasSelection && !applyInProgress;
        efficiencyCheckBox.Enabled = hasSelection && !applyInProgress;
        affinityButton.Enabled = hasSelection && !applyInProgress;
        appAutoTrimBox.Enabled = hasSelection && !applyInProgress;
        preventSleepCheckBox.Enabled = hasSelection && !applyInProgress;
        applyButton.Enabled = hasSelection && !applyInProgress;
        trimSelectedButton.Enabled = hasSelection && row!.IsRunning && !trimInProgress;

        if (row is null)
        {
            detailHeaderLabel.Text = "Application";
            statusValueLabel.Text = "—";
            pidValueLabel.Text = "—";
            memoryValueLabel.Text = "—";
            pathValueLabel.Text = "—";
            affinityValueLabel.Text = "—";
            pendingAffinityMask = null;
            SetToolTipIfChanged(pidValueLabel, null, ref lastPidTooltip);
            SetToolTipIfChanged(pathValueLabel, null, ref lastPathTooltip);
            UpdateApplyDirtyState();
            return;
        }

        detailHeaderLabel.Text = $"Application — {row.App.Name}";

        if (row.IsRunning)
        {
            var baseStatus = row.Pids.Count == 1 ? "Running" : $"Running ({row.Pids.Count} instances)";
            if (row.AccessDenied)
            {
                statusValueLabel.Text = $"{baseStatus} (access denied)";
            }
            else if (row.ActualPriority is not null && !string.Equals(row.ActualPriority, row.App.Priority, StringComparison.OrdinalIgnoreCase))
            {
                statusValueLabel.Text = $"{baseStatus} — actual: {row.ActualPriority}";
            }
            else
            {
                statusValueLabel.Text = baseStatus;
            }

            var pidText = string.Join(", ", row.Pids);
            pidValueLabel.Text = pidText;
            SetToolTipIfChanged(pidValueLabel, row.Pids.Count > 1 ? pidText : null, ref lastPidTooltip);
            memoryValueLabel.Text = ProcessRules.FormatBytes(row.WorkingSetBytes);
        }
        else
        {
            statusValueLabel.Text = "Not running";
            pidValueLabel.Text = "—";
            SetToolTipIfChanged(pidValueLabel, null, ref lastPidTooltip);
            memoryValueLabel.Text = "—";
        }

        if (string.IsNullOrEmpty(row.App.Path))
        {
            pathValueLabel.Text = "No path access (by name)";
            SetToolTipIfChanged(pathValueLabel, null, ref lastPathTooltip);
        }
        else
        {
            pathValueLabel.Text = row.App.Path;
            SetToolTipIfChanged(pathValueLabel, row.App.Path, ref lastPathTooltip);
        }

        if (syncControls)
        {
            suppressDirtyEvent = true;
            priorityBox.SelectedItem = ProcessRules.NormalizePriority(row.App.Priority);
            ioPriorityBox.SelectedItem = ProcessRules.NormalizeIoPriority(row.App.IoPriority);
            efficiencyCheckBox.Checked = row.App.EfficiencyMode;
            pendingAffinityMask = row.App.AffinityMask;
            affinityValueLabel.Text = ProcessRules.FormatAffinity(pendingAffinityMask, ProcessRules.LogicalProcessorCount);
            appAutoTrimBox.SelectedIndex = GetAppAutoTrimIndex(row.App.AutoTrimMb);
            preventSleepCheckBox.Checked = row.App.PreventSleep;
            suppressDirtyEvent = false;
            UpdateApplyDirtyState();
        }
    }

    private void UpdateApplyDirtyState()
    {
        if (suppressDirtyEvent) return;
        var row = GetSelectedRow();
        var isDirty = row is not null && AppTracker.HasPendingChanges(
            row.App,
            priorityBox.SelectedItem?.ToString() ?? "Normal",
            ioPriorityBox.SelectedItem?.ToString() ?? "Normal",
            efficiencyCheckBox.Checked,
            pendingAffinityMask,
            preventSleepCheckBox.Checked,
            GetSelectedAppAutoTrimMb());

        applyButton.Text = isDirty ? "Apply *" : "Apply";
        applyButton.ForeColor = isDirty ? Theme.TextBright : Theme.TextPrimary;
    }

    private static int GetAppAutoTrimIndex(int mb)
    {
        var normalized = ProcessRules.NormalizeAppAutoTrimMb(mb);
        var idx = Array.IndexOf(ProcessRules.AppAutoTrimLimitsMb, normalized);
        return idx >= 0 ? idx : 0;
    }

    private int GetSelectedAppAutoTrimMb()
    {
        var idx = appAutoTrimBox.SelectedIndex;
        return idx >= 0 && idx < ProcessRules.AppAutoTrimLimitsMb.Length
            ? ProcessRules.AppAutoTrimLimitsMb[idx]
            : 0;
    }

    private void SetToolTipIfChanged(Control control, string? next, ref string? cached)
    {
        if (string.Equals(cached, next, StringComparison.Ordinal)) return;
        cached = next;
        toolTip.SetToolTip(control, next);
    }

    private void UpdateSystemMemory(bool hasMem, MemorySnapshot mem)
    {
        if (!hasMem)
        {
            systemMemoryLabel.Text = "Unavailable";
            memoryBar.Percent = 0;
            return;
        }

        systemMemoryLabel.Text = $"{ProcessRules.FormatBytes(mem.AvailableBytes)} free / {ProcessRules.FormatBytes(mem.TotalBytes)} total ({mem.UsedPercent}% used)";
        memoryBar.Percent = mem.UsedPercent;
    }

    private TrackedRow? GetSelectedRow()
    {
        var idx = appList.SelectedIndex;
        return idx >= 0 && idx < tracker.Rows.Count ? tracker.Rows[idx] : null;
    }

    private async Task AddRunningProcessAsync()
    {
        if (modalOpen) return;
        modalOpen = true;
        string? name;
        string path;
        try
        {
            using var picker = new ProcessPicker();
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            if (IsDisposed || Disposing || exitRequested || string.IsNullOrWhiteSpace(picker.SelectedName)) return;
            name = picker.SelectedName;
            path = picker.SelectedPath ?? string.Empty;
        }
        finally
        {
            modalOpen = false;
        }

        var exeName = !string.IsNullOrEmpty(path) ? Path.GetFileNameWithoutExtension(path) : name;
        var initialPriority = await Task.Run(() => ProcessMonitor.TryReadCurrentPriority(exeName, path)) ?? "Normal";
        if (IsDisposed || Disposing || exitRequested) return;

        var outcome = tracker.AddApplication(name, path, initialPriority, requireFileExists: false, out var normalizedKey);
        if (outcome is AddResult.Added or AddResult.UpdatedPath)
        {
            Interlocked.Increment(ref configVersion);
            var saved = SaveSettingsOrReport();
            RebuildAppList();
            if (normalizedKey is not null) SelectByKey(normalizedKey);
            UpdateSelectionDetails(syncControls: true);
            _ = RefreshStateAsync();
            var verb = outcome == AddResult.UpdatedPath ? "Updated" : "Added";
            statusLabel.Text = saved ? $"{verb} {name}" : $"{verb} {name} (can't save settings)";
        }
        else
        {
            statusLabel.Text = outcome == AddResult.InvalidPath
                ? "Bad file path"
                : "Already in list";
        }
    }

    private async Task AddFileAsync()
    {
        if (modalOpen) return;
        modalOpen = true;
        string[] files;
        try
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Add application",
                Filter = "Applications (*.exe)|*.exe",
                Multiselect = true,
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (IsDisposed || Disposing || exitRequested) return;
            files = dialog.FileNames;
        }
        finally
        {
            modalOpen = false;
        }

        var added = 0;
        var updated = 0;
        var invalid = 0;
        string? lastKey = null;
        string? lastName = null;

        foreach (var file in files)
        {
            if (!string.Equals(Path.GetExtension(file), ".exe", StringComparison.OrdinalIgnoreCase))
            {
                invalid++;
                continue;
            }

            var exeName = Path.GetFileNameWithoutExtension(file);
            var currentPriority = await Task.Run(() => ProcessMonitor.TryReadCurrentPriority(exeName, file)) ?? "Normal";
            if (IsDisposed || Disposing || exitRequested) return;

            var outcome = tracker.AddApplication(exeName, file, currentPriority, requireFileExists: true, out var normalizedKey);
            if (outcome == AddResult.Added)
            {
                added++;
                lastKey = normalizedKey;
                lastName = exeName;
            }
            else if (outcome == AddResult.UpdatedPath)
            {
                updated++;
                lastKey = normalizedKey;
                lastName = exeName;
            }
            else if (outcome == AddResult.InvalidPath)
            {
                invalid++;
            }
        }

        var total = added + updated;
        if (total > 0 && lastKey is not null && lastName is not null)
        {
            Interlocked.Increment(ref configVersion);
            var saved = SaveSettingsOrReport();
            RebuildAppList();
            SelectByKey(lastKey);
            UpdateSelectionDetails(syncControls: true);
            _ = RefreshStateAsync();

            string msg;
            if (total == 1) msg = updated == 1 ? $"Updated {lastName}" : $"Added {lastName}";
            else msg = $"Added {total} apps";
            statusLabel.Text = saved ? msg : $"{msg} (can't save settings)";
        }
        else
        {
            statusLabel.Text = invalid > 0
                ? "Pick an .exe file"
                : "Already in list";
        }
    }

    private void SelectByKey(string key)
    {
        var idx = tracker.Rows.FindIndex(r => string.Equals(r.App.GetKey(), key, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) appList.SelectedIndex = idx;
    }

    private void EditAffinity()
    {
        if (modalOpen || applyInProgress) return;
        var row = GetSelectedRow();
        if (row is null) return;

        modalOpen = true;
        try
        {
            using var dialog = new AffinityDialog(row.App.Name, pendingAffinityMask);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (IsDisposed || Disposing || exitRequested) return;

            pendingAffinityMask = dialog.SelectedMask;
            affinityValueLabel.Text = ProcessRules.FormatAffinity(pendingAffinityMask, ProcessRules.LogicalProcessorCount);
            UpdateApplyDirtyState();
        }
        finally
        {
            modalOpen = false;
        }
    }

    private async Task ApplyPriorityAsync()
    {
        if (applyInProgress) return;
        var row = GetSelectedRow();
        if (row is null) return;

        var chosen = ProcessRules.NormalizePriority(priorityBox.SelectedItem?.ToString());
        var chosenIo = ProcessRules.NormalizeIoPriority(ioPriorityBox.SelectedItem?.ToString());
        var chosenEco = efficiencyCheckBox.Checked;
        var chosenAffinity = pendingAffinityMask;
        var chosenPreventSleep = preventSleepCheckBox.Checked;
        var chosenAutoTrimMb = GetSelectedAppAutoTrimMb();

        row.App.Priority = chosen;
        row.App.IoPriority = chosenIo;
        row.App.EfficiencyMode = chosenEco;
        row.App.AffinityMask = chosenAffinity;
        row.App.PreventSleep = chosenPreventSleep;
        row.App.AutoTrimMb = chosenAutoTrimMb;

        Interlocked.Increment(ref configVersion);
        appList.Invalidate();
        UpdateApplyDirtyState();
        UpdateKeepAwake();
        var saved = SaveSettingsOrReport();

        var appSnapshot = new TrackedApplication
        {
            Name = row.App.Name,
            Path = row.App.Path,
            Priority = chosen,
            IoPriority = chosenIo,
            EfficiencyMode = chosenEco,
            AffinityMask = chosenAffinity,
            PreventSleep = chosenPreventSleep,
            AutoTrimMb = chosenAutoTrimMb
        };

        SetApplyBusy(true);
        var applied = 0;
        var denied = false;
        var failed = false;
        try
        {
            (applied, denied, failed) = await Task.Run(() => ProcessMonitor.ApplyAppTuning(appSnapshot, deniedPriorityPids));
        }
        finally
        {
            SetApplyBusy(false);
        }

        if (IsDisposed || Disposing || exitRequested || !IsHandleCreated) return;

        _ = RefreshStateAsync();

        string msg;
        if (applied > 0 && denied) msg = $"Applied to {appSnapshot.Name} (some blocked)";
        else if (applied > 0 && failed) msg = $"Applied to {appSnapshot.Name} (some settings failed)";
        else if (applied > 0) msg = $"Applied {chosen} to {appSnapshot.Name}";
        else if (denied) msg = $"Saved for {appSnapshot.Name} (no access, run as admin)";
        else if (failed) msg = $"Saved for {appSnapshot.Name} (some settings failed)";
        else msg = $"Saved for {appSnapshot.Name} (works when running)";

        statusLabel.Text = saved ? msg : $"{msg} (can't save settings)";
    }

    private void SetApplyBusy(bool busy)
    {
        applyInProgress = busy;
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        var hasSelection = GetSelectedRow() is not null;
        removeButton.Enabled = !busy && hasSelection;
        priorityBox.Enabled = !busy && hasSelection;
        ioPriorityBox.Enabled = !busy && hasSelection;
        efficiencyCheckBox.Enabled = !busy && hasSelection;
        affinityButton.Enabled = !busy && hasSelection;
        appAutoTrimBox.Enabled = !busy && hasSelection;
        preventSleepCheckBox.Enabled = !busy && hasSelection;
        applyButton.Enabled = !busy && hasSelection;
    }

    private void RemoveSelected()
    {
        if (applyInProgress) return;
        var row = GetSelectedRow();
        if (row is null) return;

        var removedIndex = appList.SelectedIndex;
        var removedName = tracker.RemoveByKey(row.App.GetKey());
        if (removedName is null) return;

        Interlocked.Increment(ref configVersion);
        var saved = SaveSettingsOrReport();
        RebuildAppList();

        if (tracker.Rows.Count > 0)
        {
            appList.SelectedIndex = Math.Min(removedIndex, tracker.Rows.Count - 1);
        }

        UpdateSelectionDetails(syncControls: true);
        UpdateKeepAwake();
        _ = RefreshStateAsync();
        statusLabel.Text = saved ? $"Removed {removedName}" : $"Removed {removedName} (can't save settings)";
    }

    private async Task SuspendOrResumeSelectedAsync(bool suspend)
    {
        if (applyInProgress) return;
        var row = GetSelectedRow();
        if (row is null || !row.IsRunning) return;

        var appSnapshot = new TrackedApplication
        {
            Name = row.App.Name,
            Path = row.App.Path,
            Priority = row.App.Priority
        };

        SetApplyBusy(true);
        var changed = 0;
        var denied = false;
        try
        {
            (changed, denied) = await Task.Run(() => ProcessMonitor.SetProcessesSuspended(appSnapshot, suspend));
        }
        finally
        {
            SetApplyBusy(false);
        }
        if (IsDisposed || Disposing || exitRequested || !IsHandleCreated) return;

        var verb = suspend ? "Suspended" : "Resumed";
        var failVerb = suspend ? "suspend" : "resume";
        statusLabel.Text = changed > 0
            ? $"{verb} {appSnapshot.Name}"
            : denied
                ? $"Can't {failVerb} {appSnapshot.Name} (no access, run as admin)"
                : $"Can't {failVerb} {appSnapshot.Name}";
        _ = RefreshStateAsync();
    }

    private async Task TrimAppAutoAsync(TrackedApplication app)
    {
        if (trimInProgress) return;
        var appSnapshot = new TrackedApplication
        {
            Name = app.Name,
            Path = app.Path,
            Priority = app.Priority
        };
        SetTrimBusy(true, null);

        var cleaned = 0;
        var failed = false;
        try
        {
            cleaned = await Task.Run(() => ProcessMonitor.TrimProcessesForApp(appSnapshot));
        }
        catch (Exception ex)
        {
            AppLog.Error($"TrimAppAutoAsync({appSnapshot.Name})", ex);
            failed = true;
        }
        finally
        {
            if (!IsDisposed && !Disposing && IsHandleCreated)
            {
                string? msg = !failed && cleaned > 0 ? $"Auto-cleaned RAM for {appSnapshot.Name}" : null;
                SetTrimBusy(false, msg);
                _ = RefreshStateAsync();
            }
        }
    }

    private async Task TrimSelectedAsync()
    {
        var row = GetSelectedRow();
        if (row is null || !row.IsRunning || trimInProgress) return;

        var appSnapshot = new TrackedApplication
        {
            Name = row.App.Name,
            Path = row.App.Path,
            Priority = row.App.Priority
        };
        SetTrimBusy(true, $"Cleaning {appSnapshot.Name}...");

        var cleaned = 0;
        var failed = false;
        try
        {
            cleaned = await Task.Run(() => ProcessMonitor.TrimProcessesForApp(appSnapshot));
        }
        catch (Exception ex)
        {
            AppLog.Error("TrimSelectedAsync", ex);
            failed = true;
        }
        finally
        {
            if (!IsDisposed && !Disposing && IsHandleCreated)
            {
                var msg = failed || cleaned == 0
                    ? $"Can't clean {appSnapshot.Name}"
                    : $"Cleaned RAM for {appSnapshot.Name}";
                SetTrimBusy(false, msg);
                _ = RefreshStateAsync();
            }
        }
    }

    private async Task TrimAllAsync(bool isAuto)
    {
        if (trimInProgress) return;
        SetTrimBusy(true, isAuto ? null : "Cleaning RAM...");

        var cleaned = 0;
        var standbyPurged = false;
        var failed = false;
        try
        {
            (cleaned, standbyPurged) = await Task.Run(ProcessMonitor.TrimAllProcesses);
        }
        catch (Exception ex)
        {
            AppLog.Error("TrimAllAsync", ex);
            failed = true;
        }
        finally
        {
            if (!IsDisposed && !Disposing && IsHandleCreated)
            {
                var prefix = isAuto ? "Auto-cleaned RAM" : "Cleaned RAM";
                var suffix = standbyPurged ? " + standby" : "";
                string? msg;
                if (failed) msg = isAuto ? null : "Can't clean RAM";
                else if (isAuto && cleaned == 0 && !standbyPurged) msg = null;
                else msg = $"{prefix} ({cleaned} apps{suffix})";
                SetTrimBusy(false, msg);
                _ = RefreshStateAsync();
            }
        }
    }

    private void SetTrimBusy(bool busy, string? message)
    {
        trimInProgress = busy;
        trimAllButton.Enabled = !busy;
        trayTrimMenuItem.Enabled = !busy;
        trimSelectedButton.Enabled = !busy && (GetSelectedRow()?.IsRunning ?? false);
        applyButton.Enabled = !applyInProgress && GetSelectedRow() is not null;
        if (message is not null) statusLabel.Text = message;
    }

    private void SyncAutoTrimControls()
    {
        suppressAutoTrimEvent = true;
        autoTrimCheckBox.Checked = settings.AutoTrimEnabled;
        var normalized = ProcessRules.NormalizeAutoTrimThreshold(settings.AutoTrimThresholdPercent);
        settings.AutoTrimThresholdPercent = normalized;
        autoTrimThresholdBox.SelectedItem = $"{normalized}%";
        autoTrimThresholdBox.Enabled = settings.AutoTrimEnabled;
        suppressAutoTrimEvent = false;
    }

    private void OnAutoTrimChanged()
    {
        if (suppressAutoTrimEvent) return;
        settings.AutoTrimEnabled = autoTrimCheckBox.Checked;
        autoTrimThresholdBox.Enabled = settings.AutoTrimEnabled;

        var raw = autoTrimThresholdBox.SelectedItem?.ToString()?.TrimEnd('%');
        if (int.TryParse(raw, out var pct))
        {
            settings.AutoTrimThresholdPercent = ProcessRules.NormalizeAutoTrimThreshold(pct);
        }

        var saved = SaveSettingsOrReport();
        if (!saved)
        {
            statusLabel.Text = "Can't save settings";
        }
        else
        {
            statusLabel.Text = settings.AutoTrimEnabled
                ? $"Auto-clean on at {settings.AutoTrimThresholdPercent}% RAM"
                : "Auto-clean off";
        }
    }

    private void SyncStartupCheckboxFromRegistry()
    {
        StartupManager.TryUpgradeToElevated(AppName, Application.ExecutablePath, isAdmin);
        suppressStartupEvent = true;
        startupCheckBox.Checked = StartupManager.IsEnabled(AppName, Application.ExecutablePath);
        suppressStartupEvent = false;
    }

    private void SetStartup(bool enabled)
    {
        if (StartupManager.SetEnabled(AppName, Application.ExecutablePath, enabled, isAdmin, out var elevated))
        {
            statusLabel.Text = enabled
                ? (elevated ? "Startup on (admin)" : "Startup on (no admin rights)")
                : "Startup off";
        }
        else
        {
            suppressStartupEvent = true;
            startupCheckBox.Checked = !enabled;
            suppressStartupEvent = false;
            statusLabel.Text = !enabled && !isAdmin && StartupTask.Exists(Application.ExecutablePath)
                ? "Run as admin to disable startup"
                : "Can't change startup";
        }
    }

    private void RestartAsAdmin()
    {
        if (ProcessInterop.TryRestartAsAdministrator())
        {
            exitRequested = true;
            Close();
        }
        else
        {
            statusLabel.Text = "Admin restart cancelled";
        }
    }

    private bool SaveSettingsOrReport()
    {
        try
        {
            settings.Save();
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error("SaveSettingsOrReport", ex);
            return false;
        }
    }

    private void RefreshPowerPlans()
    {
        suppressPowerPlanEvent = true;
        try
        {
            powerPlans = ProcessInterop.GetPowerPlans(out var activeScheme);
            powerPlanBox.BeginUpdate();
            powerPlanBox.Items.Clear();
            var activeIdx = -1;
            for (var i = 0; i < powerPlans.Count; i++)
            {
                powerPlanBox.Items.Add(powerPlans[i].Name);
                if (powerPlans[i].Id == activeScheme) activeIdx = i;
            }
            if (activeIdx >= 0) powerPlanBox.SelectedIndex = activeIdx;
            powerPlanBox.Enabled = powerPlans.Count > 0;
            powerPlanBox.EndUpdate();
        }
        finally
        {
            suppressPowerPlanEvent = false;
        }
    }

    private void OnPowerPlanChanged()
    {
        if (suppressPowerPlanEvent) return;
        var idx = powerPlanBox.SelectedIndex;
        if (idx < 0 || idx >= powerPlans.Count) return;

        var plan = powerPlans[idx];
        if (ProcessInterop.TrySetPowerPlan(plan.Id))
        {
            statusLabel.Text = $"Power plan: {plan.Name}";
        }
        else
        {
            statusLabel.Text = $"Can't switch to {plan.Name}";
            RefreshPowerPlans();
        }
    }

    private void SyncCpuGuardControl()
    {
        suppressCpuGuardEvent = true;
        cpuGuardCheckBox.Checked = settings.CpuGuardEnabled;
        suppressCpuGuardEvent = false;
        UpdateSystemModeHint();
    }

    private void OnCpuGuardChanged()
    {
        if (suppressCpuGuardEvent) return;
        settings.CpuGuardEnabled = cpuGuardCheckBox.Checked;
        var saved = SaveSettingsOrReport();

        if (!settings.CpuGuardEnabled)
        {
            _ = Task.Run(systemTuner.ReleaseAllCpuGuard);
        }

        UpdateSystemModeHint();
        statusLabel.Text = saved
            ? (settings.CpuGuardEnabled ? "CPU guard on" : "CPU guard off")
            : "Can't save settings";
        if (settings.CpuGuardEnabled && !tuningPaused) _ = RefreshStateAsync();
    }

    private async Task OnEcoModeChangedAsync()
    {
        if (suppressEcoModeEvent) return;
        await ToggleEcoModeAsync(ecoModeCheckBox.Checked);
    }

    private async Task ToggleEcoModeAsync(bool enable)
    {
        if (ecoTransitionInProgress) return;
        ecoTransitionInProgress = true;
        ecoModeCheckBox.Enabled = false;
        trayEcoMenuItem.Enabled = false;

        try
        {
            if (enable) await Task.Run(systemTuner.EnableEcoMode);
            else await Task.Run(systemTuner.DisableEcoMode);
        }
        finally
        {
            ecoTransitionInProgress = false;
            if (!IsDisposed && !Disposing && IsHandleCreated)
            {
                suppressEcoModeEvent = true;
                ecoModeCheckBox.Checked = systemTuner.IsEcoActive;
                trayEcoMenuItem.Checked = systemTuner.IsEcoActive;
                suppressEcoModeEvent = false;
                ecoModeCheckBox.Enabled = true;
                trayEcoMenuItem.Enabled = true;
            }
        }

        if (IsDisposed || Disposing || exitRequested || !IsHandleCreated) return;
        RefreshPowerPlans();
        UpdateSystemModeHint();
        statusLabel.Text = systemTuner.IsEcoActive ? "Calm mode on" : "Calm mode off";
        _ = RefreshStateAsync();
    }

    private void UpdateSystemModeHint()
    {
        var eco = systemTuner.IsEcoActive;
        var restrained = systemTuner.RestrainedCount;
        if (eco && restrained > 0) systemModeHintLabel.Text = $"Calm · {restrained} throttled";
        else if (eco) systemModeHintLabel.Text = "Calm active";
        else if (restrained > 0) systemModeHintLabel.Text = $"{restrained} throttled";
        else systemModeHintLabel.Text = "";
    }

    private void TogglePauseTuning()
    {
        tuningPaused = trayPauseMenuItem.Checked;
        trayIcon.Text = tuningPaused ? $"{AppName} (paused)" : AppName;
        summaryLabel.Text = FormatSummary(tracker.Rows.Count);
        statusLabel.Text = tuningPaused ? "Tuning paused" : "Tuning resumed";
        UpdateKeepAwake();
        if (tuningPaused) _ = Task.Run(systemTuner.ReleaseAllCpuGuard);
        else _ = RefreshStateAsync();
        UpdateSystemModeHint();
    }

    private void UpdateKeepAwake()
    {
        var want = !tuningPaused && tracker.Rows.Any(r => r.IsRunning && r.App.PreventSleep);
        if (want == keepAwakeActive) return;
        keepAwakeActive = want;
        ProcessInterop.SetKeepAwake(want);
    }

    private string FormatSummary(int count) =>
        $"{(isAdmin ? "Admin" : "Standard")} · {count} tracked · 2s{(tuningPaused ? " (paused)" : "")}";

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!exitRequested && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            if (!trayNoticeShown)
            {
                trayNoticeShown = true;
                trayIcon.ShowBalloonTip(1500, AppName, "Still running in tray", ToolTipIcon.None);
            }
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        exitRequested = true;
        refreshTimer.Stop();
        trayIcon.Visible = false;
        if (foregroundHook != IntPtr.Zero)
        {
            ProcessInterop.UnhookForegroundWindow(foregroundHook);
            foregroundHook = IntPtr.Zero;
        }
        systemTuner.ShutdownAll();
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (foregroundHook != IntPtr.Zero)
            {
                ProcessInterop.UnhookForegroundWindow(foregroundHook);
                foregroundHook = IntPtr.Zero;
            }
            if (keepAwakeActive)
            {
                keepAwakeActive = false;
                ProcessInterop.SetKeepAwake(false);
            }
            refreshTimer.Dispose();
            trayIcon.Dispose();
            trayMenu.Dispose();
            listMenu.Dispose();
            toolTip.Dispose();
            formIcon.Dispose();
            trayIconAsset.Dispose();
            smallRowFont.Dispose();
        }
        base.Dispose(disposing);
    }

    private void ShowFromTray()
    {
        allowVisible = true;
        Show();
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }
        appList.Invalidate();
        UpdateSelectionDetails(syncControls: false);
        if (lastHasMem) UpdateSystemMemory(true, lastMem);
        RefreshPowerPlans();
        summaryLabel.Text = FormatSummary(tracker.Rows.Count);
        ProcessInterop.BringToForeground(Handle);
        Activate();
        _ = RefreshStateAsync();
    }
}
