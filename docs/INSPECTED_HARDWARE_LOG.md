# MiniFanControl — Inspected Mini PC & MoDT Hardware Log

**Deduplication registry of every Mini PC, MoDT board, and Ryzen NAS system already inspected** via hands-on bench testing, GitHub `minifan-helper.exe dump` submissions, bare-board teardown analysis, AMI BIOS inspection, or community `sensors-detect` / repair-DB cross-checks.

> **How to use this log:**
> 1. **Check here first** before inspecting a YouTube teardown or hardware report so we don't redo already-covered models.
> 2. **Append or update a row** whenever a new teardown (include YouTube video ID if applicable), `dump`, or bench test completes — keeping [HARDWARE_VALIDATION.md](../HARDWARE_VALIDATION.md) in sync.
> 3. **Evidence discipline:** Record only directly observed PCB silkscreens, fan wire counts, IC markings, BIOS menus, and live `dump` values. Never fabricate blurry part numbers or unverified EC register maps.

---

## Status Legend
- **🟢 Tier 1 Verified:** Hands-on physical bench tested & writable out of the box.
- **🟢 Tier 2 Ready / Candidate:** Standard `ITE IT8613E` (or `IT86xx`/`NCT6xxx`) Super I/O — live RPM + 1-click Safe Pairing available.
- **🟡 Tier 3 Shipped:** Community external JSON profile in `profiles/` (ships read-only; local SHA-256 + DMI unlock).
- **🟡 Tier 4 Read-Only:** Proprietary / unmapped EC — safe telemetry only until live `dump` + Idle→Load EC Diff Scan confirms writable registers.
- **🔴 Firmware-Locked:** Confirmed no OS write path — read-only telemetry only.

---

## Master Inspected Hardware Registry (Alphabetical by Brand)

