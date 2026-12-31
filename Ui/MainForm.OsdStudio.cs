using System;
using System.Drawing;
using System.Windows.Forms;

namespace MiniFanControl
{
    public partial class MainForm
    {
        private void InitOverlayForm()
        {
            _overlayForm = new CapFrameXOverlayForm
            {
                Location = new Point(Math.Max(0, _osd.OverlayX), Math.Max(0, _osd.OverlayY)),
                Stats = _sessionStats,
                ProcessorBadgeText = GetRyzenTierBadge(),
                SampleIntervalMs = _refreshIntervalMs
            };
            _osd.ApplyToOverlay(_overlayForm, _themePref, _hasDualFans, _useFahrenheit);
            if (!_osd.OledPixelShift)
                _overlayForm.AdvancePixelShiftIfDue(DateTime.UtcNow, 60);
            _overlayForm.UpdateDimensions();
            _overlayForm.PositionOrLayoutChanged += (s, e) =>
            {
                _osd.ReadFromOverlay(_overlayForm);
                SyncOsdStudioUiFromOverlay();
                SaveSettings();
                RebuildDriversMenu();
            };
            _overlayForm.RequestHideOverlay += (s, e) =>
            {
                if (_showOverlayCb != null) _showOverlayCb.Checked = false;
                else SetOverlayVisible(false);
            };
            _overlayForm.RequestToggleLock += (s, e) =>
            {
                if (_lockOverlayCb != null) _lockOverlayCb.Checked = !_lockOverlay;
                else SetOverlayLocked(!_lockOverlay);
            };
            _overlayForm.RequestOpenOsdConfig += (s, e) => OpenOsdConfigTab();
            _overlayForm.RequestSnapLocation += (s, corner) => SetOverlayCornerPosition(corner);
            _overlayForm.RequestSamplingInterval += (s, ms) => SetRefreshInterval(ms);

            // Pre-seed live telemetry into overlay before first display so dimensions account for all active rows
            if (_lastStatus.RamTotalGb <= 0 && _hw != null)
            {
                try { _lastStatus = _hw.GetStatus(); } catch { }
            }
            string initMode = (!_hasDualFans || _apuProfile == null)
                ? ShortModeTag(_apuProfile, "Auto")
                : string.Format("{0}/{1}", ShortModeTag(_apuProfile, "Auto"), ShortModeTag(_sysProfile ?? _apuProfile, "Auto"));
            _overlayForm.UpdateMetrics(_lastStatus, initMode, _hasDualFans, GetCurrentOsdPowerModeSummary(_lastStatus));

            if (_showOverlay)
            {
                _overlayForm.Show();
                _overlayForm.ApplyClickThrough(_lockOverlay);
                _overlayForm.EnsureTopMost();
                _overlayForm.BringToFront();
                _overlayForm.Invalidate();
            }
        }

        private OsdStudioControl CreateOsdStudioControl()
        {
            OsdStudioControl studio = new OsdStudioControl(
                _osd,
                () => CurrentPalette,
                _uiToolTip,
                () => _hasDualFans,
                _showOverlay,
                _lockOverlay);
            studio.ConfigChanged += (s, e) =>
            {
                SyncOverlayFromStudio();
                SyncOsdStudioUiFromOverlay(false);
            };
            studio.OpacityPreviewChanged += (s, pct) =>
            {
                if (_overlayForm != null) _overlayForm.ApplyOpacity(pct);
            };
            studio.OpacityCommitted += (s, pct) =>
            {
                if (_overlayForm != null) _overlayForm.ApplyOpacity(pct);
                SaveSettings();
            };
            studio.SnapCornerRequested += (s, corner) => SetOverlayCornerPosition(corner);
            studio.ToggleOverlayRequested += (s, e) =>
            {
                if (_showOverlayCb != null) _showOverlayCb.Checked = !_showOverlay;
                else SetOverlayVisible(!_showOverlay);
                SyncOsdStudioUiFromOverlay();
            };
            studio.ToggleLockRequested += (s, e) =>
            {
                if (_lockOverlayCb != null) _lockOverlayCb.Checked = !_lockOverlay;
                else SetOverlayLocked(!_lockOverlay);
                SyncOsdStudioUiFromOverlay();
            };
            studio.StatusMessageRequested += (s, msg) =>
            {
                if (_statusBarLabel != null && !string.IsNullOrEmpty(msg))
                    _statusBarLabel.Text = msg;
            };
            return studio;
        }

