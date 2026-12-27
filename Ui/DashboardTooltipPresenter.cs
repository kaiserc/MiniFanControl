using System;
using System.Collections.Generic;
using System.Text;

namespace MiniFanControl
{
    /// <summary>
    /// Pure, HWND-free presenter for dashboard telemetry tile tooltips and tooltip sparkline series resolution.
    /// </summary>
    public static class DashboardTooltipPresenter
    {
        public static string ResolveTileTooltip(
            int metricKind,
            FanStatus st,
            TelemetrySessionStats stats,
            bool useFahrenheit,
            bool hasDualFans,
            bool isDesktopPlatform,
            bool isNuvotonSuperIo,
            DeviceProfile profile,
            string sysTargetSummary,
            Func<int, string> extraFanTargetSummaryProvider)
        {
            if (st.CpuTemp > 0)
            {
                switch (metricKind)
                {
                    case 1: return st.FormatCpuTooltip(stats);
                    case 2: return st.FormatIgpuTooltip(stats);
                    case 3: return st.FormatPowerTooltip(stats);
                    case 4: return st.FormatApuFanTooltip(stats, FanCurveProfile.ApuMaxRpm, profile);
                    case 5: return st.FormatSysFanTooltip(stats, FanCurveProfile.SysMaxRpm, hasDualFans, profile, sysTargetSummary, isDesktopPlatform);
                }
            }

            if (metricKind == 6 && st.NvmeTemp > 0)
                return st.FormatNvmeTooltip(stats);

            if (metricKind == 7 && st.RamTotalGb > 0)
                return st.FormatRamTooltip(stats);

            if (metricKind == 9 && st.AmbientTemp > 0)
                return FormatChassisTooltip(st, stats, useFahrenheit, isNuvotonSuperIo);

            if (metricKind >= 10 && metricKind <= 13 && st.ExtraFans != null)
            {
                int exIdx = metricKind - 10;
                if (exIdx >= 0 && exIdx < st.ExtraFans.Length)
                {
                    FanChannelReading exR = st.ExtraFans[exIdx];
                    int exFid = exR.FanId >= 3 ? exR.FanId : (3 + exIdx);
                    string targetSummary = extraFanTargetSummaryProvider != null ? extraFanTargetSummaryProvider(exFid) : null;
                    return st.FormatExtraFanTooltip(exR, profile, targetSummary, isDesktopPlatform)
                        + "\r\n" + Loc.T("Tip_Foot_ExtraFan", "Left-click to spotlight on Live Trend • Click again to open its Tuning Tab.");
                }
            }

            if (metricKind == 15)
                return FormatFpsTooltip(st, stats);

            return null;
        }

