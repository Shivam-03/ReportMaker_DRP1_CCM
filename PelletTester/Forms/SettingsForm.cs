using System.Net;
using PelletTester.Core.Integration;
using PelletTester.Core.Storage;

namespace PelletTester.Forms;

/// <summary>PLC connection, reports, LIMS, backup and security settings (Administrator).</summary>
internal sealed class SettingsForm : DialogBase
{
    private readonly AppSettings _settings;
    private readonly TextBox _ip;
    private readonly NumericUpDown _rack, _slot, _poll;
    private readonly CheckBox _autoPrint, _charts;
    private readonly TextBox _company;
    private readonly CheckBox _limsEnabled, _limsCompletedOnly;
    private readonly TextBox _limsFolder, _limsUrl, _limsInstrument, _limsMethod;
    private readonly ComboBox _limsFormat;
    private readonly TextBox _backupFolder;
    private readonly NumericUpDown _backupHours, _backupKeep, _warnDays;
    private readonly CheckBox _pulseEnabled, _targetEnabled;
    private readonly ComboBox _interface;
    private readonly TextBox _alive;
    private readonly ComboBox _forceUnit;
    private readonly TextBox _stopAddress, _resetAddress;
    private readonly TextBox _targetAddress;
    private readonly TextBox _pulseAddress;
    private readonly NumericUpDown _pulseMs;

