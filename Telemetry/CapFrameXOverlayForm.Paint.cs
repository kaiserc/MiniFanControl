using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

namespace MiniFanControl
{
    public partial class CapFrameXOverlayForm
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

                float sc = _effectiveScale > 0 ? _effectiveScale : GetScaleMultiplier();
                int scaledGraphH = _effectiveGraphHeight > 0 ? _effectiveGraphHeight : (int)Math.Round(GraphHeight * sc);
                bool showSpark = (GraphMode == 1 || GraphMode == 3);
                int rowH = _effectiveRowHeight > 0 ? _effectiveRowHeight : (int)Math.Round((showSpark ? 25 : 21) * sc);

                bool oled = OledSafeMode;
                bool standby = !oled && IsStandbyOledTheme;
                bool xmas = !oled && !standby && IsXmasTheme;
                bool radeon = !oled && !standby && !xmas && ((MatchAppTheme && IsRadeonTheme) || (!MatchAppTheme && IsRadeonTheme));
                bool afterburner = !oled && !standby && !xmas && ((MatchAppTheme && IsAfterburnerTheme) || (!MatchAppTheme && IsAfterburnerTheme));
                Color bg = oled ? Color.FromArgb(6, 6, 8) : (standby ? Color.FromArgb(0x09, 0x09, 0x0B) : (xmas ? OsdBgXmas : (afterburner ? OsdBgAfterburner : (radeon ? OsdBgRadeon : OsdBgDark))));
                Color border = oled ? Color.FromArgb(24, 24, 28) : (standby ? Color.FromArgb(0x26, 0x26, 0x2B) : (xmas ? OsdBorderXmas : (afterburner ? OsdBorderAfterburner : (radeon ? OsdBorderRadeon : OsdBorderDark))));
                Color accentCol = oled ? Color.FromArgb(0x9E, 0x89, 0x62) : (standby ? Color.FromArgb(0xFF, 0x55, 0x22) : (xmas ? XmasRed : (afterburner ? AbGreen : (radeon ? CfxRuby : CfxAmber))));
                Color cpuCol = oled ? Color.FromArgb(0xA4, 0xAE, 0xB8) : (standby ? Color.FromArgb(0xF4, 0xF4, 0xF5) : (xmas ? XmasBlack : (afterburner ? AbGreen : (radeon ? CfxRuby : CfxCyan))));
                Color gpuCol = oled ? Color.FromArgb(0x9A, 0xAD, 0x9E) : (standby ? Color.FromArgb(0xD4, 0xD4, 0xD8) : (xmas ? XmasRedDeep : (afterburner ? AbCyan : (radeon ? CfxCyan : CfxGreen))));
                Color pwrCol = oled ? Color.FromArgb(0xB2, 0xA2, 0x7A) : (standby ? Color.FromArgb(0xFF, 0x55, 0x22) : (xmas ? XmasRed : (afterburner ? AbAmber : CfxYellow)));
                Color apuCol = oled ? Color.FromArgb(0xA0, 0x9A, 0xB2) : (standby ? Color.FromArgb(0xE4, 0xE4, 0xE7) : (xmas ? XmasRed : (afterburner ? AbGreen : CfxViolet)));
                Color sysCol = oled ? Color.FromArgb(0x8E, 0xA8, 0xA8) : (standby ? Color.FromArgb(0xA1, 0xA1, 0xAA) : (xmas ? XmasBlack : (afterburner ? AbCyan : CfxTeal)));

            g.Clear(bg);

            // Left accent bar (suppressed in OLED Safe Mode to eliminate static bright vertical bars)
            if (!oled)
            {
                using (Brush accentBrush = new SolidBrush(accentCol))
                {
                    g.FillRectangle(accentBrush, 1, 2, Math.Max(3, (int)Math.Round(3 * sc)), Math.Max(1, Height - 4));
                }
                if (!xmas && Width > 16 && Height > 8)
                {
                    using (Pen topHiPen = new Pen(Color.FromArgb(24, 255, 255, 255), 1f))
                    {
                        int barRight = 1 + Math.Max(3, (int)Math.Round(3 * sc));
                        g.DrawLine(topHiPen, barRight, 1, Width - 2, 1);
                    }
                }
            }
            if (xmas && Width > 90 && Height > 36)
            {
                Win11VisualStyle.DrawSnowflake(g, Width - 14f * sc, 13f * sc, 7.5f * sc, Color.FromArgb(42, XmasRed), Math.Max(1f, sc));
            }

            bool showCombined = ShowLiveTrend;

            string cpuVal = FormatCpuOverlayValue();
            bool vertShowGpuTemp = ShowGpu;
            string gpuVal = FormatGpuOverlayValue();

            string pwrVal = FormatPowerOverlayValue();
            string f1Val  = (IsEffectivelyReadOnly() && _status.Fan1Rpm <= 0) ? "--" : string.Format("{0}", _status.Fan1Rpm);
            string f2Val  = (IsEffectivelyReadOnly() && _status.Fan2Rpm <= 0) ? "--" : string.Format("{0}", _status.Fan2Rpm);

            string cpuPeak = FormatCpuOverlayPeak();
            string gpuPeak = FormatGpuOverlayPeak();
            string nvmePeak = FormatSingleTracker(Stats != null ? Stats.MinNvmeTemp : int.MaxValue, Stats != null ? Stats.MaxNvmeTemp : 0, Stats != null ? Stats.AvgNvmeTemp : 0.0, "°");
            string pwrPeak = FormatSingleTracker(Stats != null ? Stats.MinPowerWatts : int.MaxValue, Stats != null ? Stats.MaxPowerWatts : 0, Stats != null ? Stats.AvgPowerWatts : 0.0, "W");
            string ramPeak = FormatRamOverlayPeak();

