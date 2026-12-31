using System;
using System.Collections.Generic;
using System.Drawing;

namespace MiniFanControl
{
    /// <summary>
    /// Zero-allocation value-type view-model payload for a single dashboard telemetry tile.
    /// Produced on the stack by <see cref="DashboardTelemetryPresenter"/> without WinForms HWNDs or heap churn.
    /// </summary>
    public struct TelemetryTileViewModel
    {
        public string Title;
        public string HeroValue;
        public Color HeroColor;
        public string PeakText;
        public string SubText;
        public string Detail1;
        public string Detail2;
        public Color SubColor;
        public Color Detail2Color;
        public string AccessibleValue;

        public void ApplyTo(TelemetryTileControl tile)
        {
            if (tile == null) return;
            tile.UpdateMetric(Title, HeroValue, HeroColor, PeakText, SubText, Detail1, Detail2,
                SubColor, Detail2Color, AccessibleValue);
        }
    }

    /// <summary>
    /// Pure, HWND-free presenter that formats live <see cref="FanStatus"/> and <see cref="TelemetrySessionStats"/>
    /// into dashboard tile view-models (CPU, GPU/iGPU, RAM, NVMe/HDD, Power/Total Power, Chassis, and FPS).
    /// Enables direct unit testing of desktop vs. Mini PC telemetry formatting without creating WinForms windows.
    /// </summary>
    public static class DashboardTelemetryPresenter
    {
        public static Color ResolveThermalHeroColor(int tempC, int warmThresholdC, int hotThresholdC, Color normalFg, ThemePalette pal)
        {
            if (tempC <= 0 || pal == null || pal.IsHighContrast) return normalFg;
            if (tempC >= hotThresholdC) return pal.Danger;
            if (tempC >= warmThresholdC) return pal.IsXmas ? normalFg : pal.Warning;
            return normalFg;
        }

