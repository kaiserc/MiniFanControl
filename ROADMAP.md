# MiniFanControl Public Roadmap

This roadmap tracks completed foundations and open priorities for upcoming releases of **MiniFanControl**. Hardware safety (**no hardware writes without an explicitly authorized trust tier**, HVCI compatibility, and fail-closed defaults on unknown proprietary EC hardware) remains the non-negotiable baseline for every item below.

---

## Shipped Foundations (`v1.0.0` → `v1.9.1`)

Everything below is already live in code and covered by **222/222 automated self-tests**:

- **4-Tier Hardware Trust Model, Multi-Fan NAS & Desktop AMD AM4/AM5 Super I/O Control (1–6 Fans):**
  - **Tier 1 (`BuiltInVerified`):** Bench-verified GMKtec NucBox K12 (BIOS 1.07 & 2.07 / EC v2.02), TOPC TS-12C, and KTHIN K8 (`recoreqich-k8`).
  - **Tier 2 (`VerifiedStandardSuperIo` — User-Paired, Board Not Bench-Verified):**
    - Chip-specific **ITE** Super I/O capability & register tables (`IT8613E`/`IT8622E` 5-PWM `0x1E/0x1F`; `IT8625E`/`IT8665E` 6-PWM `0x1E/0x1F/0x92` + Ch6 tach `0x93/0x94`; `IT8620E`–`IT8696E` 6-PWM `0x7F/0xA7/0xAF`; `IT8728F` 5-tach / 3-PWM) plus Gigabyte AM4/AM5 desktop ITE board metadata (`CPU_FAN`/`SYS_FAN1..4`/`SYS_FAN3_PUMP`).
    - Native **Nuvoton** Desktop Super I/O engine (`NCT6687D-R` MSI AM5 800-series with `0xCF8`/`0xA01` BIOS fan-engine handshake & AIO `PUMP FAN` Ch2 read-only protection — live-tested on **MSI MAG X870E TOMAHAWK WIFI + Ryzen 7 9800X3D**; `NCT6687D`/`6686D`/`6683D`; and banked `0x4E` `NCT6798D`/`6799D`/`6701D`/`6791D`–`6797D`/`6779D` for ASUS/ASRock/Gigabyte/MSI AM4 & AM5).
    - **Interactive Super I/O Header & AIO Pump Protection Wizard (`SuperIoHeaderWizardDialog`) + SMBIOS Board Catalog (`MotherboardSuperIoCatalog`)**: populates vendor silkscreen header names and advisory pump hints (MSI, ASUS, ASRock, Gigabyte AM4/AM5), auto-flags steady high-RPM pump candidates (`≥ 2400 RPM`), lets users explicitly mark **any** header read-only with fail-closed hardware write choke-point guards (Nuvoton & ITE) persisted in 8-field `HardwareUnlockStore`, confirms per-fan thermal targets, runs **per-channel Safe Pairing qualification** with verified BIOS restore, and hands new users directly into the **2-Step Setup Assistant** (Calibrate → Auto-Tune).
  - **Tier 3 (`UserAuthorizedExternal`):** Tamper-evident `ProfileId + SHA-256 + Local DMI` consent for community `profiles/*.json` & Differential Scanner profiles with live register-permissions preview and duplicate-channel rejection.
  - **Tier 4 (`unknown-safe`):** Strict fail-closed read-only telemetry with zero blind EC writes.
  - **3–6 Fan Multi-Channel Support:** Dedicated fan tiles in a full-width adaptive grid alongside a dedicated **`FPS`** tile and pure **`CHASSIS`** tile, **Basic Mode** multi-fan hero grid (`CPU` + all active fans), strict **per-fan tab isolation** (`Fan3Mode`–`Fan6Mode` + `CustomProfileJson` `fan3`–`fan6`), per-tab **`Target:`** temperature source selector (`Auto`, `CPU`, `GPU`, `CPU / GPU`, `Chassis Ambient`, `VRM / Chipset`, `RAM`, `RAM & NVMe`, `NVMe`, `SATA HDD`, `Storage`; persisted via `Fan1ThermalSource`–`Fan6ThermalSource` with desktop `CPU`/`CPU+GPU` vs. Mini PC/NAS `RAM+NVMe`/`Storage` defaults), Live Trend series (including optional discrete **GPU Fan RPM**), OSD rows, PWM-only (`30% assumed`, stall-guard exempt) handling, and multi/single-fan calibration down to **`5%`/`8%`/`10%` desktop PWM** (unified `5%` floor across curves, slew-rate limiting, acoustic constraints & JSON curve import) with heavy-rotor settle, dynamic pre-spin baseline refinement (`UpdatePreSpinBaseline`) for quantized 257-RPM Nuvoton tachometers, desktop-aware idle power advisory, & storage thermal abort (`NVMe ≥ 78°C` / `SATA HDD ≥ 55°C`).
