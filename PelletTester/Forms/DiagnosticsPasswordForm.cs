using PelletTester.Core.Storage;

namespace PelletTester.Forms;

/// <summary>"Password to access Diagnostics" (as in the old software), set in Diagnostics > Configuration > General.</summary>
internal sealed class DiagnosticsPasswordForm : DialogBase
{
    private readonly TextBox _password;
    private readonly string _hash;

    private DiagnosticsPasswordForm(string hash, string title) : base(title, 460)
    {
        _hash = hash;
        AddSection("Password");
        _password = AddRow("Password", new TextBox { UseSystemPasswordChar = true });
        AcceptButton = OkButton;
        Shown += (_, _) => _password.Focus();
    }

    protected override bool ValidateAndApply()
    {
        if (string.Equals(AppSettings.HashPassword(_password.Text), _hash, StringComparison.OrdinalIgnoreCase)) return true;
        Error("Wrong password.");
        _password.SelectAll();
        _password.Focus();
        return false;
    }

    public static bool Ask(IWin32Window owner, string hash, string title = "Diagnostics")
    {
        using var f = new DiagnosticsPasswordForm(hash, title);
        return f.ShowDialog(owner) == DialogResult.OK;
    }
}
