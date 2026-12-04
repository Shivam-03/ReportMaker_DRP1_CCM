using System.Globalization;
using PelletTester.Core.Models;
using PelletTester.Core.Reports;
using PelletTester.Core.Storage;

namespace PelletTester.Forms;

/// <summary>"New Test" dialog: Identification, Sample, Client, Operator ... (spec 7.1).</summary>
internal sealed class TestHeaderForm : DialogBase
{
    private readonly TextBox _identification;
    private readonly TextBox _sample;
    private readonly ComboBox _client;
    private readonly DateTimePicker _dateOfSample;
    private readonly DateTimePicker _timeOfSample;
    private readonly ComboBox _unit;
    private readonly ComboBox _operator;
    private readonly NumericUpDown _pellets;
    private readonly ComboBox _pelletType;

    public TestHeaderForm(AppSettings settings) : base("New Test", 860)
    {
        _identification = AddRow("Identification *", new TextBox { MaxLength = 60, CharacterCasing = CharacterCasing.Upper });
        _sample = AddRow("Sample", new TextBox { MaxLength = 30, Text = settings.LastSampleId, CharacterCasing = CharacterCasing.Upper });

        _client = AddRow("Client", new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, MaxLength = 30 });
        _client.Items.AddRange(settings.ClientHistory.Cast<object>().ToArray());
        _client.Text = settings.LastClient;

        // Separate date and time pickers, like the old software.
        _dateOfSample = AddRow("Sample Date", new DateTimePicker { Format = DateTimePickerFormat.Short, Value = DateTime.Now });
        _timeOfSample = AddRow("Sample Time", new DateTimePicker { Format = DateTimePickerFormat.Time, ShowUpDown = true, Value = DateTime.Now });

        // Operator starts empty; names typed before are in the list, and "Remove" deletes the selected one from it.
        _operator = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, MaxLength = 30, Dock = DockStyle.Fill, Margin = new Padding(0, 3, 8, 3) };
        _operator.Items.AddRange(settings.OperatorHistory.Cast<object>().ToArray());
        var removeOperator = new Button
        {
            Text = "Remove from list",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(8, 2, 8, 2),
            Margin = new Padding(0, 1, 0, 1),
            Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom,
        };
        removeOperator.Click += (_, _) =>
        {
            var name = _operator.Text.Trim();
            if (name.Length == 0) return;
            settings.OperatorHistory.RemoveAll(o => string.Equals(o, name, StringComparison.OrdinalIgnoreCase));
            if (string.Equals(settings.LastOperator, name, StringComparison.OrdinalIgnoreCase)) settings.LastOperator = "";
            _operator.Items.Clear();
            _operator.Items.AddRange(settings.OperatorHistory.Cast<object>().ToArray());
            _operator.Text = "";
        };
        // Combo box takes the free width, the button keeps its own size: they never overlap.
        var operatorRow = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Height = 42, Margin = new Padding(0) };
        operatorRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        operatorRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        operatorRow.Controls.Add(_operator, 0, 0);
        operatorRow.Controls.Add(removeOperator, 1, 0);
        AddRow("Operator *", operatorRow);

        _pellets = AddRow("Number of Pellets", Number(TestHeader.MinPellets, TestHeader.MaxPellets, 0, settings.LastNumberOfPellets));

        _pelletType = AddRow("Pellets Type", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        _pelletType.Items.AddRange(TestHeader.PelletTypes.Cast<object>().ToArray());
        _pelletType.SelectedItem = TestHeader.PelletTypes.Contains(settings.LastPelletType) ? settings.LastPelletType : "Fired";

        _unit = AddRow("Unit", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        _unit.Items.AddRange(StrengthUnits.All.Cast<object>().ToArray());
        _unit.SelectedItem = StrengthUnits.Normalize(settings.LastUnit);
        AddRow("Date of Test", new Label { Text = "Set automatically when the test starts", ForeColor = Color.DimGray, TextAlign = ContentAlignment.MiddleLeft });

        // Bigger dialog: larger font and taller rows for the lab touch screen.
        Font = PelletTester.Controls.UiTheme.UiFont(12f);
        Table.ColumnStyles[0].Width = 230;
        foreach (Control c in Table.Controls)
            if (c is not Label and not TableLayoutPanel) c.MinimumSize = new Size(0, 34);

        Shown += (_, _) => _identification.Focus();
    }

    public TestHeader Header { get; private set; } = new();

    protected override bool ValidateAndApply()
    {
        var header = new TestHeader
        {
            Identification = _identification.Text.Trim(),
            SampleId = _sample.Text.Trim(),
            Client = _client.Text.Trim(),
            DateOfSample = _dateOfSample.Value.Date + _timeOfSample.Value.TimeOfDay,
            Operator = _operator.Text.Trim(),
            NumberOfPellets = (int)_pellets.Value,
            PelletType = _pelletType.SelectedItem as string ?? "Fired",
            Unit = _unit.SelectedItem as string ?? StrengthUnits.DaN,
        };
        var errors = header.Validate();
        if (errors.Count > 0)
        {
            Error(string.Join(Environment.NewLine, errors));
            return false;
        }
        Header = header;
        return true;
    }
}
