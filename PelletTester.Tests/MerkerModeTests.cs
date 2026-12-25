using PelletTester.Core.Models;
using PelletTester.Core.Plc;

namespace PelletTester.Tests;

public class MerkerModeTests
{
    private static byte[] SiteMemory()
    {
        var m = new byte[PlcAddresses.MerkerReadLength];
        m[2] = 0b1001_0001;          // %M2.0 Superior limit, %M2.4 Test position, %M2.7 Fail safe
        m[3] = 0b0000_0011;          // %M3.0 Emergency switch, %M3.1 Vibratory feeder
        m[4] = 0b0010_0010;          // %M4.1 Preconditions_ok, %M4.5 Q_pump
        m[5] = 0b0000_1000;          // %M5.3 Batch_Complete
        S7Codec.SetReal(m, 100, 312.5f);   // Actual_weight
        S7Codec.SetInt(m, 104, 37);        // Pellet_count
        S7Codec.SetReal(m, 106, 330f);     // Peak_Weight
        S7Codec.SetInt(m, 120, 3);         // Phase
        S7Codec.SetInt(m, 122, 100);       // Pellet_Target_N
        S7Codec.SetReal(m, 124, 298.4f);   // Last_Crush_Value
        return m;
    }

    [Fact]
    public void DecodeMerkers_MapsSiteTags()
    {
        var s = MachineStatus.DecodeMerkers(SiteMemory(), DateTime.Now);
        Assert.True(s.FromMerkers);
        Assert.True(s.PreconditionsOk);
        Assert.True(s.Ready);
        Assert.True(s.PumpOn);
        Assert.True(s.Complete);
        Assert.False(s.Running);          // batch complete
        Assert.False(s.AlarmActive);
        Assert.Equal(312.5f, s.ForceDaN);
        Assert.Equal(37, s.PelletCounter);
        Assert.Equal(100, s.PelletTarget);
        Assert.Equal(330f, s.PeakWeight);
        Assert.Equal(298.4f, s.LastCrushValue);
        Assert.Equal(3, s.Phase);
        Assert.True(s.Input(0));          // Superior limit
        Assert.True(s.Input(4));          // Test position
        Assert.True(s.Input(8));          // Emergency switch (%M3.0)
        Assert.True(s.Output(0));         // Vibratory feeder (%M3.1)
        Assert.False(s.Output(7));        // Q_Alarm (%M4.0)
    }

    [Fact]
    public void DecodeMerkers_OverloadRaisesAlarm()
    {
        var m = SiteMemory();
        m[5] |= 1 << 5; // %M5.5 Overload_Fault
        var s = MachineStatus.DecodeMerkers(m, DateTime.Now);
        Assert.True(s.AlarmActive);
        Assert.False(s.Ready);
        Assert.Equal(1u << 5, s.AlarmBits); // A006 Force overload
    }

    [Fact]
    public async Task Poller_MerkerMode_IsOnlineWithoutDb10OrHeartbeat()
    {
        using var sim = new SimulatedPlcService(autoRun: false); // heartbeat never changes
        await sim.ConnectAsync(default);
        await sim.WriteBytesAsync(PlcAddresses.MemoryArea, 0, SiteMemory(), default);
        sim.Disconnect();

        await using var poller = new PlcPoller(sim)
        {
            Interface = PlcInterface.MerkerTags,
            PollInterval = TimeSpan.FromMilliseconds(20),
            ReconnectInterval = TimeSpan.FromMilliseconds(50),
            HeartbeatTimeout = TimeSpan.FromMilliseconds(100),
        };
        poller.Start();
        await WaitUntil(() => poller.IsOnline && poller.LastStatus is not null);
        await Task.Delay(400); // longer than the heartbeat timeout: must stay online
        Assert.True(poller.IsOnline);
        Assert.Equal(37, poller.LastStatus!.PelletCounter);

        sim.SimulateCommunicationFailure = true; // cable pulled
        await WaitUntil(() => !poller.IsOnline);
        sim.SimulateCommunicationFailure = false; // plugged in again
        await WaitUntil(() => poller.IsOnline);
    }

