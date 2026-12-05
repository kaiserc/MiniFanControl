# MiniFanControl Public Roadmap

This roadmap tracks completed milestones, active work for the upcoming release, and longer-term priorities for **MiniFanControl**. Hardware safety (fail-closed defaults, HVCI compatibility, and zero unverified writes) remains the non-negotiable baseline for every item below.

---

## Shipped Foundations (`v1.0.0` → `v1.5.0`)

- **Core Fan Control, True BIOS Restoration & Safety:** Dual independent APU + Sys fan curves, 3-pass stall-floor calibration with ≥88°C abort, 4°C asymmetric cooldown hysteresis, ≥90°C thermal-throttling tripwire, out-of-process watchdog supervisor, `Global\Access_EC` / `Global\Access_ISABUS.HTP.Method` / `Global\Access_PCI` / `Global\Access_SMBUS.HTP.Method` bus locking, and faithful **True BIOS `Reset Auto`** restoration (snapshotting untouched IT8613E SmartGuardian curves & EC initial modes before the first override).
- **HVCI-First Security, Supply Chain & Verifiable Releases:** EV-signed PawnIO Priority-0 backend (`LpcIO.bin`, `LpcACPIEC.bin`, `AMDFamily17.bin`, `SmbusPIIX4.bin`) with per-module SHA256 pinning, hard-gated legacy `WinRing0` (`CVE-2020-14979`), full PE `VersionInfo` metadata (`Properties/AssemblyInfo.cs` & Inno Setup), SignPath Foundation CI Authenticode signing pipeline + public [Code Signing & Privacy Policy](SECURITY.md#code-signing-policy), SLSA Build Provenance Attestations, on-demand privacy-first `UpdateChecker`, `winget` manifest automation, and `.NET 4.8` + `.NET 10.0-windows` CI builds with **137/137 automated self-tests**.
- **Modern Win11 UI, Deep Silicon Telemetry & Hybrid Hook-Free OSD:** Custom `ModernSlider` with anti-stall floor zone, unified `ThemePalette` dialogs, 4 OSD Studio presets & bidirectional context-menu sync, direct AMD SMN `Tctl/Tdie`, HVCI-safe dual-DIMM DDR5 SPD5118 temps & live `ΔT` spreads, compact multi-column **CPU Cores & CPU Threads** OSD grids with automatic **Zen5/Zen5c & Intel P/E** hybrid badges and `APERF/MPERF` active boost clocks, merged **`Pwr / Fan`** Power Mode OSD row, WHQL ADL2 iGPU/PPT/NPU, NVIDIA NVML desktop GPU, multi-NVMe SMART + I/O, kernel-filtered Windows DXGI/DxgKrnl ETW Display Latency, Digital Foundry stutter graphs, and 6 themes (including Xmas Edition).
- **Zero-UI Background Service, S0ix Hardening & Multi-Platform Support:** ~3.5 MB RAM `MiniFanControlService` with GUI ↔ Service handoff, shared `%ProgramData%` config hot-reload, Windows 11 Modern Standby (S0ix) screen-sleep/dark-wake epoch protection & BIOS duty-drift self-correction, **GMKtec NucBox K12 BIOS 2.07 / EC v2.02** support, fail-closed **ADREAMER AriesBox 10** IT5570E I2EC scanner (`minifan-helper.exe it5570-scan`), external `profiles/*.json` registry, `minifan-helper.exe status --stream` JSONL output, and cleanly extracted `CliCommandRunner`, `OsdStudioControl`, `TelemetryTileControl`, `Ddr5SpdSensor`, `BiosFanStateSnapshot`, and `DfGraphMath` modules.

---

## Near-Term (`v1.5.x` – `v1.6.0`)

- [ ] **Activate SignPath Foundation Authenticode Signing (In Progress — Application Submitted):** CI signing hooks, PE `VersionInfo` metadata, and public Code Signing Policy are already shipped in `v1.5.0`; add `SIGNPATH_API_TOKEN` + `SIGNPATH_ORGANIZATION_ID` upon approval so `MiniFanControl-Setup-*.exe`, `MiniFanControl.exe`, and `minifan-helper.exe` ship fully Authenticode-signed and clear Windows 11 Smart App Control & SmartScreen out of the box.
- [ ] **Official `winget` Package (`winget install kaiserc.MiniFanControl`):** Submit initial manifests to `microsoft/winget-pkgs` (targeting signed releases) and keep releases synced via `scripts/generate-winget-manifest.ps1`.
- [ ] **Expanded Verified Ryzen Mini PC Profiles:** Finalize verified I2EC fan-control registers for **ADREAMER AriesBox 10** (`it5570-scan`) and incorporate community-submitted `ec-probe-report.txt` / JSON profiles for additional GMKtec, Minisforum, Beelink, Aoostar, and TOPC Zen 4 / Zen 5 systems in `profiles/*.json`.
- [ ] **CI Coverage Reporting (`.NET 10`):** Add lightweight coverage reporting on `Tests/MiniFanControl.Tests.csproj` without dropping the zero-dependency `.NET 4.8` `csc.exe` build path.

---

## Longer-Term Exploration

- [ ] **Additional Super I/O Families:** Verified read/write profiles for Nuvoton `NCT67xx` and `IT8689E` desktop/Mini-ITX boards where safe dual-channel tachometer latching can be confirmed.
- [ ] **Per-Game OSD Presets:** Automatically switch OSD layout presets (e.g., `Minimal FPS` vs. `Digital Foundry`) alongside the existing workload profile switcher.
- [ ] **Community Localizations:** Expand `lang/*.json` translations verified via `minifan-helper.exe validate-lang`.

---

## Want to Help?

- **Have an unsupported Ryzen Mini PC?** Run **`Tools & Drivers ▾ → Submit Hardware Profile to GitHub (1-Click)`** (or `minifan-helper.exe submit-report`) and open a [Hardware Profile Request](https://github.com/kaiserc/MiniFanControl/issues/new/choose).
- **Found a bug or have a feature idea?** See [CONTRIBUTING.md](CONTRIBUTING.md) and [SECURITY.md](SECURITY.md).
