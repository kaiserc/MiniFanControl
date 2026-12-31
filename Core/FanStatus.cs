using System;
using System.Collections.Generic;
using System.Text;

namespace MiniFanControl
{
    public struct FanStatus
    {
        public int CpuTemp;
        public int GpuTemp;
        public string GpuName;
        public bool IsDiscreteGpu;
        public string GpuShortLabel { get { return IsDiscreteGpu ? "GPU" : "iGPU"; } }
        public int ApuPowerWatts;
        public int CpuPowerWatts;
        public int CpuPackagePowerWatts; // Measured CPU package power (AMD RAPL MSR 0xC001029B / SMU PPT)
        public int GfxPowerWatts;
        public int SocPowerWatts;
        public int ApuPowerLimitWatts;
        public int CpuClockMhz;
        public int CpuLoadPct;
        public int CpuCoreCount;
        public int CpuThreadCount;
        public bool CpuIsHybrid;              // True on hybrid CPUs (e.g. Zen5+Zen5c, Intel P+E)
        public string CpuPerfCoreLabel;       // e.g. "Zen5", "Zen4", or "P"
        public string CpuEffCoreLabel;        // e.g. "Zen5c", "Zen4c", or "E"
        public int[] CpuCoreLoads;            // Per-physical-core utilization (0..100%)
        public int[] CpuCoreClocksMhz;        // Per-physical-core active clock (MHz)
        public int[] CpuCoreTemps;            // Per-physical-core temperature (°C, 0 if unavailable)
        public bool[] CpuCoreIsPerformance;   // True for Performance core (Zen5 / P), false for Dense/Efficiency (Zen5c / E)
        public int[] CpuThreadLoads;          // Per-logical-thread utilization (0..100%)
        public int[] CpuThreadClocksMhz;      // Per-logical-thread active clock (MHz)
        public int[] CpuThreadCoreMap;        // Logical thread index -> physical core index
        public bool[] CpuThreadIsPerformance; // True for Performance core thread, false for Dense/Efficiency core thread
        public int GfxClockMhz;
        public int GfxActivityPct;
        public int GfxVoltageMv;
        public int MemClockMhz;
        public int GpuHotspotTemp;
        public int GpuMemTemp;                // Discrete GPU VRAM / GDDR6 junction temperature (°C)
        public int GpuFanRpm;                 // Discrete GPU onboard fan tachometer (RPM)
        public int GpuFanPct;                 // Discrete GPU onboard fan duty (%, -1 if unsupported)
        public bool GpuFanSupported;          // True when GPU fan telemetry is reported by driver (including 0 RPM fan stop)
        public bool HasNpu;                   // True when an AI NPU (e.g. AMD XDNA / XDNA 2) is detected on this system
        public string NpuName;                // Detected NPU architecture label (e.g. "AMD XDNA 2 NPU")
        public int NpuClockMhz;
        public int NpuActivityPct;
        public int RtssFps;
        public int Fps { get { return RtssFps; } set { RtssFps = value; } }
        public bool RtssRunning;
        public double RtssFrametimeMs;
        public int RtssAvgFps;
        public int RtssMinFps;
        public int RtssMaxFps;
        public int RtssP1LowFps;
        public int RtssP01LowFps;
        public string RtssProcessName;
        public int ActiveGamePid;        // OS PID of active 3D game (RTSS or ETW)
        public string FrameGenSummary;   // Passive CapFrameX shared-memory FG badge ("DLSS FG", "XeSS FG", "FSR FG") when active
        public double DisplayLatencyMs;  // Native ETW Present-to-Display scan-out latency (ms)
        public double RenderLatencyMs;   // Native ETW Present-to-MMIO/MPO flip latency (ms)
        public string PresentFlipMode;   // "Indep. Flip", "MPO Flip", "Composed", or ""
        public bool EtwLatencyActive;    // True when native Windows DXGI/DxgKrnl ETW session is active
        public string PowerSource;
        public int Fan1Rpm;
        public int Fan2Rpm;
        public int Fan3Rpm;
        public int Fan4Rpm;
        public string Mode;
        public int ModeCode;
        public int Fan1Pct;
        public int Fan2Pct;
        public int Fan3Pct;
        public int Fan4Pct;
        public int Fan1Manual;
        public int Fan2Manual;
        public int Fan3Manual;
        public int Fan4Manual;
        public FanChannelReading[] ExtraFans;   // Channels 3..6 on 3+ fan NAS / Mini PCs (e.g. HDD Bay, SSD, PCIe)
        public int DetectedFanChannelCount;     // Total active or configured fan channels (1..6)

        // Tier 2 Motherboard Telemetry (Discovered EC Sensors & Power Rails)
        public int VrmTemp;          // VRM MOSFET / Power Delivery stage thermistor (°C)
        public bool IsVrmEstimated;  // True if VRM temp is modeled from core load rather than discrete thermistor
        public int AmbientTemp;      // Chassis / Motherboard ambient thermistor (°C)
        public bool IsAmbientEstimated; // True if ambient temp is modeled rather than discrete thermistor
        public int PchTemp;          // Desktop motherboard Chipset / PCH thermistor (°C, e.g. X870E NCT6687D-R 0x106)
        public int CpuSocketTemp;    // Motherboard CPU socket thermistor (°C, e.g. NCT6687D-R 0x108)
        public double Rail12V;       // Desktop ATX +12V PSU rail (V)
        public double Rail5V;        // Desktop ATX +5V PSU rail (V)
        public double Rail33V;       // Desktop ATX +3.3V PSU rail (V)
        public double VcoreVolts;    // CPU Vcore rail (V)
        public double VsocVolts;     // CPU SoC / VSOC rail (V)

        /// <summary>
        /// Effective CPU package power (RAPL MSR PPT on desktop CPUs, or ADL SVI2 CPU power on APUs).
        /// </summary>
        public int EffectiveCpuPowerWatts
        {
            get { return CpuPackagePowerWatts > 0 ? CpuPackagePowerWatts : CpuPowerWatts; }
        }

        /// <summary>
        /// True when AMD ADL2 individual APU rail sensors (PMLOG_CPU/GFX/SOC_POWER) are present and
        /// physically consistent with measured APU/RAPL package power. On Strix Point / Ryzen AI 300 APUs,
        /// PMLOG_CPU_POWER can report a bogus 0-5W (and SOC_POWER 0W) while RAPL / SmartShift report 74-75W.
        /// </summary>
        public bool HasCoherentApuRailPowerBreakdown
        {
            get
            {
                int railSum = CpuPowerWatts + GfxPowerWatts + SocPowerWatts;
                if (railSum <= 0) return false;
                int refPkg = Math.Max(ApuPowerWatts, CpuPackagePowerWatts);
                if (refPkg >= 15 && railSum * 2 < refPkg) return false;
                if (CpuPowerWatts == 0 && CpuPackagePowerWatts >= 10 && GfxPowerWatts * 2 < CpuPackagePowerWatts) return false;
                return true;
            }
        }

        /// <summary>
        /// Effective discrete GPU board power in Watts when a discrete GPU is active.
        /// </summary>
        public int EffectiveGpuPowerWatts
        {
            get
            {
                if (!IsDiscreteGpu) return GfxPowerWatts;
                return GfxPowerWatts > 0 ? GfxPowerWatts : ApuPowerWatts;
            }
        }

