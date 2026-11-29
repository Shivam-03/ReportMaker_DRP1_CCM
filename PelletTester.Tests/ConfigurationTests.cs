using PelletTester.Core.Models;
using PelletTester.Core.Plc;
using PelletTester.Core.Reports;
using PelletTester.Core.Storage;

namespace PelletTester.Tests;

public class ConfigurationTests
{
    [Fact]
    public void FiredStandard_InKgf_GivesOldReportValuesInDaN()
    {
        // Old software: Standards in kgf (100 / 600 / 80 / 500 ms) -> report "98 daN / 588 daN / 78 daN / 500 ms".
        var cfg = new MachineConfiguration();
        var p = cfg.BuildTestParameters("Fired", new TestParameters());

        Assert.Equal(98.0665, p.MinimumValue, 4);
        Assert.Equal(588.399, p.MaximumValue, 3);
        Assert.Equal(78.4532, p.Delta, 4);
        Assert.Equal(500, p.Nabla);
        Assert.Equal(10.00, p.SizeRangeMin);
        Assert.Equal(16.00, p.SizeRangeMax);
        Assert.Equal(700, p.AnalysisTimeMs);
        Assert.Equal("Fired Pellet", p.StandardName);

        var record = TestData.Record();
        record.Parameters = p;
        var text = ReportTextBuilder.Build(record);
        Assert.Contains("Test Parameters           : Minimum Value:   98 daN", text);
        Assert.Contains("                            Maximum Value:  588 daN", text);
        Assert.Contains("                            Delta:           78 daN", text);
        Assert.Contains("Standard                  : Fired Pellet", text);
    }

    [Fact]
    public void ReducedStandard_IsUsedForReducedPellets_AndKeepsReportSettings()
    {
        var cfg = new MachineConfiguration();
        var report = new TestParameters { HistogramBinWidth = 25, AccumulatedFrequencyLimits = [50] };
        var p = cfg.BuildTestParameters("reduced", report);

        Assert.Equal(StrengthUnits.ToDaN(6, "kgf"), p.MinimumValue, 6);
        Assert.Equal(8.00, p.SizeRangeMin);
        Assert.Equal(14.00, p.SizeRangeMax);
        Assert.Equal(1000, p.AnalysisTimeMs);
        Assert.Equal(25, p.HistogramBinWidth);
        Assert.Equal([50.0], p.AccumulatedFrequencyLimits);
        Assert.Equal("Reduced Pellet", p.StandardName);
    }

    [Fact]
    public void Iso4700_SetsSizeAndSpeedLimits()
    {
        var cfg = new MachineConfiguration();
        cfg.Fired.UseIso4700 = true;
        cfg.Fired.ApplyIso4700();
        var p = cfg.BuildTestParameters("Fired", new TestParameters());
        Assert.Equal(12.5, p.SizeRangeMax);
        Assert.Equal(20, p.MaxTestSpeed);
        Assert.Equal("Fired Pellet - ISO 4700:1996", p.StandardName);
        Assert.Empty(cfg.Validate());

        cfg.Reduced.TestSpeed = 50; // above its max 20 mm/min
        Assert.NotEmpty(cfg.Validate());
    }

    [Fact]
    public void StandardsInDaNOrN_AreConverted()
    {
        var cfg = new MachineConfiguration { StandardsUnit = "N" };
        cfg.Fired.MinimumValue = 1000;
        Assert.Equal(100, cfg.BuildTestParameters("Fired", new TestParameters()).MinimumValue, 9);
        Assert.Equal(1.0, StrengthUnits.ToDaN(10, "N"), 9);
    }

    [Theory]
    [InlineData(SubFolderMode.None, "")]
    [InlineData(SubFolderMode.Year, "2026")]
    [InlineData(SubFolderMode.YearAndMonth, "2026/11")]
    [InlineData(SubFolderMode.YearMonthAndDay, "2026/11/29")]
    public void SubFolders_FollowConfiguration(SubFolderMode mode, string expected)
    {
        var f = new DataFolders("/data") { SubFolders = mode };
        var path = Path.GetRelativePath(f.Tests, f.TestsFor(new DateTime(2026, 11, 29))).Replace('\\', '/');
        Assert.Equal(expected == "" ? "." : expected, path);
    }

    [Fact]
    public async Task Setpoints_IncludeAnalysisTimeAndSpeedRange()
    {
        using var sim = new SimulatedPlcService(autoRun: false);
        await sim.ConnectAsync(default);
        var p = new MachineConfiguration().BuildTestParameters("Reduced", new TestParameters());
        await sim.WriteSetpointsAsync(50, p);

        var db10 = await sim.ReadBytesAsync(PlcAddresses.Db10, 0, PlcAddresses.Db10Size, default);
        Assert.Equal(50, S7Codec.GetInt(db10, PlcAddresses.SetPelletsToTest));
        Assert.Equal(1000f, S7Codec.GetReal(db10, PlcAddresses.SetAnalysisTime));
        Assert.Equal(10f, S7Codec.GetReal(db10, PlcAddresses.SetMinTestSpeed));
        Assert.Equal(20f, S7Codec.GetReal(db10, PlcAddresses.SetMaxTestSpeed));
        Assert.Equal(700f, S7Codec.GetReal(db10, PlcAddresses.SetNabla));
        Assert.Equal(0.25f, S7Codec.GetReal(db10, PlcAddresses.SetSpeed));
    }
}
