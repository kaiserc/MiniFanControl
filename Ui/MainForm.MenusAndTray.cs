using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace MiniFanControl
{
    public partial class MainForm
    {
        private void ApplyFanLayoutMode()
        {
            if (_curveCanvas != null)
            {
                if (!_hasDualFans && _curveCanvas.EditSysFan)
                {
                    _curveCanvas.EditSysFan = false;
                }
                _curveCanvas.ShowSecondaryCurve = _hasDualFans;
                _curveCanvas.Invalidate();
            }
            if (_liveCanvas != null)
            {
                _liveCanvas.HasDualFans = _hasDualFans;
                _liveCanvas.Invalidate();
            }

            if (_tabApuCurveBtn != null && _tabSysCurveBtn != null && _tabLiveGraphBtn != null && _tabPerfGraphBtn != null && _tabOsdConfigBtn != null)
            {
                int exCount = _visibleExtraFanCount;
                if (_basicDashboardMode)
                {
                    _tabLiveGraphBtn.Visible = false;
                    _tabPerfGraphBtn.Visible = false;
                    _tabOsdConfigBtn.Visible = false;
                    if (_basicCalibrateBtn != null)
                    {
                        _basicCalibrateBtn.Location = new Point(S(748), S(8));
                        _basicCalibrateBtn.Size = new Size(S(316), S(28));
                        _basicCalibrateBtn.Visible = true;
                    }
                    const int gap = 4;
                    int totalW = 734;
                    int fanTabs = _hasDualFans ? (2 + exCount) : 1;
                    int totalTabs = fanTabs + (_tabSensorsBtn != null ? 1 : 0);
                    int eachW = (totalW - gap * (totalTabs - 1)) / totalTabs;
                    int curX = 8;
                    _tabApuCurveBtn.Location = new Point(S(curX), S(8));
                    _tabApuCurveBtn.Size = new Size(S(eachW), S(28));
                    _tabApuCurveBtn.Visible = true;
                    curX += eachW + gap;
                    if (_hasDualFans)
                    {
                        _tabSysCurveBtn.Location = new Point(S(curX), S(8));
                        _tabSysCurveBtn.Size = new Size(S(eachW), S(28));
                        _tabSysCurveBtn.Visible = true;
                        curX += eachW + gap;
                        for (int e = 0; e < _tabExtraCurveBtns.Length; e++)
                        {
                            Button eb = _tabExtraCurveBtns[e];
                            if (eb == null) continue;
                            if (e < exCount)
                            {
                                eb.Location = new Point(S(curX), S(8));
                                eb.Size = new Size(S(eachW), S(28));
                                eb.Visible = true;
                                curX += eachW + gap;
                            }
                            else
                            {
                                eb.Visible = false;
                            }
                        }
                    }
                    else
                    {
                        _tabSysCurveBtn.Visible = false;
                        for (int e = 0; e < _tabExtraCurveBtns.Length; e++)
                        {
                            if (_tabExtraCurveBtns[e] != null) _tabExtraCurveBtns[e].Visible = false;
                        }
                    }
                    if (_tabSensorsBtn != null)
                    {
                        int sensW = Math.Max(eachW, (8 + totalW) - curX);
                        _tabSensorsBtn.Location = new Point(S(curX), S(8));
                        _tabSensorsBtn.Size = new Size(S(sensW), S(28));
                        _tabSensorsBtn.Visible = true;
                    }
                }
                else
                {
                    _tabLiveGraphBtn.Visible = true;
                    _tabOsdConfigBtn.Visible = true;
                    if (_basicCalibrateBtn != null) _basicCalibrateBtn.Visible = false;
                    const int gap = 4;
                    int totalW = 1056;
                    int fanTabs = _hasDualFans ? (2 + exCount) : 1;
                    int totalTabs = 3 + (_tabSensorsBtn != null ? 1 : 0) + fanTabs;
                    int eachW = (totalW - gap * (totalTabs - 1)) / totalTabs;
                    int curX = 8;

                    _tabLiveGraphBtn.Location = new Point(S(curX), S(8));
                    _tabLiveGraphBtn.Size = new Size(S(eachW), S(28));
                    curX += eachW + gap;

                    _tabPerfGraphBtn.Location = new Point(S(curX), S(8));
                    _tabPerfGraphBtn.Size = new Size(S(eachW), S(28));
                    _tabPerfGraphBtn.Visible = true;
                    curX += eachW + gap;

                    if (_tabSensorsBtn != null)
                    {
                        _tabSensorsBtn.Location = new Point(S(curX), S(8));
                        _tabSensorsBtn.Size = new Size(S(eachW), S(28));
                        _tabSensorsBtn.Visible = true;
                        curX += eachW + gap;
                    }

                    _tabApuCurveBtn.Location = new Point(S(curX), S(8));
                    _tabApuCurveBtn.Size = new Size(S(eachW), S(28));
                    _tabApuCurveBtn.Visible = true;
                    curX += eachW + gap;

                    if (_hasDualFans)
                    {
                        _tabSysCurveBtn.Location = new Point(S(curX), S(8));
                        _tabSysCurveBtn.Size = new Size(S(eachW), S(28));
                        _tabSysCurveBtn.Visible = true;
                        curX += eachW + gap;
                        for (int e = 0; e < _tabExtraCurveBtns.Length; e++)
                        {
                            Button eb = _tabExtraCurveBtns[e];
                            if (eb == null) continue;
                            if (e < exCount)
                            {
                                eb.Location = new Point(S(curX), S(8));
                                eb.Size = new Size(S(eachW), S(28));
                                eb.Visible = true;
                                curX += eachW + gap;
                            }
                            else
                            {
                                eb.Visible = false;
                            }
                        }
                    }
                    else
                    {
                        _tabSysCurveBtn.Visible = false;
                        for (int e = 0; e < _tabExtraCurveBtns.Length; e++)
                        {
                            if (_tabExtraCurveBtns[e] != null) _tabExtraCurveBtns[e].Visible = false;
                        }
                    }

                    int osdW = Math.Max(eachW, (8 + totalW) - curX);
                    _tabOsdConfigBtn.Location = new Point(S(curX), S(8));
                    _tabOsdConfigBtn.Size = new Size(S(osdW), S(28));
                }
            }

            if (_cpuTile != null && _fan1Tile != null && _fan2Tile != null)
            {
                DashboardTileGridLayout grid = DashboardLayoutCalculator.ComputeTileGridLayout(
                    _basicDashboardMode, _hasDualFans, _visibleExtraFanCount);

                ApplyTileSlotLayout(_cpuTile, grid.Cpu);
                ApplyTileSlotLayout(_gpuTile, grid.Gpu);
                ApplyTileSlotLayout(_ramTile, grid.Ram);
                ApplyTileSlotLayout(_nvmeTile, grid.Nvme);
                ApplyTileSlotLayout(_pwrTile, grid.Power);
                ApplyTileSlotLayout(_ambientTile, grid.Chassis);
                ApplyTileSlotLayout(_fpsTile, grid.Fps);
                ApplyTileSlotLayout(_fan1Tile, grid.Fan1);
                ApplyTileSlotLayout(_fan2Tile, grid.Fan2);
                for (int e = 0; e < _extraFanTiles.Length; e++)
                    ApplyTileSlotLayout(_extraFanTiles[e], grid.ExtraFans[e]);

                if (_statusCardPanel != null) _statusCardPanel.Height = S(grid.StatusCardHeightLogical);
                SetStatusSummaryRowY(grid.SummaryRowYLogical);

                // Layout & visibility of adaptive extra manual fan sliders
                // Single extra fan (3-fan desktop/NAS): full-width row matching CPU Fan & Sys Fan alignment.
                // 2..4 extra fans (4..6-fan NAS): compact 2-column rows below Sys Fan slider.
                bool singleFullWidthExtra = (_visibleExtraFanCount == 1);
                for (int e = 0; e < _extraFanSliders.Length; e++)
                {
                    bool showEx = (!_basicDashboardMode && e < _visibleExtraFanCount);
                    if (singleFullWidthExtra && e == 0)
                    {
                        int baseY = 82;
                        if (_extraFanSliderLabels[e] != null)
                        {
                            _extraFanSliderLabels[e].Location = new Point(S(12), S(baseY + 4));
                            _extraFanSliderLabels[e].Size = new Size(S(118), S(24));
                            _extraFanSliderLabels[e].Visible = showEx;
                        }
                        if (_extraFanSliders[e] != null)
                        {
                            _extraFanSliders[e].Location = new Point(S(134), S(baseY));
                            _extraFanSliders[e].Size = new Size(S(758), S(32));
                            _extraFanSliders[e].Visible = showEx;
                        }
                        if (_extraFanSliderPcts[e] != null)
                        {
                            _extraFanSliderPcts[e].Location = new Point(S(898), S(baseY + 4));
                            _extraFanSliderPcts[e].Size = new Size(S(72), S(24));
                            _extraFanSliderPcts[e].Visible = showEx;
                        }
                        if (_extraFanAutoBtns[e] != null)
                        {
                            _extraFanAutoBtns[e].Location = new Point(S(978), S(baseY + 2));
                            _extraFanAutoBtns[e].Size = new Size(S(86), S(28));
                            _extraFanAutoBtns[e].Visible = showEx;
                        }
                        continue;
                    }
                    int row = e / 2;
                    int col = e % 2;
                    int baseX = col == 0 ? 12 : 548;
                    int rowY = 82 + row * 34;
                    if (_extraFanSliderLabels[e] != null)
                    {
                        _extraFanSliderLabels[e].Location = new Point(S(baseX), S(rowY + 4));
                        _extraFanSliderLabels[e].Size = new Size(S(96), S(22));
                        _extraFanSliderLabels[e].Visible = showEx;
                    }
                    if (_extraFanSliders[e] != null)
                    {
                        _extraFanSliders[e].Location = new Point(S(baseX + 100), S(rowY));
                        _extraFanSliders[e].Size = new Size(S(280), S(30));
                        _extraFanSliders[e].Visible = showEx;
                    }
                    if (_extraFanSliderPcts[e] != null)
                    {
                        _extraFanSliderPcts[e].Location = new Point(S(baseX + 384), S(rowY + 4));
                        _extraFanSliderPcts[e].Size = new Size(S(56), S(22));
                        _extraFanSliderPcts[e].Visible = showEx;
                    }
                    if (_extraFanAutoBtns[e] != null)
                    {
                        _extraFanAutoBtns[e].Location = new Point(S(baseX + 444), S(rowY + 2));
                        _extraFanAutoBtns[e].Size = new Size(S(72), S(26));
                        _extraFanAutoBtns[e].Visible = showEx;
                    }
                }
            }

            UpdateWriteControlEnabledStates();

            UpdateCurveTabStyles();
            UpdateCurveHint();
            UpdateCalibrationBadge();
        }

        private void SetStatusSummaryRowY(int logicalY)
        {
            int sy = S(logicalY);
            if (_statusModeStaticLbl != null) _statusModeStaticLbl.Location = new Point(S(12), sy);
            if (_modeLabel != null) _modeLabel.Location = new Point(S(62), sy);
            if (_statusApuStaticLbl != null) _statusApuStaticLbl.Location = new Point(S(332), sy);
            if (_pct1Label != null) _pct1Label.Location = new Point(S(400), sy);
            if (_statusSysStaticLbl != null) _statusSysStaticLbl.Location = new Point(S(630), sy);
            if (_pct2Label != null) _pct2Label.Location = new Point(S(716), sy);
            if (_extraFansLabel != null) _extraFansLabel.Location = new Point(S(840), sy);
        }

        private static ToolStripMenuItem AddToolMenuItem(ContextMenuStrip menu, string text, string tooltip, EventHandler onClick)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(text, null, onClick);
            if (!string.IsNullOrEmpty(tooltip))
            {
                item.ToolTipText = tooltip;
                item.AutoToolTip = false;
            }
            menu.Items.Add(item);
            return item;
        }

        private ContextMenuStrip CreateDriversAndToolsMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ShowItemToolTips = true;
            bool svcInstalled = !_isUnitTest && WindowsServiceHost.IsServiceInstalled();

            AddToolMenuItem(menu,
                Loc.T("Menu_SetupAssistant", "✨ First-Time Setup Assistant && Auto-Tune Guide..."),
                Loc.T("MenuTip_SetupAssistant", "Opens the 2-step guided setup to calibrate your fan spin-up floor and generate an Auto-Tuned curve.\r\n⚠ Fans drop to 0 RPM briefly during calibration — best run when your PC is idle."),
                (s, e) => ShowSetupAssistantDialog(true));
            AddToolMenuItem(menu,
                string.Format(Loc.T("Menu_WhatsNew", "★ What's New in v{0} (Sensors, Pop-Outs && Targets)..."), APP_VERSION),
                Loc.T("MenuTip_WhatsNew", "Quick overview of the HWiNFO64-style Sensors tab, detachable Pop-Out windows, per-fan Temperature Target selector, and Standby OLED theme."),
                (s, e) => ShowWhatsNewDialog(true));
            AddToolMenuItem(menu,
                (_sensorsTable != null && _sensorsTable.IsPoppedOut)
                    ? Loc.T("Menu_DockSensors", "↙ Dock Live Sensors Table Back Into Main Window")
                    : Loc.T("Menu_PopOutSensors", "⧉ Pop Out Live Sensors Table (HWiNFO64 Style)..."),
                Loc.T("MenuTip_PopOutSensors", "Detaches the live Current / Min / Max / Avg hardware sensors table into its own resizable window (stays live even when main window is minimized or in tray)."),
                (s, e) => ToggleSensorsPopOut());
            AddToolMenuItem(menu,
                (_liveCanvas != null && _liveCanvas.IsPoppedOut)
                    ? Loc.T("Menu_DockTrend", "↙ Dock Live Trend Graph Back Into Main Window")
                    : Loc.T("Menu_PopOutTrend", "⧉ Pop Out Live Trend Graph..."),
                Loc.T("MenuTip_PopOutTrend", "Detaches the multi-sensor historical Live Trend chart into its own resizable floating window (stays live even when main window is minimized or in tray)."),
                (s, e) => ToggleLiveTrendPopOut());
            AddToolMenuItem(menu,
                (_perfCanvas != null && _perfCanvas.IsPoppedOut)
                    ? Loc.T("Menu_DockPerf", "↙ Dock Live Performance Graph Back Into Main Window")
                    : Loc.T("Menu_PopOutPerf", "⧉ Pop Out Live Performance Graph..."),
                Loc.T("MenuTip_PopOutPerf", "Detaches the real-time FPS & frametime Live Performance chart into its own resizable floating window (stays live even when main window is minimized or in tray)."),
                (s, e) => ToggleLivePerfPopOut());
            menu.Items.Add(new ToolStripSeparator());

            string calMenuLabel = string.IsNullOrEmpty(FanCurveProfile.LastCalibratedDate)
                ? Loc.T("Menu_CalibrateUncalibrated", "Calibrate Fans (Not Yet Calibrated — Default 30% Min)...")
                : string.Format(Loc.T("Menu_CalibrateDone", "Calibrate Fans (✓ Last: {0} • Min {1}%)..."),
                    FanCurveProfile.LastCalibratedDate, FanCurveProfile.ApuMinSpinPct);
            AddToolMenuItem(menu,
                calMenuLabel,
                Loc.T("MenuTip_Calibrate", "Measures each fan's real minimum spin-up PWM floor (+2% safety margin) and max RPM.\r\n⚠ Fans drop to 0 RPM briefly per pass — run when idle with no games or heavy tasks running."),
                (s, e) => RunGuiFanCalibration());

            string layoutLabel = _hasDualFans
                ? Loc.T("Menu_FanLayout2", "Fan Layout: 2 Fans (APU + Sys) — Click for 1-Fan Mode")
                : Loc.T("Menu_FanLayout1", "Fan Layout: 1 Fan (APU Only) — Click for 2-Fan Mode");
            AddToolMenuItem(menu,
                layoutLabel,
                Loc.T("MenuTip_FanLayout", "Switch between dual-fan layout (APU cooler + RAM/NVMe Sys fan) and single-fan Mini PC layout."),
                (s, e) => ToggleDualFanMode());
            if (_demoMode && _demo != null)
            {
                ToolStripMenuItem demoLayoutSub = new ToolStripMenuItem(string.Format(Loc.T("Menu_DemoFanLayout", "🧪 Demo Fan Layout ({0})"), _demo.SimulatedLayoutName));
                demoLayoutSub.ToolTipText = Loc.T("Tip_DemoChassisLayout", "Preview how MiniFanControl renders 2-fan Mini PCs vs 3-fan, 4-fan (PWM-only PCIe), and 6-fan NAS chassis in Demo Mode.");
                demoLayoutSub.AutoToolTip = false;
                int[] demoCounts = new int[] { 2, 3, 4, 6 };
                string[] demoLabels = new string[]
                {
                    Loc.T("Menu_DemoLayout2", "2-Fan Mini PC (Standard APU + Sys)"),
                    Loc.T("Menu_DemoLayout3", "3-Fan NAS (AOOSTAR WTR MAX — APU + SSD + HDD Bay)"),
                    Loc.T("Menu_DemoLayout4", "4-Fan NAS (Minisforum N5 — + PWM-Only PCIe Fan)"),
                    Loc.T("Menu_DemoLayout6", "6-Fan NAS Workstation (APU + Sys + 2x HDD + PCIe + Rear)")
                };
                for (int d = 0; d < demoCounts.Length; d++)
                {
                    int targetCount = demoCounts[d];
                    ToolStripMenuItem dItem = new ToolStripMenuItem(demoLabels[d], null, (s, e) =>
                    {
                        _demo.SimulatedFanCount = targetCount;
                        if (targetCount >= 2 && !_hasDualFans)
                        {
                            _hasDualFans = true;
                            if (_controller != null) _controller.HasDualFans = true;
                            ApplyFanLayoutMode();
                        }
                        RebuildDriversMenu();
                        RefreshStatus();
                    });
                    dItem.Checked = (_demo.SimulatedFanCount == targetCount);
                    demoLayoutSub.DropDownItems.Add(dItem);
                }
                menu.Items.Add(demoLayoutSub);
            }
            menu.Items.Add(new ToolStripSeparator());

            string osdToggleLabel = _showOverlay ? Loc.T("Menu_OsdHide", "Hide In-Game OSD Overlay") : Loc.T("Menu_OsdShow", "Show In-Game OSD Overlay");
            AddToolMenuItem(menu,
                osdToggleLabel,
                Loc.T("MenuTip_OsdToggle", "Show or hide the hook-free floating In-Game OSD overlay (hotkey: Ctrl+Alt+F9)."),
                (s, e) =>
                {
                    if (_showOverlayCb != null) _showOverlayCb.Checked = !_showOverlayCb.Checked;
                    else SetOverlayVisible(!_showOverlay);
                });

            string osdStyleLabel = _osd.VerticalLayout
                ? Loc.T("Menu_OsdLayoutVert", "OSD Layout: Vertical Stack — Click for Horizontal Bar")
                : Loc.T("Menu_OsdLayoutHoriz", "OSD Layout: Horizontal Bar — Click for Vertical Stack");
            AddToolMenuItem(menu,
                osdStyleLabel,
                Loc.T("MenuTip_OsdLayout", "Toggle the In-Game OSD between a compact Vertical Stack and a wide top/bottom Horizontal Bar."),
                (s, e) => ToggleOverlayLayoutStyle());

            string osdLockLabel = _lockOverlay
                ? Loc.T("Menu_OsdUnlock", "Unlock OSD Overlay (Allow Mouse Drag)")
                : Loc.T("Menu_OsdLock", "Lock OSD Overlay (Click-Through Mode)");
            AddToolMenuItem(menu,
                osdLockLabel,
                Loc.T("MenuTip_OsdLock", "When locked, mouse clicks pass straight through the OSD to your game. Unlock to reposition it by dragging."),
                (s, e) =>
                {
                    if (_lockOverlayCb != null) _lockOverlayCb.Checked = !_lockOverlayCb.Checked;
                    else SetOverlayLocked(!_lockOverlay);
                });

            AddToolMenuItem(menu,
                Loc.T("Menu_OsdConfig", "Configure OSD Overlay Studio..."),
                Loc.T("MenuTip_OsdConfig", "Jump to the OSD Studio tab to choose visible sensors, graph modes, scale tier (100%–185%), opacity, and quick snaps."),
                (s, e) => OpenOsdConfigTab());
            menu.Items.Add(new ToolStripSeparator());

            string resetPeaksLabel = _sessionStats.SampleCount > 0
                ? string.Format(Loc.T("Menu_ResetPeaksWithStats", "Reset Session Peaks (Max CPU {0}°C • iGPU {1}°C • NVMe {2}°C • {3}W)"),
                    _sessionStats.MaxCpuTemp, _sessionStats.MaxGpuTemp, _sessionStats.MaxNvmeTemp, _sessionStats.MaxPowerWatts)
                : Loc.T("Menu_ResetPeaks", "Reset Session Peak (Max °C / W) Stats");
            AddToolMenuItem(menu,
                resetPeaksLabel,
                Loc.T("MenuTip_ResetPeaks", "Clears recorded session Min / Avg / Peak temperatures, power, FPS lows, and RPM stats."),
                (s, e) => ResetSessionPeaks());

            string exportCsvLabel = string.Format(Loc.T("Menu_ExportCsv", "📊 Export Session Telemetry (CSV / JSONL — {0} samples)..."), _sessionStats.LoggedRecordCount);
            AddToolMenuItem(menu,
                exportCsvLabel,
                Loc.T("MenuTip_ExportCsv", "Saves all recorded live telemetry samples from this session to a CSV or JSONL file for Excel or benchmark analysis."),
                (s, e) => ExportSessionTelemetryToCsv());

            int trackedRuns = _sessionStats.GetRunHistory(true).Count;
            string summaryLabel = trackedRuns > 0
                ? string.Format(Loc.T("Menu_SessionSummaryRuns", "📋 Gaming && Thermal Session Summary ({0} runs)..."), trackedRuns)
                : Loc.T("Menu_SessionSummary", "📋 Gaming && Thermal Session Summary Report...");
            AddToolMenuItem(menu,
                summaryLabel,
                Loc.T("MenuTip_SessionSummary", "Views or exports a structured summary of session peaks/averages, thermal safety events, and per-game Run History (.txt / .json)."),
                (s, e) => ShowAndExportSessionSummaryReport());

            if (_sessionLogger.IsLogging)
            {
                string stopLogLabel = string.Format(Loc.T("Menu_StopDiskLog", "⏹ Stop Live Disk Log ({0} • {1} rows)"),
                    _sessionLogger.ActiveFormat == SessionLogFormat.Jsonl ? "JSONL" : "CSV",
                    _sessionLogger.WrittenSampleCount);
                AddToolMenuItem(menu,
                    stopLogLabel,
                    Loc.T("MenuTip_DiskLog", "Streams live telemetry samples to disk in CSV or JSONL.") + "\r\n" + (_sessionLogger.ActiveFilePath ?? ""),
                    (s, e) => ToggleContinuousSessionLogging(_sessionLogger.ActiveFormat));
            }
            else
            {
                ToolStripMenuItem diskLogSub = new ToolStripMenuItem(Loc.T("Menu_StartDiskLog", "⏺ Start Continuous Disk Session Log"));
                diskLogSub.ToolTipText = Loc.T("MenuTip_DiskLog", "Streams live telemetry samples to disk in CSV or JSONL with automatic 10 MB / daily rotation & 10-file retention under %LocalAppData%\\MiniFanControl\\logs\\.");
                diskLogSub.AutoToolTip = false;
                diskLogSub.DropDownItems.Add(Loc.T("Menu_DiskLogCsv", "CSV Log (.csv — Excel / CapFrameX compatible)"), null, (s, e) => ToggleContinuousSessionLogging(SessionLogFormat.Csv));
                diskLogSub.DropDownItems.Add(Loc.T("Menu_DiskLogJsonl", "JSONL Log (.jsonl — Grafana / scripts)"), null, (s, e) => ToggleContinuousSessionLogging(SessionLogFormat.Jsonl));
                diskLogSub.DropDownItems.Add(new ToolStripSeparator());
                diskLogSub.DropDownItems.Add(Loc.T("Menu_DiskLogOpenFolder", "📂 Open Session Logs Folder..."), null, (s, e) => OpenSessionLogsFolder());
                diskLogSub.DropDownItems.Add(Loc.T("Menu_DiskLogClear", "🗑 Clear Saved Session Logs..."), null, (s, e) => ClearSavedSessionLogs());
                menu.Items.Add(diskLogSub);
            }

            string mqttLabel = _settings.Mqtt.Enabled
                ? string.Format(Loc.T("Menu_MqttEnabled", "📡 MQTT && Home Assistant ({0})..."), _mqttPublisher.GetStatusSummary())
                : Loc.T("Menu_MqttDisabled", "📡 MQTT && Home Assistant Telemetry (Disabled)...");
            AddToolMenuItem(menu,
                mqttLabel,
                Loc.T("MenuTip_Mqtt", "Configure opt-in read-only MQTT 3.1.1 telemetry publishing & Home Assistant Auto-Discovery (shared by GUI and MiniFanControlService)."),
                (s, e) => ShowMqttSettingsDialog());

            AddToolMenuItem(menu,
                Loc.T("Menu_AutoTuneCurve", "✨ Auto-Tune Optimal Fan Curve (from Telemetry && Calibration)..."),
                Loc.T("MenuTip_AutoTune", "Synthesizes a quiet 5-point fan curve around your calibrated spin floor and current BIOS TDP envelope.\r\n⚠ Best run when your PC is idle so your idle thermal baseline is accurate."),
                (s, e) => RunAutoTuneCurveInteractive(this, false));

            AddToolMenuItem(menu,
                _basicDashboardMode
                    ? Loc.T("Menu_SwitchToAdvanced", "✦ Switch to Advanced Dashboard (Full 8 Sensors && OSD Studio)")
                    : Loc.T("Menu_SwitchToBasic", "◉ Switch to Basic Dashboard (3-Tile Essentials)"),
                Loc.T("MenuTip_DashboardMode", "Toggles between Basic Mode (CPU + Fan tiles, simplified curve, Calibrate & Auto-Tune) and Advanced Mode (all 8 sensors, Live Trend, Perf, OSD Studio & manual sliders)."),
                (s, e) => SetBasicDashboardMode(!_basicDashboardMode, true));

            AddToolMenuItem(menu,
                Loc.T("Menu_ExportCurveJson", "💾 Export Active Fan Curve to JSON File..."),
                Loc.T("MenuTip_ExportCurveJson", "Saves the active APU + Sys curve to a shareable versioned .json file (schemaVersion 1) with hardware & calibration metadata."),
                (s, e) => ExportCurveToJsonFile());

            AddToolMenuItem(menu,
                Loc.T("Menu_ImportCurveJson", "📂 Import Fan Curve from JSON File..."),
                Loc.T("MenuTip_ImportCurveJson", "Loads a shared MiniFanControl curve (.json) file and automatically clamps non-zero points to your local calibrated anti-stall floor."),
                (s, e) => ImportCurveFromJsonFile());

            AddToolMenuItem(menu,
                Loc.T("Menu_CopyCurve", "📋 Copy Active Fan Curve to Clipboard (Share Curve)..."),
                Loc.T("MenuTip_CopyCurve", "Copies your active APU & Sys fan curve points to the clipboard so you can back them up or share them."),
                (s, e) => CopyCurveToClipboard());

            AddToolMenuItem(menu,
                Loc.T("Menu_ImportCurveClip", "📥 Import Fan Curve from Clipboard..."),
                Loc.T("MenuTip_ImportCurveClip", "Loads a shared MiniFanControl fan curve from your clipboard."),
                (s, e) => ImportCurveFromClipboard());

            string safeExitLabel = string.Format(Loc.T("Menu_ExitSafety", "Exit Safety: Restore BIOS Auto on Close ({0})"),
                _restoreAutoOnExit ? Loc.T("Menu_StateEnabled", "✓ Enabled") : Loc.T("Menu_StateDisabledKeepPwm", "Disabled (Keep Custom PWM)"));
            string safeExitTip = Loc.T("MenuTip_ExitSafety",
                "Controls what happens when MiniFanControl completely exits (not minimized).\r\n" +
                "• Enabled (Recommended): Restores safe BIOS Auto fan control on exit/crash.\r\n" +
                "• Disabled: Leaves your last manual/curve PWM active after exit.");
            AddToolMenuItem(menu, safeExitLabel, safeExitTip, (s, e) =>
            {
                _restoreAutoOnExit = !_restoreAutoOnExit;
                SaveSettings();
                RebuildDriversMenu();
                _statusBarLabel.Text = _restoreAutoOnExit
                    ? "✓ Exit Safety enabled: fans restore to BIOS Auto on close"
                    : "ℹ Exit Safety disabled: custom/manual PWM persists after close";
            });

            string closeToTrayLabel = string.Format(Loc.T("Menu_CloseToTray", "Window Close: Minimize to System Tray ({0})"),
                _closeToTray ? Loc.T("Menu_StateEnabledKeepCurves", "✓ Enabled (Keep Curves)") : Loc.T("Menu_StateDisabledCloseExits", "Disabled (Close Exits)"));
            string closeToTrayTip = Loc.T("MenuTip_CloseToTray", "Controls what clicking the window 'X' button does (same setting as the Options checkbox).\r\n• Enabled: Hides the full GUI into the system tray so tray temps, OSD, and curves stay live.\r\n• Disabled: Fully exits the GUI.");
            AddToolMenuItem(menu, closeToTrayLabel, closeToTrayTip, (s, e) =>
            {
                _closeToTray = !_closeToTray;
                if (_trayCb != null) _trayCb.Checked = _closeToTray;
                SaveSettings();
                RebuildDriversMenu();
                _statusBarLabel.Text = _closeToTray
                    ? "✓ Close to Tray enabled: 'X' keeps curves running in background"
                    : "ℹ Close to Tray disabled: 'X' exits app and restores BIOS Auto";
            });

            string silentSleepLabel = string.Format(Loc.T("Menu_SleepBehavior", "Sleep Behavior: Silent Standby Coast-Down ({0})"),
                _silentSleepStandby ? Loc.T("Menu_StateSilentSleep", "✓ Silent Zero-RPM (No Kickstart)") : Loc.T("Menu_StateBiosAutoSleep", "BIOS Auto (2-4s Kickstart)"));
            AddToolMenuItem(menu,
                silentSleepLabel,
                Loc.T("MenuTip_SleepBehavior", "Controls fan behavior when Windows enters Sleep / Modern Standby.\r\n• Silent Zero-RPM: Gently coasts fans down without a noisy 2–4s BIOS fan burst.\r\n• BIOS Auto: Hands fans straight back to motherboard firmware during sleep."),
                (s, e) =>
                {
                    _silentSleepStandby = !_silentSleepStandby;
                    SaveSettings();
                    RebuildDriversMenu();
                    _statusBarLabel.Text = _silentSleepStandby
                        ? "✓ Silent Standby active: fans gently coast to 0% with no 2-4s kickstart burst"
                        : "ℹ BIOS Auto Standby active: motherboard firmware manages sleep with 2-4s burst";
                });

            string hotkeysLabel = string.Format(Loc.T("Menu_GlobalHotkeys", "Global Hotkeys Ctrl+Alt+F9..F12 ({0})"),
                _enableGlobalHotkeys ? Loc.T("Menu_StateEnabled", "✓ Enabled") : Loc.T("Menu_StateDisabled", "Disabled"));
            AddToolMenuItem(menu,
                hotkeysLabel,
                Loc.T("MenuTip_GlobalHotkeys", "Enables system-wide shortcuts while gaming: Ctrl+Alt+F9 (OSD), F10 (Balanced), F11 (Performance), F12 (Silent / Reset Auto)."),
                (s, e) =>
                {
                    _enableGlobalHotkeys = !_enableGlobalHotkeys;
                    UpdateGlobalHotkeysRegistration();
                    SaveSettings();
                    RebuildDriversMenu();
                    _statusBarLabel.Text = _enableGlobalHotkeys
                        ? "✓ Global hotkeys enabled (Ctrl+Alt+F9..F12)"
                        : "ℹ Global hotkeys disabled";
                });

            string demoLabel = string.Format(Loc.T("Menu_DemoMode", "Offline Demo / Simulation Mode ({0})"),
                _demoMode ? Loc.T("Menu_StateActive", "✓ Active") : Loc.T("Menu_StateDisabled", "Disabled"));
            AddToolMenuItem(menu,
                demoLabel,
                Loc.T("MenuTip_DemoMode", "Runs synthetic sensors and simulated fans without touching real hardware — useful for testing curves, OSD, and themes safely."),
                (s, e) =>
                {
                    if (_calibrationRunning)
                    {
                        if (_statusBarLabel != null)
                            _statusBarLabel.Text = Loc.T("Status_CalibStopDemo", "↻ Stop fan calibration before toggling Offline Demo Mode");
                        return;
                    }
                    _demoMode = !_demoMode;
                    if (_controller != null) _controller.ClearStaleWriteErrors();
                    UpdateReadOnlyUiState();
                    SaveSettings();
                    RebuildDriversMenu();
                    _statusBarLabel.Text = _demoMode
                        ? "ℹ Offline Demo Mode active (synthetic telemetry)"
                        : (IsReadOnlyMonitoringMode
                            ? "👁️ Safe Read-Only Monitoring Mode active (unverified hardware)"
                            : "✓ Hardware Mode active (direct EC registers)");
                    RefreshStatus();
                });

            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem profileSubMenu = new ToolStripMenuItem(Loc.T("Menu_HardwareProfile", "Hardware Profile && EC Target"));
            profileSubMenu.ToolTipText = Loc.T("MenuTip_HardwareProfile", "View or override the detected Mini PC hardware profile and EC/Super I/O register map (Auto-Detect is recommended).");
            profileSubMenu.AutoToolTip = false;
            bool isAuto = string.IsNullOrEmpty(_profileOverrideId) || _profileOverrideId.Equals("auto", StringComparison.OrdinalIgnoreCase);
            string autoTitle = string.Format(Loc.T("Menu_ProfileAutoDetect", "Auto-Detect: {0} (Active)"), _sysInfo.MatchedProfile.DisplayName);
            ToolStripMenuItem autoItem = new ToolStripMenuItem(autoTitle, null, (s, e) => SetHardwareProfile("auto"));
            if (isAuto) autoItem.Checked = true;
            profileSubMenu.DropDownItems.Add(autoItem);
            profileSubMenu.DropDownItems.Add(new ToolStripSeparator());
            if (DeviceProfile.CustomProfile != null)
            {
                string custId = DeviceProfile.CustomProfile.Id;
                string custTitle = "★ " + DeviceProfile.CustomProfile.DisplayName;
                ToolStripMenuItem custItem = new ToolStripMenuItem(custTitle, null, (s, e) => SetHardwareProfile(custId));
                if (!isAuto && _sysInfo.MatchedProfile.Id == custId) custItem.Checked = true;
                profileSubMenu.DropDownItems.Add(custItem);
                profileSubMenu.DropDownItems.Add(new ToolStripSeparator());
            }
            List<DeviceProfile> extProfiles = ExternalProfileRegistry.GetLoadedProfiles();
            if (extProfiles != null && extProfiles.Count > 0)
            {
                for (int ei = 0; ei < extProfiles.Count; ei++)
                {
                    DeviceProfile ep = extProfiles[ei];
                    string epid = ep.Id;
                    ToolStripMenuItem epItem = new ToolStripMenuItem("📦 " + ep.DisplayName, null, (s, e) => SetHardwareProfile(epid));
                    if (!isAuto && _sysInfo.MatchedProfile.Id == epid) epItem.Checked = true;
                    profileSubMenu.DropDownItems.Add(epItem);
                }
                profileSubMenu.DropDownItems.Add(new ToolStripSeparator());
            }
            foreach (DeviceProfile dp in DeviceProfile.KnownProfiles)
            {
                string pid = dp.Id;
                ToolStripMenuItem dpItem = new ToolStripMenuItem(dp.DisplayName, null, (s, e) => SetHardwareProfile(pid));
                if (!isAuto && _sysInfo.MatchedProfile.Id == pid) dpItem.Checked = true;
                profileSubMenu.DropDownItems.Add(dpItem);
            }
            menu.Items.Add(profileSubMenu);

            if (IsReadOnlyMonitoringMode && _hw != null && _hw.SuperIoBaseAddr != 0 && HardwareBackend.IsSupportedStandardSuperIoChip(_hw.SuperIoChipId))
            {
                string chipLabel = HardwareBackend.GetSuperIoChipDisplayName(_hw.SuperIoChipId, _sysInfo);
                AddToolMenuItem(menu,
                    string.Format(Loc.T("Menu_VerifySuperIo", "🔓 Verify && Enable Standard Super I/O Control ({0} — Safe Pairing Test)..."), chipLabel),
                    Loc.T("MenuTip_VerifySuperIo", "Runs a non-destructive per-channel pairing test on your standard Super I/O chip (captures BIOS state, verifies PWM response, restores BIOS) to unlock independent multi-fan control."),
                    (s, e) => RunInteractiveSuperIoPairingUnlock());
            }
            else if (IsReadOnlyMonitoringMode && _hw != null && _hw.Profile != null &&
                (_hw.Profile.TrustLevel == ProfileTrustLevel.CommunityExternal || _hw.Profile.TrustLevel == ProfileTrustLevel.UserCreated))
            {
                AddToolMenuItem(menu,
                    string.Format(Loc.T("Menu_UnlockExternal", "🔓 Unlock Experimental Control for '{0}' (SHA-256 + DMI Bound)..."), _hw.Profile.Id),
                    Loc.T("MenuTip_UnlockExternal", "Explicitly authorizes active fan writes for this community or scanned profile on this motherboard only (auto-revokes if the JSON changes)."),
                    (s, e) => RunInteractiveExternalProfileUnlock());
            }
            else if (!IsReadOnlyMonitoringMode && _hw != null && _hw.Profile != null &&
                (_hw.Profile.TrustLevel == ProfileTrustLevel.VerifiedStandardSuperIo || _hw.Profile.TrustLevel == ProfileTrustLevel.UserAuthorizedExternal))
            {
                if (_hw.Profile.TrustLevel == ProfileTrustLevel.VerifiedStandardSuperIo && _hw.SuperIoBaseAddr != 0)
                {
                    AddToolMenuItem(menu,
                        Loc.T("Menu_ConfigureHeaders", "🛡 Configure Super I/O Headers && AIO Pump Protection..."),
                        Loc.T("MenuTip_ConfigureHeaders", "Inspect detected fan headers, mark/unmark read-only AIO pump headers (for non-MSI Ch3/Ch4 pump wiring), and confirm each fan's temperature target source."),
                        (s, e) => RunInteractiveSuperIoPairingUnlock(false, true));
                }
                AddToolMenuItem(menu,
                    Loc.T("Menu_RevokeUnlock", "🔒 Revoke Local Control Unlock (Return to Safe Read-Only)"),
                    Loc.T("MenuTip_RevokeUnlock", "Restores BIOS Auto and revokes local Tier 2 / Tier 3 write authorization on this motherboard."),
                    (s, e) => RevokeLocalHardwareUnlock());
            }

            menu.Items.Add(new ToolStripSeparator());

            AddToolMenuItem(menu,
                Loc.T("Menu_ExportProbe", "Export Hardware && EC Probe Report (for HX 370 / New PCs)..."),
                Loc.T("MenuTip_ExportProbe", "Saves a full 256-byte EC/Super I/O diagnostic dump (ec-probe-report.txt) for troubleshooting or verifying new Mini PCs."),
                (s, e) => ExportHardwareProbeReport());

            AddToolMenuItem(menu,
                Loc.T("Menu_EcScanner", "🔬 EC Motherboard Telemetry && Differential Scanner (Tier 2 Discovery)..."),
                Loc.T("MenuTip_EcScanner", "Interactive scanner that watches EC registers change under load to discover fan/sensor offsets on new Mini PC models."),
                (s, e) => ShowEcDifferentialScannerDialog());

            AddToolMenuItem(menu,
                Loc.T("Menu_SubmitHardware", "🚀 Submit Hardware Profile to GitHub (1-Click)..."),
                Loc.T("MenuTip_SubmitHardware", "Generates a PII-redacted hardware JSON report and opens a pre-filled GitHub Issue to request native support for your Mini PC."),
                (s, e) => SubmitHardwareProfileOnline());

            AddToolMenuItem(menu,
                Loc.T("Menu_DetectedHardware", "Detected Hardware && Multi-Model Info..."),
                Loc.T("MenuTip_DetectedHardware", "Displays your detected motherboard DMI info, active EC/Super I/O controller, and supported Ryzen Mini PC models."),
                (s, e) => ShowHardwareCompatibilityDialog());

            menu.Items.Add(new ToolStripSeparator());
            AddToolMenuItem(menu,
                Loc.T("Menu_GmktecDrivers", "GMKtec Official Drivers && Manuals (K12 / Mini PCs)..."),
                Loc.T("MenuTip_GmktecDrivers", "Opens GMKtec's official driver and BIOS downloads page in your web browser."),
                (s, e) => OpenUrlSafe(URL_GMKTEC_DRIVERS));

            AddToolMenuItem(menu,
                Loc.T("Menu_AmdDrivers", "AMD Software: Adrenalin && Chipset Drivers..."),
                Loc.T("MenuTip_AmdDrivers", "Opens AMD's official Adrenalin & Ryzen chipset driver downloads page in your web browser."),
                (s, e) => OpenUrlSafe(URL_AMD_DRIVERS));

            menu.Items.Add(new ToolStripSeparator());
            AddToolMenuItem(menu,
                Loc.T("Menu_KernelSecurity", "🛡️ Kernel Driver && HVCI Security Status..."),
                Loc.T("MenuTip_KernelSecurity", "Inspect active driver (PawnIO HVCI-safe / InpOut64 / Read-Only), SHA256 pin verification, and EC mutex status."),
                (s, e) => ShowKernelDriverSecurityDialog());

            string svcMenuText = svcInstalled
                ? (_servicePausedByGui || _serviceResumeOnExit
                    ? Loc.T("Menu_ServiceActive", "⚙ Background Service Mode (Active — Resumes on Close)...")
                    : Loc.T("Menu_ServiceInstalled", "⚙ Background Service Mode (Installed)..."))
                : Loc.T("Menu_ServiceEnable", "⚙ Enable Background Service Mode (Zero-UI / Boot Autostart)...");
            ToolStripMenuItem svcModeItem = AddToolMenuItem(menu,
                svcMenuText,
                Loc.T("MenuTip_ServiceMode",
                    "Runs your saved curves headlessly as a Windows Service (~3–5 MB RAM, 0% CPU) starting at Windows boot.\r\n" +
                    "• Unlike 'Minimize to Tray', you can fully close the GUI and curves keep running.\r\n" +
                    "• Opening the GUI pauses the service; closing it hands control right back."),
                (s, e) => ToggleBackgroundServiceMode());
            svcModeItem.Checked = svcInstalled;

            ToolStripMenuItem acPauseItem = AddToolMenuItem(menu,
                Loc.T("Menu_AntiCheatPause", "🎮 Auto-Pause for Anti-Cheat (EAC / BattlEye)"),
                Loc.T("MenuTip_AntiCheat", "Automatically restores BIOS Auto (and unloads legacy non-PawnIO drivers) whenever Easy Anti-Cheat or BattlEye is running, then resumes curves on exit."),
                (s, e) =>
                {
                    _settings.AutoPauseForAntiCheat = !_settings.AutoPauseForAntiCheat;
                    _antiCheatMonitor.Enabled = _settings.AutoPauseForAntiCheat;
                    SaveSettings();
                    RebuildDriversMenu();
                    if (_statusBarLabel != null)
                    {
                        _statusBarLabel.Text = _settings.AutoPauseForAntiCheat
                            ? "✓ Anti-Cheat Safe Auto-Pause enabled (restores BIOS Auto & unloads legacy driver during EAC/BattlEye)"
                            : "✓ Anti-Cheat Safe Auto-Pause disabled";
                    }
                });
            acPauseItem.Checked = _settings.AutoPauseForAntiCheat;

            ToolStripMenuItem autoWorkloadItem = AddToolMenuItem(menu,
                Loc.T("Menu_AutoSwitchWorkloads", "🤖 Auto-Switch Profiles for Games && AI Workloads"),
                Loc.T("MenuTip_AutoSwitch", "Automatically switches to Performance mode when games launch and AI Workload mode during local LLM / NPU activity, then returns cleanly after cooldown."),
                (s, e) =>
                {
                    _settings.AutoSwitchWorkloads = !_settings.AutoSwitchWorkloads;
                    _workloadSwitcher.Enabled = _settings.AutoSwitchWorkloads;
                    SaveSettings();
                    RebuildDriversMenu();
                    if (_statusBarLabel != null)
                    {
                        _statusBarLabel.Text = _settings.AutoSwitchWorkloads
                            ? "✓ Auto-Switch Profiles enabled (switches to Performance for games & AI Workload for LLMs/NPU)"
                            : "✓ Auto-Switch Profiles disabled";
                    }
                });
            autoWorkloadItem.Checked = _settings.AutoSwitchWorkloads;

            ToolStripMenuItem slewRateItem = AddToolMenuItem(menu,
                Loc.T("Menu_SlewRate", "🔇 Smooth Acoustic Slew-Rate Limiting (Tripwire Exempt)"),
                Loc.T("MenuTip_SlewRate", "Limits abrupt PWM jumps (+15%/s up, -8%/s down) for quieter fan acoustics on transient load spikes. Emergency >=90°C tripwire always bypasses instantly."),
                (s, e) =>
                {
                    _settings.EnableSlewRateLimiting = !_settings.EnableSlewRateLimiting;
                    if (_controller != null) _controller.EnableSlewRateLimiting = _settings.EnableSlewRateLimiting;
                    SaveSettings();
                    RebuildDriversMenu();
                    if (_statusBarLabel != null)
                    {
                        _statusBarLabel.Text = _settings.EnableSlewRateLimiting
                            ? "✓ Smooth Acoustic Slew-Rate Limiting enabled (Emergency >=90°C tripwire stays instant)"
                            : "✓ Smooth Acoustic Slew-Rate Limiting disabled";
                    }
                });
            slewRateItem.Checked = _settings.EnableSlewRateLimiting;

            bool hasAcousticLimits = _settings.ApuSoftMaxPct < 100 || _settings.SysSoftMaxPct < 100
                || !string.IsNullOrEmpty(_settings.ApuAvoidBands) || !string.IsNullOrEmpty(_settings.SysAvoidBands);
            if (!hasAcousticLimits)
            {
                for (int ei = 0; ei < _settings.ExtraSoftMaxPct.Length; ei++)
                {
                    if (_settings.ExtraSoftMaxPct[ei] < 100 || !string.IsNullOrEmpty(_settings.ExtraAvoidBands[ei]))
                    {
                        hasAcousticLimits = true;
                        break;
                    }
                }
            }
            ToolStripMenuItem acousticLimitsItem = AddToolMenuItem(menu,
                hasAcousticLimits
                    ? Loc.T("Menu_AcousticLimitsActive", "🎛 Acoustic Limits (Max % && Avoid Bands — Active)...")
                    : Loc.T("Menu_AcousticLimits", "🎛 Acoustic Limits (Max % && Resonance Avoid Bands)..."),
                Loc.T("MenuTip_AcousticLimits", "Configure per-fan soft max % ceilings and acoustic resonance avoid bands (e.g. skip noisy 42–48% cabinet hum). Emergency >=90°C tripwire always overrides."),
                (s, e) => ShowAcousticLimitsDialog());
            acousticLimitsItem.Checked = hasAcousticLimits;

            ToolStripMenuItem sysDdrMixItem = AddToolMenuItem(menu,
                Loc.T("Menu_CoupleDdrSysFan", "🧬 Couple DDR4/DDR5 SPD Temp into Sys Fan Curve"),
                Loc.T("MenuTip_CoupleDdr", "Tracks the highest temperature across RAM SO-DIMM sticks (DDR5 SPD5118 or DDR4 JC42.4) and NVMe SSDs for Sys Fan control (falls back to APU only if neither sensor is available)."),
                (s, e) =>
                {
                    _settings.SysIncludeDdrTemp = !_settings.SysIncludeDdrTemp;
                    if (_controller != null) _controller.SysIncludeDdrTemp = _settings.SysIncludeDdrTemp;
                    SaveSettings();
                    RebuildDriversMenu();
                    if (_statusBarLabel != null)
                    {
                        _statusBarLabel.Text = _settings.SysIncludeDdrTemp
                            ? "✓ Sys Fan now tracks max(RAM sticks, NVMe drives)"
                            : "✓ Sys Fan thermal source set to max(NVMe drives) only";
                    }
                });
            sysDdrMixItem.Checked = _settings.SysIncludeDdrTemp;

            ToolStripMenuItem excludeUsbItem = AddToolMenuItem(menu,
                Loc.T("Menu_ExcludeUsb", "🔌 Exclude USB Drives from Storage SMART Polling"),
                Loc.T("MenuTip_ExcludeUsb", "Skips external USB HDD/SSD enclosures during NVMe/SATA temperature polling to prevent drive spin-up wakeups and USB bridge latency."),
                (s, e) =>
                {
                    _settings.ExcludeUsbStorage = !_settings.ExcludeUsbStorage;
                    SystemStorageMemorySensor.ExcludeUsbStorage = _settings.ExcludeUsbStorage;
                    SaveSettings();
                    RebuildDriversMenu();
                    if (_statusBarLabel != null)
                    {
                        _statusBarLabel.Text = _settings.ExcludeUsbStorage
                            ? "✓ External USB drives excluded from storage SMART polling"
                            : "ℹ External USB drives included in storage SMART polling";
                    }
                });
            excludeUsbItem.Checked = _settings.ExcludeUsbStorage;

            ToolStripMenuItem trayAlertItem = AddToolMenuItem(menu,
                Loc.T("Menu_SafetyTrayAlerts", "🔔 Safety Alerts in System Tray When Minimized"),
                Loc.T("MenuTip_SafetyTray", "Shows Windows tray notifications for thermal tripwire, failsafe latch, sensor loss, fan stall, or calibration completion while minimized."),
                (s, e) =>
                {
                    _settings.EnableSafetyTrayNotifications = !_settings.EnableSafetyTrayNotifications;
                    SaveSettings();
                    RebuildDriversMenu();
                });
            trayAlertItem.Checked = _settings.EnableSafetyTrayNotifications;

            ToolStripMenuItem langMenu = new ToolStripMenuItem("🌐 Language / 언어 / 语言 / Sprache");
            langMenu.ToolTipText = Loc.T("MenuTip_Language", "Choose the UI language (supports Auto, English, Korean, Chinese, German, Spanish, French, Japanese, and custom lang/*.json files).");
            langMenu.AutoToolTip = false;
            AddLanguageMenuItem(langMenu, Loc.T("Menu_LanguageAuto", "Auto (System Default)"), AppLanguage.Auto);
            AddLanguageMenuItem(langMenu, "English", AppLanguage.English);
            AddLanguageMenuItem(langMenu, "한국어 (Korean)", AppLanguage.Korean);
            AddLanguageMenuItem(langMenu, "简体中文 (Chinese Simplified)", AppLanguage.Chinese);
            AddLanguageMenuItem(langMenu, "Deutsch (German)", AppLanguage.German);
            AddLanguageMenuItem(langMenu, "Español (Spanish)", AppLanguage.Spanish);
            AddLanguageMenuItem(langMenu, "Français (French)", AppLanguage.French);
            AddLanguageMenuItem(langMenu, "日本語 (Japanese)", AppLanguage.Japanese);
            menu.Items.Add(langMenu);
            menu.Items.Add(new ToolStripSeparator());
            AddToolMenuItem(menu,
                Loc.T("Menu_CheckUpdates", "↻ Check for Updates (GitHub Releases)..."),
                Loc.T("MenuTip_CheckUpdates", "Manually checks GitHub Releases for a newer version of MiniFanControl (never phones home automatically)."),
                (s, e) => CheckForUpdatesAsync());
            AddToolMenuItem(menu,
                string.Format(Loc.T("Menu_About", "About MiniFanControl v{0}..."), APP_VERSION),
                Loc.T("MenuTip_About", "Version info, active hardware profile, driver status, and project links."),
                (s, e) => ShowAboutDialog());
            menu.Items.Add(new ToolStripSeparator());
            AddToolMenuItem(menu,
                Loc.T("Menu_SupportKofi", "☕ Support MiniFanControl (Ko-fi)..."),
                Loc.T("MenuTip_SupportKofi", "Optional donation to support open-source development & code signing (MiniFanControl is always 100% free & open source)."),
                (s, e) => OpenUrlSafe(URL_KOFI_DONATE));
            Win11VisualStyle.ApplyThemeToMenu(menu, CurrentPalette);
            return menu;
        }

        private void AddLanguageMenuItem(ToolStripMenuItem parent, string title, AppLanguage lang)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(title, null, (s, e) =>
            {
                Loc.SetLanguage(lang);
                ApplyLocalization();
                SaveSettings();
                RebuildDriversMenu();
                if (_statusBarLabel != null)
                {
                    _statusBarLabel.Text = Loc.F("Status_LanguageSet", "✓ Language: {0}", lang.ToString());
                }
            });
            if (Loc.CurrentLanguage == lang) item.Checked = true;
            parent.DropDownItems.Add(item);
        }

        private void ApplyLocalization()
        {
            if (_driversMenuBtn != null) _driversMenuBtn.Text = Loc.T("Btn_ToolsDrivers", "Tools && Drivers ▾");
            UpdateViewModeButtonStyle();
            if (_biosModeButtons != null && _biosModeButtons.Length >= 3)
            {
                if (_biosModeButtons[0] != null) _biosModeButtons[0].Text = Loc.T("Btn_Balanced", "⚖ Balanced");
                if (_biosModeButtons[1] != null) _biosModeButtons[1].Text = Loc.T("Btn_Performance", "⚡ Perf");
                if (_biosModeButtons[2] != null) _biosModeButtons[2].Text = Loc.T("Btn_Silent", "🌙 Silent");
            }
            if (_telemetryHeaderLabel != null)
                _telemetryHeaderLabel.Text = Loc.T("Section_Telemetry", "System Telemetry & Live Hardware Sensors");
            if (_modeHeaderLabel != null)
                _modeHeaderLabel.Text = _basicDashboardMode
                    ? Loc.T("Section_CurvesBasic", "Fan Modes & Curves (Basic Mode)")
                    : Loc.T("Section_Curves", "Modes, Fan Curves & Live Telemetry Graph");
            if (_manualFanHeaderLabel != null)
                _manualFanHeaderLabel.Text = Loc.T("Section_Manual", "Manual Fan Control");
            if (_optHeaderLabel != null)
                _optHeaderLabel.Text = Loc.T("Section_Options", "Options");

            if (_basicCalibrateBtn != null) _basicCalibrateBtn.Text = Loc.T("Btn_CalibrateBasic", "🎯 Calibrate Fans (3-Pass)");
            if (_modeButtons != null && _modeButtons.Length >= 4)
            {
                if (_modeButtons[0] != null) _modeButtons[0].Text = Loc.T("Btn_Balanced", "⚖ Balanced");
                if (_modeButtons[1] != null) _modeButtons[1].Text = Loc.T("Btn_Performance", "⚡ Performance");
                if (_modeButtons[2] != null) _modeButtons[2].Text = Loc.T("Btn_Silent", "🌙 Silent");
                if (_modeButtons[3] != null) _modeButtons[3].Text = Loc.T("Btn_AiWorkload", "🤖 AI Workload");
            }
            if (_fanTargetLabel != null) _fanTargetLabel.Text = Loc.T("Label_Target", "Target:");
            if (_customLabel != null) _customLabel.Text = Loc.T("Label_Custom", "Custom:");
            if (_activateCustomBtn != null) _activateCustomBtn.Text = Loc.T("Btn_UseCurve", "Use Curve");
            if (_autoTuneCustomBtn != null) _autoTuneCustomBtn.Text = Loc.T("Btn_AutoTune", "✨ Auto-Tune");
            if (_addCustomBtn != null) _addCustomBtn.Text = Loc.T("Btn_New", "+ New");
            if (_importCurveBtn != null) _importCurveBtn.Text = Loc.T("Btn_Import", "⬇ Import");
            if (_exportCurveBtn != null) _exportCurveBtn.Text = Loc.T("Btn_Export", "⬆ Export");
            if (_deleteCustomBtn != null) _deleteCustomBtn.Text = Loc.T("Btn_Del", "Del");
            if (_wideRightHeaderLabel != null) _wideRightHeaderLabel.Text = Loc.T("Section_WideMonitor", "LIVE TELEMETRY & PERFORMANCE MONITOR");
            if (_wideAllPoppedOutLabel != null) _wideAllPoppedOutLabel.Text = Loc.T("Wide_AllPoppedOut", "All monitor views are popped out.\r\nClick any tab above to focus its window, or click ↙ Dock / close a window to re-dock.");

            if (_fan1SliderStaticLbl != null) _fan1SliderStaticLbl.Text = Loc.T("Label_ManualFan1", "APU / CPU Fan:");
            if (_fan2SliderStaticLbl != null) _fan2SliderStaticLbl.Text = Loc.T("Label_ManualFan2", "Sys / RAM Fan:");
            if (_statusModeStaticLbl != null) _statusModeStaticLbl.Text = Loc.T("Status_ModeLabel", "Mode:");
            if (_statusApuStaticLbl != null) _statusApuStaticLbl.Text = Loc.T("Status_ApuFanLabel", "APU Fan:");
            if (_statusSysStaticLbl != null) _statusSysStaticLbl.Text = Loc.T("Status_SysFanLabel", "Sys Fan:");
            string autoWord = Loc.T("Btn_Auto", "Auto");
            if (_fan1AutoBtn != null) _fan1AutoBtn.Text = autoWord;
            if (_fan2AutoBtn != null) _fan2AutoBtn.Text = autoWord;

            if (_samplingLabel != null) _samplingLabel.Text = Loc.T("Label_Sampling", "Sampling:");
            if (_showCpuTrayCb != null) _showCpuTrayCb.Text = Loc.T("Opt_ShowCpuTray", "Show CPU temp in taskbar");
            if (_showGpuTrayCb != null) _showGpuTrayCb.Text = Loc.T("Opt_ShowGpuTray", "Show iGPU temp in taskbar");
            if (_showOverlayCb != null) _showOverlayCb.Text = Loc.T("Opt_ShowOsd", "Show In-Game OSD overlay");
            if (_optCardOsdConfigBtn != null) _optCardOsdConfigBtn.Text = Loc.T("Btn_Config", "⚙ Config...");
            if (_lockOverlayCb != null) _lockOverlayCb.Text = Loc.T("Opt_LockOsd", "Lock OSD (click-through)");
            if (_autostartCb != null) _autostartCb.Text = Loc.T("Opt_Autostart", "Start automatically on Windows login");
            if (_alwaysOnTopCb != null) _alwaysOnTopCb.Text = Loc.T("Opt_AlwaysOnTop", "Keep app on top");
            if (_useFahrenheitCb != null) _useFahrenheitCb.Text = Loc.T("Opt_UseFahrenheit", "Use Fahrenheit (°F)");
            if (_trayCb != null) _trayCb.Text = Loc.T("Opt_CloseToTray", "Close button minimizes to tray");
            if (_allAutoBtn != null) _allAutoBtn.Text = Loc.T("Btn_ResetAuto", "Reset Auto");
            if (_closeBtn != null) _closeBtn.Text = Loc.T("Btn_Close", "Close");

            if (_uiToolTip != null)
            {
                if (_calibBadgeLabel != null)
                {
                    _uiToolTip.SetToolTip(_calibBadgeLabel, Loc.T("Tip_CalibBadge",
                        "Shows when your fans were last calibrated and their minimum anti-stall PWM %.\r\nClick to run the 3-pass real-time Fan Calibration Wizard.\r\n⚠ Fans drop to 0 RPM briefly during calibration — run when idle with no heavy load."));
                }
                bool isIt5570eEc = (_hw == null || _hw.SuperIoBaseAddr == 0);
                if (_cpuTile != null) _uiToolTip.SetToolTip(_cpuTile, isIt5570eEc
                    ? Loc.T("Tip_Init_CpuEc", "APU / CPU Package Temperature (EC Register 0x70 • Tctl/Tdie)")
                    : Loc.T("Tip_Init_CpuSio", "APU / CPU Package Temperature (Tctl/Tdie)"));
                if (_gpuTile != null) _uiToolTip.SetToolTip(_gpuTile, Loc.T("Tip_Init_Igpu", "Integrated Radeon Graphics Temperature"));
                if (_ramTile != null) _uiToolTip.SetToolTip(_ramTile, Loc.T("Tip_Init_Ram", "DDR5 Memory Temperature, Dual-Stick Delta, Capacity & Speed"));
                if (_nvmeTile != null) _uiToolTip.SetToolTip(_nvmeTile, Loc.T("Tip_Init_Nvme", "NVMe Storage Temperature, Health, Power & I/O Throughput"));
                if (_pwrTile != null) _uiToolTip.SetToolTip(_pwrTile, Loc.T("Tip_Init_Power", "APU Package Power"));
                if (_ambientTile != null) _uiToolTip.SetToolTip(_ambientTile, Loc.T("Tip_Init_Chassis", "Motherboard Chassis Ambient, Chipset (PCH) & VRM Temperature"));
                if (_fpsTile != null) _uiToolTip.SetToolTip(_fpsTile, Loc.T("Tip_Init_Fps", "Live Frame Rate (FPS), Frametime, 1%/0.1% Lows & Latency"));
                if (_fan1Tile != null) _uiToolTip.SetToolTip(_fan1Tile, Loc.T("Tip_Init_ApuFan", "APU / CPU Fan Tachometer & Active Duty"));
                if (_fan2Tile != null) _uiToolTip.SetToolTip(_fan2Tile, Loc.T("Tip_Init_SysFan", "System RAM / NVMe Fan Tachometer & Active Duty"));
                if (_themeToggleBtn != null) _uiToolTip.SetToolTip(_themeToggleBtn, Loc.T("Tip_ThemeBtn", "Pick UI theme (System, Dark, AMD Radeon, Afterburner, Light, Xmas Edition, Standby OLED)"));
                if (_importCurveBtn != null) _uiToolTip.SetToolTip(_importCurveBtn, Loc.T("Tip_ImportCurve", "Import a shared versioned MiniFanControl curve (.json) file.\r\nAutomatically validates schema and clamps non-zero points to your local calibrated anti-stall floor."));
                if (_exportCurveBtn != null) _uiToolTip.SetToolTip(_exportCurveBtn, Loc.T("Tip_ExportCurve", "Export the active APU + Sys fan curve to a versioned .json file (includes hardware & calibration metadata for community sharing)."));
                string samplingTip = Loc.T("Tip_Sampling", "Frequency at which MiniFanControl samples EC hardware registers, AMD GPU telemetry, and evaluates fan curves.");
                if (_samplingCombo != null) _uiToolTip.SetToolTip(_samplingCombo, samplingTip);
                if (_samplingLabel != null) _uiToolTip.SetToolTip(_samplingLabel, samplingTip);
                if (_optCardOsdConfigBtn != null) _uiToolTip.SetToolTip(_optCardOsdConfigBtn, Loc.T("Tip_OsdConfigBtn", "Open the dedicated OSD Studio tab to configure live graphs, placement, opacity and metrics"));
                if (_alwaysOnTopCb != null) _uiToolTip.SetToolTip(_alwaysOnTopCb, Loc.T("Tip_AlwaysOnTop", "Keep the MiniFanControl window above all other windows (including games in borderless/windowed mode)."));
                if (_autostartCb != null) _uiToolTip.SetToolTip(_autostartCb, Loc.T("Tip_Autostart", "Registers an elevated Windows Scheduled Task (MiniFanControl_Autostart)\r\nso MiniFanControl starts on Windows login without a UAC prompt."));
                if (_useFahrenheitCb != null) _uiToolTip.SetToolTip(_useFahrenheitCb, Loc.T("Tip_UseFahrenheit", "Display all temperatures in Fahrenheit (°F) across telemetry cards, graphs, tray icons, and the OSD overlay."));
            }

            if (_osdConfigPanel != null) _osdConfigPanel.ApplyLocalization(_showOverlay, _lockOverlay);
            if (_sensorsTable != null) _sensorsTable.ApplyLocalization();
            RebuildTrayContextMenus();
            UpdateCalibrationBadge();
            UpdateCurveTabStyles();
            UpdateCustomRowButtons();
            UpdateReadOnlyUiState();
        }

        private void CheckForUpdatesAsync()
        {
            if (_isUnitTest) return;
            if (_statusBarLabel != null)
                _statusBarLabel.Text = Loc.T("Status_CheckingUpdates", "Checking GitHub Releases for updates...");

            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateCheckResult result = UpdateChecker.CheckLatestRelease(APP_VERSION);
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((Action)delegate
                    {
                        if (IsDisposed) return;
                        if (!result.Success)
                        {
                            if (_statusBarLabel != null)
                                _statusBarLabel.Text = Loc.T("Status_UpdateUnavailable", "Update check unavailable (offline or GitHub API limit).");
                            string errBody = string.Format(
                                "Installed Version: v{0}\n" +
                                "Status:            Unable to query GitHub Releases\n\n" +
                                "Details:\n{1}\n\n" +
                                "You can always check manually at:\n{2}",
                                APP_VERSION, result.ErrorMessage, UpdateChecker.LatestReleasePageUrl);
                            using (ThemedInfoDialog dlg = new ThemedInfoDialog(
                                "Check for Updates",
                                "Update Check Unavailable",
                                "On-demand GitHub Releases check (no background telemetry)",
                                errBody,
                                _themePref,
                                _isDarkMode,
                                560,
                                320,
                                "Open Releases Page",
                                delegate { OpenUrlSafe(UpdateChecker.LatestReleasePageUrl); }))
                            {
                                dlg.ShowDialog(this);
                            }
                            return;
                        }

                        if (result.UpdateAvailable)
                        {
                            if (_statusBarLabel != null)
                                _statusBarLabel.Text = Loc.F("Status_UpdateAvailable", "✓ Update available: v{0} (installed: v{1})", result.LatestVersion, APP_VERSION);
                            string body = string.Format(
                                "Installed Version: v{0}\n" +
                                "Latest Release:    v{1} ({2})\n" +
                                "Published:         {3}\n" +
                                "Download URL:      {4}\n\n" +
                                "Release Highlights:\n{5}",
                                APP_VERSION,
                                result.LatestVersion,
                                result.ReleaseName,
                                string.IsNullOrEmpty(result.PublishedAt) ? "—" : result.PublishedAt,
                                result.ReleaseUrl,
                                string.IsNullOrEmpty(result.ReleaseNotesExcerpt) ? "(See GitHub Releases for full changelog.)" : result.ReleaseNotesExcerpt);
                            using (ThemedInfoDialog dlg = new ThemedInfoDialog(
                                "Update Available — MiniFanControl",
                                "MiniFanControl v" + result.LatestVersion + " Is Available",
                                "You are running v" + APP_VERSION + " • Signed SLSA provenance available on GitHub",
                                body,
                                _themePref,
                                _isDarkMode,
                                620,
                                430,
                                "Open Release Page",
                                delegate { OpenUrlSafe(result.ReleaseUrl); }))
                            {
                                dlg.ShowDialog(this);
                            }
                        }
                        else
                        {
                            if (_statusBarLabel != null)
                                _statusBarLabel.Text = Loc.F("Status_UpToDate", "✓ MiniFanControl v{0} is up to date", APP_VERSION);
                            string body = string.Format(
                                "Installed Version: v{0}\n" +
                                "Latest Release:    v{1}\n" +
                                "Status:            You are running the latest release!\n\n" +
                                "Releases Page:     {2}",
                                APP_VERSION,
                                result.LatestVersion,
                                result.ReleaseUrl);
                            using (ThemedInfoDialog dlg = new ThemedInfoDialog(
                                "Check for Updates",
                                "You're Up to Date",
                                "MiniFanControl v" + APP_VERSION + " matches or exceeds latest release v" + result.LatestVersion,
                                body,
                                _themePref,
                                _isDarkMode,
                                560,
                                290,
                                "View Releases",
                                delegate { OpenUrlSafe(result.ReleaseUrl); }))
                            {
                                dlg.ShowDialog(this);
                            }
                        }
                    });
                }
                catch { }
            });
        }

        private void ShowAcousticLimitsDialog()
        {
            if (_isUnitTest) return;
            List<FanChannelDescriptor> extraFans = new List<FanChannelDescriptor>();
            FanChannelDescriptor[] channels = (_demoMode && _demo != null && _demo.SimulatedFanCount > 2)
                ? _demo.GetSimulatedFanChannels()
                : (_hw != null && _hw.Profile != null && _hw.Profile.FanCount > 2 ? _hw.Profile.GetEffectiveFanChannels() : null);
            if (channels != null)
            {
                for (int ci = 0; ci < channels.Length; ci++)
                {
                    if (channels[ci] != null && channels[ci].FanId >= 3 && channels[ci].FanId <= 6 && channels[ci].IsWritable)
                        extraFans.Add(channels[ci]);
                }
            }

            using (Form dlg = new Form())
            {
                ThemePalette pal = CurrentPalette;
                int extraBlockH = extraFans.Count * 74;
                dlg.Text = Loc.T("Acoustic_Title", "Acoustic Limits — Soft Max % & Resonance Avoid Bands");
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.ClientSize = new Size(470, 294 + extraBlockH);
                dlg.BackColor = pal.Bg;
                dlg.ForeColor = pal.Text;
                dlg.Font = new Font("Segoe UI", 9.0f, FontStyle.Regular);
                dlg.HandleCreated += (s, ev) => Win11VisualStyle.ApplyWindowFrame(dlg, pal.IsDark, pal.Bg, pal.Text, pal.WindowBorder);

                Label note = new Label
                {
                    Text = Loc.T("Acoustic_Note", "Limit peak noise or skip resonant fan-duty bands (e.g. '42-48, 65-70').\r\nSafety guarantee: Soft Max never drops below calibrated anti-stall floor; >=90°C tripwire & stall kick-start always bypass."),
                    Location = new Point(16, 12),
                    Size = new Size(438, 46),
                    ForeColor = pal.TextDim,
                    UseMnemonic = false
                };
                dlg.Controls.Add(note);

                int apuFloor = Math.Max(30, Math.Min(100, FanCurveProfile.ApuMinSpinPct));
                int sysFloor = Math.Max(30, Math.Min(100, FanCurveProfile.SysMinSpinPct));

                Label lApuMax = new Label { Text = Loc.F("Acoustic_ApuMax", "APU Soft Max % (min {0}%):", apuFloor), Location = new Point(16, 68), Size = new Size(194, 22), ForeColor = pal.Text };
                NumericUpDown nudApuMax = new NumericUpDown
                {
                    Minimum = apuFloor, Maximum = 100, Value = Math.Max(apuFloor, Math.Min(100, _settings.ApuSoftMaxPct)),
                    Location = new Point(216, 66), Size = new Size(80, 24), BackColor = pal.Surface, ForeColor = pal.Text
                };

                Label lApuBands = new Label { Text = Loc.T("Acoustic_ApuBands", "APU Avoid Bands (e.g. 42-48):"), Location = new Point(16, 102), Size = new Size(194, 22), ForeColor = pal.Text };
                TextBox txtApuBands = new TextBox
                {
                    Text = _settings.ApuAvoidBands ?? "",
                    Location = new Point(216, 100), Size = new Size(236, 24), BackColor = pal.Surface, ForeColor = pal.Text
                };

                Label lSysMax = new Label { Text = Loc.F("Acoustic_SysMax", "Sys Soft Max % (min {0}%):", sysFloor), Location = new Point(16, 142), Size = new Size(194, 22), ForeColor = pal.Text };
                NumericUpDown nudSysMax = new NumericUpDown
                {
                    Minimum = sysFloor, Maximum = 100, Value = Math.Max(sysFloor, Math.Min(100, _settings.SysSoftMaxPct)),
                    Location = new Point(216, 140), Size = new Size(80, 24), BackColor = pal.Surface, ForeColor = pal.Text
                };

                Label lSysBands = new Label { Text = Loc.T("Acoustic_SysBands", "Sys Avoid Bands (e.g. 38-44):"), Location = new Point(16, 176), Size = new Size(194, 22), ForeColor = pal.Text };
                TextBox txtSysBands = new TextBox
                {
                    Text = _settings.SysAvoidBands ?? "",
                    Location = new Point(216, 174), Size = new Size(236, 24), BackColor = pal.Surface, ForeColor = pal.Text
                };

                dlg.Controls.AddRange(new Control[] { lApuMax, nudApuMax, lApuBands, txtApuBands, lSysMax, nudSysMax, lSysBands, txtSysBands });

                List<int> extraFanIds = new List<int>();
                List<NumericUpDown> extraMaxNuds = new List<NumericUpDown>();
                List<TextBox> extraBandBoxes = new List<TextBox>();
                int curY = 216;
                for (int ei = 0; ei < extraFans.Count; ei++)
                {
                    FanChannelDescriptor ch = extraFans[ei];
                    int idx = ch.FanId - 3;
                    int exFloor = Math.Max(30, Math.Min(100, FanCurveProfile.GetMinSpinPct(ch.FanId)));
                    string shortName = !string.IsNullOrEmpty(ch.Label) ? ch.Label : ("Fan " + ch.FanId);
                    if (shortName.Length > 14) shortName = shortName.Substring(0, 14);

                    Label lExMax = new Label { Text = Loc.F("Acoustic_ExtraMax", "{0} Max % (min {1}%):", shortName, exFloor), Location = new Point(16, curY), Size = new Size(194, 22), ForeColor = pal.Text };
                    NumericUpDown nudExMax = new NumericUpDown
                    {
                        Minimum = exFloor, Maximum = 100, Value = Math.Max(exFloor, Math.Min(100, _settings.ExtraSoftMaxPct[idx])),
                        Location = new Point(216, curY - 2), Size = new Size(80, 24), BackColor = pal.Surface, ForeColor = pal.Text
                    };
                    Label lExBands = new Label { Text = Loc.F("Acoustic_ExtraBands", "{0} Avoid Bands:", shortName), Location = new Point(16, curY + 34), Size = new Size(194, 22), ForeColor = pal.Text };
                    TextBox txtExBands = new TextBox
                    {
                        Text = _settings.ExtraAvoidBands[idx] ?? "",
                        Location = new Point(216, curY + 32), Size = new Size(236, 24), BackColor = pal.Surface, ForeColor = pal.Text
                    };
                    dlg.Controls.AddRange(new Control[] { lExMax, nudExMax, lExBands, txtExBands });
                    extraFanIds.Add(ch.FanId);
                    extraMaxNuds.Add(nudExMax);
                    extraBandBoxes.Add(txtExBands);
                    curY += 74;
                }

                int btnY = 236 + extraBlockH;
                Button btnClear = new Button { Text = Loc.T("Acoustic_ResetAll", "Reset All"), Location = new Point(16, btnY), Size = new Size(92, 32), Cursor = Cursors.Hand };
                Win11VisualStyle.StyleModernButton(btnClear, pal.Surface2, pal.Text, pal.Border, pal.IsDark);
                btnClear.Click += (s, ev) =>
                {
                    nudApuMax.Value = 100;
                    nudSysMax.Value = 100;
                    txtApuBands.Text = "";
                    txtSysBands.Text = "";
                    for (int k = 0; k < extraMaxNuds.Count; k++)
                    {
                        extraMaxNuds[k].Value = 100;
                        extraBandBoxes[k].Text = "";
                    }
                };

                Button btnCancel = new Button { Text = Loc.T("Wizard_CancelBtn", "Cancel"), DialogResult = DialogResult.Cancel, Location = new Point(270, btnY), Size = new Size(86, 32), Cursor = Cursors.Hand };
                Win11VisualStyle.StyleModernButton(btnCancel, pal.Surface2, pal.Text, pal.Border, pal.IsDark);

                Button btnOk = new Button { Text = Loc.T("Btn_Save", "Save"), DialogResult = DialogResult.OK, Location = new Point(364, btnY), Size = new Size(86, 32), Cursor = Cursors.Hand };
                Win11VisualStyle.StylePillButton(btnOk, pal, true);

                dlg.Controls.AddRange(new Control[] { btnClear, btnCancel, btnOk });
                dlg.AcceptButton = btnOk;
                dlg.CancelButton = btnCancel;

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _settings.ApuSoftMaxPct = (int)nudApuMax.Value;
                    _settings.SysSoftMaxPct = (int)nudSysMax.Value;
                    AcousticAvoidBand[] apuParsed = FanControllerService.ParseAvoidBands(txtApuBands.Text);
                    AcousticAvoidBand[] sysParsed = FanControllerService.ParseAvoidBands(txtSysBands.Text);
                    _settings.ApuAvoidBands = FanControllerService.FormatAvoidBands(apuParsed);
                    _settings.SysAvoidBands = FanControllerService.FormatAvoidBands(sysParsed);
                    for (int k = 0; k < extraFanIds.Count; k++)
                    {
                        int fanId = extraFanIds[k];
                        int idx = fanId - 3;
                        _settings.ExtraSoftMaxPct[idx] = (int)extraMaxNuds[k].Value;
                        AcousticAvoidBand[] exParsed = FanControllerService.ParseAvoidBands(extraBandBoxes[k].Text);
                        _settings.ExtraAvoidBands[idx] = FanControllerService.FormatAvoidBands(exParsed);
                        if (_controller != null)
                        {
                            _controller.SetExtraSoftMaxPct(fanId, _settings.ExtraSoftMaxPct[idx]);
                            _controller.SetExtraAvoidBands(fanId, exParsed);
                        }
                    }
                    if (_controller != null)
                    {
                        _controller.ApuSoftMaxPct = _settings.ApuSoftMaxPct;
                        _controller.SysSoftMaxPct = _settings.SysSoftMaxPct;
                        _controller.ApuAvoidBands = apuParsed;
                        _controller.SysAvoidBands = sysParsed;
                        _controller.InvalidateAppliedCache();
                    }
                    SaveSettings();
                    RebuildDriversMenu();
                    if (_curveCanvas != null) _curveCanvas.Invalidate();
                    if (_statusBarLabel != null)
                    {
                        _statusBarLabel.Text = Loc.F("Status_AcousticUpdated", "✓ Acoustic limits updated (APU max {0}%, Sys max {1}%)", _settings.ApuSoftMaxPct, _settings.SysSoftMaxPct);
                    }
                }
            }
        }

        private void ShowKernelDriverSecurityDialog(bool isStartupPrompt = false)
        {
            if (_isUnitTest) return;
            if (_calibrationRunning)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = Loc.T("Status_CalibStopDrivers", "↻ Stop fan calibration before modifying kernel drivers");
                return;
            }
            using (KernelDriverDialog dlg = new KernelDriverDialog(
                _isDarkMode,
                _themePref,
                isStartupPrompt,
                _settings.AutoPauseForAntiCheat,
                _settings.ShowDriverInstallPrompt,
                delegate
                {
                    bool ok = NativeInpOut.TryReloadDriver(true);
                    if (ok && NativeInpOut.IsDriverOpen())
                    {
                        if (_hw != null) _hw.ResetDriverInitialization();
                        _uiWriteErrorBannerDetail = null;
                        _uiWriteErrorFailCount = 0;
                        if (_controller != null) _controller.ClearStaleWriteErrors();
                        if (_errorBanner != null)
                        {
                            _errorBanner.Visible = false;
                            _errorBanner.Cursor = Cursors.Default;
                        }
                        UpdateReadOnlyUiState();
                        RefreshStatus();
                    }
                    return ok;
                }))
            {
                dlg.ShowDialog(this);
                if (isStartupPrompt)
                {
                    _settings.ShowDriverInstallPrompt = dlg.ShowPromptOnStartup;
                    SaveSettings();
                }
                if (dlg.DriverActivatedDuringSession)
                {
                    UpdateReadOnlyUiState();
                    RefreshStatus();
                }
            }
        }

        private void ToggleBackgroundServiceMode()
        {
            if (_isUnitTest) return;
            bool installed = WindowsServiceHost.IsServiceInstalled();
            string helperPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "minifan-helper.exe");

            if (!installed)
            {
                if (!File.Exists(helperPath))
                {
                    MessageBox.Show(this,
                        "Could not locate minifan-helper.exe next to MiniFanControl.exe.\n\nKeep minifan-helper.exe in the same folder to enable Background Service Mode.",
                        "Background Service Mode",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                string cfgPath = AppSettings.ResolveServiceConfigPath(true);
                DialogResult dr = MessageBox.Show(this,
                    "Enable Zero-UI Background Service Mode?\n\n" +
                    "• Starts automatically at Windows boot (before login — ideal for headless Mini PCs, servers & HTPCs)\n" +
                    "• Runs with minimal background RAM (~5-10 MB) and zero tray icon clutter\n" +
                    "• Shares your fan curves & profiles via:\n  " + cfgPath + "\n" +
                    "• Whenever you open MiniFanControl to adjust curves, the service pauses automatically and resumes seamlessly when you close the app.\n\n" +
                    "Install MiniFanControlService now?",
                    "Background Service Mode (Zero-UI Autostart)",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (dr != DialogResult.Yes) return;

                SaveSettings();
                AppSettings.SyncConfigToServicePath(AppSettings.GetSettingsPath());

                string msg;
                bool ok = WindowsServiceHost.InstallService(helperPath, cfgPath, out msg);
                if (!ok)
                {
                    MessageBox.Show(this,
                        "Failed to install Background Service:\n\n" + msg + "\n\nEnsure MiniFanControl is running as Administrator.",
                        "Background Service Mode",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return;
                }

                _serviceResumeOnExit = true;
                RebuildDriversMenu();
                if (_statusBarLabel != null)
                {
                    _statusBarLabel.Text = Loc.T("Status_ServiceInstalled", "✓ Background Service installed — close GUI whenever you're ready to hand control to the service");
                }

                DialogResult closeNow = MessageBox.Show(this,
                    "Background Service Mode is now installed!\n\n" +
                    "Would you like to close the GUI right now and hand fan control over to the low-RAM background service immediately?\n\n" +
                    "(Click 'No' to keep tweaking curves — the service will start automatically as soon as you close MiniFanControl.)",
                    "Background Service Ready",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);
                if (closeNow == DialogResult.Yes)
                {
                    _forceFullExit = true;
                    Close();
                }
            }
            else
            {
                string stateDesc = WindowsServiceHost.IsServiceRunning()
                    ? "Running"
                    : (_servicePausedByGui || _serviceResumeOnExit ? "Paused while GUI is open (resumes on close)" : "Installed (Stopped)");
                DialogResult dr = MessageBox.Show(this,
                    "MiniFanControlService is currently installed.\n" +
                    "Status: " + stateDesc + "\n" +
                    "Shared Config: " + AppSettings.ResolveServiceConfigPath(false) + "\n\n" +
                    "Do you want to STOP and UNINSTALL Background Service Mode?",
                    "Background Service Mode",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (dr != DialogResult.Yes) return;

                string msg;
                bool ok = WindowsServiceHost.UninstallService(out msg);
                if (ok)
                {
                    _servicePausedByGui = false;
                    _serviceResumeOnExit = false;
                    RebuildDriversMenu();
                    if (_statusBarLabel != null)
                    {
                        _statusBarLabel.Text = Loc.T("Status_ServiceUninstalled", "✓ Background Service uninstalled (interactive GUI mode active)");
                    }
                    MessageBox.Show(this, msg, "Background Service Mode", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    MessageBox.Show(this,
                        "Failed to uninstall Background Service:\n\n" + msg + "\n\nEnsure MiniFanControl is running as Administrator.",
                        "Background Service Mode",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }

    }
}
