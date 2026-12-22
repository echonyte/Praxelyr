namespace Praxelyr;

public sealed partial class MainForm
{
    private void BuildLayout()
    {
        var statusBarBorder = new Panel { Dock = DockStyle.Bottom, Height = this.S(24), BackColor = Theme.Border, Padding = new Padding(0, 1, 0, 0) };
        var statusBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.SurfaceBg,
            Padding = new Padding(this.S(12), 0, this.S(12), 0)
        };
        statusBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        statusBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        statusLabel.Dock = DockStyle.Fill;
        statusLabel.Font = Theme.SmallFont;
        statusLabel.ForeColor = Theme.TextMuted;
        statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        statusLabel.AutoEllipsis = true;
        statusLabel.Text = "Ready";

        summaryLabel.AutoSize = true;
        summaryLabel.Dock = DockStyle.Fill;
        summaryLabel.Font = Theme.SmallFont;
        summaryLabel.ForeColor = Theme.TextMuted;
        summaryLabel.TextAlign = ContentAlignment.MiddleRight;
        summaryLabel.Text = FormatSummary(0);

        statusBar.Controls.Add(statusLabel, 0, 0);
        statusBar.Controls.Add(summaryLabel, 1, 0);
        statusBarBorder.Controls.Add(statusBar);
        Controls.Add(statusBarBorder);

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Theme.WindowBg,
            Padding = new Padding(this.S(12))
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(280)));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(12)));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(content);
        content.BringToFront();

        content.Controls.Add(BuildLeftPane(), 0, 0);
        content.Controls.Add(BuildRightPane(), 2, 0);
    }

    private Control BuildLeftPane()
    {
        var leftPane = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            BackColor = Theme.WindowBg
        };
        leftPane.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        leftPane.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(30)));

        var listFrame = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Border, Padding = new Padding(1, 1, 1, 0), Margin = Padding.Empty };
        var listInner = new Panel { Dock = DockStyle.Fill, BackColor = Theme.SurfaceBg };

        var listHeader = CreateSectionHeader("Applications");
        appList.Dock = DockStyle.Fill;
        appList.DrawItem += DrawAppRow;
        appList.SelectedIndexChanged += (_, _) =>
        {
            var key = GetSelectedRow()?.App.GetKey();
            var changed = !string.Equals(key, lastSelectedKey, StringComparison.OrdinalIgnoreCase);
            UpdateSelectionDetails(syncControls: changed);
        };
        appList.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right) return;
            listMenuOpenedByMouse = true;
            var idx = appList.IndexFromPoint(e.Location);
            if (idx >= 0 && idx < tracker.Rows.Count) appList.SelectedIndex = idx;
        };
        appList.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete)
            {
                RemoveSelected();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Apps || (e.Shift && e.KeyCode == Keys.F10))
            {
                listMenuOpenedByMouse = false;
            }
        };

        listInner.Controls.Add(appList);
        listInner.Controls.Add(listHeader);
        listFrame.Controls.Add(listInner);
        leftPane.Controls.Add(listFrame, 0, 0);

        var actionFrame = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Border, Padding = new Padding(1), Margin = Padding.Empty };
        var actionGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Theme.Border,
            Margin = Padding.Empty
        };
        actionGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(108)));
        actionGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(92)));
        actionGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actionGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        addProcessButton.Margin = new Padding(0, 0, 1, 0);
        addFileButton.Margin = new Padding(0, 0, 1, 0);
        addProcessButton.Click += async (_, _) => await AddRunningProcessAsync();
        addFileButton.Click += async (_, _) => await AddFileAsync();
        removeButton.Click += (_, _) => RemoveSelected();

        actionGrid.Controls.Add(addProcessButton, 0, 0);
        actionGrid.Controls.Add(addFileButton, 1, 0);
        actionGrid.Controls.Add(removeButton, 2, 0);
        actionFrame.Controls.Add(actionGrid);
        leftPane.Controls.Add(actionFrame, 0, 1);

        return leftPane;
    }

    private Control BuildRightPane()
    {
        var rightPane = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Margin = Padding.Empty,
            BackColor = Theme.WindowBg
        };
        rightPane.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(284)));
        rightPane.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(12)));
        rightPane.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        rightPane.Controls.Add(BuildDetailCard(), 0, 0);
        rightPane.Controls.Add(BuildSystemCard(), 0, 2);

        return rightPane;
    }

    private Control BuildDetailCard()
    {
        var frame = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Border, Padding = new Padding(1), Margin = Padding.Empty };
        var card = new Panel { Dock = DockStyle.Fill, BackColor = Theme.SurfaceBg };
        var header = CreateSectionHeader("Application", out detailHeaderLabel);

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 9,
            Padding = new Padding(this.S(12), this.S(10), this.S(12), this.S(10)),
            BackColor = Theme.SurfaceBg
        };
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(22)));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(22)));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(22)));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(22)));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(19)));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(30)));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(30)));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(30)));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(30)));

        body.Controls.Add(CreateKeyValueRow("Status", statusValueLabel), 0, 0);
        body.Controls.Add(CreateKeyValueRow("PID", pidValueLabel), 0, 1);
        body.Controls.Add(CreateKeyValueRow("Memory", memoryValueLabel), 0, 2);
        body.Controls.Add(CreateKeyValueRow("Path", pathValueLabel), 0, 3);
        body.Controls.Add(CreateDivider(this.S(9)), 0, 4);

        var priorityRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 6,
            RowCount = 1,
            Margin = Padding.Empty
        };
        priorityRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(68)));
        priorityRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        priorityRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(8)));
        priorityRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(70)));
        priorityRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(6)));
        priorityRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(70)));
        priorityRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        priorityBox.Dock = DockStyle.Fill;
        priorityBox.Margin = new Padding(0, this.S(2), 0, this.S(2));
        priorityBox.Items.AddRange(ProcessRules.ValidPriorities);
        priorityBox.SelectedIndex = 2;
        priorityBox.SelectedIndexChanged += (_, _) => UpdateApplyDirtyState();

        applyButton.Click += async (_, _) => await ApplyPriorityAsync();
        trimSelectedButton.Click += async (_, _) => await TrimSelectedAsync();

        priorityRow.Controls.Add(CreateRowKeyLabel("Priority"), 0, 0);
        priorityRow.Controls.Add(priorityBox, 1, 0);
        priorityRow.Controls.Add(applyButton, 3, 0);
        priorityRow.Controls.Add(trimSelectedButton, 5, 0);
        body.Controls.Add(priorityRow, 0, 5);

        var ioRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = Padding.Empty
        };
        ioRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(68)));
        ioRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ioRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(12)));
        ioRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(142)));
        ioRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        ioPriorityBox.Dock = DockStyle.Fill;
        ioPriorityBox.Margin = new Padding(0, this.S(2), 0, this.S(2));
        ioPriorityBox.Items.AddRange(ProcessRules.ValidIoPriorities);
        ioPriorityBox.SelectedIndex = 2;
        ioPriorityBox.SelectedIndexChanged += (_, _) => UpdateApplyDirtyState();
        efficiencyCheckBox.CheckedChanged += (_, _) => UpdateApplyDirtyState();

        ioRow.Controls.Add(CreateRowKeyLabel("I/O"), 0, 0);
        ioRow.Controls.Add(ioPriorityBox, 1, 0);
        ioRow.Controls.Add(efficiencyCheckBox, 3, 0);
        body.Controls.Add(ioRow, 0, 6);

        var affinityRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = Padding.Empty
        };
        affinityRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(68)));
        affinityRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        affinityRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(8)));
        affinityRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(54)));
        affinityRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        affinityValueLabel.Dock = DockStyle.Fill;
        affinityValueLabel.ForeColor = Theme.TextPrimary;
        affinityValueLabel.TextAlign = ContentAlignment.MiddleLeft;
        affinityValueLabel.AutoEllipsis = true;
        affinityValueLabel.Text = "All";
        affinityValueLabel.Margin = Padding.Empty;

        affinityButton.Margin = new Padding(0, this.S(3), 0, this.S(3));
        affinityButton.Click += (_, _) => EditAffinity();

        affinityRow.Controls.Add(CreateRowKeyLabel("Affinity"), 0, 0);
        affinityRow.Controls.Add(affinityValueLabel, 1, 0);
        affinityRow.Controls.Add(affinityButton, 3, 0);
        body.Controls.Add(affinityRow, 0, 7);

        var extraRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = Padding.Empty
        };
        extraRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(68)));
        extraRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        extraRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(12)));
        extraRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(142)));
        extraRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        appAutoTrimBox.Dock = DockStyle.Fill;
        appAutoTrimBox.Margin = new Padding(0, this.S(2), 0, this.S(2));
        appAutoTrimBox.Items.AddRange(ProcessRules.AppAutoTrimLimitsMb.Select(ProcessRules.FormatAppAutoTrimMb).ToArray<object>());
        appAutoTrimBox.SelectedIndex = 0;
        appAutoTrimBox.SelectedIndexChanged += (_, _) => UpdateApplyDirtyState();
        preventSleepCheckBox.CheckedChanged += (_, _) => UpdateApplyDirtyState();

        extraRow.Controls.Add(CreateRowKeyLabel("Max RAM"), 0, 0);
        extraRow.Controls.Add(appAutoTrimBox, 1, 0);
        extraRow.Controls.Add(preventSleepCheckBox, 3, 0);
        body.Controls.Add(extraRow, 0, 8);

        card.Controls.Add(body);
        card.Controls.Add(header);
        frame.Controls.Add(card);
        return frame;
    }

    private Control BuildSystemCard()
    {
        var frame = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Border, Padding = new Padding(1), Margin = Padding.Empty };
        var card = new Panel { Dock = DockStyle.Fill, BackColor = Theme.SurfaceBg };
        var header = CreateSectionHeader("System");

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 8,
            Padding = new Padding(this.S(12), this.S(10), this.S(12), this.S(10)),
            BackColor = Theme.SurfaceBg
        };
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(22)));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(14)));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(21)));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(30)));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(30)));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(30)));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(28)));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(28)));

        body.Controls.Add(CreateKeyValueRow("Memory", systemMemoryLabel), 0, 0);
        memoryBar.Margin = new Padding(0, this.S(4), 0, 0);
        body.Controls.Add(memoryBar, 0, 1);
        body.Controls.Add(CreateDivider(this.S(10)), 0, 2);

        var leftCol = this.S(254);
        var colGap = this.S(12);

        var trimRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Margin = Padding.Empty
        };
        trimRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, leftCol));
        trimRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, colGap));
        trimRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        trimRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        trimAllButton.Click += async (_, _) => await TrimAllAsync(isAuto: false);

        var trimHint = new Label
        {
            Text = "Frees unused RAM",
            Dock = DockStyle.Fill,
            Font = Theme.SmallFont,
            ForeColor = Theme.TextMuted,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = Padding.Empty
        };

        trimRow.Controls.Add(trimAllButton, 0, 0);
        trimRow.Controls.Add(trimHint, 2, 0);
        body.Controls.Add(trimRow, 0, 3);

        var autoTrimRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0, this.S(4), 0, 0)
        };
        autoTrimRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(186)));
        autoTrimRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(68)));
        autoTrimRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        autoTrimRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        autoTrimThresholdBox.Dock = DockStyle.Fill;
        autoTrimThresholdBox.Margin = Padding.Empty;
        autoTrimThresholdBox.Items.AddRange(ProcessRules.AutoTrimThresholds.Select(t => $"{t}%").ToArray<object>());
        autoTrimCheckBox.CheckedChanged += (_, _) => OnAutoTrimChanged();
        autoTrimThresholdBox.SelectedIndexChanged += (_, _) => OnAutoTrimChanged();

        autoTrimRow.Controls.Add(autoTrimCheckBox, 0, 0);
        autoTrimRow.Controls.Add(autoTrimThresholdBox, 1, 0);
        body.Controls.Add(autoTrimRow, 0, 4);

        var powerRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Margin = new Padding(0, this.S(4), 0, 0)
        };
        powerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, leftCol));
        powerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, colGap));
        powerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        powerRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        powerPlanBox.Dock = DockStyle.Fill;
        powerPlanBox.Margin = Padding.Empty;
        powerPlanBox.SelectedIndexChanged += (_, _) => OnPowerPlanChanged();

        var powerHint = new Label
        {
            Text = "Power plan",
            Dock = DockStyle.Fill,
            Font = Theme.SmallFont,
            ForeColor = Theme.TextMuted,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = Padding.Empty
        };

        powerRow.Controls.Add(powerPlanBox, 0, 0);
        powerRow.Controls.Add(powerHint, 2, 0);
        body.Controls.Add(powerRow, 0, 5);

        var guardEcoRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0, this.S(4), 0, 0)
        };
        guardEcoRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(127)));
        guardEcoRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(127)));
        guardEcoRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, colGap));
        guardEcoRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        guardEcoRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        cpuGuardCheckBox.Margin = Padding.Empty;
        ecoModeCheckBox.Margin = Padding.Empty;
        cpuGuardCheckBox.CheckedChanged += (_, _) => OnCpuGuardChanged();
        ecoModeCheckBox.CheckedChanged += async (_, _) => await OnEcoModeChangedAsync();

        systemModeHintLabel.Dock = DockStyle.Fill;
        systemModeHintLabel.Font = Theme.SmallFont;
        systemModeHintLabel.ForeColor = Theme.TextMuted;
        systemModeHintLabel.TextAlign = ContentAlignment.MiddleLeft;
        systemModeHintLabel.Margin = Padding.Empty;

        guardEcoRow.Controls.Add(cpuGuardCheckBox, 0, 0);
        guardEcoRow.Controls.Add(ecoModeCheckBox, 1, 0);
        guardEcoRow.Controls.Add(systemModeHintLabel, 3, 0);
        body.Controls.Add(guardEcoRow, 0, 6);

        var footerRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0, this.S(4), 0, 0)
        };
        footerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, leftCol));
        footerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, colGap));
        footerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, isAdmin ? 0 : this.S(124)));
        footerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footerRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        startupCheckBox.Margin = Padding.Empty;
        startupCheckBox.CheckedChanged += (_, _) =>
        {
            if (!suppressStartupEvent) SetStartup(startupCheckBox.Checked);
        };

        adminButton.Visible = !isAdmin;
        adminButton.Click += (_, _) => RestartAsAdmin();

        footerRow.Controls.Add(startupCheckBox, 0, 0);
        footerRow.Controls.Add(adminButton, 2, 0);
        body.Controls.Add(footerRow, 0, 7);

        card.Controls.Add(body);
        card.Controls.Add(header);
        frame.Controls.Add(card);
        return frame;
    }

    private static Label CreateRowKeyLabel(string key) => new()
    {
        Text = key,
        Dock = DockStyle.Fill,
        ForeColor = Theme.TextMuted,
        TextAlign = ContentAlignment.MiddleLeft,
        Margin = Padding.Empty
    };

    private Panel CreateSectionHeader(string title) => CreateSectionHeader(title, out _);

    private Panel CreateSectionHeader(string title, out Label label)
    {
        var outer = new Panel { Dock = DockStyle.Top, Height = this.S(26), BackColor = Theme.Border, Padding = new Padding(0, 0, 0, 1) };
        var inner = new Panel { Dock = DockStyle.Fill, BackColor = Theme.HeaderBg };
        label = new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            Font = Theme.SemiboldFont,
            ForeColor = Theme.TextPrimary,
            UseMnemonic = false,
            Padding = new Padding(this.S(10), 0, this.S(10), 0),
            TextAlign = ContentAlignment.MiddleLeft
        };
        inner.Controls.Add(label);
        outer.Controls.Add(inner);
        return outer;
    }

    private Control CreateKeyValueRow(string key, Label valueLabel)
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(68)));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        valueLabel.Dock = DockStyle.Fill;
        valueLabel.ForeColor = Theme.TextPrimary;
        valueLabel.TextAlign = ContentAlignment.MiddleLeft;
        valueLabel.AutoEllipsis = true;
        valueLabel.Text = "—";
        valueLabel.Margin = Padding.Empty;

        row.Controls.Add(CreateRowKeyLabel(key), 0, 0);
        row.Controls.Add(valueLabel, 1, 0);
        return row;
    }

    private static Control CreateDivider(int topMargin)
    {
        var container = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, topMargin, 0, 0) };
        var line = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Theme.Border };
        container.Controls.Add(line);
        return container;
    }

    private void DrawAppRow(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= tracker.Rows.Count) return;

        var g = e.Graphics;
        var row = tracker.Rows[e.Index];
        var isSelected = (e.State & DrawItemState.Selected) != 0;
        var isHovered = e.Index == appList.HoveredIndex && !isSelected;

        var bg = isSelected ? Theme.RowSelectedBg : isHovered ? Theme.RowHoverBg : Theme.SurfaceBg;
        using (var bgBrush = new SolidBrush(bg))
        {
            g.FillRectangle(bgBrush, e.Bounds);
        }

        if (isSelected)
        {
            using var accentBar = new SolidBrush(Theme.TextPrimary);
            g.FillRectangle(accentBar, e.Bounds.X, e.Bounds.Y, Math.Max(2, this.S(2)), e.Bounds.Height);
        }

        using (var divPen = new Pen(Theme.RowDivider))
        {
            g.DrawLine(divPen, e.Bounds.X, e.Bounds.Bottom - 1, e.Bounds.Right - 1, e.Bounds.Bottom - 1);
        }

        var dotSize = Math.Max(5, this.S(6));
        var dotRect = new Rectangle(e.Bounds.X + this.S(10), e.Bounds.Y + ((e.Bounds.Height - dotSize) / 2), dotSize, dotSize);
        if (row.IsRunning)
        {
            using var dotBrush = new SolidBrush(Theme.TextPrimary);
            g.FillRectangle(dotBrush, dotRect);
        }
        else
        {
            using var dotPen = new Pen(Theme.TextDisabled);
            g.DrawRectangle(dotPen, dotRect.X, dotRect.Y, dotSize - 1, dotSize - 1);
        }

        var ecoPrefix = row.App.EfficiencyMode ? "Eco · " : string.Empty;
        var tag = row.IsRunning
            ? row.AccessDenied
                ? $"Denied · {ProcessRules.FormatBytes(row.WorkingSetBytes)}"
                : $"{ecoPrefix}{row.ActualPriority ?? row.App.Priority} · {ProcessRules.FormatBytes(row.WorkingSetBytes)}"
            : $"{ecoPrefix}{row.App.Priority}";

        var tagSize = TextRenderer.MeasureText(g, tag, smallRowFont, new Size(int.MaxValue, e.Bounds.Height),
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        var maxTagWidth = Math.Max(this.S(50), (e.Bounds.Width - this.S(40)) / 2);
        var tagWidth = Math.Min(tagSize.Width + this.S(4), maxTagWidth);

        var nameLeft = e.Bounds.X + this.S(24);
        var rightPad = this.S(10);
        var gap = this.S(6);
        var nameWidth = Math.Max(10, e.Bounds.Width - (nameLeft - e.Bounds.X) - tagWidth - rightPad - gap);

        var nameRect = new Rectangle(nameLeft, e.Bounds.Y, nameWidth, e.Bounds.Height);
        var tagRect = new Rectangle(e.Bounds.Right - tagWidth - rightPad, e.Bounds.Y, tagWidth, e.Bounds.Height);

        var nameColor = isSelected ? Theme.TextBright : Theme.TextPrimary;
        TextRenderer.DrawText(g, row.App.Name, appList.Font, nameRect, nameColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, tag, smallRowFont, tagRect, Theme.TextMuted,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void ConfigureTray()
    {
        trayMenu.Renderer = new DarkMenuRenderer();
        trayMenu.Items.Add("Open Praxelyr", null, (_, _) => ShowFromTray());
        trayTrimMenuItem = new ToolStripMenuItem("Clean all RAM", null, async (_, _) => await TrimAllAsync(isAuto: false));
        trayEcoMenuItem = new ToolStripMenuItem("Calm mode") { CheckOnClick = true };
        trayEcoMenuItem.Click += async (_, _) => await ToggleEcoModeAsync(trayEcoMenuItem.Checked);
        trayPauseMenuItem = new ToolStripMenuItem("Pause tuning") { CheckOnClick = true };
        trayPauseMenuItem.Click += (_, _) => TogglePauseTuning();
        trayMenu.Items.Add(trayTrimMenuItem);
        trayMenu.Items.Add(trayEcoMenuItem);
        trayMenu.Items.Add(trayPauseMenuItem);
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Exit", null, (_, _) => { exitRequested = true; Close(); });

        trayIcon.Text = AppName;
        trayIcon.Icon = trayIconAsset;
        trayIcon.ContextMenuStrip = trayMenu;
        trayIcon.Visible = true;
        trayIcon.DoubleClick += (_, _) => ShowFromTray();
    }

    private void ConfigureListContextMenu()
    {
        listMenu.Renderer = new DarkMenuRenderer();
        listTrimMenuItem = new ToolStripMenuItem("Clean RAM", null, async (_, _) => await TrimSelectedAsync());
        listSuspendMenuItem = new ToolStripMenuItem("Suspend", null, async (_, _) => await SuspendOrResumeSelectedAsync(suspend: true));
        listResumeMenuItem = new ToolStripMenuItem("Resume", null, async (_, _) => await SuspendOrResumeSelectedAsync(suspend: false));
        listOpenLocationMenuItem = new ToolStripMenuItem("Open folder", null, (_, _) => OpenSelectedFileLocation());
        listRemoveMenuItem = new ToolStripMenuItem("Remove", null, (_, _) => RemoveSelected());

        listMenu.Items.Add(listTrimMenuItem);
        listMenu.Items.Add(listSuspendMenuItem);
        listMenu.Items.Add(listResumeMenuItem);
        listMenu.Items.Add(listOpenLocationMenuItem);
        listMenu.Items.Add(new ToolStripSeparator());
        listMenu.Items.Add(listRemoveMenuItem);

        listMenu.Opening += (_, e) =>
        {
            var openedByMouse = listMenuOpenedByMouse;
            listMenuOpenedByMouse = false;

            if (openedByMouse)
            {
                var pt = appList.PointToClient(Cursor.Position);
                if (appList.IndexFromPoint(pt) < 0)
                {
                    e.Cancel = true;
                    return;
                }
            }

            var row = GetSelectedRow();
            if (row is null)
            {
                e.Cancel = true;
                return;
            }

            listTrimMenuItem.Enabled = row.IsRunning && !trimInProgress;
            listSuspendMenuItem.Enabled = row.IsRunning && !applyInProgress;
            listResumeMenuItem.Enabled = row.IsRunning && !applyInProgress;
            listOpenLocationMenuItem.Enabled = !string.IsNullOrEmpty(row.App.Path) && File.Exists(row.App.Path);
            listRemoveMenuItem.Enabled = !applyInProgress;
        };

        appList.ContextMenuStrip = listMenu;
    }
}
