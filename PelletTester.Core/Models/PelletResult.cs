namespace PelletTester.Core.Models;

/// <summary>Result for one crushed pellet (one element of DB11).</summary>
/// <param name="Number">1-based pellet number.</param>
/// <param name="Strength">Crushing force at break, daN.</param>
/// <param name="Diameter">Initial diameter, mm.</param>
/// <param name="Deformation">Deformation at break, mm.</param>
public sealed record PelletResult(int Number, double Strength, double Diameter, double Deformation)
{
    public bool IsOutsideSizeRange(TestParameters p) => Diameter < p.SizeRangeMin || Diameter > p.SizeRangeMax;
}
