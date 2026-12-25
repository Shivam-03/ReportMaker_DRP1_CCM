using System.Globalization;
using PelletTester.Core.Alarms;
using PelletTester.Core.Models;

namespace PelletTester.Controls;

/// <summary>Active alarms (red = Fault, amber = Warning) and alarm history with a date filter.</summary>
internal sealed class AlarmPanel : UserControl
{
    private readonly ListView _active;
    private readonly ListView _history;
    private readonly DateTimePicker _from;
    private readonly DateTimePicker _to;
    private AlarmManager? _alarms;

    public AlarmPanel()
    {
        BackColor = UiTheme.Background;
        Padding = new Padding(8);

        ResetButton = UiTheme.BigButton("Acknowledge / Reset", UiTheme.Amber, 220);

        var activeHeader = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 54, FlowDirection = FlowDirection.LeftToRight };
        activeHeader.Controls.Add(new Label
        {
            Text = "ACTIVE ALARMS",
            Font = UiTheme.UiFont(11f, FontStyle.Bold),
            AutoSize = false,
            Width = 200,
            Height = UiTheme.ButtonHeight,
            TextAlign = ContentAlignment.MiddleLeft,
        });
        activeHeader.Controls.Add(ResetButton);

        _active = CreateList(("Time", 170), ("Code", 70), ("Severity", 90), ("Text", 500));

        var historyHeader = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 54, FlowDirection = FlowDirection.LeftToRight };
        historyHeader.Controls.Add(new Label
        {
            Text = "ALARM HISTORY",
            Font = UiTheme.UiFont(11f, FontStyle.Bold),
            Width = 200,
            Height = UiTheme.ButtonHeight,
            TextAlign = ContentAlignment.MiddleLeft,
        });
        historyHeader.Controls.Add(new Label { Text = "From", Width = 45, Height = UiTheme.ButtonHeight, TextAlign = ContentAlignment.MiddleRight });
        _from = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 130, Value = DateTime.Today.AddDays(-7), Margin = new Padding(4, 12, 4, 4) };
        historyHeader.Controls.Add(_from);
        historyHeader.Controls.Add(new Label { Text = "To", Width = 30, Height = UiTheme.ButtonHeight, TextAlign = ContentAlignment.MiddleRight });
        _to = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 130, Value = DateTime.Today, Margin = new Padding(4, 12, 4, 4) };
        historyHeader.Controls.Add(_to);
        var refresh = UiTheme.BigButton("Show", null, 100);
        refresh.Click += (_, _) => RefreshHistory();
        historyHeader.Controls.Add(refresh);

        _history = CreateList(("Time", 170), ("Event", 90), ("Code", 70), ("Severity", 90), ("Text", 500));

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        split.Panel1.Controls.Add(_active);
        split.Panel1.Controls.Add(activeHeader);
        split.Panel2.Controls.Add(_history);
        split.Panel2.Controls.Add(historyHeader);
        Controls.Add(split);
    }

    public Button ResetButton { get; }

    private static ListView CreateList(params (string Name, int Width)[] columns)
    {
        var list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = true,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            Font = UiTheme.UiFont(10f),
        };
        foreach (var (name, width) in columns)
            list.Columns.Add(name, width);
        return list;
    }

    public void Attach(AlarmManager alarms)
    {
        _alarms = alarms;
        RefreshActive();
        RefreshHistory();
    }

    public void RefreshActive()
    {
        _active.BeginUpdate();
        _active.Items.Clear();
        foreach (var a in _alarms?.ActiveAlarms ?? [])
        {
            var item = new ListViewItem(
            [
                a.RaisedAt.ToString("G", CultureInfo.CurrentCulture),
                a.Definition.Code,
                a.Definition.Severity.ToString(),
                a.Definition.Text,
            ])
            {
                BackColor = a.Definition.Severity == AlarmSeverity.Fault ? UiTheme.FaultBack : UiTheme.WarningBack,
            };
            _active.Items.Add(item);
        }
        _active.EndUpdate();

        if (_to.Value.Date >= DateTime.Today)
            RefreshHistory();
    }

    public void RefreshHistory()
    {
        var log = _alarms?.History;
        _history.BeginUpdate();
        _history.Items.Clear();
        if (log is not null)
        {
            var from = _from.Value.Date;
            var to = _to.Value.Date;
            if (to < from) (from, to) = (to, from);
            foreach (var e in log.Read(from, to).Take(5000))
            {
                var item = new ListViewItem(
                [
                    e.Timestamp.ToString("G", CultureInfo.CurrentCulture),
                    e.Event,
                    e.Code,
                    e.Severity.ToString(),
                    e.Text,
                ]);
                if (e.Event == AlarmLog.Raised)
                    item.ForeColor = e.Severity == AlarmSeverity.Fault ? UiTheme.Red : Color.DarkGoldenrod;
                _history.Items.Add(item);
            }
        }
        _history.EndUpdate();
    }
}
