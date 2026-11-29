using System.Net;
using PelletTester.Core.Integration;
using PelletTester.Core.Storage;

namespace PelletTester.Forms;

/// <summary>PLC IP, folders, simulation mode, printing and password (password protected).</summary>
internal sealed class SettingsForm : DialogBase
{
    private readonly AppSettings _settings;
    private readonly TextBox _ip;
    private readonly NumericUpDown _rack, _slot, _poll;
    private readonly TextBox _folder;
    private readonly CheckBox _simulation, _simFast, _autoPrint, _charts;
    private readonly TextBox _company;
    private readonly CheckBox _limsEnabled, _limsCompletedOnly;
    private readonly TextBox _limsFolder, _limsUrl, _limsInstrument, _limsMethod;
    private readonly ComboBox _limsFormat;
    private readonly TextBox _backupFolder;
    private readonly NumericUpDown _backupHours, _backupKeep, _warnDays, _logoff;

    public SettingsForm(AppSettings current) : base("Settings", 680)
    {
        _settings = current.Clone();

        AddSection("PLC (Siemens S7-1200)");
        _ip = AddRow("PLC IP address", new TextBox { Text = _settings.PlcIp });
        _rack = AddRow("Rack", Number(0, 7, 0, _settings.PlcRack));
        _slot = AddRow("Slot", Number(0, 31, 0, _settings.PlcSlot));
        _poll = AddRow("Poll interval (ms)", Number(50, 2000, 0, _settings.PollIntervalMs, 50));

        AddSection("Simulation");
        _simulation = AddRow("Simulation mode", new CheckBox { Text = "Use simulated machine (no PLC)", Checked = _settings.SimulationMode });
        _simFast = AddRow("Simulation speed", new CheckBox { Text = "Fast (0.1 s per pellet)", Checked = _settings.SimulationFast });

        AddSection("Data and reports");
        var folderPanel = new TableLayoutPanel { ColumnCount = 2, Height = 36, Dock = DockStyle.Fill };
        folderPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        folderPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        _folder = new TextBox { Text = _settings.DataFolder, PlaceholderText = DataFolders.DefaultRoot(), Dock = DockStyle.Fill };
        var browse = new Button { Text = "Browse...", Dock = DockStyle.Fill };
        browse.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog { SelectedPath = _settings.ResolvedDataFolder, ShowNewFolderButton = true };
            if (dlg.ShowDialog(this) == DialogResult.OK) _folder.Text = dlg.SelectedPath;
        };
        folderPanel.Controls.Add(_folder, 0, 0);
        folderPanel.Controls.Add(browse, 1, 0);
        AddRow("Data folder", folderPanel);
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

        AddSection("Reminders and security");
        _warnDays = AddRow("Maintenance warning (days before)", Number(0, 90, 0, _settings.MaintenanceWarnDays));
        _logoff = AddRow("Auto log-off (minutes, 0 = never)", Number(0, 480, 0, _settings.AutoLogoffMinutes));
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

        var folder = _folder.Text.Trim();
        if (folder.Length > 0 && !Path.IsPathFullyQualified(folder))
        {
            Error("The data folder must be a full path, e.g. D:\\CCM_Data.");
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
        _settings.SimulationMode = _simulation.Checked;
        _settings.SimulationFast = _simFast.Checked;
        _settings.DataFolder = folder;
        _settings.CompanyName = string.IsNullOrWhiteSpace(_company.Text) ? Core.Reports.ReportOptions.DefaultCompanyLine : _company.Text.Trim();
        _settings.AutoPrint = _autoPrint.Checked;
        _settings.IncludeChartsInPdf = _charts.Checked;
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
        _settings.AutoLogoffMinutes = (int)_logoff.Value;
        return true;
    }
}
