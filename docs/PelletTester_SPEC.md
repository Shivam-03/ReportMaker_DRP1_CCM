# PelletTester — CCM Pellet Crushing Strength Tester (PC Software)

> **For the AI coding assistant (Claude Code / GitHub Copilot):** This file is the complete specification for this project. Read it fully before writing code. Follow the architecture, file layout and PLC addresses exactly as written here. When something is unclear or marked **[TO CONFIRM]**, use the stated default, keep it configurable, and leave a `// TODO [TO CONFIRM]` comment. Do not invent new PLC addresses — all addresses live in one file (`PlcAddresses.cs`).

---

## 1. Background

- **Customer / site:** Emirates Steel, DRP 1 Lab, Abu Dhabi.
- **Machine:** CCM (Cold Crushing Strength) machine. It crushes iron ore pellets one by one with a hydraulic press and records the force at which each pellet breaks.
- **Why this project:** The old control system was a Windows XP PC with a PCB card and the vendor program "Automatic Iron Ore Pellets Compression Tester" (Automatica Tecnologia S.A.). It is obsolete. It is being replaced by a **Siemens S7-1200 PLC**, which controls the machine, and a **Windows 10 PC** running this new software for operation, monitoring, parameters, alarms and reports.
- **Contract scope for the PC software (Estimate 2836 / EMS12245):**
  - HMI/PC screens for machine operation and monitoring
  - Parameter settings
  - Alarm display
  - Production and operational report generation
  - PLC ↔ PC data communication
  - Automatic report generation

The new report must look like the old software's report, because the lab staff are used to it (see section 8).

---

## 2. Environment and tech stack

| Item | Value |
|---|---|
| Target OS | Windows 10 (version 1607 or later), 64-bit |
| IDE | Visual Studio 2022 |
| Language / framework | C# 12, **.NET 8**, **Windows Forms** |
| PLC | Siemens **S7-1200, CPU 1214C DC/DC/DC** |
| PLC IP | **192.168.0.1** (rack 0, slot 1) — configurable |
| PC IP (suggested) | 192.168.0.10 / 255.255.255.0 |
| Protocol | S7 over ISO-on-TCP (port 102) |

**NuGet packages (use these, not alternatives):**

| Package | Purpose | License |
|---|---|---|
| `S7netplus` | S7-1200 communication | MIT |
| `ScottPlot.WinForms` (v5) | Live force graph, histogram chart | MIT |
| `PDFsharp` (v6, .NET 6+ build) | PDF export of report | MIT |
| `Serilog`, `Serilog.Sinks.File` | Application log | Apache-2.0 |
| `xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk` | Unit tests (test project only) | Apache-2.0 / MIT |

Use `System.Text.Json` for settings and saved test files. Printing uses `System.Drawing.Printing.PrintDocument`.

---

## 3. Solution structure

The WinForms project `PelletTester` already exists. Add two more projects:

```
PelletTester.sln
├── PelletTester/                 (WinForms app — UI only, thin)
│   ├── Program.cs
│   ├── Forms/
│   │   ├── MainForm.cs           (main window: menu, toolbar, tabs, status bar)
│   │   ├── TestHeaderForm.cs     ("New Test" dialog: sample, client, operator…)
│   │   ├── ParametersForm.cs     (machine setpoints — password protected)
│   │   ├── SettingsForm.cs       (PLC IP, folders, simulation mode — password protected)
│   │   └── AboutForm.cs
│   ├── Controls/
│   │   ├── LiveTestPanel.cs      (live force, counter, results grid, live graph)
│   │   ├── ReportViewPanel.cs    (monospace report view, like old software)
│   │   └── AlarmPanel.cs         (active alarms + history)
│   └── Resources/
├── PelletTester.Core/            (class library — no WinForms references)
│   ├── Models/
│   │   ├── TestHeader.cs
│   │   ├── TestParameters.cs
│   │   ├── PelletResult.cs
│   │   ├── TestRecord.cs         (header + parameters + results + timestamps)
│   │   ├── MachineStatus.cs
│   │   └── AlarmDefinition.cs / AlarmEvent.cs
│   ├── Plc/
│   │   ├── PlcAddresses.cs       (ALL addresses — single source of truth)
│   │   ├── IPlcService.cs
│   │   ├── S7PlcService.cs       (real PLC via S7netplus)
│   │   ├── SimulatedPlcService.cs(fake machine for development / demo)
│   │   └── PlcPoller.cs          (background polling loop, raises events)
│   ├── Testing/
│   │   └── TestController.cs     (test state machine, see section 6)
│   ├── Reports/
│   │   ├── Statistics.cs         (pure functions, unit-tested)
│   │   ├── ReportTextBuilder.cs  (builds the monospace report text)
│   │   ├── ReportPrinter.cs      (PrintDocument)
│   │   └── ReportPdfExporter.cs  (PDFsharp)
│   ├── Storage/
│   │   ├── TestFileStore.cs      (save/open .ccm JSON files, CSV export)
│   │   └── SettingsStore.cs
│   └── Alarms/
│       ├── AlarmManager.cs
│       └── AlarmLog.cs
└── PelletTester.Tests/           (xUnit)
    ├── StatisticsTests.cs
    ├── ReportTextBuilderTests.cs
    └── TestControllerTests.cs    (uses SimulatedPlcService)
```