        /// <summary>
        /// Total measured component power usage in Watts.
        /// On discrete-GPU desktops sums CPU Package + GPU Board + RAM + NVMe;
        /// on integrated APU Mini PCs returns APU Package Power.
        /// </summary>
        public int TotalSystemPowerWatts
        {
            get
            {
                if (IsDiscreteGpu)
                {
                    int cpuW = EffectiveCpuPowerWatts;
                    int gpuW = EffectiveGpuPowerWatts;
                    int auxW = (int)Math.Round(Math.Max(0.0, RamPowerWatts) + Math.Max(0.0, NvmePowerWatts));
                    int sum = cpuW + gpuW + auxW;
                    return sum > 0 ? sum : ApuPowerWatts;
                }
                return ApuPowerWatts > 0 ? ApuPowerWatts : (CpuPowerWatts + GfxPowerWatts + SocPowerWatts);
            }
        }
        public int DdrTemp;          // RAM / SODIMM thermistor (°C) - primary/hotter module
        public int DdrTemp1;         // Stick 1 / DIMM 0 (Bottom/Slot 0) SPD Hub Temperature (°C)
        public int DdrTemp2;         // Stick 2 / DIMM 1 (Top/Slot 1) SPD Hub Temperature (°C)
        public bool IsDdrEstimated;  // True if DDR temp is modeled rather than read from SPD5118 hub or EC thermistor
        public bool IsApuPowerEstimated; // True if APU total power is estimated from TDP envelope rather than direct rail telemetry
        public int DdrStickCount;    // Number of physical memory modules detected (1 or 2)
        public int DdrTempSpread     // Thermal differential between dual stacked SODIMMs (|Temp1 - Temp2| in °C)
        {
            get
            {
                if (DdrStickCount >= 2 && DdrTemp1 > 0 && DdrTemp2 > 0)
                    return Math.Abs(DdrTemp1 - DdrTemp2);
                return 0;
            }
        }
        public int SystemRamSpeedMt;        // SMBIOS Type 17 Configured Memory Speed (0x20), or rated capability (0x15) when IsSystemRamSpeedRatedOnly is true
        public bool IsSystemRamSpeedRatedOnly; // True when SMBIOS omitted Configured Memory Speed (0x20) and only rated max capability (0x15) was reported
        public int RamSpeedMhz              // Dual Data Rate (DDR) effective transfer speed (e.g. 5600 / 6000 MT/s)
        {
            get
            {
                if (SystemRamSpeedMt > 0) return SystemRamSpeedMt;
                if (IsDiscreteGpu) return 0; // On discrete-GPU desktops, MemClockMhz is dGPU GDDR VRAM clock, not system RAM
                return MemClockMhz * 2;
            }
        }
        public double DcInputVolts;  // DC Barrel Jack Input Rail (e.g. 19.0V)
        public bool IsThermalThrottling; // True if AMD HTC or PROCHOT thermal throttle is asserted
        public bool IsProchotAsserted;   // True if processor PROCHOT CPU/EXT pin is active

        // Tier 3 AMD SMU / SMN Deep Silicon Telemetry (VRM Currents & Infinity Fabric)
        public double VddTdcCurrentAmps; // Real-time Core VDDCR_VDD current draw (Amperes)
        public double VddEdcCurrentAmps; // Peak Core VDDCR_VDD instantaneous current (Amperes)
        public double SocTdcCurrentAmps; // Real-time SoC VDDCR_SOC current draw (Amperes)
        public double SocEdcCurrentAmps; // Peak SoC VDDCR_SOC instantaneous current (Amperes)
        public int VddTdcLimitAmps;      // Motherboard VRM sustained current limit (Amperes)
        public int VddEdcLimitAmps;      // Motherboard VRM peak electrical design current limit (Amperes)
        public int FabricClockMhz;       // Infinity Fabric Clock (FCLK in MHz, e.g. 2000 MHz)
        public bool IsFabricSynced;      // True if FCLK is synchronized with DDR5 memory fabric
        public bool IsVrmCurrentEstimated; // True when TDC/EDC currents are Ohm's-law modeled rather than direct SMU/ADL current sensors
        public string SmuTelemetrySource;// Source description (e.g. "AMD SMU PM Table (0xCF8/0xCFC)")

        // Storage & Memory Telemetry (NVMe SSD & System RAM)
        public int NvmeTemp;
        public int NvmeHealthPct;
        public string NvmeModel;
        public byte NvmeCritWarning;
        public byte NvmeAvailableSpare;
        public byte NvmeWearPct;
        public int NvmeDriveCount;       // Number of detected NVMe SSDs (e.g. 1 or 2)
        public double NvmeReadMBs;       // Total real-time NVMe Read throughput (MB/s)
        public double NvmeWriteMBs;      // Total real-time NVMe Write throughput (MB/s)
        public int NvmeQueueDepth;       // Total NVMe active I/O queue depth
        public int Nvme2Temp;            // Secondary NVMe composite temp (°C) if installed
        public int Nvme2HealthPct;       // Secondary NVMe health %
        public string Nvme2Model;        // Secondary NVMe model name
        public double Nvme2ReadMBs;      // Secondary NVMe Read throughput (MB/s)
        public double Nvme2WriteMBs;     // Secondary NVMe Write throughput (MB/s)
        public int HddTemp;              // Hottest SATA/HDD bay temperature (°C) via StorageDeviceTemperatureProperty
        public int HddDriveCount;        // Number of SATA/non-NVMe drives detected (e.g. 5-6 bay NAS arrays)
        public string HddHottestModel;   // Model name of hottest SATA/HDD drive
        public string[] ExtraDriveSummaries; // Additional NVMe 3..5+ & SATA drive temperature lines
        public int StorageMaxTemp
        {
            get
            {
                int best = 0;
                if (NvmeTemp > best) best = NvmeTemp;
                if (Nvme2Temp > best) best = Nvme2Temp;
                if (HddTemp > best) best = HddTemp;
                return best;
            }
        }
        public double RamUsedGb;
        public double RamTotalGb;
        public int RamLoadPct;
        public double RamPowerWatts
        {
            get
            {
                if (RamTotalGb <= 0) return 0.0;
                int numModules = RamTotalGb >= 32.0 ? 2 : 1;
                return numModules * (1.3 + (Math.Max(0, Math.Min(100, RamLoadPct)) / 100.0) * 2.2);
            }
        }

        public double NvmePowerWatts
        {
            get
            {
                if (NvmeTemp <= 0) return 0.0;
                // An NVMe PCIe 4.0 M.2 SSD (e.g. Sabrent Rocket 4.0 Plus) consumes:
                // Base idle / low power state: ~0.9W per drive
                // Active reads/writes: scales up to ~5.5W per drive dynamically based on real-time I/O throughput
                double ioThroughputMBs = Math.Max(0.0, NvmeReadMBs + NvmeWriteMBs);
                if (Nvme2Temp > 0) ioThroughputMBs += Math.Max(0.0, Nvme2ReadMBs + Nvme2WriteMBs);
                int driveCount = Math.Max(1, NvmeDriveCount);
                double baseIdle = driveCount * 0.9;
                double activePower = Math.Min(5.5 * driveCount, (ioThroughputMBs / 250.0) * 4.5);
                return Math.Round(baseIdle + activePower, 1);
            }
        }

        // Active AMD Radeon Software Features (FreeSync, Anti-Lag, AFMF, Chill, Boost, etc.)
        public bool RadeonFeaturesAvailable;
        public bool RadeonAdrenalinInstalled;
        public string RadeonFeaturesSummary;
        public string RadeonSoftwareVer;
        public bool RadeonFreeSync;
        public bool RadeonAntiLag;
        public bool RadeonAfmf;
        public bool RadeonBoost;
        public bool RadeonChill;
        public bool RadeonRsr;
        public bool RadeonRis;
        public bool RadeonEnhancedSync;
        public bool RadeonSam;
        public bool RadeonFsr;
        public bool RadeonFrtc;
        public int RadeonFrtcFps;

