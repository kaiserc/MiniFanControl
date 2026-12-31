# Release Notes: MiniFanControl v1.9.6 (Estimated TDC/EDC Provenance, 717-Key Safety Tray & Banner Localization, Widened CI Audit, EC Drop-Storm Backoff & Pop-Out Discoverability)

**MiniFanControl v1.9.6** closes every remaining engineering and telemetry-provenance finding from the post-v1.9.5 multi-model reviews: clearly marks Ohm's-law modeled **`TDC` / `EDC` currents as `[Est]` / `~`** across the `POWER` tile, hover tooltip, and `Live Sensors` table; localizes all **minimized safety tray notifications** and 20 `string.Format(...)` safety banners/status lines across all **6 language packs (`717/717` keys, 100.0% parity)** while widening the CI localization audit to scan tray alerts and formatted text assignments; adds **tug-of-war backoff** to ACPI EC manual-drop self-healing so firmware thermal-protection policies are never fought indefinitely; and adds localized **`Pop Out` hover tooltips** + refreshed `What's New` copy highlighting minimized live pop-outs and Strix Point telemetry improvements — verified by **233/233 automated self-tests** with **0 warnings** across `.NET 4.8`, `.NET 10.0-windows`, and standalone C# 5 `csc.exe`.

## 🔍 Unmistakable Telemetry Provenance (`TDC` / `EDC`)
- **Measured vs. Modeled `TDC`/`EDC` Distinction (`Hardware/AmdSmuSiliconSensor.cs`, `Core/FanStatus.cs`, `Hardware/HardwareBackend.cs`, `Ui/DashboardTelemetryPresenter.cs`, `Ui/LiveSensorsRowBuilder.cs`, Test #233)**:
  - Tracks `AmdSmuTelemetry.IsCurrentEstimated` / `FanStatus.IsVrmCurrentEstimated` (`false` for direct AMD SMU PM Table and ADL2 current telemetry; `true` when falling back to the Ohm's-law SVI3 `I = P / V` model).
  - Visually distinguishes modeled currents with **`TDC ~47A • EDC ~80.8A [Est]`** on the `POWER` tile, **`~47.0 A / ~80.8 A [Est]`** in the power tooltip, and **`CPU TDC Current (Est)` / `CPU EDC Current (Est)`** with a `~` value prefix in `Live Sensors`, while keeping hardware-measured currents clean and untagged.

## 🌐 717-Key Safety Alert & Banner Localization + Widened CI Audit
- **Localized Minimized Safety Tray Alerts & Formatted Banners (`Ui/MainForm*.cs`, `Ui/EcDifferentialScannerForm.cs`, `lang/*.json`)**:
  - Routed every minimized safety tray notification (`tripwire`, `safety_alert`, `failsafe`, `calibration`, and default `ShowBalloonTip` title) plus 20 newly audited `string.Format(...)` safety banners (thermal throttling, watchdog restart, anti-cheat safe pause, hardware write rejections, EC scanner summaries, and status confirmations) through `Loc.T` / `Loc.F`.
  - Synced `lang/template.json` and all **6 shipped language packs (`de`, `es`, `fr`, `ja`, `ko`, `zh`)** to **717/717 keys (100.0% key & format-placeholder parity)**.
- **Stricter CI Localization Gate (`scripts/audit-loc-strings.ps1`)**:
  - Extended `scripts/audit-loc-strings.ps1` to scan `NotifySafetyTrayAlertIfMinimized(...)` (single- and multi-line), `ShowBalloonTip(...)`, `BalloonTipTitle`/`BalloonTipText`, and `.Text = string.Format("...", ...)` sinks — reporting **0 missing keys and 0 remaining candidate literals**.

## 🛡️ EC Manual-Drop Tug-of-War Backoff & Pop-Out Discoverability
- **ACPI EC Drop-Storm Backoff (`Core/SafetyPolicy.cs`, `Core/FanControllerService.cs`, Test #233)**:
  - Sporadic EC manual-bit drops continue to self-heal immediately on the very next tick, while boards whose EC firmware repeatedly force-clears manual bit 7 back off cleanly for **`30 s`** after **`5` consecutive re-asserts** (`SafetyPolicy.EcManualDropMaxConsecutiveReasserts` / `EcManualDropBackoffCooldown`), logging the backoff via `WatchdogSupervisor` while keeping the `≥ 90 °C` emergency tripwire unconditionally active.
- **`Pop Out` Hover Tooltips & `What's New` Refresh (`Ui/LiveSensorsTableControl.cs`, `Ui/LiveTelemetryCanvas.cs`, `Ui/LivePerformanceCanvas.cs`, `Ui/MainForm.MenusAndTray.cs`, `Ui/DashboardSessionPresenter.cs`, Test #233)**:
  - Added localized hover tooltips to the `Pop Out` / `Dock` button and chart pills across **Live Sensors**, **Live Trend**, **Live Performance**, and `Tools & Drivers`, making it obvious that detached windows stay live even when the main window is minimized or in the system tray, and refreshed `What's New` with minimized pop-outs, bracketed boost clocks, and Strix Point RAPL reconciliation.

---

# Release Notes: MiniFanControl v1.9.5 (Strix Point Telemetry & EC Drift Reliability, Live Pop-Outs When Minimized, 4K High-DPI Clamping, Read-Only PawnIO SMN Tctl Priority & 681-Key CI-Gated Localization)

**MiniFanControl v1.9.5** delivers major real-hardware telemetry, fan-control reliability, and High-DPI polish across both **AMD Ryzen AI 300 (Strix Point) Mini PCs** and **AM4/AM5 desktops**: adds **bracketed `MPERF1 -> APERF -> MPERF2` clock sampling** eliminating Core 0 preemption spikes (`5.7–7.5 GHz`), reconciles Strix Point's low `2–5 W` `ADL_PMLOG_CPU_POWER` against live **AMD RAPL** so `TDC`/`EDC` and the `POWER` tile remain accurate under load, hardens **ACPI EC readback & manual-mode drift self-healing** against mid-load `BIOS Auto` flickers, keeps **detached pop-out windows live when minimized**, isolates desktop CPU `TDC`/`EDC` from dGPU currents and gives **Live Trend desktop power (`> 100 W`)** its own vertical scale, fixes **4K/1440p High-DPI `WorkingArea` taskbar clipping** and **`NCT6687D-R` back-to-back handshake races**, prioritizes **read-only PawnIO SMN `Tctl/Tdie`** on unverified AMD systems (fixing Issue #14 Ryzen 5 5625U ~8 °C under-reads), standardizes DDR transfer rates to **`MT/s`**, and reaches **681/681 keys (100.0%)** across all 6 shipped language packs with CI-enforced zero-literal and `IDE0005` gates — verified by **232/232 automated self-tests** with **0 warnings** across `.NET 4.8`, `.NET 10.0-windows`, and standalone C# 5 `csc.exe`.

## 🛡️ Strix Point Telemetry Accuracy & ACPI EC Fan-Control Reliability
- **Bracketed `MPERF1 -> APERF -> MPERF2` Per-Core Boost Clock Guard (`Hardware/CpuCoreSensor.cs`, Test #232)**:
  - Wraps each PawnIO read-only MSR pair in a tight `MPERF1 -> APERF -> MPERF2` bracket (midpoint `mperf`, ~150 µs max span scaled by nominal P0, 1 retry) and enforces `dMperf >= 50,000` cycles, `dMperf > 20 × totalBracket`, 64-bit counter-reset guards, and a `6500 MHz` ceiling.
  - Eliminates spurious `5718–7494 MHz` Core 0 / Peak Core Boost Clock spikes triggered by OS/DPC preemption between IOCTLs during `100 ms (Extreme • 10 Hz)` polling.
- **Strix Point APU Power & `TDC`/`EDC` Reconciliation (`Hardware/HardwareBackend.cs`, `Core/FanStatus.cs`, `Ui/DashboardTelemetryPresenter.cs`, Test #232)**:
  - On Ryzen AI 300 / Strix Point APUs where `ADL_PMLOG_CPU_POWER` reports `2–5 W` during a `75 W` all-core load, `ResolveSmuInputsForPlatform()` now prefers live AMD RAPL (`CpuPackagePowerWatts`) and ignores implausibly tiny `cpuPwr` (`< 1/3` of `apuPower`) so SVI3 `TDC`/`EDC` track real load (~`47 A / 81 A`) instead of collapsing to `3.1 A / 5.3 A`.
  - Adds `FanStatus.HasCoherentApuRailPowerBreakdown` so the `POWER` tile and hover tooltip display **`Pkg 75W (RAPL) • GFX 4W`** when ADL per-rail telemetry is incoherent, while preserving `CPU / GFX / SoC` on APUs with coherent ADL rails.
- **ACPI EC `0xFF` Readback Filter & Manual-Mode Drift Self-Healing (`Hardware/HardwareBackend.cs`, `Core/FanControllerService.cs`, Test #232)**:
  - Filters transient `0xFF` ACPI Port I/O (`0x62/0x66`) timeouts under 100% CPU load via `ResolveValidEcControlByte()` / `ResolveValidEcModeByte()`, updates `_cachedF1Ctrl` / `_cachedF2Ctrl` immediately on verified writes, and extends `FanControllerService` drift self-healing (`apuEcManualDropped` / `sysEcManualDropped`) to ACPI EC profiles so any EC firmware drop of manual bit 7 immediately re-asserts active curve duty without mid-load `BIOS Auto` flickers.

## 🖥️ Desktop Pop-Outs, High-DPI 4K Clamping, `NCT6687D-R` & Read-Only SMN `Tctl`
- **Live Pop-Outs When Minimized, Desktop CPU `TDC`/`EDC` Isolation & Live Trend Desktop Power Scaling (`Ui/MainForm.PopOuts.cs`, `Ui/MainForm.TelemetryTick.cs`, `Ui/LiveTelemetryCanvas.cs`, `Hardware/HardwareBackend.cs`, Test #231)**:
  - Detached `Live Trend`, `Live Performance`, and `Live Sensors` pop-out windows (plus minimized thermal tripwire tray alerts) now remain live while `MainForm` is minimized or hidden to the system tray, while pausing any individually minimized pop-out.
  - Isolates discrete-GPU `ADL2` GFX/SoC currents, GPU voltage, and board power from `AmdSmuSiliconSensor.Sample()` so desktop CPU `TDC`/`EDC` reflects CPU RAPL + `Vcore` rather than leaking ~178 A dGPU current.
  - Gives `LiveTelemetryCanvas` `PowerHistory` an independent vertical range (`ResolvePowerPlotRange`), ending flat-top clipping on 230–600 W+ desktops while keeping 1:1 `0..100 W` scaling on Mini PCs.
- **High-DPI 4K `WorkingArea` Clamping, `NCT6687D-R` Back-to-Back Handshake Guard & Nuvoton CPU Fan Tooltip (`Ui/DpiScaler.cs`, `Hardware/HardwareBackend.Nuvoton.cs`, `Hardware/HardwareBackend.cs`, `Core/FanStatus.cs`, Test #230)**:
  - Converts physical monitor `WorkingArea` into 96-DPI logical coordinates before clamping initial window height and clamps live post-DPI windows in `ApplyStateDpi()`, preventing `Options` and footer buttons from clipping behind the taskbar at 4K `175%/200%` and 1440p `125%/150%`.
  - Rejects closing-transaction `CFG_PHASE | CFG_CHECK_DONE` / `CFG_DONE` states during back-to-back `NCT6687D-R` fan-configuration commits, adds brief post-commit settling + `200 ms` Nuvoton `AcquireEc` lock waits, and updates `FormatApuFanTooltip()` to report `Super I/O Channel 1` on Nuvoton boards.
- **Read-Only PawnIO SMN `Tctl/Tdie` Priority (Issue #14) & `MT/s` Standardization (`Hardware/HardwareBackend*.cs`, `Telemetry/CapFrameXOverlayForm.*.cs`, Tests #227, #229)**:
  - Prioritizes strictly read-only PawnIO `AMDFamily17` SMN `0x00059800` (`Tctl/Tdie`) over filtered `ADL_PMLOG_TEMPERATURE_CPU` on read-only/unverified AMD profiles (fixing Issue #14 Ryzen 5 5625U ~8 °C under-reads with zero raw PCI/ECAM fallback) and documents Issue #14 `Chatreey AN2P / GenMachine D1-V21` (`ENE KB9028Q C`) 0/256 EC diff confirmation.
  - Standardizes DDR transfer-rate units to **`MT/s`** across the RAM tile, OSD overlay, hover-HUD, and Live Trend hover tooltip.

## 🌐 681-Key Full Localization & CI Quality Gates
- **Full `SuperIoHeaderWizardDialog` & Menu Localization (`681/681` Keys, 100.0% Parity Across `de`, `es`, `fr`, `ja`, `ko`, `zh`)**:
  - Localized all remaining wizard, extra-fan menu, and UI constructor strings across all 6 shipped language packs, wired `scripts/audit-loc-strings.ps1 -CheckOrphanKeys -CheckRemainingLiterals` and `IDE0005` checks into `.github/workflows/ci.yml`, added a Verification Status Legend in `README.md`, and documented OCuLink eGPU telemetry & ADLX/NVML dGPU fan curve plans in `ROADMAP.md`.

---

# Release Notes: MiniFanControl v1.9.4 (SMBIOS Configured vs. Rated RAM Provenance, 649-Key 100% UI Localization, Expanded Tier 2 Super I/O & NEO-X1 Pro AIO Pump Guard, 157-Model / 39-Brand Forensics & Code Hygiene)

**MiniFanControl v1.9.4** closes the remaining post-v1.9.3 code-review and localization findings, preserves exact **SMBIOS Type 17 Configured vs. Rated DRAM speed provenance** across every telemetry and OSD surface, expands **`MotherboardSuperIoCatalog`** with newly confirmed Tier 2 advisory layouts (including a **`GMKtec NEO-X1 Pro` Ch2 AIO pump protection hint** and **AOOSTAR `WTR MAX`**, **Beelink `ME Pro AI 470`**, **Minisforum `MS-S1 Max` / `N5 Max` / `BD895i SE` / `AtomMan G7 PT`**, and **System76 `Thelio Prime`**), reaches **649/649 keys (100.0%)** across all 6 shipped language packs with zero remaining hardcoded UI literals, expands our evidence-disciplined hardware forensics log to **157 AMD Ryzen models across 39 brands**, and cleans up **194 unused `using` directives** alongside a repo-root `.editorconfig` — verified by **228/228 automated self-tests** with **0 warnings** across `.NET 4.8`, `.NET 10.0-windows`, and standalone C# 5 `csc.exe`.

## 🖥️ Telemetry Accuracy & Tier 2 Hardware Safety
- **SMBIOS Type 17 Configured vs. Rated RAM Speed Provenance (`Hardware/Ddr5SpdSensor.cs`, `Core/FanStatus.cs`, `Ui/DashboardTelemetryPresenter.cs`, `Ui/LiveSensorsRowBuilder.cs`, `Telemetry/CapFrameXOverlayForm.*.cs`, Test #227)**:
  - Preserves whether the SMBIOS Type 17 DRAM speed came from `Configured Memory Speed` (`offset 0x20`, actual operating MT/s) or fell back to rated module capability (`offset 0x15`, `IsSystemRamSpeedRatedOnly = true`).
  - Explicitly labels rated-only fallbacks as **`(Rated)` / `Rated Max`** across the RAM dashboard tile, hover tooltip, Live Sensors table, and both in-game OSD / hover-HUD surfaces so rated capability is never silently presented as current operating speed.
- **Expanded Tier 2 Super I/O Advisory Catalog & `GMKtec NEO-X1 Pro` AIO Pump Guard (`Core/MotherboardSuperIoCatalog.cs`, Test #228)**:
  - Added `GmktecNeoX1Aio` (`GMK_NEO-X1_V01-P`) flagging **Ch2 (`FAN 2 (AIO PUMP)`)** with `IsVendorAdvisoryPump = true` inside `SuperIoHeaderWizardDialog` (and fixed `"X1 PRO"` precedence so `GMKtec NEO-X1 Pro` and `EVO-X1 Pro` never collide with Minisforum `AI X1 Pro`).
  - Added advisory `IT8613E` / `Nuvoton` header & thermal-target layouts for **AOOSTAR / TianBei `WTR MAX` (`HCAR7000-NR V0.2`) & `WTR Pro` (`AR5000-MI2`)**, **Beelink `ME Pro AI 470`** 4-bay NAS & `SER5`/`EQR6`, **Minisforum `BD895i SE` / `895D7` / `MS-S1 Max` / `N5 Max` / `AtomMan G7 PT` / `G1 Pro`**, **HC Tech / ACEMAGIC `F5A`**, **AOOSTAR `GODZ` & `MACO`**, **SOAYAN `EXR1`**, **ALLIWAVA `U58`**, and **System76 `Thelio Prime`** (`ASRock B850I Lightning WiFi`).

## 🌐 649-Key Full UI Localization & 157-Model / 39-Brand Forensics Matrix
- **Complete UI Literal Extraction (`649/649` Keys, 100.0% Parity Across `de`, `es`, `fr`, `ja`, `ko`, `zh`)**:
  - Extracted **141 remaining UI literals** (dialog titles, status bar confirmations, safety/settings banners, calibration notices, and EC Scanner dialogs) across `Ui/` and `Telemetry/` through `Loc.T` / `Loc.F` (`0` remaining hardcoded literals), verified with both 100% key coverage and `{0}`/`{1}` format-placeholder parity via `minifan-helper.exe validate-lang`.
- **157-Model / 39-Brand Inspected Hardware Log (`docs/INSPECTED_HARDWARE_LOG.md`, `HARDWARE_VALIDATION.md`)**:
  - Added **41 newly inspected AMD Ryzen Mini PCs, MoDT boards, SFF workstations, and NAS systems** across `@EVOTech1`, `@TeamPandory`, `@ETAPRIME`, `@LonSeidman`, `@Level1Techs`, and `@Britec09` — including live HWiNFO64 `ITE IT8613E` confirmation on **AOOSTAR `WTR MAX`** (`CPU`/`Fan4`/`Fan5`), AMI `Pc Health Status` confirmation on **Beelink `ME Pro AI 470`**, AMI `Hardware Monitor` confirmation on **Minisforum `MS-S1 Max` & `N5 Max`**, exposed 64-pin `SIO1` on `HCAR5000-MI V0.3` (**ACEMAGIC `AM06 PRO` / AOOSTAR `GOD57`**), and non-`IT8613E` verification on **GMKtec `NucBox M6 Ultra` (7640HS)**.
- **Codebase Hygiene & IDE Guardrails (`.editorconfig`, `.gitignore`)**:
  - Removed **194 unused `using` directives** across 40+ C# files (`0 IDE0005` warnings across `net48`, `net10.0-windows`, and `Tests`), added a repo-root `.editorconfig` aligning IDEs with the flat `namespace MiniFanControl` layout and C# 5 compatibility for `build-windows.bat`, and ignored `*.csproj.user`.

---

# Release Notes: MiniFanControl v1.9.3 (Nuvoton NCT6687D-R eSIO 1-RPM & Multi-Sensor Fix, Zero-WMI SMBIOS DDR5 Speed & FCLK Isolation, Desktop Polish & 116-Model / 33-Brand Hardware Forensics)

**MiniFanControl v1.9.3** resolves a major hardware protocol bug on **Nuvoton `NCT6687D` / `NCT6687D-R`** desktop motherboards (restoring independent `CHASSIS`, `VRM MOS`, and `PCH` temperatures, true 1-RPM fan tachometers instead of `257`-RPM stair-steps, and true 12-bit ATX/Vcore voltage rail precision — live-verified on **MSI MAG X870E TOMAHAWK WIFI + Ryzen 7 9800X3D + Radeon RX 9070**), isolates desktop **`RAM (DDR5)` Speed & Ryzen `FCLK`** from discrete-GPU VRAM clocks via zero-WMI **SMBIOS Type 17**, fixes desktop Auto-Tune curve naming and APU-only ATX chassis thresholds, adds a **translation format-placeholder parity gate** across all 6 language packs, tightens Live Trend `Auto-Zoom` legend pills with channel-numbered `Sys 2`/`Sys 4` labels, and expands the hardware catalog & teardown validation matrix to **116 inspected models across 33 brands** — verified by **227/227 automated self-tests** with **0 warnings** across `.NET 4.8`, `.NET 10.0-windows`, and standalone C# 5 `csc.exe`.

## 🖥️ Live-Verified Desktop Hardware & Telemetry Fixes
- **Nuvoton `NCT6687D` / `NCT6687D-R` eSIO Page-Latching Fix (`Hardware/HardwareBackend.Nuvoton.cs`, Test #227)**:
  - Updated `ReadNuvotonEsioPortWord()` and `ReadNuvotonTemperatures()` to perform a full `PagePort` release (`0xFF`) and re-select cycle per byte read instead of holding `PagePort` open across multiple `idxPort` reads.
  - Fixes three live hardware telemetry issues simultaneously on MSI AM5/AM4 `NCT6687D`/`NCT6687D-R` boards: independent **`CHASSIS` (`0x102`) / `VRM MOS` (`0x104`) / `PCH` (`0x106`) / `CPU Socket` (`0x108`)** temperatures (no longer mirroring `CPU`), true **1-RPM tachometer resolution** (eliminating `257`-RPM / `0x0101` multiples), and true **12-bit ATX `+12V` / `+5V` / `+3.3V` / `Vcore`** ADC rail precision.
- **Zero-WMI SMBIOS Type 17 DDR5 Speed & FCLK Isolation (`Hardware/Ddr5SpdSensor.cs`, `Core/FanStatus.cs`, `Hardware/HardwareBackend.cs`, `Ui/LiveTelemetryCanvas.cs`, Test #227)**:
  - Reads system DRAM `Configured Memory Speed` (SMBIOS Type 17 offset `0x20`, fallback rated `Speed` `0x15`) directly via `GetSystemFirmwareTable('RSMB', 0)` with zero WMI overhead.
  - Prevents discrete-GPU `ADL_PMLOG_CLK_MEMCLK` dynamic GDDR VRAM clocks from leaking into the `RAM (DDR5)` tile, tooltip, Live Trend HUD, or Ryzen `FCLK` model while preserving APU fallback behavior.
- **Desktop Auto-Tune Naming, APU-Only ATX Chassis Thresholds & Compact Live Trend Pills (`Curves/CurvePoint.cs`, `Ui/MainForm.CurvesAndModes.cs`, `Ui/LiveSensorsRowBuilder.cs`, `Ui/LiveTelemetryCanvas.cs`, Tests #226–#227)**:
  - Desktop Auto-Tune curves now label as **`Desktop`** (`✨ Auto-Tuned (Silent/Balanced/Perf Desktop • Min X%)`) rather than leaking Mini PC `35W`/`48W`/`120W` TDP tags.
  - Switches `LiveSensorsRowBuilder` desktop chassis thresholds (`70°C / 80°C`) to explicit `IsDesktopPlatform` classification so APU-only AM4/AM5 ATX desktops are handled identically to dGPU desktops while compact Mini PCs & NAS retain `45°C / 55°C`.
  - Shortens numbered desktop fan headers cleanly in Live Trend legend pills (`SYS FAN 2 → Sys 2`, `SYS FAN 4 → Sys 4`, `CHA_FAN1 → Cha 1`) and tightens pill spacing so all 10 desktop series fit cleanly on Row 1 even with **`Auto-Zoom`** active.

## 🛡️ Localization Quality Gate, Unlock Safety & 116-Model / 33-Brand Hardware Matrix
- **Format-Placeholder Parity Gate & `1..11` Unlock Channel Cap (`Core/Localization.cs`, `Core/HardwareUnlockStore.cs`, Test #226)**:
  - `minifan-helper.exe validate-lang` now validates `{0}`, `{1}`, etc. format placeholders across all 6 shipped language packs (`de`, `es`, `fr`, `ja`, `ko`, `zh`), failing CI on dropped, extra, or malformed placeholders.
  - Caps parsed Super I/O unlock channels strictly to `1..11` (rejecting invalid `12..16` tokens fail-closed while preserving all 11 `NCT6687D-R` headers).
- **Expanded Catalog, Tier 3 Profiles & 116-Model / 33-Brand Forensics Log (`Core/MotherboardSuperIoCatalog.cs`, `profiles/sixunited-axb35-strix-halo.json`, `docs/INSPECTED_HARDWARE_LOG.md`, `HARDWARE_VALIDATION.md`)**:
  - Added advisory `MotherboardSuperIoCatalog` coverage for **Topton / CWWK N17** NAS, **Minisforum `BD795M` (`F1FXM`) / `AI X1` / `MS-A1/A2`**, **BOSGAME**, and **MagicNuc**, and expanded `profiles/sixunited-axb35-strix-halo.json` to match **Morefine H1** and **PELADN YO1**.
  - Completed 100% of `@Robtech` / `mini-bench.com` AMD Ryzen Mini PC teardown inspections (`58/58`), cataloging **116 models across 33 brands** with strictly observed PCB silkscreens, 2-wire vs. 4-wire fan layouts, Super I/O / EC ICs, and BIOS fan menus, alongside an improved GitHub hardware report template and updated CI release action (`softprops/action-gh-release` `3.1.1`).

---

# Release Notes: MiniFanControl v1.9.2 (First-Class Korean & 508-Key Full 6-Pack Localization, Sixunited Tier 3 EC Profile Family, Beelink/GMKtec/Minisforum MoDT Catalog & ATX Chassis Thresholds)

**MiniFanControl v1.9.2** adds **first-class Korean (`한국어`)** and expands all **6 shipped translation packs (`ko`, `zh`, `de`, `es`, `fr`, `ja`)** to **508/508 keys (100.0%)** covering the main window, entire `Tools & Drivers` menu & tooltips, System Tray, all telemetry box tooltip explanations, OSD Studio, Setup Assistant, Calibration, Header Wizard, Kernel Driver, MQTT, and New Mode dialogs; ships **4 read-only Sixunited Tier 3 EC community profiles** (`AXB35-02`, `ARB19D-03`, `ARB37`, `AKB52-02`) with `boundBaseBoardContains` / `boundBiosVersionPrefix` matching; adds **Beelink, GMKtec & Minisforum MoDT `IT8613E`** advisory layouts to `MotherboardSuperIoCatalog`; and raises ATX desktop `CHASSIS` color thresholds to **`70°C / 80°C`** — verified by **225/225 automated self-tests** with **0 warnings** across `.NET 4.8`, `.NET 10.0-windows`, and standalone C# 5 `csc.exe`.

## 🌐 First-Class Korean (`한국어`) & 508-Key Full UI Localization
- **Native Korean Support (`AppLanguage.Korean` + `lang/ko.json`, Tests #224–#225)**:
  - Automatically detects Windows Korean locale (`"ko"`) and adds **`한국어 (Korean)`** to the Language selector, backed by both `lang/ko.json` and built-in offline Korean fallback strings in `Core/Localization.cs`.
- **Deep 6-Language Coverage (`508/508` Keys, 100.0% Validated Across `de`, `es`, `fr`, `ja`, `ko`, `zh`)**:
  - Localizes the full **Main Window** (section headers, top bar, mode buttons, curve/target/options controls), the entire **`Tools & Drivers` menu and hover tooltips**, the **System Tray** right-click menu, **all live & fallback telemetry box tooltip explanations** (CPU, iGPU/GPU, Power, RAM, NVMe, Chassis, FPS, APU/Sys/Extra Fans), **OSD Studio**, **First-Time Setup Assistant**, **Real-Time Fan Calibration**, **Super I/O Header Wizard**, **Kernel Driver**, **MQTT Settings**, and **New Mode** dialogs — refreshing live when switching languages.

## 🧩 Sixunited Tier 3 EC Profiles, Mini PC / MoDT Super I/O Catalog & 7-Brand Controller Matrix
- **4 Shipped Tier 3 Read-Only Sixunited EC Profiles (`profiles/`, Tests #223, #225)**:
  - Added read-only community profiles (`isReadOnly: true`, `isVerified: false`, zero blind writes until explicitly SHA-256 + DMI unlocked locally): **Sixunited `AXB35-02` Strix Halo** (`GMKtec EVO-X2` / `BOSGAME M5` / `FEVM FA-EX9`), **`ARB19D-03`** (`BOSGAME M4` / `M4 Neo`), **`ARB37`** (`BOSGAME M1` / `M2`), and **`AKB52-02`** (`BOSGAME VTA-439`).
  - Added fail-closed `boundBaseBoardContains` (≥4-char token) and `boundBiosVersionPrefix` matching (for blank-`BaseBoard` CYX/GEEKOM boards) plus BIOS fallback titles in 1-click GitHub hardware profile submissions.
- **Mini PC & MoDT `IT8613E` Advisory Catalog (`MotherboardSuperIoCatalog`, Test #225)**:
  - Added advisory header silkscreen names and thermal targets for **Beelink SER6–SER10 / GTR7–GTR9** (`CPU FAN` + `SYS / SSD FAN`), **GMKtec NucBox `K6`/`K8 Plus`/`M6`/`M7`** (`APU FAN` + `SYS FAN (RAM/NVMe)`), and **Minisforum MoDT `BD770i`/`BD790i`/`BD795i SE`/`BD795M`** (`CPU_FAN`, `SYS_FAN1`, `SSD_FAN → NvmeMax`), alongside a 7-brand teardown controller table in `HARDWARE_VALIDATION.md`.

## 🖥️ ATX Desktop `CHASSIS` Threshold Polish
- **Realistic ATX / X870E Board Thermal Colors (Test #217)**:
  - Raised desktop `CHASSIS` / Board Ambient color thresholds from `55°C / 65°C` to **`70°C` (warm/orange) / `80°C` (hot/red)** across both the main `CHASSIS` tile (`DashboardTelemetryPresenter`) and the HWiNFO64-style `Sensors` tab (`LiveSensorsRowBuilder`), eliminating false orange warnings on healthy 55–65°C AM5/X870E chipsets while keeping compact Mini PCs at `45°C / 55°C`.

---

# Release Notes: MiniFanControl v1.9.1 (Interactive Super I/O Header & AIO Pump Protection Wizard, AMD AM4 & AM5 SMBIOS Board Catalog, Low-Floor Slew Fix, Zero-Alloc UI Presenter Architecture & Feature Discoverability)

**MiniFanControl v1.9.1** directly addresses every high- and medium-priority engineering finding from our post-v1.9.0 reviews, adds an **interactive Super I/O Header & AIO Pump Protection Wizard** backed by an **AMD AM4 & AM5 SMBIOS motherboard catalog** (MSI, ASUS, ASRock & Gigabyte including Gigabyte desktop ITE boards), completes the **UI Presenter & Sensors Row-Builder architecture decomposition with a zero-allocation tick pass**, adds one-time **`What's New`** / **`● Sensors ★`** discoverability, and tightens documentation positioning strictly to **AMD Ryzen Mini PCs, Multi-Fan NAS & AMD AM4/AM5 Desktop PCs** — verified by **222/222 automated self-tests** with **0 warnings** across `.NET 4.8`, `.NET 10.0-windows`, and standalone C# 5 `csc.exe`.

## 🛡️ Safety Hardening & User-Confirmable AIO Pump Protection
- **Unified `5%–13%` Calibrated Floor Handling in Slew-Rate Limiting & JSON Curve Import (Test #216)**:
  - Fixed `FanControllerService.ApplySlewRateLimit()`, `SafetyPolicy.MinCalibratedSpinFloorPct`, and `FanCurveCanvas` Soft-Max clamping rejecting calibrated floors below `14%` (now unified on `FanCurveProfile.MIN_CALIBRATED_FLOOR_PCT = 5%`), so quiet desktop 4-pin PWM fans calibrated at `5%–13%` preserve their exact anti-stall floor across slew transitions and imported JSON curves.
- **Interactive Super I/O Header & AIO Pump Protection Wizard (`SuperIoHeaderWizardDialog`, Test #220)**:
  - Runs automatically before Tier 2 PWM probing (and re-openable anytime via **`Tools & Drivers ▾ → 🛡 Configure Super I/O Headers & AIO Pump Protection...`**), displaying live RPM/duty readings with a **`↻ Refresh RPMs`** button and native 4K / 1.25× text-scale `DpiScaler.Attach(this)` resizable layout.
  - Auto-flags pump-like steady high-RPM headers (`≥ 2400 RPM` at high/fixed duty) with `⚠ High RPM — Possible Pump`, lets users mark **any** header on any Nuvoton or ITE board (e.g., non-MSI Ch3/Ch4 pump wiring) as a read-only **Protected AIO Pump**, and lets users confirm each controllable fan's **Temperature Target** before curves activate.
- **Defense-in-Depth Hardware Write Choke-Point Guards & 8-Field Persistence (Tests #216, #220)**:
  - Both built-in (MSI `NCT6687D`/`NCT6687D-R` Ch2 `PUMP FAN`) and user-marked pump channels are now blocked fail-closed directly inside `WriteNuvotonChannelDuty()`, `RestoreNuvotonChannelFromBiosSnapshot()`, and ITE `WriteSuperIoChannelDuty()`, persisted across reboots via backward-compatible 8-field `HardwareUnlockStore` (`ProtectedPumpChannels`) while keeping live duty % readable on read-only pump headers.

## 🖥️ AMD AM4 & AM5 SMBIOS Motherboard Catalog & Seamless First-Time Onboarding
- **Vendor-Aware Silkscreen Names & Advisory Pump Hints (`MotherboardSuperIoCatalog`, Tests #221–#222)**:
  - Resolves SMBIOS motherboard vendor & family metadata across **AMD AM4 (B450/X470/B550/X570)** and **AM5 (B650/X670/B850/X870)** desktop boards: **MSI** (`NCT6687D/-R` + AM4 B450/X470 `NCT6795D`/`NCT6797D`), **ASUS** (`NCT679x` + ROG Crosshair `AIO_PUMP / W_PUMP+`), **ASRock** (`NCT679x` `CPU_FAN2/WP`), and **Gigabyte** (Nuvoton + **ITE `IT8686E`/`IT8688E`/`IT8689E`/`IT8696E`** desktop boards with `CPU_FAN`/`SYS_FAN1..4`/`SYS_FAN3_PUMP` and desktop `CPU`/`CPU+GPU` thermal targets, while keeping Mini PC & NAS ITE layouts 100% preserved).
- **Direct Post-Pairing Handoff into the 2-Step Setup Assistant (Test #221)**:
  - After a fresh Tier 2 pairing succeeds on an uncalibrated system, users are offered an immediate 1-click launch into the **2-Step Setup Assistant** (**Calibrate Fans → Auto-Tune Curve**) so a brand-new user can go from read-only discovery to calibrated curves without hunting through menus.

## ⚡ Zero-Alloc UI Presenter Decomposition, Feature Discoverability & Honest Scope
- **Full `MainForm` & `LiveSensorsTableControl` Presenter Architecture + Zero-Alloc Tick Pass (Tests #217–#218)**:
  - Split `LiveSensorsTableControl` (`95.2 KB → 46.4 KB`) into pure HWND-free `LiveSensorsRowBuilder` (with in-place FIFO `SensorRow` pooling and cached delta-key reuse) and extracted 5 HWND-free presenters (`DashboardTelemetryPresenter` with stack-allocated `struct TelemetryTileViewModel`, `DashboardTooltipPresenter`, `DashboardLayoutCalculator`, `MainDashboardStatePresenter`, `DashboardSessionPresenter`) plus 7 focused `MainForm` partials (`PopOuts`, `Tray`, `Calibration`, `DiagnosticsAndExports`, `SystemLifecycle`, `HardwareOnboarding`, `TelemetryTick`).
- **Feature Discoverability & Power Label Clarity (Test #219)**:
  - Adds a non-intrusive one-time **`What's New in v1.9`** dialog (accessible anytime under **`Tools & Drivers ▾ → ★ What's New`** with a 1-click **`Open ● Sensors Tab`** action), a subtle **`★`** badge on the **`● Sensors`** tab / Wide pill that clears automatically on first visit, and explicit **`Total System Power (Est)`** labels distinguishing measured CPU/GPU power from estimated RAM/NVMe overhead.
- **Honest AMD Ryzen Platform Positioning**:
  - Removed premature Intel desktop claims from docs and catalog comments; first-class Intel CPU telemetry (on-die DTS MSRs `0x1B1`/`0x19C`/`0x1A2`, Intel RAPL `0x606`/`0x611`, and i801 SMBus DDR temps) is tracked transparently on [ROADMAP.md](ROADMAP.md) until implemented and physically bench-tested.

---

# Release Notes: MiniFanControl v1.9.0 (Desktop AM5 / Nuvoton Super I/O Support, HWiNFO64-Style Live Sensors Table, Detachable Pop-Out Windows, Dedicated FPS Tile, Per-Fan Temp Targets, XDNA NPU Sensors & Standby OLED Default Theme)

**MiniFanControl v1.9.0** is a landmark feature release expanding MiniFanControl from Ryzen Mini PCs and multi-fan NAS systems to full **Desktop AM5 / AM4 / Intel Nuvoton Super I/O** motherboards while adding an **HWiNFO64-style Live Hardware Sensors Table**, **detachable Always-On-Top Pop-Out windows** for Sensors, Live Trend, and Live Perf, a dedicated **`FPS`** tile & per-fan **`Target:`** temperature source selector, live **AMD XDNA / XDNA 2 NPU** monitoring, and the flagship **`Standby OLED`** default theme — verified by **215/215 automated self-tests** with **0 warnings** across `.NET 4.8` and `.NET 10.0-windows`.

## 🖥️ Desktop AM5 / Nuvoton Super I/O Control & Extended Telemetry
- **Native Nuvoton Super I/O Engine & Tier 2 Safe Pairing (`NCT6687D-R`, `NCT6687D`, `NCT6798D`–`NCT6701D`, Tests #203–#205)**:
  - Adds datasheet-standard discovery, live telemetry, BIOS SmartFan snapshot/restore, and Tier 2 Per-Channel Safe Pairing for **MSI 800-series AM5/LGA1851 `NCT6687D-R`** (11 headers with BIOS fan-engine handshake `0xCF8`/`0xA01`, live-verified on **MSI MAG X870E TOMAHAWK WIFI + Ryzen 7 9800X3D**), **MSI `NCT6687D`/`NCT6686D`/`NCT6683D`**, and **ASUS/ASRock/Gigabyte banked `0x4E` `NCT6798D`/`NCT6799D`/`NCT6701D`/`NCT6791D`–`NCT6797D`/`NCT6779D`** (13-bit tachometer, up to 7 headers).
  - Automatically enforces **AIO `PUMP FAN` (Ch2) read-only protection** so pumps are never slowed or stopped during pairing or calibration.
- **Desktop 4-Pin PWM Calibration & Delayed Coast-Down Handling (Tests #206, #208)**:
  - Extends calibration down to **`5%`, `8%`, and `10%` PWM** (`MIN_CALIBRATED_FLOOR_PCT = 5%`), adds desktop-aware idle power advisories (`≥90 W` or `30%` TGP on discrete-GPU desktops vs. `25 W` on Mini PCs), widens/resizes `FanCalibrationDialog`, and adds **`UpdatePreSpinBaseline`** + an `11s / 4.0s`-flat Nuvoton plateau window so heavy 120–140 mm desktop fans on quantized 257-RPM tachometers report exact spin-up floors instead of false non-zero hardware floors.
- **`TOTAL POWER` Box, AMD RAPL, GPU VRAM/Fan & ATX Voltage Rails (Test #210)**:
  - Adds read-only PawnIO **AMD RAPL `0xC001029B`** CPU Package Power (PPT), discrete-GPU **`TOTAL POWER`** (`CPU + GPU + RAM + NVMe`), AMD ADL2 **GPU VRAM Temp / Fan RPM / Fan % / Hotspot / mV** (up to `650W` board power + optional `GPU Fan` Live Trend trace), and `NCT6687D-R` **Chipset/PCH**, **CPU Socket**, and **ATX `+12V`/`+5V`/`+3.3V`/`Vcore`/`VSOC`** voltage rails — while keeping Mini PC APU/iGPU layouts untouched and minimizing `MiniFanControlService` Gen0 allocations.

## 📊 HWiNFO64-Style Live Hardware Sensors Table, Live Per-Core Boost Clocks, XDNA NPU & Pop-Out Windows
- **Live Hardware Sensors Table (`● Sensors` Tab & Wide `• Sensors` Dock, Test #213)**:
  - Zero-flicker **`Sensor | Current | Min | Max | Avg`** table with `Consolas` tabular monospace readouts, live-delta and warning highlights, collapsible hardware sections (`CPU`, `Per-Core Clocks & Usage`, `GPU / iGPU`, `NPU`, `Memory`, `Storage`, `Motherboard & Power Rails`, `Cooling Fans & Targets`, `PresentMon / Frame Pacing`), header **`Simple` / `Full`** toggle (auto-syncing with Basic / Advanced Mode), instant live search filter, **Pause**, **Reset**, **Copy** (TSV), native dark Win11 scrollbars, and orphan-header-free automatic 2-column split (`Cols: Auto / 1 / 2`).
- **Live Per-Core Boost Clocks & AMD XDNA / XDNA 2 NPU Telemetry (Test #213)**:
  - Promotes **Peak Core Boost Clock** to the true peak live physical core (`ResolveEffectivePackageCpuClockMhz`) with a 5 s transient latch so clocks never blink in/out, and automatically enables per-core hardware clock probing while the Sensors table is visible.
  - Detects **`AMD XDNA 2 NPU`** / **`AMD XDNA NPU`** (`PCI 17F0/17F8/1502/1508`) and displays a dedicated collapsible **NPU** section (Utilization + Clock with `Min/Max/Avg`, visible even when power-gated idle at `0%`).
- **Simultaneous Detachable Pop-Out Windows (`Sensors`, `Live Trend`, `Live Perf`, Tests #213–#214)**:
  - Detach any combination of **Live Sensors**, **Live Trend**, and **Live Perf** into independent resizable **Always-On-Top** windows (`PerMonitorV2` DPI, live theme sync, automatic re-dock on close, graceful Wide Mode fallback, and click-to-spotlight dashboard tiles).

## 🎛️ Dedicated `FPS` Tile, Per-Fan Temperature `Target:` Selector & `Standby OLED` Default Theme
- **Dedicated `FPS` Tile & Pure `CHASSIS` Split (Test #211)**:
  - Separates frame-rate telemetry into its own **`FPS`** tile (hero FPS, Min/Avg/Max, frametime ms, Frame Gen badge, `1%`/`0.1%` lows, Display Latency, active game & flip mode, Standby state) with clean `Live Perf ↔ Live Trend` click toggling, full-width 1–6 fan grids, and **Basic Mode** showing `CPU` + all active fans (Test #207).
- **Per-Fan Tab Isolation & Selectable `Target:` Temperature Sources (Tests #209, #212)**:
  - Scopes curve modes, custom curves, drag edits, and `✨ Auto-Tune` strictly to the active fan tab (`Fan3Mode`–`Fan6Mode` persisted independently) and adds a per-fan **`Target:`** dropdown (`Auto`, `CPU`, `GPU`, `CPU / GPU`, `Chassis Ambient`, `VRM / Chipset`, `RAM`, `RAM & NVMe`, `NVMe`, `SATA HDD`, `Storage`; persisted via `Fan1ThermalSource`–`Fan6ThermalSource` and synced to `MiniFanControlService`) with sensible desktop `CPU`/`CPU+GPU` vs. Mini PC/NAS `RAM+NVMe`/`Storage` defaults.
- **`Standby OLED (Obsidian & Orange)` Default Theme & 4K High-DPI Polish (Test #215)**:
  - Introduces **`● Standby OLED`** (`Theme=6`) as the new default theme for fresh installs (preserving existing users' saved `Theme=` choices), with matte obsidian `#09090B` surfaces, alabaster text, Signal Vermilion `#FF5522` accents, hatched monochrome sparklines with glowing orange live dots, Concept `#7` fan logo, matched Standby OLED In-Game OSD, and dynamic high-DPI header/ribbon scaling in `LivePerformanceCanvas`.

---

# Release Notes: MiniFanControl v1.8.3 (Live Desktop & Read-Only Per-Core CPU Boost Clocks for AMD AM5 / Ryzen 9800X3D & Intel, Zero-Driver PDH Fallback, OSD Avg Anti-Clipping & 202/202 Suite)

**MiniFanControl v1.8.3** fixes per-core and per-thread CPU clock readouts staying stuck at static nominal base clock (e.g. `4700M` on AMD Ryzen 7 9800X3D / AM5 X870E desktop PCs running in Safe Read-Only mode or with an NVIDIA GPU), fixes `FPS Session Avg` right-edge clipping on the vertical OSD when peak trackers are turned off, and expands the automated suite to **202/202 passing tests** with **0 warnings** across `.NET 4.8` and `.NET 10`.

## ⚡ Live Desktop & Read-Only CPU Boost Clocks
- **Read-Only PawnIO `APERF`/`MPERF` Enabled on All AMD CPUs (`Hardware/HardwareBackend.cs`, `Hardware/CpuCoreSensor.cs`, Test #201)**:
  - Decouples strictly read-only architectural `APERF`/`MPERF` MSR reads (`0xC00000E8` / `0xC00000E7`) from writable-profile `CanRunActiveSiliconProbes` gating so verified and read-only desktop AMD systems (such as AM5 X870E + Ryzen 7 9800X3D) report live hardware boost frequencies whenever PawnIO `AMDFamily17.bin` is loaded — with zero writes and zero SMU/EC/PCI probing.
- **Zero-Driver Native Windows `pdh.dll` Tier-1 Fallback (`Hardware/CpuCoreSensor.cs`, `Ui/MainForm.cs`, Test #201)**:
  - Adds a zero-dependency, HVCI-safe, locale-independent (`PdhAddEnglishCounterW`) fallback reading Windows' kernel-measured `\Processor Information(group,thread)\% Processor Performance × MaxMhz` so live per-core and per-thread boost clocks (e.g. `5212–5231 MHz` on Ryzen 7 9800X3D) work automatically on **both AMD and Intel desktops/laptops** even without PawnIO installed, with clean handle teardown via `CpuCoreSensor.Shutdown()` on exit.
- **Live Top-Level `CpuClockMhz` on NVIDIA Desktop Systems (`Hardware/HardwareBackend.cs`)**:
  - Populates `FanStatus.CpuClockMhz` from peak live core boost clock when AMD ADL2 iGPU telemetry is absent (such as NVIDIA desktop GPUs paired with Ryzen/Intel CPUs), restoring live MHz readouts on both the OSD `CPU` header row and the main dashboard CPU tile.
- **Vertical OSD `FPS Session Avg` Right-Edge Anti-Clipping & Read-Only Fan Gating (`Telemetry/CapFrameXOverlayForm.Paint.cs`, `Telemetry/CapFrameXOverlayForm.cs`, `Telemetry/CapFrameXOverlayForm.ContextMenu.cs`, `Ui/OsdStudioControl.cs`, `Ui/MainForm.OsdStudio.cs`, Test #202)**:
  - Reserves measured right-column width in `DrawVertRowAtY` whenever a row displays a right-side badge (`Avg: XX`, `RTSS Idle`) even when `Peak / Min / Avg Trackers` (`ShowPeaks`) is disabled, preventing `Avg: XX` from clipping off the right edge of the vertical overlay.
  - Disables unavailable fan checkboxes (`APU Fan RPM`, `Sys Fan RPM`, `Extra NAS Fans`, and `Fan / Thermal Mode`) in OSD Studio and the overlay right-click menu when running in Safe Read-Only mode with no fan RPM sensors.

---

# Release Notes: MiniFanControl v1.8.2 (Security Hardening: ProgramData ACL & Owner Boundary, SMBIOS-Gated DDR4 SMBus Guard, Fail-Closed Unlock Parsing & 200/200 Suite)

**MiniFanControl v1.8.2** is a focused security hardening release addressing four source-audit findings across the `v1.7.5`–`v1.8.1` releases: it locks down the shared `%ProgramData%\MiniFanControl` directory ACL and ownership boundary, eliminates unsolicited periodic DDR4 SMBus `0x36` writes on non-DDR4 platforms, closes a fail-open `WritableChannels` parsing edge case in `HardwareUnlockStore`, sanitizes untrusted shared-memory telemetry and CSV/crash-marker strings, updates CI release/signing actions (PR #13), and expands the automated suite to **200/200 passing tests** with **0 warnings** across `.NET 4.8` and `.NET 10`.

## 🔒 Security & Privilege-Boundary Fixes
- **Shared `%ProgramData%\MiniFanControl` Directory ACL Hardening, Randomized Atomic Writes & Owner Verification (`Core/AppPaths.cs`, `Core/AppSettings.cs`, `Core/HardwareUnlockStore.cs`, `installer.iss`, Test #197)**:
  - Restricts NTFS permissions on the `%ProgramData%\MiniFanControl` directory itself (`D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)`, plus an installer `[Dirs]` rule) so unprivileged local users cannot inherit `CreateFiles` rights to pre-create `minifancontrol.cfg`, `.tmp` files, or `hardware-unlocks.cfg`.
  - Switches `AppSettings.WriteAllLinesAtomic()` to randomized temp filenames (`Path.GetRandomFileName()`), sets `Administrators`/`SYSTEM` ownership on shared `%ProgramData%` files, fails closed (`UnauthorizedAccessException`) if ACL hardening fails on any `%ProgramData%` file, and refuses to load `%ProgramData%` configs (primary or `.bak`) or unlock stores owned by non-admin principals or writable by `Users`/`Everyone`/`Authenticated Users`.
- **SMBIOS-Gated One-Shot DDR4 SMBus Page-0 Write Guard (`Hardware/Ddr5SpdSensor.cs`, Test #198)**:
  - Reorders `DiscoverSpd5118Addresses()` to scan `0x18..0x1F` JC42.4 TSOD sensors strictly read-only *before* attempting EE1004 Page-0 recovery (`0x36` write), parses SMBIOS Type-17 `MemoryType` (`0x1A` = DDR4) so non-DDR4 platforms (DDR5, soldered LPDDR5/LPDDR5X) never receive SMBus writes to `0x36`, and latches Page-0 recovery one-shot per process so it never repeats every 30 s.
- **Fail-Closed `HardwareUnlockStore` `WritableChannels` Parsing (`Core/HardwareUnlockStore.cs`, Test #199)**:
  - Rejects v1.7.5+ 7-field `SIO|` records whose `WritableChannels` field is empty or contains only invalid tokens instead of degrading to `null` (which falls back to all chip PWM channels writable).
- **Untrusted Shared-Memory `CFV1`, CSV & Session Marker Sanitization (`Telemetry/CapFrameXFrameGenReader.cs`, `Core/SessionTelemetryLogger.cs`, `Core/SessionExitDiagnostics.cs`, Test #200)**:
  - Enforces a strict version-string allowlist (`SanitizeFfxVersionString()`) on untrusted same-session `Local\CfxOsd*FidelityFxV1_*` shared-memory blocks, strips `\r`/`\n`/control characters in `SessionTelemetryLogger.FormatCsvRow()`, caps `session-active.marker` reads at 4 KB with newline stripping, and dynamically grows `EvtRender` buffers up to 64 KB on `ERROR_INSUFFICIENT_BUFFER` so verbose `.NET Runtime` EventID 1026 crash XMLs are not truncated.

## ⚙️ CI & Documentation
- Merged [PR #13](https://github.com/kaiserc/MiniFanControl/pull/13) bumping `signpath/github-action-submit-signing-request` (`v3.2` → `v3.3`) and `softprops/action-gh-release` (`v3.0.6` → `v3.1.0`).
- Updated `SECURITY.md`, `README.md`, `GUIDE.md`, `ROADMAP.md`, `CHANGELOG.md`, and `Tests/README.md` with **200/200 passing tests**.

---

# Release Notes: MiniFanControl v1.8.1 (Acoustic Anti-Stall Floor Guard, Slew + Avoid-Band Integration, NAS Fan 3–6 Acoustic Limits, DDR4 JC42.4 Validation & 196/196 Suite)

**MiniFanControl v1.8.1** is a focused safety and engineering hardening release addressing every finding from independent v1.8.0 code reviews: it closes the acoustic anti-stall floor gap, integrates resonance avoid-band skipping directly into slew-rate limiting, expands acoustic limits across Fan 3–6 NAS channels and `MiniFanControlService`, hardens DDR4 JC42.4 device-ID validation with end-to-end SMBus wire-word testing, distinguishes CapFrameX `Detected` vs. `Active` states and confirmed crashes vs. system events in diagnostics, and expands the automated suite to **196/196 passing tests** with **0 warnings** across `.NET 4.8` and `.NET 10`.

## 🛡️ Critical Safety & Acoustic Fixes
- **Anti-Stall Floor Guard for Soft Max `%` & Avoid Bands**: `ApplyAcousticConstraints()` now enforces the calibrated anti-stall spin floor (`minSpinFloor`) so Soft Max can never cap a running fan below its calibrated floor (e.g., `floor = 42%`, `Soft Max = 30%`, `curve = 75%` → safely clamped to **`42%`**) and avoid bands overlapping the stall dead-zone (e.g., `30-40` with `35%` floor) cleanly jump above the band (`41%`) instead of commanding the stall zone. Emergency `≥ 90 °C` 100% override and stall kick-start remain unconditionally exempt (Test #191).
- **Avoid-Band Skipping Integrated Into Slew-Rate Limiting**: `ApplySlewRateLimit()` now steps cleanly across configured acoustic resonance avoid bands on both ramp-up and ramp-down transitions so enabled slew limiting can never dwell at intermediate resonant duties inside a band (Test #192).
- **Full NAS Extra-Fan (Fan 3–6) Acoustic Limits & Service Hot-Reload**: Extends Avoid Bands + Soft Max `%` persistence (`Fan3..6SoftMaxPct` / `Fan3..6AvoidBands`), curve canvas rendering, dynamic rows in the `Acoustic Limits` dialog, and startup/hot-reload sync in `HeadlessDaemon` (`MiniFanControlService`) (Test #193).

## 🧬 DDR4 JC42.4 Validation, Telemetry & Diagnostics Polish
- **DDR4 JC42.4 Identity Validation & End-to-End SMBus Wire-Word Verification**: Adds `Ddr5SpdSensor.IsValidJc424Identity()` matching upstream Linux `drivers/hwmon/jc42.c` (`CAP[15:8] == 0`, `CONFIG[15:11] == 0`, JEDEC manufacturer/device IDs + TSE2004 `0x22xx`), clarifies PIIX4 SMBus wire-order helpers (`data0`/`data1`), and verifies the full simulated SMBus word path (`0x8002 → 40 °C`, `0xE802 → 46.5 °C`, decoy rejection, and `5–115 °C` / negative range boundaries) (Test #194).
- **CapFrameX 1.9.3 `Detected` / `Active` / `Unavailable` States & Counter Safety**: Adds `FrameGenState` so detected-but-inactive FG pipelines display `"FSR FG (Detected)"` separately from active `"FSR FG 2x"`, resets stale frame counts when shared memory closes on process exit, and verifies frame-counter reset and `ulong.MaxValue` wraparound safety (Test #195).
- **Clear Diagnostic Event Classification**: `SessionExitDiagnostics` now explicitly tags Application EventID `1000`/`1026` matching `MiniFanControl` as **`[Confirmed App Crash]`** while tagging System EventID `41` (`Kernel-Power`), `6008`, and `4101` (`TDR`) as **`[Detected System Event — not necessarily app-caused]`** (Test #196).
- **Responsive Multi-Channel Super I/O Pairing & Docs**: Runs `RunSafeSuperIoPairingTest()` on a background thread with a themed progress dialog, adds a 3-user-journey **"Choose Your Path"** guide to `README.md` and an **Acoustic Tuning** section to `GUIDE.md`, and exercises acoustic limits inside `SoakTestRunner`.

---

# Release Notes: MiniFanControl v1.8.0 (Acoustic Avoid Bands & Soft Max %, DDR4 Ryzen 3000–5000 Support, CapFrameX 1.9.3 Upscaler/FG Telemetry, Windows Reliability & 190/190 Suite)

**MiniFanControl v1.8.0** brings major acoustic tuning refinements, full **DDR4 Ryzen 3000 / 4000 / 5000 mobile APU** telemetry support, **CapFrameX 1.9.3** passive upscaler & frame-generation multiplier telemetry, and hardened Windows desktop/NAS reliability — verified by **190/190 automated self-tests** with **0 warnings** across `.NET 4.8` and `.NET 10`.

## 🎛️ Acoustic Tuning & Curve Editor Precision
- **Acoustic Resonance Avoid Bands (`Tools & Drivers ▾ → 🎛 Acoustic Limits`)**: Skip noisy fan-bearing or chassis harmonic bands (e.g., `42-48, 65-70`) with directional ramp-up/ramp-down hysteresis so blowers never linger at an annoying whine frequency (Test #187).
- **Per-Fan Soft Max `%` Ceilings**: Cap normal curve peak noise (`30–100%`) independently for APU, Sys, and extra NAS fans, visualized directly on the Fan Curve canvas. **Safety guarantee:** the `≥ 90 °C` emergency 100% thermal tripwire and stall kick-start recovery always bypass both Soft Max `%` and Avoid Bands (Test #187).
- **Axis-Lock Curve Dragging**: Hold **`Ctrl`** while dragging a curve node to lock Temperature (pure vertical `%` adjustment), **`Alt`** to lock Fan `%` (pure horizontal `°C` adjustment), or **`Shift`** to snap cleanly to `5°C / 5%` grid increments (Test #187).

## 🧬 DDR4 & AMD Ryzen 3000 / 4000 / 5000 Mobile APU Support
- **DDR4 JEDEC JC42.4 TSOD Temperature Sensing**: Automatically falls back to read-only DDR4 `0x18..0x1F` (`reg 0x05`, 13-bit signed `0.0625 °C/LSB`) thermal sensors via PawnIO `SmbusPIIX4` when DDR5 SPD5118 hubs are not present, plus fail-closed **JEDEC EE1004 SPD Page 0 recovery** (`0x36` SPA0/RPA tolerating trailing-byte NACKs on AMD PIIX4) (Test #186).
- **Ryzen 3000/4000/5000 Cold-Room SMN & Platform Diagnostics**: Lowers `DecodeAmdSmnTemp` `CUR_TEMP_RANGE_SEL` (Bit 19) floor to `≥ 5 °C` for Picasso / Renoir / Lucienne / Cezanne-Barcelo APUs, detects APU generation (`Ryzen 3000` through `Ryzen AI 300`) in hardware reports, and trims verbose Vega CPU header strings (Tests #185–#186).

## 🎮 CapFrameX 1.9.3 Passive Telemetry & Smart Game Detection
- **Live FG Multiplier (`2x`/`3x`/`4x`) & Upscaler Versions**: Passively reads CapFrameX 1.9.3's `CFF1` (`FrameCountsV1`), `CFV1` (`FidelityFxV1` → `FSR 3.1.5` / `4.0.2`), and `CUU1` (`UpscalerUseV1` → `DLSS 3.8 + RR` / `XeSS 2.0`) shared-memory blocks with seqlock & freshness checks — 100% hook-free and zero DLL injection (Test #188).
- **Smart Game Library Path Detection & 12s Sticky Anti-Flapping**: Recognizes Steam, Epic, GOG, Xbox, Ubisoft, EA/Origin, Amazon, and Riot game install paths (excluding store launchers like `\Epic Games\Launcher\`) and prevents OSD/workload flapping across brief Alt-Tabs and loading screens (Test #189).

## 🛡️ Windows & NAS Reliability Polish
- **OS Shutdown Service-Handoff Guard & `TaskbarCreated` Recovery**: Prevents `MiniFanControlService` restart races during Windows shutdown/reboot (ensuring clean BIOS Auto restoration) and automatically restores CPU/iGPU tray icons if `explorer.exe` restarts (Test #185).
- **Exclude USB Storage Drives & Stable `Serial|Model` Drive Identity**: Skips external USB enclosures during SMART polling by default (configurable in `Tools & Drivers ▾`), tracks drives by enumeration-independent `Serial|Model` identity, and resets hot-removed drive slots cleanly (Test #185).
- **Previous-Session Unexpected Exit Diagnostics**: Detects unclean exits via a lightweight session marker and inspects Windows Event Log (`wevtapi.dll`) for `.NET`/Application crashes, GPU driver TDR resets (`EventID 4101`), or power loss (`EventID 41`), logging concise diagnostics to `watchdog.log` and probe reports (Test #190).
- **Antivirus False-Positive Form & PawnIO 2.1.0+ Tip**: Adds a structured `.github/ISSUE_TEMPLATE/antivirus.yml` report form and notes **PawnIO 2.1.0+** anti-cheat (FACEIT) compatibility inside the Kernel Driver dialog.

---

# Release Notes: MiniFanControl v1.7.5 (Chip-Specific ITE Super I/O Register Tables Fixing IT8613E Ch4/Ch5 0x1E/0x1F, Per-Channel Pairing Qualification, Exact BIOS Restore & 184/184 Suite)

**MiniFanControl v1.7.5** delivers a critical silicon-level register-map correction and per-channel pairing upgrade following deep source-level verification against upstream Linux `frankcrawford/it87` (`it87.c`): it replaces the universal Ch4–Ch6 Super I/O register table with a **chip-specific ITE Super I/O capability & register specification** (fixing **`IT8613E` Ch4/Ch5 control registers `0x1E`/`0x1F`** for AOOSTAR WTR MAX & IT8613E NAS boards), upgrades Tier 2 pairing to **per-channel independent qualification** with watchdog keep-alive and exact BIOS manual-mode restoration, and expands the automated safety suite to **184/184 passing**.

## 🔧 Critical Silicon Register Fix: Chip-Specific ITE Super I/O Table
- **Fixes `IT8613E` Ch4 (`0x1E/0x7B`) & Ch5 (`0x1F/0xA3`) Control Registers (AOOSTAR WTR MAX `REAR / BAY FAN`)**: In `v1.7.4`, Ch4–Ch6 control registers used the conventional `{0x7F, 0xA7, 0xAF}` table for every ITE chip. Cross-checking upstream `it87.c` confirmed that **`IT8613E` and `IT8622E`** are **5-PWM** devices using the **`IT87_REG_PWM_8665`** control map (**`Ch4 = 0x1E`**, **`Ch5 = 0x1F`**, Ch6 disabled). Using `0x1E`/`0x1F` ensures `IT8613E` rear HDD bay fans that boot in BIOS SmartGuardian Auto (`Bit 7 = 1`) switch cleanly into Software Manual PWM mode and restore cleanly on exit (Tests #179, #181, #184).
- **Exact Per-Chip Capabilities Across All 17 Supported ITE Chips**:
  - **`IT8613E`, `IT8622E`:** 5 Tach / **5 PWM** — Control `{0x15, 0x16, 0x17, 0x1E, 0x1F}`, Duty `{0x63, 0x6B, 0x73, 0x7B, 0xA3}`.
  - **`IT8625E`, `IT8665E`:** 6 Tach / **6 PWM** — Control `{0x15, 0x16, 0x17, 0x1E, 0x1F, 0x92}`, Duty `{0x63, 0x6B, 0x73, 0x7B, 0xA3, 0xAB}`, Ch6 Tach **`0x93/0x94`** (Test #182).
  - **`IT8620E`, `IT8628E`, `IT8686E`, `IT8688E`, `IT8689E`, `IT8696E`:** 6 Tach / **6 PWM** — Control `{0x15, 0x16, 0x17, 0x7F, 0xA7, 0xAF}`, Ch6 Tach `0x4C/0x4D` (Test #182).
  - **`IT8720F`, `IT8721F`, `IT8728F`:** 5 Tach / **3 PWM** — `Ch4–Ch5` are automatically marked read-only tachometer telemetry (`Ch4(RO)`) (Test #181).
  - **`IT8655E`, `IT8733E`, `IT8771E`, `IT8772E`:** 3 Tach / **3 PWM**.
  - Existing `v1.7.3`/`v1.7.4` WTR MAX `hardware-unlocks.cfg` pairings automatically inherit the corrected `IT8613E` `0x1E`/`0x1F` register map on launch without needing to re-pair.

## 🛡️ Per-Channel Pairing Qualification, Watchdog Keep-Alive & Polish
- **Per-Channel Safe Pairing Qualification (`RunSafeSuperIoPairingTest`)**: Instead of authorizing every discovered fan after probing a single channel, Tier 2 pairing now independently probes and restores **every discovered PWM-capable channel**, persists the verified `WritableChannels` subset in `hardware-unlocks.cfg` (backward-compatible with existing files), and keeps any rejected or tach-only channel strictly read-only. If ANY touched channel fails BIOS restore verification after 3 retries, all authorization is withheld (Test #183).
- **Exact Extended-Channel Manual-Mode BIOS Restoration**: Channels booted in BIOS Manual Mode (`Bit 7 = 0`) restore their exact untouched pre-probe duty during pairing rather than staying at probe duty or overwriting unrelated registers (Test #184).
- **Watchdog Keep-Alive During Pairing, Accurate `probeRpm` & Clean CI Script**: Pulses `PulseWatchdogHeartbeat()` every ~250 ms during multi-channel pairing settle/restore windows, captures `probeRpm` on the first successful restore mutex acquisition (guarded with `probeRpm > 0`), deduplicates the `Tests/README.md` catalog check in `scripts/sync-version.ps1`, and verifies **184/184 automated tests** with **0 warnings** on `.NET 4.8` & `.NET 10`.

---

# Release Notes: MiniFanControl v1.7.4 (Ch1–Ch6 ITE Super I/O PWM for AOOSTAR WTR MAX Rear Bay Fan, First-Launch Tier 2 Quick-Pair, Pairing Restore & Permission Hardening, K8 Plus IT8613E & 180/180 Suite)

**MiniFanControl v1.7.4** directly addresses real-hardware community feedback from **AOOSTAR WTR MAX** (`IT8613E` 3-fan NAS) and **GMKtec NucBox K8 Plus** (Issue #12) alongside independent safety reviews of the v1.7.3 4-Tier unlock system: it adds **full Ch1–Ch6 ITE Super I/O PWM read/write/BIOS-restore** (`0x15/63`–`0xAF/AB`) so rear HDD bay fans wired to `Ch4`/`Ch5` control cleanly, surfaces the **3-second Safe Pairing Test right on first launch**, tightens Tier 2 BIOS-restore & `BaseAddr` safety invariants, adds a **Tier 3 register-permissions preview & duplicate-channel guard**, achieves a **zero-warning `.NET 10` CI build**, and expands the automated safety suite to **180/180 passing**.

## 🗄️ Real-Hardware NAS & Mini PC Fixes
- **Full Ch1–Ch6 ITE IT86xx/IT87xx Super I/O PWM Support (Fixes AOOSTAR WTR MAX `REAR / BAY FAN`)**: Extends `ReadSuperIoChannelDuty()`, `WriteSuperIoChannelDuty()`, `BiosFanStateSnapshot`, `ApplySafeSuperIoFallback()`, `BuildSuperIoChannelSummary()`, and diagnostic dumps across all **6 standard ITE PWM channels** (`Ch1: 0x15/63`, `Ch2: 0x16/6B`, `Ch3: 0x17/73`, **`Ch4: 0x7F/7B`**, **`Ch5: 0xA7/A3`**, **`Ch6: 0xAF/AB`**). On extended `FEAT_NEWER_AUTOPWM` channels (Ch4–Ch6), MiniFanControl clears only Bit 7 to enter Software Manual mode while preserving lower mux bits, fails closed on `0xFF/0xFF` unimplemented channels on older 3-ch IT87 chips, never touches unused Ch4–Ch6 registers on 2-fan boards, and automatically enables Fan 3+ for WTR MAX users who already paired on `v1.7.3` (no re-pairing required). Also fixes `"REAR / BAY FAN"` Live Trend pill truncation (`"REAR / B"` → **`"Rear/Bay"`**) (Test #179).
- **First-Launch Tier 2 Quick-Pair Prompt**: Any read-only system with a detected standard `ITE IT86xx/IT87xx` chip (e.g., **AOOSTAR WTR MAX**, **GMKtec NucBox K8 Plus**, **EVO-X1**, **WTR Pro**) now offers the **3-second Safe Pairing Test** directly on first launch (`Yes` = pair immediately without double-prompting, `No` = submit GitHub hardware report, `Cancel` = stay read-only) (Test #178).
- **GMKtec NucBox K8 Plus `ITE IT8613E` Discovery (Issue #12)**: Updates `gmktec-k8plus` metadata, compatibility matrix, and docs from assumed `IT5570E` EC to the real **`ITE IT8613E Super I/O @ 0x2E/0x0A30 (Ch2 = APU, Ch3 = Sys)`** layout reported by real hardware (staying read-only pending live pairing confirmation, with immediate Tier 2 User-Paired unlock available today) (Test #178).

## 🛡️ Pairing Safety, Permission Transparency & Build Quality
- **Mandatory BIOS-Restore Verification & Controller Pause During Pairing**: `RunSafeSuperIoPairingTest()` now pauses `FanControllerService` during the probe window, retries BIOS restoration with backoff on transient mutex contention, and **withholds authorization** if BIOS restore cannot be verified (never falsely claiming `"BIOS state restored cleanly"`) (Test #180).
- **`DMI + ChipID + BaseAddr` Binding & Clear User-Paired Status**: Saved Tier 2 unlocks now require `BaseAddr` to match alongside DMI + Chip ID (requiring re-pairing if a BIOS update relocates the Super I/O base), and UI labels clearly distinguish **`User-Paired (Board Not Bench-Verified)`** from physically bench-verified motherboards (Test #180).
- **Tier 3 Register-Permissions Preview, Duplicate-Channel Guard & PWM-Only Clarity**: External community/scanned profile authorization now previews exact controller path, writable registers/channels, tachometer vs. PWM-only counts, and active safety guards before approval, rejects profiles mapping duplicate Super I/O channels or duplicate EC PWM registers fail-closed, and labels tachometer-less headers **`30% assumed (no tachometer — spin-up/stall unverified)`** (Test #180).
- **Zero-Warning `.NET 10` Build & CI Test-Catalog Gate**: Eliminates `SYSLIB0014` (`HttpClient` on `.NET 5+`) and `CA2020` (`IntPtr` casts) warnings, extends `scripts/sync-version.ps1 -Check` to enforce `Tests/README.md` catalog completeness against runtime test count, and passes **180/180 automated tests**.

---

# Release Notes: MiniFanControl v1.7.3 (New 4-Tier Hardware Unlock Replacing Previous Read-Only Lockout, Full 3–6 Fan NAS UI/OSD/Calibration, SATA HDD Temps & 177/177 Suite)

> **📢 Important Notice for Users Coming from v1.7.0–v1.7.2 / v1.6.1:**
> **The strict read-only lockout on unlisted Mini PCs, awaiting-verification Super I/O boards, and community profiles from previous versions has been replaced with a new 4-Tier Hardware Unlock System.**
> If MiniFanControl previously locked your Mini PC or NAS into Read-Only mode (e.g., **AOOSTAR WTR MAX**, **WTR Pro**, **CWWK N7**, **GMKtec EVO-X1**, or community JSON / EC Scanner profiles), you can now safely unlock active fan control directly inside the app — without waiting for a new release and without sacrificing fail-closed hardware safety.

**MiniFanControl v1.7.3** opens up safe adoption across unlisted Ryzen Mini PCs and multi-bay NAS enclosures while keeping blind writes to unknown proprietary ECs fail-closed: it adds **Tier 2 Silicon-Verified Standard Super I/O Auto-Discovery & 1-Click Safe 3-Second Pairing**, **Tier 3 SHA-256 + DMI-Bound User Unlock** for community `profiles/*.json` & Differential Scanner profiles, **full 1–6 channel multi-fan NAS UI, tuning tabs, live trend series, In-Game OSD overlay rows & single/multi-fan calibration** (with PWM-only skip, heavy-rotor settle & storage thermal abort), **12-drive multi-NVMe + SATA HDD temperature polling**, and expands the automated safety suite to **177/177 passing**.

## 🔓 Replacing the Previous Read-Only Lockout: 4-Tier Hardware Unlock System
- **Tier 1 — Built-In Verified (`BuiltInVerified`)**: Bench-verified Mini PCs (GMKtec NucBox K12, TOPC TS-12C, KTHIN K8) continue working out of the box with zero setup changes.
- **Tier 2 — Silicon-Verified Standard Super I/O (`VerifiedStandardSuperIo`)**: Unlisted Mini PCs and NAS systems with datasheet-standard **ITE IT86xx / IT87xx** Super I/O chips (`IT8613E`, `IT8625E`, `IT8728F`, etc. — such as **AOOSTAR WTR MAX**, **WTR Pro**, **CWWK N7**, and **GMKtec EVO-X1**; programmable `0x55xx` ECs excluded) now perform strictly read-only discovery on launch and immediately show **live RPMs for all active channels (Ch1–Ch6)**. Open **Tools & Drivers ▾ → 🔓 Verify & Enable Standard Super I/O Control** to run a **3-second Safe Pairing Test** (snapshots BIOS SmartGuardian registers, verifies a bounded single-channel PWM probe, immediately restores BIOS state, and unlocks independent per-channel control persisted for your board's DMI + Chip ID) (Test #173).
- **Tier 3 — Tamper-Evident Community & Scanned Profile Unlock (`UserAuthorizedExternal`)**: Dropped-in `profiles/*.json` files and Differential Scanner profiles (`custom-profile.json`) still start safely read-only (JSON files can never self-verify), are now listed directly under **Tools & Drivers ▾ → Hardware Profile & EC Target**, and can be explicitly unlocked by the local user via **🔓 Unlock Experimental Control**. Consent is cryptographically bound to **`(ProfileId + Content SHA-256 + Local Motherboard DMI)`** in `hardware-unlocks.cfg` — editing even 1 byte of the JSON or moving it to another PC automatically revokes write access back to Safe Read-Only (Test #174).
- **Tier 4 — Unknown Proprietary EC (`unknown-safe`)**: Unrecognized proprietary ECs without a matching profile remain strictly fail-closed in Safe Read-Only mode with zero blind writes, and **Tools & Drivers ▾ → 🔒 Revoke Local Control Unlock** lets you revert any Tier 2/3 unlock back to BIOS Auto + Safe Read-Only in one click.

## 🗄️ Multi-Fan NAS Architecture (1–6 Fans) & 12-Drive SATA/NVMe Telemetry
- **Fixed Missing 3rd Fan on IT8613E NAS Boards & Independent Channel Control**: Eliminates legacy Ch1/Ch3 tachometer latching that hid Channel 2 (e.g., AOOSTAR WTR MAX's rear exhaust fan) and disables Ch1+Ch2 PWM mirroring whenever explicit Super I/O channels are mapped, giving every header independent curve & manual control.
- **Generalized N-Channel Controller & PWM-Only Stall-Guard Exemption**: Supports 1–6 fan channels (`Apu`, `System`, `Ssd`, `HddBay`, `Pcie`, `Aux`) with per-channel thermal source binding (`StorageMax`, `NvmeMax`, `HddMax`, `ChassisAmbient`), emergency `≥ 90 °C` 100% boost across all writable channels, and explicit `HasTachometer = false` stall-guard exemption for PWM-only headers (such as the Minisforum N5 PCIe fan) so `0 RPM` never causes false stall alarms (Test #175).
- **Full 3–6 Fan NAS UI, Live Trend Graphs, Individual Tuning Tabs, OSD Overlay & Safe Multi/Single-Fan Calibration**: On 3+ fan systems (invisible on 1–2 fan Mini PCs), Advanced Mode displays dedicated **Row 3 fan readout tiles** right after `SYS FAN`, individual **per-fan Tuning Tabs** & **2-column Manual Fan Control sliders**, per-fan **Live Trend Graph** series/pills/crosshair readouts, **In-Game OSD Overlay** rows & trend traces (`ShowExtraFans` / `OsdShowExtraFans`), and a **multi-fan Calibration pass** with a **Target Fan selector** (calibrate all fans or a single replacement fan while other fans keep cooling), **heavy-rotor inertia settle** for 120mm/140mm NAS bay fans, **Storage Thermal Abort** (`NVMe ≥ 78°C` / `SATA HDD ≥ 55°C`), and automatic **PWM-only channel skip** (`SkippedNoTach = true`, safe 30% floor) (Tests #176–#177).
- **12-Drive Multi-NVMe + SATA HDD Temperatures & Multi-Fan Demo Simulator**: Expands `SystemStorageMemorySensor` from `PhysicalDrive0..3` to **`PhysicalDrive0..11`** using native Windows `StorageDeviceTemperatureProperty` (`PropertyId = 14`) alongside NVMe SMART logs to track **SATA HDD bay temperatures** (including behind AHCI / `ASM1166` / `JMB585` controllers) on the `NVMe / HDD` tile, and adds `--demo --fans 3|4|6` (plus a live **Demo Fan Layout** switcher in Demo Mode) to preview multi-fan NAS layouts on any PC.
- **Community Reference Templates & Richer Hardware Reports**: Ships skipped reference templates ([`profiles/template.superio-3fan-nas.json`](profiles/template.superio-3fan-nas.json) and [`profiles/template.ec-4fan-nas.json`](profiles/template.ec-4fan-nas.json)) and includes full 5-channel Super I/O telemetry (`superIoChannels`) in 1-click GitHub hardware reports across **177/177 passing tests**.

---

# Release Notes: MiniFanControl v1.7.2 (Fail-Closed Secret ACL Enforcement, MQTT QoS 1 PUBACK Test Probe, Full HA Discovery Cleanup & Telemetry Freshness)

**MiniFanControl v1.7.2** completes the v1.7 security and MQTT telemetry hardening series: it makes secret-config NTFS ACL enforcement strictly fail-closed, upgrades `TestConnection()` to QoS 1 `PUBACK` publish verification, adds full Home Assistant retained discovery cleanup across disable/rename/fan-count changes, emits explicit `telemetry_stale` and `apu_power_quality: "unavailable"` metadata, and verifies **172/172 passing automated self-tests**.

## 🛡️ Security & Credential Hardening
- **Fail-Closed Secret Config ACL Enforcement**: `AppSettings.WriteAllLinesAtomic()` now logs `[SECURITY]` and refuses (`UnauthorizedAccessException`, deleting the unpromoted `.tmp` file) to commit a config containing `MqttPasswordEnc=` if restrictive NTFS ACLs (`D:P` for `SYSTEM`, `Administrators`, and creating user) cannot be applied, and surfaces save failures visibly in the GUI banner and `MqttSettingsDialog` via `TrySave()` / `LastSaveError` (Test #172).

## 📡 MQTT Reliability, Discovery Lifecycle & Freshness
- **QoS 1 `PUBACK` Connection Test**: `TestConnection()` now publishes its ephemeral non-retained probe to `<prefix>/<node>/connection_test` with **QoS 1** and verifies broker `PUBACK`, proving both authentication and topic publish authorization while failing cleanly if broker ACLs deny publishing (Test #170).
- **Full Home Assistant Retained Discovery Cleanup**: `MqttTelemetryPublisher` tracks all published retained discovery topics per session and automatically publishes empty retained cleanup payloads whenever Home Assistant discovery is disabled, `NodeId` or `HomeAssistantPrefix` changes on the same broker, or dual-fan mode switches to single-fan (Test #170).
- **Telemetry Freshness & Explicit Unavailable Power Quality**: State JSON now includes `"telemetry_stale"`, `"sample_age_s"`, and a new Home Assistant **`Telemetry Stale`** `binary_sensor` (`17` dual-fan / `15` single-fan entities), and emits `"apu_power_valid": false`, `"apu_power_estimated": false`, and `"apu_power_quality": "unavailable"` whenever `apu_power_w` is `null` (Test #170).

## 📚 Documentation Clarifications
- Lists **Ryzen 7 H 255 / 8845HS** on the GMKtec NucBox K12 compatibility row, clarifies the self-contained Windows `.NET` app + HVCI-safe PawnIO hardware driver relationship, and updates `GUIDE.md` with Home Assistant `apu_power` quality attributes and `telemetry_stale` entity details.

---

# Release Notes: MiniFanControl v1.7.1 (K12 8845HS Matcher Fix, MQTT Availability/Validity/TLS/Privacy Hardening, DPAPI ACLs, Calibration Mode Guards, Log Rotation & 172/172 Suite)

**MiniFanControl v1.7.1** is a focused quality, reliability, and security hardening release addressing every verified finding from two independent v1.7.0 code reviews: it fixes a **NucBox K12 (Ryzen 7 8845HS)** matcher regression, isolates **MQTT `TestConnection()`** from production retained availability, emits explicit **sensor validity / estimated-power quality** fields to Home Assistant, adds **TLS 1.2/1.3 pinning + plaintext credential warnings + `active_app` privacy opt-in + obsolete discovery cleanup**, hardens **DPAPI secret config ACLs**, freezes built-in **`DeviceProfile` register maps**, locks mode buttons during **modeless fan calibration**, adds **10 MB / daily rotation + 10-file retention** to continuous session logging, cross-checks CI's **derived vs. runtime test count**, and expands the suite to **172/172 passing**.

## Critical Fixes & Hardware Safety
- **GMKtec NucBox K12 (Ryzen 7 8845HS) Matcher Regression**: Reorders `SystemHardwareInfo.MatchProfile` so exact product-name matches (`NUCBOX K12`, `NUCBOX K11`, `NUCBOX K8` / `K8 PLUS`) always precede fuzzy GMKtec CPU-number fallbacks (`H 255`, `8945`, `8845`), restoring verified writable control for 8845HS-equipped K12 units (Test #166).
- **Immutable Built-In Register Maps**: Extends `DeviceProfile` freezing from trust/capability flags to all register-map fields (`EcBaseAddress`, `EcSize`, `RegMode*`, `RegFan*`, `Reg*Temp`, `RegDcVoltsAdc`, `HasDualFans`, `UsesSuperIoControl`), with explicit `CloneForRegisterOverride()` → `FreezeRegisterMap()` strictly for user `minifancontrol.cfg` overrides (Test #166).
- **One-Time Read-Only Upgrade Notice**: Displays a single-shot notice (`ShownReadOnlyUpgradeNotice`) on `K8 Plus`, `K11`, and `EVO-X1` systems explaining read-only status pending physical verification and offering a direct Hardware Profile Report shortcut.
- **Modeless Calibration Mode Guards**: Disables `_modeButtons`, `_activateCustomBtn`, and `_customModeCombo` during active calibration sweeps and guards `ApplyMode()` / `ActivateCustomProfile()` so queued profile changes cannot silently mutate resume targets mid-sweep (Test #165).

## MQTT Reliability, Data Quality, Security & Privacy
- **Ephemeral `TestConnection()` Probe**: Publishes connection tests as non-retained JSON to `<prefix>/<node>/connection_test` without registering LWT or writing retained `online` availability / HA discovery entries — fixing stale `online` states after graceful disconnect (Test #170).
- **Sensor Validity & Estimated Power Quality**: Emits `null` for invalid CPU/GPU temperatures and invalid/unmeasured APU power alongside `cpu_temp_valid`, `gpu_temp_valid`, `ec_read_ok`, `apu_power_estimated`, and `apu_power_quality` (`"measured"` / `"estimated"`), and updates Home Assistant templates to `| default(none)` with JSON attributes on `apu_power` (Test #170).
- **Explicit TLS 1.2/1.3 & Plaintext Credential Warning**: Pins `SslProtocols.Tls12` on `.NET 4.8` (`Tls12 | Tls13` on `.NET 10.0-windows`), adds a live amber warning in `MqttSettingsDialog` and `mqtt-status` CLI when credentials are entered without TLS, and prevents silent user-scope DPAPI fallback when `MiniFanControlService` is installed.
- **Privacy Opt-In & Obsolete Discovery Cleanup**: Suppresses `active_app` process names by default behind `MqttPublishActiveApp=0` (opt-in checkbox in dialog), and publishes empty retained payloads to clear obsolete `sys_fan_rpm`/`sys_fan_pct` Home Assistant discovery entities on single-fan systems (Test #170).
- **Hardened DPAPI Config NTFS ACLs**: Restricts NTFS ACLs on any config file containing `MqttPasswordEnc=` or stored under `%ProgramData%\MiniFanControl\` strictly to `SYSTEM`, `Administrators`, and the creating user (Test #172).

## Continuous Logging, High-DPI Dialogs, CI & Documentation
- **Session Log Rotation, Retention & 1-Click Session Controls**: Adds automatic **10 MB / daily segment rotation**, **10-file retention pruning**, **Open Session Logs Folder**, and **Clear Saved Session Logs** (preserving the active log file), plus 1-click **`⏺ Start Disk Log` / `⏹ Stop Disk Log`** and **`↺ Reset Session`** buttons directly inside the **Gaming & Thermal Session Summary Report** window (Test #172).
- **High-DPI `TextBox` Scaling Fix & Exact `PerMonitorV2` Check**: Fixes `DpiScaler` skipping `TextBox` sizing at 125%–200% DPI due to WinForms' default `TextBox.AutoSize = true` (fixing narrow scrollbars/text boxes in About, Session Summary, Hardware Info, Calibration Log, and MQTT/New Mode dialogs), prevents double-DPI button measurement in `ThemedInfoDialog`, and verifies `GetThreadDpiAwarenessContext()` against `DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2` rather than assuming `E_ACCESSDENIED` means PMv2 on older Windows builds (Test #171).
- **CI Runtime Test-Count Cross-Check**: Extends `scripts/sync-version.ps1 -ExpectedTestCount` and `.github/workflows/ci.yml` to compare the regex-derived count against the live `MiniFanControl.Tests.exe` `N passed, M failed` output.
- **Accuracy & Wording Polish**: Updates OLED pixel-shift docs/tooltips to describe burn-in *mitigation* and clarifies driver-config vs. live runtime (`HKIDs` / CapFrameX) badges.

---

# Release Notes: MiniFanControl v1.7.0 (PerMonitorV2 High-DPI, MQTT & Home Assistant, OLED/Edge-Strip OSD, Session Reports, Live FSR4/FG Badges, Basic Mode, Curve JSON Sharing & 171/171 Suite)

**MiniFanControl v1.7.0** is a landmark feature, UX, and hardware-safety milestone completing every code-ready roadmap item: it adds native **`PerMonitorV2` High-DPI Scaling** for razor-sharp 4K displays, **zero-dependency MQTT 3.1.1 telemetry & Home Assistant Auto-Discovery** (shared by GUI and `MiniFanControlService`), **OLED burn-in protection + Edge Strip + Run History** upgrades to the hook-free In-Game OSD, **Gaming & Thermal Session Summary Reports + continuous CSV/JSONL disk logging**, **live AMD `HKIDs` FSR4/MLFG/MFG/RR/NRC & passive CapFrameX Frame-Generation badges**, **Basic / Advanced Dashboard Mode**, **decoupled modeless fan calibration**, **1-click versioned curve JSON sharing**, strict **hardware-profile write qualification**, and **171/171 passing automated self-tests**.

## 🛡️ Hardware Profile Qualification & Safety Hardening
- **Strict Physically-Verified Write Boundary**: Splits physically verified **`topc-ts12c`** (`BuiltInVerified`, with legacy `"ryzen-hx370-ec"` alias) from unverified **`gmktec-evox1`** (read-only), splits **`gmktec-k8plus`** (`gmktec-k8-k11` alias) and **`gmktec-k11`** into read-only profiles pending physical verification, and sets **`generic-it5570e`** read-only by default — guaranteeing only physically bench-verified models (`gmktec-k12`, `topc-ts12c`, `recoreqich-k8`) unlock active hardware writes (Test #166).
- **Burst Slew Clamping, COM Autostart & Strict SemVer 2.0.0**: Clamps sub-100 ms burst writes to `100 ms` in `ComputeSlewElapsedMs`, adds post-timeout `IsTaskRegistered` verification in `AutostartTaskManager`, enforces strict 3-part SemVer 2.0.0 parsing in `UpdateChecker.TryParseSemVer`, and extends `scripts/sync-version.ps1` to auto-derive and verify the `171/171` test count across badges and docs.

## 🖥️ Native `PerMonitorV2` High-DPI, Basic/Advanced Mode, Modeless Calibration & Curve JSON Sharing
- **Native `PerMonitorV2` High-DPI Scaling**: Upgrades from `DpiUnawareGdiScaled` to native **`PerMonitorV2`** across `.NET 4.8` and `.NET 10.0-windows` (`app.manifest`, `Program.cs`, `Ui/DpiScaler.cs`) with deterministic zero-drift 96-DPI-baseline scaling, live `WM_DPICHANGED` monitor-switch rescaling across `MainForm`, `OsdStudioControl`, and all 7 dialogs, DPI-scaled custom-painted tiles/sliders/canvases, and `GraphicsUnit.Pixel` In-Game OSD fonts (Test #171).
- **Basic / Advanced Dashboard Toggle & Decoupled Modeless Calibration**: Adds a 1-click **`◉ Basic` / `✦ Advanced`** header switch collapsing the UI to 3 large hero tiles + prominent **`🎯 Calibrate Fans (3-Pass)`** and **`✨ Auto-Tune`** controls, and converts calibration & setup dialogs into minimizable modeless windows so **Live Trend**, **Live Perf**, and **Fan Curve** graphs stay fully interactive and stream live calibration samples (Tests #164–#165).
- **1-Click Versioned Curve JSON Sharing (`profiles/curves/`)**: Adds **`⬇ Import`** / **`⬆ Export`** buttons using strict `schemaVersion: 1` JSON with automatic local anti-stall floor clamping, 3 starter community curves, and CI-gated `minifan-helper.exe validate-curves` (Test #163).

## 🎮 OLED/Edge-Strip In-Game OSD, Live FSR4/FG Badges & Session Reports
- **OLED Burn-In Protection, `⬌ Edge Strip` Layout & In-Overlay Run History**: Adds a 1-click **`OLED Safe`** preset, **`OLED Low-Lum Mode`**, **60s orbital `±2 px` Pixel Shift**, full-width top/bottom **`⬌ Edge Strip`** layout, edge-clamped Digital Foundry chart labels, and a compact **`Run History (Last 3)`** mini-table (Test #169).
- **Live AMD `HKIDs` FSR4/FG & Passive CapFrameX Frame-Gen Badges**: Adds 100% hook-free per-game detection of **`FSR4`**, **`FSR4 FG`**, **`FSR4 MFG`**, **`FSR4 RR`**, and **`NRC`** via `HKCU\Software\AMD\HKIDs` plus passive read-only reading of CapFrameX's Vulkan (`CFG1`) and D3D V2 (`CHS1`) shared-memory channels (`DLSS FG`, `XeSS FG`, `FSR FG`) (Test #167).
- **Gaming & Thermal Session Summary Reports & Continuous Disk Logging**: Adds automatic per-game **Run History**, thermal-throttle / ≥90°C event counters, an in-app **Session Summary Report** viewer/exporter (`.txt` / `.json`), buffer JSONL export, and 1-click continuous **CSV / JSONL** disk logging (Test #168).

## 📡 Zero-Dependency MQTT 3.1.1 Telemetry & Home Assistant Auto-Discovery
- **Opt-In Read-Only Homelab & Service Bridge**: Ships a zero-dependency outbound-only MQTT 3.1.1 publisher (`Core/MqttTelemetryPublisher.cs`) with optional **TLS**, **Windows DPAPI** encrypted password storage (`MqttPasswordEnc=dpapi:...`), LWT `online`/`offline` availability, retained **Home Assistant Auto-Discovery** (up to 16 `sensor` & `binary_sensor` entities under one device card), a themed **`📡 MQTT & Home Assistant...`** dialog with `🔌 Test Connection`, `MiniFanControlService` live config hot-reload, and `mqtt-status` / `mqtt-test` CLI commands (Test #170).

---

# Release Notes: MiniFanControl v1.6.1 (External Profile Trust Boundary, Defender-Clean COM Autostart, Non-Activating In-Game OSD, KTHIN K8 Calibration & 162/162 Suite)

**MiniFanControl v1.6.1** is a security, hardware-safety, and in-game UX hardening release: it closes the **external hardware-profile trust boundary** with frozen capabilities and an application-owned EC MMIO allowlist, replaces `schtasks.exe` with **Defender-clean native Task Scheduler 2.0 COM autostart**, makes the **in-game OSD overlay & right-click menu non-activating** (so tuning the overlay never kicks you out of your game), hardens **KTHIN K8 high-RPM calibration**, adds **0-RPM idle tuning guidance**, upgrades **runtime fan-stall protection & auxiliary sensor TTLs**, and expands the automated safety suite to **162/162 passing**.

## 🛡️ Hardware-Profile Trust Boundary, Safety & Watchdog Hardening
- **Fail-Closed External Profile Trust & Application-Owned MMIO Allowlist**: Introduces `ProfileTrustLevel` (`Unknown`, `UserCreated`, `CommunityExternal`, `BuiltInVerified`) and freezes `DeviceProfile` capability properties (`IsReadOnly`, `IsVerified`, `TrustLevel`) so external `profiles/*.json` files and diff-generated profiles always stay fail-closed read-only (ignoring self-asserted `isReadOnly`/`isVerified` JSON flags). `NativeInpOut.RegisterAllowedEcMmioWindow` now enforces a strict application-owned EC MMIO allowlist (`0xFE0B0400`, ≤ `0x100`) gated behind `Profile.AllowsActiveWriteControl` (Test #162).
- **Exact KTHIN K8 Allowlist, 30 s Aux Sensor TTLs, Sustained Stall Hold & Stopwatch Slew**: Restricts `recoreqich-k8` to an exact verified-SKU match (keeping unverified `"K8 Pro"`/`"K8 Plus"`/`"KTHIN K8S"` variants fail-closed), adds 30 s freshness TTLs (`NvmeSampledUtc`/`DdrSampledUtc`) with UI `[Stale]` badges and a `≥ 85 °C` APU chassis assist floor (`APU - 15 °C`) on Fan 2, upgrades runtime fan-stall protection to sustained `100%` hold + `80%` paired-fan compensation + 60 s re-alerts until RPM recovers, switches acoustic slew-rate steps to `Stopwatch` elapsed wall time, and makes `AppSettings.LoadFromPath` atomic before `.bak` fallback (Test #161).
- **`WatchdogHost` & External Failsafe Latch Coordination**: Extracts watchdog lifecycle into `WatchdogHost`, pulses heartbeats from the healthy unpaused `HardwareWorker` loop, and signals `MiniFanControl_Failsafe_<pid>` so `FanControllerService` immediately latches read-only if an external watchdog BIOS Auto restore fires (Test #160).

## ⚙️ Defender-Clean COM Autostart, KTHIN K8 Calibration & 0-RPM Tuning Guidance
- **Native Task Scheduler 2.0 COM Autostart**: Replaces `schtasks.exe` and Startup `.bat` scripts with in-process `Schedule.Service` COM registration (eliminating Windows Defender LOLBin false positives, fixing over-the-shoulder UAC desktop-user targeting via `WTSQuerySessionInformationW`, and preventing split-token Admin LUA failures) (Test #158).
- **KTHIN K8 High-RPM Calibration & ACPI EC Contention Fixes**: Raises valid tachometer ceiling to `9400 RPM` (preserving `8000` stop sentinel and `9489+` rollover spike rejection), adds an `+8s` high-RPM settle window, adds cooperative quiescent `IBF|OBF|BURST` ACPI EC waiting at 2 Hz calibration cadence, and keeps modal calibration watchdog heartbeats alive.
- **0-RPM & Idle-Load Fan Tuning Guidance**: Adds clear amber warnings and live non-blocking `EvaluateTuningLoadAdvisory()` checks across Setup Assistant, Fan Calibration, Auto-Tune, menus, and CLI `calibrate` so users know fans briefly drop to 0 RPM during tuning and are advised to calibrate at idle (Test #159).

## 🎮 Non-Activating In-Game OSD, Layout Polish & Supply-Chain Pinning
- **Non-Activating In-Game OSD Overlay & Right-Click Menu**: Adds `WS_EX_NOACTIVATE` + `MA_NOACTIVATE` across `CapFrameXOverlayForm`, its right-click `NonActivatingContextMenuStrip`, and all child submenus so dragging or right-clicking the overlay never steals foreground focus or alt-tabs running games.
- **OSD Grid/Trend Polish & RAM/NVMe Tile Shortcut**: Fixes `▲100%` right-edge clipping in the 12C/24T CPU Cores & Threads grids, raises the 1080p Full Audit `TREND` auto-fit floor (`≥ 48–52 px`), and makes clicking the **RAM (DDR5)**, **NVMe**, or **SYS FAN** telemetry tiles a second time jump directly to the **Sys Fan** curve tab.
- **Full SemVer 2.0.0 Prerelease Precedence & CI Supply-Chain Pinning**: Upgrades `UpdateChecker` to full SemVer 2.0.0 §11 prerelease ordering, pins all CI actions/tools (`SignPath v3.2`, `actions/checkout v7.0.1`, `dotnet-coverage 17.14.2`, `Inno Setup 6.7.1`) with job-scoped permissions, moves `SoakTestRunner.cs` under `Tests\`, and verifies **162/162 passing tests**.

---

# Release Notes: MiniFanControl v1.6.0 (Zero-Stutter Async Telemetry, KTHIN K8 Verified Support, Dedicated RAM/NVMe Sys Fan Control, Per-Game OSD Presets, 6 Languages & 157/157 Suite)

**MiniFanControl v1.6.0** is a major stability, performance, and hardware-safety release: it eliminates **500 ms+ NVMe/SMBus/UI polling stutters** across all PCs, adds verified native EC support for the **KTHIN K8 (Ryzen AI 9 HX PRO 370)**, decouples the **Sys Fan** to track the hottest of **both DDR5 RAM sticks & both NVMe SSDs**, ships **Per-Game OSD Presets**, **6 community translation packs**, **acoustic slew-rate limiting**, **headless AI/LLM switching**, a **resource leak soak gate**, and expands the automated test suite to **157/157 passing**.

## ⚡ Zero-Stutter Telemetry & Dedicated RAM/NVMe Sys Fan Control
- **Device-Independent Stutter Elimination**: Moves NVMe SMART IOCTLs (`stornvme.sys` APST wake stalls up to ~530 ms every 3 s), DDR5 SMBus PIIX4 reads, and Radeon settings refreshes off the `HardwareWorker` loop onto single-flight background `ThreadPool` refreshes (10 s SMART throttle), adds a **500 ms ACPI EC poll throttle** + **3-sample median tachometer spike filter**, makes `Win11VisualStyle` button styling idempotent (eliminating ~140 Win32 button invalidations/sec at 10 Hz), and throttles `Shell_NotifyIconW` tray tooltip IPC to 3 s (Tests #155–#156).
- **Dedicated Sys Fan `max(RAM Stick 1/2, NVMe 1/2)` Tracking**: `FanControllerService.ResolveSysThermalSource()` now drives Fan 2 (the RAM/NVMe compartment blower) from the hottest valid measured temperature across **both DDR5 SO-DIMM sticks** and **both NVMe SSDs** — preventing CPU-only stress loads from needlessly ramping the Sys Fan while keeping both `≥ 90 °C` emergency tripwire protection and APU fallback when no RAM/NVMe sensor exists. Syncs the Sys Fan curve crosshair and tile badge (`• RAM xx°C` / `• NVMe xx°C`) and aligns DDR5 RAM tile color thresholds to realistic SO-DIMM limits (**65 °C amber / 75 °C red**) (Test #157).
- **Verified KTHIN K8 (`recoreqich-k8`) Profile**: Adds bench-verified native IT5570E EC (`0x31`–`0x38`, `0x70`) dual-fan and BIOS Power Mode support for the **KTHIN K8** (AMD Ryzen AI 9 HX PRO 370 / Radeon 890M), keeping unverified boards fail-closed in `unknown-safe`.

## 🛡️ Layered Safety, Concurrency & Parser Hardening
- **Crash, Shutdown & Runtime Stall Protections**: Crash handlers now stop, inhibit, and latch `FanControllerService` read-only *before* restoring BIOS Auto; shutdown follows a strict write-inhibit → worker-stop → verified BIOS Auto → watchdog-last sequence; `Profile.IsReadOnly` is immutable behind per-call `HardwareWriteAuthority`; EC contention falls through to fresh silicon temps with a `5 °C` cold-room sensor floor and staleness failsafe; and **runtime fan-stall detection** escalates active stalled fans to 100% while distinguishing disconnected tachometers (Tests #138–#143).
- **Centralized `SafetyPolicy`, `.bak` Config Recovery & Hardened `SimpleJson`**: Consolidates thermal/control limits in `SafetyPolicy`, separates pure `AppSettings.Load` from side effects with automatic `.cfg.bak` recovery and `ConfigSchemaVersion=2`, and hardens `SimpleJson` with a 64 KB cap, duplicate-key rejection, and `NaN`/`Infinity` guards (Tests #144–#147).

## 🎮 Per-Game OSD Presets, Acoustic Slew-Rate, Headless AI & 6 Languages
- **Acoustic Slew-Rate Limiting, Minimized Safety Alerts & Headless AI Switching**: Adds tripwire-exempt acoustic ramp-rate smoothing, rate-limited tray alerts when minimized, and throttled detection for headless local-LLM servers (`ollama.exe`, `lmstudio.exe`, `llama-server.exe`) (Tests #148–#151).
- **Per-Game OSD Presets & 6 Community Translation Packs**: Extends `WorkloadRule` with an optional 4th `osdPreset` field (auto-switching OSD layout on game launch and restoring your baseline on exit), ships 6 validated `lang/*.json` packs (`de`, `fr`, `es`, `zh`, `ja`, `ko`), adds an optional Ko-fi support link in `Tools & Drivers`, and gates CI with `minifan-helper.exe soak`, `.NET` analyzers, and `.NET 10` Cobertura coverage across **157/157 passing tests** (Tests #152–#154).

---

# Release Notes: MiniFanControl v1.5.0 (HVCI DDR5 SPD5118 Telemetry, Hybrid CPU Cores/Threads OSD, S0ix Hardening, K12 BIOS 2.07 & 137/137 Suite)

**MiniFanControl v1.5.0** brings **HVCI-safe dual-DIMM DDR5 SPD5118 thermal telemetry & live `ΔT` spreads**, compact multi-column **CPU Cores & CPU Threads OSD grids with automatic hybrid Zen5/Zen5c & Intel P/E badges**, a merged **`Pwr / Fan` Power Mode OSD row**, deep **Windows 11 Modern Standby (S0ix) fan protection & duty-drift self-correction**, **GMKtec NucBox K12 BIOS 2.07 / EC v2.02** support, **ADREAMER AriesBox 10 IT5570E** scanner hardening, **SignPath Foundation CI code-signing readiness** with full PE `VersionInfo` metadata, and **137/137 passing automated safety tests**.

## 🔥 Deep Silicon Telemetry & Hybrid In-Game OSD Grids
- **Direct HVCI-Safe DDR5 SPD5118 Dual-DIMM Thermal Sensing (`SmbusPIIX4.bin`)**: Bundles the official signed, SHA256-pinned `SmbusPIIX4.bin` module with fail-closed read-only SMBus access restricted strictly to JEDEC SPD5118 hub addresses (`0x50..0x57`) and volatile mode registers (`0x00..0x7F`). Fixes JEDEC JESD300-5 11-bit signed `0.25 °C/LSB` decoding, auto-discovers all active DIMM slots (`0x50+0x51`, `0x50+0x54`, etc.), and synchronizes via `Global\Access_SMBUS.HTP.Method` for flicker-free HWiNFO64 coexistence and exact live `ΔT` spreads (Test #133).
- **Compact Multi-Column CPU Cores & CPU Threads OSD Grids with Hybrid Badges**: Native `GetLogicalProcessorInformationEx` + `NtQuerySystemInformation(8)` per-core/per-thread load telemetry (zero WMI/PDH overhead) paired with optional HVCI-safe PawnIO `AMDFamily17.bin` read-only `APERF/MPERF` active boost clocks. Automatically detects Windows `EfficiencyClass` hybrid topologies (`Zen5`/`Zen5c`, `Zen4`/`Zen4c`, Intel `P`/`E`) to render color-coded header legends, `p`/`c`/`e` suffixes, edge pips, sparklines, and Min/Max/Avg stats across both Vertical and Horizontal OSD layouts (Tests #134, #136).
- **OSD Power Mode & Combined `Pwr / Fan` Row**: New independent **Power Mode (Win/BIOS)** OSD toggle (`OsdShowPowerMode`, default on) that merges cleanly with Fan Mode as `Pwr / Fan` (e.g., `Bal / AutoTune`) without adding vertical clutter (Test #135).

## 🛡️ Modern Standby (S0ix) Hardening, Hardware Profiles & UI Polish
- **Modern Standby (S0ix) Screen-Sleep & Dark-Wake Protection**: Registers `GUID_CONSOLE_DISPLAY_STATE` and `PowerRegisterSuspendResumeNotification` lifecycle hooks, enforces polarity-synced `ApplySafeSuperIoFallback()` across transient `0xFF` reads, guards against stale queued `OnPowerResume` callbacks, prevents `WatchdogSupervisor` sleep-gap false trips, and auto-corrects Super I/O `0x6B`/`0x73` duty drift if motherboard BIOS/EC overwrites fan duty during dark wakes (Tests #130, #132).
- **GMKtec NucBox K12 BIOS 2.07 / EC v2.02 & ADREAMER AriesBox 10 IT5570E Hardening**: Adds verified K12 BIOS 2.07 / EC v2.02 DMI matching & Smart Fan Table (`0xA0..0xAB`) support, hardens `adreamer-ariesbox10` fail-closed read-only safety with `0x00FF`/`0xFFxx` ACPI EC tachometer timeout filtering, and adds the read-only `minifan-helper.exe it5570-scan` I2EC scanner (Tests #129, #131, #137).
- **Clearer Thermal Throttling UI Copy**: Replaces alarmist "Emergency" thermal labels in the UI with accurate **Thermal Throttling** wording.

## 🔐 Supply-Chain Hygiene & SignPath Code-Signing Readiness
- **Full PE `VersionInfo` Metadata & SignPath Foundation CI Pipeline**: Adds `Properties/AssemblyInfo.cs` and Inno Setup `VersionInfo*` metadata across `MiniFanControl.exe`, `minifan-helper.exe`, and `MiniFanControl-Setup-v1.5.0.exe`, wires SignPath Foundation Authenticode signing + `Get-AuthenticodeSignature` verification into `.github/workflows/ci.yml`, publishes our [Code Signing & Privacy Policy](SECURITY.md#code-signing-policy), and isolates simulated `GetStatus` from host sensors across **137/137 passing tests**.

---

# Release Notes: MiniFanControl v1.4.0 (Win11 UI Modernization, True BIOS `Reset Auto`, OSD Studio Sync, Modular Architecture & 128/128 Suite)

**MiniFanControl v1.4.0** delivers a major Windows 11 UI & OSD Studio overhaul, faithful **True BIOS Fan Curve Restoration** on `Reset Auto`, an opt-in **Privacy-First GitHub Update Checker**, a cleaner **6-module architecture**, a critical WinForms menu crash fix, and an expanded **128/128 automated safety & regression test suite**.

## 🎨 Modern Win11 UI, OSD Studio Workflow & In-Game OSD Polish
- **Custom `ModernSlider` & Unified `ThemePalette` Dialogs**: Replaced legacy Win32 trackbars with a double-buffered `ModernSlider` featuring an amber **Anti-Stall Floor** rail zone & threshold notch with live drag value pill, native dark-mode scrollbars/checkboxes/comboboxes, thermal hero temperature color ramps, and unified theming across `FanCalibrationDialog`, `KernelDriverDialog`, and `ThemedInfoDialog`.
- **OSD Studio Presets & Bidirectional Menu Sync**: Added 4 one-click OSD presets (`Minimal FPS`, `Compact Gaming`, `Digital Foundry`, `Full Audit`), 5 category filter pills, live bidirectional sync with the dark-themed overlay context menu, `All` / `Temps` / `Cool` + Shift+Click Solo filters and `TIMELINE PAUSED` banner in `LiveTelemetryCanvas`, plus `Ctrl+Z` undo and inline legend in `FanCurveCanvas`.
- **In-Game OSD Readability Refinements**: Single-line `TREND` header with compact color dots and clamped right-edge endpoint badges, stronger dark chart backing over bright HUDs, cleaner DF corner frametime `0` tick clearance, inset live `FPS` pill, flush `NPU` alignment, subtle alternating row striping, and padded Radeon/Ryzen pills.

## 🛡️ True BIOS Restoration (`Reset Auto`), Stability & Sensor Hardening
- **True BIOS Fan Curve & Mode Restoration (`BiosFanStateSnapshot`)**: Snapshots untouched IT8613E Super I/O SmartGuardian registers (`0x15..0x17`, `0x63/0x6B/0x73`) and initial EC BIOS mode (`RegModeStatus`) before MiniFanControl's first fan override. Clicking **`Reset Auto`** faithfully restores your motherboard's native/custom BIOS fan curve and enters a true hands-off **`✓ BIOS Auto`** state (without overwriting BIOS control 1 second later, while keeping the ≥90°C emergency tripwire armed) (Test #127).
- **WinForms Menu Crash Fix (`SafeDisposeContextMenuDeferred`)**: Fixed an `ObjectDisposedException` crash in WinForms' `ModalMenuFilter` when toggling menu items that rebuild `Tools & Drivers`, Theme picker, tray, or canvas context menus by closing the old menu while alive and deferring `Dispose()` via `BeginInvoke` (Test #128).
- **ETW Kernel Event-ID Filtering & Sensor Hardening**: Added Win64 `ENABLE_TRACE_PARAMETERS` / `EVENT_FILTER_DESCRIPTOR` kernel event-ID filtering for lower ETW overhead, filtered WebView2 & AI host processes (e.g. Unsloth Studio) from active game detection, guarded hidden OSD click-through locks against resurrecting stale windows, and added SMBus DDR5 SPD 30 s backoff on missing DIMM slots (Tests #124–#125).

## 🚀 Distribution Readiness & Modular Architecture
- **Privacy-First Update Checker & Winget Automation**: Added on-demand **`↻ Check for Updates (GitHub Releases)...`** in `Tools & Drivers ▾` with strict SemVer parsing and fail-closed official URL sanitization (zero background telemetry) (Test #126), plus [ROADMAP.md](ROADMAP.md) and `scripts/generate-winget-manifest.ps1`.
- **6-Module Architecture Cleanup**: Extracted `Core/CliCommandRunner.cs`, `Ui/OsdStudioControl.cs`, `Ui/TelemetryTileControl.cs`, `Hardware/Ddr5SpdSensor.cs`, `Hardware/BiosFanStateSnapshot.cs`, and shared `Telemetry/DfGraphMath.cs` (~3,550 net lines trimmed across original partials, ~155 fewer fields on `MainForm`, and fixed a per-toggle GDI `Font` leak) while preserving strict C# 5 `.NET 4.8` + `.NET 10.0-windows` parity and **128/128 passing tests**.

---

# Release Notes: MiniFanControl v1.3.1 (Stabilization, Security Hardening, Build Provenance Attestations & 123/123 Suite)

**MiniFanControl v1.3.1** is a dedicated stabilization, security-hardening, and UX polish release built directly on `v1.3.0` — closing every remaining fail-open path, adding **GitHub Build Provenance Attestations** to release artifacts, slimming the shipping GUI binary, and expanding the automated regression suite to **123/123 passing** across both `.NET 4.8` and the new standalone `.NET 10.0-windows` test assembly.

## 🛡️ Security & Supply-Chain Hardening
- **SHA256-Pinned PawnIO `.bin` Modules**: Enforces per-module SHA256 allowlists (`LpcIO.bin`, `LpcACPIEC.bin`, `AMDFamily17.bin`) before loading bytecode into `PawnIO.sys`, blocking tampered blobs and cross-module swap attacks fail-closed (Test #122).
- **Legacy `WinRing0` Hard-Gated Off by Default (`CVE-2020-14979`)**: Requires explicit opt-in (`AllowLegacyWinRing0=1` or `MINIFAN_ALLOW_WINRING0=1`), and removes legacy `inpoutx64.dll` from the git repository root so clones remain 100% Defender-clean.
- **Fail-Closed `Local\` Mutex Write Barrier & `TryReadPhysicalByte`**: Blocks live EC/Super I/O writes whenever `Global\Access_EC` degrades to `Local\` (plus surfaces a UI warning banner), replaces `0xFF` sentinel physical reads with `TryReadPhysicalByte(out byte)`, and fixes the fail-open single-instance guard.
- **Verifiable Build Provenance & Optimized Lean GUI**: Official release ZIP, Inno Setup installer, and `SHA256SUMS.txt` are now cryptographically attested via `actions/attest-build-provenance`. Standalone builds compile with `/optimize+ /debug-` and exclude `Tests/*.cs` from shipping `MiniFanControl.exe` (~145 KB smaller).

## ✨ UX, CLI & Architecture Polish
- **Live System Tray Power / BIOS Power Mode Submenu**: Right-clicking either taskbar temperature icon now lets you switch **Silent / Balanced / Performance** directly with live checkmarks synced to the header bar and Windows Power Mode.
- **Clear Hover Tooltips & Calibration Dialog Fixes**: Added plain-English hover tooltips across **Tools & Drivers ▾** clarifying **Background Service Mode** vs. **Minimize to Tray** vs. **Exit Safety**, and fixed duplicate `%` signs & label clipping in the calibration dialog.
- **CLI JSONL Streaming & Strict Versioned JSON**: Added `minifan-helper.exe status --stream --interval 1000` for Grafana/Telegraf/`jq` pipelines, strict `SimpleJson.ParseFlatObjectStrict` (`System.Text.Json` on `.NET 10`), schema-versioned profiles, extracted `TrayIconRenderer` / `CurveProfileCatalog`, and `Tests/MiniFanControl.Tests.csproj` (Test #123).

### Hardware Regression Note
- Live-verified on **TOPC TS-12C (Ryzen AI 9 HX 370 / ITE IT8613E @ `0x0A30` + PawnIO v2.0.0, Windows 11 HVCI ON)**: 3-pass calibration (`[18%, 18%, 18%]` APU → 20% floor / 3183 RPM; `[18%, 20%, 18%]` Sys → 22% floor / 3040 RPM), Xmas Edition UI + live OSD in *Ori and the Blind Forest*, live Adrenalin 26.11.2 `FSR` pill, Background Service Mode (~3.5 MB RAM), and live-synced tray Power Mode.

---

# Release Notes: MiniFanControl v1.3.0 (Low-RAM Background Service Mode, HVCI-Native PawnIO, S0ix Self-Healing, Xmas Edition Theme & 121/121 Suite)

**MiniFanControl v1.3.0** is a landmark reliability, security, and polish release delivering **1-click Low-RAM Background Service Mode** (~3.5 MB active memory, closing [Issue #2](https://github.com/kaiserc/MiniFanControl/issues/2) — thank you `@gemignani`!), **out-of-the-box Windows 11 HVCI-compatible PawnIO** with bundled signed modules and guided zero-restart onboarding, **Modern Standby (S0ix) Super I/O self-healing**, live **Adrenalin 26.x `AMD FSR Upscaling`** OSD pill detection, a **White / Black / Red Xmas Edition Theme**, external `profiles/*.json`, automatic game/AI workload switching, native NVIDIA NVML desktop telemetry, and **121/121 passing automated tests**.

## ✨ Highlights in v1.3.0
- **Low-RAM GUI Background Service Mode (Closes [#2](https://github.com/kaiserc/MiniFanControl/issues/2))**: Enable **`⚙ Enable Background Service Mode (Zero-UI / Boot Autostart)...`** in `Tools & Drivers` (or during Setup) to run `MiniFanControlService` at Windows boot *before login* at **~3.5 MB Task Manager memory / 0% CPU**. Uses a shared config file (`%ProgramData%\MiniFanControl\minifancontrol.cfg` for Program Files installs), hot-reloads edits live, automatically pauses when you open the GUI to tune curves, and seamlessly resumes with zero fan blip when you close the GUI (Tests #116, #119).
- **HVCI-Native PawnIO Out of the Box & Cleaner Releases**: Bundles official EV-signed `LpcIO.bin`, `LpcACPIEC.bin`, and `AMDFamily17.bin` modules with full `LpcIO` BAR discovery (`ioctl_find_bars`), direct `\\?\GLOBALROOT\Device\PawnIO` IOCTL fallback, and a guided zero-restart onboarding dialog (`KernelDriverDialog`). Removes legacy `inpoutx64.dll` from default release packages to eliminate Defender/SmartScreen warnings while keeping optional SHA256-pinned manual drop-in support (Tests #102, #112, #117–#118).
- **Modern Standby (S0ix) Super I/O Self-Healing**: Detects Windows 11 S0ix wake gaps and `0xFF` Super I/O read-backs automatically, re-probing IT8613E LDN4 + PawnIO BARs cleanly instead of latching Read-Only failsafe after sleep (Test #120).
- **❄️ White / Black / Red Xmas Edition Theme**: New **`❄ Theme: Xmas`** featuring a crisp snow-white canvas, jet-black typography & borders, festive crimson accents, subtle vector snowflakes, a custom 3D Xmas Mini-PC logo, and a matching White/Black/Red In-Game OSD preset (Test #121).
- **Live Adrenalin 26.x `FSR` Pill, External `profiles/*.json`, Auto Workload Switching & NVIDIA NVML**: Detects live `AMD FSR Upscaling` (`UMD\FsrOverride`), adds drop-in JSON hardware profiles, per-game / AI-LLM profile switching, WHQL `nvml.dll` desktop GPU sensors, and expands the modular test suite to **121/121 passing** with `/warn:4` enforced across `.NET 4.8` and `.NET 10.0-windows`.

---

# Release Notes: MiniFanControl v1.2.2 (Native Windows ETW Display Latency, Desktop GPU OSD Polish & 101/101 Suite)

**MiniFanControl v1.2.2** adds **100% hook-free native Windows ETW Display Latency & Flip Mode monitoring** (`Microsoft-Windows-DXGI` + `Microsoft-Windows-DxgKrnl` — the same kernel event stream used by Intel PresentMon and CapFrameX), integrates **Desktop GPU & Read-Only OSD polish** with upward frametime scaling and responsive layout improvements, and crosses the **101/101 passing automated tests** milestone on both `.NET 4.8` and `.NET 10.0-windows`.

## ✨ Highlights in v1.2.2
- **Native Hook-Free Windows ETW Display Latency (`Display Latency (ETW)`)**: Measures true `Present() → Scan-out` display latency (`ms`), render latency, and Flip Mode (`MPO Flip` / `Indep. Flip` / `Composed`) across DX11/DX12/Vulkan games with zero game injection and zero extra DLLs—and automatically provides native FPS, Frametime, 1% & 0.1% Lows even when RTSS isn't running (Tests #100–#101).
- **Live Latency Across OSD, `Live Perf` & CLI**: Displays `LAT: xx.xms` in the DF Corner / FPS overlay header and OSD strip (toggleable in OSD Studio & context menu), adds color-coded `Lat: xx.xms (MPO Flip)` badges and hover HUD readouts to `Live Perf`, adds `minifan-helper.exe latency [--demo]`, and exposes latency fields in `status` JSON.
- **Desktop GPU / Read-Only OSD Polish & Responsive Layout**: Distinguishes discrete `GPU` vs `iGPU`, uses crisp ASCII `(HS xx°)` hotspot labels, hides inactive fan/mode rows in Read-Only mode, tracks 1% Low history with consistent frametime resolution, refines upward frametime scaling, and polishes responsive layout geometry (Test #99).
- **101/101 Automated Safety & Telemetry Tests**: All **101** automated self-tests pass on both `.NET 4.8` and `.NET 10.0-windows`.

---

# Release Notes: MiniFanControl v1.2.1 (High-DPI GDI Scaling & Clean Desktop Read-Only Mode)

**MiniFanControl v1.2.1** fixes high-DPI text/layout clipping on 125%–250% (1440p/4K) Windows displays and polishes the **Safe Read-Only Monitoring** experience on unverified desktop motherboards, expanding the automated test suite to **98/98 passing**.

## ✨ Highlights in v1.2.1
- **Crisp High-DPI Scaling on 4K & Scaled Desktop Monitors**: Enabled Windows 10/11 System Enhanced GDI Scaling (`app.manifest` + `HighDpiMode.DpiUnawareGdiScaled`) with fixed section-card geometry and scrollbar-aware initial sizing, fixing clipped/overlapping text in telemetry cards, buttons, live graphs, `SetupAssistantDialog`, and the OSD overlay (Test #98).
- **Zero Failsafe Spam on Desktop / Unverified Hardware (`unknown-safe`)**: `FanControllerService` now cleanly skips EC/fan writes on inherently read-only unverified profiles instead of accumulating write failures and triggering an `Escalated failsafe` banner (Test #97).
- **Clean Read-Only Monitoring UX**: Suppresses the automatic Mini PC calibration wizard popup on read-only hardware, hides unusable EC `BIOS:` header buttons, disables manual fan write controls, and accurately reports `Read-Only` across the header, fan tiles, tabs, OSD, and status bar.

---

# Release Notes: MiniFanControl v1.2.0 (PawnIO HVCI Driver, Windows 11 Visual Polish, Anti-Cheat Auto-Pause & Headless Daemon)

**MiniFanControl v1.2.0** is a major feature and visual polish release introducing native **PawnIO (`PawnIOLib`)** HVCI-compatible driver support, **Windows 11 DWM** dark/themed titlebars and sleek rounded card chrome, opt-in **Anti-Cheat Safe Auto-Pause** (EAC / BattlEye + Vanguard detection), a zero-UI **Headless Background Daemon** (`minifan-helper.exe daemon`), upgraded **1-Click Sanitized GitHub Hardware Profile Submission**, smooth **`Live Perf` FPS curve parity** with the Digital Foundry overlay, and **96/96 passing tests** on both `.NET 4.8` and `.NET 10.0-windows`.

## ✨ Highlights in v1.2.0
- **Native Windows 11 DWM Visual Polish & Smooth `Live Perf` Parity**: Zero-dependency `dwmapi.dll` theming matches the Windows 11 titlebar, text, rounded corners, and window border to Dark, Light, AMD Radeon, and Afterburner themes alongside sensor-tinted telemetry card sheens, crisp hairline card/button borders, hover/press feedback, and smooth Gaussian-averaged FPS curves on the `Live Perf` tab matching the DF Corner overlay (Tests #95–#96).
- **PawnIO (`PawnIOLib`) HVCI-Compatible Driver Backend**: Detects and loads EV-signed `PawnIOLib.dll` + signed `LpcIO.bin` / `LpcACPIEC.bin` modules as Priority 0 so Windows 11 users can keep Core Isolation / Memory Integrity enabled, while preserving fail-closed port whitelisting and seamless fallback to SHA256-pinned `InpOut64` / `WinRing0` (Test #91).
- **Opt-In Anti-Cheat Safe Auto-Pause**: New `🎮 Auto-Pause for Anti-Cheat (EAC / BattlEye)` toggle in `Tools & Drivers` strictly restores BIOS Auto / Safe Super I/O Fallback *before* unloading legacy kernel drivers while an anti-cheat is active (never unloading EV-signed PawnIO), and seamlessly resumes fan curves once the game closes (Test #92).
- **Headless Background Daemon (`minifan-helper.exe daemon`)**: Run full curve regulation, anti-stall clamping, 90°C thermal tripwire, and sleep/resume protection with zero GUI/GDI+ footprint for 24/7 servers and local LLM hosts (Test #93).
- **Upgraded 1-Click Hardware Profile Submission**: Generates a PII-sanitized JSON payload + pre-filled GitHub New Issue URL directly from `Tools & Drivers` or `minifan-helper.exe submit-report` (Test #94).

---

# Release Notes: MiniFanControl v1.1.3 (Super I/O Dynamic PWM Polarity, Native Windows Power Mode Bar & Calibration Fix)

**MiniFanControl v1.1.3** brings major reliability and control improvements for **ITE IT8613E Super I/O** Ryzen Mini PCs (such as the TOPC TS-12C / Ryzen AI 9 HX 370): live `Reg 0x14` Bit 7 (`PWM_POL`) polarity tracking across cold-boot and Modern Standby sleep/resume transitions, a native Windows 11 **`Power:`** mode bar (`Silent` / `Balanced` / `Perf`) synced via `powrprof.dll`, reliable 3-pass calibration for non-zero floor blowers, and **90/90 passing tests** on both `.NET 4.8` and `.NET 10.0-windows`.

## ✨ Highlights in v1.1.3
- **Dynamic IT8613E `Reg 0x14` PWM Polarity Tracking**: On IT8613E boards where cold BIOS POST sets `Reg 0x14 = 0xC7` (Active-High) while Modern Standby leaves `Reg 0x14 = 0x40` (Active-Low), MiniFanControl now reads Bit 7 dynamically on every duty encode/decode and 35% safe fallback—eliminating reversed fan speeds after sleep/resume—backed by a Pass 1 calibration auto-flip safety net (Test #89).
- **Native Windows Power Mode Bar on Super I/O Platforms**: Super I/O boards now get a safe **`Power: [🌙 Silent] [⚖ Balanced] [⚡ Perf]`** header switcher bound 1:1 to Windows 11 `Best Power Efficiency`, `Balanced`, and `Best Performance` power overlays (`powrprof.dll`), keeping EC **`BIOS:`** switching intact on IT5570E boards and automatically adapting `✨ Auto-Tuned` curves (Test #90).
- **Super I/O Calibration & Non-Zero Floor Blower Support**: Calibration now uses `0%` stop duty on Super I/O boards, latches verified tachometer channels so stopped secondary fans never mirror Fan 1's RPM, and recognizes settled non-zero hardware blower floors (e.g., ~320 RPM) cleanly without hitting thermal safety aborts (Test #88).
- **90/90 Automated Tests & 6/6 Hardware Matrix**: Expanded the suite to **90/90 passing** across `.NET 4.8` and `.NET 10.0-windows` alongside `6/6` Hardware Validation Matrix coverage.

---

# Release Notes: MiniFanControl v1.1.2 (Unified Manual Floor Clamp, Physical Memory Allowlist & SHA-Pinned CI)

**MiniFanControl v1.1.2** closes the final defense-in-depth hardening items: unified GUI + CLI anti-stall clamping inside `FanControllerService`, a strict physical-memory allowlist with an EC-only write barrier in `NativeInpOut`, hardened `LoadLibraryEx` search flags, SHA-pinned GitHub Actions, a 5-file modular split of `CapFrameXOverlayForm`, and **87/87 passing tests** on both `.NET 4.8` and `.NET 10.0-windows`.

## 🔒 Highlights in v1.1.2
- **Unified GUI + CLI Anti-Stall Floor Clamp**: `FanControllerService.ApplyManualFan()` now enforces the calibrated minimum spin floor identically across both GUI sliders and CLI `fan`/`fan1`/`fan2` (with an explicit override flag for `--force`), snapping GUI sliders cleanly to the floor when clamped (Test #86).
- **Physical Memory Allowlist & EC-Only Write Barrier**: `NativeInpOut.IsPhysicalMemoryRangeAllowed()` restricts `MapPhysToLinSafe()`, `ReadPhysicalByteSafe()`, and `WritePhysicalByteSafe()` exclusively to verified EC MMIO (≤ 4 KB), read-only PCIe ECAM Bus `0:0:0` (4 KB), and runtime-registered read-only AMD SMU PM-table buffers (≤ 16 KB), blocking arbitrary physical RAM access and all non-EC physical writes fail-closed (Test #87).
- **Hardened DLL Load Flags & SHA-Pinned CI**: Replaced `LOAD_WITH_ALTERED_SEARCH_PATH` with `LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_APPLICATION_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32`, and pinned every GitHub Action in `.github/workflows/ci.yml` by commit SHA.
- **Modular Overlay Refactor & Doc Cleanup**: Split `CapFrameXOverlayForm` into 5 cohesive partial files (`.cs`, `.ContextMenu.cs`, `.Formatting.cs`, `.Graphs.cs`, `.Paint.cs`), corrected the final `2°C` → `4°C` hysteresis mention in `README.md`, and verified **87/87 passing** across `.NET 4.8` and `.NET 10.0-windows`.

---

# Release Notes: MiniFanControl v1.1.1 (Security Hardening, `.NET 10` Fix & Modular Refactor)

**MiniFanControl v1.1.1** is a security, hardware-safety, and reliability release that implements runtime SHA256 driver pinning, binds custom profiles to source machine DMI fingerprints, moves the port whitelist directly into `NativeInpOut`, hardens CLI/failsafe edge cases, fixes `.NET 10` `ContextMenuStrip` runtime compatibility, fixes GitHub Release `Setup.exe` packaging, and expands the automated safety suite to **85/85 passing on both `.NET 4.8` and `.NET 10.0-windows`**.

## 🔒 Highlights in v1.1.1
- **Runtime SHA256 Driver Pinning & Single-Choke-Point Port Whitelist**: `NativeInpOut` now verifies the SHA256 digest of `inpoutx64.dll` (and optional `WinRing0x64.dll`) while holding a `FileShare.Read` lock across `LoadLibraryEx`, and enforces `IsPortWhitelisted()` directly inside `DlPortReadPortUchar`/`DlPortWritePortUchar` (`Inp32`/`Out32`).
- **DMI-Bound Custom Profiles & Fail-Closed Parsing**: `custom-profile.json` is bound to source machine DMI (`boundManufacturer`/`boundProductName`/`boundBaseBoard`), defaults fail-closed to read-only/unverified on stray or truncated files, never bypasses hardware safety blocklists, and now parses single-line JSON via the unified `Core/SimpleJson.cs` tokenizer.
- **Thermal Failsafe, CLI Anti-Stall & Locale Fixes**: The ≥90°C emergency thermal tripwire now executes *before* the read-only latch return with periodic `SetAuto()` retries while latched; CLI `fan`/`fan1`/`fan2` clamps sub-floor manual values to the calibrated spin floor unless `--force` is passed; CLI `status` JSON now formats decimals with `InvariantCulture` (fixing `de-DE`/`fr-FR`/`es-ES` locales); `EvaluateCurve()` defensively enforces sorted monotonic curves; and tach spike filtering bypasses at `≥95%` duty.
- **`.NET 10` Compatibility, Installer Packaging & Modular Architecture**: Migrated legacy `ContextMenu` calls to `ContextMenuStrip` so `.NET 10.0-windows` runs cleanly without `PlatformNotSupportedException`, fixed the `dist/*-Setup-*.exe` CI release glob, split `MainForm` (6 partials) and `HardwareBackend` (4 partials), untracked compiled `.exe` binaries from git, and verified **85/85 passing tests** across both `.NET 4.8` and `.NET 10.0-windows`.

---

# Release Notes: MiniFanControl v1.1.0 (BIOS Power Bar, Digital Foundry OSD & Universal Calibration)

**MiniFanControl v1.1.0** is a major feature release adding an independent **`BIOS:` Power Mode** switcher in the header, an expanded 2×4 telemetry dashboard with a scrollbar-free OSD Studio, Digital Foundry **`DF Zoom`** / **`DF Corner`** / **`Graphs Only`** overlay modes, universal `≥ 88°C` calibration thermal safety with full `14%` low-PWM floor support, and **77/77 passing** automated safety tests.

## ✨ Highlights in v1.1.0
- **Independent `BIOS:` Power Mode Bar & Dual-Fan Mode-Aware `✨ Auto-Tune`**: Switch live factory BIOS TDP limits (`Silent ~35W` / `Balanced ~48W` / `Perf ~60W+`) independently of Custom Fan Curves, with `✨ Auto-Tune` automatically updating both APU & Sys fans and adapting its knee when switching BIOS Power modes.
- **Expanded 2×4 Telemetry Dashboard & Scrollbar-Free OSD Studio**: Larger `257×108 px` sensor cards with `▼Low ~Avg ▲High` ranges, a `72×72` top-left logo, live `Source Temp • Duty % • RPM` callout badges on the Fan Curve graph, and a taller OSD Studio that displays all 7 metric sections with zero inner scrollbars.
- **Digital Foundry Views & In-Game OSD Overhaul**: Added `🔍 DF Zoom`, `◰ DF Corner` / **`DF Corner Inset`** (Vertical & Horizontal), **`Graphs Only`** mode, `1%`/`0.1%` lows + shaded floor band on the overlay FPS chart, right-click **`Sampling Rate`** submenu, sample-rate-synced timestamps, and clean **In-Game OSD** branding.
- **Universal Calibration & Tachometer Stabilization**: Added a live `≥ 88°C` thermal safety abort during calibration, lowered the sweep start to `12%` (`14%` safe floor honored end-to-end in `EvaluateCurve()`), added 1-second rolling steady-state RPM settling, and added high-load zero-tach debounce + `+2000 RPM` spike rejection (**77/77 passing**).

---

# Release Notes: MiniFanControl v1.0.6 (Fail-Closed Profile Matching & JSON Probe Export)

**MiniFanControl v1.0.6** hardens hardware auto-detection against false-positive profile matches on unverified Ryzen Mini PCs, adds structured JSON output to `minifan-helper.exe dump`, improves Super I/O / EC chip identification in diagnostic reports, and expands the automated safety test suite to **76/76 passing**.

## ✨ Highlights in v1.0.6
- **Vendor-Scoped Fail-Closed Profile Matching (`Core/DeviceProfile.cs`)**: `SystemHardwareInfo.MatchProfile` now incorporates `SystemManufacturer`, scopes CPU-number fallbacks (`8845`/`8945`/`H 255`) to verified `GMKtec` hardware, narrows `ryzen-hx370-ec` to `EVO-X1` and `TS-12C`, and ensures unrecognized or third-party Ryzen systems remain safely locked in `unknown-safe` read-only mode.
- **`minifan-helper.exe dump --json` & Chip Naming (`Program.cs`, `Core/DeviceProfile.cs`)**: Exports structured DMI (`manufacturer`, `productName`, `baseBoard`, `biosVersion`, `cpuName`), `matchedProfile`, and `0x2E`/`0x4E` Super I/O chip metadata (`ITE IT5570E`, `ITE IT8613E`, `Nuvoton NCT67xx`) for easy hardware reporting and profile submissions (Test #76).
- **Documentation & Profile Naming Alignment**: Corrected `ryzen-hx370-ec` naming across `DeviceProfile.cs`, `README.md`, `GUIDE.md`, and `HARDWARE_VALIDATION.md` to `GMKtec EVO-X1 / TOPC TS-12C`, and updated `unsupported_hardware.md` and `ci.yml` for the 76-point test suite.

---

# Release Notes: MiniFanControl v1.0.5 (CLI Profile Export & CI Wide-Layout Fix)

**MiniFanControl v1.0.5** adds a machine-readable hardware profile export command to `minifan-helper.exe`, includes all `v1.0.4` Wide 2-Column Mode and Adrenalin/NPU enhancements, and resolves the headless CI runner screen-clamping issue in Test #59 (verified by **75/75** automated self-tests).

## ✨ Highlights in v1.0.5
- **`minifan-helper.exe export-profiles [--json]`**: Exports verified hardware profiles, EC/Super I/O register mappings, and probed ITE/Nuvoton Super I/O chip ID prefixes as a formatted table or JSON (`DeviceProfile.ExportKnownProfilesJson` / `ExportKnownProfilesTable`), covered by Test #75.
- **CI Wide-Layout Test Fix**: Decoupled Wide 2-Column Mode (`>= 1450px`) verification in `SelfTestSuite` Test #59 from the CI VM's physical display bounds via `MainForm.TestApplyWideLayoutSize(int, int)`.

---

# Release Notes: MiniFanControl v1.0.4 (Wide 2-Column Mode, Curve Hysteresis & Accurate Radeon/NPU Telemetry)

**MiniFanControl v1.0.4** introduces a responsive 2-column Wide Mode for maximized/widescreen tuning, eliminates APU fan hunting on Auto-Tuned curves, fixes AMD Adrenalin 26.x RIS/FSR/Anti-Lag detection, auto-hides NPU telemetry on non-NPU APUs (Ryzen 7 H 255), and aligns OSD/Live Perf readouts (verified by 74/74 automated self-tests).

## ✨ Highlights in v1.0.4
- **Wide 2-Column Mode (`>= 1450px`)**: Maximizing or widening the window docks **Live Trend** / **Live Perf** side-by-side on the right while keeping **Fan Curves** / **OSD Studio** on the left.
- **Anti-Hunting Auto-Tune & 4°C Asymmetric Hysteresis**: Auto-Tune now anchors the APU fan at `ApuMinSpinPct` instead of `0%`, updates automatically after recalibration, and uses `4°C` cooldown hysteresis (`0°C` up).
- **Accurate Adrenalin 26.x & Running-Game Detection**: Scopes `GExDb.blb` / `gmdb.blb` to Global at idle and the active game `.exe` during gameplay, removes `UMD\FsrOverride` / `FSRUpgradeAvailable` false positives, maps `FeatureID 27` to RIS, and removes the obsolete KMD registry toggle submenu.
- **No-NPU & Driver-Only Clarity**: Detects AMD XDNA NPU PCI hardware (`HasNpuHardware`) to hide NPU rows/menus on non-NPU APUs, and adds in-app + `README.md` diagnostics for Driver-Only and missing-driver setups.
- **OSD & Live Perf Polish**: Fixed-width CPU/iGPU/FCLK OSD formatting without `@` jitter, and rolling live-window `Avg` FPS in `Live Perf`.

---

# Release Notes: MiniFanControl v1.0.3 (Architecture Refactor, Reliability & Accessibility Release)

**MiniFanControl v1.0.3** decouples core state, settings persistence, OSD configuration, and hardware fan-control loops out of `MainForm.cs` into dedicated `Core/` services while fixing parser/installer-path bugs and adding full keyboard navigation, screen-reader accessibility, High Contrast support, and DPI/scrolling improvements.

## 🏗️ Architecture & Reliability Highlights (v1.0.3)
- **Modular `Core/` Services**:
  - `Core/OsdOverlayConfig.cs`: Encapsulates all CapFrameX OSD metrics, graph settings, defaults, and `CultureInfo.InvariantCulture` serialization.
  - `Core/AppSettings.cs`: Encapsulates `minifancontrol.cfg` loading/saving and curve point serialization with watchdog exception logging.
  - `Core/FanControllerService.cs`: Encapsulates thread-safe hardware polling, curve evaluation, manual/auto transitions, thermal tripwire, write-error failsafe latching, and sleep/resume lifecycle with deterministic disposal.
- **Parser & Path Reliability**: Fixed `DeviceProfile.FromJson` colon splitting in string values, upgraded `Loc` JSON parsing to a full tokenizing parser supporting single-line JSON, backslash escapes, and `\uXXXX` Unicode escapes, and added `%LocalAppData%\MiniFanControl` fallback for `sio-diag.txt` under read-only installs (`Program Files`).
- **Input, Lifetime & Display Fixes**: Preserved the single-instance wake listener if watchdog spawning fails, disposed prior `ContextMenu` instances in `RebuildDriversMenu()`, prevented `Tab` key releases on sliders from triggering manual fan writes, fixed Fahrenheit formatting in the window title and NVMe telemetry tags, and aligned version `1.0.3` across all manifests and packaging scripts.
- **Accessibility & High-DPI Support**: Added keyboard point selection/editing on `FanCurveCanvas`, chart keyboard shortcuts (`R` reset peaks, `V` split view), keyboard activation (`Enter`/`Space`) and live-value UIA `AccessibleName` updates across all 8 telemetry metric boxes, `AcceptButton`/`CancelButton` on `SetupAssistantDialog`, `AutoScaleMode.Dpi` + resizable/`AutoScroll` support, and `SystemInformation.HighContrast` theme adaptation (verified by 74/74 automated self-tests).

---

# Release Notes: MiniFanControl v1.0.1 (Calibration & Tachometer Stability Patch)

**MiniFanControl v1.0.1** is a targeted maintenance release fixing multi-pass fan calibration coast-down timing and 16-bit EC tachometer rollover spikes observed on real GMKtec K12 hardware.

## 🔧 What's Fixed in v1.0.1
- **Full 0 RPM Coast-Down Window (`35.0s`)**: Extended the `1% PWM` baseline spin-down timeout from `10.0s` to `35.0s` with `2s` keep-alive commands and settled-floor detection (`>= 15s`, `<= 15 RPM` delta over 8 samples), ensuring Passes 1, 2, and 3 start from a true settled baseline rather than mid-deceleration from `100% PWM`.
- **Adaptive Step Stabilization & Trimmed-Mean Filtering**: Calibration steps now extend up to `+2.5s` when rotors are still accelerating/decelerating (`> 30 RPM` delta), discard single-sample outliers via `ComputeRobustStepRpm`, and guard against false spin-up detection while a fan is still coasting down.
- **Atomic Tachometer Latching & Rollover Spike Rejection**: Added MSB/LSB double-read latching on EC tachometer registers in `HardwareBackend.GetStatus()` and rejected `>= 7500 RPM` rollover spikes in `DecodeTachometerRpm()` (verified by 69/69 passing automated tests).

---

# Release Notes: MiniFanControl v1.0.0 (Production Release & Architectural Milestone)

**MiniFanControl v1.0.0** is the production milestone release delivering native EC & Super I/O fan curve control, out-of-process watchdog crash supervision, Windows 11 Modern Standby (S0ix) silent sleep protection, CapFrameX-style in-game HUD overlay with Digital Foundry twin graphs, deep silicon telemetry (Zen 5 SMN junction Tctl/Tdie, ADL2 PMLOG, SMU/FCLK, dual stacked SODIMM DDR5 thermals), fail-closed multi-tool coexistence (`Global\Access_EC`), comprehensive UI layout polish, and 69 passing automated hardware safety & regression tests.

---

## 🚀 Key Highlights & Architectural Enhancements (v1.0.0)

### 🎨 UI Polish, Geometry Anti-Clipping & Documentation Visuals
- **Calibration Status Badge Isolation**: Resolved test suite mutation of `FanCurveProfile.LastCalibratedDate` in automated tests by wrapping mock evaluations in `try ... finally`, restoring the user's authentic calibration date and ensuring the badge renders in green: `✓ Calibrated 2026-11-16 (Min 22%/22%)` (Test #11).
- **Options Card Geometry Integration**: Moved `Sampling:` label and dropdown inside `optCard.Controls` at `Location = Point(660, 11)` and `Point(728, 7)`, cleanly occupying Row 1, Column 3 inside the Options panel and eliminating border straddling.
- **OSD Studio TrackBar Clearance & Button Anti-Clipping**: Added an 8px vertical air gap below the Win32 Opacity TrackBar (`Y=188` / `Y=184`), completely eliminating text clipping on the `Visible Telemetry Metrics` section header. Expanded Quick Snap button widths across the canvas (`Center-Bottom` to 104px, `Bottom-Right` to 98px) to eliminate label truncation under Segoe UI Bold (Test #44).
- **Header Button Click-Surface Protection**: Bounded `_hwSubLabel` and `_hwBadgeLabel` to `Width = 580` (`X=68..648`) with `AutoEllipsis = true` and called `BringToFront()` on `Tools & Drivers`, eliminating a 20px overlap that previously intercepted clicks intended for the menu button.
- **Documentation Image Population**: Enriched `README.md` and `GUIDE.md` with 5 real hardware screenshots from the TOPC TS-12C Mini PC (`ui-live-telemetry.png`, `ui-fan-curve-editor.png`, `ui-digital-foundry-perf.png`, `ui-osd-studio.png`, `ingame-osd-overlay.jpg`).

### 💤 Sleep & Modern Standby (S0ix) Lifecycle Protection
- **Windows 11 Modern Standby (S0ix) Support via `RegisterPowerSettingNotification`**: Desktop Win32 applications do not receive legacy `PBT_APMSUSPEND` when entering modern low-power idle. MiniFanControl registers for `PBT_POWERSETTINGCHANGE` notifications (`GUID_CONSOLE_DISPLAY_STATE`, `GUID_MONITOR_POWER_ON`, and `GUID_LOW_POWER_EPOCH`). When the display turns off or low-power epoch begins, the app immediately pauses the hardware worker, stops the watchdog supervisor gracefully, and coasts fans down silently, eliminating false watchdog timeouts and cyclic fan blasting while the machine is sleeping (Test #69).
- **Default Silent Sleep Standby (Zero Spin-Up Burst)**: `SilentSleepStandby` defaults to `true`. When sleep is entered, fans gently coast to 0% duty with zero RPM kickstart burst. When the display turns back on or user wakes the machine, hardware registers and Super I/O are re-enumerated, the watchdog supervisor is re-launched, and custom curves resume seamlessly.
- **Eliminated Super I/O Runaway Fan Blasts in Fallback**: Corrected `ApplySafeSuperIoFallback()` to configure registers `0x15..0x17` to `0x00` (Extended PWM Mode) with safe duty `166` (quiet ~35% / 1100 RPM baseline), matching the factory BIOS. Setting Bit 7 = 1 (`0xFF` SmartGuardian Auto) previously caused the IT8613 hardware chip to command 100% full throttle whenever thermal diode clocks stopped during sleep.
- **Floating Sensor Diode Filter (`0x7F` = 127°C)**: In `CheckEmergencyThermalTripwire`, temperatures are bounded to `< 115°C` and explicitly reject `127°C` (`0x7F`), preventing floating uninitialized bus reads during sleep transitions from tripping the emergency 100% thermal override.

### 🛡️ Out-of-Process Watchdog IPC AutoReset Crash Loop Elimination
- **AutoReset Waiter Rights (`Modify | Synchronize`)**: In Windows NT kernel security, calling `WaitOne` on an `AutoReset` event performs an atomic state reset upon wait satisfaction, which requires `EVENT_MODIFY_STATE` (`Modify`). Opening the handle as a pure waiter with only `Synchronize` triggered `UnauthorizedAccessException` on the child supervisor's first poll. Resolved by granting `EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize` to Waiters on AutoReset events, eliminating crash loops (Test #34, Test #68).
- **Auto-Rearming Watchdog Failsafe**: In `WatchdogSupervisor.ExecuteLoop()`, `triggeredFailsafe = true` is now cleared and logged when heartbeat pulses resume from the parent process, re-arming the supervisor if the UI recovers from a transient hang.
- **IPC Access Control List (ACL) Hardening**: Removed `S-1-15-2-1` (`ALL APPLICATION PACKAGES`) from IPC event DACLs, ensuring AppContainer sandboxes cannot dismiss watchdogs or pulse fake heartbeats. Event security is strictly bounded to the creator, Administrators, SYSTEM, and Authenticated Users (Test #31).
- **Cross-Process Lifecycle Handshake**: Integrated Test #68, which spawns an actual independent `minifan-helper.exe watchdog` child process, verifies bi-directional ready handshake, tests AutoReset heartbeat pulse consumption without security exceptions, and confirms clean graceful shutdown with exit code 0.

### 🔒 Hardware Layer Safety & Mutex Fail-Closed Rigor
- **Fail-Closed SMBus Mutex**: `EcBusMutex.WaitSmbus` now fails closed (`return false`) when `_smBusMutex` is missing or uninitialized, ensuring complete alignment with the fail-closed doctrine across EC, ISA, and PCI mutexes (Test #22).
- **IT87 SmartGuardian Automatic Thermal Mode**: In `HardwareBackend.ApplySafeSuperIoFallback()`, registers `0x15..0x17` explicitly have Bit 7 set (`0x80`), engaging motherboard BIOS SmartGuardian thermal automatic control so fans ramp dynamically with temperature under load after an emergency restore, backed by the 166 baseline floor.
- **Persistent Hardware Write Escalation**: In `MainForm.cs`, consecutive write verification failures now escalate after 10 retries: `SetAuto()` is forced and manual control is latched read-only (`_readOnlyFailsafeLatched = true`) to prevent hardware damage from runaway states (Test #33).
- **Passive Super I/O Probe Gating**: `ProbeSuperIo` gates candidate configuration writes behind `allowConfigWrites = false` during passive hardware scanning.
- **Sensor Telemetry Transparency**: Added `IsVrmEstimated`, `IsAmbientEstimated`, `IsDdrEstimated`, `IsApuPowerEstimated` to `FanStatus`. Modeled temperatures and power are clearly flagged `[Est]` across UI labels, tooltips, CapFrameX OSD, and CSV logs, and are prevented from driving fan curves. Fixed `GetDdrStickCount` to probe SMBus SPD first rather than assuming ≥30 GB is dual-stick.

---

# Release Notes: MiniFanControl v1.1.0 (Advanced Hardware Telemetry & Thermal Coupling Release)

**MiniFanControl v1.1.0** expands hardware monitoring and proactive thermal protection for AMD Ryzen Mini PCs, adding DDR Dual Data Rate speed calculation, dual stacked SODIMM temperature tracking with JEDEC SPD5118 hub reading, dynamic RAM and NVMe power usage monitoring, multi-NVMe storage throughput, AMD FSR detection, Super I/O IT8613 Channel 6 Chassis Ambient thermistor mapping, inverted PWM duty curve fixes, and automated test suite expansion to 66 passing tests.

---

## 🚀 Key Highlights & Architectural Enhancements (v1.1.0)

### 🧠 DDR Dual Data Rate & Dual Stacked SODIMM Thermal Architecture
- **Dual Data Rate ($2\times \text{MCLK}$)**: Computes and displays true DDR effective transfer speed (e.g. `5600 MT/s` / `5600MHz` when base MCLK is 2800 MHz) across the OSD overlay, Main Form, Live Trend, and RAM tooltips.
- **Physical SODIMM Stacking Telemetry**: Mini PCs physically stack SODIMM slots vertically. Slot 0 (Bottom) sits near the cooler/chassis (`~41.5°C`), while Slot 1 (Top) is sandwiched on top with restricted airflow, absorbing radiant heat from below (`~47.8°C`, reaching up to `75.8°C` under sustained load). MiniFanControl monitors both physical sticks individually (`DdrTemp1` and `DdrTemp2`), reads JEDEC SPD5118 on-die thermal sensors via AMD SMBus (`0x50` and `0x51`), tracks individual session peaks, and formats dual temps (`41°/48°C`).
- **Single-Stick System Accommodation**: Automatically detects physical module count (`DdrStickCount = 1` vs `2`), cleanly falling back to single-temperature format (`42°C`) and omitting ghost modules when only one stick is installed.
- **Proactive Fan 2 Coupling to Hotter Module**: Locked composite `DdrTemp` to $\max(\text{DIMM 0}, \text{DIMM 1})$ so the secondary blower ramps up to protect the sandwiched top stick.
- **SMBus Mutex Synchronization**: All SPD5118 queries synchronize through `Global\Access_SMBUS.HTP.Method` alongside HWiNFO64 and LibreHardwareMonitor to ensure zero bus collisions.

### 🌡️ Super I/O IT8613 Channel 6 Chassis Ambient Thermistor
- **Channel 6 (Register 0x2E) Mapping**: Mapped Super I/O Temperature 6 directly to Chassis Ambient (`41°C`–`49°C`), matching HWiNFO64 Temperature 6.
- **Enabled Out-of-the-Box**: `ShowAmbient` and `_osdShowAmbient` default to `true`. Displayed continuously across the Vertical OSD (`Chassis 41°C ▲49°`), Horizontal OSD (`CHAS 41°C`), Main Window secondary row (`• 🌡️ Amb: 41°C`), and Live Trend (`● Chas 41°C`).

### 🌀 Super I/O IT8613 Inverted Hardware PWM Duty Fix & 3-Pass Calibration
- **Hardware-Inverted Polarity Correction**: Corrected inverted duty calculation on IT8613 (`0xC7` in register `0x14` on TS-12C / KTHIN PRO): `duty = (pct <= 0) ? 255 : 255 - ((pct * 255) / 100)`. Resolves fan speed runaways and allows Sys Fan to throttle down to custom low-noise curves (~20-25% PWM).
- **3-Pass Fan Calibration Engine**: Enhanced 3-pass calibration with independent spin-up delay compensation for both blowers.

### 💾 Multi-NVMe Storage & Real-Time Read/Write Throughput
- **Dual NVMe Support**: Monitors primary and secondary M.2 NVMe SSDs (`PhysicalDrive0` and `PhysicalDrive1`).
- **Real-Time I/O Throughput**: Displays live Read and Write rates in MB/s (`IOCTL_DISK_PERFORMANCE`), active queue depth, remaining health %, and composite temperatures.
- **Dynamic NVMe Power Envelope (`NvmePowerWatts`)**: Integrates real-time NVMe storage power estimation (`~0.9W` idle up to `~5.5W` active per drive) dynamically coupled to live read/write activity across tooltips, status sub-header, CapFrameX OSD, and Live Trend legend pills.

### ⚡ RAM & NVMe Power Usage Telemetry Restored & Unified
- **RAM Power Usage**: Restored DDR5 memory power wattage (`~4.8W`) alongside dual SODIMM temperatures (`37°/43°C (Δ6°)`) and clocks (`5600MHz`) across the CapFrameX OSD (Vertical Stack and Horizontal Bar), Live Trend legend pills, and hover HUD.
- **NVMe Power Usage**: Added `NvmePowerWatts` dynamic power envelope display (`~0.9W`–`~1.2W` idle, ramping up during active disk writes) alongside composite temperature and I/O rates.
- **Unified Tooltip & Status Bar Envelopes**: Both RAM and NVMe tooltips and Main Form status labels now provide full visibility into memory controller and PCIe Gen4 power states (Test #66).

### 🎮 AMD FSR Upscaling Detection & Silicon Tctl Decoding
- **AMD FSR Upscaling Detection**: Enumerates FSR state from Radeon Software runtime / registry, surfaced as a dedicated "FSR" pill in active Radeon features.
- **AMD Zen 5 Silicon Junction Tctl/Tdie SMN Decoding**: Isolated AMD SMN register `0x00059800` (`THM_TCON_CUR_TMP`) on Zen 5 Strix Point (Ryzen AI 9 HX 370), matching HWiNFO64 Tctl/Tdie to within $\pm 0.1^\circ\text{C}$.
- **Right-Aligned Exact MHz Clocks & VRM Peak**: Standardized clock speeds to exact MHz (`1600MHz`, `@ 1848MHz`) with clean right-aligned baseline stability, and added session peak VRM temperature tracking (`MaxVrmTemp`).

### ⚡ CapFrameX-Inspired Bus Throttling & Zero-Impact Overlay Optimizations
- **Phased `RefreshThrottle` Bus Optimization**: Inspired by CapFrameX commit `3d8996c7`, slow-moving hardware sensors (NVMe SMART health/temperatures and DDR5 SPD5118 hub reads) are decoupled from high-frequency CPU/iGPU polling. Operates on a deterministic, jitter-immune timer grid with staggered phase offsets (+250ms) between dual SODIMM modules, completely eliminating bus collisions and mutex contention on `Global\Access_SMBUS.HTP.Method` (Test #64).
- **Hook-Free Transparent Overlay Dirty-Check**: Inspired by CapFrameX's hook-free partial repaint measurements (`Overlay_Game_Impact_DevPlan.md`), MiniFanControl computes an allocation-free 64-bit integer hash of visible telemetry, skipping redundant GDI+ bitmap rasterization and Win32 `UpdateLayeredWindow` blits when telemetry is static. Eliminates GPU compositor frame slips in high-FPS games with active frame generation.
- **AMD Ryzen Processor Tier Badges**: Seamlessly detects and renders official AMD Ryzen tier badges (`Ryzen AI 9`, `Ryzen 9`, `Ryzen 7`) with signature orange styling (`#EE6B24`) in the OSD HUD (Test #65).
- **Automated Self-Test Expansion**: 66 passing automated tests (100% pass rate).

---

# Release Notes: MiniFanControl v1.0.0 (Initial Production Release)

**MiniFanControl v1.0.0** is the initial public production milestone release delivering enterprise-grade hardware safety, out-of-process crash supervision, kernel driver security hardening, tachometer stabilization, clean architectural modularization, bulletproof hardware synchronization, expanded 40-point automated hardware safety & regression verification, and transparent security documentation.







---







## 🚀 Key Highlights & Architectural Enhancements







### 🛡️ Phase 1: Hardware Safety & Motor Stall Protection



- **Stall Dead-Zone Elimination**: Enforces hardware-safe fan motor minimums (PWM dead-zone clamp prevents fan motors from stalling or overheating between 1% and 29%).



- **Automated 3-Pass Calibration**: Measures true mechanical minimum startup speed for both APU and System fans, applying a +2% safety margin and storing calibration timestamps.



- **Emergency Thermal Safety Tripwire**: Failsafe instantly engages 100% full-blast cooling if silicon temperature reaches or exceeds 90°C, with a 75°C recovery threshold.



- **2°C Cooldown Hysteresis**: Prevents rapid acoustic oscillations ("fan ramping") during bursty CPU workloads.







### ⏱️ Phase 2: Crash Protection & Out-of-Process Watchdog



- **Decoupled Watchdog Process**: Launches `minifan-helper.exe watchdog` as an independent supervisor process.



- **Heartbeat Monitoring (IPC Named Pipe / Shared State)**: If the main UI thread freezes or the GUI process terminates unexpectedly, the watchdog automatically restores native BIOS/EC automatic fan control within 3.5 seconds.



- **Graceful Termination Handshake**: Clean UI shutdown sends an explicit termination signal to disarm the watchdog safely.







### 🔒 Phase 3: Driver Security & Ring-0 Hardening



- **Strict Kernel Port Whitelisting**: `NativeInpOut` restricts ring-0 port operations to verified ACPI EC ports (`0x62/0x66`, `0x6C/0x6E`) and LPC Super I/O ports (`0x2E/0x2F`, `0x4E/0x4F`, `0x0A35`). All other ports are rejected fail-closed to eliminate system instability.



- **Memory-Mapped I/O (MMIO) Boundary Validation**: Prevents arbitrary physical memory access by enforcing strict bounds checking against known EC memory apertures (`0xFE0B0400`).



- **Tachometer Hardware Calibration & Stabilization**:



  - Re-mapped IT8613 Super I/O tachometer registers to true physical channels (Fan 1 APU = `0x0E / 0x19`, Fan 2 Sys = `0x0F / 0x1A`).



  - Enabled 16-bit tachometer resolution (`0x0C |= 0x3F`) and gating bits (`0x13 |= 0x70`).



  - Atomic 16-bit latching with a 3-sample rolling median filter to eliminate erratic tachometer RPM spikes.



  - 5-second stabilization wait before fan calibration measurements to ensure true mechanical equilibrium.







### 🏛️ Phase 4: Clean Architecture & Domain Modularization



Decomposed the 11,337-line monolithic `MiniFanControl.cs` into 24 maintainable, single-responsibility domain modules:



- **`/Core`**: `FanStatus.cs`, `TelemetrySessionStats.cs`, `DeviceProfile.cs`, `ThemePreference.cs`



- **`/Curves`**: `CurvePoint.cs`, `FanCalibrationResult.cs`



- **`/Hardware`**: `EcBusMutex.cs`, `NativeInpOut.cs`, `DriverServiceManager.cs`, `AmdAdlGpuSensor.cs`, `HardwareBackend.cs`, `DemoBackend.cs`



- **`/Safety`**: `WatchdogSupervisor.cs`



- **`/Telemetry`**: `FpsMonitor.cs`, `CapFrameXOverlayForm.cs`



- **`/Ui`**: `DoubleBufferedPanel.cs`, `FanCurveCanvas.cs`, `LiveTelemetryCanvas.cs`, `NewModeDialog.cs`, `FanCalibrationDialog.cs`, `AppLogoRenderer.cs`, `MainForm.cs`



- **`/Tests`**: `SelfTestSuite.cs`



- **Root**: `Program.cs`, `MiniFanControl.csproj` (SDK-style multi-target support for both .NET Framework 4.8 and .NET 10.0-windows).







### 📦 Phase 5: Production Release Packaging



- **Automated Packaging Pipeline (`package-release.bat`)**: Single-script compilation, automated test verification, release staging, ZIP compression, and SHA256 checksum generation.



- **Inno Setup Script (`installer.iss`)**: Professional Windows installer script with desktop/startup shortcuts and administrative permission elevation for kernel driver deployment.



- **Non-Destructive Compilation**: `build-windows.bat` uses atomic file renaming (`.old.exe`) so the application can be rebuilt cleanly even while running.







### 🛡️ Phase 6: Release Hardening & Safe Read-Only Fallback



- **Unverified Hardware Protection**: `DeviceProfile` introduces an explicit `unknown-safe` profile with `IsReadOnly = true`. If run on an unrecognized hardware platform, all register writes are blocked fail-closed at the hardware layer, preventing damage while retaining safe read-only telemetry monitoring.



- **Tachometer Register Realignment**: Resolved documentation discrepancies; tooltips now dynamically reflect the active profile's physical registers (`0x35/0x36` & `0x37/0x38` on EC, `0x0E/0x19` & `0x0F/0x1A` on IT8613 Super I/O).



- **Power Telemetry Transparency**: Distinctly badges direct measured AMD APU silicon package telemetry (PPT via ADL2 PMLOG) vs algorithmic component breakdowns (`[Estimated]`) when individual rail sensors are unexposed.



- **Thermal History & CSV Export**: Added 1-click session telemetry CSV export under **Tools & Drivers ▾**, recording up to 10,000 samples of timestamped temperatures, RPM, power, fan duty, mode, GPU load, and FPS for benchmarking.



- **GitHub Actions CI/CD & Issue Templates**: Added automated build and test pipeline (`.github/workflows/ci.yml`) and structured GitHub issue templates.







### 💎 Phase 7: Bulletproof Hardening & 25-Point Safety Verification



- **Missing-Mutex Fail-Closed Enforcement**: Fixed missing-mutex fail-open behavior in `Hardware/EcBusMutex.cs`. If `_ecMutex` or `_isaBusMutex` cannot be created or opened, `AcquireEc()` strictly returns `Acquired = false` fail-closed. Restricted mutex security permissions to least-privilege `Synchronize | Modify`.



- **Watchdog IPC Hardening & Failsafe Read-Back Verification**: Eliminated fallback to unnamed local events in `Safety/WatchdogSupervisor.cs`; invalid or failing named IPC creation now fails closed (`null`). In `RestoreAutoFailsafe()`, the supervisor explicitly verifies `hw.SetAuto()` completion by reading back fan control registers before confirming recovery.



- **Synchronized Hardware Probing**: Super I/O LPC discovery (`0x2E/0x4E`) now executes inside `EcBusMutex.AcquireEc(40)` to eliminate race conditions and bus collisions during initial hardware detection.



- **Hardware Write Read-Back Verification & Structured CLI**: `SetMode`, `SetFan`, `SetAuto`, and `WriteReg` now return `bool` after performing immediate register read-back verification. CLI handlers in `Program.cs` verify all writes, emitting structured JSON responses (`{"ok":true,...}` on success or `{"ok":false,"error":...}` on failure) and returning proper process exit codes (`0` vs `1`).



- **Comprehensive Parameter Validation**: Guarded all fan ID bounds (`1..2`), duty percentages (`0..100%`), and performance modes (`0..2`) against invalid or malicious CLI/API inputs.



- **Transparent Driver Security & Anti-Cheat Documentation**: Added dedicated documentation explaining `inpoutx64.sys` vulnerability context, Core Isolation / Memory Integrity requirements, user-mode port whitelisting, on-demand driver stopping (`minifan-helper.exe driver-stop`), and the future signed driver roadmap.







### 🌟 Phase 8: Enterprise Hardening & Unified Hardware Initializer



- **Unified Hardware Initializer (`HardwareBackend.CreateAutoDetected`)**: Centralized system hardware detection across GUI, CLI, and Watchdog supervisor. Default constructor now strictly initializes `Profile = DeviceProfile.FindProfile("unknown-safe")` (`IsReadOnly = true`), preventing CLI commands or Watchdog recovery from ever defaulting to the K12 register map on untested hardware.



- **Strict Fail-Closed Port Whitelisting (Reads & Writes)**: Hardened `IsPortWhitelisted(port, isWrite)` to strictly block arbitrary unlisted port reads fail-closed. Sensitive ports (`0x70/0x71`, `0x92`, `0xCF9`, `0x20/0x21`, `0x40..0x43`, `0x61`) are explicitly blocked for both read and write.



- **Super I/O Write Read-Back & Separate Restore Paths**: `WriteSuperIoHwReg(reg, val)` now returns `bool` after verifying register read-back. `SetAuto()` cleanly separates into `RestoreNativeEcAuto()` and `ApplySafeSuperIoFallback()`, confirming both EC registers (`0x33/0x34 == 0x00`) and Super I/O PWM registers (`0x6B == 40`, `0x73 == 240`) before reporting success.



- **Dual Heartbeat UI Freeze Detection & IPC Handle Validation**: Implemented dual-thread watchdog heartbeat. Heartbeat pulses are dispatched from the UI thread (`_refreshTimer.Tick` & `OnHardwareWorkerSample`) only if the background hardware worker has recently sampled within 4.5 seconds. If either the UI thread freezes or the worker hangs, the heartbeat ceases and watchdog failsafe engages. IPC event handles are validated non-null before supervisor process launch.



- **Multi-Target CI Pipeline**: Updated `.github/workflows/ci.yml` to verify modern SDK builds (`net48` and `net10.0-windows` via `dotnet build MiniFanControl.csproj`) alongside the standalone .NET 4.8 `build-windows.bat` release pipeline.



- **Synchronized Versioning**: Authoritative version `1.0.0` synchronized across `VERSION`, `MiniFanControl.csproj`, `Ui/MainForm.cs`, `installer.iss`, `package-release.bat`, and documentation.



- **Expanded 28-Point Automated Safety Matrix**: Added Test 26 (Strict Fail-Closed Port Whitelist Enforcement), Test 27 (Centralized Hardware Initializer Safe Default), and Test 28 (Super I/O Write Read-Back & Separate Restore Paths).



### 🛡️ Phase 9: Enterprise Safety Polish & 32-Point Verification Matrix

- **Super I/O Write Verification in `SetFan()`**: Checked every Super I/O PWM and configuration register write (`0x13`, `0x15..0x17`, `0x0C`, `0x6B/0x63`, `0x73`) in `HardwareBackend.SetFan()`. Fails closed (`return ecOk && sioOk`) if any Super I/O register write or read-back check fails, preventing false-positive success reports on Super I/O platforms.

- **Watchdog IPC Least-Privilege ACL Hardening**: Replaced `WorldSid` (`Everyone`) modification access with strict least-privilege security descriptors (`sec.SetAccessRuleProtection(true, false)`). Named IPC events grant `FullControl` solely to `WindowsIdentity.GetCurrent().User`, `BuiltinAdministratorsSid`, and `LocalSystemSid`, preventing untrusted local processes from tampering with the supervisor or spoofing disarm signals.

- **Thread-Safe Mutex Initialization (`EcBusMutex`)**: Replaced unsynchronized flag access with thread-safe double-checked locking under `_initLock` with dedicated volatile `_isSimulated` and `_initDone` flags, eliminating race conditions during concurrent first calls.

- **Watchdog Process Lifecycle Verification & UI Recovery**: In `Ui/MainForm.cs`, `StartWatchdogSupervisor()` now verifies `_watchdogProcess != null && !_watchdogProcess.HasExited` before setting `_watchdogStarted = true`. If the helper process fails to launch or exits prematurely, the UI logs an explicit warning, updates status, and permits recovery retries rather than silently leaving the user unprotected.

- **Explicit Distinction Between Native BIOS Auto and Safe Super I/O Fallback**: Introduced `HardwareBackend.AutoRestoreMode` (`NativeBiosAuto` vs `SafeSuperIoThermalFallbackAndEcAuto`) and `GetAutoRestoreDescription()`. UI labels, watchdog supervisor logs, and CLI JSON responses accurately identify whether native BIOS automatic curve or fixed quiet-speed thermal fallback was engaged.

- **Enterprise Windows 11 Security Alignment**: Removed all suggestions to disable Memory Integrity (HVCI) or toggle the Vulnerable Driver Blocklist. Added prominent documentation endorsing Memory Integrity remaining ENABLED, with MiniFanControl falling back cleanly to Safe Read-Only Telemetry Mode powered by WHQL AMD ADL2 when kernel drivers are blocked.

- **Modular Multi-Target CI Architecture**: Refactored `.github/workflows/ci.yml` into explicit, independent matrix jobs: `sdk-multitarget-build` (`net48` and `net10.0-windows` via modern .NET SDK) and `standalone-build-and-test` (native CSC, 32 self-tests, and release packaging).

- **Expanded 32-Point Automated Safety Matrix**: Added Test 29 (Super I/O Write Failure Detection in `SetFan()`), Test 30 (Thread-Safe Mutex Initialization & Concurrency Safety), Test 31 (Watchdog IPC ACL Hardening), and Test 32 (Native BIOS Auto vs. Safe Super I/O Fallback Distinction).







---







## 🧪 Automated Verification Matrix



- **32/32 Self-Tests Passing (100%)**:



  1. Motor Stall Dead-Zone Protection (never outputs 1%..29% across 0..105°C)



  2. 47°C Balanced Curve Stall Regression Test (>= 30% PWM)



  3. Zero-RPM Idle Segment & Clean Step-Up Transition (0% <= 45°C, >= 30% at 51°C)



  4. Curve Boundary Clamping (15°C -> 0%, 99°C -> 100%)



  5. Tachometer Stall Filter (8000 -> 0 RPM, 65535 -> 0 RPM, 592 & 3150 preserved)



  6. EC Register Bitmask Encoding & Safety Bounds (0x32..0x34)



  7. Custom Curve Config Save/Load Round-Trip (FormatPointList <-> ParsePointList)



  8. Multi-Model Ryzen Mini-PC Profile Matching (K12 / K8 Plus / HX 370 / AriesBox 10)



  9. Simulation Backend State Machine (Manual Override -> Reset Auto)



  10. Smart EC Candidate Scanner & Dynamic Register Override Parsing



  11. 3-Pass Fan Calibration Engine, Date Tracking & +2% Safety Margin



  12. CapFrameX `Global\Access_EC` Mutex & APU Power Breakdown Tooltip



  13. Session Peak/Min/Avg Telemetry & Multi-Series Live Graph History



  14. CapFrameX OSD Multi-Tier Sizing (100%-185%), Live Graphs & Layout Modes



  15. Fail-Closed EcBusMutex Contention & Safe Mutex Isolation



  16. Emergency Thermal Safety Tripwire & Cooldown Hysteresis (90°C Trip / 75°C Recover)



  17. Safe Fail-Closed Hardware Probe Validation (No Blind PortIO Fallback)



  18. Hardware Watchdog Supervisor Lifecycle (Clean Exit, Heartbeat Hang & Crash Failsafe)



  19. Driver Security Port Whitelist & Memory Map Safety Bounds



  20. Unverified Hardware Fail-Closed Read-Only Protection



  21. Session Telemetry CSV Export Integrity & Schema Validation



  22. Missing-Mutex Fail-Closed Enforcement & Lock Security



  23. Watchdog IPC Named-Event Fail-Closed & Auto Read-Back Verification



  24. Parameter Validation & Invalid Fan ID / Mode Rejection



  25. Hardware Write Read-Back Verification & Read-Only Safety Protection



  26. Strict Fail-Closed Port Whitelist Enforcement (Read & Write)



  27. Centralized Hardware Initializer Safe Default (Read-Only Fail-Closed)



  28. Super I/O Write Read-Back & Separate Restore Paths

  29. Super I/O Write Failure Detection in `SetFan()`

  30. Thread-Safe Mutex Initialization & Concurrency Safety

  31. Watchdog IPC Access Control List (ACL) Hardening

  32. Native BIOS Auto vs. Safe Super I/O Fallback Distinction

  33. UI Write-Result Fail-Closed Handling & Independent Emergency Retries

  34. Watchdog Ready Handshake & Fail-Closed Event Fallback
  35. Multi-Profile Hardware Validation Matrix (6 Hardware Profiles)
  36. Authenticated Mutex DACL & Local Fallback Diagnostics



### 🛡️ Phase 10: Fail-Closed UI Write Verification & Two-Way Watchdog Handshake



- **UI Write-Result Fail-Closed Verification**: `MainForm.EvaluateAndApplyFanProfiles()` strictly checks all hardware write return values (`SetFan`, `SetMode`, `SetAuto`). Target fan speeds are recorded as applied *only* upon confirmed hardware register read-back verification. On rejected writes, previous state is retained, visible error banners and status alerts are surfaced with attempt counts, and re-evaluation is automatically queued on the next worker cycle.



- **Independent Emergency Thermal Retries**: The emergency thermal guard (≥90°C) never caches 100% PWM on a failed write, guaranteeing independent, persistent retry attempts on every background cycle until physical hardware write verification succeeds.



- **Watchdog Two-Way Ready Handshake (`ReadyEvent`)**: Replaced blind process launch verification with an explicit IPC handshake event (`MiniFanControl_Ready_<PID>`). The parent GUI waits for the supervisor daemon to confirm that IPC event handles are opened and the monitor loop has started before arming active watchdog state.



- **Continuous Supervisor Health Monitoring**: The background hardware worker actively supervises the watchdog child process (`_watchdogProcess.HasExited`), automatically alerting the user and restarting the supervisor if the child exits unexpectedly.



- **Elimination of Unsecured Named-Event Fallback**: Removed unauthenticated fallback event creation in `WatchdogSupervisor.CreateOrOpenEvent()`. If secured ACL creation fails, event initialization fails closed.



- **Hardware-Monitoring Mutex Coexistence vs. Watchdog IPC DACL Clarification**: Explicitly documented the architectural distinction between the cross-session coexistence mutexes (`Global\Access_EC` with `WorldSid` `Synchronize | Modify` for HWiNFO64/LibreHardwareMonitor/CapFrameX interop) and the Watchdog IPC events (strict least-privilege DACLs restricted exclusively to CurrentUser, Administrators, and SYSTEM).



- **Expanded 34-Point Automated Verification Suite**: Comprehensive verification covering all 34 safety checkpoints.

### 🛡️ Phase 11: Authenticated Mutex DACL, Role-Scoped Watchdog IPC & Multi-Profile Hardware Matrix

- **Super I/O Hardware-Write Read-Back Routing**: Fixed false-positive verification failures on Super I/O platforms (e.g. TOPC TS-12C / KTHIN PRO with IT8613E) where `SetFan()` and `SetAuto()` previously required read-back verification against ACPI EC registers (`0x33`/`0x34`) instead of confirming physical Super I/O PWM registers (`0x6B`/`0x73`). On Super I/O platforms, fan speed writes and fallsafes now verify directly through `WriteSuperIoHwReg()` read-back checks, eliminating spurious write verification failure alerts.

- **Authenticated Mutex DACL & Local Fallback Diagnostics**: Hardened Hardware/EcBusMutex.cs cross-process coexistence permissions by restricting WorldSid (Everyone) to AuthenticatedUserSid (Synchronize | Modify). This eliminates exposure to untrusted/anonymous/guest tokens while preserving seamless interop with hardware-monitoring tools (HWiNFO64, LibreHardwareMonitor, CapFrameX). Introduced UsesLocalNamespaceFallback and MutexNamespaceDiagnostic to track and report global vs local namespace fallback across CLI status JSON and system diagnostic reports.

- **Role-Scoped Watchdog IPC Least-Privilege (WatchdogIpcRole)**: Refactored watchdog IPC security rules to enforce role-based access control without granting broad FullControl:
  - Parent GUI (WatchdogIpcRole.Signaler) holds Modify | Synchronize | ReadPermissions for heartbeat and shutdown events, and WatchdogIpcRole.Waiter for the ready handshake.
  - Watchdog helper child daemon (WatchdogIpcRole.Waiter) holds strictly Synchronize | ReadPermissions on heartbeat and shutdown events (blocking unauthorized signaling or resetting), and WatchdogIpcRole.Signaler for the ready handshake.
  - Verified both Global\ and Local\ IPC creation paths in automated tests.

- **Multi-Profile Hardware Validation Matrix & Bench Specification**: Published HARDWARE_VALIDATION.md detailing physical bench test protocols, oscilloscope/tachometer verification, and inverted Super I/O PWM polarity mapping (40/0 and 240/0). Added minifan-helper.exe hw-matrix CLI command and Test 35 covering all 6 profiles (gmktec-k12, gmktec-k8-k11, 
yzen-hx370-ec, dreamer-ariesbox10, generic-it5570e, and unknown-safe), testing register layouts, thermal runaway failsafe, watchdog recovery, and read-only protection.

- **Expanded 36-Point Automated Safety Matrix**: Added Test 35 (Multi-Profile Hardware Validation Matrix) and Test 36 (Authenticated Mutex DACL & Local Fallback Diagnostics).

---

### 💾 Phase 12: Native NVMe Storage & System RAM Hardware Telemetry (Option A)

- **Crash-Proof NVMe Storage Telemetry (`Hardware/SystemStorageMemorySensor.cs`)**:
  - Implemented direct Windows storage stack querying using `DeviceIoControl` with `IOCTL_STORAGE_QUERY_PROPERTY`.
  - Queries `StorageDeviceProperty (0)` for drive identification (`Model`, `SerialNumber`) with one-time static caching to eliminate polling overhead.
  - Queries `StorageAdapterProtocolSpecificProperty (49)` requesting NVMe SMART Log Page `0x02` (`NVME_LOG_PAGE_HEALTH_INFO`).
  - Retrieves live Composite Temperature (°C), Remaining Drive Health / Percentage Used (Wear %), Available Spare Blocks %, and Critical Warning reliability flags.
  - **Zero Raw PCI I/O**: Completely avoids accessing raw PCI configuration space (`0xCF8/0xCFC`), eliminating storage controller bus contention, driver timeouts, or system freezes common with older hardware monitors on AMD chipsets.

- **Sub-Microsecond Physical RAM Monitoring**:
  - Integrated native Win32 `kernel32.dll!GlobalMemoryStatusEx` to monitor live memory allocation with < 0.01ms query latency and zero background CPU overhead.
  - Captures Used Physical Memory (GB), Total Installed RAM (GB), Available Memory (GB), and Memory Load Percentage (%).

- **Dedicated Option A Telemetry Row in GUI (`Ui/MainForm.cs`)**:
  - Expanded the *System Telemetry & Live Hardware Sensors* card with a sleek secondary row featuring dual pill cards:
    - **NVMe Card**: Displays live drive model, composite temperature, and health % (e.g. `💾 NVMe: Sabrent Rocket • 31°C (92% Health)`). Automatically highlights in amber/crimson if SSD temperature reaches or exceeds 70°C.
    - **RAM Card**: Displays live memory utilization and load % (e.g. `🧠 RAM: 21.0 / 47.6 GB (44% Load)`).
    - **Rich Hover Tooltips**: Hovering over the cards reveals complete SMART diagnostics, spare blocks, reliability status, and query details.

- **Proactive Fan 2 (Sys Fan) NVMe Thermal Coupling**:
  - In modern AMD Mini PCs, Fan 2 physically exhausts the underside compartment directly over the M.2 NVMe SSD bays and DDR5 SODIMM memory modules.
  - Enhanced `EvaluateAndApplyFanProfiles()`: Fan 2 now dynamically evaluates `Math.Max(APU Temp, NVMe Temp)` when driving automatic curves or Super I/O PWM duty.
  - If heavy SSD writes (game downloads, video renders, local AI model weights) heat the M.2 drive above the CPU, Fan 2 proactively ramps up to cool the SSD chamber, preventing controller thermal throttling. If NVMe temperature spikes to >= 65°C, MiniFanControl intervenes to ventilate the chassis even when in native BIOS auto mode.
  - The UI Sys Fan indicator displays `Auto (Bal • NVMe {temp}°C)` to clearly explain when NVMe thermals are actively driving secondary fan cooling.

- **In-Game / Desktop OSD HUD & Session CSV Logging**:
  - Updated `Telemetry/CapFrameXOverlayForm.cs` to support `ShowNvme` and `ShowRam` rows with custom color accents in both horizontal and vertical overlay layouts.
  - Expanded `Core/TelemetrySessionStats.cs` CSV export schema to include `NVMe_Temp_C`, `RAM_Used_GB`, and `RAM_Load_Pct` columns.
  - Updated CLI `status` command JSON output to include `nvme_temp`, `nvme_health`, `ram_used_gb`, `ram_total_gb`, and `ram_load_pct`.

- **38-Point Automated Hardware Safety & Regression Test Suite**:
  - Added Test 37 (`Native NVMe Storage & System RAM Sensor Telemetry`), verifying native memory queries, fail-safe NVMe querying, and tooltip formatting helpers.
  - Added Test 38 (`Session Telemetry NVMe Tracking & Sparkline Generation`), verifying session min/avg/peak calculation, 120-sample rolling ring buffer history, and custom sparkline rendering for NVMe thermals.

---

### 🚀 Phase 12.1: Unified Thermal Telemetry Dashboard & OSD Sequence Realignment

- **6-Block Primary Telemetry Grid with Native NVMe Block**:
  - Realigned the top dashboard into 6 symmetrically balanced 101px metric blocks: `CPU` | `iGPU` | `NVMe` | `PWR` | `APU FAN` | `SYS FAN`.
  - Upgraded NVMe to a first-class metric block with full parity:
    - **Live & Peak Readouts**: Displays live temperature (`35°C`) and peak tracking (`NVMe • MAX 42°`).
    - **Real-Time Sparkline History**: Bottom-anchored 120-sample sparkline rendered in electric cyan (`#22D3EE`).
    - **Interactive Spotlighting**: Left-click spotlights NVMe on the Combined Live Telemetry Graph with dedicated axis scaling and timeline trace.
    - **Instant Peak Reset**: Right-click resets session peaks across all metrics.
    - **Rich Tooltip & Hover Graph**: Displays drive health %, wear %, spare blocks %, SMART status, session Min/Avg/Peak stats, and a high-resolution 90s trend mini-chart.
- **Secondary Unified Memory & Storage Status Bar**:
  - Row 2 spans the full width, displaying live physical memory allocation and installed NVMe drive health (e.g. `🧠 RAM: 20.8 / 47.6 GB (43% Load) • 💾 SSD: Sabrent Rocket 4.0 Plus (92% Health)`).
- **CapFrameX OSD Sequence Reordered**:
  - Realigned both Horizontal and Vertical in-game/desktop overlay layouts so that temperature metrics are grouped together: `CPU` -> `iGPU` -> `NVMe` -> `Power` -> `GPU Load` -> `APU Fan` -> `Sys Fan` -> `RAM` -> `Mode`.
  - Added NVMe peak tracking (`▲{peak}°`) and optional sparkline trace directly in the OSD.
- **RAM Power Telemetry Analysis & JEDEC Power Modeling**:
  - In consumer Mini PCs and laptops, DDR5 SO-DIMM power is supplied via motherboard 5V rails to on-DIMM PMICs without public Win32 shunt sensors, and AMD client APUs do not expose a raw DRAM RAPL domain.
  - Integrated JEDEC DDR5 dynamic load modeling (~1.3W idle per module, ~3.5W–5.0W active) alongside live AMD ADL2 `PMLOG_SOC_POWER` memory controller & Infinity Fabric power tracking in the RAM tooltip.

---

### ⚡ Phase 12.2: 7-Metric Dashboard Grid, Dedicated RAM Power Box, Symmetrical Wide UI & Realigned OSD

- **7-Metric Symmetrical Dashboard Grid**:
  - Re-laid out top dashboard with 7 distinct 110px metric boxes: `CPU` -> `iGPU` -> `NVMe` -> `PWR` (APU) -> `RAM` (RAM Power) -> `APU FAN` -> `SYS FAN`.
  - Widened the application window (`ClientSize.Width = 870px`) providing generous breathing room for long RPM and status text strings (e.g. `2518 RPM •` and `APU • MAX 2626`), eliminating text truncation/clipping.
  - Dedicated **RAM Power Metric Box** (`_ramPowerBox`):
    - Real-time estimated DDR5/LPDDR5 memory wattage readout (`~{power}W`, e.g. `~3.8W`).
    - Peak session tracking (`RAM • MAX {peak}W`).
    - Dedicated 120-sample rolling sparkline history rendered in periwinkle indigo (`#818CF8`).
    - Interactive graph spotlighting (Metric 7), highlighting RAM Power on the large Combined Live Telemetry Graph with dedicated auto-scaling.
    - Right-click resets session peaks across all 7 telemetry metrics.
    - Rich hover tooltip with live Min/Avg/Peak session tracking, 90-second trend sparkline, SO-DIMM count, and AMD VDD_SOC memory controller fabric power.
- **CapFrameX OSD Reordering**:
  - Re-aligned OSD metric order to follow the new dashboard layout: `CPU` -> `iGPU` -> `NVMe` -> `Power` -> `RAM` -> `GPU Load` -> `APU Fan` -> `Sys Fan` -> `Mode`.
  - Added live RAM estimated wattage readout (`~{power}W`), peak tracking (`▲{peak}W`), and dedicated sparkline directly in both Horizontal and Vertical OSD layouts.
- **Telemetry & CSV Logging**:
  - Expanded `Core/TelemetrySessionStats.cs` CSV export schema to include `RAM_Power_W` at the end while preserving full backward compatibility with existing parsers.
  - Test 38 updated to verify both NVMe and RAM power tracking, session min/max/avg statistics, and sparkline generation.

---

### 🎨 Phase 12.3: OSD Studio Makeover, Full Granular Metric Toggles (NVMe & RAM), and Layout De-Squashing

- **Granular OSD Metric Visibility Controls (NVMe & RAM Added)**:
  - Added dedicated toggle checkboxes for **NVMe SSD Temp** (`OsdShowNvme`) and **RAM Load & Power** (`OsdShowRam`) directly in the OSD Overlay Configuration Studio.
  - Added full config file persistence in `minifancontrol.cfg` for `OsdShowNvme` and `OsdShowRam`.
  - Added metric visibility toggle items inside the OSD overlay right-click context menu for instant in-game configuration.
  - Added real-time rendering of NVMe temperature and RAM power curves in the OSD Combined Live Trend Graph.
  - Added `Select All` and `Defaults` quick action buttons for instant telemetry preset management.
  - Added single-fan awareness: `Sys Fan RPM` is gracefully grayed out as `Sys Fan RPM (N/A)` on single-fan mini-PCs.
- **Studio Layout Makeover & Anti-Squash Redesign**:
  - Resolved root cause of `"Visible Tel"` label truncation: eliminated TrackBar control overlap with the metrics section.
  - Restructured panel into a clean 2-column side-by-side design: Graph Mode + Graph Height on Row 2, Scale Tier + Layout Direction on Row 3, Opacity Slider + Quick Snap on Row 4.
  - Created a spacious 4-column metric checkbox grid (196–202px per column) with `UseMnemonic = false` to correctly display `RAM Load & Power`.
  - Replaced unsupported unicode emoji characters that produced missing glyph boxes (`[]`) with clean, universally supported text and standard geometric bullets (`●`).
- **Automated Verification**:
  - Added automated test 39 in `Tests/SelfTestSuite.cs` validating granular metric toggling (`ShowNvme` & `ShowRam`) and visibility counts.
  - All 39 tests passing with 0 errors.

---

### 🎮 Phase 12.4: CapFrameX High-Resolution Frametime & Lows Precision, Dedicated Graphs & 40-Point Suite

- **Dedicated FPS & Frametime Live Graph**:
  - Added dedicated multi-series chart rendering underneath the Combined Live Trend graph.
  - Plots 4 synchronized curves:
    1. Solid bright cyan curve for live in-game FPS.
    2. Solid amber gold curve for high-resolution frametime in milliseconds (`ftLo` to `ftHi`).
    3. Dashed cyan guide line for active session Average FPS.
    4. Dashed rose/coral percentile line with translucent fill for 0.1% Low framerates.
  - Header displays live dynamic range: `FPS & FRAMETIME (min–max FPS • frametime ms)`.
- **0.1% Low & Average FPS Layout Alignment**:
  - Removed misplaced trailing `Avg:` metric from the `0.1% Low` line, rendering `0.1% Low` cleanly as `42 FPS` with zero trailing clutter.
  - Repositioned session Average FPS to the `FPS` row alongside live frametime: `FPS 59 (16.9ms) Avg: 58`.
  - Prioritized active session telemetry (`Stats.AvgFps`) over stale RTSS ring buffers, eliminating impossible average readings that exceeded peak FPS.
  - Enforced strict mathematical boundary clamping: MinFps <= AvgFps <= MaxFps.
- **DWM Transparency & Windows Forms Mnemonic Fixes**:
  - Added explicit Win32 `SetLayeredWindowAttributes` P/Invoke call ensuring transparent layered OSD rendering at 100% opacity.
  - Disabled ampersand mnemonic character acceleration via `TextFormatFlags.NoPrefix` on all chart titles, eliminating underscore rendering bugs.
  - Filtered out background Windows UWP shell processes (`SecHealthUI.exe`, `dwm.exe`, `explorer.exe`) from RTSS shared memory polling.
- **Automated 40-Point Regression & Safety Test Suite**:
  - Added Test 39: High-Resolution RTSS Frametime, Average FPS & 0.1% Lows Telemetry (percentile computation from 1,000 synthetic frame samples, session FPS bounds, frametime sparklines, and double-buffered OSD bitmap rendering).
  - Added Test 40: Hardware Validation Matrix Auto-Discovery & Polarity Testing (verifying all 6 device profile configurations, EC register mapping bounds, inverted Super I/O PWM polarity 40/0 and 240/0, and fail-closed read-only protection).
  - All 40 automated tests passing with 0 errors (100%).

---

### 📈 Phase 12.5: Interactive Graph Line Traces, Dynamic Scale Decoupling & Scrubbing HUD

- **Dynamic Thermal & Power Scale Decoupling**:
  - Automatically isolates `LIVE TREND` to purely silicon thermals, storage, power, and fan RPM when the dedicated `FPS & FRAMETIME` chart is active (`bool plotFpsHere = PlotFpsOnTrend && !ShowFpsGraph`).
  - Eliminates thermal scale squashing: prevents high framerate spikes (e.g. 500+ FPS in game menus like *Hades*) from crushing temperatures and power consumption into the bottom 5% of the chart.
- **Line Traces & Anti-Collided Endpoint Value Badges**:
  - Added right-aligned endpoint badges anchored directly to each curve's rightmost sample across `LIVE TREND`, `FPS & FRAMETIME`, and the main dashboard canvas.
  - Multi-pass vertical anti-collision algorithm spreads badges smoothly when values are close while connecting tick lines trace each badge back to its exact curve endpoint.
  - Badges render with translucent dark backgrounds, colored borders, and exact unit readings: `70°`, `57°`, `45°`, `33W`, `1.9k RPM`, `1.7k RPM`, `169 FPS`, `5.9ms`, `Avg: 452`, `Low: 27`.
- **Color-Coded Header Legends**:
  - Added color-coded dot badges on both graph headers:
    - `LIVE TREND`: `● CPU`, `● iGPU`, `● NVMe`, `● PWR`, `● APU`, `● SYS`.
    - `FPS & FRAMETIME`: `● FPS`, `● FT`, `● Avg`, `● 0.1%`.
  - Header text and legends render with zero clipping across all scale tiers.
- **Interactive Time-Scrubbing Crosshair & Tooltip HUD Cards**:
  - Hovering the mouse over unlocked OSD charts or the main dashboard renders a vertical dotted crosshair synchronized with that exact point in time.
  - Displays a floating HUD tooltip box inspecting all active metrics and exact time-offset (`-3s | CPU 70° • iGPU 57° • NVMe 45° • PWR 33W • APU 1928 RPM`).
  - Dynamic positioning prevents the tooltip from obscuring the mouse cursor or graph curves.
- **Digital Foundry (DF) Style Twin Performance Graphs**:
  - Replicated Digital Foundry's visual benchmarking layout:
    - **`FRAME-TIME (MS)` Box**: Crisp white outline with vertical center divider, right-axis labels `0 / 50 / 100`, inverted scale (0ms top ceiling, stutters spike downward), and electric cyan jitter line.
    - **`FRAME-RATE (FPS)` Strip**: Horizontal reference grid lines at `120 / 80 / 40 / 0` (or dynamic tiers `240`, `300`, `480`, `600`, `720+` for high-FPS titles), right-axis labels, neon lime green live framerate curve, and dashed smooth session average line.
  - Configurable with persistence via `OsdDfGraphStyle` in `minifancontrol.cfg`, OSD Studio checkbox, and in-game right-click menu.
- **Framerate Precision & Comb Oscillation Elimination**:
  - Replaced single-frame instantaneous `dwFrameTime` ($10^6 / \mu s$) with aggregate window measurement `1000.0 * dwFrames / (dwTime1 - dwTime0)` as primary framerate source, eliminating Nyquist sampling aliasing where 1-frame micro-stutters plummeted 500 FPS game readings into jagged 80 FPS comb oscillations.
  - Added foreground window PID prioritization via Win32 `GetForegroundWindow` and `GetWindowThreadProcessId`, ensuring the active game process is always tracked without interference from background launchers (`steamwebhelper.exe`, `gameoverlayui.exe`, `amdow.exe`, `discord.exe`).
  - Added 3-point rolling moving average curve smoothing for the DF framerate plot while maintaining instant live leading-edge response.
  - Added dynamic ceiling scaling (`fpsCeiling` automatically scaling to 480, 600, 720+ FPS) preventing high-framerate titles (e.g. Hades at 480+ FPS) from slamming into a static 240 ceiling.
