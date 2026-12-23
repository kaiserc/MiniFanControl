# MiniFanControl — Automated Hardware Safety & Curve Test Suite (184/184 Passing)

The built-in test suite (`minifan-helper.exe test`, or `Tests/MiniFanControl.Tests.csproj` on `.NET 10`) rigorously validates hardware safety mechanisms, driver integrity gates, curve math, mutex synchronization, and UI/OSD contracts without touching physical EC/Super I/O registers.

> **Binary Separation:** `Tests/*.cs` is excluded from the shipping `MiniFanControl.exe` GUI binary and `MiniFanControl.csproj` by default, compiled only into `minifan-helper.exe` (via `/define:INCLUDE_SELF_TESTS`) and the standalone `Tests/MiniFanControl.Tests.csproj` test assembly.

## Running the Suite

```powershell
# Run all 184 automated self-tests (standalone Windows build)
.\minifan-helper.exe test

# Or run the dedicated .NET 10 test assembly
dotnet run --project Tests\MiniFanControl.Tests.csproj -c Release -f net10.0-windows

# Run the 9-profile hardware validation matrix
.\minifan-helper.exe hw-matrix

# Run the demo-mode GDI/USER handle, thread & managed heap soak gate
.\minifan-helper.exe soak --seconds 10

# Validate community language files, external hardware profiles, and shared fan curves
.\minifan-helper.exe validate-lang
.\minifan-helper.exe validate-profiles
.\minifan-helper.exe validate-curves
```

---

## Full 184-Test Catalog

### Core Curves, Calibration & Hardware Safety (`#1–#36`)
1. **Motor Stall Dead-Zone Protection**: Verifies fan speeds 1%–29% are clamped to safe minimums across 0°C–105°C.
2. **47°C Balanced Curve Stall Regression Test**: Confirms output never dips into the motor stall region at 47°C.
3. **Zero-RPM Idle Segment & Clean Step-Up**: Ensures fans stay at 0% in idle (<45°C) and step up cleanly (≥30%) above 51°C.
4. **Curve Boundary Clamping**: Verifies extreme inputs (15°C → 0%, 99°C → 100%) remain strictly bounded.
5. **Tachometer Stall Filter**: Filters tachometer anomalies (8000 / 9489 / 65535 RPM mapped to 0, valid speeds preserved).
6. **EC Register Bitmask Encoding & Safety Bounds**: Validates `0x80` manual flag and clamped PWM bytes (`0x32`–`0x34`).
7. **Custom Curve Config Save/Load Round-Trip**: Verifies serialization and deserialization integrity across profiles.
8. **Multi-Model Ryzen Mini-PC Profile Matching**: Validates profile detection for K12, K8 Plus, HX 370, TS-12C, and AriesBox 10.
9. **Simulation Backend State Machine**: Tests manual fan overrides and failsafe return to BIOS Auto.
10. **Smart EC Candidate Scanner & Dynamic Register Override**: Validates runtime command-line register overrides.
11. **3-Pass Fan Calibration Engine, Date Tracking & Safety Margin**: Validates multi-pass calibration and `+2%` safety margin.
12. **CapFrameX `Global\Access_EC` Mutex & APU Power Breakdown**: Tests mutex acquisition and PPT breakdown tooltip.
13. **Session Peak/Min/Avg Telemetry & Multi-Series Live Graph History**: Tests telemetry rolling window and statistical tracking.
14. **CapFrameX OSD Multi-Tier Sizing, Live Graphs & Layout Modes**: Validates HUD geometry, scaling tiers (`100%`–`185%`), and rendering.
15. **OSD Granular Metric Toggle Verification (`ShowNvme` & `ShowRam`)**: Validates independent metric visibility toggles.
16. **OSD Horizontal Bar Auto-Width Expansion**: Validates dynamic horizontal width sizing across 11 merged metrics.
17. **OSD Driver Version & Afterburner Theme Integration**: Validates Afterburner palette contrast and Radeon driver version row.
18. **OSD Center-Top & Center-Bottom Snap Location Geometry**: Validates multi-monitor snap coordinate positioning.
19. **Fail-Closed `EcBusMutex` Contention & Safe Mutex Isolation**: Verifies fail-closed behavior under cross-process lock contention.
20. **Emergency Thermal Safety Tripwire & Cooldown Hysteresis**: Tests instant 100% full-blast tripwire at ≥90°C and 75°C recovery.
21. **Safe Fail-Closed Hardware Probe Validation**: Verifies probe failures cleanly reject blind port I/O fallback.
22. **Hardware Watchdog Supervisor Lifecycle**: Tests clean shutdown handshake, heartbeat timeout triggers, and process crash recovery.
23. **Driver Security Port Whitelist & Memory Map Safety Bounds**: Validates port whitelist security and physical memory bounds checking.
24. **Unverified Hardware Fail-Closed Read-Only Protection**: Confirms unrecognized hardware platforms are locked to read-only mode.
25. **Session Telemetry CSV Export Integrity & Schema Validation**: Validates CSV export format, headers, and values.
26. **Missing-Mutex Fail-Closed Enforcement & Lock Security**: Verifies missing EC, ISA, PCI, or SMBus mutex triggers fail-closed isolation.
27. **Watchdog IPC Named-Event Fail-Closed & Auto Read-Back Verification**: Validates unnamed event fallback rejection and read-back state confirmation.
28. **Parameter Validation & Invalid Fan ID / Mode Rejection**: Verifies out-of-bounds fan IDs, PWM percentages, and mode codes are rejected fail-closed.
29. **Hardware Write Read-Back Verification & Read-Only Safety Protection**: Verifies read-back mismatches, read-only profiles, and mutex contention block writes.
30. **Strict Fail-Closed Port Whitelist Enforcement**: Verifies unlisted and sensitive ports (`0x70/0x71`, `0x92`, `0xCF9`, `0x20/0x21`, `0x40..0x43`, `0x61`) are blocked fail-closed.
31. **Centralized Hardware Initializer Safe Default**: Verifies default initialization selects `unknown-safe` (`IsReadOnly = true`).
32. **Super I/O Write Read-Back & Separate Restore Paths**: Validates `WriteSuperIoHwReg()` read-back, `RestoreNativeEcAuto()`, and `ApplySafeSuperIoFallback()`.
33. **Super I/O Write Failure Detection in `SetFan()`**: Verifies failed Super I/O writes cause `SetFan()` to fail closed.
34. **Thread-Safe Mutex Initialization & Concurrency Safety**: Verifies race-free, multithreaded initialization of `EcBusMutex`.
35. **Watchdog IPC Access Control List (ACL) Hardening**: Verifies named IPC events purge `WorldSid` and AppContainer permissions.
36. **Native BIOS Auto vs. Safe Super I/O Fallback Distinction**: Validates status distinction between native BIOS Auto and safe Super I/O fallback.