Rules:
- UI code must not talk to the PLC directly. It only uses `TestController`, `PlcPoller` events and `IPlcService`.
- All PLC access goes through `IPlcService`, so `S7PlcService` and `SimulatedPlcService` can be swapped with a setting.
- Background events must be marshalled to the UI thread (`Control.BeginInvoke` / `SynchronizationContext`).

---

## 4. PLC side requirements (done in TIA Portal by the PLC programmer)

These must be set or the PC cannot communicate. Show them in the app's Help → "PLC setup checklist":

1. CPU Properties → Protection & Security → Connection mechanisms → tick **"Permit access with PUT/GET communication from remote partner"**.
2. Access level: **Full access** (or set a password the PC does not need to use).
3. DB10 and DB11 → Properties → Attributes → **untick "Optimized block access"**, then compile and download.
4. PLC IP 192.168.0.1 / 255.255.255.0.

---

## 5. PLC data interface

All offsets are byte offsets in **non-optimized** DBs. Put every address below as a constant in `PlcAddresses.cs`.

### 5.1 DB10 `PC_Comm` — commands, status, live values, setpoints

| Offset | Name | S7 type | Dir | Description |
|---|---|---|---|---|
| 0.0 | `Cmd_Start` | Bool | PC→PLC | Start test (PC sets TRUE; PLC resets to FALSE when accepted) |
| 0.1 | `Cmd_Stop` | Bool | PC→PLC | Abort test (PLC resets) |
| 0.2 | `Cmd_AlarmReset` | Bool | PC→PLC | Reset alarms (PLC resets) |
| 0.3 | `Cmd_ParamsWritten` | Bool | PC→PLC | PC has written new setpoints (PLC resets after taking them) |
| 1.0 | `Sts_Ready` | Bool | PLC→PC | Machine ready to start |
| 1.1 | `Sts_Running` | Bool | PLC→PC | Test in progress |
| 1.2 | `Sts_Complete` | Bool | PLC→PC | Test finished (all pellets done) |
| 1.3 | `Sts_AlarmActive` | Bool | PLC→PC | At least one alarm active |
| 1.4 | `Sts_AutoMode` | Bool | PLC→PC | Machine in auto mode |
| 1.5 | `Sts_PumpOn` | Bool | PLC→PC | Hydraulic pump running |
| 1.6 | `Sts_Aborted` | Bool | PLC→PC | Last test was aborted |
| 2 | `PLC_Heartbeat` | Int | PLC→PC | PLC increments every 1 s |
| 4 | `PC_Heartbeat` | Int | PC→PLC | PC increments every 1 s |
| 6 | `Set_PelletsToTest` | Int | PC→PLC | Number of pellets for this test (1–200, default 100) |
| 8 | `Act_PelletCounter` | Int | PLC→PC | Pellets completed in current test (0…N) |
| 10 | `Act_Force_daN` | Real | PLC→PC | Live force |
| 14 | `Act_Position_mm` | Real | PLC→PC | Live platen position |
| 18 | `Act_Pressure_bar` | Real | PLC→PC | Live hydraulic pressure |
| 22 | `AlarmWord1` | Word | PLC→PC | Alarm bits 0–15 (see 5.3) |
| 24 | `AlarmWord2` | Word | PLC→PC | Alarm bits 16–31 |
| 26 | `Set_MinForce_daN` | Real | PC→PLC | "Minimum Value" test parameter (default 98) **[TO CONFIRM meaning]** |
| 30 | `Set_MaxForce_daN` | Real | PC→PLC | "Maximum Value" (default 588) **[TO CONFIRM]** |
| 34 | `Set_Delta_daN` | Real | PC→PLC | "Delta" — force drop for break detection (default 78) **[TO CONFIRM]** |
| 38 | `Set_Nabla_ms` | Real | PC→PLC | "Nabla" — time window (default 500) **[TO CONFIRM]** |
| 42 | `Set_Speed_mm_s` | Real | PC→PLC | Platen speed (default 0.25) **[TO CONFIRM]** |
| 46 | (spare) | — | — | Reserved up to byte 63 |

