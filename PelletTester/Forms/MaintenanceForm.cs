using PelletTester.Controls;
using PelletTester.Core.Maintenance;
using PelletTester.Core.Security;

namespace PelletTester.Forms;

/// <summary>Calibration and maintenance plan: due status, "Mark as done" with reference, history, edit intervals.</summary>
internal sealed class MaintenanceForm : Form
{
    private readonly MaintenanceStore _store;
    private readonly AuditTrail _audit;
    private readonly bool _canEdit;
    private readonly ListView _items;
    private readonly ListView _history;
    private readonly Label _counter;

    public MaintenanceForm(MaintenanceStore store, AuditTrail audit, bool canEdit)
    {
        _store = store;
        _audit = audit;
        _canEdit = canEdit;
        Text = "Calibration and Maintenance";
        Font = UiTheme.UiFont();
        Icon = UiTheme.AppIcon ?? Icon;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Size = new Size(1150, 720);

        _counter = new Label { Dock = DockStyle.Top, Height = 34, Font = UiTheme.UiFont(10.5f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0) };

        _items = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true, MultiSelect = false };
        foreach (var (n, w) in new[] { ("Type", 100), ("Item", 330), ("Interval", 160), ("Last done", 120), ("By", 90), ("Reference", 120), ("Status", 280) })
            _items.Columns.Add(n, w);
        _items.DoubleClick += (_, _) => MarkDone();

