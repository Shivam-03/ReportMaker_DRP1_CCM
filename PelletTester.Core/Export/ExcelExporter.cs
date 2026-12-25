using ClosedXML.Excel;
using PelletTester.Core.Models;
using PelletTester.Core.Reports;
using PelletTester.Core.Storage;

namespace PelletTester.Core.Export;

/// <summary>Excel (.xlsx) export of one test and of the history list (ClosedXML, MIT).</summary>
public static class ExcelExporter
{
    /// <summary>Sheets: Report (header + statistics), Pellets, Frequency, Histogram.</summary>
    public static void ExportTest(TestRecord record, string path, string? fileName = null)
    {
        var unit = StrengthUnits.Normalize(record.Header.Unit);
        var shown = StrengthUnits.InReportUnit(record);
        var p = record.Parameters;
        var h = record.Header;
        var s = Statistics.Compute(shown.Results, p);

        using var wb = new XLWorkbook();

        // ---- Report
        var ws = wb.Worksheets.Add("Report");
        int row = 1;
        ws.Cell(row, 1).Value = "IRON ORE PELLETS CRUSHING STRENGTH TEST";
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Cell(row, 1).Style.Font.FontSize = 14;
        row++;
        ws.Cell(row++, 1).Value = record.CompanyName ?? "";
        if (record.IsAborted) ws.Cell(row++, 1).Value = "*** TEST " + record.StatusText + " *** " + record.AbortReason;
        row++;

        void Kv(string key, XLCellValue value, string? format = null)
        {
            ws.Cell(row, 1).Value = key;
            ws.Cell(row, 1).Style.Font.Bold = true;
            ws.Cell(row, 2).Value = value;
            if (format is not null) ws.Cell(row, 2).Style.NumberFormat.Format = format;
            row++;
        }

        Kv("Identification", h.Identification);
        Kv("Sample", h.SampleId);
        Kv("Supplier", h.Client);
        Kv("Date of Test", (h.DateOfTest ?? record.StartTime) is { } dt ? dt : "", "yyyy-mm-dd hh:mm:ss");
        Kv("Date of Sample", h.DateOfSample, "yyyy-mm-dd hh:mm:ss");
        Kv("Operator", h.Operator);
        Kv("User", record.CreatedBy ?? "");
        Kv("Number of Pellets", h.NumberOfPellets);
        Kv("Pellets Type", h.PelletType);
        Kv("Unit", unit);
        Kv("Minimum Value (daN)", p.MinimumValue);
        Kv("Maximum Value (daN)", p.MaximumValue);
        Kv("Delta (daN)", p.Delta);
        Kv("Nabla (ms)", p.Nabla);
        Kv("Test Speed (mm/min)", p.Speed * 60);
        if (record.Calibration is { } cal)
        {
            Kv("Force calibrated", cal.ForceCalibrated is { } f ? f : "", "yyyy-mm-dd");
            Kv("Diameter calibrated", cal.DiameterCalibrated is { } d ? d : "", "yyyy-mm-dd");
            Kv("Calibration expired", cal.Expired ? "YES" : "no");
        }
        Kv("Status", record.StatusText);
        if (fileName is not null) Kv("File", fileName);
        row++;
        ws.Cell(row++, 1).Value = "TEST STATISTICS";
        ws.Cell(row - 1, 1).Style.Font.Bold = true;
        Kv("Number of tested pellets", s.TestedCount);
        Kv("Pellets used in statistics", s.UsedCount);
        Kv("Size Range (mm)", $"{p.SizeRangeMin:0.00} to {p.SizeRangeMax:0.00}");
        Kv($"Crushing Strength mean ({unit})", Math.Round(s.AverageStrength, 1), "0.0");
        Kv($"Standard Deviation ({unit})", Math.Round(s.StandardDeviation, 1), "0.0");
        Kv($"Minimum Value ({unit})", Math.Round(s.MinimumStrength, 1), "0.0");
        Kv($"Maximum Value ({unit})", Math.Round(s.MaximumStrength, 1), "0.0");
        Kv("Average Initial Diameter (mm)", Math.Round(s.AverageDiameter, 2), "0.00");
        Kv("Average Deformation (mm)", Math.Round(s.AverageDeformation, 2), "0.00");
        Kv("Compressive Stress mean (MPa)", Math.Round(Statistics.AverageStress(record.Results, p), 2), "0.00");
        Kv("Pellets outside size range", s.OutsideSizeRangeCount);
        ws.Columns(1, 2).AdjustToContents();

        // ---- Pellets
        var wp = wb.Worksheets.Add("Pellets");
        string[] headers = ["No", $"Strength ({unit})", "Strength (daN)", "Initial Diameter (mm)", "Deformation (mm)", "Compressive Stress (MPa)", "Outside size range"];
        for (int c = 0; c < headers.Length; c++) wp.Cell(1, c + 1).Value = headers[c];
        for (int i = 0; i < record.Results.Count; i++)
        {
            var r = record.Results[i];
            int rr = i + 2;
            wp.Cell(rr, 1).Value = r.Number;
            wp.Cell(rr, 2).Value = Math.Round(shown.Results[i].Strength, 1);
            wp.Cell(rr, 3).Value = Math.Round(r.Strength, 1);
            wp.Cell(rr, 4).Value = Math.Round(r.Diameter, 2);
            wp.Cell(rr, 5).Value = Math.Round(r.Deformation, 2);
            wp.Cell(rr, 6).Value = Math.Round(CompressiveStress.Hiramatsu(r.Strength, r.Diameter), 2);
            wp.Cell(rr, 7).Value = r.IsOutsideSizeRange(p) ? "#" : "";
        }
        if (record.Results.Count > 0)
            wp.Range(1, 1, record.Results.Count + 1, headers.Length).CreateTable("PelletResults");
        wp.Columns().AdjustToContents();
        wp.SheetView.FreezeRows(1);

        // ---- Frequency + histogram
        var strengths = Statistics.UsedPellets(shown.Results, p).Select(x => x.Strength).ToList();
        var wf = wb.Worksheets.Add("Frequency");
        wf.Cell(1, 1).Value = $"Below ({unit})";
        wf.Cell(1, 2).Value = "Count";
        wf.Cell(1, 3).Value = "Percent";
        int fr = 2;
        foreach (var f in Statistics.AccumulatedFrequency(strengths, p.AccumulatedFrequencyLimits))
        {
            wf.Cell(fr, 1).Value = f.Limit;
            wf.Cell(fr, 2).Value = f.Count;
            wf.Cell(fr, 3).Value = Math.Round(f.Percent, 2);
            fr++;
        }
        fr++;
        wf.Cell(fr, 1).Value = $"Histogram bin ({unit})";
        wf.Cell(fr, 2).Value = "Count";
        wf.Cell(fr, 3).Value = "Percent";
        fr++;
        foreach (var b in Statistics.Histogram(strengths, p.HistogramBinWidth, p.HistogramMax))
        {
            wf.Cell(fr, 1).Value = b.IsOverflow ? $"> {b.Lower - 1}" : $"{b.Lower}-{b.Upper}";
            wf.Cell(fr, 2).Value = b.Count;
            wf.Cell(fr, 3).Value = Math.Round(b.Percent, 2);
            fr++;
        }
        wf.Columns().AdjustToContents();

        Save(wb, path);
    }

