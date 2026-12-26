# MiniFanControl — Complete User & Hardware Tuning Guide

Welcome to the comprehensive user guide and hardware tuning reference for **MiniFanControl**. This guide walks you through every feature of the application, from initial driver installation to custom fan curve design, OSD overlay configuration, multi-monitor gaming setups, fan calibration, and multi-tool EC synchronization.

---

## Table of Contents

1. [Introduction & Architectural Overview](#1-introduction--architectural-overview)
2. [Installation & First-Time Setup](#2-installation--first-time-setup)
   - [Driver Setup (PawnIO HVCI-Safe & Optional Fallbacks)](#driver-engines-pawnio-recommended-optional-fallbacks--safe-read-only)
   - [Windows 11 Core Isolation / Memory Integrity](#windows-11-core-isolation--memory-integrity)
   - [Portable & Zero-Dependency Design](#portable--zero-dependency-design)
3. [Interface Walkthrough](#3-interface-walkthrough)
   - [Header Bar & Hardware Identification](#header-bar--hardware-identification)
   - [The High-Density Telemetry Gauge Boxes & Sparklines](#the-high-density-telemetry-gauge-boxes--sparklines)
   - [Built-In Thermal Modes & Custom Fan Curves](#built-in-thermal-modes--custom-fan-curves)
   - [Combined Live Telemetry Graph & Metric Spotlighting](#combined-live-telemetry-graph--metric-spotlighting)
   - [Manual Fan Override & Fan Sliders](#manual-fan-override--fan-sliders)
   - [Options Grid & System Tray Badges](#options-grid--system-tray-badges)
4. [Fan Calibration, Acoustic Tuning & Motor Stall Protection](#4-fan-calibration--motor-stall-protection)
   - [Why Calibration is Essential](#why-calibration-is-essential)
   - [Running Calibration](#running-calibration)
   - [1-Fan vs 2-Fan Automatic Detection](#1-fan-vs-2-fan-automatic-detection)
   - [Acoustic Tuning: Soft Max %, Resonance Avoid Bands & Curve Axis-Lock](#acoustic-tuning-soft-max--resonance-avoid-bands--curve-axis-lock)
5. [CapFrameX-Style OSD Overlay & OSD Studio](#5-capframex-style-osd-overlay--osd-studio)
   - [OSD Studio Tab Overview](#osd-studio-tab-overview)
   - [Display Modes (Graph, Sparklines, Text)](#display-modes-graph-sparklines-text)
   - [Scale Tiers (100% Std to 185% 4K)](#scale-tiers-100-std-to-185-4k)
   - [Layout Directions: Horizontal Bar, Vertical Stack & Edge Strip](#layout-directions-horizontal-bar-vertical-stack--edge-strip)
   - [OLED Burn-In Mitigation & Run History Mini-Table](#oled-burn-in-mitigation--run-history-mini-table)
   - [Repositioning, Quick Snaps & Click-Through Lock](#repositioning-quick-snaps--click-through-lock)
   - [Global Keyboard Hotkeys](#global-keyboard-hotkeys)
6. [Multi-Tool Coexistence, Session Reports & MQTT / Home Assistant](#6-multi-tool-coexistence-session-reports--mqtt--home-assistant)
7. [Command-Line Interface (`minifan-helper.exe`)](#7-command-line-interface-minifan-helperexe)
8. [Supporting New Ryzen Mini PCs & Hardware Probing](#8-supporting-new-ryzen-mini-pcs--hardware-probing)
9. [Offline Demo & Simulation Mode](#9-offline-demo--simulation-mode)
10. [Frequently Asked Questions (FAQ) & Troubleshooting](#10-frequently-asked-questions-faq--troubleshooting)

---

## 1. Introduction & Architectural Overview

Standard desktop fan control utilities (such as *Fan Control* or motherboard vendor suites) look for desktop Super I/O chips (e.g. Nuvoton NCT6798D or ITE IT8688E) communicating over standard LPC I/O ports. 

AMD Ryzen Mini PCs—such as the hands-on verified **GMKtec NucBox K12**, **TOPC TS-12C**, and **KTHIN K8** (as well as shared-platform profiles for **GMKtec NucBox K8 Plus / K11** and **EVO-X1**)—are architected like modern laptops. They utilize an **ITE IT5570E Embedded Controller (EC)** (e.g., at `0xFE0B0400` / ACPI `0x62/0x66`) or an **ITE IT8613E** Super I/O bridge. Because desktop utilities cannot communicate cleanly with these Mini PC EC/Super I/O layouts, Mini PC owners were historically trapped between noisy BIOS fan profiles or fixed RPM settings.

**MiniFanControl** bridges this gap:
- Communicates directly with the Embedded Controller registers via kernel port I/O.
- Enforces hardware-safe fan curves with 4°C asymmetric cooldown hysteresis.
- Prevents motor stalling via measured physical spin-up PWM floors.
- Synchronizes with other monitoring tools (HWiNFO, CapFrameX) via the `Global\Access_EC` mutex.

```
+-------------------------------------------------------------------------------+
|                             MiniFanControl.exe                                |
|  [Header & Hardware]  [5 Gauge Boxes + Sparklines]  [Curves & Live Graph]     |
|  [OSD Studio Panel]   [Manual Fan Controls]         [System Tray / Hotkeys]   |
+-------------------------------------------------------------------------------+
         |                                                   |
         v                                                   v
+-------------------------------+                  +--------------------+
|  AMD Display Library (ADL2)   |                  |  Global\Access_EC  |
|  (atiadlxx.dll / PMLog)       |                  |  Mutex Lock        |
|  - Radeon iGPU Temperature    |                  +--------------------+
|  - APU Silicon Power (W)      |                            |
|  - Clock, Voltage, Activity   |                            v
+-------------------------------+                  +--------------------+
                                                   |    PawnIO.sys      |
                                                   | (EV-Signed / HVCI) |
                                                   +--------------------+
                                                             |
                                                             v
                                                   +--------------------+
                                                   |  ITE IT5570E EC    |
                                                   |  (@ 0xFE0B0400)    |
                                                   |  - CPU Temp (0x70) |
                                                   |  - APU Fan (0x33)  |
                                                   |  - Sys Fan (0x34)  |
                                                   |  - Modes (0x31/32) |
                                                   +--------------------+
```

---

## 2. Installation & First-Time Setup

### Driver Engines: PawnIO (Recommended), Optional Fallbacks & Safe Read-Only

MiniFanControl features an enterprise-grade multi-driver abstraction in `Hardware/NativeInpOut.cs`, prioritizing secure, verified hardware access:

#### Recommended Engine (Windows 11 HVCI-Safe): PawnIO (`https://pawnio.eu`)
1. Download and install the free, EV-signed **PawnIO** driver from [https://pawnio.eu](https://pawnio.eu) (or reuse an existing PawnIO installation from CapFrameX, FanControl, or HWiNFO).
2. MiniFanControl **already bundles** the official signed PawnIO modules (`PawnIO\modules\LpcIO.bin`, `LpcACPIEC.bin`, `AMDFamily17.bin`, `SmbusPIIX4.bin`) — no manual `.bin` downloads needed.
3. Click **Re-check Driver** in the guided setup dialog (or **Tools & Drivers ▾ → Kernel Driver & HVCI Security Status...**) to activate PawnIO immediately without restarting, while keeping Windows 11 Memory Integrity (HVCI) enabled.

#### Optional Legacy Fallback: Manual `inpoutx64.dll` Drop-In (Non-HVCI Only)

1. `inpoutx64.dll` is **not bundled** in official releases (keeping downloads 100% Defender-clean). If you are on a non-HVCI system without PawnIO, you may manually place Phillip Gibbons' verified InpOut64 DLL (Highresolution Enterprises v1.5.0.0, SHA256 pinned: `5F27ED4D5CD58A1EE23DEEB802E09E73F3A1D884CE2135F6E827F67B171269E7`) in the same directory as `MiniFanControl.exe`.
2. **First-time launch for fan curve writing**: Right-click `MiniFanControl.exe` and select **Run as Administrator** (or install via the scheduled task / Background Service option).
   - This allows the driver handle to initialize on systems where Windows does not block legacy drivers.

#### Safe Read-Only Telemetry Mode (No Driver / HVCI Blocked Default)
If Windows 11 Memory Integrity (HVCI) blocks `inpoutx64` and PawnIO is not installed yet (or if MiniFanControl is run non-elevated):
1. MiniFanControl displays the **Kernel Driver Setup** prompt with a one-click link to [pawnio.eu](https://pawnio.eu) and a **Re-check Driver** button, or lets you continue in **Safe Read-Only Telemetry Mode**.
2. CPU and iGPU/dGPU temperatures, package power, clocks, and NVMe health continue updating natively via WHQL AMD ADL (`atiadlxx.dll`), NVIDIA NVML (`nvml.dll`), and Windows APIs.
3. Fan speed writes remain locked fail-closed, ensuring 100% stability.

### 2.1 First-Time Setup & Auto-Tune Walkthrough (The Recommended 2-Step Flow)

> [!NOTE]
> The First-Time Setup Assistant automatically appears on startup only when fan motors are uncalibrated, and can be re-opened at any time via **Tools & Drivers ▾ → ✨ First-Time Setup Assistant & Auto-Tune Guide...** or by right-clicking the system tray icon.

MiniFanControl includes an interactive **First-Time Setup Assistant** that automatically pops up on initial launch if fan calibration has not yet been performed. You can also re-open it at any time by clicking **Tools & Drivers ▾ → ✨ First-Time Setup Assistant & Auto-Tune Guide...**.

```
+---------------------------------------------------------------------------------+
| ✨ MiniFanControl — First-Time Setup & Auto-Tune Assistant                      |
+---------------------------------------------------------------------------------+
|  Welcome to MiniFanControl! Follow these 2 essential steps to calibrate your    |
|  hardware and unlock whisper-quiet, anti-stall acoustic cooling.                |
|                                                                                 |
|  [ Step 1: Calibrate Fan Motors ] -> [ Step 2: Auto-Tune Curves ] -> [ Monitor ] |
+---------------------------------------------------------------------------------+
```

#### Step 1: Calibrate Fan Motors First (Essential Pre-Requisite)

**Why Calibration is Crucial**:
Brushless blower fans used in AMD Ryzen Mini PCs (e.g. TOPC TS-12C, GMKtec K12, GMKtec EVO-X1) rely on small DC motors that require a minimum electromagnetic torque to overcome internal bearing friction. If driven below this startup threshold (e.g. 10%–20% PWM), the fan blades will completely stall, but electrical current continues flowing through the motor coils without any airflow—risking silent thermal buildup.

- **Uncalibrated Baseline**: To prevent dangerous motor stalls on unknown hardware, MiniFanControl defaults to a conservative **30% PWM floor (~1400 RPM)**.
- **The 3-Pass Calibration Engine**:
  1. Click **Calibrate Fans** in the setup assistant or on the fan curve canvas.
  2. The automated engine performs 3 progressive duty-cycle sweeps across both the APU Fan and Sys Fan, detecting the exact minimum speed where tachometer pulses reliably register.
  3. A safety margin of `+2%` is added to guarantee anti-stall reliability even as bearings age.
  4. On verified hardware like the TOPC TS-12C, calibration discovers the true stall floor at **22% PWM (~750 RPM)** for the APU cooler and **24% PWM (~800 RPM)** for the DDR5/NVMe system fan.
  5. The calibration timestamp is saved in `minifancontrol.cfg`. If older than 6 months, the UI shows a gentle reminder to re-verify after dust cleaning.

#### Step 2: Auto-Tune Fan Curve Synthesis

Once your fans are calibrated, click **Synthesize Auto-Tuned Curve** (`✨ Auto-Tune`).

**How Auto-Tune Works Under the Hood**:
The synthesis engine (`Curves/CurvePoint.cs`) evaluates live system telemetry and creates an optimized 5-point fan curve tailored specifically to your hardware:
1. **Whisper-Quiet Idle Zone**: Starts at your measured calibration floor (`ApuMinSpinPct`, e.g. 22% / ~750 RPM) and extends across an anti-hunting deadband up to `clampedIdle + 2°C` (e.g. ~48°C). Small desktop temperature fluctuations will never trigger audible fan revving.
2. **Acoustic TDP Knee**: Senses the APU package power envelope (28W vs 54W TDP) and sets a gradual ramp knee (e.g. 50%–58% PWM at 66°C–70°C).
3. **High-Load & Peak Ramp**: Progresses smoothly to 74% at 80°C and 100% full-blast cooling at 90°C+ to ensure thermal throttling never occurs.
4. **Multi-Source Sys Fan Coupling**: The secondary DDR5/NVMe fan is intelligently elevated if NVMe SSD temperatures reach ≥60°C, RAM power draw reaches ≥4.0W, or NPU utilization exceeds 20%.

**Why Auto-Tune is Dramatically Better AFTER Calibration**:
| Metric | Auto-Tune WITHOUT Calibration | Auto-Tune AFTER Calibration |
| :--- | :--- | :--- |
| **Minimum PWM Floor** | 30% (Generic Safe Default) | **22% – 24% (Measured Physical Limit)** |
| **Idle RPM (TS-12C)** | ~1400 RPM (Audible Whir) | **~750 RPM (Whisper-Quiet / Silent)** |
| **Acoustic Noise Reduction** | Baseline | **>50% Noise Reduction at Idle** |
| **Anti-Stall Reliability** | Generic | **100% Verified Hardware Anti-Stall** |
| **Thermal Protection** | 90°C Emergency Tripwire | **Full 5-Point Power-Envelope Knee** |

#### Step 3: Activating Curves & Real-Time Monitoring
1. Click **Use Curve** in the curve editor to apply the newly synthesized profile to the active EC registers.
2. Check the **Show CapFrameX OSD** option to monitor your temperatures, APU power, fan RPM, and live in-game frametimes in real time.
3. To return full fan control back to the motherboard BIOS at any time, click **Reset Auto** in the main window (which turns into **`✓ BIOS Auto`** while active) or right-click the system tray icon and select **Reset to Auto**. MiniFanControl restores the BIOS's untouched boot fan configuration (including custom BIOS SmartGuardian curves or original EC mode) and stays hands-off until you pick a mode, curve, or manual slider again (keeping the ≥90°C emergency tripwire armed).

### Windows 11 Core Isolation & Safe Monitoring Fallback

MiniFanControl respects Windows 11 **Memory Integrity** (Hypervisor-Protected Code Integrity / HVCI) and Microsoft's **Vulnerable Driver Blocklist**:
- **Keep Memory Integrity Enabled**: We strongly recommend keeping Core Isolation and Memory Integrity **ENABLED**.
- **Automatic Safe Read-Only Fallback**: If Windows blocks `inpoutx64.sys` and PawnIO is not installed, MiniFanControl safely falls back to Read-Only Telemetry Monitoring Mode. APU power, silicon temperatures, GPU load, and clocks continue updating natively via AMD's official WHQL-certified driver (`atiadlxx.dll` / `amdfendrm.sys`) with zero kernel port access.
- **Checking Driver & Security Status in the GUI**:
  Click **Tools & Drivers ▾ → 🛡️ Kernel Driver & HVCI Security Status...** anytime to inspect the active driver engine, Windows HVCI state, and security recommendations.

### Portable & Zero-Dependency Design

MiniFanControl is completely portable:
- No installer or registry modifications.
- Settings are saved in a simple human-readable config file (`minifancontrol.cfg`) right next to the executable.
- Built strictly against the native .NET Framework 4.8 / 4.8.1 installed by default on Windows 10 and 11.
- Can be compiled directly on any Windows PC using the included `build-windows.bat` without installing Visual Studio.

---

## 3. Interface Walkthrough

MiniFanControl features a custom high-contrast interface designed for maximum readability across 1080p, 1440p, and 4K monitors.

<p align="center">
  <img src="assets/ui-live-telemetry.png" alt="MiniFanControl Standby OLED Wide 2-Column Dashboard and Live Telemetry Graph" width="95%" />
</p>

```
+-----------------------------------------------------------------------------+
| [Logo] NucBox K12 • Ryzen 7 8845HS           [Tools & Drivers ▾] [Theme: Dark]
|        EC Map: GMKtec K12 / K8 Plus • Global\Access_EC • 64-bit             |
+-----------------------------------------------------------------------------+
| +----------+ +----------+ +----------+ +-------------+ +-------------+      |
| | CPU TEMP | | iGPU TEMP| | APU POWER| |   APU FAN   | |   SYS FAN   |      |
| |   42°C   | |   38°C   | |    9W    | |  1120 RPM   | |   650 RPM   |      |
| | ~~~~~~~~ | | ~~~~~~~~ | | ~~~~~~~~ | | ~~~~~~~~~~~ | | ~~~~~~~~~~~ |      |
| +----------+ +----------+ +----------+ +-------------+ +-------------+      |
| Mode: Balanced / Silent       APU: Auto (Bal)            Sys: 31% (Sil)     |
+-----------------------------------------------------------------------------+
| [• APU Fan: Bal]  [• Sys Fan: Sil]      [📈 Live Trend]      [🖥 OSD Studio] |
| +-------------------------------------------------------------------------+ |
| | [ Balanced ]               [ Performance ]                [ Silent ]    | |
| | Custom: [ My Quiet Curve              ▾] [Use Curve] [+ New] [Del]     | |
| | 100% |                                               • (90°C, 100%)     | |
| |      |                                        •                         | |
| |  50% |                               •                                  | |
| |   0% +-------------------------------•                                  | |
| |      30°C             50°C          70°C            90°C                | |
| +-------------------------------------------------------------------------+ |
+-----------------------------------------------------------------------------+
| Manual Fan Control                               ✓ Calibrated (Min 24%/22%) |
| APU / CPU Fan:  [====|=========================]  Auto           [ Auto ]   |
| Sys / RAM Fan:  [==|===========================]  Auto           [ Auto ]   |
+-----------------------------------------------------------------------------+
| Options                                                                     |
| [✓] Show CPU temp in taskbar                 [✓] Show iGPU temp in taskbar  |
| [✓] Show CapFrameX OSD overlay  [⚙ Config]   [ ] Lock OSD (click-through)   |
| [✓] Start automatically on Windows login     [ ] Hide to system tray        |
|                                                                             |
| ✓ HARDWARE OK | 18:30:00                     [ Reset Auto ]       [ Close ] |
+-----------------------------------------------------------------------------+
```

### Header Bar & Hardware Identification
- **Animated Glowing Fan Logo**: Indicates real-time monitoring activity. Clicking the logo opens the **About** dialog.
- **Hardware Badge**: Displays the detected PC product model and processor (e.g., `NucBox K12 • Ryzen 7 8845HS` or `Ryzen AI 9 HX 370`). Clicking the badge opens the **Detected Hardware & Multi-Model Info** dialog.
- **Subtitle**: Displays active EC register mapping profile, system-wide mutex state, and architecture.
- **Basic / Advanced Mode Toggle (`◉ Basic` / `✦ Advanced`)**: 1-click progressive disclosure switch — **Basic Mode** simplifies the dashboard to hero tiles for **CPU + all active fans** plus prominent **Calibrate Fans** and **Auto-Tune** controls, while **Advanced Mode** reveals the full silicon, storage, power, chassis, and dedicated **FPS** telemetry grid, Live Trend, Live Perf, OSD Studio, and manual PWM sliders.
- **Tools & Drivers ▾ Dropdown**: Quick access to fan calibration, 1-click versioned curve JSON import/export (`profiles/curves/`), hardware probe exporter, demo simulation mode, global hotkeys toggle, and official GMKtec/AMD driver download pages.
- **Theme Switcher**: Cycles through seven carefully tuned themes (matching the `Theme` setting `0..6`):
  - **System Auto**: Automatically follows Windows light/dark system preference.
  - **Dark**: High-contrast slate and midnight blue for low-light environments.
  - **Light**: Crisp alabaster with bold slate accents.
  - **AMD Radeon Crimson**: Ruby red / crimson theme inspired by AMD Adrenalin software.
  - **Afterburner**: Carbon-dark neon green telemetry theme inspired by classic GPU tuning utilities.
  - **Xmas Edition**: Festive snow-white, charcoal, and crimson holiday theme.
  - **Standby OLED (Obsidian & Orange)**: Minimalist matte obsidian black, alabaster white, and signal vermilion-orange theme with vertical-hatched monochrome sparklines, glowing orange live endpoint dots, and a matched Standby OLED In-Game OSD.

### The High-Density Telemetry Gauge Boxes & Sparklines
The top status card features high-density live hardware telemetry gauge boxes:
1. **CPU Temp**: Reads core temperature directly from AMD Zen SMN silicon junction (`0x00059800`, Tctl/Tdie) or EC register `0x70`. Displays live reading and session peak (`MAX XX°C`).
2. **iGPU Temp**: Reads the integrated Radeon graphics temperature via AMD's native `atiadlxx.dll` driver interface.
3. **NVMe SSD / VRM Temp**: Real-time storage thermistor telemetry across primary and secondary M.2 slots, along with VRM power stage thermal monitoring (Super I/O IT8613 TMPIN5 at register `0x2D`, tracking `VRM MAX`).
4. **APU Power (W)**: Reads real-time total package power (PPT) via AMD ADL2 PMLog. Hovering displays a detailed power breakdown:
   - CPU Cores & Cache power (`VDDCR_CPU`)
   - Radeon Graphics engine power (`VDDCR_GFX`)
   - SoC / Memory / PCIe controller power (`VDDCR_SOC`)
5. **RAM Load & Power**: Displays live DDR5 memory footprint (GB / % load) and active SODIMM package power (~W).
6. **APU Fan RPM**: Live tachometer speed of the primary CPU/APU cooler.
7. **Sys Fan RPM**: Live tachometer speed of the secondary DDR5 RAM and NVMe SSD chassis cooler.

#### Secondary Hardware Telemetry Sub-Row
Directly below the primary gauge boxes, MiniFanControl renders a high-density hardware telemetry line:
- **DDR5 Dual Data Rate RAM Speed**: Formats memory transfer rate at true dual data rate ($2 \times \text{MCLK} = 5600\text{ MT/s}$ / DDR5-5600) rather than confusing raw half-clock frequency ($2800\text{ MHz}$).
- **Dual Stacked SODIMM Temperature Monitoring (`DdrTemp1` vs `DdrTemp2`)**: Because Mini PCs stack SO-DIMM modules on top of each other, the inner stick often runs $6^\circ\text{C}$ to $12^\circ\text{C}$ hotter due to trapped heat pocketing (e.g. `36°C / 42°C` or `41°C / 48°C`). MiniFanControl monitors both sticks individually via JEDEC **DDR5 SPD5118** (`0x50..0x57`) or **DDR4 JC42.4 TSOD** (`0x18..0x1F`, scanned read-only first with SMBIOS-gated one-shot EE1004 Page-0 recovery for DDR4 Ryzen 3000/4000/5000 Mini PCs) sensors over AMD SMBus, falls back gracefully if only a single stick is populated, and proactively couples the secondary chassis fan curve to whichever module is running hotter.
- **Chassis / Motherboard Ambient Temperature**: Mapped to Super I/O IT8613 Channel 6 (Register `0x2E`), measuring the internal chassis thermal envelope ($41^\circ\text{C}$ to $49^\circ\text{C}$).
- **Multi-Drive NVMe Telemetry & R/W Throughput**: Live SMART drive temperature, drive health (e.g. `92% Health`), and real-time disk Read/Write transfer rates (MB/s).
- **VRM Power Stage Current & Peaks**: Live VRM current draw ($A$) and MOSFET peak thermal tracking (`VRM MAX`).

- **Basic vs. Advanced Dashboard Mode**:
  - **Basic Mode**: Displays **CPU Temp** plus **all active fans** (`1–2` fans in 1 row of 2–3 tiles, `3` fans in 1 row of 4 tiles, `4–6` fans across 2 rows), alongside the guided curve tabs, presets, **`✨ Auto-Tune`**, and **`🎯 Calibrate Fans (3-Pass)`**.
  - **Advanced Mode**: Adds GPU/iGPU, DDR4/DDR5 RAM, NVMe/SATA Storage, Power/Total Power, dedicated **CHASSIS** (board ambient, VRM, PCH — cleanly separated from FPS), and dedicated **FPS** (live FPS, frametime ms, Frame Gen badge, `1%`/`0.1%` lows, Display Latency, active game & flip mode, plus Standby state) tiles arranged edge-to-edge with all cooling fans grouped on the fan row(s), along with Live Trend & Live Perf graphs, OSD Studio, and Manual Fan Sliders.
  - **Desktop Extended Telemetry (Advanced Mode, Desktop Only)**: On discrete-GPU / Nuvoton desktop PCs (Mini PCs keep their original APU/iGPU layout untouched), the **POWER** box upgrades to **`TOTAL POWER`** (summing AMD RAPL CPU Package Power + GPU Board Power + RAM + NVMe, plus live ATX `+12V / +5V / +3.3V` rails and `Vcore / VSOC`), the **GPU** box surfaces **Hotspot, VRAM Temp, GPU Fan RPM/%, Watts, and mV** (plus an optional `GPU Fan` RPM trace on Live Trend), the **CPU** box adds **CPU W + Vcore/VSOC** (and Socket Temp in tooltip), and the **CHASSIS** box adds **Chipset / PCH Temp** with desktop `55°C / 65°C` warning thresholds.

> **Interactive Feature**: 
> - **Click any sensor/fan box** to spotlight that metric in **Live Trend** (click again to jump to its fan curve tab).
> - **Click the `FPS` box** to toggle cleanly between **Live Perf** and **Live Trend**.
> - **Right-click any box** to reset session Min / Avg / Peak trackers.
> - **Rich Tooltips**: Hover over any box to inspect session statistics (Min / Avg / Peak), live sparkline, and exact hardware sensor origin.

### Built-In Thermal Modes & Custom Fan Curves

<p align="center">
  <img src="assets/ui-fan-curve-editor.png" alt="MiniFanControl Per-Fan Curve Editor, Temperature Target Selector & Calibrated Anti-Stall Floor (Standby OLED)" width="90%" />
</p>

<p align="center">
  <img src="assets/ui-sys-fan-curve.png" alt="MiniFanControl Sys Fan Curve Tracking Dedicated NVMe and DDR5 RAM Temperatures" width="90%" />
</p>

Mini PC cooling architectures can be controlled via built-in BIOS modes or custom software-evaluated curves:
- **`Balanced` (EC Mode `0x80`)**: Quiet idle, ramped cooling during sustained loads.
- **`Performance` (EC Mode `0x81`)**: Maximum fan speed and elevated power limits for gaming and rendering.
- **`Silent` (EC Mode `0x82`)**: Reduced acoustic profile with higher thermal thresholds.
- **Custom Fan Curves**:
  - Click **`+ New`** to create a named profile (e.g. `Ultra Quiet`, `Night Download`, `Aggressive Gaming`).
  - Drag points directly on the curve canvas to shape your target response curve.
  - Click **`Use Curve`** to activate the profile.
  - Use **`⬇ Import`** and **`⬆ Export`** (or **Tools & Drivers ▾**) to share curves as strict versioned JSON (`schemaVersion: 1`, starter library in `profiles/curves/`). Imported non-zero points are automatically clamped up to your machine's local calibrated anti-stall floor.
  - **Per-Fan Temperature `Target:` Selector**: Every fan tab (`CPU/APU Fan`, `Sys Fan`, and `Fan 3–6`) has a **`Target:`** dropdown on the curve toolbar so you can choose which temperature sensor drives that fan (`Auto`, `CPU`, `GPU`, `CPU / GPU (Max)`, `Chassis Ambient`, `VRM / Chipset`, `RAM (DDR5)`, `RAM & NVMe`, `NVMe SSD`, `SATA HDD`, or `Storage (Max)`). `Auto` uses sensible hardware defaults — **`CPU`** for desktop CPU Fan and **`CPU / GPU`** for desktop chassis fans (never assuming NVMe on a desktop header), while preserving **`CPU / iGPU`** and **`RAM & NVMe`** / **`Storage`** on Mini PCs and NAS systems. Selections persist per fan (`Fan1ThermalSource`–`Fan6ThermalSource` in `minifancontrol.cfg`) and sync automatically to `MiniFanControlService`.
  - **Strict Per-Fan Tab Isolation**: Every curve button (`Balanced`, `Performance`, `Silent`, `AI Workload`, `Use Curve`, `+ New`, **`✨ Auto-Tune`**, and point drags) applies **only to the currently selected fan tab** (`CPU/APU Fan`, `Sys Fan`, or `Fan 3–6`), and each fan's assigned profile and custom curve points persist independently across restarts (`Fan3Mode`–`Fan6Mode` and `CustomProfileJson` `fan3`–`fan6`).
  - The software applies a **4°C asymmetric cooldown hysteresis buffer** so fan speeds do not rapidly oscillate under intermittent burst workloads.

### Combined Live Telemetry Graph & Metric Spotlighting
Click the **`Live Trend`** tab at the top of the curve card to switch to the full-size multi-series live telemetry graph:
- Visualizes the last ~180 seconds of real-time operation.
- Plots **CPU Temp (°C)**, **iGPU Temp (°C)**, **APU Power (W)**, **APU Fan RPM**, and **Sys Fan RPM** simultaneously.
- Features dual vertical axes: Left axis (0–100 for °C and Watts), Right axis (0–3000 RPM for fan speeds).
- Click any **Legend Pill** or top status box to spotlight that metric with an emphasized stroke while dimming other lines.
- Hover over any point on the timeline to inspect the exact historical data cursor.
- **Detachable Pop-Out Window (`⧉ Pop Out`)**: Click **`⧉ Pop Out`** on the top-right ribbon (or right-click / use **Tools & Drivers**) to detach **Live Trend** into its own resizable Always-On-Top window. Clicking any dashboard telemetry tile while popped out brings the window forward and spotlights that metric.

### Live Hardware Sensors Table (HWiNFO64 Style & Pop-Out Window)

<p align="center">
  <img src="assets/ui-live-sensors.png" alt="MiniFanControl HWiNFO64-Style 2-Column Live Hardware Sensors Table (Standby OLED)" width="95%" />
</p>

Click the **`● Sensors`** tab (available in both Basic and Advanced Mode, and as **`• Sensors`** in Wide 2-Column Mode) to view every collected hardware metric in a live **`Sensor | Current | Min | Max | Avg`** table:
- **Simple / Full Toggle**: Switch directly in the table header between a compact **Simple** summary (default in Basic Mode) and a collapsible **Full** HWiNFO64-style sensor tree covering CPU & live Per-Core Boost Clocks/Usage (Zen5/Zen5c & Intel P/E), GPU/iGPU, **AMD XDNA / XDNA 2 NPU** (Utilization & Clock, visible even at `0%` idle on Ryzen AI hardware), DDR4/DDR5 Memory, NVMe/SATA Storage, Motherboard & ATX/DC Voltage Rails, Cooling Fans & Targets, and PresentMon/FPS Latencies (default in Advanced Mode).
- **2-Column Split & Search Filter**: Automatically splits into 2 side-by-side columns when the viewport is wide enough (full-width tab or popped-out window, controlled via `Cols: Auto / 1 / 2`), with an instant live search filter (`+12V`, `VRM`, `Core`, `NPU`, `NVMe`, etc.), **Pause**, **Reset**, and **Copy** (TSV clipboard export).
- **Detachable Pop-Out Window (`⧉ Pop Out`)**: Detach the live sensors table into its own resizable window with an **Always on top** toggle — ideal for a second monitor (can be popped out simultaneously alongside **Live Trend** and **Live Perf**). Closing the window or clicking **`↙ Dock`** returns it cleanly to the main dashboard.

### Live Performance & Digital Foundry Frametime Analysis
Click the **`Perf`** tab to switch to the dedicated Digital Foundry twin-graph stutter analysis view:

<p align="center">
  <img src="assets/ui-digital-foundry-perf.png" alt="Digital Foundry DF Corner Frametime and Framerate Analysis (Standby OLED)" width="90%" />
</p>

- **Twin Visualizers**: Simultaneous real-time graphs for `FRAME-TIME (MS)` (jitter and frame pacing) and `FRAME-RATE (FPS)` (dynamic ceiling ladder).
- **Anti-Poisoning Startup Protection**: Rejects initial loading hitches and hitch spikes so 0.1% low calculations reflect true gameplay pacing.
- **One-Click Timeline Snapshot, Export & Pop-Out (`⧉ Pop Out`)**: Export high-resolution PNG reports, scrub back 180 seconds across live gameplay history, or click **`⧉ Pop Out`** on the ribbon to detach **Live Perf** into its own resizable Always-On-Top monitor window.

### Manual Fan Override & Fan Sliders
The **Manual Fan Control** card provides independent Win11-style `ModernSlider` controls for both fans (with an amber rail segment marking your calibrated Anti-Stall Floor dead-zone):
- Drag either slider to immediately override curve/BIOS control and set a fixed manual PWM percentage (1%–100%, clamped to the calibrated anti-stall floor).
- Click the **`Auto`** button next to either fan to clear that fan's manual override, or click the bottom **`Reset Auto`** button to restore your motherboard BIOS's original fan curve/mode and switch MiniFanControl into hands-off **`✓ BIOS Auto`** state.

### Options Grid & System Tray Badges
The clean 2-column options panel configures Windows integration:
- **Show CPU / iGPU temp in taskbar**: Creates individual high-contrast numeric tray icons in your Windows taskbar.
- **Show CapFrameX OSD overlay**: Enables the transparent floating on-screen display.
- **Lock OSD (click-through)**: Disables mouse input on the overlay so clicks pass directly into full-screen games.
- **Start automatically on Windows login**: Registers or removes a clean native Windows **Task Scheduler 2.0 COM** (`Schedule.Service`) logon task — zero `schtasks.exe` child spawning and full over-the-shoulder UAC desktop-user targeting.
- **Hide to system tray**: Minimizes the window to the notification area instead of closing it when the window is closed or minimized.

---

## 4. Fan Calibration & Motor Stall Protection

### Why Calibration is Essential
Brushless DC mini-blower fans have a physical electromagnetic **stall dead-zone**. 
- If an application sends a 15% or 20% PWM signal to a fan that physically requires 24% to overcome rotor inertia, the fan will **stall and stop spinning**, causing heat to build up silently.
- Different hardware revisions and bearing types have different minimum spin thresholds.

### Running Calibration
MiniFanControl includes a **decoupled, modeless 3-Pass Fan Calibration Engine**:
1. Open the **Tools & Drivers ▾** menu and select **`Calibrate Fans (Measure Min Spin & Max RPM)...`** (or click **`🎯 Calibrate Fans (3-Pass)`** in Basic Mode, or run `minifan-helper.exe calibrate`).
2. **Idle Pre-Flight Advisory & 0-RPM Warning**: Because calibration briefly drops each fan to **0 RPM** to detect its true breakaway PWM threshold, the dialog displays a non-blocking live thermal/workload advisory recommending calibration at idle (and automatically aborts to 100% if CPU temperature reaches **≥88°C**).
3. **Interactive Modeless Window**: While calibration runs, the window stays minimizable and modeless (docked cleanly over the left column in maximised/wide view) so **Live Trend**, **Live Perf**, and **Fan Curve** graphs remain fully interactive and stream live calibration telemetry while only conflicting manual hardware-write controls are temporarily locked.
4. The calibration engine steps each fan through ascending PWM thresholds, measuring exact tachometer feedback over 3 verification passes. It automatically accounts for mechanical blower inertia and secondary fan tachometer settling delays across each step.
5. **Hardware Inverted Duty Compensation**: For platforms utilizing Super I/O chips like the ITE IT8613E (where `0x00` represents 100% full speed and `0xFF` represents stop), the engine automatically calculates inverted register values: `duty = 255 - ((pct * 255) / 100)`, guaranteeing monotonic, safe PWM sweeps.
6. It identifies:
   - **`ApuMinSpinPct`**: The lowest PWM % where Fan 1 reliably spins up.
   - **`SysMinSpinPct`**: The lowest PWM % where Fan 2 reliably spins up.
   - **`+2% Safety Margin`**: Adds a safety buffer to guarantee fans never stall.
   - **Max RPM**: Confirms peak operational velocity.
7. Results and calibration timestamps are saved to `minifancontrol.cfg`. Custom fan curves automatically enforce this minimum floor outside of the 0% zero-RPM idle band.

### 1-Fan vs 2-Fan Automatic Detection
During calibration, if the secondary fan tachometer register remains at 0 RPM across all PWM steps, MiniFanControl automatically detects that the PC is a single-fan model:
- Reconfigures the UI to hide all secondary fan controls, sliders, and tabs.
- Widens the primary APU fan gauge box to span the full right side of the status card.
- Streamlines the OSD overlay to display only Fan 1.

### Acoustic Tuning: Soft Max %, Resonance Avoid Bands & Curve Axis-Lock
Mini PC radial blowers and compact NAS enclosures frequently exhibit narrow **acoustic resonance bands** (for example `42-48%` or `65-70%`) where bearing hum or chassis vibration sounds noticeably louder than adjacent fan speeds. Open **Tools & Drivers ▾ → 🎛 Acoustic Limits (Max % & Resonance Avoid Bands)...** to tune noise independently for APU, Sys, and extra NAS fans (Fan 3–6):

- **Acoustic Resonance Avoid Bands** (e.g., `42-48, 65-70`):
  - The controller steps cleanly around configured bands with **directional midpoint hysteresis** so fans never oscillate between band edges.
  - When **Smooth Acoustic Slew-Rate Limiting** is also enabled, slew stepping jumps cleanly across avoid bands on both ramp-up and ramp-down so fans never dwell at intermediate resonant duties.
  - If an avoid band overlaps your calibrated anti-stall floor (e.g., `30-40` with a `35%` floor), MiniFanControl never drops into the stall dead-zone — it steps cleanly above the band instead.
- **Per-Fan Soft Max `%` Ceiling** (`30–100%`):
  - Caps normal fan curve peaks quietly without rebuilding your curves — automatically clamped to **never drop below your calibrated anti-stall floor**.
  - Persisted cleanly in `minifancontrol.cfg` (`ApuSoftMaxPct`, `SysSoftMaxPct`, `ApuAvoidBands`, `SysAvoidBands`, `Fan3..6SoftMaxPct`, `Fan3..6AvoidBands`) and hot-reloaded automatically by `MiniFanControlService`.
- **Unconditional Safety Bypass**: The **`≥ 90 °C` emergency 100% thermal tripwire** and **runtime fan-stall kick-start recovery** ALWAYS bypass both Soft Max `%` and Avoid Bands.
- **Axis-Lock Curve Dragging**: While editing any fan curve on the canvas, hold **`Ctrl`** to lock Temperature (vertical `%` tuning), **`Alt`** to lock Fan `%` (horizontal `°C` tuning), or **`Shift`** to snap to clean `5°C / 5%` increments.

> **DDR4 Ryzen 3000 / 4000 / 5000 Note**: On older DDR4 Mini PCs without DDR5 SPD5118 hubs, MiniFanControl scans read-only **JEDEC JC42.4 TSOD** sensors (`0x18..0x1F`, validated against upstream Linux `jc42.c` capability/manufacturer/device IDs) first, and only runs one-shot EE1004 SPD Page-0 recovery when SMBIOS Type 17 confirms DDR4 memory and initial read-only discovery finds nothing, alongside cold-room `≥ 5 °C` SMN temperature decoding.

---

## 5. CapFrameX-Style OSD Overlay & OSD Studio

MiniFanControl includes a built-in, floating on-screen display inspired by CapFrameX, allowing you to monitor temperatures, watts, and RPMs in real time over games, 3D benchmarks, and media players.

### OSD Studio Tab Overview
Click the **`OSD Studio`** tab in the main window to open the full configuration studio:

<p align="center">
  <img src="assets/ui-osd-studio.png" alt="MiniFanControl Dedicated OSD Studio Configuration" width="90%" />
</p>

```
+-------------------------------------------------------------------------+
| 🖥  OSD OVERLAY CONFIGURATION STUDIO          [● OSD Active] [🔓 Drag Mode]
|
| Live Graph Display Mode:
| [✦ Both (All)] [📈 Combined] [〰 Sparklines] [Text Only]
|
| Overlay Scale Tier:                   Layout Direction:
| [100% Std] [125% Lg] [150% XL] [185% 4K]     [▬ Horiz Bar]    [▮ Vert Stack]
|
| Combined Live Graph Height:
| [75px Compact]       [105px Med]       [140px Large]      [180px XL]
|
| Opacity: [====|=========] 90%    Quick Snap:  [↖ TL]  [↗ TR]  [↙ BL]  [↘ BR]
|
| Visible Telemetry Metrics:
| [✓] CPU Temp          [✓] iGPU Temp           [✓] NVMe SSD Temp      [✓] RAM Load & Power
| [✓] APU Fan RPM       [✓] Sys Fan RPM         [✓] APU Power (W)      [✓] GPU Load & Clock
| [✓] Live FPS & FT     [✓] 0.1% Low & Avg FPS  [✓] Thermal Mode       [✓] Peak Trackers (▲)
| [✓] Match App Theme   [✓] Live Trend Graph    [✓] FPS/FT Graph       [✓] OSD Twin Graphs
| [✓] Radeon Feature    [✓] Radeon Driver Ver   [✓] Chassis Ambient    [✓] VRM Current/Peaks
| [✓] Clock Speeds      [✓] Infinity Fabric     [✓] Ryzen AI           [✓] Active Game Title
|
| 💡 Tip: Drag OSD anywhere across multiple monitors with your mouse. Right-click
| the OSD anytime for quick scale, graph modes, heights & lock, or press Ctrl+Alt+F9.
+-------------------------------------------------------------------------+
```

### Low-Impact Gaming Telemetry (FPS & iGPU Load)
MiniFanControl incorporates a completely non-invasive, zero-dependency gaming telemetry system designed specifically for low overhead and anti-cheat compatibility:
- **Passive RTSS Framerate Reader**: If RivaTuner Statistics Server (RTSS), CapFrameX, or MSI Afterburner is running in the background, MiniFanControl passively reads instantaneous in-game framerate from RTSS shared memory (`RTSSSharedMemoryV2`) in microseconds.
  - **Zero DLL Injection**: Never hooks or injects into game processes. Completely safe from anti-cheat systems (Vanguard, EAC, BattlEye, Ricochet).
- **Radeon iGPU 3D Engine Load & Clock**: If RTSS is not running, the metric seamlessly displays live Radeon 3D engine activity % (`ADL_PMLOG_INFO_ACTIVITY_GFX`) and graphics core clock MHz directly from the AMD driver.
- **Dynamic Formatting**:
  - Horizontal bar: `FPS 144` or `LOAD 98%`
  - Vertical stack: `FPS: 144 (98%)` or `GPU Load: 98% @ 2600MHz`

<p align="center">
  <img src="assets/ui-main-osd.jpg" alt="MiniFanControl Standby OLED Dashboard with Matched Vertical In-Game OSD Overlay" width="95%" />
</p>

<p align="center">
  <img src="assets/ingame-osd-overlay.jpg" alt="MiniFanControl In-Game Horizontal DF Corner OSD Overlay (Everspace 2)" width="95%" />
</p>

### Advanced Gaming & Hardware Metrics
- **Chassis Ambient Temperature**: When enabled via `[✓] Chassis Ambient`, displays live internal motherboard chassis temperature (`AMB 41°C`) sourced from Super I/O IT8613 Channel 6 (`0x2E`). Plotted as an amber trace on the OSD live trend graph.
- **Stacked Dual SODIMM Readout**: Displays independent temperatures for both DDR5 memory modules (e.g. `RAM 41°/48°C @ 5600MT/s`) with peak tracking (`▲48°C`), alerting you if the bottom stick in a stacked mini PC enclosure is accumulating heat.
- **Live AMD `HKIDs` FSR4 & Passive Frame-Generation Badges**: Renders dedicated hook-free badges for active AMD Adrenalin features (`FreeSync`, `Anti-Lag`, `AFMF`, `Chill`, `Boost`, `RSR`, `RIS`, `SAM`, `EnhSync`, `FRTC`), live per-game **FSR 4 Upscaling (`FSR4`)**, **ML Frame Generation (`FSR4 FG`)**, **Multi-Frame Generation (`FSR4 MFG`)**, **Ray Regeneration (`FSR4 RR`)**, and **Neural Radiance Caching (`NRC`)** parsed from `HKCU\Software\AMD\HKIDs`, plus passive read-only **CapFrameX Vulkan / D3D shared-memory Frame-Generation** badges (`DLSS FG`, `XeSS FG`, `FSR FG`) with zero DLL injection.
- **Multi-NVMe I/O Throughput**: Displays active disk transfer rates (e.g. `NVMe 41°C (R: 120MB/s, W: 45MB/s)`), allowing you to correlate gaming stutter or thermal spikes with background storage activity.
- **VRM Power Stage Current & MOSFET Peak**: Displays current delivered to the APU power stage (e.g. `VRM 3.8A (32°C) ▲37°C`) to monitor power delivery limits under boost.

### Display Modes (Graph, Sparklines, Text, Graphs Only)
Choose from 5 presentation styles (or right-click the overlay to switch **OSD Live Graphs**, **DF Corner Inset**, or **Sampling Rate** on the fly):
1. **`Both (All)`**: Numerical telemetry rows with inline sparklines plus live trend / DF charts below.
2. **`Combined`**: Clean numeric rows accompanied by the multi-series live trend / DF charts.
3. **`Sparklines`**: Inline mini waveforms next to each metric row for a compact footprint.
4. **`Text Only`**: Classic ultra-clean numeric readout with minimal screen impact.
5. **`Graphs Only`**: Hides all metric text rows non-destructively and renders **only** the enabled charts (`DF Corner Inset` / `FPS & Frametime Graph` and/or `Live Trend Graph`).

> **Tip for DirectX 11 Exclusive Fullscreen Games (e.g., *Metro Redux*):** Because MiniFanControl's overlay is hook-free (zero DLL injection / zero anti-cheat risk), use **Borderless Windowed** mode or ensure Windows 11 **Fullscreen Optimizations** and **Optimizations for windowed games** are enabled so the overlay composites on top of DX11 games.

### Scale Tiers (100% Std to 185% 4K)
Optimized font sizes and graph dimensions for any display resolution:
- **`100% Std`**: Ideal for 1080p native laptop/portable monitors.
- **`125% Lg`**: Crisp, legible sizing for 1080p/1440p desktop displays.
- **`150% XL`**: High-visibility scaling for 1440p/4K high-DPI desktop setups.
- **`185% 4K`**: Extra-large bold HUD designed for 4K TV gaming from the couch.

### Layout Directions: Horizontal Bar, Vertical Stack & Edge Strip
- **`▬ Horizontal`**: Arranges all metrics in a compact floating horizontal ribbon sized to your visible metrics.
- **`▮ Vertical Stack`**: Stacks metrics vertically, ideal for docking along the left or right screen corner.
- **`⬌ Edge Strip`**: Full-width horizontal strip spanning the top or bottom monitor edge (great for ultrawide monitors and single-line gaming telemetry).

### OLED Burn-In Mitigation & Run History Mini-Table
- **1-Click `OLED Safe` Preset** (in OSD Studio, right-click menu, or per-game `WorkloadRule` as `"OLED Safe"`): Switches to a low-luminance muted OLED palette (`65%` opacity, no bright accent bars/borders) and enables **Pixel Shift**.
- **`OLED Low-Lum Mode`**: Softens foreground luminance and removes high-contrast accent stripes/borders without changing your chosen metric layout.
- **`OLED Pixel Shift (60s)`**: Gently orbits the overlay by `1 px` every `60` seconds within a `±2 px` radius for OLED burn-in mitigation (not a guarantee against burn-in), automatically restoring the exact origin when turned off or dragged/snapped.
- **`Run History (Last 3)` Mini-Table**: Appends a compact 3-row comparison block at the bottom of the OSD displaying your latest game runs (`Game`, `Avg / 1% / 0.1% FPS`, peak CPU temp, and peak APU watts).

### Repositioning, Quick Snaps & Click-Through Lock
- **Non-Activating Drag & Right-Click (`WS_EX_NOACTIVATE` + `MA_NOACTIVATE`)**: Dragging the overlay or opening its right-click menu never steals window focus or alt-tabs running games.
- **Free Dragging**: Click and drag the overlay with your mouse anywhere across any connected monitor (live `WM_DPICHANGED` automatically re-scales the OSD crisply across mixed-DPI monitors).
- **Quick Snap Buttons**: Instantly jump the overlay to 6 anchor positions:
  - **`↖ TL`** (Top-Left), **`⬆ TC`** (Center-Top), **`↗ TR`** (Top-Right)
  - **`↙ BL`** (Bottom-Left), **`⬇ BC`** (Center-Bottom), **`↘ BR`** (Bottom-Right)
- **Click-Through Lock (`WS_EX_TRANSPARENT`)**:
  - Once positioned, toggle **`Lock OSD (click-through)`** in Options or the OSD Studio header.
  - When locked, mouse clicks pass directly through the overlay to underlying windows and games without stealing focus.
  - To unlock, uncheck the box in the main window or press the global hotkey.

### Global Keyboard Hotkeys
Control your thermal environment without leaving full-screen games:
- **`Ctrl + Alt + F9`**: Toggle OSD Overlay on/off.
- **`Ctrl + Alt + F10`**: Instantly switch to **Performance Mode**.
- **`Ctrl + Alt + F11`**: Instantly switch to **Balanced Mode**.
- **`Ctrl + Alt + F12`**: Instantly switch to **Silent Mode**.

*(Global hotkeys can be toggled on or off via the `Tools & Drivers ▾` menu).*

### In-App Keyboard Navigation, High-DPI & Accessibility
MiniFanControl supports full keyboard navigation, Windows **High Contrast** themes, native **`PerMonitorV2` High-DPI Scaling** (100%–200%+ / 4K crispness with live `WM_DPICHANGED` monitor-switch rescaling via `DpiScaler.cs`), **Basic / Advanced Mode** progressive disclosure, and UI Automation (`AccessibleName` / `AccessibleRole`):
- **Telemetry Metric Cards**: Use `Tab` to focus any of the 8 metric boxes (`CPU`, `iGPU`, `RAM`, `NVMe`, `PWR`, `Chassis`, `APU`, `SYS`) and press **`Enter`** or **`Space`** to activate its chart highlight or reset manual override.
- **Fan Curve Canvas (`APU Fan` / `Sys Fan`)**: Focus the curve graph and press **`PageUp` / `PageDown`** or **`[` / `]`** to select control points, and **`Arrow` keys** to adjust temperature/PWM (`Hold Ctrl` for fine `1°C` / `1%` steps).
- **Live Trend & Live Performance Charts**: Focus the canvas and press **`R`** to reset session peaks/lows, or **`V`** (Live Perf tab) to toggle split view.

---

## 6. Multi-Tool Coexistence, Session Reports & MQTT / Home Assistant

### Storage & PCIe Bus Safety (Safe AMD Driver Telemetry)
MiniFanControl uses AMD's official driver interface (`atiadlxx.dll` / `amdfendrm.sys`) for APU telemetry and CPU/iGPU temperatures. Unlike naive utilities that constantly pound raw hardware PCI configuration ports (`0xCF8/0xCFC`), MiniFanControl avoids uncoordinated port I/O during active polling. This completely eliminates race conditions with the Windows NVMe storage driver (`stornvme.sys`), protecting high-speed PCIe SSDs from transaction timeouts or in-page errors.

### Quad-Mutex Synchronization Architecture
Mini PCs have shared hardware buses for the Embedded Controller, Super I/O, and SMBus. If two monitoring tools (for example, MiniFanControl and HWiNFO64 or CapFrameX) access these buses at the exact same microsecond, bus contention or corrupted readings can occur.

MiniFanControl eliminates this by implementing the industry-standard HWiNFO-compatible Windows mutexes:
1. **`Global\Access_EC`**: Scopes all Embedded Controller reads and writes (ACPI port `0x62`/`0x66` and MMIO `0xFE0B0400`).
2. **`Global\Access_ISABUS.HTP.Method`**: Scopes all Super I/O register reads and PWM writes (ITE IT8613E ports `0x2E`/`0x2F` and base `0x0A30`).
3. **`Global\Access_SMBUS.HTP.Method`**: Scopes all AMD SMBus transactions when reading dual SODIMM SPD5118 hub temperatures.
4. **`Global\Access_PCI`**: Scopes raw PCI bus indexing during SMN junction and hardware probing routines.

- Before reading or writing any register, MiniFanControl acquires the appropriate mutex.
- If CapFrameX, LibreHardwareMonitor, or HWiNFO is currently accessing a bus, MiniFanControl safely waits for the transaction to complete.
- Once finished, MiniFanControl releases the mutex immediately.
- This allows MiniFanControl to run 24/7 alongside your favorite benchmarking and monitoring suites with zero collisions.

### Gaming & Thermal Session Summary Reports, Run History & Disk Logging
MiniFanControl automatically tracks per-game performance & thermal sessions in memory and supports opt-in disk logging:
- **Gaming & Thermal Session Summary Report**: Open **Tools & Drivers ▾ → 📋 Gaming & Thermal Session Summary Report...** to view or export (`.txt` / `.json`) session Min/Avg/Peak temperatures (CPU, iGPU, NVMe, DDR5), APU power, fan RPM, thermal-throttle / ≥90°C tripwire event counts, and automatic per-game **Run History** (process, duration, Avg / 1% / 0.1% FPS, peaks, active FSR/FG features). Use the built-in **`⏺ Start Disk Log` / `⏹ Stop Disk Log`** and **`↺ Reset Session`** buttons right inside the report window to start/stop disk recording or begin a fresh session at any time.
- **Continuous Disk Session Logging**: Start opt-in continuous **CSV** (`.csv`, Excel / CapFrameX compatible) or **JSONL** (`.jsonl`, Grafana / scripts) streaming logs via **Tools & Drivers ▾ → ⏺ Start Continuous Disk Session Log** (saved under `%LocalAppData%\MiniFanControl\logs\` with automatic **10 MB / daily rotation** and **10-file retention**, plus **Open Session Logs Folder** and **Clear Saved Session Logs**).

### MQTT 3.1.1 Telemetry & Home Assistant Auto-Discovery
For 24/7 homelabs, NAS boxes, and headless local-LLM Mini PCs (running either the GUI or `MiniFanControlService`), MiniFanControl includes a **zero-dependency, opt-in, strictly outbound read-only MQTT 3.1.1 publisher**:
1. Open **Tools & Drivers ▾ → 📡 MQTT & Home Assistant...** to configure your broker host/port, optional **TLS** (`mqtts`, validating server certificates), credentials (encrypted at rest via **Windows DPAPI** `MqttPasswordEnc=dpapi:...` so GUI and `MiniFanControlService` share config safely), topic prefix, node ID, and publish interval (`1–300 s`, default `5 s`).
2. Click **🔌 Test Connection** to verify broker reachability using a temporary non-retained test topic (`<prefix>/<node>/connection_test`) without touching production availability or retained discovery state (or run `minifan-helper.exe mqtt-test` from the CLI).
3. With **Home Assistant Auto-Discovery** enabled, MiniFanControl publishes retained discovery configs under `<haPrefix>/sensor/<node>/.../config` and `binary_sensor` (`thermal_throttling`, `failsafe_active`, `telemetry_stale`) — grouping up to **17 sensors** under a single Mini PC device card with automatic LWT `online`/`offline` availability tracking, QoS 1 `PUBACK` connection testing, and full retained entity cleanup if you switch to single-fan mode, rename your node/prefix, or disable discovery. *(For `apu_power`, check the `valid`, `estimated`, and `quality` JSON attributes — `"measured"`, `"estimated"`, or `"unavailable"` — when filtering dashboards.)*

---

## 7. Command-Line Interface (`minifan-helper.exe`)

For power users, scripting, task schedulers, and headless servers, `minifan-helper.exe` provides a comprehensive command-line interface:

```powershell
# Display live temperatures, fan RPMs, and active mode as clean JSON (or continuous JSONL stream)
.\minifan-helper.exe status
.\minifan-helper.exe status --stream --interval 1000

# Set active thermal mode (0 = Balanced, 1 = Performance, 2 = Silent)
.\minifan-helper.exe mode 0

# Set manual fan speed % (fan1 = APU Fan, fan2 = Sys Fan, 0 = return to Auto)
.\minifan-helper.exe fan1 65
.\minifan-helper.exe fan2 40

# Restore both fans and mode to automatic BIOS control
.\minifan-helper.exe auto

# Run the 3-pass automated fan calibration engine
.\minifan-helper.exe calibrate

# Manage Background Windows Service, COM Autostart & MQTT / Home Assistant telemetry
.\minifan-helper.exe service-install
.\minifan-helper.exe service-status
.\minifan-helper.exe autostart-install
.\minifan-helper.exe mqtt-status
.\minifan-helper.exe mqtt-test

# Diagnostics, hardware probe submission & CI validators
.\minifan-helper.exe dump --json
.\minifan-helper.exe submit-report
.\minifan-helper.exe validate-curves
.\minifan-helper.exe validate-lang
.\minifan-helper.exe validate-profiles
.\minifan-helper.exe soak --seconds 10

# Execute the 222-point automated hardware safety & curve verification suite
.\minifan-helper.exe test
```

---

## 8. Supporting New Ryzen Mini PCs & Hardware Probing

MiniFanControl features built-in multi-architecture hardware detection across several AMD Ryzen Mini PC generations:

### Pre-Configured Hardware Profiles
1. **GMKtec NucBox K12 (Ryzen 7 H 255 / Radeon 780M) — Hands-On Verified**:
   - Architecture: AMD Zen 4 Hawk Point + ITE IT5570E EC at `0xFE0B0400` / ACPI Port `0x62`/`0x66` (verified on BIOS 1.07 & 2.07 / EC v2.02, Dual Fans).

2. **TOPC TS-12C (`topc-ts12c`) — Hands-On Verified Writable** **(Ryzen AI 9 HX 370)**:
   - Architecture: AMD Zen 5 (12 cores / 24 threads) + RDNA 3.5 Radeon 890M.
   - Controller: ITE IT8613E LPC Super I/O at Port `0x2E` / base `0x0A30` + EC registers (Dual Fans, active-low inverted PWM polarity).
   - Telemetry: AMD SMN `0x00059800` (Zen 5 Tctl silicon register) + AMD ADL2 / PMLOG.

3. **KTHIN K8 / Recoreqich K8 (`recoreqich-k8`) — Hands-On Verified Writable** **(Ryzen AI 9 HX PRO 370 / Radeon 890M)**:
   - Architecture: AMD Zen 5 + ITE IT5570E EC v1.09 at ACPI `0x62`/`0x66` (BIOS 1.09, Dual Fans: APU DCR7 + Sys DCR2).

4. **ADREAMER AriesBox 10 / PB07 (`adreamer-ariesbox10`) — Hands-On Tested (Single Fan, Safe Read-Only)**:
   - Architecture: AMD Zen 4 (8 cores / 16 threads) + RDNA 3 Radeon 780M (single-fan chassis).
   - Controller: ITE IT5570E EC (detected at LPC `0x4E`; BIOS `104` does not map fan control on ACPI EC `0x32`–`0x38`, so MiniFanControl enforces Safe Read-Only monitoring until I2EC registers are verified via `minifan-helper.exe it5570-scan --diff`).
   - Telemetry: EC `0x70` CPU temp + AMD SMN `0x00059800` (Zen 4 Tctl) + AMD ADL2 Radeon 780M telemetry.

5. **GMKtec NucBox K8 Plus (`gmktec-k8plus`), K11 (`gmktec-k11`) & EVO-X1 (`gmktec-evox1`) — Safe Read-Only (Awaiting Physical Unit Verification)**:
   - Separate fail-closed read-only profiles awaiting live hardware confirmation before built-in promotion.
   - **NucBox K8 Plus** (`ITE IT8613E @ 0x0A30`, Ch2 = APU / Ch3 = Sys, confirmed via Issue #12) and **EVO-X1** (`ITE IT8613E`) can unlock active dual-fan control immediately via the **Tier 2 3-Second Safe Pairing Test** (prompted on first launch or under **Tools & Drivers ▾**).

6. **Generic AMD Ryzen Mini PC (`generic-it5570e`) — Safe Read-Only**:
   - Read-only telemetry fallback for unrecognized AMI Aptio V Ryzen Mini PCs; never unlocks unverified hardware writes.

### Upgrading from `v1.7.0`–`v1.7.3`

- **Upgrading from `v1.7.0`–`v1.7.2` (or `v1.6.1`):** The strict read-only lockout on unlisted Super I/O Mini PCs/NAS boards and community JSON profiles has been replaced with the **4-Tier Hardware Trust & Unlock Model** below. Systems with datasheet-standard **ITE IT86xx/IT87xx** chips (such as **AOOSTAR WTR MAX**, **WTR Pro**, **CWWK N7**, **GMKtec NucBox K8 Plus**, and **EVO-X1**) now prompt on first launch to run the **3-second Safe Pairing Test**, and community `profiles/*.json` files can be explicitly authorized locally under **Tools & Drivers ▾**.
- **Upgrading from `v1.7.3`–`v1.7.4` (AOOSTAR WTR MAX & Multi-Fan IT86xx NAS Users):** `v1.7.5` adds a **chip-specific ITE Super I/O register table** (fixing `IT8613E`/`IT8622E` Ch4–Ch5 control registers to `0x1E`/`0x1F` instead of `0x7F`/`0xA7`, adding `IT8625E`/`IT8665E` Ch6 `0x92/0xAB` + tach `0x93/0x94`, and enforcing `IT8728F`'s 5-tach / 3-PWM capability) plus **per-channel Safe Pairing qualification**. Existing `v1.7.3`/`v1.7.4` WTR MAX `hardware-unlocks.cfg` files automatically use the corrected `IT8613E` `0x1E/0x7B` register map on launch — **no re-pairing required** (or revoke & re-pair to record per-channel qualification).

### 4-Tier Hardware Trust & Unlocking Unlisted Mini PCs / NAS Enclosures

MiniFanControl balances **fail-closed hardware safety** with **instant adoption on unlisted Mini PCs and multi-bay NAS enclosures** via four explicit trust tiers:

1. **Tier 1 — Physically Bench-Verified Motherboard (`BuiltInVerified`):** Bench-verified profiles shipped in the binary (GMKtec NucBox K12, TOPC TS-12C, KTHIN K8) unlock active control automatically on DMI match.
2. **Tier 2 — Standard Super I/O — User-Paired (`VerifiedStandardSuperIo`, *Board Not Bench-Verified*):**
   - Applies to **unlisted Mini PCs, NAS systems, and desktop AMD AM5/AM4 motherboards** (including awaiting-verification IT8613E models like **GMKtec NucBox K8 Plus** / **EVO-X1**, NAS boards like **AOOSTAR WTR MAX** / **WTR Pro** / **CWWK N7**, and desktop **Nuvoton** / **Gigabyte ITE** boards like **MSI MAG X870E TOMAHAWK WIFI**) equipped with a datasheet-standard **ITE IT86xx / IT87xx** or **Nuvoton NCT6687D-R / NCT6687D / NCT6798D–NCT6701D** hardware monitor chip (programmable `0x55xx` ECs are strictly excluded).
   - **Important distinction:** Recognizing a standard ITE or Nuvoton Super I/O chip is **not** full motherboard bench-certification; the UI clearly labels these systems **User-Paired (Board Not Bench-Verified)**.
   - On launch with PawnIO installed, MiniFanControl performs strictly **read-only discovery**, displays live RPMs across **all active tachometer channels**, and prompts on first launch to run the **Interactive Super I/O Header & AIO Pump Protection Wizard + Per-Channel Safe Pairing Test** (also always available under **Tools & Drivers ▾ → 🔓 Verify & Enable Standard Super I/O Control** or **🛡 Configure Super I/O Headers & AIO Pump Protection...**).
   - Before probing any PWM header, the **Header & AIO Pump Protection Wizard** uses SMBIOS motherboard vendor/model metadata (`MSI`, `ASUS`, `ASRock`, `Gigabyte` AM4 & AM5) to display silkscreen header names and advisory pump hints, flags steady high-RPM pump candidates (`≥ 2400 RPM`), lets you explicitly check **`Protect as AIO Pump`** on **any** header wired to a liquid cooler pump (enforced fail-closed at the hardware write choke point and persisted in `hardware-unlocks.cfg`), and lets you confirm each fan's **`Target:`** temperature source.
   - The **Per-Channel Safe Pairing Test** pauses active curve writes, pulses the watchdog keep-alive, snapshots your untouched BIOS registers across all chip-supported channels, **independently probes and restores every eligible PWM-capable channel** (never probing or writing any built-in or user-marked AIO pump header, with exact BIOS SmartGuardian / SmartFan restoration and 3-attempt retry; **withholding ALL authorization if any touched channel's BIOS restore cannot be verified**), marks ONLY verified channels writable bound locally to **`DMI + Chip ID + Base Address`**, and hands first-time users directly into the **2-Step Setup Assistant** (Calibrate Fans → Auto-Tune Curve).
3. **Tier 3 — Community & Scanned Profiles — Locally User-Authorized (`UserAuthorizedExternal`, *Not Bench-Verified*):**
   - Drop community JSON profiles into `profiles\` (supporting 1–4 channels, custom labels like `HDD BAY`/`SSD FAN`/`PCIe FAN`, and `"fan4HasTachometer": false` for PWM-only headers such as the **Minisforum N5** PCIe fan — clearly labeled **`30% assumed`** because spin-up/stall cannot be verified without RPM feedback) or generate `custom-profile.json` with the **EC Differential Scanner**.
   - External profiles always start **Read-Only** (JSON files can never self-assert write permission, and profiles with duplicate physical Super I/O channels or duplicate EC PWM control registers are rejected fail-closed). Select the profile under **Tools & Drivers ▾ → Hardware Profile & EC Target**, inspect the **Hardware Permissions Preview** (controller path, exact writable registers/channels, tachometer vs. PWM-only count, and SHA-256 hash), and click **🔓 Unlock Experimental Control**.
   - Your approval is stored in `hardware-unlocks.cfg` bound to **`(ProfileId + Content SHA-256 + Local Motherboard DMI)`** — editing even one byte of the JSON or copying it to another PC automatically revokes write access back to Safe Read-Only.
   - You can revoke any Tier 2 or Tier 3 unlock at any time via **Tools & Drivers ▾ → 🔒 Revoke Local Control Unlock**.
4. **Tier 4 — Truly Unknown Proprietary EC (`unknown-safe`):** Remains strictly fail-closed in Safe Read-Only telemetry mode with zero blind EC writes; use **EC Differential Scanner** or **Submit Hardware Profile to GitHub (1-Click)** to request native support.

### Multi-Fan NAS Support (3–6 Fans) & Storage Thermal Tracking
- On 3+ fan NAS Mini PCs, an adaptive **Extra Fans strip** appears automatically in the Telemetry card (staying hidden on 1–2 fan mini PCs) showing live RPM/PWM% for Fan 3–6, detailed hover tooltips, and a click-to-adjust quick manual/curve menu when unlocked.
- Storage polling scans `PhysicalDrive0..11` (up to 12 drives) using both NVMe SMART logs and native Windows `StorageDeviceTemperatureProperty` (`PropertyId = 14`), exposing **SATA HDD bay temperatures** alongside multi-NVMe hotspots to drive rear/bay exhaust fans (`StorageMax` / `HddMax` / `NvmeMax`).
- PWM-only fan headers marked `HasTachometer = false` display duty `% (PWM)` cleanly and are exempted from runtime `0 RPM` stall escalation.

### Testing on a New Mini PC
To run MiniFanControl on a new machine:
1. Install EV-signed HVCI-safe **[PawnIO](https://pawnio.eu)** (recommended) and launch **`MiniFanControl.exe`** as Administrator.
2. MiniFanControl automatically detects your APU, DMI strings, and performs safe read-only Super I/O discovery for standard ITE IT86xx/IT87xx chips.
3. **If a standard Super I/O chip is detected:** Click **Tools & Drivers ▾ → 🔓 Verify & Enable Standard Super I/O Control** to run the 3-second Safe Pairing Test.
4. **If your PC uses a proprietary EC:** Drop a matching community JSON into `profiles\` (and unlock via **Tools & Drivers ▾**), run **🔬 EC Differential Scanner**, or click **🚀 Submit Hardware Profile to GitHub (1-Click)...** (or `minifan-helper.exe submit-report`) to generate a PII-redacted `ec-probe-report.txt` & 5-channel Super I/O diagnostic JSON.

---

## 9. Offline Demo & Simulation Mode

MiniFanControl includes a complete synthetic hardware simulation engine:
- Allows testing, configuring custom curves, adjusting OSD layouts, and previewing themes on non-Mini PC hardware (e.g. desktop PCs or Intel laptops).
- Enabled via:
  - Command line switch: `MiniFanControl.exe --demo`
  - Dropdown menu: **`Tools & Drivers ▾`** → **`Offline Demo / Simulation Mode`**
- In demo mode, synthetic thermal and fan RPM telemetry responds dynamically to mode changes and manual fan overrides.

---

## 10. Frequently Asked Questions (FAQ) & Troubleshooting

#### Q: Why does my antivirus flag `inpoutx64.dll`?
**A:** `inpoutx64.dll` is a well-known open-source kernel port I/O driver used by hardware diagnostic utilities. Because it grants raw access to motherboard I/O ports, some heuristics flag any generic I/O driver as a risk. It is completely safe and only accesses the EC address space `0xFE0B0400`.

#### Q: Why does my fan stop spinning when I set a custom curve below 25%?
**A:** Brushless blower fans require a minimum threshold voltage to overcome rotor friction. Run **`Calibrate Fans...`** from the Tools menu. The app will measure your fan's exact spin-up threshold and clamp your curve above the stall threshold.

#### Q: How do I make the OSD overlay appear inside full-screen games?
**A:** MiniFanControl's OSD is an always-on-top, translucent desktop overlay. Run your games in **Borderless Windowed** or **Windowed Fullscreen** mode so Windows compositor can display the overlay seamlessly over your game.

#### Q: What happens to my fans when I close MiniFanControl?
**A:** MiniFanControl registers clean exit handlers (`ProcessExit` and `UnhandledException`). If your fans were running on a custom software curve or manual slider, the application automatically restores both fan registers to native BIOS EC Auto (`0x00`) before shutting down, guaranteeing your hardware remains protected.

---

## 11. Embedded Controller (EC) Register Map (`ITE IT5570E @ 0xFE0B0400`)

| Offset | Access | Description | Values / Formula |
|---|---|---|---|
| `0x31` | Read | Active Performance Mode | `0` = Balanced, `1` = Performance, `2` = Silent |
| `0x32` | Write | Set Performance Mode | `0x80` = Balanced, `0x81` = Performance, `0x82` = Silent |
| `0x33` | R/W | **APU Fan (`Fan 1`)** Control | `0x00` = Auto, `0x80 \| pct` = Manual (`1–100%`) |
| `0x34` | R/W | **Sys Fan (`Fan 2`, RAM/NVMe)** Control | `0x00` = Auto, `0x80 \| pct` = Manual (`1–100%`) |
| `0x35–0x36` | Read | **APU Fan (`Fan 1`)** RPM | `(reg[0x35] << 8) \| reg[0x36]` (Max ~3150 RPM; `8000` = motor stopped/idle) |
| `0x37–0x38` | Read | **Sys Fan (`Fan 2`)** RPM | `(reg[0x37] << 8) \| reg[0x38]` (Max ~1940 RPM; `8000` = motor stopped/idle) |
| `0x70` | Read | CPU Temperature | °C |
| `0x71` | Read | dGPU Temperature | `0` on APU models (Radeon iGPU temp is read via AMD `atiadlxx.dll`) |

---

## 12. Configuration File Schema (`minifancontrol.cfg`)

MiniFanControl atomically persists user preferences, calibrated fan thresholds, and OSD Studio settings via randomized temporary files to `minifancontrol.cfg` (or `%ProgramData%\MiniFanControl\minifancontrol.cfg` when running in Background Service Mode, where the directory and files are restricted strictly to `SYSTEM` and `Administrators` with ownership verification on load).

### General & Hardware Settings
| Key | Type | Default | Description |
|---|---|---|---|
| `HardwareProfile` | String | `auto` | Active device profile (`auto`, `gmktec-k12`, `topc-ts12c`, `recoreqich-k8` [KTHIN K8], `gmktec-k8plus`, `gmktec-k11`, `gmktec-evox1`, `adreamer-ariesbox10`, `generic-it5570e`, `unknown-safe`; legacy aliases `ryzen-hx370-ec` / `gmktec-k8-k11` supported) |
| `BasicDashboardMode` | Integer | `0` | `1` = Basic Mode (3-tile essentials + Calibrate/Auto-Tune), `0` = Advanced Mode (all 8 sensors, Live Trend, Perf, OSD Studio & manual sliders) |
| `HasDualFans` | Integer | `1` | `1` = Dual fans present (APU + Sys Fan), `0` = Single fan detected |
| `RefreshIntervalMs`| Integer | `1000` | Telemetry polling rate in milliseconds (`100`–`10000`) |
| `RestoreAutoOnExit`| Integer | `1` | `1` = Restore native BIOS EC control (`0x00`) on exit/crash, `0` = Retain last manual setting |
| `EnableHotkeys` | Integer | `1` | `1` = Enable global hotkeys (`Ctrl+Alt+F9` overlay, `Ctrl+Alt+F10..F12` modes) |
| `Theme` | Integer | `0` | `0` = System Auto, `1` = Dark, `2` = Light, `3` = AMD Radeon Crimson, `4` = Afterburner, `5` = Xmas Edition (White/Black/Red), `6` = Standby OLED (Obsidian & Orange) |
| `ShowCpuTray` / `ShowGpuTray` | Integer | `1` | Show live CPU / iGPU temperature badge icons in Windows system tray |
| `AutoPauseForAntiCheat` | Integer | `0` | Opt-in EAC / BattlEye / Vanguard auto-pause & ordered BIOS-Auto handoff |
| `EnableSlewRateLimiting` | Integer | `0` | Opt-in smooth acoustic slew-rate limiting (emergency ≥90°C tripwire always exempt) |
| `SlewRateUpPctPerSec` / `SlewRateDownPctPerSec` | Integer | `15` / `8` | Max PWM ramp-up (`3..50`) and ramp-down (`2..50`) rate in %/sec when slew-rate limiting is enabled |
| `SysIncludeDdrTemp` | Integer | `1` | Enabled by default (`1`): couples Sys Fan to real measured DDR4 JC42.4 / DDR5 SPD5118 & NVMe temps (`max(RAM 1/2, NVMe 1/2)`, with 30 s freshness TTL and ≥85°C APU chassis assist) |
| `ExcludeUsbStorage` | Integer | `1` | Enabled by default (`1`): skips external USB HDD/SSD enclosures during SMART storage temperature polling to prevent spin-up wakeups |
| `ApuSoftMaxPct` / `SysSoftMaxPct` / `Fan3..6SoftMaxPct` | Integer | `100` | Per-fan soft maximum duty ceiling (`30..100%`, automatically clamped `>=` calibrated anti-stall floor; `≥ 90°C` emergency 100% override & stall kick-start always exempt; synced to `MiniFanControlService`) |
| `ApuAvoidBands` / `SysAvoidBands` / `Fan3..6AvoidBands` | String | `""` | Comma-separated acoustic resonance avoid bands (e.g. `42-48, 65-70`) skipped cleanly with directional hysteresis, floor-aware dead-zone skip, and slew-rate band jumping (`≥ 90°C` tripwire always exempt) |
| `EnableSafetyTrayNotifications` | Integer | `1` | Rate-limited system tray safety alerts for tripwire, failsafe latch, sensor loss, fan stall & calibration when minimized |
| `ConfigSchemaVersion` | Integer | `2` | Written automatically by `Save()`; custom curves persist as strict versioned `CustomProfileJson=` entries with automatic `.bak` corruption recovery |
| `AllowLegacyWinRing0` | Integer | `0` | Explicit security opt-in (`1`) to permit legacy WinRing0 fallback (blocked by default due to CVE-2020-14979) |

### In-Game OSD HUD & Graphs
| Key | Type | Default | Description |
|---|---|---|---|
| `ShowOverlay` / `LockOverlay` | Integer | `0` | Toggle floating OSD HUD and `WS_EX_TRANSPARENT` click-through lock |
| `OverlayVertical` | Integer | `1` | `1` = Vertical stack (`▮`), `0` = Horizontal bar (`▬`) |
| `OsdEdgeStrip` | Integer | `0` | `1` = Full-width top/bottom Edge Strip (`⬌`) spanning monitor working area |
| `OsdOledSafeMode` | Integer | `0` | `1` = Muted low-luminance OLED palette without bright accent bars/borders |
| `OsdOledPixelShift` | Integer | `0` | `1` = Orbital `1 px` shift within `±2 px` every `60` seconds for OLED burn-in mitigation |
| `OsdShowRunHistory` | Integer | `0` | `1` = Append compact 3-row recent game Run History mini-table at bottom of OSD |
| `OverlayX` / `OverlayY` | Integer | `100, 100` | Screen coordinates (pixels) |
| `OsdScaleTier` | Integer | `1` | `0` = 100% Std, `1` = 125% Lg, `2` = 150% XL, `3` = 185% 4K (scaled crisply with monitor DPI under `PerMonitorV2`) |
| `OsdGraphMode` | Integer | `3` | `0` = Text Only, `1` = Sparklines, `2` = Combined, `3` = Both, `4` = Graphs Only |
| `OsdGraphHeight` | Integer | `105` | Base graph height (`75`, `105`, `140`, `180`) |
| `OsdOpacityPct` | Integer | `90` | Overlay background opacity (`35%`–`100%`) |
| `OsdShowPeaks` / `OsdPeakTrackerMode` | Integer | `1` / `0` | `0` = Peaks (`▲`), `1` = Lows (`▼`), `2` = Min/Max (`▼▲`), `3` = Session Avg (`~`) |
| `OsdShowCpuCores` / `OsdShowCpuThreads` | Integer | `0` / `0` | Compact multi-column per-core / per-thread grids with live load %, `APERF/MPERF` clocks, sparklines, trackers & hybrid Zen5/Zen5c (or Intel P/E) badges |
| `OsdShowPowerMode` | Integer | `1` | Display active Windows / BIOS power mode (`Sil` / `Bal` / `Perf`), merged as `Pwr / Fan` when `OsdShowMode=1` |
| `OsdShowRadeonExtTags` | Integer | `1` | Include `SAM`, `EnhSync`, and `FRTC` pills alongside `FreeSync` / `FSR` / `AFMF` / `Anti-Lag` |
| `OsdShowFpsGraph` / `OsdDfCornerInset` | Integer | `1` / `1` | Digital Foundry FPS & corner Frame-Time jitter inset |
| `UseFahrenheit` | Integer | `0` | `1` = Display temperatures in `°F`, `0` = `°C` |

### Fan Motor Calibration & Curves
| Key | Type | Default | Description |
|---|---|---|---|
| `ApuMinSpinPct` / `SysMinSpinPct` | Integer | `30` / `30` | Calibrated minimum PWM spin-up floor % (`5%`–`45%`; supports `5%`/`8%`/`10%` desktop 4-pin PWM steps) |
| `ExtraFanMinSpinPct` / `ExtraFanMaxRpm` | CSV | `30,30,30,30` | Per-channel calibrated minimum spin floor % and max RPM for Fans 3–6 |
| `ApuMaxRpm` / `SysMaxRpm` | Integer | `3150` / `1940` | Calibrated max fan RPM |
| `ApuMode` / `SysMode` / `Fan3Mode`–`Fan6Mode` | String | `Balanced` | Active curve mode per fan (`Balanced`, `Performance`, `Silent`, `AI Workload`, or custom name) |
| `CustomProfileJson` | JSON | — | Versioned single-line curve JSON (`schemaVersion: 1`, optional per-channel `fan3`–`fan6` point lists; legacy `CustomProfile=` also readable) |

### MQTT & Home Assistant Telemetry (Opt-In Read-Only)
| Key | Type | Default | Description |
|---|---|---|---|
| `MqttEnabled` | Integer | `0` | `1` = Enable outbound read-only MQTT 3.1.1 telemetry publisher (GUI & `MiniFanControlService`), `0` = Disabled |
| `MqttHost` / `MqttPort` | String / Int | `""` / `1883` | Broker hostname/IP and TCP port (`1`–`65535`; typically `8883` with TLS) |
| `MqttUseTls` | Integer | `0` | `1` = Enable TLS encryption (`SslStream` with strict server certificate validation) |
| `MqttUsername` / `MqttPasswordEnc` | String | `""` | Optional credentials; password is stored exclusively as Windows DPAPI ciphertext (`dpapi:<base64>`) |
| `MqttTopicPrefix` / `MqttNodeId` | String | `minifancontrol` / host | State topic `<prefix>/<node>/state` and LWT availability `<prefix>/<node>/availability` |
| `MqttIntervalSec` | Integer | `5` | Telemetry publish cadence in seconds (`1`–`300`) |
| `MqttHaDiscovery` / `MqttHaPrefix` | Int / String | `1` / `homeassistant` | Publish retained Home Assistant MQTT Auto-Discovery configs (`17` dual-fan / `15` single-fan entities; purges obsolete retained topics on single-fan switch, prefix/node change, or discovery disable) |
| `MqttPublishActiveApp` | Integer | `0` | `1` = Opt-in to include active game/application process name (`active_app`) in MQTT state JSON (suppressed by default for privacy) |

---

*MiniFanControl is open source and community-supported. If this tool helped tune your Mini PC, you can support development on [Ko-fi](https://ko-fi.com/kaiser76).*
