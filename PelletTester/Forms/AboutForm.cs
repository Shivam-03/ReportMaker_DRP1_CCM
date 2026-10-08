using PelletTester.Controls;

namespace PelletTester.Forms;

internal sealed class AboutForm : Form
{
    public AboutForm()
    {
        Text = "About PelletTester";
        Font = UiTheme.UiFont();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(520, 300);

        var version = typeof(AboutForm).Assembly.GetName().Version;
        var label = new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20),
            Text =
                "PelletTester" + Environment.NewLine +
                "CCM Iron Ore Pellet Crushing Strength Tester" + Environment.NewLine + Environment.NewLine +
                $"Version {version}" + Environment.NewLine + Environment.NewLine +
                "Emirates Steel - DRP 1 Lab, Abu Dhabi" + Environment.NewLine +
                "Siemens S7-1200 PLC / Windows 10 PC software" + Environment.NewLine + Environment.NewLine +
                "Open-source components: S7netplus (MIT), ScottPlot (MIT), PDFsharp (MIT), Serilog (Apache-2.0).",
        };
        var ok = UiTheme.BigButton("OK", UiTheme.Green, 120);
        ok.DialogResult = DialogResult.OK;
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 60, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        bottom.Controls.Add(ok);
        Controls.Add(label);
        Controls.Add(bottom);
        AcceptButton = ok;
    }
}