Notes:
- PC→PLC command bits are in byte 0 and PLC→PC status bits are in byte 1, so each side only writes its own bytes. Write single bits (`DB10.DBX0.0`), never the whole byte.
- S7 `Int` = C# `short`, S7 `Real` = C# `float`, big-endian (S7netplus handles conversion).

### 5.2 DB11 `Results` — per-pellet results buffer

`Array[1..200] of UDT_Pellet`, each element 12 bytes:

| Offset in element | Name | Type | Unit |
|---|---|---|---|
| +0 | `Strength` | Real | daN (crushing force at break) |
| +4 | `Diameter` | Real | mm (initial diameter) |
| +8 | `Deformation` | Real | mm (deformation at break) |

Element *i* (1-based) starts at byte `(i-1) * 12`. Total 2400 bytes.

The PLC writes element *i* and **then** increments `Act_PelletCounter` to *i*. The PC reads results from the buffer, never from live values, so no pellet is lost if the PC lags or reconnects mid-test. Read new elements in one block read (`ReadBytes`) and decode them.

### 5.3 Alarms (`AlarmWord1` / `AlarmWord2`)

Alarm texts come from `alarms.json` (editable without recompiling). Default list — **[TO CONFIRM against the PLC program]**:

| Bit | Code | Text | Severity |
|---|---|---|---|
| 0 | A001 | Emergency stop pressed | Fault |
| 1 | A002 | Hydraulic pump motor trip | Fault |
| 2 | A003 | Hydraulic oil pressure low | Fault |
| 3 | A004 | Hydraulic oil level low | Warning |
| 4 | A005 | Hydraulic oil temperature high | Warning |
| 5 | A006 | Force overload (> max load cell range) | Fault |
| 6 | A007 | Load cell signal fault | Fault |
| 7 | A008 | Position sensor fault | Fault |
| 8 | A009 | Safety door / guard open | Fault |
| 9 | A010 | Pellet feeder jam | Warning |
| 10 | A011 | Platen upper limit reached | Warning |
| 11 | A012 | Platen lower limit reached | Warning |
| 12 | A013 | No pellet detected | Warning |
| 13 | A014 | PC communication timeout (PLC side) | Warning |
| 14–31 | — | Spare | — |

Alarm behaviour:
- On a 0→1 bit edge: add an active alarm with timestamp. On 1→0: mark cleared with timestamp.
- Every raise and clear goes into `AlarmLog`, a daily CSV in `{DataFolder}\Alarms\alarms_yyyy-MM-dd.csv`.
- The Alarm panel shows active alarms (red = Fault, amber = Warning) and history with a date filter.
- "Reset Alarms" button pulses `Cmd_AlarmReset`.
- If any alarm is active, the status bar flashes red and shows the newest alarm text.

### 5.4 Communication rules (`PlcPoller`)

- Poll every **200 ms**: read DB10 bytes 0–45 in **one** `ReadBytes` call and decode.
- Every 1 s: increment and write `PC_Heartbeat`.
- If `PLC_Heartbeat` has not changed for 5 s, or a read throws: mark **Disconnected**, close the connection and retry connecting every 3 s. Show the connection state in the status bar (green "PLC Online 192.168.0.1", red "PLC Offline").
- Never block the UI thread. The poller runs on a background `Task` with a `CancellationToken`.
- Log connection changes and exceptions with Serilog to `{DataFolder}\Logs\app-.log` (rolling daily, keep 30 days).

### 5.5 `SimulatedPlcService`

