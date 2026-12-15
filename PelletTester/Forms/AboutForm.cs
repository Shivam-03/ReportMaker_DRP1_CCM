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
        Icon = UiTheme.AppIcon ?? Icon;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(640, 380);

        var version = typeof(AboutForm).Assembly.GetName().Version;
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true, // never hide text, even with large Windows font scaling
            Padding = new Padding(20),
        };
        Label Line(string text, float size = 10f, FontStyle style = FontStyle.Regular, int top = 0) => new()
        {
            Text = text,
            AutoSize = true,
            MaximumSize = new Size(590, 0),
            Font = UiTheme.UiFont(size, style),
            Margin = new Padding(0, top, 0, 2),
        };

        flow.Controls.Add(Line($"PelletTester  {version?.ToString(3)}", 9f));
        flow.Controls.Add(Line(Developer, 9f, FontStyle.Regular, 10));
        var mail = new LinkLabel { Text = SupportEmail, AutoSize = true, Font = UiTheme.UiFont(9f), Margin = new Padding(0, 2, 0, 2) };
        mail.LinkClicked += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo($"mailto:{SupportEmail}?subject=PelletTester%20{version?.ToString(3)}") { UseShellExecute = true });
            }
            catch (Exception)
            {
                Clipboard.SetText(SupportEmail);
                MessageBox.Show(this, $"No e-mail program found. The address {SupportEmail} was copied to the clipboard.", Text);
            }
        };
        flow.Controls.Add(mail);
        flow.Controls.Add(Line($"© {DateTime.Now.Year} {Developer}. All rights reserved.", 8.5f, FontStyle.Regular, 10));
        flow.Controls.Add(Line("This software is licensed, not sold. Copying, distribution or modification without written " +
            "permission of the copyright holder is prohibited.", 8.5f));
        flow.Controls.Add(Line("Includes third-party components under the MIT license.", 8f, FontStyle.Regular, 6));

        var ok = new Button { Text = "OK", Width = 90, Height = 32 };
        ok.DialogResult = DialogResult.OK;
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 46, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        bottom.Controls.Add(ok);
        Controls.Add(flow);
        Controls.Add(bottom);
        AcceptButton = ok;
    }
}
