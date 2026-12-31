# MiniFanControl — Native EC & Super I/O Fan Control for Ryzen Mini PCs, NAS & Desktop PCs

[![GitHub Stars](https://raw.githubusercontent.com/kaiserc/MiniFanControl/badges/stars.svg)](https://github.com/kaiserc/MiniFanControl/stargazers)
[![GitHub Downloads](https://raw.githubusercontent.com/kaiserc/MiniFanControl/badges/downloads.svg)](https://github.com/kaiserc/MiniFanControl/releases)
[![Release: v1.9.4](assets/badges/release.svg)](https://github.com/kaiserc/MiniFanControl/releases)
[![CI](https://github.com/kaiserc/MiniFanControl/actions/workflows/ci.yml/badge.svg)](https://github.com/kaiserc/MiniFanControl/actions/workflows/ci.yml)
[![Windows x64](assets/badges/platform.svg)](https://github.com/kaiserc/MiniFanControl/releases)
[![Tests: 231/231 Passing](assets/badges/tests.svg)](Tests/README.md)
[![Security: Fail-Closed](assets/badges/security.svg)](#-safety--security-architecture)
[![Themes](assets/badges/themes.svg)](#key-features)
[![Languages: 7 (EN | 한국어 | 中文 | DE | ES | FR | 日本語)](assets/badges/languages.svg)](lang/)
[![License: MIT](assets/badges/license.svg)](LICENSE)
[![Ko-fi](assets/badges/kofi.svg)](https://ko-fi.com/kaiser76)

<p align="center">
  <img src="assets/banner.svg" alt="MiniFanControl Banner" width="100%" />
</p>

<p align="center">
  <img src="assets/ui-main-wide-perf.png" alt="MiniFanControl Standby OLED Wide 2-Column Dashboard — Live Hardware Telemetry, Per-Fan Curve Editor, and DF Corner Performance Monitor" width="95%" />
</p>

<details>
<summary>📸 <b>More Screenshots (HWiNFO64 Live Sensors Table, Live Trend, Fan Curves, Vertical OSD &amp; OSD Studio)</b></summary>

| Wide 2-Column HWiNFO64 Live Sensors Table | Wide 2-Column Live Telemetry Trend |
| :---: | :---: |
| <img src="assets/ui-live-sensors.png" alt="Wide 2-Column HWiNFO64-Style Live Hardware Sensors Table (Standby OLED)" width="100%" /> | <img src="assets/ui-live-telemetry.png" alt="Wide 2-Column Auto-Tuned Curve & Live Telemetry Trend (Standby OLED)" width="100%" /> |

| Fan Curve Editor &amp; Per-Fan Temperature Target | Dashboard + Standby OLED Vertical OSD Overlay |
| :---: | :---: |
| <img src="assets/ui-fan-curve-editor.png" alt="Per-Fan Curve Editor with Temperature Target Selector & Calibrated Floor (Standby OLED)" width="100%" /> | <img src="assets/ui-main-osd.jpg" alt="MiniFanControl Dashboard with Matched Standby OLED Vertical In-Game OSD Overlay" width="100%" /> |

| Live Performance &amp; DF Corner Analysis | Dedicated OSD Overlay Studio |
| :---: | :---: |
| <img src="assets/ui-digital-foundry-perf.png" alt="Live Performance Analysis with DF Corner Frametime Graph (Standby OLED)" width="100%" /> | <img src="assets/ui-osd-studio.png" alt="OSD Overlay Studio with Presets and Metric Toggles" width="100%" /> |

</details>

**MiniFanControl** is a lightweight, self-contained **Windows (C#/.NET)** fan controller, custom curve editor, HWiNFO64-style live hardware sensors monitor, and hook-free OSD suite built for **AMD Ryzen Mini PCs**, **Multi-Fan NAS enclosures (3–6 fans)**, and **Desktop AMD AM5 / AM4 PCs** (via native **Nuvoton** `NCT6687D-R`/`NCT6687D`/`NCT6798D`–`NCT6701D` & **ITE** `IT86xx`/`IT87xx` Super I/O support — live-verified writable on **GMKtec NucBox K12**, **TOPC TS-12C**, **KTHIN K8**, and **MSI MAG X870E TOMAHAWK WIFI + Ryzen 7 9800X3D**, plus safe read-only telemetry profiles for **ADREAMER AriesBox 10** and **GMKtec NucBox K8 Plus / K11 / EVO-X1**). Direct hardware fan control uses the free, HVCI-safe EV-signed **[PawnIO](https://pawnio.eu)** driver.

Desktop fan utilities typically cannot control Ryzen Mini PCs because they use laptop-style **ITE IT5570E Embedded Controllers** or **ITE IT8613E** LPC Super I/O bridges with dual stacked blowers. MiniFanControl talks natively to both through **HVCI-safe EV-signed [PawnIO](https://pawnio.eu)** while enforcing fail-closed hardware protection.

---

## Choose Your Path

| If you are a… | Start here | Highlights for your setup |
| :--- | :--- | :--- |
| **🖥️ Mini PC Owner** *(Ryzen 3000–AI 300, DDR4 or DDR5)* | **Quick Start → 3-Pass Calibration → Auto-Tune** | Quiet blower curves with anti-stall floor protection, **Acoustic Resonance Avoid Bands** (skip cabinet/bearing whine like `42-48%`), per-fan **Soft Max %**, automatic **DDR5 SPD5118 / DDR4 JC42.4** RAM temps, and 1-click **Basic Mode**. |
| **🖥️ Desktop PC Owner** *(AMD AM5 / AM4 — Nuvoton or Gigabyte ITE Super I/O)* | **Header & Pump Wizard → Tier 2 Safe Pairing → Setup Assistant** | Native **Nuvoton `NCT6687D-R` / `NCT6687D` / `NCT6798D`–`NCT6701D`** (MSI, ASUS, ASRock, Gigabyte) & **Gigabyte desktop ITE `IT8686E`–`IT8696E`** support with **SMBIOS board-aware silkscreen labeling**, **interactive AIO Pump Protection Wizard** (mark any header read-only + write choke-point guard), **5% desktop PWM floor** (honored across curves, slew limiting & JSON import), strict per-fan tab curves with selectable **`Target:`** temperature sensors (`CPU`, `GPU`, `CPU / GPU`, `Chassis`, `VRM / Chipset`, `RAM`, `NVMe`, `Storage`), **Basic Mode** showing CPU + all active fans, dedicated **`FPS`** tile, **HWiNFO64-style Live Sensors Table** (`Simple`/`Full` + detachable Pop-Out window), and **Total System Power (Est)** (AMD RAPL CPU + GPU + RAM + NVMe), **GPU Fan/VRAM/Hotspot**, **PCH**, & **ATX `+12V/+5V/+3.3V`/Vcore** telemetry. |
| **🗄️ NAS & Workstation Owner** *(3–6 fans, 24/7 headless)* | **Tier 2 Super I/O Pairing → Multi-Fan Curves → Service Mode** | Independent 1–6 fan control (APU, Sys, HDD Bay, Rear Exhaust, SSD, PCIe) driven by **up to 12 NVMe + SATA HDD** temps (USB excluded by default), per-fan acoustic limits, low-RAM **Windows Service (`~1.8–5 MB`)**, and **MQTT / Home Assistant**. |
| **🎮 Gaming Enthusiast** *(Borderless / Windowed + OLED)* | **OSD Studio → Pick Preset → `Ctrl+Alt+F9`** | Hook-free Digital Foundry frametime/stutter graphs, **OLED Safe + Pixel Shift**, passive **CapFrameX 1.9.3** (`2x`/`3x`/`4x` FG & FSR/DLSS/XeSS versions — Active vs. Detected), live AMD **FSR4/MFG** badges, and automatic **Run History** session reports. |

---

## Quick Start (Windows 10 / 11)

1. **Download** the latest installer or portable ZIP from [**GitHub Releases**](https://github.com/kaiserc/MiniFanControl/releases).
2. **Install [PawnIO](https://pawnio.eu)** (free, EV-signed, **Windows 11 Memory Integrity / HVCI compatible**). MiniFanControl already bundles the SHA256-pinned signed PawnIO modules (`LpcIO.bin`, `LpcACPIEC.bin`, `AMDFamily17.bin`, `SmbusPIIX4.bin`) and includes a guided setup dialog on first launch.
3. **Run `MiniFanControl.exe`** (Run as Administrator for full fan control; launches in **Safe Read-Only Telemetry Mode** automatically if no driver is present).
4. **Calibrate & Auto-Tune (2-Step Modeless Setup):**
   - Run **3-Pass Fan Calibration** (at idle — fans briefly drop to 0 RPM during the spin-up sweep, while live trend/perf/curve graphs stay interactive) to discover your blower's exact physical minimum spin-up PWM floor (e.g., `22%` / ~750 RPM instead of a generic `30%` / ~1400 RPM) so fans never stall.
   - Click **`✨ Auto-Tune`** to synthesize a calibrated 5-point curve that automatically adapts to your `Silent` / `Balanced` / `Perf` BIOS TDP mode, or import/export versioned JSON curves (`profiles/curves/`).
5. **Optional Low-RAM Background Service Mode (`~1.8–5 MB` RAM / `~0.1%` CPU):** Enable **Tools & Drivers ▾ → Background Service Mode (Low RAM)** (or select it in the installer) to keep curves and optional MQTT/Home Assistant telemetry running silently without keeping the GUI open.

---

## Hardware Compatibility Matrix

> **Verification Status Legend:**
> - **Tier 1 — Hands-On Verified Native:** Physically bench-tested on real hardware (`gmktec-k12`, `topc-ts12c`, `recoreqich-k8`); active fan control unlocks automatically on DMI match.
> - **Tier 2 — Advisory / User-Paired Super I/O:** Standard ITE / Nuvoton silicon recognized with live read-only RPMs; per-channel control unlocks locally only after the **Header & AIO Pump Protection Wizard + Safe 3-Second Pairing Test** confirms BIOS restore *(not individually bench-verified unless explicitly noted)*.
> - **Tier 3 — Community Read-Only (`profiles/*.json`):** Ships strictly fail-closed read-only (`isReadOnly: true`, `isVerified: false`); requires explicit local SHA-256 + DMI authorization.
> - **Tier 4 / Forensics Log ([`docs/INSPECTED_HARDWARE_LOG.md`](docs/INSPECTED_HARDWARE_LOG.md)):** Evidence catalog of **157 AMD Ryzen models across 39 brands** (PCB/fan/IC/BIOS teardowns & probe reports) — unlisted proprietary or firmware-locked ECs stay strictly read-only with zero blind writes.

| System Model / Platform | Processor | Controller | Fans | Control Mode & Verification Status |
| :--- | :--- | :--- | :---: | :--- |
| **GMKtec NucBox K12** | AMD Ryzen 7 H 255 / 8845HS (Radeon 780M) | ITE IT5570E EC @ `0xFE0B0400` / ACPI `0x62/0x66` | ✅ Dual | **Hands-On Verified Native (Dual EC)** — BIOS 1.07 & 2.07 / EC v2.02 |
| **TOPC TS-12C** | AMD Ryzen AI 9 HX 370 (Radeon 890M) | ITE IT8613E Super I/O (`0x0A30`) + EC | ✅ Dual | **Hands-On Verified Native (Dual PWM)** |
| **KTHIN K8 (`Recoreqich K8`)** | AMD Ryzen AI 9 HX PRO 370 (Radeon 890M) | ITE IT5570E EC v1.09 (`0x62/0x66`) | ✅ Dual | **Hands-On Verified Native (Dual EC)** — BIOS 1.09 |
| **ADREAMER AriesBox 10 / PB07** | AMD Ryzen 7 7840HS (Radeon 780M) | ITE IT5570E EC @ `LPC 0x4E` | 1 Fan | **Hands-On Tested — Safe Read-Only** (`0x70` Temp; I2EC Fan Scan Pending) |
| **GMKtec NucBox K8 Plus** | AMD Ryzen 7 8845HS (Radeon 780M) | ITE IT8613E Super I/O (`0x2E`/`0x0A30`, Ch2/Ch3; Issue #12) | ✅ Dual | **Safe Read-Only** *(Eligible for Tier 2 User-Paired Super I/O Unlock; Awaiting Confirmation)* |
| **GMKtec NucBox K11** | AMD Ryzen 9 8945HS (Radeon 780M) | ITE IT5570E EC @ `0xFE0B0400` | ✅ Dual | **Safe Read-Only** *(Awaiting Physical Unit Verification)* |
| **GMKtec EVO-X1** | AMD Ryzen AI 9 HX 370 (Radeon 890M) | ITE IT8613E Super I/O + EC | ✅ Dual | **Safe Read-Only** *(Eligible for Tier 2 User-Paired Super I/O Unlock)* |
| **Standard Super I/O Mini PC / NAS / MoDT** *(e.g., AOOSTAR WTR MAX `HCAR7000-NR` / WTR Pro / GODZ / MACO, Topton / CWWK `N17` Ryzen NAS, GMKtec K6 / K8 / M6 / M7 / M7 Pro / EVO-X1 Pro / NEO-X1 Pro, Beelink SER5–SER10 / GTR7–GTR9 Pro / ME Pro AI 470 NAS, ACEMAGIC F5A, Minisforum BD770i / BD790i / BD795i SE / BD895i SE / BD795M `F1FXM` / MS-S1 Max / N5 Max / AtomMan G7 PT / AI X1 Lite & Pro)* | AMD Ryzen / x86 with ITE `IT8613E` / `IT8622E` / `IT8625E` / `IT8620E` / `IT8728F` | Chip-Specific ITE IT86xx / IT87xx Super I/O (`IT8613E`/`8622E`: 5-PWM `0x1E/1F`; `IT8625E`/`8665E`: 6-PWM `0x1E/1F/92`; `IT8620E`–`8696E`: 6-PWM `0x7F/A7/AF`; `IT8728F`: 5-tach / 3-PWM) | ✅ 1–6 Ch | **Tier 2: Live Read-Only RPMs + Per-Channel Safe Pairing Unlock** *(Board Not Bench-Verified; unverified/tach-only channels stay RO)* |
| **Desktop AMD AM5 / AM4 Motherboards (Nuvoton & Gigabyte ITE Super I/O)** *(e.g., MSI MAG X870E TOMAHAWK WIFI, ASUS/ASRock/Gigabyte AM4 & AM5)* | AMD Ryzen 3000 / 5000 / 7000 / 9000 (AM4 & AM5, e.g., 9800X3D) | Nuvoton **`NCT6687D-R`** (MSI AM5 800-series eSIO + `0xCF8/0xA01` handshake, 11 headers), **`NCT6687D`/`6686D`/`6683D`** (8 headers), **`NCT6798D`/`6799D`/`6701D`/`6791D`–`6797D`/`6779D`** (banked `0x4E`, 7 headers), & Gigabyte desktop **ITE `IT8686E`/`8688E`/`8689E`/`8696E`** | ✅ 1–6 Ch *(AIO Pump RO)* | **Tier 2: Header & Pump Wizard + Per-Channel Safe Pairing Unlock** *(Live-tested on MSI X870E Tomahawk `NCT6687D-R`; user-confirmable AIO pump headers stay strictly RO + write-guarded)* |
| **Community / Scanned Profiles (`profiles/*.json`)** *(e.g., Sixunited `AXB35-02` / `ARB19D-03` / `ARB37` / `AKB52-02`)* | Any Ryzen Mini PC / NAS | EC or Super I/O (`fanCount` 1–4, PWM-only supported) | ✅ 1–4 Ch | **Tier 3: Read-Only Default + SHA-256 & DMI-Bound User Unlock** (`UserAuthorizedExternal`) |
| **Generic Ryzen Mini PC (DDR4 / DDR5)** | AMD Ryzen 3000 / 4000 / 5000 / 6000 / 7000 / 8000 / AI 300 | ITE IT5570E / Aptio V EC + DDR4 JC42.4 / DDR5 SPD5118 | Auto | **Safe Read-Only** *(EC Diff Scanner / Tier 3 Opt-In)* |
| **Unrecognized Proprietary EC** | Any unverified CPU / Motherboard | Unverified EC | — | **Tier 4: Safe Read-Only Telemetry Mode** (Zero blind EC writes) |

> **Shipped Tier 3 Community Profiles ([`profiles/`](profiles/README.md), strictly read-only until locally SHA-256 + DMI authorized):**
> - **[`sixunited-axb35-strix-halo.json`](profiles/sixunited-axb35-strix-halo.json)** — Sixunited `AXB35` / `AXB35-02` / `SU_AXB35_FB11` Strix Halo (*GMKtec EVO-X2, BOSGAME M5, FEVM FA-EX9, Morefine H1, PELADN YO1, NIMO AI MiniPC, Corsair AI Workstation 300*)
> - **[`sixunited-arb19d-bosgame-m4.json`](profiles/sixunited-arb19d-bosgame-m4.json)** — Sixunited `ARB19D-03` (*BOSGAME M4 / M4 Neo*)
> - **[`sixunited-arb37-bosgame-m1-m2.json`](profiles/sixunited-arb37-bosgame-m1-m2.json)** — Sixunited `ARB37` (*BOSGAME M1 / M2*)
> - **[`sixunited-akb52-vta439.json`](profiles/sixunited-akb52-vta439.json)** — Sixunited `AKB52-02` (*BOSGAME VTA-439*)
>
> Have another Ryzen Mini PC? Run `minifan-helper.exe submit-report` (or **Tools & Drivers ▾ → Submit Hardware Profile**) to generate a PII-redacted probe report and open a [Hardware Profile Request](https://github.com/kaiserc/MiniFanControl/issues/new/choose).

### 4-Tier Hardware Trust & Unlock Model

| Tier | Hardware Class | Default State | How Fan Control Unlocks | Evidence Level |
| :---: | :--- | :--- | :--- | :--- |
| **1** | Built-In Verified (`gmktec-k12`, `topc-ts12c`, `recoreqich-k8`) | Active Control | Automatic on DMI match | Physically bench-verified motherboard |
| **2** | Standard ITE & Nuvoton Super I/O (ITE `IT8613E`/`IT8622E` 5-PWM, `IT8625E`/`IT8620E`–`IT8696E` 6-PWM, `IT8728F` 3-PWM; Nuvoton `NCT6687D-R`, `NCT6687D`/`6686D`/`6683D`, `NCT6798D`/`6799D`/`6701D`/`6791D`–`6797D`/`6779D` — e.g., **AOOSTAR WTR MAX**, **NucBox K8 Plus**, **MSI MAG X870E TOMAHAWK WIFI**) | Live Read-Only RPMs (per chip max) | 1-click **Per-Channel Safe Pairing Test** (probes & restores each eligible PWM header independently while keeping AIO `PUMP FAN` read-only; bound to `DMI + ChipID + BaseAddr`; withheld if BIOS restore fails) | Standard silicon recognized, locally **User-Paired** *(board not bench-verified)* |
| **3** | Community / Scanned Profiles (`profiles/*.json`, EC Diff Scanner — e.g., **Minisforum N5**) | Safe Read-Only | Inspect live **Hardware Permissions Summary**, then opt-in (`ProfileId + SHA-256 + DMI` bound; auto-revokes on 1-byte edit) | Community profile, locally **User-Authorized** *(not bench-verified)* |
| **4** | Unknown Proprietary EC (`unknown-safe`) | Safe Read-Only | Stays fail-closed (zero blind EC writes); submit report or run EC Diff Scanner | Unverified hardware |

---

## Key Features

- **Multi-Channel Fan Curves (1–6 Fans / NAS & Desktop Ready), Per-Fan Temperature Targets & Curve Axis-Lock:** Separate curves for **CPU/APU Fan**, **Sys Fan**, and **Extra Fan Channels (Fan 3–6)** with a per-tab **`Target:`** temperature source selector (`Auto`, `CPU`, `GPU`, `CPU / GPU (Max)`, `Chassis Ambient`, `VRM / Chipset`, `RAM (DDR5)`, `RAM & NVMe`, `NVMe SSD`, `SATA HDD`, `Storage`) — defaulting automatically to `CPU` / `CPU / GPU` on desktop PCs and `CPU / iGPU` / `RAM & NVMe` / `Storage` on Mini PCs & NAS, plus **PWM-only stall-guard exemption** (`HasTachometer = false`). Includes a dedicated **`FPS`** telemetry tile alongside **`CHASSIS`**, 4°C asymmetric cooldown hysteresis, optional smooth acoustic slew-rate limiting, **Acoustic Resonance Avoid Bands** & **Per-Fan Soft Max `%` Ceilings** (all strictly bypassed by the emergency ≥90°C tripwire), **Axis-Lock curve dragging** (`Ctrl` locks °C, `Alt` locks %, `Shift` snaps 5×), decoupled modeless 3-pass stall-floor calibration with ≥88°C abort & idle readiness advisory, sustained runtime fan-stall protection, **1-click Basic / Advanced Dashboard Mode**, and **versioned JSON curve import/export** (`profiles/curves/`) with automatic local anti-stall floor clamping.
- **4-Tier Hardware Trust & Instant Super I/O Adoption:** Replaces strict read-only lockouts on unlisted boards with explicit, revocable trust tiers: **Tier 1** (physically bench-verified motherboards), **Tier 2** (**Standard Super I/O — User-Paired**, board not bench-verified: ITE `IT86xx`/`IT87xx` systems expose live Ch1–Ch6 RPMs immediately and offer a 1-click **Safe 3-Second Pairing Test** on first launch or under `Tools & Drivers` covering all 6 standard ITE PWM channels `0x15/63`–`0xAF/AB`, bound to DMI + Chip ID + Base Address, withholding unlock if BIOS restore cannot be verified), **Tier 3** (community `profiles/*.json` & EC Scanner profiles load read-only and require explicit approval after inspecting a live register-permissions summary, bound to `SHA-256 + DMI` with duplicate-channel validation), and **Tier 4** (unknown proprietary ECs stay strictly fail-closed read-only).
- **Low-RAM Windows Service, MQTT / Home Assistant & Modern Standby (S0ix) Self-Healing:** `MiniFanControlService` runs headlessly at ~1.8–5 MB RAM (`~0.1%` CPU) with native COM Task Scheduler 2.0 autostart, automatic GUI ↔ Service handoff, live config hot-reload, automatic profile switching for 3D games and headless local-LLM servers (`ollama.exe`, `lmstudio.exe`, `llama-server.exe`, NPU load), opt-in **zero-dependency MQTT 3.1.1 telemetry & Home Assistant Auto-Discovery** (optional TLS + DPAPI-encrypted password, strictly read-only outbound), minimized safety tray alerts, and S0ix wake protection.
- **Deep Native Silicon & 12-Drive NAS Storage Telemetry, Live FSR4/FG Badges & Session Reports:** Direct AMD SMN `Tctl/Tdie` (Ryzen 3000–AI 300 including cold-room `CUR_TEMP_RANGE_SEL` Bit 19) & per-core `APERF/MPERF` active boost clocks (via PawnIO `AMDFamily17.bin`), live dual-DIMM **DDR5 SPD5118 & DDR4 JC42.4 TSOD** temperatures & `ΔT` spread (via PawnIO `SmbusPIIX4.bin` with EE1004 Page-0 recovery), WHQL AMD ADL2 iGPU/PPT/NPU telemetry, NVIDIA NVML desktop GPU support, **up to 12-drive multi-NVMe + SATA HDD temperatures** with **USB drive exclusion** & stable `Serial|Model` identity, live hook-free **AMD `HKIDs` FSR4/MLFG/MFG/RR/NRC** & passive **CapFrameX 1.9.3 Vulkan/D3D** (`2x`/`3x`/`4x` FG multiplier + live `FSR`/`DLSS`/`XeSS` versions) badges, **Smart Game Library detection**, **previous-session Event Log crash diagnostics**, **Gaming & Thermal Session Summary Reports** (`.txt` / `.json`), automatic per-game **Run History**, and **continuous CSV / JSONL disk logging**.
- **Hook-Free In-Game OSD, OLED Burn-In Mitigation & Digital Foundry Graphs:** Non-activating (`WS_EX_NOACTIVATE`) floating overlay with passive RTSS FPS/frametime reader + native Windows **DXGI/DxgKrnl ETW Display Latency**, compact multi-column **CPU Cores** & **CPU Threads** grids with automatic **Zen5 / Zen5c** (and Intel P/E) hybrid badges, merged `Pwr / Fan` Power Mode readout, `Split (DF)` / `DF Zoom` / `DF Corner` stutter graphs, **`OLED Safe`** low-luminance preset + **60s orbital Pixel Shift** (burn-in mitigation), full-width **`⬌ Edge Strip`** top/bottom layout, in-overlay **Run History (Last 3)** mini-table, 4 scale tiers (`100%`–`185% 4K`), and `Ctrl+Alt+F9` hotkeys. *(By design, the hook-free overlay avoids DLL injection and displays over **Borderless Fullscreen & Windowed** games rather than legacy exclusive fullscreen; compatibility with individual anti-cheat systems may vary.)*
- **Native `PerMonitorV2` High-DPI Scaling, Multi-Monitor Pop-Out Windows & 7 Built-In Themes:** Crisp native vector scaling across 100%–200%+ / 4K and mixed-DPI monitors (`WM_DPICHANGED`), HWiNFO64-style **Live Sensors Table** (incl. **AMD XDNA / XDNA 2 NPU** & live per-core boost clocks) plus detachable Always-On-Top **`⧉ Pop Out`** windows for **Sensors**, **Live Trend**, and **Live Perf**, paired with **`Standby OLED (Obsidian & Orange)`** *(default)*, System Auto, Dark, Light, AMD Radeon Crimson, MSI Afterburner, and **Xmas Edition** themes plus 6 community localization packs (`lang/*.json`).

### Why MiniFanControl? (vs. FanControl & NBFC)

| Capability | **MiniFanControl** | **FanControl** | **NBFC / NBFC-Revived** |
| :--- | :---: | :---: | :---: |
| **Ryzen Mini PC Dual-Blower EC (`IT5570E`) & `IT8613E` Super I/O** | ✅ Native & Verified | ⚠️ Rarely supported on Mini PCs | ⚠️ Manual XML config |
| **Windows 11 Memory Integrity (HVCI) Compatible (`PawnIO` EV-Signed)** | ✅ Priority-0 Default | ⚠️ Legacy `WinRing0` blocked unless PawnIO plugin | ⚠️ Legacy driver issues |
| **3-Pass Physical Stall-Floor Calibration & Runtime Stall Detection** | ✅ Built-in (~22% quiet idle) | ⚠️ Manual spin-up test | ❌ No |
| **True BIOS Curve / Mode Restoration + Out-of-Process Watchdog** | ✅ Monotonic watchdog + read-back | ❌ In-process only | ❌ No |
| **HWiNFO64 / CapFrameX `Global\Access_*` Bus Mutex Coexistence** | ✅ Full 4-bus locking | ⚠️ Depends on plugin | ❌ No |
| **DDR5 SPD5118 `ΔT`, Zen5/5c Core Grids, Hook-Free DF OSD & MQTT/HA** | ✅ Native built-in | ❌ External tools required | ❌ No |

<p align="center">
  <img src="assets/ingame-osd-overlay.jpg" alt="MiniFanControl In-Game Horizontal DF Corner OSD Overlay" width="85%" />
</p>

---

## Safety & Security Architecture

MiniFanControl is built **fail-closed** from the ground up:

- **PawnIO-First (HVCI-Safe) & SHA256 Pinning:** Priority 0 uses EV-signed **PawnIO** with Authenticode-verified `PawnIOLib.dll` and **SHA256-pinned bytecode modules** (`LpcIO.bin`, `LpcACPIEC.bin`, `AMDFamily17.bin`, `SmbusPIIX4.bin`). Optional manual `inpoutx64.dll` drop-in is SHA256-pinned under a `FileShare.Read` anti-TOCTOU lock; legacy `WinRing0` (CVE-2020-14979) is **hard-gated off by default** (`AllowLegacyWinRing0=1` explicit opt-in required).
- **Strict Port, Profile Trust, `%ProgramData%` ACL & Physical Memory Allowlists:** Single fail-closed choke point blocks sensitive motherboard/CPU ports (`0x70/71`, `0x92`, `0xCF9`, PIC/PIT), enforces frozen `ProfileTrustLevel` capabilities (external `profiles/*.json` can never self-assert write access; malformed `WritableChannels` entries fail closed), gates DDR4 EE1004 Page-0 SMBus recovery (`0x36`) behind SMBIOS Type-17 DDR4 detection + a one-shot latch after read-only scanning, locks down `%ProgramData%\MiniFanControl\` directory/file ACLs and ownership to `SYSTEM`/`Administrators` with randomized atomic writes, and restricts EC MMIO physical writes exclusively to an application-owned allowlist (`0xFE0B0400`, ≤256 B) on physically verified models.
- **Out-of-Process Watchdog & ≥90°C Tripwire:** Independent `minifan-helper.exe watchdog` monitors heartbeats from the healthy hardware worker with monotonic `Stopwatch` timing and restores native BIOS Auto (`0x00`) with read-back verification + IPC latch coordination on crash/hang. At ≥90°C, an emergency tripwire forces 100% cooling on verified writable hardware even if a manual curve or runtime failsafe latch is active (unknown and read-only profiles never receive unauthorized hardware writes).
- **HWiNFO64 / CapFrameX Bus Synchronization:** Coordinates via `Global\Access_EC`, `Global\Access_ISABUS.HTP.Method`, `Global\Access_PCI`, and `Global\Access_SMBUS.HTP.Method` with least-privilege `AuthenticatedUserSid` DACLs, surfacing a UI warning banner if `Global\` mutex creation degrades to `Local\`.
- **Verifiable Supply Chain & Code Signing Policy:** GitHub Actions CI builds test-free `.NET 4.8` & `.NET 10.0-windows` binaries, runs **231 automated self-tests** in a dedicated test assembly (`Tests/MiniFanControl.Tests.csproj`) with `.NET 10` Cobertura coverage reporting plus a GDI/USER/heap resource soak gate (`minifan-helper.exe soak`) and CodeQL C# analysis, supports Authenticode release signing via [SignPath.io](https://signpath.io/) / [SignPath Foundation](https://signpath.org/) (see our [Code Signing & Privacy Policy](SECURITY.md#code-signing-policy)), publishes `SHA256SUMS.txt`, and generates GitHub **Build Provenance Attestations** (`actions/attest-build-provenance`). Verify any downloaded artifact locally with the GitHub CLI:
  ```powershell
  gh attestation verify MiniFanControl-Setup-v1.9.4.exe --repo kaiserc/MiniFanControl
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

# Background Windows Service, headless daemon & MQTT / Home Assistant telemetry
.\minifan-helper.exe service-install        # Install & start MiniFanControlService
.\minifan-helper.exe service-status         # Inspect service state
.\minifan-helper.exe daemon                 # Run foreground headless fan loop
.\minifan-helper.exe mqtt-status            # Inspect MQTT & Home Assistant config
.\minifan-helper.exe mqtt-test              # Test broker connection & HA discovery

# Diagnostics, hardware reports, 231-point self-test suite & resource soak gate
.\minifan-helper.exe dump --json
.\minifan-helper.exe submit-report
.\minifan-helper.exe validate-curves
.\minifan-helper.exe validate-lang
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
| [**User & Hardware Tuning Guide (`GUIDE.md`)**](GUIDE.md) | Setup walkthrough, calibration, 4-tier hardware unlock, multi-fan NAS setup, Basic/Advanced mode, curve JSON sharing, OSD Studio (OLED/Edge Strip), session reports, MQTT/Home Assistant, EC register map (`0xFE0B0400`), `minifancontrol.cfg` schema, and FAQ |
| [**231-Point Automated Test Suite (`Tests/README.md`)**](Tests/README.md) | Full catalog of all 231 safety, driver, mutex, calibration, multi-fan NAS, Tier 2/3 unlock, parser, soak, per-game OSD, MQTT, High-DPI, i18n, and service-mode tests |
| [**Hardware Validation Matrix (`HARDWARE_VALIDATION.md`)**](HARDWARE_VALIDATION.md) & [**157-Model Forensics Log (`docs/INSPECTED_HARDWARE_LOG.md`)**](docs/INSPECTED_HARDWARE_LOG.md) | 9-profile register matrix, 4-tier unlock protocol, 39-brand controller landscape, and model-by-model PCB/BIOS teardown evidence log |
| [**Public Roadmap (`ROADMAP.md`)**](ROADMAP.md) | Completed milestones, upcoming release priorities, and planned hardware/distribution work |
| [**Changelog (`CHANGELOG.md`)**](CHANGELOG.md) & [**Release Notes (`RELEASE_NOTES.md`)**](RELEASE_NOTES.md) | Release history and architectural hardening log |
| [**Contributing (`CONTRIBUTING.md`)**](CONTRIBUTING.md) | Safety principles, C# 5 build rules, and submitting new Mini PC profiles |
| [**Visual Overview Deck (`docs/MiniFanControl-Overview.pptx`)**](docs/MiniFanControl-Overview.pptx) | 7-slide architecture and feature presentation |

---

## ⭐ Star History

If MiniFanControl helps keep your Ryzen Mini PC cool and quiet, consider giving the repo a star!

[![Star History Chart](https://api.star-history.com/svg?repos=kaiserc/MiniFanControl&type=Date)](https://www.star-history.com/#kaiserc/MiniFanControl&Date)

---

## ☕ Support & Safety Disclaimer

- **Support development on Ko-fi:** [ko-fi.com/kaiser76](https://ko-fi.com/kaiser76)
- **Disclaimer:** Direct Embedded Controller and Super I/O register control is performed at your own risk. MiniFanControl enforces fail-closed profiles, stall-floor clamping, 4°C cooldown hysteresis, out-of-process watchdog supervision, read-back verification, and `Global\Access_EC` bus locking, but always verify adequate airflow when tuning custom curves.
