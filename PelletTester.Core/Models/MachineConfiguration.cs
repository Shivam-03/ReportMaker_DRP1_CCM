using PelletTester.Core.Reports;

namespace PelletTester.Core.Models;

/// <summary>Sub-folders for saved tests and reports (old Configuration > General > File Saving).</summary>
public enum SubFolderMode
{
    None,
    Year,
    YearAndMonth,
    YearMonthAndDay,
}

/// <summary>
/// Test standard for one pellet type (old Configuration > Standards: "Fired Pellet" / "Reduced Pellet").
/// Forces are in <see cref="MachineConfiguration.StandardsUnit"/> (kgf in the old software).
/// The old report's "Delta" is <see cref="DropAfterPeak"/> and "Nabla" is <see cref="TimeAfterPeakMs"/>.
/// </summary>
public sealed class PelletStandard
{
    /// <summary>ISO 4700:1996 limits: pellet size 10.0 - 12.5 mm, test speed 10 - 20 mm/min.</summary>
    public const double IsoMinDiameter = 10.0, IsoMaxDiameter = 12.5, IsoMinSpeed = 10, IsoMaxSpeed = 20;

    public bool UseIso4700 { get; set; }
    public double MinimumValue { get; set; } = 100;
    public double MaximumValue { get; set; } = 600;
    public double TimeAfterPeakMs { get; set; } = 500;
    public double DropAfterPeak { get; set; } = 80;
    public double MinPelletDiameter { get; set; } = 10.00;
    public double MaxPelletDiameter { get; set; } = 16.00;
    public double MinTestSpeed { get; set; } = 10;
    public double MaxTestSpeed { get; set; } = 70;

    /// <summary>Platen speed set point sent to the PLC (mm/min). TODO [TO CONFIRM] with the PLC program.</summary>
    public double TestSpeed { get; set; } = 15;

    public double AnalysisTimeAfterCrushMs { get; set; } = 700;

    public static PelletStandard FiredDefault() => new();

    public static PelletStandard ReducedDefault() => new()
    {
        MinimumValue = 6,
        MaximumValue = 200,
        TimeAfterPeakMs = 700,
        DropAfterPeak = 20,
        MinPelletDiameter = 8.00,
        MaxPelletDiameter = 14.00,
        MinTestSpeed = 10,
        MaxTestSpeed = 20,
        TestSpeed = 15,
        AnalysisTimeAfterCrushMs = 1000,
    };

    /// <summary>Sets the ISO 4700 size and speed limits (keeps the test speed inside them).</summary>
    public void ApplyIso4700()
    {
        MinPelletDiameter = IsoMinDiameter;
        MaxPelletDiameter = IsoMaxDiameter;
        MinTestSpeed = IsoMinSpeed;
        MaxTestSpeed = IsoMaxSpeed;
        TestSpeed = Math.Clamp(TestSpeed, IsoMinSpeed, IsoMaxSpeed);
    }

    public PelletStandard Clone() => (PelletStandard)MemberwiseClone();

    public IReadOnlyList<string> Validate(string name)
    {
        var e = new List<string>();
        if (MinimumValue < 0 || MaximumValue <= MinimumValue) e.Add($"{name}: Maximum Value must be greater than Minimum Value.");
        if (TimeAfterPeakMs <= 0) e.Add($"{name}: Time After Peak Detection must be positive.");
        if (DropAfterPeak < 0) e.Add($"{name}: Drop After Peak Detection must not be negative.");
        if (MaxPelletDiameter <= MinPelletDiameter) e.Add($"{name}: Maximum Pellet Diameter must be greater than the minimum.");
        if (MaxTestSpeed < MinTestSpeed) e.Add($"{name}: Maximum Test Speed must not be lower than the minimum.");
        if (TestSpeed < MinTestSpeed || TestSpeed > MaxTestSpeed) e.Add($"{name}: Test Speed must be between the minimum and maximum test speed.");
        if (AnalysisTimeAfterCrushMs < 0) e.Add($"{name}: Analysis Time After Crush must not be negative.");
        return e;
    }
}

/// <summary>
/// Machine configuration, as in the old "Configuration Parameters" window (Diagnostics > Configuration):
/// General, Standards, Calibration and Parameters tabs.
/// </summary>
public sealed class MachineConfiguration
{
    // ---- General
    public string MachineSerialNumber { get; set; } = "";

    /// <summary>
    /// Old "Password to access Diagnostics": asked before Diagnostics > Inputs and Outputs.
    /// SHA-256 hex hash; default password "ccm1234". Change it in Configuration > General.
    /// </summary>
    public string DiagnosticsPasswordHash { get; set; } = Storage.AppSettings.HashPassword(Storage.AppSettings.DefaultPassword);