Same interface as the real service. It behaves like the machine:
- `Sts_Ready` = true at start. On `Cmd_Start`: `Sts_Running` = true, then one pellet every ~1.5 s (configurable; a "fast" option at 0.1 s).
- Live force ramps from 0 to the break value, then drops.
- Random results: Strength ~ Normal(mean 320, sd 80) daN, clamped to 50–700. Diameter ~ Uniform(10.0, 12.5) mm. Deformation ~ Uniform(0.2, 1.0) mm.
- After N pellets: `Sts_Running` = false, `Sts_Complete` = true.
- Settings menu can inject a test alarm.

Simulation mode is selected in Settings and shown clearly in the title bar: **"[SIMULATION]"**.

---

## 6. Test workflow (`TestController` state machine)

```
Idle ──New Test──▶ HeaderEntered ──Start──▶ Starting ──PLC Sts_Running──▶ Running
  ▲                                                                       │
  │                                     ┌──── Sts_Complete ◀──────────────┤
  │                                     ▼                                 │
  └──────── (report shown) ◀──── Completed ── auto-save + auto-report     │
  └──────── (partial report) ◀── Aborted ◀── Stop / Sts_Aborted / comms lost
```

1. **New Test** (toolbar) opens `TestHeaderForm`. The operator fills in the header (section 7.1). Last-used values for Client, Operator and Pellet Type are remembered.
2. **Start** is enabled only when PLC is online, `Sts_Ready` = true and there are no active Fault alarms. The PC writes `Set_PelletsToTest` and the test parameters, pulses `Cmd_ParamsWritten`, then sets `Cmd_Start`.
3. While **Running**: each time `Act_PelletCounter` increases, read the new elements from DB11, add them to the results grid and live graph, and auto-save the in-progress record (crash recovery).
4. **Completed**: record end time, build the report, show it in the Report tab, auto-save the `.ccm` file and a PDF copy (automatic report generation, contract item 5b). Auto-print if "Auto print" is ticked in Settings.
5. **Abort** (Stop button with confirmation, PLC aborted, or comms lost > 30 s while running): keep the results collected so far and mark the record "ABORTED — n of N pellets". The report is still produced with that marking.
6. On app start, if an in-progress auto-save file exists, offer to recover it.

---

## 7. Data model

### 7.1 Test header (entered by operator)

| Field | Old report label | Notes |
|---|---|---|
| `Identification` | Identification | e.g. "BSC #27 FINAL SAMPLE" (required) |
| `SampleId` | Sample | e.g. "IOP" |
| `Client` | Client | e.g. "ESI" — dropdown with history |
| `DateOfTest` | Date of Test | Auto = test start time |
| `DateOfSample` | Date of Sample | Date-time picker, default now |
| `Operator` | Operator | Dropdown with history (required) |
| `NumberOfPellets` | Number of Pellets | Default 100, range 1–200 |
| `PelletType` | Pellets Type | Dropdown: Fired, Green, Other |
| `Unit` | Unit | Fixed "daN" |

### 7.2 Test parameters (Parameters screen, sent to PLC)

`MinimumValue` (98 daN), `MaximumValue` (588 daN), `Delta` (78 daN), `Nabla` (500 ms), `Speed` (mm/s), `SizeRangeMin` (10.00 mm), `SizeRangeMax` (12.50 mm), `AccumulatedFrequencyLimits` (default `[20, 78, 100, 150, 250]` daN), `HistogramBinWidth` (50 daN), `HistogramMax` (1000 daN).

Size range and frequency limits are PC-only (not sent to PLC). The current parameter set is copied into every `TestRecord`, so old reports always show the values used at the time.

Parameters screen: password protected (Engineer password, stored as a SHA-256 hash in settings, default `ccm1234`, changeable). Input validation with ranges. "Write to PLC" button plus "Read from PLC" to show the current PLC values.

### 7.3 Files

- **Data folder:** default `D:\CCM_Data`, or `C:\CCM_Data` if D: is missing. Configurable.
  - `Tests\yyyy\MM\` — saved tests
  - `Reports\yyyy\MM\` — auto PDF copies
  - `Alarms\`, `Logs\`
- **Saved test file:** JSON, extension `.ccm`. File name pattern like the old software:
  `yyyy_MM_dd_HH_mm_{Identification}_{SampleId}_{Client}.ccm` (sanitize invalid characters).
- **Settings:** `%ProgramData%\PelletTester\settings.json` (PLC IP, rack, slot, poll interval, data folder, simulation on/off, auto print, password hash, company name for report header).
- **CSV export** (menu): one row per pellet — No, Strength_daN, Diameter_mm, Deformation_mm — plus a header block.

---

## 8. Report (must match old software layout)

The report is **plain monospace text** (Consolas 9 pt on screen, Courier New in print and PDF), built by `ReportTextBuilder` into a string. The same string is used for screen, print and PDF, so all three look the same. Line width: 100 characters max.

### 8.1 Layout

```
IRON ORE PELLETS CRUSHING STRENGTH TEST
Emirates Steel - DRP 1 Lab - CCM Machine

