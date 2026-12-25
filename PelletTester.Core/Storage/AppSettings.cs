using System.Security.Cryptography;
using System.Text;
using PelletTester.Core.Models;
using PelletTester.Core.Reports;

namespace PelletTester.Core.Storage;

/// <summary>Application settings, stored in %ProgramData%\PelletTester\settings.json (spec 7.3).</summary>
public sealed class AppSettings
{
    public const string DefaultPassword = "ccm1234";

    // ---- PLC
    public string PlcIp { get; set; } = "192.168.0.1";
    public short PlcRack { get; set; }
    public short PlcSlot { get; set; } = 1;
    public int PollIntervalMs { get; set; } = 200;

    /// <summary>Site merker program (PLCTags.xlsx) or PelletTester DB10/DB11 blocks.</summary>
    public Plc.PlcInterface PlcInterface { get; set; } = Plc.PlcInterface.MerkerTags;

    /// <summary>Merker mode: bit that is always TRUE while the PLC runs (empty = not checked).</summary>
    public string PlcAliveBit { get; set; } = Plc.PlcAddresses.PlcAliveBit;

    /// <summary>Unit of the force values the PLC sends (site program: kgf). Converted to daN in the PC.</summary>
    public string PlcForceUnit { get; set; } = Reports.StrengthUnits.Kgf;

    /// <summary>Factor from the PLC force unit to daN (kgf: 0.980665).</summary>
    public double PlcForceToDaN => Reports.StrengthUnits.ToDaN(1.0, PlcForceUnit);

    // ---- Folders / output
    /// <summary>Empty = default (D:\CCM_Data, or C:\CCM_Data if D: is missing).</summary>
    public string DataFolder { get; set; } = "";
    public bool AutoPrint { get; set; }
    public bool IncludeChartsInPdf { get; set; }
    public string CompanyName { get; set; } = ReportOptions.DefaultCompanyLine;

    // ---- Start pulse (PLC tag "Start_Test" %M4.2, "One Pulse at start")
    /// <summary>Send one pulse to the PLC when a New Test is confirmed.</summary>
    public bool StartPulseEnabled { get; set; } = true;

    /// <summary>PLC bit for the pulse, e.g. %M4.2 or DB10.DBX0.0.</summary>
    public string StartPulseAddress { get; set; } = Plc.PlcAddresses.StartTestPulse;

    /// <summary>How long the bit stays TRUE (ms). Must be longer than the PLC scan time.</summary>
    public int StartPulseMs { get; set; } = 500;

    /// <summary>PLC bit pulsed by the STOP TEST button (site tag Stop_test %M4.3).</summary>
    public string StopPulseAddress { get; set; } = Plc.PlcAddresses.StopTestPulse;

    /// <summary>PLC bit pulsed by Acknowledge / Reset Alarm (site tag Reset %M4.4).</summary>
    public string ResetPulseAddress { get; set; } = Plc.PlcAddresses.ResetPulse;

    // ---- Number of pellets (PLC tag "Pellet_Target_N" %MW122)
    /// <summary>Write the Number of Pellets of New Test to the PLC before the start pulse.</summary>
    public bool PelletTargetEnabled { get; set; } = true;

    /// <summary>PLC Int for the number of pellets, e.g. %MW122 or DB10.DBW6.</summary>
    public string PelletTargetAddress { get; set; } = Plc.PlcAddresses.PelletTargetWord;

    // ---- Machine configuration (old Diagnostics > Configuration)
    public MachineConfiguration Configuration { get; set; } = new();

    // ---- LIMS
    public Integration.LimsSettings Lims { get; set; } = new();

    // ---- Backup
    /// <summary>Backup destination (e.g. a network share or second disk). Empty = {DataFolder}\Backup.</summary>
    public string BackupFolder { get; set; } = "";

    /// <summary>Automatic backup interval in hours (0 = off).</summary>
    public int BackupIntervalHours { get; set; } = 24;

    public int BackupKeepCount { get; set; } = 30;

    // ---- Calibration / maintenance
    /// <summary>Days before a due date when the reminder starts.</summary>
    public int MaintenanceWarnDays { get; set; } = 14;

    // ---- Security
    /// <summary>Log off automatically after this many minutes without mouse / keyboard input (0 = never, never during a test).</summary>
    public int AutoLogoffMinutes { get; set; } = 30;

    /// <summary>Legacy engineer password hash (version 1.0). Replaced by user accounts; kept so old settings files load.</summary>
    public string PasswordHash { get; set; } = HashPassword(DefaultPassword);

    // ---- Remembered values
    public TestParameters Parameters { get; set; } = new();
    public List<string> ClientHistory { get; set; } = [];
    public List<string> OperatorHistory { get; set; } = [];
    public string LastClient { get; set; } = "";
    public string LastOperator { get; set; } = "";
    public string LastPelletType { get; set; } = "Fired";
    public string LastSampleId { get; set; } = "";
    public string LastUnit { get; set; } = "daN";
    public string LastLoginUser { get; set; } = "";
    public int LastNumberOfPellets { get; set; } = TestHeader.DefaultPellets;

    public string ResolvedBackupFolder => string.IsNullOrWhiteSpace(BackupFolder) ? Path.Combine(ResolvedDataFolder, "Backup") : BackupFolder;

    public string ResolvedDataFolder => string.IsNullOrWhiteSpace(DataFolder) ? DataFolders.DefaultRoot() : DataFolder;

    /// <summary>Deep copy (used by the Settings dialog so Cancel leaves the settings unchanged).</summary>
    public AppSettings Clone() =>
        System.Text.Json.JsonSerializer.Deserialize<AppSettings>(
            System.Text.Json.JsonSerializer.Serialize(this, JsonDefaults.Options), JsonDefaults.Options)!;

    public static string HashPassword(string password)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(password));
        return Convert.ToHexString(hash);
    }

    public bool CheckPassword(string password) =>
        string.Equals(HashPassword(password), PasswordHash, StringComparison.OrdinalIgnoreCase);

    /// <summary>Remembers last-used Client / Operator / Pellet type (and keeps a short history for the drop-downs).</summary>
    public void RememberHeader(TestHeader h)
    {
        LastClient = h.Client;
        LastOperator = h.Operator;
        LastPelletType = h.PelletType;
        LastSampleId = h.SampleId;
        LastUnit = h.Unit;
        LastNumberOfPellets = h.NumberOfPellets;
        AddHistory(ClientHistory, h.Client);
        AddHistory(OperatorHistory, h.Operator);
    }

    private static void AddHistory(List<string> list, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        list.RemoveAll(v => string.Equals(v, value, StringComparison.OrdinalIgnoreCase));
        list.Insert(0, value.Trim());
        if (list.Count > 20) list.RemoveRange(20, list.Count - 20);
    }
}
