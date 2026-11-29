using PelletTester.Core.Models;
using PelletTester.Core.Reports;

namespace PelletTester.Tests;

public class StatisticsTests
{
    private static List<double> Strengths => TestData.Strength.ToList();

    [Theory]
    [InlineData(77.5, 78)]
    [InlineData(149.5, 150)]
    [InlineData(149.49, 149)]
    [InlineData(19.6, 20)]
    [InlineData(-2.5, -3)]
    [InlineData(330.0, 330)]
    public void RoundStrength_RoundsHalfAwayFromZero(double value, int expected) =>
        Assert.Equal(expected, Statistics.RoundStrength(value));

    [Fact]
    public void Compute_MatchesKnownDataset()
    {
        var s = Statistics.Compute(TestData.Pellets(), new TestParameters { SizeRangeMax = 12.5 });

        Assert.Equal(100, s.TestedCount);
        Assert.Equal(100, s.UsedCount);
        Assert.Equal(323.758, s.AverageStrength, 9);
        Assert.Equal(110.94678602507118, s.StandardDeviation, 9);
        Assert.Equal(19.6, s.MinimumStrength, 9);
        Assert.Equal(999.6, s.MaximumStrength, 9);
        Assert.Equal(11.3241, s.AverageDiameter, 9);
        Assert.Equal(0.6028, s.AverageDeformation, 9);
        Assert.Equal(2, s.OutsideSizeRangeCount);
    }

    [Fact]
    public void Compute_ExcludeOutOfSizeRange_UsesOnlyInRangePellets()
    {
        var s = Statistics.Compute(TestData.Pellets(), new TestParameters { SizeRangeMax = 12.5, ExcludeOutOfSizeRange = true });

        Assert.Equal(100, s.TestedCount);
        Assert.Equal(98, s.UsedCount);
        Assert.Equal(2, s.OutsideSizeRangeCount);
        Assert.Equal(323.5448979591837, s.AverageStrength, 9);
        Assert.Equal(111.69472121320997, s.StandardDeviation, 9);
    }

    [Fact]
    public void SampleStandardDeviation_UsesNMinusOne()
    {
        Assert.Equal(Math.Sqrt(2.5), Statistics.SampleStandardDeviation([1, 2, 3, 4, 5]), 12);
        Assert.Equal(0, Statistics.SampleStandardDeviation([42]));
        Assert.Equal(0, Statistics.SampleStandardDeviation([]));
    }

    [Fact]
    public void AccumulatedFrequency_MatchesKnownDataset()
    {
        var f = Statistics.AccumulatedFrequency(Strengths, [20, 78, 100, 150, 250]);

        Assert.Equal([0, 2, 3, 3, 17], f.Select(x => x.Count));
        Assert.Equal([0.0, 2.0, 3.0, 3.0, 17.0], f.Select(x => x.Percent));
        Assert.Equal([20.0, 78, 100, 150, 250], f.Select(x => x.Limit));
    }

    [Fact]
    public void AccumulatedFrequency_IsStrictlyLessThan()
    {
        var f = Statistics.AccumulatedFrequency([99.4, 99.5, 100, 150], [100]);
        Assert.Equal(1, f[0].Count); // 99.4 -> 99 counts; 99.5 -> 100 does not
        Assert.Equal(25.0, f[0].Percent);
    }

    [Fact]
    public void Histogram_MatchesKnownDataset()
    {
        var bins = Statistics.Histogram(Strengths, 50, 1000);

        Assert.Equal(21, bins.Count);
        int[] expected = [2, 1, 0, 3, 11, 23, 24, 19, 11, 5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1];
        Assert.Equal(expected, bins.Select(b => b.Count));
        Assert.Equal(expected, bins.Select(b => b.BarLength)); // n = 100: one '*' per 1 %
        Assert.Equal(100, bins.Sum(b => b.Count));

        Assert.Equal((0, 49), (bins[0].Lower, bins[0].Upper));
        Assert.Equal((950, 999), (bins[19].Lower, bins[19].Upper));
        Assert.True(bins[20].IsOverflow);
        Assert.Equal(1000, bins[20].Lower);
    }

    [Fact]
    public void Histogram_ScalesBarsToMax50Characters()
    {
        // 3 pellets: 66.67 % in one bin -> scaled down to 50 characters, the 33.33 % bin to 25.
        var bins = Statistics.Histogram([310, 320, 120], 50, 1000);
        Assert.Equal(50, bins[6].BarLength);
        Assert.Equal(25, bins[2].BarLength);
        Assert.Equal(66.67, Math.Round(bins[6].Percent, 2));
    }

    [Fact]
    public void Histogram_NoBarScalingWhenLargestBinIsAtMost50Percent()
    {
        var bins = Statistics.Histogram([10, 60, 110, 160], 50, 1000);
        Assert.All(bins.Take(4), b => Assert.Equal(25, b.BarLength));
    }

    [Fact]
    public void Compute_EmptyResults_DoesNotThrow()
    {
        var s = Statistics.Compute([], new TestParameters());
        Assert.Equal(0, s.TestedCount);
        Assert.Equal(0, s.AverageStrength);
        Assert.All(Statistics.Histogram([], 50, 1000), b => Assert.Equal(0, b.BarLength));
    }
}
