using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Serilog;

namespace PelletTester.Core.Security;

public sealed record AuditEntry(DateTime Timestamp, string User, string Action, string Details, string Hash);

/// <summary>
/// Append-only audit trail: {DataFolder}\Audit\audit_yyyy-MM.csv. Every line carries a SHA-256 hash chained to the
/// previous line, so a deleted or edited line is detected by <see cref="Verify"/>.
/// </summary>
public sealed class AuditTrail
{
    public const string Header = "Timestamp,User,Action,Details,PrevHash,Hash";
    private static readonly ILogger Logger = Log.ForContext<AuditTrail>();
    private readonly object _lock = new();
    private string? _lastHash;

    public AuditTrail(string folder)
    {
        Folder = folder;
    }

    public string Folder { get; }

    /// <summary>Current user name used when none is given (set at login).</summary>
    public string CurrentUser { get; set; } = "system";

    public string FileFor(DateTime t) => Path.Combine(Folder, $"audit_{t:yyyy-MM}.csv");

    public void Write(string action, string details = "", string? user = null)
    {
        var now = DateTime.Now;
        try
        {
            lock (_lock)
            {
                Directory.CreateDirectory(Folder);
                var file = FileFor(now);
                bool isNew = !File.Exists(file);
                string prev = isNew ? "" : (_lastHash ?? LastHash(file));
                string ts = now.ToString("yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture);
                string body = string.Join(",", ts, Csv(user ?? CurrentUser), Csv(action), Csv(details));
                string hash = ComputeHash(prev, body);
                using (var w = new StreamWriter(file, append: true, new UTF8Encoding(false)))
                {
                    if (isNew) w.WriteLine(Header);
                    w.WriteLine(body + "," + prev + "," + hash);
                }
                _lastHash = hash;
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Cannot write audit trail: {Action} {Details}", action, details);
        }
    }

    /// <summary>Reads entries between two dates (inclusive), newest first, optionally filtered.</summary>
    public List<AuditEntry> Read(DateTime from, DateTime to, string? user = null, string? text = null)
    {
        var result = new List<AuditEntry>();
        lock (_lock)
        {
            for (var month = new DateTime(from.Year, from.Month, 1); month <= to; month = month.AddMonths(1))
            {
                var file = FileFor(month);
                if (!File.Exists(file)) continue;
                foreach (var line in File.ReadLines(file).Skip(1))
                {
                    var f = CsvSplit(line);
                    if (f.Count < 6 || !DateTime.TryParse(f[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out var ts)) continue;
                    if (ts.Date < from.Date || ts.Date > to.Date) continue;
                    if (!string.IsNullOrWhiteSpace(user) && !string.Equals(f[1], user, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.IsNullOrWhiteSpace(text)
                        && f[2].IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0
                        && f[3].IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    result.Add(new AuditEntry(ts, f[1], f[2], f[3], f[5]));
                }
            }
        }
        // Newest first; entries with the same timestamp keep their reverse file order (LINQ sort is stable).
        result.Reverse();
        return result.OrderByDescending(e => e.Timestamp).ToList();
    }

    /// <summary>Checks the hash chain of every audit file. Returns the problems found (empty = intact).</summary>
    public List<string> Verify()
    {
        var problems = new List<string>();
        lock (_lock)
        {
            if (!Directory.Exists(Folder)) return problems;
            foreach (var file in Directory.GetFiles(Folder, "audit_*.csv").OrderBy(f => f))
            {
                string prev = "";
                int lineNo = 1;
                foreach (var line in File.ReadLines(file).Skip(1))
                {
                    lineNo++;
                    int hashComma = line.LastIndexOf(',');
                    int prevComma = hashComma > 0 ? line.LastIndexOf(',', hashComma - 1) : -1;
                    if (prevComma < 0)
                    {
                        problems.Add($"{Path.GetFileName(file)} line {lineNo}: malformed");
                        continue;
                    }
                    string body = line[..prevComma];
                    string storedPrev = line[(prevComma + 1)..hashComma];
                    string storedHash = line[(hashComma + 1)..];
                    if (storedPrev != prev)
                        problems.Add($"{Path.GetFileName(file)} line {lineNo}: chain broken (line removed or inserted before it)");
                    if (ComputeHash(storedPrev, body) != storedHash)
                        problems.Add($"{Path.GetFileName(file)} line {lineNo}: content changed");
                    prev = storedHash;
                }
            }
        }
        return problems;
    }

    private static string LastHash(string file)
    {
        var last = File.ReadLines(file).LastOrDefault();
        if (last is null || last == Header) return "";
        int i = last.LastIndexOf(',');
        return i < 0 ? "" : last[(i + 1)..];
    }

    private static string ComputeHash(string prev, string body) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(prev + "|" + body)));

    private static string Csv(string value)
    {
        value = value.Replace("\r", " ").Replace("\n", " ");
        return value.IndexOfAny([',', '"']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    private static List<string> CsvSplit(string line)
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