    [Fact]
    public async Task Poller_DoesNotShowOnline_WhenConnectWorksButReadsFail()
    {
        using var sim = new SimulatedPlcService(autoRun: false);
        var failingReads = new FailingReads(sim);
        await using var poller = new PlcPoller(failingReads)
        {
            Interface = PlcInterface.MerkerTags,
            PollInterval = TimeSpan.FromMilliseconds(20),
            ReconnectInterval = TimeSpan.FromMilliseconds(50),
        };
        var states = new List<PlcConnectionState>();
        poller.ConnectionChanged += (_, e) => { lock (states) states.Add(e.State); };
        poller.Start();
        await Task.Delay(500);
        lock (states) Assert.DoesNotContain(PlcConnectionState.Online, states);
    }

    [Fact]
    public void PlcErrors_ExplainsAccessDenied8104()
    {
        var ex = new Exception("Received 12 bytes: '32-02-00-00-00-00-00-00-00-00-81-04', expected 154 bytes.");
        Assert.True(PlcErrors.IsAccessDenied(ex));
        Assert.Contains("PUT/GET", PlcErrors.Describe(ex));
        Assert.Equal("other", PlcErrors.Describe(new Exception("other")));
    }

    [Fact]
    public async Task Poller_AliveBitM12_MustBeTrueForOnline()
    {
        using var sim = new SimulatedPlcService(autoRun: false);
        await sim.ConnectAsync(default);
        await sim.WriteBytesAsync(PlcAddresses.MemoryArea, 0, SiteMemory(), default); // %M1.2 = FALSE
        sim.Disconnect();

        await using var poller = new PlcPoller(sim)
        {
            Interface = PlcInterface.MerkerTags,
            AliveBit = PlcBitAddress.Parse(PlcAddresses.PlcAliveBit),
            PollInterval = TimeSpan.FromMilliseconds(20),
            ReconnectInterval = TimeSpan.FromMilliseconds(50),
        };
        string? lastMessage = null;
        poller.ConnectionChanged += (_, e) => lastMessage = e.Message;
        poller.Start();
        await Task.Delay(400);
        Assert.False(poller.IsOnline);
        Assert.Contains("%M1.2 is FALSE", lastMessage);

        await sim.ConnectAsync(default); // the poller closes the connection after each refused cycle
        await sim.WriteBitAsync(PlcAddresses.MemoryArea, 1, 2, true, default); // PLC running
        await WaitUntil(() => poller.IsOnline);
    }

    private sealed class FailingReads(SimulatedPlcService sim) : IPlcService
    {
        public string Description => "x";
        public bool IsSimulation => true;
        public bool IsConnected => sim.IsConnected;
        public Task ConnectAsync(CancellationToken ct) => sim.ConnectAsync(ct);
        public void Disconnect() => sim.Disconnect();
        public Task<byte[]> ReadBytesAsync(int db, int startByte, int count, CancellationToken ct) =>
            throw new IOException("Address out of range.");
        public Task WriteBytesAsync(int db, int startByte, byte[] data, CancellationToken ct) => Task.CompletedTask;
        public Task WriteBitAsync(int db, int startByte, int bit, bool value, CancellationToken ct) => Task.CompletedTask;
        public void Dispose() { }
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

public class ForceUnitTests
{
    [Fact]
    public void KgfFromPlc_IsConvertedToDaN()
    {
        var m = new byte[PlcAddresses.MerkerReadLength];
        S7Codec.SetReal(m, PlcAddresses.MD_ActualWeight, 100f);   // kgf
        S7Codec.SetReal(m, PlcAddresses.MD_LastCrushValue, 300f);
        S7Codec.SetReal(m, PlcAddresses.MD_SetTimeAfterPeak, 500f); // ms: not a force
        var factor = PelletTester.Core.Reports.StrengthUnits.ToDaN(1.0, "kgf");
        Assert.Equal(0.980665, factor, 6);

        var s = MachineStatus.DecodeMerkers(m, DateTime.Now).ScaleForces(factor);
        Assert.Equal(98.0665, s.ForceDaN, 3);
        Assert.Equal(294.20, s.LastCrushValue, 2);
        Assert.Equal(500f, s.SetNabla);
    }
}