        public static string FormatChassisTooltip(
            FanStatus st,
            TelemetrySessionStats stats,
            bool useFahrenheit,
            bool isNuvotonSuperIo)
        {
            string tUnit = TelemetrySessionStats.TempUnit(useFahrenheit);
            string ambMinMax = (stats != null && stats.MaxAmbientTemp > 0)
                ? string.Format(Loc.T("Tip_Chassis_Session", "\r\nSession Min/Max: {0}{3} / {1}{3} (Avg {2:0.0}{3})"),
                    TelemetrySessionStats.ToDisplayTemp(stats.MinAmbientTemp < int.MaxValue ? stats.MinAmbientTemp : st.AmbientTemp, useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp(stats.MaxAmbientTemp, useFahrenheit),
                    TelemetrySessionStats.ToDisplayTemp(stats.AvgAmbientTemp, useFahrenheit),
                    tUnit)
                : "";
            string boardSrc = isNuvotonSuperIo
                ? Loc.T("Tip_Chassis_SrcNct", "Motherboard Thermistor")
                : Loc.T("Tip_Chassis_SrcIte", "IT8613 Sensor 4");
            StringBuilder csb = new StringBuilder();
            csb.AppendFormat(Loc.T("Tip_Chassis_Title", "Chassis Ambient Temperature ({0}): {1}{2}{3}"),
                boardSrc, TelemetrySessionStats.ToDisplayTemp(st.AmbientTemp, useFahrenheit), tUnit, ambMinMax);
            if (st.PchTemp > 0)
            {
                string pchPeak = (stats != null && stats.MaxPchTemp > 0)
                    ? string.Format(" (Min {0}{2} / Avg {1:0.0}{2} / Max {3}{2})",
                        TelemetrySessionStats.ToDisplayTemp(stats.MinPchTemp < int.MaxValue ? stats.MinPchTemp : st.PchTemp, useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp(stats.AvgPchTemp, useFahrenheit),
                        tUnit,
                        TelemetrySessionStats.ToDisplayTemp(stats.MaxPchTemp, useFahrenheit))
                    : "";
                csb.AppendFormat(Loc.T("Tip_Chassis_Pch", "\r\nChipset / PCH Temperature: {0}{1}{2}"),
                    TelemetrySessionStats.ToDisplayTemp(st.PchTemp, useFahrenheit), tUnit, pchPeak);
            }
            if (st.VrmTemp > 0)
            {
                csb.AppendFormat(Loc.T("Tip_Chassis_Vrm", "\r\nVRM MOS Temperature: {0}{1}{2}"),
                    TelemetrySessionStats.ToDisplayTemp(st.VrmTemp, useFahrenheit), tUnit,
                    st.IsVrmEstimated ? " [Est]" : "");
            }
            csb.Append("\r\n" + Loc.T("Tip_Foot_Chassis", "Left-click to toggle Live Trend • Right-click to reset peaks."));
            return csb.ToString();
        }

        public static string FormatFpsTooltip(FanStatus st, TelemetrySessionStats stats)
        {
            StringBuilder fsb = new StringBuilder();
            if (st.RtssFps > 0)
            {
                double ftMs = st.RtssFrametimeMs > 0 ? st.RtssFrametimeMs : (1000.0 / st.RtssFps);
                fsb.AppendFormat(Loc.T("Tip_Fps_Live", "Live Frame Rate: {0} FPS ({1:0.0} ms frametime)"), st.RtssFps, ftMs);
                if (stats != null && stats.MaxFps > 0)
                {
                    int minF = stats.MinFps < int.MaxValue ? stats.MinFps : st.RtssFps;
                    fsb.AppendFormat(Loc.T("Tip_Fps_Session", "\r\nSession Min / Avg / Max: {0} / {1:0.0} / {2} FPS"), minF, stats.AvgFps, stats.MaxFps);
                }
                int p1 = st.RtssP1LowFps > 0 ? st.RtssP1LowFps : (stats != null ? stats.P1LowFps : 0);
                int p01 = st.RtssP01LowFps > 0 ? st.RtssP01LowFps : (stats != null ? stats.P01LowFps : 0);
                if (p1 > 0 || p01 > 0)
                {
                    fsb.Append(Loc.T("Tip_Fps_Lows", "\r\nPercentile Lows:"));
                    if (p1 > 0) fsb.AppendFormat(" 1% Low {0} FPS", p1);
                    if (p01 > 0) fsb.AppendFormat("{0} 0.1% Low {1} FPS", p1 > 0 ? " •" : "", p01);
                }
                if (st.DisplayLatencyMs > 0.0 || st.RenderLatencyMs > 0.0)
                {
                    fsb.Append(Loc.T("Tip_Fps_Latency", "\r\nLatency:"));
                    if (st.DisplayLatencyMs > 0.0) fsb.AppendFormat(" Display {0:0.0} ms", st.DisplayLatencyMs);
                    if (st.RenderLatencyMs > 0.0) fsb.AppendFormat("{0} Render {1:0.0} ms", st.DisplayLatencyMs > 0.0 ? " •" : "", st.RenderLatencyMs);
                }
                if (!string.IsNullOrEmpty(st.RtssProcessName))
                    fsb.AppendFormat(Loc.T("Tip_Fps_Process", "\r\nActive Process: {0}"), st.RtssProcessName);
                if (!string.IsNullOrEmpty(st.PresentFlipMode))
                    fsb.AppendFormat(" ({0})", st.PresentFlipMode);
                if (!string.IsNullOrEmpty(st.FrameGenSummary))
                    fsb.AppendFormat(Loc.T("Tip_Fps_FrameGen", "\r\nFrame Generation: {0}"), st.FrameGenSummary);
            }
            else
            {
                fsb.Append(Loc.T("Tip_Fps_Standby", "Live Frame Rate: Standby (No active 3D game detected)"));
                if (stats != null && stats.MaxFps > 0)
                {
                    int minF = stats.MinFps < int.MaxValue ? stats.MinFps : 0;
                    fsb.AppendFormat(Loc.T("Tip_Fps_LastSession", "\r\nLast Session Min / Avg / Max: {0} / {1:0.0} / {2} FPS"), minF, stats.AvgFps, stats.MaxFps);
                }
            }
            string srcName = (st.RtssRunning && st.EtwLatencyActive)
                ? "RTSS + Native Windows ETW PresentMon"
                : (st.RtssRunning
                    ? "RivaTuner Statistics Server (RTSS)"
                    : (st.EtwLatencyActive ? "Native Windows ETW PresentMon" : "Auto (RTSS / Native ETW)"));
            fsb.AppendFormat(Loc.T("Tip_Fps_CaptureSource", "\r\nCapture Source: {0}"), srcName);
            fsb.Append("\r\n" + Loc.T("Tip_Foot_Fps", "Left-click to toggle Live Perf / Live Trend • Right-click to reset peaks."));
            return fsb.ToString();
        }

        public static void ResolveSparklineSeries(
            int chartKind,
            TelemetrySessionStats stats,
            bool useFahrenheit,
            out List<int> samples,
            out string unit,
            out bool isDeciWatts)
        {
            isDeciWatts = false;
            if (stats == null)
            {
                samples = null;
                unit = "";
                return;
            }

            bool ramHasTemp = (stats.RamTempHistory.Count > 0);
            switch (chartKind)
            {
                case 1:
                    samples = stats.CpuHistory;
                    unit = TelemetrySessionStats.TempUnit(useFahrenheit);
                    break;
                case 2:
                    samples = stats.GpuHistory;
                    unit = TelemetrySessionStats.TempUnit(useFahrenheit);
                    break;
                case 3:
                    samples = stats.PowerHistory;
                    unit = "W";
                    break;
                case 4:
                    samples = stats.Fan1RpmHistory;
                    unit = " RPM";
                    break;
                case 5:
                    samples = stats.Fan2RpmHistory;
                    unit = " RPM";
                    break;
                case 6:
                    samples = stats.NvmeHistory;
                    unit = TelemetrySessionStats.TempUnit(useFahrenheit);
                    break;
                case 7:
                    samples = ramHasTemp ? stats.RamTempHistory : stats.RamPowerHistory;
                    unit = ramHasTemp ? TelemetrySessionStats.TempUnit(useFahrenheit) : "W";
                    isDeciWatts = !ramHasTemp;
                    break;
                case 9:
                    samples = stats.AmbientHistory;
                    unit = TelemetrySessionStats.TempUnit(useFahrenheit);
                    break;
                case 15:
                    samples = stats.FpsHistory;
                    unit = " FPS";
                    break;
                default:
                    if (chartKind >= 10 && chartKind <= 13)
                    {
                        int fanId = chartKind - 7;
                        bool hasTach = stats.GetExtraFanHasTach(fanId);
                        samples = hasTach ? stats.GetExtraFanRpmHistory(fanId) : stats.GetExtraFanDutyHistory(fanId);
                        unit = hasTach ? " RPM" : "%";
                    }
                    else
                    {
                        samples = stats.Fan2RpmHistory;
                        unit = TelemetrySessionStats.TempUnit(useFahrenheit);
                    }
                    break;
            }
        }
    }
}
