using System.Globalization;
using System.Text;
using PelletTester.Core.Models;
using Serilog;

namespace PelletTester.Core.Alarms;

public sealed record AlarmLogEntry(DateTime Timestamp, string Event, string Code, int Bit, AlarmSeverity Severity, string Text);

/// <summary>Daily CSV alarm log: {DataFolder}\Alarms\alarms_yyyy-MM-dd.csv.</summary>
public sealed class AlarmLog
{
    public const string Header = "Timestamp,Event,Code,Bit,Severity,Text";
    public const string Raised = "RAISED";
    public const string Cleared = "CLEARED";
    public const string Acknowledged = "ACKNOWLEDGED";

    private static readonly ILogger Logger = Log.ForContext<AlarmLog>();
    private readonly object _lock = new();

    public AlarmLog(string folder)
    {
        Folder = folder;
    }

    public string Folder { get; }

    public string FileFor(DateTime day) => Path.Combine(Folder, $"alarms_{day:yyyy-MM-dd}.csv");

    public void Append(string evt, AlarmDefinition def, DateTime timestamp)
    {
        var line = string.Join(",",
            timestamp.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture),
            evt,
            Csv(def.Code),
            def.Bit.ToString(CultureInfo.InvariantCulture),
            def.Severity.ToString(),
            Csv(def.Text));
        try
        {
            lock (_lock)
            {
                Directory.CreateDirectory(Folder);
                var file = FileFor(timestamp);
                bool isNew = !File.Exists(file);
                using var w = new StreamWriter(file, append: true, new UTF8Encoding(false));
                if (isNew) w.WriteLine(Header);
                w.WriteLine(line);
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Cannot write alarm log");
        }
    }

    /// <summary>Reads the history between two dates (inclusive), newest first.</summary>
    public List<AlarmLogEntry> Read(DateTime fromDay, DateTime toDay)
    {
        var result = new List<AlarmLogEntry>();
        lock (_lock)
        {
            for (var day = fromDay.Date; day <= toDay.Date; day = day.AddDays(1))
            {
                var file = FileFor(day);
                if (!File.Exists(file)) continue;
                foreach (var line in File.ReadLines(file).Skip(1))
                {
                    var entry = Parse(line);
                    if (entry is not null) result.Add(entry);
                }
            }
        }
        result.Sort((a, b) => b.Timestamp.CompareTo(a.Timestamp));
        return result;
    }

    internal static AlarmLogEntry? Parse(string line)
    {
        var f = SplitCsv(line);
        if (f.Count < 6) return null;
        if (!DateTime.TryParse(f[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out var ts)) return null;
        int.TryParse(f[3], CultureInfo.InvariantCulture, out var bit);
        Enum.TryParse<AlarmSeverity>(f[4], out var sev);
        return new AlarmLogEntry(ts, f[1], f[2], bit, sev, f[5]);
    }

    private static string Csv(string value) =>
        value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;

    private static List<string> SplitCsv(string line)
    {
        var fields = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char ch = line[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else if (ch == '"') quoted = false;
                else sb.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == ',') { fields.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        fields.Add(sb.ToString());
        return fields;
    }
}