- **Desktop Extended Telemetry (`TOTAL POWER (Est)`, AMD RAPL, GPU VRAM/Fan & ATX Rails):**
  - Read-only PawnIO **AMD RAPL `0xC001029B`** CPU Package Power (PPT), discrete-GPU **`Total System Power (Est)`** (measured `CPU + GPU` + estimated `RAM + NVMe`), AMD ADL2 **GPU VRAM Temp / Fan RPM / Fan % / Hotspot / mV** (up to `650W` board power), and `NCT6687D-R` **Chipset/PCH Temp (`0x106`)**, **CPU Socket Temp (`0x108`)**, and **ATX `+12V`/`+5V`/`+3.3V`/`Vcore`/`VSOC`** voltage rails (all gated strictly to desktop hardware so Mini PCs stay unchanged).
- **Acoustic Precision, Safety Layers & Windows Reliability:**
  - Dual/multi-fan curves (1–6 fans) with 4°C asymmetric cooldown hysteresis, **Acoustic Slew-Rate Limiting** (integrated cleanly with avoid-band skipping), **Acoustic Resonance Avoid Bands** (directional hysteresis + floor-aware dead-zone skip), **Per-Fan Soft Max `%` Ceilings** (APU, Sys, and Fan 3–6 NAS channels, clamped `≥` calibrated anti-stall floor; `≥ 90°C` emergency 100% tripwire & stall kick-start always exempt; synced to `MiniFanControlService`), and **Curve Editor Axis-Lock dragging** (`Ctrl` °C-lock, `Alt` %-lock, `Shift` 5× snap).
  - Decoupled modeless 3-pass stall-floor calibration with idle load advisory, sustained runtime fan-stall escalation, sensor-staleness failsafe, out-of-process watchdog supervisor, crash-handler latch & shutdown write-inhibit, OS shutdown service-handoff guard, `WM_TASKBARCREATED` tray icon recovery, previous-session Event Log diagnostics (`SessionExitDiagnostics` distinguishing confirmed app crashes vs. system events), non-blocking Super I/O pairing progress UI, Modern Standby (S0ix) self-healing, and full 4-bus `Global\Access_*` HWiNFO64/CapFrameX mutex coexistence.
- **Deep Silicon, DDR4/DDR5 & 12-Drive Storage Telemetry:**
  - Direct AMD SMN `Tctl/Tdie` (Ryzen 3000 through Ryzen AI 300 & AM5 Ryzen 9000, including cold-room `CUR_TEMP_RANGE_SEL` Bit 19 & APU generation detection), read-only PawnIO `APERF/MPERF` + zero-driver native Windows PDH (`% Processor Performance`) live per-core/per-thread boost clocks (AM5/9800X3D, hybrid Zen5/Zen5c & Intel P/E), HVCI-safe **DDR5 SPD5118 & DDR4 JC42.4 TSOD** dual-DIMM temps (with read-only scan first, SMBIOS-gated one-shot EE1004 Page-0 recovery & upstream Linux `jc42.c` capability/mfg/device ID validation), WHQL AMD ADL2 iGPU/PPT/NPU, NVIDIA NVML, and **12-drive NVMe + SATA HDD** SMART polling with **USB drive exclusion** and stable `Serial|Model` drive identity.
  - Hook-free **AMD `HKIDs` FSR4/MLFG/MFG/RR/NRC** & passive **CapFrameX 1.9.3** (`CFF1`/`CFV1`/`CUU1` live `2x`/`3x`/`4x` FG multipliers, `Detected`/`Active`/`Unavailable` state distinction, & FSR/DLSS/XeSS DLL versions), **Smart Game Library detection** + 12 s sticky anti-flapping, Gaming & Thermal Session Reports (`.txt`/`.json`), Run History, and rotating CSV/JSONL disk logging.
