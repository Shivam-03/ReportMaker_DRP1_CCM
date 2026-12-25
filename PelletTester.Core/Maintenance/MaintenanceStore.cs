using System.Text.Json;
using PelletTester.Core.Models;
using PelletTester.Core.Storage;

namespace PelletTester.Core.Maintenance;

public enum MaintenanceKind
{
    Calibration,
    Maintenance,
}

/// <summary>A calibration or maintenance item with a due interval (days and/or number of pellets crushed).</summary>
public sealed class MaintenanceItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public MaintenanceKind Kind { get; set; } = MaintenanceKind.Maintenance;
    public string Name { get; set; } = "";

    /// <summary>Interval in days (0 = not time based).</summary>
    public int IntervalDays { get; set; }

    /// <summary>Interval in pellets crushed (0 = not counter based).</summary>
    public long IntervalPellets { get; set; }

    public DateTime? LastDone { get; set; }
    public long PelletsAtLastDone { get; set; }
    public string LastDoneBy { get; set; } = "";
    public string Reference { get; set; } = "";
    public string Notes { get; set; } = "";

    public DateTime? DueDate => IntervalDays > 0 ? (LastDone ?? DateTime.MinValue).AddDays(IntervalDays) : null;
}

public sealed record MaintenanceLogEntry(DateTime Timestamp, string ItemName, string User, string Reference, string Notes);

public enum DueState
{
    Ok,
    DueSoon,
    Overdue,
}

public sealed record DueInfo(MaintenanceItem Item, DueState State, string Text);

/// <summary>
/// Calibration dates and maintenance plan with reminders (%ProgramData%\PelletTester\maintenance.json).
/// The total pellet counter supports counter-based maintenance (e.g. platen inspection every 20 000 pellets).
/// </summary>
public sealed class MaintenanceStore
{
    public const string ForceCalibration = "Force calibration (load cell)";
    public const string DiameterCalibration = "Diameter calibration";

    private readonly object _lock = new();

    public MaintenanceStore(string path)
    {
        Path = path;
        Data = Load(path);
        if (Data.Items.Count == 0)
        {
            Data.Items.AddRange(Defaults());
            Save();
        }
    }

    public string Path { get; }

    /// <summary>Days before the due date when a reminder starts.</summary>
    public int WarnDaysBefore { get; set; } = 14;

    public MaintenanceData Data { get; }

    public long TotalPellets
    {
        get
        {
            lock (_lock) return Data.TotalPellets;
        }
    }

    public static List<MaintenanceItem> Defaults() =>
    [
        new() { Kind = MaintenanceKind.Calibration, Name = ForceCalibration, IntervalDays = 182 }, // 6 months
        new() { Kind = MaintenanceKind.Calibration, Name = DiameterCalibration, IntervalDays = 365 },
        new() { Name = "Hydraulic oil and filter change", IntervalDays = 365 },
        new() { Name = "Check hydraulic oil level and leaks", IntervalDays = 30 },
        new() { Name = "Clean platens and pellet path", IntervalDays = 7 },
        new() { Name = "Inspect platens for wear", IntervalDays = 180, IntervalPellets = 50_000 },
        new() { Name = "Check vibratory feeder and feeding cylinder", IntervalDays = 90 },
        new() { Name = "Verify force with reference load", IntervalDays = 30 },
    ];

    public IReadOnlyList<MaintenanceItem> Items
    {
        get
        {
            lock (_lock) return Data.Items.ToList();
        }
    }

    public DueInfo Evaluate(MaintenanceItem item, DateTime now)
    {
        var states = new List<(DueState, string)>();
        if (item.IntervalDays > 0)
        {
            if (item.LastDone is null)
                states.Add((DueState.Overdue, "never done"));
            else
            {
                var due = item.DueDate!.Value;
                int days = (int)Math.Floor((due.Date - now.Date).TotalDays);
                if (days < 0) states.Add((DueState.Overdue, $"overdue since {due:d}"));
                else if (days <= WarnDaysBefore) states.Add((DueState.DueSoon, $"due on {due:d} ({days} days)"));
                else states.Add((DueState.Ok, $"next {due:d}"));
            }
        }
        if (item.IntervalPellets > 0)
        {
            long left = item.PelletsAtLastDone + item.IntervalPellets - TotalPellets;
            if (left <= 0) states.Add((DueState.Overdue, $"pellet counter exceeded by {-left}"));
            else if (left <= item.IntervalPellets / 10) states.Add((DueState.DueSoon, $"{left} pellets left"));
            else states.Add((DueState.Ok, $"{left} pellets left"));
        }
        if (states.Count == 0) return new DueInfo(item, DueState.Ok, "no interval");
        var worst = states.MaxBy(s => s.Item1);
        return new DueInfo(item, worst.Item1, string.Join("; ", states.Select(s => s.Item2)));
    }

    /// <summary>Items that are due soon or overdue.</summary>
    public List<DueInfo> DueItems(DateTime now) =>
        Items.Select(i => Evaluate(i, now)).Where(d => d.State != DueState.Ok).OrderByDescending(d => d.State).ToList();

    public bool CalibrationExpired(DateTime now) =>
        Items.Where(i => i.Kind == MaintenanceKind.Calibration).Any(i => Evaluate(i, now).State == DueState.Overdue);

    public CalibrationSnapshot Snapshot(DateTime now) => new()
    {
        ForceCalibrated = Items.FirstOrDefault(i => i.Name == ForceCalibration)?.LastDone,
        DiameterCalibrated = Items.FirstOrDefault(i => i.Name == DiameterCalibration)?.LastDone,
        Expired = CalibrationExpired(now),
    };

    public void MarkDone(string itemId, DateTime when, string user, string reference, string notes)
    {
        lock (_lock)
        {
            var item = Data.Items.First(i => i.Id == itemId);
            item.LastDone = when;
            item.PelletsAtLastDone = Data.TotalPellets;
            item.LastDoneBy = user;
            item.Reference = reference;
            item.Notes = notes;
            Data.History.Add(new MaintenanceLogEntry(when, item.Name, user, reference, notes));
            Save();
        }
    }

    public void UpsertItem(MaintenanceItem item)
    {
        lock (_lock)
        {
            int i = Data.Items.FindIndex(x => x.Id == item.Id);
            if (i >= 0) Data.Items[i] = item;
            else Data.Items.Add(item);
            Save();
        }
    }

    public void RemoveItem(string itemId)
    {
        lock (_lock)
        {
            Data.Items.RemoveAll(i => i.Id == itemId);
            Save();
        }
    }

    public void AddPellets(int count)
    {
        if (count <= 0) return;
        lock (_lock)
        {
            Data.TotalPellets += count;
            Save();
        }
    }

    private static MaintenanceData Load(string path)
    {
        if (!File.Exists(path)) return new MaintenanceData();
        return JsonSerializer.Deserialize<MaintenanceData>(File.ReadAllText(path), JsonDefaults.Options) ?? new MaintenanceData();
    }

    private void Save() => JsonDefaults.WriteAtomic(Path, JsonSerializer.Serialize(Data, JsonDefaults.Options));
}

public sealed class MaintenanceData
{
    public long TotalPellets { get; set; }
    public List<MaintenanceItem> Items { get; set; } = [];
    public List<MaintenanceLogEntry> History { get; set; } = [];
}