        private OsdOverlayConfig _baselineOsdBeforeWorkload = null;

        /// <summary>
        /// Applies or restores a per-game OSD layout preset when WorkloadProfileSwitcher transitions.
        /// Preserves the user's exact baseline OSD configuration without overwriting persisted minifancontrol.cfg.
        /// </summary>
        internal bool ApplyWorkloadOsdTransition(WorkloadSwitchAction action, string targetOsdPresetName)
        {
            if (action == WorkloadSwitchAction.ApplyWorkloadProfile && !string.IsNullOrWhiteSpace(targetOsdPresetName))
            {
                if (_baselineOsdBeforeWorkload == null)
                {
                    _baselineOsdBeforeWorkload = _osd.Clone();
                }
                if (_osd.ApplyPresetByName(targetOsdPresetName, _hasDualFans))
                {
                    if (_overlayForm != null)
                    {
                        _overlayForm.Stats = _sessionStats;
                        _osd.ApplyToOverlay(_overlayForm, _themePref, _hasDualFans, _useFahrenheit);
                        _overlayForm.UpdateDimensions();
                        _overlayForm.Invalidate();
                    }
                    SyncOsdStudioUiFromOverlay(false);
                    return true;
                }
            }
            else if (action == WorkloadSwitchAction.RestoreBaselineProfile && _baselineOsdBeforeWorkload != null)
            {
                _osd.CopyFrom(_baselineOsdBeforeWorkload);
                _baselineOsdBeforeWorkload = null;
                if (_overlayForm != null)
                {
                    _overlayForm.Stats = _sessionStats;
                    _osd.ApplyToOverlay(_overlayForm, _themePref, _hasDualFans, _useFahrenheit);
                    _overlayForm.UpdateDimensions();
                    _overlayForm.Invalidate();
                }
                SyncOsdStudioUiFromOverlay(false);
                return true;
            }
            return false;
        }

        private void SyncOverlayFromStudio()
        {
            if (_overlayForm == null) return;
            _overlayForm.Stats = _sessionStats;
            _osd.ApplyToOverlay(_overlayForm, _themePref, _hasDualFans, _useFahrenheit);
            if (!_osd.OledPixelShift)
                _overlayForm.AdvancePixelShiftIfDue(DateTime.UtcNow, 60);
            _overlayForm.UpdateDimensions();
            _overlayForm.Invalidate();
            SaveSettings();
        }

        internal static void ComputeOsdFanCapabilities(
            bool demoMode,
            bool isReadOnly,
            bool hasDualFans,
            int fan1Rpm,
            int fan2Rpm,
            int extraFanCount,
            out bool hasApuFan,
            out bool hasSysFan,
            out bool hasExtraFans)
        {
            hasApuFan = demoMode || !isReadOnly || fan1Rpm > 0;
            hasSysFan = hasDualFans && (demoMode || !isReadOnly || fan2Rpm > 0);
            hasExtraFans = extraFanCount > 0;
        }

        private void SyncOsdStudioUiFromOverlay(bool readFromOverlay = true)
        {
            if (readFromOverlay && _overlayForm != null)
            {
                _osd.ReadFromOverlay(_overlayForm);
            }
            if (_liveCanvas != null)
            {
                _liveCanvas.ShowCpu = _osd.TrendCpu;
                _liveCanvas.ShowGpu = _osd.TrendGpu;
                _liveCanvas.ShowRam = _osd.TrendRam;
                _liveCanvas.ShowNvme = _osd.TrendNvme;
                _liveCanvas.ShowPower = _osd.TrendPower;
                _liveCanvas.ShowAmbient = _osd.TrendAmbient;
                _liveCanvas.ShowApuRpm = _osd.TrendApuFan;
                _liveCanvas.ShowSysRpm = _osd.TrendSysFan;
                _liveCanvas.Invalidate();
            }

            if (_osdConfigPanel != null)
            {
                bool hasNpu = _demoMode || _lastStatus.NpuActivityPct >= 0 || AmdAdlGpuSensor.HasNpuHardware;
                bool hasHotspot = _demoMode || _lastStatus.GpuHotspotTemp > 0;
                int extraCount = (_demoMode && _demo != null && _demo.SimulatedFanCount > 2)
                    ? (_demo.SimulatedFanCount - 2)
                    : (_lastStatus.ExtraFans != null ? _lastStatus.ExtraFans.Length : 0);
                bool hasApuFan, hasSysFan, hasExtraFans;
                ComputeOsdFanCapabilities(
                    _demoMode,
                    IsReadOnlyMonitoringMode,
                    _hasDualFans,
                    _lastStatus.Fan1Rpm,
                    _lastStatus.Fan2Rpm,
                    extraCount,
                    out hasApuFan,
                    out hasSysFan,
                    out hasExtraFans);
                _osdConfigPanel.SyncFromConfig(
                    _showOverlay,
                    _lockOverlay,
                    _hasDualFans,
                    hasNpu,
                    hasHotspot,
                    hasApuFan,
                    hasSysFan,
                    hasExtraFans,
                    IsReadOnlyMonitoringMode,
                    UseDesktopCpuFanLabel);
            }

            UpdateOsdStudioStyles();
        }

