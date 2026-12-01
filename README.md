# PelletTester — CCM Pellet Crushing Strength Tester (PC software)

Windows 10 PC software for the CCM (Cold Crushing Strength) machine at Emirates Steel, DRP 1 Lab.
It replaces the old Windows XP program and talks to a Siemens **S7-1200** PLC over S7 / ISO-on-TCP.
The full specification is in [`docs/PelletTester_SPEC.md`](docs/PelletTester_SPEC.md).

## Features (version 1.1)

- Test workflow with the S7-1200: New Test (unit daN / kgf / N), Start / Stop, live force graph, results grid, alarms.
- Report in the layout of the old software (screen, print, PDF), compressive stress from load and diameter.
- Graphs: strength histogram, strength / diameter per pellet, strength vs diameter.
- History tab: search / filter saved tests, trend chart, Excel export.
- Export: PDF, Excel (.xlsx), CSV; LIMS transfer (file drop and/or HTTP POST with retry queue).
- Users with roles (Operator / Supervisor / Administrator), login, auto log-off, hash-chained audit trail.
- Calibration and maintenance plan with reminders (days and pellet counter), expired-calibration warning at Start.
- Automatic zip backup and restore; crash recovery of a running test.
- Diagnostics: Inputs and Outputs, PLC connection test, PLC setup checklist.

See [`docs/FEATURES_AND_RECOMMENDATIONS.md`](docs/FEATURES_AND_RECOMMENDATIONS.md) for the end-user requirement mapping and
recommended next features.

## Solution

| Project | Contents |
|---|---|
| `PelletTester` | WinForms UI (.NET 8, `net8.0-windows`): main window, Live / Report / Alarms / Charts tabs, dialogs |
| `PelletTester.Core` | Class library, no WinForms: models, PLC access, test state machine, statistics, report, PDF, storage, alarms |
| `PelletTester.Tests` | xUnit tests: statistics, report layout, PLC decoding, end-to-end tests against the simulator |

```
PelletTester.Core/
  Models/     TestHeader, TestParameters, PelletResult, TestRecord, MachineStatus, AlarmDefinition, AlarmEvent
  Plc/        PlcAddresses (ALL addresses), IPlcService, S7PlcService, SimulatedPlcService, PlcPoller, S7Codec
  Testing/    TestController (Idle → HeaderEntered → Starting → Running → Completed / Aborted)
  Reports/    Statistics, ReportTextBuilder, ReportPageLayout, ReportPrinter, ReportPdfExporter
  Storage/    TestFileStore (.ccm JSON, CSV), TestHistory (search index), BackupService, SettingsStore / AppSettings
  Alarms/     AlarmManager, AlarmLog (daily CSV), AlarmDefinitionStore (alarms.json)
  Security/   UserStore (roles, PBKDF2), AuditTrail (hash-chained CSV)
  Maintenance/ MaintenanceStore (calibration / maintenance plan, pellet counter)
  Integration/ LimsExporter (JSON / CSV file drop, HTTP POST, outbox)
  Export/     ExcelExporter (ClosedXML)
```

## Build and test

Requires the .NET 8 SDK (Visual Studio 2022 17.8+).

```powershell
dotnet build PelletTester.sln
dotnet test  PelletTester.Tests
.\publish.ps1          # self-contained single-file release in .\publish\PelletTester
```

First login: user **`admin`**, password **`ccm1234`** (a new password must be chosen). The program always connects to the
real PLC (default 192.168.0.1); the simulator is only used by the unit tests.

On **Test → New Test → OK** the program writes the Number of Pellets to `Pellet_Target_N` (%MW122) and then sends one
pulse to `Start_Test` (%M4.2). Addresses: Tools → Settings.

## Key design points

- **PLC interface** (spec §5): every address is a constant in `PlcAddresses.cs`. DB10 bytes 0–45 are read in one call
  every 200 ms; commands are single-bit writes in byte 0; the PC heartbeat is written every second; if the PLC heartbeat
  stops for 5 s or a read fails the connection is closed and retried every 3 s.
- **No lost pellets**: results are read from the DB11 buffer (one block read for all new elements, up to
  `Act_PelletCounter`), never from the live values, so a reconnect mid-test picks up everything the PLC measured meanwhile.
- **One report string** (`ReportTextBuilder`) feeds the screen, the printout and the PDF, so all three are identical.
  Print and PDF share `ReportPageLayout` (A4, 15 mm margins, Courier New, "Page x of y").
- **Crash recovery**: the running test is auto-saved after every pellet; on the next start the program offers to recover it.
- `S7PlcService` and `SimulatedPlcService` (tests only) implement the same `IPlcService`; the simulator holds a DB10/DB11 memory image,
  so the PC side runs exactly the same code in both modes.

## Open items `[TO CONFIRM]`

Searched in the code as `TODO [TO CONFIRM]`:

1. Meaning of Minimum Value / Maximum Value / Delta / Nabla / Speed and whether they all go to the PLC.
2. Final alarm list and bits (`alarms.json` can be edited without recompiling).
3. Whether out-of-size-range pellets are excluded from the statistics (`ExcludeOutOfSizeRange` on the Parameters screen,
   default: included and flagged with `#`).
4. Extra statistics required by the lab (e.g. ISO 4700 fields).
5. Company logo / header text on the report (header line configurable in Settings).
6. Whether Start should be refused when the PLC does not acknowledge `Cmd_ParamsWritten` (currently: warning in the log).

Implementation choices worth checking with the lab:

- Accumulated frequency and histogram use the **rounded** integer strength (so a pellet printed as `78` is not counted as `< 78`).
- Histogram bars: one `*` per 1 %, scaled down only when a bin exceeds 50 % (max 50 characters).
