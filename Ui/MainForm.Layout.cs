using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MiniFanControl
{
    public partial class MainForm
    {
        private Panel CreateSectionCard(string title, int top, int height)
        {
            Label header = new Label
            {
                Text = title,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                AutoSize = true,
                UseMnemonic = false,
                Location = new Point(14, top)
            };
            Controls.Add(header);
            _sectionHeaders.Add(header);

            Panel card = new DoubleBufferedPanel
            {
                Location = new Point(14, top + 20),
                Size = new Size(1072, height)
            };
            card.Paint += (s, e) =>
            {
                if (SystemInformation.HighContrast) return;
                ThemePalette pal = CurrentPalette;
                bool isXmas = pal.IsXmas;
                Color bdr = pal.Border;
                Win11VisualStyle.DrawRoundedCardBorder(e.Graphics, card.ClientRectangle, bdr, 8, 1f);
                if (isXmas && card.ClientSize.Width > 120)
                {
                    // Crisp festive crimson top hairline accent inside white Xmas cards
                    using (Pen festPen = new Pen(Color.FromArgb(145, XmasRed), 2f))
                    {
                        e.Graphics.DrawLine(festPen, 10, 1, card.ClientSize.Width - 11, 1);
                    }
                }
            };
            Controls.Add(card);
            _sectionCards.Add(card);
            return card;
        }

        private Label AddStaticLabel(Control parent, string text, int x, int y, int w, int h)
        {
            Label lbl = new Label
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h)
            };
            parent.Controls.Add(lbl);
            _staticLabels.Add(lbl);
            return lbl;
        }

        private static readonly Font ToolTipBodyFont = new Font("Segoe UI", 8.5f, FontStyle.Regular);

        private int GetTooltipChartKind(Control c)
        {
            TelemetryTileControl tile = c as TelemetryTileControl;
            return tile != null ? tile.MetricKind : 0;
        }

        private string _activePopupTooltipText = null;

        private string ResolveTooltipText(Control c)
        {
            if (c == null) return "";
            TelemetryTileControl tile = c as TelemetryTileControl;
            if (tile != null)
            {
                if (_lastStatus.CpuTemp > 0)
                {
                    switch (tile.MetricKind)
                    {
                        case 1: return _lastStatus.FormatCpuTooltip(_sessionStats);
                        case 2: return _lastStatus.FormatIgpuTooltip(_sessionStats);
                        case 3: return _lastStatus.FormatPowerTooltip(_sessionStats);
                        case 4: return _lastStatus.FormatApuFanTooltip(_sessionStats, FanCurveProfile.ApuMaxRpm, _hw != null ? _hw.Profile : null);
                        case 5: return _lastStatus.FormatSysFanTooltip(_sessionStats, FanCurveProfile.SysMaxRpm, _hasDualFans, _hw != null ? _hw.Profile : null, FormatFanThermalTargetSummary(2, _lastStatus), IsDesktopThermalPlatform(_lastStatus));
                    }
                }
                if (tile.MetricKind == 6 && _lastStatus.NvmeTemp > 0)
                    return _lastStatus.FormatNvmeTooltip(_sessionStats);
                if (tile.MetricKind == 7 && _lastStatus.RamTotalGb > 0)
                    return _lastStatus.FormatRamTooltip(_sessionStats);
                if (tile.MetricKind == 9 && _lastStatus.AmbientTemp > 0)
                {
                    string tUnit = TelemetrySessionStats.TempUnit(_useFahrenheit);
                    string ambMinMax = (_sessionStats != null && _sessionStats.MaxAmbientTemp > 0)
                        ? string.Format("\r\nSession Min/Max: {0}{3} / {1}{3} (Avg {2:0.0}{3})",
                            TelemetrySessionStats.ToDisplayTemp(_sessionStats.MinAmbientTemp < int.MaxValue ? _sessionStats.MinAmbientTemp : _lastStatus.AmbientTemp, _useFahrenheit),
                            TelemetrySessionStats.ToDisplayTemp(_sessionStats.MaxAmbientTemp, _useFahrenheit),
                            TelemetrySessionStats.ToDisplayTemp(_sessionStats.AvgAmbientTemp, _useFahrenheit),
                            tUnit)
                        : "";
                    string boardSrc = (_hw != null && _hw.IsActiveSuperIoNuvoton) ? "Motherboard Thermistor" : "IT8613 Sensor 4";
                    StringBuilder csb = new StringBuilder();
                    csb.AppendFormat("Chassis Ambient Temperature ({0}): {1}{2}{3}",
                        boardSrc, TelemetrySessionStats.ToDisplayTemp(_lastStatus.AmbientTemp, _useFahrenheit), tUnit, ambMinMax);
                    if (_lastStatus.PchTemp > 0)
                    {
                        string pchPeak = (_sessionStats != null && _sessionStats.MaxPchTemp > 0)
                            ? string.Format(" (Min {0}{2} / Avg {1:0.0}{2} / Max {3}{2})",
                                TelemetrySessionStats.ToDisplayTemp(_sessionStats.MinPchTemp < int.MaxValue ? _sessionStats.MinPchTemp : _lastStatus.PchTemp, _useFahrenheit),
                                TelemetrySessionStats.ToDisplayTemp(_sessionStats.AvgPchTemp, _useFahrenheit),
                                tUnit,
                                TelemetrySessionStats.ToDisplayTemp(_sessionStats.MaxPchTemp, _useFahrenheit))
                            : "";
                        csb.AppendFormat("\r\nChipset / PCH Temperature: {0}{1}{2}",
                            TelemetrySessionStats.ToDisplayTemp(_lastStatus.PchTemp, _useFahrenheit), tUnit, pchPeak);
                    }
                    if (_lastStatus.VrmTemp > 0)
                    {
                        csb.AppendFormat("\r\nVRM MOS Temperature: {0}{1}{2}",
                            TelemetrySessionStats.ToDisplayTemp(_lastStatus.VrmTemp, _useFahrenheit), tUnit,
                            _lastStatus.IsVrmEstimated ? " [Est]" : "");
                    }
                    csb.Append("\r\nLeft-click to toggle Live Trend • Right-click to reset peaks.");
                    return csb.ToString();
                }
                if (tile.MetricKind >= 10 && tile.MetricKind <= 13 && _lastStatus.ExtraFans != null)
                {
                    int exIdx = tile.MetricKind - 10;
                    if (exIdx >= 0 && exIdx < _lastStatus.ExtraFans.Length)
                    {
                        FanChannelReading exR = _lastStatus.ExtraFans[exIdx];
                        int exFid = exR.FanId >= 3 ? exR.FanId : (3 + exIdx);
                        return _lastStatus.FormatExtraFanTooltip(exR, _hw != null ? _hw.Profile : null, FormatFanThermalTargetSummary(exFid, _lastStatus), IsDesktopThermalPlatform(_lastStatus)) +
                            "\r\nLeft-click to spotlight on Live Trend • Click again to open its Tuning Tab.";
                    }
                }
                if (tile.MetricKind == 15)
                {
                    StringBuilder fsb = new StringBuilder();
                    if (_lastStatus.RtssFps > 0)
                    {
                        double ftMs = _lastStatus.RtssFrametimeMs > 0 ? _lastStatus.RtssFrametimeMs : (1000.0 / _lastStatus.RtssFps);
                        fsb.AppendFormat("Live Frame Rate: {0} FPS ({1:0.0} ms frametime)", _lastStatus.RtssFps, ftMs);
                        if (_sessionStats != null && _sessionStats.MaxFps > 0)
                        {
                            int minF = _sessionStats.MinFps < int.MaxValue ? _sessionStats.MinFps : _lastStatus.RtssFps;
                            fsb.AppendFormat("\r\nSession Min / Avg / Max: {0} / {1:0.0} / {2} FPS", minF, _sessionStats.AvgFps, _sessionStats.MaxFps);
                        }
                        int p1 = _lastStatus.RtssP1LowFps > 0 ? _lastStatus.RtssP1LowFps : (_sessionStats != null ? _sessionStats.P1LowFps : 0);
                        int p01 = _lastStatus.RtssP01LowFps > 0 ? _lastStatus.RtssP01LowFps : (_sessionStats != null ? _sessionStats.P01LowFps : 0);
                        if (p1 > 0 || p01 > 0)
                        {
                            fsb.Append("\r\nPercentile Lows:");
                            if (p1 > 0) fsb.AppendFormat(" 1% Low {0} FPS", p1);
                            if (p01 > 0) fsb.AppendFormat("{0} 0.1% Low {1} FPS", p1 > 0 ? " •" : "", p01);
                        }
                        if (_lastStatus.DisplayLatencyMs > 0.0 || _lastStatus.RenderLatencyMs > 0.0)
                        {
                            fsb.Append("\r\nLatency:");
                            if (_lastStatus.DisplayLatencyMs > 0.0) fsb.AppendFormat(" Display {0:0.0} ms", _lastStatus.DisplayLatencyMs);
                            if (_lastStatus.RenderLatencyMs > 0.0) fsb.AppendFormat("{0} Render {1:0.0} ms", _lastStatus.DisplayLatencyMs > 0.0 ? " •" : "", _lastStatus.RenderLatencyMs);
                        }
                        if (!string.IsNullOrEmpty(_lastStatus.RtssProcessName))
                            fsb.AppendFormat("\r\nActive Process: {0}", _lastStatus.RtssProcessName);
                        if (!string.IsNullOrEmpty(_lastStatus.PresentFlipMode))
                            fsb.AppendFormat(" ({0})", _lastStatus.PresentFlipMode);
                        if (!string.IsNullOrEmpty(_lastStatus.FrameGenSummary))
                            fsb.AppendFormat("\r\nFrame Generation: {0}", _lastStatus.FrameGenSummary);
                    }
                    else
                    {
                        fsb.Append("Live Frame Rate: Standby (No active 3D game detected)");
                        if (_sessionStats != null && _sessionStats.MaxFps > 0)
                        {
                            int minF = _sessionStats.MinFps < int.MaxValue ? _sessionStats.MinFps : 0;
                            fsb.AppendFormat("\r\nLast Session Min / Avg / Max: {0} / {1:0.0} / {2} FPS", minF, _sessionStats.AvgFps, _sessionStats.MaxFps);
                        }
                    }
                    string srcName = (_lastStatus.RtssRunning && _lastStatus.EtwLatencyActive)
                        ? "RTSS + Native Windows ETW PresentMon"
                        : (_lastStatus.RtssRunning
                            ? "RivaTuner Statistics Server (RTSS)"
                            : (_lastStatus.EtwLatencyActive ? "Native Windows ETW PresentMon" : "Auto (RTSS / Native ETW)"));
                    fsb.AppendFormat("\r\nCapture Source: {0}", srcName);
                    fsb.Append("\r\nLeft-click to toggle Live Perf / Live Trend • Right-click to reset peaks.");
                    return fsb.ToString();
                }
            }

            return _uiToolTip != null ? _uiToolTip.GetToolTip(c) : "";
        }

        private void OnToolTipPopup(object sender, PopupEventArgs e)
        {
            string text = ResolveTooltipText(e.AssociatedControl);
            _activePopupTooltipText = text;
            if (string.IsNullOrEmpty(text)) return;

            float sc = DpiScaler.GetControlScale(this);
            Size textSize = TextRenderer.MeasureText(text, ToolTipBodyFont, new Size(DpiScaler.Scale(440, sc), DpiScaler.Scale(800, sc)),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);

            int chartKind = GetTooltipChartKind(e.AssociatedControl);
            int w = Math.Max(textSize.Width + DpiScaler.Scale(20, sc), chartKind > 0 ? DpiScaler.Scale(330, sc) : DpiScaler.Scale(120, sc));
            int h = textSize.Height + DpiScaler.Scale(16, sc) + (chartKind > 0 ? DpiScaler.Scale(60, sc) : 0);
            e.ToolTipSize = new Size(w, h);
        }

        private void OnToolTipDraw(object sender, DrawToolTipEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            ThemePalette pal = CurrentPalette;
            Color bg = pal.TooltipBg;
            Color border = pal.TooltipBorder;
            Color fg = pal.Text;

            float sc = DpiScaler.GetControlScale(this);
            Rectangle bounds = e.Bounds;
            using (SolidBrush bgBr = new SolidBrush(bg))
            {
                g.FillRectangle(bgBr, bounds);
            }
            using (SolidBrush topAccent = new SolidBrush(pal.Accent))
            {
                g.FillRectangle(topAccent, bounds.X, bounds.Y, bounds.Width, Math.Max(2, DpiScaler.Scale(2, sc)));
            }
            Win11VisualStyle.DrawRoundedCardBorder(g, bounds, border, DpiScaler.Scale(6, sc), 1.2f * sc);

            int chartKind = GetTooltipChartKind(e.AssociatedControl);
            int textHeight = bounds.Height - (chartKind > 0 ? DpiScaler.Scale(64, sc) : DpiScaler.Scale(10, sc));
            Rectangle textRect = new Rectangle(bounds.X + DpiScaler.Scale(10, sc), bounds.Y + DpiScaler.Scale(8, sc), bounds.Width - DpiScaler.Scale(20, sc), Math.Max(DpiScaler.Scale(20, sc), textHeight));
            string drawText = !string.IsNullOrEmpty(_activePopupTooltipText) ? _activePopupTooltipText : e.ToolTipText;
            TextRenderer.DrawText(g, drawText, ToolTipBodyFont, textRect, fg,
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);

            if (chartKind > 0)
            {
                Rectangle chartRect = new Rectangle(bounds.X + DpiScaler.Scale(10, sc), bounds.Bottom - DpiScaler.Scale(54, sc), bounds.Width - DpiScaler.Scale(20, sc), DpiScaler.Scale(46, sc));
                bool ramHasTemp = (_sessionStats.RamTempHistory.Count > 0);
                List<int> samples = chartKind == 1 ? _sessionStats.CpuHistory
                    : (chartKind == 2 ? _sessionStats.GpuHistory
                    : (chartKind == 6 ? _sessionStats.NvmeHistory
                    : (chartKind == 3 ? _sessionStats.PowerHistory
                    : (chartKind == 7 ? (ramHasTemp ? _sessionStats.RamTempHistory : _sessionStats.RamPowerHistory)
                    : (chartKind == 9 ? _sessionStats.AmbientHistory
                    : (chartKind == 15 ? _sessionStats.FpsHistory
                    : (chartKind == 4 ? _sessionStats.Fan1RpmHistory
                    : (chartKind == 5 ? _sessionStats.Fan2RpmHistory
                    : (chartKind >= 10 && chartKind <= 13
                        ? (_sessionStats.GetExtraFanHasTach(chartKind - 7) ? _sessionStats.GetExtraFanRpmHistory(chartKind - 7) : _sessionStats.GetExtraFanDutyHistory(chartKind - 7))
                        : _sessionStats.Fan2RpmHistory)))))))));
                string unit = (chartKind == 3 || (chartKind == 7 && !ramHasTemp))
                    ? "W"
                    : (chartKind == 15
                        ? " FPS"
                        : ((chartKind == 4 || chartKind == 5)
                            ? " RPM"
                            : (chartKind >= 10 && chartKind <= 13
                                ? (_sessionStats.GetExtraFanHasTach(chartKind - 7) ? " RPM" : "%")
                                : TelemetrySessionStats.TempUnit(_useFahrenheit))));
                Color lineCol = TelemetryTileControl.ResolveSeriesColor(chartKind, pal);
                TelemetryTileControl.DrawMiniSparklineChart(g, chartRect, samples, lineCol, unit, true, pal, chartKind == 7 && !ramHasTemp);
            }
        }

        private void SetGraphViewMode(bool showLive, int highlightMetric)
        {
            SetGraphViewMode(showLive, false, false, highlightMetric);
        }

        private void SetGraphViewMode(bool showLive, bool showPerf, int highlightMetric)
        {
            SetGraphViewMode(showLive, showPerf, false, highlightMetric);
        }

        private void SetGraphViewMode(bool showLive, bool showPerf, bool showSensors, int highlightMetric)
        {
            _showingOsdConfig = false;
            if (_osdConfigPanel != null) _osdConfigPanel.Visible = false;

            // If the target monitor panel is currently popped out in its own floating window, bring that window to front
            if (showLive && _liveCanvas != null && _liveCanvas.IsPoppedOut && _trendPopOutForm != null && !_trendPopOutForm.IsDisposed && _trendPopOutForm.Visible)
            {
                if (highlightMetric > 0)
                {
                    _highlightedMetric = highlightMetric;
                    _liveCanvas.HighlightMetric = _highlightedMetric;
                    _liveCanvas.Invalidate();
                }
                if (_trendPopOutForm.WindowState == FormWindowState.Minimized)
                    _trendPopOutForm.WindowState = FormWindowState.Normal;
                _trendPopOutForm.BringToFront();
                _trendPopOutForm.Activate();
                return;
            }
            if (showPerf && _perfCanvas != null && _perfCanvas.IsPoppedOut && _perfPopOutForm != null && !_perfPopOutForm.IsDisposed && _perfPopOutForm.Visible)
            {
                if (_perfPopOutForm.WindowState == FormWindowState.Minimized)
                    _perfPopOutForm.WindowState = FormWindowState.Normal;
                _perfPopOutForm.BringToFront();
                _perfPopOutForm.Activate();
                return;
            }
            if (showSensors && _sensorsPopOutForm != null && !_sensorsPopOutForm.IsDisposed && _sensorsPopOutForm.Visible)
            {
                if (_sensorsPopOutForm.WindowState == FormWindowState.Minimized)
                    _sensorsPopOutForm.WindowState = FormWindowState.Normal;
                _sensorsPopOutForm.BringToFront();
                _sensorsPopOutForm.Activate();
                return;
            }

            int clientW = _testClientWidthOverride > 0 ? _testClientWidthOverride : ClientSize.Width;
            if (clientW >= S(1450) && (showLive || showPerf || showSensors))
            {
                _wideRightMode = showSensors ? 2 : (showPerf ? 1 : 0);
                if (showLive && highlightMetric > 0 && _liveCanvas != null)
                {
                    _highlightedMetric = highlightMetric;
                    _liveCanvas.HighlightMetric = _highlightedMetric;
                }
                showLive = false;
                showPerf = false;
                showSensors = false;
            }

            _showingLiveTelemetry = showLive;
            _showingPerfGraph = showPerf;
            _showingSensorsTable = showSensors;
            if (showLive)
            {
                _highlightedMetric = highlightMetric > 0 ? highlightMetric : 1;
            }
            else if (clientW < S(1450))
            {
                _highlightedMetric = 0;
            }

            bool isFanTab = !showLive && !showPerf && !showSensors;
            SetPresetsAndCustomVisible(isFanTab);
            SetManualFanControlVisible(isFanTab);

            if (showSensors)
            {
                if (_curveCanvas != null) _curveCanvas.Visible = false;
                if (_liveCanvas != null && !_liveCanvas.IsPoppedOut) _liveCanvas.Visible = false;
                if (_perfCanvas != null && !_perfCanvas.IsPoppedOut) _perfCanvas.Visible = false;
                if (_sensorsTable != null && !_sensorsTable.IsPoppedOut)
                {
                    _sensorsTable.Visible = true;
                    PushSensorsTableSnapshot();
                }
            }
            else if (showPerf)
            {
                if (_curveCanvas != null) _curveCanvas.Visible = false;
                if (_liveCanvas != null && !_liveCanvas.IsPoppedOut) _liveCanvas.Visible = false;
                if (_sensorsTable != null && !_sensorsTable.IsPoppedOut) _sensorsTable.Visible = false;
                if (_perfCanvas != null && !_perfCanvas.IsPoppedOut)
                {
                    _perfCanvas.Visible = true;
                    _perfCanvas.Invalidate();
                }
            }
            else if (showLive)
            {
                if (_curveCanvas != null) _curveCanvas.Visible = false;
                if (_perfCanvas != null && !_perfCanvas.IsPoppedOut) _perfCanvas.Visible = false;
                if (_sensorsTable != null && !_sensorsTable.IsPoppedOut) _sensorsTable.Visible = false;
                if (_liveCanvas != null && !_liveCanvas.IsPoppedOut)
                {
                    _liveCanvas.HighlightMetric = _highlightedMetric;
                    _liveCanvas.Visible = true;
                    _liveCanvas.Invalidate();
                }
            }
            else
            {
                if (_liveCanvas != null && !_liveCanvas.IsPoppedOut) _liveCanvas.Visible = false;
                if (_perfCanvas != null && !_perfCanvas.IsPoppedOut) _perfCanvas.Visible = false;
                if (_sensorsTable != null && !_sensorsTable.IsPoppedOut) _sensorsTable.Visible = false;
                if (_curveCanvas != null)
                {
                    _curveCanvas.Visible = true;
                    _curveCanvas.Invalidate();
                }
            }

            UpdateCurveTabStyles();
            UpdateModeButtonStyles(_lastSelectedModeCode);
            UpdateCurveHint();
            InvalidateAllMetricBoxes();
            UpdateWideLayout();
            UpdatePerCoreClockProbingDemand();
        }

        private void UpdatePerCoreClockProbingDemand()
        {
            bool dockedVisible = _sensorsTable != null
                && !_sensorsTable.IsPoppedOut
                && _sensorsTable.Visible
                && Visible
                && WindowState != FormWindowState.Minimized;
            bool popOutVisible = _sensorsTable != null
                && _sensorsTable.IsPoppedOut
                && _sensorsPopOutForm != null
                && !_sensorsPopOutForm.IsDisposed
                && (_sensorsPopOutForm.Visible || _isUnitTest)
                && _sensorsPopOutForm.WindowState != FormWindowState.Minimized;
            CpuCoreSensor.EnablePerCoreClockProbingForSensorsTable = dockedVisible || popOutVisible;
        }

        private void PushSensorsTableSnapshot()
        {
            if (_sensorsTable == null) return;
            string[] fanTargets = new string[6];
            for (int fi = 1; fi <= 6; fi++)
                fanTargets[fi - 1] = FormatFanThermalTargetCompact(fi, _lastStatus);
            string sysTitle = _sysInfo != null ? _sysInfo.GetCompactSummary() : "System";
            string cpuTitle = _sysInfo != null && !string.IsNullOrEmpty(_sysInfo.CpuName) ? _sysInfo.CpuName : "CPU";
            string boardTitle = _sysInfo != null && !string.IsNullOrEmpty(_sysInfo.BaseBoard) ? _sysInfo.BaseBoard : "Motherboard";
            _sensorsTable.SetHardwareContext(sysTitle, cpuTitle, boardTitle, PrimaryFanDisplayName, SecondaryFanDisplayName, _hasDualFans);
            _sensorsTable.UpdateData(_lastStatus, _sessionStats, _useFahrenheit, fanTargets);
            _sensorsTable.ForceRefreshNow();
        }

        private void ToggleSensorsPopOut()
        {
            if (_sensorsTable == null) return;
            if (_sensorsTable.IsPoppedOut)
            {
                RedockSensorsTable();
                return;
            }

            if (_sensorsPopOutForm == null || _sensorsPopOutForm.IsDisposed)
            {
                string hwSummary = _sysInfo != null ? _sysInfo.GetCompactSummary() : "";
                _sensorsPopOutForm = new SensorsPopOutForm(hwSummary, () => CurrentPalette, Icon);
                _sensorsPopOutForm.RedockRequested += (s, e) => RedockSensorsTable();
            }

            _sensorsPopOutForm.AttachTable(_sensorsTable);
            PushSensorsTableSnapshot();

            // Keep the main form showing a live chart/curve instead of an empty card
            if (_wideRightMode == 2)
            {
                _wideRightMode = PickFallbackWideRightMode();
            }
            if (_showingSensorsTable)
            {
                _showingSensorsTable = false;
                SetGraphViewMode(false, false, false, 0);
            }
            else
            {
                UpdateWideLayout();
                UpdateCurveTabStyles();
            }

            if (!_isUnitTest)
            {
                _sensorsPopOutForm.Show();
                if (_sensorsPopOutForm.WindowState == FormWindowState.Minimized)
                    _sensorsPopOutForm.WindowState = FormWindowState.Normal;
                _sensorsPopOutForm.BringToFront();
            }
            UpdatePerCoreClockProbingDemand();
        }

        private int PickFallbackWideRightMode()
        {
            if (_liveCanvas != null && !_liveCanvas.IsPoppedOut) return 0;
            if (_perfCanvas != null && !_perfCanvas.IsPoppedOut) return 1;
            if (_sensorsTable != null && !_sensorsTable.IsPoppedOut) return 2;
            return -1;
        }

        private void ToggleLiveTrendPopOut()
        {
            if (_liveCanvas == null) return;
            if (_liveCanvas.IsPoppedOut)
            {
                RedockLiveTrend();
                return;
            }

            if (_trendPopOutForm == null || _trendPopOutForm.IsDisposed)
            {
                string hwSummary = _sysInfo != null ? _sysInfo.GetCompactSummary() : "";
                _trendPopOutForm = new PanelPopOutForm("Live Trend", hwSummary, new Size(920, 560), () => CurrentPalette, Icon);
                _trendPopOutForm.RedockRequested += (s, e) => RedockLiveTrend();
            }

            _liveCanvas.IsPoppedOut = true;
            _trendPopOutForm.AttachControl(_liveCanvas);

            if (_wideRightMode == 0)
            {
                _wideRightMode = PickFallbackWideRightMode();
            }
            if (_showingLiveTelemetry)
            {
                _showingLiveTelemetry = false;
                SetGraphViewMode(false, false, false, 0);
            }
            else
            {
                UpdateWideLayout();
                UpdateCurveTabStyles();
            }

            if (!_isUnitTest)
            {
                _trendPopOutForm.Show();
                if (_trendPopOutForm.WindowState == FormWindowState.Minimized)
                    _trendPopOutForm.WindowState = FormWindowState.Normal;
                _trendPopOutForm.BringToFront();
            }
        }

        private void RedockLiveTrend()
        {
            if (_liveCanvas == null) return;
            if (_trendPopOutForm != null && !_trendPopOutForm.IsDisposed)
            {
                _trendPopOutForm.DetachControl();
                if (_trendPopOutForm.Visible) _trendPopOutForm.Hide();
            }
            _liveCanvas.IsPoppedOut = false;
            _liveCanvas.Dock = DockStyle.None;
            if (_modeCardPanel != null && _liveCanvas.Parent != _modeCardPanel)
                _liveCanvas.Parent = _modeCardPanel;

            SetGraphViewMode(true, false, false, _highlightedMetric);
        }

        private void ToggleLivePerfPopOut()
        {
            if (_perfCanvas == null) return;
            if (_perfCanvas.IsPoppedOut)
            {
                RedockLivePerf();
                return;
            }

            if (_perfPopOutForm == null || _perfPopOutForm.IsDisposed)
            {
                string hwSummary = _sysInfo != null ? _sysInfo.GetCompactSummary() : "";
                _perfPopOutForm = new PanelPopOutForm("Live Performance", hwSummary, new Size(920, 560), () => CurrentPalette, Icon);
                _perfPopOutForm.RedockRequested += (s, e) => RedockLivePerf();
            }

            _perfCanvas.IsPoppedOut = true;
            _perfPopOutForm.AttachControl(_perfCanvas);

            if (_wideRightMode == 1)
            {
                _wideRightMode = PickFallbackWideRightMode();
            }
            if (_showingPerfGraph)
            {
                _showingPerfGraph = false;
                SetGraphViewMode(false, false, false, 0);
            }
            else
            {
                UpdateWideLayout();
                UpdateCurveTabStyles();
            }

            if (!_isUnitTest)
            {
                _perfPopOutForm.Show();
                if (_perfPopOutForm.WindowState == FormWindowState.Minimized)
                    _perfPopOutForm.WindowState = FormWindowState.Normal;
                _perfPopOutForm.BringToFront();
            }
        }

        private void RedockLivePerf()
        {
            if (_perfCanvas == null) return;
            if (_perfPopOutForm != null && !_perfPopOutForm.IsDisposed)
            {
                _perfPopOutForm.DetachControl();
                if (_perfPopOutForm.Visible) _perfPopOutForm.Hide();
            }
            _perfCanvas.IsPoppedOut = false;
            _perfCanvas.Dock = DockStyle.None;
            if (_modeCardPanel != null && _perfCanvas.Parent != _modeCardPanel)
                _perfCanvas.Parent = _modeCardPanel;

            SetGraphViewMode(false, true, false, 0);
        }

        private void RedockSensorsTable()
        {
            if (_sensorsTable == null) return;
            if (_sensorsPopOutForm != null && !_sensorsPopOutForm.IsDisposed)
            {
                _sensorsPopOutForm.DetachTable();
                if (_sensorsPopOutForm.Visible) _sensorsPopOutForm.Hide();
            }
            _sensorsTable.IsPoppedOut = false;
            _sensorsTable.Dock = DockStyle.None;
            if (_modeCardPanel != null && _sensorsTable.Parent != _modeCardPanel)
                _sensorsTable.Parent = _modeCardPanel;

            SetGraphViewMode(false, false, true, 0);
        }

        private void InvalidateAllMetricBoxes()
        {
            if (_telemetryTiles == null) return;
            int clientW = _testClientWidthOverride > 0 ? _testClientWidthOverride : ClientSize.Width;
            bool widePerf = (clientW >= S(1450)) && _wideRightShowPerf;
            for (int i = 0; i < _telemetryTiles.Length; i++)
            {
                TelemetryTileControl tile = _telemetryTiles[i];
                if (tile == null) continue;
                tile.IsSpotlit = (tile.MetricKind == 15)
                    ? (_showingPerfGraph || widePerf)
                    : (_showingLiveTelemetry && _highlightedMetric == tile.MetricKind);
                tile.Invalidate();
            }
        }

        private void OnTelemetryTileActivated(int metricKind)
        {
            int clientW = _testClientWidthOverride > 0 ? _testClientWidthOverride : ClientSize.Width;
            bool isWide = clientW >= S(1450);

            if (metricKind == 15)
            {
                if (isWide)
                {
                    _wideRightShowPerf = !_wideRightShowPerf;
                    UpdateWideLayout();
                    InvalidateAllMetricBoxes();
                }
                else if (_showingPerfGraph)
                {
                    SetGraphViewMode(true, false, 1);
                }
                else
                {
                    SetGraphViewMode(false, true, 0);
                }
                return;
            }

            if (_basicDashboardMode && !isWide)
            {
                if (_curveCanvas != null)
                {
                    if (metricKind >= 10 && metricKind <= 13)
                    {
                        int targetFid = metricKind - 7;
                        _curveCanvas.EditFanId = targetFid;
                        if (_controller != null) _curveCanvas.ActiveExtraProfile = _controller.GetExtraFanProfile(targetFid);
                    }
                    else if (_hasDualFans && (metricKind == 5 || metricKind == 6 || metricKind == 7))
                        _curveCanvas.EditFanId = 2;
                    else if (metricKind == 1 || metricKind == 2 || metricKind == 4)
                        _curveCanvas.EditFanId = 1;
                }
                SetGraphViewMode(false, 0);
                PopulateCustomCombo();
                if (_curveCanvas != null) _curveCanvas.Invalidate();
                return;
            }

            bool liveVisible = _showingLiveTelemetry || (isWide && !_wideRightShowPerf);
            if (liveVisible && _highlightedMetric == metricKind)
            {
                if (_curveCanvas != null)
                {
                    // Second click opens the fan curve tab responsible for cooling this sensor:
                    // Extra Fan tiles (10..13) -> Fan 3..6 tuning tab;
                    // RAM (7), NVMe (6), and Sys Fan (5) -> Sys Fan (dual-fan systems);
                    // CPU (1), iGPU (2), and APU Fan (4) -> APU Fan.
                    if (metricKind >= 10 && metricKind <= 13)
                    {
                        int targetFid = metricKind - 7;
                        _curveCanvas.EditFanId = targetFid;
                        if (_controller != null) _curveCanvas.ActiveExtraProfile = _controller.GetExtraFanProfile(targetFid);
                    }
                    else if (_hasDualFans && (metricKind == 5 || metricKind == 6 || metricKind == 7))
                        _curveCanvas.EditFanId = 2;
                    else if (metricKind == 1 || metricKind == 2 || metricKind == 4)
                        _curveCanvas.EditFanId = 1;
                }
                SetGraphViewMode(false, 0);
                PopulateCustomCombo();
                if (_curveCanvas != null) _curveCanvas.Invalidate();
            }
            else
            {
                SetGraphViewMode(true, metricKind);
            }
        }

        private TelemetryTileControl CreateTelemetryTile(
            Panel parent,
            int metricKind,
            string title,
            string initialValue,
            bool isRpmTile,
            int x,
            int y,
            int width,
            int height,
            string accessibleName,
            string accessibleDesc,
            string tooltipText,
            Func<List<int>> samplesProvider,
            Func<bool> isDeciWattsProvider = null)
        {
            TelemetryTileControl tile = new TelemetryTileControl(metricKind, title, initialValue, isRpmTile)
            {
                Location = new Point(x, y),
                Size = new Size(width, height),
                PaletteProvider = () => CurrentPalette,
                SamplesProvider = samplesProvider,
                IsDeciWattsProvider = isDeciWattsProvider
            };
            tile.EnableKeyboardActivation(accessibleName, accessibleDesc);
            tile.TileActivated += (s, e) => OnTelemetryTileActivated(metricKind);
            tile.ResetPeaksRequested += (s, e) => ResetSessionPeaks();
            parent.Controls.Add(tile);
            if (!string.IsNullOrEmpty(tooltipText))
                _uiToolTip.SetToolTip(tile, tooltipText);
            return tile;
        }

        private void UpdateTelemetryTiles(
            FanStatus st,
            string tUnit,
            string gpuLbl,
            bool readOnlyMonitor,
            bool biosAutoActive,
            string apuModeName,
            string sysModeName,
            ThemePalette pal,
            Color tempFg,
            Color dimText,
            Color warnRose)
        {
            // 1. CPU Tile (Row 1, Col 0)
            if (_cpuTile != null)
            {
                string cpuValTxt = st.CpuTemp > 0 ? string.Format("{0}{1}", TelemetrySessionStats.ToDisplayTemp(st.CpuTemp, _useFahrenheit), tUnit) : "N/A";
                Color cpuHeroFg = ResolveThermalHeroColor(st.CpuTemp, 75, 88, tempFg, pal);
                string cpuPeakTxt = (_sessionStats.SampleCount > 0 && _sessionStats.MaxCpuTemp > 0)
                    ? string.Format("▼{0}° ~{1:0}° ▲{2}°",
                        TelemetrySessionStats.ToDisplayTemp(_sessionStats.MinCpuTemp, _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp((int)Math.Round(_sessionStats.AvgCpuTemp), _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp(_sessionStats.MaxCpuTemp, _useFahrenheit))
                    : "";
                string cpuSubTxt = "";
                if (st.CpuClockMhz > 0 && st.CpuLoadPct >= 0)
                    cpuSubTxt = string.Format("{0}% • {1} MHz", st.CpuLoadPct, st.CpuClockMhz);
                else if (st.CpuClockMhz > 0)
                    cpuSubTxt = string.Format("{0} MHz", st.CpuClockMhz);
                else if (st.CpuLoadPct > 0)
                    cpuSubTxt = string.Format("{0}% Load", st.CpuLoadPct);
                string cpuLoadRange = (_sessionStats.SampleCount > 0 && _sessionStats.MaxCpuLoad > 0)
                    ? string.Format("Load ▼{0}% ~{1:0}% ▲{2}%", _sessionStats.MinCpuLoad, _sessionStats.AvgCpuLoad, _sessionStats.MaxCpuLoad)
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
                Color cpuAlertCol = st.IsThermalThrottling ? pal.Warning : Color.Empty;
                _cpuTile.UpdateMetric("CPU", cpuValTxt, cpuHeroFg, cpuPeakTxt, cpuSubTxt, cpuLoadRange + cpuRailPart, cpuDetail2,
                    cpuAlertCol, cpuAlertCol, string.Format("CPU Temperature: {0}", cpuValTxt));
            }

            // 2. GPU / iGPU Tile (Row 1, Col 1)
            if (_gpuTile != null)
            {
                string gpuValTxt = st.GpuTemp > 0 ? string.Format("{0}{1}", TelemetrySessionStats.ToDisplayTemp(st.GpuTemp, _useFahrenheit), tUnit) : "N/A";
                Color gpuHeroFg = ResolveThermalHeroColor(st.GpuTemp, 70, 84, tempFg, pal);
                string gpuPeakTxt = (_sessionStats.SampleCount > 0 && _sessionStats.MaxGpuTemp > 0)
                    ? string.Format("▼{0}° ~{1:0}° ▲{2}°",
                        TelemetrySessionStats.ToDisplayTemp(_sessionStats.MinGpuTemp, _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp((int)Math.Round(_sessionStats.AvgGpuTemp), _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp(_sessionStats.MaxGpuTemp, _useFahrenheit))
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
                        d1Parts.Add(string.Format("HS {0}°", TelemetrySessionStats.ToDisplayTemp(st.GpuHotspotTemp, _useFahrenheit)));
                    if (st.GpuMemTemp > 0)
                        d1Parts.Add(string.Format("VRAM {0}°", TelemetrySessionStats.ToDisplayTemp(st.GpuMemTemp, _useFahrenheit)));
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
                    string gpuLoadRange = (_sessionStats.SampleCount > 0 && _sessionStats.MaxGpuLoad > 0)
                        ? string.Format("Load ▼{0}% ~{1:0}% ▲{2}%", _sessionStats.MinGpuLoad, _sessionStats.AvgGpuLoad, _sessionStats.MaxGpuLoad)
                        : string.Format("Load {0}%", st.GfxActivityPct);
                    string gpuExtraPart = st.GpuHotspotTemp > 0
                        ? string.Format(" • HS {0}°", TelemetrySessionStats.ToDisplayTemp(st.GpuHotspotTemp, _useFahrenheit))
                        : (st.GfxPowerWatts > 0 ? string.Format(" • GFX ~{0}W", st.GfxPowerWatts) : "");
                    string gpuDrvPart = !string.IsNullOrEmpty(st.RadeonSoftwareVer) ? ("Adrenalin " + st.RadeonSoftwareVer) : (!string.IsNullOrEmpty(st.GpuName) ? st.GpuName : "Radeon 780M");
                    string gpuFeatPart = !string.IsNullOrEmpty(st.RadeonFeaturesSummary) ? (" • " + st.RadeonFeaturesSummary) : "";
                    gpuDetail1 = gpuLoadRange + gpuExtraPart;
                    gpuDetail2 = gpuDrvPart + gpuFeatPart;
                }
                _gpuTile.UpdateMetric(gpuLbl, gpuValTxt, gpuHeroFg, gpuPeakTxt, gpuSubTxt, gpuDetail1, gpuDetail2,
                    Color.Empty, Color.Empty, string.Format("{0} Temperature: {1}", gpuLbl, gpuValTxt));
            }

            // 3. RAM (DDR5) Tile (Row 1, Col 2)
            if (_ramTile != null)
            {
                string ramValTxt = st.DdrTemp > 0
                    ? string.Format("{0}{1}", TelemetrySessionStats.ToDisplayTemp(st.DdrTemp, _useFahrenheit), tUnit)
                    : (st.RamPowerWatts > 0 ? string.Format("~{0:F1}W", st.RamPowerWatts) : ("--" + tUnit));
                Color ramHeroFg = st.DdrTemp > 0 ? ResolveThermalHeroColor(st.DdrTemp, SafetyPolicy.SysAutoOverrideDdrTempC, 75, tempFg, pal) : tempFg;
                string ramPeakTxt = "";
                if (st.DdrTemp > 0 && _sessionStats.SampleCount > 0 && _sessionStats.MaxDdrTemp > 0)
                {
                    ramPeakTxt = string.Format("▼{0}° ~{1:0}° ▲{2}°",
                        TelemetrySessionStats.ToDisplayTemp(_sessionStats.MinDdrTemp, _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp((int)Math.Round(_sessionStats.AvgDdrTemp), _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp(_sessionStats.MaxDdrTemp, _useFahrenheit));
                }
                else if (_sessionStats.SampleCount > 0 && _sessionStats.MaxRamPowerWatts > 0)
                {
                    ramPeakTxt = string.Format("▼{0:F1}W ~{1:F1}W ▲{2:F1}W",
                        _sessionStats.MinRamPowerWatts, _sessionStats.AvgRamPowerWatts, _sessionStats.MaxRamPowerWatts);
                }
                string ramSubTxt = st.RamTotalGb > 0
                    ? string.Format("{0:F1}/{1:F1}G ({2}%)", st.RamUsedGb, st.RamTotalGb, st.RamLoadPct)
                    : "N/A";
                string ramStickPart = (st.DdrStickCount == 2 && st.DdrTemp1 > 0 && st.DdrTemp2 > 0)
                    ? string.Format("Sticks {0}/{1}° Δ{2}°",
                        TelemetrySessionStats.ToDisplayTemp(st.DdrTemp1, _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp(st.DdrTemp2, _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTempDelta(st.DdrTempSpread, _useFahrenheit))
                    : (_sessionStats.SampleCount > 0 && _sessionStats.MaxRamLoad > 0
                        ? string.Format("Load ▼{0}% ▲{1}%", _sessionStats.MinRamLoad, _sessionStats.MaxRamLoad)
                        : "DDR5");
                string ramPwrPart = st.RamPowerWatts > 0 ? string.Format(" • ~{0:0.0}W", st.RamPowerWatts) : "";
                string ramLoadPkPart = (st.DdrStickCount == 2 && _sessionStats.MaxRamLoad > 0)
                    ? string.Format(" • ▲{0}%", _sessionStats.MaxRamLoad)
                    : "";
                string ramSpdPart = st.RamSpeedMhz > 0 ? string.Format("{0} MHz", st.RamSpeedMhz) : "DDR5";
                string fclkPart = st.FabricClockMhz > 0
                    ? string.Format(" • FCLK {0} MHz{1}", st.FabricClockMhz, st.IsFabricSynced ? " (1:1)" : "")
                    : "";
                bool ddrStale = st.IsDdrStale(DateTime.UtcNow);
                string ramDetail2 = ramSpdPart + fclkPart + (st.IsDdrEstimated ? " [Est]" : (ddrStale ? " [Stale]" : ""));
                Color ramSubCol = (st.RamLoadPct >= 90) ? warnRose : Color.Empty;
                _ramTile.UpdateMetric("RAM (DDR5)", ramValTxt, ramHeroFg, ramPeakTxt, ramSubTxt, ramStickPart + ramPwrPart + ramLoadPkPart, ramDetail2,
                    ramSubCol, Color.Empty, string.Format("RAM Sensor: {0}", ramValTxt));
            }

            // 4. NVMe Storage Tile (Row 1, Col 3)
            if (_nvmeTile != null)
            {
                string nvmeValTxt = st.NvmeTemp > 0 ? string.Format("{0}{1}", TelemetrySessionStats.ToDisplayTemp(st.NvmeTemp, _useFahrenheit), tUnit) : "N/A";
                Color nvmeFg = ResolveThermalHeroColor(st.NvmeTemp, 58, 70, tempFg, pal);
                string nvmePeakTxt = (_sessionStats.SampleCount > 0 && _sessionStats.MaxNvmeTemp > 0)
                    ? string.Format("▼{0}° ~{1:0}° ▲{2}°",
                        TelemetrySessionStats.ToDisplayTemp(_sessionStats.MinNvmeTemp, _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp((int)Math.Round(_sessionStats.AvgNvmeTemp), _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp(_sessionStats.MaxNvmeTemp, _useFahrenheit))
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
                    ? string.Format(" • SSD2 {0}{1}", TelemetrySessionStats.ToDisplayTemp(st.Nvme2Temp, _useFahrenheit), tUnit)
                    : "";
                bool nvmeStale = st.IsNvmeStale(DateTime.UtcNow);
                string nvmeTitle = (st.HddDriveCount > 0 || st.HddTemp > 0) ? "NVMe / HDD" : "NVMe";
                string hddPart = (st.HddTemp > 0)
                    ? string.Format(" • HDD {0}{1} ({2})", TelemetrySessionStats.ToDisplayTemp(st.HddTemp, _useFahrenheit), tUnit, Math.Max(1, st.HddDriveCount))
                    : (st.HddDriveCount > 0 ? string.Format(" • {0} SATA", st.HddDriveCount) : "");
                string nvmeDetail2 = ((st.HddTemp > 0 && st.HddDriveCount > 0)
                    ? string.Format("{0} NVMe + {1} SATA (HDD Max {2}{3})", Math.Max(0, st.NvmeDriveCount), st.HddDriveCount, TelemetrySessionStats.ToDisplayTemp(st.HddTemp, _useFahrenheit), tUnit)
                    : (!string.IsNullOrEmpty(st.NvmeModel) ? st.NvmeModel : "NVMe SSD")) + (nvmeStale ? " [Stale]" : "");
                _nvmeTile.UpdateMetric(nvmeTitle, nvmeValTxt, nvmeFg, nvmePeakTxt, nvmeSubTxt, nvmeHealthPart + nvmeQdPart + nvmeSsd2Part + hddPart, nvmeDetail2,
                    Color.Empty, Color.Empty, string.Format("Storage Temperature: {0}", nvmeValTxt));
            }

            // 5. APU Power / Desktop Total Power Tile (Row 2, Col 0)
            if (_pwrTile != null)
            {
                bool desktopPowerTile = st.IsDiscreteGpu;
                int displayPowerW = desktopPowerTile ? st.TotalSystemPowerWatts : st.ApuPowerWatts;
                string pwrTitle = desktopPowerTile ? "TOTAL POWER" : "POWER";
                string pwrValTxt = displayPowerW > 0 ? string.Format("{0}W", displayPowerW) : "--W";
                string pwrPeakTxt = (_sessionStats.SampleCount > 0 && _sessionStats.MaxPowerWatts > 0)
                    ? string.Format("▼{0}W ~{1:0}W ▲{2}W", _sessionStats.MinPowerWatts, _sessionStats.AvgPowerWatts, _sessionStats.MaxPowerWatts)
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
                        pwrSubTxt = st.VrmTemp > 0 ? string.Format("VRM {0}{1}", TelemetrySessionStats.ToDisplayTemp(st.VrmTemp, _useFahrenheit), tUnit) : "System";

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
                            pwrDetail1 = string.Format("TDC {0:0.#}A • EDC {1:0.#}A", st.VddTdcCurrentAmps, st.VddEdcCurrentAmps);
                        else
                            pwrDetail1 = "Measured Component Power";
                    }

                    List<string> d2Parts = new List<string>(3);
                    if (st.VcoreVolts > 0) d2Parts.Add(string.Format("Vcore {0:0.00}V", st.VcoreVolts));
                    if (st.VsocVolts > 0) d2Parts.Add(string.Format("VSOC {0:0.00}V", st.VsocVolts));
                    double auxTotalW = Math.Max(0.0, st.RamPowerWatts) + Math.Max(0.0, st.NvmePowerWatts);
                    if (d2Parts.Count < 2 && auxTotalW > 0.2)
                        d2Parts.Add(string.Format("RAM+SSD ~{0:0.0}W", auxTotalW));
                    if (st.VrmTemp > 0)
                        d2Parts.Add(string.Format("VRM {0}{1}", TelemetrySessionStats.ToDisplayTemp(st.VrmTemp, _useFahrenheit), tUnit));
                    pwrDetail2 = d2Parts.Count > 0 ? string.Join(" • ", d2Parts.ToArray()) : "CPU + GPU + RAM + NVMe";
                }
                else
                {
                    pwrSubTxt = st.ApuPowerLimitWatts > 0
                        ? string.Format("/ {0}W Limit", st.ApuPowerLimitWatts)
                        : (st.VrmTemp > 0 ? string.Format("VRM {0}{1}", TelemetrySessionStats.ToDisplayTemp(st.VrmTemp, _useFahrenheit), tUnit) : "Package");
                    pwrDetail1 = (st.CpuPowerWatts > 0 || st.GfxPowerWatts > 0 || st.SocPowerWatts > 0)
                        ? string.Format("CPU {0}W • GFX {1}W • SoC {2}W", st.CpuPowerWatts, st.GfxPowerWatts, st.SocPowerWatts)
                        : (st.ApuPowerWatts > 0 && st.ApuPowerLimitWatts > 0
                            ? string.Format("{0}% of {1}W TDP Budget", Math.Min(999, (int)Math.Round(st.ApuPowerWatts * 100.0 / st.ApuPowerLimitWatts)), st.ApuPowerLimitWatts)
                            : (st.IsApuPowerEstimated ? "Estimated TDP Envelope" : (readOnlyMonitor ? "Package / Board Rail" : "APU Package Rail")));
                    if (st.VddTdcCurrentAmps > 0.1 || st.VddEdcCurrentAmps > 0.1)
                    {
                        string vrmPart = st.VrmTemp > 0 ? string.Format(" • VRM {0}°", TelemetrySessionStats.ToDisplayTemp(st.VrmTemp, _useFahrenheit)) : "";
                        pwrDetail2 = string.Format("TDC {0:0.#}A • EDC {1:0.#}A{2}", st.VddTdcCurrentAmps, st.VddEdcCurrentAmps, vrmPart);
                    }
                    else if (st.VrmTemp > 0)
                    {
                        pwrDetail2 = string.Format("VRM {0}{1}{2}", TelemetrySessionStats.ToDisplayTemp(st.VrmTemp, _useFahrenheit), tUnit, st.IsVrmEstimated ? " [Est]" : "");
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
                _pwrTile.UpdateMetric(pwrTitle, pwrValTxt, tempFg, pwrPeakTxt, pwrSubTxt, pwrDetail1, pwrDetail2,
                    Color.Empty, Color.Empty, string.Format("{0}: {1}", desktopPowerTile ? "Total Power" : "APU Power", pwrValTxt));
            }

            // 6. Chassis / VRM / PCH Ambient Tile (Row 2, Col 1 — dedicated platform thermals, no FPS)
            if (_ambientTile != null)
            {
                string ambValTxt = st.AmbientTemp > 0 ? string.Format("{0}{1}", TelemetrySessionStats.ToDisplayTemp(st.AmbientTemp, _useFahrenheit), tUnit) : "N/A";
                bool desktopChassis = st.IsDiscreteGpu || (!_demoMode && _hw != null && _hw.IsActiveSuperIoNuvoton);
                Color ambHeroFg = ResolveThermalHeroColor(st.AmbientTemp, desktopChassis ? 55 : 45, desktopChassis ? 65 : 55, tempFg, pal);
                string ambPeakTxt = (_sessionStats.SampleCount > 0 && _sessionStats.MaxAmbientTemp > 0)
                    ? string.Format("▼{0}° ~{1:0}° ▲{2}°",
                        TelemetrySessionStats.ToDisplayTemp(_sessionStats.MinAmbientTemp, _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp((int)Math.Round(_sessionStats.AvgAmbientTemp), _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp(_sessionStats.MaxAmbientTemp, _useFahrenheit))
                    : "";
                string ambSubTxt = st.PchTemp > 0
                    ? string.Format("PCH {0}{1}", TelemetrySessionStats.ToDisplayTemp(st.PchTemp, _useFahrenheit), tUnit)
                    : (st.VrmTemp > 0
                        ? string.Format("VRM {0}{1}", TelemetrySessionStats.ToDisplayTemp(st.VrmTemp, _useFahrenheit), tUnit)
                        : (st.IsAmbientEstimated ? "Ambient [Est]" : "Board Ambient"));
                string ambDetail1;
                if (st.PchTemp > 0 && st.VrmTemp > 0)
                {
                    int vrmPk = (_sessionStats.MaxVrmTemp > 0) ? _sessionStats.MaxVrmTemp : st.VrmTemp;
                    int pchPk = (_sessionStats.MaxPchTemp > 0) ? _sessionStats.MaxPchTemp : st.PchTemp;
                    ambDetail1 = string.Format("VRM {0}° (▲{1}°) • PCH {2}° (▲{3}°)",
                        TelemetrySessionStats.ToDisplayTemp(st.VrmTemp, _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp(vrmPk, _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp(st.PchTemp, _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp(pchPk, _useFahrenheit));
                }
                else if (st.VrmTemp > 0 && _sessionStats.MaxVrmTemp > 0)
                {
                    ambDetail1 = string.Format("VRM ▼{0}° ~{1:0}° ▲{2}°{3}",
                        TelemetrySessionStats.ToDisplayTemp(_sessionStats.MinVrmTemp, _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp((int)Math.Round(_sessionStats.AvgVrmTemp), _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp(_sessionStats.MaxVrmTemp, _useFahrenheit),
                        st.IsVrmEstimated ? " [Est]" : "");
                }
                else if (st.CpuTemp > 0 && st.AmbientTemp > 0)
                {
                    int delta = Math.Max(0, st.CpuTemp - st.AmbientTemp);
                    ambDetail1 = string.Format("CPU Δ+{0}{1} over Ambient", TelemetrySessionStats.ToDisplayTempDelta(delta, _useFahrenheit), tUnit);
                }
                else
                {
                    ambDetail1 = st.IsAmbientEstimated ? "Modeled Chassis Ambient" : "Motherboard Thermistor";
                }
                string ambDeltaPart = (st.CpuTemp > 0 && st.AmbientTemp > 0)
                    ? string.Format(" • CPU Δ+{0}°", TelemetrySessionStats.ToDisplayTempDelta(Math.Max(0, st.CpuTemp - st.AmbientTemp), _useFahrenheit))
                    : "";
                string ambDcPart = st.DcInputVolts > 0.1 ? string.Format(" • {0:0.0}V DC", st.DcInputVolts) : "";
                string ambDetail2 = (st.IsAmbientEstimated ? "Board Ambient [Est]" : "Board Ambient") + ambDeltaPart + ambDcPart;
                _ambientTile.UpdateMetric("CHASSIS", ambValTxt, ambHeroFg, ambPeakTxt, ambSubTxt, ambDetail1, ambDetail2,
                    Color.Empty, Color.Empty, string.Format("Chassis Ambient Temperature: {0}", ambValTxt));
            }

            // 6b. Dedicated Live FPS & Frame Pacing Tile (Row 2, Col 2)
            if (_fpsTile != null)
            {
                bool fpsActive = st.RtssFps > 0;
                string fpsValTxt = fpsActive ? string.Format("{0} FPS", st.RtssFps) : "-- FPS";
                string fpsPeakTxt = (_sessionStats.MaxFps > 0)
                    ? string.Format("▼{0} ~{1:0} ▲{2}",
                        _sessionStats.MinFps < int.MaxValue ? _sessionStats.MinFps : (fpsActive ? st.RtssFps : 0),
                        _sessionStats.AvgFps > 0 ? _sessionStats.AvgFps : (fpsActive ? st.RtssFps : 0),
                        _sessionStats.MaxFps)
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

                    int p1 = st.RtssP1LowFps > 0 ? st.RtssP1LowFps : _sessionStats.P1LowFps;
                    int p01 = st.RtssP01LowFps > 0 ? st.RtssP01LowFps : _sessionStats.P01LowFps;
                    List<string> d1Parts = new List<string>(3);
                    if (p1 > 0) d1Parts.Add(string.Format("1% {0}", p1));
                    if (p01 > 0) d1Parts.Add(string.Format("0.1% {0}", p01));
                    if (st.DisplayLatencyMs > 0.0) d1Parts.Add(string.Format("Lat {0:0.0}ms", st.DisplayLatencyMs));
                    fpsDetail1 = d1Parts.Count > 0
                        ? string.Join(" • ", d1Parts.ToArray())
                        : (_sessionStats.MaxFrametimeMs > 0.0
                            ? string.Format("FT ▼{0:0.0} ~{1:0.0} ▲{2:0.0} ms",
                                _sessionStats.MinFrametimeMs < double.MaxValue ? _sessionStats.MinFrametimeMs : ftMs,
                                _sessionStats.AvgFrametimeMs > 0.0 ? _sessionStats.AvgFrametimeMs : ftMs,
                                _sessionStats.MaxFrametimeMs)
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
                    if (_sessionStats.MaxFps > 0)
                    {
                        List<string> lastParts = new List<string>(3);
                        if (_sessionStats.P1LowFps > 0) lastParts.Add(string.Format("1% {0}", _sessionStats.P1LowFps));
                        if (_sessionStats.P01LowFps > 0) lastParts.Add(string.Format("0.1% {0}", _sessionStats.P01LowFps));
                        if (_sessionStats.AvgFrametimeMs > 0.0) lastParts.Add(string.Format("Avg {0:0.0}ms", _sessionStats.AvgFrametimeMs));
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

                _fpsTile.UpdateMetric("FPS", fpsValTxt, fpsActive ? tempFg : dimText, fpsPeakTxt, fpsSubTxt, fpsDetail1, fpsDetail2,
                    fpsSubCol, Color.Empty, fpsActive ? string.Format("Frame Rate: {0} FPS", st.RtssFps) : "Frame Rate: Standby");
            }

            // 7. APU / CPU Fan Tile (Row 2, Col 2)
            bool useCpuFanLbl = UseDesktopCpuFanLabel;
            string secFanLbl = SecondaryFanDisplayName;
            if (_statusApuStaticLbl != null)
            {
                string sApuTxt = useCpuFanLbl ? "CPU Fan:" : "APU Fan:";
                if (_statusApuStaticLbl.Text != sApuTxt) _statusApuStaticLbl.Text = sApuTxt;
            }
            if (_statusSysStaticLbl != null)
            {
                string sSysTxt = (secFanLbl != "Sys Fan") ? (secFanLbl + ":") : "Sys Fan:";
                if (_statusSysStaticLbl.Text != sSysTxt) _statusSysStaticLbl.Text = sSysTxt;
            }
            if (_fan1SliderStaticLbl != null)
            {
                string sl1Txt = useCpuFanLbl ? "CPU Fan:" : "APU / CPU Fan:";
                if (_fan1SliderStaticLbl.Text != sl1Txt) _fan1SliderStaticLbl.Text = sl1Txt;
            }
            if (_fan2SliderStaticLbl != null)
            {
                string sl2Txt = (secFanLbl != "Sys Fan") ? (secFanLbl + ":") : "Sys / RAM Fan:";
                if (_fan2SliderStaticLbl.Text != sl2Txt) _fan2SliderStaticLbl.Text = sl2Txt;
            }
            if (_curveCanvas != null)
            {
                bool canvasLblChanged = (_curveCanvas.UseCpuFanLabel != useCpuFanLbl || _curveCanvas.SecondaryFanLabel != secFanLbl);
                _curveCanvas.UseCpuFanLabel = useCpuFanLbl;
                _curveCanvas.SecondaryFanLabel = secFanLbl;
                if (canvasLblChanged) _curveCanvas.Invalidate();
            }
            if (_liveCanvas != null)
            {
                string secPillTag = (secFanLbl != "Sys Fan") ? LiveTelemetryCanvas.FormatShortFanPillLabel(secFanLbl, 2) : "Sys";
                _liveCanvas.UseCpuFanLabel = useCpuFanLbl;
                _liveCanvas.SecondaryFanShortLabel = secPillTag;
            }
            if (_overlayForm != null)
            {
                _overlayForm.UseCpuFanLabel = useCpuFanLbl;
            }

            if (_fan1Tile != null)
            {
                FanChannelDescriptor ch1Desc = (_hw != null && _hw.Profile != null && _hw.Profile.HasExplicitSuperIoChannelMap())
                    ? _hw.Profile.GetFanChannel(1) : null;
                string f1Title = (ch1Desc != null && !string.IsNullOrEmpty(ch1Desc.Label))
                    ? ch1Desc.Label
                    : (useCpuFanLbl ? "CPU FAN" : "APU FAN");
                string f1CoolerPrefix = (useCpuFanLbl || st.IsDiscreteGpu) ? "CPU Cooler" : "APU / CPU Cooler";
                string f1ValTxt = (readOnlyMonitor && st.Fan1Rpm == 0) ? "-- RPM" : string.Format("{0} RPM", st.Fan1Rpm);
                string fan1PeakTxt = (_sessionStats.SampleCount > 0 && _sessionStats.MaxFan1Rpm > 0)
                    ? string.Format("▼{0} ~{1:0} ▲{2}", _sessionStats.MinFan1Rpm, _sessionStats.AvgFan1Rpm, _sessionStats.MaxFan1Rpm)
                    : "";
                string fan1Detail1 = readOnlyMonitor
                    ? (f1CoolerPrefix + " • Motherboard Controlled")
                    : (_emergencyThermalActive
                        ? (f1CoolerPrefix + " • Thermal Throttling")
                        : (biosAutoActive
                            ? (f1CoolerPrefix + " • BIOS Auto (Hands-Off)")
                            : (_apuManualOverride
                                ? (f1CoolerPrefix + " • Manual Override")
                                : (st.Fan1Manual == 0 ? (f1CoolerPrefix + " • BIOS Auto") : (f1CoolerPrefix + " • Active Curve")))));
                string fan1Detail2 = readOnlyMonitor ? "Safe Read-Only Mode" : apuModeName;
                _fan1Tile.UpdateMetric(f1Title, f1ValTxt, tempFg, fan1PeakTxt, _pct1Label.Text, fan1Detail1, fan1Detail2,
                    _pct1Label.ForeColor, readOnlyMonitor ? dimText : tempFg, string.Format("{0} Speed: {1} RPM", f1Title, st.Fan1Rpm));
            }

            // 8. Sys Fan Tile (Row 2, Col 3)
            if (_fan2Tile != null)
            {
                FanChannelDescriptor ch2Desc = (_hw != null && _hw.Profile != null && _hw.Profile.HasExplicitSuperIoChannelMap())
                    ? _hw.Profile.GetFanChannel(2) : null;
                string f2Title = (ch2Desc != null && !string.IsNullOrEmpty(ch2Desc.Label))
                    ? ch2Desc.Label
                    : "SYS FAN";
                bool f2ReadOnlyChannel = (ch2Desc != null && !ch2Desc.IsWritable);
                string f2CoolerPrefix = (useCpuFanLbl || st.IsDiscreteGpu) ? "Chassis Fan" : "RAM / NVMe Cooler";
                string f2ValTxt = !_hasDualFans ? "N/A" : (st.Fan2Rpm > 0 ? string.Format("{0} RPM", st.Fan2Rpm) : "-- RPM");
                string fan2PeakTxt = (_hasDualFans && _sessionStats.SampleCount > 0 && _sessionStats.MaxFan2Rpm > 0)
                    ? string.Format("▼{0} ~{1:0} ▲{2}", _sessionStats.MinFan2Rpm, _sessionStats.AvgFan2Rpm, _sessionStats.MaxFan2Rpm)
                    : "";
                string fan2Detail1 = !_hasDualFans
                    ? "Single-Fan Chassis"
                    : ((readOnlyMonitor || f2ReadOnlyChannel)
                        ? (f2ReadOnlyChannel ? "Protected Header • Motherboard Controlled" : "System Fan • Motherboard Controlled")
                        : (_emergencyThermalActive
                            ? (f2CoolerPrefix + " • Thermal Throttling")
                            : (biosAutoActive
                                ? (f2CoolerPrefix + " • BIOS Auto (Hands-Off)")
                                : (_sysManualOverride
                                    ? (f2CoolerPrefix + " • Manual Override")
                                    : (st.Fan2Manual == 0 ? (f2CoolerPrefix + " • BIOS Auto") : (f2CoolerPrefix + " • Active Curve"))))));
                string fan2Detail2 = !_hasDualFans ? "Disabled" : (readOnlyMonitor ? "Safe Read-Only Mode" : (f2ReadOnlyChannel ? "Read-Only (Protected)" : sysModeName));
                _fan2Tile.UpdateMetric(f2Title, f2ValTxt, tempFg, fan2PeakTxt, _pct2Label.Text, fan2Detail1, fan2Detail2,
                    _pct2Label.ForeColor, (!_hasDualFans || readOnlyMonitor || f2ReadOnlyChannel) ? dimText : tempFg,
                    !_hasDualFans ? "System Fan: Disabled" : string.Format("{0} Speed: {1} RPM", f2Title, st.Fan2Rpm));
            }

            // 9. Dedicated Extra Fan Readout Tiles (Row 3 in Advanced Mode — Fans 3..6 right after SYS FAN)
            int extraCount = (st.ExtraFans != null) ? Math.Min(4, st.ExtraFans.Length) : (_demoMode ? 0 : _visibleExtraFanCount);
            bool extraLayoutChanged = (extraCount != _visibleExtraFanCount);
            if (extraLayoutChanged)
            {
                _visibleExtraFanCount = extraCount;
                if (_curveCanvas != null && _curveCanvas.EditFanId > 2 + extraCount)
                    _curveCanvas.EditFanId = 1;
                ApplyFanLayoutMode();
                UpdateWideLayout();
            }

            for (int e = 0; e < _extraFanTiles.Length; e++)
            {
                TelemetryTileControl tile = _extraFanTiles[e];
                if (tile == null) continue;
                if (e < extraCount && st.ExtraFans != null)
                {
                    FanChannelReading ex = st.ExtraFans[e];
                    int fid = ex.FanId >= 3 ? ex.FanId : (3 + e);
                    string shortLbl = (!string.IsNullOrEmpty(ex.Label) ? ex.Label : string.Format("FAN {0}", fid)).ToUpperInvariant();
                    string heroVal = !ex.HasTachometer
                        ? string.Format("{0}% PWM", ex.DutyPct)
                        : (ex.Rpm > 0 ? string.Format("{0} RPM", ex.Rpm) : "-- RPM");
                    int minR = _sessionStats.GetMinExtraFanRpm(fid);
                    int maxR = _sessionStats.GetMaxExtraFanRpm(fid);
                    double avgR = _sessionStats.GetAvgExtraFanRpm(fid);
                    string peakTxt = !ex.HasTachometer
                        ? "PWM-Only (No Tach)"
                        : ((_sessionStats.SampleCount > 0 && maxR > 0 && minR < int.MaxValue)
                            ? string.Format("▼{0} ~{1:0} ▲{2}", minR, avgR, maxR)
                            : "");
                    bool isExManual = (_controller != null && _controller.IsExtraFanManual(fid));
                    FanCurveProfile exProf = (_controller != null ? _controller.GetExtraFanProfile(fid) : null) ?? _sysProfile;
                    string exModeName = exProf != null ? exProf.Name : sysModeName;
                    string exTag = ShortModeTag(exProf, exModeName);
                    string exSrcLbl;
                    int exSrcTemp = ResolveFanThermalTarget(fid, st, Math.Max(st.CpuTemp, st.GpuTemp), out exSrcLbl);
                    string exSrcTag = (!string.IsNullOrEmpty(exSrcLbl) && exSrcTemp > 0)
                        ? string.Format(" • {0} {1}{2}", exSrcLbl, TelemetrySessionStats.ToDisplayTemp(exSrcTemp, _useFahrenheit), tUnit)
                        : "";
                    string subTxt = readOnlyMonitor
                        ? "Read-Only"
                        : (_emergencyThermalActive
                            ? "100% (Throttling)"
                            : (biosAutoActive
                                ? "BIOS Auto"
                                : (isExManual
                                    ? string.Format("{0}% (Man)", ex.DutyPct)
                                    : (!ex.IsManual
                                        ? string.Format("Auto ({0}{1})", exTag, exSrcTag)
                                        : string.Format("{0}% ({1}{2})", ex.DutyPct, exTag, exSrcTag)))));
                    Color subCol = readOnlyMonitor ? dimText : (_emergencyThermalActive ? pal.Warning : (isExManual ? pal.Accent : pal.Success));
                    string roleName = (useCpuFanLbl && ex.Role == FanChannelRole.Aux)
                        ? (ex.IsWritable ? "Chassis Fan" : "Protected Header")
                        : FanChannelDescriptor.GetDefaultLabel(fid, ex.Role);
                    string detail1 = readOnlyMonitor
                        ? (roleName + " • Motherboard Controlled")
                        : (_emergencyThermalActive
                            ? (roleName + " • Thermal Throttling")
                            : (biosAutoActive
                                ? (roleName + " • BIOS Auto")
                                : (isExManual
                                    ? (roleName + " • Manual Override")
                                    : (!ex.IsManual
                                        ? (roleName + " • BIOS Auto")
                                        : (roleName + (!ex.HasTachometer ? " • PWM-Only Curve" : " • Active Curve"))))));
                    string detail2 = readOnlyMonitor ? "Safe Read-Only Mode" : exModeName;
                    tile.UpdateMetric(shortLbl, heroVal, tempFg, peakTxt, subTxt, detail1, detail2,
                        subCol, readOnlyMonitor ? dimText : tempFg,
                        string.Format("{0}: {1}", shortLbl, heroVal));

                    if (_extraFanSliderLabels[e] != null)
                    {
                        string slLbl = (!string.IsNullOrEmpty(ex.Label) ? ex.Label : string.Format("Fan {0}", fid)) + ":";
                        if (_extraFanSliderLabels[e].Text != slLbl) _extraFanSliderLabels[e].Text = slLbl;
                    }
                    if (_extraFanSliders[e] != null && !_extraFanSliders[e].Capture)
                    {
                        int targetSliderVal = isExManual ? Math.Max(0, Math.Min(100, ex.DutyPct)) : 0;
                        if (_extraFanSliders[e].Value != targetSliderVal)
                            _extraFanSliders[e].Value = targetSliderVal;
                        if (_extraFanSliderPcts[e] != null)
                        {
                            string nextPctTxt = isExManual ? string.Format("{0}%", targetSliderVal) : "Auto";
                            if (_extraFanSliderPcts[e].Text != nextPctTxt)
                                _extraFanSliderPcts[e].Text = nextPctTxt;
                        }
                    }
                }
            }

            // Dedicated readout tiles now cover up to 6 active fans in both Basic Mode and Advanced Mode;
            // only surface overflow fans (> 4 extra tiles) in the compact status-strip summary.
            if (_extraFansLabel != null)
            {
                if (st.ExtraFans != null && st.ExtraFans.Length > _extraFanTiles.Length)
                {
                    StringBuilder exSb = new StringBuilder();
                    StringBuilder tipSb = new StringBuilder();
                    bool anyWritable = false;
                    for (int i = _extraFanTiles.Length; i < st.ExtraFans.Length; i++)
                    {
                        FanChannelReading ex = st.ExtraFans[i];
                        if (i > _extraFanTiles.Length) exSb.Append("  |  ");
                        string shortLbl = !string.IsNullOrEmpty(ex.Label) ? ex.Label : string.Format("FAN {0}", ex.FanId);
                        if (!ex.HasTachometer)
                            exSb.AppendFormat("{0}: {1}% PWM", shortLbl, ex.DutyPct);
                        else
                            exSb.AppendFormat("{0}: {1} RPM", shortLbl, ex.Rpm);
                        if (ex.IsWritable && !readOnlyMonitor) anyWritable = true;
                        if (i > 0) tipSb.AppendLine("────────────────────────────────────────────");
                        tipSb.Append(st.FormatExtraFanTooltip(ex, _hw != null ? _hw.Profile : null));
                    }
                    _extraFansLabel.Text = exSb.ToString();
                    _extraFansLabel.ForeColor = anyWritable ? pal.Accent : dimText;
                    _extraFansLabel.Cursor = anyWritable ? Cursors.Hand : Cursors.Default;
                    _extraFansLabel.Visible = true;
                    if (_uiToolTip != null) _uiToolTip.SetToolTip(_extraFansLabel, tipSb.ToString());
                }
                else
                {
                    _extraFansLabel.Visible = false;
                    if (_pct2Label != null && _pct2Label.Width < S(248)) _pct2Label.Width = S(248);
                }
            }
        }

        private void ShowExtraFansQuickControlMenu()
        {
            if (IsReadOnlyMonitoringMode || _controller == null || _lastStatus.ExtraFans == null || _lastStatus.ExtraFans.Length == 0)
                return;

            ContextMenuStrip prevMenu = _extraFansMenu;
            ContextMenuStrip cms = new ContextMenuStrip();
            int added = 0;
            for (int i = 0; i < _lastStatus.ExtraFans.Length; i++)
            {
                FanChannelReading ex = _lastStatus.ExtraFans[i];
                if (!ex.IsWritable) continue;
                int targetFanId = ex.FanId;
                string label = !string.IsNullOrEmpty(ex.Label) ? ex.Label : string.Format("Aux Fan {0}", targetFanId);
                ToolStripMenuItem fanMenu = new ToolStripMenuItem(string.Format("{0} ({1})",
                    label,
                    ex.HasTachometer ? string.Format("{0} RPM • {1}%", ex.Rpm, ex.DutyPct) : string.Format("{0}% PWM", ex.DutyPct)));

                ToolStripMenuItem autoItem = new ToolStripMenuItem("Follow Curve / Auto", null, (s, e) =>
                {
                    _controller.ApplyManualFan(targetFanId, 0);
                    RefreshStatus();
                });
                autoItem.Checked = !_controller.IsExtraFanManual(targetFanId);
                fanMenu.DropDownItems.Add(autoItem);
                fanMenu.DropDownItems.Add(new ToolStripSeparator());

                int[] presets = new int[] { 30, 40, 50, 65, 80, 100 };
                for (int p = 0; p < presets.Length; p++)
                {
                    int duty = presets[p];
                    ToolStripMenuItem pItem = new ToolStripMenuItem(string.Format("Fixed {0}%", duty), null, (s, e) =>
                    {
                        _controller.ApplyManualFan(targetFanId, duty);
                        RefreshStatus();
                    });
                    pItem.Checked = _controller.IsExtraFanManual(targetFanId) && _controller.GetExtraFanManualPct(targetFanId) == duty;
                    fanMenu.DropDownItems.Add(pItem);
                }

                cms.Items.Add(fanMenu);
                added++;
            }

            if (added > 0 && _extraFansLabel != null)
            {
                _extraFansMenu = cms;
                SafeDisposeContextMenuDeferred(prevMenu);
                cms.Show(_extraFansLabel, new Point(0, _extraFansLabel.Height));
            }
            else
            {
                cms.Dispose();
            }
        }

        private void BuildUi()
        {
            _uiToolTip = new ToolTip
            {
                AutoPopDelay = 25000,
                InitialDelay = 120,
                ReshowDelay = 30,
                ShowAlways = true,
                OwnerDraw = true
            };
            _uiToolTip.Popup += OnToolTipPopup;
            _uiToolTip.Draw += OnToolTipDraw;

            // 0. Dedicated Top Header Row (Logo, Model Info, Drivers Menu, Theme Toggle)
            _headerLogoBox = new PictureBox
            {
                Location = new Point(10, 4),
                Size = new Size(84, 84),
                SizeMode = PictureBoxSizeMode.Zoom,
                Image = AppLogoRenderer.RenderConceptWithoutImpeller(1, 84),
                Cursor = Cursors.Hand
            };
            _headerLogoBox.Paint += OnHeaderLogoPaint;
            _headerLogoBox.Click += (s, e) => ShowAboutDialog();
            Controls.Add(_headerLogoBox);
            _uiToolTip.SetToolTip(_headerLogoBox,
                string.Format("{0} ({1})\r\nMiniFanControl v{2} — Click for About & Hardware Details",
                    _sysInfo.ProductName, _sysInfo.CpuName, APP_VERSION));

            string topHeaderTitle = _sysInfo != null && !string.IsNullOrEmpty(_sysInfo.GetCompactSummary())
                ? _sysInfo.GetCompactSummary()
                : "System Telemetry";
            _hwBadgeLabel = new Label
            {
                Text = topHeaderTitle,
                Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
                Location = new Point(102, 16),
                Size = new Size(566, 24),
                AutoEllipsis = true,
                Cursor = Cursors.Hand,
                UseMnemonic = false
            };
            _hwBadgeLabel.Click += (s, e) => ShowHardwareCompatibilityDialog();
            Controls.Add(_hwBadgeLabel);
            _uiToolTip.SetToolTip(_hwBadgeLabel,
                string.Format("{0} ({1})\r\nAPU: {2}\r\nActive EC Map: {3}\r\nClick for Hardware & Multi-Model Details",
                    _sysInfo.ProductName, _sysInfo.BaseBoard, _sysInfo.CpuName, _sysInfo.MatchedProfile.DisplayName));

            string initialDrv = NativeInpOut.ActiveDriverName;
            _hwSubLabel = new Label
            {
                Text = string.Format("EC: {0} • {1}", _sysInfo.MatchedProfile.DisplayName, initialDrv),
                Font = new Font("Segoe UI", 8.25f, FontStyle.Regular),
                Location = new Point(102, 49),
                Size = new Size(620, 20),
                AutoEllipsis = true,
                Cursor = Cursors.Hand,
                UseMnemonic = false
            };
            _hwSubLabel.Click += (s, e) => ShowHardwareCompatibilityDialog();
            Controls.Add(_hwSubLabel);
            _uiToolTip.SetToolTip(_hwSubLabel,
                string.Format("EC Map: {0}\r\nActive Driver: {1}\r\nSync: Global\\Access_EC Mutex • 64-bit\r\nClick for Hardware & Multi-Model Details",
                    _sysInfo.MatchedProfile.DisplayName, initialDrv));

            // Row 1 Right (y = 12): Basic/Advanced Toggle + Tools & Drivers + Theme Selector
            RebuildDriversMenu();

            _viewModeToggleBtn = new Button
            {
                Text = _basicDashboardMode ? "◉ Basic" : "✦ Advanced",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                Location = new Point(674, 12),
                Size = new Size(108, 28),
                Cursor = Cursors.Hand,
                UseMnemonic = false
            };
            _viewModeToggleBtn.FlatAppearance.BorderSize = 0;
            _viewModeToggleBtn.Click += (s, e) => SetBasicDashboardMode(!_basicDashboardMode, true);
            Controls.Add(_viewModeToggleBtn);
            _viewModeToggleBtn.BringToFront();
            _uiToolTip.SetToolTip(_viewModeToggleBtn,
                "Toggle Dashboard View Mode:\r\n• Basic Mode: Clean essentials (CPU + Fans), simplified curve view, and prominent Calibrate & Auto-Tune buttons.\r\n• Advanced Mode: Full sensor & FPS telemetry grid, Live Trend, Live Perf, OSD Studio, and manual PWM sliders.");

            _driversMenuBtn = new Button
            {
                Text = "Tools && Drivers ▾",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                Location = new Point(788, 12),
                Size = new Size(136, 28),
                Cursor = Cursors.Hand
            };
            _driversMenuBtn.FlatAppearance.BorderSize = 0;
            _driversMenuBtn.Click += (s, e) =>
            {
                if (_driversMenu == null || _driversMenu.IsDisposed)
                    _driversMenu = CreateDriversAndToolsMenu();
                _driversMenu.Show(_driversMenuBtn, new Point(0, _driversMenuBtn.Height));
            };
            Controls.Add(_driversMenuBtn);
            _driversMenuBtn.BringToFront();

            _themeToggleBtn = new Button
            {
                Text = GetThemeButtonLabel(),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.0f, FontStyle.Bold),
                Location = new Point(930, 12),
                Size = new Size(156, 28),
                Cursor = Cursors.Hand
            };
            _themeToggleBtn.FlatAppearance.BorderSize = 0;
            _themeToggleBtn.Click += (s, e) => ShowThemePickerMenu();
            Controls.Add(_themeToggleBtn);
            _themeToggleBtn.BringToFront();
            _uiToolTip.SetToolTip(_themeToggleBtn, "Pick UI theme (System, Dark, AMD Radeon, Afterburner, Light, Xmas Edition)");

            // Row 2 Right (y = 46): Explicit Power Mode Switcher — BIOS EC 0x31/0x32 on EC boards, or native Windows Power Mode on Super I/O boards
            bool readOnlyMonitor = IsReadOnlyMonitoringMode;
            bool usesWinPower = (!readOnlyMonitor && !_demoMode && _hw != null && _hw.IsSuperIoControlled && WindowsPowerMode.IsSupported());
            bool showBiosPowerBar = !readOnlyMonitor && (_demoMode || _hw == null || !_hw.IsSuperIoControlled || usesWinPower);
            if (!showBiosPowerBar)
            {
                _hwSubLabel.Size = new Size(678, 20);
            }
            string biosPowerTip = GetPowerBarTooltip(usesWinPower);
            _biosPowerLabel = new Label
            {
                Text = usesWinPower ? "Power:" : "BIOS:",
                Font = new Font("Segoe UI", 8.0f, FontStyle.Bold),
                Location = new Point(726, 51),
                Size = new Size(54, 18),
                TextAlign = ContentAlignment.MiddleRight,
                Visible = showBiosPowerBar,
                UseMnemonic = false
            };
            Controls.Add(_biosPowerLabel);
            _biosPowerLabel.BringToFront();
            _uiToolTip.SetToolTip(_biosPowerLabel, biosPowerTip);

            int[] biosOrder = new int[] { 2, 0, 1 }; // Visual order: Silent | Balanced | Perf
            string[] biosLabels = new string[] { "⚖ Balanced", "⚡ Perf", "🌙 Silent" };
            int[] biosWidths = new int[] { 108, 94, 92 };
            int biosX = 784;
            for (int k = 0; k < biosOrder.Length; k++)
            {
                int code = biosOrder[k];
                int w = biosWidths[code];
                Button b = new Button
                {
                    Text = biosLabels[code],
                    FlatStyle = FlatStyle.Flat,
                    Font = BiosModeFontRegular,
                    Location = new Point(biosX, 46),
                    Size = new Size(w, 28),
                    Padding = new Padding(0),
                    Cursor = Cursors.Hand,
                    Visible = showBiosPowerBar,
                    UseMnemonic = false
                };
                b.FlatAppearance.BorderSize = 0;
                b.Click += (s, e) => ApplyBiosPowerMode(code);
                Controls.Add(b);
                b.BringToFront();
                _uiToolTip.SetToolTip(b, biosPowerTip);
                _biosModeButtons[code] = b;
                biosX += w + 4;
            }

            // 1. Hardware & Live Telemetry Section (top = 90, card = 110..364, height = 254; collapses to 144 in Basic Mode)
            Panel statusCard = CreateSectionCard("System Telemetry & Live Hardware Sensors", 90, 254);
            _statusCardPanel = statusCard;

            const int boxW = 257;
            const int boxH = 108;
            const int boxGapX = 6;
            const int row1Y = 6;
            const int row2Y = 119;

            bool isIt5570eEc = (_hw == null || _hw.SuperIoBaseAddr == 0);
            string cpuTip = isIt5570eEc
                ? "APU / CPU Package Temperature (EC Register 0x70 • Tctl/Tdie)\r\n" +
                  "• Thermal Throttling Protection: Boosts both fans to 100% at ≥90°C and holds until ≤75°C (15°C cooldown hysteresis).\r\n" +
                  "• BIOS Power Modes (EC 0x31/0x32): Silent, Balanced (~47–53W), and Performance (~59W+) are the native BIOS TDP presets.\r\n" +
                  "• EC Slew-Rate Limiting: IT5570E firmware ramps fan speed smoothly (~4–5%/s, ~15–20s to max) in both BIOS Auto and Custom Curves.\r\n" +
                  "• Tip: Use the BIOS Power bar at the top (Silent / Balanced / Perf) to change TDP independently of any Custom Fan Curve.\r\n" +
                  "Left-click to highlight CPU Trend • Click again to open APU Fan curve • Right-click to reset peaks."
                : "APU / CPU Package Temperature (Tctl/Tdie)\r\n" +
                  "• Thermal Throttling Protection: Boosts both fans to 100% at ≥90°C and holds until ≤75°C (15°C cooldown hysteresis).\r\n" +
                  "Left-click to highlight CPU Trend • Click again to open APU Fan curve • Right-click to reset peaks.";

            // Row 1 (Core Silicon & Memory/Storage): CPU | iGPU | RAM | NVMe
            _cpuTile = CreateTelemetryTile(statusCard, 1, "CPU", "--°C", false,
                12, row1Y, boxW, boxH,
                "CPU Temperature", "Press Enter or Space to toggle CPU trend highlight on the live graph.",
                cpuTip, () => _sessionStats.CpuHistory);

            _gpuTile = CreateTelemetryTile(statusCard, 2, "iGPU", "--°C", false,
                12 + (boxW + boxGapX) * 1, row1Y, boxW, boxH,
                "iGPU Temperature", "Press Enter or Space to toggle iGPU trend highlight on the live graph.",
                "Integrated Radeon Graphics Temperature (AMD ADL2 PMLog GFX/SoC Sensor)\r\nLeft-click to highlight iGPU Trend • Click again to open APU Fan curve • Right-click to reset peaks.",
                () => _sessionStats.GpuHistory);

            _ramTile = CreateTelemetryTile(statusCard, 7, "RAM (DDR5)", "--°C", false,
                12 + (boxW + boxGapX) * 2, row1Y, boxW, boxH,
                "RAM Temperature and Power", "Press Enter or Space to toggle RAM trend highlight on the live graph.",
                "DDR5 Memory Temperature, Dual-Stick Delta, Capacity & Speed\r\nLeft-click to highlight RAM Trend • Click again to open Sys Fan curve • Right-click to reset peaks.",
                () => _sessionStats.RamTempHistory.Count > 0 ? _sessionStats.RamTempHistory : _sessionStats.RamPowerHistory,
                () => _sessionStats.RamTempHistory.Count == 0);

            _nvmeTile = CreateTelemetryTile(statusCard, 6, "NVMe", "--°C", false,
                12 + (boxW + boxGapX) * 3, row1Y, boxW, boxH,
                "NVMe SSD Temperature", "Press Enter or Space to toggle NVMe trend highlight on the live graph.",
                "NVMe Storage Temperature, Health, Power & I/O Throughput\r\nLeft-click to highlight NVMe Trend • Click again to open Sys Fan curve • Right-click to reset peaks.",
                () => _sessionStats.NvmeHistory);

            // Row 2 (Power, Platform & Frame Performance): Power | Chassis | FPS
            _pwrTile = CreateTelemetryTile(statusCard, 3, "POWER", "--W", false,
                12, row2Y, boxW, boxH,
                "APU Package Power", "Press Enter or Space to toggle APU Power trend highlight on the live graph.",
                "APU Package Power (CPU + iGPU + SoC Telemetry & VRM Limits)\r\nLeft-click to highlight Power Trend on the big graph • Right-click to reset peaks.",
                () => _sessionStats.PowerHistory);

            _ambientTile = CreateTelemetryTile(statusCard, 9, "CHASSIS", "--°C", false,
                12 + (boxW + boxGapX) * 1, row2Y, boxW, boxH,
                "Chassis Ambient Temperature", "Press Enter or Space to toggle Chassis Ambient trend highlight on the live graph.",
                "Motherboard Chassis Ambient, Chipset (PCH) & VRM Temperature\r\nLeft-click to toggle Live Trend • Right-click to reset peaks.",
                () => _sessionStats.AmbientHistory);

            _fpsTile = CreateTelemetryTile(statusCard, 15, "FPS", "-- FPS", false,
                12 + (boxW + boxGapX) * 2, row2Y, boxW, boxH,
                "Live Frame Rate", "Press Enter or Space to toggle between Live Performance and Live Trend graphs.",
                "Live Frame Rate (FPS), Frametime, 1%/0.1% Lows & Latency (RTSS / Native ETW)\r\nLeft-click to toggle Live Perf / Live Trend • Right-click to reset peaks.",
                () => _sessionStats.FpsHistory);

            _fan1Tile = CreateTelemetryTile(statusCard, 4, "APU FAN", "-- RPM", true,
                12, 232, boxW, boxH,
                "APU Fan Speed", "Press Enter or Space to toggle APU Fan speed trend highlight on the live graph.",
                "APU / CPU Fan Tachometer & Active Duty\r\nLeft-click to highlight APU Fan • Click again to open APU Fan curve • Right-click to reset peaks.",
                () => _sessionStats.Fan1RpmHistory);

            _fan2Tile = CreateTelemetryTile(statusCard, 5, "SYS FAN", "-- RPM", true,
                12 + (boxW + boxGapX) * 1, 232, boxW, boxH,
                "System Fan Speed", "Press Enter or Space to toggle System Fan speed trend highlight on the live graph.",
                "System RAM / NVMe Fan Tachometer & Active Duty\r\nLeft-click to highlight Sys Fan • Click again to open Sys Fan curve • Right-click to reset peaks.",
                () => _sessionStats.Fan2RpmHistory);

            // Adaptive Extra Fans 3..6 (laid out dynamically alongside CPU/Sys fans by ApplyFanLayoutMode)
            const int row3Y = 232;
            for (int e = 0; e < 4; e++)
            {
                int fanId = 3 + e;
                int metricKind = 10 + e;
                TelemetryTileControl exTile = CreateTelemetryTile(statusCard, metricKind, string.Format("FAN {0}", fanId), "-- RPM", true,
                    12 + (boxW + boxGapX) * e, row3Y, boxW, boxH,
                    string.Format("Extra Fan {0} Speed", fanId),
                    string.Format("Press Enter or Space to toggle Fan {0} speed trend highlight on the live graph.", fanId),
                    string.Format("Extra NAS Fan {0} Tachometer & Active Duty\r\nLeft-click to highlight on Live Trend • Click again to open its Tuning Tab.", fanId),
                    () => _sessionStats.GetExtraFanHasTach(fanId)
                        ? _sessionStats.GetExtraFanRpmHistory(fanId)
                        : _sessionStats.GetExtraFanDutyHistory(fanId));
                exTile.Visible = false;
                _extraFanTiles[e] = exTile;
            }

            _telemetryTiles = new[]
            {
                _cpuTile, _gpuTile, _ramTile, _nvmeTile,
                _pwrTile, _ambientTile, _fpsTile, _fan1Tile, _fan2Tile,
                _extraFanTiles[0], _extraFanTiles[1], _extraFanTiles[2], _extraFanTiles[3]
            };

            // Row 3: Active Fan Modes & Duty Status
            Label modeStaticLbl = AddStaticLabel(statusCard, "Mode:", 12, 231, 52, 19);
            modeStaticLbl.Font = new Font("Segoe UI", 8.75f, FontStyle.Regular);
            _statusModeStaticLbl = modeStaticLbl;
            _modeLabel = new Label
            {
                Text = "--",
                Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
                Location = new Point(62, 231),
                Size = new Size(266, 19),
                AutoEllipsis = true
            };
            statusCard.Controls.Add(_modeLabel);

            Label apuStaticLbl = AddStaticLabel(statusCard, "APU Fan:", 332, 231, 68, 19);
            apuStaticLbl.Font = new Font("Segoe UI", 8.75f, FontStyle.Regular);
            _statusApuStaticLbl = apuStaticLbl;
            _pct1Label = new Label
            {
                Text = "--",
                Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
                Location = new Point(400, 231),
                Size = new Size(226, 19),
                AutoEllipsis = true
            };
            statusCard.Controls.Add(_pct1Label);

            Label sysStaticLbl = AddStaticLabel(statusCard, "Sys Fan:", 630, 231, 84, 19);
            sysStaticLbl.Font = new Font("Segoe UI", 8.75f, FontStyle.Regular);
            _statusSysStaticLbl = sysStaticLbl;
            _pct2Label = new Label
            {
                Text = "--",
                Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
                Location = new Point(716, 231),
                Size = new Size(340, 19),
                AutoEllipsis = true
            };
            statusCard.Controls.Add(_pct2Label);

            _extraFansLabel = new Label
            {
                Text = "",
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                Location = new Point(840, 231),
                Size = new Size(222, 19),
                AutoEllipsis = true,
                Visible = false,
                TextAlign = ContentAlignment.MiddleRight
            };
            _extraFansLabel.Click += (s, e) => ShowExtraFansQuickControlMenu();
            statusCard.Controls.Add(_extraFansLabel);

            // 2. Modes & Fan Curve Section (top = 370, card = 390..756, height = 366; shifts up in Basic Mode)
            Panel modeCard = CreateSectionCard("Modes, Fan Curves & Live Telemetry Graph", 370, 366);
            _modeCardPanel = modeCard;
            _modeHeaderLabel = _sectionHeaders.Count > 0 ? _sectionHeaders[_sectionHeaders.Count - 1] : null;

            // Row 1 (y=8): Tab Selector Row — flush-aligned across x=8..1064 (5 × 208px with 4px gaps)
            _tabLiveGraphBtn = new Button
            {
                Text = "● Live Trend",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.75f, FontStyle.Regular),
                Location = new Point(8, 8),
                Size = new Size(208, 28),
                Cursor = Cursors.Hand
            };
            _tabLiveGraphBtn.FlatAppearance.BorderSize = 0;
            _tabLiveGraphBtn.Click += (s, e) =>
            {
                SetGraphViewMode(true, false, _highlightedMetric > 0 ? _highlightedMetric : 1);
            };
            modeCard.Controls.Add(_tabLiveGraphBtn);

            _tabPerfGraphBtn = new Button
            {
                Text = "● Live Perf",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.75f, FontStyle.Regular),
                Location = new Point(220, 8),
                Size = new Size(208, 28),
                Cursor = Cursors.Hand
            };
            _tabPerfGraphBtn.FlatAppearance.BorderSize = 0;
            _tabPerfGraphBtn.Click += (s, e) =>
            {
                SetGraphViewMode(false, true, false, 0);
            };
            modeCard.Controls.Add(_tabPerfGraphBtn);

            _tabSensorsBtn = new Button
            {
                Text = "● Sensors",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.75f, FontStyle.Regular),
                Location = new Point(358, 8),
                Size = new Size(170, 28),
                Cursor = Cursors.Hand,
                UseMnemonic = false
            };
            _tabSensorsBtn.FlatAppearance.BorderSize = 0;
            _tabSensorsBtn.Click += (s, e) =>
            {
                SetGraphViewMode(false, false, true, 0);
            };
            modeCard.Controls.Add(_tabSensorsBtn);
            _uiToolTip.SetToolTip(_tabSensorsBtn,
                "HWiNFO64-style live sensor table (Current / Min / Max / Avg) with Simple & Full views, search filter, and detachable Pop-Out window.");

            _tabApuCurveBtn = new Button
            {
                Text = "● APU Fan: Balanced",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
                Location = new Point(432, 8),
                Size = new Size(208, 28),
                Cursor = Cursors.Hand
            };
            _tabApuCurveBtn.FlatAppearance.BorderSize = 0;
            _tabApuCurveBtn.Click += (s, e) =>
            {
                _curveCanvas.EditSysFan = false;
                SetGraphViewMode(false, false, 0);
                PopulateCustomCombo();
                _curveCanvas.Invalidate();
            };
            modeCard.Controls.Add(_tabApuCurveBtn);

            _tabSysCurveBtn = new Button
            {
                Text = "● Sys Fan: Balanced",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.75f, FontStyle.Regular),
                Location = new Point(644, 8),
                Size = new Size(208, 28),
                Cursor = Cursors.Hand
            };
            _tabSysCurveBtn.FlatAppearance.BorderSize = 0;
            _tabSysCurveBtn.Click += (s, e) =>
            {
                _curveCanvas.EditFanId = 2;
                SetGraphViewMode(false, false, 0);
                PopulateCustomCombo();
                _curveCanvas.Invalidate();
            };
            modeCard.Controls.Add(_tabSysCurveBtn);

            for (int e = 0; e < 4; e++)
            {
                int targetFid = 3 + e;
                Button exTab = new Button
                {
                    Text = string.Format("● Fan {0}: Bal", targetFid),
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                    Location = new Point(644, 8),
                    Size = new Size(140, 28),
                    Cursor = Cursors.Hand,
                    Visible = false,
                    UseMnemonic = false
                };
                exTab.FlatAppearance.BorderSize = 0;
                exTab.Click += (s, args) =>
                {
                    _curveCanvas.EditFanId = targetFid;
                    if (_controller != null) _curveCanvas.ActiveExtraProfile = _controller.GetExtraFanProfile(targetFid);
                    SetGraphViewMode(false, false, 0);
                    PopulateCustomCombo();
                    _curveCanvas.Invalidate();
                };
                modeCard.Controls.Add(exTab);
                _tabExtraCurveBtns[e] = exTab;
            }

            _tabOsdConfigBtn = new Button
            {
                Text = "● OSD Studio",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.75f, FontStyle.Regular),
                Location = new Point(856, 8),
                Size = new Size(208, 28),
                Cursor = Cursors.Hand
            };
            _tabOsdConfigBtn.FlatAppearance.BorderSize = 0;
            _tabOsdConfigBtn.Click += (s, e) =>
            {
                SetOsdConfigViewMode(!_showingOsdConfig);
            };
            modeCard.Controls.Add(_tabOsdConfigBtn);

            _basicCalibrateBtn = new Button
            {
                Text = "🎯 Calibrate Fans (3-Pass)",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
                Location = new Point(748, 8),
                Size = new Size(316, 28),
                Cursor = Cursors.Hand,
                Visible = false,
                UseMnemonic = false
            };
            _basicCalibrateBtn.FlatAppearance.BorderSize = 0;
            _basicCalibrateBtn.Click += (s, e) => RunGuiFanCalibration();
            modeCard.Controls.Add(_basicCalibrateBtn);
            _uiToolTip.SetToolTip(_basicCalibrateBtn,
                "Runs the 3-pass Fan Calibration Wizard to measure your fans' exact minimum spin-up PWM floor.\r\n⚠ Fans drop to 0 RPM briefly during calibration — run when idle with no heavy load.");

            // Row 2 (y=42): Built-in Mode Buttons for the currently selected fan tab — flush-aligned to x=8..1064
            string[] modeTitles = { "⚖ Balanced", "⚡ Performance", "🌙 Silent", "🤖 AI Workload" };
            for (int i = 0; i < 4; i++)
            {
                int code = i;
                Button btn = new Button
                {
                    Text = modeTitles[i],
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 9f, FontStyle.Regular),
                    Location = new Point(8 + i * 266, 42),
                    Size = new Size(258, 30),
                    Padding = new Padding(0),
                    Cursor = Cursors.Hand
                };
                btn.FlatAppearance.BorderSize = 0;
                btn.Click += (s, e) => ApplyMode(code);
                modeCard.Controls.Add(btn);
                _modeButtons[i] = btn;
            }

            // Row 3 (y=76): Per-Fan Temp Target + Custom Modes & 1-Click JSON Import/Export Row — flush-aligned to x=8..1064
            _fanTargetLabel = AddStaticLabel(modeCard, "Target:", 8, 79, 58, 22);

            _fanTargetCombo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 8.75f, FontStyle.Regular),
                Location = new Point(68, 77),
                Size = new Size(144, 24)
            };
            Win11VisualStyle.EnableThemedComboBox(_fanTargetCombo, () => CurrentPalette);
            _fanTargetCombo.SelectedIndexChanged += OnFanTargetComboSelected;
            modeCard.Controls.Add(_fanTargetCombo);
            _uiToolTip.SetToolTip(_fanTargetCombo,
                "Choose which temperature sensor drives the selected fan's curve (CPU, GPU, CPU/GPU Max, Chassis Ambient, VRM/Chipset, RAM, NVMe, or Storage).\r\nSaved independently per fan tab.");

            _customLabel = AddStaticLabel(modeCard, "Custom:", 218, 79, 68, 22);

            _customModeCombo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 9f, FontStyle.Regular),
                Location = new Point(288, 77),
                Size = new Size(228, 24)
            };
            Win11VisualStyle.EnableThemedComboBox(_customModeCombo, () => CurrentPalette);
            _customModeCombo.SelectedIndexChanged += OnCustomComboSelected;
            modeCard.Controls.Add(_customModeCombo);

            _activateCustomBtn = new Button
            {
                Text = "Use Curve",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Location = new Point(522, 76),
                Size = new Size(84, 26),
                Cursor = Cursors.Hand
            };
            _activateCustomBtn.FlatAppearance.BorderSize = 0;
            _activateCustomBtn.Click += (s, e) =>
            {
                int idx = _customModeCombo.SelectedIndex;
                if (idx >= 0 && idx < _customProfiles.Count)
                {
                    ActivateCustomProfile(_customProfiles[idx]);
                }
            };
            modeCard.Controls.Add(_activateCustomBtn);

            _autoTuneCustomBtn = new Button
            {
                Text = "✨ Auto-Tune",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Location = new Point(612, 76),
                Size = new Size(114, 26),
                Cursor = Cursors.Hand
            };
            _autoTuneCustomBtn.FlatAppearance.BorderSize = 0;
            _autoTuneCustomBtn.Click += (s, e) => RunAutoTuneCurveInteractive(this, false);
            modeCard.Controls.Add(_autoTuneCustomBtn);
            _uiToolTip.SetToolTip(_autoTuneCustomBtn,
                "Synthesizes an optimal 5-point fan curve for the selected fan tab tailored to its calibrated anti-stall floor,\r\nobserved idle baseline (anti-hunting), and active power envelope.\r\n⚠ Best run when your PC is idle with no heavy workloads running.");

            _addCustomBtn = new Button
            {
                Text = "+ New",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Location = new Point(732, 76),
                Size = new Size(68, 26),
                Cursor = Cursors.Hand
            };
            _addCustomBtn.FlatAppearance.BorderSize = 0;
            _addCustomBtn.Click += (s, e) => PromptCreateCustomMode();
            modeCard.Controls.Add(_addCustomBtn);

            _importCurveBtn = new Button
            {
                Text = "⬇ Import",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Location = new Point(806, 76),
                Size = new Size(88, 26),
                Cursor = Cursors.Hand,
                UseMnemonic = false
            };
            _importCurveBtn.FlatAppearance.BorderSize = 0;
            _importCurveBtn.Click += (s, e) => ImportCurveFromJsonFile();
            modeCard.Controls.Add(_importCurveBtn);
            _uiToolTip.SetToolTip(_importCurveBtn,
                "Import a shared versioned MiniFanControl curve (.json) file.\r\nAutomatically validates schema and clamps non-zero points to your local calibrated anti-stall floor.");

            _exportCurveBtn = new Button
            {
                Text = "⬆ Export",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Location = new Point(900, 76),
                Size = new Size(88, 26),
                Cursor = Cursors.Hand,
                UseMnemonic = false
            };
            _exportCurveBtn.FlatAppearance.BorderSize = 0;
            _exportCurveBtn.Click += (s, e) => ExportCurveToJsonFile();
            modeCard.Controls.Add(_exportCurveBtn);
            _uiToolTip.SetToolTip(_exportCurveBtn,
                "Export the active APU + Sys fan curve to a versioned .json file (includes hardware & calibration metadata for community sharing).");

            _deleteCustomBtn = new Button
            {
                Text = "Del",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                Location = new Point(994, 76),
                Size = new Size(70, 26),
                Cursor = Cursors.Hand
            };
            _deleteCustomBtn.FlatAppearance.BorderSize = 0;
            _deleteCustomBtn.Click += (s, e) => DeleteSelectedCustomMode();
            modeCard.Controls.Add(_deleteCustomBtn);

            // Row 4 (y=106): Interactive Fan Curve Graph + Combined Live Telemetry Graph (1056 x 234)
            _curveCanvas = new FanCurveCanvas
            {
                Location = new Point(8, 106),
                Size = new Size(1056, 234),
                ApuProfile = _apuProfile,
                SysProfile = _sysProfile
            };
            _curveCanvas.BuiltInCurveDragStarted += (s, e) =>
            {
                FanCurveProfile curProf = _curveCanvas.GetActiveProfile();
                if (curProf != null && curProf.IsBuiltIn)
                {
                    string customName = curProf.Name + " Custom";
                    FanCurveProfile existing = null;
                    foreach (FanCurveProfile cp in _customProfiles)
                    {
                        if (cp.Name.Equals(customName, StringComparison.OrdinalIgnoreCase))
                        {
                            existing = cp;
                            break;
                        }
                    }
                    if (existing == null)
                    {
                        existing = curProf.CloneAsCustom(customName);
                        _customProfiles.Add(existing);
                    }
                    else
                    {
                        existing.SetPointsForFan(_curveCanvas.EditFanId, FanCurveProfile.ClonePoints(curProf.GetPointsForFan(_curveCanvas.EditFanId)));
                    }
                    if (_curveCanvas.EditFanId >= 3)
                    {
                        if (_controller != null) _controller.SetExtraFanProfile(_curveCanvas.EditFanId, existing);
                        _curveCanvas.ActiveExtraProfile = existing;
                    }
                    else if (_curveCanvas.EditSysFan)
                    {
                        if (_controller != null) _controller.SetProfileTarget(existing, true);
                        _curveCanvas.SysProfile = _sysProfile;
                    }
                    else
                    {
                        if (_controller != null) _controller.SetProfileTarget(existing, false);
                        _curveCanvas.ApuProfile = _apuProfile;
                    }
                    PopulateCustomCombo();
                }
            };
            _curveCanvas.CurveModified += (s, e) =>
            {
                if (_controller != null)
                {
                    if (_curveCanvas.EditFanId >= 3)
                    {
                        FanCurveProfile exProf = _curveCanvas.ActiveExtraProfile ?? _controller.GetExtraFanProfile(_curveCanvas.EditFanId);
                        if (exProf != null)
                            _controller.SetExtraFanProfile(_curveCanvas.EditFanId, exProf);
                    }
                    else
                    {
                        _controller.SetProfileTarget(_curveCanvas.EditSysFan ? _sysProfile : _apuProfile, _curveCanvas.EditSysFan);
                    }
                }
                SaveSettings();
                UpdateCurveTabStyles();
                UpdateModeButtonStyles(_lastSelectedModeCode);
                UpdateCurveHint();
                RefreshStatus();
            };
            modeCard.Controls.Add(_curveCanvas);

            _liveCanvas = new LiveTelemetryCanvas
            {
                Location = new Point(8, 42),
                Size = new Size(1056, 408),
                Stats = _sessionStats,
                HasDualFans = _hasDualFans,
                ShowCpu = _osd.TrendCpu,
                ShowGpu = _osd.TrendGpu,
                ShowRam = _osd.TrendRam,
                ShowNvme = _osd.TrendNvme,
                ShowPower = _osd.TrendPower,
                ShowAmbient = _osd.TrendAmbient,
                ShowApuRpm = _osd.TrendApuFan,
                ShowSysRpm = _osd.TrendSysFan,
                Visible = false
            };
            _liveCanvas.ResetPeaksRequested += (s, e) => ResetSessionPeaks();
            _liveCanvas.PopOutToggleRequested += (s, e) => ToggleLiveTrendPopOut();
            _liveCanvas.HighlightMetricChanged += (s, e) =>
            {
                _highlightedMetric = _liveCanvas.HighlightMetric;
                UpdateCurveHint();
                InvalidateAllMetricBoxes();
            };
            _liveCanvas.TrendVisibilityChanged += (s, e) =>
            {
                _osd.TrendCpu = _liveCanvas.ShowCpu;
                _osd.TrendGpu = _liveCanvas.ShowGpu;
                _osd.TrendRam = _liveCanvas.ShowRam;
                _osd.TrendNvme = _liveCanvas.ShowNvme;
                _osd.TrendPower = _liveCanvas.ShowPower;
                _osd.TrendAmbient = _liveCanvas.ShowAmbient;
                _osd.TrendApuFan = _liveCanvas.ShowApuRpm;
                _osd.TrendSysFan = _liveCanvas.ShowSysRpm;
                SyncOverlayFromStudio();
            };
            modeCard.Controls.Add(_liveCanvas);

            _perfCanvas = new LivePerformanceCanvas
            {
                Location = new Point(8, 42),
                Size = new Size(1056, 408),
                Stats = _sessionStats,
                Status = _lastStatus,
                Visible = false
            };
            _perfCanvas.ResetPeaksRequested += (s, e) => ResetSessionPeaks();
            _perfCanvas.PopOutToggleRequested += (s, e) => ToggleLivePerfPopOut();
            modeCard.Controls.Add(_perfCanvas);

            _sensorsTable = new LiveSensorsTableControl
            {
                Location = new Point(8, 42),
                Size = new Size(1056, 408),
                PaletteProvider = () => CurrentPalette,
                SimpleView = _basicDashboardMode,
                Visible = false
            };
            _sensorsTable.ResetPeaksRequested += (s, e) => ResetSessionPeaks();
            _sensorsTable.PopOutToggleRequested += (s, e) => ToggleSensorsPopOut();
            modeCard.Controls.Add(_sensorsTable);

            // OSD Overlay Configuration Studio Panel (self-contained OsdStudioControl inside modeCard)
            _osdConfigPanel = CreateOsdStudioControl();
            _osdConfigPanel.Location = new Point(8, 41);
            _osdConfigPanel.Size = new Size(1056, 409);
            _osdConfigPanel.Visible = false;
            modeCard.Controls.Add(_osdConfigPanel);

            _curveHintLabel = new Label
            {
                Text = "",
                Font = new Font("Segoe UI", 8.25f, FontStyle.Regular),
                Location = new Point(8, 344),
                Size = new Size(1056, 18),
                TextAlign = ContentAlignment.MiddleCenter
            };
            modeCard.Controls.Add(_curveHintLabel);

            // 3. Manual Fan Control Section (top = 736, card = 756..840, height = 84)
            Panel fanCard = CreateSectionCard("Manual Fan Control", 736, 84);
            _fanCardPanel = fanCard;
            _manualFanHeaderLabel = _sectionHeaders.Count > 0 ? _sectionHeaders[_sectionHeaders.Count - 1] : null;

            _calibBadgeLabel = new Label
            {
                Text = "",
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                Location = new Point(544, 734),
                Size = new Size(540, 18),
                TextAlign = ContentAlignment.MiddleRight,
                Cursor = Cursors.Hand
            };
            _calibBadgeLabel.Click += (s, e) => RunGuiFanCalibration();
            Controls.Add(_calibBadgeLabel);
            _calibBadgeLabel.BringToFront();
            _uiToolTip.SetToolTip(_calibBadgeLabel,
                "Shows when your fans were last calibrated and their minimum anti-stall PWM %.\r\nClick to run the 3-pass real-time Fan Calibration Wizard.\r\n⚠ Fans drop to 0 RPM briefly during calibration — run when idle with no heavy load.");

            _fan1SliderStaticLbl = AddStaticLabel(fanCard, "APU / CPU Fan:", 12, 10, 118, 24);
            _fan1Slider = new ModernSlider
            {
                Minimum = 0,
                Maximum = 100,
                ZeroLabel = "Auto",
                UnitSuffix = "%",
                FloorThreshold = FanCurveProfile.ApuMinSpinPct,
                PaletteProvider = () => CurrentPalette,
                Location = new Point(134, 6),
                Size = new Size(758, 32),
                AccessibleName = "APU / CPU Fan Manual Speed Percentage (0 equals Auto)"
            };
            _fan1Slider.Scroll += (s, e) =>
            {
                int v = _fan1Slider.Value;
                _fan1SliderPct.Text = v == 0 ? "Auto" : string.Format("{0}%", v);
            };
            _fan1Slider.ValueCommitted += (s, e) =>
            {
                int v = _fan1Slider.Value;
                _fan1SliderPct.Text = v == 0 ? "Auto" : string.Format("{0}%", v);
                ApplyFan(1, v);
            };
            _uiToolTip.SetToolTip(_fan1Slider,
                "Drag, scroll mouse wheel, or use Arrow keys to set manual APU fan speed (0 = Auto).\r\nAmber rail marker indicates your calibrated Anti-Stall Minimum Spin Floor.");
            fanCard.Controls.Add(_fan1Slider);

            _fan1SliderPct = new Label
            {
                Text = "Auto",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Location = new Point(898, 10),
                Size = new Size(72, 24),
                TextAlign = ContentAlignment.MiddleCenter
            };
            fanCard.Controls.Add(_fan1SliderPct);

            _fan1AutoBtn = new Button
            {
                Text = "Auto",
                FlatStyle = FlatStyle.Flat,
                Location = new Point(978, 8),
                Size = new Size(86, 26),
                Cursor = Cursors.Hand
            };
            _fan1AutoBtn.FlatAppearance.BorderSize = 0;
            _fan1AutoBtn.Click += (s, e) => ApplyFan(1, 0);
            fanCard.Controls.Add(_fan1AutoBtn);

            _fan2SliderStaticLbl = AddStaticLabel(fanCard, "Sys / RAM Fan:", 12, 46, 118, 24);
            _fan2Slider = new ModernSlider
            {
                Minimum = 0,
                Maximum = 100,
                ZeroLabel = "Auto",
                UnitSuffix = "%",
                FloorThreshold = FanCurveProfile.SysMinSpinPct,
                PaletteProvider = () => CurrentPalette,
                Location = new Point(134, 42),
                Size = new Size(758, 32),
                AccessibleName = "System / RAM Fan Manual Speed Percentage (0 equals Auto)"
            };
            _fan2Slider.Scroll += (s, e) =>
            {
                int v = _fan2Slider.Value;
                _fan2SliderPct.Text = v == 0 ? "Auto" : string.Format("{0}%", v);
            };
            _fan2Slider.ValueCommitted += (s, e) =>
            {
                int v = _fan2Slider.Value;
                _fan2SliderPct.Text = v == 0 ? "Auto" : string.Format("{0}%", v);
                ApplyFan(2, v);
            };
            _uiToolTip.SetToolTip(_fan2Slider,
                "Drag, scroll mouse wheel, or use Arrow keys to set manual System RAM/NVMe fan speed (0 = Auto).\r\nAmber rail marker indicates your calibrated Anti-Stall Minimum Spin Floor.");
            fanCard.Controls.Add(_fan2Slider);

            _fan2SliderPct = new Label
            {
                Text = "Auto",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Location = new Point(898, 46),
                Size = new Size(72, 24),
                TextAlign = ContentAlignment.MiddleCenter
            };
            fanCard.Controls.Add(_fan2SliderPct);

            _fan2AutoBtn = new Button
            {
                Text = "Auto",
                FlatStyle = FlatStyle.Flat,
                Location = new Point(978, 44),
                Size = new Size(86, 26),
                Cursor = Cursors.Hand
            };
            _fan2AutoBtn.FlatAppearance.BorderSize = 0;
            _fan2AutoBtn.Click += (s, e) => ApplyFan(2, 0);
            fanCard.Controls.Add(_fan2AutoBtn);

            // Adaptive Extra NAS Fan Manual Sliders (Fans 3..6 in clean 2-column rows; hidden on 1-2 fan systems)
            for (int e = 0; e < 4; e++)
            {
                int targetFid = 3 + e;
                int exIdx = e;
                int row = e / 2;
                int col = e % 2;
                int baseX = col == 0 ? 12 : 548;
                int baseY = 82 + row * 34;

                Label exLbl = AddStaticLabel(fanCard, string.Format("Fan {0}:", targetFid), baseX, baseY + 4, 96, 22);
                exLbl.Visible = false;
                _extraFanSliderLabels[e] = exLbl;

                ModernSlider exSlider = new ModernSlider
                {
                    Minimum = 0,
                    Maximum = 100,
                    ZeroLabel = "Auto",
                    UnitSuffix = "%",
                    FloorThreshold = FanCurveProfile.GetMinSpinPct(targetFid),
                    PaletteProvider = () => CurrentPalette,
                    Location = new Point(baseX + 100, baseY),
                    Size = new Size(280, 30),
                    Visible = false,
                    AccessibleName = string.Format("Extra Fan {0} Manual Speed Percentage (0 equals Auto)", targetFid)
                };
                exSlider.Scroll += (s, args) =>
                {
                    int v = exSlider.Value;
                    if (_extraFanSliderPcts[exIdx] != null)
                        _extraFanSliderPcts[exIdx].Text = v == 0 ? "Auto" : string.Format("{0}%", v);
                };
                exSlider.ValueCommitted += (s, args) =>
                {
                    int v = exSlider.Value;
                    if (_extraFanSliderPcts[exIdx] != null)
                        _extraFanSliderPcts[exIdx].Text = v == 0 ? "Auto" : string.Format("{0}%", v);
                    ApplyFan(targetFid, v);
                };
                fanCard.Controls.Add(exSlider);
                _extraFanSliders[e] = exSlider;

                Label exPct = new Label
                {
                    Text = "Auto",
                    Font = new Font("Segoe UI", 9.0f, FontStyle.Bold),
                    Location = new Point(baseX + 384, baseY + 4),
                    Size = new Size(56, 22),
                    TextAlign = ContentAlignment.MiddleCenter,
                    Visible = false
                };
                fanCard.Controls.Add(exPct);
                _extraFanSliderPcts[e] = exPct;

                Button exAuto = new Button
                {
                    Text = "Auto",
                    FlatStyle = FlatStyle.Flat,
                    Location = new Point(baseX + 444, baseY + 2),
                    Size = new Size(72, 26),
                    Cursor = Cursors.Hand,
                    Visible = false
                };
                exAuto.FlatAppearance.BorderSize = 0;
                exAuto.Click += (s, args) => ApplyFan(targetFid, 0);
                fanCard.Controls.Add(exAuto);
                _extraFanAutoBtns[e] = exAuto;
            }

            // 4. Options Section (dynamically anchored to bottom by ApplyDynamicVerticalLayout)
            Panel optCard = CreateSectionCard("Options", 846, 78);
            _optCardPanel = optCard;
            _optHeaderLabel = _sectionHeaders.Count > 0 ? _sectionHeaders[_sectionHeaders.Count - 1] : null;

            _samplingLabel = new Label
            {
                Text = "Sampling:",
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                Location = new Point(660, 9),
                AutoSize = true,
                Cursor = Cursors.Default
            };
            optCard.Controls.Add(_samplingLabel);

            _samplingCombo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Regular),
                Location = new Point(736, 6),
                Size = new Size(324, 22),
                Cursor = Cursors.Hand
            };
            Win11VisualStyle.EnableThemedComboBox(_samplingCombo, () => CurrentPalette);
            int[] sampleIntervals = new int[] { 100, 250, 500, 1000, 1500, 2000, 3000 };
            _samplingCombo.Items.Add("100 ms (Extreme • 10 Hz)");
            _samplingCombo.Items.Add("250 ms (Ultra • 4 Hz)");
            _samplingCombo.Items.Add("500 ms (Fast • 2 Hz)");
            _samplingCombo.Items.Add("1000 ms (Standard • 1.0s)");
            _samplingCombo.Items.Add("1500 ms (Balanced • 1.5s)");
            _samplingCombo.Items.Add("2000 ms (Relaxed • 2.0s)");
            _samplingCombo.Items.Add("3000 ms (Low CPU • 3.0s)");
            int initialSel = 2;
            for (int i = 0; i < sampleIntervals.Length; i++)
            {
                if (sampleIntervals[i] == _refreshIntervalMs) { initialSel = i; break; }
            }
            _samplingCombo.SelectedIndex = initialSel;
            _samplingCombo.SelectedIndexChanged += (s, e) =>
            {
                if (_samplingCombo.SelectedIndex >= 0 && _samplingCombo.SelectedIndex < sampleIntervals.Length)
                {
                    SetRefreshInterval(sampleIntervals[_samplingCombo.SelectedIndex]);
                }
            };
            optCard.Controls.Add(_samplingCombo);
            _uiToolTip.SetToolTip(_samplingCombo, "Frequency at which MiniFanControl samples EC hardware registers, AMD GPU telemetry, and evaluates fan curves.");
            _uiToolTip.SetToolTip(_samplingLabel, "Frequency at which MiniFanControl samples EC hardware registers, AMD GPU telemetry, and evaluates fan curves.");

            _showCpuTrayCb = new CheckBox
            {
                Text = "Show CPU temp in taskbar",
                Location = new Point(12, 6),
                Size = new Size(310, 22),
                Checked = _showCpuTray
            };
            _showCpuTrayCb.CheckedChanged += (s, e) =>
            {
                _showCpuTray = _showCpuTrayCb.Checked;
                SaveSettings();
                _lastCpuIconKey = int.MinValue;
                _trayUpdateThrottle.Reset();
                RefreshStatus();
            };
            optCard.Controls.Add(_showCpuTrayCb);

            _showGpuTrayCb = new CheckBox
            {
                Text = "Show iGPU temp in taskbar",
                Location = new Point(340, 6),
                Size = new Size(300, 22),
                Checked = _showGpuTray
            };
            _showGpuTrayCb.CheckedChanged += (s, e) =>
            {
                _showGpuTray = _showGpuTrayCb.Checked;
                SaveSettings();
                _lastGpuIconKey = int.MinValue;
                _trayUpdateThrottle.Reset();
                RefreshStatus();
            };
            optCard.Controls.Add(_showGpuTrayCb);

            _showOverlayCb = new CheckBox
            {
                Text = "Show In-Game OSD overlay",
                Location = new Point(12, 29),
                Size = new Size(216, 22),
                Checked = _showOverlay
            };
            _showOverlayCb.CheckedChanged += (s, e) =>
            {
                SetOverlayVisible(_showOverlayCb.Checked);
                UpdateOsdStudioStyles();
            };
            optCard.Controls.Add(_showOverlayCb);

            _optCardOsdConfigBtn = new Button
            {
                Text = "⚙ Config...",
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                Location = new Point(232, 28),
                Size = new Size(84, 23),
                Cursor = Cursors.Hand
            };
            _optCardOsdConfigBtn.FlatAppearance.BorderSize = 0;
            _optCardOsdConfigBtn.Click += (s, e) => OpenOsdConfigTab();
            optCard.Controls.Add(_optCardOsdConfigBtn);
            _uiToolTip.SetToolTip(_optCardOsdConfigBtn, "Open the dedicated OSD Studio tab to configure live graphs, placement, opacity and metrics");

            _lockOverlayCb = new CheckBox
            {
                Text = "Lock OSD (click-through)",
                Location = new Point(340, 29),
                Size = new Size(300, 22),
                Checked = _lockOverlay
            };
            _lockOverlayCb.CheckedChanged += (s, e) => SetOverlayLocked(_lockOverlayCb.Checked);
            optCard.Controls.Add(_lockOverlayCb);

            _autostartCb = new CheckBox
            {
                Text = "Start automatically on Windows login",
                Location = new Point(12, 52),
                Size = new Size(310, 22),
                Checked = IsAutostartEnabled()
            };
            _autostartCb.CheckedChanged += (s, e) => ToggleAutostart();
            optCard.Controls.Add(_autostartCb);

            _alwaysOnTopCb = new CheckBox
            {
                Text = "Keep app on top",
                Location = new Point(340, 52),
                Size = new Size(300, 22),
                Checked = _alwaysOnTop
            };
            _alwaysOnTopCb.CheckedChanged += (s, e) =>
            {
                _alwaysOnTop = _alwaysOnTopCb.Checked;
                TopMost = _alwaysOnTop;
                SaveSettings();
            };
            optCard.Controls.Add(_alwaysOnTopCb);
            TopMost = _alwaysOnTop;
            _uiToolTip.SetToolTip(_alwaysOnTopCb, "Keep the MiniFanControl window above all other windows (including games in borderless/windowed mode).");
            _uiToolTip.SetToolTip(_autostartCb,
                "Registers an elevated Windows Scheduled Task (MiniFanControl_Autostart)\r\nso MiniFanControl starts on Windows login without a UAC prompt.");

            _useFahrenheitCb = new CheckBox
            {
                Text = "Use Fahrenheit (°F)",
                Location = new Point(660, 29),
                Size = new Size(396, 22),
                Checked = _useFahrenheit
            };
            _useFahrenheitCb.CheckedChanged += (s, e) =>
            {
                _useFahrenheit = _useFahrenheitCb.Checked;
                if (_curveCanvas != null) { _curveCanvas.UseFahrenheit = _useFahrenheit; _curveCanvas.Invalidate(); }
                if (_liveCanvas != null) { _liveCanvas.UseFahrenheit = _useFahrenheit; _liveCanvas.Invalidate(); }
                if (_overlayForm != null)
                    SyncOverlayFromStudio();
                else
                    SaveSettings();
                _trayUpdateThrottle.Reset();
                RefreshStatus();
            };
            optCard.Controls.Add(_useFahrenheitCb);
            _uiToolTip.SetToolTip(_useFahrenheitCb, "Display all temperatures in Fahrenheit (°F) across telemetry cards, graphs, tray icons, and the OSD overlay.");

            _trayCb = new CheckBox
            {
                Text = "Close button minimizes to tray",
                Location = new Point(660, 52),
                Size = new Size(396, 22),
                Checked = _closeToTray
            };
            _trayCb.CheckedChanged += (s, e) =>
            {
                _closeToTray = _trayCb.Checked;
                SaveSettings();
                RebuildDriversMenu();
            };
            optCard.Controls.Add(_trayCb);
            _uiToolTip.SetToolTip(_trayCb,
                "Keeps the full GUI hidden in the system tray when clicking 'X' (keeps taskbar temps, In-Game OSD, and curves running).\r\n" +
                "• To fully exit when enabled: right-click the tray icon → Exit.\r\n" +
                "• Prefer lowest RAM (~3–5 MB) with the GUI fully closed? Use Tools & Drivers → Background Service Mode instead.");

            foreach (CheckBox optCb in new[] { _showCpuTrayCb, _showGpuTrayCb, _showOverlayCb, _lockOverlayCb, _autostartCb, _alwaysOnTopCb, _useFahrenheitCb, _trayCb })
            {
                Win11VisualStyle.EnableThemedCheckBox(optCb, () => CurrentPalette);
            }

            // Error Banner
            _errorBanner = new Label
            {
                Font = new Font("Segoe UI", 8.25f, FontStyle.Regular),
                Location = new Point(14, 866),
                Size = new Size(1072, 78),
                Padding = new Padding(8),
                Visible = false
            };
            _errorBanner.Click += (s, e) =>
            {
                if (_errorBanner.Text != null && _errorBanner.Text.Contains("pawnio.eu"))
                {
                    ShowKernelDriverSecurityDialog(false);
                }
            };
            Controls.Add(_errorBanner);
            _errorBanner.BringToFront();

            // 5. Status Bar (y = 947..973)
            _statusBarLabel = new Label
            {
                Text = "⏳ Initializing…",
                Font = new Font("Segoe UI", 8.75f, FontStyle.Regular),
                Location = new Point(14, 950),
                Size = new Size(820, 20)
            };
            Controls.Add(_statusBarLabel);

            _allAutoBtn = new Button
            {
                Text = "Reset Auto",
                FlatStyle = FlatStyle.Flat,
                Location = new Point(850, 947),
                Size = new Size(106, 26),
                Cursor = Cursors.Hand
            };
            _allAutoBtn.FlatAppearance.BorderSize = 0;
            _allAutoBtn.Click += (s, e) => ApplyAutoAll();
            Controls.Add(_allAutoBtn);

            _closeBtn = new Button
            {
                Text = "Close",
                FlatStyle = FlatStyle.Flat,
                Location = new Point(966, 947),
                Size = new Size(106, 26),
                Cursor = Cursors.Hand
            };
            _closeBtn.FlatAppearance.BorderSize = 0;
            _closeBtn.Click += (s, e) => Close();
            Controls.Add(_closeBtn);

            // 6. Wide-Screen Companion Panel (2-Column Mode when ClientSize.Width >= 1450)
            _wideRightPanel = new DoubleBufferedPanel
            {
                Location = new Point(1096, 10),
                Size = new Size(780, 900),
                Visible = false
            };
            _wideRightPanel.Paint += (s, e) =>
            {
                if (SystemInformation.HighContrast) return;
                Win11VisualStyle.DrawRoundedCardBorder(e.Graphics, _wideRightPanel.ClientRectangle, CurrentPalette.Border, 8, 1f);
            };
            _wideRightHeaderLabel = new Label
            {
                Text = "LIVE TELEMETRY & PERFORMANCE MONITOR",
                Font = new Font("Segoe UI", 9.0f, FontStyle.Bold),
                Location = new Point(10, 9),
                Size = new Size(340, 20),
                UseMnemonic = false
            };
            _wideRightPanel.Controls.Add(_wideRightHeaderLabel);

            _wideTrendBtn = new Button
            {
                Text = "• Live Trend",
                FlatStyle = FlatStyle.Flat,
                Font = TabFontBold,
                Size = new Size(102, 24),
                Cursor = Cursors.Hand
            };
            _wideTrendBtn.FlatAppearance.BorderSize = 0;
            _wideTrendBtn.Click += (s, e) =>
            {
                if (_liveCanvas != null && _liveCanvas.IsPoppedOut && _trendPopOutForm != null && !_trendPopOutForm.IsDisposed)
                {
                    if (_trendPopOutForm.WindowState == FormWindowState.Minimized)
                        _trendPopOutForm.WindowState = FormWindowState.Normal;
                    _trendPopOutForm.BringToFront();
                    _trendPopOutForm.Activate();
                    return;
                }
                _wideRightMode = 0;
                UpdateWideLayout();
                InvalidateAllMetricBoxes();
            };
            _wideRightPanel.Controls.Add(_wideTrendBtn);

            _widePerfBtn = new Button
            {
                Text = "• Live Perf",
                FlatStyle = FlatStyle.Flat,
                Font = TabFontBold,
                Size = new Size(96, 24),
                Cursor = Cursors.Hand
            };
            _widePerfBtn.FlatAppearance.BorderSize = 0;
            _widePerfBtn.Click += (s, e) =>
            {
                if (_perfCanvas != null && _perfCanvas.IsPoppedOut && _perfPopOutForm != null && !_perfPopOutForm.IsDisposed)
                {
                    if (_perfPopOutForm.WindowState == FormWindowState.Minimized)
                        _perfPopOutForm.WindowState = FormWindowState.Normal;
                    _perfPopOutForm.BringToFront();
                    _perfPopOutForm.Activate();
                    return;
                }
                _wideRightMode = 1;
                UpdateWideLayout();
                InvalidateAllMetricBoxes();
            };
            _wideRightPanel.Controls.Add(_widePerfBtn);

            _wideSensorsBtn = new Button
            {
                Text = "• Sensors",
                FlatStyle = FlatStyle.Flat,
                Font = TabFontBold,
                Size = new Size(94, 24),
                Cursor = Cursors.Hand,
                UseMnemonic = false
            };
            _wideSensorsBtn.FlatAppearance.BorderSize = 0;
            _wideSensorsBtn.Click += (s, e) =>
            {
                if (_sensorsTable != null && _sensorsTable.IsPoppedOut && _sensorsPopOutForm != null && !_sensorsPopOutForm.IsDisposed)
                {
                    if (_sensorsPopOutForm.WindowState == FormWindowState.Minimized)
                        _sensorsPopOutForm.WindowState = FormWindowState.Normal;
                    _sensorsPopOutForm.BringToFront();
                    _sensorsPopOutForm.Activate();
                    return;
                }
                _wideRightMode = 2;
                UpdateWideLayout();
                PushSensorsTableSnapshot();
                InvalidateAllMetricBoxes();
            };
            _wideRightPanel.Controls.Add(_wideSensorsBtn);

            _wideAllPoppedOutLabel = new Label
            {
                Text = "All monitor views are popped out.\r\nClick any tab above to focus its window, or click ↙ Dock / close a window to re-dock.",
                Font = new Font("Segoe UI", 9.0f, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleCenter,
                Visible = false,
                UseMnemonic = false
            };
            _wideRightPanel.Controls.Add(_wideAllPoppedOutLabel);
            Controls.Add(_wideRightPanel);

            SizeChanged += (s, e) => UpdateWideLayout();
            UpdateWideLayout();
        }

        private int _testClientWidthOverride = 0;
        private int _testClientHeightOverride = 0;

        private int GetStatusExtraTileShift()
        {
            if (_basicDashboardMode)
                return (_hasDualFans && _visibleExtraFanCount >= 2) ? 110 : 0;
            if (!_hasDualFans)
                return 0;
            return _visibleExtraFanCount >= 4 ? 227 : 114;
        }

        private void ApplyDynamicVerticalLayout(int rawClientH)
        {
            if (_modeCardPanel == null || _optCardPanel == null)
                return;

            int extraTileShift = GetStatusExtraTileShift();
            int extraSliderRows = (!_basicDashboardMode && _visibleExtraFanCount > 0) ? ((_visibleExtraFanCount + 1) / 2) : 0;
            int fanCardHLogical = 84 + extraSliderRows * 34;

            bool effectiveManualVisible = _manualFanControlVisible && !_basicDashboardMode;
            int modeHeaderTopLogical = (_basicDashboardMode ? 260 : 370) + extraTileShift;
            int modeCardTopLogical = (_basicDashboardMode ? 280 : 390) + extraTileShift;
            const int minCardHLogical = 242;
            int requiredBottomLogical = effectiveManualVisible
                ? (modeCardTopLogical + minCardHLogical + 6 + fanCardHLogical + 20 + 6 + 130)
                : (modeCardTopLogical + minCardHLogical + 6 + 130);
            int minBottomLogical = Math.Max(760 + extraTileShift + extraSliderRows * 34, requiredBottomLogical);
            int bottom = Math.Max(S(minBottomLogical), rawClientH);

            // Bottom status bar (y = bottom - 29 .. bottom - 3)
            if (_statusBarLabel != null) _statusBarLabel.Location = new Point(S(14), bottom - S(26));
            if (_allAutoBtn != null) _allAutoBtn.Location = new Point(S(850), bottom - S(29));
            if (_closeBtn != null) _closeBtn.Location = new Point(S(966), bottom - S(29));

            // Options section (header = 20px, card = 78px, 3px gap above status bar)
            int optHeaderY = bottom - S(130);
            int optCardY = bottom - S(110);
            if (_optHeaderLabel != null) _optHeaderLabel.Location = new Point(S(14), optHeaderY);
            _optCardPanel.Location = new Point(S(14), optCardY);
            if (_errorBanner != null) _errorBanner.Location = new Point(S(14), optCardY);

            // Middle zone ends 6px above Options header
            int middleBottom = optHeaderY - S(6);
            int modeHeaderTop = S(modeHeaderTopLogical);
            int modeCardTop = S(modeCardTopLogical);

            if (_modeHeaderLabel != null)
            {
                _modeHeaderLabel.Location = new Point(S(14), modeHeaderTop);
                _modeHeaderLabel.Text = _basicDashboardMode
                    ? "Fan Modes & Curves (Basic Mode)"
                    : "Modes, Fan Curves & Live Telemetry Graph";
            }
            if (_modeCardPanel.Top != modeCardTop)
                _modeCardPanel.Top = modeCardTop;

            // Manual Fan Control section (header = 20px, card = 84px + 34px per extra 2-fan row) anchored above Options
            int fanHeaderY = middleBottom - S(fanCardHLogical + 20);
            int fanCardY = middleBottom - S(fanCardHLogical);
            if (_manualFanHeaderLabel != null)
            {
                _manualFanHeaderLabel.Location = new Point(S(14), fanHeaderY);
                _manualFanHeaderLabel.Visible = effectiveManualVisible;
            }
            if (_calibBadgeLabel != null)
            {
                _calibBadgeLabel.Location = new Point(S(544), fanHeaderY - S(2));
                _calibBadgeLabel.Visible = effectiveManualVisible;
            }
            if (_fanCardPanel != null)
            {
                _fanCardPanel.Location = new Point(S(14), fanCardY);
                _fanCardPanel.Height = S(fanCardHLogical);
                _fanCardPanel.Visible = effectiveManualVisible;
            }

            // Modes & Graph card expands dynamically to fill all available vertical space
            int modeCardBottom = effectiveManualVisible ? (fanHeaderY - S(6)) : middleBottom;
            int cardHeight = Math.Max(S(minCardHLogical), modeCardBottom - modeCardTop);
            int canvasHeight = Math.Max(S(170), cardHeight - S(68));
            int curveHeight = Math.Max(S(110), cardHeight - S(132));
            int hintY = cardHeight - S(22);

            if (_modeCardPanel.Height != cardHeight)
                _modeCardPanel.Height = cardHeight;

            if (_curveHintLabel != null)
                _curveHintLabel.Location = new Point(S(8), hintY);

            if (_curveCanvas != null)
            {
                _curveCanvas.Location = new Point(S(8), S(106));
                _curveCanvas.Size = new Size(S(1056), curveHeight);
            }

            if (_osdConfigPanel != null)
            {
                _osdConfigPanel.Location = new Point(S(8), S(41));
                _osdConfigPanel.Size = new Size(S(1056), canvasHeight + 1);
                _osdConfigPanel.UpdateScrollPanelHeight(canvasHeight + 1);
            }

            if (_liveCanvas != null && !_liveCanvas.IsPoppedOut && _liveCanvas.Parent == _modeCardPanel)
            {
                _liveCanvas.Location = new Point(S(8), S(42));
                _liveCanvas.Size = new Size(S(1056), canvasHeight);
            }
            if (_perfCanvas != null && !_perfCanvas.IsPoppedOut && _perfCanvas.Parent == _modeCardPanel)
            {
                _perfCanvas.Location = new Point(S(8), S(42));
                _perfCanvas.Size = new Size(S(1056), canvasHeight);
            }
            if (_sensorsTable != null && !_sensorsTable.IsPoppedOut && _sensorsTable.Parent == _modeCardPanel)
            {
                _sensorsTable.Location = new Point(S(8), S(42));
                _sensorsTable.Size = new Size(S(1056), canvasHeight);
            }
        }

        private void UpdateWideLayout()
        {
            if (_wideRightPanel == null || _modeCardPanel == null || _liveCanvas == null || _perfCanvas == null)
                return;

            int clientW = _testClientWidthOverride > 0 ? _testClientWidthOverride : ClientSize.Width;
            int clientH = _testClientHeightOverride > 0 ? _testClientHeightOverride : ClientSize.Height;

            ApplyDynamicVerticalLayout(clientH);

            bool wide = clientW >= S(1450);
            if (wide)
            {
                int rx = S(1096);
                int rw = Math.Max(S(340), clientW - rx - S(12));
                int rh = Math.Max(S(520), clientH - S(24));
                _wideRightPanel.Location = new Point(rx, S(10));
                _wideRightPanel.Size = new Size(rw, rh);
                if (_wideSensorsBtn != null) _wideSensorsBtn.Location = new Point(rw - S(102), S(7));
                if (_widePerfBtn != null) _widePerfBtn.Location = new Point(rw - S(204), S(7));
                if (_wideTrendBtn != null) _wideTrendBtn.Location = new Point(rw - S(312), S(7));

                if (_showingLiveTelemetry || _showingPerfGraph || _showingSensorsTable)
                {
                    if (_showingSensorsTable) _wideRightMode = 2;
                    else if (_showingPerfGraph) _wideRightMode = 1;
                    else _wideRightMode = 0;

                    // Keep the left column on the Fan Curve editor when wide mode docks Live/Perf/Sensors on the right
                    _showingLiveTelemetry = false;
                    _showingPerfGraph = false;
                    _showingSensorsTable = false;
                    SetPresetsAndCustomVisible(!_showingOsdConfig);
                    SetManualFanControlVisible(!_showingOsdConfig);
                    if (!_showingOsdConfig && _curveCanvas != null)
                    {
                        _curveCanvas.Visible = true;
                    }
                    UpdateCurveTabStyles();
                    UpdateCurveHint();
                }

                if ((_wideRightMode == 0 && (_liveCanvas == null || _liveCanvas.IsPoppedOut))
                    || (_wideRightMode == 1 && (_perfCanvas == null || _perfCanvas.IsPoppedOut))
                    || (_wideRightMode == 2 && (_sensorsTable == null || _sensorsTable.IsPoppedOut))
                    || _wideRightMode < 0)
                {
                    _wideRightMode = PickFallbackWideRightMode();
                }

                Control activeRight = _wideRightMode == 2
                    ? (Control)_sensorsTable
                    : (_wideRightMode == 1
                        ? (Control)_perfCanvas
                        : (_wideRightMode == 0 ? (Control)_liveCanvas : null));

                Control[] dockedCandidates = new Control[] { _liveCanvas, _perfCanvas, _sensorsTable };
                for (int i = 0; i < dockedCandidates.Length; i++)
                {
                    Control c = dockedCandidates[i];
                    if (c == null || c == activeRight) continue;
                    if (c == _liveCanvas && _liveCanvas.IsPoppedOut) continue;
                    if (c == _perfCanvas && _perfCanvas.IsPoppedOut) continue;
                    if (c == _sensorsTable && _sensorsTable.IsPoppedOut) continue;
                    if (c.Parent != _modeCardPanel) c.Parent = _modeCardPanel;
                    c.Visible = false;
                }

                if (activeRight != null)
                {
                    if (_wideAllPoppedOutLabel != null) _wideAllPoppedOutLabel.Visible = false;
                    if (activeRight.Parent != _wideRightPanel)
                        activeRight.Parent = _wideRightPanel;
                    activeRight.Location = new Point(S(8), S(38));
                    activeRight.Size = new Size(rw - S(16), rh - S(46));
                    activeRight.Visible = true;
                    if (activeRight == _sensorsTable) PushSensorsTableSnapshot();
                    else activeRight.Invalidate();
                }
                else if (_wideAllPoppedOutLabel != null)
                {
                    ThemePalette pal = CurrentPalette;
                    _wideAllPoppedOutLabel.Location = new Point(S(16), S(48));
                    _wideAllPoppedOutLabel.Size = new Size(Math.Max(S(120), rw - S(32)), Math.Max(S(80), rh - S(64)));
                    _wideAllPoppedOutLabel.BackColor = pal.Surface;
                    _wideAllPoppedOutLabel.ForeColor = pal.TextDim;
                    _wideAllPoppedOutLabel.Visible = true;
                }

                if (!_wideRightPanel.Visible) _wideRightPanel.Visible = true;
                UpdateWideRightButtonStyles();
            }
            else
            {
                if (_wideRightPanel.Visible) _wideRightPanel.Visible = false;
                if (_wideAllPoppedOutLabel != null) _wideAllPoppedOutLabel.Visible = false;
                // Collapse hidden wide panel bounds and reset scroll state so un-maximizing from full-screen
                // never leaves lingering horizontal or vertical scrollbars.
                _wideRightPanel.Bounds = new Rectangle(0, 0, 0, 0);

                if (!_liveCanvas.IsPoppedOut)
                {
                    if (_liveCanvas.Parent != _modeCardPanel) _liveCanvas.Parent = _modeCardPanel;
                    _liveCanvas.Visible = _showingLiveTelemetry;
                }

                if (!_perfCanvas.IsPoppedOut)
                {
                    if (_perfCanvas.Parent != _modeCardPanel) _perfCanvas.Parent = _modeCardPanel;
                    _perfCanvas.Visible = _showingPerfGraph;
                }

                if (_sensorsTable != null && !_sensorsTable.IsPoppedOut)
                {
                    if (_sensorsTable.Parent != _modeCardPanel) _sensorsTable.Parent = _modeCardPanel;
                    _sensorsTable.Visible = _showingSensorsTable;
                }

                ApplyDynamicVerticalLayout(clientH);

                if (AutoScroll)
                {
                    AutoScrollPosition = Point.Empty;
                    PerformLayout();
                }
            }
            UpdatePerCoreClockProbingDemand();
        }

        private void SetBasicDashboardMode(bool basic, bool save)
        {
            _basicDashboardMode = basic;
            if (_sensorsTable != null)
            {
                _sensorsTable.SimpleView = basic;
            }
            if (basic && (_showingLiveTelemetry || _showingPerfGraph || _showingOsdConfig))
            {
                _showingLiveTelemetry = false;
                _showingPerfGraph = false;
                _showingOsdConfig = false;
                _highlightedMetric = 0;
                if (_osdConfigPanel != null) _osdConfigPanel.Visible = false;
                if (_liveCanvas != null && !_liveCanvas.IsPoppedOut) _liveCanvas.Visible = false;
                if (_perfCanvas != null && !_perfCanvas.IsPoppedOut) _perfCanvas.Visible = false;
                if (!_showingSensorsTable && _curveCanvas != null) _curveCanvas.Visible = true;
                SetPresetsAndCustomVisible(!_showingSensorsTable);
            }

            ApplyFanLayoutMode();
            UpdateViewModeButtonStyle();
            UpdateWideLayout();

            if (save)
            {
                SaveSettings();
                RebuildDriversMenu();
                if (_statusBarLabel != null)
                {
                    _statusBarLabel.Text = basic
                        ? "◉ Switched to Basic Mode (CPU temp + all fans + Simple Sensors + guided Calibrate & Auto-Tune)"
                        : "✦ Switched to Advanced Mode (full sensor telemetry, HWiNFO Sensors table, Live Trend, Perf, OSD Studio & manual sliders)";
                }
            }
        }

        private void UpdateViewModeButtonStyle()
        {
            if (_viewModeToggleBtn == null) return;
            ThemePalette pal = CurrentPalette;
            _viewModeToggleBtn.Text = _basicDashboardMode ? "◉ Basic" : "✦ Advanced";
            Color bg = _basicDashboardMode ? pal.Accent : pal.Surface2;
            Color fg = _basicDashboardMode
                ? (pal.IsAfterburner ? Color.Black : Color.White)
                : pal.Text;
            Color border = _basicDashboardMode ? pal.Accent : pal.Border;
            Win11VisualStyle.StyleModernButton(_viewModeToggleBtn, bg, fg, border, pal.IsDark || _basicDashboardMode);
        }

        private void UpdateWideRightButtonStyles()
        {
            if (_wideTrendBtn == null || _widePerfBtn == null) return;
            ThemePalette pal = CurrentPalette;
            bool trendPop = (_liveCanvas != null && _liveCanvas.IsPoppedOut);
            bool perfPop = (_perfCanvas != null && _perfCanvas.IsPoppedOut);
            bool sensPop = (_sensorsTable != null && _sensorsTable.IsPoppedOut);
            string trendTxt = trendPop ? "⧉ Live Trend" : "• Live Trend";
            string perfTxt = perfPop ? "⧉ Live Perf" : "• Live Perf";
            if (_wideTrendBtn.Text != trendTxt) _wideTrendBtn.Text = trendTxt;
            if (_widePerfBtn.Text != perfTxt) _widePerfBtn.Text = perfTxt;
            Win11VisualStyle.StylePillButton(_wideTrendBtn, pal, _wideRightMode == 0 && !trendPop);
            Win11VisualStyle.StylePillButton(_widePerfBtn, pal, _wideRightMode == 1 && !perfPop);
            if (_wideSensorsBtn != null)
            {
                string sensTxt = sensPop ? "⧉ Sensors" : "• Sensors";
                if (_wideSensorsBtn.Text != sensTxt) _wideSensorsBtn.Text = sensTxt;
                Win11VisualStyle.StylePillButton(_wideSensorsBtn, pal, _wideRightMode == 2 && !sensPop);
            }
        }

    }
}
