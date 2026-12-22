namespace Praxelyr;

internal sealed class AffinityDialog : Form
{
    private readonly int cpuCount = ProcessRules.LogicalProcessorCount;
    private readonly CpuTopology topology = ProcessInterop.GetCpuTopology();
    private readonly List<DarkCheckBox> boxes = [];
    private readonly DarkButton okButton = new() { Text = "OK", Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly DarkButton cancelButton = new() { Text = "Cancel", Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly Icon formIcon;
    private bool disposed;

    public long? SelectedMask { get; private set; }

    public AffinityDialog(string appName, long? currentMask)
    {
        SuspendLayout();
        Text = $"CPU affinity — {appName}";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.WindowBg;
        ForeColor = Theme.TextPrimary;
        Font = Theme.RegularFont;

        formIcon = IconFactory.Create(SystemInformation.SmallIconSize.Width);
        Icon = formIcon;
        NativeTheme.ApplyWindowChrome(this);

        var visibleRows = Math.Min(cpuCount, 10);
        var listHeight = visibleRows * this.S(24) + this.S(8);

        ClientSize = new Size(this.S(340), this.S(128) + listHeight);
        BuildLayout(currentMask);

        AutoScaleDimensions = new SizeF(DeviceDpi, DeviceDpi);
        AutoScaleMode = AutoScaleMode.Dpi;
        ResumeLayout(false);
    }

    private void BuildLayout(long? currentMask)
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 7,
            Padding = new Padding(this.S(12)),
            BackColor = Theme.WindowBg
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(20)));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(8)));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(8)));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(26)));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(10)));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(28)));
        Controls.Add(root);

        var title = new Label
        {
            Text = $"Pick CPU cores ({cpuCount} total)",
            Dock = DockStyle.Fill,
            ForeColor = Theme.TextMuted,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };
        root.Controls.Add(title, 0, 0);

        var frame = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Border, Padding = new Padding(1), Margin = Padding.Empty };
        var scrollHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.SurfaceBg,
            AutoScroll = cpuCount > 10,
            Padding = new Padding(this.S(8), this.S(4), this.S(8), this.S(4))
        };
        NativeTheme.ApplyDarkScrollbars(scrollHost);

        var list = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = cpuCount,
            BackColor = Theme.SurfaceBg,
            Margin = Padding.Empty
        };
        list.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var r = 0; r < cpuCount; r++) list.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(24)));

        var hasHybrid = topology.PCoreMask.HasValue && topology.ECoreMask.HasValue;
        for (var i = 0; i < cpuCount; i++)
        {
            var isChecked = currentMask is null || (currentMask.Value & (1L << i)) != 0;
            var label = hasHybrid
                ? ((topology.PCoreMask!.Value & (1L << i)) != 0 ? $"CPU {i} (P)" : $"CPU {i} (E)")
                : $"CPU {i}";
            var cb = new DarkCheckBox
            {
                Text = label,
                Checked = isChecked,
                Dock = DockStyle.Fill,
                Margin = Padding.Empty
            };
            cb.CheckedChanged += (_, _) => UpdateOkEnabled();
            boxes.Add(cb);
            list.Controls.Add(cb, 0, i);
        }

        scrollHost.Controls.Add(list);
        frame.Controls.Add(scrollHost);
        root.Controls.Add(frame, 0, 2);

        var presetItems = BuildPresetItems();
        var presets = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = presetItems.Count,
            RowCount = 1,
            Margin = Padding.Empty
        };
        for (var i = 0; i < presetItems.Count; i++)
        {
            presets.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / presetItems.Count));
            var (text, predicate) = presetItems[i];
            presets.Controls.Add(CreatePresetButton(text, predicate, hasRightGap: i < presetItems.Count - 1), i, 0);
        }
        presets.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(presets, 0, 4);

        var buttons = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = Padding.Empty
        };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(80)));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(8)));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(80)));
        buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        okButton.Click += (_, _) => ConfirmSelection();
        cancelButton.Click += (_, _) => DialogResult = DialogResult.Cancel;

        buttons.Controls.Add(okButton, 1, 0);
        buttons.Controls.Add(cancelButton, 3, 0);
        root.Controls.Add(buttons, 0, 6);

        AcceptButton = okButton;
        CancelButton = cancelButton;
        UpdateOkEnabled();
    }

    private List<(string Text, Func<int, bool> Predicate)> BuildPresetItems()
    {
        var items = new List<(string, Func<int, bool>)>
        {
            ("All", _ => true)
        };

        var physNormalized = topology.PhysicalMask != 0
            ? ProcessRules.NormalizeAffinityMask(topology.PhysicalMask, cpuCount)
            : null;
        if (physNormalized is long physMask)
        {
            items.Add(("Physical", i => (physMask & (1L << i)) != 0));
        }

        if (topology.PCoreMask is long pMask && topology.ECoreMask is long eMask)
        {
            items.Add(("P-cores", i => (pMask & (1L << i)) != 0));
            items.Add(("E-cores", i => (eMask & (1L << i)) != 0));
        }
        else if (topology.CcdMasks.Length >= 2)
        {
            var maxCcds = physNormalized.HasValue ? 2 : 3;
            for (var c = 0; c < Math.Min(topology.CcdMasks.Length, maxCcds); c++)
            {
                var ccdMask = topology.CcdMasks[c];
                items.Add(($"CCD {c}", i => (ccdMask & (1L << i)) != 0));
            }
        }
        else if (cpuCount > 1)
        {
            items.Add(("1st half", i => i < cpuCount / 2));
            items.Add(("2nd half", i => i >= cpuCount / 2));
        }

        return items;
    }

    private DarkButton CreatePresetButton(string text, Func<int, bool> predicate, bool hasRightGap)
    {
        var btn = new DarkButton
        {
            Text = text,
            Dock = DockStyle.Fill,
            Margin = hasRightGap ? new Padding(0, 0, this.S(4), 0) : Padding.Empty
        };
        btn.Click += (_, _) =>
        {
            for (var i = 0; i < boxes.Count; i++) boxes[i].Checked = predicate(i);
            UpdateOkEnabled();
        };
        return btn;
    }

    private void UpdateOkEnabled()
    {
        okButton.Enabled = boxes.Any(b => b.Checked);
    }

    private void ConfirmSelection()
    {
        long mask = 0;
        for (var i = 0; i < boxes.Count; i++)
        {
            if (boxes[i].Checked) mask |= 1L << i;
        }
        SelectedMask = ProcessRules.NormalizeAffinityMask(mask, cpuCount);
        DialogResult = DialogResult.OK;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            formIcon.Dispose();
        }
        base.Dispose(disposing);
    }
}
