using PelletTester.Core.Models;

namespace PelletTester.Core.Reports;

/// <summary>Summary statistics for a test (spec 8.2).</summary>
public sealed record TestStatistics
{
    /// <summary>Number of pellets tested (all results).</summary>
    public int TestedCount { get; init; }

    /// <summary>Number of pellets used for the statistics (= tested unless out-of-range pellets are excluded).</summary>
    public int UsedCount { get; init; }

    public int OutsideSizeRangeCount { get; init; }
    public bool OutOfRangeExcluded { get; init; }

    public double AverageStrength { get; init; }
    public double StandardDeviation { get; init; }
    public double MinimumStrength { get; init; }
    public double MaximumStrength { get; init; }
    public double AverageDiameter { get; init; }
    public double AverageDeformation { get; init; }
}

public sealed record FrequencyEntry(double Limit, int Count, double Percent);

/// <summary>Histogram bin. <see cref="IsOverflow"/> is the last "&gt; max" bin.</summary>
public sealed record HistogramBin(int Lower, int Upper, bool IsOverflow, int Count, double Percent, int BarLength);

/// <summary>Pure calculation functions used by the report and the charts.</summary>
public static class Statistics
{
    public const int MaxBarLength = 50;

    /// <summary>Strength as printed: integer, rounded half away from zero.</summary>
    public static int RoundStrength(double strength) => (int)Math.Round(strength, MidpointRounding.AwayFromZero);

    /// <summary>The pellets used for the statistics (honours <see cref="TestParameters.ExcludeOutOfSizeRange"/>).</summary>
    public static List<PelletResult> UsedPellets(IEnumerable<PelletResult> results, TestParameters p) =>
        p.ExcludeOutOfSizeRange ? results.Where(r => !r.IsOutsideSizeRange(p)).ToList() : results.ToList();

    public static double Mean(IReadOnlyCollection<double> values) => values.Count == 0 ? 0 : values.Sum() / values.Count;

    /// <summary>Sample standard deviation (n - 1). Returns 0 for fewer than 2 values.</summary>
    public static double SampleStandardDeviation(IReadOnlyCollection<double> values)
    {
        if (values.Count < 2) return 0;
        double mean = Mean(values);
        double sumSq = values.Sum(v => (v - mean) * (v - mean));
        return Math.Sqrt(sumSq / (values.Count - 1));
    }

    public static TestStatistics Compute(IReadOnlyCollection<PelletResult> results, TestParameters p)
    {
        var used = UsedPellets(results, p);
        var strengths = used.Select(r => r.Strength).ToList();
        return new TestStatistics
        {
            TestedCount = results.Count,
            UsedCount = used.Count,
            OutsideSizeRangeCount = results.Count(r => r.IsOutsideSizeRange(p)),
            OutOfRangeExcluded = p.ExcludeOutOfSizeRange,
            AverageStrength = Mean(strengths),
            StandardDeviation = SampleStandardDeviation(strengths),
            MinimumStrength = strengths.Count == 0 ? 0 : strengths.Min(),
            MaximumStrength = strengths.Count == 0 ? 0 : strengths.Max(),
            AverageDiameter = Mean(used.Select(r => r.Diameter).ToList()),
            AverageDeformation = Mean(used.Select(r => r.Deformation).ToList()),
        };
    }

    /// <summary>Mean compressive stress (MPa, Hiramatsu) of the pellets used for the statistics. Strengths must be in daN.</summary>
    public static double AverageStress(IReadOnlyCollection<PelletResult> resultsDaN, TestParameters p)
    {
        var used = UsedPellets(resultsDaN, p);
        return used.Count == 0 ? 0 : used.Average(r => CompressiveStress.Hiramatsu(r.Strength, r.Diameter));
    }

    /// <summary>
    /// Accumulated frequency: for each limit L, the count of pellets with (rounded) strength &lt; L and the
    /// percentage count / n x 100. The rounded integer strength is used so the result agrees with the printed values.
    /// </summary>
    public static List<FrequencyEntry> AccumulatedFrequency(IReadOnlyCollection<double> strengths, IEnumerable<double> limits)
    {
        int n = strengths.Count;
        var rounded = strengths.Select(RoundStrength).ToList();
        return limits.Select(limit =>
        {
            int count = rounded.Count(s => s < limit);
            return new FrequencyEntry(limit, count, n == 0 ? 0 : count * 100.0 / n);
        }).ToList();
    }

    /// <summary>
    /// Histogram with bins [0..w-1], [w..2w-1], ... up to <paramref name="max"/>-1, plus a last "&gt; max-1" bin.
    /// Bin k holds rounded strengths with floor(s / w) == k (negative values go to bin 0).
    /// Bar: one '*' per 1 % (rounded), scaled down so the largest bar is at most 50 characters.
    /// </summary>
    public static List<HistogramBin> Histogram(IReadOnlyCollection<double> strengths, double binWidth, double max)
    {
        int width = Math.Max(1, (int)Math.Round(binWidth));
        int binCount = Math.Max(1, (int)Math.Ceiling(max / width));
        int top = binCount * width; // values >= top go to the overflow bin
        var counts = new int[binCount + 1];

        foreach (var s in strengths)
        {
            int v = RoundStrength(s);
            int k = v >= top ? binCount : Math.Max(0, (int)Math.Floor(v / (double)width));
            counts[k]++;
        }

        int n = strengths.Count;
        double[] percents = counts.Select(c => n == 0 ? 0 : c * 100.0 / n).ToArray();
        double maxPercent = percents.Max();
        double scale = maxPercent > MaxBarLength ? MaxBarLength / maxPercent : 1.0;

        var bins = new List<HistogramBin>(binCount + 1);
        for (int k = 0; k <= binCount; k++)
        {
            bool overflow = k == binCount;
            int lower = overflow ? top : k * width;
            int upper = overflow ? int.MaxValue : (k + 1) * width - 1;
            int bar = (int)Math.Round(percents[k] * scale, MidpointRounding.AwayFromZero);
            if (bar > MaxBarLength) bar = MaxBarLength;
            bins.Add(new HistogramBin(lower, upper, overflow, counts[k], percents[k], bar));
        }
        return bins;
    }
}