TEST DATA
  Identification        BSC #27 FINAL SAMPLE
  Sample                IOP
  Client                ESI
  Date of Test          11/24/2021 12:23:13 PM
  Date of Sample        11/24/2021 12:22:40 PM
  Operator              AAF
  Number of Pellets     100
  Pellets Type          Fired
  Unit                  daN
  Test Parameters       Minimum Value:   98 daN
                        Maximum Value:  588 daN
                        Delta:           78 daN
                        Nabla:          500 ms

MEASURED VALUES:  Strength (daN)   (Initial Diameter (mm)   Deformation (mm))
  330 (11.49 0.56)   315 (11.03 0.31)   198 (10.95 0.26)   249 (11.97 0.38)   314 (11.26 0.56)
  378 (11.72 0.49)   337 (12.31 0.38)   392 (12.10 0.54)   252 (12.08 0.41)   159 (10.42 0.28)
  ...  (20 rows x 5 columns for 100 pellets; fill COLUMN-WISE: pellets 1-20 in column 1, 21-40 in column 2, ...)

TEST STATISTICS
  Number of tested pellets       100
  Size Range                     10.00 mm to 12.50 mm
  Average Strength               xxx daN
  Standard Deviation             xx.x daN
  Minimum Value                  124 daN
  Maximum Value                  517 daN
  Average Initial Diameter       xx.xx mm
  Average Deformation            x.xx mm
  Pellets outside size range     n

ACCUMULATED FREQUENCY (daN)
      < 20        < 78       < 100       < 150       < 250
         0           0           0           1          32
  ( 0.00%)    ( 0.00%)    ( 0.00%)    ( 1.00%)    (32.00%)

HISTOGRAM (daN)
    0-  49     0  (  0.00%)
   50-  99     0  (  0.00%)
  100- 149     1  (  1.00%)  *
  150- 199    10  ( 10.00%)  **********
  200- 249    21  ( 21.00%)  *********************
  ...
  950- 999     0  (  0.00%)
     > 999     0  (  0.00%)

------------------------------------------------------------------------------------
File: 2021_11_24_12_23_BSC #27 FINAL SAMPLE_IOP_ESI.ccm          Printed: 9/25/2026 9:50:10 AM
```

### 8.2 Calculation rules (`Statistics.cs` — pure static methods with unit tests)

- Strength shown as an integer (rounded half away from zero). Diameter and deformation with 2 decimals.
- Average = arithmetic mean of all tested pellets. Standard deviation = **sample** standard deviation (n−1).
- Min / Max = of strength.
- **Accumulated frequency** for limit L = count of pellets with strength **< L**, and % = count / n × 100 (2 decimals).
- **Histogram:** bins `[0–49], [50–99], …, [950–999], [>999]` using `HistogramBinWidth`. Bin k contains strengths where `floor(strength / width) == k` (use the rounded integer strength). Bar = one `*` per 1% (rounded); for n ≠ 100 scale so the largest bar is ≤ 50 chars.
- **Size range:** pellets with diameter outside `[SizeRangeMin, SizeRangeMax]` are **included** in statistics but flagged with `#` after their entry in Measured Values, and counted in "Pellets outside size range". **[TO CONFIRM with lab: include or exclude]** — make this a setting `ExcludeOutOfSizeRange` (default false).
- Aborted tests: statistics use the pellets actually tested, and the report title line gets `*** TEST ABORTED — n of N pellets ***`.

Write unit tests that check accumulated frequency, histogram and statistics against a known 100-value dataset (hard-code one in the test).

### 8.3 Output

- **Screen:** `ReportViewPanel` with read-only, scrollable monospace text, like the old window.
- **Print:** toolbar "Print" → `PrintDialog` + `PrintPreviewDialog`, A4 portrait, 15 mm margins, auto page breaks, page footer "Page x of y".
- **PDF:** toolbar "Save PDF" and the automatic copy on completion, built with PDFsharp using the same text and pagination.
- Optional "Chart" tab: histogram bar chart (ScottPlot) and strength-per-pellet scatter. These are not in the printed report unless "Include charts in PDF" is ticked.