        // Sample freshness & validity metadata (used by staleness & sensor-loss safety policies)
        public DateTime SampledUtc;       // UTC timestamp when this status snapshot was sampled
        public bool HasValidCpuTemp;      // True iff a fresh CPU temperature sensor produced a valid reading in [5..115°C]
        public bool HasValidGpuTemp;      // True iff a fresh GPU temperature sensor produced a valid reading in [5..115°C]
        public bool EcReadSucceeded;      // True iff EC/Super I/O lock was acquired and registers were read fresh
        public DateTime LastEcReadUtc;    // UTC timestamp of the last successful EC/Super I/O register read
        public DateTime NvmeSampledUtc;   // UTC timestamp of the last fresh NVMe SMART temperature read (MinValue if untracked)
        public DateTime DdrSampledUtc;    // UTC timestamp of the last fresh DDR5 SPD5118 temperature read (MinValue if untracked)

        public bool IsNvmeStale(DateTime nowUtc)
        {
            return NvmeSampledUtc != DateTime.MinValue && (nowUtc - NvmeSampledUtc) > SafetyPolicy.SysAuxSensorStaleTimeout;
        }

        public bool IsDdrStale(DateTime nowUtc)
        {
            return !IsDdrEstimated && DdrSampledUtc != DateTime.MinValue && (nowUtc - DdrSampledUtc) > SafetyPolicy.SysAuxSensorStaleTimeout;
        }

        public List<string> GetActiveRadeonTags(bool includeExtended = true)
        {
            List<string> tags = new List<string>(11);
            if (RadeonFreeSync) tags.Add("FreeSync");
            if (RadeonAntiLag) tags.Add("Anti-Lag");
            if (RadeonAfmf) tags.Add("AFMF");
            if (RadeonFsr) tags.Add("FSR");
            if (RadeonChill) tags.Add("Chill");
            if (RadeonBoost) tags.Add("Boost");
            if (RadeonRsr) tags.Add("RSR");
            if (RadeonRis) tags.Add("RIS");
            if (includeExtended)
            {
                if (RadeonEnhancedSync) tags.Add("EnhSync");
                if (RadeonSam) tags.Add("SAM");
                if (RadeonFrtc) tags.Add(RadeonFrtcFps > 0 ? string.Format("FRTC {0}", RadeonFrtcFps) : "FRTC");
            }
            return tags;
        }

