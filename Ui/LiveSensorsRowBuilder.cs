using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MiniFanControl
{
    public enum SensorValueKind
    {
        Generic = 0,
        Temperature = 1,
        Voltage = 2,
        Power = 3,
        Clock = 4,
        Percent = 5,
        Fan = 6,
        Fps = 7,
        Flag = 8
    }

    public enum SensorSeverity
    {
        Normal = 0,
        Warning = 1,
        Danger = 2,
        Good = 3
    }

    public sealed class SensorRow
    {
        public bool IsGroupHeader;
        public string GroupKey;
        public string Name;
        public string Current;
        public string Min;
        public string Max;
        public string Avg;
        public SensorValueKind Kind;
        public SensorSeverity Severity;
        public bool ChangedSinceLastTick;
        public int IndentLevel;
        internal string CachedDeltaGroupKey;
        internal string CachedDeltaName;
        internal string CachedDeltaKey;
    }

    public sealed class SensorsTableContext
    {
        public string SystemTitle = "System";
        public string CpuTitle = "CPU";
        public string BoardTitle = "Motherboard";
        public string PrimaryFanLabel = "APU Fan";
        public string SecondaryFanLabel = "Sys Fan";
        public bool HasDualFans = true;
        public bool UseFahrenheit = false;
        public bool IsDesktopPlatform = false;
        public string[] FanTargetSummaries = new string[6];
    }

    /// <summary>
    /// Pure, HWND-free row builder, substring filter, delta tracker, TSV serializer, and
    /// orphan-header-free 2-column split calculator for the HWiNFO64-style Live Hardware Sensors Table.
    /// Decoupled from WinForms/GDI+ rendering so adding new sensor groups is directly unit-testable.
    /// </summary>
    public static class LiveSensorsRowBuilder
    {
        [ThreadStatic]
        private static List<SensorRow> _recycleQueue;
        [ThreadStatic]
        private static int _recycleCursor;

        private static SensorRow AcquireRow()
        {
            List<SensorRow> q = _recycleQueue;
            if (q != null && _recycleCursor < q.Count)
            {
                return q[_recycleCursor++];
            }
            return new SensorRow();
        }

        public static void PopulateRows(
            List<SensorRow> rows,
            FanStatus st,
            TelemetrySessionStats stats,
            SensorsTableContext ctx,
            bool simpleView,
            string filterText,
            HashSet<string> collapsedGroups,
            Dictionary<string, string> prevCurrentValues,
            bool trackDeltas)
        {
            if (rows == null) return;

            // Recycle existing SensorRow instances from this list in FIFO order so steady-state
            // ticks allocate zero SensorRow objects and reuse each slot's cached delta key.
            List<SensorRow> q = _recycleQueue;
            if (q == null)
            {
                q = new List<SensorRow>(128);
                _recycleQueue = q;
            }
            q.Clear();
            int existingCount = rows.Count;
            if (existingCount > 0)
            {
                if (q.Capacity < existingCount) q.Capacity = existingCount;
                for (int i = 0; i < existingCount; i++)
                {
                    SensorRow existing = rows[i];
                    if (existing != null) q.Add(existing);
                }
            }
            _recycleCursor = 0;
            rows.Clear();

            try
            {
                if (ctx == null) ctx = new SensorsTableContext();
                string filter = filterText ?? "";
                string tUnit = TelemetrySessionStats.TempUnit(ctx.UseFahrenheit);

                if (simpleView)
                {
                    BuildSimpleRows(rows, st, stats, ctx, tUnit, filter);
                }
                else
                {
                    BuildFullRows(rows, st, stats, ctx, tUnit, filter, collapsedGroups);
                }

                if (trackDeltas && prevCurrentValues != null)
                {
                    for (int i = 0; i < rows.Count; i++)
                    {
                        SensorRow r = rows[i];
                        if (r.IsGroupHeader) continue;
                        string gk = r.GroupKey ?? "";
                        string nm = r.Name ?? "";
                        if (r.CachedDeltaKey == null || !ReferenceEquals(r.CachedDeltaGroupKey, gk) || !ReferenceEquals(r.CachedDeltaName, nm))
                        {
                            if (r.CachedDeltaKey == null || r.CachedDeltaGroupKey != gk || r.CachedDeltaName != nm)
                            {
                                r.CachedDeltaKey = gk + "|" + nm;
                            }
                            r.CachedDeltaGroupKey = gk;
                            r.CachedDeltaName = nm;
                        }
                        string key = r.CachedDeltaKey;
                        string prev;
                        if (prevCurrentValues.TryGetValue(key, out prev) && prev != r.Current)
                            r.ChangedSinceLastTick = true;
                        prevCurrentValues[key] = r.Current ?? "";
                    }
                }
            }
            finally
            {
                q.Clear();
                _recycleCursor = 0;
            }
        }

        public static int ComputeTwoColSplitIndex(IList<SensorRow> rows)
        {
            if (rows == null) return 0;
            int n = rows.Count;
            if (n <= 1) return n;
            int split = (n + 1) / 2;
            // Avoid leaving a group header orphaned as the last row of Column 1 while its children start Column 2.
            if (split > 1 && split < n && rows[split - 1].IsGroupHeader && !rows[split].IsGroupHeader)
            {
                split--;
            }
            return split;
        }

        public static string BuildClipboardText(IList<SensorRow> rows)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Sensor\tCurrent\tMinimum\tMaximum\tAverage");
            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    SensorRow r = rows[i];
                    if (r.IsGroupHeader)
                    {
                        sb.AppendFormat("[{0}]\r\n", r.Name);
                    }
                    else
                    {
                        sb.AppendFormat("{0}\t{1}\t{2}\t{3}\t{4}\r\n",
                            r.Name, r.Current, r.Min, r.Max, r.Avg);
                    }
                }
            }
            return sb.ToString();
        }

        public static bool MatchesFilter(string filterText, string groupName, string sensorName)
        {
            if (string.IsNullOrEmpty(filterText)) return true;
            if (!string.IsNullOrEmpty(sensorName) && sensorName.IndexOf(filterText, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (!string.IsNullOrEmpty(groupName) && groupName.IndexOf(filterText, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            return false;
        }

        private static void AddRow(
            List<SensorRow> rows,
            string filterText,
            string groupKey,
            string name,
            string cur,
            string min,
            string max,
            string avg,
            SensorValueKind kind,
            SensorSeverity sev = SensorSeverity.Normal,
            int indent = 0)
        {
            if (!MatchesFilter(filterText, groupKey, name)) return;
            SensorRow r = AcquireRow();
            r.IsGroupHeader = false;
            r.GroupKey = groupKey;
            r.Name = name;
            r.Current = cur ?? "--";
            r.Min = min ?? "--";
            r.Max = max ?? "--";
            r.Avg = avg ?? "--";
            r.Kind = kind;
            r.Severity = sev;
            r.ChangedSinceLastTick = false;
            r.IndentLevel = indent;
            rows.Add(r);
        }

        private static bool BeginGroup(
            List<SensorRow> rows,
            string filterText,
            HashSet<string> collapsedGroups,
            string groupKey,
            string displayTitle)
        {
            // When a search filter is active, always auto-expand groups so matches are visible
            bool collapsed = string.IsNullOrEmpty(filterText)
                && collapsedGroups != null
                && collapsedGroups.Contains(groupKey);
            SensorRow r = AcquireRow();
            r.IsGroupHeader = true;
            r.GroupKey = groupKey;
            r.Name = displayTitle;
            r.Current = null;
            r.Min = null;
            r.Max = null;
            r.Avg = null;
            r.Kind = SensorValueKind.Generic;
            r.Severity = SensorSeverity.Normal;
            r.ChangedSinceLastTick = false;
            r.IndentLevel = 0;
            rows.Add(r);
            return !collapsed;
        }

        private static void PruneEmptyGroupIfNeeded(
            List<SensorRow> rows,
            string filterText,
            HashSet<string> collapsedGroups,
            int headerIdx)
        {
            if (headerIdx >= 0 && headerIdx < rows.Count && rows[headerIdx].IsGroupHeader)
            {
                bool hasChild = (headerIdx + 1 < rows.Count && !rows[headerIdx + 1].IsGroupHeader);
                bool collapsedNoFilter = string.IsNullOrEmpty(filterText)
                    && collapsedGroups != null
                    && collapsedGroups.Contains(rows[headerIdx].GroupKey);
                if (!hasChild && !collapsedNoFilter)
                {
                    rows.RemoveAt(headerIdx);
                }
            }
        }

        private static string FmtTemp(int tempC, string tUnit, bool useFahrenheit)
        {
            if (tempC <= 0 || tempC == int.MaxValue) return "--";
            return string.Format(CultureInfo.InvariantCulture, "{0}{1}", TelemetrySessionStats.ToDisplayTemp(tempC, useFahrenheit), tUnit);
        }

        private static string FmtTempAvg(double avgC, string tUnit, bool useFahrenheit)
        {
            if (avgC <= 0.0) return "--";
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0}{1}", TelemetrySessionStats.ToDisplayTemp(avgC, useFahrenheit), tUnit);
        }

        private static string FmtInt(int val, string suffix)
        {
            if (val < 0 || val == int.MaxValue) return "--";
            return string.Format(CultureInfo.InvariantCulture, "{0}{1}", val, suffix);
        }

        private static string FmtPosInt(int val, string suffix)
        {
            if (val <= 0 || val == int.MaxValue) return "--";
            return string.Format(CultureInfo.InvariantCulture, "{0}{1}", val, suffix);
        }

        private static string FmtAvg(double val, string fmt, string suffix)
        {
            if (val <= 0.0 || val >= double.MaxValue * 0.5) return "--";
            return string.Format(CultureInfo.InvariantCulture, "{0:" + fmt + "}{1}", val, suffix);
        }

        private static SensorSeverity TempSev(int tempC, int warnC, int dangerC)
        {
            if (tempC <= 0) return SensorSeverity.Normal;
            if (tempC >= dangerC) return SensorSeverity.Danger;
            if (tempC >= warnC) return SensorSeverity.Warning;
            return SensorSeverity.Normal;
        }

        private static void BuildSimpleRows(
            List<SensorRow> rows,
            FanStatus st,
            TelemetrySessionStats s,
            SensorsTableContext ctx,
            string tUnit,
            string filter)
        {
            const string g = "Simple";
            bool useF = ctx.UseFahrenheit;

            // CPU
            AddRow(rows, filter, g, "CPU Temperature (Tctl/Tdie)",
                FmtTemp(st.CpuTemp, tUnit, useF),
                s != null ? FmtTemp(s.MinCpuTemp, tUnit, useF) : "--",
                s != null ? FmtTemp(s.MaxCpuTemp, tUnit, useF) : "--",
                s != null ? FmtTempAvg(s.AvgCpuTemp, tUnit, useF) : "--",
                SensorValueKind.Temperature, TempSev(st.CpuTemp, 75, 88));

            AddRow(rows, filter, g, "CPU Utilization",
                string.Format(CultureInfo.InvariantCulture, "{0}%", Math.Max(0, st.CpuLoadPct)),
                s != null ? FmtInt(s.MinCpuLoad, "%") : "--",
                s != null && s.MaxCpuLoad > 0 ? FmtInt(s.MaxCpuLoad, "%") : "--",
                s != null && s.SampleCount > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.AvgCpuLoad) : "--",
                SensorValueKind.Percent);

            AddRow(rows, filter, g, "CPU Peak Clock",
                FmtPosInt(st.CpuClockMhz, " MHz"),
                s != null ? FmtPosInt(s.MinCpuClockMhz, " MHz") : "--",
                s != null ? FmtPosInt(s.MaxCpuClockMhz, " MHz") : "--",
                s != null ? FmtAvg(s.AvgCpuClockMhz, "0", " MHz") : "--",
                SensorValueKind.Clock);

            // GPU / iGPU
            string gpuLbl = st.GpuShortLabel;
            if (st.GpuTemp > 0)
            {
                AddRow(rows, filter, g, gpuLbl + " Temperature",
                    FmtTemp(st.GpuTemp, tUnit, useF),
                    s != null ? FmtTemp(s.MinGpuTemp, tUnit, useF) : "--",
                    s != null ? FmtTemp(s.MaxGpuTemp, tUnit, useF) : "--",
                    s != null ? FmtTempAvg(s.AvgGpuTemp, tUnit, useF) : "--",
                    SensorValueKind.Temperature, TempSev(st.GpuTemp, 70, 84));
            }
            AddRow(rows, filter, g, gpuLbl + " Utilization",
                string.Format(CultureInfo.InvariantCulture, "{0}%", Math.Max(0, st.GfxActivityPct)),
                s != null ? FmtInt(s.MinGpuLoad, "%") : "--",
                s != null && s.MaxGpuLoad > 0 ? FmtInt(s.MaxGpuLoad, "%") : "--",
                s != null && s.SampleCount > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.AvgGpuLoad) : "--",
                SensorValueKind.Percent);

            if (st.HasNpu || st.NpuActivityPct > 0 || st.NpuClockMhz > 0)
            {
                int npuPct = Math.Max(0, st.NpuActivityPct);
                string npuCur = st.NpuClockMhz > 0
                    ? string.Format(CultureInfo.InvariantCulture, "{0}% ({1} MHz)", npuPct, st.NpuClockMhz)
                    : string.Format(CultureInfo.InvariantCulture, "{0}% (Idle)", npuPct);
                AddRow(rows, filter, g, "NPU AI Engine",
                    npuCur,
                    (s != null && s.NpuSampleCount > 0) ? FmtInt(s.MinNpuActivityPct, "%") : "--",
                    (s != null && s.NpuSampleCount > 0) ? FmtInt(s.MaxNpuActivityPct, "%") : "--",
                    (s != null && s.NpuSampleCount > 0) ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.AvgNpuActivityPct) : "--",
                    SensorValueKind.Percent);
            }

            // Power
            int pwrW = st.IsDiscreteGpu ? st.TotalSystemPowerWatts : st.ApuPowerWatts;
            if (pwrW > 0)
            {
                AddRow(rows, filter, g, st.IsDiscreteGpu ? "Total System Power (Est)" : "APU Package Power",
                    FmtPosInt(pwrW, " W"),
                    s != null ? FmtPosInt(s.MinPowerWatts, " W") : "--",
                    s != null ? FmtPosInt(s.MaxPowerWatts, " W") : "--",
                    s != null ? FmtAvg(s.AvgPowerWatts, "0.0", " W") : "--",
                    SensorValueKind.Power);
            }

            // Memory & Storage
            if (st.DdrTemp > 0)
            {
                AddRow(rows, filter, g, "RAM Temperature (DDR5)",
                    FmtTemp(st.DdrTemp, tUnit, useF),
                    s != null ? FmtTemp(s.MinDdrTemp, tUnit, useF) : "--",
                    s != null ? FmtTemp(s.MaxDdrTemp, tUnit, useF) : "--",
                    s != null ? FmtTempAvg(s.AvgDdrTemp, tUnit, useF) : "--",
                    SensorValueKind.Temperature, TempSev(st.DdrTemp, SafetyPolicy.SysAutoOverrideDdrTempC, 75));
            }
            if (st.RamTotalGb > 0)
            {
                AddRow(rows, filter, g, "Memory Usage",
                    string.Format(CultureInfo.InvariantCulture, "{0:0.0} / {1:0.0} GB ({2}%)", st.RamUsedGb, st.RamTotalGb, st.RamLoadPct),
                    s != null ? FmtInt(s.MinRamLoad, "%") : "--",
                    s != null && s.MaxRamLoad > 0 ? FmtInt(s.MaxRamLoad, "%") : "--",
                    s != null && s.SampleCount > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.AvgRamLoad) : "--",
                    SensorValueKind.Percent, st.RamLoadPct >= 90 ? SensorSeverity.Warning : SensorSeverity.Normal);
            }
            if (st.NvmeTemp > 0)
            {
                AddRow(rows, filter, g, "NVMe SSD Temperature",
                    FmtTemp(st.NvmeTemp, tUnit, useF),
                    s != null ? FmtTemp(s.MinNvmeTemp, tUnit, useF) : "--",
                    s != null ? FmtTemp(s.MaxNvmeTemp, tUnit, useF) : "--",
                    s != null ? FmtTempAvg(s.AvgNvmeTemp, tUnit, useF) : "--",
                    SensorValueKind.Temperature, TempSev(st.NvmeTemp, 58, 70));
            }
            if (st.AmbientTemp > 0)
            {
                bool desk = st.IsDiscreteGpu || ctx.IsDesktopPlatform;
                AddRow(rows, filter, g, "Chassis Ambient",
                    FmtTemp(st.AmbientTemp, tUnit, useF),
                    s != null ? FmtTemp(s.MinAmbientTemp, tUnit, useF) : "--",
                    s != null ? FmtTemp(s.MaxAmbientTemp, tUnit, useF) : "--",
                    s != null ? FmtTempAvg(s.AvgAmbientTemp, tUnit, useF) : "--",
                    SensorValueKind.Temperature, TempSev(st.AmbientTemp, desk ? 70 : 45, desk ? 80 : 55));
            }

            // Fans
            AddRow(rows, filter, g, ctx.PrimaryFanLabel,
                string.Format(CultureInfo.InvariantCulture, "{0} RPM ({1}%)", st.Fan1Rpm, st.Fan1Pct),
                s != null ? FmtPosInt(s.MinFan1Rpm, " RPM") : "--",
                s != null ? FmtPosInt(s.MaxFan1Rpm, " RPM") : "--",
                s != null ? FmtAvg(s.AvgFan1Rpm, "0", " RPM") : "--",
                SensorValueKind.Fan);

            if (ctx.HasDualFans)
            {
                AddRow(rows, filter, g, ctx.SecondaryFanLabel,
                    string.Format(CultureInfo.InvariantCulture, "{0} RPM ({1}%)", st.Fan2Rpm, st.Fan2Pct),
                    s != null ? FmtPosInt(s.MinFan2Rpm, " RPM") : "--",
                    s != null ? FmtPosInt(s.MaxFan2Rpm, " RPM") : "--",
                    s != null ? FmtAvg(s.AvgFan2Rpm, "0", " RPM") : "--",
                    SensorValueKind.Fan);
            }

            if (st.ExtraFans != null)
            {
                for (int i = 0; i < st.ExtraFans.Length; i++)
                {
                    FanChannelReading ex = st.ExtraFans[i];
                    int fid = ex.FanId >= 3 ? ex.FanId : (3 + i);
                    string lbl = !string.IsNullOrEmpty(ex.Label) ? ex.Label : string.Format("Fan {0}", fid);
                    string cur = ex.HasTachometer
                        ? string.Format(CultureInfo.InvariantCulture, "{0} RPM ({1}%)", ex.Rpm, ex.DutyPct)
                        : string.Format(CultureInfo.InvariantCulture, "{0}% PWM", ex.DutyPct);
                    AddRow(rows, filter, g, lbl, cur,
                        (ex.HasTachometer && s != null) ? FmtPosInt(s.GetMinExtraFanRpm(fid), " RPM") : "--",
                        (ex.HasTachometer && s != null) ? FmtPosInt(s.GetMaxExtraFanRpm(fid), " RPM") : "--",
                        (ex.HasTachometer && s != null) ? FmtAvg(s.GetAvgExtraFanRpm(fid), "0", " RPM") : "--",
                        SensorValueKind.Fan);
                }
            }

            // FPS (if active or seen in session)
            if (st.RtssFps > 0 || (s != null && s.MaxFps > 0))
            {
                double ft = st.RtssFrametimeMs > 0 ? st.RtssFrametimeMs : (st.RtssFps > 0 ? (1000.0 / st.RtssFps) : 0.0);
                string cur = st.RtssFps > 0
                    ? string.Format(CultureInfo.InvariantCulture, "{0} FPS ({1:0.0} ms)", st.RtssFps, ft)
                    : "Standby";
                AddRow(rows, filter, g, "Frame Rate (FPS)", cur,
                    s != null ? FmtPosInt(s.MinFps, " FPS") : "--",
                    s != null ? FmtPosInt(s.MaxFps, " FPS") : "--",
                    s != null ? FmtAvg(s.AvgFps, "0.0", " FPS") : "--",
                    SensorValueKind.Fps);
            }
        }

        private static void BuildFullRows(
            List<SensorRow> rows,
            FanStatus st,
            TelemetrySessionStats s,
            SensorsTableContext ctx,
            string tUnit,
            string filter,
            HashSet<string> collapsedGroups)
        {
            bool useF = ctx.UseFahrenheit;
            string[] fanTargets = ctx.FanTargetSummaries ?? new string[6];

            // 1. CPU
            int hdr = rows.Count;
            if (BeginGroup(rows, filter, collapsedGroups, "CPU", "CPU: " + ctx.CpuTitle))
            {
                AddRow(rows, filter, "CPU", "CPU Package (Tctl/Tdie)",
                    FmtTemp(st.CpuTemp, tUnit, useF),
                    s != null ? FmtTemp(s.MinCpuTemp, tUnit, useF) : "--",
                    s != null ? FmtTemp(s.MaxCpuTemp, tUnit, useF) : "--",
                    s != null ? FmtTempAvg(s.AvgCpuTemp, tUnit, useF) : "--",
                    SensorValueKind.Temperature, TempSev(st.CpuTemp, 75, 88));

                if (st.CpuSocketTemp > 0)
                {
                    AddRow(rows, filter, "CPU", "CPU Socket",
                        FmtTemp(st.CpuSocketTemp, tUnit, useF),
                        s != null ? FmtTemp(s.MinCpuSocketTemp, tUnit, useF) : "--",
                        s != null ? FmtTemp(s.MaxCpuSocketTemp, tUnit, useF) : "--",
                        s != null ? FmtTempAvg(s.AvgCpuSocketTemp, tUnit, useF) : "--",
                        SensorValueKind.Temperature, TempSev(st.CpuSocketTemp, 75, 88));
                }

                AddRow(rows, filter, "CPU", "Total CPU Utilization",
                    string.Format(CultureInfo.InvariantCulture, "{0}%", Math.Max(0, st.CpuLoadPct)),
                    s != null ? FmtInt(s.MinCpuLoad, "%") : "--",
                    s != null && s.MaxCpuLoad > 0 ? FmtInt(s.MaxCpuLoad, "%") : "--",
                    s != null && s.SampleCount > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.AvgCpuLoad) : "--",
                    SensorValueKind.Percent);

                AddRow(rows, filter, "CPU", "Peak Core Boost Clock",
                    FmtPosInt(st.CpuClockMhz, " MHz"),
                    s != null ? FmtPosInt(s.MinCpuClockMhz, " MHz") : "--",
                    s != null ? FmtPosInt(s.MaxCpuClockMhz, " MHz") : "--",
                    s != null ? FmtAvg(s.AvgCpuClockMhz, "0", " MHz") : "--",
                    SensorValueKind.Clock);

                int effCpuW = st.EffectiveCpuPowerWatts;
                if (effCpuW > 0 || (s != null && s.MaxCpuPkgPowerWatts > 0))
                {
                    AddRow(rows, filter, "CPU", st.CpuPackagePowerWatts > 0 ? "CPU Package Power (RAPL)" : "CPU Core Power",
                        FmtPosInt(effCpuW, " W"),
                        s != null ? FmtPosInt(s.MinCpuPkgPowerWatts, " W") : "--",
                        s != null ? FmtPosInt(s.MaxCpuPkgPowerWatts, " W") : "--",
                        s != null ? FmtAvg(s.AvgCpuPkgPowerWatts, "0.0", " W") : "--",
                        SensorValueKind.Power);
                }
                if (st.SocPowerWatts > 0)
                {
                    AddRow(rows, filter, "CPU", "SoC Power (VDDCR_SOC)", FmtPosInt(st.SocPowerWatts, " W"), "--", "--", "--", SensorValueKind.Power);
                }
                if (st.VcoreVolts > 0.0)
                {
                    AddRow(rows, filter, "CPU", "CPU Vcore",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.000} V", st.VcoreVolts),
                        s != null ? FmtAvg(s.MinVcoreVolts, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.MaxVcoreVolts, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.AvgVcoreVolts, "0.000", " V") : "--",
                        SensorValueKind.Voltage);
                }
                if (st.VsocVolts > 0.0)
                {
                    AddRow(rows, filter, "CPU", "CPU NB/SoC (VSOC)",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.000} V", st.VsocVolts),
                        s != null ? FmtAvg(s.MinVsocVolts, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.MaxVsocVolts, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.AvgVsocVolts, "0.000", " V") : "--",
                        SensorValueKind.Voltage);
                }
                if (st.VddTdcCurrentAmps > 0.1)
                {
                    string tdcLabel = st.IsVrmCurrentEstimated ? "CPU TDC Current (Est)" : "CPU TDC Current";
                    string tdcPrefix = st.IsVrmCurrentEstimated ? "~" : "";
                    AddRow(rows, filter, "CPU", tdcLabel,
                        string.Format(CultureInfo.InvariantCulture, "{0}{1:0.0} A", tdcPrefix, st.VddTdcCurrentAmps),
                        s != null ? FmtAvg(s.MinVrmCurrentAmps, "0.0", " A") : "--",
                        s != null ? FmtAvg(s.MaxVrmCurrentAmps, "0.0", " A") : "--",
                        s != null ? FmtAvg(s.AvgVrmCurrentAmps, "0.0", " A") : "--",
                        SensorValueKind.Power);
                }
                if (st.VddEdcCurrentAmps > 0.1)
                {
                    string edcLabel = st.IsVrmCurrentEstimated ? "CPU EDC Current (Est)" : "CPU EDC Current";
                    string edcPrefix = st.IsVrmCurrentEstimated ? "~" : "";
                    AddRow(rows, filter, "CPU", edcLabel,
                        string.Format(CultureInfo.InvariantCulture, "{0}{1:0.0} A", edcPrefix, st.VddEdcCurrentAmps),
                        s != null ? FmtAvg(s.MinVddEdcAmps, "0.0", " A") : "--",
                        s != null ? FmtAvg(s.MaxVddEdcAmps, "0.0", " A") : "--",
                        s != null ? FmtAvg(s.AvgVddEdcAmps, "0.0", " A") : "--",
                        SensorValueKind.Power);
                }
                AddRow(rows, filter, "CPU", "Thermal Throttling (HTC / PROCHOT)",
                    (st.IsThermalThrottling || st.IsProchotAsserted) ? "YES" : "No",
                    "No",
                    (s != null && s.ThermalThrottleSampleCount > 0) ? "YES" : "No",
                    (s != null && s.SampleCount > 0) ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.ThermalThrottleSampleCount * 100.0 / s.SampleCount) : "0%",
                    SensorValueKind.Flag,
                    (st.IsThermalThrottling || st.IsProchotAsserted) ? SensorSeverity.Danger : SensorSeverity.Normal);
            }
            PruneEmptyGroupIfNeeded(rows, filter, collapsedGroups, hdr);

            // 2. Per-Core Clocks & Loads (collapsible)
            if (st.CpuCoreLoads != null && st.CpuCoreLoads.Length > 0)
            {
                hdr = rows.Count;
                string coreHdr = string.Format(CultureInfo.InvariantCulture, "CPU Per-Core Clocks & Usage ({0} Cores)", st.CpuCoreLoads.Length);
                if (BeginGroup(rows, filter, collapsedGroups, "Cores", coreHdr))
                {
                    for (int i = 0; i < st.CpuCoreLoads.Length; i++)
                    {
                        string archTag = "";
                        if (st.CpuIsHybrid && st.CpuCoreIsPerformance != null && i < st.CpuCoreIsPerformance.Length)
                        {
                            archTag = st.CpuCoreIsPerformance[i]
                                ? (" [" + (string.IsNullOrEmpty(st.CpuPerfCoreLabel) ? "P" : st.CpuPerfCoreLabel) + "]")
                                : (" [" + (string.IsNullOrEmpty(st.CpuEffCoreLabel) ? "E" : st.CpuEffCoreLabel) + "]");
                        }
                        if (st.CpuCoreClocksMhz != null && i < st.CpuCoreClocksMhz.Length && (st.CpuCoreClocksMhz[i] > 0 || (s != null && s.GetMaxCoreClock(i) > 0)))
                        {
                            AddRow(rows, filter, "Cores", string.Format(CultureInfo.InvariantCulture, "Core {0} Clock{1}", i, archTag),
                                FmtPosInt(st.CpuCoreClocksMhz[i], " MHz"),
                                s != null ? FmtPosInt(s.GetMinCoreClock(i), " MHz") : "--",
                                s != null ? FmtPosInt(s.GetMaxCoreClock(i), " MHz") : "--",
                                s != null ? FmtAvg(s.GetAvgCoreClock(i), "0", " MHz") : "--",
                                SensorValueKind.Clock, SensorSeverity.Normal, 1);
                        }
                        AddRow(rows, filter, "Cores", string.Format(CultureInfo.InvariantCulture, "Core {0} Usage{1}", i, archTag),
                            string.Format(CultureInfo.InvariantCulture, "{0}%", Math.Max(0, st.CpuCoreLoads[i])),
                            s != null ? FmtInt(s.GetMinCoreLoad(i), "%") : "--",
                            s != null ? FmtInt(s.GetMaxCoreLoad(i), "%") : "--",
                            s != null ? FmtAvg(s.GetAvgCoreLoad(i), "0.0", "%") : "--",
                            SensorValueKind.Percent, SensorSeverity.Normal, 1);
                    }
                }
                PruneEmptyGroupIfNeeded(rows, filter, collapsedGroups, hdr);
            }

            // 3. GPU / iGPU
            hdr = rows.Count;
            string gpuTitle = !string.IsNullOrEmpty(st.GpuName) ? (st.GpuShortLabel + ": " + st.GpuName) : st.GpuShortLabel;
            if (BeginGroup(rows, filter, collapsedGroups, "GPU", gpuTitle))
            {
                if (st.GpuTemp > 0)
                {
                    AddRow(rows, filter, "GPU", "GPU Core Temperature",
                        FmtTemp(st.GpuTemp, tUnit, useF),
                        s != null ? FmtTemp(s.MinGpuTemp, tUnit, useF) : "--",
                        s != null ? FmtTemp(s.MaxGpuTemp, tUnit, useF) : "--",
                        s != null ? FmtTempAvg(s.AvgGpuTemp, tUnit, useF) : "--",
                        SensorValueKind.Temperature, TempSev(st.GpuTemp, 70, 84));
                }
                if (st.GpuHotspotTemp > 0)
                {
                    AddRow(rows, filter, "GPU", "GPU Hot Spot Temperature",
                        FmtTemp(st.GpuHotspotTemp, tUnit, useF),
                        s != null ? FmtTemp(s.MinGpuHotspotTemp, tUnit, useF) : "--",
                        s != null ? FmtTemp(s.MaxGpuHotspotTemp, tUnit, useF) : "--",
                        s != null ? FmtTempAvg(s.AvgGpuHotspotTemp, tUnit, useF) : "--",
                        SensorValueKind.Temperature, TempSev(st.GpuHotspotTemp, 85, 98));
                }
                if (st.GpuMemTemp > 0)
                {
                    AddRow(rows, filter, "GPU", "GPU Memory / VRAM Junction",
                        FmtTemp(st.GpuMemTemp, tUnit, useF),
                        s != null ? FmtTemp(s.MinGpuMemTemp, tUnit, useF) : "--",
                        s != null ? FmtTemp(s.MaxGpuMemTemp, tUnit, useF) : "--",
                        s != null ? FmtTempAvg(s.AvgGpuMemTemp, tUnit, useF) : "--",
                        SensorValueKind.Temperature, TempSev(st.GpuMemTemp, 82, 95));
                }
                AddRow(rows, filter, "GPU", "GPU Core Load",
                    string.Format(CultureInfo.InvariantCulture, "{0}%", Math.Max(0, st.GfxActivityPct)),
                    s != null ? FmtInt(s.MinGpuLoad, "%") : "--",
                    s != null && s.MaxGpuLoad > 0 ? FmtInt(s.MaxGpuLoad, "%") : "--",
                    s != null && s.SampleCount > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.AvgGpuLoad) : "--",
                    SensorValueKind.Percent);

                if (st.GfxClockMhz > 0 || (s != null && s.MaxGfxClockMhz > 0))
                {
                    AddRow(rows, filter, "GPU", "GPU Clock",
                        FmtPosInt(st.GfxClockMhz, " MHz"),
                        s != null ? FmtPosInt(s.MinGfxClockMhz, " MHz") : "--",
                        s != null ? FmtPosInt(s.MaxGfxClockMhz, " MHz") : "--",
                        s != null ? FmtAvg(s.AvgGfxClockMhz, "0", " MHz") : "--",
                        SensorValueKind.Clock);
                }
                if (st.GfxVoltageMv > 0 || (s != null && s.MaxGfxVoltageMv > 0))
                {
                    AddRow(rows, filter, "GPU", "GPU Core Voltage",
                        st.GfxVoltageMv > 0 ? string.Format(CultureInfo.InvariantCulture, "{0} mV", st.GfxVoltageMv) : "--",
                        s != null ? FmtPosInt(s.MinGfxVoltageMv, " mV") : "--",
                        s != null ? FmtPosInt(s.MaxGfxVoltageMv, " mV") : "--",
                        s != null ? FmtAvg(s.AvgGfxVoltageMv, "0", " mV") : "--",
                        SensorValueKind.Voltage);
                }
                int effGpuW = st.EffectiveGpuPowerWatts;
                if (effGpuW > 0 || (s != null && s.MaxGpuPowerWatts > 0))
                {
                    AddRow(rows, filter, "GPU", st.IsDiscreteGpu ? "GPU Board Power (TBP)" : "iGPU GFX Power",
                        FmtPosInt(effGpuW, " W"),
                        s != null ? FmtPosInt(s.MinGpuPowerWatts, " W") : "--",
                        s != null ? FmtPosInt(s.MaxGpuPowerWatts, " W") : "--",
                        s != null ? FmtAvg(s.AvgGpuPowerWatts, "0.0", " W") : "--",
                        SensorValueKind.Power);
                }
                if (st.GpuFanSupported)
                {
                    string pct = st.GpuFanPct >= 0 ? string.Format(CultureInfo.InvariantCulture, " ({0}%)", st.GpuFanPct) : "";
                    AddRow(rows, filter, "GPU", "GPU Fan",
                        string.Format(CultureInfo.InvariantCulture, "{0} RPM{1}", st.GpuFanRpm, pct),
                        s != null ? FmtPosInt(s.MinGpuFanRpm, " RPM") : "--",
                        s != null ? FmtPosInt(s.MaxGpuFanRpm, " RPM") : "--",
                        s != null ? FmtAvg(s.AvgGpuFanRpm, "0", " RPM") : "--",
                        SensorValueKind.Fan);
                }
                if (!string.IsNullOrEmpty(st.RadeonFeaturesSummary))
                {
                    AddRow(rows, filter, "GPU", "Active Radeon Features", st.RadeonFeaturesSummary, "--", "--", "--", SensorValueKind.Flag);
                }
            }
            PruneEmptyGroupIfNeeded(rows, filter, collapsedGroups, hdr);

            // 3b. NPU / AI Engine (collapsible, shown whenever NPU hardware is detected even at 0% idle)
            if (st.HasNpu || st.NpuActivityPct > 0 || st.NpuClockMhz > 0)
            {
                hdr = rows.Count;
                string npuTitle = !string.IsNullOrEmpty(st.NpuName) ? ("NPU: " + st.NpuName) : "NPU: Ryzen AI Engine";
                if (BeginGroup(rows, filter, collapsedGroups, "NPU", npuTitle))
                {
                    int npuPct = Math.Max(0, st.NpuActivityPct);
                    AddRow(rows, filter, "NPU", "NPU Utilization",
                        string.Format(CultureInfo.InvariantCulture, "{0}%", npuPct),
                        (s != null && s.NpuSampleCount > 0) ? FmtInt(s.MinNpuActivityPct, "%") : "--",
                        (s != null && s.NpuSampleCount > 0) ? FmtInt(s.MaxNpuActivityPct, "%") : "--",
                        (s != null && s.NpuSampleCount > 0) ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.AvgNpuActivityPct) : "--",
                        SensorValueKind.Percent);
                    AddRow(rows, filter, "NPU", "NPU Clock",
                        st.NpuClockMhz > 0 ? FmtPosInt(st.NpuClockMhz, " MHz") : "Idle (0 MHz)",
                        s != null ? FmtPosInt(s.MinNpuClockMhz, " MHz") : "--",
                        s != null ? FmtPosInt(s.MaxNpuClockMhz, " MHz") : "--",
                        s != null ? FmtAvg(s.AvgNpuClockMhz, "0", " MHz") : "--",
                        SensorValueKind.Clock);
                }
                PruneEmptyGroupIfNeeded(rows, filter, collapsedGroups, hdr);
            }

            // 4. Memory (DDR4 / DDR5)
            hdr = rows.Count;
            if (BeginGroup(rows, filter, collapsedGroups, "Memory", "Memory (DDR5 / System RAM)"))
            {
                if (st.DdrTemp > 0)
                {
                    AddRow(rows, filter, "Memory", st.IsDdrEstimated ? "RAM Temp (Modeled)" : "RAM Hottest DIMM",
                        FmtTemp(st.DdrTemp, tUnit, useF),
                        s != null ? FmtTemp(s.MinDdrTemp, tUnit, useF) : "--",
                        s != null ? FmtTemp(s.MaxDdrTemp, tUnit, useF) : "--",
                        s != null ? FmtTempAvg(s.AvgDdrTemp, tUnit, useF) : "--",
                        SensorValueKind.Temperature, TempSev(st.DdrTemp, SafetyPolicy.SysAutoOverrideDdrTempC, 75));
                }
                if (st.DdrStickCount >= 2 && st.DdrTemp1 > 0 && st.DdrTemp2 > 0)
                {
                    AddRow(rows, filter, "Memory", "DIMM Slot 1 (SPD Hub)",
                        FmtTemp(st.DdrTemp1, tUnit, useF),
                        s != null ? FmtTemp(s.MinDdrTemp1, tUnit, useF) : "--",
                        s != null ? FmtTemp(s.MaxDdrTemp1, tUnit, useF) : "--",
                        s != null ? FmtTempAvg(s.AvgDdrTemp1, tUnit, useF) : "--",
                        SensorValueKind.Temperature);
                    AddRow(rows, filter, "Memory", "DIMM Slot 2 (SPD Hub)",
                        FmtTemp(st.DdrTemp2, tUnit, useF),
                        s != null ? FmtTemp(s.MinDdrTemp2, tUnit, useF) : "--",
                        s != null ? FmtTemp(s.MaxDdrTemp2, tUnit, useF) : "--",
                        s != null ? FmtTempAvg(s.AvgDdrTemp2, tUnit, useF) : "--",
                        SensorValueKind.Temperature);
                    AddRow(rows, filter, "Memory", "Dual-Stick Spread (ΔT)",
                        string.Format(CultureInfo.InvariantCulture, "Δ{0}{1}", TelemetrySessionStats.ToDisplayTempDelta(st.DdrTempSpread, useF), tUnit),
                        "--", "--", "--", SensorValueKind.Temperature);
                }
                if (st.RamTotalGb > 0)
                {
                    AddRow(rows, filter, "Memory", "Physical Memory Load",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.0}/{1:0.0}G ({2}%)", st.RamUsedGb, st.RamTotalGb, st.RamLoadPct),
                        s != null ? FmtInt(s.MinRamLoad, "%") : "--",
                        s != null && s.MaxRamLoad > 0 ? FmtInt(s.MaxRamLoad, "%") : "--",
                        s != null && s.SampleCount > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.AvgRamLoad) : "--",
                        SensorValueKind.Percent, st.RamLoadPct >= 90 ? SensorSeverity.Warning : SensorSeverity.Normal);
                }
                if (st.RamSpeedMhz > 0)
                {
                    AddRow(rows, filter, "Memory",
                        st.IsSystemRamSpeedRatedOnly ? "Memory Transfer Rate (Rated Max)" : "Memory Transfer Rate",
                        string.Format(CultureInfo.InvariantCulture, "{0} MT/s", st.RamSpeedMhz), "--", "--", "--", SensorValueKind.Clock);
                }
                if (st.FabricClockMhz > 0)
                {
                    AddRow(rows, filter, "Memory", st.IsFabricSynced ? "Infinity Fabric (FCLK 1:1)" : "Infinity Fabric (FCLK)",
                        FmtPosInt(st.FabricClockMhz, " MHz"),
                        s != null ? FmtPosInt(s.MinFabricClockMhz, " MHz") : "--",
                        s != null ? FmtPosInt(s.MaxFabricClockMhz, " MHz") : "--",
                        "--", SensorValueKind.Clock);
                }
                if (st.RamPowerWatts > 0)
                {
                    AddRow(rows, filter, "Memory", "RAM Power (Estimated)",
                        string.Format(CultureInfo.InvariantCulture, "~{0:0.0} W", st.RamPowerWatts),
                        s != null ? FmtAvg(s.MinRamPowerWatts, "0.0", " W") : "--",
                        s != null ? FmtAvg(s.MaxRamPowerWatts, "0.0", " W") : "--",
                        s != null ? FmtAvg(s.AvgRamPowerWatts, "0.0", " W") : "--",
                        SensorValueKind.Power);
                }
            }
            PruneEmptyGroupIfNeeded(rows, filter, collapsedGroups, hdr);

            // 5. Storage (NVMe & SATA)
            hdr = rows.Count;
            if (BeginGroup(rows, filter, collapsedGroups, "Storage", "Storage (NVMe & SATA S.M.A.R.T.)"))
            {
                if (st.NvmeTemp > 0)
                {
                    string d1 = !string.IsNullOrEmpty(st.NvmeModel) ? st.NvmeModel : "NVMe SSD #1";
                    AddRow(rows, filter, "Storage", d1 + " Temp",
                        FmtTemp(st.NvmeTemp, tUnit, useF),
                        s != null ? FmtTemp(s.MinNvmeTemp, tUnit, useF) : "--",
                        s != null ? FmtTemp(s.MaxNvmeTemp, tUnit, useF) : "--",
                        s != null ? FmtTempAvg(s.AvgNvmeTemp, tUnit, useF) : "--",
                        SensorValueKind.Temperature, TempSev(st.NvmeTemp, 58, 70));
                }
                if (st.NvmeHealthPct > 0)
                {
                    AddRow(rows, filter, "Storage", "NVMe #1 Remaining Life",
                        string.Format(CultureInfo.InvariantCulture, "{0}% (Wear {1}%)", st.NvmeHealthPct, st.NvmeWearPct),
                        "--", "--", "--", SensorValueKind.Percent, st.NvmeHealthPct <= 20 ? SensorSeverity.Warning : SensorSeverity.Normal);
                }
                if (st.Nvme2Temp > 0)
                {
                    string d2 = !string.IsNullOrEmpty(st.Nvme2Model) ? st.Nvme2Model : "NVMe SSD #2";
                    AddRow(rows, filter, "Storage", d2 + " Temp",
                        FmtTemp(st.Nvme2Temp, tUnit, useF),
                        s != null ? FmtTemp(s.MinNvme2Temp, tUnit, useF) : "--",
                        s != null ? FmtTemp(s.MaxNvme2Temp, tUnit, useF) : "--",
                        s != null ? FmtTempAvg(s.AvgNvme2Temp, tUnit, useF) : "--",
                        SensorValueKind.Temperature, TempSev(st.Nvme2Temp, 58, 70));
                }
                if (st.HddTemp > 0)
                {
                    string hddName = !string.IsNullOrEmpty(st.HddHottestModel) ? st.HddHottestModel : "SATA / HDD Hottest";
                    AddRow(rows, filter, "Storage", hddName + " Temp",
                        FmtTemp(st.HddTemp, tUnit, useF),
                        s != null ? FmtTemp(s.MinHddTemp, tUnit, useF) : "--",
                        s != null ? FmtTemp(s.MaxHddTemp, tUnit, useF) : "--",
                        s != null ? FmtTempAvg(s.AvgHddTemp, tUnit, useF) : "--",
                        SensorValueKind.Temperature, TempSev(st.HddTemp, 48, 55));
                }
                if (st.NvmeTemp > 0)
                {
                    AddRow(rows, filter, "Storage", "NVMe Throughput (R / W)",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.#}R/{1:0.#}W MB/s", st.NvmeReadMBs, st.NvmeWriteMBs),
                        string.Format(CultureInfo.InvariantCulture, "QD {0}", st.NvmeQueueDepth), "--", "--", SensorValueKind.Generic);
                }
                if (st.NvmePowerWatts > 0)
                {
                    AddRow(rows, filter, "Storage", "NVMe Storage Power (Est)",
                        string.Format(CultureInfo.InvariantCulture, "~{0:0.0} W", st.NvmePowerWatts),
                        "--", "--", "--", SensorValueKind.Power);
                }
            }
            PruneEmptyGroupIfNeeded(rows, filter, collapsedGroups, hdr);

            // 6. Motherboard, Chassis & Power Rails
            hdr = rows.Count;
            if (BeginGroup(rows, filter, collapsedGroups, "Board", "Motherboard & Power Rails: " + ctx.BoardTitle))
            {
                int pwrW = st.IsDiscreteGpu ? st.TotalSystemPowerWatts : st.ApuPowerWatts;
                if (pwrW > 0)
                {
                    AddRow(rows, filter, "Board", st.IsDiscreteGpu ? "Total System Power (Est)" : "APU Package Power (PPT)",
                        FmtPosInt(pwrW, " W"),
                        s != null ? FmtPosInt(s.MinPowerWatts, " W") : "--",
                        s != null ? FmtPosInt(s.MaxPowerWatts, " W") : "--",
                        s != null ? FmtAvg(s.AvgPowerWatts, "0.0", " W") : "--",
                        SensorValueKind.Power);
                }
                if (st.AmbientTemp > 0)
                {
                    bool desk = st.IsDiscreteGpu || ctx.IsDesktopPlatform;
                    AddRow(rows, filter, "Board", st.IsAmbientEstimated ? "Chassis Ambient [Est]" : "Chassis / Board Ambient",
                        FmtTemp(st.AmbientTemp, tUnit, useF),
                        s != null ? FmtTemp(s.MinAmbientTemp, tUnit, useF) : "--",
                        s != null ? FmtTemp(s.MaxAmbientTemp, tUnit, useF) : "--",
                        s != null ? FmtTempAvg(s.AvgAmbientTemp, tUnit, useF) : "--",
                        SensorValueKind.Temperature, TempSev(st.AmbientTemp, desk ? 70 : 45, desk ? 80 : 55));
                }
                if (st.PchTemp > 0)
                {
                    AddRow(rows, filter, "Board", "Chipset / PCH",
                        FmtTemp(st.PchTemp, tUnit, useF),
                        s != null ? FmtTemp(s.MinPchTemp, tUnit, useF) : "--",
                        s != null ? FmtTemp(s.MaxPchTemp, tUnit, useF) : "--",
                        s != null ? FmtTempAvg(s.AvgPchTemp, tUnit, useF) : "--",
                        SensorValueKind.Temperature, TempSev(st.PchTemp, 70, 82));
                }
                if (st.VrmTemp > 0)
                {
                    AddRow(rows, filter, "Board", st.IsVrmEstimated ? "VRM MOS [Est]" : "VRM MOS",
                        FmtTemp(st.VrmTemp, tUnit, useF),
                        s != null ? FmtTemp(s.MinVrmTemp, tUnit, useF) : "--",
                        s != null ? FmtTemp(s.MaxVrmTemp, tUnit, useF) : "--",
                        s != null ? FmtTempAvg(s.AvgVrmTemp, tUnit, useF) : "--",
                        SensorValueKind.Temperature, TempSev(st.VrmTemp, 80, 95));
                }
                if (st.Rail12V > 0.0)
                {
                    bool rail12Warn = (st.Rail12V < 11.40 || st.Rail12V > 12.60);
                    AddRow(rows, filter, "Board", "ATX +12V Rail",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.000} V", st.Rail12V),
                        s != null ? FmtAvg(s.MinRail12V, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.MaxRail12V, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.AvgRail12V, "0.000", " V") : "--",
                        SensorValueKind.Voltage, rail12Warn ? SensorSeverity.Warning : SensorSeverity.Normal);
                }
                if (st.Rail5V > 0.0)
                {
                    bool rail5Warn = (st.Rail5V < 4.75 || st.Rail5V > 5.25);
                    AddRow(rows, filter, "Board", "ATX +5V Rail",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.000} V", st.Rail5V),
                        s != null ? FmtAvg(s.MinRail5V, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.MaxRail5V, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.AvgRail5V, "0.000", " V") : "--",
                        SensorValueKind.Voltage, rail5Warn ? SensorSeverity.Warning : SensorSeverity.Normal);
                }
                if (st.Rail33V > 0.0)
                {
                    bool rail33Warn = (st.Rail33V < 3.135 || st.Rail33V > 3.465);
                    AddRow(rows, filter, "Board", "ATX +3.3V Rail",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.000} V", st.Rail33V),
                        s != null ? FmtAvg(s.MinRail33V, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.MaxRail33V, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.AvgRail33V, "0.000", " V") : "--",
                        SensorValueKind.Voltage, rail33Warn ? SensorSeverity.Warning : SensorSeverity.Normal);
                }
                if (st.DcInputVolts > 0.1)
                {
                    AddRow(rows, filter, "Board", "DC Input Rail",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.00} V", st.DcInputVolts),
                        s != null ? FmtAvg(s.MinDcInputVolts, "0.00", " V") : "--",
                        s != null ? FmtAvg(s.MaxDcInputVolts, "0.00", " V") : "--",
                        s != null ? FmtAvg(s.AvgDcInputVolts, "0.00", " V") : "--",
                        SensorValueKind.Voltage);
                }
            }
            PruneEmptyGroupIfNeeded(rows, filter, collapsedGroups, hdr);

            // 7. Cooling Fans (1..6)
            hdr = rows.Count;
            if (BeginGroup(rows, filter, collapsedGroups, "Fans", "Cooling Fans & Targets"))
            {
                AddRow(rows, filter, "Fans", ctx.PrimaryFanLabel + " Speed",
                    string.Format(CultureInfo.InvariantCulture, "{0} RPM", st.Fan1Rpm),
                    s != null ? FmtPosInt(s.MinFan1Rpm, " RPM") : "--",
                    s != null ? FmtPosInt(s.MaxFan1Rpm, " RPM") : "--",
                    s != null ? FmtAvg(s.AvgFan1Rpm, "0", " RPM") : "--",
                    SensorValueKind.Fan);
                AddRow(rows, filter, "Fans", ctx.PrimaryFanLabel + " PWM / Target",
                    string.Format(CultureInfo.InvariantCulture, "{0}%", st.Fan1Pct),
                    string.Format(CultureInfo.InvariantCulture, "Floor {0}%", FanCurveProfile.ApuMinSpinPct),
                    "100%",
                    (fanTargets.Length > 0 && !string.IsNullOrEmpty(fanTargets[0])) ? fanTargets[0] : "Auto",
                    SensorValueKind.Percent, SensorSeverity.Normal, 1);

                if (ctx.HasDualFans)
                {
                    AddRow(rows, filter, "Fans", ctx.SecondaryFanLabel + " Speed",
                        string.Format(CultureInfo.InvariantCulture, "{0} RPM", st.Fan2Rpm),
                        s != null ? FmtPosInt(s.MinFan2Rpm, " RPM") : "--",
                        s != null ? FmtPosInt(s.MaxFan2Rpm, " RPM") : "--",
                        s != null ? FmtAvg(s.AvgFan2Rpm, "0", " RPM") : "--",
                        SensorValueKind.Fan);
                    AddRow(rows, filter, "Fans", ctx.SecondaryFanLabel + " PWM / Target",
                        string.Format(CultureInfo.InvariantCulture, "{0}%", st.Fan2Pct),
                        string.Format(CultureInfo.InvariantCulture, "Floor {0}%", FanCurveProfile.SysMinSpinPct),
                        "100%",
                        (fanTargets.Length > 1 && !string.IsNullOrEmpty(fanTargets[1])) ? fanTargets[1] : "Auto",
                        SensorValueKind.Percent, SensorSeverity.Normal, 1);
                }

                if (st.ExtraFans != null)
                {
                    for (int i = 0; i < st.ExtraFans.Length; i++)
                    {
                        FanChannelReading ex = st.ExtraFans[i];
                        int fid = ex.FanId >= 3 ? ex.FanId : (3 + i);
                        string lbl = !string.IsNullOrEmpty(ex.Label) ? ex.Label : string.Format("Fan {0}", fid);
                        AddRow(rows, filter, "Fans", lbl + " Speed",
                            ex.HasTachometer ? string.Format(CultureInfo.InvariantCulture, "{0} RPM", ex.Rpm) : "PWM-Only",
                            (ex.HasTachometer && s != null) ? FmtPosInt(s.GetMinExtraFanRpm(fid), " RPM") : "--",
                            (ex.HasTachometer && s != null) ? FmtPosInt(s.GetMaxExtraFanRpm(fid), " RPM") : "--",
                            (ex.HasTachometer && s != null) ? FmtAvg(s.GetAvgExtraFanRpm(fid), "0", " RPM") : "--",
                            SensorValueKind.Fan);
                        int tIdx = fid - 1;
                        string tSum = (tIdx >= 0 && tIdx < fanTargets.Length && !string.IsNullOrEmpty(fanTargets[tIdx]))
                            ? fanTargets[tIdx] : "Auto";
                        AddRow(rows, filter, "Fans", lbl + " PWM / Target",
                            string.Format(CultureInfo.InvariantCulture, "{0}%", ex.DutyPct),
                            string.Format(CultureInfo.InvariantCulture, "Floor {0}%", FanCurveProfile.GetMinSpinPct(fid)),
                            "100%",
                            tSum,
                            SensorValueKind.Percent, SensorSeverity.Normal, 1);
                    }
                }
            }
            PruneEmptyGroupIfNeeded(rows, filter, collapsedGroups, hdr);

            // 8. PresentMon / Frame Pacing
            hdr = rows.Count;
            string perfTitle = !string.IsNullOrEmpty(st.RtssProcessName)
                ? ("PresentMon / FPS [" + st.RtssProcessName + "]")
                : "PresentMon / Frame Pacing";
            if (BeginGroup(rows, filter, collapsedGroups, "Perf", perfTitle))
            {
                AddRow(rows, filter, "Perf", "Framerate",
                    st.RtssFps > 0 ? string.Format(CultureInfo.InvariantCulture, "{0} FPS", st.RtssFps) : "Standby",
                    s != null ? FmtPosInt(s.MinFps, " FPS") : "--",
                    s != null ? FmtPosInt(s.MaxFps, " FPS") : "--",
                    s != null ? FmtAvg(s.AvgFps, "0.0", " FPS") : "--",
                    SensorValueKind.Fps);

                double ft = st.RtssFrametimeMs > 0 ? st.RtssFrametimeMs : (st.RtssFps > 0 ? (1000.0 / st.RtssFps) : 0.0);
                AddRow(rows, filter, "Perf", "Frame Time",
                    ft > 0.0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} ms", ft) : "--",
                    s != null ? FmtAvg(s.MinFrametimeMs, "0.0", " ms") : "--",
                    s != null ? FmtAvg(s.MaxFrametimeMs, "0.0", " ms") : "--",
                    s != null ? FmtAvg(s.AvgFrametimeMs, "0.0", " ms") : "--",
                    SensorValueKind.Fps);

                int p1 = st.RtssP1LowFps > 0 ? st.RtssP1LowFps : (s != null ? s.P1LowFps : 0);
                int p01 = st.RtssP01LowFps > 0 ? st.RtssP01LowFps : (s != null ? s.P01LowFps : 0);
                if (p1 > 0 || p01 > 0)
                {
                    AddRow(rows, filter, "Perf", "Framerate 1% Low", p1 > 0 ? (p1 + " FPS") : "--", "--", "--", "--", SensorValueKind.Fps);
                    AddRow(rows, filter, "Perf", "Framerate 0.1% Low", p01 > 0 ? (p01 + " FPS") : "--", "--", "--", "--", SensorValueKind.Fps);
                }
                if (st.DisplayLatencyMs > 0.0 || (s != null && s.MaxLatencyMs > 0.0))
                {
                    AddRow(rows, filter, "Perf", "Display Latency (ETW)",
                        st.DisplayLatencyMs > 0.0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} ms", st.DisplayLatencyMs) : "--",
                        s != null ? FmtAvg(s.MinLatencyMs, "0.0", " ms") : "--",
                        s != null ? FmtAvg(s.MaxLatencyMs, "0.0", " ms") : "--",
                        s != null ? FmtAvg(s.AvgLatencyMs, "0.0", " ms") : "--",
                        SensorValueKind.Fps);
                }
                if (st.RenderLatencyMs > 0.0 || (s != null && s.MaxRenderLatencyMs > 0.0))
                {
                    AddRow(rows, filter, "Perf", "Render Latency (ETW)",
                        st.RenderLatencyMs > 0.0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} ms", st.RenderLatencyMs) : "--",
                        s != null ? FmtAvg(s.MinRenderLatencyMs, "0.0", " ms") : "--",
                        s != null ? FmtAvg(s.MaxRenderLatencyMs, "0.0", " ms") : "--",
                        s != null ? FmtAvg(s.AvgRenderLatencyMs, "0.0", " ms") : "--",
                        SensorValueKind.Fps);
                }
                if (!string.IsNullOrEmpty(st.PresentFlipMode))
                {
                    AddRow(rows, filter, "Perf", "Present Flip Mode", st.PresentFlipMode, "--", "--", "--", SensorValueKind.Flag);
                }
                if (!string.IsNullOrEmpty(st.FrameGenSummary))
                {
                    AddRow(rows, filter, "Perf", "Frame Generation / Upscaler", st.FrameGenSummary, "--", "--", "--", SensorValueKind.Flag);
                }
            }
            PruneEmptyGroupIfNeeded(rows, filter, collapsedGroups, hdr);
        }
    }
}
