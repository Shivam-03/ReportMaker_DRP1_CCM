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
