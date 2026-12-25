using System.Diagnostics;
using System.Globalization;
using PelletTester.Core.Models;
using PelletTester.Core.Reports;
using ScottPlot.WinForms;

namespace PelletTester.Controls;

/// <summary>
/// Live Test tab: header summary, big live force, pellet counter, machine lamps, results grid,
/// force-vs-time graph (last 10 s) and running mean / min / max.
/// </summary>
internal sealed class LiveTestPanel : UserControl
{
    private const double GraphWindowSeconds = 10;

    private readonly Label _header;
    private readonly Label _force;
    private readonly Label _counter;
    private readonly Label _testState;
    private readonly Label _stats;
    private readonly Label _liveExtra;
    private readonly StatusLamp _lampPump = new("Pump Running", UiTheme.Green) { Width = 175 };
    private readonly StatusLamp _lampAlarm = new("Alarm", UiTheme.Red);
    private readonly DataGridView _grid;
    private readonly FormsPlot _plot;

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Queue<(double T, double F)> _forceHistory = new();
    private long _lastPlotRefreshMs;

    private TestRecord? _record;
    private TestParameters _parameters = new();

    public LiveTestPanel()
    {
        BackColor = UiTheme.Background;
        Padding = new Padding(8);

        // ---- header summary
        _header = new Label
        {
            Dock = DockStyle.Top,
            Height = 64,
            BackColor = UiTheme.HeaderBack,
            ForeColor = UiTheme.HeaderText,
            Font = UiTheme.UiFont(10.5f),
            Padding = new Padding(10, 4, 10, 4),
            Text = "No test. Press \"New Test\" to enter the test data.",
            TextAlign = ContentAlignment.MiddleLeft,
        };

        // ---- left column: force, counter, lamps, statistics
        var left = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            Width = ColumnWidth + 40,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = UiTheme.Panel,
            Padding = new Padding(10),
            AutoScroll = true,
        };

        left.Controls.Add(Caption("LIVE FORCE"));
        _force = new Label
        {
            Width = ColumnWidth,
            Height = 70,
            Font = new Font("Segoe UI", 34f, FontStyle.Bold),
            Text = "---",
            TextAlign = ContentAlignment.MiddleRight,
        };
        left.Controls.Add(_force);
        // Wrapping labels: long PLC texts go onto a second line instead of being cut off.
        _liveExtra = new Label { AutoSize = true, MaximumSize = new Size(ColumnWidth, 0), MinimumSize = new Size(ColumnWidth, 24), Font = UiTheme.UiFont(10f), ForeColor = Color.DimGray, TextAlign = ContentAlignment.MiddleRight };
        left.Controls.Add(_liveExtra);

        left.Controls.Add(Caption("PELLETS"));
        _counter = new Label
        {
            Width = ColumnWidth,
            Height = 56,
            Font = new Font("Segoe UI", 26f, FontStyle.Bold),
            Text = "0 / 0",
            TextAlign = ContentAlignment.MiddleRight,
        };
        left.Controls.Add(_counter);
        _tested = new Label { AutoSize = true, MaximumSize = new Size(ColumnWidth, 0), MinimumSize = new Size(ColumnWidth, 24), Font = UiTheme.UiFont(11f, FontStyle.Bold) };
        left.Controls.Add(_tested);
        _progress = new ProgressBar { Width = ColumnWidth, Height = 18, Minimum = 0, Maximum = 100, Margin = new Padding(3, 2, 3, 6) };
        left.Controls.Add(_progress);
        _testState = new Label { AutoSize = true, MaximumSize = new Size(ColumnWidth, 0), MinimumSize = new Size(ColumnWidth, 26), Font = UiTheme.UiFont(10.5f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight, Text = "Idle" };
        left.Controls.Add(_testState);

        left.Controls.Add(Caption("MACHINE"));
        var lamps = new FlowLayoutPanel { Width = ColumnWidth, Height = 90, FlowDirection = FlowDirection.LeftToRight, WrapContents = true };
        lamps.Controls.AddRange(new Control[] { _lampPump, _lampAlarm });
        left.Controls.Add(lamps);
        AcknowledgeButton = new Button
        {
            Text = "ACKNOWLEDGE / RESET ALARM",
            Width = ColumnWidth,
            Height = 44,
            Font = UiTheme.UiFont(11f, FontStyle.Bold),
            BackColor = UiTheme.Amber,
            ForeColor = Color.Black,
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
        };
        left.Controls.Add(AcknowledgeButton);

        left.Controls.Add(Caption("RUNNING STATISTICS"));
        _stats = new Label { AutoSize = true, MaximumSize = new Size(ColumnWidth, 0), MinimumSize = new Size(ColumnWidth, 100), Font = new Font("Consolas", 11f), Text = "" };
        left.Controls.Add(_stats);

        StopButton = new Button
        {
            Text = "STOP TEST",
            Width = ColumnWidth,
            Height = 56,
            Margin = new Padding(3, 12, 3, 3),
            Font = UiTheme.UiFont(14f, FontStyle.Bold),
            BackColor = UiTheme.Red,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            UseVisualStyleBackColor = false,
        };
        StopButton.FlatAppearance.BorderColor = Color.DarkRed;
        left.Controls.Add(StopButton);

        // ---- right: grid (top) + graph (bottom)
        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = UiTheme.Panel,
            Font = UiTheme.UiFont(10f),
        };
        _grid.Columns.Add("No", "No");
        _grid.Columns.Add("Strength", "Strength (daN)");
        _grid.Columns.Add("Diameter", "Diameter (mm)");
        foreach (DataGridViewColumn col in _grid.Columns)
        {
            col.SortMode = DataGridViewColumnSortMode.NotSortable;
            col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        }