            using (Brush bLabel  = new SolidBrush(accentCol))
            using (Brush bCpu    = new SolidBrush(cpuCol))
            using (Brush bGpu    = new SolidBrush(gpuCol))
            using (Brush bPwr    = new SolidBrush(pwrCol))
            using (Brush bApu    = new SolidBrush(apuCol))
            using (Brush bSys    = new SolidBrush(sysCol))
            using (Brush bNvme   = new SolidBrush(xmas ? XmasCharcoal : CfxTeal))
            using (Brush bRam    = new SolidBrush(xmas ? XmasBlack : Color.FromArgb(0x81, 0x8C, 0xF8)))
            using (Brush bWhite  = new SolidBrush(xmas ? XmasBlack : CfxWhite))
            using (Brush bPeak   = new SolidBrush(xmas ? Color.FromArgb(190, 0x52, 0x52, 0x5B) : Color.FromArgb(170, 203, 213, 225)))
            using (Pen sepPen    = new Pen(xmas ? Color.FromArgb(65, 0x18, 0x18, 0x1B) : border, 1f))
            {
                if (!VerticalLayout || EdgeStripLayout)
                {
                    bool graphsOnly = (GraphMode == 4);
                    Color fpsCol = xmas ? XmasBlack : Color.FromArgb(0x38, 0xBD, 0xF8);
                    Color lowCol = xmas ? XmasRedDeep : Color.FromArgb(0xFB, 0x71, 0x85);
                    Color loadCol = xmas ? XmasCharcoal : (radeon ? CfxCyan : Color.FromArgb(0xC0, 0x84, 0xFC));

                    if (!graphsOnly)
                    {
                    using (Brush bFps = new SolidBrush(fpsCol))
                    using (Brush bLow = new SolidBrush(lowCol))
                    using (Brush bLoad = new SolidBrush(loadCol))
                    using (Brush bFclk = new SolidBrush(xmas ? XmasCharcoal : Color.FromArgb(0x10, 0xB9, 0x81)))
                    using (Brush bVrm = new SolidBrush(xmas ? XmasRedDeep : Color.FromArgb(0xF5, 0x9E, 0x0B)))
                    using (Brush bNpu = new SolidBrush(xmas ? XmasBlack : Color.FromArgb(0x38, 0xBD, 0xF8)))
                    {
                        List<HorizColumn> horizCols = BuildHorizontalColumns(
                            g, sc, showSpark,
                            bLabel, bCpu, bGpu, bNvme, bPwr, bRam, bFps, bLow, bLoad, bApu, bSys, bWhite, bPeak,
                            bFclk, bVrm, bNpu,
                            cpuCol, gpuCol, pwrCol, loadCol, apuCol, sysCol);

                        float totalMinW = 0f;
                        for (int i = 0; i < horizCols.Count; i++)
                        {
                            totalMinW += horizCols[i].MinWidth;
                        }

                        float availW = Math.Max(10f, (float)Width - (16f * sc));
                        float surplus = Math.Max(0f, availW - totalMinW);

                        float curX = 8f * sc;
                        for (int i = 0; i < horizCols.Count; i++)
                        {
                            HorizColumn col = horizCols[i];
                            float wAlloc = col.MinWidth;
                            if (totalMinW > 0f)
                            {
                                if (availW < totalMinW)
                                {
                                    wAlloc = Math.Max(30f * sc, col.MinWidth * (availW / totalMinW));
                                }
                                else if (surplus > 0f)
                                {
                                    wAlloc += surplus * (col.MinWidth / totalMinW);
                                }
                            }
                            col.AllocatedWidth = wAlloc;
                            col.StartX = curX;
                            curX += wAlloc;
                        }

                        for (int i = 0; i < horizCols.Count; i++)
                        {
                            HorizColumn col = horizCols[i];
                            bool drawSep = (i > 0);
                            if (col.Key == "RADEON")
                            {
                                DrawHorizontalRadeonTagsCell(g, col.StartX, col.AllocatedWidth, drawSep, col.RadeonTags, col.LabelBrush, sepPen, sc);
                            }
                            else
                            {
                                DrawHorizCell(g, col.StartX, col.AllocatedWidth, drawSep, col.Label, col.Value, col.Peak, col.LabelBrush, col.ValueBrush, col.PeakBrush, sepPen, col.SparkSamples, col.SparkColor, sc);
                            }
                        }
                    }
                    }

                    int curY = graphsOnly ? (int)Math.Round(6 * sc) : ((CountVisibleMetrics() > 0) ? (int)Math.Round((showSpark ? 58 : 42) * sc) : (int)Math.Round(24 * sc));

                    if (!graphsOnly)
                    {
                        if (ShowCpuCores && _status.CpuCoreLoads != null && _status.CpuCoreLoads.Length > 0)
                        {
                            curY += DrawCpuUnitGrid(g, false, curY, rowH, true, bLabel, bCpu, bPeak, sepPen, cpuCol, showSpark, sc);
                        }
                        if (ShowCpuThreads && _status.CpuThreadLoads != null && _status.CpuThreadLoads.Length > 0)
                        {
                            curY += DrawCpuUnitGrid(g, false, curY, rowH, false, bLabel, bCpu, bPeak, sepPen, cpuCol, showSpark, sc);
                        }
                    }

                    Action drawHorizTrend = () =>
                    {
                        if (showCombined)
                        {
                            Rectangle combRect = new Rectangle((int)Math.Round(8 * sc), curY, Width - (int)Math.Round(14 * sc), scaledGraphH);
                            _combRect = combRect;
                            DrawCombinedOsdGraph(g, combRect, cpuCol, gpuCol, pwrCol, apuCol, sysCol, border);
                            curY += scaledGraphH + (int)Math.Round(6 * sc);
                        }
                        else
                        {
                            _combRect = Rectangle.Empty;
                        }
                    };

                    Action drawHorizFps = () =>
                    {
                        if (ShowFpsGraph)
                        {
                            if (DfGraphStyle && DfCornerInset)
                            {
                                int dfFpsH = GetDfFramerateHeight(sc, scaledGraphH) + (int)Math.Round(22 * sc);
                                Rectangle fpsRect = new Rectangle((int)Math.Round(8 * sc), curY, Width - (int)Math.Round(14 * sc), dfFpsH);
                                _dfFpsRect = fpsRect;
                                DrawDfFramerateGraph(g, fpsRect, sc);

                                int insetW = Math.Max((int)Math.Round(126 * sc), Math.Min((int)Math.Round(220 * sc), (int)(fpsRect.Width * 0.28)));
                                int availH = Math.Max((int)Math.Round(36 * sc), fpsRect.Height - (int)Math.Round(22 * sc));
                                int insetH = Math.Min(availH, Math.Max((int)Math.Round(46 * sc), (int)(fpsRect.Height * (fpsRect.Height < 100 * sc ? 0.58 : 0.50))));
                                Rectangle insetRect = new Rectangle(fpsRect.X + (int)Math.Round(6 * sc), fpsRect.Y + (int)Math.Round(16 * sc), insetW, insetH);
                                _dfFtRect = insetRect;
                                DrawDfFrametimeGraph(g, insetRect, sc, true);

                                curY += dfFpsH + (int)Math.Round(6 * sc);
                                _fpsRect = Rectangle.Empty;
                            }
                            else if (DfGraphStyle)
                            {
                                int dfFtH = GetDfFrametimeHeight(sc, scaledGraphH);
                                int dfFpsH = GetDfFramerateHeight(sc, scaledGraphH);
                                Rectangle ftRect = new Rectangle((int)Math.Round(8 * sc), curY, Width - (int)Math.Round(14 * sc), dfFtH);
                                _dfFtRect = ftRect;
                                DrawDfFrametimeGraph(g, ftRect, sc, false);
                                curY += dfFtH + (int)Math.Round(6 * sc);

                                Rectangle fpsRect = new Rectangle((int)Math.Round(8 * sc), curY, Width - (int)Math.Round(14 * sc), dfFpsH);
                                _dfFpsRect = fpsRect;
                                DrawDfFramerateGraph(g, fpsRect, sc);
                                curY += dfFpsH + (int)Math.Round(6 * sc);
                                _fpsRect = Rectangle.Empty;
                            }
                            else
                            {
                                Rectangle fpsRect = new Rectangle((int)Math.Round(8 * sc), curY, Width - (int)Math.Round(14 * sc), scaledGraphH);
                                _fpsRect = fpsRect;
                                _dfFtRect = Rectangle.Empty;
                                _dfFpsRect = Rectangle.Empty;
                                DrawFpsOsdGraph(g, fpsRect, border, sc);
                                curY += scaledGraphH + (int)Math.Round(6 * sc);
                            }
                        }
                        else
                        {
                            _fpsRect = Rectangle.Empty;
                            _dfFtRect = Rectangle.Empty;
                            _dfFpsRect = Rectangle.Empty;
                        }
                    };

                    if (DfGraphFirst)
                    {
                        drawHorizFps();
                        drawHorizTrend();
                    }
                    else
                    {
                        drawHorizTrend();
                        drawHorizFps();
                    }
                    DrawRunHistoryBlock(g, ref curY, sc, accentCol, oled ? Color.FromArgb(0xA6, 0xA6, 0xA6) : (xmas ? XmasBlack : CfxWhite), sepPen);
                }
                else
                {
                    bool graphsOnly = (GraphMode == 4);
                    int row = 0;
                    float vertY = 27f * sc;
                    if (!graphsOnly)
                    {
                    string gameTitle = ShowGameName ? FormatGameName(_status.RtssProcessName) : null;
                    string headerText = !string.IsNullOrEmpty(gameTitle)
                        ? "GAME: " + gameTitle
                        : (afterburner ? "AFTERBURNER OSD" : (radeon ? "RADEON TELEMETRY OSD" : "MINIFANCONTROL OSD"));
                    g.DrawString(headerText, _fontHdr, bLabel, 10f * sc, 6f * sc);
                    g.DrawLine(sepPen, (int)Math.Round(10 * sc), (int)Math.Round(24 * sc), Width - (int)Math.Round(10 * sc), (int)Math.Round(24 * sc));
                    if (ShowCpu)
                    {
                        DrawVertRowAtY(g, vertY, row++, rowH, "CPU", cpuVal, cpuPeak, bLabel, bCpu, bPeak, showSpark ? (Stats != null ? Stats.CpuHistory : null) : null, cpuCol, sc);
                        vertY += rowH;
                    }
                    if (ShowCpuCores && _status.CpuCoreLoads != null && _status.CpuCoreLoads.Length > 0)
                    {
                        vertY += DrawCpuUnitGrid(g, true, (int)Math.Round(vertY - 2f * sc), rowH, true, bLabel, bCpu, bPeak, sepPen, cpuCol, showSpark, sc);
                    }
                    if (ShowCpuThreads && _status.CpuThreadLoads != null && _status.CpuThreadLoads.Length > 0)
                    {
                        vertY += DrawCpuUnitGrid(g, true, (int)Math.Round(vertY - 2f * sc), rowH, false, bLabel, bCpu, bPeak, sepPen, cpuCol, showSpark, sc);
                    }
                    if (ShowGpu || ShowGpuLoad)
                    {
                        DrawVertRowAtY(g, vertY, row++, rowH, _status.GpuShortLabel, gpuVal, gpuPeak, bLabel, bGpu, bPeak, showSpark ? (Stats != null ? (vertShowGpuTemp ? Stats.GpuHistory : Stats.GpuLoadHistory) : null) : null, gpuCol, sc);
                        vertY += rowH;
                    }
                    if (ShowRam && _status.RamTotalGb > 0)
                    {
                        string ramVal = FormatRamOverlayValue();
                        DrawVertRowAtY(g, vertY, row++, rowH, "RAM", ramVal, ramPeak, bLabel, bRam, bPeak, showSpark ? (Stats != null ? (Stats.RamTempHistory.Count > 0 ? Stats.RamTempHistory : Stats.RamPowerHistory) : null) : null, xmas ? XmasBlack : Color.FromArgb(0x81, 0x8C, 0xF8), sc);
                        vertY += rowH;
                    }
                    if (ShowFabricClock && _status.FabricClockMhz > 0)
                    {
                        Color fclkCol = xmas ? XmasCharcoal : Color.FromArgb(0x10, 0xB9, 0x81);
                        using (Brush bFclk = new SolidBrush(fclkCol))
                        {
                            DrawVertRowAtY(g, vertY, row++, rowH, "FCLK", FormatFclkOverlayValue(), FormatFclkOverlayPeak(), bLabel, bFclk, bPeak, showSpark ? (Stats != null ? Stats.FabricClockHistory : null) : null, fclkCol, sc);
                        }
                        vertY += rowH;
                    }
                    if (ShowNvme && _status.NvmeTemp > 0)
                    {
                        DrawVertRowAtY(g, vertY, row++, rowH, "NVMe", FormatNvmeOverlayValue(true), nvmePeak, bLabel, bNvme, bPeak, showSpark ? (Stats != null ? Stats.NvmeHistory : null) : null, xmas ? XmasCharcoal : CfxTeal, sc);
                        vertY += rowH;
                    }
                    if (ShowPower)
                    {
                        DrawVertRowAtY(g, vertY, row++, rowH, "Power", pwrVal, pwrPeak, bLabel, bPwr, bPeak, showSpark ? (Stats != null ? Stats.PowerHistory : null) : null, pwrCol, sc);
                        vertY += rowH;
                    }
                    if (ShowVrmCurrent && (_status.VddTdcCurrentAmps > 0 || _status.VrmTemp > 0))
                    {
                        Color vrmCol = xmas ? XmasRedDeep : Color.FromArgb(0xF5, 0x9E, 0x0B);
                        using (Brush bVrm = new SolidBrush(vrmCol))
                        {
                            DrawVertRowAtY(g, vertY, row++, rowH, "VRM", FormatVrmOverlayValue(true), FormatVrmOverlayPeak(), bLabel, bVrm, bPeak, showSpark ? (Stats != null ? Stats.VrmHistory : null) : null, vrmCol, sc);
                        }
                        vertY += rowH;
                    }
                    if (ShowAmbient && _status.AmbientTemp > 0)
                    {
                        string ambPeak = FormatSingleTracker(Stats != null ? Stats.MinAmbientTemp : int.MaxValue, Stats != null ? Stats.MaxAmbientTemp : 0, Stats != null ? Stats.AvgAmbientTemp : 0.0, "°");
                        DrawVertRowAtY(g, vertY, row++, rowH, "Chassis", string.Format("{0}{1}", TelemetrySessionStats.ToDisplayTemp(_status.AmbientTemp, UseFahrenheit), TelemetrySessionStats.TempUnit(UseFahrenheit)), ambPeak, bLabel, bWhite, bPeak, showSpark ? (Stats != null ? Stats.AmbientHistory : null) : null, xmas ? Color.FromArgb(0x52, 0x52, 0x5B) : Color.FromArgb(0xE2, 0xE8, 0xF0), sc);
                        vertY += rowH;
                    }
                    if (ShowNpu && _status.NpuActivityPct >= 0)
                    {
                        Color npuCol = xmas ? XmasBlack : Color.FromArgb(0x38, 0xBD, 0xF8);
                        using (Brush bNpu = new SolidBrush(npuCol))
                        {
                            DrawVertRowAtY(g, vertY, row++, rowH, "NPU", FormatNpuOverlayValue(true), FormatNpuOverlayPeak(), bLabel, bNpu, bPeak, showSpark ? (Stats != null ? Stats.NpuHistory : null) : null, npuCol, sc);
                        }
                        vertY += rowH;
                    }
                    if (ShowFps)
                    {
                        bool hasFps = _status.RtssFps > 0;
                        string lbl = "FPS";
                        double ft = _status.RtssFrametimeMs > 0 ? _status.RtssFrametimeMs : (hasFps ? (1000.0 / _status.RtssFps) : 0.0);
                        string val;
                        if (hasFps)
                        {
                            val = (ShowFrametimeMs && ft > 0) ? string.Format("{0} ({1:0.0}ms)", _status.RtssFps, ft) : string.Format("{0} FPS", _status.RtssFps);
                            if (ShowLatency && _status.DisplayLatencyMs > 0)
                                val += string.Format(" • L:{0:0.0}ms", _status.DisplayLatencyMs);
                        }
                        else
                        {
                            val = "-- (Standby)";
                        }

                        int sessionAvg = ComputeDisplayAvgFps(_status.RtssFps);

                        string peak = hasFps
                            ? (ShowFpsAvg && sessionAvg > 0 ? string.Format("Avg: {0}", sessionAvg) : (ShowPeaks && Stats != null && Stats.MaxFps > 0 ? string.Format("▲{0}", Stats.MaxFps) : null))
                            : (_status.RtssRunning ? "RTSS Idle" : (ShowPeaks ? "Standby" : null));

                        Color fpsCol = xmas ? XmasBlack : Color.FromArgb(0x38, 0xBD, 0xF8);
                        using (Brush bFps = new SolidBrush(fpsCol))
                        {
                            DrawVertRowAtY(g, vertY, row++, rowH, lbl, val, peak, bLabel, bFps, bPeak, showSpark ? (Stats != null ? Stats.FpsHistory : null) : null, fpsCol, sc);
                        }
                        vertY += rowH;
                    }
                    if (ShowLows)
                    {
                        bool hasFps = _status.RtssFps > 0;
                        int low01 = _status.RtssP01LowFps > 0 ? _status.RtssP01LowFps : (Stats != null ? Stats.P01LowFps : 0);
                        if (hasFps && _status.RtssFps >= 10 && low01 <= 2)
                        {
                            if (Stats != null && Stats.P01LowFps > 2)
                                low01 = Stats.P01LowFps;
                            else
                                low01 = (int)Math.Max(1, Math.Round(_status.RtssFps * 0.78));
                        }
                        string lbl = "0.1% Low";
                        string val;
                        if (low01 > 0)
                        {
                            val = string.Format("{0} FPS", low01);
                        }
                        else
                        {
                            val = "-- (Standby)";
                        }
                        string peak = null;
                        Color lowCol = xmas ? XmasRedDeep : Color.FromArgb(0xFB, 0x71, 0x85);
                        using (Brush bLow = new SolidBrush(lowCol))
                        {
                            DrawVertRowAtY(g, vertY, row++, rowH, lbl, val, peak, bLabel, bLow, bPeak, showSpark ? (Stats != null ? Stats.P01LowHistory : null) : null, lowCol, sc);
                        }
                        vertY += rowH;
                    }
                    if (ShouldShowApuFanRow())
                    {
                        DrawVertRowAtY(g, vertY, row++, rowH, UseCpuFanLabel ? "CPU Fan" : "APU Fan", f1Val + " RPM", null, bLabel, bApu, bPeak, showSpark ? (Stats != null ? Stats.Fan1RpmHistory : null) : null, apuCol, sc);
                        vertY += rowH;
                    }
                    if (ShouldShowSysFanRow())
                    {
                        DrawVertRowAtY(g, vertY, row++, rowH, "Sys Fan", f2Val + " RPM", null, bLabel, bSys, bPeak, showSpark ? (Stats != null ? Stats.Fan2RpmHistory : null) : null, sysCol, sc);
                        vertY += rowH;
                    }
                    int exRows = CountVisibleExtraFanRows();
                    if (exRows > 0 && _status.ExtraFans != null)
                    {
                        for (int exi = 0; exi < exRows && exi < _status.ExtraFans.Length; exi++)
                        {
                            FanChannelReading ex = _status.ExtraFans[exi];
                            int fid = ex.FanId >= 3 ? ex.FanId : (3 + exi);
                            string exLbl = !string.IsNullOrEmpty(ex.Label) ? ex.Label : string.Format("Fan {0}", fid);
                            string exVal = !ex.HasTachometer
                                ? string.Format("{0}% PWM", ex.DutyPct)
                                : (ex.Rpm > 0 ? string.Format("{0} RPM", ex.Rpm) : "-- RPM");
                            Color exCol = ResolveExtraFanOsdColor(exi);
                            List<int> exSpark = null;
                            if (showSpark && Stats != null)
                                exSpark = ex.HasTachometer ? Stats.GetExtraFanRpmHistory(fid) : Stats.GetExtraFanDutyHistory(fid);
                            using (SolidBrush bEx = new SolidBrush(exCol))
                            {
                                DrawVertRowAtY(g, vertY, row++, rowH, exLbl, exVal, null, bLabel, bEx, bPeak, exSpark, exCol, sc);
                            }
                            vertY += rowH;
                        }
                    }
                    if (ShouldShowModeRow())
                    {
                        string modeLbl, modeVal;
                        FormatModeOverlayRow(true, out modeLbl, out modeVal);
                        DrawVertRowAtY(g, vertY, row++, rowH, modeLbl, modeVal, null, bLabel, bWhite, bPeak, null, CfxWhite, sc);
                        vertY += rowH;
                    }
                    if (ShowDriverVersion && !string.IsNullOrEmpty(_status.RadeonSoftwareVer))
                    {
                        DrawVertRowAtY(g, vertY, row++, rowH, "Driver", _status.RadeonSoftwareVer, null, bLabel, bWhite, bPeak, null, CfxWhite, sc);
                        vertY += rowH;
                    }
                    if (ShowRadeonSettings)
                    {
                        List<string> radTags = (_status.RadeonFeaturesAvailable && _status.GetActiveRadeonTags(ShowRadeonExtendedTags) != null)
                            ? new List<string>(_status.GetActiveRadeonTags(ShowRadeonExtendedTags))
                            : new List<string>();
                        if (!string.IsNullOrEmpty(ProcessorBadgeText) && !radTags.Contains(ProcessorBadgeText))
                        {
                            radTags.Insert(0, ProcessorBadgeText);
                        }
                        if (radTags.Count > 0)
                        {
                            DrawRadeonTagsRowAtY(g, (int)Math.Round(vertY - 3f * sc), rowH, radTags, sc);
                            row++;
                            vertY += rowH;
                        }
                    }
                    }

                    int curY = graphsOnly
                        ? (int)Math.Round(6 * sc)
                        : (int)Math.Round(vertY + (row > 0 || HasVisibleCpuSubGrid() ? (1f * sc) : (1f * sc)));

                    Action drawTrend = () =>
                    {
                        if (showCombined)
                        {
                            Rectangle combRect = new Rectangle((int)Math.Round(8 * sc), curY, Width - (int)Math.Round(16 * sc), scaledGraphH);
                            _combRect = combRect;
                            DrawCombinedOsdGraph(g, combRect, cpuCol, gpuCol, pwrCol, apuCol, sysCol, border);
                            curY += scaledGraphH + (int)Math.Round(6 * sc);
                        }
                        else
                        {
                            _combRect = Rectangle.Empty;
                        }
                    };

                    Action drawFps = () =>
                    {
                        if (ShowFpsGraph)
                        {
                            if (DfGraphStyle && DfCornerInset)
                            {
                                int dfFpsH = GetDfFramerateHeight(sc, scaledGraphH) + (int)Math.Round(22 * sc);
                                Rectangle fpsRect = new Rectangle((int)Math.Round(8 * sc), curY, Width - (int)Math.Round(16 * sc), dfFpsH);
                                _dfFpsRect = fpsRect;
                                DrawDfFramerateGraph(g, fpsRect, sc);

                                int insetW = Math.Max((int)Math.Round(110 * sc), Math.Min((int)Math.Round(175 * sc), (int)(fpsRect.Width * 0.38)));
                                int availH = Math.Max((int)Math.Round(36 * sc), fpsRect.Height - (int)Math.Round(22 * sc));
                                int insetH = Math.Min(availH, Math.Max((int)Math.Round(46 * sc), (int)(fpsRect.Height * (fpsRect.Height < 100 * sc ? 0.58 : 0.50))));
                                Rectangle insetRect = new Rectangle(fpsRect.X + (int)Math.Round(6 * sc), fpsRect.Y + (int)Math.Round(16 * sc), insetW, insetH);
                                _dfFtRect = insetRect;
                                DrawDfFrametimeGraph(g, insetRect, sc, true);

                                curY += dfFpsH + (int)Math.Round(6 * sc);
                                _fpsRect = Rectangle.Empty;
                            }
                            else if (DfGraphStyle)
                            {
                                int dfFtH = GetDfFrametimeHeight(sc, scaledGraphH);
                                int dfFpsH = GetDfFramerateHeight(sc, scaledGraphH);
                                Rectangle ftRect = new Rectangle((int)Math.Round(8 * sc), curY, Width - (int)Math.Round(16 * sc), dfFtH);
                                _dfFtRect = ftRect;
                                DrawDfFrametimeGraph(g, ftRect, sc, false);
                                curY += dfFtH + (int)Math.Round(6 * sc);

                                Rectangle fpsRect = new Rectangle((int)Math.Round(8 * sc), curY, Width - (int)Math.Round(16 * sc), dfFpsH);
                                _dfFpsRect = fpsRect;
                                DrawDfFramerateGraph(g, fpsRect, sc);
                                curY += dfFpsH + (int)Math.Round(6 * sc);
                                _fpsRect = Rectangle.Empty;
                            }
                            else
                            {
                                Rectangle fpsRect = new Rectangle((int)Math.Round(8 * sc), curY, Width - (int)Math.Round(16 * sc), scaledGraphH);
                                _fpsRect = fpsRect;
                                _dfFtRect = Rectangle.Empty;
                                _dfFpsRect = Rectangle.Empty;
                                DrawFpsOsdGraph(g, fpsRect, border, sc);
                                curY += scaledGraphH + (int)Math.Round(6 * sc);
                            }
                        }
                        else
                        {
                            _fpsRect = Rectangle.Empty;
                            _dfFtRect = Rectangle.Empty;
                            _dfFpsRect = Rectangle.Empty;
                        }
                    };

                    if (DfGraphFirst)
                    {
                        drawFps();
                        drawTrend();
                    }
                    else
                    {
                        drawTrend();
                        drawFps();
                    }
                    int runHistY = Math.Max(curY, Height - GetRunHistoryBlockHeight(sc) - (int)Math.Round(2 * sc));
                    DrawRunHistoryBlock(g, ref runHistY, sc, accentCol, oled ? Color.FromArgb(0xA6, 0xA6, 0xA6) : (xmas ? XmasBlack : CfxWhite), sepPen);
                }
            }

