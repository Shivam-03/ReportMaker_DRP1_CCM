using System.Text.Json;
using PelletTester.Core.Models;
using PelletTester.Core.Storage;
using Serilog;

namespace PelletTester.Core.Alarms;

/// <summary>Loads alarm texts from alarms.json so they can be edited without recompiling.</summary>
public static class AlarmDefinitionStore
{
    private static readonly ILogger Logger = Log.ForContext(typeof(AlarmDefinitionStore));

    /// <summary>
    /// Loads <paramref name="path"/>. If it does not exist it is created from <paramref name="templatePath"/>
    /// (the alarms.json shipped next to the exe) or from the built-in defaults.
    /// </summary>
    public static List<AlarmDefinition> LoadOrCreate(string path, string? templatePath = null)
    {
        try
        {
            if (!File.Exists(path))
            {
                if (templatePath is not null && File.Exists(templatePath))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                    File.Copy(templatePath, path);
                }
                else
                {
                    Save(path, AlarmDefinition.Defaults());
                }
            }

            var list = JsonSerializer.Deserialize<List<AlarmDefinition>>(File.ReadAllText(path), JsonDefaults.Options) ?? [];
            var valid = list.Where(a => a.Bit is >= 0 and <= 31).GroupBy(a => a.Bit).Select(g => g.First()).ToList();
            if (valid.Count != list.Count)
                Logger.Warning("alarms.json contains invalid or duplicate bits - they were ignored");
            return valid;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Cannot read alarm definitions {Path} - using defaults", path);
            return AlarmDefinition.Defaults();
        }
    }

    public static void Save(string path, IEnumerable<AlarmDefinition> definitions) =>
        JsonDefaults.WriteAtomic(path, JsonSerializer.Serialize(definitions, JsonDefaults.Options));
}
