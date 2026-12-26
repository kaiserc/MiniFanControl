using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MiniFanControl
{
    public struct FanCalibrationProgress
    {
        public int CurrentPass;
        public int TotalPasses;
        public int CurrentStepPct;
        public int ProgressPercent;
        public string PhaseTitle;
        public string LogLine;
        public FanStatus LiveStatus;
    }

    public class ExtraChannelCalibrationResult
    {
        public int FanId;
        public string Label = "";
        public bool HasTachometer = true;
        public bool IsWritable = true;
        public bool SkippedNoTach = false;
        public int BareSpinPct = 28;
        public int MinSpinPct = 30;
        public int MaxRpm = 0;
        public int BaselineRpm = 0;
        public bool SupportsZeroRpm = true;
        public int[] PassMin = new int[0];
    }

    public class FanCalibrationResult
    {
        public static readonly int[] CalibrationSteps = new int[] { 5, 8, 10, 12, 15, 18, 20, 22, 24, 26, 28, 30, 32, 35, 40, 45, 50, 55, 60, 70, 80, 90, 100 };
        public const int CALIBRATION_THERMAL_ABORT_C = 88;
        public const int CALIBRATION_NVME_ABORT_C = 78;
        public const int CALIBRATION_HDD_ABORT_C = 55;
        public const int IDLE_ADVISORY_MAX_CPU_C = 68;
        public const int IDLE_ADVISORY_MAX_POWER_W = 25;
        public const int IDLE_ADVISORY_MAX_DESKTOP_POWER_W = 90;
        public const int IDLE_ADVISORY_MAX_CPU_LOAD_PCT = 35;
        public const int IDLE_ADVISORY_MAX_GPU_LOAD_PCT = 40;
        public const int IDLE_ADVISORY_MAX_NPU_LOAD_PCT = 30;
        public const int IDLE_ADVISORY_MAX_NVME_C = 68;
        public const int IDLE_ADVISORY_MAX_HDD_C = 48;

        public const string ZERO_RPM_TUNING_ADVISORY =
            "Fans will drop to 0 RPM for a short while during calibration to measure their exact motor spin-up floor. " +
            "Close games, benchmarks, and heavy tasks first — fan tuning is safest and most accurate when your PC is idle.";

        /// <summary>
        /// Evaluates current hardware telemetry to determine whether an active/heavy workload or elevated
        /// temperature is present before running fan calibration or Auto-Tune.
        /// </summary>
        public static bool EvaluateTuningLoadAdvisory(FanStatus st, out string summary)
        {
            List<string> reasons = new List<string>(4);

            int idlePowerThresholdW = (st.IsDiscreteGpu || st.ApuPowerLimitWatts >= 120)
                ? Math.Max(IDLE_ADVISORY_MAX_DESKTOP_POWER_W, (int)Math.Round(st.ApuPowerLimitWatts * 0.30))
                : IDLE_ADVISORY_MAX_POWER_W;

            if (st.RtssFps > 0 && !string.IsNullOrEmpty(st.RtssProcessName))
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "Active 3D app ({0})", st.RtssProcessName));
            if (st.CpuTemp >= IDLE_ADVISORY_MAX_CPU_C)
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "CPU {0}°C", st.CpuTemp));
            if (st.ApuPowerWatts >= idlePowerThresholdW)
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "Power {0}W", st.ApuPowerWatts));
            if (st.CpuLoadPct >= IDLE_ADVISORY_MAX_CPU_LOAD_PCT)
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "CPU Load {0}%", st.CpuLoadPct));
            if (st.GfxActivityPct >= IDLE_ADVISORY_MAX_GPU_LOAD_PCT)
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "GPU Load {0}%", st.GfxActivityPct));
            if (st.NpuActivityPct >= IDLE_ADVISORY_MAX_NPU_LOAD_PCT)
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "NPU Load {0}%", st.NpuActivityPct));
            if (st.NvmeTemp >= IDLE_ADVISORY_MAX_NVME_C)
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "NVMe {0}°C", st.NvmeTemp));
            if (st.HddTemp >= IDLE_ADVISORY_MAX_HDD_C)
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "SATA HDD {0}°C", st.HddTemp));

            if (reasons.Count > 0)
            {
                summary = string.Join(", ", reasons.ToArray());
                return true;
            }

            if (st.CpuTemp > 0)
            {
                summary = st.ApuPowerWatts > 0
                    ? string.Format(CultureInfo.InvariantCulture, "CPU {0}°C • {1}W", st.CpuTemp, st.ApuPowerWatts)
                    : string.Format(CultureInfo.InvariantCulture, "CPU {0}°C", st.CpuTemp);
            }
            else
            {
                summary = "System idle";
            }
            return false;
        }

        public bool HasDualFans = true;
        public int TargetFanId = 0; // 0 = All Fans, 1..6 = Single-Channel Target
        public bool WasCanceled = false;
        public bool WasThermalAborted = false;
        public int ThermalAbortTempC = 0;
        public string ThermalAbortReason = "";

        public static bool EvaluateThermalSafetyAbort(FanStatus st, out int abortTempC, out string reason)
        {
            abortTempC = 0;
            reason = "";
            int hotApu = Math.Max(st.CpuTemp, st.GpuTemp);
            if (hotApu >= CALIBRATION_THERMAL_ABORT_C && hotApu <= 115 && hotApu != 127)
            {
                abortTempC = hotApu;
                reason = string.Format(CultureInfo.InvariantCulture, "APU hit {0}°C (>= {1}°C)", hotApu, CALIBRATION_THERMAL_ABORT_C);
                return true;
            }
            if (st.NvmeTemp >= CALIBRATION_NVME_ABORT_C && st.NvmeTemp <= 115 && st.NvmeTemp != 127)
            {
                abortTempC = st.NvmeTemp;
                reason = string.Format(CultureInfo.InvariantCulture, "NVMe SSD hit {0}°C (>= {1}°C)", st.NvmeTemp, CALIBRATION_NVME_ABORT_C);
                return true;
            }
            if (st.HddTemp >= CALIBRATION_HDD_ABORT_C && st.HddTemp <= 90)
            {
                abortTempC = st.HddTemp;
                reason = string.Format(CultureInfo.InvariantCulture, "SATA HDD bay hit {0}°C (>= {1}°C)", st.HddTemp, CALIBRATION_HDD_ABORT_C);
                return true;
            }
            return false;
        }
        public int PassesCompleted = 0;
        public int ApuBareSpinPct = 28;
        public int SysBareSpinPct = 28;
        public int ApuMinSpinPct = 30;
        public int SysMinSpinPct = 30;
        public int ApuMaxRpm = 3150;
        public int SysMaxRpm = 1940;
        public int ApuBaselineRpm = 0;
        public int SysBaselineRpm = 0;
        public bool ApuSupportsZeroRpm = true;
        public bool SysSupportsZeroRpm = true;
        public int[] PassApuMin = new int[0];
        public int[] PassSysMin = new int[0];
        public ExtraChannelCalibrationResult[] ExtraChannels = new ExtraChannelCalibrationResult[0];
        public string CalibratedAt = "";
        public string SummaryReport = "";

        public int DetectedFanCount
        {
            get
            {
                int count = HasDualFans ? 2 : 1;
                if (ExtraChannels != null)
                {
                    for (int i = 0; i < ExtraChannels.Length; i++)
                    {
                        if (ExtraChannels[i] != null && (ExtraChannels[i].MaxRpm >= 250 || ExtraChannels[i].SkippedNoTach))
                            count++;
                    }
                }
                return count;
            }
        }

        private static int ReadExtraFanRpmFromStatus(FanStatus st, int fanId)
        {
            if (st.ExtraFans != null)
            {
                for (int i = 0; i < st.ExtraFans.Length; i++)
                {
                    if (st.ExtraFans[i].FanId == fanId)
                        return st.ExtraFans[i].Rpm;
                }
            }
            if (fanId == 3) return st.Fan3Rpm;
            if (fanId == 4) return st.Fan4Rpm;
            return 0;
        }

        public static bool IsRpmWindowSettled(List<int> window, int maxSpanRpm)
        {
            if (window == null || window.Count < 8)
                return false;
            int minV = window[0];
            int maxV = window[0];
            for (int i = 1; i < window.Count; i++)
            {
                int v = window[i];
                if (v < minV) minV = v;
                if (v > maxV) maxV = v;
            }
            return (maxV - minV) <= maxSpanRpm;
        }

        public static void UpdatePreSpinBaseline(
            int avgRpm,
            int currentPassMin,
            ref int passBaselineRpm,
            ref int overallMinBaselineRpm,
            ref bool canStopToZero)
        {
            if (currentPassMin != 0)
                return;

            // If a heavy-inertia desktop/NAS fan (or quantized 257-RPM tachometer) was still coasting down at the
            // end of Baseline Stop and finishes dropping to 0 RPM (or a lower floor) during early low-PWM steps,
            // lower the baseline before checking spin-up so true spin-up (e.g. 0 -> 257 RPM at 12%) is detected.
            if (avgRpm < passBaselineRpm)
            {
                passBaselineRpm = avgRpm;
                if (avgRpm < overallMinBaselineRpm)
                    overallMinBaselineRpm = avgRpm;
            }
            if (avgRpm == 0)
            {
                canStopToZero = true;
                if (overallMinBaselineRpm > 0)
                    overallMinBaselineRpm = 0;
            }
        }

        public static bool IsSpinUpDetected(int avgRpm, int baselineRpm, int prevStepRpm, int currentPassMin)
        {
            if (currentPassMin != 0)
                return false;

            // Do not falsely mark a fan as "Spin-Up" if it never stopped at baseline AND is still decelerating
            bool coastingDown = (prevStepRpm >= 250 && avgRpm < prevStepRpm - 50);
            if (coastingDown)
                return false;

            // If hardware has a non-zero minimum RPM floor at stop PWM (e.g. ~320 RPM on IT8613E 4-pin blowers),
            // detect the first PWM step where the rotor actively accelerates above its idle floor (+100 RPM).
            if (baselineRpm >= 200)
                return avgRpm >= Math.Max(250, baselineRpm + 100);

            return avgRpm >= 250;
        }

        public static FanCalibrationResult RunCalibration(
            HardwareBackend hw,
            DemoBackend demo,
            bool demoMode,
            int stepDelayMs,
            int numPasses = 1,
            Action<FanCalibrationProgress> onProgress = null,
            Func<bool> checkCanceled = null,
            int targetFanId = 0)
        {
            if (numPasses < 1) numPasses = 1;
            if (numPasses > 5) numPasses = 5;
            if (targetFanId < 0 || targetFanId > 6) targetFanId = 0;

            bool fan1Writable = (demoMode || hw == null || hw.Profile == null
                || hw.Profile.GetFanChannel(1) == null || hw.Profile.GetFanChannel(1).IsWritable);
            bool fan2Writable = (demoMode || hw == null || hw.Profile == null
                || hw.Profile.GetFanChannel(2) == null || hw.Profile.GetFanChannel(2).IsWritable);
            bool sweepApu = (targetFanId == 0 || targetFanId == 1) && fan1Writable;
            bool sweepSys = (targetFanId == 0 || targetFanId == 2) && fan2Writable;

            FanCalibrationResult res = new FanCalibrationResult();
            res.TargetFanId = targetFanId;
            res.PassApuMin = new int[numPasses];
            res.PassSysMin = new int[numPasses];

            // Discover any extra channels (Fan 3..6) on multi-fan NAS profiles or multi-fan Demo Mode.
            // PWM-only channels (HasTachometer == false, e.g. Minisforum N5 PCIe fan) are explicitly marked
            // SkippedNoTach = true so they retain a safe 30% floor without blocking 0-RPM coast-down or failing tach checks.
            List<FanChannelDescriptor> extraDescs = new List<FanChannelDescriptor>();
            FanChannelDescriptor[] rawChannels = null;
            if (demoMode && demo != null && demo.SimulatedFanCount > 2)
                rawChannels = demo.GetSimulatedFanChannels();
            else if (!demoMode && hw != null && hw.Profile != null && hw.Profile.FanCount > 2)
                rawChannels = hw.Profile.GetEffectiveFanChannels();

            if (rawChannels != null)
            {
                for (int i = 0; i < rawChannels.Length; i++)
                {
                    FanChannelDescriptor ch = rawChannels[i];
                    if (ch != null && ch.FanId >= 3 && ch.FanId <= 6 && ch.IsWritable)
                    {
                        if (targetFanId == 0 || targetFanId == ch.FanId)
                            extraDescs.Add(ch);
                    }
                }
            }

            int extraCount = extraDescs.Count;
            res.ExtraChannels = new ExtraChannelCalibrationResult[extraCount];
            int[] extraWorstBare = new int[extraCount];
            int[] extraMaxRpm = new int[extraCount];
            int[] extraMinBaseline = new int[extraCount];
            bool[] extraCanStopZero = new bool[extraCount];
            for (int e = 0; e < extraCount; e++)
            {
                FanChannelDescriptor ch = extraDescs[e];
                res.ExtraChannels[e] = new ExtraChannelCalibrationResult
                {
                    FanId = ch.FanId,
                    Label = !string.IsNullOrEmpty(ch.Label) ? ch.Label : string.Format("Fan {0}", ch.FanId),
                    HasTachometer = ch.HasTachometer,
                    IsWritable = ch.IsWritable,
                    SkippedNoTach = !ch.HasTachometer,
                    BareSpinPct = 28,
                    MinSpinPct = 30,
                    PassMin = new int[numPasses]
                };
                extraMinBaseline[e] = int.MaxValue;
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("======================================================================");
            sb.AppendFormat("  MINIFANCONTROL - FAN CALIBRATION REPORT ({0}-PASS VERIFICATION)\r\n", numPasses);
            sb.AppendLine("======================================================================");

            int worstApuBare = 0;
            int worstSysBare = 0;
            int maxApu = 0;
            int maxSys = 0;
            int minBaselineApu = int.MaxValue;
            int minBaselineSys = int.MaxValue;
            bool apuCanStopToZero = false;
            bool sysCanStopToZero = false;

            int stopPct = (!demoMode && hw != null) ? hw.GetManualStopPct() : 1;
            bool isSuperIo = (!demoMode && hw != null && hw.IsSuperIoControlled);
            bool isNuvoton = (!demoMode && hw != null && hw.IsActiveSuperIoNuvoton);
            bool isAcpiPortIo = (!demoMode && hw != null && !isSuperIo &&
                (hw.AccessMethod == HardwareBackend.EcAccessMethod.PortIo62 || hw.AccessMethod == HardwareBackend.EcAccessMethod.PortIo6C));
            bool polarityAutoFlipped = false;

            string f1LogName = isNuvoton ? "CPU Fan" : "APU Fan";
            string f2LogName = "Sys Fan";
            if (!demoMode && hw != null && hw.Profile != null && hw.Profile.HasExplicitSuperIoChannelMap())
            {
                FanChannelDescriptor d2 = hw.Profile.GetFanChannel(2);
                if (d2 != null && !string.IsNullOrEmpty(d2.Label) && !d2.Label.Equals("SYS FAN", StringComparison.OrdinalIgnoreCase))
                    f2LogName = d2.Label;
            }

            if (!demoMode && stepDelayMs > 0 && stepDelayMs < 5000)
            {
                stepDelayMs = 5000; // Incorporate a 5-second wait before measuring fan speed for rotor stabilization
            }
            int totalUnits = numPasses * (CalibrationSteps.Length + 2);
            int completedUnits = 0;
            // Pace ACPI EC Port I/O (0x62/0x66) at 500ms (2 Hz) instead of 250ms (4 Hz) during real hardware sweeps
            // to minimize contention with Windows ACPI.sys thermal/power queries.
            int tickMs = (isAcpiPortIo && stepDelayMs >= 1000)
                ? 500
                : (stepDelayMs >= 400 ? 250 : Math.Max(10, stepDelayMs / 3));

            try
            {
                for (int pass = 1; pass <= numPasses; pass++)
                {
                    if (checkCanceled != null && checkCanceled())
                    {
                        res.WasCanceled = true;
                        break;
                    }

                    string targetTag = targetFanId == 0 ? "ALL FANS" : string.Format("SINGLE FAN #{0}", targetFanId);
                    string passHeader = string.Format("--- PASS {0} OF {1} [{2}] (Spin-Down to {3}% Stop + {4}-Step Sweep) ---", pass, numPasses, targetTag, stopPct, CalibrationSteps.Length);
                    sb.AppendLine(passHeader);
                    EmitProgress(onProgress, pass, numPasses, 0, CalcPct(completedUnits, totalUnits),
                        string.Format("Pass {0}/{1} • Stopping fans ({2}% PWM coast-down)...", pass, numPasses, stopPct),
                        passHeader, new FanStatus());

                    // 0. Optional pre-pass thermal cooldown: if APU is already warm (>= 72°C) when starting
                    // a pass, pulse 100% PWM briefly so spin-down + low-PWM steps have safe thermal headroom.
                    if (!demoMode && hw != null && stepDelayMs > 0)
                    {
                        FanStatus preSt = hw.GetStatus();
                        int startHotTemp = Math.Max(preSt.CpuTemp, preSt.GpuTemp);
                        if (startHotTemp >= 72 && startHotTemp <= 115 && startHotTemp != 127)
                        {
                            if (fan1Writable) hw.SetFan(1, 100);
                            if (fan2Writable) hw.SetFan(2, 100);
                            for (int e = 0; e < extraCount; e++) hw.SetFan(extraDescs[e].FanId, 100);
                            int elapsedCool = 0;
                            int curHot = startHotTemp;
                            while (elapsedCool < 12000 && curHot > 65)
                            {
                                if (checkCanceled != null && checkCanceled()) { res.WasCanceled = true; break; }
                                Thread.Sleep(tickMs);
                                elapsedCool += tickMs;
                                preSt = hw.GetStatus();
                                curHot = Math.Max(preSt.CpuTemp, preSt.GpuTemp);
                                EmitProgress(onProgress, pass, numPasses, 100, CalcPct(completedUnits, totalUnits),
                                    string.Format("Pass {0}/{1} • Pre-cooling hot APU ({2}°C -> ≤65°C, {3:0.0}s)...",
                                        pass, numPasses, curHot, elapsedCool / 1000.0),
                                    null, preSt);
                            }
                            if (res.WasCanceled) break;
                            string coolMsg = string.Format("  [Pass {0}] Pre-Cool (100% PWM) -> APU {1}°C -> {2}°C (in {3:0.0}s)",
                                pass, startHotTemp, curHot, elapsedCool / 1000.0);
                            sb.AppendLine(coolMsg);
                            EmitProgress(onProgress, pass, numPasses, 100, CalcPct(completedUnits, totalUnits),
                                string.Format("Pass {0}/{1} • Pre-cool complete ({2}°C), starting spin-down...", pass, numPasses, curHot),
                                coolMsg, preSt);
                        }
                    }

                    // 1. Command lowest manual stop (0% on Super I/O IT8613E, 1% / 0x81 on ACPI EC) and wait for coast-down.
                    // Reset tachometer debounce state so 0 RPM coast-down detection has zero filter lag on any EC/Super I/O.
                    HardwareBackend.ResetTachometerFilterState();
                    if (demoMode)
                    {
                        if (sweepApu) demo.SetFan(1, 1);
                        if (sweepSys) demo.SetFan(2, 1);
                        for (int e = 0; e < extraCount; e++)
                        {
                            if (extraDescs[e].HasTachometer) demo.SetFan(extraDescs[e].FanId, 1);
                        }
                    }
                    else
                    {
                        if (sweepApu) hw.SetFan(1, stopPct);
                        if (sweepSys)
                        {
                            if (sweepApu && isAcpiPortIo && stepDelayMs >= 1000) Thread.Sleep(15);
                            hw.SetFan(2, stopPct);
                        }
                        for (int e = 0; e < extraCount; e++)
                        {
                            if (!extraDescs[e].HasTachometer) continue;
                            if (isAcpiPortIo && stepDelayMs >= 1000) Thread.Sleep(15);
                            hw.SetFan(extraDescs[e].FanId, stopPct);
                        }
                    }

                    int maxSpinDownMs = stepDelayMs > 0
                        ? (demoMode && stepDelayMs < 500 ? stepDelayMs * 2 : Math.Max(stepDelayMs * 7, 35000))
                        : 0;
                    // Desktop Nuvoton boards (e.g. MSI NCT6687D-R with quantized 257-RPM tach buckets & heavy 120-140mm fans)
                    // can sit at 257 RPM for 3-4s while coasting down to 0 RPM; wait >= 11s & 4.0s flat before calling a plateau.
                    int minPlateauWaitMs = isNuvoton ? 11000 : (isSuperIo ? 5000 : 12000);
                    int plateauWindowSamples = isNuvoton ? 16 : 10;
                    int maxPlateauSpanRpm = isSuperIo ? 20 : 15;

                    int elapsedSpinDown = 0;
                    int zeroConsecutive = 0;
                    int lastKeepAliveMs = 0;
                    List<int> recentF1 = new List<int>();
                    List<int> recentF2 = new List<int>();
                    List<int>[] recentExtra = new List<int>[extraCount];
                    for (int e = 0; e < extraCount; e++) recentExtra[e] = new List<int>();
                    FanStatus lastSt = demoMode ? demo.GetStatus() : hw.GetStatus();

                    while (elapsedSpinDown < maxSpinDownMs)
                    {
                        if (checkCanceled != null && checkCanceled()) { res.WasCanceled = true; break; }
                        Thread.Sleep(tickMs);
                        elapsedSpinDown += tickMs;

                        // Re-assert manual stop periodically (5s on ACPI EC Port I/O, 2s on MMIO/Super I/O) only while rotors are still spinning
                        int keepAliveIntervalMs = isAcpiPortIo ? 5000 : 2000;
                        bool anyExtraSpinning = false;
                        for (int e = 0; e < extraCount; e++)
                        {
                            if (extraDescs[e].HasTachometer && ReadExtraFanRpmFromStatus(lastSt, extraDescs[e].FanId) > 0)
                            {
                                anyExtraSpinning = true;
                                break;
                            }
                        }
                        if (!demoMode && elapsedSpinDown - lastKeepAliveMs >= keepAliveIntervalMs && ((sweepApu && lastSt.Fan1Rpm > 0) || (sweepSys && lastSt.Fan2Rpm > 0) || anyExtraSpinning))
                        {
                            if (sweepApu) hw.SetFan(1, stopPct);
                            if (sweepSys)
                            {
                                if (sweepApu && isAcpiPortIo && stepDelayMs >= 1000) Thread.Sleep(15);
                                hw.SetFan(2, stopPct);
                            }
                            for (int e = 0; e < extraCount; e++)
                            {
                                if (!extraDescs[e].HasTachometer) continue;
                                if (isAcpiPortIo && stepDelayMs >= 1000) Thread.Sleep(15);
                                hw.SetFan(extraDescs[e].FanId, stopPct);
                            }
                            lastKeepAliveMs = elapsedSpinDown;
                        }

                        lastSt = demoMode ? demo.GetStatus() : hw.GetStatus();
                        int abortTemp;
                        string abortReason;
                        if (EvaluateThermalSafetyAbort(lastSt, out abortTemp, out abortReason))
                        {
                            res.WasThermalAborted = true;
                            res.ThermalAbortTempC = abortTemp;
                            res.ThermalAbortReason = abortReason;
                            if (demoMode)
                            {
                                demo.SetFan(1, 100);
                                demo.SetFan(2, 100);
                                for (int e = 0; e < extraCount; e++) demo.SetFan(extraDescs[e].FanId, 100);
                            }
                            else
                            {
                                hw.SetFan(1, 100);
                                hw.SetFan(2, 100);
                                for (int e = 0; e < extraCount; e++) hw.SetFan(extraDescs[e].FanId, 100);
                            }
                            break;
                        }
                        if (sweepApu && lastSt.Fan1Rpm == 0) apuCanStopToZero = true;
                        if (sweepSys && lastSt.Fan2Rpm == 0) sysCanStopToZero = true;

                        if (sweepApu) { recentF1.Add(lastSt.Fan1Rpm); if (recentF1.Count > plateauWindowSamples) recentF1.RemoveAt(0); }
                        if (sweepSys) { recentF2.Add(lastSt.Fan2Rpm); if (recentF2.Count > plateauWindowSamples) recentF2.RemoveAt(0); }

                        bool allExtraZero = true;
                        for (int e = 0; e < extraCount; e++)
                        {
                            if (!extraDescs[e].HasTachometer) continue;
                            int exRpm = ReadExtraFanRpmFromStatus(lastSt, extraDescs[e].FanId);
                            if (exRpm == 0) extraCanStopZero[e] = true;
                            else allExtraZero = false;
                            recentExtra[e].Add(exRpm);
                            if (recentExtra[e].Count > plateauWindowSamples) recentExtra[e].RemoveAt(0);
                        }

                        bool apuZeroOrUntargeted = (!sweepApu || lastSt.Fan1Rpm == 0);
                        bool sysZeroOrUntargeted = (!sweepSys || lastSt.Fan2Rpm == 0);
                        if (apuZeroOrUntargeted && sysZeroOrUntargeted && allExtraZero)
                        {
                            zeroConsecutive++;
                            if (zeroConsecutive >= 4) // Confirmed 0 RPM on all targeted tach-equipped fans for ~1 second
                                break;
                        }
                        else
                        {
                            zeroConsecutive = 0;

                            // If hardware has a non-zero minimum floor (e.g. ~320 RPM on 4-pin Super I/O blowers),
                            // exit as soon as RPMs are completely flat over the plateau window once past minPlateauWaitMs
                            // (5s on ITE Super I/O, 11s on quantized Nuvoton desktop boards, 12s on slow-slewing ACPI EC).
                            int refWinCount = sweepApu ? recentF1.Count : (sweepSys ? recentF2.Count : (extraCount > 0 ? recentExtra[0].Count : 0));
                            if (!demoMode && elapsedSpinDown >= minPlateauWaitMs && refWinCount >= plateauWindowSamples)
                            {
                                bool f1Settled = !sweepApu || (lastSt.Fan1Rpm == 0) || (!apuCanStopToZero && IsRpmWindowSettled(recentF1, maxPlateauSpanRpm));
                                bool f2Settled = !sweepSys || (lastSt.Fan2Rpm == 0) || (!sysCanStopToZero && IsRpmWindowSettled(recentF2, maxPlateauSpanRpm));
                                bool exSettled = true;
                                for (int e = 0; e < extraCount; e++)
                                {
                                    if (!extraDescs[e].HasTachometer) continue;
                                    int exRpm = ReadExtraFanRpmFromStatus(lastSt, extraDescs[e].FanId);
                                    if (!(exRpm == 0 || (!extraCanStopZero[e] && IsRpmWindowSettled(recentExtra[e], maxPlateauSpanRpm))))
                                    {
                                        exSettled = false;
                                        break;
                                    }
                                }
                                if (f1Settled && f2Settled && exSettled)
                                    break;
                            }
                        }

                        EmitProgress(onProgress, pass, numPasses, 0, CalcPct(completedUnits + 1, totalUnits),
                            string.Format("Pass {0}/{1} • Coasting at {2}% PWM ({6}: {3} RPM, {7}: {4} RPM, {5:0.0}s)...",
                                pass, numPasses, stopPct, lastSt.Fan1Rpm, lastSt.Fan2Rpm, elapsedSpinDown / 1000.0, f1LogName, f2LogName),
                            null, lastSt);
                    }

                    if (res.WasCanceled || res.WasThermalAborted) break;
                    completedUnits += 2;

                    int baseApuRpm = lastSt.Fan1Rpm;
                    int baseSysRpm = lastSt.Fan2Rpm;
                    if (baseApuRpm < minBaselineApu) minBaselineApu = baseApuRpm;
                    if (baseSysRpm < minBaselineSys) minBaselineSys = baseSysRpm;

                    int[] baseExtraRpm = new int[extraCount];
                    int[] passExtraMin = new int[extraCount];
                    int[] prevStepExtraRpm = new int[extraCount];
                    StringBuilder extraBaseSb = new StringBuilder();
                    for (int e = 0; e < extraCount; e++)
                    {
                        if (!extraDescs[e].HasTachometer)
                        {
                            extraBaseSb.AppendFormat(" | {0}: PWM-Only (Skip)", res.ExtraChannels[e].Label);
                            continue;
                        }
                        int bRpm = ReadExtraFanRpmFromStatus(lastSt, extraDescs[e].FanId);
                        baseExtraRpm[e] = bRpm;
                        prevStepExtraRpm[e] = bRpm;
                        if (bRpm < extraMinBaseline[e]) extraMinBaseline[e] = bRpm;
                        extraBaseSb.AppendFormat(" | {0}: {1,4} RPM", res.ExtraChannels[e].Label, bRpm);
                    }

                    string spinDownMsg = string.Format("  [Pass {0}] Baseline Stop ({1}% PWM) -> {6}: {2,4} RPM | {7}: {3,4} RPM{4} (after {5:0.0}s)",
                        pass, stopPct, baseApuRpm, baseSysRpm, extraBaseSb.ToString(), elapsedSpinDown / 1000.0, f1LogName, f2LogName);
                    sb.AppendLine(spinDownMsg);
                    string baselineReadyMsg = (baseApuRpm == 0 && baseSysRpm == 0)
                        ? string.Format("Pass {0}/{1} • 0 RPM baseline ready", pass, numPasses)
                        : string.Format("Pass {0}/{1} • Baseline floor ready ({4}: {2} RPM, {5}: {3} RPM)", pass, numPasses, baseApuRpm, baseSysRpm, f1LogName, f2LogName);
                    EmitProgress(onProgress, pass, numPasses, stopPct, CalcPct(completedUnits, totalUnits),
                        baselineReadyMsg,
                        spinDownMsg, lastSt);

                    int passApuMin = 0;
                    int passSysMin = 0;
                    int prevStepApuRpm = baseApuRpm;
                    int prevStepSysRpm = baseSysRpm;
                    bool restartPassForPolarity = false;

                    // 2. Step through CalibrationSteps (12%..100%) with stabilization polling
                    for (int sIdx = 0; sIdx < CalibrationSteps.Length; sIdx++)
                    {
                        if (checkCanceled != null && checkCanceled()) { res.WasCanceled = true; break; }

                        int pct = CalibrationSteps[sIdx];
                        if (demoMode)
                        {
                            if (sweepApu) demo.SetFan(1, pct);
                            if (sweepSys) demo.SetFan(2, pct);
                            for (int e = 0; e < extraCount; e++)
                            {
                                if (extraDescs[e].HasTachometer) demo.SetFan(extraDescs[e].FanId, pct);
                            }
                        }
                        else
                        {
                            if (sweepApu) hw.SetFan(1, pct);
                            if (sweepSys)
                            {
                                if (sweepApu && isAcpiPortIo && stepDelayMs >= 1000) Thread.Sleep(15);
                                hw.SetFan(2, pct);
                            }
                            for (int e = 0; e < extraCount; e++)
                            {
                                if (!extraDescs[e].HasTachometer) continue;
                                if (isAcpiPortIo && stepDelayMs >= 1000) Thread.Sleep(15);
                                hw.SetFan(extraDescs[e].FanId, pct);
                            }
                        }

                        int elapsedStep = 0;
                        List<int> f1Samples = new List<int>();
                        List<int> f2Samples = new List<int>();
                        List<int>[] extraSamples = new List<int>[extraCount];
                        for (int e = 0; e < extraCount; e++) extraSamples[e] = new List<int>();

                        if (stepDelayMs <= 0)
                        {
                            lastSt = demoMode ? demo.GetStatus() : hw.GetStatus();
                            int quickAbortTemp;
                            string quickAbortReason;
                            if (EvaluateThermalSafetyAbort(lastSt, out quickAbortTemp, out quickAbortReason))
                            {
                                res.WasThermalAborted = true;
                                res.ThermalAbortTempC = quickAbortTemp;
                                res.ThermalAbortReason = quickAbortReason;
                                if (demoMode)
                                {
                                    demo.SetFan(1, 100);
                                    demo.SetFan(2, 100);
                                    for (int e = 0; e < extraCount; e++) demo.SetFan(extraDescs[e].FanId, 100);
                                }
                                else
                                {
                                    hw.SetFan(1, 100);
                                    hw.SetFan(2, 100);
                                    for (int e = 0; e < extraCount; e++) hw.SetFan(extraDescs[e].FanId, 100);
                                }
                                break;
                            }
                            f1Samples.Add(lastSt.Fan1Rpm);
                            f2Samples.Add(lastSt.Fan2Rpm);
                            for (int e = 0; e < extraCount; e++)
                            {
                                if (extraDescs[e].HasTachometer)
                                    extraSamples[e].Add(ReadExtraFanRpmFromStatus(lastSt, extraDescs[e].FanId));
                            }
                        }
                        else
                        {
                            int targetStepMs = stepDelayMs;
                            // Allow longer settle on 100% (up to +8s) and intermediate steps (+3s, or +5s for heavy-inertia 120mm NAS fans)
                            // to accommodate both fast Super I/O blowers, large NAS bay rotors, and slow-slewing EC firmware.
                            int maxExtraSettleMs = (!demoMode && stepDelayMs >= 1000) ? (pct >= 100 ? 8000 : (extraCount > 0 ? 5000 : 3000)) : 0;
                            Queue<int> f1SlewWindow = new Queue<int>();
                            Queue<int> f2SlewWindow = new Queue<int>();
                            Queue<int>[] extraSlewWindows = new Queue<int>[extraCount];
                            f1SlewWindow.Enqueue(lastSt.Fan1Rpm);
                            f2SlewWindow.Enqueue(lastSt.Fan2Rpm);
                            for (int e = 0; e < extraCount; e++)
                            {
                                extraSlewWindows[e] = new Queue<int>();
                                if (extraDescs[e].HasTachometer)
                                    extraSlewWindows[e].Enqueue(ReadExtraFanRpmFromStatus(lastSt, extraDescs[e].FanId));
                            }

                            while (elapsedStep < targetStepMs)
                            {
                                if (checkCanceled != null && checkCanceled()) { res.WasCanceled = true; break; }
                                int sleepChunk = Math.Min(tickMs, targetStepMs - elapsedStep);
                                Thread.Sleep(sleepChunk);
                                elapsedStep += sleepChunk;

                                lastSt = demoMode ? demo.GetStatus() : hw.GetStatus();
                                int stepAbortTemp;
                                string stepAbortReason;
                                if (EvaluateThermalSafetyAbort(lastSt, out stepAbortTemp, out stepAbortReason))
                                {
                                    res.WasThermalAborted = true;
                                    res.ThermalAbortTempC = stepAbortTemp;
                                    res.ThermalAbortReason = stepAbortReason;
                                    if (demoMode)
                                    {
                                        demo.SetFan(1, 100);
                                        demo.SetFan(2, 100);
                                        for (int e = 0; e < extraCount; e++) demo.SetFan(extraDescs[e].FanId, 100);
                                    }
                                    else
                                    {
                                        hw.SetFan(1, 100);
                                        hw.SetFan(2, 100);
                                        for (int e = 0; e < extraCount; e++) hw.SetFan(extraDescs[e].FanId, 100);
                                    }
                                    break;
                                }

                                f1SlewWindow.Enqueue(lastSt.Fan1Rpm);
                                f2SlewWindow.Enqueue(lastSt.Fan2Rpm);
                                while (f1SlewWindow.Count > 5) f1SlewWindow.Dequeue(); // ~1.0s window at 250ms tick
                                while (f2SlewWindow.Count > 5) f2SlewWindow.Dequeue();
                                for (int e = 0; e < extraCount; e++)
                                {
                                    if (!extraDescs[e].HasTachometer) continue;
                                    extraSlewWindows[e].Enqueue(ReadExtraFanRpmFromStatus(lastSt, extraDescs[e].FanId));
                                    while (extraSlewWindows[e].Count > 5) extraSlewWindows[e].Dequeue();
                                }

                                // If at the end of the nominal step window any targeted rotor (including heavy 120mm NAS fans)
                                // is still accelerating/decelerating (> 40 RPM change over the last ~1.0 second), extend stabilization.
                                if (maxExtraSettleMs > 0 && elapsedStep >= targetStepMs && targetStepMs < stepDelayMs + maxExtraSettleMs)
                                {
                                    bool f1Moving = (sweepApu && f1SlewWindow.Count >= 4 && Math.Abs(lastSt.Fan1Rpm - f1SlewWindow.Peek()) > 40);
                                    bool f2Moving = (sweepSys && f2SlewWindow.Count >= 4 && Math.Abs(lastSt.Fan2Rpm - f2SlewWindow.Peek()) > 40);
                                    bool exMoving = false;
                                    for (int e = 0; e < extraCount; e++)
                                    {
                                        if (!extraDescs[e].HasTachometer) continue;
                                        int curExRpm = ReadExtraFanRpmFromStatus(lastSt, extraDescs[e].FanId);
                                        if (extraSlewWindows[e].Count >= 4 && Math.Abs(curExRpm - extraSlewWindows[e].Peek()) > 40)
                                        {
                                            exMoving = true;
                                            break;
                                        }
                                    }
                                    if (f1Moving || f2Moving || exMoving)
                                    {
                                        targetStepMs += tickMs * 2;
                                        f1Samples.Clear();
                                        f2Samples.Clear();
                                        for (int e = 0; e < extraCount; e++) extraSamples[e].Clear();
                                    }
                                }

                                // Collect readings during the final stabilization window (50% on 2 Hz ACPI EC Port I/O so trimmed mean gets >=5 samples, 35% otherwise)
                                int sampleStartPct = isAcpiPortIo ? 50 : 65;
                                if (elapsedStep >= (targetStepMs * sampleStartPct) / 100 || elapsedStep >= targetStepMs)
                                {
                                    f1Samples.Add(lastSt.Fan1Rpm);
                                    f2Samples.Add(lastSt.Fan2Rpm);
                                    for (int e = 0; e < extraCount; e++)
                                    {
                                        if (extraDescs[e].HasTachometer)
                                            extraSamples[e].Add(ReadExtraFanRpmFromStatus(lastSt, extraDescs[e].FanId));
                                    }
                                }

                                double remSec = Math.Max(0.0, (targetStepMs - elapsedStep) / 1000.0);
                                EmitProgress(onProgress, pass, numPasses, pct, CalcPct(completedUnits, totalUnits),
                                    string.Format("Pass {0}/{1} • Testing {2}% PWM (stabilizing {3:0.0}s left — {5}: {4} RPM)",
                                        pass, numPasses, pct, remSec, lastSt.Fan1Rpm, f1LogName),
                                    null, lastSt);
                            }
                        }

                        if (res.WasCanceled || res.WasThermalAborted) break;
                        completedUnits++;

                        int avgF1 = ComputeRobustStepRpm(f1Samples, lastSt.Fan1Rpm);
                        int avgF2 = ComputeRobustStepRpm(f2Samples, lastSt.Fan2Rpm);

                        // Safety net: if an ITE Super I/O board responds inversely (0% = high speed >= 2000 RPM,
                        // and increasing PWM drops RPM by >= 350), flip polarity automatically and restart Pass 1.
                        if (!demoMode && isSuperIo && (hw == null || !hw.IsActiveSuperIoNuvoton) && !polarityAutoFlipped && pass == 1 && sIdx <= 2 &&
                            baseApuRpm >= 2000 && avgF1 > 0 && avgF1 <= baseApuRpm - 350)
                        {
                            polarityAutoFlipped = true;
                            hw.SetSuperIoPolarityOverride(!hw.IsSuperIoPwmInverted());
                            minBaselineApu = int.MaxValue;
                            minBaselineSys = int.MaxValue;
                            maxApu = 0;
                            maxSys = 0;
                            completedUnits = 0;
                            string flipMsg = string.Format("  [!] Inverted Super I/O PWM detected ({0}%={1} RPM -> {2}%={3} RPM) — auto-flipping polarity & restarting Pass 1!",
                                stopPct, baseApuRpm, pct, avgF1);
                            sb.AppendLine(flipMsg);
                            EmitProgress(onProgress, pass, numPasses, 0, 0,
                                "Inverted PWM polarity detected — auto-correcting & restarting Pass 1...",
                                flipMsg, lastSt);
                            restartPassForPolarity = true;
                            break;
                        }

                        // Refine pre-spin baseline if a heavy-inertia rotor was still coasting down at Baseline Stop
                        // and finishes dropping to 0 RPM (or a lower floor) during early low-PWM steps.
                        UpdatePreSpinBaseline(avgF1, passApuMin, ref baseApuRpm, ref minBaselineApu, ref apuCanStopToZero);
                        UpdatePreSpinBaseline(avgF2, passSysMin, ref baseSysRpm, ref minBaselineSys, ref sysCanStopToZero);

                        bool apuJustSpun = IsSpinUpDetected(avgF1, baseApuRpm, prevStepApuRpm, passApuMin);
                        bool sysJustSpun = IsSpinUpDetected(avgF2, baseSysRpm, prevStepSysRpm, passSysMin);

                        prevStepApuRpm = avgF1;
                        prevStepSysRpm = avgF2;

                        if (apuJustSpun) passApuMin = pct;
                        if (sysJustSpun) passSysMin = pct;
                        if (avgF1 > maxApu) maxApu = avgF1;
                        if (avgF2 > maxSys) maxSys = avgF2;

                        string note = "";
                        string apuTag = baseApuRpm >= 200 ? "Ramp-Up" : "Spin-Up";
                        string sysTag = baseSysRpm >= 200 ? "Ramp-Up" : "Spin-Up";
                        if (apuJustSpun && sysJustSpun) note = string.Format("  <-- {0} & {1} {2}!", f1LogName, f2LogName, apuTag);
                        else if (apuJustSpun) note = string.Format("  <-- {0} {1}!", f1LogName, apuTag);
                        else if (sysJustSpun) note = string.Format("  <-- {0} {1}!", f2LogName, sysTag);

                        StringBuilder extraStepSb = new StringBuilder();
                        for (int e = 0; e < extraCount; e++)
                        {
                            if (!extraDescs[e].HasTachometer) continue;
                            int avgEx = ComputeRobustStepRpm(extraSamples[e], ReadExtraFanRpmFromStatus(lastSt, extraDescs[e].FanId));
                            UpdatePreSpinBaseline(avgEx, passExtraMin[e], ref baseExtraRpm[e], ref extraMinBaseline[e], ref extraCanStopZero[e]);
                            bool exSpun = IsSpinUpDetected(avgEx, baseExtraRpm[e], prevStepExtraRpm[e], passExtraMin[e]);
                            prevStepExtraRpm[e] = avgEx;
                            if (exSpun)
                            {
                                passExtraMin[e] = pct;
                                string exTag = baseExtraRpm[e] >= 200 ? "Ramp-Up" : "Spin-Up";
                                note += string.Format("  <-- {0} {1}!", res.ExtraChannels[e].Label, exTag);
                            }
                            if (avgEx > extraMaxRpm[e]) extraMaxRpm[e] = avgEx;
                            extraStepSb.AppendFormat(" | {0}: {1,4} RPM", res.ExtraChannels[e].Label, avgEx);
                        }

                        string stepLine = string.Format("  [Pass {0}] Step {1,3}% PWM -> {6}: {2,4} RPM | {7}: {3,4} RPM{4}{5}",
                            pass, pct, avgF1, avgF2, extraStepSb.ToString(), note, f1LogName, f2LogName);
                        sb.AppendLine(stepLine);

                        EmitProgress(onProgress, pass, numPasses, pct, CalcPct(completedUnits, totalUnits),
                            string.Format("Pass {0}/{1} • Step {2}% complete ({5}: {3} RPM, {6}: {4} RPM)",
                                pass, numPasses, pct, avgF1, avgF2, f1LogName, f2LogName),
                            stepLine, lastSt);
                    }

                    if (res.WasCanceled || res.WasThermalAborted) break;
                    if (restartPassForPolarity)
                    {
                        pass--;
                        continue;
                    }

                    res.PassApuMin[pass - 1] = passApuMin;
                    res.PassSysMin[pass - 1] = passSysMin;
                    res.PassesCompleted = pass;

                    if (passApuMin > worstApuBare) worstApuBare = passApuMin;
                    if (passSysMin > worstSysBare) worstSysBare = passSysMin;
                    for (int e = 0; e < extraCount; e++)
                    {
                        res.ExtraChannels[e].PassMin[pass - 1] = passExtraMin[e];
                        if (passExtraMin[e] > extraWorstBare[e]) extraWorstBare[e] = passExtraMin[e];
                    }
                }
            }
            finally
            {
                try
                {
                    if (demoMode) demo.SetAuto();
                    else hw.SetAuto();
                }
                catch (Exception ex)
                {
                    WatchdogSupervisor.LogWatchdogEvent("Calibration SetAuto cleanup failed: " + ex.Message);
                }
            }

            res.HasDualFans = (maxSys >= 250);
            res.ApuBaselineRpm = (minBaselineApu < int.MaxValue) ? minBaselineApu : 0;
            res.SysBaselineRpm = (minBaselineSys < int.MaxValue) ? minBaselineSys : 0;
            res.ApuSupportsZeroRpm = (res.ApuBaselineRpm < 200);
            res.SysSupportsZeroRpm = (res.SysBaselineRpm < 200);
            res.ApuBareSpinPct = worstApuBare > 0 ? worstApuBare : 28;
            res.SysBareSpinPct = worstSysBare > 0 ? worstSysBare : 28;

            // Add +2% safety margin above the highest bare spin-up threshold across all passes
            res.ApuMinSpinPct = worstApuBare > 0 ? Math.Max(FanCurveProfile.MIN_CALIBRATED_FLOOR_PCT, Math.Min(45, worstApuBare + 2)) : 30;
            res.SysMinSpinPct = worstSysBare > 0 ? Math.Max(FanCurveProfile.MIN_CALIBRATED_FLOOR_PCT, Math.Min(45, worstSysBare + 2)) : 30;
            res.ApuMaxRpm = maxApu > 0 ? maxApu : 3150;
            res.SysMaxRpm = maxSys > 0 ? maxSys : (res.HasDualFans ? 1940 : 0);
            for (int e = 0; e < extraCount; e++)
            {
                ExtraChannelCalibrationResult ec = res.ExtraChannels[e];
                if (ec.SkippedNoTach)
                {
                    ec.BaselineRpm = 0;
                    ec.SupportsZeroRpm = true;
                    ec.BareSpinPct = 28;
                    ec.MinSpinPct = 30;
                    ec.MaxRpm = 0;
                }
                else
                {
                    ec.BaselineRpm = (extraMinBaseline[e] < int.MaxValue) ? extraMinBaseline[e] : 0;
                    ec.SupportsZeroRpm = (ec.BaselineRpm < 200);
                    ec.BareSpinPct = extraWorstBare[e] > 0 ? extraWorstBare[e] : 28;
                    ec.MinSpinPct = extraWorstBare[e] > 0 ? Math.Max(FanCurveProfile.MIN_CALIBRATED_FLOOR_PCT, Math.Min(45, extraWorstBare[e] + 2)) : 30;
                    ec.MaxRpm = extraMaxRpm[e];
                }
            }
            res.CalibratedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

            sb.AppendLine("----------------------------------------------------------------------");
            if (res.WasThermalAborted)
            {
                string why = !string.IsNullOrEmpty(res.ThermalAbortReason)
                    ? res.ThermalAbortReason
                    : string.Format(CultureInfo.InvariantCulture, "APU hit {0}°C >= {1}°C", res.ThermalAbortTempC, CALIBRATION_THERMAL_ABORT_C);
                sb.AppendFormat("  STATUS                : THERMAL SAFETY ABORT ({0} — All fans forced to 100% then Auto)\r\n", why);
                sb.AppendLine("  ACTION                : Close background CPU/GPU/storage workloads (or calibrate one fan at a time) and retry.");
            }
            else if (res.WasCanceled)
            {
                sb.AppendLine("  STATUS                : CANCELED BY USER (Fans restored to Auto)");
            }
            else
            {
                bool isDesktopNuvoton = isNuvoton;
                string priLbl = isDesktopNuvoton ? "CPU" : "APU";
                string secLbl = f2LogName;
                sb.AppendFormat("  Calibrated On         : {0}\r\n", res.CalibratedAt);
                sb.AppendFormat("  Passes Completed      : {0} / {1}\r\n", res.PassesCompleted, numPasses);
                if (numPasses > 1)
                {
                    sb.AppendFormat("  {0,-21} : [{1}%] PWM\r\n", priLbl + " Bare Spin-Up/Pass", string.Join("%, ", Array.ConvertAll(res.PassApuMin, x => x.ToString())));
                    if (res.HasDualFans)
                        sb.AppendFormat("  {0,-21} : [{1}%] PWM\r\n", secLbl + " Spin-Up/Pass", string.Join("%, ", Array.ConvertAll(res.PassSysMin, x => x.ToString())));
                }
                string layoutDesc = res.DetectedFanCount > 2
                    ? string.Format("{0} Fans ({1} + {2} + {3} Extra {4}Channel{5})",
                        res.DetectedFanCount, priLbl, secLbl, res.DetectedFanCount - 2,
                        isDesktopNuvoton ? "" : "NAS ", (res.DetectedFanCount - 2) == 1 ? "" : "s")
                    : (res.HasDualFans
                        ? (isDesktopNuvoton ? string.Format("2 Fans (CPU Fan + {0})", secLbl) : "2 Fans (APU Fan + System RAM/NVMe Fan)")
                        : (isDesktopNuvoton ? "1 Fan (CPU Fan Only)" : "1 Fan (APU Fan Only)"));
                sb.AppendFormat("  Detected Fan Layout   : {0}\r\n", layoutDesc);
                if (!res.ApuSupportsZeroRpm && res.ApuBaselineRpm > 0)
                    sb.AppendFormat("  {0,-21} : {1} RPM @ {2}% PWM (does not stop to 0 RPM)\r\n", priLbl + " Hardware Floor", res.ApuBaselineRpm, stopPct);
                if (res.HasDualFans && !res.SysSupportsZeroRpm && res.SysBaselineRpm > 0)
                    sb.AppendFormat("  {0,-21} : {1} RPM @ {2}% PWM (does not stop to 0 RPM)\r\n", secLbl + " Hardware Floor", res.SysBaselineRpm, stopPct);
                sb.AppendFormat("  {0,-21} : {1}% PWM (Bare {2}% + 2% margin) / {3} RPM\r\n",
                    priLbl + " Safe Min / Max RPM", res.ApuMinSpinPct, res.ApuBareSpinPct, res.ApuMaxRpm);
                if (res.HasDualFans)
                    sb.AppendFormat("  {0,-21} : {1}% PWM (Bare {2}% + 2% margin) / {3} RPM\r\n",
                        secLbl + " Safe Min/Max", res.SysMinSpinPct, res.SysBareSpinPct, res.SysMaxRpm);
                else
                    sb.AppendLine("  Sys Fan               : Not Detected (Single-Fan Mode Enabled)");
                for (int e = 0; e < extraCount; e++)
                {
                    ExtraChannelCalibrationResult ec = res.ExtraChannels[e];
                    if (ec.SkippedNoTach)
                        sb.AppendFormat("  {0,-21} : PWM-Only (No Tachometer — {1}% assumed floor; spin-up/stall unverified)\r\n",
                            string.Format("{0} (Fan {1})", ec.Label, ec.FanId), ec.MinSpinPct);
                    else
                        sb.AppendFormat("  {0,-21} : {1}% PWM (Bare {2}% + 2% margin) / {3} RPM\r\n",
                            string.Format("{0} (Fan {1})", ec.Label, ec.FanId), ec.MinSpinPct, ec.BareSpinPct, ec.MaxRpm);
                }
            }
            sb.AppendLine("======================================================================");

            res.SummaryReport = sb.ToString();
            return res;
        }

        public static int ComputeRobustStepRpm(List<int> samples, int fallbackRpm = 0)
        {
            if (samples == null || samples.Count == 0)
                return (fallbackRpm > 0 && fallbackRpm != 8000 && fallbackRpm < HardwareBackend.MAX_VALID_TACH_RPM) ? fallbackRpm : 0;

            List<int> valid = new List<int>(samples.Count);
            for (int i = 0; i < samples.Count; i++)
            {
                int v = samples[i];
                if (v >= 0 && v != 8000 && v < HardwareBackend.MAX_VALID_TACH_RPM)
                    valid.Add(v);
            }
            if (valid.Count == 0)
                return 0;

            valid.Sort();

            // When 4+ samples exist, discard the min and max extremes (trimmed mean) to reject single-sample tach spikes
            int start = valid.Count >= 4 ? 1 : 0;
            int end = valid.Count >= 4 ? valid.Count - 1 : valid.Count;
            int sum = 0;
            int count = 0;
            for (int i = start; i < end; i++)
            {
                sum += valid[i];
                count++;
            }
            return count > 0 ? (sum / count) : valid[valid.Count / 2];
        }

        private static int CalcPct(int done, int total)
        {
            if (total <= 0) return 0;
            return Math.Max(0, Math.Min(100, (done * 100) / total));
        }

        private static void EmitProgress(
            Action<FanCalibrationProgress> cb,
            int pass,
            int totalPasses,
            int stepPct,
            int progressPct,
            string phaseTitle,
            string logLine,
            FanStatus live)
        {
            if (cb == null) return;
            cb(new FanCalibrationProgress
            {
                CurrentPass = pass,
                TotalPasses = totalPasses,
                CurrentStepPct = stepPct,
                ProgressPercent = progressPct,
                PhaseTitle = phaseTitle,
                LogLine = logLine,
                LiveStatus = live
            });
        }
    }

}
