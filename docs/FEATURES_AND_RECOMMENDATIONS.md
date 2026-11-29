# PelletTester 1.1 — End-user requirements and recommendations

Emirates Steel, DRP 1 Lab — CCS (Cold Crushing Strength) machine, PC software replacing
"Automatic Iron Ore Pellets Compression Tester" (Automatica Tecnologia S.A., version 5.10 IP).

## 1. What was kept from the old software

| Old software | New software |
|---|---|
| Menu **Test**: New Test, Open, Save, Print, Close | Same, plus Export PDF / Excel / CSV and Send to LIMS |
| **New Crushing Pellets Test**: Identification, Sample, Client, Operator, Sample Date, Sample Time, Type, Pellets, Unit (daN / kgf / N) | Same fields; Client and Operator remember earlier entries; the unit converts all strengths in screen, report and Excel |
| Report: TEST DATA, Test Parameters (Minimum, Maximum, Delta, Nabla), Measured Values `301 (10.42 0.38)`, TEST STATISTICS (Number of tested pellets, Size Range, Crushing Strength (mean), Standard Deviation, Test Speed, Minimum / Maximum Value), ACCUMULATED FREQUENCY | Same layout and wording, plus histogram, average diameter / deformation, compressive stress, calibration dates, user |
| Menu **Show**: Crushing Strength, Initial Diameter, Strength Graph, Diameter Graph | Show menu: Report, Strength / Diameter Graphs (4 charts), History and Trends |
| Menu **Diagnostics**: Inputs and Outputs, Calibration, Manual Control, Configuration | Inputs and Outputs (live, read-only), Calibration and Maintenance, **Configuration**, PLC connection test |
| **Configuration > General**: password to access Diagnostics, serial port, Days until New Calibration, Serial Number, Destination Folder, Automatic Saving, Sub-Folders (None / Year / Year and Month / Year, Month and Day) | Same, except: access by user role (Supervisor) instead of one shared password; PLC address instead of serial port |
| **Configuration > Standards**: Fired Pellet and Reduced Pellet, each with Use ISO4700:1996, Minimum / Maximum Value, Time After Peak Detection, Drop After Peak Detection, Min / Max Pellet Diameter, Min / Max Test Speed, Analysis Time After Crush | Same two standards (plus a test-speed set point). The standard of the pellet type chosen in New Test is sent to the PLC at Start. Report "Delta" = Drop After Peak, "Nabla" = Time After Peak, Size Range = pellet diameter limits |
| **Configuration > Calibration**: reference force, smaller / bigger reference diameter, automatic calibrator, unit kgf / daN / N | Same values and unit (the unit also applies to the Standards); the serial calibrator is not used with the PLC |
| **Configuration > Parameters**: strength tare and factor, diameter factors A / B, last calibration dates | Same fields (kept as calibration record, scaling is done in the PLC — to confirm); dates come from Calibration and Maintenance |
| "Calibration date expired. Are you sure you want to continue the test?" | Same question at Start; the answer is written in the audit trail and the report shows "(EXPIRED)" |
| Status bar "Waiting for Command", date, time | Status bar: PLC online/offline, machine state, alarms, maintenance status, user, clock |

## 2. End-user requirements

