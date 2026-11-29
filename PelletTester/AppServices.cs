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

    public SimulatedPlcService? Simulator => Plc as SimulatedPlcService;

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
                fallback = new DataFolders(Path.Combine(SettingsStore.AppFolder, "CCM_Data"));
            fallback.EnsureCreated();
            return fallback;
        }
    }

    public static AppServices Create(AppSettings settings, DataFolders folders)
    {
        IPlcService plc = settings.SimulationMode
            ? new SimulatedPlcService(settings.SimulationFast ? SimulatedPlcService.FastPelletInterval : SimulatedPlcService.NormalPelletInterval)
            : new S7PlcService(settings.PlcIp, settings.PlcRack, settings.PlcSlot);

        var poller = new PlcPoller(plc)
        {
            PollInterval = TimeSpan.FromMilliseconds(Math.Clamp(settings.PollIntervalMs, 50, 2000)),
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
        };

        Log.Information("Services created: {Mode} {Plc}", settings.SimulationMode ? "SIMULATION" : "PLC", plc.Description);
        return new AppServices(settings, folders, plc, poller, alarms, store, controller);
    }

    public async ValueTask DisposeAsync()
    {
        await Poller.DisposeAsync();
        Controller.Dispose();
        Plc.Dispose();
    }
}
