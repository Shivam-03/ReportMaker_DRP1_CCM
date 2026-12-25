namespace PelletTester.Core.Plc;

/// <summary>
/// ALL PLC addresses - single source of truth (spec section 5).
/// Byte offsets are in NON-optimized data blocks. Do not add addresses anywhere else.
/// </summary>
public static class PlcAddresses
{
    // ----------------------------------------------------------------------------------------
    // Merker (M) area
    // ----------------------------------------------------------------------------------------

    /// <summary>"Data block" number used for the merker area (%M) in <see cref="IPlcService"/> calls.</summary>
    public const int MemoryArea = 0;

    /// <summary>
    /// "Start_Test" (%M4.2, Bool, comment "One Pulse at start") from the PLC tag table: pulsed once when a
    /// New Test is confirmed. Default for AppSettings.StartPulseAddress.
    /// </summary>
    public const string StartTestPulse = "%M4.2";

    /// <summary>
    /// "Pellet_Target_N" (%MW122, Int) from the PLC tag table: the Number of Pellets entered in New Test is written here
    /// before the start pulse. Default for AppSettings.PelletTargetAddress.
    /// </summary>
    public const string PelletTargetWord = "%MW122";

    /// <summary>
    /// "PLC running" bit: always TRUE while the PLC program runs (information from the site automation engineer).
    /// In merker mode the PC shows PLC Online only when this bit reads TRUE. Default for AppSettings.PlcAliveBit.
    /// </summary>
    public const string PlcAliveBit = "%M1.2";

    /// <summary>"Stop_test" (%M4.3, Bool): pulsed by the STOP TEST button. Default for AppSettings.StopPulseAddress.</summary>
    public const string StopTestPulse = "%M4.3";

    /// <summary>"Reset" (%M4.4, Bool): pulsed by Acknowledge / Reset Alarm. Default for AppSettings.ResetPulseAddress.</summary>
    public const string ResetPulse = "%M4.4";

    // ----------------------------------------------------------------------------------------
    // Site PLC program (PLCTags.xlsx, merker tags) - read in one block %MB0..%MB135
    // ----------------------------------------------------------------------------------------
    public const int MerkerReadStart = 0;
    public const int MerkerReadLength = 192; // %MB0..%MB191: site tags + the new tags of PelletTester_PLC_Tag_List.xlsx

    public const int M_InputsByte = 2;          // I_SuperiorLimit %M2.0 .. I_EmergencySwitch %M3.0 (9 bits from %M2.0)
    public const int M_OutputsFirstBit = 3 * 8 + 1; // Q_VibratoryFeeder %M3.1 .. Q_Alarm %M4.0 (8 bits)
    public const int M_QAlarm = 4 * 8 + 0;      // %M4.0
    public const int M_PreconditionsOk = 4 * 8 + 1; // %M4.1
    public const int M_StartTest = 4 * 8 + 2;   // %M4.2
    public const int M_StopTest = 4 * 8 + 3;    // %M4.3
    public const int M_QPump = 4 * 8 + 5;       // %M4.5
    public const int M_SetupDone = 5 * 8 + 1;   // %M5.1
    public const int M_BatchComplete = 5 * 8 + 3; // %M5.3
    public const int M_FractureDetected = 5 * 8 + 4; // %M5.4
    public const int M_OverloadFault = 5 * 8 + 5; // %M5.5
    public const int MD_ActualWeight = 100;     // Real
    public const int MW_PelletCount = 104;      // Int
    public const int MD_PeakWeight = 106;       // Real
    public const int MD_MinLoadThreshold = 110; // Real
    public const int MD_MaxLoadLimit = 114;     // Real
    public const int MW_Phase = 120;            // Int
    public const int MW_PelletTarget = 122;     // Int
    public const int MD_LastCrushValue = 124;   // Real
    public const int MD_TareOffset = 128;       // Real
    public const int MD_NetWeight = 132;        // Real

    // New tags (plc/PelletTester_PLC_Tag_List.xlsx). Until the PLC programmer adds them they read 0 / FALSE.
    public const int M_TestRunning = 6 * 8 + 0;   // %M6.0
    public const int M_TestAborted = 6 * 8 + 1;   // %M6.1
    public const int M_AutoMode = 6 * 8 + 2;      // %M6.2
    public const int MW_PlcHeartbeat = 140;       // Int
    public const int MW_AlarmWord1 = 144;         // Word
    public const int MW_AlarmWord2 = 146;         // Word
    public const int MW_RawForce = 148;           // Int
    public const int MW_RawDiameter = 150;        // Int
    public const int MD_ActualPosition = 152;     // Real mm
    public const int MD_InitialDiameter = 156;    // Real mm  (current pellet)
    public const int MD_Deformation = 160;        // Real mm  (last pellet)
    public const int MD_HydraulicPressure = 164;  // Real bar
    public const int MD_SetDropAfterPeak = 168;   // Real daN  (Delta)
    public const int MD_SetTimeAfterPeak = 172;   // Real ms   (Nabla)

    // ----------------------------------------------------------------------------------------
    // DB10 "PC_Comm" - commands, status, live values, setpoints
    // ----------------------------------------------------------------------------------------
    public const int Db10 = 10;

    /// <summary>The poller reads DB10 bytes 0..53 in one call.</summary>
    public const int Db10ReadLength = 54;

    /// <summary>Total DB10 size including spare bytes (66..71 reserved).</summary>
    public const int Db10Size = 72;

