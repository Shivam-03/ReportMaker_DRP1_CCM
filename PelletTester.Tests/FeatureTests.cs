using ClosedXML.Excel;
using PelletTester.Core.Export;
using PelletTester.Core.Integration;
using PelletTester.Core.Maintenance;
using PelletTester.Core.Models;
using PelletTester.Core.Security;
using PelletTester.Core.Storage;

namespace PelletTester.Tests;

public sealed class FeatureTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("pt-feat-");

    public void Dispose() => _dir.Delete(true);

    private string P(params string[] parts) => Path.Combine([_dir.FullName, .. parts]);

    // ------------------------------------------------------------------ Users

    [Fact]
    public void Users_DefaultAdmin_MustChangePassword_ThenLogsIn()
    {
        var store = new UserStore(P("users.json"));
        var now = DateTime.Now;
        Assert.Equal(LoginResult.MustChangePassword, store.Login("admin", "ccm1234", now, out var admin));
        Assert.Equal(UserRole.Administrator, admin!.Role);

        store.SetPassword("admin", "NewPass#1", mustChange: false);
        var reloaded = new UserStore(P("users.json"));
        Assert.Equal(LoginResult.Success, reloaded.Login("ADMIN", "NewPass#1", now, out _));
        Assert.Equal(LoginResult.WrongCredentials, reloaded.Login("admin", "ccm1234", now, out _));
        Assert.DoesNotContain("NewPass#1", File.ReadAllText(P("users.json")));
    }

    [Fact]
    public void Users_LockAfterFiveWrongPasswords()
    {
        var store = new UserStore(P("users.json"));
        var now = DateTime.Now;
        for (int i = 0; i < 4; i++)
            Assert.Equal(LoginResult.WrongCredentials, store.Login("admin", "x", now, out _));
        Assert.Equal(LoginResult.Locked, store.Login("admin", "x", now, out _));
        Assert.Equal(LoginResult.Locked, store.Login("admin", "ccm1234", now, out _));
        Assert.Equal(LoginResult.MustChangePassword, store.Login("admin", "ccm1234", now + UserStore.LockTime + TimeSpan.FromSeconds(1), out _));
    }

    [Fact]
    public void Users_RolesAndLastAdminProtection()
    {
        var store = new UserStore(P("users.json"));
        store.AddUser("op1", "Operator One", UserRole.Operator, "start123");
        Assert.True(UserRole.Operator.Allows(Permission.RunTest));
        Assert.False(UserRole.Operator.Allows(Permission.EditParameters));
        Assert.True(UserRole.Supervisor.Allows(Permission.EditParameters));
        Assert.False(UserRole.Supervisor.Allows(Permission.ManageUsers));
        Assert.True(UserRole.Administrator.Allows(Permission.ManageUsers));
        Assert.Throws<InvalidOperationException>(() => store.UpdateUser("admin", "Administrator", UserRole.Operator, true));
        Assert.Throws<ArgumentException>(() => store.AddUser("op1", "dup", UserRole.Operator, "start123"));
    }

    // ------------------------------------------------------------------ Audit trail

    [Fact]
    public void AuditTrail_WritesReadsAndDetectsTampering()
    {
        var audit = new AuditTrail(P("Audit")) { CurrentUser = "admin" };
        audit.Write("Login");
        audit.Write("Parameters changed", "Delta 78 -> 80, \"quoted\"");
        audit.Write("Test started", "BSC #27", user: "op1");

        var entries = audit.Read(DateTime.Today, DateTime.Today);
        Assert.Equal(3, entries.Count);
        Assert.Equal("op1", entries[0].User);
        Assert.Contains(entries, e => e.Details == "Delta 78 -> 80, \"quoted\"");
        Assert.Single(audit.Read(DateTime.Today, DateTime.Today, text: "parameters"));
        Assert.Empty(audit.Verify());

        // Edit one line -> detected
        var file = audit.FileFor(DateTime.Now);
        var lines = File.ReadAllLines(file);
        lines[2] = lines[2].Replace("Delta 78", "Delta 99");
        File.WriteAllLines(file, lines);
        Assert.NotEmpty(new AuditTrail(P("Audit")).Verify());
    }

    // ------------------------------------------------------------------ Maintenance

    [Fact]
    public void Maintenance_CalibrationExpiry_AndPelletCounter()
    {
        var store = new MaintenanceStore(P("maintenance.json"));
        var now = new DateTime(2026, 11, 29);
        Assert.True(store.CalibrationExpired(now)); // never calibrated

        foreach (var cal in store.Items.Where(i => i.Kind == MaintenanceKind.Calibration))
            store.MarkDone(cal.Id, now.AddDays(-10), "admin", "CERT-1", "");
        Assert.False(store.CalibrationExpired(now));
        Assert.True(store.CalibrationExpired(now.AddDays(360)));
        // Force calibration every 6 months (182 days): done 10 days ago -> due in 172 days
        Assert.Equal(182, store.Items.First(i => i.Name == MaintenanceStore.ForceCalibration).IntervalDays);
        Assert.Contains(store.DueItems(now.AddDays(165)), d => d.Item.Name == MaintenanceStore.ForceCalibration && d.State == DueState.DueSoon);
        Assert.Contains(store.DueItems(now.AddDays(180)), d => d.Item.Name == MaintenanceStore.ForceCalibration && d.State == DueState.Overdue);

        var platen = store.Items.First(i => i.IntervalPellets > 0);
        store.MarkDone(platen.Id, now, "admin", "", "");
        store.AddPellets(50_000);
        var reloaded = new MaintenanceStore(P("maintenance.json"));
        Assert.Equal(50_000, reloaded.TotalPellets);
        Assert.Equal(DueState.Overdue, reloaded.Evaluate(reloaded.Items.First(i => i.Id == platen.Id), now).State);

        var snap = reloaded.Snapshot(now);
        Assert.Equal(now.AddDays(-10), snap.ForceCalibrated);
        Assert.False(snap.Expired);
    }

    // ------------------------------------------------------------------ Backup

    [Fact]
    public void Backup_CreateAndRestore()
    {
        var data = new DataFolders(P("data"));
        data.EnsureCreated();
        var store = new TestFileStore(data);
        var record = TestData.Record();
        var ccm = store.DefaultPathFor(record);
        store.Save(record, ccm);
        Directory.CreateDirectory(P("config"));
        File.WriteAllText(P("config", "settings.json"), "{}");

        var backup = new BackupService(data.Root, P("config")) { KeepCount = 2 };
        var info = backup.CreateBackup(P("backup"), new DateTime(2026, 1, 1, 10, 0, 0));
        backup.CreateBackup(P("backup"), new DateTime(2026, 1, 2, 10, 0, 0));
        backup.CreateBackup(P("backup"), new DateTime(2026, 1, 3, 10, 0, 0));
        Assert.Equal(2, backup.ListBackups(P("backup")).Count); // pruned

        File.Delete(ccm);
        var result = backup.Restore(backup.ListBackups(P("backup"))[0].Path, overwrite: false, includeConfig: false);
        Assert.True(File.Exists(ccm));
        Assert.True(result.FilesRestored >= 1);
        Assert.Equal(100, TestFileStore.Load(ccm).Results.Count);
        Assert.False(File.Exists(info.Path)); // the oldest one was deleted
    }

    // ------------------------------------------------------------------ History

    [Fact]
    public void History_ScanAndFilter_UsesIndexCache()
    {
        var data = new DataFolders(P("data"));
        data.EnsureCreated();
        var store = new TestFileStore(data);
        var a = TestData.Record();
        var b = TestData.Record(40);
        b.Header.Client = "OTHER";
        b.Header.Identification = "LOT 99";
        b.StartTime = b.Header.DateOfTest = new DateTime(2022, 3, 1, 8, 0, 0);
        store.Save(a, store.DefaultPathFor(a));
        store.Save(b, store.DefaultPathFor(b));
        store.SaveInProgress(a); // must not appear

        var history = new TestHistory(data.Tests);
        var all = history.Scan();
        Assert.Equal(2, all.Count);
        Assert.Equal(323.758, all.Single(s => s.Client == "ESI").Mean, 6);
        Assert.True(File.Exists(Path.Combine(data.Tests, TestHistory.IndexFileName)));

        Assert.Single(history.Search(new HistoryFilter { Client = "other" }));
        Assert.Single(history.Search(new HistoryFilter { Text = "lot 9" }));
        Assert.Single(history.Search(new HistoryFilter { From = new DateTime(2022, 1, 1) }));
        Assert.Single(history.Search(new HistoryFilter { IncludeAborted = false }));
        Assert.Equal(2, new TestHistory(data.Tests).Scan().Count); // from cache
    }

    // ------------------------------------------------------------------ LIMS + Excel

    [Fact]
    public async Task Lims_WritesJsonAndCsvAtomically_AndQueuesFailedPosts()
    {
        var settings = new LimsSettings
        {
            Enabled = true,
            ExportFolder = P("lims"),
            HttpUrl = "http://127.0.0.1:9/lims", // nothing listens on the discard port
        };
        var lims = new LimsExporter(settings, P("outbox"));
        var record = TestData.Record();
        var result = await lims.SendAsync(record, "C:/x/2021_11_24_12_23_TEST.ccm");

        Assert.False(result.Ok); // HTTP failed
        Assert.True(File.Exists(P("lims", "2021_11_24_12_23_TEST.json")));
        Assert.True(File.Exists(P("lims", "2021_11_24_12_23_TEST.csv")));
        Assert.Empty(Directory.GetFiles(P("lims"), "*.tmp"));
        Assert.Equal(1, lims.OutboxCount);
        var json = File.ReadAllText(P("lims", "2021_11_24_12_23_TEST.json"));
        Assert.Contains("\"meanDaN\": 323.76", json);
        Assert.Contains("\"sampleId\": \"IOP\"", json);

        var aborted = TestData.Record(10);
        Assert.Contains("not sent", (await lims.SendAsync(aborted, "y.ccm")).Message);
    }

    [Fact]
    public void Excel_TestAndHistoryExport()
    {
        var record = TestData.Record();
        record.Header.Unit = "N";
        ExcelExporter.ExportTest(record, P("test.xlsx"), "x.ccm");
        using (var wb = new XLWorkbook(P("test.xlsx")))
        {
            Assert.True(wb.Worksheets.Contains("Pellets"));
            var pellets = wb.Worksheet("Pellets");
            Assert.Equal("Strength (N)", pellets.Cell(1, 2).GetString());
            Assert.Equal(3300.0, pellets.Cell(2, 2).GetDouble());
            Assert.Equal(330.0, pellets.Cell(2, 3).GetDouble());
        }

        var summaries = new[] { TestSummary.From(TestData.Record(), "a.ccm", DateTime.Now) };
        ExcelExporter.ExportHistory(summaries, P("history.xlsx"));
        using var hw = new XLWorkbook(P("history.xlsx"));
        Assert.Equal("BSC #27 FINAL SAMPLE", hw.Worksheet("Tests").Cell(2, 2).GetString());
    }
}