| Brand | Model / SKU | APU / Platform | PCB Silkscreen / DMI / BIOS | Fan Layout (Wires / Headers) | EC / Super I/O Observed | Inspection Evidence | Status | Still Needed |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **ACEMAGIC / ACEMAGICIAN** | `M1A Pro+` / `F9A` | Ryzen Mobile | `P10_F11_JEC` *(CYX; often blank DMI)* | Blower | `ITE IT5570`/`IT5571` EC *(CYX)* | Teardown / Community | 🟡 Tier 4 Read-Only | Live `dump` + EC Diff |
| **ACEMAGIC / ACEMAGICIAN** | `Retro X3` | Ryzen Mobile | `HPTP3_F8_IEC` *(CYX)* | Blower | `ITE IT5570`/`IT5571` EC *(CYX)* | Teardown / Community | 🟡 Tier 4 Read-Only | Live `dump` + EC Diff |
| **ACEMAGIC / ACEMAGICIAN** | `AMR5` | Ryzen 5000U | `_EC_` *(CYX)* | Single blower + mode dial | `ITE IT5570`/`IT5571` EC *(CYX)* | Teardown / Community | 🟡 Tier 4 Read-Only | Live `dump` + EC Diff |
| **ACEMAGIC / ACEMAGICIAN** | `W1` | Ryzen 7 H 255 | Shared FIREBAT `R3`/`F1` OEM chassis | Dual-fan | `IT5570`/`IT5571` EC or `IT8613E` *(batch-dependent)* | Teardown | 🟡 Tier 2 / Tier 4 | Live `dump` |
| **ACEMAGIC / ACEMAGICIAN** | `AM18` | Ryzen 7 7840HS / 8845HS | `HCAR6000-MI2` *(HC Technology)* | Dual-fan | `ITE IT5570`/`IT5571` EC | Teardown / Community | 🟡 Tier 4 Read-Only | Live `dump` + EC Diff |
| **ADREAMER** | `AriesBox 10` (`PB07`) | Ryzen 7 7840HS | `AriesBox 10` • BIOS `104` | Single fan | `ITE IT5570E` EC (`LPC 0x4E`; `0x32`–`0x38` unmapped, `0x70` temp active) | Hands-on / Issue #9 | 🟡 Tier 4 Read-Only | I2EC `0x4E` Idle→Load diff |
| **Beelink (AZW)** | `SER6` / `SER6 Max` / `SER6 Pro` | Ryzen 6000 / 7735HS | AZW / Beelink `SER6` | Dual-fan | `ITE IT8613E` Super I/O (`0x2E`/`0x0A20`–`0x0A30`) | `sensors-detect` / `it87` / Community | 🟢 Tier 2 Ready | Live pairing bench confirm |
| **Beelink (AZW)** | `SER7` | Ryzen 7 7840HS | AZW / Beelink `SER7` | Dual-fan | `ITE IT8613E` Super I/O (`0x2E`/`0x0A20`–`0x0A30`) | `sensors-detect` / `it87` / Community | 🟢 Tier 2 Ready | Live pairing bench confirm |
| **Beelink (AZW)** | `SER8` | Ryzen 7 8745HS / 8845HS | `SER8-V13` / `SER8-P01-C` | Single blower (`Ch2`/`pwm2`, active-high `0x14` Bit 7) | `ITE IT8613E` Super I/O (`0x2E`/`0x0A20`–`0x0A30`) | `sensors-detect` / `it87` / Community | 🟢 Tier 2 Ready | Live pairing bench confirm |
| **Beelink (AZW)** | `SER9` / `SER9 Pro` / `SER9 Max` | Ryzen AI 9 HX 370 / 365 | `SER8-FP8_V10` / `SER9-FP8_V10` | Single blower (`Ch2`/`pwm2`) | `ITE IT8613E` Super I/O (`0x2E`/`0x0A20`–`0x0A30`) | `sensors-detect` / `it87` / Community | 🟢 Tier 2 Ready | Live pairing bench confirm |
| **Beelink (AZW)** | `GTR7` / `GTR9 Pro` | Ryzen 7840HS / Strix Halo | AZW / Beelink `GTR` | Dual-fan | `ITE IT8613E` Super I/O | `sensors-detect` / Community | 🟢 Tier 2 Ready | Live pairing bench confirm |
| **BOSGAME** | `M1` / `M2` | Ryzen 7940HS / 8845HS | Sixunited `ARB37` | Dual-fan | Sixunited `ITE IT5570` EC (`0x31`–`0x38`, `0x70`) | Teardown / Profile | 🟡 Tier 3 Shipped (`sixunited-arb37`) | Live user unlock confirm |
| **BOSGAME** | `M4` / `M4 Neo` | Ryzen 7040 / 8040 | Sixunited `ARB19D-03` | Dual-fan | Sixunited `ITE IT5570` EC (`0x31`–`0x38`, `0x70`) | Teardown / Profile | 🟡 Tier 3 Shipped (`sixunited-arb19d-03`) | Live user unlock confirm |
| **BOSGAME** | `M5` | Ryzen AI Max+ 395 (Strix Halo) | Sixunited `AXB35-02` | Dual CPU blowers + aux | Sixunited `ITE IT5570E` EC (`0x31`–`0x38`, `0x70`) | Teardown / Profile | 🟡 Tier 3 Shipped (`sixunited-axb35-02`) | Live `dump` / unlock confirm |
| **BOSGAME** | `VTA-439` | Ryzen AI 300 | Sixunited `AKB52-02` | Dual-fan | Sixunited `ITE IT5571` EC (`0x31`–`0x38`, `0x70`) | Teardown / Profile | 🟡 Tier 3 Shipped (`sixunited-akb52-02`) | Live user unlock confirm |
| **BOSGAME** | `E5` / `E7` / `P5` | Ryzen 5300U / 5000–6000 | `E5` = Sixunited `ADB19D` (blue DDR4 PCB) | 4-pin CPU blower + **2-wire power-only** underside SSD/RAM fan *(no PWM/tach)* | Sixunited `ITE IT5570`/`IT5571` EC | Teardown | 🟡 Tier 4 Read-Only | Live `dump` *(CPU fan only)* |
| **Chatreey** | `AN2P` | Ryzen 5 5625U / 5600H / 5700U | **`GenMachine D1-V21`** • `"Default string"` DMI • AMI `2.22.1284` / `5.19` (no HW Monitor) | Single 4-wire PWM+Tach blower (`5V 0.5A`) beside EC | **`ENE KB9028Q C`** (128-pin LQFP 8051 EC; **no Super I/O**; PawnIO `0x62/0x66` live, 5 non-zero idle bytes) | Full bare-board teardown (`mEHw_yVFSZ0`) + Issue #14 `dump` | 🟡 Tier 4 Read-Only | Issue #14 Idle→Load EC Diff + DSDT `EC0` |
| **Chatreey** | `AN3` / `AN3P` | Ryzen 7 7735HS / 7840HS | T-Bao / AOOSTAR (`GOD78`/`MN78`) ODM • DDR5 | Blower | `ITE IT5570`/`IT5571` EC *(4PDA / community)* | Community / 4PDA | 🟡 Tier 4 Read-Only | Live `dump` + EC Diff |
| **Chatreey** | `AM08` / `AM08 Pro` | Ryzen 9 6900HX / 7735HS | CYX / Acemagic `AM08 Pro` OEM • power dial | Dual-fan vertical tower | `ITE IT55xx` EC *(CYX)* | Community / Teardown | 🟡 Tier 4 Read-Only | Live `dump` + EC Diff |
| **CHUWI** | `AuBox` | Ryzen 7 8745HS | Single-fan • Read-only BIOS | Single fan | `ITE IT5570` EC (`0x33`/`0x35..36`/`0x70`, **⚠️ `0x80+pct` duty, `0xE5=Auto`, NOT `0x00`**) | Community / EC analysis | 🟡 Tier 4 Read-Only | Dedicated `0x80+pct` / `0xE5` encoding support |
| **CHUWI** | `UBox` / `RZBOX` | Ryzen 6600H / 4900H–5800H | Proprietary ODM • No BIOS fan control | Single fan | Proprietary `ITE IT55xx` EC | Teardown / Community | 🟡 Tier 4 Read-Only | Live `dump` + EC Diff |
| **FEVM** | `FA-EX9` | Ryzen AI Max+ 395 (Strix Halo) | Sixunited `AXB35-02` | Dual CPU blowers | Sixunited `ITE IT5570E` EC (`0x31`–`0x38`, `0x70`) | Teardown / Profile | 🟡 Tier 3 Shipped (`sixunited-axb35-02`) | Live `dump` / unlock confirm |
| **FIREBAT** | `MN56` / `A8` | Ryzen 5600H / 8845HS | `HCAR6000` / `FP7R2 DDR5` | Blower | `ITE IT5570`/`IT5571` EC | Teardown / Community | 🟡 Tier 4 Read-Only | Live `dump` + EC Diff |
| **FIREBAT** | `R3` | Ryzen Mobile | `G3C` / `P3F6227430` | Single CPU fan + populated 4-pin `FAN2` | `IT5570`/`IT5571` EC or `IT8613E` *(batch-dependent)* | Teardown | 🟡 Tier 2 / Tier 4 | Live `dump` |
| **FIREBAT** | `F1` / `AM02` | Ryzen 7640HS (soldered 24GB LPDDR5) / H 255 | Shared ACEMAGIC `W1` ODM | Blower | `IT5570`/`IT5571` EC or `IT8613E` *(batch-dependent)* | Teardown | 🟡 Tier 2 / Tier 4 | Live `dump` |
| **GEEKOM** | `A5` / `A6` / `A7` / `A8` / `A8 Max` / `A9 Max` | Ryzen 5825U – HX 370 | `A6`=`NUC_R8022`; `A8 Max`=`EC PN01_0.21`; `A9 Max`=`EC 1.03` | Single / dual blower | Proprietary EC *(no standard Super I/O; no BIOS custom curves)* | Teardown / BIOS | 🟡 Tier 4 Read-Only | Live `dump` + EC Diff |
| **GEEKOM** | `AS 5` / `AS 6` | Ryzen 5900HX / 6800H–7735HS | ASUS `PN52` / `PN53` OEM | Single blower | ASUS EC | Teardown | 🟡 Tier 4 Read-Only | Live `dump` + EC Diff |
| **GenMachine** | `Ren 4000` / `Ren 5000` / `Ren 6000` | Ryzen 4000U / 5625U / 5600H / 5700U / 6800H | **`D1-V21`** & **`DY-6D01`** (`V21`/`V22`) • `"Default string"` DMI • `Tools - Ren` = EC eFlash patcher | Single 4-wire PWM+Tach blower | **`ENE KB9028Q C`** (128-pin LQFP 8051 EC; **no Super I/O**) | Full bare-board teardown (`mEHw_yVFSZ0`) + Issue #14 + `remont-aud.net` | 🟡 Tier 4 Read-Only | Issue #14 Idle→Load EC Diff + DSDT `EC0` |
| **GenMachine** | `Yi 7000` / `YiLP7840HS` | Ryzen 7 7840HS / ES | **`DY-7D01-LP Ver01`** (soldered LPDDR5, Winbond `25Q256JWEQ`) | Single blower | Autonomous EC *(overrides BIOS curves > ~65 °C; exact chip ID pending)* | Community / `vlab.su` | 🟡 Tier 4 Read-Only | Bare-board EC photo or live `dump` |
| **GMKtec** | `NucBox K12` | Ryzen 7 H 255 | BIOS `1.07` (`NucBox_K12`) & `2.07` (`K12` / `NucBox K12`), EC `v1.07`/`v2.02` | Dual 4-wire PWM+Tach blowers | Native `ITE IT5570E` EC (`0x31`–`0x38`, `0x70`, SmartFan `0xA0`–`0xAB`) | **Hands-On Bench Verified** | 🟢 **Tier 1 Verified** | Complete |
| **GMKtec** | `NucBox K8 Plus` | Ryzen 7 8845HS | `NucBox K8 Plus` • BIOS `1.01` | Dual 4-wire (`Ch2`=APU, `Ch3`=Sys) | **`ITE IT8613E`** Super I/O (`0x2E`/`0x0A30`) | Issue #12 live `dump` | 🟢 Tier 2 Ready (`gmktec-k8plus`) | User pairing confirmation (Issue #12) |
| **GMKtec** | `NucBox K6` | Ryzen 7 7840HS | GMKtec `K6` | Dual 4-wire (40mm Sys fan `AF4008H05FP`) | `ITE IT8613E` Super I/O (`0x0A30`) | Teardown / Community | 🟢 Tier 2 Ready | Live `dump` + pairing confirm |
| **GMKtec** | `NucBox K8` / `M6` / `M6 Ultra` | Ryzen 8845HS / 6600H | GMKtec `K8` / `M6` | Dual-fan | `ITE IT8613E` Super I/O (`0x0A30`) | Teardown / Community | 🟢 Tier 2 Ready | Live `dump` + pairing confirm |
| **GMKtec** | `NucBox M7` / `M7 Pro` | Ryzen 6850H / 6950H | `GMKtec 6850 V0.x` | Dual 4-wire (70mm top RAM/SSD fan `DF70105HM`) | `ITE IT8613E` Super I/O (`0x0A30`) | Teardown | 🟢 Tier 2 Ready | Live `dump` + pairing confirm |
| **GMKtec** | `NucBox K11` | Ryzen 9 8945HS | GMKtec `K11` | Dual-fan | `ITE IT5570E` EC (`0xFE0B0400`) | Profile (`gmktec-k11`) | 🟡 Tier 4 Read-Only | Live `dump` / bench confirm |
| **GMKtec** | `EVO-X1` | Ryzen AI 9 HX 370 | GMKtec `EVO-X1` | Dual-fan | `ITE IT8613E` Super I/O + EC | Profile (`gmktec-evox1`) | 🟢 Tier 2 Ready | Live `dump` / bench confirm |
| **GMKtec** | `EVO-X2` | Ryzen AI Max+ 395 (Strix Halo) | **`SU_AXB35-02_FP11_V21_20250311A`** (red Sixunited PCB) • `NucBox_EVO-X2` • BIOS `1.05` / `EC 1.06` | **3× 4-pin headers:** 2× CPU blowers + 1× underside 4-pin axial fan + physical `FAN-MODE` switch | Sixunited `ITE IT5570E` EC (visible `ITE` QFN) | Teardown + BIOS | 🟡 Tier 3 Shipped (`sixunited-axb35-02`) | Live `dump` (Fan 3 reg & `BaseBoard`) |
| **GMKtec** | `EVO-X3` | Ryzen AI Max+ 395 (Strix Halo) | **`GMK_EVO-X3_V01_20260428`** (matte-black laptop-derived PCB, **NOT** Sixunited) • `GBOX3_FPC_USB_V1.0` | **2× 4-pin headers (`FAN`):** dual symmetric CPU blowers (**no** 3rd axial fan) | Exposed 128-pin square LQFP EC (`EC_...`; marking faint at 1080p) | Full bare-board teardown (`hyD1BEcR46w`) | 🟡 Tier 4 Read-Only | Live `dump` + EC Diff |
| **KTHIN (Recoreqich)** | `K8` | Ryzen AI 9 HX PRO 370 | `Recoreqich K8` • BIOS `1.09` / EC `v1.09` | Dual 4-wire PWM+Tach | Native `ITE IT5570E` EC (`0x31`–`0x38`, `0x70`) | **Hands-On Bench Verified** | 🟢 **Tier 1 Verified** | Complete |
| **MagicNuc** | `AS1` | Ryzen 3501U | **Sixunited `ADB19D`** (blue DDR4 PCB, sibling of BOSGAME `E5`) • AMI `2.20.1274` (no HW Monitor) | Single CPU fan + unpopulated 4-pin `FAN2` | Sixunited `ITE IT5570`/`IT5571` EC | Teardown + BIOS | 🟡 Tier 4 Read-Only | Live `dump` |
| **Minisforum** | `BD770i` / `BD790i` / `BD790i SE` / `BD790i X3D` / `BD795i SE` | Ryzen 7745HX / 7945HX / 7945HX3D | `DRFXI_MB_VB0` (Mini-ITX MoDT) | 4× 4-pin PWM (`CPU_FAN`, `SYS_FAN`, `SYS_FAN2`, `SSD_FAN`) | **`ITE IT8613E`** Super I/O | Teardown / Catalog / Community | 🟢 Tier 2 Ready | Live pairing confirm |
| **Minisforum** | `BD795M` | Ryzen 9 7945HX | **`F1FXM_MB_V1.1`** (mATX MoDT) | **5× 4-pin PWM** (`CPU_FAN`, `AIO_PUMP`, `SYS_FAN1..3`; **no** `SSD_FAN`) | **`ITE IT8613E`** Super I/O | PCB Teardown / Catalog | 🟢 Tier 2 Ready | Live pairing confirm |
| **Minisforum** | `HX90` | Ryzen 9 5900HX | `SIO1` 64-pin QFP | Single/dual blower | `ITE IT8613E` Super I/O | Teardown | 🟢 Tier 2 Ready | Live `dump` |
| **Minisforum** | `AI X1 Lite` / `AI X1 Pro-370` / `AI X1 Pro-470` | Ryzen H 255 / HX 370 / HX 470 | `F8BSV`/`FP.F8BSW001`, `FP.F8BAC008`, `FP_GPBAC001` • AMI `02.22.0058` `HM monitor` | Dual 4-pin (CPU + SSD/RAM fan) | Strong `ITE` Super I/O SmartGuardian candidate (`Fix PWM`/`Fan Off`/`Fan Start`/`TFull Speed`) | Teardown + BIOS | 🟢 Tier 2 Candidate | Live `dump` (exact chip ID & channels) |
| **Minisforum** | `MS-A1` | Desktop AM5 (Mini Workstation) | **`A5WSR_MB_V1.1`** | 2× 4-wire CPU blowers + 1× **2-wire power-only** M.2 SSD fan | **Firmware-Locked EC** *(no OS write path)* | Teardown / Community | 🔴 **Firmware-Locked (Read-Only)** | None *(read-only only)* |
| **Minisforum** | `MS-A2` | Ryzen 9 9955HX / 7945HX | **`F1WSA_MB_V1.1`** • BIOS `EC IO Hardware Monitor` | 2× 4-wire blowers + 3rd unpopulated 4-pin header | EC (`EC IO Hardware Monitor`: CPU/Sys/SSD Fan + `Power Led PWM` + `FAN Mode`) | Teardown + BIOS | 🟡 Tier 2/3 Candidate | Live `dump` |
| **Minisforum** | `UM790 Pro` | Ryzen 9 7940HS | MeiGao **`F7BSC`** | Dual-fan | `ITE IT5570`/`IT5571` EC (ACPI `0x62/0x66` + XRAM) | Teardown / Community | 🟡 Tier 4 Read-Only | Live `dump` + Tier 3 JSON |
| **Minisforum** | `N5` / `N5 Pro` | Ryzen AI 9 / 7 NAS | Multi-bay NAS | Multi-fan (PCIe header PWM-only, no tach) | `ITE IT5570`/`IT5571` EC | Teardown / Community | 🟡 Tier 4 Read-Only | Live `dump` + Tier 3 JSON |
| **MINIX** | `ER947-AI` | Ryzen AI 9 HX 470 | AMI Aptio `Advanced → Hardware Monitor` (`CPU SmartFan` & `SFAN SmartFan`) | Dual 4-pin fans | Strong `ITE IT8613E` Super I/O candidate | Teardown + BIOS | 🟢 Tier 2 Candidate | Live `dump` |
| **MINIX** | `NGC NR660` / `Elite ER936-AI` | Ryzen 6600H / AI 9 365 | Locked BIOS (`NR660`) / custom ODM (`ER936-AI`) | Dual 4-pin (`NR660`) | Custom ODM EC | Teardown + BIOS | 🟡 Tier 4 Read-Only | Live `dump` + EC Diff |
| **MOREFINE** | `H1` | Ryzen AI Max+ 395 (Strix Halo) | Sixunited **`SU_AXB35_FB11`** | Dual CPU blowers | Sixunited `ITE IT5570E-128` EC (`0x31`–`0x38`, `0x70`) | Teardown / Profile | 🟡 Tier 3 Shipped (`sixunited-axb35-02`) | Live `dump` / unlock confirm |
| **MOREFINE** | `M600` / `S500+` | Ryzen 6000–7940HS / 5900HX | `YYS/M600_P02` / `YYSM600_P03` | Dual / single blower | Custom PCB `ITE IT55xx` EC | Teardown | 🟡 Tier 4 Read-Only | Live `dump` + EC Diff |
| **PELADN** | `YO1` | Ryzen AI Max+ 395 (Strix Halo) | Sixunited `AXB35-02` | Dual CPU blowers | Sixunited `ITE IT5570E` EC (`0x31`–`0x38`, `0x70`) | Teardown / Profile | 🟡 Tier 3 Shipped (`sixunited-axb35-02`) | Live `dump` / unlock confirm |
| **PELADN** | `HA-4` | Ryzen 7 7840HS | Community / 4PDA | Blower | Community-reported `ITE IT8613E` | Community / 4PDA | 🟢 Tier 2 Candidate | Live `dump` |
| **PELADN** | `HO5` | Ryzen AI 9 HX 370 | `JGZ001278` (soldered LPDDR5X-7500) • No BIOS fan menu | Single fan | Shenzhen ODM EC | Teardown + BIOS | 🟡 Tier 4 Read-Only | Live `dump` + EC Diff |
| **PELADN** | `WO4` / `WO7` | Ryzen 7640HS (DDR5) / 5600H / 6600H | `WO4` 7640HS no bay fan + unpopulated 4-pin header; `WO4` 5600H has AMD CBS SMU option | Single fan | Shenzhen ODM EC | Teardown + BIOS | 🟡 Tier 4 Read-Only | Live `dump` + EC Diff |
| **REATAN** | `Alloy 9` | Ryzen 9 7940HS | MeiGao **`F7BSC`** (Minisforum `UM790 Pro` OEM clone) | Dual-fan | `ITE IT5570`/`IT5571` EC | Teardown | 🟡 Tier 4 Read-Only | Live `dump` + Tier 3 JSON |
| **TOPC** | `TS-12C` | Ryzen AI 9 HX 370 | `topc-ts12c` | Dual 4-wire (`IT8613E` inverted PWM `0x14=0xC7`) | **`ITE IT8613E`** (`0x0A30`) + **`ITE IT5570E`** EC | **Hands-On Bench Verified** | 🟢 **Tier 1 Verified** | Complete |
| **TOPTON / CWWK / KingNovy** | `N17` / `NAS Board-AMD` | Ryzen 7 7840HS / 8845HS | Mini-ITX NAS board | Multi-fan (`CPU_FAN`, `HDD_FAN1..2`, `SYS_FAN1..2`) | **`ITE IT8613E`** Super I/O | Linux `sensors-detect` + `ite-it86-dkms` | 🟢 Tier 2 Ready | Live pairing confirm |
| **VZMORE** | `AX9 Max` | Ryzen AI 9 HX 470 | Rebranded GEEKOM `AX9 Max`/`A9 Max` core board • TDP presets only | Single vapor-chamber blower ("V-Cooling") | Proprietary GEEKOM EC | Teardown + BIOS | 🟡 Tier 4 Read-Only | Live `dump` + EC Diff |

