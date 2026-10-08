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

    public bool IsAborted => Status == TestStatus.Aborted;

    /// <summary>"ABORTED — n of N pellets", "COMPLETED" or "IN PROGRESS".</summary>
    public string StatusText => Status switch
    {
        TestStatus.Aborted => $"ABORTED — {Results.Count} of {Header.NumberOfPellets} pellets",
        TestStatus.Completed => "COMPLETED",
        _ => $"IN PROGRESS — {Results.Count} of {Header.NumberOfPellets} pellets",
    };
}
