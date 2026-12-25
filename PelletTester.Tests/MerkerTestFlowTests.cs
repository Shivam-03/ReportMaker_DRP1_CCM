using PelletTester.Core.Models;
using PelletTester.Core.Plc;
using PelletTester.Core.Storage;
using PelletTester.Core.Testing;

namespace PelletTester.Tests;

/// <summary>Site PLC program (merker tags): the PC collects one pellet per Pellet_count increase.</summary>
public sealed class MerkerTestFlowTests : IAsyncLifetime
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("pt-merker-");
    private readonly SimulatedPlcService _sim = new(autoRun: false);
    private PlcPoller _poller = null!;
    private TestController _controller = null!;
    private TestFileStore _store = null!;

    public async Task InitializeAsync()
    {
        var folders = new DataFolders(_dir.FullName);
        folders.EnsureCreated();
        _store = new TestFileStore(folders);
        _poller = new PlcPoller(_sim)
        {
            Interface = PlcInterface.MerkerTags,
            PollInterval = TimeSpan.FromMilliseconds(20),
            ReconnectInterval = TimeSpan.FromMilliseconds(50),
        };
        _controller = new TestController(_poller, _store);
        _poller.Start();
        await WaitUntil(() => _poller.IsOnline && _poller.LastStatus is not null);
    }

    public async Task DisposeAsync()
    {
        await _poller.DisposeAsync();
        _controller.Dispose();
        _sim.Dispose();
        _dir.Delete(true);
    }

    // ---- the "PLC": write the tags like the site program does
    private async Task Real(int offset, float v)
    {
        var b = new byte[4];
        S7Codec.SetReal(b, 0, v);
        await _sim.WriteBytesAsync(PlcAddresses.MemoryArea, offset, b, default);
    }

    private Task Int(int offset, short v) => _sim.WriteBytesAsync(PlcAddresses.MemoryArea, offset, S7Codec.Int(v), default);

    private Task Bit(int absoluteBit, bool v) =>
        _sim.WriteBitAsync(PlcAddresses.MemoryArea, absoluteBit / 8, absoluteBit % 8, v, default);

    /// <summary>One pellet: values first, then Pellet_count := n (rule 4 of the tag list).</summary>
    private async Task CrushPellet(short n, float strength, float diameter, float deformation)
    {
        await Real(PlcAddresses.MD_LastCrushValue, strength);
        await Real(PlcAddresses.MD_InitialDiameter, diameter);
        await Real(PlcAddresses.MD_Deformation, deformation);
        await Int(PlcAddresses.MW_PelletCount, n);
        int Handled() => _controller.Current!.Results.Count + _controller.Current.IgnoredPellets;
        int seen = Handled();
        await WaitUntil(() => Handled() > seen || _controller.State != TestState.Running);
    }

    private static TestHeader Header(int n) => new() { Identification = "SITE", Operator = "OP", NumberOfPellets = n };

    [Fact]
    public async Task TenPellets_AreStoredWithStrengthDiameterDeformation_ThenCompleted()
    {
        await Int(PlcAddresses.MW_PelletCount, 7); // left over from the previous batch
        await WaitUntil(() => _poller.LastStatus!.PelletCounter == 7);

        var finished = new TaskCompletionSource<TestFinishedInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
        _controller.TestFinished += (_, i) => finished.TrySetResult(i);

        _controller.NewTest(Header(10), new TestParameters());
        await _controller.BeginMerkerTestAsync(_poller.LastStatus);
        Assert.Equal(TestState.Running, _controller.State);

        await Int(PlcAddresses.MW_PelletCount, 0); // PLC resets the counter at Start_Test
        await WaitUntil(() => _poller.LastStatus!.PelletCounter == 0);
        for (short n = 1; n <= 10; n++)
            await CrushPellet(n, 200 + n * 10, 10 + n * 0.1f, 0.3f + n * 0.01f);

        var info = await finished.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var r = info.Record;
        Assert.Equal(TestStatus.Completed, r.Status);
        Assert.Equal(Enumerable.Range(1, 10), r.Results.Select(p => p.Number));
        Assert.Equal(210, r.Results[0].Strength, 3);
        Assert.Equal(10.1, r.Results[0].Diameter, 3);
        Assert.Equal(0.31, r.Results[0].Deformation, 3);
        Assert.Equal(300, r.Results[9].Strength, 3);
        var stats = Core.Reports.Statistics.Compute(r.Results, r.Parameters);
        Assert.Equal(210, stats.MinimumStrength, 3);
        Assert.Equal(300, stats.MaximumStrength, 3);
        Assert.True(File.Exists(info.CcmPath));
    }

    [Fact]
    public async Task BatchCompleteBeforeAllPellets_IsAborted_AndStopKeepsPellets()
    {
        var finished = new TaskCompletionSource<TestFinishedInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
        _controller.TestFinished += (_, i) => finished.TrySetResult(i);
        _controller.NewTest(Header(100), new TestParameters());
        await _controller.BeginMerkerTestAsync(_poller.LastStatus);

        await CrushPellet(1, 250, 11, 0.4f);
        await CrushPellet(2, 260, 11, 0.4f);
        await Bit(PlcAddresses.M_BatchComplete, true);

        var info = await finished.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(TestStatus.Aborted, info.Record.Status);
        Assert.Equal(2, info.Record.Results.Count);
        Assert.Contains("Batch_Complete after 2 of 100", info.Record.AbortReason);
    }

    [Fact]
    public async Task ExcludedPellets_AreNotCounted_PlcGetsReplacementPellets_UntilNValid()
    {
        _controller.PelletTargetAddress = PlcWordAddress.Parse(PlcAddresses.PelletTargetWord);
        var finished = new TaskCompletionSource<TestFinishedInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
        _controller.TestFinished += (_, i) => finished.TrySetResult(i);
        _controller.NewTest(Header(3), new TestParameters());
        await _controller.BeginMerkerTestAsync(_poller.LastStatus);

        async Task<short> Target() => S7Codec.GetInt(await _sim.ReadBytesAsync(PlcAddresses.MemoryArea, PlcAddresses.MW_PelletTarget, 2, default), 0);

        await CrushPellet(1, 30, 11, 0.4f);    // below 50 -> excluded, PLC must crush one more
        await WaitUntil(() => Target().Result == 4);
        await CrushPellet(2, 320, 11, 0.4f);
        await CrushPellet(3, 750, 11, 0.4f);   // above 700 -> excluded
        await WaitUntil(() => Target().Result == 5);
        await CrushPellet(4, 700, 11, 0.4f);   // exactly 700 is valid
        Assert.Equal(TestState.Running, _controller.State); // only 2 valid so far
        await CrushPellet(5, 410, 11, 0.4f);   // third valid pellet -> done

        var info = await finished.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(TestStatus.Completed, info.Record.Status);
        Assert.Equal([320.0, 700.0, 410.0], info.Record.Results.Select(p => p.Strength));
        Assert.Equal([1, 2, 3], info.Record.Results.Select(p => p.Number));
        Assert.Equal(2, info.Record.IgnoredPellets);

        // Report: minimum / maximum only from the 3 valid pellets (not the excluded 30 and 750)
        var report = Core.Reports.ReportTextBuilder.Build(info.Record);
        Assert.Contains("Minimum Value             : 320 daN", report);
        Assert.Contains("Maximum Value             : 700 daN", report);
    }

    [Fact]
    public async Task PlcStopsWithoutReplacements_IsAbortedWithExplanation()
    {
        var finished = new TaskCompletionSource<TestFinishedInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
        _controller.TestFinished += (_, i) => finished.TrySetResult(i);
        _controller.NewTest(Header(2), new TestParameters());
        await _controller.BeginMerkerTestAsync(_poller.LastStatus);
        await CrushPellet(1, 30, 11, 0.4f);
        await CrushPellet(2, 300, 11, 0.4f);
        await Bit(PlcAddresses.M_BatchComplete, true);
        var info = await finished.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(TestStatus.Aborted, info.Record.Status);
        Assert.Contains("1 of 2 valid, 1 excluded", info.Record.AbortReason);
    }

    [Fact]
    public async Task PlcTestParameters_AreCapturedIntoTheRecord()
    {
        await Real(PlcAddresses.MD_MinLoadThreshold, 98);
        await Real(PlcAddresses.MD_SetTimeAfterPeak, 500);
        _controller.NewTest(Header(1), new TestParameters());
        await _controller.BeginMerkerTestAsync(_poller.LastStatus);
        await CrushPellet(1, 300, 11, 0.4f);
        await WaitUntil(() => _controller.State == TestState.Completed);
        var v = _controller.Current!.PlcValues!;
        Assert.Equal(98, v.MinimumValue);
        Assert.Equal(500, v.NablaMs);
        Assert.Null(v.MaximumValue); // not sent by the PLC
    }

    [Fact]
    public async Task StopButton_FinishesAsAborted_WithoutDb10()
    {
        _controller.NewTest(Header(50), new TestParameters());
        await _controller.BeginMerkerTestAsync(_poller.LastStatus);
        await CrushPellet(1, 250, 11, 0.4f);

        await _controller.StopAsync();
        Assert.Equal(TestState.Aborted, _controller.State);
        Assert.Single(_controller.Current!.Results);
        Assert.Equal("Stopped by operator", _controller.Current.AbortReason);
    }

    private static async Task WaitUntil(Func<bool> condition, int timeoutMs = 10000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.ElapsedMilliseconds > timeoutMs) throw new TimeoutException();
            await Task.Delay(10);
        }
    }
}