        public static TelemetryTileViewModel BuildCpuTile(
            FanStatus st,
            TelemetrySessionStats stats,
            bool useFahrenheit,
            ThemePalette pal,
            Color tempFg)
        {
            string tUnit = TelemetrySessionStats.TempUnit(useFahrenheit);
            string cpuValTxt = st.CpuTemp > 0 ? string.Format("{0}{1}", TelemetrySessionStats.ToDisplayTemp(st.CpuTemp, useFahrenheit), tUnit) : "N/A";
            Color cpuHeroFg = ResolveThermalHeroColor(st.CpuTemp, 75, 88, tempFg, pal);
            string cpuPeakTxt = (stats != null && stats.SampleCount > 0 && stats.MaxCpuTemp > 0)
                ? string.Format("▼{0}° ~{1:0}° ▲{2}°",
                    TelemetrySessionStats.ToDisplayTemp(stats.MinCpuTemp, useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp((int)Math.Round(stats.AvgCpuTemp), useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp(stats.MaxCpuTemp, useFahrenheit))
                : "";
            string cpuSubTxt = "";
            if (st.CpuClockMhz > 0 && st.CpuLoadPct >= 0)
                cpuSubTxt = string.Format("{0}% • {1} MHz", st.CpuLoadPct, st.CpuClockMhz);
            else if (st.CpuClockMhz > 0)
                cpuSubTxt = string.Format("{0} MHz", st.CpuClockMhz);
            else if (st.CpuLoadPct > 0)
                cpuSubTxt = string.Format("{0}% Load", st.CpuLoadPct);
            string cpuLoadRange = (stats != null && stats.SampleCount > 0 && stats.MaxCpuLoad > 0)
                ? string.Format("Load ▼{0}% ~{1:0}% ▲{2}%", stats.MinCpuLoad, stats.AvgCpuLoad, stats.MaxCpuLoad)
                : string.Format("Load {0}%", st.CpuLoadPct);
            int effCpuW = st.EffectiveCpuPowerWatts;
            string cpuRailPart = effCpuW > 0
                ? string.Format(st.CpuPackagePowerWatts > 0 ? " • CPU {0}W" : " • CPU ~{0}W", effCpuW)
                : "";
            string cpuDetail2;
            if (st.IsThermalThrottling)
            {
                cpuDetail2 = "⚠ Thermal Throttling Active";
            }
            else if (st.NpuActivityPct > 0 || st.NpuClockMhz > 0)
            {
                cpuDetail2 = string.Format("Tctl/Tdie • NPU {0}% ({1} MHz)", st.NpuActivityPct, st.NpuClockMhz);
            }
            else if (st.VcoreVolts > 0)
            {
                string socPart = st.VsocVolts > 0 ? string.Format(" • VSOC {0:0.00}V", st.VsocVolts) : "";
                cpuDetail2 = string.Format("Tctl/Tdie • Vcore {0:0.00}V{1}", st.VcoreVolts, socPart);
            }
            else
            {
                cpuDetail2 = "Ryzen Package • Tctl/Tdie";
            }
            Color cpuAlertCol = (st.IsThermalThrottling && pal != null) ? pal.Warning : Color.Empty;
            return new TelemetryTileViewModel
            {
                Title = "CPU",
                HeroValue = cpuValTxt,
                HeroColor = cpuHeroFg,
                PeakText = cpuPeakTxt,
                SubText = cpuSubTxt,
                Detail1 = cpuLoadRange + cpuRailPart,
                Detail2 = cpuDetail2,
                SubColor = cpuAlertCol,
                Detail2Color = cpuAlertCol,
                AccessibleValue = string.Format("CPU Temperature: {0}", cpuValTxt)
            };
        }

        public static TelemetryTileViewModel BuildGpuTile(
            FanStatus st,
            TelemetrySessionStats stats,
            bool useFahrenheit,
            string gpuLbl,
            ThemePalette pal,
            Color tempFg)
        {
            string tUnit = TelemetrySessionStats.TempUnit(useFahrenheit);
            string gpuValTxt = st.GpuTemp > 0 ? string.Format("{0}{1}", TelemetrySessionStats.ToDisplayTemp(st.GpuTemp, useFahrenheit), tUnit) : "N/A";
            Color gpuHeroFg = ResolveThermalHeroColor(st.GpuTemp, 70, 84, tempFg, pal);
            string gpuPeakTxt = (stats != null && stats.SampleCount > 0 && stats.MaxGpuTemp > 0)
                ? string.Format("▼{0}° ~{1:0}° ▲{2}°",
                    TelemetrySessionStats.ToDisplayTemp(stats.MinGpuTemp, useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp((int)Math.Round(stats.AvgGpuTemp), useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp(stats.MaxGpuTemp, useFahrenheit))
                : "";
            string gpuSubTxt = st.GfxClockMhz > 0
                ? string.Format("{0}% • {1} MHz", st.GfxActivityPct, st.GfxClockMhz)
                : (st.GfxActivityPct > 0 ? string.Format("{0}% Load", st.GfxActivityPct) : "0% • Idle");
            string gpuDetail1;
            string gpuDetail2;
            if (st.IsDiscreteGpu && (st.GpuHotspotTemp > 0 || st.GpuMemTemp > 0 || st.GpuFanSupported))
            {
                List<string> d1Parts = new List<string>(3);
                if (st.GpuHotspotTemp > 0)
                    d1Parts.Add(string.Format("HS {0}°", TelemetrySessionStats.ToDisplayTemp(st.GpuHotspotTemp, useFahrenheit)));
                if (st.GpuMemTemp > 0)
                    d1Parts.Add(string.Format("VRAM {0}°", TelemetrySessionStats.ToDisplayTemp(st.GpuMemTemp, useFahrenheit)));
                if (st.GpuFanSupported)
                {
                    string pctSuffix = st.GpuFanPct >= 0 ? string.Format(" ({0}%)", st.GpuFanPct) : "";
                    d1Parts.Add(string.Format("Fan {0} RPM{1}", st.GpuFanRpm, pctSuffix));
                }
                gpuDetail1 = string.Join(" • ", d1Parts.ToArray());

                List<string> d2Parts = new List<string>(3);
                int effGpuW = st.EffectiveGpuPowerWatts;
                if (effGpuW > 0) d2Parts.Add(string.Format("GPU {0}W", effGpuW));
                if (st.GfxVoltageMv > 0) d2Parts.Add(string.Format("{0}mV", st.GfxVoltageMv));
                if (!string.IsNullOrEmpty(st.RadeonFeaturesSummary)) d2Parts.Add(st.RadeonFeaturesSummary);
                else if (!string.IsNullOrEmpty(st.RadeonSoftwareVer)) d2Parts.Add("Adrenalin " + st.RadeonSoftwareVer);
                else if (!string.IsNullOrEmpty(st.GpuName)) d2Parts.Add(st.GpuName);
                gpuDetail2 = d2Parts.Count > 0 ? string.Join(" • ", d2Parts.ToArray()) : (st.GpuName ?? "Discrete GPU");
            }
            else
            {
                string gpuLoadRange = (stats != null && stats.SampleCount > 0 && stats.MaxGpuLoad > 0)
                    ? string.Format("Load ▼{0}% ~{1:0}% ▲{2}%", stats.MinGpuLoad, stats.AvgGpuLoad, stats.MaxGpuLoad)
                    : string.Format("Load {0}%", st.GfxActivityPct);
                string gpuExtraPart = st.GpuHotspotTemp > 0
                    ? string.Format(" • HS {0}°", TelemetrySessionStats.ToDisplayTemp(st.GpuHotspotTemp, useFahrenheit))
                    : (st.GfxPowerWatts > 0 ? string.Format(" • GFX ~{0}W", st.GfxPowerWatts) : "");
                string gpuDrvPart = !string.IsNullOrEmpty(st.RadeonSoftwareVer) ? ("Adrenalin " + st.RadeonSoftwareVer) : (!string.IsNullOrEmpty(st.GpuName) ? st.GpuName : "Radeon 780M");
                string gpuFeatPart = !string.IsNullOrEmpty(st.RadeonFeaturesSummary) ? (" • " + st.RadeonFeaturesSummary) : "";
                gpuDetail1 = gpuLoadRange + gpuExtraPart;
                gpuDetail2 = gpuDrvPart + gpuFeatPart;
            }
            return new TelemetryTileViewModel
            {
                Title = gpuLbl,
                HeroValue = gpuValTxt,
                HeroColor = gpuHeroFg,
                PeakText = gpuPeakTxt,
                SubText = gpuSubTxt,
                Detail1 = gpuDetail1,
                Detail2 = gpuDetail2,
                SubColor = Color.Empty,
                Detail2Color = Color.Empty,
                AccessibleValue = string.Format("{0} Temperature: {1}", gpuLbl, gpuValTxt)
            };
        }

        public static TelemetryTileViewModel BuildRamTile(
            FanStatus st,
            TelemetrySessionStats stats,
            bool useFahrenheit,
            DateTime nowUtc,
            ThemePalette pal,
            Color tempFg,
            Color warnRose)
        {
            string tUnit = TelemetrySessionStats.TempUnit(useFahrenheit);
            string ramValTxt = st.DdrTemp > 0
                ? string.Format("{0}{1}", TelemetrySessionStats.ToDisplayTemp(st.DdrTemp, useFahrenheit), tUnit)
                : (st.RamPowerWatts > 0 ? string.Format("~{0:F1}W", st.RamPowerWatts) : ("--" + tUnit));
            Color ramHeroFg = st.DdrTemp > 0 ? ResolveThermalHeroColor(st.DdrTemp, SafetyPolicy.SysAutoOverrideDdrTempC, 75, tempFg, pal) : tempFg;
            string ramPeakTxt = "";
            if (st.DdrTemp > 0 && stats != null && stats.SampleCount > 0 && stats.MaxDdrTemp > 0)
            {
                ramPeakTxt = string.Format("▼{0}° ~{1:0}° ▲{2}°",
                    TelemetrySessionStats.ToDisplayTemp(stats.MinDdrTemp, useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp((int)Math.Round(stats.AvgDdrTemp), useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp(stats.MaxDdrTemp, useFahrenheit));
            }
            else if (stats != null && stats.SampleCount > 0 && stats.MaxRamPowerWatts > 0)
            {
                ramPeakTxt = string.Format("▼{0:F1}W ~{1:F1}W ▲{2:F1}W",
                    stats.MinRamPowerWatts, stats.AvgRamPowerWatts, stats.MaxRamPowerWatts);
            }
            string ramSubTxt = st.RamTotalGb > 0
                ? string.Format("{0:F1}/{1:F1}G ({2}%)", st.RamUsedGb, st.RamTotalGb, st.RamLoadPct)
                : "N/A";
            string ramStickPart = (st.DdrStickCount == 2 && st.DdrTemp1 > 0 && st.DdrTemp2 > 0)
                ? string.Format("Sticks {0}/{1}° Δ{2}°",
                    TelemetrySessionStats.ToDisplayTemp(st.DdrTemp1, useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp(st.DdrTemp2, useFahrenheit),
                    TelemetrySessionStats.ToDisplayTempDelta(st.DdrTempSpread, useFahrenheit))
                : (stats != null && stats.SampleCount > 0 && stats.MaxRamLoad > 0
                    ? string.Format("Load ▼{0}% ▲{1}%", stats.MinRamLoad, stats.MaxRamLoad)
                    : "DDR5");
            string ramPwrPart = st.RamPowerWatts > 0 ? string.Format(" • ~{0:0.0}W", st.RamPowerWatts) : "";
            string ramLoadPkPart = (st.DdrStickCount == 2 && stats != null && stats.MaxRamLoad > 0)
                ? string.Format(" • ▲{0}%", stats.MaxRamLoad)
                : "";
            string ramSpdPart = st.RamSpeedMhz > 0
                ? (st.IsSystemRamSpeedRatedOnly ? string.Format("{0} MT/s (Rated)", st.RamSpeedMhz) : string.Format("{0} MT/s", st.RamSpeedMhz))
                : "DDR5";
            string fclkPart = st.FabricClockMhz > 0
                ? string.Format(" • FCLK {0} MHz{1}", st.FabricClockMhz, st.IsFabricSynced ? " (1:1)" : "")
                : "";
            bool ddrStale = st.IsDdrStale(nowUtc);
            string ramDetail2 = ramSpdPart + fclkPart + (st.IsDdrEstimated ? " [Est]" : (ddrStale ? " [Stale]" : ""));
            Color ramSubCol = (st.RamLoadPct >= 90) ? warnRose : Color.Empty;
            return new TelemetryTileViewModel
            {
                Title = "RAM (DDR5)",
                HeroValue = ramValTxt,
                HeroColor = ramHeroFg,
                PeakText = ramPeakTxt,
                SubText = ramSubTxt,
                Detail1 = ramStickPart + ramPwrPart + ramLoadPkPart,
                Detail2 = ramDetail2,
                SubColor = ramSubCol,
                Detail2Color = Color.Empty,
                AccessibleValue = string.Format("RAM Sensor: {0}", ramValTxt)
            };
        }

        public static TelemetryTileViewModel BuildNvmeTile(
            FanStatus st,
            TelemetrySessionStats stats,
            bool useFahrenheit,
            DateTime nowUtc,
            ThemePalette pal,
            Color tempFg)
        {
            string tUnit = TelemetrySessionStats.TempUnit(useFahrenheit);
            string nvmeValTxt = st.NvmeTemp > 0 ? string.Format("{0}{1}", TelemetrySessionStats.ToDisplayTemp(st.NvmeTemp, useFahrenheit), tUnit) : "N/A";
            Color nvmeFg = ResolveThermalHeroColor(st.NvmeTemp, 58, 70, tempFg, pal);
            string nvmePeakTxt = (stats != null && stats.SampleCount > 0 && stats.MaxNvmeTemp > 0)
                ? string.Format("▼{0}° ~{1:0}° ▲{2}°",
                    TelemetrySessionStats.ToDisplayTemp(stats.MinNvmeTemp, useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp((int)Math.Round(stats.AvgNvmeTemp), useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp(stats.MaxNvmeTemp, useFahrenheit))
                : "";
            string nvmePwrTxt = st.NvmePowerWatts > 0 ? string.Format("~{0:0.0}W", st.NvmePowerWatts) : "";
            string nvmeIoTxt = (st.NvmeReadMBs > 0.1 || st.NvmeWriteMBs > 0.1)
                ? string.Format("{0:0.#}R/{1:0.#}W MB/s", st.NvmeReadMBs, st.NvmeWriteMBs)
                : (st.NvmeTemp > 0 ? "Idle I/O" : "");
            string nvmeSubTxt = (!string.IsNullOrEmpty(nvmePwrTxt) && !string.IsNullOrEmpty(nvmeIoTxt))
                ? (nvmePwrTxt + " • " + nvmeIoTxt)
                : (!string.IsNullOrEmpty(nvmePwrTxt) ? nvmePwrTxt : nvmeIoTxt);
            string nvmeHealthPart = st.NvmeHealthPct > 0 ? string.Format("Health {0}%", st.NvmeHealthPct) : "SMART OK";
            string nvmeQdPart = string.Format(" • QD {0}", st.NvmeQueueDepth);
            string nvmeSsd2Part = st.Nvme2Temp > 0
                ? string.Format(" • SSD2 {0}{1}", TelemetrySessionStats.ToDisplayTemp(st.Nvme2Temp, useFahrenheit), tUnit)
                : "";
            bool nvmeStale = st.IsNvmeStale(nowUtc);
            string nvmeTitle = (st.HddDriveCount > 0 || st.HddTemp > 0) ? "NVMe / HDD" : "NVMe";
            string hddPart = (st.HddTemp > 0)
                ? string.Format(" • HDD {0}{1} ({2})", TelemetrySessionStats.ToDisplayTemp(st.HddTemp, useFahrenheit), tUnit, Math.Max(1, st.HddDriveCount))
                : (st.HddDriveCount > 0 ? string.Format(" • {0} SATA", st.HddDriveCount) : "");
            string nvmeDetail2 = ((st.HddTemp > 0 && st.HddDriveCount > 0)
                ? string.Format("{0} NVMe + {1} SATA (HDD Max {2}{3})", Math.Max(0, st.NvmeDriveCount), st.HddDriveCount, TelemetrySessionStats.ToDisplayTemp(st.HddTemp, useFahrenheit), tUnit)
                : (!string.IsNullOrEmpty(st.NvmeModel) ? st.NvmeModel : "NVMe SSD")) + (nvmeStale ? " [Stale]" : "");
            return new TelemetryTileViewModel
            {
                Title = nvmeTitle,
                HeroValue = nvmeValTxt,
                HeroColor = nvmeFg,
                PeakText = nvmePeakTxt,
                SubText = nvmeSubTxt,
                Detail1 = nvmeHealthPart + nvmeQdPart + nvmeSsd2Part + hddPart,
                Detail2 = nvmeDetail2,
                SubColor = Color.Empty,
                Detail2Color = Color.Empty,
                AccessibleValue = string.Format("Storage Temperature: {0}", nvmeValTxt)
            };
        }

        public static TelemetryTileViewModel BuildPowerTile(
            FanStatus st,
            TelemetrySessionStats stats,
            bool useFahrenheit,
            bool readOnlyMonitor,
            Color tempFg)
        {
            string tUnit = TelemetrySessionStats.TempUnit(useFahrenheit);
            bool desktopPowerTile = st.IsDiscreteGpu;
            int displayPowerW = desktopPowerTile ? st.TotalSystemPowerWatts : st.ApuPowerWatts;
            string pwrTitle = desktopPowerTile ? "TOTAL POWER" : "POWER";
            string pwrValTxt = displayPowerW > 0 ? string.Format("{0}W", displayPowerW) : "--W";
            string pwrPeakTxt = (stats != null && stats.SampleCount > 0 && stats.MaxPowerWatts > 0)
                ? string.Format("▼{0}W ~{1:0}W ▲{2}W", stats.MinPowerWatts, stats.AvgPowerWatts, stats.MaxPowerWatts)
                : "";
            string pwrSubTxt;
            string pwrDetail1;
            string pwrDetail2;
            if (desktopPowerTile)
            {
                int effCpuW = st.EffectiveCpuPowerWatts;
                int effGpuW = st.EffectiveGpuPowerWatts;
                if (effCpuW > 0 && effGpuW > 0)
                    pwrSubTxt = string.Format("CPU {0}W • GPU {1}W", effCpuW, effGpuW);
                else if (effGpuW > 0 && st.ApuPowerLimitWatts > 0)
                    pwrSubTxt = string.Format("GPU {0}W / {1}W", effGpuW, st.ApuPowerLimitWatts);
                else if (effGpuW > 0)
                    pwrSubTxt = string.Format("GPU {0}W", effGpuW);
                else
                    pwrSubTxt = st.VrmTemp > 0 ? string.Format("VRM {0}{1}", TelemetrySessionStats.ToDisplayTemp(st.VrmTemp, useFahrenheit), tUnit) : "System";

                List<string> railParts = new List<string>(3);
                if (st.Rail12V > 0) railParts.Add(string.Format("+12V {0:0.00}V", st.Rail12V));
                if (st.Rail5V > 0) railParts.Add(string.Format("+5V {0:0.00}V", st.Rail5V));
                if (st.Rail33V > 0) railParts.Add(string.Format("+3.3V {0:0.00}V", st.Rail33V));
                if (railParts.Count > 0)
                {
                    pwrDetail1 = string.Join(" • ", railParts.ToArray());
                }
                else
                {
                    double auxW = Math.Max(0.0, st.RamPowerWatts) + Math.Max(0.0, st.NvmePowerWatts);
                    if (effCpuW > 0 && effGpuW > 0)
                        pwrDetail1 = auxW > 0.2
                            ? string.Format("CPU {0}W • GPU {1}W • RAM+SSD ~{2:0.0}W", effCpuW, effGpuW, auxW)
                            : string.Format("CPU {0}W • GPU {1}W", effCpuW, effGpuW);
                    else if (st.VddTdcCurrentAmps > 0.1 || st.VddEdcCurrentAmps > 0.1)
                        pwrDetail1 = st.IsVrmCurrentEstimated
                            ? string.Format("TDC ~{0:0.#}A • EDC ~{1:0.#}A [Est]", st.VddTdcCurrentAmps, st.VddEdcCurrentAmps)
                            : string.Format("TDC {0:0.#}A • EDC {1:0.#}A", st.VddTdcCurrentAmps, st.VddEdcCurrentAmps);
                    else
                        pwrDetail1 = "Estimated Component Power";
                }

                List<string> d2Parts = new List<string>(3);
                if (st.VcoreVolts > 0) d2Parts.Add(string.Format("Vcore {0:0.00}V", st.VcoreVolts));
                if (st.VsocVolts > 0) d2Parts.Add(string.Format("VSOC {0:0.00}V", st.VsocVolts));
                double auxTotalW = Math.Max(0.0, st.RamPowerWatts) + Math.Max(0.0, st.NvmePowerWatts);
                if (d2Parts.Count < 2 && auxTotalW > 0.2)
                    d2Parts.Add(string.Format("RAM+SSD ~{0:0.0}W", auxTotalW));
                if (st.VrmTemp > 0)
                    d2Parts.Add(string.Format("VRM {0}{1}", TelemetrySessionStats.ToDisplayTemp(st.VrmTemp, useFahrenheit), tUnit));
                pwrDetail2 = d2Parts.Count > 0 ? string.Join(" • ", d2Parts.ToArray()) : "CPU + GPU + RAM + NVMe";
            }
            else
            {
                pwrSubTxt = st.ApuPowerLimitWatts > 0
                    ? string.Format("/ {0}W Limit", st.ApuPowerLimitWatts)
                    : (st.VrmTemp > 0 ? string.Format("VRM {0}{1}", TelemetrySessionStats.ToDisplayTemp(st.VrmTemp, useFahrenheit), tUnit) : "Package");
                if (st.HasCoherentApuRailPowerBreakdown)
                {
                    pwrDetail1 = string.Format("CPU {0}W • GFX {1}W • SoC {2}W", st.CpuPowerWatts, st.GfxPowerWatts, st.SocPowerWatts);
                }
                else if (st.CpuPackagePowerWatts > 0 && st.GfxPowerWatts > 0)
                {
                    pwrDetail1 = string.Format("Pkg {0}W (RAPL) • GFX {1}W", st.CpuPackagePowerWatts, st.GfxPowerWatts);
                }
                else if (st.CpuPackagePowerWatts > 0)
                {
                    pwrDetail1 = string.Format("Pkg {0}W (RAPL)", st.CpuPackagePowerWatts);
                }
                else if (st.GfxPowerWatts > 0 && st.ApuPowerWatts > 0)
                {
                    pwrDetail1 = string.Format("Pkg {0}W • GFX {1}W", st.ApuPowerWatts, st.GfxPowerWatts);
                }
                else
                {
                    pwrDetail1 = (st.ApuPowerWatts > 0 && st.ApuPowerLimitWatts > 0
                        ? string.Format("{0}% of {1}W TDP Budget", Math.Min(999, (int)Math.Round(st.ApuPowerWatts * 100.0 / st.ApuPowerLimitWatts)), st.ApuPowerLimitWatts)
                        : (st.IsApuPowerEstimated ? "Estimated TDP Envelope" : (readOnlyMonitor ? "Package / Board Rail" : "APU Package Rail")));
                }
                if (st.VddTdcCurrentAmps > 0.1 || st.VddEdcCurrentAmps > 0.1)
                {
                    string vrmPart = st.VrmTemp > 0 ? string.Format(" • VRM {0}°", TelemetrySessionStats.ToDisplayTemp(st.VrmTemp, useFahrenheit)) : "";
                    pwrDetail2 = st.IsVrmCurrentEstimated
                        ? string.Format("TDC ~{0:0.#}A • EDC ~{1:0.#}A [Est]{2}", st.VddTdcCurrentAmps, st.VddEdcCurrentAmps, vrmPart)
                        : string.Format("TDC {0:0.#}A • EDC {1:0.#}A{2}", st.VddTdcCurrentAmps, st.VddEdcCurrentAmps, vrmPart);
                }
                else if (st.VrmTemp > 0)
                {
                    pwrDetail2 = string.Format("VRM {0}{1}{2}", TelemetrySessionStats.ToDisplayTemp(st.VrmTemp, useFahrenheit), tUnit, st.IsVrmEstimated ? " [Est]" : "");
                }
                else if (st.DcInputVolts > 0.1)
                {
                    pwrDetail2 = string.Format("DC Input Rail {0:0.0}V", st.DcInputVolts);
                }
                else
                {
                    pwrDetail2 = st.PowerSource ?? "AC Power";
                }
            }
            return new TelemetryTileViewModel
            {
                Title = pwrTitle,
                HeroValue = pwrValTxt,
                HeroColor = tempFg,
                PeakText = pwrPeakTxt,
                SubText = pwrSubTxt,
                Detail1 = pwrDetail1,
                Detail2 = pwrDetail2,
                SubColor = Color.Empty,
                Detail2Color = Color.Empty,
                AccessibleValue = string.Format("{0}: {1}", desktopPowerTile ? "Total Power" : "APU Power", pwrValTxt)
            };
        }

        public static TelemetryTileViewModel BuildChassisTile(
            FanStatus st,
            TelemetrySessionStats stats,
            bool useFahrenheit,
            bool desktopChassis,
            ThemePalette pal,
            Color tempFg)
        {
            string tUnit = TelemetrySessionStats.TempUnit(useFahrenheit);
            string ambValTxt = st.AmbientTemp > 0 ? string.Format("{0}{1}", TelemetrySessionStats.ToDisplayTemp(st.AmbientTemp, useFahrenheit), tUnit) : "N/A";
            Color ambHeroFg = ResolveThermalHeroColor(st.AmbientTemp, desktopChassis ? 70 : 45, desktopChassis ? 80 : 55, tempFg, pal);
            string ambPeakTxt = (stats != null && stats.SampleCount > 0 && stats.MaxAmbientTemp > 0)
                ? string.Format("▼{0}° ~{1:0}° ▲{2}°",
                    TelemetrySessionStats.ToDisplayTemp(stats.MinAmbientTemp, useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp((int)Math.Round(stats.AvgAmbientTemp), useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp(stats.MaxAmbientTemp, useFahrenheit))
                : "";
            string ambSubTxt = st.PchTemp > 0
                ? string.Format("PCH {0}{1}", TelemetrySessionStats.ToDisplayTemp(st.PchTemp, useFahrenheit), tUnit)
                : (st.VrmTemp > 0
                    ? string.Format("VRM {0}{1}", TelemetrySessionStats.ToDisplayTemp(st.VrmTemp, useFahrenheit), tUnit)
                    : (st.IsAmbientEstimated ? "Ambient [Est]" : "Board Ambient"));
            string ambDetail1;
            if (st.PchTemp > 0 && st.VrmTemp > 0)
            {
                int vrmPk = (stats != null && stats.MaxVrmTemp > 0) ? stats.MaxVrmTemp : st.VrmTemp;
                int pchPk = (stats != null && stats.MaxPchTemp > 0) ? stats.MaxPchTemp : st.PchTemp;
                ambDetail1 = string.Format("VRM {0}° (▲{1}°) • PCH {2}° (▲{3}°)",
                    TelemetrySessionStats.ToDisplayTemp(st.VrmTemp, useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp(vrmPk, useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp(st.PchTemp, useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp(pchPk, useFahrenheit));
            }
            else if (st.VrmTemp > 0 && stats != null && stats.MaxVrmTemp > 0)
            {
                ambDetail1 = string.Format("VRM ▼{0}° ~{1:0}° ▲{2}°{3}",
                    TelemetrySessionStats.ToDisplayTemp(stats.MinVrmTemp, useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp((int)Math.Round(stats.AvgVrmTemp), useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp(stats.MaxVrmTemp, useFahrenheit),
                    st.IsVrmEstimated ? " [Est]" : "");
            }
            else if (st.CpuTemp > 0 && st.AmbientTemp > 0)
            {
                int delta = Math.Max(0, st.CpuTemp - st.AmbientTemp);
                ambDetail1 = string.Format("CPU Δ+{0}{1} over Ambient", TelemetrySessionStats.ToDisplayTempDelta(delta, useFahrenheit), tUnit);
            }
            else
            {
                ambDetail1 = st.IsAmbientEstimated ? "Modeled Chassis Ambient" : "Motherboard Thermistor";
            }
            string ambDeltaPart = (st.CpuTemp > 0 && st.AmbientTemp > 0)
                ? string.Format(" • CPU Δ+{0}°", TelemetrySessionStats.ToDisplayTempDelta(Math.Max(0, st.CpuTemp - st.AmbientTemp), useFahrenheit))
                : "";
            string ambDcPart = st.DcInputVolts > 0.1 ? string.Format(" • {0:0.0}V DC", st.DcInputVolts) : "";
            string ambDetail2 = (st.IsAmbientEstimated ? "Board Ambient [Est]" : "Board Ambient") + ambDeltaPart + ambDcPart;
            return new TelemetryTileViewModel
            {
                Title = "CHASSIS",
                HeroValue = ambValTxt,
                HeroColor = ambHeroFg,
                PeakText = ambPeakTxt,
                SubText = ambSubTxt,
                Detail1 = ambDetail1,
                Detail2 = ambDetail2,
                SubColor = Color.Empty,
                Detail2Color = Color.Empty,
                AccessibleValue = string.Format("Chassis Ambient Temperature: {0}", ambValTxt)
            };
        }

        public static TelemetryTileViewModel BuildFpsTile(
            FanStatus st,
            TelemetrySessionStats stats,
            Color tempFg,
            Color dimText)
        {
            bool fpsActive = st.RtssFps > 0;
            string fpsValTxt = fpsActive ? string.Format("{0} FPS", st.RtssFps) : "-- FPS";
            string fpsPeakTxt = (stats != null && stats.MaxFps > 0)
                ? string.Format("▼{0} ~{1:0} ▲{2}",
                    stats.MinFps < int.MaxValue ? stats.MinFps : (fpsActive ? st.RtssFps : 0),
                    stats.AvgFps > 0 ? stats.AvgFps : (fpsActive ? st.RtssFps : 0),
                    stats.MaxFps)
                : "";

            string fpsSubTxt;
            Color fpsSubCol = Color.Empty;
            string fpsDetail1;
            string fpsDetail2;

            if (fpsActive)
            {
                double ftMs = st.RtssFrametimeMs > 0 ? st.RtssFrametimeMs : (1000.0 / st.RtssFps);
                fpsSubTxt = !string.IsNullOrEmpty(st.FrameGenSummary)
                    ? string.Format("{0:0.0} ms • {1}", ftMs, st.FrameGenSummary)
                    : string.Format("{0:0.0} ms", ftMs);

                int p1 = st.RtssP1LowFps > 0 ? st.RtssP1LowFps : (stats != null ? stats.P1LowFps : 0);
                int p01 = st.RtssP01LowFps > 0 ? st.RtssP01LowFps : (stats != null ? stats.P01LowFps : 0);
                List<string> d1Parts = new List<string>(3);
                if (p1 > 0) d1Parts.Add(string.Format("1% {0}", p1));
                if (p01 > 0) d1Parts.Add(string.Format("0.1% {0}", p01));
                if (st.DisplayLatencyMs > 0.0) d1Parts.Add(string.Format("Lat {0:0.0}ms", st.DisplayLatencyMs));
                fpsDetail1 = d1Parts.Count > 0
                    ? string.Join(" • ", d1Parts.ToArray())
                    : (stats != null && stats.MaxFrametimeMs > 0.0
                        ? string.Format("FT ▼{0:0.0} ~{1:0.0} ▲{2:0.0} ms",
                            stats.MinFrametimeMs < double.MaxValue ? stats.MinFrametimeMs : ftMs,
                            stats.AvgFrametimeMs > 0.0 ? stats.AvgFrametimeMs : ftMs,
                            stats.MaxFrametimeMs)
                        : "Live Frame Pacing");

                List<string> d2Parts = new List<string>(3);
                if (!string.IsNullOrEmpty(st.RtssProcessName))
                    d2Parts.Add(st.RtssProcessName);
                if (!string.IsNullOrEmpty(st.PresentFlipMode))
                    d2Parts.Add(st.PresentFlipMode);
                if (d2Parts.Count == 0)
                {
                    if (st.RtssRunning && st.EtwLatencyActive) d2Parts.Add("RTSS + Native ETW");
                    else if (st.EtwLatencyActive) d2Parts.Add("Native ETW PresentMon");
                    else if (st.RtssRunning) d2Parts.Add("RTSS Frame Telemetry");
                    else d2Parts.Add("Frame Pacing Telemetry");
                }
                fpsDetail2 = string.Join(" • ", d2Parts.ToArray());
            }
            else
            {
                fpsSubTxt = "Standby";
                fpsSubCol = dimText;
                if (stats != null && stats.MaxFps > 0)
                {
                    List<string> lastParts = new List<string>(3);
                    if (stats.P1LowFps > 0) lastParts.Add(string.Format("1% {0}", stats.P1LowFps));
                    if (stats.P01LowFps > 0) lastParts.Add(string.Format("0.1% {0}", stats.P01LowFps));
                    if (stats.AvgFrametimeMs > 0.0) lastParts.Add(string.Format("Avg {0:0.0}ms", stats.AvgFrametimeMs));
                    fpsDetail1 = lastParts.Count > 0
                        ? ("Last: " + string.Join(" • ", lastParts.ToArray()))
                        : "Session FPS captured";
                }
                else
                {
                    fpsDetail1 = "No active 3D game detected";
                }

                if (st.RtssRunning && st.EtwLatencyActive)
                    fpsDetail2 = "RTSS + Native ETW Ready • Click for Live Perf";
                else if (st.RtssRunning)
                    fpsDetail2 = "RTSS Ready • Click for Live Perf";
                else if (st.EtwLatencyActive)
                    fpsDetail2 = "Native ETW Ready • Click for Live Perf";
                else
                    fpsDetail2 = "Click for Live Perf Graph";
            }

            return new TelemetryTileViewModel
            {
                Title = "FPS",
                HeroValue = fpsValTxt,
                HeroColor = fpsActive ? tempFg : dimText,
                PeakText = fpsPeakTxt,
                SubText = fpsSubTxt,
                Detail1 = fpsDetail1,
                Detail2 = fpsDetail2,
                SubColor = fpsSubCol,
                Detail2Color = Color.Empty,
                AccessibleValue = fpsActive ? string.Format("Frame Rate: {0} FPS", st.RtssFps) : "Frame Rate: Standby"
            };
        }

        public static TelemetryTileViewModel BuildFan1Tile(
            FanStatus st,
            TelemetrySessionStats stats,
            FanChannelDescriptor ch1Desc,
            bool useCpuFanLbl,
            bool readOnlyMonitor,
            bool emergencyThermalActive,
            bool biosAutoActive,
            bool apuManualOverride,
            string apuModeName,
            string pctText,
            Color pctColor,
            Color tempFg,
            Color dimText)
        {
            string f1Title = (ch1Desc != null && !string.IsNullOrEmpty(ch1Desc.Label))
                ? ch1Desc.Label
                : (useCpuFanLbl ? "CPU FAN" : "APU FAN");
            string f1CoolerPrefix = (useCpuFanLbl || st.IsDiscreteGpu) ? "CPU Cooler" : "APU / CPU Cooler";
            string f1ValTxt = (readOnlyMonitor && st.Fan1Rpm == 0) ? "-- RPM" : string.Format("{0} RPM", st.Fan1Rpm);
            string fan1PeakTxt = (stats != null && stats.SampleCount > 0 && stats.MaxFan1Rpm > 0)
                ? string.Format("▼{0} ~{1:0} ▲{2}", stats.MinFan1Rpm, stats.AvgFan1Rpm, stats.MaxFan1Rpm)
                : "";
            string fan1Detail1 = readOnlyMonitor
                ? (f1CoolerPrefix + " • Motherboard Controlled")
                : (emergencyThermalActive
                    ? (f1CoolerPrefix + " • Thermal Throttling")
                    : (biosAutoActive
                        ? (f1CoolerPrefix + " • BIOS Auto (Hands-Off)")
                        : (apuManualOverride
                            ? (f1CoolerPrefix + " • Manual Override")
                            : (st.Fan1Manual == 0 ? (f1CoolerPrefix + " • BIOS Auto") : (f1CoolerPrefix + " • Active Curve")))));
            string fan1Detail2 = readOnlyMonitor ? "Safe Read-Only Mode" : apuModeName;
            return new TelemetryTileViewModel
            {
                Title = f1Title,
                HeroValue = f1ValTxt,
                HeroColor = tempFg,
                PeakText = fan1PeakTxt,
                SubText = pctText,
                Detail1 = fan1Detail1,
                Detail2 = fan1Detail2,
                SubColor = pctColor,
                Detail2Color = readOnlyMonitor ? dimText : tempFg,
                AccessibleValue = string.Format("{0} Speed: {1} RPM", f1Title, st.Fan1Rpm)
            };
        }

        public static TelemetryTileViewModel BuildFan2Tile(
            FanStatus st,
            TelemetrySessionStats stats,
            FanChannelDescriptor ch2Desc,
            bool hasDualFans,
            bool useCpuFanLbl,
            bool readOnlyMonitor,
            bool emergencyThermalActive,
            bool biosAutoActive,
            bool sysManualOverride,
            string sysModeName,
            string pctText,
            Color pctColor,
            Color tempFg,
            Color dimText)
        {
            string f2Title = (ch2Desc != null && !string.IsNullOrEmpty(ch2Desc.Label))
                ? ch2Desc.Label
                : "SYS FAN";
            bool f2ReadOnlyChannel = (ch2Desc != null && !ch2Desc.IsWritable);
            string f2CoolerPrefix = (useCpuFanLbl || st.IsDiscreteGpu) ? "Chassis Fan" : "RAM / NVMe Cooler";
            string f2ValTxt = !hasDualFans ? "N/A" : (st.Fan2Rpm > 0 ? string.Format("{0} RPM", st.Fan2Rpm) : "-- RPM");
            string fan2PeakTxt = (hasDualFans && stats != null && stats.SampleCount > 0 && stats.MaxFan2Rpm > 0)
                ? string.Format("▼{0} ~{1:0} ▲{2}", stats.MinFan2Rpm, stats.AvgFan2Rpm, stats.MaxFan2Rpm)
                : "";
            string fan2Detail1 = !hasDualFans
                ? "Single-Fan Chassis"
                : ((readOnlyMonitor || f2ReadOnlyChannel)
                    ? (f2ReadOnlyChannel ? "Protected Header • Motherboard Controlled" : "System Fan • Motherboard Controlled")
                    : (emergencyThermalActive
                        ? (f2CoolerPrefix + " • Thermal Throttling")
                        : (biosAutoActive
                            ? (f2CoolerPrefix + " • BIOS Auto (Hands-Off)")
                            : (sysManualOverride
                                ? (f2CoolerPrefix + " • Manual Override")
                                : (st.Fan2Manual == 0 ? (f2CoolerPrefix + " • BIOS Auto") : (f2CoolerPrefix + " • Active Curve"))))));
            string fan2Detail2 = !hasDualFans ? "Disabled" : (readOnlyMonitor ? "Safe Read-Only Mode" : (f2ReadOnlyChannel ? "Read-Only (Protected)" : sysModeName));
            return new TelemetryTileViewModel
            {
                Title = f2Title,
                HeroValue = f2ValTxt,
                HeroColor = tempFg,
                PeakText = fan2PeakTxt,
                SubText = pctText,
                Detail1 = fan2Detail1,
                Detail2 = fan2Detail2,
                SubColor = pctColor,
                Detail2Color = (!hasDualFans || readOnlyMonitor || f2ReadOnlyChannel) ? dimText : tempFg,
                AccessibleValue = !hasDualFans ? "System Fan: Disabled" : string.Format("{0} Speed: {1} RPM", f2Title, st.Fan2Rpm)
            };
        }

        public static TelemetryTileViewModel BuildExtraFanTile(
            FanChannelReading ex,
            int fid,
            TelemetrySessionStats stats,
            bool useFahrenheit,
            bool useCpuFanLbl,
            bool readOnlyMonitor,
            bool emergencyThermalActive,
            bool biosAutoActive,
            bool isExManual,
            string exModeName,
            string exTag,
            string exSrcLbl,
            int exSrcTemp,
            ThemePalette pal,
            Color tempFg,
            Color dimText)
        {
            string tUnit = TelemetrySessionStats.TempUnit(useFahrenheit);
            string shortLbl = (!string.IsNullOrEmpty(ex.Label) ? ex.Label : string.Format("FAN {0}", fid)).ToUpperInvariant();
            string heroVal = !ex.HasTachometer
                ? string.Format("{0}% PWM", ex.DutyPct)
                : (ex.Rpm > 0 ? string.Format("{0} RPM", ex.Rpm) : "-- RPM");
            int minR = stats != null ? stats.GetMinExtraFanRpm(fid) : int.MaxValue;
            int maxR = stats != null ? stats.GetMaxExtraFanRpm(fid) : 0;
            double avgR = stats != null ? stats.GetAvgExtraFanRpm(fid) : 0;
            string peakTxt = !ex.HasTachometer
                ? "PWM-Only (No Tach)"
                : ((stats != null && stats.SampleCount > 0 && maxR > 0 && minR < int.MaxValue)
                    ? string.Format("▼{0} ~{1:0} ▲{2}", minR, avgR, maxR)
                    : "");
            string exSrcTag = (!string.IsNullOrEmpty(exSrcLbl) && exSrcTemp > 0)
                ? string.Format(" • {0} {1}{2}", exSrcLbl, TelemetrySessionStats.ToDisplayTemp(exSrcTemp, useFahrenheit), tUnit)
                : "";
            string subTxt = readOnlyMonitor
                ? "Read-Only"
                : (emergencyThermalActive
                    ? "100% (Throttling)"
                    : (biosAutoActive
                        ? "BIOS Auto"
                        : (isExManual
                            ? string.Format("{0}% (Man)", ex.DutyPct)
                            : (!ex.IsManual
                                ? string.Format("Auto ({0}{1})", exTag, exSrcTag)
                                : string.Format("{0}% ({1}{2})", ex.DutyPct, exTag, exSrcTag)))));
            Color subCol = readOnlyMonitor
                ? dimText
                : (emergencyThermalActive
                    ? (pal != null ? pal.Warning : Color.Orange)
                    : (isExManual
                        ? (pal != null ? pal.Accent : Color.DodgerBlue)
                        : (pal != null ? pal.Success : Color.LimeGreen)));
            string roleName = (useCpuFanLbl && ex.Role == FanChannelRole.Aux)
                ? (ex.IsWritable ? "Chassis Fan" : "Protected Header")
                : FanChannelDescriptor.GetDefaultLabel(fid, ex.Role);
            string detail1 = readOnlyMonitor
                ? (roleName + " • Motherboard Controlled")
                : (emergencyThermalActive
                    ? (roleName + " • Thermal Throttling")
                    : (biosAutoActive
                        ? (roleName + " • BIOS Auto")
                        : (isExManual
                            ? (roleName + " • Manual Override")
                            : (!ex.IsManual
                                ? (roleName + " • BIOS Auto")
                                : (roleName + (!ex.HasTachometer ? " • PWM-Only Curve" : " • Active Curve"))))));
            string detail2 = readOnlyMonitor ? "Safe Read-Only Mode" : exModeName;
            return new TelemetryTileViewModel
            {
                Title = shortLbl,
                HeroValue = heroVal,
                HeroColor = tempFg,
                PeakText = peakTxt,
                SubText = subTxt,
                Detail1 = detail1,
                Detail2 = detail2,
                SubColor = subCol,
                Detail2Color = readOnlyMonitor ? dimText : tempFg,
                AccessibleValue = string.Format("{0}: {1}", shortLbl, heroVal)
            };
        }
    }
}
