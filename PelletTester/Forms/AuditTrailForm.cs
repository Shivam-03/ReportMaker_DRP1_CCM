using PelletTester.Controls;
using PelletTester.Core.Security;

namespace PelletTester.Forms;

/// <summary>Audit trail viewer with date / user / text filter, integrity check and CSV export.</summary>
internal sealed class AuditTrailForm : Form
{
    private readonly AuditTrail _audit;
    private readonly DateTimePicker _from = new() { Format = DateTimePickerFormat.Short, Width = 130, Value = DateTime.Today.AddDays(-30) };
    private readonly DateTimePicker _to = new() { Format = DateTimePickerFormat.Short, Width = 130, Value = DateTime.Today };
    private readonly ComboBox _user = new() { Width = 140, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly TextBox _text = new() { Width = 200 };
    private readonly ListView _list;
    private List<AuditEntry> _entries = [];

    public AuditTrailForm(AuditTrail audit, IEnumerable<string> userNames)
    {
        _audit = audit;
        Text = "Audit Trail";
        Font = UiTheme.UiFont();
        Icon = UiTheme.AppIcon ?? Icon;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Size = new Size(1150, 700);
        _user.Items.Add("");
        _user.Items.AddRange(userNames.Cast<object>().ToArray());

        var filter = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 58, Padding = new Padding(6) };
        Control Lbl(string t) => new Label { Text = t, AutoSize = true, Margin = new Padding(8, 14, 2, 0) };
        foreach (var c in new Control[] { _from, _to, _user, _text })
            c.Margin = new Padding(2, 10, 2, 2);
        var show = UiTheme.BigButton("Show", UiTheme.Green, 100);
        show.Click += (_, _) => Reload();
        var verify = UiTheme.BigButton("Verify integrity", null, 160);
        verify.Click += (_, _) => Verify();
        var export = UiTheme.BigButton("Export CSV", null, 130);
        export.Click += (_, _) => Export();
        filter.Controls.AddRange(new[] { Lbl("From"), _from, Lbl("To"), _to, Lbl("User"), _user, Lbl("Text"), _text, show, verify, export });

        _list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
        foreach (var (name, w) in new[] { ("Time", 170), ("User", 110), ("Action", 220), ("Details", 620) })
            _list.Columns.Add(name, w);

        Controls.Add(_list);
        Controls.Add(filter);
        Shown += (_, _) => Reload();
    }

    private void Reload()
    {
        _entries = _audit.Read(_from.Value.Date, _to.Value.Date, _user.Text, _text.Text);
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var e in _entries.Take(20000))
            _list.Items.Add(new ListViewItem(new[] { e.Timestamp.ToString("G"), e.User, e.Action, e.Details }));
        _list.EndUpdate();
        Text = $"Audit Trail - {_entries.Count} entries";
    }

    private void Verify()
    {
        var problems = _audit.Verify();
        if (problems.Count == 0)
            MessageBox.Show(this, "Audit trail intact: no lines were changed or removed.", "Verify", MessageBoxButtons.OK, MessageBoxIcon.Information);
        else
            MessageBox.Show(this, "The audit trail was modified outside the program:" + Environment.NewLine +
                string.Join(Environment.NewLine, problems.Take(20)), "Verify", MessageBoxButtons.OK, MessageBoxIcon.Error);
        _audit.Write("Audit trail verified", problems.Count == 0 ? "intact" : $"{problems.Count} problems");
    }

    private void Export()
    {
        using var dlg = new SaveFileDialog { Filter = "CSV files (*.csv)|*.csv", FileName = $"audit_{DateTime.Now:yyyyMMdd}.csv" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        using var w = new StreamWriter(dlg.FileName, false, new System.Text.UTF8Encoding(true));
        w.WriteLine("Timestamp,User,Action,Details");
        foreach (var e in _entries)
            w.WriteLine(string.Join(",", e.Timestamp.ToString("yyyy-MM-dd HH:mm:ss"), Q(e.User), Q(e.Action), Q(e.Details)));
        _audit.Write("Audit trail exported", dlg.FileName);
    }

    private static string Q(string v) => "\"" + v.Replace("\"", "\"\"") + "\"";
}
