using PelletTester.Core.Models;
using Serilog;

namespace PelletTester.Core.Alarms;

/// <summary>
/// Detects alarm bit edges (spec 5.3): 0->1 raises an alarm, 1->0 clears it. Every change is written to the
/// <see cref="AlarmLog"/>. Thread-safe; events are raised on the caller's thread (the poller).
/// </summary>
public sealed class AlarmManager
{
    private static readonly ILogger Logger = Serilog.Log.ForContext<AlarmManager>();

    private readonly object _lock = new();
    private readonly Dictionary<int, AlarmDefinition> _definitions;
    private readonly Dictionary<int, AlarmEvent> _active = [];
    private readonly List<AlarmEvent> _recent = [];
    private readonly AlarmLog? _log;
    private uint _lastBits;

    public AlarmManager(IEnumerable<AlarmDefinition> definitions, AlarmLog? log)
    {
        _definitions = definitions.ToDictionary(d => d.Bit);
        _log = log;
    }

    public AlarmLog? History => _log;

    public IReadOnlyCollection<AlarmDefinition> Definitions => _definitions.Values;

    /// <summary>Raised when the set of active alarms changes.</summary>
    public event EventHandler? AlarmsChanged;

    public event EventHandler<AlarmEvent>? AlarmRaised;
    public event EventHandler<AlarmEvent>? AlarmCleared;

    /// <summary>Active alarms, newest first.</summary>
    public IReadOnlyList<AlarmEvent> ActiveAlarms
    {
        get
        {
            lock (_lock) return _active.Values.OrderByDescending(a => a.RaisedAt).ToList();
        }
    }

    /// <summary>Alarms seen since the program started (active and cleared), newest first.</summary>
    public IReadOnlyList<AlarmEvent> SessionHistory
    {
        get
        {
            lock (_lock) return _recent.OrderByDescending(a => a.RaisedAt).ToList();
        }
    }

    public bool HasActiveFault
    {
        get
        {
            lock (_lock) return _active.Values.Any(a => a.Definition.Severity == AlarmSeverity.Fault);
        }
    }

    public AlarmEvent? NewestActive => ActiveAlarms.FirstOrDefault();

    /// <summary>Newest active alarm the operator has not acknowledged yet (drives the flashing).</summary>
    public AlarmEvent? NewestUnacknowledged => ActiveAlarms.FirstOrDefault(a => !a.IsAcknowledged);

    /// <summary>Acknowledges all active alarms (written to the alarm log). Returns how many were acknowledged.</summary>
    public int Acknowledge(DateTime now)
    {
        List<AlarmEvent> acked;
        lock (_lock)
        {
            acked = _active.Values.Where(a => !a.IsAcknowledged).ToList();
            foreach (var a in acked) a.AcknowledgedAt = now;
        }
        foreach (var a in acked)
            _log?.Append(AlarmLog.Acknowledged, a.Definition, now);
        if (acked.Count > 0) AlarmsChanged?.Invoke(this, EventArgs.Empty);
        return acked.Count;
    }

    public AlarmDefinition DefinitionFor(int bit)
    {
        lock (_lock)
        {
            if (_definitions.TryGetValue(bit, out var d)) return d;
        }
        // Undefined (spare) bit: still show it, as a fault, so it is not missed.
        return new AlarmDefinition { Bit = bit, Code = $"B{bit:00}", Text = $"Undefined alarm bit {bit}", Severity = AlarmSeverity.Fault };
    }

    /// <summary>Processes the 32 alarm bits read from the PLC.</summary>
    public void Update(uint bits, DateTime now)
    {
        var raised = new List<AlarmEvent>();
        var cleared = new List<AlarmEvent>();

        lock (_lock)
        {
            uint changed = bits ^ _lastBits;
            if (changed == 0) return;

            for (int bit = 0; bit < 32; bit++)
            {
                uint mask = 1u << bit;
                if ((changed & mask) == 0) continue;

                if ((bits & mask) != 0)
                {
                    var evt = new AlarmEvent(DefinitionFor(bit), now);
                    _active[bit] = evt;
                    _recent.Add(evt);
                    raised.Add(evt);
                }
                else if (_active.Remove(bit, out var evt))
                {
                    evt.ClearedAt = now;
                    cleared.Add(evt);
                }
            }
            _lastBits = bits;
            if (_recent.Count > 1000) _recent.RemoveRange(0, _recent.Count - 1000);
        }

        foreach (var e in raised)
        {
            Logger.Warning("Alarm raised {Code} {Text}", e.Definition.Code, e.Definition.Text);
            _log?.Append(AlarmLog.Raised, e.Definition, e.RaisedAt);
            AlarmRaised?.Invoke(this, e);
        }
        foreach (var e in cleared)
        {
            Logger.Information("Alarm cleared {Code} {Text}", e.Definition.Code, e.Definition.Text);
            _log?.Append(AlarmLog.Cleared, e.Definition, e.ClearedAt!.Value);
            AlarmCleared?.Invoke(this, e);
        }
        AlarmsChanged?.Invoke(this, EventArgs.Empty);
    }
}
