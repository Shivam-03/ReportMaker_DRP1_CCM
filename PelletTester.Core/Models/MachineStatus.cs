using PelletTester.Core.Plc;

namespace PelletTester.Core.Models;

/// <summary>Decoded snapshot of DB10 "PC_Comm" bytes 0..45 (spec 5.1).</summary>
public sealed record MachineStatus
{
    public DateTime Timestamp { get; init; } = DateTime.Now;

    // Commands (PC -> PLC), read back
    public bool CmdStart { get; init; }
    public bool CmdStop { get; init; }
    public bool CmdAlarmReset { get; init; }
    public bool CmdParamsWritten { get; init; }

    // Status (PLC -> PC)
    public bool Ready { get; init; }
    public bool Running { get; init; }
    public bool Complete { get; init; }
    public bool AlarmActive { get; init; }
    public bool AutoMode { get; init; }
    public bool PumpOn { get; init; }
    public bool Aborted { get; init; }

    public short PlcHeartbeat { get; init; }
    public short PcHeartbeat { get; init; }

    public short SetPelletsToTest { get; init; }
    public short PelletCounter { get; init; }

    public float ForceDaN { get; init; }
    public float PositionMm { get; init; }
    public float PressureBar { get; init; }

    public ushort AlarmWord1 { get; init; }
    public ushort AlarmWord2 { get; init; }

    public float SetMinForce { get; init; }
    public float SetMaxForce { get; init; }
    public float SetDelta { get; init; }
    public float SetNabla { get; init; }
    public float SetSpeed { get; init; }

    public ushort Inputs { get; init; }
    public ushort Outputs { get; init; }
    public short RawForce { get; init; }
    public short RawDiameter { get; init; }

    public bool Input(int bit) => (Inputs & (1 << bit)) != 0;
    public bool Output(int bit) => (Outputs & (1 << bit)) != 0;

    /// <summary>Alarm bits 0..31 (AlarmWord1 = bits 0..15, AlarmWord2 = bits 16..31).</summary>
    public uint AlarmBits => AlarmWord1 | ((uint)AlarmWord2 << 16);

    /// <summary>Short text for the status bar.</summary>
    public string StateText =>
        Running ? "Running" :
        AlarmActive && !Ready ? "Alarm" :
        Complete ? "Complete" :
        Aborted ? "Aborted" :
        Ready ? "Ready" : "Not ready";

    /// <summary>Decodes the DB10 block read from the PLC (big-endian S7 format).</summary>
    public static MachineStatus Decode(ReadOnlySpan<byte> db10, DateTime timestamp)
    {
        if (db10.Length < PlcAddresses.Db10ReadLength)
            throw new ArgumentException($"DB10 block must be at least {PlcAddresses.Db10ReadLength} bytes.", nameof(db10));

        byte cmd = db10[PlcAddresses.CommandByte];
        byte sts = db10[PlcAddresses.StatusByte];
        static bool Bit(byte b, int bit) => (b & (1 << bit)) != 0;

        return new MachineStatus
        {
            Timestamp = timestamp,
            CmdStart = Bit(cmd, PlcAddresses.Bit_CmdStart),
            CmdStop = Bit(cmd, PlcAddresses.Bit_CmdStop),
            CmdAlarmReset = Bit(cmd, PlcAddresses.Bit_CmdAlarmReset),
            CmdParamsWritten = Bit(cmd, PlcAddresses.Bit_CmdParamsWritten),

            Ready = Bit(sts, PlcAddresses.Bit_StsReady),
            Running = Bit(sts, PlcAddresses.Bit_StsRunning),
            Complete = Bit(sts, PlcAddresses.Bit_StsComplete),
            AlarmActive = Bit(sts, PlcAddresses.Bit_StsAlarmActive),
            AutoMode = Bit(sts, PlcAddresses.Bit_StsAutoMode),
            PumpOn = Bit(sts, PlcAddresses.Bit_StsPumpOn),
            Aborted = Bit(sts, PlcAddresses.Bit_StsAborted),

            PlcHeartbeat = S7Codec.GetInt(db10, PlcAddresses.PlcHeartbeat),
            PcHeartbeat = S7Codec.GetInt(db10, PlcAddresses.PcHeartbeat),
            SetPelletsToTest = S7Codec.GetInt(db10, PlcAddresses.SetPelletsToTest),
            PelletCounter = S7Codec.GetInt(db10, PlcAddresses.ActPelletCounter),
            ForceDaN = S7Codec.GetReal(db10, PlcAddresses.ActForce),
            PositionMm = S7Codec.GetReal(db10, PlcAddresses.ActPosition),
            PressureBar = S7Codec.GetReal(db10, PlcAddresses.ActPressure),
            AlarmWord1 = S7Codec.GetWord(db10, PlcAddresses.AlarmWord1),
            AlarmWord2 = S7Codec.GetWord(db10, PlcAddresses.AlarmWord2),
            SetMinForce = S7Codec.GetReal(db10, PlcAddresses.SetMinForce),
            SetMaxForce = S7Codec.GetReal(db10, PlcAddresses.SetMaxForce),
            SetDelta = S7Codec.GetReal(db10, PlcAddresses.SetDelta),
            SetNabla = S7Codec.GetReal(db10, PlcAddresses.SetNabla),
            SetSpeed = S7Codec.GetReal(db10, PlcAddresses.SetSpeed),
            Inputs = S7Codec.GetWord(db10, PlcAddresses.InputWord),
            Outputs = S7Codec.GetWord(db10, PlcAddresses.OutputWord),
            RawForce = S7Codec.GetInt(db10, PlcAddresses.RawForce),
            RawDiameter = S7Codec.GetInt(db10, PlcAddresses.RawDiameter),
        };
    }
}
