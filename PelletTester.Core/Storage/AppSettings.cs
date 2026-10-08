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

    // ---- Simulation
    public bool SimulationMode { get; set; }
    public bool SimulationFast { get; set; }

    // ---- Folders / output
    /// <summary>Empty = default (D:\CCM_Data, or C:\CCM_Data if D: is missing).</summary>
    public string DataFolder { get; set; } = "";
    public bool AutoPrint { get; set; }
    public bool IncludeChartsInPdf { get; set; }
    public string CompanyName { get; set; } = ReportOptions.DefaultCompanyLine;

    // ---- Security
    /// <summary>SHA-256 hex hash of the engineer password (default "ccm1234").</summary>
    public string PasswordHash { get; set; } = HashPassword(DefaultPassword);

    // ---- Remembered values
    public TestParameters Parameters { get; set; } = new();
    public List<string> ClientHistory { get; set; } = [];
    public List<string> OperatorHistory { get; set; } = [];
    public string LastClient { get; set; } = "";
    public string LastOperator { get; set; } = "";
    public string LastPelletType { get; set; } = "Fired";
    public string LastSampleId { get; set; } = "";
    public int LastNumberOfPellets { get; set; } = TestHeader.DefaultPellets;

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
