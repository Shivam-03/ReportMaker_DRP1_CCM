using System.Diagnostics;
using PelletTester.Core.Alarms;
using PelletTester.Core.Models;
using PelletTester.Core.Plc;
using PelletTester.Core.Reports;
using PelletTester.Core.Storage;
using Serilog;

namespace PelletTester.Core.Testing;

public enum TestState
{
    Idle,
    HeaderEntered,
    Starting,
    Running,
    Completed,
    Aborted,
}

/// <summary>Result of a finished (completed or aborted) test.</summary>
public sealed record TestFinishedInfo(TestRecord Record, string? CcmPath, string? PdfPath, string? SaveError);

/// <summary>
/// Test workflow state machine (spec section 6):
/// Idle -> HeaderEntered -> Starting -> Running -> Completed / Aborted.
/// Status updates come from the <see cref="PlcPoller"/> polling thread; events are raised on that thread.
/// </summary>
public sealed class TestController : IDisposable
{
    private static readonly ILogger Logger = Log.ForContext<TestController>();

    private readonly PlcPoller _poller;
    private readonly AlarmManager? _alarms;
    private readonly TestFileStore _store;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Timer _watchdog;
    private readonly Stopwatch _startWatch = new();
    private readonly Stopwatch _sinceLastStatus = Stopwatch.StartNew();
    private int _notRunningPolls;

    // Merker mode (site PLC program): last Pellet_count seen and edge memories.
    private int _lastCount;
    private bool _lastBatchComplete;
    private bool _lastAborted;
    private volatile bool _disposed;

    public TestController(PlcPoller poller, TestFileStore store, AlarmManager? alarms = null)
    {
        _poller = poller;
        _store = store;
        _alarms = alarms;
        _poller.AddStatusHandler(OnStatusAsync);
        _watchdog = new Timer(_ => _ = CheckCommunicationTimeoutAsync(), null, 1000, 1000);
    }

    private IPlcService Plc => _poller.Plc;

    // ------------------------------------------------------------------ Configuration