        private void SetOverlayCornerPosition(int corner)
        {
            if (_overlayForm == null) return;
            Screen screen = Screen.FromControl(_overlayForm.Visible ? (Form)_overlayForm : this);
            Rectangle wa = screen.WorkingArea;
            _overlayForm.UpdateDimensions();
            int w = _overlayForm.Width;
            int h = _overlayForm.Height;
            int margin = 16;

            switch (corner)
            {
                case 0: // Top-Left
                    _osd.OverlayX = wa.Left + margin;
                    _osd.OverlayY = wa.Top + margin;
                    break;
                case 1: // Top-Right
                    _osd.OverlayX = wa.Right - w - margin;
                    _osd.OverlayY = wa.Top + margin;
                    break;
                case 2: // Bottom-Left
                    _osd.OverlayX = wa.Left + margin;
                    _osd.OverlayY = Math.Max(wa.Top + margin, wa.Bottom - h - margin);
                    break;
                case 3: // Bottom-Right
                    _osd.OverlayX = wa.Right - w - margin;
                    _osd.OverlayY = Math.Max(wa.Top + margin, wa.Bottom - h - margin);
                    break;
                case 4: // Center-Top
                    _osd.OverlayX = wa.Left + Math.Max(0, (wa.Width - w) / 2);
                    _osd.OverlayY = wa.Top + margin;
                    break;
                case 5: // Center-Bottom
                    _osd.OverlayX = wa.Left + Math.Max(0, (wa.Width - w) / 2);
                    _osd.OverlayY = Math.Max(wa.Top + margin, wa.Bottom - h - margin);
                    break;
            }

            if (_osd.EdgeStripLayout)
            {
                _osd.OverlayX = wa.Left + 12;
                bool bottomSnap = (corner == 2 || corner == 3 || corner == 5);
                _osd.OverlayY = bottomSnap ? Math.Max(wa.Top + 8, wa.Bottom - h - 8) : (wa.Top + 8);
            }

            _overlayForm.Location = new Point(_osd.OverlayX, _osd.OverlayY);
            _overlayForm.ResetPixelShiftOrigin();
            SaveSettings();
            _overlayForm.Invalidate();
        }

        private void OpenOsdConfigTab()
        {
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            Show();
            Activate();
            BringToFront();

            if (!_showOverlay)
            {
                if (_showOverlayCb != null) _showOverlayCb.Checked = true;
                else SetOverlayVisible(true);
            }

            SetOsdConfigViewMode(true);
        }

        private void SetPresetsAndCustomVisible(bool visible)
        {
            if (_modeButtons != null)
            {
                for (int i = 0; i < _modeButtons.Length; i++)
                {
                    if (_modeButtons[i] != null) _modeButtons[i].Visible = visible;
                }
            }
            if (_fanTargetLabel != null) _fanTargetLabel.Visible = visible;
            if (_fanTargetCombo != null) _fanTargetCombo.Visible = visible;
            if (_customLabel != null) _customLabel.Visible = visible;
            if (_customModeCombo != null) _customModeCombo.Visible = visible;
            if (_activateCustomBtn != null) _activateCustomBtn.Visible = visible;
            if (_autoTuneCustomBtn != null) _autoTuneCustomBtn.Visible = visible;
            if (_addCustomBtn != null) _addCustomBtn.Visible = visible;
            if (_importCurveBtn != null) _importCurveBtn.Visible = visible;
            if (_exportCurveBtn != null) _exportCurveBtn.Visible = visible;
            if (_deleteCustomBtn != null) _deleteCustomBtn.Visible = visible;
        }

