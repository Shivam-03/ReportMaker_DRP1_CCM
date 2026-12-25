namespace PelletTester.Core.Models;

/// <summary>Test header entered by the operator in the "New Test" dialog (spec 7.1).</summary>
public sealed class TestHeader
{
    public const int MinPellets = 1;
    public const int MaxPellets = 200;
    public const int DefaultPellets = 100;

    /// <summary>As in the old software; each type has its own standard (Configuration > Standards).</summary>
    public static readonly string[] PelletTypes = ["Fired", "Reduced"];

    /// <summary>Sample = pellet size fraction chosen in New Test.</summary>
    public static readonly string[] SampleSizes = ["10-12.5 mm", "12.5-16 mm"];

    /// <summary>e.g. "BSC #27 FINAL SAMPLE" (required).</summary>
    public string Identification { get; set; } = "";

    /// <summary>Pellet size fraction, e.g. "10-12.5 mm" (<see cref="SampleSizes"/>).</summary>
    public string SampleId { get; set; } = "";

    /// <summary>Supplier (stored under the old name "Client" so existing test files still open).</summary>
    public string Client { get; set; } = "";

    /// <summary>Set automatically to the test start time.</summary>
    public DateTime? DateOfTest { get; set; }

    public DateTime DateOfSample { get; set; } = DateTime.Now;

    /// <summary>Required.</summary>
    public string Operator { get; set; } = "";

    public int NumberOfPellets { get; set; } = DefaultPellets;

    public string PelletType { get; set; } = "Fired";

    /// <summary>Strength unit for display and report: daN, kgf or N (results are stored in daN).</summary>
    public string Unit { get; set; } = "daN";

    /// <summary>Returns a list of validation errors (empty when valid).</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(Identification)) errors.Add("Identification is required.");
        if (string.IsNullOrWhiteSpace(Operator)) errors.Add("Operator is required.");
        if (NumberOfPellets < MinPellets || NumberOfPellets > MaxPellets)
            errors.Add($"Number of pellets must be between {MinPellets} and {MaxPellets}.");
        return errors;
    }

    public TestHeader Clone() => (TestHeader)MemberwiseClone();
}
