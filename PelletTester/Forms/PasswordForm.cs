using PelletTester.Core.Storage;

namespace PelletTester.Forms;

/// <summary>Engineer password prompt for the Parameters and Settings screens.</summary>
internal sealed class PasswordForm : DialogBase
{
    private readonly TextBox _password;
    private readonly AppSettings _settings;

    private PasswordForm(AppSettings settings, string purpose) : base("Engineer Password", 480)
    {
        _settings = settings;
        AddSection(purpose + " is password protected.");
        _password = AddRow("Password", new TextBox { UseSystemPasswordChar = true });
        AcceptButton = OkButton;
        Shown += (_, _) => _password.Focus();
    }

    protected override bool ValidateAndApply()
    {
        if (_settings.CheckPassword(_password.Text)) return true;
        Error("Wrong password.");
        _password.SelectAll();
        _password.Focus();
        return false;
    }

    /// <summary>Returns true if the user entered the correct password.</summary>
    public static bool Ask(IWin32Window owner, AppSettings settings, string purpose)
    {
        using var form = new PasswordForm(settings, purpose);
        return form.ShowDialog(owner) == DialogResult.OK;
    }
}
