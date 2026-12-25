using PelletTester.Core.Models;

namespace PelletTester.Core.Storage;

/// <summary>Data folder layout (spec 7.3): Tests\yyyy\MM, Reports\yyyy\MM, Alarms, Logs.</summary>
public sealed class DataFolders
{
    public DataFolders(string root)
    {
        Root = root;
    }

    public string Root { get; }
    public string Tests => Path.Combine(Root, "Tests");
    public string Reports => Path.Combine(Root, "Reports");
    public string Alarms => Path.Combine(Root, "Alarms");
    public string Logs => Path.Combine(Root, "Logs");
    public string Audit => Path.Combine(Root, "Audit");
    public string LimsOutbox => Path.Combine(Root, "LIMS_Outbox");

    /// <summary>Sub-folder layout for tests and reports (Configuration > General > Sub-Folders).</summary>
    public SubFolderMode SubFolders { get; set; } = SubFolderMode.YearAndMonth;

    public string TestsFor(DateTime dt) => Path.Combine(Tests, SubPath(dt));
    public string ReportsFor(DateTime dt) => Path.Combine(Reports, SubPath(dt));

    private string SubPath(DateTime dt) => SubFolders switch
    {
        SubFolderMode.None => "",
        SubFolderMode.Year => dt.ToString("yyyy"),
        SubFolderMode.YearMonthAndDay => Path.Combine(dt.ToString("yyyy"), dt.ToString("MM"), dt.ToString("dd")),
        _ => Path.Combine(dt.ToString("yyyy"), dt.ToString("MM")),
    };

    public void EnsureCreated()
    {
        Directory.CreateDirectory(Tests);
        Directory.CreateDirectory(Reports);
        Directory.CreateDirectory(Alarms);
        Directory.CreateDirectory(Logs);
        Directory.CreateDirectory(Audit);
    }

    public const string FolderName = "CCS_Data";
    public const string OldFolderName = "CCM_Data"; // name up to version 1.8

    /// <summary>D:\CCS_Data, or C:\CCS_Data if drive D: is missing (or a home folder on non-Windows).</summary>
    public static string DefaultRoot()
    {
        if (!OperatingSystem.IsWindows())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), FolderName);
        try
        {
            var d = new DriveInfo("D");
            if (d.IsReady && d.DriveType == DriveType.Fixed)
                return @"D:\" + FolderName;
        }
        catch (Exception)
        {
            // no D: drive
        }
        return @"C:\" + FolderName;
    }

    /// <summary>
    /// Renames an existing ...\CCM_Data folder (old name) to ...\CCS_Data next to it, if the new one does not exist yet.
    /// Returns the new path when a folder was renamed, otherwise null. Never throws.
    /// </summary>
    public static string? MigrateOldFolder(string newRoot)
    {
        try
        {
            if (!string.Equals(Path.GetFileName(newRoot.TrimEnd('\\', '/')), FolderName, StringComparison.OrdinalIgnoreCase)) return null;
            var parent = Path.GetDirectoryName(newRoot.TrimEnd('\\', '/'));
            if (parent is null) return null;
            var old = Path.Combine(parent, OldFolderName);
            if (!Directory.Exists(old) || Directory.Exists(newRoot)) return null;
            Directory.Move(old, newRoot);
            return newRoot;
        }
        catch (Exception)
        {
            return null; // in use or no rights: the old folder stays, a new empty one is used
        }
    }
}
