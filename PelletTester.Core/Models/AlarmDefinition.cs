namespace PelletTester.Core.Models;

public enum AlarmSeverity
{
    Warning,
    Fault,
}

/// <summary>One alarm bit definition, loaded from alarms.json (spec 5.3).</summary>
public sealed class AlarmDefinition
{
    /// <summary>Bit number 0..31 (0..15 = AlarmWord1, 16..31 = AlarmWord2).</summary>
    public int Bit { get; set; }
    public string Code { get; set; } = "";
    public string Text { get; set; } = "";
    public AlarmSeverity Severity { get; set; } = AlarmSeverity.Fault;

    /// <summary>
    /// Default alarm list. TODO [TO CONFIRM]: final alarm list and bits against the PLC program.
    /// </summary>
    public static List<AlarmDefinition> Defaults() =>
    [
        new() { Bit = 0, Code = "A001", Text = "Emergency stop pressed", Severity = AlarmSeverity.Fault },
        new() { Bit = 1, Code = "A002", Text = "Hydraulic pump motor trip", Severity = AlarmSeverity.Fault },
        new() { Bit = 2, Code = "A003", Text = "Hydraulic oil pressure low", Severity = AlarmSeverity.Fault },
        new() { Bit = 3, Code = "A004", Text = "Hydraulic oil level low", Severity = AlarmSeverity.Warning },
        new() { Bit = 4, Code = "A005", Text = "Hydraulic oil temperature high", Severity = AlarmSeverity.Warning },
        new() { Bit = 5, Code = "A006", Text = "Force overload (> max load cell range)", Severity = AlarmSeverity.Fault },
        new() { Bit = 6, Code = "A007", Text = "Load cell signal fault", Severity = AlarmSeverity.Fault },
        new() { Bit = 7, Code = "A008", Text = "Position sensor fault", Severity = AlarmSeverity.Fault },
        new() { Bit = 8, Code = "A009", Text = "Safety door / guard open", Severity = AlarmSeverity.Fault },
        new() { Bit = 9, Code = "A010", Text = "Pellet feeder jam", Severity = AlarmSeverity.Warning },
        new() { Bit = 10, Code = "A011", Text = "Platen upper limit reached", Severity = AlarmSeverity.Warning },
        new() { Bit = 11, Code = "A012", Text = "Platen lower limit reached", Severity = AlarmSeverity.Warning },
        new() { Bit = 12, Code = "A013", Text = "No pellet detected", Severity = AlarmSeverity.Warning },
        new() { Bit = 13, Code = "A014", Text = "PC communication timeout (PLC side)", Severity = AlarmSeverity.Warning },
    ];
}
