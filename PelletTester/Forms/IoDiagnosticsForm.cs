using PelletTester.Controls;
using PelletTester.Core.Models;
using PelletTester.Core.Plc;

namespace PelletTester.Forms;

/// <summary>
/// Diagnostics > Inputs and Outputs (like the old software): live machine inputs, outputs and raw A/D values
/// read from DB10.DBW46..DBW52. Read-only: manual control of the valves stays on the PLC / machine panel.
/// </summary>
internal sealed class IoDiagnosticsForm : Form
{
    private readonly Func<MachineStatus?> _status;
    private readonly StatusLamp[] _inputs;
    private readonly StatusLamp[] _outputs;
    private readonly Label _raw;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 250 };

    public IoDiagnosticsForm(Func<MachineStatus?> status)
    {
        _status = status;
        Text = "Inputs and Outputs";
        Font = UiTheme.UiFont();
        Icon = UiTheme.AppIcon ?? Icon;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Size = new Size(860, 560);

        FlowLayoutPanel Column(string title, string[] names, Color on, out StatusLamp[] lamps)
        {
            var panel = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, Width = 410, Height = 400, Padding = new Padding(6) };
            panel.Controls.Add(new Label { Text = title, Font = UiTheme.UiFont(11f, FontStyle.Bold), AutoSize = true });
            lamps = names.Select(n => new StatusLamp(n, on) { Width = 390, Height = 32 }).ToArray();
            panel.Controls.AddRange(lamps);
            return panel;
        }

        var top = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight };
        top.Controls.Add(Column("Inputs (%M2.0 - %M3.0 / DB10.DBW46)", PlcAddresses.InputNames, UiTheme.Green, out _inputs));
        top.Controls.Add(Column("Outputs (%M3.1 - %M4.0 / DB10.DBW48)", PlcAddresses.OutputNames, UiTheme.Amber, out _outputs));

        _raw = new Label { Dock = DockStyle.Bottom, Height = 60, Font = new Font("Consolas", 11f), Padding = new Padding(10, 6, 0, 0) };
        var close = UiTheme.BigButton("Close", null, 110);
        close.Click += (_, _) => Close();
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 58, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        bottom.Controls.Add(close);

        Controls.Add(top);
        Controls.Add(_raw);
        Controls.Add(bottom);

        _timer.Tick += (_, _) => Refresh();
        Shown += (_, _) => _timer.Start();
        FormClosed += (_, _) => _timer.Dispose();
    }

    public new void Refresh()
    {
        var s = _status();
        for (int i = 0; i < _inputs.Length; i++) _inputs[i].On = s?.Input(i) == true;
        for (int i = 0; i < _outputs.Length; i++) _outputs[i].On = s?.Output(i) == true;
        _raw.Text = s is null
            ? "PLC offline"
            : s.FromMerkers
                ? $"Actual_weight {s.ForceDaN,8:0.0}   Net_weight {s.NetWeight:0.0}   Peak_Weight {s.PeakWeight:0.0}   Last_Crush_Value {s.LastCrushValue:0.0}{Environment.NewLine}" +
                  $"Phase {s.Phase}   Pellet_count {s.PelletCounter} / Pellet_Target_N {s.PelletTarget}   Preconditions_ok {s.PreconditionsOk}   Overload {s.OverloadFault}"
                : $"A/D converter:  Force {s.RawForce,6} div   Diameter {s.RawDiameter,6} div{Environment.NewLine}" +
                  $"Live:           Force {s.ForceDaN,8:0.0} daN   Position {s.PositionMm:0.00} mm   Pressure {s.PressureBar:0.0} bar";
    }
}
