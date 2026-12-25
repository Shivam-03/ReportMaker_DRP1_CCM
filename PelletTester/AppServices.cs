using PelletTester.Core.Alarms;
using PelletTester.Core.Integration;
using PelletTester.Core.Maintenance;
using PelletTester.Core.Plc;
using PelletTester.Core.Security;
using PelletTester.Core.Storage;
using PelletTester.Core.Testing;
using Serilog;

namespace PelletTester;

/// <summary>Logged-in user for the whole program (survives a restart of the services).</summary>
internal static class AppSession
{
    public static UserAccount? User { get; set; }

    public static string UserName => User?.UserName ?? "system";

    public static bool Can(Permission p) => User is not null && User.Role.Allows(p);

    public static UserStore Users { get; } = new(Path.Combine(SettingsStore.AppFolder, "users.json"));

    /// <summary>
    /// The one password of the program: asked for Tools > Settings and Diagnostics > Inputs and Outputs, changed with
    /// Tools > Change password or Configuration > General. It is the password of the running (administrator) account.
    /// </summary>
    public static bool CheckPassword(string password) =>
        User is not null && Users.Find(User.UserName) is { } u && PasswordHasher.Verify(password, u.PasswordHash);

    public static void SetPassword(string password)
    {
        if (User is null) throw new InvalidOperationException("No user.");
        Users.SetPassword(User.UserName, password, mustChange: false);
        User = Users.Find(User.UserName);
    }
}

/// <summary>
/// Creates and owns the Core services (PLC, poller, alarms, controller, audit, history, LIMS ...) for one configuration.
/// Recreated when the PLC / simulation / data folder settings change.
/// </summary>
internal sealed class AppServices : IAsyncDisposable
{
    private AppServices(AppSettings settings, DataFolders folders, IPlcService plc, PlcPoller poller,
        AlarmManager alarms, TestFileStore store, TestController controller)
    {
        Settings = settings;
        Folders = folders;
        Plc = plc;
        Poller = poller;
        Alarms = alarms;
        Store = store;
        Controller = controller;
        Audit = new AuditTrail(folders.Audit) { CurrentUser = AppSession.UserName };
        History = new TestHistory(folders.Tests);
        Maintenance = new MaintenanceStore(Path.Combine(SettingsStore.AppFolder, "maintenance.json"))
        {
            WarnDaysBefore = Math.Max(0, settings.MaintenanceWarnDays),
        };
        Lims = new LimsExporter(settings.Lims, folders.LimsOutbox);
        Backup = new BackupService(folders.Root, SettingsStore.AppFolder) { KeepCount = Math.Max(1, settings.BackupKeepCount) };
    }

    public AppSettings Settings { get; }
    public DataFolders Folders { get; }
    public IPlcService Plc { get; }
    public PlcPoller Poller { get; }
    public AlarmManager Alarms { get; }
    public TestFileStore Store { get; }
    public TestController Controller { get; }
    public AuditTrail Audit { get; }
    public TestHistory History { get; }
    public MaintenanceStore Maintenance { get; }
    public LimsExporter Lims { get; }
    public BackupService Backup { get; }

    /// <summary>Creates the data folders; falls back to the default folder if the configured one cannot be created.</summary>
    public static DataFolders PrepareDataFolders(AppSettings settings)
    {
        var folders = new DataFolders(settings.ResolvedDataFolder);
        try
        {
            folders.EnsureCreated();
            return folders;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Cannot create data folder {Folder}", folders.Root);
            var fallback = new DataFolders(DataFolders.DefaultRoot());
            if (fallback.Root == folders.Root)
                fallback = new DataFolders(Path.Combine(SettingsStore.AppFolder, DataFolders.FolderName));
            fallback.EnsureCreated();
            return fallback;
        }
    }

    public static AppServices Create(AppSettings settings, DataFolders folders)
    {
        IPlcService plc = new S7PlcService(settings.PlcIp, settings.PlcRack, settings.PlcSlot);

        var poller = new PlcPoller(plc)
        {
            PollInterval = TimeSpan.FromMilliseconds(Math.Clamp(settings.PollIntervalMs, 50, 2000)),
            Interface = settings.PlcInterface,
            AliveBit = PlcBitAddress.TryParse(settings.PlcAliveBit, out var alive) ? alive : null,
            ForceScale = settings.PlcForceToDaN, // site program sends kgf
        };

        // alarms.json: editable copy in %ProgramData%\PelletTester, created from the one next to the exe.
        var alarmFile = Path.Combine(SettingsStore.AppFolder, "alarms.json");
        var template = Path.Combine(AppContext.BaseDirectory, "alarms.json");
        var definitions = AlarmDefinitionStore.LoadOrCreate(alarmFile, template);
        var alarms = new AlarmManager(definitions, new AlarmLog(folders.Alarms));

        var store = new TestFileStore(folders);
        var controller = new TestController(poller, store, alarms)
        {
            CompanyName = settings.CompanyName,
            PlcForceUnit = settings.PlcInterface == PlcInterface.MerkerTags ? settings.PlcForceUnit : Core.Reports.StrengthUnits.DaN,
            StopPulseAddress = settings.PlcInterface == PlcInterface.MerkerTags
                && PlcBitAddress.TryParse(settings.StopPulseAddress, out var stop) ? stop : null,
            PelletTargetAddress = settings.PlcInterface == PlcInterface.MerkerTags && settings.PelletTargetEnabled
                && PlcWordAddress.TryParse(settings.PelletTargetAddress, out var target) ? target : null,
        };

        Log.Information("Services created: PLC {Plc}", plc.Description);
        return new AppServices(settings, folders, plc, poller, alarms, store, controller);
    }

    public async ValueTask DisposeAsync()
    {
        await Poller.DisposeAsync();
        Controller.Dispose();
        Plc.Dispose();
    }
}
