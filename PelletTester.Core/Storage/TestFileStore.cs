using System.Globalization;
using System.Text;
using System.Text.Json;
using PelletTester.Core.Models;

namespace PelletTester.Core.Storage;

/// <summary>Saves / opens .ccm test files (JSON), crash-recovery file and CSV export (spec 7.3).</summary>
public sealed class TestFileStore
{
    public const string Extension = ".ccm";
    public const string InProgressFileName = "_inprogress.ccm.json";

    public TestFileStore(DataFolders folders)
    {
        Folders = folders;
    }

    public DataFolders Folders { get; }

    /// <summary>Auto-save file used while a test is running (crash recovery).</summary>
    public string InProgressPath => Path.Combine(Folders.Tests, InProgressFileName);

    /// <summary>yyyy_MM_dd_HH_mm_{Identification}_{SampleId}_{Client}.ccm (invalid characters replaced).</summary>
    public static string BuildFileName(TestRecord record)
    {
        var dt = record.StartTime ?? record.Header.DateOfTest ?? DateTime.Now;
        var name = string.Join("_",
            dt.ToString("yyyy_MM_dd_HH_mm", CultureInfo.InvariantCulture),
            record.Header.Identification.Trim(),
            record.Header.SampleId.Trim(),
            record.Header.Client.Trim());
        return Sanitize(name) + Extension;
    }

    public static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['\\', '/', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var sb = new StringBuilder(name.Length);
        foreach (var ch in name)
            sb.Append(invalid.Contains(ch) || char.IsControl(ch) ? '-' : ch);
        var result = sb.ToString().Trim().TrimEnd('.');
        return result.Length > 150 ? result[..150] : result;
    }

    /// <summary>Default path for a record: Tests\yyyy\MM\name.ccm. A " (2)" suffix is added if the file already exists.</summary>
    public string DefaultPathFor(TestRecord record, bool unique = true)
    {
        var dt = record.StartTime ?? DateTime.Now;
        var folder = Folders.TestsFor(dt);
        var path = Path.Combine(folder, BuildFileName(record));
        if (!unique) return path;
        var baseName = Path.GetFileNameWithoutExtension(path);
        for (int i = 2; File.Exists(path); i++)
            path = Path.Combine(folder, $"{baseName} ({i}){Extension}");
        return path;
    }

    /// <summary>PDF copy path: Reports\yyyy\MM\name.pdf.</summary>
    public string PdfPathFor(TestRecord record, string ccmPath)
    {
        var dt = record.StartTime ?? DateTime.Now;
        return Path.Combine(Folders.ReportsFor(dt), Path.GetFileNameWithoutExtension(ccmPath) + ".pdf");
    }

    public static string Serialize(TestRecord record) => JsonSerializer.Serialize(record, JsonDefaults.Options);

    public static TestRecord Deserialize(string json) =>
        JsonSerializer.Deserialize<TestRecord>(json, JsonDefaults.Options)
        ?? throw new InvalidDataException("The file does not contain a test record.");

    public void Save(TestRecord record, string path) => JsonDefaults.WriteAtomic(path, Serialize(record));

    public static TestRecord Load(string path) => Deserialize(File.ReadAllText(path));

    public void SaveInProgress(TestRecord record) => Save(record, InProgressPath);

    public bool HasInProgress => File.Exists(InProgressPath);

    public TestRecord? LoadInProgress() => HasInProgress ? Load(InProgressPath) : null;

    public void DeleteInProgress()
    {
        if (File.Exists(InProgressPath)) File.Delete(InProgressPath);
    }

    /// <summary>CSV export: a header block, then one row per pellet (No, Strength_daN, Diameter_mm, Deformation_mm).</summary>
    public static void ExportCsv(TestRecord record, string path)
    {
        var inv = CultureInfo.InvariantCulture;
        var h = record.Header;
        var sb = new StringBuilder();
        void Kv(string key, string? value) => sb.Append(key).Append(',').AppendLine(Csv(value ?? ""));

        Kv("Identification", h.Identification);
        Kv("Sample", h.SampleId);
        Kv("Supplier", h.Client);
        Kv("Date of Test", (h.DateOfTest ?? record.StartTime)?.ToString("s", inv));
        Kv("Date of Sample", h.DateOfSample.ToString("s", inv));
        Kv("Operator", h.Operator);
        Kv("Number of Pellets", h.NumberOfPellets.ToString(inv));
        Kv("Pellets Type", h.PelletType);
        Kv("Unit", h.Unit);
        Kv("Status", record.StatusText);
        Kv("Minimum Value", record.Parameters.MinimumValue.ToString(inv));
        Kv("Maximum Value", record.Parameters.MaximumValue.ToString(inv));
        Kv("Delta", record.Parameters.Delta.ToString(inv));
        Kv("Nabla", record.Parameters.Nabla.ToString(inv));
        sb.AppendLine();
        sb.AppendLine("No,Strength_daN,Diameter_mm,Deformation_mm");
        foreach (var r in record.Results)
        {
            sb.Append(r.Number.ToString(inv)).Append(',')
              .Append(r.Strength.ToString("0.0", inv)).Append(',')
              .Append(r.Diameter.ToString("0.00", inv)).Append(',')
              .AppendLine(r.Deformation.ToString("0.00", inv));
        }

        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    private static string Csv(string value) =>
        value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
}