        public string FormatPowerTooltip(TelemetrySessionStats stats = null)
        {
            if (IsDiscreteGpu)
            {
                StringBuilder dsb = new StringBuilder();
                int totalW = TotalSystemPowerWatts;
                int cpuW = EffectiveCpuPowerWatts;
                int gpuW = EffectiveGpuPowerWatts;
                double ramW = Math.Max(0.0, RamPowerWatts);
                double nvmeW = Math.Max(0.0, NvmePowerWatts);

                dsb.AppendFormat(Loc.T("Tip_Pwr_DesktopTitle", "Total System Power (Est): {0} W  (CPU/GPU measured + RAM/NVMe est)") + "\r\n", totalW);
                if (stats != null && stats.SampleCount > 0 && stats.MaxPowerWatts > 0)
                {
                    dsb.AppendFormat(Loc.T("Tip_Pwr_DesktopSession", "Session Power (Min / Avg / Peak): {0}W / {1:0.0}W / {2}W  (Right-click to reset)") + "\r\n",
                        stats.MinPowerWatts, stats.AvgPowerWatts, stats.MaxPowerWatts);
                }
                dsb.AppendLine("────────────────────────────────────────────");
                dsb.AppendLine(Loc.T("Tip_Pwr_DesktopBreakdown", "Component Power Breakdown (Desktop System):"));
                if (cpuW > 0)
                    dsb.AppendFormat(Loc.T("Tip_Pwr_DesktopCpu", "  • CPU Package Power (RAPL PPT)          : {0} W{1}") + "\r\n",
                        cpuW, CpuClockMhz > 0 ? string.Format("  ({0} MHz)", CpuClockMhz) : "");
                if (gpuW > 0)
                    dsb.AppendFormat(Loc.T("Tip_Pwr_DesktopGpu", "  • Discrete GPU Board Power              : {0} W{1}") + "\r\n",
                        gpuW, ApuPowerLimitWatts > 0 ? string.Format("  (/ {0}W Limit)", ApuPowerLimitWatts) : "");
                if (ramW > 0.05)
                    dsb.AppendFormat(Loc.T("Tip_Pwr_DesktopRam", "  • DDR5 Memory Modules                   : ~{0:0.0} W") + "\r\n", ramW);
                if (nvmeW > 0.05)
                    dsb.AppendFormat(Loc.T("Tip_Pwr_DesktopNvme", "  • NVMe Storage                          : ~{0:0.0} W") + "\r\n", nvmeW);

                if (Rail12V > 0 || Rail5V > 0 || Rail33V > 0 || VcoreVolts > 0 || VsocVolts > 0)
                {
                    dsb.AppendLine("────────────────────────────────────────────");
                    dsb.AppendLine(Loc.T("Tip_Pwr_RailsHeader", "Motherboard ATX PSU & CPU Voltage Rails (Super I/O):"));
                    if (Rail12V > 0)
                    {
                        string r12Range = (stats != null && stats.MaxRail12V > 0 && stats.MinRail12V < double.MaxValue)
                            ? string.Format("  (Min {0:0.00}V / Max {1:0.00}V)", stats.MinRail12V, stats.MaxRail12V)
                            : "";
                        dsb.AppendFormat("  • ATX +12V Rail                         : {0:0.00} V{1}\r\n", Rail12V, r12Range);
                    }
                    if (Rail5V > 0) dsb.AppendFormat("  • ATX +5V Rail                          : {0:0.00} V\r\n", Rail5V);
                    if (Rail33V > 0) dsb.AppendFormat("  • ATX +3.3V Rail                        : {0:0.00} V\r\n", Rail33V);
                    if (VcoreVolts > 0) dsb.AppendFormat("  • CPU Vcore                             : {0:0.000} V\r\n", VcoreVolts);
                    if (VsocVolts > 0) dsb.AppendFormat("  • CPU SoC (VSOC)                        : {0:0.000} V\r\n", VsocVolts);
                }

                if (VrmTemp > 0 || PchTemp > 0 || AmbientTemp > 0)
                {
                    dsb.AppendLine("────────────────────────────────────────────");
                    dsb.AppendLine(Loc.T("Tip_Pwr_BoardThermalsHeader", "Motherboard Power Delivery & Thermals:"));
                    if (VrmTemp > 0) dsb.AppendFormat(Loc.T("Tip_Pwr_VrmTemp", "  • VRM MOS Temperature                   : {0} °C") + "\r\n", VrmTemp);
                    if (PchTemp > 0) dsb.AppendFormat(Loc.T("Tip_Pwr_PchTemp", "  • Chipset / PCH Temperature             : {0} °C") + "\r\n", PchTemp);
                    if (AmbientTemp > 0) dsb.AppendFormat(Loc.T("Tip_Pwr_AmbTemp", "  • Board Ambient Temperature             : {0} °C") + "\r\n", AmbientTemp);
                }

                dsb.AppendLine("────────────────────────────────────────────");
                dsb.Append(Loc.T("Tip_Pwr_DesktopNote", "Note: Sums measured CPU + GPU + RAM + NVMe power (excludes PSU AC/DC efficiency loss, fans & RGB)."));
                return dsb.ToString();
            }

            string modeTdpDesc = ApuPowerLimitWatts > 0
                ? string.Format("{0} ({1}W SmartShift Limit)", Mode ?? "Balanced", ApuPowerLimitWatts)
                : (ModeCode == 1 ? "Performance (~65W BIOS limit)"
                    : (ModeCode == 2 ? "Silent (~35W BIOS limit)" : "Balanced (~54W BIOS limit)"));

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat(Loc.T("Tip_Pwr_ApuTitle", "Total APU Package Power (PPT): {0} W") + "\r\n", ApuPowerWatts);
            sb.AppendFormat(Loc.T("Tip_Pwr_ActiveEnvelope", "Active EC Power Envelope: {0}") + "\r\n", modeTdpDesc);
            if (stats != null && stats.SampleCount > 0 && stats.MaxPowerWatts > 0)
            {
                sb.AppendFormat(Loc.T("Tip_Pwr_ApuSession", "Session Power (Min / Avg / Peak): {0}W / {1:0.0}W / {2}W  (Click box to reset)") + "\r\n",
                    stats.MinPowerWatts, stats.AvgPowerWatts, stats.MaxPowerWatts);
            }
            sb.AppendLine("────────────────────────────────────────────");
            sb.AppendLine(Loc.T("Tip_Pwr_ApuWhatIs", "What this figure is made up of (AMD Ryzen APU Socket):"));

            if (HasCoherentApuRailPowerBreakdown)
            {
                sb.AppendLine(Loc.T("Tip_Pwr_DirectSensors", "Direct Sensor Readings (Measured AMD APU Package PMLOG):"));
                sb.AppendFormat("  • CPU Cores + Cache (VDDCR_CPU • PMLOG_CPU_POWER) : {0} W{1}\r\n",
                    CpuPowerWatts, CpuClockMhz > 0 ? string.Format("  ({0} MHz)", CpuClockMhz) : "  (Zen Cores + L2/L3)");
                sb.AppendFormat("  • Radeon iGPU Engine (VDDCR_GFX • PMLOG_GFX_POWER): {0} W{1}\r\n",
                    GfxPowerWatts, GfxClockMhz > 0 ? string.Format("  ({0} MHz, {1}% Load)", GfxClockMhz, GfxActivityPct) : "  (Radeon Graphics CUs)");
                sb.AppendFormat("  • SoC / Memory / I/O (VDDCR_SOC • PMLOG_SOC_POWER): {0} W  (DDR5 Controller, Fabric, PCIe)\r\n", SocPowerWatts);
            }
            else if (CpuPackagePowerWatts > 0 || GfxPowerWatts > 0)
            {
                sb.AppendLine(Loc.T("Tip_Pwr_DirectSensors", "Direct Sensor Readings (Measured AMD APU Package PMLOG):"));
                if (CpuPackagePowerWatts > 0)
                {
                    sb.AppendFormat("  • APU Package Power (AMD RAPL MSR PPT)           : {0} W{1}\r\n",
                        CpuPackagePowerWatts, CpuClockMhz > 0 ? string.Format("  ({0} MHz)", CpuClockMhz) : "  (Zen Cores + iGPU + SoC)");
                }
                if (GfxPowerWatts > 0)
                {
                    sb.AppendFormat("  • Radeon iGPU Engine (VDDCR_GFX • PMLOG_GFX_POWER): {0} W{1}\r\n",
                        GfxPowerWatts, GfxClockMhz > 0 ? string.Format("  ({0} MHz, {1}% Load)", GfxClockMhz, GfxActivityPct) : "  (Radeon Graphics CUs)");
                }
            }
            if (VrmTemp > 0 || AmbientTemp > 0)
            {
                sb.AppendLine(Loc.T("Tip_Pwr_BoardThermalsHeader", "Motherboard Power Delivery & Thermals:"));
                if (VrmTemp > 0) sb.AppendFormat("  • CPU VDDCR_VDD VRM Temperature : {0} °C (SVI3 Power Stage)\r\n", VrmTemp);
                if (AmbientTemp > 0) sb.AppendFormat("  • Chassis / Ambient Temperature : {0} °C (IT8613 Sensor 4)\r\n", AmbientTemp);
            }
            else if (ApuPowerWatts > 0)
            {
                int estSoc = Math.Max(4, Math.Min(12, (int)Math.Round(ApuPowerWatts * 0.18)));
                int rem = Math.Max(0, ApuPowerWatts - estSoc);
                double gpuShare = (GpuTemp > CpuTemp - 4 && GpuTemp >= 48) ? 0.45 : 0.22;
                int estGfx = Math.Max(2, (int)Math.Round(rem * gpuShare));
                int estCpu = Math.Max(2, rem - estGfx);
                sb.AppendLine(Loc.T("Tip_Pwr_EstSensors", "Algorithmic Breakdown [Estimated - Individual Rail Telemetry Unexposed]:"));
                sb.AppendFormat("  • CPU Cores + Cache (VDDCR_CPU) : ~{0} W [Estimated] (Zen Cores + L2/L3)\r\n", estCpu);
                sb.AppendFormat("  • Radeon iGPU Engine (VDDCR_GFX): ~{0} W [Estimated] (Radeon Graphics CUs)\r\n", estGfx);
                sb.AppendFormat("  • SoC / Memory / I/O (VDDCR_SOC): ~{0} W [Estimated] (DDR5 Controller, Fabric, PCIe)\r\n", estSoc);
            }

            if (VddTdcCurrentAmps > 0 || FabricClockMhz > 0)
            {
                sb.AppendLine("────────────────────────────────────────────");
                sb.AppendLine(Loc.T("Tip_Pwr_DeepSilicon", "Deep Silicon Telemetry (Tier 3 AMD SMU / SMN 0xCF8/0xCFC):"));
                if (VddTdcCurrentAmps > 0)
                {
                    string estPrefix = IsVrmCurrentEstimated ? "~" : "";
                    string estTag = IsVrmCurrentEstimated ? " [Est]" : "";
                    sb.AppendFormat("  • VDDCR_VDD Core Current (TDC / Peak EDC): {0}{1:0.0} A / {0}{2:0.0} A{3} {4}\r\n",
                        estPrefix, VddTdcCurrentAmps, VddEdcCurrentAmps, estTag, VddTdcLimitAmps > 0 ? string.Format("(VRM Limit: {0}A)", VddTdcLimitAmps) : "");
                }
                if (SocTdcCurrentAmps > 0)
                {
                    string socPrefix = IsVrmCurrentEstimated ? "~" : "";
                    string socTag = IsVrmCurrentEstimated ? " [Est]" : "";
                    sb.AppendFormat("  • VDDCR_SOC Rail Current (TDC / Peak EDC): {0}{1:0.0} A / {0}{2:0.0} A{3}\r\n",
                        socPrefix, SocTdcCurrentAmps, SocEdcCurrentAmps, socTag);
                }
                if (FabricClockMhz > 0)
                {
                    sb.AppendFormat("  • Infinity Fabric Clock (FCLK)           : {0} MHz {1}\r\n",
                        FabricClockMhz, IsFabricSynced ? "(" + Loc.T("Tip_Ram_FclkSynced", "1:1 Fabric Synchronized") + ")" : "(" + Loc.T("Tip_Ram_FclkAsync", "Asynchronous") + ")");
                }
            }

            sb.AppendLine("────────────────────────────────────────────");
            sb.AppendFormat(Loc.T("Tip_Pwr_SensorSource", "Sensor Source: {0}") + "\r\n", !string.IsNullOrEmpty(PowerSource) ? PowerSource : "AMD APU Package Telemetry");
            sb.Append(Loc.T("Tip_Pwr_ApuNote", "Note: Measures APU silicon package power only. Excludes DDR5, NVMe, fans & DC losses."));
            return sb.ToString();
        }

