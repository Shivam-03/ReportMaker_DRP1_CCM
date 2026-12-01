namespace PelletTester.Core.Plc;

/// <summary>Which PLC program the PC talks to.</summary>
public enum PlcInterface
{
    /// <summary>
    /// Site PLC program with merker tags (Start_Test %M4.2, Pellet_Target_N %MW122, Pellet_count %MW104 ...).
    /// Online = the PLC answers reads of %MB0..%MB135 (there is no heartbeat tag).
    /// </summary>
    MerkerTags,

    /// <summary>PelletTester communication blocks DB10 "PC_Comm" / DB11 "Results" with heartbeat (plc/ folder).</summary>
    DataBlocks,
}
