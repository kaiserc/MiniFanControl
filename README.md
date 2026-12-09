# MiniFanControl â€” Native EC & Super I/O Fan Control for AMD Ryzen Mini PCs

[![GitHub Stars](https://raw.githubusercontent.com/kaiserc/MiniFanControl/badges/stars.svg)](https://github.com/kaiserc/MiniFanControl/stargazers)
[![GitHub Downloads](https://raw.githubusercontent.com/kaiserc/MiniFanControl/badges/downloads.svg)](https://github.com/kaiserc/MiniFanControl/releases)
[![Release: v1.6.1](assets/badges/release.svg)](https://github.com/kaiserc/MiniFanControl/releases)
[![CI](https://github.com/kaiserc/MiniFanControl/actions/workflows/ci.yml/badge.svg)](https://github.com/kaiserc/MiniFanControl/actions/workflows/ci.yml)
[![Windows x64](assets/badges/platform.svg)](https://github.com/kaiserc/MiniFanControl/releases)
[![Tests: 162/162 Passing](assets/badges/tests.svg)](Tests/README.md)
[![Security: Fail-Closed](assets/badges/security.svg)](#-safety--security-architecture)
[![Themes](assets/badges/themes.svg)](#key-features)
[![License: MIT](assets/badges/license.svg)](LICENSE)
[![Ko-fi](assets/badges/kofi.svg)](https://ko-fi.com/kaiser76)

<p align="center">
  <img src="assets/banner.svg" alt="MiniFanControl Banner" width="100%" />
</p>

<p align="center">
  <img src="assets/ui-main-wide-perf.png" alt="MiniFanControl Wide 2-Column Dashboard on GMKtec NucBox K12 â€” Live Hardware Telemetry, Custom Fan Curve Editor, and DF Corner Performance Monitor" width="95%" />
</p>

<details>
<summary>ðŸ“¸ <b>More Screenshots (Live Trend, APU &amp; Sys Fan Curves, and OSD Studio on GMKtec NucBox K12)</b></summary>

| Wide 2-Column Live Telemetry Trend | Single-Column Live Trend |
| :---: | :---: |
| <img src="assets/ui-live-telemetry.png" alt="Wide 2-Column Auto-Tuned Curve & Live Telemetry Trend" width="100%" /> | <img src="assets/ui-live-trend.png" alt="Live Multi-Sensor Telemetry Trend Graph" width="100%" /> |

| APU Fan Auto-Tuned Curve (14% Anti-Stall Floor) | Sys Fan Curve (Dedicated RAM / NVMe Tracking) |
| :---: | :---: |
| <img src="assets/ui-fan-curve-editor.png" alt="APU Fan Curve Editor with Calibrated 14% Anti-Stall Floor" width="100%" /> | <img src="assets/ui-sys-fan-curve.png" alt="Sys Fan Curve Tracking NVMe and DDR5 Temperatures" width="100%" /> |

| Live Performance &amp; DF Corner Analysis | Dedicated OSD Overlay Studio |
| :---: | :---: |
| <img src="assets/ui-digital-foundry-perf.png" alt="Live Performance Analysis with DF Corner Frametime Graph" width="100%" /> | <img src="assets/ui-osd-studio.png" alt="OSD Overlay Studio with Presets and Metric Toggles" width="100%" /> |

</details>

**MiniFanControl** is a lightweight, zero-dependency **Windows (C#/.NET)** fan controller, custom curve editor, and hardware telemetry/OSD suite engineered specifically for **AMD Ryzen Mini PCs** (hands-on verified on **GMKtec NucBox K12 (Ryzen 7 H 255)**, **TOPC TS-12C (Ryzen AI 9 HX 370)**, and **KTHIN K8 (Ryzen AI 9 HX PRO 370)**, plus hands-on read-only telemetry on the single-fan **ADREAMER AriesBox 10 (Ryzen 7 7840HS)** and shared-platform profiles for **GMKtec NucBox K8 Plus / K11** and **EVO-X1**).

Desktop fan utilities typically cannot control Ryzen Mini PCs because they use laptop-style **ITE IT5570E Embedded Controllers** or **ITE IT8613E** LPC Super I/O bridges with dual stacked blowers. MiniFanControl talks natively to both through **HVCI-safe EV-signed [PawnIO](https://pawnio.eu)** while enforcing fail-closed hardware protection.

---

## Quick Start (Windows 10 / 11)

1. **Download** the latest installer or portable ZIP from [**GitHub Releases**](https://github.com/kaiserc/MiniFanControl/releases).
2. **Install [PawnIO](https://pawnio.eu)** (free, EV-signed, **Windows 11 Memory Integrity / HVCI compatible**). MiniFanControl already bundles the SHA256-pinned signed PawnIO modules (`LpcIO.bin`, `LpcACPIEC.bin`, `AMDFamily17.bin`, `SmbusPIIX4.bin`) and includes a guided setup dialog on first launch.
3. **Run `MiniFanControl.exe`** (Run as Administrator for full fan control; launches in **Safe Read-Only Telemetry Mode** automatically if no driver is present).
4. **Calibrate & Auto-Tune (2-Step Setup):**
   - Run **3-Pass Fan Calibration** to discover your blower's exact physical minimum spin-up PWM floor (e.g., `22%` / ~750 RPM instead of a generic `30%` / ~1400 RPM) so fans never stall.
   - Click **`âœ¨ Auto-Tune`** to synthesize a calibrated 5-point curve that automatically adapts to your `Silent` / `Balanced` / `Perf` BIOS TDP mode.
5. **Optional Low-RAM Background Service Mode (`~1.8â€“5 MB` RAM / `~0.1%` CPU):** Enable **Tools & Drivers â–¾ â†’ Background Service Mode (Low RAM)** (or select it in the installer) to keep curves running silently without keeping the GUI open.

---

## Hardware Compatibility Matrix

| System Model / Platform | Processor | Controller | Fans | Control Mode & Verification Status |
| :--- | :--- | :--- | :---: | :--- |
| **GMKtec NucBox K12** | AMD Ryzen 7 H 255 (Radeon 780M) | ITE IT5570E EC @ `0xFE0B0400` / ACPI `0x62/0x66` | âœ… Dual | **Hands-On Verified Native (Dual EC)** â€” BIOS 1.07 & 2.07 / EC v2.02 |
| **TOPC TS-12C** | AMD Ryzen AI 9 HX 370 (Radeon 890M) | ITE IT8613E Super I/O (`0x0A30`) + EC | âœ… Dual | **Hands-On Verified Native (Dual PWM)** |
| **KTHIN K8 (`Recoreqich K8`)** | AMD Ryzen AI 9 HX PRO 370 (Radeon 890M) | ITE IT5570E EC v1.09 (`0x62/0x66`) | âœ… Dual | **Hands-On Verified Native (Dual EC)** â€” BIOS 1.09 |
| **ADREAMER AriesBox 10 / PB07** | AMD Ryzen 7 7840HS (Radeon 780M) | ITE IT5570E EC @ `LPC 0x4E` | 1 Fan | **Hands-On Tested â€” Safe Read-Only** (`0x70` Temp; I2EC Fan Scan Pending) |
| **GMKtec NucBox K8 Plus / K11** | AMD Ryzen 7 8845HS / 8945HS | ITE IT5570E EC @ `0xFE0B0400` | âœ… Dual | **Shared-Platform Profile** *(Awaiting Physical Unit Verification)* |
| **GMKtec EVO-X1** | AMD Ryzen AI 9 HX 370 (Radeon 890M) | ITE IT8613E Super I/O + EC | âœ… Dual | **Shared-Platform Profile** *(Awaiting Physical Unit Verification)* |
| **Generic Zen 4 / Zen 5 Mini PC** | AMD Ryzen 7000 / 8000 / AI 300 | ITE IT5570E / Aptio V EC | Auto | **Opt-In / EC Diff Scanner** (Read-Only Default) |
| **Unrecognized / Desktop PC** | Any unverified CPU / Motherboard | Unverified | â€” | **Safe Read-Only Telemetry Mode** |

> Have another Ryzen Mini PC? Run `minifan-helper.exe submit-report` (or **Tools & Drivers â–¾ â†’ Submit Hardware Profile**) to generate a PII-redacted probe report and open a [Hardware Profile Request](https://github.com/kaiserc/MiniFanControl/issues/new/choose).

---

## Key Features

- **Independent Dual-Fan Curves, Acoustic Slew-Rate & Stall Protection:** Separate curves for **APU Fan** (`max(CPU, iGPU)`) and **Sys Fan** (tracks the highest measured temp across **both DDR5 RAM sticks & both NVMe SSDs**, with APU fallback), 4Â°C asymmetric cooldown hysteresis, optional smooth acoustic slew-rate limiting (emergency â‰¥90Â°C tripwire exempt), 3-pass stall-floor calibration with â‰¥88Â°C thermal abort, runtime fan-stall detection, and 4 protected reference curves (`ðŸ”’`).
- **Low-RAM Windows Service, Headless AI Switching & Modern Standby (S0ix) Self-Healing:** `MiniFanControlService` runs headlessly at ~1.8â€“5 MB RAM (`~0.1%` CPU) with automatic GUI â†” Service handoff and live config hot-reload, automatic profile switching for 3D games and headless local-LLM servers (`ollama.exe`, `lmstudio.exe`, `llama-server.exe`, NPU load), minimized safety tray alerts, plus S0ix time-jump detection and `0xFF` Super I/O read-back self-healing after sleep/wake.
- **Deep Native Silicon & Storage Telemetry:** Direct AMD SMN `Tctl/Tdie` & per-core `APERF/MPERF` active boost clocks (via PawnIO `AMDFamily17.bin`), live dual-DIMM DDR5 SPD5118 hub temperatures & `Î”T` spread (via PawnIO `SmbusPIIX4.bin`), WHQL AMD ADL2 iGPU/PPT/NPU telemetry, NVIDIA NVML desktop GPU support, multi-NVMe SMART temps & R/W throughput, and live Adrenalin 26.x feature pills (`FreeSync`, `FSR`, `AFMF`, `Anti-Lag`, `RSR`, `RIS`).
- **Hook-Free In-Game OSD & Digital Foundry Graphs:** Zero-injection RTSS FPS/frametime reader + native Windows **DXGI/DxgKrnl ETW Display Latency** tracking, compact multi-column **CPU Cores** & **CPU Threads** grids with automatic **Zen5 / Zen5c** (and Intel P/E) hybrid color coding & badges, merged `Pwr / Fan` Power Mode readout, `Split (DF)` / `DF Zoom` / `DF Corner` stutter graphs, 4 scale tiers (`100%`â€“`185% 4K`), horizontal/vertical layouts, and `Ctrl+Alt+F9` hotkeys. *(By design, the hook-free overlay avoids DLL injection for anti-cheat safety and displays over **Borderless Fullscreen & Windowed** games rather than legacy exclusive fullscreen.)*
- **6 Built-In Themes:** System Auto, Dark, Light, AMD Radeon Crimson, MSI Afterburner, and **Xmas Edition** (Snow-White / Jet-Black / Crimson with snowflake watermarks).

### Why MiniFanControl? (vs. FanControl & NBFC)

| Capability | **MiniFanControl** | **FanControl** | **NBFC / NBFC-Revived** |
| :--- | :---: | :---: | :---: |
| **Ryzen Mini PC Dual-Blower EC (`IT5570E`) & `IT8613E` Super I/O** | âœ… Native & Verified | âš ï¸ Rarely supported on Mini PCs | âš ï¸ Manual XML config |
| **Windows 11 Memory Integrity (HVCI) Compatible (`PawnIO` EV-Signed)** | âœ… Priority-0 Default | âš ï¸ Legacy `WinRing0` blocked unless PawnIO plugin | âš ï¸ Legacy driver issues |
| **3-Pass Physical Stall-Floor Calibration & Runtime Stall Detection** | âœ… Built-in (~22% quiet idle) | âš ï¸ Manual spin-up test | âŒ No |
| **True BIOS Curve / Mode Restoration + Out-of-Process Watchdog** | âœ… Monotonic watchdog + read-back | âŒ In-process only | âŒ No |
| **HWiNFO64 / CapFrameX `Global\Access_*` Bus Mutex Coexistence** | âœ… Full 4-bus locking | âš ï¸ Depends on plugin | âŒ No |
| **DDR5 SPD5118 `Î”T`, Zen5/5c Core Grids & Hook-Free DF OSD** | âœ… Native built-in | âŒ External tools required | âŒ No |

| Horizontal DF Corner In-Game OSD | Vertical Full Audit In-Game OSD (12C/24T Zen5/5c + Twin DF Graphs) |
| :---: | :---: |
| <img src="assets/ingame-osd-overlay.jpg" alt="MiniFanControl In-Game Horizontal DF Corner OSD Overlay" width="100%" /> | <img src="assets/ingame-osd-vertical-full.jpg" alt="MiniFanControl In-Game Vertical Full Audit OSD Overlay with Zen5/Zen5c Core & Thread Grids, Dual-DIMM DDR5, Dual NVMe, and Digital Foundry Twin Graphs" width="100%" /> |

---

## Safety & Security Architecture

MiniFanControl is built **fail-closed** from the ground up:

- **PawnIO-First (HVCI-Safe) & SHA256 Pinning:** Priority 0 uses EV-signed **PawnIO** with Authenticode-verified `PawnIOLib.dll` and **SHA256-pinned bytecode modules** (`LpcIO.bin`, `LpcACPIEC.bin`, `AMDFamily17.bin`, `SmbusPIIX4.bin`). Optional manual `inpoutx64.dll` drop-in is SHA256-pinned under a `FileShare.Read` anti-TOCTOU lock; legacy `WinRing0` (CVE-2020-14979) is **hard-gated off by default** (`AllowLegacyWinRing0=1` explicit opt-in required).
- **Strict Port & Physical Memory Allowlists:** Single fail-closed choke point blocks sensitive motherboard/CPU ports (`0x70/71`, `0x92`, `0xCF9`, PIC/PIT) and restricts physical writes exclusively to verified EC MMIO registers.
- **Out-of-Process Watchdog & â‰¥90Â°C Tripwire:** Independent `minifan-helper.exe watchdog` monitors heartbeats with monotonic `Stopwatch` timing and restores native BIOS Auto (`0x00`) with read-back verification on crash/hang. A â‰¥90Â°C emergency tripwire forces 100% cooling even if the read-only latch is active.
- **HWiNFO64 / CapFrameX Bus Synchronization:** Coordinates via `Global\Access_EC`, `Global\Access_ISABUS.HTP.Method`, `Global\Access_PCI`, and `Global\Access_SMBUS.HTP.Method` with least-privilege `AuthenticatedUserSid` DACLs, surfacing a UI warning banner if `Global\` mutex creation degrades to `Local\`.
- **Verifiable Supply Chain & Code Signing Policy:** GitHub Actions CI builds test-free `.NET 4.8` & `.NET 10.0-windows` binaries, runs **162 automated self-tests** in a dedicated test assembly (`Tests/MiniFanControl.Tests.csproj`) with `.NET 10` Cobertura coverage reporting plus a GDI/USER/heap resource soak gate (`minifan-helper.exe soak`) and CodeQL C# analysis, supports Authenticode release signing via [SignPath.io](https://signpath.io/) / [SignPath Foundation](https://signpath.org/) (see our [Code Signing & Privacy Policy](SECURITY.md#code-signing-policy)), publishes `SHA256SUMS.txt`, and generates GitHub **Build Provenance Attestations** (`actions/attest-build-provenance`). Verify any downloaded artifact locally with the GitHub CLI:
  ```powershell
  gh attestation verify MiniFanControl-Setup-v1.6.1.exe --repo kaiserc/MiniFanControl
  ```

---

## CLI & Power-User Automation (`minifan-helper.exe`)

```powershell
# One-shot JSON telemetry or continuous JSONL stream (for jq / Telegraf / Grafana / Python)
.\minifan-helper.exe status
.\minifan-helper.exe status --stream --interval 1000

# Fan & thermal mode control (clamped to calibrated anti-stall floor unless --force)
.\minifan-helper.exe mode 0                 # 0=Balanced, 1=Performance, 2=Silent
.\minifan-helper.exe fan1 60                # Set APU fan to 60% PWM (0=BIOS Auto)
.\minifan-helper.exe auto                   # Restore BIOS Automatic control

# Background Windows Service & headless daemon
.\minifan-helper.exe service-install        # Install & start MiniFanControlService
.\minifan-helper.exe service-status         # Inspect service state
.\minifan-helper.exe daemon                 # Run foreground headless fan loop

# Diagnostics, hardware reports, 157-point self-test suite & resource soak gate
.\minifan-helper.exe dump --json
.\minifan-helper.exe submit-report
.\minifan-helper.exe latency
.\minifan-helper.exe test
.\minifan-helper.exe soak --seconds 10
```

### Build from Source

- **Zero Tools Required (.NET 4.8):** Run `build-windows.bat` (uses Windows' inbox x64 C# 5 `csc.exe` with `/optimize+ /debug-`; compiles `Tests/` only into `minifan-helper.exe` so `MiniFanControl.exe` stays lean).
- **.NET 10 SDK Multi-Target:** Run `dotnet build -c Release` (note: keep source C# 5 compatible for the inbox `csc.exe` standalone build).

---

## Documentation Index

| Document | Contents |
| :--- | :--- |
| [**User & Hardware Tuning Guide (`GUIDE.md`)**](GUIDE.md) | Setup walkthrough, calibration, OSD Studio, EC register map (`0xFE0B0400`), `minifancontrol.cfg` schema, and FAQ |
| [**157-Point Automated Test Suite (`Tests/README.md`)**](Tests/README.md) | Full catalog of all 157 safety, driver, mutex, calibration, parser, soak, per-game OSD, i18n, and service-mode tests |
| [**Hardware Validation Matrix (`HARDWARE_VALIDATION.md`)**](HARDWARE_VALIDATION.md) | 6-profile register matrix, oscilloscope protocols, and IT8613E PWM polarity specs |
| [**Public Roadmap (`ROADMAP.md`)**](ROADMAP.md) | Completed milestones, upcoming release priorities, and planned hardware/distribution work |
| [**Changelog (`CHANGELOG.md`)**](CHANGELOG.md) & [**Release Notes (`RELEASE_NOTES.md`)**](RELEASE_NOTES.md) | Release history and architectural hardening log |
| [**Contributing (`CONTRIBUTING.md`)**](CONTRIBUTING.md) | Safety principles, C# 5 build rules, and submitting new Mini PC profiles |
| [**Visual Overview Deck (`docs/MiniFanControl-Overview.pptx`)**](docs/MiniFanControl-Overview.pptx) | 7-slide architecture and feature presentation |

---

## â­ Star History

If MiniFanControl helps keep your Ryzen Mini PC cool and quiet, consider giving the repo a star!

[![Star History Chart](https://api.star-history.com/svg?repos=kaiserc/MiniFanControl&type=Date)](https://www.star-history.com/#kaiserc/MiniFanControl&Date)

---

## â˜• Support & Safety Disclaimer

- **Support development on Ko-fi:** [ko-fi.com/kaiser76](https://ko-fi.com/kaiser76)
- **Disclaimer:** Direct Embedded Controller and Super I/O register control is performed at your own risk. MiniFanControl enforces fail-closed profiles, stall-floor clamping, 4Â°C cooldown hysteresis, out-of-process watchdog supervision, read-back verification, and `Global\Access_EC` bus locking, but always verify adequate airflow when tuning custom curves.
