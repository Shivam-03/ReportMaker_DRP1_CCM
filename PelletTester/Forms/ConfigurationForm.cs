using PelletTester.Controls;
using PelletTester.Core.Maintenance;
using PelletTester.Core.Models;
using PelletTester.Core.Reports;
using PelletTester.Core.Storage;

namespace PelletTester.Forms;

/// <summary>
/// Diagnostics > Configuration, laid out like the old "Automatic Compression Tester Configuration Parameters" window:
/// General | Standards | Calibration | Parameters.
/// </summary>
internal sealed class ConfigurationForm : Form
{
    private static readonly Color Highlight = Color.FromArgb(255, 255, 160); // the yellow fields of the old software

    private readonly MachineConfiguration _cfg;
    private readonly AppSettings _settings;
    private readonly MaintenanceStore _maintenance;
    private readonly bool _canEdit;

    // General
    private readonly TextBox _serial = new() { Width = 220, MaxLength = 40 };
    private readonly TextBox _diagPassword = new() { Width = 220, UseSystemPasswordChar = true, PlaceholderText = "(unchanged)" };
    private readonly NumericUpDown _calDays = Num(1, 3650, 0);
    private readonly NumericUpDown _forceCalDays = Num(1, 3650, 0);
    private readonly TextBox _folder = new() { Width = 420 };
    private readonly CheckBox _autoSave = new() { Text = "Automatic Saving", AutoSize = true };
    private readonly RadioButton[] _subFolders =
    [
        new() { Text = "None", AutoSize = true }, new() { Text = "Year", AutoSize = true },
        new() { Text = "Year and Month", AutoSize = true }, new() { Text = "Year, Month and Day", AutoSize = true },
    ];

    // Standards
    private readonly StandardEditor _fired;
    private readonly StandardEditor _reduced;

    // Calibration
    private readonly NumericUpDown _refForce = Num(1, 10000, 0);
    private readonly Label _refForceUnit = new() { AutoSize = true, Margin = new Padding(4, 8, 0, 0) };
    private readonly NumericUpDown _smallRef = Num(0, 100, 2);
    private readonly NumericUpDown _bigRef = Num(0, 100, 2);
    private readonly RadioButton[] _units = StrengthUnits.All.Select(u => new RadioButton { Text = u, AutoSize = true }).ToArray();

    // Parameters
    private readonly NumericUpDown _tare = Num(-100000, 100000, 0, highlight: true);
    private readonly NumericUpDown _factor = Num(0, 1000, 6, highlight: true);
    private readonly NumericUpDown _diaA = Num(0, 1000, 6, highlight: true);
    private readonly NumericUpDown _diaB = Num(-100000, 100000, 0, highlight: true);
    private readonly TextBox _lastForce = new() { ReadOnly = true, Width = 180, BackColor = Highlight };
    private readonly TextBox _lastDia = new() { ReadOnly = true, Width = 180, BackColor = Highlight };

    public ConfigurationForm(AppSettings settings, MaintenanceStore maintenance, bool canEdit)
    {
        _settings = settings;
        _cfg = settings.Configuration.Clone();
        _maintenance = maintenance;
        _canEdit = canEdit;

        Text = "Automatic Compression Tester Configuration Parameters";
        Font = UiTheme.UiFont();
        Icon = UiTheme.AppIcon ?? Icon;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ClientSize = new Size(1000, 640);

        _fired = new StandardEditor("Fired Pellet", () => Unit);
        _reduced = new StandardEditor("Reduced Pellet", () => Unit);

        var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(16, 5) };
        tabs.TabPages.Add(BuildGeneral());
        tabs.TabPages.Add(BuildStandards());
        tabs.TabPages.Add(BuildCalibration());
        tabs.TabPages.Add(BuildParameters());

        var save = UiTheme.BigButton("Save", UiTheme.Green, 150);
        save.Enabled = canEdit;
        save.Click += (_, _) =>
        {
            if (Apply())
            {
                DialogResult = DialogResult.OK;
                Close();
            }
        };
        var close = UiTheme.BigButton("Close", null, 150);
        close.DialogResult = DialogResult.Cancel;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 62, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        buttons.Controls.Add(close);
        buttons.Controls.Add(save);
        if (!canEdit)
            buttons.Controls.Add(new Label { Text = "Read only - Supervisor rights are needed to change the configuration.", AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(0, 16, 20, 0) });

