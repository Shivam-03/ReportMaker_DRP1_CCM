using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using PelletTester.Core.Models;
using PelletTester.Core.Reports;
using PelletTester.Core.Storage;
using Serilog;

namespace PelletTester.Core.Integration;

public enum LimsFormat
{
    Json,
    Csv,
    JsonAndCsv,
}

/// <summary>LIMS connection settings (part of AppSettings).</summary>
public sealed class LimsSettings
{
    public bool Enabled { get; set; }

    /// <summary>Folder the LIMS imports from (local or network share, e.g. \\lims\import\ccm). Empty = no file export.</summary>
    public string ExportFolder { get; set; } = "";

    public LimsFormat Format { get; set; } = LimsFormat.JsonAndCsv;

    /// <summary>Optional HTTP(S) endpoint that accepts the JSON by POST. Empty = not used.</summary>
    public string HttpUrl { get; set; } = "";

    /// <summary>Instrument / method code sent to the LIMS. TODO [TO CONFIRM] with the LIMS team.</summary>
    public string InstrumentId { get; set; } = "CCM-DRP1";
    public string MethodCode { get; set; } = "CCS-PELLET";

    /// <summary>Send completed tests only (aborted tests are kept on the PC).</summary>
    public bool CompletedOnly { get; set; } = true;
}

public sealed record LimsResult(bool Ok, string Message);

/// <summary>
/// Sends a finished test to the LIMS: as files (JSON and/or CSV, written atomically so the LIMS never reads a half file)
/// and/or by HTTP POST. Failed HTTP posts are kept in an outbox folder and re-sent by <see cref="RetryOutboxAsync"/>.
/// </summary>
public sealed class LimsExporter
{
    private static readonly ILogger Logger = Log.ForContext<LimsExporter>();
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public LimsExporter(LimsSettings settings, string outboxFolder)
    {
        Settings = settings;
        OutboxFolder = outboxFolder;
    }

    public LimsSettings Settings { get; }
    public string OutboxFolder { get; }

    /// <summary>LIMS message (one per test). Strengths in daN plus the report unit for display.</summary>
    public string BuildJson(TestRecord r, string fileName)
    {
        var s = Statistics.Compute(r.Results, r.Parameters);
        var used = Statistics.UsedPellets(r.Results, r.Parameters).Select(x => x.Strength).ToList();
        var msg = new
        {
            schema = "pellettester.lims.v1",
            instrumentId = Settings.InstrumentId,
            methodCode = Settings.MethodCode,
            testFile = fileName,
            status = r.Status.ToString(),
            abortReason = r.AbortReason,
            identification = r.Header.Identification,
            sampleId = r.Header.SampleId,
            supplier = r.Header.Client,
            @operator = r.Header.Operator,
            user = r.CreatedBy,
            pelletType = r.Header.PelletType,
            dateOfTest = r.StartTime ?? r.Header.DateOfTest,
            dateOfSample = r.Header.DateOfSample,
            endTime = r.EndTime,
            reportUnit = StrengthUnits.Normalize(r.Header.Unit),
            numberOfPellets = r.Header.NumberOfPellets,
            calibration = r.Calibration,
            statistics = new
            {
                tested = s.TestedCount,
                used = s.UsedCount,
                meanDaN = Math.Round(s.AverageStrength, 2),
                stdDevDaN = Math.Round(s.StandardDeviation, 2),
                minDaN = Math.Round(s.MinimumStrength, 1),
                maxDaN = Math.Round(s.MaximumStrength, 1),
                meanDiameterMm = Math.Round(s.AverageDiameter, 3),
                meanDeformationMm = Math.Round(s.AverageDeformation, 3),
                meanStressMPa = Math.Round(Statistics.AverageStress(r.Results, r.Parameters), 3),
                outsideSizeRange = s.OutsideSizeRangeCount,
                accumulatedFrequency = Statistics.AccumulatedFrequency(used, r.Parameters.AccumulatedFrequencyLimits)
                    .Select(f => new { belowDaN = f.Limit, count = f.Count, percent = Math.Round(f.Percent, 2) }),
            },
            parameters = r.Parameters,
            pellets = r.Results.Select(p => new
            {
                no = p.Number,
                strengthDaN = Math.Round(p.Strength, 2),
                diameterMm = Math.Round(p.Diameter, 3),
                deformationMm = Math.Round(p.Deformation, 3),
                stressMPa = Math.Round(CompressiveStress.Hiramatsu(p.Strength, p.Diameter), 3),
                outsideSizeRange = p.IsOutsideSizeRange(r.Parameters),
            }),
        };
        return JsonSerializer.Serialize(msg, JsonDefaults.Options);
    }

