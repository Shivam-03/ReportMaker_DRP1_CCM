using PelletTester.Core.Models;
using PelletTester.Core.Storage;
using ScottPlot.WinForms;

namespace PelletTester.Controls;

/// <summary>
/// History tab: search saved tests (date range, text, client, operator, pellet type), list with statistics,
/// trend chart of mean strength ± SD with min / max, open a test, export the list to Excel.
/// </summary>
internal sealed class HistoryPanel : UserControl
{
    private readonly DateTimePicker _from = new() { Format = DateTimePickerFormat.Short, Width = 125 };
    private readonly DateTimePicker _to = new() { Format = DateTimePickerFormat.Short, Width = 125 };
    private readonly TextBox _text = new() { Width = 170, PlaceholderText = "Identification / sample..." };
    private readonly ComboBox _client = new() { Width = 120, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly ComboBox _operator = new() { Width = 120, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly ComboBox _type = new() { Width = 100, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox _aborted = new() { Text = "Include aborted", Checked = true, AutoSize = true };
    private readonly DataGridView _grid;
    private readonly FormsPlot _trend = new() { Dock = DockStyle.Fill };
    private readonly Label _summary = new() { Dock = DockStyle.Top, Height = 26, TextAlign = ContentAlignment.MiddleLeft };
    private List<TestSummary> _results = [];

    public HistoryPanel()
    {
        BackColor = UiTheme.Background;
        Padding = new Padding(8);
        _from.Value = DateTime.Today.AddMonths(-3);
        _to.Value = DateTime.Today;
        _type.Items.Add("");
        _type.Items.AddRange(TestHeader.PelletTypes.Cast<object>().ToArray());

        var filter = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 60, WrapContents = false, AutoScroll = true };
        Control Lbl(string t) => new Label { Text = t, AutoSize = true, Margin = new Padding(6, 16, 2, 0) };
        foreach (var c in new Control[] { _from, _to, _text, _client, _operator, _type })
            c.Margin = new Padding(2, 12, 2, 2);
        _aborted.Margin = new Padding(8, 15, 2, 2);
        var search = UiTheme.BigButton("Search", UiTheme.Green, 100);
        search.Click += async (_, _) => await SearchAsync();
        var open = UiTheme.BigButton("Open", null, 90);
        open.Click += (_, _) => OpenSelected();
        var excel = UiTheme.BigButton("Export Excel", null, 130);
        excel.Click += (_, _) => ExportRequested?.Invoke(this, _results);
        filter.Controls.AddRange(new Control[]
        {
            Lbl("From"), _from, Lbl("To"), _to, Lbl("Text"), _text, Lbl("Supplier"), _client,
            Lbl("Operator"), _operator, Lbl("Type"), _type, _aborted, search, open, excel,
        });
        _text.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) await SearchAsync();
        };

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = UiTheme.Panel,
        };
        foreach (var (name, header) in new[]
                 {
                     ("Date", "Date of Test"), ("Id", "Identification"), ("Sample", "Sample"), ("Client", "Supplier"),
                     ("Operator", "Operator"), ("Type", "Type"), ("Status", "Status"), ("N", "Tested"),
                     ("Mean", "Mean (daN)"), ("SD", "SD (daN)"), ("Min", "Min (daN)"), ("Max", "Max (daN)"), ("Dia", "Diameter (mm)"),
                 })
            _grid.Columns.Add(name, header);
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0) OpenSelected();
        };

        _trend.Plot.Title("Trend: mean crushing strength");
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        split.Panel1.Controls.Add(_grid);
        split.Panel1.Controls.Add(_summary);
        split.Panel2.Controls.Add(_trend);
        split.HandleCreated += (_, _) =>
        {
            try { split.SplitterDistance = Math.Max(150, split.Height / 2); } catch (InvalidOperationException) { }
        };

        Controls.Add(split);
        Controls.Add(filter);
    }

    /// <summary>Set by the main form (the folder changes when the settings change).</summary>
    public TestHistory? History { get; set; }

    public event EventHandler<string>? OpenRequested;
    public event EventHandler<IReadOnlyList<TestSummary>>? ExportRequested;

    public async Task SearchAsync()
    {
        if (History is null) return;
        var filter = new HistoryFilter
        {
            From = _from.Value.Date,
            To = _to.Value.Date,
            Text = _text.Text,
            Client = _client.Text,
            Operator = _operator.Text,
            PelletType = _type.SelectedItem as string,
            IncludeAborted = _aborted.Checked,
        };
        UseWaitCursor = true;
        try
        {
            var history = History;
            var all = await Task.Run(() => history.Scan());
            _results = all.Where(filter.Matches).ToList();
            FillCombo(_client, all.Select(s => s.Client));
            FillCombo(_operator, all.Select(s => s.Operator));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Search failed: " + ex.Message, "History", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        finally
        {
            UseWaitCursor = false;
        }
        ShowResults();
    }

    private static void FillCombo(ComboBox combo, IEnumerable<string> values)
    {
        var text = combo.Text;
        combo.Items.Clear();
        combo.Items.Add("");
        combo.Items.AddRange(values.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(v => v).Cast<object>().ToArray());
        combo.Text = text;
    }

    private void ShowResults()
    {
        _grid.Rows.Clear();
        foreach (var s in _results)
        {
            int i = _grid.Rows.Add(
                (s.StartTime ?? s.FileTime).ToString("g"), s.Identification, s.SampleId, s.Client, s.Operator, s.PelletType,
                s.Status == TestStatus.Completed ? "Completed" : s.Status.ToString(), s.Tested,
                s.Mean.ToString("0.0"), s.StdDev.ToString("0.0"), s.Min.ToString("0"), s.Max.ToString("0"), s.MeanDiameter.ToString("0.00"));
            _grid.Rows[i].Tag = s.Path;
            if (s.Status != TestStatus.Completed) _grid.Rows[i].DefaultCellStyle.ForeColor = UiTheme.Red;
        }

        var completed = _results.Where(r => r.Tested > 0).ToList();
        _summary.Text = completed.Count == 0
            ? $"{_results.Count} tests"
            : $"{_results.Count} tests   |   mean of means {completed.Average(r => r.Mean):0.0} daN   |   lowest mean {completed.Min(r => r.Mean):0.0}   |   highest mean {completed.Max(r => r.Mean):0.0}";
        DrawTrend(completed);
    }

    private void DrawTrend(List<TestSummary> tests)
    {
        var plot = _trend.Plot;
        plot.Clear();
        plot.Title("Trend: mean crushing strength (daN) with ±1 SD and min / max");
        plot.YLabel("Strength (daN)");
        if (tests.Count > 0)
        {
            var ordered = tests.OrderBy(t => t.StartTime ?? t.FileTime).ToList();
            double[] xs = ordered.Select(t => (t.StartTime ?? t.FileTime).ToOADate()).ToArray();
            double[] mean = ordered.Select(t => t.Mean).ToArray();
            double[] sd = ordered.Select(t => t.StdDev).ToArray();

            var err = plot.Add.ErrorBar(xs, mean, sd);
            err.LineWidth = 1;
            var meanLine = plot.Add.Scatter(xs, mean);
            meanLine.LegendText = "Mean";
            meanLine.MarkerSize = 7;
            var min = plot.Add.Scatter(xs, ordered.Select(t => t.Min).ToArray());
            min.LegendText = "Min";
            min.LineWidth = 0;
            min.MarkerSize = 5;
            var max = plot.Add.Scatter(xs, ordered.Select(t => t.Max).ToArray());
            max.LegendText = "Max";
            max.LineWidth = 0;
            max.MarkerSize = 5;
            plot.Axes.DateTimeTicksBottom();
            plot.ShowLegend();
            plot.Axes.AutoScale();
        }
        _trend.Refresh();
    }

    private void OpenSelected()
    {
        if (_grid.SelectedRows.Count == 1 && _grid.SelectedRows[0].Tag is string path)
            OpenRequested?.Invoke(this, path);
    }
}
