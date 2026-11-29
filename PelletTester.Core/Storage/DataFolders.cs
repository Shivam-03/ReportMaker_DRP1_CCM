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

    public string TestsFor(DateTime dt) => Path.Combine(Tests, dt.ToString("yyyy"), dt.ToString("MM"));
    public string ReportsFor(DateTime dt) => Path.Combine(Reports, dt.ToString("yyyy"), dt.ToString("MM"));

    public void EnsureCreated()
    {
        Directory.CreateDirectory(Tests);
        Directory.CreateDirectory(Reports);
        Directory.CreateDirectory(Alarms);
        Directory.CreateDirectory(Logs);
        Directory.CreateDirectory(Audit);
    }

    /// <summary>D:\CCM_Data, or C:\CCM_Data if drive D: is missing (or a home folder on non-Windows).</summary>
    public static string DefaultRoot()
    {
        if (!OperatingSystem.IsWindows())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "CCM_Data");
        try
        {
            var d = new DriveInfo("D");
            if (d.IsReady && d.DriveType == DriveType.Fixed)
                return @"D:\CCM_Data";
        }
        catch (Exception)
        {
            // no D: drive
        }
        return @"C:\CCM_Data";
    }
}
