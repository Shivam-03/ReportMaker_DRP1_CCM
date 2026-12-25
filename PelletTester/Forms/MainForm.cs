using System.Runtime.Versioning;
using PelletTester.Controls;
using PelletTester.Core.Models;
using PelletTester.Core.Plc;
using PelletTester.Core.Reports;
using PelletTester.Core.Storage;
using PelletTester.Core.Testing;
using Serilog;

namespace PelletTester.Forms;

/// <summary>Main window: menu, toolbar, tabs (Live, Report, Alarms, Charts) and status bar (spec section 9).</summary>
[SupportedOSPlatform("windows")]
internal sealed class MainForm : Form
{
    private const string AppTitle = "PelletForce - Compression Strength Tester";

    private readonly SettingsStore _settingsStore;
    private AppSettings _settings;
    private AppServices _services = null!;

    // Record shown in the Report / Charts tabs (current test or an opened file).
    private TestRecord? _shownRecord;
    private string? _shownPath;
    private bool _shownDirty;

    // ---- UI
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };
    private readonly TabPage _tabLive = new("Live Test");
    private readonly TabPage _tabReport = new("Report");
    private readonly TabPage _tabAlarms = new("Alarms");
    private readonly TabPage _tabCharts = new("Charts");
    private readonly LiveTestPanel _live = new() { Dock = DockStyle.Fill };
    private readonly ReportViewPanel _report = new() { Dock = DockStyle.Fill };
    private readonly AlarmPanel _alarmPanel = new() { Dock = DockStyle.Fill };
    private readonly ChartsPanel _charts = new() { Dock = DockStyle.Fill };
    private readonly TabPage _tabHistory = new("History");
    private readonly HistoryPanel _historyPanel = new() { Dock = DockStyle.Fill };

    private readonly ToolStripStatusLabel _stsPlc = new() { AutoSize = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.White };
    private readonly ToolStripStatusLabel _stsMachine = new() { AutoSize = false, Width = 220, TextAlign = ContentAlignment.MiddleLeft, BorderSides = ToolStripStatusLabelBorderSides.Left };
    private readonly ToolStripStatusLabel _stsAlarm = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft, BorderSides = ToolStripStatusLabelBorderSides.Left };
    private readonly ToolStripStatusLabel _stsFile = new() { AutoSize = false, Width = 300, TextAlign = ContentAlignment.MiddleLeft, BorderSides = ToolStripStatusLabelBorderSides.Left };
    private readonly ToolStripStatusLabel _stsFolder = new() { AutoSize = true, BorderSides = ToolStripStatusLabelBorderSides.Left };
    private readonly ToolStripStatusLabel _stsClock = new() { AutoSize = true, BorderSides = ToolStripStatusLabelBorderSides.Left };
    private readonly ToolStripStatusLabel _stsUser = new() { AutoSize = true, BorderSides = ToolStripStatusLabelBorderSides.Left };
    private readonly ToolStripStatusLabel _stsMaint = new() { AutoSize = true, BorderSides = ToolStripStatusLabelBorderSides.Left, IsLink = true };

    private ToolStripButton _tbNew = null!, _tbOpen = null!, _tbSave = null!, _tbPrint = null!, _tbStart = null!, _tbStop = null!, _tbReset = null!;
    private ToolStripMenuItem _miSave = null!, _miSaveAs = null!, _miCsv = null!, _miPdf = null!, _miPrint = null!, _miPreview = null!;
    private ToolStripMenuItem _miExcel = null!, _miLims = null!, _miParameters = null!, _miSettings = null!, _miUsers = null!, _miAudit = null!;

    // Automatic backup
    private DateTime _lastBackupCheck = DateTime.MinValue;
    private bool _backupRunning;

    private readonly System.Windows.Forms.Timer _uiTimer = new() { Interval = 500 };
    private bool _flash;
    private bool _closingConfirmed;

    public MainForm(SettingsStore settingsStore, AppSettings settings)
    {
        _settingsStore = settingsStore;
        _settings = settings;

        Font = UiTheme.UiFont();

        Icon = UiTheme.AppIcon ?? Icon;
        BackColor = UiTheme.Background;
        MinimumSize = new Size(1024, 700);
        Size = new Size(1366, 768);
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        AutoScaleMode = AutoScaleMode.Dpi;
        KeyPreview = true;

        BuildLayout();

        _historyPanel.OpenRequested += (_, path) => OpenTestFile(path);
        _historyPanel.ExportRequested += (_, list) => ExportHistoryExcel(list);
        _stsMaint.Click += (_, _) => ShowMaintenance();

        _alarmPanel.ResetButton.Click += async (_, _) => await AcknowledgeAlarmsAsync();
        _live.AcknowledgeButton.Click += async (_, _) => await AcknowledgeAlarmsAsync();
        _report.SavePdfButton.Click += (_, _) => ExportPdf();
        _report.PrintButton.Click += (_, _) => PrintReport();
        _live.StopButton.Click += async (_, _) => await StopTestAsync();
        _uiTimer.Tick += (_, _) => OnUiTimer();

        Load += (_, _) =>
        {
            StartServices();
            _uiTimer.Start();
        };
        Shown += async (_, _) =>
        {
            OfferRecovery();
            ShowDueReminders(startup: true);
            await RetryLimsOutboxAsync();
        };
        FormClosing += OnFormClosing;
    }

    // =====================================================================================================
    // Layout
    // =====================================================================================================

    private void BuildLayout()
    {
        // ---- Menu
        var menu = new MenuStrip { Font = UiTheme.UiFont(10f) };

        var mTest = new ToolStripMenuItem("&Test");
        mTest.DropDownItems.Add(new ToolStripMenuItem("&New Test...", null, async (_, _) => await NewTestAsync(), Keys.Control | Keys.N));
        mTest.DropDownItems.Add(new ToolStripMenuItem("&Open...", null, (_, _) => OpenTest(), Keys.Control | Keys.O));
        _miSave = new ToolStripMenuItem("&Save", null, (_, _) => SaveTest(saveAs: false), Keys.Control | Keys.S);
        _miSaveAs = new ToolStripMenuItem("Save &As...", null, (_, _) => SaveTest(saveAs: true));
        mTest.DropDownItems.Add(_miSave);
        mTest.DropDownItems.Add(_miSaveAs);
        mTest.DropDownItems.Add(new ToolStripSeparator());
        _miCsv = new ToolStripMenuItem("Export &CSV...", null, (_, _) => ExportCsv());
        _miPdf = new ToolStripMenuItem("Export P&DF...", null, (_, _) => ExportPdf());
        _miExcel = new ToolStripMenuItem("Export &Excel...", null, (_, _) => ExportExcel());
        _miLims = new ToolStripMenuItem("Send to &LIMS", null, async (_, _) => await SendToLimsAsync(manual: true));
        mTest.DropDownItems.Add(_miPdf);
        mTest.DropDownItems.Add(_miExcel);
        mTest.DropDownItems.Add(_miCsv);
        mTest.DropDownItems.Add(_miLims);
        mTest.DropDownItems.Add(new ToolStripSeparator());
        _miPrint = new ToolStripMenuItem("&Print...", null, (_, _) => PrintReport(), Keys.Control | Keys.P);
        _miPreview = new ToolStripMenuItem("Print Pre&view...", null, (_, _) => PrintPreview());
        mTest.DropDownItems.Add(_miPrint);
        mTest.DropDownItems.Add(_miPreview);
        mTest.DropDownItems.Add(new ToolStripSeparator());
        mTest.DropDownItems.Add(new ToolStripMenuItem("E&xit", null, (_, _) => Close()));

        // "Show" menu as in the old software (Crushing Strength / Initial Diameter / graphs), plus the new tabs.
        var mView = new ToolStripMenuItem("&Show");
        mView.DropDownItems.Add(new ToolStripMenuItem("&Live Test", null, (_, _) => _tabs.SelectedTab = _tabLive, Keys.F5));
        mView.DropDownItems.Add(new ToolStripMenuItem("&Report (Crushing Strength)", null, (_, _) => _tabs.SelectedTab = _tabReport, Keys.F6));
        mView.DropDownItems.Add(new ToolStripMenuItem("&Strength / Diameter Graphs", null, (_, _) => _tabs.SelectedTab = _tabCharts, Keys.F7));
        mView.DropDownItems.Add(new ToolStripMenuItem("&History and Trends", null, async (_, _) =>
        {
            _tabs.SelectedTab = _tabHistory;
            await _historyPanel.SearchAsync();
        }, Keys.F8));
        mView.DropDownItems.Add(new ToolStripMenuItem("&Alarms", null, (_, _) => _tabs.SelectedTab = _tabAlarms, Keys.F9));

        var mMachine = new ToolStripMenuItem("&Machine");
        _miParameters = new ToolStripMenuItem("Report &Parameters...", null, (_, _) => ShowParameters());
        mMachine.DropDownItems.Add(_miParameters);

        // "Diagnostics" menu as in the old software.
        var mDiag = new ToolStripMenuItem("&Diagnostics");
        mDiag.DropDownItems.Add(new ToolStripMenuItem("&Inputs and Outputs...", null, (_, _) =>
        {
            if (!DiagnosticsPasswordForm.Ask(this, "Inputs and Outputs"))
            {
                _services.Audit.Write("Inputs and Outputs: wrong diagnostics password");
                return;
            }
            _services.Audit.Write("Inputs and Outputs opened");
            // Outputs can be switched by hand (site merker program only, never during a test).
            Func<int, bool, Task>? writeOutput = _settings.PlcInterface == PlcInterface.MerkerTags ? WriteOutputAsync : null;
            using var f = new IoDiagnosticsForm(() => _services.Poller.LastStatus, writeOutput, () => !_services.Controller.IsBusy);
            f.ShowDialog(this);
        }));
        mDiag.DropDownItems.Add(new ToolStripMenuItem("&Calibration and Maintenance...", null, (_, _) => ShowMaintenance()));
        mDiag.DropDownItems.Add(new ToolStripMenuItem("C&onfiguration...", null, async (_, _) => await ShowConfigurationAsync()));
        mDiag.DropDownItems.Add(new ToolStripMenuItem("&Test PLC connection...", null, (_, _) =>
        {
            using var f = new PlcTestForm(_settings.PlcIp, _settings.PlcRack, _settings.PlcSlot, _settings.PlcInterface, _settings.PlcAliveBit);
            f.ShowDialog(this);
        }));
        mDiag.DropDownItems.Add(new ToolStripMenuItem("&PLC setup checklist...", null, (_, _) => ShowPlcChecklist()));

        var mTools = new ToolStripMenuItem("T&ools");
        _miSettings = new ToolStripMenuItem("&Settings...", null, (_, _) => ShowSettings());
        _miUsers = new ToolStripMenuItem("&Users...", null, (_, _) =>
        {
            if (!Require(Core.Security.Permission.ManageUsers)) return;
            using var f = new UsersForm(AppSession.Users, _services.Audit);
            f.ShowDialog(this);
        });
        _miAudit = new ToolStripMenuItem("&Audit Trail...", null, (_, _) =>
        {
            if (!Require(Core.Security.Permission.ViewAuditTrail)) return;
            using var f = new AuditTrailForm(_services.Audit, AppSession.Users.Users.Select(u => u.UserName));
            f.ShowDialog(this);
        });
        mTools.DropDownItems.Add(_miSettings);
        mTools.DropDownItems.Add(_miUsers);
        mTools.DropDownItems.Add(_miAudit);
        mTools.DropDownItems.Add(new ToolStripSeparator());
        mTools.DropDownItems.Add(new ToolStripMenuItem("&Change password...", null, (_, _) =>
        {
            if (AppSession.User is null) return;
            using var f = new ChangePasswordForm(AppSession.Users, AppSession.User, requireCurrent: true);
            if (f.ShowDialog(this) == DialogResult.OK) _services.Audit.Write("Password changed");
        }));
        mTools.DropDownItems.Add(new ToolStripSeparator());
        mTools.DropDownItems.Add(new ToolStripSeparator());
        mTools.DropDownItems.Add(new ToolStripMenuItem("Open &data folder", null, (_, _) => OpenFolder(_services.Folders.Root)));

        var mHelp = new ToolStripMenuItem("&Help");
        mHelp.DropDownItems.Add(new ToolStripMenuItem("&PLC setup checklist...", null, (_, _) => ShowPlcChecklist()));
        mHelp.DropDownItems.Add(new ToolStripMenuItem("&About...", null, (_, _) =>
        {
            using var f = new AboutForm();
            f.ShowDialog(this);
        }));

        menu.Items.AddRange(new ToolStripItem[] { mTest, mView, mMachine, mDiag, mTools, mHelp });

        // ---- Toolbar (large, touch friendly)
        var tool = new ToolStrip
        {
            GripStyle = ToolStripGripStyle.Hidden,
            AutoSize = false,
            Height = 56,
            Padding = new Padding(6, 4, 6, 4),
            Font = UiTheme.UiFont(10.5f, FontStyle.Bold),
            BackColor = Color.FromArgb(228, 231, 235),
        };
        ToolStripButton Btn(string text, EventHandler click, Color? back = null)
        {
            var b = new ToolStripButton(text)
            {
                AutoSize = false,
                Width = 120,
                Height = 46,
                DisplayStyle = ToolStripItemDisplayStyle.Text,
                Margin = new Padding(3, 0, 3, 0),
            };
            if (back is { } c)
            {
                b.BackColor = c;
                b.ForeColor = Color.White;
            }
            b.Click += click;
            tool.Items.Add(b);
            return b;
        }
        _tbNew = Btn("New Test", async (_, _) => await NewTestAsync());
        _tbOpen = Btn("Open", (_, _) => OpenTest());
        _tbSave = Btn("Save", (_, _) => SaveTest(saveAs: false));
        _tbPrint = Btn("Print", (_, _) => PrintPreview());
        tool.Items.Add(new ToolStripSeparator());
        _tbStart = Btn("START", async (_, _) => await StartTestAsync(), UiTheme.Green);
        _tbStop = Btn("STOP", async (_, _) => await StopTestAsync(), UiTheme.Red);
        tool.Items.Add(new ToolStripSeparator());
        _tbReset = Btn("Reset Alarms", async (_, _) => await AcknowledgeAlarmsAsync());
        _tbReset.Width = 140;
        tool.Items.Add(new ToolStripSeparator());
        Btn("Close", (_, _) => Close());

        // ---- Tabs
        _tabs.Font = UiTheme.UiFont(11f, FontStyle.Bold);
        _tabs.Padding = new Point(18, 6);
        _tabLive.Controls.Add(_live);
        _tabReport.Controls.Add(_report);
        _tabAlarms.Controls.Add(_alarmPanel);
        _tabCharts.Controls.Add(_charts);
        _tabHistory.Controls.Add(_historyPanel);
        _tabs.TabPages.AddRange(new[] { _tabLive, _tabReport, _tabCharts, _tabHistory, _tabAlarms });
        _tabCharts.Text = "Graphs";
        foreach (TabPage page in _tabs.TabPages)
        {
            page.Font = UiTheme.UiFont();
            page.BackColor = UiTheme.Background;
        }

        // ---- Status bar
        var status = new StatusStrip { Font = UiTheme.UiFont(10f), SizingGrip = true };
        status.Items.AddRange(new ToolStripItem[] { _stsPlc, _stsMachine, _stsAlarm, _stsMaint, _stsFile, _stsUser, _stsClock });

        Controls.Add(_tabs);
        // The toolbar (New Test / Open / Save / Print / START / STOP / Reset Alarms / Close) is not shown:
        // New Test etc. are in the Test menu, STOP TEST is on the Live Test tab.
        Controls.Add(menu);
        Controls.Add(status);
        MainMenuStrip = menu;
    }

    // =====================================================================================================
    // Services
    // =====================================================================================================

    private void StartServices()
    {
        var folders = AppServices.PrepareDataFolders(_settings);
        _services = AppServices.Create(_settings, folders);
        _services.Controller.AutoSavePdf = true;
        ApplyConfiguration();
        _services.Controller.ChartImageProvider = record =>
            _settings.IncludeChartsInPdf ? ChartsPanel.RenderImages(record) : [];

        var poller = _services.Poller;
        poller.ConnectionChanged += (_, e) => this.Ui(() => UpdateConnection(e.State, e.Message));
        poller.StatusUpdated += (_, s) => this.Ui(() => OnStatus(s));

        var alarms = _services.Alarms;
        alarms.AlarmsChanged += (_, _) => this.Ui(() =>
        {
            _alarmPanel.RefreshActive();
            UpdateCommands();
        });
        _alarmPanel.Attach(alarms);

        var ctrl = _services.Controller;
        ctrl.StateChanged += (_, state) => this.Ui(() => OnTestStateChanged(state));
        ctrl.PelletsReceived += (_, pellets) => this.Ui(() => _live.AddPellets(pellets));
        ctrl.PelletIgnored += (_, pellet) => this.Ui(() => _live.PelletIgnored(pellet));
        ctrl.TestFinished += (_, info) => this.Ui(() => OnTestFinished(info));

        Text = AppTitle;
        _stsFolder.Text = "Data: " + folders.Root;
        _stsFile.ToolTipText = "Data folder: " + folders.Root;
        _stsUser.Text = "User: " + AppSession.UserName + (AppSession.User is { } u ? $" ({u.Role})" : "");
        _historyPanel.History = _services.History;
        UpdateMaintenanceStatus();
        UpdateConnection(PlcConnectionState.Disconnected, "PLC Offline");
        OnTestStateChanged(ctrl.State);

        poller.Start();
    }

    private async Task RestartServicesAsync()
    {
        var old = _services;
        UseWaitCursor = true;
        try
        {
            await old.DisposeAsync();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Error while stopping services");
        }
        finally
        {
            UseWaitCursor = false;
        }
        StartServices();
    }

    // =====================================================================================================
    // Poller / controller events (already on UI thread)
    // =====================================================================================================

    private void UpdateConnection(PlcConnectionState state, string message)
    {
        switch (state)
        {
            case PlcConnectionState.Online:
                _stsPlc.Text = $"PLC Online {_services.Plc.Description}";
                _stsPlc.BackColor = UiTheme.Green;
                break;
            case PlcConnectionState.Connecting:
                _stsPlc.Text = $"Connecting {_services.Plc.Description}...";
                _stsPlc.BackColor = UiTheme.Amber;
                break;
            default:
                // Show the reason, e.g. "PLC Offline (Couldn't establish the connection to 192.168.0.1)".
                _stsPlc.Text = message.Length > 90 ? message[..90] + "..." : message;
                _stsPlc.ToolTipText = message + Environment.NewLine + "Help > Test PLC connection checks step by step.";
                _stsPlc.BackColor = UiTheme.Red;
                _live.UpdateStatus(null, _services.Alarms.ActiveAlarms.Count > 0);
                _stsMachine.Text = "Machine: -";
                break;
        }
        UpdateCommands();
    }

    private void OnStatus(MachineStatus s)
    {
        _live.UpdateStatus(s, _services.Alarms.ActiveAlarms.Count > 0);
        _stsMachine.Text = "Machine: " + s.StateText + (s.AutoMode ? " (Auto)" : " (Manual)");
        UpdateCommands();
    }

    private void OnTestStateChanged(TestState state)
    {
        var (text, color) = state switch
        {
            TestState.Idle => ("Idle", Color.DimGray),
            TestState.HeaderEntered => ("Ready to start", Color.DarkBlue),
            TestState.Starting => ("Starting...", UiTheme.Amber),
            TestState.Running => ("RUNNING", UiTheme.Green),
            TestState.Completed => ("COMPLETED", UiTheme.Green),
            TestState.Aborted => ("ABORTED", UiTheme.Red),
            _ => (state.ToString(), Color.Black),
        };
        _live.SetTestState(text, color);

        if (state is TestState.Starting or TestState.Running && _services.Controller.Current is { } rec)
        {
            _shownRecord = rec;
            _shownPath = null;
            _shownDirty = false;
            if (state == TestState.Starting) _live.ShowRecord(rec); // shows start time
            _stsFile.Text = "Test in progress";
        }
        UpdateCommands();
    }

    private void OnTestFinished(TestFinishedInfo info)
    {
        _shownRecord = info.Record;
        _shownPath = info.CcmPath;
        _shownDirty = info.CcmPath is null;
        _live.ShowRecord(info.Record);
        ShowReport();
        _charts.ShowRecord(info.Record);
        _tabs.SelectedTab = _tabReport;

        if (info.SaveError is not null)
            MessageBox.Show(this, info.SaveError, "Save error", MessageBoxButtons.OK, MessageBoxIcon.Warning);

        var rec = info.Record;
        _services.Audit.Write(rec.Status == TestStatus.Completed ? "Test completed" : "Test aborted",
            $"{rec.Header.Identification} / {rec.Header.SampleId} / {rec.Header.Client}: {rec.StatusText} {rec.AbortReason} -> {info.CcmPath}");
        try
        {
            _services.Maintenance.AddPellets(rec.Results.Count);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Cannot update pellet counter");
        }
        UpdateMaintenanceStatus();
        if (info.CcmPath is not null)
        {
            _ = SendToLimsAsync(manual: false);
            ResetLiveData(); // report saved -> clear the Live Test screen for the next test
        }

        if (info.Record.Status == TestStatus.Completed && _settings.AutoPrint)
            AutoPrint();
        else if (info.Record.IsAborted)
            MessageBox.Show(this, $"Test {info.Record.StatusText}.{Environment.NewLine}{info.Record.AbortReason}",
                "Test aborted", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void OnUiTimer()
    {
        _stsClock.Text = DateTime.Now.ToString("G");
        _flash = !_flash;

        var newest = _services?.Alarms.NewestActive;
        if (newest is not null)
        {
            int count = _services!.Alarms.ActiveAlarms.Count;
            bool unacked = _services.Alarms.NewestUnacknowledged is not null;
            _stsAlarm.Text = $"ALARM {newest.Definition.Code}: {newest.Definition.Text}" + (count > 1 ? $"  (+{count - 1} more)" : "")
                + (unacked ? "" : "  - acknowledged");
            // Flashes until acknowledged, then stays steady (dark red) while the fault is still there.
            _stsAlarm.BackColor = unacked && _flash ? UiTheme.Red : Color.FromArgb(120, 20, 20);
            _stsAlarm.ForeColor = Color.White;
        }
        else
        {
            _stsAlarm.Text = "No active alarms";
            _stsAlarm.BackColor = SystemColors.Control;
            _stsAlarm.ForeColor = SystemColors.ControlText;
        }

        if (_services is null) return;

        // Automatic backup: check every 10 minutes.
        if (_settings.BackupIntervalHours > 0 && DateTime.Now - _lastBackupCheck > TimeSpan.FromMinutes(10))
        {
            _lastBackupCheck = DateTime.Now;
            var last = _services.Backup.LastBackupTime(_settings.ResolvedBackupFolder);
            if (last is null || DateTime.Now - last > TimeSpan.FromHours(_settings.BackupIntervalHours))
                _ = RunBackupAsync(manual: false);
        }
    }

    private void UpdateCommands()
    {
        if (_services is null) return;
        var ctrl = _services.Controller;
        bool busy = ctrl.IsBusy;
        bool hasRecord = _shownRecord is not null && !busy;

        _tbNew.Enabled = !busy;
        _tbOpen.Enabled = !busy;
        _tbSave.Enabled = _miSave.Enabled = _miSaveAs.Enabled = hasRecord;
        _miCsv.Enabled = _miPdf.Enabled = _miExcel.Enabled = hasRecord;
        _miLims.Enabled = hasRecord && _settings.Lims.Enabled && _shownPath is not null;
        _tbPrint.Enabled = _miPrint.Enabled = _miPreview.Enabled = hasRecord;

        _miParameters.Enabled = AppSession.Can(Core.Security.Permission.EditParameters);
        _miSettings.Enabled = AppSession.Can(Core.Security.Permission.EditSettings);
        _miUsers.Enabled = AppSession.Can(Core.Security.Permission.ManageUsers);
        _miAudit.Enabled = AppSession.Can(Core.Security.Permission.ViewAuditTrail);
        bool canRun = AppSession.Can(Core.Security.Permission.RunTest);
        _tbNew.Enabled &= canRun;

        var reason = canRun ? ctrl.WhyCannotStart() : "Your user account cannot run tests.";
        _tbStart.Enabled = reason is null;
        _tbStart.ToolTipText = reason ?? "Start the test";
        _tbStart.BackColor = reason is null ? UiTheme.Green : UiTheme.Grey;
        _tbStop.Enabled = busy;
        _tbStop.BackColor = busy ? UiTheme.Red : UiTheme.Grey;
        _tbReset.Enabled = _services.Poller.IsOnline;
    }

    // =====================================================================================================
    // Commands
    // =====================================================================================================

    private async Task NewTestAsync()
    {
        if (_services.Controller.IsBusy) return;
        if (!ConfirmDiscardUnsaved()) return;

        using var form = new TestHeaderForm(_settings);
        var answer = form.ShowDialog(this);
        if (answer != DialogResult.OK)
        {
            SaveSettings(); // keep names removed from the Client / Operator lists
            return;
        }

        _settings.RememberHeader(form.Header);
        SaveSettings();
        try
        {
            _services.Controller.NewTest(form.Header, _settings.Configuration.BuildTestParameters(form.Header.PelletType, _settings.Parameters));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "New Test", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _shownRecord = _services.Controller.Current;
        _shownPath = null;
        _shownDirty = false;
        _services.Audit.Write("New test", $"{form.Header.Identification} / {form.Header.SampleId} / {form.Header.Client}, " +
            $"{form.Header.NumberOfPellets} pellets, {form.Header.PelletType}, {form.Header.Unit}");
        _live.ShowRecord(_shownRecord);
        _report.Clear();
        _charts.ShowRecord(null);
        _stsFile.Text = "New test (not started)";
        _tabs.SelectedTab = _tabLive;
        UpdateCommands();

        // Number of pellets to "Pellet_Target_N" (%MW122), then one pulse on "Start_Test" (%M4.2).
        bool sent = await SendNewTestToPlcAsync(form.Header.NumberOfPellets);
        if (sent && _settings.PlcInterface == PlcInterface.MerkerTags && _services.Controller.Current is { } rec)
        {
            rec.CreatedBy = AppSession.UserName;
            rec.Calibration = _services.Maintenance.Snapshot(DateTime.Now);
            await _services.Controller.BeginMerkerTestAsync(_services.Poller.LastStatus);
            _live.ShowRecord(rec);
            _services.Audit.Write("Test started", $"{rec.Header.Identification} / {rec.Header.SampleId}, {rec.Header.NumberOfPellets} pellets");
        }
    }

    private bool _pulseRunning;

    /// <summary>Inputs and Outputs window: writes one output merker (%M3.1 .. %M4.0) after the operator confirmed it.</summary>
    private async Task WriteOutputAsync(int index, bool value)
    {
        int absolute = PlcAddresses.M_OutputsFirstBit + index;
        var address = new PlcBitAddress(PlcAddresses.MemoryArea, absolute / 8, absolute % 8);
        using var plc = new S7PlcService(_settings.PlcIp, _settings.PlcRack, _settings.PlcSlot);
        await plc.ConnectAsync(CancellationToken.None);
        await plc.WriteBitAsync(address.Db, address.Byte, address.Bit, value, CancellationToken.None);
        _services.Audit.Write("Output switched by hand", $"{PlcAddresses.OutputNames[index]} {address} = {(value ? "ON" : "OFF")}");
    }

    /// <summary>Clears the Live Test tab (grid, counter, statistics); the report stays in the Report tab.</summary>
    private void ResetLiveData()
    {
        _live.ShowRecord(null);
        _live.SetTestState("Report saved - ready for New Test", UiTheme.Green);
    }

    /// <summary>
    /// New Test confirmed: writes the Number of Pellets to the PLC (Pellet_Target_N %MW122) and then sends the start pulse
    /// once (Start_Test %M4.2: TRUE, wait, FALSE). Uses its own short S7 connection, so it works even when the PLC program
    /// has no DB10 communication block.
    /// </summary>
    private async Task<bool> SendNewTestToPlcAsync(int pellets)
    {
        if (_pulseRunning) return false;
        PlcWordAddress? target = null;
        PlcBitAddress? pulse = null;
        if (_settings.PelletTargetEnabled && !PlcWordAddress.TryParse(_settings.PelletTargetAddress, out target))
        {
            MessageBox.Show(this, $"Number of pellets address \"{_settings.PelletTargetAddress}\" is not valid (Tools > Settings).",
                "New Test", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        if (_settings.StartPulseEnabled && !PlcBitAddress.TryParse(_settings.StartPulseAddress, out pulse))
        {
            MessageBox.Show(this, $"Start pulse address \"{_settings.StartPulseAddress}\" is not valid (Tools > Settings).",
                "New Test", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        if (target is null && pulse is null) return true;

        _pulseRunning = true;
        _tbNew.Enabled = false;
        var width = TimeSpan.FromMilliseconds(Math.Clamp(_settings.StartPulseMs, 50, 10_000));
        var what = string.Join(" + ", new[]
        {
            target is null ? null : $"{pellets} pellets -> {target}",
            pulse is null ? null : $"pulse {pulse} ({width.TotalMilliseconds:0} ms)",
        }.Where(x => x is not null));
        _stsFile.Text = "Sending to PLC: " + what + "...";
        UseWaitCursor = true;
        try
        {
            using var plc = new S7PlcService(_settings.PlcIp, _settings.PlcRack, _settings.PlcSlot);
            await plc.ConnectAsync(CancellationToken.None);
            await PlcPulse.SendNewTestAsync(plc, target, pellets, pulse, width);
            _services.Audit.Write("New test sent to PLC", what);
            _stsFile.Text = "Sent to PLC: " + what;
            return true;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Sending new test to PLC failed ({What})", what);
            _services.Audit.Write("New test to PLC FAILED", $"{what}: {ex.Message}");
            _stsFile.Text = "Sending to PLC FAILED";
            MessageBox.Show(this, $"The new test could not be sent to the PLC {_settings.PlcIp}:" + Environment.NewLine +
                what + Environment.NewLine + Environment.NewLine + ex.Message + Environment.NewLine + Environment.NewLine +
                "Check the PLC connection (Diagnostics > Test PLC connection), then repeat Test > New Test.",
                "New Test", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        finally
        {
            UseWaitCursor = false;
            _pulseRunning = false;
            UpdateCommands();
        }
    }

    private async Task StartTestAsync()
    {
        var reason = _services.Controller.WhyCannotStart();
        if (reason is not null)
        {
            MessageBox.Show(this, reason, "Start", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        // Same question as the old software when the calibration is overdue.
        bool expired = _services.Maintenance.CalibrationExpired(DateTime.Now);
        if (expired)
        {
            if (MessageBox.Show(this, "Calibration date expired. Are you sure you want to continue the test?", "Confirm",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
        }
        try
        {
            _tbStart.Enabled = false;
            _tabs.SelectedTab = _tabLive;
            if (_services.Controller.Current is { } rec)
            {
                rec.CreatedBy = AppSession.UserName;
                rec.Calibration = _services.Maintenance.Snapshot(DateTime.Now);
            }
            await _services.Controller.StartAsync();
            var h = _services.Controller.Current!.Header;
            _services.Audit.Write("Test started", $"{h.Identification} / {h.SampleId} / {h.Client}, {h.NumberOfPellets} pellets, operator {h.Operator}"
                + (expired ? ", CALIBRATION EXPIRED (confirmed)" : ""));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Start failed");
            MessageBox.Show(this, "The test could not be started:" + Environment.NewLine + ex.Message, "Start",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            UpdateCommands();
        }
    }

    /// <summary>
    /// STOP TEST button (Live Test tab): after confirmation sends one pulse to Stop_test (%M4.3) and, when the PC is
    /// running a DB10 test, stops it (the pellets so far are kept, the report is marked ABORTED).
    /// </summary>
    private async Task StopTestAsync()
    {
        if (MessageBox.Show(this, "Stop the test?", "Stop test", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;

        _live.StopButton.Enabled = false;
        try
        {
            _services.Audit.Write("Test stopped by operator");
            if (PlcBitAddress.TryParse(_settings.StopPulseAddress, out var stop))
            {
                var width = TimeSpan.FromMilliseconds(Math.Clamp(_settings.StartPulseMs, 50, 10_000));
                using var plc = new S7PlcService(_settings.PlcIp, _settings.PlcRack, _settings.PlcSlot);
                await plc.ConnectAsync(CancellationToken.None);
                await PlcPulse.SendAsync(plc, stop!, width);
                _services.Audit.Write("Stop pulse sent", $"{stop} for {width.TotalMilliseconds:0} ms");
                _stsFile.Text = $"Stop pulse sent ({stop})";
            }
            if (_services.Controller.IsBusy)
                await _services.Controller.StopAsync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Stop failed");
            _services.Audit.Write("Stop FAILED", ex.Message);
            MessageBox.Show(this, "Stop failed: " + PlcErrors.Describe(ex), "Stop", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _live.StopButton.Enabled = true;
        }
    }

    /// <summary>
    /// ACKNOWLEDGE / RESET ALARM: acknowledges the active alarms (the flashing stops) and pulses the PLC Reset
    /// (%M4.4 with the site program, Cmd_AlarmReset with DB10). An alarm whose fault is still present stays shown.
    /// </summary>
    private async Task AcknowledgeAlarmsAsync()
    {
        var codes = string.Join(", ", _services.Alarms.ActiveAlarms.Select(a => a.Definition.Code));
        int acked = _services.Alarms.Acknowledge(DateTime.Now);
        try
        {
            if (_settings.PlcInterface == PlcInterface.MerkerTags)
            {
                if (PlcBitAddress.TryParse(_settings.ResetPulseAddress, out var reset))
                {
                    using var plc = new S7PlcService(_settings.PlcIp, _settings.PlcRack, _settings.PlcSlot);
                    await plc.ConnectAsync(CancellationToken.None);
                    await PlcPulse.SendAsync(plc, reset!, TimeSpan.FromMilliseconds(Math.Clamp(_settings.StartPulseMs, 50, 10_000)));
                }
            }
            else
            {
                await _services.Controller.ResetAlarmsAsync();
            }
            _services.Audit.Write("Alarms acknowledged / reset", codes.Length > 0 ? codes : "no active alarm");
            _stsFile.Text = acked > 0 ? $"{acked} alarm(s) acknowledged, reset sent to PLC" : "Reset sent to PLC";
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Alarm reset failed");
            _services.Audit.Write("Alarm reset FAILED", ex.Message);
            MessageBox.Show(this, "Alarms acknowledged, but the reset could not be sent to the PLC:" + Environment.NewLine +
                PlcErrors.Describe(ex), "Acknowledge / Reset", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        _alarmPanel.RefreshActive();
    }

    private void OpenTest()
    {
        if (_services.Controller.IsBusy || !ConfirmDiscardUnsaved()) return;
        using var dlg = new OpenFileDialog
        {
            Filter = "CCM test files (*.ccm)|*.ccm|All files (*.*)|*.*",
            InitialDirectory = _services.Folders.Tests,
            Title = "Open test",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        OpenTestFile(dlg.FileName);
    }

    /// <summary>Opens a saved test (Open dialog or History tab).</summary>
    private void OpenTestFile(string path)
    {
        if (_services.Controller.IsBusy)
        {
            MessageBox.Show(this, "A test is running. Open the file after the test.", "Open", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!ConfirmDiscardUnsaved()) return;
        try
        {
            var record = TestFileStore.Load(path);
            _shownRecord = record;
            _shownPath = path;
            _shownDirty = false;
            _live.ShowRecord(record);
            ShowReport();
            _charts.ShowRecord(record);
            _tabs.SelectedTab = _tabReport;
            _services.Audit.Write("Test opened", path);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Open failed {File}", path);
            MessageBox.Show(this, "The file could not be opened:" + Environment.NewLine + ex.Message, "Open",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        UpdateCommands();
    }

    private void SaveTest(bool saveAs)
    {
        if (_shownRecord is null || _services.Controller.IsBusy) return;
        var path = _shownPath;
        if (saveAs || path is null)
        {
            using var dlg = new SaveFileDialog
            {
                Filter = "CCM test files (*.ccm)|*.ccm",
                FileName = TestFileStore.BuildFileName(_shownRecord),
                InitialDirectory = Path.GetDirectoryName(_shownPath) ?? _services.Store.Folders.TestsFor(_shownRecord.StartTime ?? DateTime.Now),
                Title = "Save test",
            };
            Directory.CreateDirectory(dlg.InitialDirectory);
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            path = dlg.FileName;
        }
        try
        {
            _services.Store.Save(_shownRecord, path);
            _services.Audit.Write("Test saved", path);
            if (ReferenceEquals(_shownRecord, _services.Controller.Current))
            {
                _services.Store.DeleteInProgress();
                ResetLiveData();
            }
            _shownPath = path;
            _shownDirty = false;
            ShowReport();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Save failed {File}", path);
            MessageBox.Show(this, "Save failed: " + ex.Message, "Save", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ExportCsv()
    {
        if (_shownRecord is null) return;
        using var dlg = new SaveFileDialog
        {
            Filter = "CSV files (*.csv)|*.csv",
            FileName = Path.ChangeExtension(TestFileStore.BuildFileName(_shownRecord), ".csv"),
            InitialDirectory = _services.Folders.Root,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            TestFileStore.ExportCsv(_shownRecord, dlg.FileName);
            _services.Audit.Write("Exported CSV", dlg.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "CSV export failed: " + ex.Message, "Export CSV", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ExportPdf()
    {
        if (_shownRecord is null) return;
        var record = _shownRecord;
        using var dlg = new SaveFileDialog
        {
            Filter = "PDF files (*.pdf)|*.pdf",
            FileName = Path.ChangeExtension(Path.GetFileName(_shownPath) ?? TestFileStore.BuildFileName(record), ".pdf"),
            InitialDirectory = _services.Folders.ReportsFor(record.StartTime ?? DateTime.Now),
        };
        Directory.CreateDirectory(dlg.InitialDirectory);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            UseWaitCursor = true;
            var charts = _settings.IncludeChartsInPdf ? ChartsPanel.RenderImages(record) : null;
            ReportPdfExporter.Export(BuildReportText(record), dlg.FileName, Path.GetFileNameWithoutExtension(dlg.FileName), charts);
            _services.Audit.Write("Exported PDF", dlg.FileName);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "PDF export failed");
            MessageBox.Show(this, "PDF export failed: " + ex.Message, "Export PDF", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private string BuildReportText(TestRecord record) =>
        ReportTextBuilder.Build(record, new ReportOptions
        {
            CompanyLine = _settings.CompanyName,
            FileName = _shownPath is null ? null : Path.GetFileName(_shownPath),
            PrintedAt = DateTime.Now,
            PrintedBy = AppSession.UserName,
        });

    private void ShowReport()
    {
        if (_shownRecord is null)
        {
            _report.Clear();
            return;
        }
        var title = (_shownPath is null ? "Report (not saved)" : Path.GetFileName(_shownPath)) + "  -  " + _shownRecord.StatusText;
        _report.ShowReport(title, BuildReportText(_shownRecord));
        _stsFile.Text = _shownPath is null ? "Not saved" : Path.GetFileName(_shownPath);
        _stsFile.ToolTipText = _shownPath;
    }

    private void PrintReport()
    {
        if (_shownRecord is null) return;
        using var printer = new ReportPrinter(BuildReportText(_shownRecord), DocumentName());
        using var dlg = new PrintDialog { Document = printer.Document, UseEXDialog = true, AllowSomePages = false };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        TryPrint(printer);
    }

    private void PrintPreview()
    {
        if (_shownRecord is null) return;
        using var printer = new ReportPrinter(BuildReportText(_shownRecord), DocumentName());
        using var preview = new PrintPreviewDialog
        {
            Document = printer.Document,
            Width = 1000,
            Height = 900,
            StartPosition = FormStartPosition.CenterParent,
            UseAntiAlias = true,
        };
        try
        {
            preview.ShowDialog(this);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Print preview failed");
            MessageBox.Show(this, "Print preview failed: " + ex.Message, "Print", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void AutoPrint()
    {
        if (_shownRecord is null) return;
        using var printer = new ReportPrinter(BuildReportText(_shownRecord), DocumentName());
        TryPrint(printer);
    }

    private void TryPrint(ReportPrinter printer)
    {
        try
        {
            printer.Document.Print();
            _services.Audit.Write("Report printed", DocumentName());
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Printing failed");
            MessageBox.Show(this, "Printing failed: " + ex.Message, "Print", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private string DocumentName() =>
        _shownPath is not null ? Path.GetFileNameWithoutExtension(_shownPath) :
        _shownRecord is not null ? Path.GetFileNameWithoutExtension(TestFileStore.BuildFileName(_shownRecord)) : "CCM report";

    private void ShowParameters()
    {
        if (!Require(Core.Security.Permission.EditParameters)) return;
        var ctrl = _services.Controller;
        using var form = new ParametersForm(_settings.Parameters);
        if (form.ShowDialog(this) != DialogResult.OK) return;

        var changes = DescribeChanges(_settings.Parameters, form.Parameters);
        _settings.Parameters = form.Parameters;
        SaveSettings();
        if (changes.Length > 0) _services.Audit.Write("Report parameters changed", changes);
        RefreshEnteredTest();
    }

    /// <summary>A test entered but not started yet takes the new parameters / standard.</summary>
    private void RefreshEnteredTest()
    {
        var ctrl = _services.Controller;
        if (ctrl.State == TestState.HeaderEntered && ctrl.Current is { } rec)
        {
            ctrl.NewTest(rec.Header, _settings.Configuration.BuildTestParameters(rec.Header.PelletType, _settings.Parameters));
            _shownRecord = ctrl.Current;
            _live.ShowRecord(_shownRecord);
        }
    }

    /// <summary>Diagnostics > Configuration (General, Standards, Calibration, Parameters) like the old software.</summary>
    private async Task ShowConfigurationAsync()
    {
        if (!Require(Core.Security.Permission.EditParameters)) return; // Supervisor: replaces the old diagnostics password
        bool canEdit = AppSession.Can(Core.Security.Permission.EditParameters);
        using var form = new ConfigurationForm(_settings, _services.Maintenance, canEdit);
        if (form.ShowDialog(this) != DialogResult.OK) return;

        bool folderChanged = !string.Equals(_settings.DataFolder.Trim(), form.DataFolder, StringComparison.OrdinalIgnoreCase);
        if (folderChanged && _services.Controller.IsBusy)
        {
            MessageBox.Show(this, "The destination folder cannot be changed while a test is running.", "Configuration",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (form.NewPassword is not null)
        {
            AppSession.SetPassword(form.NewPassword);
            _services.Audit.Write("Password changed", "Configuration > General");
        }
        var changes = DescribeChanges(_settings.Configuration, form.Configuration);
        if (folderChanged) changes += (changes.Length > 0 ? "; " : "") + $"DataFolder: \"{_settings.DataFolder}\" -> \"{form.DataFolder}\"";
        _settings.Configuration = form.Configuration;
        _settings.DataFolder = form.DataFolder;
        SaveSettings();
        if (changes.Length > 0) _services.Audit.Write("Configuration changed", changes);

        if (folderChanged)
        {
            AppLogging.Configure(AppServices.PrepareDataFolders(_settings).Logs);
            await RestartServicesAsync();
        }
        else
        {
            ApplyConfiguration();
        }
        RefreshEnteredTest();
        if (_shownRecord is not null && !_services.Controller.IsBusy) ShowReport();
    }

    /// <summary>Applies the machine configuration to the running services.</summary>
    private void ApplyConfiguration()
    {
        var cfg = _settings.Configuration;
        _services.Controller.AutoSaveTest = cfg.AutomaticSaving;
        _services.Controller.AutoSavePdf = cfg.AutomaticSaving;
        _services.Controller.MachineSerialNumber = cfg.MachineSerialNumber;
        _services.Folders.SubFolders = cfg.SubFolders;

        // "Days until New Calibration" drives the calibration reminders and the expired-calibration question.
        foreach (var item in _services.Maintenance.Items.Where(i => i.Kind == Core.Maintenance.MaintenanceKind.Calibration))
        {
            int days = item.Name == Core.Maintenance.MaintenanceStore.ForceCalibration ? cfg.ForceCalibrationDays
                : item.Name == Core.Maintenance.MaintenanceStore.DiameterCalibration ? cfg.DaysUntilNewCalibration
                : item.IntervalDays;
            if (item.IntervalDays == days) continue;
            item.IntervalDays = days;
            _services.Maintenance.UpsertItem(item);
        }
        UpdateMaintenanceStatus();
    }

    private async void ShowSettings()
    {
        if (!Require(Core.Security.Permission.EditSettings)) return;
        if (!DiagnosticsPasswordForm.Ask(this, "Settings"))
        {
            _services.Audit.Write("Settings: wrong password");
            return;
        }
        using var form = new SettingsForm(_settings);
        if (form.ShowDialog(this) != DialogResult.OK) return;

        var old = _settings;
        var updated = form.Settings;
        bool restart = old.PlcInterface != updated.PlcInterface
                       || old.PlcForceUnit != updated.PlcForceUnit
                       || old.PelletTargetAddress != updated.PelletTargetAddress
                       || old.PelletTargetEnabled != updated.PelletTargetEnabled
                       || old.PlcAliveBit != updated.PlcAliveBit
                       || old.PlcIp != updated.PlcIp
                       || old.PlcRack != updated.PlcRack
                       || old.PlcSlot != updated.PlcSlot
                       || old.PollIntervalMs != updated.PollIntervalMs
                       || !string.Equals(old.ResolvedDataFolder, updated.ResolvedDataFolder, StringComparison.OrdinalIgnoreCase);

        if (restart && _services.Controller.IsBusy)
        {
            MessageBox.Show(this, "PLC and folder changes cannot be applied while a test is running." +
                Environment.NewLine + "Stop the test first.", "Settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _settings = updated;
        SaveSettings();
        _services.Audit.Write("Settings changed", DescribeChanges(old, updated));
        _services.Controller.CompanyName = _settings.CompanyName;
        if (restart)
        {
            if (!string.Equals(old.ResolvedDataFolder, updated.ResolvedDataFolder, StringComparison.OrdinalIgnoreCase))
                AppLogging.Configure(AppServices.PrepareDataFolders(_settings).Logs);
            await RestartServicesAsync();
        }
        if (_shownRecord is not null && !_services.Controller.IsBusy) ShowReport();
    }

    private void SaveSettings()
    {
        try
        {
            _settingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Cannot save settings");
            MessageBox.Show(this, "Settings could not be saved: " + ex.Message + Environment.NewLine +
                "Check write access to " + _settingsStore.Path, "Settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ShowPlcChecklist()
    {
        MessageBox.Show(this,
            "Settings required in TIA Portal (PLC programmer):" + Environment.NewLine + Environment.NewLine +
            "1. CPU Properties > Protection & Security > Connection mechanisms:" + Environment.NewLine +
            "    tick \"Permit access with PUT/GET communication from remote partner\"." + Environment.NewLine + Environment.NewLine +
            "2. Access level: Full access (or a password the PC does not need to use)." + Environment.NewLine + Environment.NewLine +
            "3. DB10 (PC_Comm) and DB11 (Results) > Properties > Attributes:" + Environment.NewLine +
            "    untick \"Optimized block access\", then compile and download." + Environment.NewLine + Environment.NewLine +
            $"4. PLC IP {_settings.PlcIp} / 255.255.255.0 (rack {_settings.PlcRack}, slot {_settings.PlcSlot})." + Environment.NewLine +
            "    PC IP e.g. 192.168.0.10 / 255.255.255.0.",
            "PLC setup checklist", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static void OpenFolder(string folder)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = folder, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Cannot open folder {Folder}", folder);
        }
    }

    private bool ConfirmDiscardUnsaved()
    {
        if (!_shownDirty || _shownRecord is null) return true;
        return MessageBox.Show(this, "The current test has not been saved. Continue anyway?", "Unsaved test",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    // =====================================================================================================
    // Users, audit, maintenance, backup, LIMS, Excel
    // =====================================================================================================

    /// <summary>Checks the logged-in user's role; shows a message when the right is missing.</summary>
    private bool Require(Core.Security.Permission permission)
    {
        if (AppSession.Can(permission)) return true;
        MessageBox.Show(this, $"This function needs the role {Core.Security.Permissions.MinimumRole(permission)} or higher." +
            Environment.NewLine + $"Logged in: {AppSession.UserName} ({AppSession.User?.Role})", "Access denied",
            MessageBoxButtons.OK, MessageBoxIcon.Warning);
        _services.Audit.Write("Access denied", permission.ToString());
        return false;
    }

    /// <summary>"Name: old -> new" for every changed simple property (lists and nested objects as JSON).</summary>
    private static string DescribeChanges<T>(T before, T after)
    {
        var parts = new List<string>();
        foreach (var prop in typeof(T).GetProperties().Where(p => p.CanRead && p.GetIndexParameters().Length == 0))
        {
            if (prop.Name.Contains("Password", StringComparison.OrdinalIgnoreCase) || prop.Name.Contains("History") || prop.Name.StartsWith("Last")) continue;
            string a = System.Text.Json.JsonSerializer.Serialize(prop.GetValue(before));
            string b = System.Text.Json.JsonSerializer.Serialize(prop.GetValue(after));
            if (a != b) parts.Add($"{prop.Name}: {a} -> {b}");
        }
        return string.Join("; ", parts);
    }

    private void ExportExcel()
    {
        if (_shownRecord is null) return;
        var record = _shownRecord;
        using var dlg = new SaveFileDialog
        {
            Filter = "Excel workbook (*.xlsx)|*.xlsx",
            FileName = Path.ChangeExtension(Path.GetFileName(_shownPath) ?? TestFileStore.BuildFileName(record), ".xlsx"),
            InitialDirectory = _services.Folders.ReportsFor(record.StartTime ?? DateTime.Now),
        };
        Directory.CreateDirectory(dlg.InitialDirectory);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            Core.Export.ExcelExporter.ExportTest(record, dlg.FileName, _shownPath is null ? null : Path.GetFileName(_shownPath));
            _services.Audit.Write("Exported Excel", dlg.FileName);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Excel export failed");
            MessageBox.Show(this, "Excel export failed: " + ex.Message, "Export Excel", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ExportHistoryExcel(IReadOnlyList<TestSummary> tests)
    {
        if (tests.Count == 0)
        {
            MessageBox.Show(this, "Search first - the list is empty.", "Export Excel", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var dlg = new SaveFileDialog
        {
            Filter = "Excel workbook (*.xlsx)|*.xlsx",
            FileName = $"CCM_history_{DateTime.Now:yyyyMMdd}.xlsx",
            InitialDirectory = _services.Folders.Reports,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            Core.Export.ExcelExporter.ExportHistory(tests, dlg.FileName);
            _services.Audit.Write("Exported history to Excel", $"{tests.Count} tests -> {dlg.FileName}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Excel export failed: " + ex.Message, "Export Excel", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>Sends the shown test to the LIMS (automatic after each test, or Test > Send to LIMS).</summary>
    private async Task SendToLimsAsync(bool manual)
    {
        if (_shownRecord is not { } record || _shownPath is not { } path) return;
        if (!_settings.Lims.Enabled)
        {
            if (manual) MessageBox.Show(this, "LIMS export is switched off (Tools > Settings > LIMS).", "LIMS");
            return;
        }
        var lims = _services.Lims;
        var result = await Task.Run(() => lims.SendAsync(record, path));
        _services.Audit.Write(result.Ok ? "Sent to LIMS" : "LIMS transfer failed", $"{Path.GetFileName(path)}: {result.Message}");
        if (manual || !result.Ok)
            MessageBox.Show(this, result.Message, "LIMS", MessageBoxButtons.OK, result.Ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    private async Task RetryLimsOutboxAsync()
    {
        try
        {
            var lims = _services.Lims;
            int sent = await Task.Run(() => lims.RetryOutboxAsync());
            if (sent > 0) _services.Audit.Write("LIMS outbox sent", $"{sent} queued tests");
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "LIMS outbox retry failed");
        }
    }

    private void ShowMaintenance()
    {
        using var f = new MaintenanceForm(_services.Maintenance, _services.Audit, AppSession.Can(Core.Security.Permission.Maintenance));
        f.ShowDialog(this);
        UpdateMaintenanceStatus();
    }

    private void UpdateMaintenanceStatus()
    {
        var due = _services.Maintenance.DueItems(DateTime.Now);
        int overdue = due.Count(d => d.State == Core.Maintenance.DueState.Overdue);
        _stsMaint.Text = due.Count == 0 ? "Maintenance OK"
            : overdue > 0 ? $"{overdue} calibration/maintenance OVERDUE" : $"{due.Count} maintenance due soon";
        _stsMaint.BackColor = overdue > 0 ? UiTheme.FaultBack : due.Count > 0 ? UiTheme.WarningBack : SystemColors.Control;
        _stsMaint.ToolTipText = string.Join(Environment.NewLine, due.Select(d => $"{d.Item.Name}: {d.Text}"));
    }

    /// <summary>Calibration / maintenance reminder after login.</summary>
    private void ShowDueReminders(bool startup)
    {
        var due = _services.Maintenance.DueItems(DateTime.Now);
        UpdateMaintenanceStatus();
        if (due.Count == 0) return;
        var text = string.Join(Environment.NewLine, due.Take(12).Select(d =>
            (d.State == Core.Maintenance.DueState.Overdue ? "OVERDUE   " : "due soon  ") + d.Item.Name + "  -  " + d.Text));
        if (MessageBox.Show(this, "Calibration / maintenance reminder:" + Environment.NewLine + Environment.NewLine + text +
                Environment.NewLine + Environment.NewLine + "Open the Calibration and Maintenance window now?",
                "Reminder", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            ShowMaintenance();
    }

    private async Task RunBackupAsync(bool manual)
    {
        if (_backupRunning) return;
        if (manual && !Require(Core.Security.Permission.Backup)) return;
        _backupRunning = true;
        var backup = _services.Backup;
        var folder = _settings.ResolvedBackupFolder;
        try
        {
            var info = await Task.Run(() => backup.CreateBackup(folder));
            _services.Audit.Write(manual ? "Backup created" : "Automatic backup", $"{info.Path} ({info.SizeBytes / 1024} KB)");
            if (manual)
                MessageBox.Show(this, $"Backup created:{Environment.NewLine}{info.Path}", "Backup", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Backup failed");
            _services.Audit.Write("Backup failed", ex.Message);
            if (manual)
                MessageBox.Show(this, "Backup failed: " + ex.Message, "Backup", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _backupRunning = false;
        }
    }

    // =====================================================================================================
    // Startup / shutdown
    // =====================================================================================================

    private void OfferRecovery()
    {
        var ctrl = _services.Controller;
        if (!ctrl.HasRecoverableTest) return;

        var answer = MessageBox.Show(this,
            "A test was still running when the program was closed last time." + Environment.NewLine + Environment.NewLine +
            "Recover it? The pellets collected so far are saved as an ABORTED test." + Environment.NewLine +
            "(No = delete the recovery data)",
            "Recover test", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        try
        {
            if (answer == DialogResult.Yes)
            {
                var info = ctrl.RecoverInProgress();
                if (info is not null) OnTestFinished(info);
            }
            else if (answer == DialogResult.No)
            {
                ctrl.DiscardInProgress();
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Recovery failed");
            MessageBox.Show(this, "The test could not be recovered: " + ex.Message, "Recover test",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_closingConfirmed) return;
        if (AppSession.User is null && !_services.Controller.IsBusy)
        {
            // closed from the log-off screen
            _closingConfirmed = true;
            _ = _services.DisposeAsync();
            return;
        }

        if (_services.Controller.IsBusy)
        {
            if (MessageBox.Show(this, "A test is running. Close the program anyway?" + Environment.NewLine + Environment.NewLine +
                    "The test will be stopped and the pellets collected so far are kept.",
                    "Close", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }
        }
        else if (!ConfirmDiscardUnsaved())
        {
            e.Cancel = true;
            return;
        }

        // Shut down asynchronously, then close for real.
        e.Cancel = true;
        _closingConfirmed = true;
        _services.Audit.Write("Program closed");
        _uiTimer.Stop();
        try
        {
            if (_services.Controller.IsBusy)
                await _services.Controller.StopAsync("Program closed by operator");
            await _services.DisposeAsync();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Error during shutdown");
        }
        Close();
    }
}
