using PelletTester.Controls;
using PelletTester.Core.Security;

namespace PelletTester.Forms;

/// <summary>Login at program start (and after "Log off"). Accounts: Tools > Users (Administrator).</summary>
internal sealed class LoginForm : DialogBase
{
    private readonly ComboBox _user;
    private readonly TextBox _password;
    private readonly Label _message;
    private readonly UserStore _users;

    public LoginForm(UserStore users, string? lastUser) : base("PelletTester - Login", 520)
    {
        _users = users;
        AddSection("CCM Pellet Crushing Strength Tester");
        _user = AddRow("User name", new ComboBox { DropDownStyle = ComboBoxStyle.DropDown });
        _user.Items.AddRange(users.Users.Where(u => u.Active).Select(u => (object)u.UserName).ToArray());
        _user.Text = lastUser ?? "";
        _password = AddRow("Password", new TextBox { UseSystemPasswordChar = true });
        _message = AddRow("", new Label { ForeColor = UiTheme.Red, AutoSize = false, Height = 40 });
        OkButton.Text = "Login";
        CancelBtn.Text = "Exit";
        AcceptButton = OkButton;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        Shown += (_, _) => (string.IsNullOrEmpty(_user.Text) ? (Control)_user : _password).Focus();
    }

    public UserAccount? User { get; private set; }

    protected override bool ValidateAndApply()
    {
        var result = _users.Login(_user.Text, _password.Text, DateTime.Now, out var user);
        switch (result)
        {
            case LoginResult.Success:
                User = user;
                return true;
            case LoginResult.MustChangePassword:
                using (var change = new ChangePasswordForm(_users, user!, requireCurrent: false))
                {
                    if (change.ShowDialog(this) != DialogResult.OK)
                    {
                        _message.Text = "You must set a new password to continue.";
                        return false;
                    }
                }
                User = _users.Find(user!.UserName);
                return true;
            case LoginResult.Locked:
                _message.Text = $"Account locked after {UserStore.MaxFailedLogins} wrong passwords. Try again in {UserStore.LockTime.TotalMinutes:0} minutes.";
                break;
            case LoginResult.Inactive:
                _message.Text = "This account is disabled.";
                break;
            default:
                _message.Text = "Wrong user name or password.";
                break;
        }
        LoginFailed?.Invoke(this, (_user.Text, result));
        _password.SelectAll();
        _password.Focus();
        return false;
    }

    /// <summary>Raised on every failed attempt (for the audit trail).</summary>
    public event EventHandler<(string User, LoginResult Result)>? LoginFailed;
}

/// <summary>Change own password (also forced at first login).</summary>
internal sealed class ChangePasswordForm : DialogBase
{
    private readonly UserStore _users;
    private readonly UserAccount _user;
    private readonly TextBox? _current;
    private readonly TextBox _new;
    private readonly TextBox _confirm;

    public ChangePasswordForm(UserStore users, UserAccount user, bool requireCurrent) : base("Change Password - " + user.UserName, 520)
    {
        _users = users;
        _user = user;
        AddSection(requireCurrent ? "Change your password" : "Please choose a new password");
        if (requireCurrent) _current = AddRow("Current password", new TextBox { UseSystemPasswordChar = true });
        _new = AddRow("New password", new TextBox { UseSystemPasswordChar = true });
        _confirm = AddRow("Confirm password", new TextBox { UseSystemPasswordChar = true });
        AddRow("", new Label { Text = $"At least {UserStore.MinPasswordLength} characters.", ForeColor = Color.DimGray });
        AcceptButton = OkButton;
    }

    protected override bool ValidateAndApply()
    {
        if (_current is not null && !PasswordHasher.Verify(_current.Text, _user.PasswordHash))
        {
            Error("The current password is wrong.");
            return false;
        }
        if (_new.Text != _confirm.Text)
        {
            Error("The two passwords are different.");
            return false;
        }
        var rule = UserStore.CheckPasswordRules(_new.Text, _user.UserName);
        if (rule is not null)
        {
            Error(rule);
            return false;
        }
        _users.SetPassword(_user.UserName, _new.Text, mustChange: false);
        return true;
    }
}
