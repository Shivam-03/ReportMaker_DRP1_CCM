using System.Globalization;
using PelletTester.Core.Models;
using PelletTester.Core.Reports;
using PelletTester.Core.Storage;

namespace PelletTester.Tests;

public class ReportTextBuilderTests
{
    // en-US with fixed patterns: newer ICU versions put a narrow no-break space before "PM" (Windows NLS does not).
    private static readonly CultureInfo EnUs = CreateEnUs();

    private static CultureInfo CreateEnUs()
    {
        var c = (CultureInfo)CultureInfo.GetCultureInfo("en-US").Clone();
        c.DateTimeFormat.ShortDatePattern = "M/d/yyyy";
        c.DateTimeFormat.LongTimePattern = "h:mm:ss tt";
        return c;
    }

    private static string[] BuildLines(TestRecord record) =>
        ReportPageLayout.SplitLines(ReportTextBuilder.Build(record, new ReportOptions
        {
            Culture = EnUs,
            FileName = "2021_11_24_12_23_BSC #27 FINAL SAMPLE_IOP_ESI.ccm",
            PrintedAt = new DateTime(2026, 9, 25, 9, 50, 10),
        }));

    private static int Index(string[] lines, string text)
    {
        int i = Array.IndexOf(lines, text);
        Assert.True(i >= 0, "Line not found: " + text);
        return i;
    }

