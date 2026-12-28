# MiniFanControl — Physical Hardware Validation Matrix & Device Test Protocol

This specification establishes the physical hardware verification methodology, register mapping validation, and safety qualification matrix for all AMD Ryzen Mini PC hardware profiles supported by **MiniFanControl**.

---

## 🏛️ Supported Hardware Profiles Matrix

| Profile ID | Target Mini PC Models | Silicon / APU | Architecture & Controller | Fans | EC Registers | Super I/O Base & Polarity | Thermal Auto Failsafe | Validation Status |
|---|---|---|---|---|---|---|---|---|
| **`gmktec-k12`** | GMKtec NucBox K12 | AMD Ryzen 7 H 255 | Native ITE IT5570E EC (`0xFE0B0400` / ACPI `0x62/0x66`) | Dual | `0x31`–`0x38`, `0x70`, `0xA0`–`0xAB` (EC v2.02+) | Native EC (`SuperIoBase = 0`) | Native BIOS EC Auto (`0x00`) | **Hands-On Verified Writable (`BuiltInVerified`, BIOS 1.07 & 2.07 / EC v2.02)** |
| **`topc-ts12c`** *(alias: `ryzen-hx370-ec`)* | TOPC TS-12C | AMD Ryzen AI 9 HX 370 | Dual: ITE IT8613E Super I/O + IT5570E EC | Dual | `0x31`–`0x38`, `0x70` | Super I/O @ `0x0A30` (Inverted PWM `255 - (pct * 255) / 100`) | Safe Super I/O Fallback + EC Auto | **Hands-On Verified Writable (`BuiltInVerified`)** |
| **`recoreqich-k8`** | KTHIN K8 (`Recoreqich K8`) | AMD Ryzen AI 9 HX PRO 370 | Native ITE IT5570E EC (ACPI `0x62/0x66`, EC v1.09) | Dual | `0x31`–`0x38`, `0x70` | Native EC (`SuperIoBase = 0`) | Native BIOS EC Auto (`0x00`) | **Hands-On Verified Writable (`BuiltInVerified`, BIOS 1.09)** |
| **`gmktec-k8plus`** *(alias: `gmktec-k8-k11`)* | GMKtec NucBox K8 Plus | AMD Ryzen 7 8845HS | ITE IT8613E Super I/O (`0x2E`/`0x0A30`, Ch2 = APU, Ch3 = Sys; Issue #12) | Dual | Super I/O (`Ch2/Ch3`) | `0x0A30` — Writes Disabled (`IsReadOnly = true`; Tier 2 Safe Pairing available) | Non-Interference (Read-Only) | **Safe Read-Only (Super I/O Confirmed via Issue #12; Awaiting Pairing Confirmation)** |
| **`gmktec-k11`** | GMKtec NucBox K11 | AMD Ryzen 9 8945HS | ITE IT5570E EC (`0xFE0B0400`) | Dual | Read-Only (`0x31`–`0x38`, `0x70`) | Writes Disabled (`IsReadOnly = true`) | Non-Interference (Read-Only) | **Safe Read-Only (Awaiting Physical Unit Verification)** |
| **`gmktec-evox1`** | GMKtec EVO-X1 | AMD Ryzen AI 9 HX 370 | ITE IT8613E Super I/O + EC | Dual | Read-Only (`0x31`–`0x38`, `0x70`) | Writes Disabled (`IsReadOnly = true`) | Non-Interference (Read-Only) | **Safe Read-Only (Awaiting Physical Unit Verification)** |
| **`adreamer-ariesbox10`** | ADREAMER AriesBox 10 / PB07 | AMD Ryzen 7 7840HS | ITE IT5570E EC (`LPC 0x4E`; ACPI `0x32`–`0x38` unmapped on BIOS 104) | Single (1 Fan) | Read-Only (`0x70`) | Writes Disabled (`IsReadOnly = true`) | Non-Interference (Read-Only) | **Hands-On Tested — Safe Read-Only (I2EC Pending)** |
| **`generic-it5570e`** | Generic Ryzen Mini PC (DDR4 / DDR5) | AMD Ryzen 3000–AI 300 (Picasso/Renoir/Cezanne/Rembrandt/Phoenix/Hawk/Strix) | Standard AMI Aptio V EC (`0xFE0B0400`) + DDR4 JC42.4 / DDR5 SPD5118 | Auto | Read-Only (`0x31`–`0x38`, `0x70`) | Writes Disabled (`IsReadOnly = true`) | Non-Interference (Read-Only) | **Safe Read-Only (Awaiting Exact-Platform Verification)** |
| **`unknown-safe`** | Unrecognized / New Motherboards | Any x86 APU / CPU | Read-Only Safe Fail-Closed Default | — | Read-Only (`0x70`) | Writes Disabled (`IsReadOnly = true`) | Non-Interference (Read-Only) | **Enforced Fail-Closed** |

---

## 🔬 Physical Hardware Bench Verification Protocol

MiniFanControl enforces four mandatory bench tests before certifying hardware support for any Mini PC motherboard:

### 1. Register Read-Back & Inverted PWM Polarity Verification
- **IT8613E Super I/O PWM Inversion**: Unlike standard desktop boards where 0 = Off and 255 = 100%, AMD Zen 4/5 Mini PCs using IT8613E Super I/O (bench-verified on TOPC TS-12C; shared-platform profile for GMKtec EVO-X1) utilize **inverted PWM polarity** (configured by register `0x14 = 0xC7`):
  - **Inverted Duty Mapping**: `duty = (pct <= 0) ? 255 : 255 - ((pct * 255) / 100)`
    - `0% PWM` translates to hardware duty `255` (0xFF, motor stopped / zero-RPM quiet idle).
    - `100% PWM` translates to hardware duty `0` (0x00, full-throttle emergency cooling).
    - `25% PWM` translates to hardware duty `191` (~1000 RPM quiet cooling curve floor).
  - **APU Fan (PWM 2 @ 0x6B & PWM 1 @ 0x63)**: 8-bit extended duty register and 7-bit manual control register (`0x16`).
  - **System Fan (PWM 3 @ 0x73)**: 8-bit extended duty register and 7-bit manual control register (`0x17`).
- **Physical Tachometer Signal**: Fan tachometer outputs (16-bit big-endian registers `0x35..0x36` and `0x37..0x38`) are validated with an oscilloscope / optical tachometer to ensure reported RPMs align within ±2% of physical impeller rotation.

### 2. Emergency Thermal Safety Tripwire (Silicon Runaway Prevention)
- **Trip Condition**: When APU temperature reaches or exceeds 90°C (`EMERGENCY_TEMP_TRIP_C`), the safety guard instantly overrides manual sliders, software fan curves, and runtime failsafe latches on verified writable hardware to force 100% full-blast cooling (unknown and read-only profiles never receive unauthorized hardware writes).
- **Fail-Closed Retry Guarantee**: The controller verifies physical register read-back upon writing 100%. If the hardware write fails or is rejected, the UI **retains previous state** and independently retries 100% on every worker cycle until confirmed.
- **Hysteresis Recovery**: 100% cooling holds continuously until the silicon temperature drops below 75°C (`EMERGENCY_TEMP_RECOVER_C`).

### 3. Out-of-Process Watchdog Recovery Bench Test
- **Execution**: The GUI is terminated abruptly via ungraceful process kill (`taskkill /f /im MiniFanControl.exe`) while running at a forced custom fan speed.
- **Validation**:
  - The independent supervisor daemon (`minifan-helper.exe watchdog`) detects parent process termination within 250ms.
  - The daemon immediately invokes `RestoreAutoFailsafe()`.
  - On native EC profiles: restores `0x00` to registers `0x32`, `0x33`, `0x34` (confirmed via register read-back).
  - On Super I/O profiles: sets safe quiet fallback duty `166` (~35% PWM) to `0x63`, `0x6B`, and `0x73`, and restores native EC Auto.

### 4. Cross-Process Mutex Coexistence
- **Cooperating Tools**: **HWiNFO64**, **CapFrameX**, and **LibreHardwareMonitor**.
- **Shared Mutexes**:
  - `Global\Access_EC` (Embedded Controller register synchronization)
  - `Global\Access_ISABUS.HTP.Method` (Super I/O port I/O synchronization)
  - `Global\Access_PCI` (AMD SMN/SMU aperture 0xCF8/0xCFC synchronization)
  - `Global\Access_SMBUS.HTP.Method` (AMD FCH SMBus / DDR5 JEDEC SPD5118 hub synchronization)
- **Bench Test**: MiniFanControl runs continuously for 2 hours under high sampling rate (10 Hz / 100ms) with HWiNFO64 sensor polling active simultaneously. Zero mutex deadlocks, zero bus collision read corruptions, and 100% clean lock releases are required.

### 5. GMKtec NucBox K12 BIOS 2.07 / EC v2.02 Hardware Notes
- **DMI / SMBIOS Revision**: BIOS 2.07 (`K12 2.07`, AGESA `PhoenixPI-FP8-FP7 1.2.0.0e`) updated SMBIOS strings from `ProductName = NucBox_K12` / `BaseBoard = GMKtec` (BIOS 1.07) to `ProductName = K12` / `BaseBoard = NucBox K12`. Both layouts automatically match the `gmktec-k12` profile.
- **EC Firmware & Core Registers**: EC firmware (`0x00..0x01`) updated from `v1.07` (`01 07`) to `v2.02` (`02 02`). Core control and telemetry offsets (`0x31`–`0x38`, `0x70`) remain unchanged and verified via HVCI-compatible PawnIO ACPI EC (`0x62/0x66`).
- **BIOS Smart Fan Curve Table (`0xA0`–`0xAB`, Read-Only Telemetry)**: EC v2.02 mirrors two 6-byte BIOS Smart Fan parameter blocks into EC RAM — `0xA0..0xA5` (Fan 1 / APU) and `0xA6..0xAB` (Fan 2 / System) — formatted as `[Mode, OffTemp°C, StartTemp°C, FullTemp°C, StartPWM%, Slope]` (factory default: `00 28 32 64 1E 01` → Auto, 40°C / 50°C / 100°C, 30% start PWM, slope 1). MiniFanControl annotates this table in `dump` reports and excludes it from false-positive thermistor candidate scans.

### 6. Dual-Blower Sys Fan Thermal Coupling & Auxiliary Sensor Staleness Policy
- **Primary Source (`< 85 °C` APU)**: On dual-blower Ryzen Mini PCs where Fan 2 (Sys Fan) cools the underside SODIMM + M.2 compartment, `FanControllerService.ResolveSysThermalSource()` tracks `max(RAM Stick 1/2, NVMe 1/2)` independently of APU load so CPU-only bursts do not needlessly spin up the secondary blower.
- **High-APU Chassis Exhaust Assist (`≥ 85 °C` APU)**: When APU temperature reaches `≥ 85 °C` (`SafetyPolicy.SysApuChassisAssistThresholdC`), a secondary chassis-exhaust floor (`APU - 15 °C`, i.e., `70 °C+`) engages on Fan 2 to assist shared VRM/SoC exhaust before the mandatory `90 °C` 100% emergency tripwire.
- **30-Second Auxiliary Freshness TTL**: Cached NVMe SMART and DDR5 SPD5118 temperatures carry UTC sample timestamps (`NvmeSampledUtc`, `DdrSampledUtc`). If a drive controller or SMBus sensor stops refreshing for `> 30 s` (`SafetyPolicy.SysAuxSensorStaleTimeout`), the stale source is automatically excluded from Sys Fan control (falling back to the remaining fresh sensor or APU) and marked `[Stale]` in the UI tile.

### 7. Multi-Channel NAS Support (3–6 Fans) & 4-Tier Hardware Unlock Model
- **Generalized N-Channel Architecture (`Core/FanChannelDescriptor.cs`)**: Supports 1–6 logical fan channels with explicit roles (`Apu`, `System`, `Ssd`, `HddBay`, `Pcie`, `Aux`), per-channel thermal sources (`CpuGpu`, `RamAndNvme`, `NvmeMax`, `HddMax`, `StorageMax`, `ChassisAmbient`), and `HasTachometer = false` exemption for PWM-only headers (such as the Minisforum N5 PCIe fan header) so `0 RPM` never triggers false runtime stall escalation.
- **Multi-Drive Storage Telemetry (`Hardware/SystemStorageMemorySensor.cs`)**: Enumerates `PhysicalDrive0..11` (covering 10–11 bay NAS chassis such as AOOSTAR WTR MAX and Minisforum N5 Max) and queries native Windows `StorageDeviceTemperatureProperty` (`PropertyId = 14`) alongside NVMe SMART Log Page `0x02` so SATA HDD bay temperatures and multi-NVMe hotspots drive NAS exhaust channels safely.
- **Tier 2 — Standard Super I/O — User-Paired (`VerifiedStandardSuperIo`, *Board Not Bench-Verified*)**: Unlisted boards with datasheet-standard ITE IT86xx/IT87xx chips (programmable `0x55xx` ECs excluded) undergo strictly read-only discovery (`allowConfigWrites = false`) using a **chip-specific capability & register table** (`HardwareBackend.TryGetSuperIoChipSpec`, aligned with upstream Linux `it87.c`):
  - **5-Tach / 5-PWM (`IT87_REG_PWM_8665`) — `IT8613E`, `IT8622E`:** Control `{0x15, 0x16, 0x17, 0x1E, 0x1F}`, Duty `{0x63, 0x6B, 0x73, 0x7B, 0xA3}` (Ch6 disabled). Notable Tier 2 candidates awaiting live bench confirmation include:
    - **GMKtec** `IT8613E` (`0x0A30`) dual-fan models: **NucBox K8 Plus** (Issue #12 confirmed), **K6** (verified 4-wire PWM + Tach 40mm sys fan `AF4008H05FP`), **K8**, **M6 / M6 Ultra**, **M7 / M7 Pro** (`GMKtec 6850 V0.x`, verified 4-wire PWM + Tach 70mm top RAM/SSD fan `DF70105HM`), and **EVO-X1**.
    - **Beelink (AZW)** `IT8613E` Ryzen lineup (`0x2E` / `0x0A20`–`0x0A30`, primary blower commonly on `Ch2`/`fan2`/`pwm2` with active-high/direct PWM auto-detected via `Reg 0x14` Bit 7): **SER8** (`SER8-V13` / `SER8-P01-C`, 1-fan), **SER9 / SER9 Pro / SER9 Max** (`SER8-FP8_V10` / `SER9-FP8_V10`, 1-fan), **SER7** (dual-fan), **SER6 / SER6 Max / Pro** (dual-fan), and **GTR7 / GTR9 Pro** (dual-fan).
    - **Minisforum Ryzen MoDT Motherboards** (`IT8613E`): **BD770i / BD790i / BD790i SE / BD790i X3D / BD795i SE** (`DRFXI_MB_VB0` Mini-ITX, 4× 4-pin PWM: `CPU_FAN`, `SYS_FAN`, `SYS_FAN2`, `SSD_FAN`) and **BD795M** (`F1FXM_MB_V1.1` mATX, 5× 4-pin PWM directly verified on PCB: `CPU_FAN`, `AIO_PUMP`, `SYS_FAN1`, `SYS_FAN2`, `SYS_FAN3` — no `SSD_FAN`; compatible with the `v1.9.1` Header & AIO Pump Protection Wizard), plus older **HX90** (`SIO1` 64-pin QFP).
    - **Minisforum `AI X1` Mini PC Series** (strong `ITE` Super I/O Tier 2 candidates): **AI X1 Lite** (`X1 Lite-255`, `F8BSV` / `AH_FP.F8BSW001`), **AI X1 Pro-370** (`A01.FP.F8BAC008`), and **AI X1 Pro-470** (`FP_GPBAC001`) — dual-fan chassis (CPU + 4-pin SSD/RAM fan) running AMI Aptio `02.22.0058` with `Hardware Monitor` (`HM monitor configuration`) exposing live `CPU Fan Speed` + `System Fan Speed` and textbook ITE SmartGuardian controls (`Auto` / `Smart Manual` / `Fix PWM`, `Fan Off` / `Fan Start` / `TFull Speed`; awaiting live `dump` for exact chip ID & channels).
    - **Topton / CWWK / KingNovy Ryzen NAS Mini-ITX Boards** (`IT8613E`): **`N17`** / `NAS Board-AMD` (Ryzen 7 7840HS / 8845HS Mini-ITX NAS boards, confirmed via Linux `sensors-detect` + Proxmox `ite-it86-dkms`).
    - **Additional `IT8613E` Candidates Awaiting Live `dump` Confirmation:** **MINIX ER947-AI** (HX 470 — dual 4-pin fans + AMI Aptio `Advanced → Hardware Monitor` exposing both `CPU SmartFan` and `SFAN SmartFan` manual overrides) and **PELADN HA-4** (7840HS — community/4PDA `IT8613E` reports).
    - *(Notes on non-Super I/O EC platforms: **GMKtec EVO-X2** (`NucBox_EVO-X2`, PCB **`SU_AXB35-02_FP11_V21_20250311A`**, BIOS `EVO-X2 1.05`, `EC Firmware Version: 1.06`, visible `ITE` QFN controller on red PCB, **3× 4-pin PCB fan headers**: 2× 4-wire CPU blowers + 1× underside 4-pin axial SSD/RAM fan beside CMOS battery + physical `FAN-MODE` switch) / **BOSGAME M5** / **FEVM FA-EX9** / **Morefine H1** (`SU_AXB35_FB11`) / **PELADN YO1** Strix Halo `Sixunited AXB35` systems use an **`ITE IT5570E` EC** with the same `0x31` / `0x33`–`0x38` register family as `gmktec-k12` (shipped as read-only Tier 3 `sixunited-axb35-02`; Fan 3 EC register vs. `FAN-MODE` wiring and `EVO-X2 1.05` `BaseBoardProduct` pending live `dump`), and **BOSGAME M4 / M4 Neo** (`ARB19D-03`), **M1 / M2** (`ARB37`), **VTA-439** (`AKB52-02`), and **BOSGAME E5 / MagicNuc AS1** (`Sixunited ADB19D` blue DDR4 PCB) share the Sixunited `IT5570`/`IT5571` EC family (note: **BOSGAME E5 / E7 / P5** underside 5V SSD/RAM fans are **2-wire power-only — no PWM, no tach**, so only Fan 1 CPU blower is software-controllable on those SKUs); **Minisforum MS-A2** (`F1WSA_MB_V1.1`, dual 4-wire PWM+Tach blowers + 3rd unpopulated 4-pin header) labels BIOS `Hardware Monitor` explicitly as **`EC IO Hardware Monitor`** (`CPU`/`System`/`SSD Fan` + `Power Led PWM` + `FAN Mode` — Tier 2/3 candidate pending live `dump`); **Minisforum N5 / N5 Pro** and **UM790 Pro / Reatan Alloy 9 (`F7BSC`)** use **`ITE IT5570`/`IT5571` ECs** tracked for Tier 3 community JSON profiles; **CHUWI AuBox (8745HS)** uses an **`ITE IT5570` EC** at `0x33`/`0x35..0x36`/`0x70` but with **bit-7 offset duty encoding (`0x80 + pct`, `0xE5 = BIOS Auto`, NOT `0x00`)** — underscoring why unlisted `IT5570` boards remain strictly read-only until explicitly profiled; **Minisforum MS-A1** (`A5WSR_MB_V1.1`, 2× 4-wire CPU blowers + 1× **2-wire power-only** M.2 SSD heatsink fan) has a **firmware-locked EC** with no OS write path and stays Read-Only telemetry only.)*
  - **6-Tach / 6-PWM (`IT87_REG_PWM_8665` + `FAN_8665`) — `IT8625E`, `IT8665E`:** Control `{0x15, 0x16, 0x17, 0x1E, 0x1F, 0x92}`, Duty `{0x63, 0x6B, 0x73, 0x7B, 0xA3, 0xAB}`, Ch6 Tach `0x93/0x94`.
  - **6-Tach / 6-PWM (Conventional `IT87_REG_PWM`) — `IT8620E`, `IT8628E`, `IT8686E`, `IT8688E`, `IT8689E`, `IT8696E`:** Control `{0x15, 0x16, 0x17, 0x7F, 0xA7, 0xAF}`, Duty `{0x63, 0x6B, 0x73, 0x7B, 0xA3, 0xAB}`, Ch6 Tach `0x4C/0x4D`.
  - **5-Tach / 3-PWM — `IT8720F`, `IT8721F`, `IT8728F`:** PWM `Ch1–Ch3` (`0x15..0x17`), `Ch4–Ch5` strictly tachometer-only telemetry.
  - **3-Tach / 3-PWM — `IT8655E`, `IT8733E`, `IT8771E`, `IT8772E`:** `Ch1–Ch3` only.
  - **Per-Channel Safe Pairing Qualification (`RunSafeSuperIoPairingTest`)**: Pauses controller polling, pulses watchdog keep-alive, snapshots untouched BIOS registers across all chip-supported channels, **probes and restores every discovered PWM-capable channel independently** (exact BIOS SmartGuardian or manual duty restoration with 3-attempt retry), **withholds authorization if any touched channel fails restore**, and marks ONLY verified channels writable (keeping failed or tach-only headers read-only) bound to **`DMI + Chip ID + Base Address`**. Recognizing a standard ITE chip is distinct from full physical motherboard bench-verification.
- **Tier 3 — SHA-256 & DMI-Bound External Profile Authorization (`UserAuthorizedExternal`, *Not Bench-Verified*)**: External `profiles/*.json` and Differential Scanner profiles load strictly read-only and immutable (`CommunityExternal`/`UserCreated`), reject duplicate physical Super I/O channels or duplicate EC PWM control registers fail-closed, and display an inspectable hardware permissions summary before local consent writes a tamper-evident `(ProfileId + SHA-256 + Local DMI)` record to `hardware-unlocks.cfg`. Any file modification or board mismatch automatically revokes write access back to Safe Read-Only.

### 8. Desktop AMD AM4 / AM5 Super I/O Support (Nuvoton `NCT6687D-R`, `NCT6687D`, `NCT6798D`–`NCT6701D` & Gigabyte ITE `IT8686E`–`IT8696E`)
- **Nuvoton eSIO (`NCT6687D-R` & `NCT6687D`/`6686D`/`6683D` — MSI 600/700/800-Series):**
  - Enters Super I/O config via Nuvoton `0x87, 0x87` unlock (`0x2E` / `0x4E`, LDN `0x0B`), verifies whitelisted eSIO Page/Index/Data ports (`base + 0x04/0x05/0x06`), and enforces the `0xFF` page-release handshake before and after every register access under `Global\Access_ISABUS.HTP.Method`.
  - **`NCT6687D-R` (MSI AM5 800-series, live-tested on MAG X870E TOMAHAWK WIFI + Ryzen 7 9800X3D):** Supports 11 headers (`CPU FAN`, `PUMP FAN`, `CHIPSET FAN`, `EZ-CONN`, `SYS FAN 1`–`7`), implements the BIOS fan-configuration engine handshake (`0xCF8` status / `0xA01` `CFG_REQ`/`CFG_DONE`) with register read-back verification inside the unlocked `CFG_PHASE`, and enforces **automatic read-only protection + write choke-point guard on Ch2 (`PUMP FAN`)** so AIO pumps are never stopped or slowed during pairing, calibration, or runtime control.
  - **Extended Board Telemetry:** Reads real `CPU` (`0x100`), `System/Ambient` (`0x102`), `MOS VRM` (`0x104`), `PCH/Chipset` (`0x106`), `CPU Socket` (`0x108`), and 12-bit ATX/CPU voltage rails (`+12V`, `+5V`, `+3.3V`, `Vcore`, `VSOC` at `0x120..0x132`, fail-closed to `0.0` outside physical plausibility ranges).
- **Nuvoton Banked `0x4E` (`NCT6798D`, `NCT6799D`, `NCT6701D`, `NCT6797D`, `NCT6796D(-R)`, `NCT6795D`, `NCT6791D`–`6793D`, `NCT6779D` — ASUS / ASRock / Gigabyte / MSI AM4):**
  - Verifies Vendor ID `0x5CA3` at `0x804F/0x004F` (non-floating HWM check on `NCT6701D`), decodes 13-bit fan counters (`1.35e6 / count`) across up to 7 headers, and snapshots/restores exact BIOS SmartFan IV control mode registers (`0x102..0xB02`) and duty outputs.
- **SMBIOS Motherboard Catalog, Interactive Header & AIO Pump Protection Wizard (`v1.9.1`):**
  - `MotherboardSuperIoCatalog` resolves SMBIOS motherboard vendor & family metadata across **AMD AM4 (B450/X470/B550/X570)** and **AM5 (B650/X670/B850/X870)** desktop boards — MSI (`NCT6687D/-R` + AM4 B450/X470 `NCT6795D`/`NCT6797D`), ASUS (`NCT679x` + ROG Crosshair `AIO_PUMP / W_PUMP+`), ASRock (`NCT679x` `CPU_FAN2/WP`), and Gigabyte (Nuvoton + desktop **ITE `IT8686E`/`IT8688E`/`IT8689E`/`IT8696E`** boards with `CPU_FAN`/`SYS_FAN1..4`/`SYS_FAN3_PUMP` and desktop `CPU`/`CPU+GPU` targets, while preserving Mini PC/NAS ITE defaults unchanged).
  - `SuperIoHeaderWizardDialog` runs before Tier 2 PWM probing (and is re-openable anytime under `Tools & Drivers`), auto-flags high-RPM pump candidates (`≥ 2400 RPM`), lets users explicitly mark **any** header as a read-only AIO pump persisted in 8-field `HardwareUnlockStore` (`ProtectedPumpChannels`) and enforced fail-closed at both Nuvoton (`WriteNuvotonChannelDuty`, `RestoreNuvotonChannelFromBiosSnapshot`) and ITE (`WriteSuperIoChannelDuty`) write choke points, confirms per-fan thermal targets, and hands newly paired uncalibrated systems directly into the 2-Step Setup Assistant.
- **Desktop 4-Pin PWM Calibration & Per-Fan Tab Isolation:**
  - Sweeps down to `5%`, `8%`, and `10%` PWM with a unified `5%` calibrated floor minimum (`MIN_CALIBRATED_FLOOR_PCT = 5`, honored across curve evaluation, manual duty clamping, acoustic constraints, slew-rate limiting, and JSON curve import), uses an `11s / 4.0s`-flat Nuvoton plateau window plus dynamic pre-spin baseline refinement (`UpdatePreSpinBaseline`) for quantized 257-RPM tachometers and heavy 120–140 mm rotors, uses desktop-aware idle power thresholds (`≥90 W` or `30%` TGP on discrete-GPU desktops vs. `25 W` on Mini PCs), and persists independent per-fan assignments (`Fan3Mode`–`Fan6Mode`), thermal targets (`Fan1ThermalSource`–`Fan6ThermalSource`), and curves (`CustomProfileJson` `fan3`–`fan6`).

---

## 🌐 Mini PC & MoDT Brand Controller Landscape (16 Brands — Living Reference)

High-level hardware architecture map compiled from motherboard teardowns, AMI BIOS Hardware Monitor inspections, HWiNFO64 DMI captures, and `sensors-detect`/`it87` probe cross-checks *(awaiting live bench confirmation unless marked Tier 1 Verified)*:

| # | Brand | Dominant Controller Architecture | MiniFanControl `v1.9.2+` Readiness |
| :---: | :--- | :--- | :--- |
| 1 | **Beelink (AZW)** | Almost all modern Ryzen models = **`ITE IT8613E` Super I/O** (`SER6`–`SER9`, `SER9 Pro`/`Max`, `GTR7`, `GTR9 Pro`; primary `Ch2`/`fan2`/`pwm2`, active-high `Reg 0x14` Bit 7) | 🟢 **Tier 2 Ready** *(live RPM + 1-click Safe Pairing; awaiting bench confirmation)* |
| 2 | **Minisforum** | **MoDT boards** (`BD770i`/`BD790i`/`BD795i SE`, `BD795M` `F1FXM_MB_V1.1` w/ `AIO_PUMP`) = **`ITE IT8613E` Super I/O**; **`AI X1` series** (`X1 Lite` `F8BSV`/`FP.F8BSW001`, `X1 Pro-370` `FP.F8BAC008`, `X1 Pro-470` `FP_GPBAC001`) = dual-fan AMI `Hardware Monitor` ITE SmartGuardian (`Fix PWM`/`Fan Off`/`Fan Start`/`TFull Speed`); **`MS-A2`** (`F1WSA_MB_V1.1`, dual 4-wire blowers) = **`EC IO Hardware Monitor`** (`Power Led PWM` + 3 tach); **UM790 Pro (`F7BSC`)** & **NAS** (`N5`/`N5 Pro`) = **`ITE IT5570`/`IT5571` EC**; **`MS-A1`** (`A5WSR_MB_V1.1`, 2× 4-wire CPU + 1× 2-wire SSD fan) = **Firmware-Locked EC** | 🟢 **MoDT & `AI X1` = Tier 2 Ready/Candidates** • 🟡 **`MS-A2`/UM/N5 = Tier 2/3 EC** • 🔴 **`MS-A1` = Read-Only Only** |
| 3 | **GMKtec** | Split: **`ITE IT8613E` Super I/O** (`K6` 4-wire `AF4008H05FP`, `K8`, `K8 Plus`, `M6`, `M7`/`M7 Pro` `GMKtec 6850 V0.x` 4-wire `DF70105HM`, `EVO-X1`) + **Sixunited `ITE IT5570E` EC** (`K12`, `K11`, `EVO-X2` `NucBox_EVO-X2` / `SU_AXB35-02_FP11_V21` / BIOS `1.05` / `EC 1.06` — **3× 4-pin fans** + visible `ITE` QFN) | 🟢 **`K12` Tier 1 Verified** + **Tier 2 on `IT8613E` models** • 🟡 **`EVO-X2` Tier 3 (`AXB35`, Fan 3 pending `dump`)** |
| 4 | **BOSGAME** | Modern Ryzen M-series (`M1`/`M2` `ARB37`, `M4`/`M4 Neo` `ARB19D-03`, `M5` `AXB35-02`, `VTA-439` `AKB52-02`) + **`E5`** (`5300U`, `Sixunited ADB19D`) = **Sixunited `ITE IT5570`/`IT5571` EC** *(Note: **`E5` / `E7` / `P5`** underside SSD/RAM fans are **2-wire power-only — no PWM/tach**; CPU fan only)* | 🟡 **Tier 3 Shipped (Read-Only)** *(4 Sixunited JSON profiles ready for local unlock)* |
| 5 | **ACEMAGIC / ACEMAGICIAN** *(CYX / Kamrui / NiPoGi)* | Mostly **Shenzhen CYX** (`M1A Pro+` / `F9A` `P10_F11_JEC`, `Retro X3` `HPTP3_F8_IEC`, `AMR5` `_EC_`, **`W1`** `H 255` sharing FIREBAT R3/F1 OEM chassis) & **HC Technology** (`AM18` `HCAR6000-MI2`) proprietary **`ITE IT5570`/`IT5571` ECs** *(often blank baseboard DMI)*; select CYX boards use **`ITE IT8613E`** (`0x0A30`) | 🟡 **Tier 2 if `IT8613E` detected; Tier 4 Safe Read-Only on CYX / HC EC boards** *(EC Diff Scanner & Tier 3 JSON candidates)* |
| 6 | **GEEKOM** | **A-series** (`A5`/`A6` `NUC_R8022`/`A7`/`A8`/`A8 Max` `EC PN01_0.21`/`A9 Max` `EC 1.03`) = **proprietary Embedded Controller (EC)** with no standard Super I/O; **AS 5 / AS 6** = **ASUS PN52 / PN53 OEM** (ASUS EC) | 🟡 **Tier 4 Safe Read-Only by default** *(EC Diff Scanner & Tier 3 JSON candidates; BIOS lacks custom curves)* |
| 7 | **FIREBAT** *(shared ODM w/ AOOSTAR GOD7, SZBox, GenMachine)* | **`MN56` / `A8`** (`HCAR6000` / `FP7R2 DDR5`) = **`ITE IT5570`/`IT5571` EC**; **`R3`** (`G3C` / `P3F6227430`, single CPU fan + populated 4-pin `FAN2`), **`F1`** (`7640HS` soldered 24GB LPDDR5) & **`AM02`** (`H 255`) = mixed **`IT5570`/`IT5571` EC** or **`IT8613E`** depending on ODM batch | 🟡 **Tier 2 if `IT8613E` detected; Tier 4 Safe Read-Only on `HCAR6000` / `IT5570` EC boards** *(EC Diff Scanner & Tier 3 JSON candidates)* |
| 8 | **TOPC** | **`TS-12C`** (HX 370) = dual **`ITE IT8613E` Super I/O** (`0x0A30`, inverted PWM `0x14=0xC7`) + **`ITE IT5570E` EC**; `TA1`/`OA1`/`TXA1`/`TXA2` unverified *(likely `IT8613E`+`IT5570E` or `AXB35`)* | 🟢 **`TS-12C` Tier 1 Verified** • 🟡 **Other SKUs Tier 2/4 pending live `dump`** |
| 9 | **TOPTON** *(shared ODM w/ CWWK / KingNovy / SZBOX)* | **Ryzen NAS Mini-ITX boards** (`N17` 7840HS/8845HS) = **`ITE IT8613E` Super I/O**; compact white-label Ryzen Mini PCs = mixed **`IT8613E`** or **`IT5570`/`IT5571` EC** | 🟢 **NAS ITX (`N17`) = Tier 2 Ready** *(advisory NAS catalog)* • 🟡 **Compact Mini PCs = Tier 2/4 mixed** |
| 10 | **PELADN** | **Split ODMs:** **`YO1`** (Strix Halo) = **Sixunited `AXB35-02` (`IT5570E` EC)**; **`HA-4`** (7840HS) = community-reported **`IT8613E`**; **`HO5`** (`HX 370`, `JGZ001278` single fan, soldered LPDDR5X-7500), **`WO4`** (`7640HS` DDR5 no bay fan, unpopulated 4-pin header / `5600H` AMD CBS SMU option) & **`WO7`** (6600H) = Shenzhen ODM EC | 🟡 **`YO1` Tier 3 (`AXB35`)** • 🟢 **`HA-4` Tier 2 candidate** • 🟡 **`HO5`/`WO7`/`WO4` Tier 4 Safe Read-Only** |
| 11 | **MOREFINE** | **`H1`** (Strix Halo) = **Sixunited `AXB35` (`SU_AXB35_FB11`, `IT5570E-128` EC)**; **`M600`** (`YYS/M600_P02` / `YYSM600_P03`) & **`S500+`** = custom PCB **`ITE IT55xx` EC** | 🟡 **`H1` Tier 3 (`AXB35`)** • 🟡 **`M600`/`S500+` Tier 4 Safe Read-Only** |
| 12 | **CHUWI** | **`AuBox` (8745HS)** = single-fan **`ITE IT5570` EC** (`0x33`/`0x35..0x36`/`0x70`, **⚠️ bit-7 offset `0x80+pct`, `0xE5 = Auto`**, read-only BIOS); **`UBox` (6600H)** & **`RZBOX`** = proprietary **`IT55xx` EC** (no BIOS fan control) | 🟡 **Tier 4 Safe Read-Only** *(AuBox requires dedicated `0x80+pct` / `0xE5` Auto encoding — never write `0x00` Auto)* |
| 13 | **REATAN** | **`Alloy 9`** (7940HS) = **MeiGao `F7BSC`** motherboard (**Minisforum UM790 Pro** OEM clone) with dual-fan **`ITE IT5570`/`IT5571` EC** (ACPI `0x62/0x66` + XRAM curves) | 🟡 **Tier 4 Safe Read-Only** *(shared `F7BSC` / UM790 Pro Tier 3 EC candidate)* |
| 14 | **VZMORE** | **`AX9 Max`** (HX 470) = **rebranded GEEKOM `AX9 Max` / `A9 Max` core motherboard** + custom single-fan vapor chamber ("V-Cooling"), **proprietary EC** (BIOS `Silent/Normal/Performance` TDP presets only) | 🟡 **Tier 4 Safe Read-Only** *(shares GEEKOM EC architecture)* |
| 15 | **MINIX** | **`ER947-AI`** (HX 470) = dual 4-pin fans + AMI Aptio `Hardware Monitor` exposing **`CPU SmartFan` & `SFAN SmartFan`** *(strong `IT8613E` Super I/O clue)*; **`NGC NR660`** (6600H) = dual 4-pin fans, locked BIOS; **`Elite ER936-AI`** (365) = custom ODM board | 🟢 **`ER947-AI` Tier 2 candidate** *(pending `dump`)* • 🟡 **`NR660`/`ER936-AI` Tier 4 Safe Read-Only** |
| 16 | **MagicNuc** | **`AS1`** (`3501U`, `A.F.M` OEM line) = **Sixunited `ADB19D`** blue DDR4 PCB *(exact sibling of BOSGAME E5 / `ARB19D-03`, unpopulated 4-pin `FAN2`, AMI `2.20.1274` with no Hardware Monitor)* | 🟡 **Tier 4 Safe Read-Only** *(shares Sixunited `ADB19D`/`ARB19D` EC family)* |

---

## 🛠️ Automated Hardware Matrix Verification

You can execute the hardware validation matrix directly from the command line:

```powershell
# Run the complete 9-profile hardware validation matrix
.\minifan-helper.exe hw-matrix

# Export supported hardware profiles & probed Super I/O ID prefixes (JSON or table)
.\minifan-helper.exe export-profiles --json

# Execute the 226-point automated hardware safety & regression test suite
.\minifan-helper.exe test

# Dump hardware registers & diagnostic report for new Mini PC qualification
.\minifan-helper.exe dump
```
