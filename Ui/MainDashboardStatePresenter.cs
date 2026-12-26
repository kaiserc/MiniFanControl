using System;

namespace MiniFanControl
{
    public enum TileActivationAction
    {
        None = 0,
        ToggleWidePerf = 1,
        ShowPerf = 2,
        ShowLiveMetric = 3,
        SelectFanCurveTab = 4
    }

    public struct TileActivationDecision
    {
        public TileActivationAction Action;
        public int TargetFanId;
        public int HighlightMetric;
    }

    /// <summary>
    /// Pure, HWND-free presenter for MainForm dashboard view-state routing:
    /// tile click activation, spotlight resolution, Wide 2-Column right-pane pop-out fallback,
    /// and compact thermal-target formatting.
    /// </summary>
    public static class MainDashboardStatePresenter
    {
        /// <summary>
        /// Picks the next available docked monitor for the Wide 2-Column right pane (0=Trend, 1=Perf, 2=Sensors, -1=none).
        /// </summary>
        public static int ResolveWideRightFallbackMode(bool trendDocked, bool perfDocked, bool sensorsDocked)
        {
            if (trendDocked) return 0;
            if (perfDocked) return 1;
            if (sensorsDocked) return 2;
            return -1;
        }

        /// <summary>
        /// Determines whether a telemetry tile should display its active spotlight border.
        /// </summary>
        public static bool IsTileSpotlit(
            int tileMetricKind,
            bool showingLiveTelemetry,
            bool showingPerfGraph,
            bool wideRightShowPerf,
            int highlightedMetric)
        {
            if (tileMetricKind == 15)
                return showingPerfGraph || wideRightShowPerf;
            return showingLiveTelemetry && highlightedMetric == tileMetricKind;
        }

        /// <summary>
        /// Maps a telemetry tile metricKind to the fan curve tab (1..6) responsible for cooling that sensor.
        /// Returns 0 if no specific fan curve tab maps to the metric.
        /// </summary>
        public static int ResolveTargetFanIdForMetric(int metricKind, bool hasDualFans)
        {
            if (metricKind >= 10 && metricKind <= 13)
                return metricKind - 7; // Extra Fan tiles (10..13) -> Fan 3..6
            if (hasDualFans && (metricKind == 5 || metricKind == 6 || metricKind == 7))
                return 2; // Sys Fan, NVMe, RAM -> Fan 2
            if (metricKind == 1 || metricKind == 2 || metricKind == 4)
                return 1; // CPU, GPU/iGPU, APU/CPU Fan -> Fan 1
            return 0;
        }

        /// <summary>
        /// Pure state-transition decision for clicking/activating any dashboard telemetry tile.
        /// </summary>
        public static TileActivationDecision ResolveTileActivation(
            int metricKind,
            bool isWide,
            bool basicDashboardMode,
            bool showingLiveTelemetry,
            bool showingPerfGraph,
            bool wideRightShowPerf,
            int highlightedMetric,
            bool hasDualFans)
        {
            TileActivationDecision d = new TileActivationDecision();

            if (metricKind == 15)
            {
                if (isWide)
                {
                    d.Action = TileActivationAction.ToggleWidePerf;
                }
                else if (showingPerfGraph)
                {
                    d.Action = TileActivationAction.ShowLiveMetric;
                    d.HighlightMetric = 1;
                }
                else
                {
                    d.Action = TileActivationAction.ShowPerf;
                }
                return d;
            }

            if (basicDashboardMode && !isWide)
            {
                d.Action = TileActivationAction.SelectFanCurveTab;
                d.TargetFanId = ResolveTargetFanIdForMetric(metricKind, hasDualFans);
                return d;
            }

            bool liveVisible = showingLiveTelemetry || (isWide && !wideRightShowPerf);
            if (liveVisible && highlightedMetric == metricKind)
            {
                d.Action = TileActivationAction.SelectFanCurveTab;
                d.TargetFanId = ResolveTargetFanIdForMetric(metricKind, hasDualFans);
                return d;
            }

            d.Action = TileActivationAction.ShowLiveMetric;
            d.HighlightMetric = metricKind;
            return d;
        }

        public static string FormatShortThermalSourceLabel(FanThermalSource src)
        {
            switch (src)
            {
                case FanThermalSource.CpuOnly: return "CPU";
                case FanThermalSource.GpuOnly: return "GPU";
                case FanThermalSource.CpuGpu: return "CPU / GPU";
                case FanThermalSource.ChassisAmbient: return "Chassis";
                case FanThermalSource.VrmOrPch: return "VRM / PCH";
                case FanThermalSource.RamOnly: return "RAM";
                case FanThermalSource.RamAndNvme: return "RAM & NVMe";
                case FanThermalSource.NvmeMax: return "NVMe";
                case FanThermalSource.HddMax: return "SATA HDD";
                case FanThermalSource.StorageMax: return "Storage";
                default: return "Auto";
            }
        }

        public static string FormatCompactThermalTargetTag(FanThermalSource effective)
        {
            switch (effective)
            {
                case FanThermalSource.CpuOnly: return "CPU";
                case FanThermalSource.GpuOnly: return "GPU";
                case FanThermalSource.CpuGpu: return "CPU/GPU";
                case FanThermalSource.ChassisAmbient: return "Chassis";
                case FanThermalSource.VrmOrPch: return "VRM/PCH";
                case FanThermalSource.RamOnly: return "RAM";
                case FanThermalSource.RamAndNvme: return "RAM/NVMe";
                case FanThermalSource.NvmeMax: return "NVMe";
                case FanThermalSource.HddMax: return "HDD";
                case FanThermalSource.StorageMax: return "Storage";
                default: return "Auto";
            }
        }
    }
}
