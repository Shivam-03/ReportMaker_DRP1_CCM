using PelletTester.Controls;
using PelletTester.Core.Models;
using PelletTester.Core.Plc;

namespace PelletTester.Forms;

/// <summary>
/// Diagnostics > Inputs and Outputs (like the old software): live machine inputs and outputs.
/// Outputs can be switched by hand with the site merker program (%M3.1 .. %M4.0): ticking asks for confirmation and
/// then holds the output ON continuously (re-written ~4x per second) until it is unticked. Closing the window or
/// starting a test switches held outputs OFF. Not possible during a test; every switch is in the audit trail.
/// </summary>
internal sealed class IoDiagnosticsForm : Form
{
    private readonly Func<MachineStatus?> _status;
    private readonly ManualOutputs? _manual;
    private readonly Action<int, bool>? _switched;
    private readonly Func<bool> _canWrite;
    private readonly StatusLamp[] _inputs;
    private readonly CheckBox[] _outputs;
    private readonly Label _note;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 250 };
    private bool _writing;    // true while an output is being written
    private bool _refreshing; // true while held outputs are being re-written

    /// <param name="manual">Null = outputs read-only (DB10 program).</param>
    /// <param name="switched">Called after an output was switched (index, on) - for the audit trail.</param>
    public IoDiagnosticsForm(Func<MachineStatus?> status, ManualOutputs? manual, Func<bool> canWrite, Action<int, bool>? switched = null)
    {
        _status = status;
        _manual = manual;
        _switched = switched;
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
            var cb = new CheckBox { Text = n, AutoSize = false, Width = 420, Height = 32, Enabled = manual is not null, Tag = i };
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
            Text = manual is null
                ? "Outputs can only be switched with the site merker PLC program (Tools > Settings > PLC program)."
                : "Tick = output held ON continuously until unticked. Closing this window switches held outputs OFF.",
        };
        var close = UiTheme.BigButton("Close", null, 110);
        close.Click += (_, _) => Close();
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 58, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        bottom.Controls.Add(close);

        Controls.Add(top);
        Controls.Add(_note);
        Controls.Add(bottom);

        _timer.Tick += async (_, _) =>
        {
            Refresh();
            await HoldAsync();
        };
        Shown += (_, _) => _timer.Start();
        FormClosing += async (_, e) =>
        {
            _timer.Stop();
            if (_manual is null || _manual.HeldOn.Count == 0) return;
            // Switch held outputs OFF before the window goes away.
            e.Cancel = true;
            var held = _manual.HeldOn.ToList();
            await _manual.ReleaseAllAsync();
            foreach (var i in held) _switched?.Invoke(i, false);
            Close();
        };
        FormClosed += (_, _) => _timer.Dispose();
    }

    /// <summary>Keeps held outputs ON; releases them if a test started.</summary>
    private async Task HoldAsync()
    {
        if (_manual is null || _refreshing || _writing || _manual.HeldOn.Count == 0) return;
        _refreshing = true;
        try
        {
            if (!_canWrite())
            {
                var held = _manual.HeldOn.ToList();
                await _manual.ReleaseAllAsync();
                foreach (var i in held) _switched?.Invoke(i, false);
                return;
            }
            await _manual.RefreshAsync();
        }
        catch (Exception)
        {
            // PLC not reachable this time: tried again on the next tick
        }
        finally
        {
            _refreshing = false;
        }
    }

    private async Task OnOutputClickAsync(CheckBox cb)
    {
        if (_manual is null || _writing) return;
        int index = (int)cb.Tag!;
        bool newValue = !_manual.IsHeld(index);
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
                $"Switch {(newValue ? "ON (held until you untick it)" : "OFF")}:{Environment.NewLine}{Environment.NewLine}{PlcAddresses.OutputNames[index]}  ({address})" +
                $"{Environment.NewLine}{Environment.NewLine}The machine may move. Make sure nobody is at the machine.{Environment.NewLine}Continue?",
                "Confirm output", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;

        _writing = true;
        UseWaitCursor = true;
        try
        {
            await _manual.SetAsync(index, newValue);
            _switched?.Invoke(index, newValue);
            cb.Checked = newValue;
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
            // Held outputs show ticked; the others show what the PLC has.
            bool held = _manual?.IsHeld(i) == true;
            _outputs[i].Checked = held || s?.Output(i) == true;
            _outputs[i].Enabled = _manual is not null && s is not null && _canWrite();
        }
    }
}
