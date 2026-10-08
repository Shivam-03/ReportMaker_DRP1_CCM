using System.Net;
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
    private readonly TextBox _newPassword, _confirmPassword;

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

        AddSection("Engineer password (leave empty to keep)");
        _newPassword = AddRow("New password", new TextBox { UseSystemPasswordChar = true });
        _confirmPassword = AddRow("Confirm password", new TextBox { UseSystemPasswordChar = true });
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

        if (_newPassword.Text.Length > 0 || _confirmPassword.Text.Length > 0)
        {
            if (_newPassword.Text != _confirmPassword.Text)
            {
                Error("The two passwords are different.");
                return false;
            }
            if (_newPassword.Text.Length < 4)
            {
                Error("The password must have at least 4 characters.");
                return false;
            }
            _settings.PasswordHash = AppSettings.HashPassword(_newPassword.Text);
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
        return true;
    }
}