    // Byte 0: commands PC -> PLC (PC sets TRUE, PLC resets). Write single bits only.
    public const int CommandByte = 0;
    public const int Bit_CmdStart = 0;          // DB10.DBX0.0
    public const int Bit_CmdStop = 1;           // DB10.DBX0.1
    public const int Bit_CmdAlarmReset = 2;     // DB10.DBX0.2
    public const int Bit_CmdParamsWritten = 3;  // DB10.DBX0.3

    // Byte 1: status PLC -> PC
    public const int StatusByte = 1;
    public const int Bit_StsReady = 0;          // DB10.DBX1.0
    public const int Bit_StsRunning = 1;        // DB10.DBX1.1
    public const int Bit_StsComplete = 2;       // DB10.DBX1.2
    public const int Bit_StsAlarmActive = 3;    // DB10.DBX1.3
    public const int Bit_StsAutoMode = 4;       // DB10.DBX1.4
    public const int Bit_StsPumpOn = 5;         // DB10.DBX1.5
    public const int Bit_StsAborted = 6;        // DB10.DBX1.6

    public const int PlcHeartbeat = 2;          // Int   PLC -> PC   DB10.DBW2
    public const int PcHeartbeat = 4;           // Int   PC -> PLC   DB10.DBW4
    public const int SetPelletsToTest = 6;      // Int   PC -> PLC   DB10.DBW6
    public const int ActPelletCounter = 8;      // Int   PLC -> PC   DB10.DBW8
    public const int ActForce = 10;             // Real  PLC -> PC   DB10.DBD10  daN
    public const int ActPosition = 14;          // Real  PLC -> PC   DB10.DBD14  mm
    public const int ActPressure = 18;          // Real  PLC -> PC   DB10.DBD18  bar
    public const int AlarmWord1 = 22;           // Word  PLC -> PC   DB10.DBW22  alarm bits 0..15
    public const int AlarmWord2 = 24;           // Word  PLC -> PC   DB10.DBW24  alarm bits 16..31
    public const int SetMinForce = 26;          // Real  PC -> PLC   DB10.DBD26  daN  TODO [TO CONFIRM meaning]
    public const int SetMaxForce = 30;          // Real  PC -> PLC   DB10.DBD30  daN  TODO [TO CONFIRM]
    public const int SetDelta = 34;             // Real  PC -> PLC   DB10.DBD34  daN  TODO [TO CONFIRM]
    public const int SetNabla = 38;             // Real  PC -> PLC   DB10.DBD38  ms   TODO [TO CONFIRM]
    public const int SetSpeed = 42;             // Real  PC -> PLC   DB10.DBD42  mm/s TODO [TO CONFIRM]

    // Diagnostics (Help > Inputs and Outputs, like the old software). TODO [TO CONFIRM] bit list with the PLC program.
    public const int InputWord = 46;            // Word  PLC -> PC   DB10.DBW46  machine inputs (see IoNames)
    public const int OutputWord = 48;           // Word  PLC -> PC   DB10.DBW48  machine outputs (see IoNames)
    public const int RawForce = 50;             // Int   PLC -> PC   DB10.DBW50  load cell A/D value (div)
    public const int RawDiameter = 52;          // Int   PLC -> PC   DB10.DBW52  diameter sensor A/D value (div)

    // Pellet standard values added from the old Configuration > Standards tab. TODO [TO CONFIRM] with the PLC program.
    public const int SetAnalysisTime = 54;      // Real  PC -> PLC   DB10.DBD54  ms   "Analysis Time After Crush"
    public const int SetMinTestSpeed = 58;      // Real  PC -> PLC   DB10.DBD58  mm/min
    public const int SetMaxTestSpeed = 62;      // Real  PC -> PLC   DB10.DBD62  mm/min

    /// <summary>Input bits of DB10.DBW46 (bit 0 = first), as in the old "Inputs and Outputs" window.</summary>
    public static readonly string[] InputNames =
    [
        "Superior Limit", "Inferior Limit", "Pellet Contact", "Feeding Position", "Test Position",
        "Cleaning Position", "Pellet Feeding", "Fail Safe", "Emergency Switch",
    ];

    /// <summary>Output bits of DB10.DBW48 (bit 0 = first).</summary>
    public static readonly string[] OutputNames =
    [
        "Vibratory Feeder", "SVRP - Feeding Cylinder Return Valve", "SVAP - Feeding Cylinder Advance Valve",
        "SVDC - Compression Cylinder Downward Valve", "SVSC - Compression Cylinder Upward Valve",
        "SVARC - Compression Cylinder Upward Fast Valve", "SVB - Blocking Valve", "Alarm",
    ];

    // ----------------------------------------------------------------------------------------
    // DB11 "Results" - Array[1..200] of UDT_Pellet (12 bytes each)
    // ----------------------------------------------------------------------------------------
    public const int Db11 = 11;
    public const int MaxPellets = 200;
    public const int PelletElementSize = 12;
    public const int Db11Size = MaxPellets * PelletElementSize; // 2400

    public const int Pellet_Strength = 0;       // Real daN
    public const int Pellet_Diameter = 4;       // Real mm
    public const int Pellet_Deformation = 8;    // Real mm

    /// <summary>Byte offset in DB11 of pellet element <paramref name="pelletNumber"/> (1-based).</summary>
    public static int PelletOffset(int pelletNumber)
    {
        if (pelletNumber < 1 || pelletNumber > MaxPellets)
            throw new ArgumentOutOfRangeException(nameof(pelletNumber), pelletNumber, "Pellet number must be 1..200.");
        return (pelletNumber - 1) * PelletElementSize;
    }

    /// <summary>Symbolic address string, for logs and the PLC setup checklist.</summary>
    public static string BitAddress(int db, int byteOffset, int bit) => $"DB{db}.DBX{byteOffset}.{bit}";
}