    /// <summary>Time allowed for the PLC to report Sts_Running after Cmd_Start.</summary>
    public TimeSpan StartTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Time allowed for the PLC to reset Cmd_ParamsWritten.</summary>
    public TimeSpan ParamsAckTimeout { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Abort the test if the PLC is offline for longer than this while running.</summary>
    public TimeSpan CommunicationLostTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Second line of the report title.</summary>
    public string CompanyName { get; set; } = ReportOptions.DefaultCompanyLine;

    /// <summary>Save the .ccm automatically at the end of the test (Configuration > General > Automatic Saving).</summary>
    public bool AutoSaveTest { get; set; } = true;

    /// <summary>
    /// Merker mode: Pellet_Target_N (%MW122). Each excluded pellet raises it by one, so the PLC crushes another pellet
    /// and the test still ends with Number of Pellets valid results. Null = not written.
    /// </summary>
    public PlcWordAddress? PelletTargetAddress { get; set; }

    /// <summary>
    /// Unit of the forces the PLC sends (kgf on site). The valid breaking-point range (50..700) is checked on the value
    /// AS SENT BY THE PLC, so a pellet the PLC reports as 710 is excluded even though it is 696 daN after conversion.
    /// </summary>
    public string PlcForceUnit { get; set; } = StrengthUnits.DaN;

    /// <summary>Merker mode: Stop_test (%M4.3), pulsed when the valid pellets are complete but the PLC still expects more.</summary>
    public PlcBitAddress? StopPulseAddress { get; set; }

    /// <summary>Machine serial number copied into every test.</summary>
    public string? MachineSerialNumber { get; set; }

    /// <summary>Automatic PDF copy at the end of each test (contract item 5b).</summary>
    public bool AutoSavePdf { get; set; } = true;

    /// <summary>Optional PNG charts appended to the automatic PDF ("Include charts in PDF").</summary>
    public Func<TestRecord, IReadOnlyList<byte[]>>? ChartImageProvider { get; set; }

    // ------------------------------------------------------------------ State

    public TestState State { get; private set; } = TestState.Idle;

    /// <summary>The current (or last) test.</summary>
    public TestRecord? Current { get; private set; }

    public bool IsBusy => State is TestState.Starting or TestState.Running;

    public event EventHandler<TestState>? StateChanged;

    /// <summary>New pellets were read from DB11 (the list contains only the new ones).</summary>
    public event EventHandler<IReadOnlyList<PelletResult>>? PelletsReceived;

    public event EventHandler<TestFinishedInfo>? TestFinished;

    /// <summary>A pellet was crushed but not stored: its breaking point is outside the valid range.</summary>
    public event EventHandler<PelletResult>? PelletIgnored;

    // ------------------------------------------------------------------ Commands

    /// <summary>"New Test": takes the header entered by the operator and a copy of the current parameters.</summary>
    public void NewTest(TestHeader header, TestParameters parameters)
    {
        if (IsBusy) throw new InvalidOperationException("A test is running.");
        var errors = header.Validate().Concat(parameters.Validate()).ToList();
        if (errors.Count > 0) throw new ArgumentException(string.Join(Environment.NewLine, errors));

        Current = new TestRecord
        {
            Header = header.Clone(),
            Parameters = parameters.Clone(),
            CompanyName = CompanyName,
            MachineSerialNumber = string.IsNullOrWhiteSpace(MachineSerialNumber) ? null : MachineSerialNumber,
            Status = TestStatus.InProgress,
        };
        SetState(TestState.HeaderEntered);
    }

    /// <summary>Returns null when Start is allowed, otherwise the reason why not.</summary>
    public string? WhyCannotStart()
    {
        if (State != TestState.HeaderEntered) return IsBusy ? "A test is running." : "Enter a new test first (New Test).";
        if (!_poller.IsOnline) return "PLC is offline.";
        if (_poller.Interface == PlcInterface.MerkerTags)
            return "With the site PLC program the machine is started by Test > New Test (Start_Test pulse %M4.2).";
        var s = _poller.LastStatus;
        if (s is null) return "No PLC status yet.";
        if (s.Running) return "Machine is already running.";
        if (!s.Ready) return "Machine is not ready.";
        if (_alarms?.HasActiveFault == true) return "A fault alarm is active.";
        return null;
    }

    public bool CanStart => WhyCannotStart() is null;

    /// <summary>Writes Set_PelletsToTest + setpoints, pulses Cmd_ParamsWritten, then sets Cmd_Start.</summary>
    public async Task StartAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var reason = WhyCannotStart();
            if (reason is not null) throw new InvalidOperationException(reason);
            var record = Current!;

            SetState(TestState.Starting);
            try
            {
                await Plc.WriteSetpointsAsync(record.Header.NumberOfPellets, record.Parameters, ct).ConfigureAwait(false);
                await Plc.SendCommandAsync(PlcCommand.ParamsWritten, ct).ConfigureAwait(false);
                await WaitForParamsAckAsync(ct).ConfigureAwait(false);

                var now = DateTime.Now;
                record.StartTime = now;
                record.Header.DateOfTest = now;
                record.Results.Clear();
                _notRunningPolls = 0;
                _startWatch.Restart();
                await Plc.SendCommandAsync(PlcCommand.Start, ct).ConfigureAwait(false);
                Logger.Information("Test started: {Id} / {Sample} / {Client}, {N} pellets",
                    record.Header.Identification, record.Header.SampleId, record.Header.Client, record.Header.NumberOfPellets);
                SaveInProgress(record);
            }
            catch
            {
                SetState(TestState.HeaderEntered);
                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task WaitForParamsAckAsync(CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < ParamsAckTimeout)
        {
            var status = await Plc.ReadStatusAsync(ct).ConfigureAwait(false);
            if (!status.CmdParamsWritten) return;
            await Task.Delay(50, ct).ConfigureAwait(false);
        }
        // TODO [TO CONFIRM]: should Start be refused when the PLC does not take the parameters?
        Logger.Warning("PLC did not reset Cmd_ParamsWritten within {Timeout} - starting anyway", ParamsAckTimeout);
    }

    /// <summary>
    /// Merker mode: the PLC was started by the New Test pulse (Start_Test %M4.2). From now on every increase of
    /// Pellet_count (%MW104) stores one pellet: Last_Crush_Value (%MD124), Initial_Diameter (%MD156), Deformation (%MD160),
    /// until Number of Pellets results are stored, Batch_Complete (%M5.3) rises, or Test_Aborted (%M6.1) rises.
    /// </summary>
    public async Task BeginMerkerTestAsync(MachineStatus? current, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (State != TestState.HeaderEntered || Current is null)
                throw new InvalidOperationException("Enter a new test first (New Test).");
            var record = Current;
            var now = DateTime.Now;
            record.StartTime = now;
            record.Header.DateOfTest = now;
            record.Results = new List<PelletResult>(record.Header.NumberOfPellets); // one slot per pellet of the test
            record.Parameters.AcceptRangeUnit = StrengthUnits.Normalize(PlcForceUnit);
            _lastCount = current?.PelletCounter ?? 0;
            _lastBatchComplete = current?.Complete ?? false;
            _lastAborted = current?.Aborted ?? false;
            Logger.Information("Merker test started: {Id}, {N} pellets, Pellet_count was {Count}",
                record.Header.Identification, record.Header.NumberOfPellets, _lastCount);
            SetState(TestState.Running);
            SaveInProgress(record);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Stop button (after confirmation): sends Cmd_Stop and finishes the test as aborted.</summary>
    public async Task StopAsync(string reason = "Stopped by operator", CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!IsBusy) return;
            if (_poller.Interface == PlcInterface.MerkerTags)
            {
                // Site program: the Stop_test pulse (%M4.3) is sent by the main form; keep the pellets so far.
                Finish(TestStatus.Aborted, reason);
                return;
            }
            try
            {
                await Plc.SendCommandAsync(PlcCommand.Stop, ct).ConfigureAwait(false);
                // Pick up a pellet that may have finished just before the stop.
                var status = await Plc.ReadStatusAsync(ct).ConfigureAwait(false);
                if (State == TestState.Running) await CollectAsync(status, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Logger.Warning(ex, "Could not send Stop to the PLC");
                reason += " (PLC not reachable)";
            }
            Finish(TestStatus.Aborted, reason);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Pulses Cmd_AlarmReset.</summary>
    public Task ResetAlarmsAsync(CancellationToken ct = default) => Plc.SendCommandAsync(PlcCommand.AlarmReset, ct);

    /// <summary>Parameters screen "Write to PLC" (not allowed during a test).</summary>
    public async Task WriteParametersAsync(int pelletsToTest, TestParameters parameters, CancellationToken ct = default)
    {
        if (IsBusy) throw new InvalidOperationException("Parameters cannot be written while a test is running.");
        var errors = parameters.Validate();
        if (errors.Count > 0) throw new ArgumentException(string.Join(Environment.NewLine, errors));
        await Plc.WriteSetpointsAsync(pelletsToTest, parameters, ct).ConfigureAwait(false);
        await Plc.SendCommandAsync(PlcCommand.ParamsWritten, ct).ConfigureAwait(false);
        Logger.Information("Parameters written to PLC");
    }

    /// <summary>Parameters screen "Read from PLC".</summary>
    public Task<MachineStatus> ReadPlcStatusAsync(CancellationToken ct = default) => Plc.ReadStatusAsync(ct);

    // ------------------------------------------------------------------ Crash recovery

    public bool HasRecoverableTest => _store.HasInProgress;

    /// <summary>
    /// Recovers the auto-saved in-progress test after a crash: it is saved as an aborted test (with the pellets collected
    /// so far) and the recovery file is removed. Returns null if there was nothing to recover.
    /// </summary>
    public TestFinishedInfo? RecoverInProgress()
    {
        var record = _store.LoadInProgress();
        if (record is null) return null;
        record.Status = TestStatus.Aborted;
        record.AbortReason = "Recovered after program restart";
        record.EndTime ??= DateTime.Now;
        var info = SaveFinished(record, force: true);
        Current = record;
        SetState(TestState.Aborted);
        return info;
    }

    public void DiscardInProgress() => _store.DeleteInProgress();

    // ------------------------------------------------------------------ Polling

    private async Task OnStatusAsync(MachineStatus status, CancellationToken ct)
    {
        _sinceLastStatus.Restart();
        _alarms?.Update(status.AlarmBits, status.Timestamp);

        if (!IsBusy) return; // fast path, no lock
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_poller.Interface == PlcInterface.MerkerTags)
            {
                if (State == TestState.Running) await CollectMerkerAsync(status, ct).ConfigureAwait(false);
                return;
            }

            switch (State)
            {
                case TestState.Starting:
                    if (status.Running)
                    {
                        _notRunningPolls = 0;
                        SetState(TestState.Running);
                        await CollectAsync(status, ct).ConfigureAwait(false);
                    }
                    else if (_startWatch.Elapsed > StartTimeout)
                    {
                        Finish(TestStatus.Aborted, "PLC did not start the test (timeout)");
                    }
                    break;

                case TestState.Running:
                    await CollectAsync(status, ct).ConfigureAwait(false);
                    if (status.Running)
                    {
                        _notRunningPolls = 0;
                    }
                    else if (status.Complete)
                    {
                        Finish(Current!.Results.Count + Current.IgnoredPellets >= Current.Header.NumberOfPellets ? TestStatus.Completed : TestStatus.Aborted,
                            "PLC reported complete before all pellets were received");
                    }
                    else if (status.Aborted)
                    {
                        Finish(TestStatus.Aborted, "Aborted by PLC");
                    }
                    else if (++_notRunningPolls >= 3)
                    {
                        Finish(TestStatus.Aborted, "PLC stopped running");
                    }
                    break;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Merker mode: stores one pellet per increase of Pellet_count; finishes the test when it is done.</summary>
    private async Task CollectMerkerAsync(MachineStatus status, CancellationToken ct)
    {
        var record = Current!;
        int target = record.Header.NumberOfPellets;
        int count = status.PelletCounter;

        if (count < _lastCount)
        {
            // The PLC reset Pellet_count at the start of the batch.
            _lastCount = count;
        }
        else if (count > _lastCount)
        {
            if (count - _lastCount > 1)
                Logger.Warning("Pellet_count jumped from {From} to {To}: {Missed} pellet(s) not captured (PC too slow?)",
                    _lastCount, count, count - _lastCount - 1);
            _lastCount = count;
            if (record.Results.Count < target)
            {
                int ignoredBefore = record.IgnoredPellets;
                Store(record, new PelletResult(record.Results.Count + 1, status.LastCrushValue, status.PelletDiameter, status.PelletDeformation));
                if (record.IgnoredPellets > ignoredBefore && PelletTargetAddress is { } targetAddress)
                {
                    // Excluded pellet: ask the PLC for one more, so Number of Pellets valid pellets are crushed.
                    short newTarget = (short)Math.Min(short.MaxValue, target + record.IgnoredPellets);
                    try
                    {
                        await Plc.WriteBytesAsync(targetAddress.Db, targetAddress.Byte, S7Codec.Int(newTarget), ct).ConfigureAwait(false);
                        Logger.Information("Pellet excluded - {Address} raised to {Target}", targetAddress, newTarget);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        Logger.Warning(ex, "Could not raise {Address} to {Target}", targetAddress, newTarget);
                    }
                }
            }
        }
        record.PlcValues = PlcTestValues.From(status) ?? record.PlcValues;

        bool completeRising = status.Complete && !_lastBatchComplete;
        bool abortedRising = status.Aborted && !_lastAborted;
        _lastBatchComplete = status.Complete;
        _lastAborted = status.Aborted;

        // The test needs Number of Pellets VALID pellets; excluded pellets are replaced by extra ones (see above).
        int crushed = record.Results.Count + record.IgnoredPellets;
        if (record.Results.Count >= target)
        {
            // Target number of valid pellets reached. If the PLC still expects more crushes, stop it.
            if (StopPulseAddress is { } stop && status.Running && status.PelletCounter < status.PelletTarget)
            {
                try
                {
                    await PlcPulse.SendAsync(Plc, stop, TimeSpan.FromMilliseconds(500), ct).ConfigureAwait(false);
                    Logger.Information("{Target} valid pellets reached - Stop_test {Address} sent", target, stop);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Logger.Warning(ex, "Could not send Stop_test {Address}", stop);
                }
            }
            Finish(TestStatus.Completed, "");
        }
        else if (abortedRising)
            Finish(TestStatus.Aborted, "Aborted by PLC (Test_Aborted)");
        else if (completeRising)
            Finish(TestStatus.Aborted, record.IgnoredPellets > 0
                ? $"PLC stopped after {crushed} pellets: {record.Results.Count} of {target} valid, {record.IgnoredPellets} excluded " +
                  "(the PLC must read Pellet_Target_N again during the test to crush replacement pellets)"
                : $"PLC reported Batch_Complete after {crushed} of {target} pellets");
    }

    /// <summary>Reads the new DB11 elements up to Act_PelletCounter in one block read.</summary>
    private async Task CollectAsync(MachineStatus status, CancellationToken ct)
    {
        var record = Current!;
        int target = record.Header.NumberOfPellets;
        int counter = Math.Min((int)status.PelletCounter, target);
        int have = record.Results.Count + record.IgnoredPellets; // DB11 elements already read
        if (status.PelletCounter < have)
        {
            Logger.Warning("PLC pellet counter went back from {Have} to {Counter} - ignored", have, status.PelletCounter);
            return;
        }
        if (counter <= have) return;

        var pellets = await Plc.ReadPelletsAsync(have + 1, counter, ct).ConfigureAwait(false);
        foreach (var p in pellets)
            Store(record, p with { Number = record.Results.Count + 1 });
    }

    /// <summary>Stores a pellet if its breaking point is in the valid range, otherwise counts it as ignored.</summary>
    private void Store(TestRecord record, PelletResult pellet)
    {
        double plcValue = StrengthUnits.FromDaN(pellet.Strength, PlcForceUnit); // back to the unit the PLC sent
        if (record.Parameters.IsAccepted(plcValue))
        {
            record.Results.Add(pellet);
            PelletsReceived?.Invoke(this, [pellet]);
        }
        else
        {
            record.IgnoredPellets++;
            Logger.Information("Pellet excluded: breaking point {Value} {Unit} outside {Min}..{Max}",
                plcValue, PlcForceUnit, record.Parameters.AcceptMinStrength, record.Parameters.AcceptMaxStrength);
            PelletIgnored?.Invoke(this, pellet);
        }
        SaveInProgress(record);
    }

    private async Task CheckCommunicationTimeoutAsync()
    {
        try
        {
            if (_disposed || !IsBusy || _poller.IsOnline) return;
            if (_sinceLastStatus.Elapsed < CommunicationLostTimeout) return;
            if (!await _gate.WaitAsync(0).ConfigureAwait(false)) return;
            try
            {
                if (IsBusy && !_poller.IsOnline && _sinceLastStatus.Elapsed >= CommunicationLostTimeout)
                    Finish(TestStatus.Aborted, $"PLC communication lost for more than {CommunicationLostTimeout.TotalSeconds:0} s");
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (ObjectDisposedException)
        {
            // shutting down
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Communication timeout check failed");
        }
    }

    // ------------------------------------------------------------------ Finish

    /// <summary>Must be called with the gate held.</summary>
    private void Finish(TestStatus status, string abortReason)
    {
        var record = Current!;
        record.EndTime = DateTime.Now;
        record.Status = status;
        record.AbortReason = status == TestStatus.Aborted ? abortReason : null;
        Logger.Information("Test finished: {Status} ({Count} of {N} pellets) {Reason}",
            status, record.Results.Count, record.Header.NumberOfPellets, record.AbortReason);

        var info = SaveFinished(record);
        SetState(status == TestStatus.Completed ? TestState.Completed : TestState.Aborted);
        TestFinished?.Invoke(this, info);
    }

    /// <summary>Auto-save .ccm + PDF copy, then remove the crash-recovery file.</summary>
    private TestFinishedInfo SaveFinished(TestRecord record, bool force = false)
    {
        string? ccm = null, pdf = null, error = null;
        if (!AutoSaveTest && !force)
        {
            // Automatic saving off: the operator saves manually; the recovery file is kept until then.
            return new TestFinishedInfo(record, null, null, null);
        }
        try
        {
            ccm = _store.DefaultPathFor(record);
            _store.Save(record, ccm);
            _store.DeleteInProgress();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Auto-save of test failed");
            error = "Test file could not be saved: " + ex.Message;
            ccm = null;
        }

        if (AutoSavePdf && ccm is not null)
        {
            try
            {
                pdf = _store.PdfPathFor(record, ccm);
                var text = ReportTextBuilder.Build(record, new ReportOptions
                {
                    CompanyLine = CompanyName,
                    FileName = Path.GetFileName(ccm),
                });
                IReadOnlyList<byte[]>? charts = null;
                try
                {
                    charts = ChartImageProvider?.Invoke(record);
                }
                catch (Exception ex)
                {
                    Logger.Warning(ex, "Chart rendering for PDF failed");
                }
                ReportPdfExporter.Export(text, pdf, Path.GetFileNameWithoutExtension(ccm), charts);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Automatic PDF report failed");
                error = (error is null ? "" : error + Environment.NewLine) + "PDF report could not be created: " + ex.Message;
                pdf = null;
            }
        }
        return new TestFinishedInfo(record, ccm, pdf, error);
    }

    private void SaveInProgress(TestRecord record)
    {
        try
        {
            _store.SaveInProgress(record);
        }
        catch (Exception ex)
        {
            Logger.Warning(ex, "In-progress auto-save failed");
        }
    }

    private void SetState(TestState state)
    {
        if (State == state) return;
        State = state;
        StateChanged?.Invoke(this, state);
    }

    public void Dispose()
    {
        _disposed = true;
        _watchdog.Dispose();
        _gate.Dispose();
    }
}