- **UI, OSD, Architecture, Service Mode, MQTT & Supply Chain:**
  - **Basic / Advanced Dashboard Mode**, **HWiNFO64-Style Live Sensors Table** (`Simple`/`Full` header toggle, live per-core boost clocks with 5 s stability latch, **AMD XDNA / XDNA 2 NPU** section, collapsible groups, orphan-header-free 2-column split, dark Win11 scrollbar, live filter, TSV copy), **Detachable Always-On-Top Pop-Out Windows** for **Sensors**, **Live Trend**, and **Live Perf**, one-time **`What's New`** + **`● Sensors ★`** discoverability, **pure HWND-free UI Presenter & `LiveSensorsRowBuilder` architecture** with zero-allocation `struct` tile view-models & FIFO `SensorRow` pooling, **1-Click Versioned Curve JSON Import/Export** (`profiles/curves/`), native **`PerMonitorV2` High-DPI Scaling** (including dynamic 4K `LivePerformanceCanvas` header/ribbon clearance and resizable 4K/1.25× `SuperIoHeaderWizardDialog`), **7 themes** with **`Standby OLED`** as the default theme for fresh installs, **6 validated translation packs** (`lang/*.json`), hook-free **Digital Foundry OSD** with **`OLED Safe`** preset + 60 s orbital pixel shift, Edge Strip layout, anti-clipping `FPS Session Avg` layout, Read-Only OSD fan option gating, Run History mini-table, and **Per-Game OSD Presets**.
  - Zero-UI **`MiniFanControlService`** (~1.8–5 MB RAM, GUI ↔ Service handoff, headless AI/LLM switching, hardened `%ProgramData%\MiniFanControl` directory/file ACLs & ownership verification), zero-dependency **MQTT 3.1.1 & Home Assistant Auto-Discovery** (TLS 1.2/1.3, fail-closed DPAPI secret ACLs, QoS 1 `PUBACK` probe, `telemetry_stale` & discovery cleanup).
  - EV-signed **PawnIO** Priority-0 driver (`2.1.0+` FACEIT-compatible tip), SHA256-pinned modules, SLSA Build Provenance Attestations, CodeQL analysis, `.NET 10` Cobertura coverage reporting, resource soak gate, and zero-warning `.NET 4.8` + `.NET 10.0-windows` CI builds.

---

## Near-Term (`v1.9.x` — Distribution, Hardware Validation & Onboarding)

