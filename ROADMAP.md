# MiniFanControl Public Roadmap

This roadmap tracks completed milestones, active work for the upcoming release, and longer-term priorities for **MiniFanControl**. Hardware safety (fail-closed defaults, HVCI compatibility, and zero unverified writes) remains the non-negotiable baseline for every item below.

---

## Shipped Foundations (`v1.0.0` → `v1.6.1`)

- **Core Fan Control, True BIOS Restoration & Layered Safety Hardening:** Dual independent APU + Sys fan curves (**Sys Fan** tracks the highest measured temperature across **both DDR5 SPD5118 RAM sticks & both NVMe SSDs**, with APU fallback and tripwire-exempt **acoustic slew-rate limiting**), zero-stutter async NVMe/SMBus/Radeon telemetry + 500 ms ACPI EC poll throttling & 3-sample median tach spike filtering, verified **KTHIN K8** (`recoreqich-k8`) profile, 3-pass stall-floor calibration with ≥88°C abort, **runtime fan-stall detection** (distinguishing disconnected tachometers), 4°C asymmetric cooldown hysteresis, ≥90°C thermal-throttling tripwire, out-of-process watchdog supervisor, centralized `SafetyPolicy` + immutable `Profile.IsReadOnly` / `HardwareWriteAuthority` write choke point, crash-handler stop/latch before BIOS Auto restore, shutdown write-inhibit + watchdog-last ordering, EC-contention SMN/ADL fallthrough + sensor staleness failsafe, `Global\Access_EC` / `Global\Access_ISABUS.HTP.Method` / `Global\Access_PCI` / `Global\Access_SMBUS.HTP.Method` bus locking, and faithful **True BIOS `Reset Auto`** restoration.
- **HVCI-First Security, Supply Chain, Coverage & Resource Soak Gates:** EV-signed PawnIO Priority-0 backend (`LpcIO.bin`, `LpcACPIEC.bin`, `AMDFamily17.bin`, `SmbusPIIX4.bin`) with per-module SHA256 pinning, hard-gated legacy `WinRing0` (`CVE-2020-14979`), full PE `VersionInfo` metadata, SignPath Foundation CI Authenticode signing pipeline + public [Code Signing & Privacy Policy](SECURITY.md#code-signing-policy), SLSA Build Provenance Attestations, **CodeQL C# security analysis**, SDK `.NET` security/reliability analyzers, **`.NET 10` Cobertura CI coverage reporting**, pure `AppSettings.Load` + `.bak` corruption recovery + `ConfigSchemaVersion=2`/`CustomProfileJson=`, hardened `SimpleJson` (64 KB cap + duplicate-key/NaN rejection), `minifan-helper.exe soak` GDI/USER/thread/heap leak gate, and `.NET 4.8` + `.NET 10.0-windows` CI builds with **162/162 automated self-tests**.
- **Modern Win11 UI, Deep Silicon Telemetry, Per-Game OSD & Global Localization:** Custom `ModernSlider` with anti-stall floor zone, unified `ThemePalette` dialogs, 4 OSD Studio presets + **Per-Game OSD Preset auto-switching** (with baseline capture & restore on game exit), minimized rate-limited safety tray notifications, direct AMD SMN `Tctl/Tdie`, HVCI-safe dual-DIMM DDR5 SPD5118 temps & live `ΔT` spreads, compact multi-column **CPU Cores & CPU Threads** OSD grids with automatic **Zen5/Zen5c & Intel P/E** hybrid badges and `APERF/MPERF` active boost clocks, merged **`Pwr / Fan`** Power Mode OSD row, WHQL ADL2 iGPU/PPT/NPU, NVIDIA NVML desktop GPU, multi-NVMe SMART + I/O, kernel-filtered Windows DXGI/DxgKrnl ETW Display Latency, Digital Foundry stutter graphs, 6 themes (including Xmas Edition), and **6 verified community translation packs** (`lang/de.json`, `fr.json`, `es.json`, `zh.json`, `ja.json`, `ko.json`).
- **Zero-UI Background Service, Headless AI Switching & S0ix Hardening:** ~1.8–5 MB RAM `MiniFanControlService` with GUI ↔ Service handoff, shared `%ProgramData%` config hot-reload, throttled **headless AI/LLM process detection** (`ollama.exe`, `lmstudio.exe`, `llama-server.exe`, and custom non-3D rules), Windows 11 Modern Standby (S0ix) screen-sleep/dark-wake epoch protection & BIOS duty-drift self-correction, **GMKtec NucBox K12 BIOS 2.07 / EC v2.02** support, fail-closed **ADREAMER AriesBox 10** IT5570E I2EC scanner (`minifan-helper.exe it5570-scan`), external `profiles/*.json` registry, and `minifan-helper.exe status --stream` JSONL output.

---

## Near-Term (`v1.6.x` – `v1.7.0`)

- [ ] **Basic / Advanced Progressive-Disclosure Dashboard Mode:** Add a clean Basic Mode toggle (default-friendly for newcomers: CPU/APU/Sys tiles, simplified curve, prominent Calibrate & Auto-Tune buttons) while preserving the full silicon/OSD dashboard in Advanced Mode.
- [ ] **1-Click Versioned Curve JSON Import/Export & Community Sharing:** Add file-based curve JSON export/import alongside a `profiles/curves/` sharing workflow and expanded `Loc` localization catalog coverage (`validate-lang` reports per-pack coverage %).
- [ ] **Enable Authenticode Release Signing (SignPath Foundation Reapplication / Certum Open Source):** CI signing hooks, PE `VersionInfo` metadata, and the public [Code Signing Policy](SECURITY.md#code-signing-policy) are already shipped; releases currently ship with `SHA256SUMS.txt` + GitHub SLSA Build Provenance Attestations while growing public adoption to reapply for SignPath Foundation (or adopting a Certum Open Source certificate) so release binaries clear Windows 11 Smart App Control & SmartScreen out of the box.
- [ ] **Official `winget` Package (`winget install kaiserc.MiniFanControl`):** Submit initial manifests to `microsoft/winget-pkgs` (targeting signed releases) and keep releases synced via `scripts/generate-winget-manifest.ps1`.
- [ ] **Expanded Verified Ryzen Mini PC Profiles:** Finalize verified I2EC fan-control registers for **ADREAMER AriesBox 10** (`it5570-scan`) and incorporate community-submitted `ec-probe-report.txt` / JSON profiles for additional GMKtec, Minisforum, Beelink, Aoostar, and TOPC Zen 4 / Zen 5 systems in `profiles/*.json`.
- [x] **CI Coverage Reporting (`.NET 10`):** Shipped via `dotnet-coverage` Cobertura XML reporting & step summaries on `Tests/MiniFanControl.Tests.csproj` without adding NuGet dependencies or touching the zero-dependency `.NET 4.8` `csc.exe` build path.
- [x] **Per-Game OSD Presets:** Shipped via 4-field `WorkloadRule` (`process|apu|sys|osdPreset`) with automatic baseline snapshot & restore on game exit.
- [x] **Community Localizations (`lang/*.json`):** Shipped 6 validated translation packs (`de`, `fr`, `es`, `zh`, `ja`, `ko`) verified by `minifan-helper.exe validate-lang` in CI.

---

## Next UX & Ecosystem Milestones (`v1.6.x` – `v2.0`)

- [ ] **Basic / Advanced Dashboard Toggle (Progressive Disclosure):** Optional compact "Basic" dashboard mode collapsing advanced silicon/power telemetry rows for a cleaner first-run experience while keeping full power-user telemetry one click away.
- [ ] **1-Click Curve Import / Export (Versioned JSON):** Add UI buttons in the curve editor to export/import individual custom fan curves using the existing strict `schemaVersion: 1` JSON format (paired with a community `profiles/curves/` library).
- [ ] **Session Telemetry Reports & Disk Logging (CSV / JSONL):** Optional continuous CSV/JSONL session logging plus an in-app Gaming / Thermal Session Summary export (peak/avg CPU/GPU/NVMe/RPM/power/FPS/0.1% lows and thermal events) to complement `minifan-helper.exe status --stream`.
- [ ] **MQTT & Home Assistant Integration:** Lightweight opt-in telemetry publisher (and read-only status / mode bridge) for 24/7 homelab, NAS, and local-LLM Mini PCs running `MiniFanControlService`.
- [ ] **PerMonitorV2 High-DPI Scaling:** Native vector/DPI-aware layout pass for crisp text on 125%–150% 4K displays beyond `DpiUnawareGdiScaled`.
- [ ] **Additional Super I/O Families:** Verified read/write profiles for Nuvoton `NCT67xx` and `IT8689E` desktop/Mini-ITX boards where safe dual-channel tachometer latching can be confirmed on physical hardware.

---

## Want to Help?

- **Have an unsupported Ryzen Mini PC?** Run **`Tools & Drivers ▾ → Submit Hardware Profile to GitHub (1-Click)`** (or `minifan-helper.exe submit-report`) and open a [Hardware Profile Request](https://github.com/kaiserc/MiniFanControl/issues/new/choose).
- **Want to contribute a language pack?** Copy `lang/template.json` to `lang/<code>.json` (see `de.json`, `fr.json`, `ko.json` for examples) and verify with `minifan-helper.exe validate-lang`.
- **Found a bug or have a feature idea?** See [CONTRIBUTING.md](CONTRIBUTING.md) and [SECURITY.md](SECURITY.md).