| # | Requirement | How it is done |
|---|---|---|
| 1 | Graphical presentation with numerical data | **Live Test** tab: live force graph, results grid, running mean / SD / min / max. **Graphs** tab: strength histogram, strength per pellet (with mean), diameter per pellet (with size range), strength vs diameter. Charts can be added to the PDF (Settings). |
| 2 | Trends, charts, historical analysis | **History** tab: trend chart of mean strength ± 1 SD with min / max over time for the filtered tests, summary (mean of means, lowest / highest mean). |
| 3 | LIMS connectivity | Each finished test is sent automatically: **JSON and/or CSV file** to a LIMS import folder (network share) and/or **HTTP POST** of the JSON to a LIMS web service. Files are written atomically; failed posts are queued and re-sent. Instrument ID and method code configurable. *The LIMS team must confirm folder / URL and the field mapping.* |
| 4 | Report export PDF and Excel | PDF (automatic copy after every test + manual export), **Excel .xlsx** (Report, Pellets, Frequency/Histogram sheets), CSV, print with preview. History list also exports to Excel. |
| 5 | Storage, retrieval, search and filter | Tests saved as `.ccm` in `Tests\yyyy\MM`. History tab filters by date range, free text (identification / sample), client, operator, pellet type, include aborted; double-click opens the test. An index file keeps the search fast with thousands of tests. |
| 6 | User access control and audit trail | Login with user accounts and roles: **Operator** (tests, reports), **Supervisor** (+ parameters, calibration / maintenance, audit trail, backup), **Administrator** (+ settings, users, restore). Salted PBKDF2 passwords, forced change at first login, lock after 5 wrong passwords, automatic log-off after inactivity. **Audit trail** of logins, tests, parameter / settings changes (old → new value), exports, prints, alarms reset, calibration, backup, LIMS. Every line is hash-chained: *Verify integrity* detects edited or deleted lines. |
| 7 | Automatic compressive strength from dimensions and load | Crushing strength per pellet in daN / kgf / N, plus **compressive stress σ = 2.8·F / (π·d²)** in MPa (Hiramatsu–Oka, for spheres) from the load and the measured initial diameter — per pellet (grid, Excel, LIMS) and mean (report). *Formula to be confirmed by the lab.* |
| 8 | Calibration and maintenance reminders | Diagnostics > Calibration and Maintenance: force and diameter calibration plus maintenance plan (oil change, cleaning, platen inspection …) by **days and/or number of pellets crushed** (machine pellet counter). Reminder after login, status bar warning, expired-calibration question at Start, history with certificate / work order numbers. |
| 9 | Backup and data recovery | Automatic zip backup every 24 h (configurable, e.g. to a network share), keep last 30, manual "Backup now", "Restore from backup" (restore missing files or overwrite; the audit trail is never overwritten). Running tests are auto-saved after every pellet and recovered after a crash or power failure. |

## 3. Recommended additional features

Standard or useful for modern CCS testers (ISO 4700 / ASTM E382 practice). Not included yet — to be agreed:

1. **Force–displacement curve per pellet** — the PLC records force vs platen travel (e.g. 100 Hz) for every pellet; the software stores and plots the curves, shows the break point and allows re-evaluation. Requires a PLC trace buffer (DB12).
2. **ISO 4700 result block** — mean, SD, % of pellets below 100 daN / 150 daN / 200 daN (configurable), sample size and 95 % confidence interval of the mean, printed as a standard box on the report.
3. **SPC control charts** — X̄ / S charts of the daily mean with control limits and Western Electric rules; alarm when the process drifts.
4. **Specification limits per product / client** — pass / fail verdict on the report (e.g. mean ≥ 250 daN and < 5 % below 100 daN).
5. **Barcode / QR scanner** for sample ID and automatic sample data from the LIMS work list (bidirectional LIMS).
6. **Electronic signature** for review / approval of reports (21 CFR Part 11 style: reviewer name, meaning, time).
7. **Central database (SQL Server)** instead of files when several machines or plants share data; web dashboard for supervisors.
8. **OPC UA** interface so the plant historian / MES can read the results and machine state.
9. **Machine health monitoring** — hydraulic pressure and cycle time trends, counter-based maintenance of valves and pump (data already partly available in DB10).
10. **Guided calibration on the PC** (reference load cell / reference gauges, tare, factor calculation with certificate print-out), as in the old Calibration window; requires PLC support for raw A/D values (already prepared in DB10).
11. **Manual control screen** (step-by-step: feeding, test position, crush, cleaning) with interlocks in the PLC — only if required; safer on the machine HMI.
12. **Automatic e-mail** of the PDF report to the client / supervisor; **multi-language** UI (English / Arabic).
13. **UPS with graceful shutdown** of PC and PLC to avoid data loss during power failures.

## 4. Open points to confirm with the lab

- How the PLC uses the standard values (peak detection with Drop / Time After Peak, analysis time, speed range) and who owns the calibration factors (PLC or PC).
- Compressive-stress formula and unit (Hiramatsu σ = 2.8 F / (π d²) in MPa proposed).
- Size range 10.00–16.00 mm (from the old report) and whether out-of-range pellets are excluded.
- LIMS product, import folder or web-service URL, field mapping, test / method codes.
- Calibration and maintenance intervals; who may record a calibration.
- Backup destination (network share recommended) and retention.
- Users and roles to create.
