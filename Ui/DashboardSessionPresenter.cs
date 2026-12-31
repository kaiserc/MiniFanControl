using System;
using System.Text;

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
    /// Super I/O quick-pair onboarding eligibility, and one-time What's New discoverability.
    /// </summary>
    public static class DashboardSessionPresenter
    {
        public const string CurrentWhatsNewKey = "1.9";

        public static bool ShouldShowWhatsNewOnStartup(
            bool isUnitTest,
            bool startMinimized,
            string lastSeenWhatsNewVersion,
            bool anotherStartupDialogShown)
        {
            if (isUnitTest || startMinimized || anotherStartupDialogShown)
                return false;
            string seen = (lastSeenWhatsNewVersion ?? "").Trim();
            return !string.Equals(seen, CurrentWhatsNewKey, StringComparison.OrdinalIgnoreCase);
        }

        public static bool ShouldShowSensorsNewBadge(bool sensorsTabDiscovered, bool sensorsPoppedOut, bool sensorsActive)
        {
            return !sensorsTabDiscovered && !sensorsPoppedOut && !sensorsActive;
        }

        public static string FormatSensorsTabLabel(bool sensorsPoppedOut, bool showNewBadge, bool wideDockStyle = false)
        {
            if (sensorsPoppedOut)
                return "⧉ Sensors";
            string prefix = wideDockStyle ? "• Sensors" : "● Sensors";
            return showNewBadge ? (prefix + " ★") : prefix;
        }

        public static string BuildWhatsNewBody(string appVersion, bool isDesktopPlatform)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendFormat("Welcome to MiniFanControl v{0} — here are the biggest new features to try:\r\n", appVersion ?? CurrentWhatsNewKey);
            sb.AppendLine();
            sb.AppendLine("1. ● Sensors Tab (HWiNFO64-Style Live Hardware Table)");
            sb.AppendLine("   • Click the '● Sensors' tab (or '• Sensors' in Wide 2-Column Mode) for live Current / Min / Max / Avg readings across CPU, bracketed per-core boost clocks, Strix Point RAPL power reconciliation, GPU/VRAM, DDR5 MT/s, NVMe/SATA, AMD XDNA NPU, ATX power rails, and all fans.");
            sb.AppendLine("   • Switch between Simple and Full views right on the table header, filter sensors instantly, collapse groups, or Copy TSV to clipboard.");
            sb.AppendLine();
            sb.AppendLine("2. ⧉ Detachable Always-On-Top Pop-Out Windows");
            sb.AppendLine("   • Click '⧉ Pop Out' on the Sensors table, Live Trend graph, or Live Perf chart (or via Tools & Drivers) to float any monitor onto a second screen — popped-out monitors stay live even while the main window is minimized or in the system tray.");
            sb.AppendLine("   • Close a popped-out window or click '↙ Dock' to snap it straight back in.");
            sb.AppendLine();
            sb.AppendLine("3. Per-Fan Temperature 'Target:' Selector");
            sb.AppendLine("   • Every fan tab now has its own 'Target:' dropdown above the curve editor (Auto, CPU, GPU, CPU / GPU Max, Chassis, VRM / Chipset, RAM, NVMe, SATA HDD, or Storage) saved independently per fan.");
            sb.AppendLine();
            sb.AppendLine("4. Dedicated FPS Tile & Standby OLED Default Theme");
            sb.AppendLine("   • Frame-rate telemetry now has its own dedicated FPS box (click to toggle Live Perf) while CHASSIS focuses purely on board/VRM/PCH thermals.");
            sb.AppendLine("   • Try the new Standby OLED (Obsidian & Orange) theme in the top-right Theme picker.");
            if (isDesktopPlatform)
            {
                sb.AppendLine();
                sb.AppendLine("5. Desktop AM5 / Nuvoton Super I/O Safety");
                sb.AppendLine("   • Desktop motherboards use Tier 2 Per-Channel Safe Pairing with exact BIOS SmartFan restore, 5% low-PWM calibration floors, and automatic read-only AIO PUMP FAN protection.");
            }
            sb.AppendLine();
            sb.Append("Tip: You can revisit this guide anytime via Tools & Drivers ▾ → What's New.");
            return sb.ToString();
        }

        public static bool ShouldOfferSetupAssistantAfterPairing(bool isUnitTest, bool isReconfigure, string lastCalibratedDate)
        {
            return !isUnitTest && !isReconfigure && string.IsNullOrEmpty(lastCalibratedDate);
        }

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
