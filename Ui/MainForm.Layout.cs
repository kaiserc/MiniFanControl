using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Text;
using System.Windows.Forms;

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
                string tip = DashboardTooltipPresenter.ResolveTileTooltip(
                    tile.MetricKind,
                    _lastStatus,
                    _sessionStats,
                    _useFahrenheit,
                    _hasDualFans,
                    IsDesktopThermalPlatform(_lastStatus),
                    _hw != null && _hw.IsActiveSuperIoNuvoton,
                    _hw != null ? _hw.Profile : null,
                    FormatFanThermalTargetSummary(2, _lastStatus),
                    fid => FormatFanThermalTargetSummary(fid, _lastStatus));
                if (tip != null)
                    return tip;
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
                List<int> samples;
                string unit;
                bool isDeciWatts;
                DashboardTooltipPresenter.ResolveSparklineSeries(chartKind, _sessionStats, _useFahrenheit, out samples, out unit, out isDeciWatts);
                Color lineCol = TelemetryTileControl.ResolveSeriesColor(chartKind, pal);
                TelemetryTileControl.DrawMiniSparklineChart(g, chartRect, samples, lineCol, unit, true, pal, isDeciWatts);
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

            if (showSensors)
            {
                MarkSensorsTabDiscovered();
            }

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

        private void InvalidateAllMetricBoxes()
        {
            if (_telemetryTiles == null) return;
            int clientW = _testClientWidthOverride > 0 ? _testClientWidthOverride : ClientSize.Width;
            bool widePerf = (clientW >= S(1450)) && _wideRightShowPerf;
            for (int i = 0; i < _telemetryTiles.Length; i++)
            {
                TelemetryTileControl tile = _telemetryTiles[i];
                if (tile == null) continue;
                tile.IsSpotlit = MainDashboardStatePresenter.IsTileSpotlit(
                    tile.MetricKind, _showingLiveTelemetry, _showingPerfGraph, widePerf, _highlightedMetric);
                tile.Invalidate();
            }
        }

        private void OnTelemetryTileActivated(int metricKind)
        {
            int clientW = _testClientWidthOverride > 0 ? _testClientWidthOverride : ClientSize.Width;
            bool isWide = clientW >= S(1450);

            TileActivationDecision decision = MainDashboardStatePresenter.ResolveTileActivation(
                metricKind,
                isWide,
                _basicDashboardMode,
                _showingLiveTelemetry,
                _showingPerfGraph,
                _wideRightShowPerf,
                _highlightedMetric,
                _hasDualFans);

            switch (decision.Action)
            {
                case TileActivationAction.ToggleWidePerf:
                    _wideRightShowPerf = !_wideRightShowPerf;
                    UpdateWideLayout();
                    InvalidateAllMetricBoxes();
                    break;
                case TileActivationAction.ShowPerf:
                    SetGraphViewMode(false, true, 0);
                    break;
                case TileActivationAction.ShowLiveMetric:
                    if (metricKind == 15)
                        SetGraphViewMode(true, false, decision.HighlightMetric);
                    else
                        SetGraphViewMode(true, decision.HighlightMetric);
                    break;
                case TileActivationAction.SelectFanCurveTab:
                    if (_curveCanvas != null && decision.TargetFanId >= 1)
                    {
                        _curveCanvas.EditFanId = decision.TargetFanId;
                        if (decision.TargetFanId >= 3 && _controller != null)
                            _curveCanvas.ActiveExtraProfile = _controller.GetExtraFanProfile(decision.TargetFanId);
                    }
                    SetGraphViewMode(false, 0);
                    PopulateCustomCombo();
                    if (_curveCanvas != null) _curveCanvas.Invalidate();
                    break;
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
            DateTime nowUtc = DateTime.UtcNow;

            // 1. CPU Tile (Row 1, Col 0)
            if (_cpuTile != null)
                DashboardTelemetryPresenter.BuildCpuTile(st, _sessionStats, _useFahrenheit, pal, tempFg).ApplyTo(_cpuTile);

            // 2. GPU / iGPU Tile (Row 1, Col 1)
            if (_gpuTile != null)
                DashboardTelemetryPresenter.BuildGpuTile(st, _sessionStats, _useFahrenheit, gpuLbl, pal, tempFg).ApplyTo(_gpuTile);

            // 3. RAM (DDR5) Tile (Row 1, Col 2)
            if (_ramTile != null)
                DashboardTelemetryPresenter.BuildRamTile(st, _sessionStats, _useFahrenheit, nowUtc, pal, tempFg, warnRose).ApplyTo(_ramTile);

            // 4. NVMe / HDD Storage Tile (Row 1, Col 3)
            if (_nvmeTile != null)
                DashboardTelemetryPresenter.BuildNvmeTile(st, _sessionStats, _useFahrenheit, nowUtc, pal, tempFg).ApplyTo(_nvmeTile);

            // 5. APU Power / Desktop Total Power Tile (Row 2, Col 0)
            if (_pwrTile != null)
                DashboardTelemetryPresenter.BuildPowerTile(st, _sessionStats, _useFahrenheit, readOnlyMonitor, tempFg).ApplyTo(_pwrTile);

            // 6. Chassis / VRM / PCH Ambient Tile (Row 2, Col 1 — dedicated platform thermals, no FPS)
            if (_ambientTile != null)
            {
                bool desktopChassis = IsDesktopThermalPlatform(st) || (!_demoMode && MotherboardSuperIoCatalog.IsDesktopMotherboardVendor(_sysInfo));
                DashboardTelemetryPresenter.BuildChassisTile(st, _sessionStats, _useFahrenheit, desktopChassis, pal, tempFg).ApplyTo(_ambientTile);
            }

            // 6b. Dedicated Live FPS & Frame Pacing Tile (Row 2, Col 2)
            if (_fpsTile != null)
                DashboardTelemetryPresenter.BuildFpsTile(st, _sessionStats, tempFg, dimText).ApplyTo(_fpsTile);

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
                DashboardTelemetryPresenter.BuildFan1Tile(
                    st, _sessionStats, ch1Desc, useCpuFanLbl, readOnlyMonitor,
                    _emergencyThermalActive, biosAutoActive, _apuManualOverride,
                    apuModeName, _pct1Label.Text, _pct1Label.ForeColor, tempFg, dimText).ApplyTo(_fan1Tile);
            }

            // 8. Sys Fan Tile (Row 2, Col 3)
            if (_fan2Tile != null)
            {
                FanChannelDescriptor ch2Desc = (_hw != null && _hw.Profile != null && _hw.Profile.HasExplicitSuperIoChannelMap())
                    ? _hw.Profile.GetFanChannel(2) : null;
                DashboardTelemetryPresenter.BuildFan2Tile(
                    st, _sessionStats, ch2Desc, _hasDualFans, useCpuFanLbl, readOnlyMonitor,
                    _emergencyThermalActive, biosAutoActive, _sysManualOverride,
                    sysModeName, _pct2Label.Text, _pct2Label.ForeColor, tempFg, dimText).ApplyTo(_fan2Tile);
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
                    bool isExManual = (_controller != null && _controller.IsExtraFanManual(fid));
                    FanCurveProfile exProf = (_controller != null ? _controller.GetExtraFanProfile(fid) : null) ?? _sysProfile;
                    string exModeName = exProf != null ? exProf.Name : sysModeName;
                    string exTag = ShortModeTag(exProf, exModeName);
                    string exSrcLbl;
                    int exSrcTemp = ResolveFanThermalTarget(fid, st, Math.Max(st.CpuTemp, st.GpuTemp), out exSrcLbl);

                    DashboardTelemetryPresenter.BuildExtraFanTile(
                        ex, fid, _sessionStats, _useFahrenheit, useCpuFanLbl, readOnlyMonitor,
                        _emergencyThermalActive, biosAutoActive, isExManual,
                        exModeName, exTag, exSrcLbl, exSrcTemp, pal, tempFg, dimText).ApplyTo(tile);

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

                ToolStripMenuItem autoItem = new ToolStripMenuItem(Loc.T("Menu_ExtraFanAuto", "Follow Curve / Auto"), null, (s, e) =>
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
                    ToolStripMenuItem pItem = new ToolStripMenuItem(Loc.F("Menu_ExtraFanFixedPct", "Fixed {0}%", duty), null, (s, e) =>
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
                Text = _basicDashboardMode ? Loc.T("Btn_Basic", "◉ Basic") : Loc.T("Btn_Advanced", "✦ Advanced"),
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
                Text = Loc.T("Btn_ToolsDrivers", "Tools && Drivers ▾"),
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
            _uiToolTip.SetToolTip(_themeToggleBtn, Loc.T("Tip_ThemeBtn", "Pick UI theme (System, Dark, AMD Radeon, Afterburner, Light, Xmas Edition, Standby OLED)"));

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
            string[] biosLabels = new string[] { Loc.T("Btn_Balanced", "⚖ Balanced"), Loc.T("Btn_Performance", "⚡ Perf"), Loc.T("Btn_Silent", "🌙 Silent") };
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
            Panel statusCard = CreateSectionCard(Loc.T("Section_Telemetry", "System Telemetry & Live Hardware Sensors"), 90, 254);
            _statusCardPanel = statusCard;
            _telemetryHeaderLabel = _sectionHeaders.Count > 0 ? _sectionHeaders[_sectionHeaders.Count - 1] : null;

            const int boxW = 257;
            const int boxH = 108;
            const int boxGapX = 6;
            const int row1Y = 6;
            const int row2Y = 119;

            bool isIt5570eEc = (_hw == null || _hw.SuperIoBaseAddr == 0);
            string cpuTip = isIt5570eEc
                ? Loc.T("Tip_Init_CpuEc",
                  "APU / CPU Package Temperature (EC Register 0x70 • Tctl/Tdie)\r\n" +
                  "• Thermal Throttling Protection: Boosts both fans to 100% at ≥90°C and holds until ≤75°C (15°C cooldown hysteresis).\r\n" +
                  "• BIOS Power Modes (EC 0x31/0x32): Silent, Balanced (~47–53W), and Performance (~59W+) are the native BIOS TDP presets.\r\n" +
                  "• EC Slew-Rate Limiting: IT5570E firmware ramps fan speed smoothly (~4–5%/s, ~15–20s to max) in both BIOS Auto and Custom Curves.\r\n" +
                  "• Tip: Use the BIOS Power bar at the top (Silent / Balanced / Perf) to change TDP independently of any Custom Fan Curve.\r\n" +
                  "Left-click to highlight CPU Trend • Click again to open APU Fan curve • Right-click to reset peaks.")
                : Loc.T("Tip_Init_CpuSio",
                  "APU / CPU Package Temperature (Tctl/Tdie)\r\n" +
                  "• Thermal Throttling Protection: Boosts both fans to 100% at ≥90°C and holds until ≤75°C (15°C cooldown hysteresis).\r\n" +
                  "Left-click to highlight CPU Trend • Click again to open APU Fan curve • Right-click to reset peaks.");

            // Row 1 (Core Silicon & Memory/Storage): CPU | iGPU | RAM | NVMe
            _cpuTile = CreateTelemetryTile(statusCard, 1, "CPU", "--°C", false,
                12, row1Y, boxW, boxH,
                "CPU Temperature", "Press Enter or Space to toggle CPU trend highlight on the live graph.",
                cpuTip, () => _sessionStats.CpuHistory);

            _gpuTile = CreateTelemetryTile(statusCard, 2, "iGPU", "--°C", false,
                12 + (boxW + boxGapX) * 1, row1Y, boxW, boxH,
                "iGPU Temperature", "Press Enter or Space to toggle iGPU trend highlight on the live graph.",
                Loc.T("Tip_Init_Igpu", "Integrated Radeon Graphics Temperature (AMD ADL2 PMLog GFX/SoC Sensor)\r\nLeft-click to highlight iGPU Trend • Click again to open APU Fan curve • Right-click to reset peaks."),
                () => _sessionStats.GpuHistory);

            _ramTile = CreateTelemetryTile(statusCard, 7, "RAM (DDR5)", "--°C", false,
                12 + (boxW + boxGapX) * 2, row1Y, boxW, boxH,
                "RAM Temperature and Power", "Press Enter or Space to toggle RAM trend highlight on the live graph.",
                Loc.T("Tip_Init_Ram", "DDR5 Memory Temperature, Dual-Stick Delta, Capacity & Speed\r\nLeft-click to highlight RAM Trend • Click again to open Sys Fan curve • Right-click to reset peaks."),
                () => _sessionStats.RamTempHistory.Count > 0 ? _sessionStats.RamTempHistory : _sessionStats.RamPowerHistory,
                () => _sessionStats.RamTempHistory.Count == 0);

            _nvmeTile = CreateTelemetryTile(statusCard, 6, "NVMe", "--°C", false,
                12 + (boxW + boxGapX) * 3, row1Y, boxW, boxH,
                "NVMe SSD Temperature", "Press Enter or Space to toggle NVMe trend highlight on the live graph.",
                Loc.T("Tip_Init_Nvme", "NVMe Storage Temperature, Health, Power & I/O Throughput\r\nLeft-click to highlight NVMe Trend • Click again to open Sys Fan curve • Right-click to reset peaks."),
                () => _sessionStats.NvmeHistory);

            // Row 2 (Power, Platform & Frame Performance): Power | Chassis | FPS
            _pwrTile = CreateTelemetryTile(statusCard, 3, "POWER", "--W", false,
                12, row2Y, boxW, boxH,
                "APU Package Power", "Press Enter or Space to toggle APU Power trend highlight on the live graph.",
                Loc.T("Tip_Init_Power", "APU Package Power (CPU + iGPU + SoC Telemetry & VRM Limits)\r\nLeft-click to highlight Power Trend on the big graph • Right-click to reset peaks."),
                () => _sessionStats.PowerHistory);

            _ambientTile = CreateTelemetryTile(statusCard, 9, "CHASSIS", "--°C", false,
                12 + (boxW + boxGapX) * 1, row2Y, boxW, boxH,
                "Chassis Ambient Temperature", "Press Enter or Space to toggle Chassis Ambient trend highlight on the live graph.",
                Loc.T("Tip_Init_Chassis", "Motherboard Chassis Ambient, Chipset (PCH) & VRM Temperature\r\nLeft-click to toggle Live Trend • Right-click to reset peaks."),
                () => _sessionStats.AmbientHistory);

            _fpsTile = CreateTelemetryTile(statusCard, 15, "FPS", "-- FPS", false,
                12 + (boxW + boxGapX) * 2, row2Y, boxW, boxH,
                "Live Frame Rate", "Press Enter or Space to toggle between Live Performance and Live Trend graphs.",
                Loc.T("Tip_Init_Fps", "Live Frame Rate (FPS), Frametime, 1%/0.1% Lows & Latency (RTSS / Native ETW)\r\nLeft-click to toggle Live Perf / Live Trend • Right-click to reset peaks."),
                () => _sessionStats.FpsHistory);

            _fan1Tile = CreateTelemetryTile(statusCard, 4, "APU FAN", "-- RPM", true,
                12, 232, boxW, boxH,
                "APU Fan Speed", "Press Enter or Space to toggle APU Fan speed trend highlight on the live graph.",
                Loc.T("Tip_Init_ApuFan", "APU / CPU Fan Tachometer & Active Duty\r\nLeft-click to highlight APU Fan • Click again to open APU Fan curve • Right-click to reset peaks."),
                () => _sessionStats.Fan1RpmHistory);

            _fan2Tile = CreateTelemetryTile(statusCard, 5, "SYS FAN", "-- RPM", true,
                12 + (boxW + boxGapX) * 1, 232, boxW, boxH,
                "System Fan Speed", "Press Enter or Space to toggle System Fan speed trend highlight on the live graph.",
                Loc.T("Tip_Init_SysFan", "System RAM / NVMe Fan Tachometer & Active Duty\r\nLeft-click to highlight Sys Fan • Click again to open Sys Fan curve • Right-click to reset peaks."),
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
                    string.Format(Loc.T("Tip_Init_ExtraFan", "Extra NAS Fan {0} Tachometer & Active Duty\r\nLeft-click to highlight on Live Trend • Click again to open its Tuning Tab."), fanId),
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
            Label modeStaticLbl = AddStaticLabel(statusCard, Loc.T("Status_ModeLabel", "Mode:"), 12, 231, 52, 19);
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

            Label apuStaticLbl = AddStaticLabel(statusCard, Loc.T("Status_ApuFanLabel", "APU Fan:"), 332, 231, 68, 19);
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

            Label sysStaticLbl = AddStaticLabel(statusCard, Loc.T("Status_SysFanLabel", "Sys Fan:"), 630, 231, 84, 19);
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
            Panel modeCard = CreateSectionCard(Loc.T("Section_Curves", "Modes, Fan Curves & Live Telemetry Graph"), 370, 366);
            _modeCardPanel = modeCard;
            _modeHeaderLabel = _sectionHeaders.Count > 0 ? _sectionHeaders[_sectionHeaders.Count - 1] : null;

            // Row 1 (y=8): Tab Selector Row — flush-aligned across x=8..1064 (5 × 208px with 4px gaps)
            _tabLiveGraphBtn = new Button
            {
                Text = Loc.T("Tab_LiveTrend", "● Live Trend"),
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
                Text = Loc.T("Tab_LivePerf", "● Live Perf"),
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
                Text = Loc.T("Tab_Sensors", "● Sensors"),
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
            _uiToolTip.SetToolTip(_tabSensorsBtn, Loc.T("Tip_SensorsTab",
                "HWiNFO64-style live sensor table (Current / Min / Max / Avg) with Simple & Full views, search filter, and detachable Pop-Out window."));

            _tabApuCurveBtn = new Button
            {
                Text = string.Format("● {0}: {1}", Loc.T("Label_ApuFan", "APU FAN"), Loc.T("Mode_Balanced", "Balanced")),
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
                Text = string.Format("● {0}: {1}", Loc.T("Label_SysFan", "SYS FAN"), Loc.T("Mode_Balanced", "Balanced")),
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
                Text = Loc.T("Tab_OsdStudio", "● OSD Studio"),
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
                Text = Loc.T("Btn_CalibrateBasic", "🎯 Calibrate Fans (3-Pass)"),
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
            _fanTargetLabel = AddStaticLabel(modeCard, Loc.T("Label_Target", "Target:"), 8, 79, 58, 22);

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
                Text = Loc.T("Btn_UseCurve", "Use Curve"),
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
                Text = Loc.T("Btn_AutoTune", "✨ Auto-Tune"),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Location = new Point(612, 76),
                Size = new Size(114, 26),
                Cursor = Cursors.Hand
            };
            _autoTuneCustomBtn.FlatAppearance.BorderSize = 0;
            _autoTuneCustomBtn.Click += (s, e) => RunAutoTuneCurveInteractive(this, false);
            modeCard.Controls.Add(_autoTuneCustomBtn);
            _uiToolTip.SetToolTip(_autoTuneCustomBtn, Loc.T("Tip_AutoTuneCurve",
                "Synthesizes an optimal 5-point fan curve for the selected fan tab tailored to its calibrated anti-stall floor,\r\nobserved idle baseline (anti-hunting), and active power envelope.\r\n⚠ Best run when your PC is idle with no heavy workloads running."));

            _addCustomBtn = new Button
            {
                Text = Loc.T("Btn_New", "+ New"),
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
                Text = Loc.T("Btn_Import", "⬇ Import"),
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
            _uiToolTip.SetToolTip(_importCurveBtn, Loc.T("Tip_ImportCurve",
                "Import a shared versioned MiniFanControl curve (.json) file.\r\nAutomatically validates schema and clamps non-zero points to your local calibrated anti-stall floor."));

            _exportCurveBtn = new Button
            {
                Text = Loc.T("Btn_Export", "⬆ Export"),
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
            _uiToolTip.SetToolTip(_exportCurveBtn, Loc.T("Tip_ExportCurve",
                "Export the active APU + Sys fan curve to a versioned .json file (includes hardware & calibration metadata for community sharing)."));

            _deleteCustomBtn = new Button
            {
                Text = Loc.T("Btn_Del", "Del"),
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
            Panel fanCard = CreateSectionCard(Loc.T("Section_Manual", "Manual Fan Control"), 736, 84);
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
                Loc.T("Tip_CalibBadge", "Shows when your fans were last calibrated and their minimum anti-stall PWM %.\r\nClick to run the 3-pass real-time Fan Calibration Wizard.\r\n⚠ Fans drop to 0 RPM briefly during calibration — run when idle with no heavy load."));

            _fan1SliderStaticLbl = AddStaticLabel(fanCard, Loc.T("Label_ManualFan1", "APU / CPU Fan:"), 12, 10, 118, 24);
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
                Text = Loc.T("Btn_Auto", "Auto"),
                FlatStyle = FlatStyle.Flat,
                Location = new Point(978, 8),
                Size = new Size(86, 26),
                Cursor = Cursors.Hand
            };
            _fan1AutoBtn.FlatAppearance.BorderSize = 0;
            _fan1AutoBtn.Click += (s, e) => ApplyFan(1, 0);
            fanCard.Controls.Add(_fan1AutoBtn);

            _fan2SliderStaticLbl = AddStaticLabel(fanCard, Loc.T("Label_ManualFan2", "Sys / RAM Fan:"), 12, 46, 118, 24);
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
                Text = Loc.T("Btn_Auto", "Auto"),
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
            Panel optCard = CreateSectionCard(Loc.T("Section_Options", "Options"), 846, 78);
            _optCardPanel = optCard;
            _optHeaderLabel = _sectionHeaders.Count > 0 ? _sectionHeaders[_sectionHeaders.Count - 1] : null;

            _samplingLabel = new Label
            {
                Text = Loc.T("Label_Sampling", "Sampling:"),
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
            string samplingTip = Loc.T("Tip_Sampling", "Frequency at which MiniFanControl samples EC hardware registers, AMD GPU telemetry, and evaluates fan curves.");
            _uiToolTip.SetToolTip(_samplingCombo, samplingTip);
            _uiToolTip.SetToolTip(_samplingLabel, samplingTip);

            _showCpuTrayCb = new CheckBox
            {
                Text = Loc.T("Opt_ShowCpuTray", "Show CPU temp in taskbar"),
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
                Text = Loc.T("Opt_ShowGpuTray", "Show iGPU temp in taskbar"),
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
                Text = Loc.T("Opt_ShowOsd", "Show In-Game OSD overlay"),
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
                Text = Loc.T("Btn_Config", "⚙ Config..."),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                Location = new Point(232, 28),
                Size = new Size(84, 23),
                Cursor = Cursors.Hand
            };
            _optCardOsdConfigBtn.FlatAppearance.BorderSize = 0;
            _optCardOsdConfigBtn.Click += (s, e) => OpenOsdConfigTab();
            optCard.Controls.Add(_optCardOsdConfigBtn);
            _uiToolTip.SetToolTip(_optCardOsdConfigBtn, Loc.T("Tip_OsdConfigBtn", "Open the dedicated OSD Studio tab to configure live graphs, placement, opacity and metrics"));

            _lockOverlayCb = new CheckBox
            {
                Text = Loc.T("Opt_LockOsd", "Lock OSD (click-through)"),
                Location = new Point(340, 29),
                Size = new Size(300, 22),
                Checked = _lockOverlay
            };
            _lockOverlayCb.CheckedChanged += (s, e) => SetOverlayLocked(_lockOverlayCb.Checked);
            optCard.Controls.Add(_lockOverlayCb);

            _autostartCb = new CheckBox
            {
                Text = Loc.T("Opt_Autostart", "Start automatically on Windows login"),
                Location = new Point(12, 52),
                Size = new Size(310, 22),
                Checked = IsAutostartEnabled()
            };
            _autostartCb.CheckedChanged += (s, e) => ToggleAutostart();
            optCard.Controls.Add(_autostartCb);

            _alwaysOnTopCb = new CheckBox
            {
                Text = Loc.T("Opt_AlwaysOnTop", "Keep app on top"),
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
            _uiToolTip.SetToolTip(_alwaysOnTopCb, Loc.T("Tip_AlwaysOnTop", "Keep the MiniFanControl window above all other windows (including games in borderless/windowed mode)."));
            _uiToolTip.SetToolTip(_autostartCb, Loc.T("Tip_Autostart",
                "Registers an elevated Windows Scheduled Task (MiniFanControl_Autostart)\r\nso MiniFanControl starts on Windows login without a UAC prompt."));

            _useFahrenheitCb = new CheckBox
            {
                Text = Loc.T("Opt_UseFahrenheit", "Use Fahrenheit (°F)"),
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
            _uiToolTip.SetToolTip(_useFahrenheitCb, Loc.T("Tip_UseFahrenheit", "Display all temperatures in Fahrenheit (°F) across telemetry cards, graphs, tray icons, and the OSD overlay."));

            _trayCb = new CheckBox
            {
                Text = Loc.T("Opt_CloseToTray", "Close button minimizes to tray"),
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
                Text = Loc.T("Status_Initializing", "⏳ Initializing…"),
                Font = new Font("Segoe UI", 8.75f, FontStyle.Regular),
                Location = new Point(14, 950),
                Size = new Size(820, 20)
            };
            Controls.Add(_statusBarLabel);

            _allAutoBtn = new Button
            {
                Text = Loc.T("Btn_ResetAuto", "Reset Auto"),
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
                Text = Loc.T("Btn_Close", "Close"),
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
                Text = Loc.T("Section_WideMonitor", "LIVE TELEMETRY & PERFORMANCE MONITOR"),
                Font = new Font("Segoe UI", 9.0f, FontStyle.Bold),
                Location = new Point(10, 9),
                Size = new Size(340, 20),
                UseMnemonic = false
            };
            _wideRightPanel.Controls.Add(_wideRightHeaderLabel);

            _wideTrendBtn = new Button
            {
                Text = Loc.T("Tab_LiveTrend", "● Live Trend"),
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
                Text = Loc.T("Tab_LivePerf", "● Live Perf"),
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
                Text = Loc.T("Tab_Sensors", "● Sensors"),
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
                MarkSensorsTabDiscovered();
                UpdateWideLayout();
                PushSensorsTableSnapshot();
                InvalidateAllMetricBoxes();
            };
            _wideRightPanel.Controls.Add(_wideSensorsBtn);

            _wideAllPoppedOutLabel = new Label
            {
                Text = Loc.T("Wide_AllPoppedOut", "All monitor views are popped out.\r\nClick any tab above to focus its window, or click ↙ Dock / close a window to re-dock."),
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

        private void ApplyTileSlotLayout(TelemetryTileControl tile, TileSlotLayout slot)
        {
            if (tile == null) return;
            if (slot.Visible)
            {
                tile.Location = new Point(S(slot.LogicalBounds.X), S(slot.LogicalBounds.Y));
                tile.Size = new Size(S(slot.LogicalBounds.Width), S(slot.LogicalBounds.Height));
                tile.Visible = true;
            }
            else
            {
                tile.Visible = false;
            }
        }

        private int GetStatusExtraTileShift()
        {
            return DashboardLayoutCalculator.ComputeStatusExtraTileShift(_basicDashboardMode, _hasDualFans, _visibleExtraFanCount);
        }

        private void ApplyDynamicVerticalLayout(int rawClientH)
        {
            if (_modeCardPanel == null || _optCardPanel == null)
                return;

            DashboardVerticalLayout vl = DashboardLayoutCalculator.ComputeVerticalLayout(
                _basicDashboardMode, _hasDualFans, _visibleExtraFanCount, _manualFanControlVisible, rawClientH, S);

            // Bottom status bar
            if (_statusBarLabel != null) _statusBarLabel.Location = new Point(S(14), vl.StatusBarY);
            if (_allAutoBtn != null) _allAutoBtn.Location = new Point(S(850), vl.BottomButtonsY);
            if (_closeBtn != null) _closeBtn.Location = new Point(S(966), vl.BottomButtonsY);

            // Options section
            if (_optHeaderLabel != null) _optHeaderLabel.Location = new Point(S(14), vl.OptHeaderY);
            _optCardPanel.Location = new Point(S(14), vl.OptCardY);
            if (_errorBanner != null) _errorBanner.Location = new Point(S(14), vl.OptCardY);

            if (_modeHeaderLabel != null)
            {
                _modeHeaderLabel.Location = new Point(S(14), vl.ModeHeaderTop);
                _modeHeaderLabel.Text = _basicDashboardMode
                    ? Loc.T("Section_CurvesBasic", "Fan Modes & Curves (Basic Mode)")
                    : Loc.T("Section_Curves", "Modes, Fan Curves & Live Telemetry Graph");
            }
            if (_modeCardPanel.Top != vl.ModeCardTop)
                _modeCardPanel.Top = vl.ModeCardTop;

            // Manual Fan Control section
            if (_manualFanHeaderLabel != null)
            {
                _manualFanHeaderLabel.Location = new Point(S(14), vl.FanHeaderY);
                _manualFanHeaderLabel.Visible = vl.EffectiveManualVisible;
            }
            if (_calibBadgeLabel != null)
            {
                _calibBadgeLabel.Location = new Point(S(544), vl.FanHeaderY - S(2));
                _calibBadgeLabel.Visible = vl.EffectiveManualVisible;
            }
            if (_fanCardPanel != null)
            {
                _fanCardPanel.Location = new Point(S(14), vl.FanCardY);
                _fanCardPanel.Height = vl.FanCardHeight;
                _fanCardPanel.Visible = vl.EffectiveManualVisible;
            }

            if (_modeCardPanel.Height != vl.ModeCardHeight)
                _modeCardPanel.Height = vl.ModeCardHeight;

            if (_curveHintLabel != null)
                _curveHintLabel.Location = new Point(S(8), vl.HintY);

            if (_curveCanvas != null)
            {
                _curveCanvas.Location = new Point(S(8), S(106));
                _curveCanvas.Size = new Size(S(1056), vl.CurveHeight);
            }

            if (_osdConfigPanel != null)
            {
                _osdConfigPanel.Location = new Point(S(8), S(41));
                _osdConfigPanel.Size = new Size(S(1056), vl.CanvasHeight + 1);
                _osdConfigPanel.UpdateScrollPanelHeight(vl.CanvasHeight + 1);
            }

            if (_liveCanvas != null && !_liveCanvas.IsPoppedOut && _liveCanvas.Parent == _modeCardPanel)
            {
                _liveCanvas.Location = new Point(S(8), S(42));
                _liveCanvas.Size = new Size(S(1056), vl.CanvasHeight);
            }
            if (_perfCanvas != null && !_perfCanvas.IsPoppedOut && _perfCanvas.Parent == _modeCardPanel)
            {
                _perfCanvas.Location = new Point(S(8), S(42));
                _perfCanvas.Size = new Size(S(1056), vl.CanvasHeight);
            }
            if (_sensorsTable != null && !_sensorsTable.IsPoppedOut && _sensorsTable.Parent == _modeCardPanel)
            {
                _sensorsTable.Location = new Point(S(8), S(42));
                _sensorsTable.Size = new Size(S(1056), vl.CanvasHeight);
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
            _viewModeToggleBtn.Text = _basicDashboardMode ? Loc.T("Btn_Basic", "◉ Basic") : Loc.T("Btn_Advanced", "✦ Advanced");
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
                bool showWideBadge = DashboardSessionPresenter.ShouldShowSensorsNewBadge(
                    _settings != null && _settings.SensorsTabDiscovered, sensPop, _wideRightMode == 2);
                string sensTxt = DashboardSessionPresenter.FormatSensorsTabLabel(sensPop, showWideBadge, true);
                if (_wideSensorsBtn.Text != sensTxt) _wideSensorsBtn.Text = sensTxt;
                Win11VisualStyle.StylePillButton(_wideSensorsBtn, pal, _wideRightMode == 2 && !sensPop);
            }
        }

    }
}
