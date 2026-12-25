using PelletTester.Controls;
using PelletTester.Core.Models;
using PelletTester.Core.Plc;

namespace PelletTester.Forms;

/// <summary>
/// Diagnostics > Inputs and Outputs (like the old software): live machine inputs and outputs.
/// Outputs can be switched by hand with the site merker program (%M3.1 .. %M4.0): each switch asks for
/// confirmation, is not possible during a test, and is written to the audit trail.
/// </summary>
internal sealed class IoDiagnosticsForm : Form
{
    private readonly Func<MachineStatus?> _status;
    private readonly Func<int, bool, Task>? _writeOutput;
    private readonly Func<bool> _canWrite;
    private readonly StatusLamp[] _inputs;
    private readonly CheckBox[] _outputs;
    private readonly Label _note;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 250 };
    private bool _writing;    // true while an output is being written

    public IoDiagnosticsForm(Func<MachineStatus?> status, Func<int, bool, Task>? writeOutput, Func<bool> canWrite)
    {
        _status = status;
        _writeOutput = writeOutput;
        _canWrite = canWrite;
        Text = "Inputs and Outputs";
        Font = UiTheme.UiFont();
        Icon = UiTheme.AppIcon ?? Icon;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Size = new Size(900, 540);

        // Inputs: read-only lamps
        var inputs = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, Width = 420, Height = 400, Padding = new Padding(6) };
        inputs.Controls.Add(new Label { Text = "Inputs (%M2.0 - %M3.0)", Font = UiTheme.UiFont(11f, FontStyle.Bold), AutoSize = true });
        _inputs = PlcAddresses.InputNames.Select(n => new StatusLamp(n, UiTheme.Green) { Width = 400, Height = 32 }).ToArray();
        inputs.Controls.AddRange(_inputs);

        // Outputs: check boxes (tick = ON); clicking asks for confirmation and writes the merker
        var outputs = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, Width = 440, Height = 400, Padding = new Padding(6) };
        outputs.Controls.Add(new Label { Text = "Outputs (%M3.1 - %M4.0)", Font = UiTheme.UiFont(11f, FontStyle.Bold), AutoSize = true });
        _outputs = PlcAddresses.OutputNames.Select((n, i) =>
        {
            var cb = new CheckBox { Text = n, AutoSize = false, Width = 420, Height = 32, Enabled = writeOutput is not null, Tag = i };
            cb.Click += async (_, _) => await OnOutputClickAsync(cb);
            return cb;
        }).ToArray();
        // AutoCheck off: the box only changes after confirmation and a successful write (or from the PLC).
        foreach (var cb in _outputs) cb.AutoCheck = false;
        outputs.Controls.AddRange(_outputs);

        var top = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight };
        top.Controls.Add(inputs);
        top.Controls.Add(outputs);

        _note = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 30,
            ForeColor = Color.DimGray,
            Padding = new Padding(10, 6, 0, 0),
            Text = writeOutput is null
                ? "Outputs can only be switched with the site merker PLC program (Tools > Settings > PLC program)."
                : "Click an output to switch it ON / OFF (asks for confirmation). Not possible while a test is running.",
        };
        var close = UiTheme.BigButton("Close", null, 110);
        close.Click += (_, _) => Close();
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 58, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        bottom.Controls.Add(close);

        Controls.Add(top);
        Controls.Add(_note);
        Controls.Add(bottom);

        _timer.Tick += (_, _) => Refresh();
        Shown += (_, _) => _timer.Start();
        FormClosed += (_, _) => _timer.Dispose();
    }

    private async Task OnOutputClickAsync(CheckBox cb)
    {
        if (_writeOutput is null || _writing) return;
        int index = (int)cb.Tag!;
        bool newValue = !cb.Checked;
        int absolute = PlcAddresses.M_OutputsFirstBit + index;
        string address = $"%M{absolute / 8}.{absolute % 8}";

        if (!_canWrite())
        {
            MessageBox.Show(this, "Outputs cannot be switched while a test is running.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (_status() is null)
        {
            MessageBox.Show(this, "The PLC is offline.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (MessageBox.Show(this,
                $"Switch {(newValue ? "ON" : "OFF")}:{Environment.NewLine}{Environment.NewLine}{PlcAddresses.OutputNames[index]}  ({address})" +
                $"{Environment.NewLine}{Environment.NewLine}The machine may move. Make sure nobody is at the machine.{Environment.NewLine}Continue?",
                "Confirm output", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;

        _writing = true;
        UseWaitCursor = true;
        try
        {
            await _writeOutput(index, newValue);
            cb.Checked = newValue; // the next poll shows what the PLC really has
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"{PlcAddresses.OutputNames[index]} could not be switched:{Environment.NewLine}{PlcErrors.Describe(ex)}",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _writing = false;
            UseWaitCursor = false;
        }
    }

    public new void Refresh()
    {
        var s = _status();
        for (int i = 0; i < _inputs.Length; i++) _inputs[i].On = s?.Input(i) == true;
        if (_writing) return;
        for (int i = 0; i < _outputs.Length; i++)
        {
            _outputs[i].Checked = s?.Output(i) == true;
            _outputs[i].Enabled = _writeOutput is not null && s is not null && _canWrite();
        }
    }
}