        public string FormatCpuTooltip(TelemetrySessionStats stats = null)
        {
            StringBuilder sb = new StringBuilder();
            string cpuTitle = IsDiscreteGpu
                ? string.Format(Loc.T("Tip_Cpu_TitleDesktop", "CPU Package Temperature: {0}°C (AMD SMN Tctl/Tdie)") + "\r\n", CpuTemp)
                : string.Format(Loc.T("Tip_Cpu_TitleApu", "APU / CPU Package Temperature: {0}°C (EC Register 0x70 • Tctl/Tdie)") + "\r\n", CpuTemp);
            sb.Append(cpuTitle);
            int effCpuW = EffectiveCpuPowerWatts;
            if (CpuClockMhz > 0 || effCpuW > 0 || CpuLoadPct >= 0 || CpuSocketTemp > 0 || VcoreVolts > 0)
            {
                if (CpuLoadPct >= 0) sb.AppendFormat(Loc.T("Tip_Cpu_Load", "  • CPU Total Load                      : {0}%") + "\r\n", CpuLoadPct);
                if (CpuClockMhz > 0) sb.AppendFormat(Loc.T("Tip_Cpu_Clock", "  • CPU Effective Clock{0}: {1} MHz ({2:0.00} GHz)") + "\r\n",
                    IsDiscreteGpu ? "                 " : " (PMLOG_CLK_CPUCLK)", CpuClockMhz, CpuClockMhz / 1000.0);
                if (effCpuW > 0) sb.AppendFormat(Loc.T("Tip_Cpu_Power", "  • CPU Package Power ({0})     : {1} W") + "\r\n",
                    CpuPackagePowerWatts > 0 ? "RAPL PPT" : "PMLOG_CPU_POWER", effCpuW);
                if (CpuSocketTemp > 0) sb.AppendFormat(Loc.T("Tip_Cpu_Socket", "  • Motherboard CPU Socket Temp         : {0}°C") + "\r\n", CpuSocketTemp);
                if (VcoreVolts > 0) sb.AppendFormat("  • CPU Vcore                           : {0:0.000} V\r\n", VcoreVolts);
                if (VsocVolts > 0) sb.AppendFormat("  • CPU SoC (VSOC)                      : {0:0.000} V\r\n", VsocVolts);
                sb.AppendFormat(Loc.T("Tip_Cpu_Throttle", "  • Thermal Throttling (HTC / PROCHOT)   : {0}") + "\r\n",
                    IsThermalThrottling ? Loc.T("Tip_Cpu_ThrottleYes", "⚠️ YES (Active)") : Loc.T("Tip_Cpu_ThrottleNo", "No (Normal)"));
            }
            if (stats != null && stats.SampleCount > 0 && stats.MaxCpuTemp > 0)
            {
                sb.AppendLine("────────────────────────────────────────────");
                string loadPeakPart = stats.MaxCpuLoad > 0 ? string.Format(Loc.T("Tip_Cpu_PeakLoad", " (Peak Load: {0}%)"), stats.MaxCpuLoad) : "";
                sb.AppendFormat(Loc.T("Tip_Cpu_Session", "Session CPU Temp (Min / Avg / Peak): {0}°C / {1:0.0}°C / {2}°C{3}  (Click box to reset)") + "\r\n",
                    stats.MinCpuTemp, stats.AvgCpuTemp, stats.MaxCpuTemp, loadPeakPart);
            }
            sb.Append(Loc.T("Tip_Cpu_Note", "Primary thermal input used by hardware and custom fan curves."));
            return sb.ToString();
        }

        public string FormatIgpuTooltip(TelemetrySessionStats stats = null)
        {
            StringBuilder sb = new StringBuilder();
            string hotspotPart = GpuHotspotTemp > 0 ? string.Format(Loc.T("Tip_Gpu_HotspotSuffix", " (Hotspot: {0}°C)"), GpuHotspotTemp) : "";
            string gpuHeader = IsDiscreteGpu
                ? (!string.IsNullOrEmpty(GpuName) ? GpuName : Loc.T("Tip_Gpu_Discrete", "Discrete GPU"))
                : Loc.T("Tip_Gpu_Integrated", "Integrated Radeon Graphics");
            sb.AppendFormat(Loc.T("Tip_Gpu_Title", "{0} Temperature: {1}°C{2}") + "\r\n", gpuHeader, GpuTemp, hotspotPart);
            int effGpuW = EffectiveGpuPowerWatts;
            if (GfxClockMhz > 0 || GfxActivityPct >= 0 || GfxVoltageMv > 0 || effGpuW > 0 || GpuHotspotTemp > 0 || GpuMemTemp > 0 || GpuFanSupported || NpuActivityPct >= 0)
            {
                sb.AppendLine("────────────────────────────────────────────");
                if (GfxClockMhz > 0) sb.AppendFormat(Loc.T("Tip_Gpu_Clock", "  • Core Clock (PMLOG_CLK_GFXCLK)         : {0} MHz") + "\r\n", GfxClockMhz);
                if (GfxActivityPct >= 0) sb.AppendFormat(Loc.T("Tip_Gpu_Activity", "  • {0} Activity (PMLOG_ACTIVITY_GFX)     : {1}%") + "\r\n", IsDiscreteGpu ? "GPU" : "iGPU", GfxActivityPct);
                if (effGpuW > 0) sb.AppendFormat(Loc.T("Tip_Gpu_Power", "  • {0} Power                             : {1} W{2}") + "\r\n",
                    IsDiscreteGpu ? "GPU Board" : "iGPU", effGpuW,
                    (IsDiscreteGpu && ApuPowerLimitWatts > 0) ? string.Format(" (/ {0}W Limit)", ApuPowerLimitWatts) : "");
                if (GfxVoltageMv > 0) sb.AppendFormat(Loc.T("Tip_Gpu_Voltage", "  • Core Voltage (PMLOG_GFX_VOLTAGE)      : {0} mV") + "\r\n", GfxVoltageMv);
                if (GpuHotspotTemp > 0)
                {
                    string hsDelta = (GpuTemp > 0 && GpuHotspotTemp >= GpuTemp) ? string.Format(" (Δ+{0}°C)", GpuHotspotTemp - GpuTemp) : "";
                    sb.AppendFormat(Loc.T("Tip_Gpu_Hotspot", "  • Junction Hotspot (PMLOG_HOTSPOT)      : {0} °C{1}") + "\r\n", GpuHotspotTemp, hsDelta);
                }
                if (GpuMemTemp > 0) sb.AppendFormat(Loc.T("Tip_Gpu_Vram", "  • VRAM / Memory Temp (PMLOG_TEMP_MEM)   : {0} °C") + "\r\n", GpuMemTemp);
                if (GpuFanSupported)
                {
                    string fanPctPart = GpuFanPct >= 0 ? string.Format(" ({0}%)", GpuFanPct) : "";
                    sb.AppendFormat(Loc.T("Tip_Gpu_Fan", "  • GPU Onboard Fan                       : {0} RPM{1}") + "\r\n", GpuFanRpm, fanPctPart);
                }
                if (NpuActivityPct >= 0 || NpuClockMhz > 0) sb.AppendFormat(Loc.T("Tip_Gpu_Npu", "  • Ryzen AI NPU (PMLOG_NPU_BUSY_AVG)     : {0}%{1}") + "\r\n",
                    NpuActivityPct >= 0 ? NpuActivityPct : 0, NpuClockMhz > 0 ? string.Format(" @ {0} MHz", NpuClockMhz) : "");
            }
            if (stats != null && stats.SampleCount > 0 && stats.MaxGpuTemp > 0)
            {
                sb.AppendLine("────────────────────────────────────────────");
                sb.AppendFormat(Loc.T("Tip_Gpu_Session", "Session {0} Temp (Min / Avg / Peak): {1}°C / {2:0.0}°C / {3}°C  (Click box to reset)") + "\r\n",
                    IsDiscreteGpu ? "GPU" : "iGPU", stats.MinGpuTemp, stats.AvgGpuTemp, stats.MaxGpuTemp);
                if (stats.MaxGpuHotspotTemp > 0 || stats.MaxGpuMemTemp > 0)
                {
                    sb.AppendFormat(Loc.T("Tip_Gpu_SessionPeaks", "Session Peaks: Hotspot ▲{0}°C{1}") + "\r\n",
                        stats.MaxGpuHotspotTemp > 0 ? stats.MaxGpuHotspotTemp : GpuHotspotTemp,
                        stats.MaxGpuMemTemp > 0 ? string.Format(" • VRAM ▲{0}°C", stats.MaxGpuMemTemp) : "");
                }
            }
            if (!string.IsNullOrEmpty(RadeonSoftwareVer))
            {
                sb.AppendLine("────────────────────────────────────────────");
                sb.AppendFormat(Loc.T("Tip_Gpu_Driver", "Radeon Software Driver: {0}") + "\r\n", RadeonSoftwareVer);
            }
            sb.Append(IsDiscreteGpu
                ? Loc.T("Tip_Gpu_NoteDiscrete", "Reads live discrete GPU telemetry via AMD ADL2 / NVIDIA NVML.")
                : Loc.T("Tip_Gpu_NoteIgpu", "Reads live Radeon iGPU telemetry via AMD ADL2 (atiadlxx.dll)."));
            return sb.ToString();
        }

