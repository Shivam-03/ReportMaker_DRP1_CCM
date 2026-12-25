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

    // Site merker program values (only when FromMerkers)
    public bool FromMerkers { get; init; }
    public bool PreconditionsOk { get; init; }
    public bool FractureDetected { get; init; }
    public bool OverloadFault { get; init; }
    public short Phase { get; init; }
    public short PelletTarget { get; init; }
    public float PeakWeight { get; init; }
    public float LastCrushValue { get; init; }
    public float NetWeight { get; init; }

    /// <summary>Initial diameter (mm) of the current / last pellet (%MD156, merker mode).</summary>
    public float PelletDiameter { get; init; }

    /// <summary>Deformation at break (mm) of the last pellet (%MD160, merker mode).</summary>
    public float PelletDeformation { get; init; }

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

    /// <summary>
    /// Copy with all PLC force values multiplied by <paramref name="factor"/>, e.g. 0.980665 when the PLC sends kgf
    /// (Actual_weight, Peak_Weight, Last_Crush_Value, Net_weight and the load / drop set points).
    /// </summary>
    public MachineStatus ScaleForces(double factor)
    {
        if (factor == 1.0) return this;
        float F(float v) => (float)(v * factor);
        return this with
        {
            ForceDaN = F(ForceDaN),
            PeakWeight = F(PeakWeight),
            LastCrushValue = F(LastCrushValue),
            NetWeight = F(NetWeight),
            SetMinForce = F(SetMinForce),
            SetMaxForce = F(SetMaxForce),
            SetDelta = F(SetDelta),
        };
    }

    /// <summary>
    /// Decodes %MB0..%MB135 of the site PLC program (tag table PLCTags.xlsx).
    /// TODO [TO CONFIRM] with the PLC programmer: unit of Actual_weight (shown as force), meaning of Phase.
    /// </summary>
    public static MachineStatus DecodeMerkers(ReadOnlySpan<byte> m, DateTime timestamp)
    {
        if (m.Length < PlcAddresses.MerkerReadLength)
            throw new ArgumentException($"Merker block must be at least {PlcAddresses.MerkerReadLength} bytes.", nameof(m));

        static bool Bit(ReadOnlySpan<byte> m, int absoluteBit) => (m[absoluteBit / 8] & (1 << (absoluteBit % 8))) != 0;
        int inputs = 0, outputs = 0;
        for (int i = 0; i < PlcAddresses.InputNames.Length; i++)
            if (Bit(m, PlcAddresses.M_InputsByte * 8 + i)) inputs |= 1 << i;
        for (int i = 0; i < PlcAddresses.OutputNames.Length; i++)
            if (Bit(m, PlcAddresses.M_OutputsFirstBit + i)) outputs |= 1 << i;

        bool overload = Bit(m, PlcAddresses.M_OverloadFault);
        ushort alarmWord1 = S7Codec.GetWord(m, PlcAddresses.MW_AlarmWord1);
        ushort alarmWord2 = S7Codec.GetWord(m, PlcAddresses.MW_AlarmWord2);
        bool testRunning = Bit(m, PlcAddresses.M_TestRunning);
        // Real alarm = a fault bit (Overload_Fault or AlarmWord1/2). Q_Alarm (%M4.0) is the alarm output, not a fault.
        bool alarm = overload || alarmWord1 != 0 || alarmWord2 != 0;
        short phase = S7Codec.GetInt(m, PlcAddresses.MW_Phase);
        bool complete = Bit(m, PlcAddresses.M_BatchComplete);

        return new MachineStatus
        {
            Timestamp = timestamp,
            FromMerkers = true,
            CmdStart = Bit(m, PlcAddresses.M_StartTest),
            CmdStop = Bit(m, PlcAddresses.M_StopTest),
            Ready = Bit(m, PlcAddresses.M_PreconditionsOk) && !alarm,
            PreconditionsOk = Bit(m, PlcAddresses.M_PreconditionsOk),
            Running = testRunning || (phase != 0 && !complete), // Test_Running %M6.0; Phase <> 0 until it exists
            Aborted = Bit(m, PlcAddresses.M_TestAborted),
            Complete = complete,
            AlarmActive = alarm,
            AutoMode = Bit(m, PlcAddresses.M_AutoMode) || Bit(m, PlcAddresses.M_SetupDone), // Auto_Mode %M6.2 (Setup_Done until it exists)
            PlcHeartbeat = S7Codec.GetInt(m, PlcAddresses.MW_PlcHeartbeat),
            RawForce = S7Codec.GetInt(m, PlcAddresses.MW_RawForce),
            RawDiameter = S7Codec.GetInt(m, PlcAddresses.MW_RawDiameter),
            PositionMm = S7Codec.GetReal(m, PlcAddresses.MD_ActualPosition),
            PressureBar = S7Codec.GetReal(m, PlcAddresses.MD_HydraulicPressure),
            PelletDiameter = S7Codec.GetReal(m, PlcAddresses.MD_InitialDiameter),
            PelletDeformation = S7Codec.GetReal(m, PlcAddresses.MD_Deformation),
            PumpOn = Bit(m, PlcAddresses.M_QPump),
            FractureDetected = Bit(m, PlcAddresses.M_FractureDetected),
            OverloadFault = overload,
            Phase = phase,
            PelletCounter = S7Codec.GetInt(m, PlcAddresses.MW_PelletCount),
            PelletTarget = S7Codec.GetInt(m, PlcAddresses.MW_PelletTarget),
            SetPelletsToTest = S7Codec.GetInt(m, PlcAddresses.MW_PelletTarget),
            ForceDaN = S7Codec.GetReal(m, PlcAddresses.MD_ActualWeight),
            PeakWeight = S7Codec.GetReal(m, PlcAddresses.MD_PeakWeight),
            LastCrushValue = S7Codec.GetReal(m, PlcAddresses.MD_LastCrushValue),
            NetWeight = S7Codec.GetReal(m, PlcAddresses.MD_NetWeight),
            SetMinForce = S7Codec.GetReal(m, PlcAddresses.MD_MinLoadThreshold),
            SetMaxForce = S7Codec.GetReal(m, PlcAddresses.MD_MaxLoadLimit),
            SetDelta = S7Codec.GetReal(m, PlcAddresses.MD_SetDropAfterPeak),
            SetNabla = S7Codec.GetReal(m, PlcAddresses.MD_SetTimeAfterPeak),
            Inputs = (ushort)inputs,
            Outputs = (ushort)outputs,
            // Overload_Fault -> alarm bit 5 (A006 "Force overload"); Q_Alarm alone -> bit 31 (shown as undefined alarm bit).
            AlarmWord1 = (ushort)(alarmWord1 | (overload ? 1 << 5 : 0)),
            AlarmWord2 = alarmWord2,
        };
    }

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
