using PelletTester.Core.Alarms;
using PelletTester.Core.Models;
using PelletTester.Core.Plc;
using PelletTester.Core.Storage;
using PelletTester.Core.Testing;

namespace PelletTester.Tests;

/// <summary>End-to-end tests of the test workflow against the simulated machine.</summary>
public sealed class TestControllerTests : IAsyncLifetime
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("pt-ctrl-");
    private readonly SimulatedPlcService _sim = new(pelletIntervalSeconds: 0.02, seed: 1);
    private PlcPoller _poller = null!;
    private TestController _controller = null!;
    private AlarmManager _alarms = null!;
    private TestFileStore _store = null!;

    public async Task InitializeAsync()
    {
        var folders = new DataFolders(_dir.FullName);
        folders.EnsureCreated();
        _store = new TestFileStore(folders);
        _alarms = new AlarmManager(AlarmDefinition.Defaults(), new AlarmLog(folders.Alarms));
        _poller = new PlcPoller(_sim)
        {
            PollInterval = TimeSpan.FromMilliseconds(20),
            ReconnectInterval = TimeSpan.FromMilliseconds(100),
            Interface = PlcInterface.DataBlocks,
        };
        _controller = new TestController(_poller, _store, _alarms);
        _poller.Start();
        await WaitUntil(() => _poller.IsOnline && _poller.LastStatus?.Ready == true);
    }

    public async Task DisposeAsync()
    {
        await _poller.DisposeAsync();
        _controller.Dispose();
        _sim.Dispose();
        _dir.Delete(true);
    }

    private static TestHeader Header(int n) => new()
    {
        Identification = "UNIT TEST",
        SampleId = "IOP",
        Client = "ESI",
        Operator = "XUNIT",
        NumberOfPellets = n,
    };

    private static async Task WaitUntil(Func<bool> condition, int timeoutMs = 15000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException("Condition not reached.");
            await Task.Delay(10);
        }
    }

    private Task<TestFinishedInfo> FinishedTask()
    {
        var tcs = new TaskCompletionSource<TestFinishedInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
        _controller.TestFinished += (_, info) => tcs.TrySetResult(info);
        return tcs.Task;
    }

    [Fact]
    public async Task CompleteTest_CollectsAllPellets_AndAutoSaves()
    {
        var finished = FinishedTask();
        var received = new List<PelletResult>();
        _controller.PelletsReceived += (_, p) => { lock (received) received.AddRange(p); };

        _controller.NewTest(Header(100), new TestParameters());
        Assert.Equal(TestState.HeaderEntered, _controller.State);
        await _controller.StartAsync();

        var info = await finished.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(TestState.Completed, _controller.State);
        Assert.Equal(TestStatus.Completed, info.Record.Status);
        Assert.Equal(Enumerable.Range(1, 100), info.Record.Results.Select(r => r.Number));
        Assert.Equal(100, received.Count);
        Assert.All(info.Record.Results, r =>
        {
            Assert.InRange(r.Strength, 50, 700);
            Assert.InRange(r.Diameter, 10.0, 12.5);
            Assert.InRange(r.Deformation, 0.2, 1.0);
        });

        // Results equal what the PLC holds in DB11
        var db11 = await _sim.ReadPelletsAsync(1, 100);
        Assert.Equal(db11, info.Record.Results);

        // Setpoints were written to DB10
        var status = await _sim.ReadStatusAsync();
        Assert.Equal(100, status.SetPelletsToTest);
        Assert.Equal(98f, status.SetMinForce);
        Assert.Equal(588f, status.SetMaxForce);

        Assert.True(File.Exists(info.CcmPath));
        Assert.True(File.Exists(info.PdfPath));
        Assert.Null(info.SaveError);
        Assert.False(_store.HasInProgress);
        Assert.Equal(100, TestFileStore.Load(info.CcmPath!).Results.Count);
    }

    [Fact]
    public async Task Stop_AbortsTest_AndKeepsCollectedPellets()
    {
        _sim.PelletIntervalSeconds = 0.05;
        var finished = FinishedTask();
        _controller.NewTest(Header(200), new TestParameters());
        await _controller.StartAsync();
        await WaitUntil(() => _controller.Current!.Results.Count >= 5);

        await _controller.StopAsync();
        var info = await finished.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(TestState.Aborted, _controller.State);
        Assert.Equal(TestStatus.Aborted, info.Record.Status);
        Assert.InRange(info.Record.Results.Count, 5, 199);
        Assert.Equal("Stopped by operator", info.Record.AbortReason);
        Assert.StartsWith("ABORTED — ", info.Record.StatusText);
        Assert.True(File.Exists(info.CcmPath));
    }

    [Fact]
    public async Task FaultAlarm_BlocksStart_UntilReset()
    {
        _sim.InjectAlarm(0); // A001 emergency stop (Fault)
        await WaitUntil(() => _alarms.HasActiveFault);
        _controller.NewTest(Header(10), new TestParameters());

        Assert.False(_controller.CanStart);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _controller.StartAsync());
        Assert.Equal("A001", _alarms.ActiveAlarms.Single().Definition.Code);

        await _controller.ResetAlarmsAsync();
        await WaitUntil(() => !_alarms.HasActiveFault && _poller.LastStatus!.Ready);
        Assert.True(_controller.CanStart);
        Assert.Contains(_alarms.SessionHistory, a => a.Definition.Code == "A001" && a.ClearedAt is not null);

        var log = _alarms.History!.Read(DateTime.Today, DateTime.Today);
        Assert.Contains(log, e => e.Code == "A001" && e.Event == AlarmLog.Raised);
        Assert.Contains(log, e => e.Code == "A001" && e.Event == AlarmLog.Cleared);
    }

    [Fact]
    public async Task PlcAbort_DuringTest_ProducesAbortedRecord()
    {
        _sim.PelletIntervalSeconds = 0.05;
        var finished = FinishedTask();
        _controller.NewTest(Header(200), new TestParameters());
        await _controller.StartAsync();
        await WaitUntil(() => _controller.Current!.Results.Count >= 3);

        _sim.InjectAlarm(8); // safety door open -> PLC aborts
        var info = await finished.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(TestStatus.Aborted, info.Record.Status);
        Assert.Equal("Aborted by PLC", info.Record.AbortReason);
        Assert.True(info.Record.Results.Count >= 3);
    }

    [Fact]
    public async Task ShortCommunicationLoss_NoPelletIsLost()
    {
        _sim.PelletIntervalSeconds = 0.03;
        var finished = FinishedTask();
        _controller.NewTest(Header(60), new TestParameters());
        await _controller.StartAsync();
        await WaitUntil(() => _controller.Current!.Results.Count >= 5);

        _sim.SimulateCommunicationFailure = true;
        await WaitUntil(() => !_poller.IsOnline);
        await Task.Delay(400); // machine keeps crushing pellets while the PC is offline
        _sim.SimulateCommunicationFailure = false;

        var info = await finished.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(TestStatus.Completed, info.Record.Status);
        Assert.Equal(Enumerable.Range(1, 60), info.Record.Results.Select(r => r.Number));
    }

    [Fact]
    public async Task LongCommunicationLoss_AbortsTest()
    {
        _controller.CommunicationLostTimeout = TimeSpan.FromSeconds(1);
        _sim.PelletIntervalSeconds = 0.05;
        var finished = FinishedTask();
        _controller.NewTest(Header(200), new TestParameters());
        await _controller.StartAsync();
        await WaitUntil(() => _controller.Current!.Results.Count >= 2);

        _sim.SimulateCommunicationFailure = true;
        var info = await finished.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(TestStatus.Aborted, info.Record.Status);
        Assert.Contains("communication lost", info.Record.AbortReason);
    }

    [Fact]
    public async Task InProgressFile_CanBeRecovered()
    {
        _sim.PelletIntervalSeconds = 0.05;
        _controller.NewTest(Header(200), new TestParameters());
        await _controller.StartAsync();
        await WaitUntil(() => _controller.Current!.Results.Count >= 4);
        Assert.True(_store.HasInProgress);

        // Simulate a crash: a fresh controller (new program start) finds the in-progress file.
        await _controller.StopAsync();
        var saved = _store.LoadInProgress();
        Assert.Null(saved); // stop finished cleanly -> nothing to recover

        var record = TestData.Record(10);
        record.Status = TestStatus.InProgress;
        _store.SaveInProgress(record);
        Assert.True(_controller.HasRecoverableTest);

        var info = _controller.RecoverInProgress()!;
        Assert.Equal(TestStatus.Aborted, info.Record.Status);
        Assert.Equal(10, info.Record.Results.Count);
        Assert.False(_store.HasInProgress);
        Assert.True(File.Exists(info.CcmPath));
    }
}
