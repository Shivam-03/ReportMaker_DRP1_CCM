using System.Globalization;
using PelletTester.Core.Models;

namespace PelletTester.Forms;

/// <summary>
/// Machine > Report Parameters: report and statistics settings (PC only). The machine values (Minimum / Maximum,
/// Delta, Nabla, size range, speed) come from Diagnostics > Configuration > Standards for the chosen pellet type.
/// </summary>
internal sealed class ParametersForm : DialogBase
{
    private readonly NumericUpDown _binWidth, _histMax, _acceptMin, _acceptMax;
    private readonly TextBox _freqLimits;
    private readonly CheckBox _exclude, _stress;
    private readonly TestParameters _current;

    public ParametersForm(TestParameters current) : base("Report Parameters", 640)
    {
        _current = current;
        var p = current;
        AddSection("Valid breaking point (pellets outside are not stored or counted)");
        _acceptMin = AddRow("Minimum (value as sent by PLC)", Number(0, 100000, 0, (decimal)p.AcceptMinStrength, 5));
        _acceptMax = AddRow("Maximum (as sent by PLC, 0 = none)", Number(0, 100000, 0, (decimal)p.AcceptMaxStrength, 10));

        AddSection("Statistics and report");
        _exclude = AddRow("Out-of-size pellets", new CheckBox { Text = "Exclude from statistics", Checked = p.ExcludeOutOfSizeRange });
        _stress = AddRow("Compressive stress", new CheckBox { Text = "Show stress (MPa) in the report", Checked = p.ShowCompressiveStress });
        _freqLimits = AddRow("Accumulated frequency limits", new TextBox
        {
            Text = string.Join("; ", p.AccumulatedFrequencyLimits.Select(l => l.ToString(CultureInfo.CurrentCulture))),
        });
        AddRow("", new Label { Text = "In the unit of the test (daN, kgf or N), separated by ';'", ForeColor = Color.DimGray });
        _binWidth = AddRow("Histogram bin width", Number(1, 1000, 0, (decimal)p.HistogramBinWidth, 5));
        _histMax = AddRow("Histogram max", Number(1, 10000, 0, (decimal)p.HistogramMax, 50));
        AddRow("", new Label
        {
            Text = "Minimum / Maximum Value, Delta, Nabla, pellet size range and test speed are set per pellet type in " +
                   "Diagnostics > Configuration > Standards.",
            ForeColor = Color.DimGray,
            Height = 44,
        });
        OkButton.Text = "Save";
    }

    public TestParameters Parameters { get; private set; } = new();

    protected override bool ValidateAndApply()
    {
        var limits = new List<double>();
        foreach (var part in _freqLimits.Text.Split(new[] { ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!double.TryParse(part, NumberStyles.Float, CultureInfo.CurrentCulture, out var v))
            {
                Error($"\"{part}\" is not a number. Separate the frequency limits with ';'.");
                return false;
            }
            limits.Add(v);
        }

        var p = _current.Clone();
        p.ExcludeOutOfSizeRange = _exclude.Checked;
        p.ShowCompressiveStress = _stress.Checked;
        p.AccumulatedFrequencyLimits = limits.OrderBy(l => l).ToList();
        p.HistogramBinWidth = (double)_binWidth.Value;
        p.HistogramMax = (double)_histMax.Value;
        p.AcceptMinStrength = (double)_acceptMin.Value;
        p.AcceptMaxStrength = (double)_acceptMax.Value;
        var errors = p.Validate();
        if (errors.Count > 0)
        {
            Error(string.Join(Environment.NewLine, errors));
            return false;
        }
        Parameters = p;
        return true;
    }
}