        public string FormatApuFanTooltip(TelemetrySessionStats stats = null, int ratedMaxRpm = 0, DeviceProfile profile = null)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat(Loc.T("Tip_ApuFan_Title", "APU / CPU Fan Tachometer: {0} RPM (PWM Duty: {1}%)") + "\r\n", Fan1Rpm, Fan1Pct);
            FanChannelDescriptor ch1 = (profile != null && profile.HasExplicitSuperIoChannelMap()) ? profile.GetFanChannel(1) : null;
            if (profile != null && profile.UsesSuperIoControl)
            {
                if (ch1 != null && ch1.SuperIoChannel > 0)
                    sb.AppendFormat(Loc.T("Tip_HwChannelSio", "• Hardware Channel: Super I/O Channel {0}") + "\r\n", ch1.SuperIoChannel);
                else
                    sb.AppendLine(Loc.T("Tip_HwSensorIt8613Apu", "• Hardware Sensor: IT8613E Super I/O Register 0x0E/0x19 (High/Low Tachometer Byte)"));
            }
            else
            {
                byte hi = profile != null ? profile.RegFan1Hi : (byte)0x35;
                byte lo = profile != null ? profile.RegFan1Lo : (byte)0x36;
                sb.AppendFormat(Loc.T("Tip_HwSensorEc", "• Hardware Sensor: EC Register 0x{0:X2}/0x{1:X2} (High/Low Tachometer Byte)") + "\r\n", hi, lo);
            }
            sb.AppendFormat(Loc.T("Tip_MinSpinEcMode", "• Minimum Spin Floor: ~{0}% PWM • Active EC Mode: {1}") + "\r\n", FanCurveProfile.ApuMinSpinPct, Mode ?? "Auto");
            if (stats != null && stats.SampleCount > 0 && stats.MaxFan1Rpm > 0)
            {
                sb.AppendLine("────────────────────────────────────────────");
                sb.AppendFormat(Loc.T("Tip_ApuFan_Session", "Session APU Fan (Min / Avg / Peak): {0} RPM / {1:0} RPM / {2} RPM  (Click box to reset)") + "\r\n",
                    stats.MinFan1Rpm < int.MaxValue ? stats.MinFan1Rpm : 0, stats.AvgFan1Rpm, stats.MaxFan1Rpm);
                sb.AppendFormat(Loc.T("Tip_RecentTrend90s", "Recent Trend (~90s): {0}") + "\r\n", stats.GetFan1Sparkline());
            }
            if (ratedMaxRpm > 0)
            {
                sb.AppendFormat(Loc.T("Tip_CalibratedCeiling", "Calibrated Hardware Ceiling: ~{0} RPM") + "\r\n", ratedMaxRpm);
            }
            sb.Append(Loc.T("Tip_Foot_ApuFan", "Left-click to spotlight APU Fan on big graph • Right-click to reset peaks."));
            return sb.ToString();
        }

        public string FormatSysFanTooltip(TelemetrySessionStats stats = null, int ratedMaxRpm = 0, bool hasDualFans = true, DeviceProfile profile = null, string thermalTargetSummary = null, bool isDesktopSystem = false)
        {
            if (!hasDualFans)
            {
                return Loc.T("Tip_SysFan_SingleDisabled", "Single-fan mini PC configuration.\r\nSystem RAM/NVMe secondary fan is disabled.");
            }
            bool desktop = isDesktopSystem || IsDiscreteGpu;
            FanChannelDescriptor ch2 = (profile != null && profile.HasExplicitSuperIoChannelMap()) ? profile.GetFanChannel(2) : null;
            string headerLabel = desktop
                ? ((ch2 != null && !string.IsNullOrEmpty(ch2.Label)) ? (ch2.Label + " Tachometer") : Loc.T("Tip_SysFan_HeaderDesktop", "Chassis / System Fan Tachometer"))
                : Loc.T("Tip_SysFan_HeaderMini", "System RAM / NVMe Fan Tachometer");
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat(Loc.T("Tip_SysFan_Title", "{0}: {1} RPM (PWM Duty: {2}%)") + "\r\n", headerLabel, Fan2Rpm, Fan2Pct);
            if (profile != null && profile.UsesSuperIoControl)
            {
                if (ch2 != null && ch2.SuperIoChannel > 0)
                    sb.AppendFormat(Loc.T("Tip_HwChannelSio", "• Hardware Channel: Super I/O Channel {0}") + "\r\n", ch2.SuperIoChannel);
                else
                    sb.AppendLine(Loc.T("Tip_HwSensorIt8613Sys", "• Hardware Sensor: IT8613E Super I/O Register 0x0F/0x1A (High/Low Tachometer Byte)"));
            }
            else
            {
                byte hi = profile != null ? profile.RegFan2Hi : (byte)0x37;
                byte lo = profile != null ? profile.RegFan2Lo : (byte)0x38;
                sb.AppendFormat(Loc.T("Tip_HwSensorEc", "• Hardware Sensor: EC Register 0x{0:X2}/0x{1:X2} (High/Low Tachometer Byte)") + "\r\n", hi, lo);
            }
            sb.AppendFormat(Loc.T("Tip_MinSpinActiveMode", "• Minimum Spin Floor: ~{0}% PWM • Active Mode: {1}") + "\r\n", FanCurveProfile.SysMinSpinPct, Mode ?? "Auto");
            if (!string.IsNullOrEmpty(thermalTargetSummary))
            {
                sb.AppendFormat(Loc.T("Tip_TempTarget", "• Temperature Target: {0}") + "\r\n", thermalTargetSummary);
            }
            if (stats != null && stats.SampleCount > 0 && stats.MaxFan2Rpm > 0)
            {
                sb.AppendLine("────────────────────────────────────────────");
                sb.AppendFormat(Loc.T("Tip_SysFan_Session", "Session {0} (Min / Avg / Peak): {1} RPM / {2:0} RPM / {3} RPM  (Click box to reset)") + "\r\n",
                    (ch2 != null && !string.IsNullOrEmpty(ch2.Label)) ? ch2.Label : "Sys Fan",
                    stats.MinFan2Rpm < int.MaxValue ? stats.MinFan2Rpm : 0, stats.AvgFan2Rpm, stats.MaxFan2Rpm);
                sb.AppendFormat(Loc.T("Tip_RecentTrend90s", "Recent Trend (~90s): {0}") + "\r\n", stats.GetFan2Sparkline());
            }
            if (ratedMaxRpm > 0)
            {
                sb.AppendFormat(Loc.T("Tip_CalibratedCeiling", "Calibrated Hardware Ceiling: ~{0} RPM") + "\r\n", ratedMaxRpm);
            }
            if (!desktop && NvmeTemp > 0)
            {
                sb.AppendFormat(Loc.T("Tip_SysFan_NvmeCoupling", "• NVMe Thermal Coupling: Active (M.2 Temp: {0}°C)") + "\r\n", NvmeTemp);
            }
            sb.Append(Loc.T("Tip_Foot_SysFan", "Left-click to spotlight on Live Trend • Right-click to reset peaks."));
            return sb.ToString();
        }

