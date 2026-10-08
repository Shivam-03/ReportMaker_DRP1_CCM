using Serilog;

namespace PelletTester.Core.Storage;

/// <summary>Serilog setup: {DataFolder}\Logs\app-yyyyMMdd.log, rolling daily, 30 days kept.</summary>
public static class AppLogging
{
    public static void Configure(string logFolder)
    {
        Directory.CreateDirectory(logFolder);
        var old = Log.Logger;
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .Enrich.FromLogContext()
            .WriteTo.File(
                Path.Combine(logFolder, "app-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 30,
                shared: true,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
            .CreateLogger();
        (old as IDisposable)?.Dispose();
    }
}
