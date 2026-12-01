using PelletTester.Core.Models;

namespace PelletTester.Core.Plc;

public enum PlcCommand
{
    Start = PlcAddresses.Bit_CmdStart,
    Stop = PlcAddresses.Bit_CmdStop,
    AlarmReset = PlcAddresses.Bit_CmdAlarmReset,
    ParamsWritten = PlcAddresses.Bit_CmdParamsWritten,
}

/// <summary>Typed PLC operations built on <see cref="IPlcService"/> using <see cref="PlcAddresses"/>.</summary>
public static class PlcServiceExtensions
{
    public static async Task<MachineStatus> ReadStatusAsync(this IPlcService plc, CancellationToken ct = default)
    {
        var bytes = await plc.ReadBytesAsync(PlcAddresses.Db10, 0, PlcAddresses.Db10ReadLength, ct).ConfigureAwait(false);
        return MachineStatus.Decode(bytes, DateTime.Now);
    }

    /// <summary>Reads %MB0..%MB135 of the site merker program.</summary>
    public static async Task<MachineStatus> ReadMerkerStatusAsync(this IPlcService plc, CancellationToken ct = default)
    {
        var bytes = await plc.ReadBytesAsync(PlcAddresses.MemoryArea, PlcAddresses.MerkerReadStart, PlcAddresses.MerkerReadLength, ct).ConfigureAwait(false);
        return MachineStatus.DecodeMerkers(bytes, DateTime.Now);
    }

    /// <summary>Sets a command bit to TRUE. The PLC resets it when the command is accepted.</summary>
    public static Task SendCommandAsync(this IPlcService plc, PlcCommand command, CancellationToken ct = default) =>
        plc.WriteBitAsync(PlcAddresses.Db10, PlcAddresses.CommandByte, (int)command, true, ct);

    public static Task WritePcHeartbeatAsync(this IPlcService plc, short value, CancellationToken ct = default) =>
        plc.WriteBytesAsync(PlcAddresses.Db10, PlcAddresses.PcHeartbeat, S7Codec.Int(value), ct);

    /// <summary>Writes Set_PelletsToTest and the PLC setpoints (does not pulse Cmd_ParamsWritten).</summary>
    public static async Task WriteSetpointsAsync(this IPlcService plc, int pelletsToTest, TestParameters p, CancellationToken ct = default)
    {
        if (pelletsToTest is < 1 or > PlcAddresses.MaxPellets)
            throw new ArgumentOutOfRangeException(nameof(pelletsToTest));

        await plc.WriteBytesAsync(PlcAddresses.Db10, PlcAddresses.SetPelletsToTest, S7Codec.Int((short)pelletsToTest), ct).ConfigureAwait(false);

        // Setpoints are contiguous Reals from byte 26 to 45: write them in one call.
        var block = new byte[PlcAddresses.SetSpeed + 4 - PlcAddresses.SetMinForce];
        S7Codec.SetReal(block, PlcAddresses.SetMinForce - PlcAddresses.SetMinForce, (float)p.MinimumValue);
        S7Codec.SetReal(block, PlcAddresses.SetMaxForce - PlcAddresses.SetMinForce, (float)p.MaximumValue);
        S7Codec.SetReal(block, PlcAddresses.SetDelta - PlcAddresses.SetMinForce, (float)p.Delta);
        S7Codec.SetReal(block, PlcAddresses.SetNabla - PlcAddresses.SetMinForce, (float)p.Nabla);
        S7Codec.SetReal(block, PlcAddresses.SetSpeed - PlcAddresses.SetMinForce, (float)p.Speed);
        await plc.WriteBytesAsync(PlcAddresses.Db10, PlcAddresses.SetMinForce, block, ct).ConfigureAwait(false);

        // Analysis time and speed range (bytes 54..65; bytes 46..53 belong to the PLC).
        var block2 = new byte[PlcAddresses.SetMaxTestSpeed + 4 - PlcAddresses.SetAnalysisTime];
        S7Codec.SetReal(block2, PlcAddresses.SetAnalysisTime - PlcAddresses.SetAnalysisTime, (float)p.AnalysisTimeMs);
        S7Codec.SetReal(block2, PlcAddresses.SetMinTestSpeed - PlcAddresses.SetAnalysisTime, (float)p.MinTestSpeed);
        S7Codec.SetReal(block2, PlcAddresses.SetMaxTestSpeed - PlcAddresses.SetAnalysisTime, (float)p.MaxTestSpeed);
        await plc.WriteBytesAsync(PlcAddresses.Db10, PlcAddresses.SetAnalysisTime, block2, ct).ConfigureAwait(false);
    }

    /// <summary>Reads pellets <paramref name="firstPellet"/>..<paramref name="lastPellet"/> (1-based, inclusive) from DB11 in one block read.</summary>
    public static async Task<List<PelletResult>> ReadPelletsAsync(this IPlcService plc, int firstPellet, int lastPellet, CancellationToken ct = default)
    {
        if (firstPellet < 1 || lastPellet > PlcAddresses.MaxPellets || lastPellet < firstPellet)
            throw new ArgumentOutOfRangeException(nameof(firstPellet), $"Invalid pellet range {firstPellet}..{lastPellet}.");

        int count = lastPellet - firstPellet + 1;
        var bytes = await plc.ReadBytesAsync(
            PlcAddresses.Db11, PlcAddresses.PelletOffset(firstPellet), count * PlcAddresses.PelletElementSize, ct).ConfigureAwait(false);
        return S7Codec.DecodePellets(bytes, firstPellet);
    }
}