        public string FormatExtraFanTooltip(FanChannelReading fan, DeviceProfile profile = null, string thermalTargetSummary = null, bool isDesktopSystem = false)
        {
            StringBuilder sb = new StringBuilder();
            string label = !string.IsNullOrEmpty(fan.Label) ? fan.Label : string.Format("AUX FAN {0}", fan.FanId);
            if (!fan.HasTachometer)
            {
                sb.AppendFormat(Loc.T("Tip_ExtraFan_PwmOnlyTitle", "{0}: PWM-Only Header (Duty: {1}% — RPM Feedback Unavailable)") + "\r\n", label, fan.DutyPct);
                sb.AppendLine(Loc.T("Tip_ExtraFan_PwmOnlyMinDuty", "• Minimum Duty: 30% assumed (spin-up & mechanical stall cannot be verified without tachometer)."));
                sb.AppendLine(Loc.T("Tip_ExtraFan_PwmOnlyStall", "• Stall Guard: Exempted (no tachometer feedback on this hardware header)."));
            }
            else
            {
                sb.AppendFormat(Loc.T("Tip_ExtraFan_TachTitle", "{0} Tachometer: {1} RPM (PWM Duty: {2}%)") + "\r\n", label, fan.Rpm, fan.DutyPct);
            }
            if (fan.SuperIoChannel > 0)
            {
                sb.AppendFormat(Loc.T("Tip_HwChannelSio", "• Hardware Channel: Super I/O Channel {0}") + "\r\n", fan.SuperIoChannel);
            }
            else if (profile != null)
            {
                sb.AppendFormat("• Profile: {0}\r\n", profile.DisplayName);
            }
            sb.AppendFormat(Loc.T("Tip_ExtraFan_ControlState", "• Control State: {0}") + "\r\n",
                !fan.IsWritable
                    ? Loc.T("Tip_ExtraFan_StateReadOnly", "Read-Only Telemetry")
                    : (fan.IsManual ? Loc.T("Tip_ExtraFan_StateManual", "Active Software PWM") : Loc.T("Tip_ExtraFan_StateBios", "Motherboard / BIOS Auto")));
            if (!string.IsNullOrEmpty(thermalTargetSummary))
            {
                sb.AppendFormat(Loc.T("Tip_TempTarget", "• Temperature Target: {0}") + "\r\n", thermalTargetSummary);
            }
            bool desktop = isDesktopSystem || IsDiscreteGpu;
            if (!desktop && StorageMaxTemp > 0)
            {
                sb.AppendFormat(Loc.T("Tip_ExtraFan_StorageCtx", "• Storage Thermal Context: NVMe {0}°C{1}") + "\r\n",
                    NvmeTemp,
                    HddTemp > 0 ? string.Format(" • SATA HDD Max {0}°C ({1} drives)", HddTemp, Math.Max(1, HddDriveCount)) : "");
            }
            return sb.ToString();
        }

        public string FormatNvmeTooltip(TelemetrySessionStats stats = null)
        {
            StringBuilder sb = new StringBuilder();
            if (NvmeDriveCount > 1 || Nvme2Temp > 0)
            {
                sb.AppendFormat(Loc.T("Tip_Nvme_MultiTitle", "NVMe Storage ({0} Drives Detected • ~{1:0.0}W):") + "\r\n", Math.Max(2, NvmeDriveCount), NvmePowerWatts);
                sb.AppendFormat("  • Drive 1 (Slot 1): {0}\r\n", !string.IsNullOrEmpty(NvmeModel) ? NvmeModel : "NVMe SSD 1");
                sb.AppendFormat("    Temp: {0}°C • Health: {1}% ({2}% Wear) • Spare: {3}%\r\n", NvmeTemp, NvmeHealthPct, NvmeWearPct, NvmeAvailableSpare);
                if (NvmeReadMBs > 0.05 || NvmeWriteMBs > 0.05)
                {
                    sb.AppendFormat("    Active Throughput: {0:0.0} MB/s Read • {1:0.0} MB/s Write\r\n", NvmeReadMBs, NvmeWriteMBs);
                }
                sb.AppendFormat("  • Drive 2 (Slot 2): {0}\r\n", !string.IsNullOrEmpty(Nvme2Model) ? Nvme2Model : "NVMe SSD 2");
                sb.AppendFormat("    Temp: {0}°C • Health: {1}%\r\n", Nvme2Temp > 0 ? Nvme2Temp.ToString() : "N/A", Nvme2HealthPct > 0 ? Nvme2HealthPct.ToString() : "N/A");
                if (Nvme2ReadMBs > 0.05 || Nvme2WriteMBs > 0.05)
                {
                    sb.AppendFormat("    Active Throughput: {0:0.0} MB/s Read • {1:0.0} MB/s Write\r\n", Nvme2ReadMBs, Nvme2WriteMBs);
                }
            }
            else
            {
                sb.AppendFormat(Loc.T("Tip_Nvme_SingleTitle", "NVMe Storage: {0}") + "\r\n", !string.IsNullOrEmpty(NvmeModel) ? NvmeModel : "NVMe Solid State Drive");
                sb.AppendFormat(Loc.T("Tip_Nvme_LiveTempPwr", "• Live Composite Temperature: {0} • Estimated Power: ~{1:0.0} W") + "\r\n", NvmeTemp > 0 ? string.Format("{0}°C", NvmeTemp) : "N/A", NvmePowerWatts);
                if (NvmeReadMBs > 0.05 || NvmeWriteMBs > 0.05)
                {
                    sb.AppendFormat(Loc.T("Tip_Nvme_Throughput", "• Real-Time Throughput: {0:0.0} MB/s Read • {1:0.0} MB/s Write{2}") + "\r\n",
                        NvmeReadMBs, NvmeWriteMBs, NvmeQueueDepth > 0 ? string.Format(" (QD: {0})", NvmeQueueDepth) : "");
                }
                sb.AppendFormat(Loc.T("Tip_Nvme_Health", "• Drive Health: {0}% ({1}% Lifetime Wear)") + "\r\n", NvmeHealthPct, NvmeWearPct);
                sb.AppendFormat(Loc.T("Tip_Nvme_Spare", "• Available Spare Blocks: {0}%") + "\r\n", NvmeAvailableSpare);
                sb.AppendFormat(Loc.T("Tip_Nvme_Smart", "• SMART Reliability Status: {0}") + "\r\n",
                    NvmeCritWarning == 0
                        ? Loc.T("Tip_Nvme_SmartHealthy", "Healthy (0x00)")
                        : string.Format(Loc.T("Tip_Nvme_SmartWarn", "WARNING (0x{0:X2})"), NvmeCritWarning));
            }
            if (HddDriveCount > 0 || HddTemp > 0)
            {
                sb.AppendLine("────────────────────────────────────────────");
                sb.AppendFormat(Loc.T("Tip_Nvme_SataArray", "SATA / HDD Array ({0} Drives Detected): Hottest {1}{2}") + "\r\n",
                    Math.Max(1, HddDriveCount),
                    HddTemp > 0 ? string.Format("{0}°C", HddTemp) : "N/A",
                    !string.IsNullOrEmpty(HddHottestModel) ? string.Format(" ({0})", HddHottestModel) : "");
            }
            if (ExtraDriveSummaries != null && ExtraDriveSummaries.Length > 0)
            {
                for (int i = 0; i < ExtraDriveSummaries.Length && i < 10; i++)
                {
                    sb.AppendFormat("  • {0}\r\n", ExtraDriveSummaries[i]);
                }
            }
            if (stats != null && stats.SampleCount > 0 && stats.MaxNvmeTemp > 0)
            {
                sb.AppendLine("────────────────────────────────────────────");
                sb.AppendFormat(Loc.T("Tip_Nvme_Session", "Session NVMe Temp (Min / Avg / Peak): {0}°C / {1:0.0}°C / {2}°C  (Click box to reset)") + "\r\n",
                    stats.MinNvmeTemp < int.MaxValue ? stats.MinNvmeTemp : 0, stats.AvgNvmeTemp, stats.MaxNvmeTemp);
                sb.AppendFormat(Loc.T("Tip_RecentTrend90s", "Recent Trend (~90s): {0}") + "\r\n", stats.GetNvmeSparkline());
            }
            sb.AppendLine("────────────────────────────────────────────");
            sb.Append(Loc.T("Tip_Nvme_Note", "Query Method: Native Windows IOCTL_STORAGE_QUERY_PROPERTY & IOCTL_DISK_PERFORMANCE.\r\nMulti-drive enumeration accommodates multiple M.2 NVMe slots (PhysicalDrive0-3 / C:).\r\nCoupled to Fan 2 (Sys Fan) for proactive M.2 SSD cooling.\r\nLeft-click to spotlight NVMe on the big graph • Right-click to reset peaks."));
            return sb.ToString();
        }