    [Fact]
    public void Header_MatchesOldSoftwareLayout()
    {
        var lines = BuildLines(TestData.Record());

        Assert.Equal("IRON ORE PELLETS CRUSHING STRENGTH TEST", lines[0]);
        Assert.Equal("Emirates Steel - DRP 1 Lab - CCM Machine", lines[1]);
        Assert.Contains("TEST DATA:", lines);
        Assert.Contains("Identification            : BSC #27 FINAL SAMPLE", lines);
        Assert.Contains("Sample                    : IOP", lines);
        Assert.Contains("Supplier                  : ESI", lines);
        Assert.Contains("Date of Test              : 11/24/2021 12:23:13 PM", lines);
        Assert.Contains("Date of Sample            : 11/24/2021 12:22:40 PM", lines);
        Assert.Contains("Operator                  : AAF", lines);
        Assert.Contains("Number of Pellets         : 100", lines);
        Assert.Contains("Pellets Type              : Fired", lines);
        Assert.Contains("Unit                      : daN", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Test Parameters")); // moved to TEST STATISTICS
    }

    [Fact]
    public void MeasuredValues_AreFilledColumnWise_20RowsBy5Columns()
    {
        var lines = BuildLines(TestData.Record());
        int start = Index(lines, "Measured Values: Strength (daN), Initial Diameter (mm) and Deformation (mm)") + 1;
        Assert.Equal("", lines[start]);

        // Row 1 = pellets 1, 21, 41, 61, 81
        Assert.Equal("  330 (12.48 0.41)   333 (11.79 0.72)   369 (11.45 0.28)   285 (11.18 0.57)   454 (10.96 0.51)", lines[start + 1]);
        // Row 11 = pellets 11 (diameter 9.95 -> '#'), 31, 51, 71, 91
        Assert.StartsWith("  398 ( 9.95 0.29)#", lines[start + 11]);
        // Row 12: pellet 12 has diameter 12.51 -> '#'
        Assert.StartsWith("  270 (12.51 0.82)#", lines[start + 12]);
        // 20 rows, then the legend line for '#'
        Assert.StartsWith("  #", lines[start + 21]);
        Assert.Equal("", lines[start + 22]);
    }

    [Fact]
    public void Statistics_Section()
    {
        var lines = BuildLines(TestData.Record());
        Assert.Contains("TEST STATISTICS:", lines);
        Assert.Contains("Number of tested pellets  : 100", lines);
        Assert.Contains("Size Range                : 10.00 mm to 12.50 mm", lines);
        Assert.Contains("Crushing Strength (mean)  : 323.8 daN", lines);
        Assert.Contains("Standard Deviation        : 110.9 daN", lines);
        Assert.Contains("Test Speed                : 15.0 mm/min", lines);
        // No PLC values in this record: calculated from the pellets
        Assert.Contains("Minimum Value             : 20 daN", lines);
        Assert.Contains("Maximum Value             : 1000 daN", lines);
        Assert.Contains("Delta                     : 980 daN  (maximum - minimum)", lines);
        Assert.Contains("Nabla                     : 324 daN  (average)", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Average Initial Diameter") || l.StartsWith("Average Deformation")
            || l.StartsWith("Compressive Stress") || l.StartsWith("Pellets outside size range"));
    }

    [Fact]
    public void TestParameters_FromPlc_WhenReceived()
    {
        var record = TestData.Record();
        record.PlcValues = new PlcTestValues { MinimumValue = 98, MaximumValue = 588, Delta = 78, NablaMs = 500 };
        record.IgnoredPellets = 3;
        var lines = BuildLines(record);
        // Minimum / Maximum always from the valid pellets, never the PLC thresholds
        Assert.Contains("Minimum Value             : 20 daN", lines);
        Assert.Contains("Maximum Value             : 1000 daN", lines);
        Assert.Contains("Delta                     : 78 daN  (PLC)", lines);
        Assert.Contains("Nabla                     : 500 ms  (PLC)", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Lowest / Highest"));
        Assert.Contains("Pellets excluded          : 3 (breaking point below 50 or above 700 daN, not counted)", lines);
    }

    [Fact]
    public void AccumulatedFrequency_Section()
    {
        var lines = BuildLines(TestData.Record());
        int i = Index(lines, "ACCUMULATED FREQUENCY (daN):");
        Assert.Equal("      < 20        < 78       < 100       < 150       < 250", lines[i + 1]);
        Assert.Equal("         0           2           3           3          17", lines[i + 2]);
        Assert.Equal("  ( 0.00%)    ( 2.00%)    ( 3.00%)    ( 3.00%)    (17.00%)", lines[i + 3]);
    }

    [Fact]
    public void Histogram_Section()
    {
        var lines = BuildLines(TestData.Record());
        int i = Index(lines, "HISTOGRAM (daN):");
        Assert.Equal("    0-  49     2  (  2.00%)  **", lines[i + 1]);
        Assert.Equal("   50-  99     1  (  1.00%)  *", lines[i + 2]);
        Assert.Equal("  100- 149     0  (  0.00%)", lines[i + 3]);
        Assert.Equal("  150- 199     3  (  3.00%)  ***", lines[i + 4]);
        Assert.Equal("  300- 349    24  ( 24.00%)  ************************", lines[i + 7]);
        Assert.Equal("  950- 999     0  (  0.00%)", lines[i + 20]);
        Assert.Equal("     > 999     1  (  1.00%)  *", lines[i + 21]);
    }

    [Fact]
    public void Footer_AndLineWidth()
    {
        var lines = BuildLines(TestData.Record());
        Assert.Equal(new string('-', 100), lines[^2]);
        Assert.StartsWith("File: 2021_11_24_12_23_BSC #27 FINAL SAMPLE_IOP_ESI.ccm", lines[^1]);
        Assert.EndsWith("Printed: 9/25/2026 9:50:10 AM", lines[^1]);
        Assert.All(lines, l => Assert.True(l.Length <= ReportTextBuilder.LineWidth, $"Line too long ({l.Length}): {l}"));
    }

    [Fact]
    public void Unit_Kgf_ConvertsStrengths()
    {
        var record = TestData.Record();
        record.Header.Unit = "kgf";
        var lines = BuildLines(record);
        Assert.Contains("Unit                      : kgf", lines);
        Assert.Contains("Measured Values: Strength (kgf), Initial Diameter (mm) and Deformation (mm)", lines);
        // 330 daN = 336.5 kgf -> 337 ; mean 323.758 daN = 330.1 kgf
        int start = Index(lines, "Measured Values: Strength (kgf), Initial Diameter (mm) and Deformation (mm)");
        Assert.StartsWith("  337 (12.48 0.41)", lines[start + 2]);
        Assert.Contains("Crushing Strength (mean)  : 330.1 kgf", lines);
        Assert.Contains("Minimum Value             : 20 kgf", lines);
    }

    [Theory]
    [InlineData("daN", 100, 100)]
    [InlineData("N", 100, 1000)]
    [InlineData("kgf", 98.0665, 100)]
    public void StrengthUnits_Convert(string unit, double daN, double expected) =>
        Assert.Equal(expected, StrengthUnits.FromDaN(daN, unit), 6);

    [Fact]
    public void CompressiveStress_Hiramatsu()
    {
        // F = 300 daN = 3000 N, d = 12 mm: 2.8 * 3000 / (pi * 144) = 18.568 MPa
        Assert.Equal(18.568, CompressiveStress.Hiramatsu(300, 12), 3);
        Assert.Equal(0, CompressiveStress.Hiramatsu(300, 0));
    }

    [Fact]
    public void AbortedTest_IsMarkedInTitle_AndUsesTestedPelletsOnly()
    {
        var record = TestData.Record(37);
        record.AbortReason = "Stopped by operator";
        var lines = BuildLines(record);

        Assert.Equal("IRON ORE PELLETS CRUSHING STRENGTH TEST   *** TEST ABORTED — 37 of 100 pellets ***", lines[0]);
        Assert.Contains("Abort Reason              : Stopped by operator", lines);
        Assert.Contains("Number of tested pellets  : 37", lines);

        // 37 pellets -> 8 rows; last row has 4 entries (pellets 8, 16, 24, 32)
        int start = Index(lines, "Measured Values: Strength (daN), Initial Diameter (mm) and Deformation (mm)") + 1;
        Assert.Equal(4, lines[start + 8].Split('(').Length - 1);
    }

    [Fact]
    public void EmptyAbortedTest_StillProducesReport()
    {
        var record = TestData.Record(0);
        var text = ReportTextBuilder.Build(record, new ReportOptions { Culture = EnUs });
        Assert.Contains("*** TEST ABORTED — 0 of 100 pellets ***", text);
        Assert.Contains("(no pellets tested)", text);
    }

    [Fact]
    public void SavedTest_ReopensWithIdenticalReport()
    {
        var record = TestData.Record();
        var options = new ReportOptions { Culture = EnUs, FileName = "x.ccm", PrintedAt = new DateTime(2026, 1, 1) };
        var json = TestFileStore.Serialize(record);
        var reopened = TestFileStore.Deserialize(json);
        Assert.Equal(ReportTextBuilder.Build(record, options), ReportTextBuilder.Build(reopened, options));
    }

    [Fact]
    public void FileName_FollowsOldSoftwarePattern()
    {
        var record = TestData.Record();
        Assert.Equal("2021_11_24_12_23_BSC #27 FINAL SAMPLE_IOP_ESI.ccm", TestFileStore.BuildFileName(record));
        record.Header.Client = "A/B:C";
        Assert.Equal("2021_11_24_12_23_BSC #27 FINAL SAMPLE_IOP_A-B-C.ccm", TestFileStore.BuildFileName(record));
    }

    [Fact]
    public void Pagination_FitsA4AndSplitsLongReports()
    {
        var text = ReportTextBuilder.Build(TestData.Record(), new ReportOptions { Culture = EnUs });
        var layout = ReportPageLayout.Create(text);
        Assert.True(layout.FontSize <= 9);
        int widest = ReportPageLayout.SplitLines(text).Max(l => l.Length);
        Assert.True(widest * layout.FontSize * ReportPageLayout.CharWidthEm <= ReportPageLayout.ContentWidthPt);
        Assert.Equal(ReportPageLayout.SplitLines(text).Length, layout.Pages.Sum(p => p.Count));
        Assert.True(layout.Pages.Count >= 2);
    }

    [Fact]
    public void PdfExport_CreatesFile()
    {
        var dir = Directory.CreateTempSubdirectory("pt-pdf-");
        try
        {
            var path = Path.Combine(dir.FullName, "report.pdf");
            ReportPdfExporter.Export(ReportTextBuilder.Build(TestData.Record()), path, "test");
            var bytes = File.ReadAllBytes(path);
            Assert.True(bytes.Length > 1000);
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        }
        finally
        {
            dir.Delete(true);
        }
    }
}