/// <summary>Range check on the PLC value (kgf) and stop when the valid pellets are complete.</summary>
public sealed class MerkerKgfRangeTests : IAsyncLifetime
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("pt-kgf-");
    private readonly SimulatedPlcService _sim = new(autoRun: false);
    private PlcPoller _poller = null!;
    private TestController _controller = null!;

    public async Task InitializeAsync()
    {
        var folders = new DataFolders(_dir.FullName);
        folders.EnsureCreated();
        _poller = new PlcPoller(_sim)
        {
            Interface = PlcInterface.MerkerTags,
            PollInterval = TimeSpan.FromMilliseconds(20),
            ReconnectInterval = TimeSpan.FromMilliseconds(50),
            ForceScale = Core.Reports.StrengthUnits.ToDaN(1, "kgf"),   // site PLC sends kgf
        };
        _controller = new TestController(_poller, new TestFileStore(folders))
        {
            PlcForceUnit = "kgf",
            StopPulseAddress = PlcBitAddress.Parse(PlcAddresses.StopTestPulse),
        };
        _poller.Start();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!(_poller.IsOnline && _poller.LastStatus is not null) && sw.ElapsedMilliseconds < 10000) await Task.Delay(10);
    }

    public async Task DisposeAsync()
    {
        await _poller.DisposeAsync();
        _controller.Dispose();
        _sim.Dispose();
        _dir.Delete(true);
    }

    private async Task Write(int offset, byte[] b) => await _sim.WriteBytesAsync(PlcAddresses.MemoryArea, offset, b, default);

    private async Task Crush(short n, float plcValueKgf)
    {
        await Write(PlcAddresses.MD_LastCrushValue, S7Codec.Real(plcValueKgf));
        await Write(PlcAddresses.MW_PelletCount, S7Codec.Int(n));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (_controller.Current!.Results.Count + _controller.Current.IgnoredPellets < n && _controller.State == TestState.Running
               && sw.ElapsedMilliseconds < 10000)
            await Task.Delay(10);
    }

    [Fact]
    public async Task Pellet710Kgf_IsExcluded_EvenThoughItIs696DaN()
    {
        _controller.NewTest(new TestHeader { Identification = "K", Operator = "O", NumberOfPellets = 5 }, new TestParameters());
        await _controller.BeginMerkerTestAsync(_poller.LastStatus);
        await Crush(1, 710f);   // 696 daN after conversion, but 710 as sent by the PLC -> excluded
        await Crush(2, 690f);   // valid, stored as 676.7 daN
        Assert.Equal(1, _controller.Current!.IgnoredPellets);
        Assert.Single(_controller.Current.Results);
        Assert.Equal(676.66, _controller.Current.Results[0].Strength, 1);
        Assert.Equal("kgf", _controller.Current.Parameters.AcceptRangeUnit);
    }

    [Fact]
    public async Task TargetReached_PlcStillExpectingMore_GetsStopTestPulse()
    {
        await Write(PlcAddresses.MW_PelletTarget, S7Codec.Int(10));   // PLC still wants 10 crushes
        await _sim.WriteBitAsync(PlcAddresses.MemoryArea, 6, 0, true, default); // Test_Running %M6.0
        _controller.NewTest(new TestHeader { Identification = "K", Operator = "O", NumberOfPellets = 2 }, new TestParameters());
        await _controller.BeginMerkerTestAsync(_poller.LastStatus);
        await Crush(1, 300f);
        await Crush(2, 310f);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (_controller.State == TestState.Running && sw.ElapsedMilliseconds < 10000) await Task.Delay(10);

        Assert.Equal(TestState.Completed, _controller.State);
        var stop = PlcBitAddress.Parse(PlcAddresses.StopTestPulse);
        Assert.Contains(_sim.MemoryWrites, w => w.Address == stop && w.Value);
        Assert.False(_sim.MemoryWrites.Last(w => w.Address == stop).Value); // pulse ended
    }
}