        public string FormatRamTooltip(TelemetrySessionStats stats = null)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat(Loc.T("Tip_Ram_Title", "System Physical Memory: {0:F1} GB Used / {1:F1} GB Total ({2}% Load)") + "\r\n", RamUsedGb, RamTotalGb, RamLoadPct);
            sb.AppendFormat(Loc.T("Tip_Ram_Avail", "• Available Physical RAM: {0:F1} GB") + "\r\n", Math.Max(0.0, RamTotalGb - RamUsedGb));
            int effRamMt = RamSpeedMhz;
            if (effRamMt > 0)
            {
                int baseMclk = effRamMt / 2;
                string standard = baseMclk >= 3200
                    ? string.Format("LPDDR5X-{0}", effRamMt)
                    : (baseMclk >= 2400 ? string.Format("DDR5-{0}", effRamMt) : string.Format("DDR4-{0}", effRamMt));
                if (SystemRamSpeedMt > 0 && IsSystemRamSpeedRatedOnly)
                {
                    sb.AppendFormat(Loc.T("Tip_Ram_SpeedRated", "• Memory Speed (SMBIOS Rated Max — Configured Speed Unavailable): {0} MT/s ({1})") + "\r\n", effRamMt, standard);
                    sb.AppendLine(Loc.T("Tip_Ram_SpeedRatedNote", "  - Note: BIOS/SMBIOS omitted the active configured speed; showing module rated max capability."));
                }
                else
                {
                    sb.AppendFormat(Loc.T("Tip_Ram_Speed", "• Memory Speed (Dual Data Rate): {0} MT/s ({1})") + "\r\n", effRamMt, standard);
                    if (!IsDiscreteGpu || SystemRamSpeedMt <= 0)
                    {
                        sb.AppendFormat(Loc.T("Tip_Ram_BaseClk", "  - Base Memory Clock (PMLOG_CLK_MEMCLK): {0} MHz (Real MCLK • {1} MT/s Dual Data Rate)") + "\r\n", baseMclk, effRamMt);
                    }
                }
            }
            if (DdrStickCount == 2 && DdrTemp1 > 0 && DdrTemp2 > 0)
            {
                string peak1 = (stats != null && stats.MaxDdrTemp1 > 0) ? string.Format(Loc.T("Tip_Ram_PeakSuffix", " • Peak: {0}°C"), stats.MaxDdrTemp1) : "";
                string peak2 = (stats != null && stats.MaxDdrTemp2 > 0) ? string.Format(Loc.T("Tip_Ram_PeakSuffix", " • Peak: {0}°C"), stats.MaxDdrTemp2) : "";
                sb.AppendLine(Loc.T("Tip_Ram_DualHeader", "• DDR5 SPD Hub Temperatures (Dual Stacked SO-DIMMs):"));
                sb.AppendFormat(Loc.T("Tip_Ram_Dimm0", "  - DIMM 0 (Channel A / Bottom Stick): {0}°C (SPD5118 Hub{1})") + "\r\n", DdrTemp1, peak1);
                sb.AppendFormat(Loc.T("Tip_Ram_Dimm1", "  - DIMM 1 (Channel B / Top Stick)   : {0}°C (SPD5118 Hub{1})") + "\r\n", DdrTemp2, peak2);
                sb.AppendFormat(Loc.T("Tip_Ram_Delta", "  - Stack Thermal Differential (ΔT)  : {0}°C") + "\r\n", Math.Abs(DdrTemp1 - DdrTemp2));
            }
            else if (DdrTemp > 0)
            {
                string peak = (stats != null && stats.MaxDdrTemp > 0) ? string.Format(Loc.T("Tip_Ram_PeakSuffix", " • Peak: {0}°C"), stats.MaxDdrTemp) : "";
                string stickWord = DdrStickCount == 1 ? Loc.T("Tip_Ram_SingleWord", "Single") : Loc.T("Tip_Ram_CompositeWord", "Composite");
                sb.AppendFormat(Loc.T("Tip_Ram_SingleSpd", "• DDR5 SPD Hub Temperature: {0}°C ({1} SO-DIMM • JEDEC JESD300 PMIC{2})") + "\r\n", DdrTemp, stickWord, peak);
            }
            if (RamTotalGb > 0)
            {
                int numModules = RamTotalGb >= 32.0 ? 2 : 1;
                double loadWatts = RamPowerWatts;
                sb.AppendFormat(Loc.T("Tip_Ram_EstPower", "• Estimated DDR5 Power: ~{0:F1} W ({1}x SO-DIMMs @ 1.1V JEDEC PMIC)") + "\r\n", loadWatts, numModules);
            }
            if (SocPowerWatts > 0)
            {
                sb.AppendFormat(Loc.T("Tip_Ram_SocPower", "• APU Memory Controller & Fabric (VDD_SOC): {0} W") + "\r\n", SocPowerWatts);
            }
            if (FabricClockMhz > 0)
            {
                sb.AppendFormat(Loc.T("Tip_Ram_Fclk", "• Infinity Fabric Clock (FCLK): {0} MHz ({1})") + "\r\n",
                    FabricClockMhz, IsFabricSynced ? Loc.T("Tip_Ram_FclkSynced", "1:1 Fabric Synchronized") : Loc.T("Tip_Ram_FclkAsync", "Asynchronous"));
            }
            if (stats != null && stats.SampleCount > 0 && stats.MaxRamPowerWatts > 0)
            {
                sb.AppendLine("────────────────────────────────────────────");
                sb.AppendFormat(Loc.T("Tip_Ram_Session", "Session RAM Power (Min / Avg / Peak): ~{0:0.0}W / ~{1:0.0}W / ~{2:0.0}W  (Click box to reset)") + "\r\n",
                    stats.MinRamPowerWatts < double.MaxValue ? stats.MinRamPowerWatts : 0.0, stats.AvgRamPowerWatts, stats.MaxRamPowerWatts);
                sb.AppendFormat(Loc.T("Tip_RecentTrend90s", "Recent Trend (~90s): {0}") + "\r\n", stats.GetRamPowerSparkline());
            }
            sb.AppendLine("────────────────────────────────────────────");
            sb.Append(Loc.T("Tip_Ram_Note", "Query Method: Win32 GlobalMemoryStatusEx (sub-microsecond latency, zero overhead).\r\nNote: Physical RAM sticks use motherboard/on-DIMM PMIC rails without public Win32 shunt sensors;\r\nMemory controller power is tracked by APU SoC rail.\r\nLeft-click to spotlight RAM Power on the big graph • Right-click to reset peaks."));
            return sb.ToString();
        }
    }

    /// <summary>
    /// Tracks session Min / Avg / Peak (Max) telemetry for CPU Temp, iGPU Temp, APU Power, and Fan RPMs,
    /// plus a rolling 120-sample (~3-minute) ring buffer for the Combined Live Telemetry Graph & sparklines.
    /// </summary>
}
