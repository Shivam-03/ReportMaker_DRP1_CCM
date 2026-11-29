namespace PelletTester.Core.Security;

/// <summary>User roles. Each role includes the rights of the roles below it.</summary>
public enum UserRole
{
    /// <summary>Runs tests, views, prints and exports reports.</summary>
    Operator = 0,

    /// <summary>+ test parameters, calibration / maintenance records, LIMS resend, audit trail.</summary>
    Supervisor = 1,

    /// <summary>+ settings, users, backup restore.</summary>
    Administrator = 2,
}

public enum Permission
{
    RunTest,
    ViewReports,
    ExportReports,
    EditParameters,
    Calibration,
    Maintenance,
    ViewAuditTrail,
    EditSettings,
    ManageUsers,
    Backup,
    RestoreBackup,
}

public static class Permissions
{
    /// <summary>Minimum role for each permission.</summary>
    public static UserRole MinimumRole(Permission p) => p switch
    {
        Permission.RunTest or Permission.ViewReports or Permission.ExportReports => UserRole.Operator,
        Permission.EditParameters or Permission.Calibration or Permission.Maintenance
            or Permission.ViewAuditTrail or Permission.Backup => UserRole.Supervisor,
        _ => UserRole.Administrator,
    };

    public static bool Allows(this UserRole role, Permission p) => role >= MinimumRole(p);
}

/// <summary>One user account (stored in users.json; the password is only kept as a salted PBKDF2 hash).</summary>
public sealed class UserAccount
{
    public string UserName { get; set; } = "";
    public string FullName { get; set; } = "";
    public UserRole Role { get; set; } = UserRole.Operator;
    public bool Active { get; set; } = true;

    /// <summary>"pbkdf2-sha256$iterations$saltBase64$hashBase64".</summary>
    public string PasswordHash { get; set; } = "";

    /// <summary>Force a new password at next login (new accounts and resets).</summary>
    public bool MustChangePassword { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime? LastLogin { get; set; }
    public DateTime? PasswordChangedAt { get; set; }
    public int FailedLogins { get; set; }
    public DateTime? LockedUntil { get; set; }

    public string DisplayName => string.IsNullOrWhiteSpace(FullName) ? UserName : $"{FullName} ({UserName})";
}
