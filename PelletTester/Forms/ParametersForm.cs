using System.Globalization;
using PelletTester.Controls;
using PelletTester.Core.Models;

namespace PelletTester.Forms;

/// <summary>Machine / report parameters (spec 7.2). Password protected; "Write to PLC" and "Read from PLC".</summary>
internal sealed class ParametersForm : DialogBase
{
    private readonly NumericUpDown _min, _max, _delta, _nabla, _speed;
    private readonly NumericUpDown _sizeMin, _sizeMax, _binWidth, _histMax;
    private readonly TextBox _freqLimits;
    private readonly CheckBox _exclude;
    private readonly Func<TestParameters, Task>? _writeToPlc;
    private readonly Func<Task<MachineStatus>>? _readFromPlc;

    public ParametersForm(TestParameters current, Func<TestParameters, Task>? writeToPlc, Func<Task<MachineStatus>>? readFromPlc)
        : base("Test Parameters", 640)
    {
        _writeToPlc = writeToPlc;
        _readFromPlc = readFromPlc;
        var p = current;

        AddSection("Sent to the PLC");
        _min = AddRow("Minimum Value (daN)", Number(0, 5000, 0, (decimal)p.MinimumValue));
        _max = AddRow("Maximum Value (daN)", Number(1, 5000, 0, (decimal)p.MaximumValue));
        _delta = AddRow("Delta (daN)", Number(0, 5000, 0, (decimal)p.Delta));
        _nabla = AddRow("Nabla (ms)", Number(1, 60000, 0, (decimal)p.Nabla, 10));
        _speed = AddRow("Platen speed (mm/s)", Number(0.01m, 50, 2, (decimal)p.Speed, 0.01m));

        AddSection("Report (PC only)");
        _sizeMin = AddRow("Size range min (mm)", Number(0, 100, 2, (decimal)p.SizeRangeMin, 0.1m));
        _sizeMax = AddRow("Size range max (mm)", Number(0, 100, 2, (decimal)p.SizeRangeMax, 0.1m));
        _exclude = AddRow("Out-of-size pellets", new CheckBox { Text = "Exclude from statistics", Checked = p.ExcludeOutOfSizeRange });
        _freqLimits = AddRow("Accum. frequency limits (daN)", new TextBox
        {
            Text = string.Join("; ", p.AccumulatedFrequencyLimits.Select(l => l.ToString(CultureInfo.CurrentCulture))),
        });
        _binWidth = AddRow("Histogram bin width (daN)", Number(1, 1000, 0, (decimal)p.HistogramBinWidth, 5));
        _histMax = AddRow("Histogram max (daN)", Number(1, 10000, 0, (decimal)p.HistogramMax, 50));

        OkButton.Text = "Save";
        var write = UiTheme.BigButton("Write to PLC", null, 150);
        var read = UiTheme.BigButton("Read from PLC", null, 150);
        write.Enabled = writeToPlc is not null;
        read.Enabled = readFromPlc is not null;
        write.Click += async (_, _) => await WriteAsync();
        read.Click += async (_, _) => await ReadAsync();
        Buttons.Controls.Add(write);
        Buttons.Controls.Add(read);
    }

    public TestParameters Parameters { get; private set; } = new();

    private TestParameters? Collect()
    {
        var limits = new List<double>();
        foreach (var part in _freqLimits.Text.Split(new[] { ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!double.TryParse(part, NumberStyles.Float, CultureInfo.CurrentCulture, out var v))
            {
                Error($"\"{part}\" is not a number. Separate the frequency limits with ';'.");
                return null;
            }
            limits.Add(v);
        }

        var p = new TestParameters
        {
            MinimumValue = (double)_min.Value,
            MaximumValue = (double)_max.Value,
            Delta = (double)_delta.Value,
            Nabla = (double)_nabla.Value,
            Speed = (double)_speed.Value,
            SizeRangeMin = (double)_sizeMin.Value,
            SizeRangeMax = (double)_sizeMax.Value,
            ExcludeOutOfSizeRange = _exclude.Checked,
            AccumulatedFrequencyLimits = limits.OrderBy(l => l).ToList(),
            HistogramBinWidth = (double)_binWidth.Value,
            HistogramMax = (double)_histMax.Value,
        };
        var errors = p.Validate();
        if (errors.Count > 0)
        {
            Error(string.Join(Environment.NewLine, errors));
            return null;
        }
        return p;
    }

    protected override bool ValidateAndApply()
    {
        var p = Collect();
        if (p is null) return false;
        Parameters = p;
        return true;
    }

    private async Task WriteAsync()
    {
        var p = Collect();
        if (p is null || _writeToPlc is null) return;
        try
        {
            UseWaitCursor = true;
            await _writeToPlc(p);
            Parameters = p;
            MessageBox.Show(this, "Parameters written to the PLC.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Error("Write to PLC failed: " + ex.Message);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private async Task ReadAsync()
    {
        if (_readFromPlc is null) return;
        try
        {
            UseWaitCursor = true;
            var s = await _readFromPlc();
            var c = CultureInfo.CurrentCulture;
            var text =
                $"Current PLC values:{Environment.NewLine}{Environment.NewLine}" +
                $"Pellets to test:   {s.SetPelletsToTest}{Environment.NewLine}" +
                $"Minimum Value:     {s.SetMinForce.ToString("0.##", c)} daN{Environment.NewLine}" +
                $"Maximum Value:     {s.SetMaxForce.ToString("0.##", c)} daN{Environment.NewLine}" +
                $"Delta:             {s.SetDelta.ToString("0.##", c)} daN{Environment.NewLine}" +
                $"Nabla:             {s.SetNabla.ToString("0.##", c)} ms{Environment.NewLine}" +
                $"Speed:             {s.SetSpeed.ToString("0.###", c)} mm/s{Environment.NewLine}{Environment.NewLine}" +
                "Copy these values into the form?";
            if (MessageBox.Show(this, text, "Read from PLC", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                SetClamped(_min, s.SetMinForce);
                SetClamped(_max, s.SetMaxForce);
                SetClamped(_delta, s.SetDelta);
                SetClamped(_nabla, s.SetNabla);
                SetClamped(_speed, s.SetSpeed);
            }
        }
        catch (Exception ex)
        {
            Error("Read from PLC failed: " + ex.Message);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private static void SetClamped(NumericUpDown n, float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value)) return;
        n.Value = Math.Clamp((decimal)value, n.Minimum, n.Maximum);
    }
}