---

## 9. User interface

Style: clean industrial look, Windows 10, minimum resolution 1366×768, resizable, font Segoe UI 10 pt (Consolas for the report). Large buttons for the touch-friendly operator panel (min 40 px tall).

**MainForm**
- **Menu:** Test (New, Open, Save, Save As, Export CSV, Export PDF, Print, Exit) · View (Live, Report, Alarms, Charts) · Machine (Parameters…, Reset Alarms) · Tools (Settings…, Simulation mode indicator) · Help (PLC setup checklist, About).
- **Toolbar:** New Test · Open · Save · Print · **Start** (green) · **Stop** (red) · Reset Alarms · Close.
- **Tabs:**
  1. **Live Test:** header summary at top. Big live force display (daN), pellet counter "37 / 100", machine status lamps (Ready, Running, Auto, Pump, Alarm). Results grid (No, Strength, Diameter, Deformation) with auto-scroll. ScottPlot force-vs-time live graph (last 10 s, updated ~5×/s). Running mean, min and max.
  2. **Report:** the section 8 report for the current or opened test.
  3. **Alarms:** active alarms + history.
  4. **Charts:** histogram + scatter.
- **Status bar:** PLC connection · machine state · current test file · data folder · clock.
- Closing the app while a test is running → confirmation required.

---

## 10. Non-functional requirements

- App must never crash on a PLC exception: catch, log, show in status bar, reconnect.
- Startup < 3 s. UI stays responsive during polling and report generation.
- All user-visible dates use the Windows regional format. Saved files use ISO 8601.
- Single instance only (named `Mutex`).
- Global exception handler (`Application.ThreadException`, `AppDomain.UnhandledException`) logs and shows a friendly message.
- **Deployment:** `dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true`, so nothing needs to be installed on the lab PC. Provide a `publish.ps1` script and a short `INSTALL.md` (copy the folder, create a desktop shortcut, set the PC IP).

---

## 11. Build order (milestones)

Do these in order. Each one must build, run and pass its tests before moving on.

1. **Skeleton:** create `PelletTester.Core` and `PelletTester.Tests`, add references and NuGet packages. Add the models, `SettingsStore`, Serilog setup and an empty `MainForm` with menu, toolbar, tabs and status bar.
2. **Statistics + report text:** `Statistics.cs` and `ReportTextBuilder.cs` with unit tests. Show a report built from hard-coded sample data in the Report tab.
3. **Simulation:** `IPlcService`, `SimulatedPlcService`, `PlcPoller`, `TestController`. Run a complete simulated 100-pellet test end-to-end with the Live tab working.
4. **Save / open / CSV / PDF / print.**
5. **Real PLC:** `S7PlcService` with S7netplus (`new Plc(CpuType.S71200, ip, 0, 1)`), reconnect logic, heartbeat.
6. **Alarms:** `AlarmManager`, `alarms.json`, Alarm tab, alarm log.
7. **Parameters + Settings screens** with password.
8. **Polish:** crash recovery, single instance, publish script, `INSTALL.md`.

---

## 12. Acceptance checklist

- [ ] In simulation mode, a 100-pellet test runs end-to-end and produces a report whose layout matches section 8.
- [ ] Statistics unit tests pass (frequency, histogram, mean, SD, min, max).
- [ ] With the real PLC at 192.168.0.1: Online status, live force updates, Start/Stop work, all pellets recorded with none missed.
- [ ] Pulling the Ethernet cable shows Offline within 5 s, and reconnects automatically after plugging back in.
- [ ] Alarms appear and clear correctly and are logged to CSV.
- [ ] Report auto-saved (.ccm + PDF) at test completion; prints correctly on A4.
- [ ] Saved tests reopen and show the identical report.
- [ ] Runs on a clean Windows 10 PC from the published folder without installing .NET.

---

## 13. Open items [TO CONFIRM]

1. Exact meaning of Minimum Value / Maximum Value / Delta / Nabla in the old software, and whether they go to the PLC.
2. Final alarm list and bits (section 5.3).
3. Whether out-of-size-range pellets are excluded from statistics.
4. Any extra statistics the lab needs (e.g. % below a specification limit, ISO 4700 fields).
5. Company logo / header text on the printed report.
6. Speed and other machine setpoints required by the final PLC program.