### Multi-Profile Matrix, Sensors, OSD & Silicon Telemetry (`#37–#77`)
37. **UI Write-Result Fail-Closed Handling & Independent Emergency Retries**: Verifies UI caches speeds only on confirmed write/read-back and escalates after 10 failures.
38. **Watchdog Ready Handshake, Scoped Roles & Global/Local Path Verification**: Verifies two-way `ReadyEvent` handshake and timeout detection.
39. **Multi-Profile Hardware Validation Matrix (6 Hardware Profiles)**: Validates all 6 built-in profiles, register bounds, polarity, and failsafes.
40. **Authenticated Mutex DACL & Local Fallback Diagnostics**: Verifies `AuthenticatedUserSid` DACL and namespace diagnostics.
41. **Native NVMe Storage & System RAM Sensor Telemetry**: Verifies NVMe SMART log page `0x02` and `GlobalMemoryStatusEx` metrics.
42. **Session Telemetry NVMe & RAM Power Tracking & Sparklines**: Verifies rolling history and peak/avg calculations for NVMe and RAM power.
43. **High-Resolution RTSS Frametime, Lows & AMD Radeon Feature Telemetry**: Verifies 99th/99.9th percentile lows and OSD bitmap rendering.
44. **UI Layout Anti-Clipping Geometry**: Validates non-overlapping bounds across telemetry tiles, OSD Studio, and Options card.
45. **Digital Foundry Dual Graphs Dynamic Scale Ladder & Baseline Anti-Clipping**: Validates 60/120/180/240 FPS ladders and 4-tier heights.
46. **Driver Engine Isolation & WinRing0 MMIO Heap-Mapping Prevention**: Validates linear map isolation and minimum physical memory bounds.
47. **Strict Fail-Closed Dword Port Whitelist Aperture Enforcement**: Validates 32-bit dword I/O permits only `0xCF8` and `0xCFC`.
48. **Safe Read-Only Telemetry Fallback When Kernel Driver Is Blocked**: Validates graceful ADL/Storage telemetry fallback without exceptions.
49. **Single-Instance Mutex & Clean Driver Shutdown Lifecycle**: Validates single-instance guard and full driver resource teardown.
50. **Anti-Poisoning Gameplay 0.1% Lows & Startup Hitch Rejection**: Validates loading hitches never corrupt gameplay 0.1% lows.
51. **AMD Silicon & ADL Extended Telemetry Validation**: Validates CPU clocks, DDR5/LPDDR5X clocks, hotspot temps, and PPT limits.
52. **Tier 2 EC Motherboard Differential Sensor Scanner & Telemetry**: Validates ambient thermistors, VRM zones, and PWM discovery.
53. **Dynamic Custom `DeviceProfile` Generation & JSON Serialization**: Validates custom profile synthesis from scan diffs.
54. **Tier 3 AMD SMU / SMN Telemetry & Deep Silicon VRM / FCLK Bus Sync**: Validates VRM TDC/EDC currents and FCLK ratio detection.
55. **NPU Telemetry, "AI Workload" Fan Curve & Proactive Thermal Coupling**: Validates feed-forward NPU thermal coupling and overlay rendering.
56. **Localization Engine (`Loc`) & Community JSON Schema**: Validates all 6 built-in languages and drop-in JSON translations.
57. **Live Performance Tab & Digital Foundry Frametime Engine**: Validates inverted stutter headroom scaling and dynamic FPS ladders.
58. **Live Trend First Tab Sequence & 1440p Taskbar Auto-Fit**: Validates tab ordering and `Screen.WorkingArea` clamping.
59. **Protected Reference Curves (`🔒`) & `✨ Auto-Tune` Curve Synthesizer**: Validates reset-only templates and TDP-aware curve synthesis.
60. **AMD Silicon Junction SMN `Tctl/Tdie` Decoding**: Validates Zen 5 SMN `0x00059800` decode parity with HWiNFO64.
61. **Live Trend & Overlay Metric Ordering & Format Parity**: Validates canonical metric ordering across UI and OSD.
62. **AMD FSR Upscaling Detection, Multi-NVMe I/O & RAM Dual Peaks**: Validates FSR pill detection and multi-drive throughput tracking.
63. **DDR Dual Data Rate (`MT/s`) & Dual Stacked SODIMM Temps**: Validates `2x MCLK` speed and upper/lower SODIMM differential tracking.
64. **Phased `RefreshThrottle` Bus Optimization**: Validates staggered SMBus/storage polling offsets.
65. **Hook-Free Overlay Dirty-Check & Ryzen Tier Badges**: Validates hash-based dirty-checking to skip redundant GDI+ blits.
66. **RAM & NVMe Dynamic Power Readouts**: Validates DDR5 and NVMe dynamic power display across UI and OSD.
67. **Live Telemetry Auto-Zoom & Right-Axis RPM Decoupling**: Validates dual-axis autoscaling without clipping.
68. **Cross-Process Watchdog IPC Verification & Child Handshake**: Spawns live `minifan-helper.exe watchdog` child process and verifies handshake/exit.
69. **Sleep & Suspend Lifecycle Protection**: Validates S3 suspend worker pause, tripwire reset, and quiet standby fallback.
70. **`DeviceProfile.FromJson` Colon Preservation**: Ensures JSON values containing colons deserialize intact.
71. **Tokenizing `Loc` JSON Parser**: Validates escaped quotes and `\uXXXX` Unicode escape decoding.
72. **`OsdOverlayConfig` Defaults & Settings Round-Trip**: Verifies preset toggles and config persistence parity.
73. **Custom Controls Accessibility**: Confirms keyboard `TabStop` and UIA `AccessibleRole` metadata.
74. **`FanControllerService` Decoupled Control & Tripwire**: Verifies decoupled curve evaluation and emergency clamping.
75. **`DeviceProfile` CLI Export**: Verifies `export-profiles` JSON and summary table outputs.
76. **Hardware Probe JSON Export & Super I/O Chip Identification**: Verifies `dump --json` and `IT5570E` / `IT8613E` / `NCT67xx` IDs.
77. **Calibrated 14% Floor, BIOS-Mode Auto-Tune & OSD `Graphs Only` / `DF Corner` Config**: Verifies low-floor calibration and OSD config round-trips.

