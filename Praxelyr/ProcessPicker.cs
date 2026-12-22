namespace Praxelyr;

public sealed class ProcessPicker : Form
{
    private readonly TextBox filterBox = new()
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        BackColor = Theme.SurfaceBg,
        ForeColor = Theme.TextPrimary,
        Font = Theme.RegularFont,
        PlaceholderText = "Search process..."
    };

    private readonly Panel filterFrame = new() { Dock = DockStyle.Fill, BackColor = Theme.Border, Padding = new Padding(1), Margin = Padding.Empty };
    private readonly DarkListBox list = new() { Dock = DockStyle.Fill, LogicalItemHeight = 38 };
    private readonly Label emptyLabel = new()
    {
        Dock = DockStyle.Fill,
        BackColor = Theme.SurfaceBg,
        ForeColor = Theme.TextMuted,
        Font = Theme.RegularFont,
        TextAlign = ContentAlignment.MiddleCenter,
        UseMnemonic = false,
        Text = "Loading processes...",
        Visible = true
    };

    private readonly DarkButton addButton = new() { Text = "Add", Dock = DockStyle.Fill, Margin = Padding.Empty, Enabled = false };
    private readonly DarkButton cancelButton = new() { Text = "Cancel", Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly List<ProcessChoice> allChoices = [];
    private readonly Icon formIcon;
    private Font smallRowFont;

    private CancellationTokenSource? loadCts;
    private bool isLoading = true;

    public string? SelectedName { get; private set; }
    public string? SelectedPath { get; private set; }

    public ProcessPicker()
    {
        SuspendLayout();
        Text = "Add running process";
        Size = new Size(this.S(560), this.S(440));
        MinimumSize = new Size(this.S(460), this.S(340));
        StartPosition = FormStartPosition.CenterParent;
        KeyPreview = true;
        BackColor = Theme.WindowBg;
        ForeColor = Theme.TextPrimary;
        Font = Theme.RegularFont;

        formIcon = IconFactory.Create(SystemInformation.SmallIconSize.Width);
        smallRowFont = list.CreateSmallRowFont();
        Icon = formIcon;
        NativeTheme.ApplyWindowChrome(this);

        BuildLayout();
        AutoScaleDimensions = new SizeF(DeviceDpi, DeviceDpi);
        AutoScaleMode = AutoScaleMode.Dpi;
        ResumeLayout(false);

        Load += async (_, _) => await LoadProcessesAsync();
        FormClosing += (_, _) => { try { loadCts?.Cancel(); } catch (ObjectDisposedException) { } };
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F5)
            {
                _ = LoadProcessesAsync();
                e.Handled = true;
            }
        };
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        SuspendLayout();
        try
        {
            base.OnDpiChanged(e);
            this.ScaleLayoutOnDpiChange(e.DeviceDpiOld, e.DeviceDpiNew);
            MinimumSize = new Size(this.S(460), this.S(340));
            var oldFont = smallRowFont;
            smallRowFont = list.CreateSmallRowFont();
            oldFont.Dispose();
        }
        finally
        {
            ResumeLayout(true);
        }
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(this.S(12)),
            BackColor = Theme.WindowBg
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(28)));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(8)));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(10)));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, this.S(28)));
        Controls.Add(root);

        var filterInner = new Panel { Dock = DockStyle.Fill, BackColor = Theme.SurfaceBg, Padding = new Padding(this.S(8), this.S(5), this.S(8), this.S(4)) };
        filterBox.TextChanged += (_, _) => ApplyFilter();
        filterBox.GotFocus += (_, _) => filterFrame.BackColor = Theme.BorderFocus;
        filterBox.LostFocus += (_, _) => filterFrame.BackColor = Theme.Border;
        filterBox.KeyDown += OnFilterKeyDown;
        filterInner.Controls.Add(filterBox);
        filterFrame.Controls.Add(filterInner);
        root.Controls.Add(filterFrame, 0, 0);

        var listFrame = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Border, Padding = new Padding(1), Margin = Padding.Empty };
        var listHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.SurfaceBg };
        list.DrawItem += DrawProcessRow;
        list.SelectedIndexChanged += (_, _) => addButton.Enabled = list.SelectedItem is ProcessChoice;
        list.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && list.IndexFromPoint(e.Location) >= 0) SelectProcess();
        };
        listHost.Controls.Add(list);
        listHost.Controls.Add(emptyLabel);
        emptyLabel.BringToFront();
        listFrame.Controls.Add(listHost);
        root.Controls.Add(listFrame, 0, 2);

        var buttons = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(80)));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(8)));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, this.S(80)));
        buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        addButton.Click += (_, _) => SelectProcess();
        cancelButton.Click += (_, _) => DialogResult = DialogResult.Cancel;

        buttons.Controls.Add(addButton, 1, 0);
        buttons.Controls.Add(cancelButton, 3, 0);
        root.Controls.Add(buttons, 0, 4);

        AcceptButton = addButton;
        CancelButton = cancelButton;
    }

    private void OnFilterKeyDown(object? sender, KeyEventArgs e)
    {
        if (list.Items.Count == 0) return;

        if (e.KeyCode == Keys.Down)
        {
            list.SelectedIndex = Math.Min(list.Items.Count - 1, Math.Max(0, list.SelectedIndex + 1));
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Up)
        {
            list.SelectedIndex = Math.Max(0, list.SelectedIndex - 1);
            e.Handled = true;
        }
    }

    private async Task LoadProcessesAsync()
    {
        loadCts?.Cancel();
        loadCts?.Dispose();
        loadCts = new CancellationTokenSource();
        var ct = loadCts.Token;

        isLoading = true;
        emptyLabel.Text = "Loading processes...";
        emptyLabel.Visible = list.Items.Count == 0;

        List<ProcessChoice> choices;
        try
        {
            choices = await Task.Run(() => ProcessMonitor.EnumerateRunningChoices(ct), ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            AppLog.Warn("LoadProcessesAsync", $"LoadProcessesAsync failed: {ex.Message}");
            if (ct.IsCancellationRequested || IsDisposed || Disposing || !IsHandleCreated) return;
            isLoading = false;
            emptyLabel.Text = "Can't load processes";
            emptyLabel.Visible = list.Items.Count == 0;
            return;
        }

        if (ct.IsCancellationRequested || IsDisposed || Disposing || !IsHandleCreated) return;

        isLoading = false;
        allChoices.Clear();
        allChoices.AddRange(choices);
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var query = filterBox.Text.Trim();
        var previous = list.SelectedItem is ProcessChoice prevChoice ? prevChoice : default;

        list.BeginUpdate();
        list.Items.Clear();
        list.ResetHover();

        foreach (var choice in allChoices)
        {
            if (query.Length == 0 ||
                choice.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                choice.Path.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                list.Items.Add(choice);
            }
        }

        if (list.Items.Count > 0)
        {
            var restoreIdx = !string.IsNullOrEmpty(previous.Name)
                ? list.Items.Cast<ProcessChoice>().ToList().FindIndex(c =>
                    string.Equals(c.Name, previous.Name, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(c.Path, previous.Path, StringComparison.OrdinalIgnoreCase))
                : -1;
            list.SelectedIndex = restoreIdx >= 0 ? restoreIdx : 0;
        }

        addButton.Enabled = list.SelectedItem is ProcessChoice;
        list.EndUpdate();

        emptyLabel.Text = isLoading ? "Loading processes..." : "Nothing found";
        emptyLabel.Visible = list.Items.Count == 0;
    }

    private void DrawProcessRow(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= list.Items.Count) return;
        if (list.Items[e.Index] is not ProcessChoice choice) return;

        var g = e.Graphics;
        var isSelected = (e.State & DrawItemState.Selected) != 0;
        var isHovered = e.Index == list.HoveredIndex && !isSelected;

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

        var padX = this.S(10);
        var width = Math.Max(20, e.Bounds.Width - (padX * 2));
        var titleHeight = this.S(16);
        var pathHeight = this.S(15);
        var topY = e.Bounds.Y + this.S(4);

        var title = choice.Count > 1 ? $"{choice.Name} ({choice.Count})" : choice.Name;
        var titleRect = new Rectangle(e.Bounds.X + padX, topY, width, titleHeight);
        var pathRect = new Rectangle(e.Bounds.X + padX, topY + titleHeight, width, pathHeight);

        var subtext = string.IsNullOrEmpty(choice.Path) ? "No path access (by name)" : choice.Path;
        TextRenderer.DrawText(g, title, list.Font, titleRect, isSelected ? Theme.TextBright : Theme.TextPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, subtext, smallRowFont, pathRect, Theme.TextMuted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void SelectProcess()
    {
        if (list.SelectedItem is not ProcessChoice choice) return;
        SelectedName = choice.Name;
        SelectedPath = choice.Path;
        DialogResult = DialogResult.OK;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            var cts = Interlocked.Exchange(ref loadCts, null);
            if (cts is not null)
            {
                try { cts.Cancel(); } catch (ObjectDisposedException) { }
                cts.Dispose();
            }
            formIcon.Dispose();
            smallRowFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
