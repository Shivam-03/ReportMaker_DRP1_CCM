using PelletTester.Core.Models;
using PelletTester.Core.Plc;

namespace PelletTester.Tests;

public class PlcCodecTests
{
    [Fact]
    public void PelletOffset_FollowsDb11Layout()
    {
        Assert.Equal(0, PlcAddresses.PelletOffset(1));
        Assert.Equal(12, PlcAddresses.PelletOffset(2));
        Assert.Equal(2388, PlcAddresses.PelletOffset(200));
        Assert.Equal(2400, PlcAddresses.Db11Size);
        Assert.Throws<ArgumentOutOfRangeException>(() => PlcAddresses.PelletOffset(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => PlcAddresses.PelletOffset(201));
    }

    [Fact]
    public void MachineStatus_DecodesBigEndianDb10()
    {
        var b = new byte[PlcAddresses.Db10ReadLength];
        b[0] = 0b0000_1001;              // Cmd_Start, Cmd_ParamsWritten
        b[1] = 0b0101_0011;              // Ready, Running, AutoMode, Aborted
        b[2] = 0x01; b[3] = 0x02;        // PLC heartbeat 258
        S7Codec.SetInt(b, PlcAddresses.ActPelletCounter, 37);
        b[10] = 0x43; b[11] = 0xA5; b[12] = 0x00; b[13] = 0x00; // 330.0f big-endian
        S7Codec.SetWord(b, PlcAddresses.AlarmWord1, 0x0101);
        S7Codec.SetWord(b, PlcAddresses.AlarmWord2, 0x0001);
        S7Codec.SetReal(b, PlcAddresses.SetSpeed, 0.25f);

        var s = MachineStatus.Decode(b, DateTime.Now);

        Assert.True(s.CmdStart);
        Assert.True(s.CmdParamsWritten);
        Assert.False(s.CmdStop);
        Assert.True(s.Ready);
        Assert.True(s.Running);
        Assert.False(s.Complete);
        Assert.True(s.AutoMode);
        Assert.True(s.Aborted);
        Assert.Equal(258, s.PlcHeartbeat);
        Assert.Equal(37, s.PelletCounter);
        Assert.Equal(330f, s.ForceDaN);
        Assert.Equal(0x0001_0101u, s.AlarmBits);
        Assert.Equal(0.25f, s.SetSpeed);
    }

    [Fact]
    public void DecodePellets_ReadsConsecutiveElements()
    {
        var b = new byte[24];
        S7Codec.SetReal(b, 0, 312.5f);
        S7Codec.SetReal(b, 4, 11.25f);
        S7Codec.SetReal(b, 8, 0.5f);
        S7Codec.SetReal(b, 12, 100f);
        var list = S7Codec.DecodePellets(b, 5);
        Assert.Equal(new PelletResult(5, 312.5, 11.25, 0.5), list[0]);
        Assert.Equal(6, list[1].Number);
        Assert.Equal(100, list[1].Strength);
    }
}

public class PlcDiagnosticsTests
{
    [Fact]
    public async Task NoPlcListening_StopsAtTcpPortStep_WithHint()
    {
        // Nothing listens on port 102 on localhost -> connection refused.
        var steps = await PlcDiagnostics.RunAsync("127.0.0.1", 0, 1);
        var tcp = steps.Single(s => s.Name == "TCP port 102");
        Assert.False(tcp.Ok);
        Assert.NotNull(tcp.Hint);
        Assert.Equal(tcp, steps[^1]);
    }
}
