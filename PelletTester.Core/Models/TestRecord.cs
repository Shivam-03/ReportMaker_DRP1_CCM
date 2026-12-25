namespace PelletTester.Core.Models;

public enum TestStatus
{
    InProgress,
    Completed,
    Aborted,
}

/// <summary>One test: header + parameters used + results + timestamps. Saved as a .ccm (JSON) file.</summary>
public sealed class TestRecord
{
    public const int CurrentFormatVersion = 1;

    public int FormatVersion { get; set; } = CurrentFormatVersion;

    public TestHeader Header { get; set; } = new();

    /// <summary>Copy of the parameters at the time of the test.</summary>
    public TestParameters Parameters { get; set; } = new();

    public List<PelletResult> Results { get; set; } = [];

    public DateTime? StartTime { get; set; }
    public DateTime? EndTime { get; set; }

    public TestStatus Status { get; set; } = TestStatus.InProgress;

    /// <summary>Why the test was aborted (operator stop, PLC aborted, communication lost...).</summary>
    public string? AbortReason { get; set; }

    /// <summary>Company / site line printed under the report title.</summary>
    public string? CompanyName { get; set; }

    /// <summary>Logged-in user who ran the test (audit trail / traceability).</summary>
    public string? CreatedBy { get; set; }

    /// <summary>Pellets crushed by the machine but not stored (breaking point outside the valid range).</summary>
    public int IgnoredPellets { get; set; }

    /// <summary>Minimum / Maximum Value, Delta and Nabla as received from the PLC (null = not received).</summary>
    public PlcTestValues? PlcValues { get; set; }

    /// <summary>Machine serial number (Configuration > General).</summary>
    public string? MachineSerialNumber { get; set; }

    /// <summary>Calibration status of the machine when the test was run.</summary>
    public CalibrationSnapshot? Calibration { get; set; }

    public bool IsAborted => Status == TestStatus.Aborted;

    /// <summary>"ABORTED — n of N pellets", "COMPLETED" or "IN PROGRESS".</summary>
    public string StatusText => Status switch
    {
        TestStatus.Aborted => $"ABORTED — {Results.Count} of {Header.NumberOfPellets} pellets",
        TestStatus.Completed => "COMPLETED",
        _ => $"IN PROGRESS — {Results.Count} of {Header.NumberOfPellets} pellets",
    };
}

/// <summary>Test parameters read from the PLC (Min_Load_Threshold, Max_Load_Limit, Set_Drop_After_Peak, Set_Time_After_Peak).</summary>
public sealed class PlcTestValues
{
    public double? MinimumValue { get; set; }
    public double? MaximumValue { get; set; }
    public double? Delta { get; set; }
    public double? NablaMs { get; set; }

    /// <summary>Only values the PLC actually sends (> 0); null when it sends none.</summary>
    public static PlcTestValues? From(MachineStatus s)
    {
        static double? V(float f) => f > 0 && !float.IsNaN(f) && !float.IsInfinity(f) ? f : null;
        var v = new PlcTestValues { MinimumValue = V(s.SetMinForce), MaximumValue = V(s.SetMaxForce), Delta = V(s.SetDelta), NablaMs = V(s.SetNabla) };
        return v.MinimumValue is null && v.MaximumValue is null && v.Delta is null && v.NablaMs is null ? null : v;
    }
}

/// <summary>Calibration dates copied into each test so the report shows the state at test time.</summary>
public sealed class CalibrationSnapshot
{
    public DateTime? ForceCalibrated { get; set; }
    public DateTime? DiameterCalibrated { get; set; }

    /// <summary>True when the test was started although a calibration was overdue.</summary>
    public bool Expired { get; set; }
}