        private void SetManualFanControlVisible(bool visible)
        {
            _manualFanControlVisible = visible;
            bool effective = visible && !_basicDashboardMode;
            if (_manualFanHeaderLabel != null) _manualFanHeaderLabel.Visible = effective;
            if (_calibBadgeLabel != null) _calibBadgeLabel.Visible = effective;
            if (_fanCardPanel != null) _fanCardPanel.Visible = effective;

            int clientH = _testClientHeightOverride > 0 ? _testClientHeightOverride : ClientSize.Height;
            ApplyDynamicVerticalLayout(clientH);
        }

        private void SetOsdConfigViewMode(bool show)
        {
            _showingOsdConfig = show;
            if (show)
            {
                _showingLiveTelemetry = false;
                _showingPerfGraph = false;
                _showingSensorsTable = false;
                _highlightedMetric = 0;
            }

            if (_osdConfigPanel != null) _osdConfigPanel.Visible = show;

            bool isFanTab = !show && !_showingLiveTelemetry && !_showingPerfGraph && !_showingSensorsTable;
            SetPresetsAndCustomVisible(isFanTab);
            SetManualFanControlVisible(isFanTab);

            if (show)
            {
                if (_curveCanvas != null) _curveCanvas.Visible = false;
                if (_liveCanvas != null && !_liveCanvas.IsPoppedOut) _liveCanvas.Visible = false;
                if (_perfCanvas != null && !_perfCanvas.IsPoppedOut) _perfCanvas.Visible = false;
                if (_sensorsTable != null && !_sensorsTable.IsPoppedOut) _sensorsTable.Visible = false;
                if (_curveHintLabel != null)
                    _curveHintLabel.Text = Loc.T("OsdStudio_Hint", "OSD Overlay Studio — configure live graphs, placement, opacity and telemetry metrics");
                SyncOsdStudioUiFromOverlay();
            }
            else
            {
                if (_showingSensorsTable && _sensorsTable != null && !_sensorsTable.IsPoppedOut)
                {
                    if (_curveCanvas != null) _curveCanvas.Visible = false;
                    if (_liveCanvas != null && !_liveCanvas.IsPoppedOut) _liveCanvas.Visible = false;
                    if (_perfCanvas != null && !_perfCanvas.IsPoppedOut) _perfCanvas.Visible = false;
                    _sensorsTable.Visible = true;
                    PushSensorsTableSnapshot();
                }
                else if (_showingPerfGraph && _perfCanvas != null && !_perfCanvas.IsPoppedOut)
                {
                    if (_curveCanvas != null) _curveCanvas.Visible = false;
                    if (_liveCanvas != null && !_liveCanvas.IsPoppedOut) _liveCanvas.Visible = false;
                    if (_sensorsTable != null && !_sensorsTable.IsPoppedOut) _sensorsTable.Visible = false;
                    _perfCanvas.Visible = true; _perfCanvas.Invalidate();
                }
                else if (_showingLiveTelemetry && _liveCanvas != null && !_liveCanvas.IsPoppedOut)
                {
                    if (_curveCanvas != null) _curveCanvas.Visible = false;
                    if (_perfCanvas != null && !_perfCanvas.IsPoppedOut) _perfCanvas.Visible = false;
                    if (_sensorsTable != null && !_sensorsTable.IsPoppedOut) _sensorsTable.Visible = false;
                    _liveCanvas.Visible = true; _liveCanvas.Invalidate();
                }
                else
                {
                    if (_liveCanvas != null && !_liveCanvas.IsPoppedOut) _liveCanvas.Visible = false;
                    if (_perfCanvas != null && !_perfCanvas.IsPoppedOut) _perfCanvas.Visible = false;
                    if (_sensorsTable != null && !_sensorsTable.IsPoppedOut) _sensorsTable.Visible = false;
                    if (_curveCanvas != null) { _curveCanvas.Visible = true; _curveCanvas.Invalidate(); }
                }
                UpdateCurveHint();
            }

            UpdateCurveTabStyles();
            UpdateOsdStudioStyles();
            UpdatePerCoreClockProbingDemand();
            InvalidateAllMetricBoxes();
            UpdateWideLayout();
        }

        private string GetCurrentOsdPowerModeSummary(FanStatus st)
        {
            int code = GetLiveActivePowerModeCode();
            if (code < 0 || code > 2) code = st.ModeCode;
            switch (code)
            {
                case 1: return "Perf";
                case 2: return "Sil";
                case 0: return "Bal";
                default: return null;
            }
        }