public class AlarmAcknowledgeTests
{
    [Fact]
    public void Acknowledge_StopsFlashing_NewAlarmFlashesAgain()
    {
        var alarms = new PelletTester.Core.Alarms.AlarmManager(AlarmDefinition.Defaults(), null);
        var t = DateTime.Now;
        alarms.Update(1u << 5, t);                       // A006 force overload
        Assert.NotNull(alarms.NewestUnacknowledged);

        Assert.Equal(1, alarms.Acknowledge(t));
        Assert.Null(alarms.NewestUnacknowledged);         // acknowledged: no flashing
        Assert.NotNull(alarms.NewestActive);              // but still shown while the fault is there

        alarms.Update((1u << 5) | (1u << 8), t);          // A009 door open comes later
        Assert.Equal("A009", alarms.NewestUnacknowledged!.Definition.Code);

        alarms.Update(0, t);                              // faults gone
        Assert.Null(alarms.NewestActive);
    }

    [Fact]
    public void QAlarmOutputAlone_IsNotAnAlarm()
    {
        var m = new byte[PelletTester.Core.Plc.PlcAddresses.MerkerReadLength];
        m[4] = 0b0000_0001; // %M4.0 Q_Alarm only
        var s = MachineStatus.DecodeMerkers(m, DateTime.Now);
        Assert.False(s.AlarmActive);
        Assert.Equal(0u, s.AlarmBits);
    }
}

public sealed class DataFolderRenameTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("pt-ren-");
    public void Dispose() => _dir.Delete(true);

    [Fact]
    public void OldCcmDataFolder_IsRenamedToCcsData_WithItsTests()
    {
        var old = Path.Combine(_dir.FullName, "CCM_Data", "Tests");
        Directory.CreateDirectory(old);
        File.WriteAllText(Path.Combine(old, "a.ccm"), "{}");
        var newRoot = Path.Combine(_dir.FullName, DataFolders.FolderName);

        Assert.Equal(newRoot, DataFolders.MigrateOldFolder(newRoot));
        Assert.True(File.Exists(Path.Combine(newRoot, "Tests", "a.ccm")));
        Assert.False(Directory.Exists(Path.Combine(_dir.FullName, "CCM_Data")));
        Assert.Null(DataFolders.MigrateOldFolder(newRoot)); // nothing left to move
        Assert.EndsWith("CCS_Data", DataFolders.DefaultRoot());
    }
}