        Controls.Add(tabs);
        Controls.Add(buttons);
        CancelButton = close;
        LoadValues();
        if (!canEdit)
            foreach (TabPage page in tabs.TabPages)
                foreach (Control c in page.Controls) c.Enabled = false;
    }

    /// <summary>The edited configuration (valid after OK).</summary>
    public MachineConfiguration Configuration => _cfg;

    /// <summary>New program password typed on the General tab (null = unchanged).</summary>
    public string? NewPassword { get; private set; }

    /// <summary>Data folder chosen on the General tab ("" = default).</summary>
    public string DataFolder => _folder.Text.Trim();

    private string Unit => _units.FirstOrDefault(r => r.Checked)?.Text ?? StrengthUnits.Kgf;

    // ------------------------------------------------------------------ Tabs

    private TabPage BuildGeneral()
    {
        var page = new TabPage("General") { Padding = new Padding(12), BackColor = UiTheme.Background };

        var sys = Group("System Configuration", 940, 250);
        var t = Grid(sys);
        Row(t, "Password (Settings, Inputs and Outputs):", _diagPassword);
        Row(t, "PLC Connected:", new Label
        {
            Text = $"Siemens S7-1200 at {_settings.PlcIp} (rack {_settings.PlcRack}, slot {_settings.PlcSlot}) - change in Tools > Settings",
            AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(3, 8, 3, 3),
        });
        Row(t, "Days until New Force Calibration:", _forceCalDays);
        Row(t, "Days until New Diameter Calibration:", _calDays);
        Row(t, "Serial Number:", _serial);

        var files = Group("File Saving", 940, 230);
        var f = Grid(files);
        var browse = new Button { Text = "...", Width = 40, Height = 30 };
        browse.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog { SelectedPath = _settings.ResolvedDataFolder, ShowNewFolderButton = true };
            if (dlg.ShowDialog(this) == DialogResult.OK) _folder.Text = dlg.SelectedPath;
        };
        var folderRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        folderRow.Controls.AddRange(new Control[] { _folder, browse });
        Row(f, "Destination Folder:", folderRow);
        Row(f, "", _autoSave);
        var sub = new GroupBox { Text = "Sub-Folders", Width = 260, Height = 140 };
        var subFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, Padding = new Padding(6) };
        subFlow.Controls.AddRange(_subFolders);
        sub.Controls.Add(subFlow);
        Row(f, "", sub);

        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        flow.Controls.Add(sys);
        flow.Controls.Add(files);
        page.Controls.Add(flow);
        return page;
    }

    private TabPage BuildStandards()
    {
        var page = new TabPage("Standards") { Padding = new Padding(12), BackColor = UiTheme.Background };
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoScroll = true };
        flow.Controls.Add(_fired);
        flow.Controls.Add(_reduced);
        flow.Controls.Add(new Label
        {
            Text = "The standard of the pellet type chosen in New Test is sent to the PLC at Start and printed in the report " +
                   "(Minimum / Maximum Value, Delta = Drop After Peak Detection, Nabla = Time After Peak Detection, size range = pellet diameter).",
            Width = 940, Height = 44, ForeColor = Color.DimGray,
        });
        page.Controls.Add(flow);
        return page;
    }

    private TabPage BuildCalibration()
    {
        var page = new TabPage("Calibration") { Padding = new Padding(12), BackColor = UiTheme.Background };

        var conf = Group("Calibration Configuration", 940, 170);
        var t = Grid(conf);
        var forceRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        forceRow.Controls.AddRange(new Control[] { _refForce, _refForceUnit });
        Row(t, "Calibration Reference Force:", forceRow);
        Row(t, "Smaller Diameter Reference Calibration (mm):", _smallRef);
        Row(t, "Bigger Diameter Reference Calibration (mm):", _bigRef);

        var auto = Group("Automatic Calibration", 940, 90);
        auto.Controls.Add(new Label
        {
            Text = "The old serial calibrator is not used: the S7-1200 measures force and diameter. " +
                   "Record each calibration (date, certificate) in Diagnostics > Calibration and Maintenance.",
            Dock = DockStyle.Fill, ForeColor = Color.DimGray, Padding = new Padding(8),
        });

        var unit = Group("Unit For Strength Calibration (also used for the Standards)", 940, 80);
        var unitFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(8) };
        unitFlow.Controls.AddRange(_units);
        unit.Controls.Add(unitFlow);
        foreach (var r in _units)
            r.CheckedChanged += (_, _) =>
            {
                if (!r.Checked) return;
                _refForceUnit.Text = Unit;
                _fired.RefreshUnit();
                _reduced.RefreshUnit();
            };

        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        flow.Controls.AddRange(new Control[] { conf, auto, unit });
        page.Controls.Add(flow);
        return page;
    }

    private TabPage BuildParameters()
    {
        var page = new TabPage("Parameters") { Padding = new Padding(12), BackColor = UiTheme.Background };
        var common = Group("Common Parameters", 940, 300);
        var t = Grid(common);
        Row(t, "Strength Calibration Tare (div):", _tare);
        Row(t, "Strength Calibration Factor (unit/div):", _factor);
        Row(t, "Diameter Calibration Factor A (mm/div):", _diaA);
        Row(t, "Diameter Calibration Factor B (div):", _diaB);
        Row(t, "Last Strength Calibration Date:", _lastForce);
        Row(t, "Last Diameter Calibration Date:", _lastDia);

        var note = new Label
        {
            Text = "TODO [TO CONFIRM]: in the new system the PLC scales the load cell and the diameter sensor. These factors are kept " +
                   "here as the calibration record (copy them from the PLC / calibration certificate). Raw A/D values: Diagnostics > Inputs and Outputs.",
            Width = 940, Height = 60, ForeColor = Color.DimGray,
        };
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        flow.Controls.AddRange(new Control[] { common, note });
        page.Controls.Add(flow);
        return page;
    }

    // ------------------------------------------------------------------ Load / save

    private void LoadValues()
    {
        _serial.Text = _cfg.MachineSerialNumber;
        Set(_calDays, _cfg.DaysUntilNewCalibration);
        Set(_forceCalDays, _cfg.ForceCalibrationDays);
        _folder.Text = _settings.DataFolder;
        _folder.PlaceholderText = DataFolders.DefaultRoot();
        _autoSave.Checked = _cfg.AutomaticSaving;
        _subFolders[(int)_cfg.SubFolders].Checked = true;

        foreach (var r in _units) r.Checked = r.Text == StrengthUnits.Normalize(_cfg.StandardsUnit);
        _refForceUnit.Text = Unit;
        _fired.Load(_cfg.Fired);
        _reduced.Load(_cfg.Reduced);

        Set(_refForce, _cfg.CalibrationReferenceForce);
        Set(_smallRef, _cfg.SmallerReferenceDiameter);
        Set(_bigRef, _cfg.BiggerReferenceDiameter);

        Set(_tare, _cfg.StrengthTareDiv);
        Set(_factor, _cfg.StrengthFactorPerDiv);
        Set(_diaA, _cfg.DiameterFactorA);
        Set(_diaB, _cfg.DiameterFactorB);
        var items = _maintenance.Items;
        _lastForce.Text = items.FirstOrDefault(i => i.Name == MaintenanceStore.ForceCalibration)?.LastDone?.ToString("G") ?? "never";
        _lastDia.Text = items.FirstOrDefault(i => i.Name == MaintenanceStore.DiameterCalibration)?.LastDone?.ToString("G") ?? "never";
    }

    private bool Apply()
    {
        var folder = _folder.Text.Trim();
        if (folder.Length > 0 && !Path.IsPathFullyQualified(folder))
        {
            MessageBox.Show(this, "The destination folder must be a full path, e.g. D:\\CCS_Data.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        if (_diagPassword.Text.Length > 0)
        {
            var rule = Core.Security.UserStore.CheckPasswordRules(_diagPassword.Text, AppSession.UserName);
            if (rule is not null)
            {
                MessageBox.Show(this, rule, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            NewPassword = _diagPassword.Text;
        }
        _cfg.MachineSerialNumber = _serial.Text.Trim();
        _cfg.DaysUntilNewCalibration = (int)_calDays.Value;
        _cfg.ForceCalibrationDays = (int)_forceCalDays.Value;
        _cfg.AutomaticSaving = _autoSave.Checked;
        _cfg.SubFolders = (SubFolderMode)Array.FindIndex(_subFolders, r => r.Checked);
        _cfg.StandardsUnit = Unit;
        _cfg.Fired = _fired.Read();
        _cfg.Reduced = _reduced.Read();
        _cfg.CalibrationReferenceForce = (double)_refForce.Value;
        _cfg.SmallerReferenceDiameter = (double)_smallRef.Value;
        _cfg.BiggerReferenceDiameter = (double)_bigRef.Value;
        _cfg.StrengthTareDiv = (double)_tare.Value;
        _cfg.StrengthFactorPerDiv = (double)_factor.Value;
        _cfg.DiameterFactorA = (double)_diaA.Value;
        _cfg.DiameterFactorB = (double)_diaB.Value;

        var errors = _cfg.Validate();
        if (errors.Count > 0)
        {
            MessageBox.Show(this, string.Join(Environment.NewLine, errors), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ Layout helpers

    internal static NumericUpDown Num(decimal min, decimal max, int decimals, bool highlight = false) => new()
    {
        Minimum = min,
        Maximum = max,
        DecimalPlaces = decimals,
        Increment = decimals == 0 ? 1 : (decimal)Math.Pow(10, -Math.Min(decimals, 2)),
        Width = 120,
        TextAlign = HorizontalAlignment.Right,
        BackColor = highlight ? Highlight : SystemColors.Window,
    };

    internal static void Set(NumericUpDown n, double v) =>
        n.Value = Math.Clamp((decimal)v, n.Minimum, n.Maximum);

    private static GroupBox Group(string title, int width, int height) =>
        new() { Text = title, Width = width, Height = height, Margin = new Padding(4, 4, 4, 10) };

    private static TableLayoutPanel Grid(Control parent)
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 340));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        parent.Controls.Add(t);
        return t;
    }

    internal static void Row(TableLayoutPanel t, string label, Control control)
    {
        t.RowCount++;
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(3, 8, 3, 3) }, 0, t.RowCount - 1);
        control.Margin = new Padding(3, 4, 3, 4);
        t.Controls.Add(control, 1, t.RowCount - 1);
    }
}

/// <summary>One pellet standard group box (Fired Pellet / Reduced Pellet) on the Standards tab.</summary>
internal sealed class StandardEditor : GroupBox
{
    private readonly Func<string> _unit;
    private readonly CheckBox _iso = new() { Text = "Use ISO4700:1996", AutoSize = true };
    private readonly NumericUpDown _min = ConfigurationForm.Num(0, 100000, 0);
    private readonly NumericUpDown _max = ConfigurationForm.Num(1, 100000, 0);
    private readonly NumericUpDown _time = ConfigurationForm.Num(1, 60000, 0);
    private readonly NumericUpDown _drop = ConfigurationForm.Num(0, 100000, 0);
    private readonly NumericUpDown _minDia = ConfigurationForm.Num(0, 100, 2);
    private readonly NumericUpDown _maxDia = ConfigurationForm.Num(0, 100, 2);
    private readonly NumericUpDown _minSpeed = ConfigurationForm.Num(0, 1000, 0);
    private readonly NumericUpDown _maxSpeed = ConfigurationForm.Num(0, 1000, 0);
    private readonly NumericUpDown _speed = ConfigurationForm.Num(0, 1000, 1);
    private readonly NumericUpDown _analysis = ConfigurationForm.Num(0, 60000, 0);
    private readonly Label[] _unitLabels;

    public StandardEditor(string title, Func<string> unit)
    {
        _unit = unit;
        Text = title;
        Width = 460;
        Height = 520;
        Margin = new Padding(4, 4, 14, 4);

        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(8, 4, 8, 4) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        Controls.Add(t);

        var minL = new Label { AutoSize = true, Margin = new Padding(3, 8, 3, 3) };
        var maxL = new Label { AutoSize = true, Margin = new Padding(3, 8, 3, 3) };
        var dropL = new Label { AutoSize = true, Margin = new Padding(3, 8, 3, 3) };
        _unitLabels = [minL, maxL, dropL];

        void Row(Control label, Control c)
        {
            t.RowCount++;
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(label, 0, t.RowCount - 1);
            c.Margin = new Padding(3, 4, 3, 4);
            t.Controls.Add(c, 1, t.RowCount - 1);
        }
        Label L(string s) => new() { Text = s, AutoSize = true, Margin = new Padding(3, 8, 3, 3) };

        t.RowCount++;
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(_iso, 0, 0);
        Row(minL, _min);
        Row(maxL, _max);
        Row(L("Time After Peak Detection (ms):"), _time);
        Row(dropL, _drop);
        Row(L("Minimum Pellet Diameter (mm):"), _minDia);
        Row(L("Maximum Pellet Diameter (mm):"), _maxDia);
        Row(L("Minimum Test Speed (mm/min):"), _minSpeed);
        Row(L("Maximum Test Speed (mm/min):"), _maxSpeed);
        Row(L("Test Speed set point (mm/min):"), _speed);
        Row(L("Analysis Time After Crush (ms):"), _analysis);

        _iso.CheckedChanged += (_, _) =>
        {
            if (_iso.Checked)
            {
                ConfigurationForm.Set(_minDia, PelletStandard.IsoMinDiameter);
                ConfigurationForm.Set(_maxDia, PelletStandard.IsoMaxDiameter);
                ConfigurationForm.Set(_minSpeed, PelletStandard.IsoMinSpeed);
                ConfigurationForm.Set(_maxSpeed, PelletStandard.IsoMaxSpeed);
                ConfigurationForm.Set(_speed, Math.Clamp((double)_speed.Value, PelletStandard.IsoMinSpeed, PelletStandard.IsoMaxSpeed));
            }
            _minDia.Enabled = _maxDia.Enabled = _minSpeed.Enabled = _maxSpeed.Enabled = !_iso.Checked;
        };
        RefreshUnit();
    }

    public void RefreshUnit()
    {
        var u = _unit();
        _unitLabels[0].Text = $"Minimum Value ({u}):";
        _unitLabels[1].Text = $"Maximum Value ({u}):";
        _unitLabels[2].Text = $"Drop After Peak Detection ({u}):";
    }

    public void Load(PelletStandard s)
    {
        ConfigurationForm.Set(_min, s.MinimumValue);
        ConfigurationForm.Set(_max, s.MaximumValue);
        ConfigurationForm.Set(_time, s.TimeAfterPeakMs);
        ConfigurationForm.Set(_drop, s.DropAfterPeak);
        ConfigurationForm.Set(_minDia, s.MinPelletDiameter);
        ConfigurationForm.Set(_maxDia, s.MaxPelletDiameter);
        ConfigurationForm.Set(_minSpeed, s.MinTestSpeed);
        ConfigurationForm.Set(_maxSpeed, s.MaxTestSpeed);
        ConfigurationForm.Set(_speed, s.TestSpeed);
        ConfigurationForm.Set(_analysis, s.AnalysisTimeAfterCrushMs);
        _iso.Checked = s.UseIso4700;
    }

    public PelletStandard Read() => new()
    {
        UseIso4700 = _iso.Checked,
        MinimumValue = (double)_min.Value,
        MaximumValue = (double)_max.Value,
        TimeAfterPeakMs = (double)_time.Value,
        DropAfterPeak = (double)_drop.Value,
        MinPelletDiameter = (double)_minDia.Value,
        MaxPelletDiameter = (double)_maxDia.Value,
        MinTestSpeed = (double)_minSpeed.Value,
        MaxTestSpeed = (double)_maxSpeed.Value,
        TestSpeed = (double)_speed.Value,
        AnalysisTimeAfterCrushMs = (double)_analysis.Value,
    };
}
