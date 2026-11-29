using PelletTester.Core.Models;
using PelletTester.Core.Reports;
using ScottPlot;
using ScottPlot.WinForms;

namespace PelletTester.Controls;

/// <summary>Charts tab: strength histogram and strength-per-pellet scatter (ScottPlot).</summary>
internal sealed class ChartsPanel : UserControl
{
    private readonly FormsPlot _histogram;
    private readonly FormsPlot _scatter;
    private readonly FormsPlot _diameter;
    private readonly FormsPlot _strengthVsDiameter;

    public ChartsPanel()
    {
        BackColor = UiTheme.Background;
        Padding = new Padding(8);

        _histogram = new FormsPlot { Dock = DockStyle.Fill };
        _scatter = new FormsPlot { Dock = DockStyle.Fill };
        _diameter = new FormsPlot { Dock = DockStyle.Fill };
        _strengthVsDiameter = new FormsPlot { Dock = DockStyle.Fill };

        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        table.Controls.Add(_histogram, 0, 0);
        table.Controls.Add(_scatter, 1, 0);
        table.Controls.Add(_diameter, 0, 1);
        table.Controls.Add(_strengthVsDiameter, 1, 1);
        Controls.Add(table);

        ShowRecord(null);
    }

    public void ShowRecord(TestRecord? record)
    {
        BuildHistogram(_histogram.Plot, record);
        BuildScatter(_scatter.Plot, record);
        BuildDiameter(_diameter.Plot, record);
        BuildStrengthVsDiameter(_strengthVsDiameter.Plot, record);
        _histogram.Refresh();
        _scatter.Refresh();
        _diameter.Refresh();
        _strengthVsDiameter.Refresh();
    }

    /// <summary>Renders both charts to PNG for "Include charts in PDF". Safe to call from a background thread.</summary>
    public static IReadOnlyList<byte[]> RenderImages(TestRecord record)
    {
        var images = new List<byte[]>();
        foreach (var build in new Action<Plot, TestRecord?>[] { BuildHistogram, BuildScatter, BuildDiameter, BuildStrengthVsDiameter })
        {
            var plot = new Plot();
            build(plot, record);
            images.Add(plot.GetImageBytes(1000, 500, ImageFormat.Png));
        }
        return images;
    }

    public static void BuildHistogram(Plot plot, TestRecord? record)
    {
        plot.Clear();
        plot.Title("Strength histogram (Strength Graph)");
        plot.XLabel($"Strength ({UnitOf(record)})");
        plot.YLabel("Pellets (%)");
        if (record is null || record.Results.Count == 0) return;
        record = StrengthUnits.InReportUnit(record);

        var p = record.Parameters;
        var strengths = Statistics.UsedPellets(record.Results, p).Select(r => r.Strength).ToList();
        var bins = Statistics.Histogram(strengths, p.HistogramBinWidth, p.HistogramMax);
        double width = Math.Max(1, Math.Round(p.HistogramBinWidth));

        var positions = bins.Select(b => b.Lower + width / 2).ToArray();
        var values = bins.Select(b => b.Percent).ToArray();
        var bars = plot.Add.Bars(positions, values);
        foreach (var bar in bars.Bars)
            bar.Size = width * 0.9;

        plot.Axes.AutoScale();
        plot.Axes.SetLimitsY(0, Math.Max(5, values.Max() * 1.15));
    }

    public static void BuildScatter(Plot plot, TestRecord? record)
    {
        plot.Clear();
        plot.Title("Strength per pellet");
        plot.XLabel("Pellet No");
        plot.YLabel($"Strength ({UnitOf(record)})");
        if (record is null || record.Results.Count == 0) return;
        record = StrengthUnits.InReportUnit(record);

        var xs = record.Results.Select(r => (double)r.Number).ToArray();
        var ys = record.Results.Select(r => r.Strength).ToArray();
        var sc = plot.Add.Scatter(xs, ys);
        sc.LineWidth = 0;
        sc.MarkerSize = 6;

        var stats = Statistics.Compute(record.Results, record.Parameters);
        var mean = plot.Add.HorizontalLine(stats.AverageStrength);
        mean.LineWidth = 1.5f;
        mean.Text = $"Mean {stats.AverageStrength:0.0} {UnitOf(record)}";

        plot.Axes.AutoScale();
        plot.Axes.SetLimitsX(0, Math.Max(record.Header.NumberOfPellets, record.Results.Count) + 1);
    }

    private static string UnitOf(TestRecord? record) => StrengthUnits.Normalize(record?.Header.Unit);

    /// <summary>Initial diameter per pellet with the size range (old "Diameter Graph").</summary>
    public static void BuildDiameter(Plot plot, TestRecord? record)
    {
        plot.Clear();
        plot.Title("Initial diameter per pellet (Diameter Graph)");
        plot.XLabel("Pellet No");
        plot.YLabel("Diameter (mm)");
        if (record is null || record.Results.Count == 0) return;

        var xs = record.Results.Select(r => (double)r.Number).ToArray();
        var ys = record.Results.Select(r => r.Diameter).ToArray();
        var sc = plot.Add.Scatter(xs, ys);
        sc.LineWidth = 0;
        sc.MarkerSize = 6;
        var lo = plot.Add.HorizontalLine(record.Parameters.SizeRangeMin);
        lo.Text = $"{record.Parameters.SizeRangeMin:0.00} mm";
        var hi = plot.Add.HorizontalLine(record.Parameters.SizeRangeMax);
        hi.Text = $"{record.Parameters.SizeRangeMax:0.00} mm";
        plot.Axes.AutoScale();
        plot.Axes.SetLimitsX(0, Math.Max(record.Header.NumberOfPellets, record.Results.Count) + 1);
    }

    /// <summary>Strength against initial diameter: shows whether bigger pellets are stronger.</summary>
    public static void BuildStrengthVsDiameter(Plot plot, TestRecord? record)
    {
        plot.Clear();
        plot.Title("Strength vs initial diameter");
        plot.XLabel("Diameter (mm)");
        plot.YLabel($"Strength ({UnitOf(record)})");
        if (record is null || record.Results.Count == 0) return;
        var shown = StrengthUnits.InReportUnit(record);
        var sc = plot.Add.Scatter(shown.Results.Select(r => r.Diameter).ToArray(), shown.Results.Select(r => r.Strength).ToArray());
        sc.LineWidth = 0;
        sc.MarkerSize = 6;
        plot.Axes.AutoScale();
    }
}
