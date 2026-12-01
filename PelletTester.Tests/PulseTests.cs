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
