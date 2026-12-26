using System;

namespace MiniFanControl
{
    public enum StatusBarTone
    {
        Normal = 0,
        Warning = 1,
        Error = 2,
        Success = 3
    }

    public struct StatusBarSummary
    {
        public string Text;
        public StatusBarTone Tone;
    }

    /// <summary>
    /// Pure, HWND-free presenter for MainForm session status formatting:
    /// RPM text, short mode tags, window title, tray tooltips, status bar banners,
    /// and Super I/O quick-pair onboarding eligibility.
    /// </summary>
    public static class DashboardSessionPresenter
    {
        public static bool CanOfferQuickSuperIoPairingPrompt(bool isReadOnlyMode, ushort superIoBaseAddr, ushort superIoChipId)
        {
            return isReadOnlyMode
                && superIoBaseAddr != 0
                && HardwareBackend.IsSupportedStandardSuperIoChip(superIoChipId);
        }

        public static string FormatRpmText(int rpm, bool manualSliderOverride, int manualPct, bool isRamping, int minSpinPct = -1)
        {
            if (isRamping)
            {
                return string.Format("{0} RPM ↻", rpm);
            }
            if (rpm == 0)
            {
                int calibratedFloor = (minSpinPct >= FanCurveProfile.MIN_CALIBRATED_FLOOR_PCT && minSpinPct <= 50) ? minSpinPct : FanCurveProfile.ApuMinSpinPct;
                if (manualSliderOverride && manualPct > 0 && manualPct < calibratedFloor)
                    return "0 RPM (Stall)";
                return "0 RPM (Idle)";
            }
            return string.Format("{0} RPM", rpm);
        }

        public static string ShortModeTag(FanCurveProfile profile, string fallbackModeName = "Auto")
        {
            if (profile != null)
            {
                return profile.GetShortTag();
            }
            return ShortModeTag(fallbackModeName);
        }

        public static string ShortModeTag(string modeName)
        {
            if (string.IsNullOrEmpty(modeName)) return "Auto";
            if (modeName.StartsWith("Balanced", StringComparison.OrdinalIgnoreCase)) return "Bal";
            if (modeName.StartsWith("Performance", StringComparison.OrdinalIgnoreCase)) return "Perf";
            if (modeName.StartsWith("Silent", StringComparison.OrdinalIgnoreCase)) return "Sil";
            if (modeName.StartsWith("AI", StringComparison.OrdinalIgnoreCase)) return "AI";
            if (modeName.StartsWith("✨ Auto-Tuned", StringComparison.OrdinalIgnoreCase) || modeName.IndexOf("Auto-Tuned", StringComparison.OrdinalIgnoreCase) >= 0) return "AutoTune";
            if (modeName.IndexOf("Zero-RPM", StringComparison.OrdinalIgnoreCase) >= 0) return "0-RPM";
            if (modeName.IndexOf("Gaming Sweet", StringComparison.OrdinalIgnoreCase) >= 0) return "Gaming";
            if (modeName.IndexOf("24/7 Server", StringComparison.OrdinalIgnoreCase) >= 0) return "24/7 LLM";
            if (modeName.IndexOf("Max Cooling", StringComparison.OrdinalIgnoreCase) >= 0) return "MaxCool";
            string clean = modeName.Replace("🔒 ", "").Replace("✨ ", "").Trim();
            return clean.Length > 10 ? clean.Substring(0, 10).TrimEnd() : clean;
        }

        public static string FormatWindowTitle(int cpuTemp, int gpuTemp, bool useFahrenheit, string gpuLbl)
        {
            string tUnit = TelemetrySessionStats.TempUnit(useFahrenheit);
            return string.Format("CPU {0}{2} | {3} {1}{2} - MiniFanControl",
                TelemetrySessionStats.ToDisplayTemp(cpuTemp, useFahrenheit),
                TelemetrySessionStats.ToDisplayTemp(gpuTemp, useFahrenheit),
                tUnit,
                gpuLbl ?? "GPU");
        }