        _plot = new FormsPlot { Dock = DockStyle.Fill };
        _plot.Plot.Title("Force (last 10 s)");
        _plot.Plot.XLabel("Time (s)");
        _plot.Plot.YLabel("Force (daN)");

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            SplitterWidth = 6,
        };
        split.Panel1.Controls.Add(_grid);
        split.Panel2.Controls.Add(_plot);
        split.HandleCreated += (_, _) =>
        {
            try { split.SplitterDistance = Math.Max(100, split.Height / 2); } catch (InvalidOperationException) { }
        };

        var spacer = new Panel { Dock = DockStyle.Left, Width = 8 };
        Controls.Add(split);
        Controls.Add(spacer);
        Controls.Add(left);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8 });
        Controls.Add(_header);
    }

    private const int ColumnWidth = 380;

    private readonly Label _tested;
    private readonly ProgressBar _progress;
    private int _plcCount = -1;
    private int _ignored;

    /// <summary>Acknowledges the active alarms and pulses the PLC Reset (wired by the main form).</summary>
    public Button AcknowledgeButton { get; private set; } = null!;

    /// <summary>Rectangular STOP TEST button under the running statistics (wired by the main form).</summary>
    public Button StopButton { get; private set; } = null!;

    private static Label Caption(string text) => new()
    {
        Text = text,
        Width = ColumnWidth,
        Height = 26,
        Font = UiTheme.UiFont(9f, FontStyle.Bold),
        ForeColor = Color.DimGray,
        TextAlign = ContentAlignment.BottomLeft,
    };

    /// <summary>Shows the header of a new / opened test and its results (if any).</summary>
    public void ShowRecord(TestRecord? record)
    {
        _record = record;
        _parameters = record?.Parameters ?? new TestParameters();
        _grid.Rows.Clear();
        _grid.Columns["Strength"]!.HeaderText = $"Strength ({StrengthUnits.Normalize(record?.Header.Unit)})";

        if (record is null)
        {
            _header.Text = "No test. Press \"New Test\" to enter the test data.";
            _counter.Text = "0 / 0";
            _stats.Text = "";
            _ignored = 0;
            UpdateTestedLine();
            return;
        }

        var h = record.Header;
        _header.Text =
            $"{h.Identification}   |   Sample: {h.SampleId}   |   Supplier: {h.Client}   |   Operator: {h.Operator}{Environment.NewLine}" +
            $"Pellets: {h.NumberOfPellets}   |   Type: {h.PelletType}   |   Date of sample: {h.DateOfSample.ToString("g", CultureInfo.CurrentCulture)}" +
            (record.StartTime is { } st ? $"   |   Started: {st.ToString("g", CultureInfo.CurrentCulture)}" : "");
        _ignored = record.IgnoredPellets;
        AddRows(record.Results);
        UpdateCounters();
    }

    /// <summary>A pellet outside the valid breaking-point range was not stored.</summary>
    public void PelletIgnored(PelletResult pellet)
    {
        _ignored++;
        UpdateTestedLine();
    }

    /// <summary>"Pellets tested: 7 of 10" line and progress bar (valid pellets; ignored and PLC count in brackets).</summary>
    private void UpdateTestedLine()
    {
        if (_record is null)
        {
            _tested.Text = "Pellets tested: -";
            _progress.Value = 0;
            return;
        }
        int done = _record.Results.Count;
        int target = Math.Max(1, _record.Header.NumberOfPellets);
        var extra = new List<string>();
        if (_ignored > 0) extra.Add($"{_ignored} ignored");
        if (_plcCount >= 0) extra.Add($"PLC count {_plcCount}");
        _tested.Text = $"Pellets tested: {done} of {_record.Header.NumberOfPellets}" + (extra.Count > 0 ? $"  ({string.Join(", ", extra)})" : "");
        _progress.Value = Math.Clamp(done * 100 / target, 0, 100);
    }

    /// <summary>New pellets read from the PLC.</summary>
    public void AddPellets(IReadOnlyList<PelletResult> pellets)
    {
        AddRows(pellets);
        UpdateCounters();
    }

    private void AddRows(IEnumerable<PelletResult> pellets)
    {
        var c = CultureInfo.CurrentCulture;
        foreach (var p in pellets)
        {
            double shown = StrengthUnits.FromDaN(p.Strength, _record?.Header.Unit);
            int i = _grid.Rows.Add(p.Number, Statistics.RoundStrength(shown).ToString(c), p.Diameter.ToString("0.00", c));
            if (p.IsOutsideSizeRange(_parameters))
                _grid.Rows[i].DefaultCellStyle.BackColor = UiTheme.OutOfRangeBack;
        }
        if (_grid.Rows.Count > 0)
            _grid.FirstDisplayedScrollingRowIndex = _grid.Rows.Count - 1; // auto-scroll
    }

    private void UpdateCounters()
    {
        if (_record is null) return;
        var results = _record.Results;
        _counter.Text = $"{results.Count} / {_record.Header.NumberOfPellets}";
        UpdateTestedLine();
        if (results.Count == 0)
        {
            _stats.Text = "Mean   -\nMin    -\nMax    -";
            return;
        }
        var shown = StrengthUnits.InReportUnit(_record);
        var s = Statistics.Compute(shown.Results, _parameters);
        var c = CultureInfo.CurrentCulture;
        var u = StrengthUnits.Normalize(_record.Header.Unit);
        _stats.Text =
            $"Mean  {s.AverageStrength.ToString("0.0", c),7} {u}\n" +
            $"SD    {s.StandardDeviation.ToString("0.0", c),7} {u}\n" +
            $"Min   {Statistics.RoundStrength(s.MinimumStrength).ToString(c),7} {u}\n" +
            $"Max   {Statistics.RoundStrength(s.MaximumStrength).ToString(c),7} {u}";
    }

    public void SetTestState(string text, Color color)
    {
        _testState.Text = text;
        _testState.ForeColor = color;
    }

    /// <summary>Live values from the poller (about 5 times per second).</summary>
    public void UpdateStatus(MachineStatus? status, bool hasActiveAlarm)
    {
        var c = CultureInfo.CurrentCulture;
        if (status is null)
        {
            _force.Text = "---";
            _liveExtra.Text = "PLC offline";
            _lampPump.On = false;
            _lampAlarm.On = false; // offline is not an alarm
            return;
        }

        _force.Text = status.ForceDaN.ToString("0.0", c) + " daN";
        _liveExtra.Text = status.FromMerkers
            ? $"Peak {status.PeakWeight.ToString("0.0", c)}  Last crush {status.LastCrushValue.ToString("0.0", c)}  Phase {status.Phase}  Count {status.PelletCounter}/{status.PelletTarget}"
            : $"Position {status.PositionMm.ToString("0.00", c)} mm   Pressure {status.PressureBar.ToString("0.0", c)} bar";
        _lampPump.On = status.PumpOn;
        _lampAlarm.On = status.AlarmActive; // red only for a real fault bit from the PLC
        if (status.FromMerkers) _plcCount = status.PelletCounter;
        UpdateTestedLine();

        double t = _clock.Elapsed.TotalSeconds;
        _forceHistory.Enqueue((t, status.ForceDaN));
        while (_forceHistory.Count > 0 && _forceHistory.Peek().T < t - GraphWindowSeconds)
            _forceHistory.Dequeue();

        // Redraw the graph about 5 times per second.
        long now = _clock.ElapsedMilliseconds;
        if (now - _lastPlotRefreshMs >= 190 && Visible)
        {
            _lastPlotRefreshMs = now;
            RedrawGraph(t);
        }
    }

    private void RedrawGraph(double now)
    {
        var xs = _forceHistory.Select(p => p.T - now).ToArray();
        var ys = _forceHistory.Select(p => p.F).ToArray();
        var plot = _plot.Plot;
        plot.Clear();
        if (xs.Length > 1)
        {
            var line = plot.Add.Scatter(xs, ys);
            line.MarkerSize = 0;
            line.LineWidth = 2;
        }
        double yMax = Math.Max(100, ys.Length == 0 ? 0 : ys.Max() * 1.15);
        plot.Axes.SetLimits(-GraphWindowSeconds, 0, 0, yMax);
        _plot.Refresh();
    }
}