    /// <summary>History list: one row per test with the main statistics (strengths in daN).</summary>
    public static void ExportHistory(IReadOnlyList<TestSummary> tests, string path)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Tests");
        var limits = tests.SelectMany(t => t.BelowLimits.Keys).Distinct().ToList();
        var headers = new List<string>
        {
            "Date of Test", "Identification", "Sample", "Supplier", "Operator", "Pellets Type", "Status",
            "Pellets", "Tested", "Mean (daN)", "Std Dev (daN)", "Min (daN)", "Max (daN)", "Mean Diameter (mm)", "Mean Stress (MPa)",
        };
        headers.AddRange(limits.Select(l => $"% {l} daN"));
        headers.Add("File");
        for (int c = 0; c < headers.Count; c++) ws.Cell(1, c + 1).Value = headers[c];

        int r = 2;
        foreach (var t in tests)
        {
            int c = 1;
            ws.Cell(r, c).Value = t.StartTime is { } st ? st : t.FileTime;
            ws.Cell(r, c++).Style.NumberFormat.Format = "yyyy-mm-dd hh:mm";
            ws.Cell(r, c++).Value = t.Identification;
            ws.Cell(r, c++).Value = t.SampleId;
            ws.Cell(r, c++).Value = t.Client;
            ws.Cell(r, c++).Value = t.Operator;
            ws.Cell(r, c++).Value = t.PelletType;
            ws.Cell(r, c++).Value = t.Status.ToString();
            ws.Cell(r, c++).Value = t.NumberOfPellets;
            ws.Cell(r, c++).Value = t.Tested;
            ws.Cell(r, c++).Value = Math.Round(t.Mean, 1);
            ws.Cell(r, c++).Value = Math.Round(t.StdDev, 1);
            ws.Cell(r, c++).Value = Math.Round(t.Min, 1);
            ws.Cell(r, c++).Value = Math.Round(t.Max, 1);
            ws.Cell(r, c++).Value = Math.Round(t.MeanDiameter, 2);
            ws.Cell(r, c++).Value = Math.Round(t.MeanStress, 2);
            foreach (var l in limits)
                ws.Cell(r, c++).Value = t.BelowLimits.TryGetValue(l, out var v) ? Math.Round(v, 2) : Blank.Value;
            ws.Cell(r, c).Value = t.Path;
            r++;
        }
        if (tests.Count > 0)
            ws.Range(1, 1, tests.Count + 1, headers.Count).CreateTable("TestHistory");
        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(1);
        Save(wb, path);
    }

    private static void Save(XLWorkbook wb, string path)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        wb.SaveAs(path);
    }
}