            if (!oled)
            {
                using (Pen borderPen = new Pen(border, 1f))
                {
                    g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
                }
            }
        }
        catch (Exception paintEx)
        {
            LogPaintErrorOnce("OnPaint", paintEx);
            try
            {
                e.Graphics.Clear(Color.FromArgb(200, 15, 23, 42));
                using (Pen p = new Pen(Color.FromArgb(239, 68, 68), 1f))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
                }
            }
            catch { }
        }
    }

        private void DrawRunHistoryBlock(Graphics g, ref int curY, float sc, Color accentCol, Color fgCol, Pen sepPen)
        {
            if (!ShowRunHistory || Stats == null) return;
            List<SessionRunEntry> runs = Stats.GetRunHistory(true);
            if (runs == null || runs.Count == 0) return;

            int padX = (int)Math.Round(8 * sc);
            int availW = Math.Max(40, Width - padX * 2);
            if (curY > 8 && sepPen != null)
                g.DrawLine(sepPen, padX, curY, Width - padX, curY);
            curY += (int)Math.Round(3 * sc);

            string hdr = string.Format("RUN HISTORY ({0})", runs.Count);
            TextRenderer.DrawText(g, hdr, _fontChart, new Rectangle(padX, curY, availW, (int)Math.Round(15 * sc)), accentCol,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            curY += (int)Math.Round(15 * sc);

            string u = TelemetrySessionStats.TempUnit(UseFahrenheit);
            int startIdx = Math.Max(0, runs.Count - 3);
            int rowH = (int)Math.Round(16 * sc);
            for (int i = startIdx; i < runs.Count; i++)
            {
                SessionRunEntry r = runs[i];
                string game = FormatGameName(r.ProcessName);
                if (string.IsNullOrEmpty(game)) game = r.ProcessName ?? "Run";
                if (game.Length > 14) game = game.Substring(0, 13) + "…";
                string line = string.Format(CultureInfo.InvariantCulture,
                    "#{0} {1} • {2:0} FPS (1% {3} / 0.1% {4}) • {5}{6} / {7}W",
                    i + 1, game, r.AvgFps, r.P1LowFps, r.P01LowFps,
                    TelemetrySessionStats.ToDisplayTemp(r.MaxCpuTemp, UseFahrenheit), u, r.MaxPowerWatts);
                TextRenderer.DrawText(g, line, _fontPeak, new Rectangle(padX, curY, availW, rowH), fgCol,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                curY += rowH;
            }
            curY += (int)Math.Round(3 * sc);
        }

        private void DrawHorizCell(Graphics g, float cellX, float colW, bool drawSep, string lbl, string val, string peak, Brush bLbl, Brush bVal, Brush bPeak, Pen sepPen, List<int> sparkSamples, Color sparkCol, float sc)
        {
            if (drawSep && sepPen != null)
            {
                g.DrawLine(sepPen, cellX - 3f * sc, 4f * sc, cellX - 3f * sc, (sparkSamples != null ? (54f * sc) : (38f * sc)));
            }

            // Line 1: Label on left, Peak on right
            g.DrawString(lbl, _fontLabel, bLbl, cellX, 4f * sc);
            float pkW = 0f;
            if (!string.IsNullOrEmpty(peak))
            {
                float rawPkW = g.MeasureString(peak, _fontPeak).Width;
                pkW = rawPkW + (3f * sc);
                float peakX = cellX + colW - rawPkW - (3f * sc);
                g.DrawString(peak, _fontPeak, bPeak, peakX, 4f * sc);
            }

            // Line 2: Value across the full cell width
            float availValW = Math.Max(10f, colW - (4f * sc));
            float valW = g.MeasureString(val, _fontVal).Width;

            string drawVal = val;
            Font drawFont = _fontVal;
            bool disposeFont = false;

            if (valW > availValW)
            {
                // 1. If string contains " @ ", try compact notation without "@" (e.g. "45°C 3.8G" or "74% 2800M")
                if (drawVal.Contains(" @ "))
                {
                    string cand1 = drawVal.Replace(" @ ", " ");
                    float cand1W = g.MeasureString(cand1, _fontVal).Width;
                    if (cand1W <= availValW)
                    {
                        drawVal = cand1;
                        valW = cand1W;
                    }
                    else
                    {
                        string cand2 = cand1.Replace("°C", "°");
                        float cand2W = g.MeasureString(cand2, _fontVal).Width;
                        if (cand2W <= availValW)
                        {
                            drawVal = cand2;
                            valW = cand2W;
                        }
                        else
                        {
                            drawVal = cand1;
                            valW = cand1W;
                        }
                    }
                }

                // 2. If still slightly too wide, dynamically scale the font down to fit with 100% fidelity
                if (valW > availValW && availValW > 16f * sc)
                {
                    float scaleRatio = availValW / valW;
                    if (scaleRatio >= 0.75f)
                    {
                        drawFont = new Font(_fontVal.FontFamily, _fontVal.Size * scaleRatio, _fontVal.Style, _fontVal.Unit);
                        disposeFont = true;
                        valW = g.MeasureString(drawVal, drawFont).Width;
                    }
                }
            }

            try
            {
                if (valW > availValW && availValW > 12f)
                {
                    RectangleF valRect = new RectangleF(cellX, 17f * sc, availValW, 16f * sc);
                    using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
                    {
                        g.DrawString(drawVal, drawFont, bVal, valRect, sf);
                    }
                }
                else
                {
                    g.DrawString(drawVal, drawFont, bVal, cellX, 17f * sc);
                }
            }
            finally
            {
                if (disposeFont && drawFont != null)
                {
                    drawFont.Dispose();
                }
            }

            // Line 3: Sparkline (if enabled)
            if (sparkSamples != null)
            {
                int sparkY = (int)Math.Round(35f * sc);
                int sparkH = (int)Math.Round(18f * sc);
                int sparkW = Math.Max((int)Math.Round(16 * sc), (int)colW - (int)Math.Round(6 * sc));
                Rectangle sparkRect = new Rectangle((int)cellX, sparkY, sparkW, sparkH);
                DrawInlineSparkline(g, sparkRect, sparkSamples, sparkCol, sc);
            }
        }

        private void DrawVertRow(Graphics g, int rowIndex, int rowH, string lbl, string val, string peak, Brush bLbl, Brush bVal, Brush bPeak, List<int> sparkSamples, Color sparkCol, float sc)
        {
            DrawVertRowAtY(g, (27f * sc) + rowIndex * rowH, rowIndex, rowH, lbl, val, peak, bLbl, bVal, bPeak, sparkSamples, sparkCol, sc);
        }

        internal static void ComputeVertRowColumnLayout(
            float overlayWidth,
            float rightMargin,
            float sc,
            bool showPeaks,
            int peakTrackerMode,
            bool hasPeakText,
            float measuredPeakWidth,
            out float peakLeft,
            out float valRight)
        {
            float basePeakColW = showPeaks ? ((peakTrackerMode == 2 ? 84f : 72f) * sc) : 0f;
            float neededPeakColW = hasPeakText ? (measuredPeakWidth + (4f * sc)) : 0f;
            float effectivePeakColW = Math.Max(basePeakColW, neededPeakColW);
            peakLeft = overlayWidth - rightMargin - effectivePeakColW;
            valRight = (effectivePeakColW > 0f) ? (peakLeft - (4f * sc)) : (overlayWidth - rightMargin);
        }

        private void DrawVertRowAtY(Graphics g, float y, int rowIndex, int rowH, string lbl, string val, string peak, Brush bLbl, Brush bVal, Brush bPeak, List<int> sparkSamples, Color sparkCol, float sc)
        {

            // Ultra-subtle alternating row tint to make scanning short rows (Power, Chassis, NPU) effortless
            if ((rowIndex & 1) == 1)
            {
                int stripeLeft = (int)Math.Round(6 * sc);
                int stripeW = Math.Max(1, Width - stripeLeft - (int)Math.Round(5 * sc));
                int stripeY = (int)Math.Round(y - 2f * sc);
                int stripeH = Math.Max(1, rowH);
                Color stripeCol = IsXmasTheme ? Color.FromArgb(8, 0, 0, 0) : Color.FromArgb(11, 255, 255, 255);
                using (SolidBrush stripeBr = new SolidBrush(stripeCol))
                {
                    g.FillRectangle(stripeBr, stripeLeft, stripeY, stripeW, stripeH);
                }
            }

            float rightMargin = 14f * sc;
            float lblW = g.MeasureString(lbl, _fontLabel).Width;
            float minValX = (10f * sc) + lblW + (6f * sc);

            bool hasPeakText = !string.IsNullOrEmpty(peak);
            float measuredPeakW = hasPeakText ? g.MeasureString(peak, _fontPeak).Width : 0f;
            float peakLeft, valRight;
            ComputeVertRowColumnLayout(Width, rightMargin, sc, ShowPeaks, PeakTrackerMode, hasPeakText, measuredPeakW, out peakLeft, out valRight);

            float valW = g.MeasureString(val, _fontVal).Width;
            float targetValRight = valRight;

            // If this row has no peak and its text is wide, allow it to use the empty peak margin
            if (string.IsNullOrEmpty(peak) && valW > (valRight - minValX))
            {
                targetValRight = Width - rightMargin;
            }

            float valX = targetValRight - valW;
            if (valX < minValX)
                valX = minValX;

            if (sparkSamples != null)
            {
                int sparkLeft = (int)Math.Round((10f * sc) + lblW + (8f * sc));
                int sparkW = Math.Max(0, (int)valX - sparkLeft - (int)Math.Round(6 * sc));

                if (SparklinesAsBackground)
                {
                    int bgLeft = sparkLeft;
                    int bgRight = Width - (int)Math.Round(rightMargin);
                    int bgW = Math.Max(0, bgRight - bgLeft);
                    if (bgW >= (int)Math.Round(16 * sc))
                    {
                        Rectangle bgRect = new Rectangle(bgLeft, (int)y, bgW, Math.Max(4, rowH - 4));
                        DrawBackgroundSparkline(g, bgRect, sparkSamples, sparkCol, sc);
                    }
                }
                else if (sparkW >= (int)Math.Round(18 * sc))
                {
                    Rectangle sparkRect = new Rectangle(sparkLeft, (int)y + 1, sparkW, (int)Math.Round(18f * sc));
                    DrawInlineSparkline(g, sparkRect, sparkSamples, sparkCol, sc);
                }
            }

            g.DrawString(lbl, _fontLabel, bLbl, 10f * sc, y);
            if (!string.IsNullOrEmpty(peak))
            {
                g.DrawString(peak, _fontPeak, bPeak, peakLeft + (2f * sc), y + 1f);
            }

            float availW = targetValRight - valX;
            string drawVal = val;
            Font drawFont = _fontVal;
            bool disposeFont = false;

            if (valW > availW)
            {
                if (drawVal.Contains(" @ "))
                {
                    string cand1 = drawVal.Replace(" @ ", " ");
                    float cand1W = g.MeasureString(cand1, _fontVal).Width;
                    if (cand1W <= availW)
                    {
                        drawVal = cand1;
                        valW = cand1W;
                    }
                    else
                    {
                        string cand2 = cand1.Replace("°C", "°");
                        float cand2W = g.MeasureString(cand2, _fontVal).Width;
                        if (cand2W <= availW)
                        {
                            drawVal = cand2;
                            valW = cand2W;
                        }
                        else
                        {
                            drawVal = cand1;
                            valW = cand1W;
                        }
                    }
                }

                if (valW > availW && availW > 16f * sc)
                {
                    float scaleRatio = availW / valW;
                    if (scaleRatio >= 0.75f)
                    {
                        drawFont = new Font(_fontVal.FontFamily, _fontVal.Size * scaleRatio, _fontVal.Style, _fontVal.Unit);
                        disposeFont = true;
                        valW = g.MeasureString(drawVal, drawFont).Width;
                    }
                }
            }

            try
            {
                if (valW > availW && availW > 12f)
                {
                    RectangleF valRect = new RectangleF(valX, y - 1f, availW, rowH);
                    using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
                    {
                        g.DrawString(drawVal, drawFont, bVal, valRect, sf);
                    }
                }
                else
                {
                    g.DrawString(drawVal, drawFont, bVal, valX, y - 1f);
                }
            }
            finally
            {
                if (disposeFont && drawFont != null)
                {
                    drawFont.Dispose();
                }
            }
        }

        private static void DrawRoundedRectangle(Graphics g, Pen pen, Brush fill, Rectangle rect, int radius)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            int r = Math.Max(1, Math.Min(radius, Math.Min(rect.Width / 2, rect.Height / 2)));
            int d = r * 2;

            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddArc(rect.X, rect.Y, d, d, 180, 90);
                path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
                path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
                path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
                path.CloseFigure();

                if (fill != null) g.FillPath(fill, path);
                if (pen != null) g.DrawPath(pen, path);
            }
        }

        private void DrawRadeonTagsRow(Graphics g, int rowIdx, int rowH, List<string> tags, float sc)
        {
            DrawRadeonTagsRowAtY(g, (int)Math.Round(24 * sc) + rowIdx * rowH, rowH, tags, sc);
        }

        private void DrawRadeonTagsRowAtY(Graphics g, int y, int rowH, List<string> tags, float sc)
        {
            if (tags == null || tags.Count == 0) return;

            int curX = (int)Math.Round(10 * sc);
            int pillH = (int)Math.Round(16 * sc);
            int padH = (int)Math.Round(7 * sc);

            bool xmas = IsXmasTheme;
            bool radeon = !xmas && MatchAppTheme && IsRadeonTheme;
            Color pillBg = xmas ? XmasRed : (IsAfterburnerTheme ? Color.FromArgb(205, 8, 44, 28) : (radeon ? Color.FromArgb(205, 56, 16, 26) : Color.FromArgb(205, 44, 18, 24)));
            Color pillBorder = xmas ? XmasBlack : (IsAfterburnerTheme ? Color.FromArgb(245, 0, 230, 118) : (radeon ? Color.FromArgb(245, 235, 52, 72) : Color.FromArgb(235, 224, 62, 74)));
            Color pillText = xmas ? Color.White : Color.FromArgb(255, 255, 244, 246);

            foreach (string tag in tags)
            {
                bool isRyzen = tag.StartsWith("Ryzen", StringComparison.OrdinalIgnoreCase);
                Color curBg = isRyzen ? (xmas ? XmasBlack : Color.FromArgb(215, 64, 24, 10)) : pillBg;
                Color curBorder = isRyzen ? (xmas ? XmasRed : Color.FromArgb(248, 242, 118, 42)) : pillBorder;

                Size sz = TextRenderer.MeasureText(g, tag, _fontTrace, new Size(200, 20), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                int pillW = sz.Width + padH * 2;
                Rectangle pillRect = new Rectangle(curX, y + (rowH - pillH) / 2, pillW, pillH);

                using (SolidBrush b = new SolidBrush(curBg))
                using (Pen p = new Pen(curBorder, 1f))
                {
                    DrawRoundedRectangle(g, p, b, pillRect, (int)Math.Round(3 * sc));
                }
                TextRenderer.DrawText(g, tag, _fontTrace, pillRect, pillText, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                curX += pillW + (int)Math.Round(5 * sc);
            }
        }

        /// <summary>
        /// Renders a compact multi-column per-core or per-thread grid with the exact visual language
        /// of the main CPU row: accent label, inline/background sparkline, temp/load/clock value,
        /// and Peak/Low/Min-Max/Avg tracker. Returns the total vertical pixels consumed.
        /// </summary>
        private int DrawCpuUnitGrid(
            Graphics g, bool vertical, int startY, int baseRowH, bool isCores,
            Brush bLbl, Brush bVal, Brush bPeak, Pen sepPen, Color cpuCol, bool showSpark, float sc)
        {
            int[] loads = isCores ? _status.CpuCoreLoads : _status.CpuThreadLoads;
            int[] clocks = isCores ? _status.CpuCoreClocksMhz : _status.CpuThreadClocksMhz;
            int[] temps = isCores ? _status.CpuCoreTemps : null;
            bool[] isPerfArr = isCores ? _status.CpuCoreIsPerformance : _status.CpuThreadIsPerformance;
            if (loads == null || loads.Length == 0) return 0;

            int count = loads.Length;
            int cols, rows;
            GetCpuGridLayout(vertical, count, out cols, out rows);
            if (cols <= 0 || rows <= 0) return 0;

            bool isHybrid = _status.CpuIsHybrid && isPerfArr != null && isPerfArr.Length == count;
            int perfCount = 0;
            int effCount = 0;
            if (isHybrid)
            {
                for (int i = 0; i < count; i++)
                {
                    if (isPerfArr[i]) perfCount++;
                    else effCount++;
                }
                if (perfCount == 0 || effCount == 0) isHybrid = false;
            }
            string perfArch = !string.IsNullOrEmpty(_status.CpuPerfCoreLabel) ? _status.CpuPerfCoreLabel : "P";
            string effArch = !string.IsNullOrEmpty(_status.CpuEffCoreLabel) ? _status.CpuEffCoreLabel : "E";

            int gridRowH = Math.Max(14, (int)Math.Round(baseRowH * 0.84f));
            int hdrH = (int)Math.Round(13 * sc);
            int padLeft = (int)Math.Round(8 * sc);
            int padRight = (int)Math.Round(8 * sc);
            int availW = Math.Max(40, Width - padLeft - padRight);
            float colW = (float)availW / cols;

            bool xmas = IsXmasTheme;
            bool radeon = !xmas && IsRadeonTheme;
            bool afterburner = !xmas && IsAfterburnerTheme;
            Color perfPipCol = xmas ? XmasRed : (afterburner ? AbGreen : (radeon ? CfxRuby : CfxAmber));
            Color effLblCol = xmas ? XmasCharcoal : (afterburner ? AbCyan : (radeon ? CfxCyan : CfxTeal));
            Color effValCol = xmas ? Color.FromArgb(0x52, 0x52, 0x5B) : (afterburner ? Color.FromArgb(0x80, 0xF0, 0xFF) : (radeon ? Color.FromArgb(0x7D, 0xD3, 0xFC) : Color.FromArgb(0x5E, 0xEA, 0xD4)));

            // Subtle top divider + compact section label with color-coded hybrid legend
            if (sepPen != null)
            {
                g.DrawLine(sepPen, padLeft, startY, Width - padRight, startY);
            }
            string hdrText = isCores
                ? string.Format("CPU CORES ({0})", count)
                : string.Format("CPU THREADS ({0})", count);
            float hdrX = padLeft + 2f * sc;
            float hdrY = startY + 1f * sc;
            g.DrawString(hdrText, _fontChart, bLbl, hdrX, hdrY);

            int gridTop = startY + hdrH;
            Font cellLblFont = _fontGridLabel ?? _fontLabel;
            Font cellValFont = _fontGridVal ?? _fontVal;
            Color stripeCol = xmas ? Color.FromArgb(8, 0, 0, 0) : Color.FromArgb(12, 255, 255, 255);
            Color divCol = xmas ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(42, 255, 255, 255);
            Color tierDivCol = Color.FromArgb(xmas ? 90 : 100, effLblCol);

            using (SolidBrush stripeBr = new SolidBrush(stripeCol))
            using (SolidBrush perfPipBr = new SolidBrush(perfPipCol))
            using (SolidBrush effLblBr = new SolidBrush(effLblCol))
            using (SolidBrush effValBr = new SolidBrush(effValCol))
            using (Pen divPen = new Pen(divCol, 1f))
            using (Pen tierDivPen = new Pen(tierDivCol, 1f))
            {
                if (isHybrid)
                {
                    float legX = hdrX + g.MeasureString(hdrText, _fontChart).Width + 4f * sc;
                    string perfLeg = string.Format("▪ {0}×{1}", perfCount, perfArch);
                    string effLeg = string.Format("▪ {0}×{1}", effCount, effArch);
                    g.DrawString(perfLeg, _fontChart, perfPipBr, legX, hdrY);
                    legX += g.MeasureString(perfLeg, _fontChart).Width + 5f * sc;
                    if (legX < Width - padRight - 24f * sc)
                    {
                        g.DrawString(effLeg, _fontChart, effLblBr, legX, hdrY);
                    }
                }

                for (int r = 0; r < rows; r++)
                {
                    int cellY = gridTop + r * gridRowH;
                    if ((r & 1) == 1)
                    {
                        g.FillRectangle(stripeBr, padLeft, cellY, availW, gridRowH);
                    }

                    // Draw a subtle horizontal tier divider where Performance rows transition into Dense/Efficiency rows
                    if (isHybrid && r > 0)
                    {
                        int prevRowLastIdx = Math.Min(count - 1, r * cols - 1);
                        int curRowFirstIdx = r * cols;
                        if (curRowFirstIdx < count && isPerfArr[prevRowLastIdx] && !isPerfArr[curRowFirstIdx])
                        {
                            g.DrawLine(tierDivPen, padLeft, cellY, Width - padRight, cellY);
                        }
                    }

                    for (int c = 0; c < cols; c++)
                    {
                        int idx = r * cols + c;
                        if (idx >= count) break;

                        float cellX = padLeft + c * colW;
                        if (c > 0)
                        {
                            g.DrawLine(divPen, cellX, cellY + 1, cellX, cellY + gridRowH - 1);
                        }

                        bool cellPerf = !isHybrid || isPerfArr[idx];
                        Brush cellLblBrush = cellPerf ? bLbl : effLblBr;
                        Brush cellValBrush = cellPerf ? bVal : effValBr;
                        Color cellSparkCol = cellPerf ? cpuCol : effLblCol;

                        if (isHybrid)
                        {
                            int pipW = Math.Max(2, (int)Math.Round(2 * sc));
                            g.FillRectangle(cellPerf ? perfPipBr : effLblBr, (int)Math.Round(cellX + 1f * sc), cellY + 2, pipW, Math.Max(3, gridRowH - 4));
                        }

                        string lbl = FormatCpuUnitLabel(isCores, idx, isHybrid, cellPerf, effArch);
                        int tempC = (temps != null && idx < temps.Length) ? temps[idx] : 0;
                        int loadPct = loads[idx];
                        int clkMhz = (clocks != null && idx < clocks.Length) ? clocks[idx] : 0;
                        string val = FormatCpuUnitValue(tempC, loadPct, clkMhz);
                        string peak = isCores ? FormatCoreOverlayPeak(idx) : FormatThreadOverlayPeak(idx);

                        List<int> spark = null;
                        if (showSpark && Stats != null)
                        {
                            spark = isCores ? Stats.GetCoreLoadHistory(idx) : Stats.GetThreadLoadHistory(idx);
                        }

                        float innerLeft = cellX + (isHybrid ? (5f * sc) : (3f * sc));
                        float innerRight = cellX + colW - (5f * sc);
                        float lblW = g.MeasureString(lbl, cellLblFont).Width;
                        float peakW = (!string.IsNullOrEmpty(peak) && ShowPeaks) ? (g.MeasureString(peak, _fontPeak).Width + 3f * sc) : 0f;

                        // Sparkline underlay or inline bar
                        if (spark != null && spark.Count >= 2)
                        {
                            int spLeft = (int)Math.Round(innerLeft + lblW + 2f * sc);
                            int spW = (int)Math.Round(innerRight - spLeft);
                            if (spW >= (int)Math.Round(12 * sc))
                            {
                                Rectangle spRect = new Rectangle(spLeft, cellY + 1, spW, Math.Max(4, gridRowH - 2));
                                if (SparklinesAsBackground)
                                    DrawBackgroundSparkline(g, spRect, spark, cellSparkCol, sc);
                                else
                                {
                                    float valEstW = g.MeasureString(val, cellValFont).Width;
                                    int inlineW = Math.Max(0, (int)Math.Round(innerRight - peakW - valEstW - spLeft - 3f * sc));
                                    if (inlineW >= (int)Math.Round(12 * sc))
                                        DrawInlineSparkline(g, new Rectangle(spLeft, cellY + 2, inlineW, Math.Max(4, gridRowH - 4)), spark, cellSparkCol, sc);
                                }
                            }
                        }

                        float textY = cellY + Math.Max(0f, (gridRowH - cellLblFont.GetHeight(g)) * 0.5f);
                        g.DrawString(lbl, cellLblFont, cellLblBrush, innerLeft, textY);

                        float peakX = innerRight - peakW;
                        if (peakW > 0f && !string.IsNullOrEmpty(peak))
                        {
                            float pkY = cellY + Math.Max(0f, (gridRowH - _fontPeak.GetHeight(g)) * 0.5f);
                            g.DrawString(peak, _fontPeak, bPeak, peakX, pkY);
                        }

                        float valZoneLeft = innerLeft + lblW + (2f * sc);
                        float valZoneRight = (peakW > 0f) ? (peakX - (2f * sc)) : innerRight;
                        float availValW = Math.Max(8f, valZoneRight - valZoneLeft);

                        Font drawFont = cellValFont;
                        bool disposeFont = false;
                        float valW = g.MeasureString(val, drawFont).Width;
                        if (valW > availValW && availValW > 12f)
                        {
                            float ratio = Math.Max(0.70f, availValW / valW);
                            drawFont = new Font(cellValFont.FontFamily, Math.Max(7.0f, cellValFont.Size * ratio), cellValFont.Style, cellValFont.Unit);
                            disposeFont = true;
                            valW = g.MeasureString(val, drawFont).Width;
                        }
                        try
                        {
                            float valY = cellY + Math.Max(0f, (gridRowH - drawFont.GetHeight(g)) * 0.5f);
                            float drawX = Math.Max(valZoneLeft, valZoneRight - valW);
                            if (valW > availValW)
                            {
                                using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
                                {
                                    g.DrawString(val, drawFont, cellValBrush, new RectangleF(valZoneLeft, valY, availValW, gridRowH), sf);
                                }
                            }
                            else
                            {
                                g.DrawString(val, drawFont, cellValBrush, drawX, valY);
                            }
                        }
                        finally
                        {
                            if (disposeFont && drawFont != null) drawFont.Dispose();
                        }
                    }
                }
            }

            return hdrH + rows * gridRowH + (int)Math.Round(4 * sc);
        }

        private void DrawHorizontalRadeonTagsCell(Graphics g, float cellX, float colW, bool drawSep, List<string> tags, Brush bLabel, Pen sepPen, float sc)
        {
            if (tags == null || tags.Count == 0) return;
            if (drawSep && sepPen != null)
            {
                g.DrawLine(sepPen, cellX - 3f * sc, 4f * sc, cellX - 3f * sc, (GraphMode == 1 || GraphMode == 3) ? (54f * sc) : (38f * sc));
            }

            int padH = (int)Math.Round(5 * sc);
            int pillH = (int)Math.Round(14 * sc);
            float curX = cellX;
            float curY = 17f * sc;

            g.DrawString("RADEON", _fontHdr, bLabel, cellX, 4f * sc);

            bool xmas = IsXmasTheme;
            bool radeon = !xmas && MatchAppTheme && IsRadeonTheme;
            Color pillBg = xmas ? XmasRed : (IsAfterburnerTheme ? Color.FromArgb(205, 8, 44, 28) : (radeon ? Color.FromArgb(205, 56, 16, 26) : Color.FromArgb(205, 44, 18, 24)));
            Color pillBorder = xmas ? XmasBlack : (IsAfterburnerTheme ? Color.FromArgb(245, 0, 230, 118) : (radeon ? Color.FromArgb(245, 235, 52, 72) : Color.FromArgb(235, 224, 62, 74)));
            Color pillText = xmas ? Color.White : Color.FromArgb(255, 255, 244, 246);

            for (int i = 0; i < tags.Count; i++)
            {
                string tag = tags[i];
                bool isRyzen = tag.StartsWith("Ryzen", StringComparison.OrdinalIgnoreCase);
                Color curBg = isRyzen ? (xmas ? XmasBlack : Color.FromArgb(215, 64, 24, 10)) : pillBg;
                Color curBorder = isRyzen ? (xmas ? XmasRed : Color.FromArgb(248, 242, 118, 42)) : pillBorder;

                Size sz = TextRenderer.MeasureText(g, tag, _fontTrace, new Size(200, 20), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                int pillW = sz.Width + padH * 2;
                bool canWrap = (GraphMode == 1 || GraphMode == 3);
                if (curX + pillW > cellX + colW - (2f * sc) && i > 0 && canWrap)
                {
                    curX = cellX;
                    curY += pillH + (2f * sc);
                }
                if (curX + pillW <= cellX + colW + (4f * sc))
                {
                    Rectangle pillRect = new Rectangle((int)curX, (int)curY, pillW, pillH);
                    using (SolidBrush b = new SolidBrush(curBg))
                    using (Pen p = new Pen(curBorder, 1f))
                    {
                        DrawRoundedRectangle(g, p, b, pillRect, (int)Math.Round(2.5f * sc));
                    }
                    TextRenderer.DrawText(g, tag, _fontTrace, pillRect, pillText, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                    curX += pillW + (3f * sc);
                }
            }
        }
    }
}
