using System.Globalization;
using System.Text;
using PelletTester.Core.Models;

namespace PelletTester.Core.Reports;

public sealed class ReportOptions
{
    public const string DefaultCompanyLine = "Emirates Steel - DRP 1 Lab - CCM Machine";

    /// <summary>Second title line. TODO [TO CONFIRM]: company logo / header text.</summary>
    public string CompanyLine { get; set; } = DefaultCompanyLine;

    /// <summary>File name shown in the footer (without folder).</summary>
    public string? FileName { get; set; }

    /// <summary>"Printed:" time in the footer.</summary>
    public DateTime PrintedAt { get; set; } = DateTime.Now;

    /// <summary>User shown in the footer ("Printed: ... by ...").</summary>
    public string? PrintedBy { get; set; }

    /// <summary>Culture for user-visible dates and numbers (default: Windows regional settings).</summary>
    public CultureInfo Culture { get; set; } = CultureInfo.CurrentCulture;
}

/// <summary>
/// Builds the monospace report text in the layout of the old "Automatic Iron Ore Pellets Compression Tester"
/// (labels, colon column, mean with one decimal). The same string is used for screen, print and PDF.
/// </summary>
public static class ReportTextBuilder
{
    public const int LineWidth = 100;
    public const int Columns = 5;

    private const int LabelWidth = 26;      // "Identification            : "
    private const int ParamLabelWidth = 14; // "Minimum Value:"
    private const int FreqColumnWidth = 10;

