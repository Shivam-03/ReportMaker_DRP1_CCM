# PLC data blocks for PelletForce

Source files to create the PC communication blocks in TIA Portal (S7-1200), exactly matching
`PelletTester.Core/Plc/PlcAddresses.cs`.

| File | Block | Size |
|---|---|---|
| `UDT_Pellet.udt` | PLC data type `UDT_Pellet` | 12 bytes |
| `PC_Comm_DB10.db` | DB10 `PC_Comm` (commands, status, live values, setpoints, diagnostics) | 72 bytes |
| `Results_DB11.db` | DB11 `Results` (Array[1..200] of UDT_Pellet) | 2400 bytes |

## Import

1. Project tree → PLC → **External source files** → **Add new external file** → select the three files.
2. Right-click `UDT_Pellet.udt` → **Generate blocks from source**, then the same for `PC_Comm_DB10.db` and `Results_DB11.db`.
3. Open each DB → **Properties → General → Number**: set **10** for `PC_Comm` and **11** for `Results`.
4. Check **Properties → Attributes → "Optimized block access" is NOT ticked** (the files already set this).
5. Open DB10 and check the **Offset** column: `Sts_Ready` = 1.0, `PLC_Heartbeat` = 2.0, `Act_Force_daN` = 10.0,
   `AlarmWord1` = 22.0, `Set_MinForce_daN` = 26.0, `Set_Speed_mm_s` = 42.0, `InputWord` = 46.0, `Raw_Diameter` = 52.0, `Set_AnalysisTime_ms` = 54.0, `Set_MaxTestSpeed_mm_min` = 62.0.
6. Compile and download (with "Permit access with PUT/GET" ticked in the CPU properties).

Then run **Help → Test PLC connection** in PelletForce.

## Minimum PLC logic

- **Heartbeat**: increment `"PC_Comm".PLC_Heartbeat` once per second, e.g. with a 1 Hz clock memory bit
  (CPU properties → System and clock memory → enable clock memory byte, e.g. MB0 → `%M0.5` = 1 Hz):

  ```
  // SCL in OB1, "HB_Edge" is a Bool (e.g. in a DB or M memory)
  IF "Clock_1Hz" AND NOT "HB_Edge" THEN
      "PC_Comm".PLC_Heartbeat := "PC_Comm".PLC_Heartbeat + 1;
  END_IF;
  "HB_Edge" := "Clock_1Hz";
  ```

- **Commands**: when the PLC takes `Cmd_Start`, `Cmd_Stop`, `Cmd_AlarmReset` or `Cmd_ParamsWritten`, it resets the bit to FALSE.
- **Start**: reset `Act_PelletCounter` to 0, `Sts_Complete` and `Sts_Aborted` to FALSE, then set `Sts_Running`.
- **Each pellet**: write `"Results".Pellet[n]` (Strength, Diameter, Deformation) **first**, then set `Act_PelletCounter := n`.
- **End**: after `Set_PelletsToTest` pellets: `Sts_Running := FALSE`, `Sts_Complete := TRUE`.
- **Abort**: `Sts_Running := FALSE`, `Sts_Aborted := TRUE`.
- **Live values**: copy force, position and pressure into `Act_Force_daN`, `Act_Position_mm`, `Act_Pressure_bar` every cycle.
- **Pellet standard** (Configuration > Standards in PelletForce, per pellet type Fired / Reduced): written at every Start —
  `Set_MinForce_daN` = Minimum Value, `Set_MaxForce_daN` = Maximum Value, `Set_Delta_daN` = Drop After Peak Detection,
  `Set_Nabla_ms` = Time After Peak Detection, `Set_Speed_mm_s` = test speed, plus analysis time and test speed range.
- **Diagnostics**: copy the machine inputs / outputs into `InputWord` / `OutputWord` (bit list in the DB comments) and the raw
  A/D values into `Raw_Force` / `Raw_Diameter` (shown in PelletForce under Diagnostics > Inputs and Outputs).
- **Alarms**: alarm bits in `AlarmWord1` / `AlarmWord2` as listed in `alarms.json`.
- **PC watchdog (optional)**: if `PC_Heartbeat` does not change for 5 s, raise alarm A014 (bit 13).

## Tag list for full functionality

- `PelletTester_PLC_Tag_List.xlsx` – every tag the software needs: already used, existing but not used yet, and NEW tags
  (priority Must / Should / Nice) plus the PLC rules sheet.
- `PelletTester_NEW_PLC_Tags_import.xlsx` – only the NEW tags in the TIA Portal tag-table format (PLC tags > Import).

## Rules added in PelletForce 1.8

- **Force unit**: the PC treats Actual_weight, Peak_Weight, Last_Crush_Value, Net_weight, Min_Load_Threshold,
  Max_Load_Limit and Set_Drop_After_Peak as **kgf** and converts them to daN (x 0.980665). If the PLC sends daN,
  set Tools > Settings > "Force unit sent by the PLC" = daN.
- **Excluded pellets** (breaking point below 50 or above 700 daN): not stored and not counted. For each one the PC
  writes `Pellet_Target_N` (%MW122) = Number of Pellets + excluded pellets. The PLC must **read Pellet_Target_N again
  during the test** (not only at Start_Test) and keep crushing until Pellet_count reaches it.
- **Outputs by hand**: Diagnostics > Inputs and Outputs holds a ticked output merker (%M3.1 .. %M4.0) ON
  continuously: the PC re-writes TRUE about 4 times per second until it is unticked (then FALSE once). Closing the
  window or starting a test switches held outputs OFF. If the PLC program writes these merkers in every scan, the
  output flickers between the PC's writes: give the PLC a manual / setup mode in which it leaves them alone.

## Current PLC tag table on site (M memory)

PelletForce's default **PLC program = Site merker tags** (Tools > Settings): it reads %MB0..%MB135 every 200 ms and shows
**PLC Online** as soon as the PLC answers (no heartbeat tag needed). Live values: Actual_weight, Pellet_count / Pellet_Target_N,
Peak_Weight, Last_Crush_Value, Phase; lamps: Preconditions_ok (Ready), Q_pump, Q_Alarm / Overload_Fault (Alarm);
Diagnostics > Inputs and Outputs: I_* and Q_* merkers.

The PLC program on site (PLCTags.xlsx, Dec 2026) uses merkers. PelletForce uses:

| Tag | Address | Used by PelletForce |
|---|---|---|
| `Pellet_Target_N` | `%MW122` | **Number of Pellets** from Test > New Test, written (and read back) when New Test is confirmed, before the pulse |
| `Start_Test` | `%M4.2` | **One pulse** (TRUE ~500 ms, then FALSE) right after `Pellet_Target_N` is written. Addresses and length: Tools > Settings |

Other tags in the table, not yet used by the PC (candidates for the next step): `Preconditions_ok` %M4.1,
`Stop_test` %M4.3, `Reset` %M4.4, `Q_pump` %M4.5, `Batch_Complete` %M5.3, `Fracture_Detected` %M5.4,
`Overload_Fault` %M5.5, `Actual_weight` %MD100, `Pellet_count` %MW104, `Peak_Weight` %MD106,
`Min_Load_Threshold` %MD110, `Max_Load_Limit` %MD114, `Phase` %MW120,
`Last_Crush_Value` %MD124, `Tare_Offset` %MD128, `Net_weight` %MD132, inputs `I_*` %M2.0..%M3.0,
outputs `Q_*` %M3.1..%M4.0.