        _history = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
        foreach (var (n, w) in new[] { ("Date", 160), ("Item", 330), ("By", 110), ("Reference", 160), ("Notes", 330) })
            _history.Columns.Add(n, w);

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 330 };
        split.Panel1.Controls.Add(_items);
        split.Panel2.Controls.Add(_history);
        split.Panel2.Controls.Add(new Label { Text = "History", Dock = DockStyle.Top, Height = 26, Font = UiTheme.UiFont(10f, FontStyle.Bold) });

        var done = UiTheme.BigButton("Mark as done...", UiTheme.Green, 170);
        done.Click += (_, _) => MarkDone();
        var add = UiTheme.BigButton("Add item...", null, 140);
        add.Click += (_, _) => EditItem(null);
        var edit = UiTheme.BigButton("Edit item...", null, 140);
        edit.Click += (_, _) => EditItem(Selected);
        var remove = UiTheme.BigButton("Remove", null, 110);
        remove.Click += (_, _) => RemoveItem();
        var close = UiTheme.BigButton("Close", null, 110);
        close.Click += (_, _) => Close();
        done.Enabled = add.Enabled = edit.Enabled = remove.Enabled = canEdit;

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 60, Padding = new Padding(6) };
        buttons.Controls.AddRange(new Control[] { done, add, edit, remove, close });
        if (!canEdit)
            buttons.Controls.Add(new Label { Text = "Supervisor rights are needed to change records.", AutoSize = true, Margin = new Padding(10, 16, 0, 0), ForeColor = Color.DimGray });

        Controls.Add(split);
        Controls.Add(_counter);
        Controls.Add(buttons);
        Reload();
    }

    private MaintenanceItem? Selected =>
        _items.SelectedItems.Count == 1 ? _store.Items.FirstOrDefault(i => i.Id == (string)_items.SelectedItems[0].Tag!) : null;

    private void Reload()
    {
        var now = DateTime.Now;
        _counter.Text = $"Total pellets crushed by the machine: {_store.TotalPellets:N0}";
        _items.BeginUpdate();
        _items.Items.Clear();
        foreach (var item in _store.Items.OrderBy(i => i.Kind).ThenBy(i => i.Name))
        {
            var due = _store.Evaluate(item, now);
            string interval = string.Join(" / ", new[]
            {
                item.IntervalDays > 0 ? $"{item.IntervalDays} days" : null,
                item.IntervalPellets > 0 ? $"{item.IntervalPellets:N0} pellets" : null,
            }.Where(x => x is not null));
            _items.Items.Add(new ListViewItem(new[]
            {
                item.Kind.ToString(), item.Name, interval, item.LastDone?.ToString("d") ?? "never",
                item.LastDoneBy, item.Reference, due.State switch { DueState.Overdue => "OVERDUE - ", DueState.DueSoon => "Due soon - ", _ => "" } + due.Text,
            })
            {
                Tag = item.Id,
                BackColor = due.State switch { DueState.Overdue => UiTheme.FaultBack, DueState.DueSoon => UiTheme.WarningBack, _ => Color.White },
            });
        }
        _items.EndUpdate();

        _history.BeginUpdate();
        _history.Items.Clear();
        foreach (var h in _store.Data.History.OrderByDescending(h => h.Timestamp).Take(500))
            _history.Items.Add(new ListViewItem(new[] { h.Timestamp.ToString("G"), h.ItemName, h.User, h.Reference, h.Notes }));
        _history.EndUpdate();
    }

    private void MarkDone()
    {
        if (!_canEdit || Selected is not { } item) return;
        using var f = new MarkDoneForm(item);
        if (f.ShowDialog(this) != DialogResult.OK) return;
        _store.MarkDone(item.Id, f.When, AppSession.UserName, f.Reference, f.Notes);
        _audit.Write(item.Kind == MaintenanceKind.Calibration ? "Calibration recorded" : "Maintenance recorded",
            $"{item.Name} on {f.When:d}, ref {f.Reference}, {f.Notes}");
        Reload();
    }

    private void EditItem(MaintenanceItem? item)
    {
        if (!_canEdit) return;
        using var f = new MaintenanceItemForm(item);
        if (f.ShowDialog(this) != DialogResult.OK) return;
        _store.UpsertItem(f.Item);
        _audit.Write(item is null ? "Maintenance item added" : "Maintenance item changed",
            $"{f.Item.Name}: {f.Item.IntervalDays} days, {f.Item.IntervalPellets} pellets");
        Reload();
    }

    private void RemoveItem()
    {
        if (!_canEdit || Selected is not { } item) return;
        if (MessageBox.Show(this, $"Remove \"{item.Name}\"?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _store.RemoveItem(item.Id);
        _audit.Write("Maintenance item removed", item.Name);
        Reload();
    }
}

internal sealed class MarkDoneForm : DialogBase
{
    private readonly DateTimePicker _when;
    private readonly TextBox _reference;
    private readonly TextBox _notes;

    public MarkDoneForm(MaintenanceItem item) : base("Record: " + item.Name, 600)
    {
        AddSection(item.Name);
        _when = AddRow("Date", new DateTimePicker { Format = DateTimePickerFormat.Short, Value = DateTime.Today, MaxDate = DateTime.Today.AddDays(1) });
        _reference = AddRow(item.Kind == MaintenanceKind.Calibration ? "Certificate no." : "Work order no.", new TextBox { MaxLength = 50 });
        _notes = AddRow("Notes", new TextBox { MaxLength = 200, Multiline = true, Height = 60 });
    }

    public DateTime When => _when.Value.Date.Add(DateTime.Now.TimeOfDay);
    public string Reference => _reference.Text.Trim();
    public string Notes => _notes.Text.Trim();
}

internal sealed class MaintenanceItemForm : DialogBase
{
    private readonly TextBox _name;
    private readonly ComboBox _kind;
    private readonly NumericUpDown _days;
    private readonly NumericUpDown _pellets;
    private readonly MaintenanceItem _item;

    public MaintenanceItemForm(MaintenanceItem? item) : base(item is null ? "Add Item" : "Edit Item", 560)
    {
        _item = item is null ? new MaintenanceItem() : new MaintenanceItem
        {
            Id = item.Id, Kind = item.Kind, Name = item.Name, IntervalDays = item.IntervalDays, IntervalPellets = item.IntervalPellets,
            LastDone = item.LastDone, PelletsAtLastDone = item.PelletsAtLastDone, LastDoneBy = item.LastDoneBy, Reference = item.Reference, Notes = item.Notes,
        };
        _name = AddRow("Name", new TextBox { Text = _item.Name, MaxLength = 80 });
        _kind = AddRow("Type", new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        _kind.Items.AddRange(Enum.GetNames<MaintenanceKind>());
        _kind.SelectedItem = _item.Kind.ToString();
        _days = AddRow("Interval (days, 0 = none)", Number(0, 3650, 0, _item.IntervalDays));
        _pellets = AddRow("Interval (pellets, 0 = none)", Number(0, 10_000_000, 0, _item.IntervalPellets, 1000));
    }

    public MaintenanceItem Item => _item;

    protected override bool ValidateAndApply()
    {
        if (string.IsNullOrWhiteSpace(_name.Text))
        {
            Error("Enter a name.");
            return false;
        }
        _item.Name = _name.Text.Trim();
        _item.Kind = Enum.Parse<MaintenanceKind>((string)_kind.SelectedItem!);
        _item.IntervalDays = (int)_days.Value;
        _item.IntervalPellets = (long)_pellets.Value;
        return true;
    }
}