---

## High-Value Live `dump` & Confirmation Priority Queue

Highest-impact units closest to promotion or unlocking next:

| Priority | Brand & Model | Current State | Exact Action Needed |
| :---: | :--- | :--- | :--- |
| 1 | **GMKtec NucBox K8 Plus** (`Issue #12`) | `IT8613E @ 0x0A30` confirmed (`Ch2`/`Ch3`) | User pairing + calibration confirmation to promote to Tier 1 Verified |
| 2 | **Chatreey AN2P / GenMachine `D1-V21`** (`Issue #14`) | `ENE KB9028Q C` confirmed; PawnIO `0x62/0x66` live | Idle → Load `diff-scan` (+ optional DSDT `EC0`) to determine Tier 3 vs. firmware-locked |
| 3 | **Beelink `SER8` / `SER9` / `SER9 Pro`** | `IT8613E` Tier 2 Ready in catalog | First live user `dump` + Safe Pairing confirmation (active-high `Reg 0x14` Bit 7) |
| 4 | **Minisforum `AI X1` Series** (`Lite` / `Pro-370` / `Pro-470`) | AMI `Hardware Monitor` SmartGuardian confirmed | Live `dump` to confirm exact `ITE` chip ID & channel mapping |
| 5 | **GMKtec `EVO-X2` & `EVO-X3`** | `EVO-X2` Tier 3 (`AXB35`); `EVO-X3` custom `GMK_EVO-X3_V01` | Live `dump` for `EVO-X2` Fan 3 + `BaseBoard`; live `dump` + `diff-scan` for `EVO-X3` |
| 6 | **MINIX `ER947-AI`** | AMI `Hardware Monitor` (`CPU SmartFan` / `SFAN SmartFan`) | Live `dump` to confirm `IT8613E` Tier 2 compatibility |
