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
    private const string AppTitle = "PelletTester - CCM Pellet Crushing Strength Tester";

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

    private readonly ToolStripStatusLabel _stsPlc = new() { AutoSize = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.White };
    private readonly ToolStripStatusLabel _stsMachine = new() { AutoSize = false, Width = 220, TextAlign = ContentAlignment.MiddleLeft, BorderSides = ToolStripStatusLabelBorderSides.Left };
    private readonly ToolStripStatusLabel _stsAlarm = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft, BorderSides = ToolStripStatusLabelBorderSides.Left };
    private readonly ToolStripStatusLabel _stsFile = new() { AutoSize = false, Width = 300, TextAlign = ContentAlignment.MiddleLeft, BorderSides = ToolStripStatusLabelBorderSides.Left };
    private readonly ToolStripStatusLabel _stsFolder = new() { AutoSize = true, BorderSides = ToolStripStatusLabelBorderSides.Left };
    private readonly ToolStripStatusLabel _stsClock = new() { AutoSize = true, BorderSides = ToolStripStatusLabelBorderSides.Left };

    private ToolStripButton _tbNew = null!, _tbOpen = null!, _tbSave = null!, _tbPrint = null!, _tbStart = null!, _tbStop = null!, _tbReset = null!;
    private ToolStripMenuItem _miSimIndicator = null!, _miSimulation = null!, _miSave = null!, _miSaveAs = null!, _miCsv = null!, _miPdf = null!, _miPrint = null!, _miPreview = null!;

    private readonly System.Windows.Forms.Timer _uiTimer = new() { Interval = 500 };
    private bool _flash;
    private bool _closingConfirmed;

    public MainForm(SettingsStore settingsStore, AppSettings settings)
    {
        _settingsStore = settingsStore;
        _settings = settings;

        Font = UiTheme.UiFont();
        BackColor = UiTheme.Background;
        MinimumSize = new Size(1024, 700);
        Size = new Size(1366, 768);
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        AutoScaleMode = AutoScaleMode.Dpi;
        KeyPreview = true;

        BuildLayout();

        _alarmPanel.ResetButton.Click += async (_, _) => await ResetAlarmsAsync();
        _uiTimer.Tick += (_, _) => OnUiTimer();

        Load += (_, _) =>
        {
            StartServices();
            _uiTimer.Start();
        };
        Shown += (_, _) => OfferRecovery();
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
        mTest.DropDownItems.Add(new ToolStripMenuItem("&New Test...", null, (_, _) => NewTest(), Keys.Control | Keys.N));
        mTest.DropDownItems.Add(new ToolStripMenuItem("&Open...", null, (_, _) => OpenTest(), Keys.Control | Keys.O));
        _miSave = new ToolStripMenuItem("&Save", null, (_, _) => SaveTest(saveAs: false), Keys.Control | Keys.S);
        _miSaveAs = new ToolStripMenuItem("Save &As...", null, (_, _) => SaveTest(saveAs: true));
        mTest.DropDownItems.Add(_miSave);
        mTest.DropDownItems.Add(_miSaveAs);
        mTest.DropDownItems.Add(new ToolStripSeparator());
        _miCsv = new ToolStripMenuItem("Export &CSV...", null, (_, _) => ExportCsv());
        _miPdf = new ToolStripMenuItem("Export P&DF...", null, (_, _) => ExportPdf());
        mTest.DropDownItems.Add(_miCsv);
        mTest.DropDownItems.Add(_miPdf);
        mTest.DropDownItems.Add(new ToolStripSeparator());
        _miPrint = new ToolStripMenuItem("&Print...", null, (_, _) => PrintReport(), Keys.Control | Keys.P);
        _miPreview = new ToolStripMenuItem("Print Pre&view...", null, (_, _) => PrintPreview());
        mTest.DropDownItems.Add(_miPrint);
        mTest.DropDownItems.Add(_miPreview);
        mTest.DropDownItems.Add(new ToolStripSeparator());
        mTest.DropDownItems.Add(new ToolStripMenuItem("E&xit", null, (_, _) => Close()));

        var mView = new ToolStripMenuItem("&View");
        mView.DropDownItems.Add(new ToolStripMenuItem("&Live Test", null, (_, _) => _tabs.SelectedTab = _tabLive, Keys.F5));
        mView.DropDownItems.Add(new ToolStripMenuItem("&Report", null, (_, _) => _tabs.SelectedTab = _tabReport, Keys.F6));
        mView.DropDownItems.Add(new ToolStripMenuItem("&Alarms", null, (_, _) => _tabs.SelectedTab = _tabAlarms, Keys.F7));
        mView.DropDownItems.Add(new ToolStripMenuItem("&Charts", null, (_, _) => _tabs.SelectedTab = _tabCharts, Keys.F8));

        var mMachine = new ToolStripMenuItem("&Machine");
        mMachine.DropDownItems.Add(new ToolStripMenuItem("&Parameters...", null, (_, _) => ShowParameters()));
        mMachine.DropDownItems.Add(new ToolStripMenuItem("&Reset Alarms", null, async (_, _) => await ResetAlarmsAsync()));

        var mTools = new ToolStripMenuItem("T&ools");
        mTools.DropDownItems.Add(new ToolStripMenuItem("&Settings...", null, (_, _) => ShowSettings()));
        mTools.DropDownItems.Add(new ToolStripSeparator());
        _miSimIndicator = new ToolStripMenuItem("Simulation mode: OFF") { Enabled = false };
        mTools.DropDownItems.Add(_miSimIndicator);
        _miSimulation = new ToolStripMenuItem("Simulator");
        _miSimulation.DropDownOpening += (_, _) => BuildSimulationMenu();
        _miSimulation.DropDownItems.Add("(empty)");
        mTools.DropDownItems.Add(_miSimulation);
        mTools.DropDownItems.Add(new ToolStripSeparator());
        mTools.DropDownItems.Add(new ToolStripMenuItem("Open &data folder", null, (_, _) => OpenFolder(_services.Folders.Root)));

        var mHelp = new ToolStripMenuItem("&Help");
        mHelp.DropDownItems.Add(new ToolStripMenuItem("&Test PLC connection...", null, (_, _) =>
        {
            using var f = new PlcTestForm(_settings.PlcIp, _settings.PlcRack, _settings.PlcSlot);
            f.ShowDialog(this);
        }));
        mHelp.DropDownItems.Add(new ToolStripMenuItem("&PLC setup checklist...", null, (_, _) => ShowPlcChecklist()));
        mHelp.DropDownItems.Add(new ToolStripMenuItem("&About...", null, (_, _) =>
        {
            using var f = new AboutForm();
            f.ShowDialog(this);
        }));

        menu.Items.AddRange(new ToolStripItem[] { mTest, mView, mMachine, mTools, mHelp });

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
        _tbNew = Btn("New Test", (_, _) => NewTest());
        _tbOpen = Btn("Open", (_, _) => OpenTest());
        _tbSave = Btn("Save", (_, _) => SaveTest(saveAs: false));
        _tbPrint = Btn("Print", (_, _) => PrintPreview());
        tool.Items.Add(new ToolStripSeparator());
        _tbStart = Btn("START", async (_, _) => await StartTestAsync(), UiTheme.Green);
        _tbStop = Btn("STOP", async (_, _) => await StopTestAsync(), UiTheme.Red);
        tool.Items.Add(new ToolStripSeparator());
        _tbReset = Btn("Reset Alarms", async (_, _) => await ResetAlarmsAsync());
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
        _tabs.TabPages.AddRange(new[] { _tabLive, _tabReport, _tabAlarms, _tabCharts });
        foreach (TabPage page in _tabs.TabPages)
        {
            page.Font = UiTheme.UiFont();
            page.BackColor = UiTheme.Background;
        }

        // ---- Status bar
        var status = new StatusStrip { Font = UiTheme.UiFont(10f), SizingGrip = true };
        status.Items.AddRange(new ToolStripItem[] { _stsPlc, _stsMachine, _stsAlarm, _stsFile, _stsFolder, _stsClock });

        Controls.Add(_tabs);
        Controls.Add(tool);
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
        ctrl.TestFinished += (_, info) => this.Ui(() => OnTestFinished(info));

        Text = AppTitle + (_settings.SimulationMode ? "   [SIMULATION]" : "");
        _miSimIndicator.Text = "Simulation mode: " + (_settings.SimulationMode ? "ON" : "OFF");
        _miSimulation.Visible = _settings.SimulationMode;
        _stsFolder.Text = "Data: " + folders.Root;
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
                _stsPlc.Text = _services.Plc.IsSimulation ? "Simulator Online" : $"PLC Online {_services.Plc.Description}";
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
            _stsAlarm.Text = $"ALARM {newest.Definition.Code}: {newest.Definition.Text}" + (count > 1 ? $"  (+{count - 1} more)" : "");
            _stsAlarm.BackColor = _flash ? UiTheme.Red : Color.FromArgb(120, 20, 20);
            _stsAlarm.ForeColor = Color.White;
        }
        else
        {
            _stsAlarm.Text = "No active alarms";
            _stsAlarm.BackColor = SystemColors.Control;
            _stsAlarm.ForeColor = SystemColors.ControlText;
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
        _miCsv.Enabled = _miPdf.Enabled = hasRecord;
        _tbPrint.Enabled = _miPrint.Enabled = _miPreview.Enabled = hasRecord;

        var reason = ctrl.WhyCannotStart();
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

    private void NewTest()
    {
        if (_services.Controller.IsBusy) return;
        if (!ConfirmDiscardUnsaved()) return;

        using var form = new TestHeaderForm(_settings);
        if (form.ShowDialog(this) != DialogResult.OK) return;

        _settings.RememberHeader(form.Header);
        SaveSettings();
        try
        {
            _services.Controller.NewTest(form.Header, _settings.Parameters);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "New Test", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _shownRecord = _services.Controller.Current;
        _shownPath = null;
        _shownDirty = false;
        _live.ShowRecord(_shownRecord);
        _report.Clear();
        _charts.ShowRecord(null);
        _stsFile.Text = "New test (not started)";
        _tabs.SelectedTab = _tabLive;
        UpdateCommands();
    }

    private async Task StartTestAsync()
    {
        var reason = _services.Controller.WhyCannotStart();
        if (reason is not null)
        {
            MessageBox.Show(this, reason, "Start", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try
        {
            _tbStart.Enabled = false;
            _tabs.SelectedTab = _tabLive;
            await _services.Controller.StartAsync();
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

    private async Task StopTestAsync()
    {
        if (!_services.Controller.IsBusy) return;
        if (MessageBox.Show(this, "Stop the running test?" + Environment.NewLine + Environment.NewLine +
                "The pellets tested so far are kept and the report is marked ABORTED.",
                "Stop test", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        try
        {
            await _services.Controller.StopAsync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Stop failed");
            MessageBox.Show(this, "Stop failed: " + ex.Message, "Stop", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task ResetAlarmsAsync()
    {
        try
        {
            await _services.Controller.ResetAlarmsAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Reset alarms failed: " + ex.Message, "Reset Alarms", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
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
        try
        {
            var record = TestFileStore.Load(dlg.FileName);
            _shownRecord = record;
            _shownPath = dlg.FileName;
            _shownDirty = false;
            _live.ShowRecord(record);
            ShowReport();
            _charts.ShowRecord(record);
            _tabs.SelectedTab = _tabReport;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Open failed {File}", dlg.FileName);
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
        if (!PasswordForm.Ask(this, _settings, "The Parameters screen")) return;
        var ctrl = _services.Controller;
        bool online = _services.Poller.IsOnline;
        using var form = new ParametersForm(
            _settings.Parameters,
            online && !ctrl.IsBusy ? p => ctrl.WriteParametersAsync(_settings.LastNumberOfPellets, p) : null,
            online ? () => ctrl.ReadPlcStatusAsync() : null);
        if (form.ShowDialog(this) != DialogResult.OK) return;

        _settings.Parameters = form.Parameters;
        SaveSettings();

        // A test entered but not started yet uses the new values.
        if (ctrl.State == TestState.HeaderEntered && ctrl.Current is { } rec)
        {
            ctrl.NewTest(rec.Header, _settings.Parameters);
            _shownRecord = ctrl.Current;
            _live.ShowRecord(_shownRecord);
        }
    }

    private async void ShowSettings()
    {
        if (!PasswordForm.Ask(this, _settings, "The Settings screen")) return;
        using var form = new SettingsForm(_settings);
        if (form.ShowDialog(this) != DialogResult.OK) return;

        var old = _settings;
        var updated = form.Settings;
        bool restart = old.SimulationMode != updated.SimulationMode
                       || old.SimulationFast != updated.SimulationFast
                       || old.PlcIp != updated.PlcIp
                       || old.PlcRack != updated.PlcRack
                       || old.PlcSlot != updated.PlcSlot
                       || old.PollIntervalMs != updated.PollIntervalMs
                       || !string.Equals(old.ResolvedDataFolder, updated.ResolvedDataFolder, StringComparison.OrdinalIgnoreCase);

        if (restart && _services.Controller.IsBusy)
        {
            MessageBox.Show(this, "PLC, simulation and folder changes cannot be applied while a test is running." +
                Environment.NewLine + "Stop the test first.", "Settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _settings = updated;
        SaveSettings();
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

    private void BuildSimulationMenu()
    {
        _miSimulation.DropDownItems.Clear();
        var sim = _services.Simulator;
        if (sim is null)
        {
            _miSimulation.DropDownItems.Add(new ToolStripMenuItem("(simulation mode is off)") { Enabled = false });
            return;
        }

        var inject = new ToolStripMenuItem("Inject test alarm");
        foreach (var def in _services.Alarms.Definitions.OrderBy(d => d.Bit))
        {
            var d = def;
            inject.DropDownItems.Add(new ToolStripMenuItem($"{d.Code}  {d.Text} ({d.Severity})", null, (_, _) => sim.InjectAlarm(d.Bit)));
        }
        _miSimulation.DropDownItems.Add(inject);
        _miSimulation.DropDownItems.Add(new ToolStripMenuItem("Simulate communication loss", null, (_, _) =>
            sim.SimulateCommunicationFailure = !sim.SimulateCommunicationFailure)
        {
            Checked = sim.SimulateCommunicationFailure,
        });
        _miSimulation.DropDownItems.Add(new ToolStripMenuItem("Fast pellets (0.1 s)", null, (_, _) =>
            sim.PelletIntervalSeconds = sim.PelletIntervalSeconds <= SimulatedPlcService.FastPelletInterval
                ? SimulatedPlcService.NormalPelletInterval
                : SimulatedPlcService.FastPelletInterval)
        {
            Checked = sim.PelletIntervalSeconds <= SimulatedPlcService.FastPelletInterval,
        });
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
