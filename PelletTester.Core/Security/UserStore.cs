using System.Text.Json;
using PelletTester.Core.Storage;

namespace PelletTester.Core.Security;

public enum LoginResult
{
    Success,
    MustChangePassword,
    WrongCredentials,
    Locked,
    Inactive,
}

/// <summary>
/// User accounts in %ProgramData%\PelletTester\users.json. On first start an "admin" account is created
/// with password "ccm1234", which must be changed at first login.
/// </summary>
public sealed class UserStore
{
    public const string DefaultAdmin = "admin";
    public const string DefaultPassword = "ccm1234";
    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan LockTime = TimeSpan.FromMinutes(5);
    public const int MinPasswordLength = 6;

    private readonly object _lock = new();
    private List<UserAccount> _users;

    public UserStore(string path)
    {
        Path = path;
        _users = Load(path);
        if (_users.Count == 0)
        {
            _users.Add(new UserAccount
            {
                UserName = DefaultAdmin,
                FullName = "Administrator",
                Role = UserRole.Administrator,
                PasswordHash = PasswordHasher.Hash(DefaultPassword),
                MustChangePassword = true,
            });
            Save();
        }
    }

    public string Path { get; }

    public IReadOnlyList<UserAccount> Users
    {
        get
        {
            lock (_lock) return _users.OrderBy(u => u.UserName, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    public UserAccount? Find(string userName)
    {
        lock (_lock) return _users.FirstOrDefault(u => string.Equals(u.UserName, userName.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public LoginResult Login(string userName, string password, DateTime now, out UserAccount? user)
    {
        lock (_lock)
        {
            user = Find(userName);
            if (user is null) return LoginResult.WrongCredentials;
            if (!user.Active) return LoginResult.Inactive;
            if (user.LockedUntil is { } until && until > now) return LoginResult.Locked;

            if (!PasswordHasher.Verify(password, user.PasswordHash))
            {
                user.FailedLogins++;
                if (user.FailedLogins >= MaxFailedLogins)
                {
                    user.LockedUntil = now + LockTime;
                    user.FailedLogins = 0;
                }
                Save();
                return user.LockedUntil > now ? LoginResult.Locked : LoginResult.WrongCredentials;
            }

            user.FailedLogins = 0;
            user.LockedUntil = null;
            user.LastLogin = now;
            Save();
            return user.MustChangePassword ? LoginResult.MustChangePassword : LoginResult.Success;
        }
    }

    /// <summary>Returns an error text, or null when the password is acceptable.</summary>
    public static string? CheckPasswordRules(string password, string userName)
    {
        if (password.Length < MinPasswordLength) return $"The password must have at least {MinPasswordLength} characters.";
        if (string.Equals(password, userName, StringComparison.OrdinalIgnoreCase)) return "The password must not be the user name.";
        if (password == DefaultPassword) return "Choose a password different from the default one.";
        return null;
    }

    public void SetPassword(string userName, string newPassword, bool mustChange)
    {
        lock (_lock)
        {
            var u = Find(userName) ?? throw new InvalidOperationException($"User {userName} not found.");
            u.PasswordHash = PasswordHasher.Hash(newPassword);
            u.MustChangePassword = mustChange;
            u.PasswordChangedAt = DateTime.Now;
            u.FailedLogins = 0;
            u.LockedUntil = null;
            Save();
        }
    }

    public void AddUser(string userName, string fullName, UserRole role, string initialPassword)
    {
        userName = userName.Trim();
        if (userName.Length < 2 || userName.Any(ch => char.IsWhiteSpace(ch) || ch == ',' || ch == '"'))
            throw new ArgumentException("User name: at least 2 characters, no spaces, commas or quotes.");
        lock (_lock)
        {
            if (Find(userName) is not null) throw new ArgumentException($"User {userName} already exists.");
            _users.Add(new UserAccount
            {
                UserName = userName,
                FullName = fullName.Trim(),
                Role = role,
                PasswordHash = PasswordHasher.Hash(initialPassword),
                MustChangePassword = true,
            });
            Save();
        }
    }

    public void UpdateUser(string userName, string fullName, UserRole role, bool active)
    {
        lock (_lock)
        {
            var u = Find(userName) ?? throw new InvalidOperationException($"User {userName} not found.");
            bool removesLastAdmin = u.Role == UserRole.Administrator && u.Active
                && (role != UserRole.Administrator || !active)
                && _users.Count(x => x.Role == UserRole.Administrator && x.Active) == 1;
            if (removesLastAdmin) throw new InvalidOperationException("At least one active administrator is required.");
            u.FullName = fullName.Trim();
            u.Role = role;
            u.Active = active;
            if (active) u.LockedUntil = null;
            Save();
        }
    }

    private static List<UserAccount> Load(string path)
    {
        if (!File.Exists(path)) return [];
        return JsonSerializer.Deserialize<List<UserAccount>>(File.ReadAllText(path), JsonDefaults.Options) ?? [];
    }

    private void Save() => JsonDefaults.WriteAtomic(Path, JsonSerializer.Serialize(_users, JsonDefaults.Options));
}
