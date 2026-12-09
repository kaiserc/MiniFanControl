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

    public class FanCalibrationResult
    {
        public static readonly int[] CalibrationSteps = new int[] { 12, 15, 18, 20, 22, 24, 26, 28, 30, 32, 35, 40, 45, 50, 55, 60, 70, 80, 90, 100 };
        public const int CALIBRATION_THERMAL_ABORT_C = 88;
        public const int IDLE_ADVISORY_MAX_CPU_C = 68;
        public const int IDLE_ADVISORY_MAX_POWER_W = 25;
        public const int IDLE_ADVISORY_MAX_CPU_LOAD_PCT = 35;
        public const int IDLE_ADVISORY_MAX_GPU_LOAD_PCT = 40;
        public const int IDLE_ADVISORY_MAX_NPU_LOAD_PCT = 30;
        public const int IDLE_ADVISORY_MAX_NVME_C = 68;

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

            if (st.RtssFps > 0 && !string.IsNullOrEmpty(st.RtssProcessName))
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "Active 3D app ({0})", st.RtssProcessName));
            if (st.CpuTemp >= IDLE_ADVISORY_MAX_CPU_C)
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "CPU {0}°C", st.CpuTemp));
            if (st.ApuPowerWatts >= IDLE_ADVISORY_MAX_POWER_W)
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "Power {0}W", st.ApuPowerWatts));
            if (st.CpuLoadPct >= IDLE_ADVISORY_MAX_CPU_LOAD_PCT)
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "CPU Load {0}%", st.CpuLoadPct));
            if (st.GfxActivityPct >= IDLE_ADVISORY_MAX_GPU_LOAD_PCT)
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "GPU Load {0}%", st.GfxActivityPct));
            if (st.NpuActivityPct >= IDLE_ADVISORY_MAX_NPU_LOAD_PCT)
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "NPU Load {0}%", st.NpuActivityPct));
            if (st.NvmeTemp >= IDLE_ADVISORY_MAX_NVME_C)
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "NVMe {0}°C", st.NvmeTemp));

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
        public bool WasCanceled = false;
        public bool WasThermalAborted = false;
        public int ThermalAbortTempC = 0;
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
        public string CalibratedAt = "";
        public string SummaryReport = "";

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
            Func<bool> checkCanceled = null)
        {
            if (numPasses < 1) numPasses = 1;
            if (numPasses > 5) numPasses = 5;

            FanCalibrationResult res = new FanCalibrationResult();
            res.PassApuMin = new int[numPasses];
            res.PassSysMin = new int[numPasses];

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
            bool isAcpiPortIo = (!demoMode && hw != null && !isSuperIo &&
                (hw.AccessMethod == HardwareBackend.EcAccessMethod.PortIo62 || hw.AccessMethod == HardwareBackend.EcAccessMethod.PortIo6C));
            bool polarityAutoFlipped = false;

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

                    string passHeader = string.Format("--- PASS {0} OF {1} (Spin-Down to {2}% Stop + {3}-Step Sweep) ---", pass, numPasses, stopPct, CalibrationSteps.Length);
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
                            hw.SetFan(1, 100);
                            hw.SetFan(2, 100);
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
                    if (demoMode) { demo.SetFan(1, 1); demo.SetFan(2, 1); }
                    else
                    {
                        hw.SetFan(1, stopPct);
                        if (isAcpiPortIo && stepDelayMs >= 1000) Thread.Sleep(15);
                        hw.SetFan(2, stopPct);
                    }

                    int maxSpinDownMs = stepDelayMs > 0
                        ? (demoMode && stepDelayMs < 500 ? stepDelayMs * 2 : Math.Max(stepDelayMs * 7, 35000))
                        : 0;
                    int minPlateauWaitMs = isSuperIo ? 5000 : 12000;
                    int maxPlateauSpanRpm = isSuperIo ? 20 : 15;

                    int elapsedSpinDown = 0;
                    int zeroConsecutive = 0;
                    int lastKeepAliveMs = 0;
                    List<int> recentF1 = new List<int>();
                    List<int> recentF2 = new List<int>();
                    FanStatus lastSt = demoMode ? demo.GetStatus() : hw.GetStatus();

                    while (elapsedSpinDown < maxSpinDownMs)
                    {
                        if (checkCanceled != null && checkCanceled()) { res.WasCanceled = true; break; }
                        Thread.Sleep(tickMs);
                        elapsedSpinDown += tickMs;

                        // Re-assert manual stop periodically (5s on ACPI EC Port I/O, 2s on MMIO/Super I/O) only while rotors are still spinning
                        int keepAliveIntervalMs = isAcpiPortIo ? 5000 : 2000;
                        if (!demoMode && elapsedSpinDown - lastKeepAliveMs >= keepAliveIntervalMs && (lastSt.Fan1Rpm > 0 || lastSt.Fan2Rpm > 0))
                        {
                            hw.SetFan(1, stopPct);
                            if (isAcpiPortIo && stepDelayMs >= 1000) Thread.Sleep(15);
                            hw.SetFan(2, stopPct);
                            lastKeepAliveMs = elapsedSpinDown;
                        }

                        lastSt = demoMode ? demo.GetStatus() : hw.GetStatus();
                        int coastHotTemp = Math.Max(lastSt.CpuTemp, lastSt.GpuTemp);
                        if (coastHotTemp >= CALIBRATION_THERMAL_ABORT_C && coastHotTemp <= 115 && coastHotTemp != 127)
                        {
                            res.WasThermalAborted = true;
                            res.ThermalAbortTempC = coastHotTemp;
                            if (demoMode) { demo.SetFan(1, 100); demo.SetFan(2, 100); }
                            else { hw.SetFan(1, 100); hw.SetFan(2, 100); }
                            break;
                        }
                        if (lastSt.Fan1Rpm == 0) apuCanStopToZero = true;
                        if (lastSt.Fan2Rpm == 0) sysCanStopToZero = true;

                        recentF1.Add(lastSt.Fan1Rpm);
                        recentF2.Add(lastSt.Fan2Rpm);
                        if (recentF1.Count > 10) recentF1.RemoveAt(0);
                        if (recentF2.Count > 10) recentF2.RemoveAt(0);

                        if (lastSt.Fan1Rpm == 0 && lastSt.Fan2Rpm == 0)
                        {
                            zeroConsecutive++;
                            if (zeroConsecutive >= 4) // Confirmed 0 RPM on both fans for ~1 second
                                break;
                        }
                        else
                        {
                            zeroConsecutive = 0;

                            // If hardware has a non-zero minimum floor (e.g. ~320 RPM on 4-pin Super I/O blowers),
                            // exit as soon as RPMs are completely flat over a 2.5s window once past minPlateauWaitMs
                            // (5s on instant-PWM Super I/O, 12s on slow-slewing ACPI EC).
                            if (!demoMode && elapsedSpinDown >= minPlateauWaitMs && recentF1.Count >= 10)
                            {
                                bool f1Settled = (lastSt.Fan1Rpm == 0) || (!apuCanStopToZero && IsRpmWindowSettled(recentF1, maxPlateauSpanRpm));
                                bool f2Settled = (lastSt.Fan2Rpm == 0) || (!sysCanStopToZero && IsRpmWindowSettled(recentF2, maxPlateauSpanRpm));
                                if (f1Settled && f2Settled)
                                    break;
                            }
                        }

                        EmitProgress(onProgress, pass, numPasses, 0, CalcPct(completedUnits + 1, totalUnits),
                            string.Format("Pass {0}/{1} • Coasting at {2}% PWM (APU: {3} RPM, Sys: {4} RPM, {5:0.0}s)...",
                                pass, numPasses, stopPct, lastSt.Fan1Rpm, lastSt.Fan2Rpm, elapsedSpinDown / 1000.0),
                            null, lastSt);
                    }

                    if (res.WasCanceled || res.WasThermalAborted) break;
                    completedUnits += 2;

                    int baseApuRpm = lastSt.Fan1Rpm;
                    int baseSysRpm = lastSt.Fan2Rpm;
                    if (baseApuRpm < minBaselineApu) minBaselineApu = baseApuRpm;
                    if (baseSysRpm < minBaselineSys) minBaselineSys = baseSysRpm;

                    string spinDownMsg = string.Format("  [Pass {0}] Baseline Stop ({1}% PWM) -> APU: {2,4} RPM | Sys: {3,4} RPM (after {4:0.0}s)",
                        pass, stopPct, baseApuRpm, baseSysRpm, elapsedSpinDown / 1000.0);
                    sb.AppendLine(spinDownMsg);
                    string baselineReadyMsg = (baseApuRpm == 0 && baseSysRpm == 0)
                        ? string.Format("Pass {0}/{1} • 0 RPM baseline ready", pass, numPasses)
                        : string.Format("Pass {0}/{1} • Baseline floor ready (APU: {2} RPM, Sys: {3} RPM)", pass, numPasses, baseApuRpm, baseSysRpm);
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
                        if (demoMode) { demo.SetFan(1, pct); demo.SetFan(2, pct); }
                        else
                        {
                            hw.SetFan(1, pct);
                            if (isAcpiPortIo && stepDelayMs >= 1000) Thread.Sleep(15);
                            hw.SetFan(2, pct);
                        }

                        int elapsedStep = 0;
                        List<int> f1Samples = new List<int>();
                        List<int> f2Samples = new List<int>();

                        if (stepDelayMs <= 0)
                        {
                            lastSt = demoMode ? demo.GetStatus() : hw.GetStatus();
                            f1Samples.Add(lastSt.Fan1Rpm);
                            f2Samples.Add(lastSt.Fan2Rpm);
                        }
                        else
                        {
                            int targetStepMs = stepDelayMs;
                            // Allow longer settle on 100% (up to +8s) and intermediate steps (+3s) to accommodate
                            // both fast Super I/O blowers and slow-slewing laptop/mini-PC EC firmware.
                            int maxExtraSettleMs = (!demoMode && stepDelayMs >= 1000) ? (pct >= 100 ? 8000 : 3000) : 0;
                            Queue<int> f1SlewWindow = new Queue<int>();
                            Queue<int> f2SlewWindow = new Queue<int>();
                            f1SlewWindow.Enqueue(lastSt.Fan1Rpm);
                            f2SlewWindow.Enqueue(lastSt.Fan2Rpm);

                            while (elapsedStep < targetStepMs)
                            {
                                if (checkCanceled != null && checkCanceled()) { res.WasCanceled = true; break; }
                                int sleepChunk = Math.Min(tickMs, targetStepMs - elapsedStep);
                                Thread.Sleep(sleepChunk);
                                elapsedStep += sleepChunk;

                                lastSt = demoMode ? demo.GetStatus() : hw.GetStatus();
                                int stepHotTemp = Math.Max(lastSt.CpuTemp, lastSt.GpuTemp);
                                if (stepHotTemp >= CALIBRATION_THERMAL_ABORT_C && stepHotTemp <= 115 && stepHotTemp != 127)
                                {
                                    res.WasThermalAborted = true;
                                    res.ThermalAbortTempC = stepHotTemp;
                                    if (demoMode) { demo.SetFan(1, 100); demo.SetFan(2, 100); }
                                    else { hw.SetFan(1, 100); hw.SetFan(2, 100); }
                                    break;
                                }

                                f1SlewWindow.Enqueue(lastSt.Fan1Rpm);
                                f2SlewWindow.Enqueue(lastSt.Fan2Rpm);
                                while (f1SlewWindow.Count > 5) f1SlewWindow.Dequeue(); // ~1.0s window at 250ms tick
                                while (f2SlewWindow.Count > 5) f2SlewWindow.Dequeue();

                                // If at the end of the nominal step window the rotor is still accelerating/decelerating
                                // (> 40 RPM change over the last ~1.0 second), extend stabilization for true steady-state RPM.
                                if (maxExtraSettleMs > 0 && elapsedStep >= targetStepMs && targetStepMs < stepDelayMs + maxExtraSettleMs)
                                {
                                    bool f1Moving = (f1SlewWindow.Count >= 4 && Math.Abs(lastSt.Fan1Rpm - f1SlewWindow.Peek()) > 40);
                                    bool f2Moving = (f2SlewWindow.Count >= 4 && Math.Abs(lastSt.Fan2Rpm - f2SlewWindow.Peek()) > 40);
                                    if (f1Moving || f2Moving)
                                    {
                                        targetStepMs += tickMs * 2;
                                        f1Samples.Clear();
                                        f2Samples.Clear();
                                    }
                                }

                                // Collect readings during the final stabilization window (50% on 2 Hz ACPI EC Port I/O so trimmed mean gets >=5 samples, 35% otherwise)
                                int sampleStartPct = isAcpiPortIo ? 50 : 65;
                                if (elapsedStep >= (targetStepMs * sampleStartPct) / 100 || elapsedStep >= targetStepMs)
                                {
                                    f1Samples.Add(lastSt.Fan1Rpm);
                                    f2Samples.Add(lastSt.Fan2Rpm);
                                }

                                double remSec = Math.Max(0.0, (targetStepMs - elapsedStep) / 1000.0);
                                EmitProgress(onProgress, pass, numPasses, pct, CalcPct(completedUnits, totalUnits),
                                    string.Format("Pass {0}/{1} • Testing {2}% PWM (stabilizing {3:0.0}s left — APU: {4} RPM)",
                                        pass, numPasses, pct, remSec, lastSt.Fan1Rpm),
                                    null, lastSt);
                            }
                        }

                        if (res.WasCanceled || res.WasThermalAborted) break;
                        completedUnits++;

                        int avgF1 = ComputeRobustStepRpm(f1Samples, lastSt.Fan1Rpm);
                        int avgF2 = ComputeRobustStepRpm(f2Samples, lastSt.Fan2Rpm);

                        // Safety net: if a Super I/O board responds inversely (0% = high speed >= 2000 RPM,
                        // and increasing PWM drops RPM by >= 350), flip polarity automatically and restart Pass 1.
                        if (!demoMode && isSuperIo && !polarityAutoFlipped && pass == 1 && sIdx <= 2 &&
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
                        if (apuJustSpun && sysJustSpun) note = string.Format("  <-- APU & Sys {0}!", apuTag);
                        else if (apuJustSpun) note = string.Format("  <-- APU Fan {0}!", apuTag);
                        else if (sysJustSpun) note = string.Format("  <-- Sys Fan {0}!", sysTag);

                        string stepLine = string.Format("  [Pass {0}] Step {1,3}% PWM -> APU Fan: {2,4} RPM | Sys Fan: {3,4} RPM{4}",
                            pass, pct, avgF1, avgF2, note);
                        sb.AppendLine(stepLine);

                        EmitProgress(onProgress, pass, numPasses, pct, CalcPct(completedUnits, totalUnits),
                            string.Format("Pass {0}/{1} • Step {2}% complete (APU: {3} RPM, Sys: {4} RPM)",
                                pass, numPasses, pct, avgF1, avgF2),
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
            res.ApuMinSpinPct = worstApuBare > 0 ? Math.Max(14, Math.Min(45, worstApuBare + 2)) : 30;
            res.SysMinSpinPct = worstSysBare > 0 ? Math.Max(14, Math.Min(45, worstSysBare + 2)) : 30;
            res.ApuMaxRpm = maxApu > 0 ? maxApu : 3150;
            res.SysMaxRpm = maxSys > 0 ? maxSys : (res.HasDualFans ? 1940 : 0);
            res.CalibratedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

            sb.AppendLine("----------------------------------------------------------------------");
            if (res.WasThermalAborted)
            {
                sb.AppendFormat("  STATUS                : THERMAL SAFETY ABORT (APU hit {0}°C >= {1}°C — Fans restored to Auto)\r\n",
                    res.ThermalAbortTempC, CALIBRATION_THERMAL_ABORT_C);
                sb.AppendLine("  ACTION                : Close background CPU/GPU workloads and re-run calibration at idle.");
            }
            else if (res.WasCanceled)
            {
                sb.AppendLine("  STATUS                : CANCELED BY USER (Fans restored to Auto)");
            }
            else
            {
                sb.AppendFormat("  Calibrated On         : {0}\r\n", res.CalibratedAt);
                sb.AppendFormat("  Passes Completed      : {0} / {1}\r\n", res.PassesCompleted, numPasses);
                if (numPasses > 1)
                {
                    sb.AppendFormat("  APU Bare Spin-Up/Pass : [{0}%] PWM\r\n", string.Join("%, ", Array.ConvertAll(res.PassApuMin, x => x.ToString())));
                    if (res.HasDualFans)
                        sb.AppendFormat("  Sys Bare Spin-Up/Pass : [{0}%] PWM\r\n", string.Join("%, ", Array.ConvertAll(res.PassSysMin, x => x.ToString())));
                }
                sb.AppendFormat("  Detected Fan Layout   : {0}\r\n", res.HasDualFans ? "2 Fans (APU Fan + System RAM/NVMe Fan)" : "1 Fan (APU Fan Only)");
                if (!res.ApuSupportsZeroRpm && res.ApuBaselineRpm > 0)
                    sb.AppendFormat("  APU Hardware Floor    : {0} RPM @ {1}% PWM (does not stop to 0 RPM)\r\n", res.ApuBaselineRpm, stopPct);
                if (res.HasDualFans && !res.SysSupportsZeroRpm && res.SysBaselineRpm > 0)
                    sb.AppendFormat("  Sys Hardware Floor    : {0} RPM @ {1}% PWM (does not stop to 0 RPM)\r\n", res.SysBaselineRpm, stopPct);
                sb.AppendFormat("  APU Safe Min / Max RPM: {0}% PWM (Bare {1}% + 2% margin) / {2} RPM\r\n",
                    res.ApuMinSpinPct, res.ApuBareSpinPct, res.ApuMaxRpm);
                if (res.HasDualFans)
                    sb.AppendFormat("  Sys Safe Min / Max RPM: {0}% PWM (Bare {1}% + 2% margin) / {2} RPM\r\n",
                        res.SysMinSpinPct, res.SysBareSpinPct, res.SysMaxRpm);
                else
                    sb.AppendLine("  Sys Fan               : Not Detected (Single-Fan Mode Enabled)");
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
