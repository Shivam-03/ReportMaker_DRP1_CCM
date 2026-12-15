using System.Text.Json;
using Serilog;

namespace PelletTester.Core.Storage;

/// <summary>Loads / saves <see cref="AppSettings"/> as JSON.</summary>
public sealed class SettingsStore
{
    private static readonly ILogger Logger = Log.ForContext<SettingsStore>();

    public SettingsStore(string? path = null)
    {
        Path = path ?? DefaultPath;
    }

    /// <summary>%ProgramData%\PelletTester\settings.json</summary>
    public static string DefaultPath => System.IO.Path.Combine(AppFolder, "settings.json");

    /// <summary>%ProgramData%\PelletTester (folder name kept from PelletTester so existing settings, users and plans stay).</summary>
    public static string AppFolder =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PelletTester");

    public string Path { get; }

    /// <summary>Loads settings; returns defaults (and keeps a backup of a corrupt file) if it cannot be read.</summary>
    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(Path)) return new AppSettings();
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path), JsonDefaults.Options);
            return settings ?? new AppSettings();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Cannot read settings file {Path} - using defaults", Path);
            try
            {
                File.Copy(Path, Path + ".corrupt", overwrite: true);
            }
            catch (Exception)
            {
                // ignore
            }
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings) =>
        JsonDefaults.WriteAtomic(Path, JsonSerializer.Serialize(settings, JsonDefaults.Options));
}
