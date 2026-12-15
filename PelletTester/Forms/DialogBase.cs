using PelletTester.Controls;

namespace PelletTester.Forms;

/// <summary>Simple two-column dialog layout (label / input) with OK / Cancel buttons, built in code.</summary>
internal class DialogBase : Form
{
    protected readonly TableLayoutPanel Table;
    protected readonly FlowLayoutPanel Buttons;
    protected readonly Button OkButton;
    protected readonly Button CancelBtn;

    protected DialogBase(string title, int width = 560)
    {
        Text = title;
        Font = UiTheme.UiFont();
        Icon = UiTheme.AppIcon ?? Icon;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        Width = width;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        Table = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 2,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(4),
        };
        Table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
        Table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width - 260));

        Buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(0, 10, 0, 0),
            Width = width - 40,
        };
        CancelBtn = UiTheme.BigButton("Cancel", null, 120);
        CancelBtn.DialogResult = DialogResult.Cancel;
        OkButton = UiTheme.BigButton("OK", UiTheme.Green, 120);
        OkButton.Click += (_, _) =>
        {
            if (ValidateAndApply())
            {
                DialogResult = DialogResult.OK;
                Close();
            }
        };
        Buttons.Controls.Add(CancelBtn);
        Buttons.Controls.Add(OkButton);

        var outer = new FlowLayoutPanel
        {
            Location = new Point(12, 12),
            FlowDirection = FlowDirection.TopDown,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
        };
        outer.Controls.Add(Table);
        outer.Controls.Add(Buttons);
        Controls.Add(outer);

        AcceptButton = null; // Enter must not close the dialog accidentally on touch keyboards
        CancelButton = CancelBtn;
    }

    /// <summary>Long dialogs (e.g. Settings) scroll instead of growing past the screen (1366x768 panels).</summary>
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var area = Screen.FromControl(this).WorkingArea;
        if (Height > area.Height - 40)
        {
            AutoSize = false;
            AutoScroll = true;
            Height = area.Height - 40;
            Width += SystemInformation.VerticalScrollBarWidth;
            Top = area.Top + 20;
        }
    }

    /// <summary>Called when OK is pressed. Return false to keep the dialog open.</summary>
    protected virtual bool ValidateAndApply() => true;

    protected T AddRow<T>(string label, T control) where T : Control
    {
        var l = new Label
        {
            Text = label,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Height = 34,
        };
        control.Dock = DockStyle.Fill;
        control.Margin = new Padding(3, 5, 3, 5);
        Table.RowCount++;
        Table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Table.Controls.Add(l, 0, Table.RowCount - 1);
        Table.Controls.Add(control, 1, Table.RowCount - 1);
        return control;
    }

    protected void AddSection(string title)
    {
        var l = new Label
        {
            Text = title,
            Font = UiTheme.UiFont(10f, FontStyle.Bold),
            AutoSize = false,
            Dock = DockStyle.Fill,
            Height = 32,
            TextAlign = ContentAlignment.BottomLeft,
        };
        Table.RowCount++;
        Table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Table.Controls.Add(l, 0, Table.RowCount - 1);
        Table.SetColumnSpan(l, 2);
    }

    protected static NumericUpDown Number(decimal min, decimal max, int decimals, decimal value, decimal increment = 1) => new()
    {
        Minimum = min,
        Maximum = max,
        DecimalPlaces = decimals,
        Increment = increment,
        Value = Math.Clamp(value, min, max),
        TextAlign = HorizontalAlignment.Right,
    };

    protected void Error(string message) =>
        MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
}
