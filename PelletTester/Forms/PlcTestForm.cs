using PelletTester.Controls;
using PelletTester.Core.Plc;

namespace PelletTester.Forms;

/// <summary>Help → Test PLC connection: runs <see cref="PlcDiagnostics"/> and shows each step.</summary>
internal sealed class PlcTestForm : Form
{
    private readonly TextBox _output;
    private readonly Button _run;
    private readonly string _ip;
    private readonly short _rack;
    private readonly short _slot;

    private readonly PlcInterface _interface;

    private readonly PlcBitAddress? _alive;

    public PlcTestForm(string ip, short rack, short slot, PlcInterface plcInterface, string? aliveBit = null)
    {
        _alive = PlcBitAddress.TryParse(aliveBit, out var a) ? a : null;
        _interface = plcInterface;
        _ip = ip;
        _rack = rack;
        _slot = slot;

        Text = $"Test PLC connection - {ip}";
        Font = UiTheme.UiFont();
        Icon = UiTheme.AppIcon ?? Icon;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        Size = new Size(900, 560);

        _output = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 10f),
            BackColor = Color.White,
        };

        _run = UiTheme.BigButton("Run test", UiTheme.Green, 140);
        _run.Click += async (_, _) => await RunAsync();
        var copy = UiTheme.BigButton("Copy", null, 110);
        copy.Click += (_, _) =>
        {
            if (_output.TextLength > 0) Clipboard.SetText(_output.Text);
        };
        var close = UiTheme.BigButton("Close", null, 110);
        close.Click += (_, _) => Close();

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 60, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        buttons.Controls.AddRange(new Control[] { close, copy, _run });
        Controls.Add(_output);
        Controls.Add(buttons);

        Shown += async (_, _) => await RunAsync();
    }

    private async Task RunAsync()
    {
        _run.Enabled = false;
        _output.Clear();
        Append($"Testing PLC {_ip}  (rack {_rack}, slot {_slot}, {(_interface == PlcInterface.MerkerTags ? "site merker tags" : "DB10/DB11 blocks")})  {DateTime.Now:G}");
        Append("");

        var progress = new Progress<PlcDiagnosticStep>(step =>
        {
            Append($"[{(step.Ok ? " OK " : "FAIL")}] {step.Name,-34} {step.Detail}");
            if (!step.Ok && step.Hint is not null)
                Append("       -> " + step.Hint);
        });

        try
        {
            var steps = await PlcDiagnostics.RunAsync(_ip, _rack, _slot, progress, default, _interface, _alive);
            await Task.Yield(); // let the last progress report arrive
            Append("");
            Append(steps.All(s => s.Ok)
                ? "RESULT: all checks passed - the program can communicate with the PLC."
                : "RESULT: see the first FAIL line above.");
        }
        catch (Exception ex)
        {
            Append("Test failed: " + ex.Message);
        }
        finally
        {
            _run.Enabled = true;
        }
    }

    private void Append(string line) => _output.AppendText(line + Environment.NewLine);
}