    public static string Build(TestRecord record, ReportOptions? options = null)
    {
        options ??= new ReportOptions();
        var c = options.Culture;
        var p = record.Parameters;
        var h = record.Header;
        string unit = StrengthUnits.Normalize(h.Unit);
        var shown = StrengthUnits.InReportUnit(record); // strengths in the report unit
        var sb = new StringBuilder();

        // ---- Title
        string title = "IRON ORE PELLETS CRUSHING STRENGTH TEST";
        if (record.IsAborted)
            title += $"   *** TEST ABORTED — {record.Results.Count} of {h.NumberOfPellets} pellets ***";
        sb.AppendLine(title);
        sb.AppendLine(string.IsNullOrWhiteSpace(record.CompanyName) ? options.CompanyLine : record.CompanyName);
        sb.AppendLine();

        // ---- Test data
        sb.AppendLine("TEST DATA:");
        Field(sb, "Identification", h.Identification);
        Field(sb, "Sample", h.SampleId);
        Field(sb, "Client", h.Client);
        Field(sb, "Date of Test", FormatDate(h.DateOfTest ?? record.StartTime, c));
        Field(sb, "Date of Sample", FormatDate(h.DateOfSample, c));
        Field(sb, "Operator", h.Operator);
        Field(sb, "Number of Pellets", h.NumberOfPellets.ToString(c));
        Field(sb, "Pellets Type", h.PelletType);
        Field(sb, "Unit", unit);
        Field(sb, "Test Parameters", Param("Minimum Value:", p.MinimumValue, "daN", c));
        Field(sb, null, Param("Maximum Value:", p.MaximumValue, "daN", c));
        Field(sb, null, Param("Delta:", p.Delta, "daN", c));
        Field(sb, null, Param("Nabla:", p.Nabla, "ms", c));
        if (!string.IsNullOrWhiteSpace(p.StandardName))
            Field(sb, "Standard", p.StandardName);
        if (!string.IsNullOrWhiteSpace(record.MachineSerialNumber))
            Field(sb, "Machine Serial Number", record.MachineSerialNumber!);
        if (record.Calibration is { } cal)
        {
            Field(sb, "Last Calibration", $"Force {FormatDay(cal.ForceCalibrated, c)}, Diameter {FormatDay(cal.DiameterCalibrated, c)}"
                + (cal.Expired ? "  (EXPIRED)" : ""));
        }
        if (record.IsAborted && !string.IsNullOrWhiteSpace(record.AbortReason))
            Field(sb, "Abort Reason", record.AbortReason!);
        sb.AppendLine();

        // ---- Measured values (filled column-wise)
        sb.AppendLine($"Measured Values: Strength ({unit}), Initial Diameter (mm) and Deformation (mm)");
        sb.AppendLine();
        var results = shown.Results;
        int rows = (results.Count + Columns - 1) / Columns;
        for (int row = 0; row < rows; row++)
        {
            var line = new StringBuilder();
            for (int col = 0; col < Columns; col++)
            {
                int i = col * rows + row;
                if (i >= results.Count) break;
                line.Append(MeasuredEntry(results[i], p, c));
            }
            sb.AppendLine(line.ToString().TrimEnd());
        }
        if (results.Count == 0)
            sb.AppendLine("  (no pellets tested)");
        if (results.Any(r => r.IsOutsideSizeRange(p)))
            sb.AppendLine(string.Format(c, "  # = initial diameter outside size range {0:0.00} mm to {1:0.00} mm{2}",
                p.SizeRangeMin, p.SizeRangeMax, p.ExcludeOutOfSizeRange ? " (excluded from statistics)" : ""));
        sb.AppendLine();

        // ---- Statistics
        var stats = Statistics.Compute(results, p);
        bool any = stats.UsedCount > 0;
        sb.AppendLine("TEST STATISTICS:");
        Field(sb, "Number of tested pellets", stats.TestedCount.ToString(c));
        if (stats.OutOfRangeExcluded)
            Field(sb, "Pellets used in statistics", stats.UsedCount.ToString(c));
        Field(sb, "Size Range", string.Format(c, "{0:0.00} mm to {1:0.00} mm", p.SizeRangeMin, p.SizeRangeMax));
        Field(sb, "Crushing Strength (mean)", any ? stats.AverageStrength.ToString("0.0", c) + " " + unit : "-");
        Field(sb, "Standard Deviation", stats.UsedCount > 1 ? stats.StandardDeviation.ToString("0.0", c) + " " + unit : "-");
        Field(sb, "Test Speed", (p.Speed * 60).ToString("0.0", c) + " mm/min");
        Field(sb, "Minimum Value", any ? Statistics.RoundStrength(stats.MinimumStrength).ToString(c) + " " + unit : "-");
        Field(sb, "Maximum Value", any ? Statistics.RoundStrength(stats.MaximumStrength).ToString(c) + " " + unit : "-");
        Field(sb, "Average Initial Diameter", any ? stats.AverageDiameter.ToString("0.00", c) + " mm" : "-");
        Field(sb, "Average Deformation", any ? stats.AverageDeformation.ToString("0.00", c) + " mm" : "-");
        if (p.ShowCompressiveStress)
            Field(sb, "Compressive Stress (mean)", any
                ? Statistics.AverageStress(record.Results, p).ToString("0.00", c) + " " + CompressiveStress.Unit + "  (2.8 F / (pi d^2))"
                : "-");
        Field(sb, "Pellets outside size range", stats.OutsideSizeRangeCount.ToString(c)
            + (stats.OutOfRangeExcluded && stats.OutsideSizeRangeCount > 0 ? " (excluded from statistics)" : ""));
        sb.AppendLine();

        var strengths = Statistics.UsedPellets(results, p).Select(r => r.Strength).ToList();

        // ---- Accumulated frequency
        sb.AppendLine($"ACCUMULATED FREQUENCY ({unit}):");
        var freq = Statistics.AccumulatedFrequency(strengths, p.AccumulatedFrequencyLimits);
        sb.AppendLine(FreqRow(freq.Select(f => "< " + f.Limit.ToString("0.##", c))));
        sb.AppendLine(FreqRow(freq.Select(f => f.Count.ToString(c))));
        sb.AppendLine(FreqRow(freq.Select(f => "(" + f.Percent.ToString("0.00", c).PadLeft(5) + "%)")));
        sb.AppendLine();

        // ---- Histogram
        sb.AppendLine($"HISTOGRAM ({unit}):");
        var bins = Statistics.Histogram(strengths, p.HistogramBinWidth, p.HistogramMax);
        int lastUpper = bins.Where(b => !b.IsOverflow).Max(b => b.Upper);
        int lowWidth = Math.Max(3, (bins[^1].Lower - 1).ToString(c).Length);
        int highWidth = lowWidth + 1;
        foreach (var bin in bins)
        {
            string range = bin.IsOverflow
                ? ("> " + lastUpper.ToString(c)).PadLeft(lowWidth + 1 + highWidth)
                : bin.Lower.ToString(c).PadLeft(lowWidth) + "-" + bin.Upper.ToString(c).PadLeft(highWidth);
            string line = "  " + range
                + bin.Count.ToString(c).PadLeft(6)
                + "  (" + bin.Percent.ToString("0.00", c).PadLeft(6) + "%)";
            if (bin.BarLength > 0)
                line += "  " + new string('*', bin.BarLength);
            sb.AppendLine(line);
        }
        sb.AppendLine();

        // ---- Footer
        sb.AppendLine(new string('-', LineWidth));
        string left = "File: " + (options.FileName ?? "(not saved)");
        string right = "Printed: " + options.PrintedAt.ToString("G", c)
            + (string.IsNullOrWhiteSpace(options.PrintedBy) ? "" : " by " + options.PrintedBy);
        if (left.Length + right.Length + 2 > LineWidth)
        {
            sb.AppendLine(left);
            sb.AppendLine(right.PadLeft(LineWidth));
        }
        else
        {
            sb.AppendLine(left + new string(' ', LineWidth - left.Length - right.Length) + right);
        }
        if (!string.IsNullOrWhiteSpace(record.CreatedBy))
            sb.AppendLine("Test run by user: " + record.CreatedBy);

        return sb.ToString();
    }

    /// <summary>One "Measured values" entry, 19 chars: "  330 (11.49 0.56) " - the last char is '#' when out of size range.</summary>
    internal static string MeasuredEntry(PelletResult r, TestParameters p, CultureInfo c) =>
        Statistics.RoundStrength(r.Strength).ToString(c).PadLeft(5)
        + " (" + r.Diameter.ToString("0.00", c).PadLeft(5)
        + " " + r.Deformation.ToString("0.00", c).PadLeft(4) + ")"
        + (r.IsOutsideSizeRange(p) ? "#" : " ");

    private static void Field(StringBuilder sb, string? label, string value) =>
        sb.AppendLine(label is null
            ? new string(' ', LabelWidth + 2) + value
            : label.PadRight(LabelWidth) + ": " + value);

    private static string Param(string label, double value, string unit, CultureInfo c) =>
        label.PadRight(ParamLabelWidth) + Math.Round(value, MidpointRounding.AwayFromZero).ToString("0", c).PadLeft(5) + " " + unit;

    private static string FreqRow(IEnumerable<string> cells) =>
        string.Join("  ", cells.Select(x => x.PadLeft(FreqColumnWidth)));

    private static string FormatDate(DateTime? dt, CultureInfo c) => dt?.ToString("G", c) ?? "";

    private static string FormatDay(DateTime? dt, CultureInfo c) => dt?.ToString("d", c) ?? "-";
}
