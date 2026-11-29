using PelletTester.Core.Models;

namespace PelletTester.Core.Reports;

/// <summary>
/// Strength units offered in "New Test" (like the old software: daN, kgf, N).
/// The PLC always delivers daN; results are stored in daN and converted for display / report / export.
/// </summary>
public static class StrengthUnits
{
    public const string DaN = "daN";
    public const string Kgf = "kgf";
    public const string N = "N";

    public static readonly string[] All = [DaN, Kgf, N];

    /// <summary>Standard gravity: 1 kgf = 9.80665 N = 0.980665 daN.</summary>
    public const double NewtonPerKgf = 9.80665;

    public static string Normalize(string? unit) =>
        All.FirstOrDefault(u => string.Equals(u, unit?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? DaN;

    /// <summary>Converts a force in daN to <paramref name="unit"/>.</summary>
    public static double FromDaN(double daN, string? unit) => Normalize(unit) switch
    {
        N => daN * 10.0,
        Kgf => daN * 10.0 / NewtonPerKgf,
        _ => daN,
    };

    /// <summary>Converts a force in <paramref name="unit"/> to daN.</summary>
    public static double ToDaN(double value, string? unit) => value / FromDaN(1.0, unit);

    /// <summary>
    /// Copy of the record with strengths converted to the header unit. Parameters sent to the machine
    /// (Minimum / Maximum / Delta) stay in daN; frequency limits and histogram bins are read in the report unit.
    /// </summary>
    public static TestRecord InReportUnit(TestRecord record)
    {
        var unit = Normalize(record.Header.Unit);
        if (unit == DaN) return record;
        return new TestRecord
        {
            FormatVersion = record.FormatVersion,
            Header = record.Header,
            Parameters = record.Parameters,
            Results = record.Results.Select(r => r with { Strength = FromDaN(r.Strength, unit) }).ToList(),
            StartTime = record.StartTime,
            EndTime = record.EndTime,
            Status = record.Status,
            AbortReason = record.AbortReason,
            CompanyName = record.CompanyName,
            CreatedBy = record.CreatedBy,
            Calibration = record.Calibration,
            MachineSerialNumber = record.MachineSerialNumber,
        };
    }
}

/// <summary>
/// Compressive (tensile) strength of a spherical pellet from load and diameter, Hiramatsu–Oka:
/// σ = 2.8 · F / (π · d²)  [F in N, d in mm → MPa].
/// TODO [TO CONFIRM] with the lab which formula / unit they want for "compressive strength based on dimensions".
/// </summary>
public static class CompressiveStress
{
    public const string Unit = "MPa";

    public static double Hiramatsu(double forceDaN, double diameterMm)
    {
        if (diameterMm <= 0 || double.IsNaN(diameterMm)) return 0;
        double forceN = forceDaN * 10.0;
        return 2.8 * forceN / (Math.PI * diameterMm * diameterMm);
    }
}
