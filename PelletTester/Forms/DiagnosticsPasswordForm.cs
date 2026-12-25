
namespace PelletTester.Forms;

/// <summary>
/// Password prompt for Settings and Inputs and Outputs. One password for both, changed with Tools > Change password
/// or Diagnostics > Configuration > General (default ccm1234).
/// </summary>
internal sealed class DiagnosticsPasswordForm : DialogBase
{
    private readonly TextBox _password;
    private DiagnosticsPasswordForm(string title) : base(title, 460)
    {
        AddSection("Password");
        _password = AddRow("Password", new TextBox { UseSystemPasswordChar = true });
        AcceptButton = OkButton;
        Shown += (_, _) => _password.Focus();
    }

    protected override bool ValidateAndApply()
    {
        if (AppSession.CheckPassword(_password.Text)) return true;
        Error("Wrong password.");
        _password.SelectAll();
        _password.Focus();
        return false;
    }

    public static bool Ask(IWin32Window owner, string title = "Diagnostics")
    {
        using var f = new DiagnosticsPasswordForm(title);
        return f.ShowDialog(owner) == DialogResult.OK;
    }
}
