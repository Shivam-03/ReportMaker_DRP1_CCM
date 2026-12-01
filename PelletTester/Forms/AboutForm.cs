using System.Diagnostics;
using PelletTester.Controls;

namespace PelletTester.Forms;

internal sealed class AboutForm : Form
{
    public const string Developer = "Ropa Fiesta Electrical and Mechanical Equipment Installation LLC";
    public const string SupportEmail = "support@rfelectromechservices.com";

    public AboutForm()
    {
        Text = "About PelletTester";
        Font = UiTheme.UiFont();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(620, 400);

        var version = typeof(AboutForm).Assembly.GetName().Version;
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(20),
        };
        Label Line(string text, float size = 10f, FontStyle style = FontStyle.Regular, int top = 0) => new()
        {
            Text = text,
            AutoSize = true,
            MaximumSize = new Size(570, 0),
            Font = UiTheme.UiFont(size, style),
            Margin = new Padding(0, top, 0, 2),
        };

        flow.Controls.Add(Line("PelletTester", 16f, FontStyle.Bold));
        flow.Controls.Add(Line("CCM Iron Ore Pellet Crushing Strength Tester"));
        flow.Controls.Add(Line($"Version {version}"));

        flow.Controls.Add(Line("Developed by", 9f, FontStyle.Regular, 16));
        flow.Controls.Add(Line(Developer, 11f, FontStyle.Bold));
        var mail = new LinkLabel { Text = SupportEmail, AutoSize = true, Font = UiTheme.UiFont(10.5f), Margin = new Padding(0, 2, 0, 2) };
        mail.LinkClicked += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo($"mailto:{SupportEmail}?subject=PelletTester%20{version}") { UseShellExecute = true });
            }
            catch (Exception)
            {
                Clipboard.SetText(SupportEmail);
                MessageBox.Show(this, $"No e-mail program found. The address {SupportEmail} was copied to the clipboard.", Text);
            }
        };
        flow.Controls.Add(Line("Support:", 9f, FontStyle.Regular, 6));
        flow.Controls.Add(mail);

        flow.Controls.Add(Line("Customer: Emirates Steel - DRP 1 Lab, Abu Dhabi", 9.5f, FontStyle.Regular, 16));
        flow.Controls.Add(Line("Siemens S7-1200 PLC / Windows 10 PC software", 9.5f));
        flow.Controls.Add(Line("Open-source components: S7netplus (MIT), ScottPlot (MIT), PDFsharp (MIT), ClosedXML (MIT), Serilog (Apache-2.0).",
            8.5f, FontStyle.Regular, 12));

        var ok = UiTheme.BigButton("OK", UiTheme.Green, 120);
        ok.DialogResult = DialogResult.OK;
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 60, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        bottom.Controls.Add(ok);
        Controls.Add(flow);
        Controls.Add(bottom);
        AcceptButton = ok;
    }
}
