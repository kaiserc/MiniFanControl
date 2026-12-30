---
name: Unsupported Hardware / Profile Request
about: Request support for a new AMD Ryzen Mini PC or submit an EC register dump
title: '[Hardware]: Support for <Manufacturer> <Model> (<CPU>)'
labels: ['hardware-support', 'enhancement']
assignees: ''
---

### System Information
- **Manufacturer**: (e.g. GMKtec, Minisforum, Beelink, Chatreey, GenMachine)
- **Model Name / Number**: (e.g. NucBox K12, K8 Plus, AN2P, EVO-X3, TS-12C)
- **Processor (CPU / APU)**: (e.g. AMD Ryzen 7 8845HS, Ryzen AI 9 HX 370, Ryzen 5 5625U)
- **Integrated GPU**: (e.g. Radeon 780M, Radeon 890M)
- **Number of Physical Fans**: [ ] 1 Fan  [ ] 2 Fans (Dual Fan)  [ ] 3+ Fans (NAS / MoDT)
- **Operating System**: Windows 10 / 11 64-bit (Build number)
- **HWiNFO64 / BIOS Clues**:
  - Does **HWiNFO64** show any Fan RPM reading under load? [ ] Yes  [ ] No  [ ] Haven't checked
  - Does your **BIOS** have a `Hardware Monitor` / `SmartFan` menu? [ ] Yes  [ ] No  [ ] Haven't checked

### Embedded Controller (EC) Register Dump
Run **Tools & Drivers ▾ → Export Hardware & EC Probe Report...** in MiniFanControl (or run `.\minifan-helper.exe dump` in an Administrator PowerShell) and paste the output below:

```powershell
.\minifan-helper.exe dump
```

<details>
<summary>Click to expand EC Register Dump output</summary>

```
<!-- Paste output of 'minifan-helper.exe dump' here -->
```

</details>

### Idle → Load EC Differential Scan *(Important if `superIoChipId` is `none`)*
If no standard Super I/O chip (`IT86xx`/`NCT6xxx`) was detected, an **Idle → Load** snapshot comparison is required to see whether the Embedded Controller exposes live thermal/fan registers over ACPI `0x62/0x66`:
- Open **Tools & Drivers ▾ → EC Differential Scanner** in MiniFanControl, **or** run `.\minifan-helper.exe diff-scan` in an Administrator PowerShell.
- Capture **Idle** (~35–45 °C), run a CPU stress load until **≥ 75 °C** with the fan audibly spinning fast, then capture **Load** and paste the report below.

```powershell
.\minifan-helper.exe diff-scan
```

<details>
<summary>Click to expand EC Differential Scan output</summary>

```
<!-- Paste output of 'minifan-helper.exe diff-scan' (or GUI EC Differential Scanner) here -->
```

</details>

### Additional Details
Any additional context (BIOS version, fan behavior under load, or PCB silkscreen / EC chip marking if you have opened the chassis).