### Security Hardening, PawnIO HVCI, ETW Latency, Service Mode & Themes (`#78–#136`)
78. **`NativeInpOut` SHA256 Pin Verification & Single-Choke-Point Port Whitelist**: Verifies runtime SHA256 pin enforcement and port blocking.
79. **Custom `DeviceProfile` Fail-Closed `FromJson`, DMI Fingerprint Binding & Blocklist Precedence**: Verifies machine-bound custom JSON and blocklist priority.
80. **CLI Fan Duty Anti-Stall Floor Clamping & `--force` Override**: Verifies CLI floor clamping and explicit `--force` override.
81. **Read-Only Failsafe Latch Preserves Emergency Tripwire & Periodic `SetAuto()` Retry**: Verifies ≥90°C emergency cooling survives read-only latch.
82. **CLI `status` JSON `InvariantCulture` Formatting & String Escaping**: Verifies `de-DE` locale safety and JSON escaping.
83. **`EvaluateCurve` Defensive Sorting & Monotonic Thermal Safety**: Verifies unsorted curves are monotonically clamped.
84. **Tachometer Spike Filter Bypass on 100% Emergency Spin-Up**: Verifies immediate RPM reporting during emergency spin-up.
85. **`SetBiosPowerMode` Platform Validation Order**: Verifies Super I/O platforms reject EC mode mutations cleanly.
86. **Unified `FanControllerService.ApplyManualFan` Anti-Stall Clamping**: Verifies GUI and CLI share identical floor-clamping logic.
87. **`NativeInpOut` Physical Memory Allowlist & EC-Only Write Barrier**: Verifies EC MMIO / PCIe ECAM / SMU allowlist and write barrier.
88. **Super I/O `0%` Stop Duty, Tach Channel Latching & Non-Zero Floor Calibration**: Verifies clean Channel 1/2 tach isolation.
89. **Super I/O IT8613E Dynamic `Reg 0x14` Bit 7 PWM Polarity Tracking**: Verifies Direct (`0xC7`) and post-sleep Inverted (`0x47`) polarity math.
90. **Native Windows Power Mode Overlay Mapping (`WindowsPowerMode`)**: Verifies Windows 11 Efficiency / Balanced / Performance overlay mapping.
91. **PawnIO HVCI Driver Backend, Priority-0 Selection & Port Whitelist Gating**: Verifies Priority-0 PawnIO routing and fail-closed port gating.
92. **Anti-Cheat Safe Auto-Pause State Machine & Ordered Handoff (`AntiCheatMonitor`)**: Verifies EAC/BattlEye/Vanguard detection and BIOS-Auto-before-unload ordering.
93. **Headless Background Daemon Mode (`HeadlessDaemon`)**: Verifies zero-UI fan loop and BIOS Auto restore on exit.
94. **Sanitized Hardware Profile Submission (`HardwareProfileSubmission`)**: Verifies PII path redaction and pre-filled GitHub Issue URLs.
95. **Windows 11 DWM Visual Style (`Win11VisualStyle`)**: Verifies `COLORREF`, rounded cards, and null-form safety.
96. **Opt-In Anti-Cheat Persistence & `MainForm` Win11 DWM Handle Integration**: Verifies `AutoPauseForAntiCheat` opt-in default.
97. **Unverified Desktop Hardware (`unknown-safe`) Read-Only Guard**: Verifies zero failsafe spam on read-only desktops.
98. **High-DPI PerMonitorV2 Manifest & `MainForm` Layout Integrity**: Verifies `PerMonitorV2` (`true/pm`, without legacy `gdiScaling`) and `AutoScaleMode.None` (preventing WinForms font-distortion so `DpiScaler` owns deterministic 96-DPI-baseline scaling).
99. **Desktop PC OSD Polish & Consistent Frametime**: Verifies discrete GPU labels, ASCII hotspot, and 1% Low history.
100. **Native Windows ETW Display Latency Tracker & x64 Struct Alignment**: Verifies Win64 ETW struct sizes and MPO/FreeSync latency math.
101. **ETW Display Latency Stats, OSD Studio Persistence, Overlay/LivePerf Render & Status JSON**: Verifies end-to-end latency telemetry.
102. **PawnIO ProgramFiles Priority, Fail-Closed Authenticode Verification & `LpcACPIEC` Routing**: Verifies `WinVerifyTrust` gating and ACPI EC routing.
103. **HeadlessDaemon Anti-Cheat Pause & Automatic Resume While Worker Paused (Zero Deadlock)**: Verifies deadlock-free anti-cheat resume.
104. **Read-Only / Non-AMD Silicon Write Gate & Temperature-Aware Super I/O Safe Fallback**: Verifies temperature-scaled safe fallback.
105. **Horizontal OSD Brush-Safe Render (`FCLK`/`VRM`/`NPU`) & ETW Shutdown/AutoStart Guard**: Verifies GDI brush lifecycle safety.
106. **`WatchdogSupervisor` Log Rotation Rollover Cap & Monotonic Timing**: Verifies bounded log rollover and monotonic timing.
107. **Driver `ReaderWriterLock` Shutdown Safety & Deferred CLI Preload Policy**: Verifies concurrent read draining before unload.
108. **Atomic `AppSettings` Write, Profile Clone Non-Mutation & `CustomProfile` Deduplication**: Verifies atomic config save and clone isolation.
109. **Unverified Profile Read-Only Invariant (`IsVerified`) & `HardwareBackend.SetMode` Fail-Safe**: Verifies read-only invariants.
110. **Narrow `FpsMonitor` Crash Filter & Zero-Alloc `EtwPresentTracker` Ring Buffer Wrap**: Verifies RTSS exception isolation and ring-buffer wrap.
111. **Independent APU & Sys Fan Cooldown Hysteresis**: Verifies NVMe/RAM spikes are never masked by APU dips.
112. **PawnIO `AMDFamily17` SMN Module, Address Allowlist & Tier-0 `ReadAmdSmn` Integration**: Verifies HVCI-safe AMD SMN reads.
113. **External JSON Hardware Profile Registry (`profiles/*.json`), Validation & Blocklist Precedence**: Verifies external profile loading and blocklist priority.
114. **Automatic Per-Game / Per-Workload Profile Switcher (`ProfileSwitcher`)**: Verifies process/AI workload rules and exit cooldown.
115. **Native NVIDIA NVML Desktop GPU Telemetry & Trusted System32 Path Isolation**: Verifies NVML parsing and trusted path loading.
116. **Native Windows Service Host (`WindowsServiceHost`)**: Verifies quoted `ImagePath` and SCM stop/power hooks.
117. **Bundled Signed PawnIO Modules, Guided Driver Onboarding Dialog & Startup Prompt Persistence**: Verifies bundled modules and onboarding flow.
118. **PawnIO `LpcIO` Slot Selection, `ioctl_find_bars` BAR Whitelisting & No-Driver Failsafe Gating**: Verifies Super I/O BAR discovery on HVCI-ON Windows 11.
119. **Windows Service Mode (`--config` ImagePath, Shared Config Sync, `LeanServiceMode` & Live Hot-Reload)**: Verifies `%ProgramData%` shared config and hot-reload.
120. **Modern Standby (S0ix) Time-Jump Wake Detection & Super I/O Reset Protection**: Verifies S0ix gap detection and `0xFF` self-healing.
121. **Xmas Edition Theme (White/Black/Red Palette, Concept #6 Logo, Settings Persistence & OSD Sync)**: Verifies `ThemePreference.Xmas = 5` end-to-end.
122. **PawnIO `.bin` Module SHA256 Pinning, Legacy WinRing0 Hard-Gate, `Local\` Mutex Sync Check & CLI JSONL Streaming**: Verifies bundled `.bin` SHA256 pins accept official blobs and reject tampered payloads, confirms WinRing0 is blocked by default (`AllowLegacyWinRing0Fallback = false`), checks `EcBusMutex.IsCrossSessionSynchronized`, and verifies `FormatStatusJsonLine()` valid JSONL output with UTC timestamps.
123. **`TryReadPhysicalByte`, Strict `SimpleJson`/SchemaVersion, Versioned `CustomProfileJson` & Extracted Services**: Verifies `TryReadPhysicalByte` returns `false` with `0` on denied ranges, `SimpleJson.ParseFlatObjectStrict` rejects nested objects/arrays and unknown keys loudly, `DeviceProfile.FromJsonStrict` enforces `schemaVersion == 1`, `AppSettings` round-trips versioned `CustomProfileJson`, and `TrayIconRenderer` / `CurveProfileCatalog` work independently of `MainForm`.
124. **Hidden OSD Click-Through Lock Guard & Unsloth AI Detection**: Verifies toggling click-through lock while the overlay is hidden does not resurrect a stale window, and confirms `unsloth` / local LLM workloads are detected cleanly.
125. **ETW Kernel Event-ID Filter ABI & WebView2 / AI Host Process Filtering**: Verifies Win64 `EVENT_FILTER_DESCRIPTOR` / `ENABLE_TRACE_PARAMETERS` struct sizes and offsets, `DxgKrnl`/`DXGI` event-ID filter buffer encoding, noisy event rejection, and filtering of WebView2/AI host processes from active game detection.
126. **Privacy-First GitHub Release Update Checker (`UpdateChecker`)**: Verifies SemVer ordering (`1.10.0 > 1.3.1`, pre-release tags), depth-aware top-level JSON extraction with nested GitHub `author`/`assets` objects, and fail-closed URL sanitization rejecting non-official download domains.
127. **Reset Auto True BIOS Restoration (Super I/O SmartGuardian Custom Curve, EC Initial Mode & Hands-Off Guard)**: Verifies untouched IT8613E SmartGuardian BIOS fan curves (`Reg 0x15..0x17` Bit 7 = 1) and initial EC BIOS modes (`Silent`/`Perf`/`Balanced`) are snapshotted before the first fan override, restored faithfully on `ApplyAutoAll()`/`SetAuto()`, and left untouched by subsequent poll ticks until the user explicitly selects a profile or manual slider.
128. **ContextMenuStrip Deferred Disposal Safety (`SafeDisposeContextMenuDeferred`)**: Verifies rebuilding active `Tools & Drivers`, Theme picker, or system-tray `ContextMenuStrip` popups closes the old menu synchronously while its handle is live (popping WinForms' `ModalMenuFilter` stack) and defers `Dispose()` via `BeginInvoke`, preventing `ObjectDisposedException` crashes on subsequent mouse clicks.
129. **ADREAMER AriesBox 10 Native IT5570E Profile & Tier 2 Scanner Diagnostics Hardening**: Verifies `adreamer-ariesbox10` reflects native ITE IT5570E EC hardware, `AnalyzeEcCandidates` reports `[~] Partial ITE IT5570E layout` when `0x35..0x38` are zero and skips false `0x15..0x16=512 RPM` config bytes, and `EcDifferentialScanner` formats negative deltas cleanly (`Δ-2°C`), warns on low thermal load deltas, and classifies isolated `0x00 <-> 0xFF` ACPI EC timeouts as `BusReadGlitch`.
130. **Modern Standby (S0ix) Screen-Sleep Fan Protection**: Verifies `ApplySafeSuperIoFallback()` writes polarity-synced 7-bit duty (`0x52`, never `0x00` 100%-blast) on Active-Low IT8613E (`Reg 0x14 = 0x40`), caches polarity across transient `0xFF` reads, registers the official `GUID_CONSOLE_DISPLAY_STATE` and `powrprof.dll` `PowerRegisterSuspendResumeNotification` callback for Windows 11 S0ix suspend/resume, and prevents `WatchdogSupervisor` from false-firing across OS S0ix sleep gaps.
131. **ADREAMER AriesBox 10 Fail-Closed Read-Only Guard, `0x00FF` Tach Timeout Filter & IT5570E I2EC Scanner**: Verifies `adreamer-ariesbox10` blocks fan/mode writes fail-closed until I2EC offsets are verified, `DecodeTachometerRpm` rejects single-byte `0x00FF` (`255 RPM`) and `0xFFxx` ACPI EC timeout artifacts while preserving valid RPMs, and `It5570I2ecScanner` captures and diffs `0x1800..0x184F` PWM/tach and `0x0400..0x05FF` EC XDATA pages cleanly.
132. **Modern Standby Dark-Wake Epoch Guard & Super I/O BIOS Duty-Drift Self-Correction**: Verifies stale queued `OnPowerResume` callbacks cannot un-suspend MiniFanControl after `PBT_APMSUSPEND`, and confirms `FanControllerService` immediately detects and heals Super I/O `0x6B`/`0x73` duty overwrites by motherboard BIOS/EC during S0ix dark wakes even when CPU temperature hasn't changed.
133. **JEDEC SPD5118 Temperature Decoding, PawnIO `SmbusPIIX4` Pinning & Dual-DIMM Delta Accuracy**: Verifies JESD300-5 `MR49`/`MR50` 11-bit signed `0.25 °C/LSB` decoding (`(((msb & 0x1F) << 8) | lsb) >> 2`), bundled `SmbusPIIX4.bin` SHA256 pinning, fail-closed read-only SPD5118 address/register allowlisting (`0x50..0x57`, `0x00..0x7F`), and simulated dual-DIMM (`0x50` + `0x51`) sampling producing exact real `ΔT` spreads.
134. **Per-Core & Per-Thread CPU Telemetry, PawnIO `APERF/MPERF` Allowlist & Multi-Column OSD Grids**: Verifies native `GetLogicalProcessorInformationEx` + `NtQuerySystemInformation(8)` topology/load sampling, `APERF/MPERF` boost clock math, strict read-only `AMDFamily17` MSR allowlisting, 12C/24T session stats/sparklines, config round-trip, and Vertical/Horizontal multi-column OSD rendering.
135. **OSD Power Mode Config Persistence & Combined `Pwr / Fan` Row Formatting**: Verifies `OsdShowPowerMode` config persistence, combined `Pwr / Fan` (`Perf / AutoTune`, dual-fan split `Bal / AutoTune·Sil`), solo `Power Mode` (`Performance`), solo `Mode`, hide state, and render signature invalidation.
136. **Hybrid Core/Thread Architecture Detection (`Zen5`/`Zen5c` & Intel `P`/`E`) & OSD Badge Rendering**: Verifies `ResolveHybridArchLabels` (`Zen5`/`Zen5c`, `Zen4`/`Zen4c`, `P`/`E`), `FormatCpuUnitLabel` (`C0p`/`C4c`, `T0p`/`T8c`, `C8e`/`T16e`, and non-hybrid `C3`), live `CoreIsPerformance`/`ThreadIsPerformance` topology arrays, and Vertical/Horizontal hybrid OSD rendering.
137. **K12 BIOS 2.07 / EC v2.02 DMI Match, Smart Fan Table (`0xA0..0xAB`) & Probe Report Header Ordering**: Verifies GMKtec NucBox K12 BIOS 2.07 / EC v2.02 profile matching, Smart Fan Table register bounds, isolated simulated `GetStatus` behavior, and deterministic probe report header ordering.

### Safety Hardening, Parser Fuzzing, Soak Gate, Stutter Elimination, Multi-Fan NAS & Tier 2/3 Unlock (`#138–#184`)
138. **Crash Handler Stops & Latches Controller Before Restoring BIOS Auto**: Verifies `EngageCrashFailsafeAndStop` inhibits normal writes, latches read-only, stops the worker thread, restores BIOS Auto, blocks subsequent overwrites, and respects `--demo` mode.
139. **EC Mutex Contention Fallthrough to Silicon Temp & Sensor Staleness Failsafe**: Verifies `GetStatus()` falls through to fresh SMN/ADL temperatures under `Global\Access_EC` contention while preserving cached EC RPMs, holds speed on transient invalid readings, and restores BIOS Auto on sustained sensor loss.
140. **Cold-Room `10 °C` Temperature Accepted & Mid-Session Driver Loss Safety Alert**: Verifies the `5 °C` valid sensor floor accepts legitimately cold rooms and confirms mid-session driver loss after active writes raises a safety alert + recovery attempt.
141. **Immutable `Profile.IsReadOnly` & Per-Call `HardwareWriteAuthority` Enforcement**: Verifies runtime failsafe latching blocks normal writes without mutating `Profile.IsReadOnly`, permits `SafetyFailsafe` tripwire/auto writes on verified hardware, and blocks all authorities on `unknown-safe`.
142. **Shutdown Write-Inhibit Blocks In-Flight Worker Writes While Permitting Final BIOS Auto Restore**: Verifies `BeginShutdownWriteInhibit()` blocks normal `SetFan`/curve writes immediately while `RestoreSafeAutoOnExit` (`ShutdownRestore`) verifies BIOS Auto cleanly.
143. **Runtime Fan Stall Detection & Disconnected-Tachometer Distinction**: Verifies active fans dropping to `0 RPM` for 5 consecutive samples above calibrated floor escalate to `100%` + safety alert while headers that never reported non-zero RPM never false-alarm.
144. **Centralized `SafetyPolicy` Constants & `DeviceProfile` Capability Flags**: Verifies `SafetyPolicy` alignment with backend/controller constants and `UsesSuperIoControl`, `IsInherentlyReadOnly`, and `AllowsActiveWriteControl` across all built-in profiles.
145. **Pure `AppSettings.Load` (Zero Side Effects), `.bak` Corruption Fallback & `CustomProfileJson`**: Verifies pure loading does not mutate global singletons, NUL-corrupt primary `.cfg` transparently recovers from `.cfg.bak`, and `ConfigSchemaVersion=2` + `CustomProfileJson=` round-trip cleanly.
146. **`SimpleJson` Size Cap, Duplicate-Key Rejection & Parser Fuzz Resilience**: Verifies 64 KB size cap, exact & case-insensitive duplicate-key rejection, hostile escape/control-char/`NaN`/`Infinity` rejection, and `ParsePointList` fuzz clamping.
147. **Calibrated `FormatRpmText` Stall Floor & Locale-Independent `FanCurveProfile.ShortTag`**: Verifies stall labels follow calibrated `ApuMinSpinPct` (not hardcoded `<= 27`) and profile tags remain stable across localized profile names.
148. **Acoustic Slew-Rate Limiting (Smooth Ramp, Stall-Floor Jump & Emergency Tripwire Exemption)**: Verifies smooth ramp-up/ramp-down clamping, clean dead-zone skip from Zero-RPM, and instant `100%` bypass on `≥90 °C` tripwire.
149. **Sys Fan Measured DDR5 SPD5118 Thermal Coupling & Settings Persistence**: Verifies `SysIncludeDdrTemp` couples real measured DDR5 temps (skipping estimated DDR) and persists all Batch 3 settings cleanly.
150. **Minimized Safety Tray Notification Gating & Per-Category Anti-Spam Cooldown**: Verifies `ShouldEmitTraySafetyAlert` gates on visibility/enable/test flags and enforces per-category cooldowns.
151. **Headless AI/LLM Process Detection (`ollama.exe`, `lmstudio.exe` & User Rule Priority)**: Verifies `FindMatchingHeadlessProcess` matches headless local-LLM servers and prioritizes explicit user `WorkloadRule` overrides.
152. **Demo-Mode Resource Soak Gate**: Runs 60 iterations of `SoakTestRunner.RunDemoSoak` exercising telemetry, curves, Digital Foundry graphs, OSD updates, and tray icon rendering, asserting flat GDI/USER handles, threads, and managed heap.
153. **Per-Game OSD Presets (`WorkloadRule` 4-Field Serialization, Auto-Switch & Baseline Restore)**: Verifies 4-field `process|apu|sys|osdPreset` round-trip, 3-field backward compatibility, automatic OSD preset switch on game launch, and faithful baseline OSD restoration on exit.
154. **Shipped Community Translation Packs (`lang/*.json` Validation & External Load)**: Verifies all 6 shipped packs (`de`, `fr`, `es`, `zh`, `ja`, `ko`) pass `Loc.ValidateLanguageFiles` with 0 errors and load cleanly via `Loc.LoadCustomJson`.
155. **ACPI EC Port I/O 500 ms Poll Throttle & 3-Sample Median Tachometer Spike Filter**: Verifies `PortIo62`/`PortIo6C` reuses cached EC reads within 500 ms, invalidates immediately on writes, rejects single-sample bus-collision tach spikes (`1007 → 1667 → 1007`), tracks genuine ramps on the second elevated sample, and clears immediately on `0 RPM`.
156. **Device-Independent Stutter Elimination (Async NVMe/Radeon Polling & Idempotent Button Styling)**: Verifies burst calls to `SystemStorageMemorySensor.Sample()` and `RadeonSettingsSensor.Sample()` return non-blockingly and confirms `Win11VisualStyle.StylePillButton()` triggers zero spurious property mutations on repeated identical calls.
157. **Sys Fan Dedicated `max(RAM Stick 1/2, NVMe 1/2)` Thermal Tracking (Independent of CPU Load)**: Verifies `FanControllerService.ResolveSysThermalSource()` tracks the hottest measured reading across both DDR5 sticks and both NVMe drives independently of CPU load, ignores estimated DDR values, falls back to APU only if neither sensor is available, and applies distinct APU vs. Sys duties end-to-end.
158. **Native Task Scheduler 2.0 COM Autostart & CLI Preload Guard**: Validates in-process `Schedule.Service` COM interop (`PT0S` unlimited execution time, `HighestAvailable` / `LeastPrivilege`, `LogonTrigger`), split-token admin / active desktop user guards, safe deletion of non-existent tasks, and no-driver preload gating for `autostart-install`/`-uninstall`/`-status`.
159. **Fan Tuning 0-RPM & Idle Pre-Flight Load Advisory + Non-Blocking Dialog Geometry**: Verifies `EvaluateTuningLoadAdvisory` flags active 3D apps, elevated CPU/NVMe temps, wattage, and CPU/GPU/NPU load, confirms non-blocking cached status injection on `SetupAssistantDialog` and `FanCalibrationDialog`, and checks control bounds and 0-RPM safety banners.
160. **WatchdogHost IPC Failsafe Event & Worker Read-Only Latch Coordination**: Verifies `FanControllerService` observes `ExternalWatchdogFailsafeCheck()`, latches read-only without colliding on EC/fans after an external watchdog BIOS Auto restore, and clears cleanly on `ClearStaleWriteErrors()`.
161. **Strict K8 Allowlist, NVMe/DDR 30s TTL, ≥85°C Chassis Assist, Sustained Stall Hold & Stopwatch Slew**: Verifies hypothetical unverified K8 variants (`K8 Pro`, `K8 Plus`, `KTHIN K8S`) stay fail-closed in `unknown-safe`, confirms 30 s auxiliary sensor staleness fallback, verifies `≥ 85 °C` APU chassis assist (`APU - 15 °C`) on Fan 2, confirms sustained `100%` stall hold + `80%` paired-fan compensation across normal curve ticks until RPM recovers, and verifies `Stopwatch` elapsed slew timing.
162. **External Profile Trust Boundary, Frozen Capabilities, MMIO Allowlist & SemVer Prerelease Precedence**: Verifies external `profiles/*.json` profiles cannot self-assert `isReadOnly: false` or `isVerified: true` (always frozen `CommunityExternal` + read-only), confirms `FreezeCapabilities()` blocks post-freeze capability mutation, verifies `NativeInpOut.RegisterAllowedEcMmioWindow` rejects arbitrary physical addresses outside the application-owned EC MMIO allowlist (`0xFE0B0400`, ≤ `0x100`), confirms read-only profiles never register MMIO windows in `EnsureOpen()`, and validates full SemVer 2.0.0 §11 prerelease precedence (`rc.2 > rc.1`, `beta.10 > beta.2`, `1.7.0 > 1.7.0-rc.1`).
163. **Versioned Curve JSON Export/Import, Local Anti-Stall Floor Clamping & Community Library Validation**: Verifies `CurvePresetSerializer` round-trip (`schemaVersion: 1`), confirms non-zero imported points below the local calibrated anti-stall floor are safely clamped up while preserving `0%` zero-RPM points, enforces monotonic sorting and `🔒` stripping, rejects bad schemas/unknown keys/`<2` points fail-closed, and validates all shipped curves in `profiles/curves/`.
164. **Basic / Advanced Progressive-Disclosure Dashboard Mode, Non-Overlapping Bounds & Persistence**: Verifies `AppSettings.BasicDashboardMode` save/load round-trip, confirms Basic Mode collapses the telemetry card cleanly to 3 non-overlapping hero tiles (`CPU`, `APU FAN`, `SYS FAN`), hides advanced tabs/manual sliders while exposing `🎯 Calibrate Fans (3-Pass)` and keeping the wide Live Trend/Perf dock when maximized, verifies zero overlap on the updated custom curve + `⬇ Import` / `⬆ Export` toolbar, and confirms full restoration on switching back to Advanced Mode.
165. **Decoupled Modeless Calibration (Interactive Maximised Basic/Advanced Graphs, Live Streaming & Write Guard)**: Verifies `RunGuiFanCalibration()` launches a single-instance minimizable modeless dialog without blocking `MainForm`, keeps `_liveCanvas`, `_perfCanvas`, `_curveCanvas`, and `_wideRightPanel` enabled and interactive in both Basic + Maximised and Advanced + Maximised modes, streams live calibration telemetry into `_sessionStats` and canvases, locks only conflicting hardware-write controls/paths during active sweeps, and restores write access and fires chained apply callbacks on completion.
166. **Hardware Profile Qualification Write Boundary (K8 Plus/K11/EVO-X1/Generic RO), Burst Slew Clamp & Strict SemVer 2.0.0**: Verifies only physically verified models (`gmktec-k12`, `topc-ts12c`, `recoreqich-k8`) grant `AllowsActiveWriteControl == true` while unverified models (`gmktec-k8plus`, `gmktec-k11`, `gmktec-evox1`, `adreamer-ariesbox10`, `generic-it5570e`, `unknown-safe`, and legacy `gmktec-k8-k11`) stay fail-closed read-only and reject all `HardwareBackend` write calls; verifies sub-100 ms burst writes clamp to `100 ms` in `ComputeSlewElapsedMs`; and enforces strict 3-part SemVer 2.0.0 core + prerelease/build identifier validation in `UpdateChecker.TryParseSemVer`.
167. **Live AMD HKIDs FSR4/MLFG/MFG/RR/NRC Parser & Passive CapFrameX Vulkan/D3D FG Shared-Memory Reader**: Verifies hook-free parsing of `HKCU\Software\AMD\HKIDs` (`<hexPid>*<exeName>` and `*`-delimited payload including final fields without trailing `*`) for live per-game `FSR4`, `FSR4 FG`, `FSR4 MFG`, `FSR4 RR`, and `NRC` badges; validates passive read-only binary parsing of CapFrameX's Vulkan `CFG1` (with seqlock and 3 s heartbeat freshness) and D3D V2 `CHS1` shared-memory frame-generation channels (`DLSS FG` / `XeSS FG` / `FSR FG`); and verifies deduplicated badge merging.
168. **Gaming & Thermal Session Summary Reports (.txt/.json), Run History & Continuous CSV/JSONL Disk Logger**: Verifies automatic per-game `SessionRunEntry` Run History tracking across multi-game sessions, thermal throttle & ≥90°C tripwire event counting, `.txt` / `.json` Gaming & Thermal Session Summary export, buffer JSONL export, and continuous streaming `SessionTelemetryLogger` writes in both CSV and JSONL formats.
169. **OSD OLED Safe Preset & Pixel Shift, In-Overlay Run History Mini-Table & Full-Width Edge Strip Layout**: Verifies `OsdOverlayConfig.ApplyPresetOledSafe` / `ApplyPresetByName("OLED Safe")`, settings persistence round-trip (`OsdEdgeStrip`, `OsdOledSafeMode`, `OsdOledPixelShift`, `OsdShowRunHistory`), 12-step ±2 px orbital 60 s pixel-shift cadence + exact origin restoration on disable, full-width Edge Strip sizing, OLED low-luminance painting, edge-clamped Digital Foundry chart labels, and Run History mini-table rendering in both horizontal and vertical layouts.
170. **Zero-Dependency MQTT 3.1.1 Telemetry Publisher, Home Assistant Auto-Discovery & DPAPI Config Round-Trip**: Verifies Win32 DPAPI secret encryption (`dpapi:` prefix, plaintext exclusion, fail-closed rejection), `MqttConfig` topic/slug sanitization and config persistence round-trip, Home Assistant `sensor` + `binary_sensor` discovery generation (17 dual-fan / 15 single-fan including `telemetry_stale`), sensor validity / `apu_power_quality: "unavailable"` / `telemetry_stale` freshness JSON fields, opt-in `active_app` suppression, QoS 1 `PUBACK` verification & publish-ACL rejection in `TestConnection` without polluting production availability/discovery, live background `MqttTelemetryPublisher` full discovery purge on disable + graceful retained `offline`, plaintext-credentials-without-TLS dialog warning, and CLI driver-preload gating.
171. **PerMonitorV2 High-DPI Scaling (Manifest, Zero-Drift 96↔144↔192 DPI Dialogs, MainForm & Pixel-Unit OSD)**: Verifies `app.manifest` declares native `PerMonitorV2`, validates `DpiScaler` clamping/math, confirms zero-drift `96 → 144 (150%) → 192 (200%) → 96 DPI` transitions with zero clipping on dialogs (including multiline `TextBox` scaling & non-overlapping footer buttons in `ThemedInfoDialog`), verifies `MainForm` Advanced & Basic Mode dynamic scaling + `TelemetryTileControl` rendering at 150% DPI, and confirms `CapFrameXOverlayForm` scales smoothly at 150% DPI with `GraphicsUnit.Pixel` fonts.
172. **Session Logger Size/Daily Rotation, Retention Cap, Clear Logs & DPAPI Config ACL Hardening**: Verifies 10 MB / daily CSV segment rotation, 10-file retention pruning, `ClearLogDirectory` preserving the active log file, hardened NTFS ACLs (inheritance removed, no `Users` allow rule) on config files containing `MqttPasswordEnc=`, and fail-closed `UnauthorizedAccessException` refusal (with `.tmp` cleanup) when ACL hardening fails for protected credentials.
173. **Tier 2 Standard Super I/O 3-Fan Discovery, Safe Pairing Test & Independent Channel Control**: Verifies `IsSupportedStandardSuperIoChip()` accepts datasheet-standard IT86xx/IT87xx chips (`0x8613`, `0x8625`, `0x8728`) and rejects programmable ECs (`0x5570`, `0x5571`), confirms read-only discovery on an unlisted 3-fan IT8613E board exposes all 3 tachometers without orphaning Ch2, verifies `RunSafeSuperIoPairingTest()` captures & restores BIOS SmartGuardian registers and creates a frozen `VerifiedStandardSuperIo` profile with independent Ch1/Ch2/Ch3 writes (no Ch1+Ch2 mirroring), and verifies stored DMI+ChipID auto-unlock rejects mismatched motherboards.
174. **Tier 3 SHA-256 + DMI-Bound User Unlock for External Community Profiles (Tamper-Evident)**: Verifies 4-channel community JSON profiles (Minisforum N5 `F8NAA` style with PWM-only Fan 4) load strictly read-only, stay blocked without explicit consent, unlock as a new frozen `UserAuthorizedExternal` clone (leaving the original immutable) after `HardwareUnlockStore.AuthorizeExternalProfile()`, and automatically reject any 1-byte JSON edit (SHA-256 mismatch) or different motherboard DMI (`F8NAB`).
175. **Multi-Channel NAS Storage Thermal Coupling (SATA HDD + NVMe) & PWM-Only Stall-Guard Exemption**: Verifies `ResolveChannelThermalSource()` routes `StorageMax` to the hottest temperature across NVMe + SATA HDDs (`HddTemp = 48 °C > NvmeTemp = 41 °C`), confirms Fan 3 (`HasTachometer = true`) still trips genuine runtime stall detection, and confirms PWM-only Fan 4 (`HasTachometer = false`) at `0 RPM` never triggers false stall alarms.
176. **Multi-Fan NAS Calibration (PWM-Only Skip), Extra Fan Trend History, Per-Channel Curves & OSD Overlay**: Verifies 4-fan NAS calibration skips PWM-only Fan 4 (`SkippedNoTach = true`, conservative 30% floor) while sweeping Fan 3, confirms `TelemetrySessionStats` tracks extra fan RPM/duty histories, validates independent Fan 3 curve evaluation, and verifies `OsdOverlayConfig.ShowExtraFans` persistence and OSD row count deltas.
177. **Single-Channel Calibration Target, Storage Thermal Abort (NVMe ≥ 78°C / HDD ≥ 55°C) & Warm HDD Advisory**: Verifies single-fan calibration targeting (`targetFanId = 3`) sweeps only the target bay fan while keeping other fans cooling, confirms calibration aborts safely on hot NVMe (`≥ 78 °C`) or SATA HDD (`≥ 55 °C`) thresholds, and validates warm-HDD pre-flight tuning advisories.
178. **GMKtec K8 Plus `IT8613E` Read-Only Metadata & First-Launch Tier 2 Super I/O Quick-Pair Prompt Gating**: Verifies `gmktec-k8plus` reflects `ITE IT8613E` Super I/O (`UsesSuperIoControl = true`, `HasDualFans = true`) while staying fail-closed read-only pending live confirmation, and validates `MainForm.CanOfferQuickSuperIoPairingPrompt()` allows `IT8613`/`IT8728` in read-only mode while rejecting writable profiles, `BaseAddr == 0`, and `IT5570E` ECs.
179. **Extended ITE `IT8613E` Ch4–Ch5 PWM Control (`0x1E/7B`, `0x1F/A3`), BIOS Restore & Clean Pill Label**: Simulates an AOOSTAR WTR MAX 3-fan `IT8613E` layout (`Ch2/Ch3/Ch4`), verifying `IT8613E`'s chip-specific `IT87_REG_PWM_8665` control map (`Ch4 = 0x1E/0x7B`, `Ch5 = 0x1F/0xA3`, Ch6 disabled), Ch4 duty read & Bit-7-clear 8-bit duty writes without disturbing Ch2/Ch3, fail-closed refusal on unimplemented `0xFF/0xFF` Ch5, Ch5 write when present, faithful Ch4 BIOS SmartGuardian restoration on `0x1E`, and `LiveTelemetryCanvas.FormatShortFanPillLabel("REAR / BAY FAN", 3) == "Rear/Bay"`.
180. **Pairing Restore-Failure Refusal, `BaseAddr` Binding, Duplicate Channel Guard, Tier 3 Preview & PWM-Only Floor Clarity**: Verifies `RunSafeSuperIoPairingTest()` withholds authorization and reports honestly when BIOS restore cannot be verified, confirms `FindAuthorizedSuperIo()` binds `DmiFingerprint + ChipId + BaseAddr`, verifies Tier 2 `"User-Paired"` / `"Board Not Bench-Verified"` labels, rejects external profiles with duplicate Super I/O channels or EC PWM registers, and verifies `BuildPermissionSummary()` and PWM-only `"30% assumed"` / unverified-stall tooltip text.
181. **Chip-Specific ITE Super I/O Capability & Register Table (`IT8613E`/`IT8622E` 5-PWM, `IT8625E`/`IT8665E` 6-PWM `0x92`, `IT8620E` 6-PWM `0xAF`, `IT8728F` 5-Tach/3-PWM)**: Verifies `TryGetSuperIoChipSpec()`, `TryGetSuperIoPwmRegisters()`, and `TryGetSuperIoTachRegisters()` enforce exact upstream `it87.c` channel limits and register tables per chip ID, ensuring `IT8613E`/`IT8622E` cap at 5 PWM (`0x1E`/`0x1F`), `IT8625E`/`IT8665E` use Ch6 `0x92/0xAB` + tach `0x93/0x94`, `IT8620E`–`IT8696E` use `0x7F`/`0xA7`/`0xAF` + tach `0x4C/0x4D`, and `IT8728F` marks Ch4–Ch5 read-only telemetry (`Ch4(RO)`).
182. **Full Ch6 PWM Write, Read-Back, Tachometer & BIOS Restoration (`IT8625E` `0x92/93/94` & `IT8620E` `0xAF/4C/4D`)**: Exercises simulated Ch6 tachometer reading, duty decoding, Bit-7-clear manual writes, and BIOS SmartGuardian restoration across both `IT8625E` (`0x92/0xAB`, tach `0x93/0x94`) and `IT8620E` (`0xAF/0xAB`, tach `0x4C/0x4D`).
183. **Per-Channel Tier 2 Pairing Qualification, Watchdog Keep-Alive & Partial Writable Persistence**: Simulates an `IT8613E` 3-fan board (`Ch2/Ch3/Ch4`) where `Ch4` has unimplemented `0xFF/0xFF` PWM registers; verifies `RunSafeSuperIoPairingTest()` pulses the watchdog keep-alive callback, authorizes ONLY `Ch2` and `Ch3` while keeping `Ch4` read-only (`IsWritable == false`), persists `WritableChannels` cleanly in `hardware-unlocks.cfg`, and blocks `SetFan(3, 80)` fail-closed while allowing Fan 1 & Fan 2.
184. **Extended-Channel BIOS Manual-Mode Exact Restoration During Pairing & Safe Exit Fallback**: Verifies `IT8613E` Ch4 (`0x1E/0x7B`) booted in BIOS Manual Mode (`0x7B = 0x8C`) restores its exact untouched BIOS duty after Tier 2 pairing, and confirms exit fallback applies safe 35% duty to `0x7B` without ever touching unrelated register `0x7F`.
