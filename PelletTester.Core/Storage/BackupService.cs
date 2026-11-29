using System.IO.Compression;
using Serilog;

namespace PelletTester.Core.Storage;

public sealed record BackupInfo(string Path, DateTime Created, long SizeBytes);

public sealed record RestoreResult(int FilesRestored, int FilesSkipped);

/// <summary>
/// Zip backups of the test data (Tests, Reports, Alarms, Audit) and configuration (settings, users, maintenance,
/// alarms.json). Old backups beyond <see cref="KeepCount"/> are deleted. Logs are not backed up.
/// </summary>
public sealed class BackupService
{
    public const string FilePrefix = "PelletTester_Backup_";
    private static readonly ILogger Logger = Log.ForContext<BackupService>();
    private static readonly string[] DataSubFolders = ["Tests", "Reports", "Alarms", "Audit"];

    public BackupService(string dataRoot, string configFolder)
    {
        DataRoot = dataRoot;
        ConfigFolder = configFolder;
    }

    public string DataRoot { get; }
    public string ConfigFolder { get; }
    public int KeepCount { get; set; } = 30;

    public BackupInfo CreateBackup(string destinationFolder, DateTime? now = null)
    {
        var t = now ?? DateTime.Now;
        Directory.CreateDirectory(destinationFolder);
        var path = Path.Combine(destinationFolder, $"{FilePrefix}{t:yyyyMMdd_HHmmss}.zip");
        var tmp = path + ".tmp";
        if (File.Exists(tmp)) File.Delete(tmp);

        using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            foreach (var sub in DataSubFolders)
            {
                var dir = Path.Combine(DataRoot, sub);
                if (!Directory.Exists(dir)) continue;
                foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                    AddFile(zip, file, "Data/" + Path.GetRelativePath(DataRoot, file).Replace('\\', '/'));
                }
            }
            if (Directory.Exists(ConfigFolder))
            {
                foreach (var file in Directory.EnumerateFiles(ConfigFolder, "*.json"))
                    AddFile(zip, file, "Config/" + Path.GetFileName(file));
            }
        }
        File.Move(tmp, path, overwrite: true);
        Prune(destinationFolder);
        var info = new FileInfo(path);
        Logger.Information("Backup created {Path} ({Size} bytes)", path, info.Length);
        return new BackupInfo(path, t, info.Length);
    }

    private static void AddFile(ZipArchive zip, string file, string entryName)
    {
        try
        {
            // Open with read/write sharing: log and audit files may be open for appending.
            using var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
            entry.LastWriteTime = File.GetLastWriteTime(file);
            using var dst = entry.Open();
            src.CopyTo(dst);
        }
        catch (IOException ex)
        {
            Logger.Warning(ex, "Backup skipped {File}", file);
        }
    }

    public List<BackupInfo> ListBackups(string folder)
    {
        if (!Directory.Exists(folder)) return [];
        return Directory.GetFiles(folder, FilePrefix + "*.zip")
            .Select(f => new FileInfo(f))
            .Select(f => new BackupInfo(f.FullName, f.LastWriteTime, f.Length))
            .OrderByDescending(b => b.Created)
            .ToList();
    }

    public DateTime? LastBackupTime(string folder) => ListBackups(folder).FirstOrDefault()?.Created;

    private void Prune(string folder)
    {
        foreach (var old in ListBackups(folder).Skip(Math.Max(1, KeepCount)))
        {
            try
            {
                File.Delete(old.Path);
            }
            catch (IOException ex)
            {
                Logger.Warning(ex, "Cannot delete old backup {Path}", old.Path);
            }
        }
    }

    /// <summary>
    /// Restores test data from a backup. Existing files are kept unless <paramref name="overwrite"/> is true
    /// (audit files are never overwritten). Configuration files are restored only when <paramref name="includeConfig"/>.
    /// </summary>
    public RestoreResult Restore(string backupZip, bool overwrite, bool includeConfig)
    {
        int restored = 0, skipped = 0;
        using var zip = ZipFile.OpenRead(backupZip);
        foreach (var entry in zip.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;
            string target;
            if (entry.FullName.StartsWith("Data/", StringComparison.Ordinal))
                target = Path.Combine(DataRoot, entry.FullName["Data/".Length..]);
            else if (includeConfig && entry.FullName.StartsWith("Config/", StringComparison.Ordinal))
                target = Path.Combine(ConfigFolder, entry.Name);
            else
            {
                skipped++;
                continue;
            }

            // Zip-slip protection
            var full = Path.GetFullPath(target);
            var root = Path.GetFullPath(entry.FullName.StartsWith("Data/") ? DataRoot : ConfigFolder);
            if (!full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                skipped++;
                continue;
            }

            bool isAudit = entry.FullName.StartsWith("Data/Audit/", StringComparison.Ordinal);
            if (File.Exists(full) && (!overwrite || isAudit))
            {
                skipped++;
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            entry.ExtractToFile(full, overwrite: true);
            restored++;
        }
        Logger.Information("Restore from {Zip}: {Restored} restored, {Skipped} skipped", backupZip, restored, skipped);
        return new RestoreResult(restored, skipped);
    }
}
