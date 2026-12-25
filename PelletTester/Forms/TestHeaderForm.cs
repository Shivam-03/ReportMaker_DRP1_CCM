using System.Globalization;
using PelletTester.Core.Models;
using PelletTester.Core.Reports;
using PelletTester.Core.Storage;

namespace PelletTester.Forms;

/// <summary>"New Test" dialog: Identification, Sample (size fraction), Supplier, Operator, pellets, type, unit.</summary>
internal sealed class TestHeaderForm : DialogBase
{
    private readonly TextBox _identification;
    private readonly ComboBox _sample;
    private readonly ComboBox? _supplier;
    private readonly DateTimePicker _dateOfSample;
    private readonly DateTimePicker _timeOfSample;
    private readonly ComboBox _unit;
    private readonly ComboBox? _operator;
    private readonly NumericUpDown _pellets;
    private readonly ComboBox _pelletType;

    public TestHeaderForm(AppSettings settings) : base("New Test", 860)
    {
        _identification = AddRow("Identification *", new TextBox { MaxLength = 60, CharacterCasing = CharacterCasing.Upper });
        // Sample = pellet size fraction (fixed choices).
        _sample = AddRow("Sample", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        _sample.Items.AddRange(TestHeader.SampleSizes.Cast<object>().ToArray());
        _sample.SelectedItem = TestHeader.SampleSizes.Contains(settings.LastSampleId) ? settings.LastSampleId : TestHeader.SampleSizes[0];

        // Supplier and Operator: start empty, earlier names in the list, "Remove from list" deletes one.
        _supplier = AddHistoryRow("Supplier", settings.ClientHistory, () =>
        {
            if (string.Equals(settings.LastClient, _supplier!.Text.Trim(), StringComparison.OrdinalIgnoreCase)) settings.LastClient = "";
        });

        // Separate date and time pickers, like the old software.
        _dateOfSample = AddRow("Sample Date", new DateTimePicker { Format = DateTimePickerFormat.Short, Value = DateTime.Now });
        _timeOfSample = AddRow("Sample Time", new DateTimePicker { Format = DateTimePickerFormat.Time, ShowUpDown = true, Value = DateTime.Now });

        _operator = AddHistoryRow("Operator *", settings.OperatorHistory, () =>
        {
            if (string.Equals(settings.LastOperator, _operator!.Text.Trim(), StringComparison.OrdinalIgnoreCase)) settings.LastOperator = "";
        });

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

    /// <summary>
    /// A drop-down with the names typed before (history) and a "Remove from list" button next to it.
    /// New names are added to the history when the test is confirmed (AppSettings.RememberHeader).
    /// </summary>
    private ComboBox AddHistoryRow(string label, List<string> history, Action onRemoved)
    {
        var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, MaxLength = 30, Dock = DockStyle.Fill, Margin = new Padding(0, 3, 8, 3) };
        combo.Items.AddRange(history.Cast<object>().ToArray());
        var remove = new Button
        {
            Text = "Remove from list",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(8, 2, 8, 2),
            Margin = new Padding(0, 1, 0, 1),
            Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom,
        };
        remove.Click += (_, _) =>
        {
            var name = combo.Text.Trim();
            if (name.Length == 0) return;
            onRemoved();
            history.RemoveAll(o => string.Equals(o, name, StringComparison.OrdinalIgnoreCase));
            combo.Items.Clear();
            combo.Items.AddRange(history.Cast<object>().ToArray());
            combo.Text = "";
        };
        // Combo box takes the free width, the button keeps its own size: they never overlap.
        var row = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Height = 42, Margin = new Padding(0) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(combo, 0, 0);
        row.Controls.Add(remove, 1, 0);
        AddRow(label, row);
        return combo;
    }

    protected override bool ValidateAndApply()
    {
        var header = new TestHeader
        {
            Identification = _identification.Text.Trim(),
            SampleId = _sample.SelectedItem as string ?? "",
            Client = _supplier!.Text.Trim(),          // stored as "Client" in the test file, shown as Supplier
            DateOfSample = _dateOfSample.Value.Date + _timeOfSample.Value.TimeOfDay,
            Operator = _operator!.Text.Trim(),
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
