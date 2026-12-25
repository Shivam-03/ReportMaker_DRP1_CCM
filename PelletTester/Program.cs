using PelletTester.Core.Storage;
using PelletTester.Forms;
using Serilog;

namespace PelletTester;

internal static class Program
{
    // Kept from the PelletTester versions, so the old and the new program can never run at the same time.
    private const string MutexName = @"Global\PelletTester_CCM_SingleInstance";

    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show("PelletForce is already running.", "PelletForce", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();

        var settingsStore = new SettingsStore();
        var settings = settingsStore.Load();
        // Data folder renamed CCM_Data -> CCS_Data (version 1.9): move the existing tests and reports along.
        string? migrated = null;
        if (string.IsNullOrWhiteSpace(settings.DataFolder))
        {
            migrated = DataFolders.MigrateOldFolder(DataFolders.DefaultRoot())
                       ?? DataFolders.MigrateOldFolder(Path.Combine(SettingsStore.AppFolder, DataFolders.FolderName));
        }
        else if (string.Equals(Path.GetFileName(settings.DataFolder.TrimEnd('\\', '/')), DataFolders.OldFolderName, StringComparison.OrdinalIgnoreCase))
        {
            var newPath = Path.Combine(Path.GetDirectoryName(settings.DataFolder.TrimEnd('\\', '/'))!, DataFolders.FolderName);
            migrated = DataFolders.MigrateOldFolder(newPath);
            if (migrated is not null || Directory.Exists(newPath))
            {
                settings.DataFolder = newPath;
                try { settingsStore.Save(settings); } catch (Exception) { /* logged later if it matters */ }
            }
        }
        var folders = AppServices.PrepareDataFolders(settings);
        AppLogging.Configure(folders.Logs);
        if (migrated is not null) Log.Information("Data folder renamed from {Old} to {New}", DataFolders.OldFolderName, migrated);
        Log.Information("PelletForce {Version} starting. Data folder {Folder}",
            typeof(Program).Assembly.GetName().Version, folders.Root);

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ShowFatal(e.Exception, terminating: false);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ShowFatal(e.ExceptionObject as Exception, e.IsTerminating);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error(e.Exception, "Unobserved task exception");
            e.SetObserved();
        };

        // No login at start-up: the program runs as the administrator account (Tools > Users still manages accounts).
        var audit = new Core.Security.AuditTrail(folders.Audit);
        Core.Security.UserAccount user;
        try
        {
            var users = AppSession.Users.Users;
            user = users.FirstOrDefault(u => u.Active && u.Role == Core.Security.UserRole.Administrator)
                   ?? users.First(u => u.Active);
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "User database cannot be opened");
            MessageBox.Show("The user database cannot be opened:" + Environment.NewLine + ex.Message +
                Environment.NewLine + Environment.NewLine + "Check write access to " + SettingsStore.AppFolder,
                "PelletForce", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        AppSession.User = user;
        audit.Write("Program started", "no login", user: user.UserName);

        try
        {
            Application.Run(new MainForm(settingsStore, settings));
        }
        finally
        {
            Log.Information("PelletForce stopped");
            Log.CloseAndFlush();
        }
    }

    private static void ShowFatal(Exception? ex, bool terminating)
    {
        Log.Fatal(ex, "Unhandled exception (terminating: {Terminating})", terminating);
        try
        {
            MessageBox.Show(
                "An unexpected error occurred:" + Environment.NewLine + Environment.NewLine + (ex?.Message ?? "unknown error") +
                Environment.NewLine + Environment.NewLine + "The error was written to the log file." +
                (terminating ? Environment.NewLine + "The program will close." : ""),
                "PelletForce", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch
        {
            // nothing more we can do
        }
    }
}