        public static string FormatTrayTooltip(
            bool isGpuSlot,
            int cpuTemp,
            int gpuTemp,
            int fan1Rpm,
            int fan2Rpm,
            bool useFahrenheit,
            string gpuLbl,
            bool useDesktopCpuFanLabel)
        {
            string tipUnit = TelemetrySessionStats.TempUnit(useFahrenheit);
            string f1TipTag = useDesktopCpuFanLabel ? "CPU Fan" : "APU";
            string tip = isGpuSlot
                ? string.Format("{5}: {0}{4} (CPU: {1}{4})\n{6}: {2} RPM | Sys: {3} RPM",
                    TelemetrySessionStats.ToDisplayTemp(gpuTemp, useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp(cpuTemp, useFahrenheit),
                    fan1Rpm, fan2Rpm, tipUnit, gpuLbl, f1TipTag)
                : string.Format("CPU: {0}{4} ({5}: {1}{4})\n{6}: {2} RPM | Sys: {3} RPM",
                    TelemetrySessionStats.ToDisplayTemp(cpuTemp, useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp(gpuTemp, useFahrenheit),
                    fan1Rpm, fan2Rpm, tipUnit, gpuLbl, f1TipTag);
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            return tip;
        }

        public static StatusBarSummary BuildStatusBarSummary(
            bool emergencyThermalActive,
            int apuTemp,
            bool useFahrenheit,
            bool readOnlyFailsafeLatched,
            string lastHardwareWriteError,
            int consecutiveWriteFailures,
            bool readOnlyMonitor,
            bool isRamping,
            double rampRemainingSeconds,
            string pendingActionText,
            bool biosAutoActive,
            bool demoMode,
            DateTime nowLocal)
        {
            string tUnit = TelemetrySessionStats.TempUnit(useFahrenheit);
            if (emergencyThermalActive)
            {
                return new StatusBarSummary
                {
                    Text = string.Format("⚠ Thermal Throttling (CPU {0}{1}) — Fans at 100%",
                        TelemetrySessionStats.ToDisplayTemp(apuTemp, useFahrenheit), tUnit),
                    Tone = StatusBarTone.Warning
                };
            }
            if (readOnlyFailsafeLatched)
            {
                return new StatusBarSummary
                {
                    Text = string.Format("🛡️ FAILSAFE READ-ONLY (BIOS Auto restored)  |  {0:HH:mm:ss}", nowLocal),
                    Tone = StatusBarTone.Error
                };
            }
            if (!string.IsNullOrEmpty(lastHardwareWriteError))
            {
                return new StatusBarSummary
                {
                    Text = string.Format("⚠️ Hardware write rejected ({0} retries)  |  {1:HH:mm:ss}", consecutiveWriteFailures, nowLocal),
                    Tone = StatusBarTone.Error
                };
            }
            if (readOnlyMonitor)
            {
                return new StatusBarSummary
                {
                    Text = string.Format("👁️ SAFE READ-ONLY MONITORING (Unverified Hardware — Fan writes disabled)  |  {0:HH:mm:ss}", nowLocal),
                    Tone = StatusBarTone.Normal
                };
            }
            if (isRamping)
            {
                double rem = Math.Max(0.1, rampRemainingSeconds);
                return new StatusBarSummary
                {
                    Text = string.Format("⏳ {0} (ramping {1:0}s…)", pendingActionText ?? "Adjusting", Math.Ceiling(rem)),
                    Tone = StatusBarTone.Warning
                };
            }
            if (biosAutoActive)
            {
                return new StatusBarSummary
                {
                    Text = string.Format("✓ BIOS AUTO ACTIVE (Motherboard controlling fans)  |  {0:HH:mm:ss}", nowLocal),
                    Tone = StatusBarTone.Success
                };
            }
            string prefix = demoMode ? "⚡ DEMO MODE" : "✓ HARDWARE OK";
            return new StatusBarSummary
            {
                Text = string.Format("{0}  |  {1:HH:mm:ss}", prefix, nowLocal),
                Tone = StatusBarTone.Normal
            };
        }
    }
}