- [x] **Interactive Fan-Header Identification, AIO Pump Protection & Role Wizard (`v1.9.1`):** Shipped `SuperIoHeaderWizardDialog` + `MotherboardSuperIoCatalog` (AMD AM4 & AM5 across MSI, ASUS, ASRock, Gigabyte including Gigabyte desktop ITE) with high-RPM pump detection, user-confirmable write-guarded AIO pump protection persisted in `HardwareUnlockStore`, per-fan target confirmation, and post-pairing handoff into the 2-Step Setup Assistant.
- [x] **Low-Floor (`5%–13%`) Slew/JSON Unification & Feature Discoverability (`v1.9.1`):** Unified `5%` calibrated floor handling across slew-rate limiting and JSON curve import, clarified `Total System Power (Est)`, and added one-time `What's New` + `● Sensors ★` discoverability.
- [ ] **Authenticode Release Signing (SignPath Foundation / Certum Open Source):** Activate trusted code signing on release binaries (CI signing hooks, PE `VersionInfo`, and [Code Signing Policy](SECURITY.md#code-signing-policy) are already shipped) so downloads clear Windows 11 Smart App Control & SmartScreen out of the box.
- [ ] **Official `winget` Package (`winget install kaiserc.MiniFanControl`):** Publish and maintain manifests in `microsoft/winget-pkgs` via `scripts/generate-winget-manifest.ps1` once release signing is active.
- [ ] **Canary / Beta Pre-Release Channel:** Introduce an opt-in pre-release / beta track for rapid hardware-backend validation while keeping the main stable release cadence calmer for everyday users.
- [ ] **Community Hardware Bench Validation & Profile Promotions:**
  - Promote **GMKtec NucBox K8 Plus** (`IT8613E`, Issue #12) once live pairing, calibration, and BIOS restore are confirmed on hardware.
  - Collect and publish structured bench-validation reports (motherboard, BIOS, controller, pairing & restore evidence) across **AOOSTAR WTR MAX / WTR Pro**, **Minisforum N5 / N5 Pro**, **ADREAMER AriesBox 10**, **Beelink SER9 / SER10**, **ASUS/ASRock/Gigabyte AM4 & AM5** (`NCT679x` / `IT8688E`–`IT8696E`) desktops, and **Ryzen 3000 / 4000 / 5000 DDR4** Mini PCs.
- [ ] **Multi-Fan NAS & Pairing Walkthrough GIFs:** Add short GIF previews of the Header Wizard / Tier 2 Safe Pairing flow and multi-fan NAS layout alongside the Standby OLED showcase in `README.md` / `GUIDE.md`.

---

## Mid-Term (`v1.10` — Optional dGPU Fan Curves, Intel Silicon Telemetry & Trust Scale)

- [ ] **Desktop AM4 / AM5 Phase 3 (Optional dGPU Fan Curves & Broad Board Testing):** Optional native AMD ADL2 & NVIDIA NVML discrete GPU fan control alongside motherboard headers, plus community bench-validation on ASUS/ASRock `NCT6798D`/`NCT6799D`/`NCT6701D`, Gigabyte `IT8688E`–`IT8696E`, and MSI 600/700-series `NCT6687D` boards.
- [ ] **First-Class Intel Desktop CPU Telemetry (Requires Real Hardware Bench Validation):** Add strictly read-only PawnIO Intel MSR support for on-die **Digital Thermal Sensor (DTS)** package/core temps (`0x1B1` / `0x19C` / `0x1A2`), **Intel RAPL** package power (`0x606` / `0x611`), and **Intel i801 SMBus** DDR4/DDR5 RAM temperatures (plus optional Intel Arc / iGPU telemetry) before officially advertising Intel desktop support.
- [ ] **Cryptographically Signed Community Profiles:** Support maintainer-signed community hardware profiles with provenance verification alongside the existing local `SHA-256 + DMI` consent model.
- [x] **`MainForm` & `LiveSensorsTableControl` Presenter Decomposition (`v1.9.1`):** Completed across all phases — extracted HWND-free `LiveSensorsRowBuilder` (with FIFO row pooling & cached delta-key reuse), `DashboardTelemetryPresenter` (zero-alloc `struct` view-models), `DashboardTooltipPresenter`, `DashboardLayoutCalculator`, `MainDashboardStatePresenter`, and `DashboardSessionPresenter`, plus modular `MainForm` partials (`PopOuts`, `Tray`, `Calibration`, `DiagnosticsAndExports`, `SystemLifecycle`, `HardwareOnboarding`, `TelemetryTick`).
- [ ] **Standard `dotnet test` Adapter & CI Coverage Ratchet:** Add per-test isolation and IDE test discovery alongside `minifan-helper.exe test`, and graduate `.NET 10` Cobertura reporting from report-only to a coverage ratchet.
- [ ] **Deeper Localization Coverage:** Expand `lang/*.json` translation packs beyond the core ~32 main-window keys to cover dialogs, menus, and tooltips across all supported languages.

---

## Long-Term (`v2.0` — Broader Hardware & NAS Ecosystem)

- [ ] **Additional Desktop & USB Fan Controllers:** Extend Tier 2 support beyond ITE and Nuvoton to Fintek Super I/O chips and standalone USB fan controllers once safe register protocols and restoration paths are validated.
- [ ] **NAS Thermal Zone Grouping & Efficiency Hints:** Add aggregate storage thermal sources (e.g., `Bay Average` alongside `StorageMax`) and optional acoustics-vs-power efficiency hints when tuning lower fan curves.
- [ ] **Public Hardware Validation Portal / Verified Community Gallery:** Publish a browsable hardware validation index listing tested motherboards, BIOS revisions, controller chips, pairing status, and physical bench evidence.

---

## Want to Help?

- **Have an unlisted Ryzen Mini PC (including Ryzen 3000–5000 DDR4) or NAS?** Run **`Tools & Drivers ▾ → Submit Hardware Profile to GitHub (1-Click)`** (or `minifan-helper.exe submit-report`) and open a [Hardware Profile Request](https://github.com/kaiserc/MiniFanControl/issues/new/choose).
- **Want to contribute a language pack?** Copy `lang/template.json` to `lang/<code>.json` (see `de.json`, `fr.json`, `ko.json` for examples) and verify with `minifan-helper.exe validate-lang`.
- **Found a bug or antivirus false positive?** Use our [GitHub Issue Templates](https://github.com/kaiserc/MiniFanControl/issues/new/choose) or review [CONTRIBUTING.md](CONTRIBUTING.md) and [SECURITY.md](SECURITY.md).
