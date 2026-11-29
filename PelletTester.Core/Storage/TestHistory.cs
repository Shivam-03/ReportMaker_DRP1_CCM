using System.Text.Json;
using PelletTester.Core.Models;
using PelletTester.Core.Reports;
using Serilog;

namespace PelletTester.Core.Storage;

/// <summary>Summary of one saved test, for the History list, trends and Excel export. Strengths are in daN.</summary>
public sealed record TestSummary
{
    public string Path { get; init; } = "";
    public DateTime FileTime { get; init; }
    public DateTime? StartTime { get; init; }
    public string Identification { get; init; } = "";
    public string SampleId { get; init; } = "";
    public string Client { get; init; } = "";
    public string Operator { get; init; } = "";
    public string PelletType { get; init; } = "";
    public string Unit { get; init; } = "daN";
    public TestStatus Status { get; init; }
    public int NumberOfPellets { get; init; }
    public int Tested { get; init; }
    public double Mean { get; init; }
    public double StdDev { get; init; }
    public double Min { get; init; }
    public double Max { get; init; }
    public double MeanDiameter { get; init; }
    public double MeanStress { get; init; }

    /// <summary>% of pellets below each accumulated-frequency limit, e.g. "&lt;150": 3.0.</summary>
    public Dictionary<string, double> BelowLimits { get; init; } = [];

    public static TestSummary From(TestRecord r, string path, DateTime fileTime)
    {
        var s = Statistics.Compute(r.Results, r.Parameters);
        var used = Statistics.UsedPellets(r.Results, r.Parameters).Select(x => x.Strength).ToList();
        return new TestSummary
        {
            Path = path,
            FileTime = fileTime,
            StartTime = r.StartTime ?? r.Header.DateOfTest,
            Identification = r.Header.Identification,
            SampleId = r.Header.SampleId,
            Client = r.Header.Client,
            Operator = r.Header.Operator,
            PelletType = r.Header.PelletType,
            Unit = StrengthUnits.Normalize(r.Header.Unit),
            Status = r.Status,
            NumberOfPellets = r.Header.NumberOfPellets,
            Tested = r.Results.Count,
            Mean = s.AverageStrength,
            StdDev = s.StandardDeviation,
            Min = s.MinimumStrength,
            Max = s.MaximumStrength,
            MeanDiameter = s.AverageDiameter,
            MeanStress = Statistics.AverageStress(r.Results, r.Parameters),
            BelowLimits = Statistics.AccumulatedFrequency(used, r.Parameters.AccumulatedFrequencyLimits)
                .ToDictionary(f => "<" + f.Limit.ToString(System.Globalization.CultureInfo.InvariantCulture), f => f.Percent),
        };
    }
}

public sealed class HistoryFilter
{
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }

    /// <summary>Free text: matched against identification, sample, client, operator and file name.</summary>
    public string? Text { get; set; }
    public string? Client { get; set; }
    public string? Operator { get; set; }
    public string? PelletType { get; set; }
    public bool IncludeAborted { get; set; } = true;

    public bool Matches(TestSummary s)
    {
        var date = (s.StartTime ?? s.FileTime).Date;
        if (From is { } f && date < f.Date) return false;
        if (To is { } t && date > t.Date) return false;
        if (!IncludeAborted && s.Status != TestStatus.Completed) return false;
        if (!Eq(Client, s.Client) || !Eq(Operator, s.Operator) || !Eq(PelletType, s.PelletType)) return false;
        if (!string.IsNullOrWhiteSpace(Text))
        {
            var hay = string.Join("|", s.Identification, s.SampleId, s.Client, s.Operator, System.IO.Path.GetFileName(s.Path));
            if (hay.IndexOf(Text.Trim(), StringComparison.OrdinalIgnoreCase) < 0) return false;
        }
        return true;
    }

    private static bool Eq(string? filter, string value) =>
        string.IsNullOrWhiteSpace(filter) || string.Equals(filter.Trim(), value, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Index of all saved tests (*.ccm under the Tests folder) with a cache file (_index.json) so the History tab
/// opens quickly even with thousands of tests. Changed / new files are re-read automatically.
/// </summary>
public sealed class TestHistory
{
    public const string IndexFileName = "_index.json";
    private static readonly ILogger Logger = Log.ForContext<TestHistory>();

    public TestHistory(string testsFolder)
    {
        TestsFolder = testsFolder;
    }

    public string TestsFolder { get; }

    public List<TestSummary> Scan(CancellationToken ct = default)
    {
        var indexPath = Path.Combine(TestsFolder, IndexFileName);
        Dictionary<string, TestSummary> cache = [];
        try
        {
            if (File.Exists(indexPath))
                cache = (JsonSerializer.Deserialize<List<TestSummary>>(File.ReadAllText(indexPath), JsonDefaults.Options) ?? [])
                    .GroupBy(s => s.Path, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex)
        {
            Logger.Warning(ex, "History index unreadable - rebuilding");
        }

        var result = new List<TestSummary>();
        bool changed = false;
        if (Directory.Exists(TestsFolder))
        {
            foreach (var file in Directory.EnumerateFiles(TestsFolder, "*" + TestFileStore.Extension, SearchOption.AllDirectories))
            {
                ct.ThrowIfCancellationRequested();
                if (!file.EndsWith(TestFileStore.Extension, StringComparison.OrdinalIgnoreCase)) continue;
                var time = File.GetLastWriteTime(file);
                if (cache.TryGetValue(file, out var cached) && cached.FileTime == time)
                {
                    result.Add(cached);
                    continue;
                }
                try
                {
                    result.Add(TestSummary.From(TestFileStore.Load(file), file, time));
                    changed = true;
                }
                catch (Exception ex)
                {
                    Logger.Warning(ex, "Cannot read test file {File}", file);
                }
            }
        }
        if (changed || result.Count != cache.Count)
        {
            try
            {
                JsonDefaults.WriteAtomic(indexPath, JsonSerializer.Serialize(result, JsonDefaults.Options));
            }
            catch (Exception ex)
            {
                Logger.Warning(ex, "Cannot write history index");
            }
        }
        return result.OrderByDescending(s => s.StartTime ?? s.FileTime).ToList();
    }

    public List<TestSummary> Search(HistoryFilter filter, CancellationToken ct = default) =>
        Scan(ct).Where(filter.Matches).ToList();
}
