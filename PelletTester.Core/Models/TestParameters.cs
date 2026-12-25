namespace PelletTester.Core.Models;

/// <summary>
/// Test parameters (spec 7.2). The first five values are sent to the PLC (DB10), the rest are PC-only
/// and are used for the report. A copy is stored in every <see cref="TestRecord"/>.
/// </summary>
public sealed class TestParameters
{
    // ---- Sent to the PLC ----

    /// <summary>"Minimum Value" in daN. TODO [TO CONFIRM]: exact meaning in the old software.</summary>
    public double MinimumValue { get; set; } = 98;

    /// <summary>"Maximum Value" in daN. TODO [TO CONFIRM]: exact meaning in the old software.</summary>
    public double MaximumValue { get; set; } = 588;

    /// <summary>"Delta" in daN - force drop for break detection. TODO [TO CONFIRM].</summary>
    public double Delta { get; set; } = 78;

    /// <summary>"Nabla" in ms - time window. TODO [TO CONFIRM].</summary>
    public double Nabla { get; set; } = 500;

    /// <summary>Platen speed in mm/s. TODO [TO CONFIRM]: required by the final PLC program?</summary>
    public double Speed { get; set; } = 0.25;

    // ---- PC only ----

    public double SizeRangeMin { get; set; } = 10.00;
    /// <summary>Default 16.00 mm as in the old software (diameter calibration range).</summary>
    public double SizeRangeMax { get; set; } = 16.00;

    public List<double> AccumulatedFrequencyLimits { get; set; } = [20, 78, 100, 150, 250];

    public double HistogramBinWidth { get; set; } = 50;
    public double HistogramMax { get; set; } = 1000;

    /// <summary>
    /// When true, pellets outside the size range are excluded from the statistics.
    /// TODO [TO CONFIRM] with the lab: include or exclude (default: include).
    /// </summary>
    public bool ExcludeOutOfSizeRange { get; set; }

    /// <summary>"Analysis Time After Crush" (ms) from the pellet standard, sent to the PLC.</summary>
    public double AnalysisTimeMs { get; set; } = 700;

    /// <summary>Allowed test speed range (mm/min) from the pellet standard, sent to the PLC.</summary>
    public double MinTestSpeed { get; set; } = 10;
    public double MaxTestSpeed { get; set; } = 70;

    public bool UseIso4700 { get; set; }

    /// <summary>
    /// Valid breaking-point range (daN). Pellets below <see cref="AcceptMinStrength"/> or above
    /// <see cref="AcceptMaxStrength"/> are not stored or counted (0 = no limit).
    /// </summary>
    public double AcceptMinStrength { get; set; } = 50;
    public double AcceptMaxStrength { get; set; } = 700;

    /// <summary>Unit the range is checked in: the force unit the PLC sends (kgf on site).</summary>
    public string AcceptRangeUnit { get; set; } = "daN";

    public bool IsAccepted(double strengthDaN) =>
        strengthDaN >= AcceptMinStrength && (AcceptMaxStrength <= 0 || strengthDaN <= AcceptMaxStrength);

    /// <summary>Standard used, e.g. "Fired Pellet - ISO 4700:1996" (printed in the report).</summary>
    public string StandardName { get; set; } = "";

    /// <summary>Show the compressive stress (MPa) calculated from load and diameter.</summary>
    public bool ShowCompressiveStress { get; set; } = true;

    public TestParameters Clone()
    {
        var copy = (TestParameters)MemberwiseClone();
        copy.AccumulatedFrequencyLimits = [.. AccumulatedFrequencyLimits];
        return copy;
    }

    /// <summary>Returns a list of validation errors (empty when valid).</summary>
    public IReadOnlyList<string> Validate()
    {
        var e = new List<string>();
        Check(e, MinimumValue, 0, 5000, "Minimum Value");
        Check(e, MaximumValue, 1, 5000, "Maximum Value");
        if (MinimumValue >= MaximumValue) e.Add("Minimum Value must be less than Maximum Value.");
        Check(e, Delta, 0, 5000, "Delta");
        Check(e, Nabla, 1, 60000, "Nabla");
        Check(e, Speed, 0.01, 50, "Speed");
        Check(e, SizeRangeMin, 0, 100, "Size range min");
        Check(e, SizeRangeMax, 0, 100, "Size range max");
        if (SizeRangeMin >= SizeRangeMax) e.Add("Size range min must be less than size range max.");
        Check(e, AcceptMinStrength, 0, 100000, "Minimum valid breaking point");
        Check(e, AcceptMaxStrength, 0, 100000, "Maximum valid breaking point");
        if (AcceptMaxStrength > 0 && AcceptMaxStrength <= AcceptMinStrength)
            e.Add("Maximum valid breaking point must be greater than the minimum (or 0 = no limit).");
        Check(e, HistogramBinWidth, 1, 1000, "Histogram bin width");
        Check(e, HistogramMax, 1, 10000, "Histogram max");
        if (HistogramBinWidth > 0 && HistogramMax / HistogramBinWidth > 200)
            e.Add("Histogram has too many bins (max / bin width must be 200 or less).");
        if (AccumulatedFrequencyLimits.Count is < 1 or > 8)
            e.Add("Accumulated frequency needs 1 to 8 limits.");
        if (AccumulatedFrequencyLimits.Any(l => l <= 0 || double.IsNaN(l)))
            e.Add("Accumulated frequency limits must be positive.");
        return e;
    }

    private static void Check(List<string> errors, double value, double min, double max, string name)
    {
        if (double.IsNaN(value) || value < min || value > max)
            errors.Add($"{name} must be between {min} and {max}.");
    }
}