        private string GetCurrentOsdModeSummary(FanStatus st)
        {
            if (IsReadOnlyMonitoringMode) return "Read-Only";
            if (_biosAutoControlActive) return "BIOS Auto";
            string apuTag = _apuManualOverride ? "Man" : ShortModeTag(_apuProfile, st.Mode);
            string sysTag = _sysManualOverride ? "Man" : ShortModeTag(_sysProfile, st.Mode);
            return (!_hasDualFans || apuTag == sysTag)
                ? apuTag
                : string.Format("{0}/{1}", apuTag, sysTag);
        }

        private void SetOverlayVisible(bool visible)
        {
            _showOverlay = visible;
            if (_overlayForm != null)
            {
                if (visible)
                {
                    _overlayForm.IsReadOnlyMode = IsReadOnlyMonitoringMode;
                    _overlayForm.SampleIntervalMs = _refreshIntervalMs;
                    if (!_overlayForm.Visible) _overlayForm.Show();
                    _overlayForm.ApplyClickThrough(_lockOverlay);
                    _overlayForm.EnsureTopMost();
                    _overlayForm.BringToFront();
                    if (_lastStatus.CpuTemp > 0 || _lastStatus.RamTotalGb > 0)
                    {
                        _overlayForm.UpdateMetrics(_lastStatus, GetCurrentOsdModeSummary(_lastStatus), _hasDualFans, GetCurrentOsdPowerModeSummary(_lastStatus));
                    }
                    _overlayForm.Invalidate();
                }
                else
                {
                    _overlayForm.Hide();
                }
            }
            SaveSettings();
            RebuildDriversMenu();
            RefreshStatus();
        }

        private void SetOverlayLocked(bool locked)
        {
            _lockOverlay = locked;
            if (_overlayForm != null)
            {
                _overlayForm.ApplyClickThrough(locked);
            }
            UpdateOsdStudioStyles();
            SaveSettings();
            RebuildDriversMenu();
        }

        internal void SafeDisposeContextMenuDeferred(ContextMenuStrip oldMenu)
        {
            if (oldMenu == null || oldMenu.IsDisposed) return;

            // Close first while the handle is still alive so WinForms' ToolStripManager.ModalMenuFilter
            // cleanly pops this dropdown (and any open submenus) off its active modal stack.
            try
            {
                if (oldMenu.Visible)
                    oldMenu.Close(ToolStripDropDownCloseReason.CloseCalled);
            }
            catch { }

            // Defer Dispose() past the current WM_LBUTTONUP / PreFilterMessage / Item.Click dispatch so
            // ModalMenuFilter can never touch a disposed ToolStripDropDown handle (ObjectDisposedException).
            if (IsHandleCreated && !IsDisposed)
            {
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        try
                        {
                            if (!oldMenu.IsDisposed)
                            {
                                if (oldMenu.Visible) oldMenu.Close(ToolStripDropDownCloseReason.CloseCalled);
                                oldMenu.Dispose();
                            }
                        }
                        catch { }
                    });
                    return;
                }
                catch { }
            }

            try
            {
                if (!oldMenu.IsDisposed) oldMenu.Dispose();
            }
            catch { }
        }

        private void RebuildDriversMenu()
        {
            ContextMenuStrip oldMenu = _driversMenu;
            _driversMenu = CreateDriversAndToolsMenu();
            SafeDisposeContextMenuDeferred(oldMenu);
        }

        private void ToggleOverlayLayoutStyle()
        {
            _osd.VerticalLayout = !_osd.VerticalLayout;
            if (_overlayForm != null)
            {
                _overlayForm.VerticalLayout = _osd.VerticalLayout;
                _overlayForm.UpdateDimensions();
                _overlayForm.Invalidate();
            }
            SaveSettings();
            RebuildDriversMenu();
        }

        private void UpdateOsdStudioStyles()
        {
            ThemePalette pal = CurrentPalette;
            if (_optCardOsdConfigBtn != null)
            {
                Win11VisualStyle.StyleModernButton(_optCardOsdConfigBtn, pal.Surface2, pal.Text, pal.Border, pal.IsDark);
            }
            if (_osdConfigPanel != null)
            {
                _osdConfigPanel.ApplyTheme(pal, _showOverlay, _lockOverlay);
            }
        }
    }
}
