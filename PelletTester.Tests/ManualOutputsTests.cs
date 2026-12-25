using PelletTester.Core.Plc;

namespace PelletTester.Tests;

public class ManualOutputsTests
{
    /// <summary>Passes everything to the shared simulator but does not dispose it (ManualOutputs owns its connection).</summary>
    private sealed class NonOwning(SimulatedPlcService sim) : IPlcService
    {
        public string Description => sim.Description;
        public bool IsSimulation => true;
        public bool IsConnected => sim.IsConnected;
        public Task ConnectAsync(CancellationToken ct) => sim.ConnectAsync(ct);
        public void Disconnect() { }
        public Task<byte[]> ReadBytesAsync(int db, int s, int c, CancellationToken ct) => sim.ReadBytesAsync(db, s, c, ct);
        public Task WriteBytesAsync(int db, int s, byte[] d, CancellationToken ct) => sim.WriteBytesAsync(db, s, d, ct);
        public Task WriteBitAsync(int db, int s, int b, bool v, CancellationToken ct) => sim.WriteBitAsync(db, s, b, v, ct);
        public void Dispose() { }
    }

    private static async Task<bool> Bit(SimulatedPlcService sim, PlcBitAddress a) =>
        ((await sim.ReadBytesAsync(a.Db, a.Byte, 1, default))[0] & (1 << a.Bit)) != 0;

    [Fact]
    public async Task TickedOutput_StaysOnContinuously_EvenIfThePlcResetsIt_UntilUnticked()
    {
        using var sim = new SimulatedPlcService(autoRun: false);
        await sim.ConnectAsync(default);
        await using var manual = new ManualOutputs(() => new NonOwning(sim));
        var svdc = ManualOutputs.AddressOf(3); // SVDC - compression cylinder downward valve
        Assert.Equal("%M3.4", svdc.ToString());

        await manual.SetAsync(3, true);
        Assert.True(await Bit(sim, svdc));
        Assert.True(manual.IsHeld(3));

        // The PLC program resets the merker in its scan ...
        await sim.WriteBitAsync(svdc.Db, svdc.Byte, svdc.Bit, false, default);
        // ... the next refresh (window timer) writes it ON again: continuous, not a pulse.
        await manual.RefreshAsync();
        Assert.True(await Bit(sim, svdc));

        await manual.SetAsync(3, false);          // unticked: OFF and released
        Assert.False(await Bit(sim, svdc));
        await manual.RefreshAsync();
        Assert.False(await Bit(sim, svdc));        // not switched on again
        Assert.Empty(manual.HeldOn);
    }

    [Fact]
    public async Task ClosingTheWindow_SwitchesHeldOutputsOff()
    {
        using var sim = new SimulatedPlcService(autoRun: false);
        await sim.ConnectAsync(default);
        var manual = new ManualOutputs(() => new NonOwning(sim));
        await manual.SetAsync(0, true);   // vibratory feeder
        await manual.SetAsync(6, true);   // blocking valve
        await manual.DisposeAsync();      // window closed
        Assert.False(await Bit(sim, ManualOutputs.AddressOf(0)));
        Assert.False(await Bit(sim, ManualOutputs.AddressOf(6)));
    }
}
