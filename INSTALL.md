# PelletTester – Installation on the lab PC

PelletTester is published as a self-contained program: **nothing has to be installed** (no .NET runtime).

## 1. Copy the program

1. On the development PC run `.\publish.ps1` (or take the release folder you were given).
2. Copy the folder `publish\PelletTester` to the lab PC, e.g. to `C:\Program Files\PelletTester`.
   It contains `PelletTester.exe`, `alarms.json` and this file.
3. Right-click `PelletTester.exe` → *Send to* → *Desktop (create shortcut)*.
   Rename the shortcut to "CCM Pellet Tester".

## 2. Network (PC ↔ PLC)

| Device | IP address | Subnet mask |
|---|---|---|
| PLC S7-1200 (CPU 1214C) | 192.168.0.1 | 255.255.255.0 |
| Lab PC (Ethernet port to PLC) | 192.168.0.10 | 255.255.255.0 |

Windows: *Settings → Network & Internet → Ethernet → (adapter) → IP settings → Edit → Manual → IPv4*.
No gateway is needed. Check with `ping 192.168.0.1`.

The PLC must allow PUT/GET access and DB10 / DB11 must be **non-optimized** — see
*Help → PLC setup checklist* in the program.

## 3. First start

1. Start PelletTester. The program creates:
   - `%ProgramData%\PelletTester\settings.json` – settings
   - `%ProgramData%\PelletTester\alarms.json` – alarm texts (editable, restart the program after editing)
   - Data folder `D:\CCM_Data` (or `C:\CCM_Data` if there is no D: drive) with `Tests`, `Reports`, `Alarms`, `Logs`
   - `%ProgramData%\PelletTester\users.json` and `maintenance.json` – user accounts and calibration / maintenance plan
2. There is no login: the program opens directly (as the administrator account). User accounts in *Tools → Users*
   are kept for the audit trail. Diagnostics → Inputs and Outputs asks for the diagnostics password (default `ccm1234`).
3. *Tools → Settings…* (Administrator):
   - PLC IP / rack 0 / slot 1
   - data folder, header line for the report, auto print, charts in PDF
   - *New Test → PLC*: Number of pellets address (%MW122) and start pulse address (%M4.2) / length.
   - LIMS import folder / URL, backup folder (a network share is recommended), auto log-off.
4. *Diagnostics → Calibration and Maintenance*: enter the last calibration dates (otherwise Start warns
   "Calibration date expired").
5. *Machine → Parameters…* to check Minimum / Maximum / Delta / Nabla / speed and the report settings.
6. The status bar must show a green **PLC Online 192.168.0.1**.

If several Windows users operate the PC, give the *Users* group *Modify* rights on
`%ProgramData%\PelletTester` and on the data folder.

## 4. Daily use

1. **New Test** → enter Identification, Sample, Client, Operator, number of pellets.
2. **START** (enabled when the PLC is online, the machine is ready and no fault alarm is active).
3. When all pellets are done the report is shown, saved as `.ccm` in `Tests\yyyy\MM` and as PDF in `Reports\yyyy\MM`
   (and printed when *Auto print* is ticked).
4. **STOP** aborts the test; the pellets tested so far are kept and the report is marked *ABORTED*.

## 5. Troubleshooting

| Problem | Check |
|---|---|
| "PLC Offline" | Cable, PC IP address, `ping 192.168.0.1`, PUT/GET enabled in the PLC |
| Online but values are wrong / errors in the log | DB10 / DB11 "Optimized block access" must be **off** |
| Start button stays grey | Hover over it: the tooltip tells why (machine not ready, fault alarm, …) |
| Program crashed during a test | Restart it – it offers to recover the pellets collected so far |

Log files: `{DataFolder}\Logs\app-yyyyMMdd.log` (kept 30 days). Alarm log: `{DataFolder}\Alarms\alarms_yyyy-MM-dd.csv`.
