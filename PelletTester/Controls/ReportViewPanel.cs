namespace PelletTester.Controls;

/// <summary>Read-only, scrollable monospace report view, like the old software's report window.</summary>
internal sealed class ReportViewPanel : UserControl
{
    private readonly TextBox _text;
    private readonly Label _title;

    public ReportViewPanel()
    {
        BackColor = UiTheme.Background;
        Padding = new Padding(8);

        _title = new Label
        {
            Dock = DockStyle.Top,
            Height = 30,
            Font = UiTheme.UiFont(11f, FontStyle.Bold),
            Text = "No report",
            TextAlign = ContentAlignment.MiddleLeft,
        };

        _text = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            WordWrap = false,
            ScrollBars = ScrollBars.Both,
            Font = UiTheme.ReportFont(),
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
        };

        SavePdfButton = UiTheme.BigButton("Save as PDF", UiTheme.Green, 160);
        PrintButton = UiTheme.BigButton("Print", null, 130);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 54, FlowDirection = FlowDirection.LeftToRight };
        buttons.Controls.AddRange(new Control[] { SavePdfButton, PrintButton });

        Controls.Add(_text);
        Controls.Add(buttons);
        Controls.Add(_title);
    }

    public string ReportText => _text.Text;

    /// <summary>Wired by the main form.</summary>
    public Button SavePdfButton { get; }

    /// <summary>Wired by the main form.</summary>
    public Button PrintButton { get; }

    public void ShowReport(string title, string text)
    {
        _title.Text = title;
        _text.Text = text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        _text.SelectionStart = 0;
        _text.SelectionLength = 0;
        _text.ScrollToCaret();
    }

    public void Clear()
    {
        _title.Text = "No report";
        _text.Clear();
    }
}
