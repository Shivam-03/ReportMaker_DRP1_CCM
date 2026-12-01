using PelletTester.Core.Plc;

namespace PelletTester.Tests;

public class PulseTests
{
    [Theory]
    [InlineData("%M4.2", 0, 4, 2, "%M4.2")]
    [InlineData("M4.2", 0, 4, 2, "%M4.2")]
    [InlineData(" %m 4.2 ", 0, 4, 2, "%M4.2")]
    [InlineData("MX5.0", 0, 5, 0, "%M5.0")]
    [InlineData("DB10.DBX0.0", 10, 0, 0, "DB10.DBX0.0")]
    public void Parse_ValidAddresses(string text, int db, int byteNo, int bit, string normalized)
    {
        var a = PlcBitAddress.Parse(text);
        Assert.Equal(new PlcBitAddress(db, byteNo, bit), a);
        Assert.Equal(normalized, a.ToString());
    }

    [Theory]
    [InlineData("%Q0.0")]   // outputs are never written by the PC
    [InlineData("%I0.0")]
    [InlineData("%M4.8")]   // bit > 7
    [InlineData("%MW104")]  // not a bit
    [InlineData("DB0.DBX0.0")]
    [InlineData("")]
    public void Parse_RejectsInvalidAddresses(string text) =>
        Assert.False(PlcBitAddress.TryParse(text, out _));

    [Fact]
    public async Task StartPulse_WritesM42TrueOnceThenFalse()
    {
        using var sim = new SimulatedPlcService(autoRun: false);
        await sim.ConnectAsync(default);
        var address = PlcBitAddress.Parse(PlcAddresses.StartTestPulse);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        await PlcPulse.SendAsync(sim, address, TimeSpan.FromMilliseconds(200));
        sw.Stop();

        Assert.Equal(2, sim.MemoryWrites.Count);
        Assert.Equal((address, true), (sim.MemoryWrites[0].Address, sim.MemoryWrites[0].Value));
        Assert.Equal((address, false), (sim.MemoryWrites[1].Address, sim.MemoryWrites[1].Value));
        Assert.True((sim.MemoryWrites[1].Time - sim.MemoryWrites[0].Time).TotalMilliseconds >= 190);
        var m4 = await sim.ReadBytesAsync(PlcAddresses.MemoryArea, 4, 1, default);
        Assert.Equal(0, m4[0] & (1 << 2)); // bit is FALSE again afterwards
    }

    [Fact]
    public async Task StartPulse_ResetsBitEvenWhenCancelled()
    {
        using var sim = new SimulatedPlcService(autoRun: false);
        await sim.ConnectAsync(default);
        using var cts = new CancellationTokenSource(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            PlcPulse.SendAsync(sim, PlcBitAddress.Parse("%M4.2"), TimeSpan.FromSeconds(5), cts.Token));
        Assert.False(sim.MemoryWrites[^1].Value);
    }
}

public class NewTestSignalTests
{
    /// <summary>Records every write (in order) and forwards to the simulator.</summary>
    private sealed class Recorder(SimulatedPlcService sim) : IPlcService
    {
        public List<string> Log { get; } = [];
        public string Description => sim.Description;
        public bool IsSimulation => true;
        public bool IsConnected => sim.IsConnected;
        public Task ConnectAsync(CancellationToken ct) => sim.ConnectAsync(ct);
        public void Disconnect() => sim.Disconnect();
        public Task<byte[]> ReadBytesAsync(int db, int startByte, int count, CancellationToken ct) => sim.ReadBytesAsync(db, startByte, count, ct);

        public Task WriteBytesAsync(int db, int startByte, byte[] data, CancellationToken ct)
        {
            Log.Add($"bytes {db}:{startByte}={Convert.ToHexString(data)}");
            return sim.WriteBytesAsync(db, startByte, data, ct);
        }

        public Task WriteBitAsync(int db, int startByte, int bit, bool value, CancellationToken ct)
        {
            Log.Add($"bit {db}:{startByte}.{bit}={value}");
            return sim.WriteBitAsync(db, startByte, bit, value, ct);
        }

        public void Dispose() { }
    }

    [Theory]
    [InlineData("%MW122", 0, 122, "%MW122")]
    [InlineData("mw122", 0, 122, "%MW122")]
    [InlineData("DB10.DBW6", 10, 6, "DB10.DBW6")]
    public void WordAddress_Parse(string text, int db, int b, string normalized)
    {
        var a = PlcWordAddress.Parse(text);
        Assert.Equal(new PlcWordAddress(db, b), a);
        Assert.Equal(normalized, a.ToString());
    }

    [Theory]
    [InlineData("%M4.2")]
    [InlineData("%MD100")]
    [InlineData("%QW0")]
    [InlineData("")]
    public void WordAddress_RejectsInvalid(string text) => Assert.False(PlcWordAddress.TryParse(text, out _));

    [Fact]
    public async Task NewTest_WritesPelletsToMW122_ThenOnePulseOnM42()
    {
        using var sim = new SimulatedPlcService(autoRun: false);
        var plc = new Recorder(sim);
        await plc.ConnectAsync(default);

        await PlcPulse.SendNewTestAsync(plc, PlcWordAddress.Parse(PlcAddresses.PelletTargetWord), 37,
            PlcBitAddress.Parse(PlcAddresses.StartTestPulse), TimeSpan.FromMilliseconds(50));

        // 37 = 0x0025 big-endian at %MW122, then %M4.2 TRUE, then FALSE - nothing else.
        Assert.Equal(["bytes 0:122=0025", "bit 0:4.2=True", "bit 0:4.2=False"], plc.Log);
        var mw122 = await sim.ReadBytesAsync(PlcAddresses.MemoryArea, 122, 2, default);
        Assert.Equal(37, S7Codec.GetInt(mw122, 0));
    }

    [Fact]
    public async Task NewTest_TargetOnly_NoPulse()
    {
        using var sim = new SimulatedPlcService(autoRun: false);
        var plc = new Recorder(sim);
        await plc.ConnectAsync(default);
        await PlcPulse.SendNewTestAsync(plc, PlcWordAddress.Parse("%MW122"), 200, null, TimeSpan.Zero);
        Assert.Equal(["bytes 0:122=00C8"], plc.Log);
    }
}