    public async Task<LimsResult> SendAsync(TestRecord record, string ccmPath, CancellationToken ct = default)
    {
        if (!Settings.Enabled) return new LimsResult(true, "LIMS export disabled");
        if (Settings.CompletedOnly && record.Status != TestStatus.Completed)
            return new LimsResult(true, "Aborted test not sent to LIMS");

        var baseName = Path.GetFileNameWithoutExtension(ccmPath);
        var json = BuildJson(record, Path.GetFileName(ccmPath));
        var messages = new List<string>();
        bool ok = true;

        if (!string.IsNullOrWhiteSpace(Settings.ExportFolder))
        {
            try
            {
                Directory.CreateDirectory(Settings.ExportFolder);
                if (Settings.Format is LimsFormat.Json or LimsFormat.JsonAndCsv)
                    WriteAtomic(Path.Combine(Settings.ExportFolder, baseName + ".json"), json);
                if (Settings.Format is LimsFormat.Csv or LimsFormat.JsonAndCsv)
                {
                    var tmp = Path.Combine(Settings.ExportFolder, baseName + ".csv.tmp");
                    TestFileStore.ExportCsv(record, tmp);
                    File.Move(tmp, Path.Combine(Settings.ExportFolder, baseName + ".csv"), overwrite: true);
                }
                messages.Add("files written to " + Settings.ExportFolder);
            }
            catch (Exception ex)
            {
                ok = false;
                messages.Add("file export failed: " + ex.Message);
                Logger.Error(ex, "LIMS file export failed");
            }
        }

        if (!string.IsNullOrWhiteSpace(Settings.HttpUrl))
        {
            var (posted, msg) = await PostAsync(json, ct).ConfigureAwait(false);
            messages.Add(msg);
            if (!posted)
            {
                ok = false;
                Directory.CreateDirectory(OutboxFolder);
                WriteAtomic(Path.Combine(OutboxFolder, baseName + ".json"), json);
                messages.Add("queued in outbox for retry");
            }
        }

        return new LimsResult(ok, string.Join("; ", messages));
    }

    /// <summary>Re-sends messages left in the outbox. Returns the number sent.</summary>
    public async Task<int> RetryOutboxAsync(CancellationToken ct = default)
    {
        if (!Settings.Enabled || string.IsNullOrWhiteSpace(Settings.HttpUrl) || !Directory.Exists(OutboxFolder)) return 0;
        int sent = 0;
        foreach (var file in Directory.GetFiles(OutboxFolder, "*.json"))
        {
            var (ok, _) = await PostAsync(await File.ReadAllTextAsync(file, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
            if (!ok) break; // LIMS still unreachable
            File.Delete(file);
            sent++;
        }
        return sent;
    }

    public int OutboxCount => Directory.Exists(OutboxFolder) ? Directory.GetFiles(OutboxFolder, "*.json").Length : 0;

    private async Task<(bool, string)> PostAsync(string json, CancellationToken ct)
    {
        try
        {
            using var content = new StringContent(json, Encoding.UTF8);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var resp = await Http.PostAsync(Settings.HttpUrl, content, ct).ConfigureAwait(false);
            return resp.IsSuccessStatusCode
                ? (true, $"posted to LIMS ({(int)resp.StatusCode})")
                : (false, $"LIMS answered {(int)resp.StatusCode} {resp.ReasonPhrase}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or UriFormatException)
        {
            Logger.Warning(ex, "LIMS HTTP post failed");
            return (false, "LIMS not reachable: " + ex.Message);
        }
    }

    private static void WriteAtomic(string path, string content)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, content, new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }
}
