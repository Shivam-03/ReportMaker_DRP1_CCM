using PelletTester.Controls;
using PelletTester.Core.Security;

namespace PelletTester.Forms;

/// <summary>User management (Administrator): add users, change role, enable / disable, reset password.</summary>
internal sealed class UsersForm : Form
{
    private readonly UserStore _users;
    private readonly AuditTrail _audit;
    private readonly ListView _list;

    public UsersForm(UserStore users, AuditTrail audit)
    {
        _users = users;
        _audit = audit;
        Text = "Users";
        Font = UiTheme.UiFont();
        Icon = UiTheme.AppIcon ?? Icon;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        Size = new Size(900, 520);

        _list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true, MultiSelect = false };
        foreach (var (name, w) in new[] { ("User", 130), ("Full name", 200), ("Role", 120), ("Active", 70), ("Last login", 170), ("Status", 160) })
            _list.Columns.Add(name, w);
        _list.DoubleClick += (_, _) => EditSelected();

        var add = UiTheme.BigButton("Add user", UiTheme.Green, 130);
        add.Click += (_, _) => AddUser();
        var edit = UiTheme.BigButton("Edit", null, 110);
        edit.Click += (_, _) => EditSelected();
        var reset = UiTheme.BigButton("Reset password", null, 160);
        reset.Click += (_, _) => ResetPassword();
        var close = UiTheme.BigButton("Close", null, 110);
        close.Click += (_, _) => Close();

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 60, Padding = new Padding(6) };
        buttons.Controls.AddRange(new Control[] { add, edit, reset, close });
        Controls.Add(_list);
        Controls.Add(buttons);
        Reload();
    }

    private void Reload()
    {
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var u in _users.Users)
        {
            string status = !u.Active ? "Disabled"
                : u.LockedUntil > DateTime.Now ? "Locked until " + u.LockedUntil.Value.ToString("t")
                : u.MustChangePassword ? "Must change password" : "OK";
            _list.Items.Add(new ListViewItem(new[]
            {
                u.UserName, u.FullName, u.Role.ToString(), u.Active ? "Yes" : "No",
                u.LastLogin?.ToString("G") ?? "-", status,
            }) { Tag = u.UserName, ForeColor = u.Active ? Color.Black : Color.Gray });
        }
        _list.EndUpdate();
    }

    private string? Selected => _list.SelectedItems.Count == 1 ? (string)_list.SelectedItems[0].Tag! : null;

    private void AddUser()
    {
        using var f = new UserEditForm(null);
        if (f.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            _users.AddUser(f.UserName, f.FullName, f.Role, f.Password!);
            _audit.Write("User added", $"{f.UserName} ({f.Role})");
            Reload();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void EditSelected()
    {
        if (Selected is not { } name || _users.Find(name) is not { } user) return;
        using var f = new UserEditForm(user);
        if (f.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            _users.UpdateUser(name, f.FullName, f.Role, f.Active);
            _audit.Write("User changed", $"{name}: role {user.Role} -> {f.Role}, active {f.Active}");
            Reload();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ResetPassword()
    {
        if (Selected is not { } name) return;
        using var f = new UserEditForm(_users.Find(name), passwordOnly: true);
        if (f.ShowDialog(this) != DialogResult.OK) return;
        _users.SetPassword(name, f.Password!, mustChange: true);
        _audit.Write("Password reset", name);
        Reload();
        MessageBox.Show(this, $"Password of {name} reset. The user must choose a new one at the next login.", Text);
    }
}

internal sealed class UserEditForm : DialogBase
{
    private readonly TextBox? _name;
    private readonly TextBox? _full;
    private readonly ComboBox? _role;
    private readonly CheckBox? _active;
    private readonly TextBox? _password;
    private readonly UserAccount? _existing;

    public UserEditForm(UserAccount? existing, bool passwordOnly = false)
        : base(passwordOnly ? "Reset Password" : existing is null ? "Add User" : "Edit User", 540)
    {
        _existing = existing;
        if (!passwordOnly)
        {
            _name = AddRow("User name", new TextBox { Text = existing?.UserName ?? "", ReadOnly = existing is not null, MaxLength = 30 });
            _full = AddRow("Full name", new TextBox { Text = existing?.FullName ?? "", MaxLength = 60 });
            _role = AddRow("Role", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
            _role.Items.AddRange(Enum.GetNames<UserRole>());
            _role.SelectedItem = (existing?.Role ?? UserRole.Operator).ToString();
            AddRow("", new Label
            {
                Text = "Operator: tests, reports. Supervisor: + parameters, calibration, audit. Administrator: + settings, users.",
                ForeColor = Color.DimGray,
                Height = 44,
            });
            if (existing is not null) _active = AddRow("Active", new CheckBox { Checked = existing.Active, Text = "Account enabled" });
        }
        if (passwordOnly || existing is null)
            _password = AddRow("Initial password", new TextBox { UseSystemPasswordChar = true });
    }

    public string UserName => _name?.Text.Trim() ?? _existing?.UserName ?? "";
    public string FullName => _full?.Text ?? "";
    public UserRole Role => Enum.Parse<UserRole>(_role?.SelectedItem as string ?? nameof(UserRole.Operator));
    public bool Active => _active?.Checked ?? true;
    public string? Password => _password?.Text;

    protected override bool ValidateAndApply()
    {
        if (_name is not null && UserName.Length < 2)
        {
            Error("Enter a user name.");
            return false;
        }
        if (_password is not null && _password.Text.Length < UserStore.MinPasswordLength)
        {
            Error($"The password must have at least {UserStore.MinPasswordLength} characters.");
            return false;
        }
        return true;
    }
}