    /// <summary>Calibration interval (days) for force and diameter; drives the "Calibration date expired" warning.</summary>
    public int DaysUntilNewCalibration { get; set; } = 30;

    /// <summary>Force (load cell) calibration interval in days: 6 months.</summary>
    public int ForceCalibrationDays { get; set; } = 182;

    /// <summary>Save the test (.ccm + PDF) automatically at the end of the test.</summary>
    public bool AutomaticSaving { get; set; } = true;

    public SubFolderMode SubFolders { get; set; } = SubFolderMode.YearMonthAndDay;

    // ---- Standards
    /// <summary>Unit of the standard / calibration forces (old "Unit For Strength Calibration": kgf, daN or N).</summary>
    public string StandardsUnit { get; set; } = StrengthUnits.Kgf;

    public PelletStandard Fired { get; set; } = PelletStandard.FiredDefault();
    public PelletStandard Reduced { get; set; } = PelletStandard.ReducedDefault();

    // ---- Calibration
    public double CalibrationReferenceForce { get; set; } = 300;
    public double SmallerReferenceDiameter { get; set; } = 10.00;
    public double BiggerReferenceDiameter { get; set; } = 16.00;

    // ---- Parameters (calibration result). TODO [TO CONFIRM]: scaling is done in the PLC; these are kept for reference.
    public double StrengthTareDiv { get; set; } = -7;
    public double StrengthFactorPerDiv { get; set; } = 0.583658;
    public double DiameterFactorA { get; set; } = 0.025532;
    public double DiameterFactorB { get; set; } = 160;

    public static bool IsReduced(string? pelletType) =>
        string.Equals(pelletType?.Trim(), "Reduced", StringComparison.OrdinalIgnoreCase);

    public PelletStandard StandardFor(string? pelletType) => IsReduced(pelletType) ? Reduced : Fired;

    /// <summary>
    /// Test parameters for a new test: machine values from the pellet type's standard (converted to daN),
    /// report settings (frequency limits, histogram, ...) from <paramref name="reportSettings"/>.
    /// </summary>
    public TestParameters BuildTestParameters(string? pelletType, TestParameters reportSettings)
    {
        var std = StandardFor(pelletType);
        var p = reportSettings.Clone();
        p.MinimumValue = StrengthUnits.ToDaN(std.MinimumValue, StandardsUnit);
        p.MaximumValue = StrengthUnits.ToDaN(std.MaximumValue, StandardsUnit);
        p.Delta = StrengthUnits.ToDaN(std.DropAfterPeak, StandardsUnit);
        p.Nabla = std.TimeAfterPeakMs;
        p.SizeRangeMin = std.MinPelletDiameter;
        p.SizeRangeMax = std.MaxPelletDiameter;
        p.Speed = std.TestSpeed / 60.0;
        p.MinTestSpeed = std.MinTestSpeed;
        p.MaxTestSpeed = std.MaxTestSpeed;
        p.AnalysisTimeMs = std.AnalysisTimeAfterCrushMs;
        p.UseIso4700 = std.UseIso4700;
        p.StandardName = (IsReduced(pelletType) ? "Reduced Pellet" : "Fired Pellet") + (std.UseIso4700 ? " - ISO 4700:1996" : "");
        return p;
    }

    public IReadOnlyList<string> Validate()
    {
        var e = new List<string>();
        e.AddRange(Fired.Validate("Fired Pellet"));
        e.AddRange(Reduced.Validate("Reduced Pellet"));
        if (DaysUntilNewCalibration < 1) e.Add("Days until new calibration must be at least 1.");
        if (ForceCalibrationDays < 1) e.Add("Days until new force calibration must be at least 1.");
        if (BiggerReferenceDiameter <= SmallerReferenceDiameter) e.Add("Bigger reference diameter must be greater than the smaller one.");
        if (CalibrationReferenceForce <= 0) e.Add("Calibration reference force must be positive.");
        return e;
    }

    public MachineConfiguration Clone() => new()
    {
        MachineSerialNumber = MachineSerialNumber,
        DiagnosticsPasswordHash = DiagnosticsPasswordHash,
        DaysUntilNewCalibration = DaysUntilNewCalibration,
        ForceCalibrationDays = ForceCalibrationDays,
        AutomaticSaving = AutomaticSaving,
        SubFolders = SubFolders,
        StandardsUnit = StandardsUnit,
        Fired = Fired.Clone(),
        Reduced = Reduced.Clone(),
        CalibrationReferenceForce = CalibrationReferenceForce,
        SmallerReferenceDiameter = SmallerReferenceDiameter,
        BiggerReferenceDiameter = BiggerReferenceDiameter,
        StrengthTareDiv = StrengthTareDiv,
        StrengthFactorPerDiv = StrengthFactorPerDiv,
        DiameterFactorA = DiameterFactorA,
        DiameterFactorB = DiameterFactorB,
    };
}