    public SettingsForm(AppSettings current) : base("Settings", 680)
    {
        _settings = current.Clone();

        AddSection("PLC (Siemens S7-1200)");
        _ip = AddRow("PLC IP address", new TextBox { Text = _settings.PlcIp });
        _rack = AddRow("Rack", Number(0, 7, 0, _settings.PlcRack));
        _slot = AddRow("Slot", Number(0, 31, 0, _settings.PlcSlot));
        _poll = AddRow("Poll interval (ms)", Number(50, 2000, 0, _settings.PollIntervalMs, 50));
        _interface = AddRow("PLC program", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        _interface.Items.AddRange(new object[] { "Site merker tags (%M, PLCTags.xlsx)", "PelletForce DB10 / DB11 blocks" });
        _interface.SelectedIndex = _settings.PlcInterface == Core.Plc.PlcInterface.MerkerTags ? 0 : 1;
        _forceUnit = AddRow("Force unit sent by the PLC", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        _forceUnit.Items.AddRange(new object[] { "kgf (converted x 0.980665 to daN)", "daN (no conversion)" });
        _forceUnit.SelectedIndex = Core.Reports.StrengthUnits.Normalize(_settings.PlcForceUnit) == Core.Reports.StrengthUnits.DaN ? 1 : 0;
        _alive = AddRow("PLC running bit (always ON)", new TextBox { Text = _settings.PlcAliveBit, PlaceholderText = "%M1.2 (empty = no check)" });

        AddSection("New Test -> PLC (tags Pellet_Target_N and Start_Test)");
        _targetEnabled = AddRow("Number of pellets", new CheckBox { Text = "Write the Number of Pellets to the PLC", Checked = _settings.PelletTargetEnabled });
        _targetAddress = AddRow("Number of pellets address", new TextBox { Text = _settings.PelletTargetAddress, PlaceholderText = "%MW122" });
        _pulseEnabled = AddRow("Pulse at New Test", new CheckBox { Text = "Send one pulse when New Test is confirmed", Checked = _settings.StartPulseEnabled });
        _pulseAddress = AddRow("Pulse address", new TextBox { Text = _settings.StartPulseAddress, PlaceholderText = "%M4.2" });
        _pulseMs = AddRow("Pulse length (ms)", Number(50, 10000, 0, _settings.StartPulseMs, 50));
        _stopAddress = AddRow("STOP TEST pulse address", new TextBox { Text = _settings.StopPulseAddress, PlaceholderText = "%M4.3" });
        _resetAddress = AddRow("Alarm reset pulse address", new TextBox { Text = _settings.ResetPulseAddress, PlaceholderText = "%M4.4" });


        AddSection("Reports (data folder: Diagnostics > Configuration > General)");
        _company = AddRow("Report header line", new TextBox { Text = _settings.CompanyName, MaxLength = 90 });
        _autoPrint = AddRow("Auto print", new CheckBox { Text = "Print the report automatically when a test completes", Checked = _settings.AutoPrint });
        _charts = AddRow("Charts in PDF", new CheckBox { Text = "Include charts in PDF", Checked = _settings.IncludeChartsInPdf });

        AddSection("LIMS connection");
        _limsEnabled = AddRow("LIMS export", new CheckBox { Text = "Send each finished test to the LIMS", Checked = _settings.Lims.Enabled });
        _limsFolder = AddRow("LIMS import folder", new TextBox { Text = _settings.Lims.ExportFolder, PlaceholderText = @"\\lims-server\import\ccm" });
        _limsFormat = AddRow("File format", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        _limsFormat.Items.AddRange(Enum.GetNames<LimsFormat>());
        _limsFormat.SelectedItem = _settings.Lims.Format.ToString();
        _limsUrl = AddRow("HTTP endpoint (optional)", new TextBox { Text = _settings.Lims.HttpUrl, PlaceholderText = "https://lims/api/ccm" });
        _limsInstrument = AddRow("Instrument ID", new TextBox { Text = _settings.Lims.InstrumentId });
        _limsMethod = AddRow("Method code", new TextBox { Text = _settings.Lims.MethodCode });
        _limsCompletedOnly = AddRow("Aborted tests", new CheckBox { Text = "Send completed tests only", Checked = _settings.Lims.CompletedOnly });

        AddSection("Backup");
        _backupFolder = AddRow("Backup folder", new TextBox { Text = _settings.BackupFolder, PlaceholderText = Path.Combine(_settings.ResolvedDataFolder, "Backup") });
        _backupHours = AddRow("Automatic backup every (h)", Number(0, 720, 0, _settings.BackupIntervalHours));
        _backupKeep = AddRow("Keep last backups", Number(1, 365, 0, _settings.BackupKeepCount));

        AddSection("Reminders");
        _warnDays = AddRow("Maintenance warning (days before)", Number(0, 90, 0, _settings.MaintenanceWarnDays));
    }

    /// <summary>The edited settings (a copy - only valid after OK).</summary>
    public AppSettings Settings => _settings;

    protected override bool ValidateAndApply()
    {
        var ip = _ip.Text.Trim();
        if (!IPAddress.TryParse(ip, out var addr) || addr.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            Error("Enter a valid IPv4 address, e.g. 192.168.0.1.");
            return false;
        }


        if (!Core.Plc.PlcBitAddress.TryParse(_pulseAddress.Text, out var pulse))
        {
            Error("Start pulse address: use a merker like %M4.2 or a data block bit like DB10.DBX0.0.");
            return false;
        }

        if (!Core.Plc.PlcBitAddress.TryParse(_stopAddress.Text, out var stop))
        {
            Error("STOP TEST pulse address: use a merker like %M4.3.");
            return false;
        }

        if (!Core.Plc.PlcBitAddress.TryParse(_resetAddress.Text, out var reset))
        {
            Error("Alarm reset pulse address: use a merker like %M4.4.");
            return false;
        }

        Core.Plc.PlcBitAddress? alive = null;
        if (_alive.Text.Trim().Length > 0 && !Core.Plc.PlcBitAddress.TryParse(_alive.Text, out alive))
        {
            Error("PLC running bit: use a merker like %M1.2, or leave it empty.");
            return false;
        }

        if (!Core.Plc.PlcWordAddress.TryParse(_targetAddress.Text, out var target))
        {
            Error("Number of pellets address: use a merker word like %MW122 or a data block word like DB10.DBW6.");
            return false;
        }

        var limsUrl = _limsUrl.Text.Trim();
        if (limsUrl.Length > 0 && !(Uri.TryCreate(limsUrl, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)))
        {
            Error("The LIMS HTTP endpoint must be a full http:// or https:// address (or empty).");
            return false;
        }
        if (_limsEnabled.Checked && _limsFolder.Text.Trim().Length == 0 && limsUrl.Length == 0)
        {
            Error("LIMS export needs an import folder or an HTTP endpoint.");
            return false;
        }

        _settings.PlcIp = ip;
        _settings.PlcRack = (short)_rack.Value;
        _settings.PlcSlot = (short)_slot.Value;
        _settings.PollIntervalMs = (int)_poll.Value;
        _settings.PlcAliveBit = alive?.ToString() ?? "";
        _settings.StopPulseAddress = stop!.ToString();
        _settings.ResetPulseAddress = reset!.ToString();
        _settings.PlcForceUnit = _forceUnit.SelectedIndex == 1 ? Core.Reports.StrengthUnits.DaN : Core.Reports.StrengthUnits.Kgf;
        _settings.PlcInterface = _interface.SelectedIndex == 0 ? Core.Plc.PlcInterface.MerkerTags : Core.Plc.PlcInterface.DataBlocks;
        _settings.CompanyName = string.IsNullOrWhiteSpace(_company.Text) ? Core.Reports.ReportOptions.DefaultCompanyLine : _company.Text.Trim();
        _settings.AutoPrint = _autoPrint.Checked;
        _settings.IncludeChartsInPdf = _charts.Checked;
        _settings.PelletTargetEnabled = _targetEnabled.Checked;
        _settings.PelletTargetAddress = target!.ToString();
        _settings.StartPulseEnabled = _pulseEnabled.Checked;
        _settings.StartPulseAddress = pulse!.ToString();
        _settings.StartPulseMs = (int)_pulseMs.Value;
        _settings.Lims.Enabled = _limsEnabled.Checked;
        _settings.Lims.ExportFolder = _limsFolder.Text.Trim();
        _settings.Lims.Format = Enum.Parse<LimsFormat>((string)_limsFormat.SelectedItem!);
        _settings.Lims.HttpUrl = limsUrl;
        _settings.Lims.InstrumentId = _limsInstrument.Text.Trim();
        _settings.Lims.MethodCode = _limsMethod.Text.Trim();
        _settings.Lims.CompletedOnly = _limsCompletedOnly.Checked;
        _settings.BackupFolder = _backupFolder.Text.Trim();
        _settings.BackupIntervalHours = (int)_backupHours.Value;
        _settings.BackupKeepCount = (int)_backupKeep.Value;
        _settings.MaintenanceWarnDays = (int)_warnDays.Value;
        return true;
    }
}
