using PelletTester.Core.Storage;
using PelletTester.Forms;
using Serilog;

namespace PelletTester;

internal static class Program
{
    private const string MutexName = @"Global\PelletTester_CCM_SingleInstance";

    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show("PelletTester is already running.", "PelletTester", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();

        var settingsStore = new SettingsStore();
        var settings = settingsStore.Load();
        var folders = AppServices.PrepareDataFolders(settings);
        AppLogging.Configure(folders.Logs);
        Log.Information("PelletTester {Version} starting. Data folder {Folder}",
            typeof(Program).Assembly.GetName().Version, folders.Root);

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ShowFatal(e.Exception, terminating: false);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ShowFatal(e.ExceptionObject as Exception, e.IsTerminating);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error(e.Exception, "Unobserved task exception");
            e.SetObserved();
        };

        // Login (user accounts with roles, see Tools > Users). Failed attempts go to the audit trail.
        var audit = new Core.Security.AuditTrail(folders.Audit);
        Core.Security.UserAccount? user;
        try
        {
            using var login = new LoginForm(AppSession.Users, settings.LastLoginUser);
            login.LoginFailed += (_, e) => audit.Write("Login failed", e.Result.ToString(), user: e.User);
            if (login.ShowDialog() != DialogResult.OK || login.User is null)
            {
                Log.CloseAndFlush();
                return;
            }
            user = login.User;
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "User database cannot be opened");
            MessageBox.Show("The user database cannot be opened:" + Environment.NewLine + ex.Message +
                Environment.NewLine + Environment.NewLine + "Check write access to " + SettingsStore.AppFolder,
                "PelletTester", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        AppSession.User = user;
        audit.Write("Login", $"{user.Role}", user: user.UserName);
        settings.LastLoginUser = user.UserName;
        try
        {
            settingsStore.Save(settings);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Cannot save settings");
        }

        try
        {
            Application.Run(new MainForm(settingsStore, settings));
        }
        finally
        {
            Log.Information("PelletTester stopped");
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
                "PelletTester", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch
        {
            // nothing more we can do
        }
    }
}
