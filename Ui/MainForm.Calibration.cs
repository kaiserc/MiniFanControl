using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace MiniFanControl
{
    public partial class MainForm
    {
        public void RunGuiFanCalibration()
        {
            RunGuiFanCalibration(null);
        }

        public void RunGuiFanCalibration(Action onApplied)
        {
            if (IsReadOnlyMonitoringMode)
            {
                MessageBox.Show(this,
                    "Fan calibration is disabled in Safe Read-Only Monitoring Mode because this hardware is unverified.\n\n" +
                    "MiniFanControl safely monitors your sensors without writing to unknown EC or Super I/O registers.\n" +
                    "To test calibration safely on this PC, enable 'Offline Demo / Simulation Mode' in Tools & Drivers.",
                    "MiniFanControl — Safe Read-Only Mode",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (onApplied != null)
            {
                _pendingCalibrationAppliedCallback += onApplied;
            }

            // Single-instance modeless dialog: if already open, focus/restore it instead of opening duplicates.
            if (_activeCalibrationDialog != null && !_activeCalibrationDialog.IsDisposed)
            {
                if (_activeCalibrationDialog.WindowState == FormWindowState.Minimized)
                    _activeCalibrationDialog.WindowState = FormWindowState.Normal;
                _activeCalibrationDialog.BringToFront();
                _activeCalibrationDialog.Activate();
                return;
            }

            try
            {
                FanCalibrationDialog dlg = new FanCalibrationDialog(
                    _isDarkMode,
                    _hw,
                    _demo,
                    _demoMode,
                    OnCalibrationProgressUpdate,
                    _themePref,
                    () => _lastStatus,
                    SetCalibrationRunningState);

                PositionModelessDialogForGraphAccess(dlg);

                dlg.CalibrationApplied += res => ApplyCalibrationResult(res);
                dlg.FormClosed += (s, ev) =>
                {
                    SetCalibrationRunningState(false);
                    _pendingCalibrationAppliedCallback = null;
                    if (ReferenceEquals(_activeCalibrationDialog, dlg))
                        _activeCalibrationDialog = null;
                    try { dlg.Dispose(); } catch { }
                };

                _activeCalibrationDialog = dlg;
                if (!_isUnitTest)
                {
                    dlg.Show(this);
                }
            }
            catch (Exception ex)
            {
                SetCalibrationRunningState(false);
                _pendingCalibrationAppliedCallback = null;
                MessageBox.Show(this, "Fan Calibration failed:\n" + ex.Message,
                    "MiniFanControl", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void PositionModelessDialogForGraphAccess(Form dlg)
        {
            if (dlg == null) return;
            try
            {
                Rectangle workArea = Screen.FromControl(this).WorkingArea;
                int clientW = _testClientWidthOverride > 0 ? _testClientWidthOverride : ClientSize.Width;
                int targetX;
                if (clientW >= S(1450))
                {
                    // In maximised/wide 2-column mode (Basic or Advanced), center over the left column
                    // so the right-hand Live Trend / Live Perf graph stays completely unobstructed & interactive.
                    targetX = Left + Math.Max(S(12), (S(1096) - dlg.Width) / 2);
                }
                else
                {
                    targetX = Left + (Width - dlg.Width) / 2;
                }
                int targetY = Top + (Height - dlg.Height) / 2;
                targetX = Math.Max(workArea.Left + 8, Math.Min(workArea.Right - dlg.Width - 8, targetX));
                targetY = Math.Max(workArea.Top + 8, Math.Min(workArea.Bottom - dlg.Height - 8, targetY));
                dlg.StartPosition = FormStartPosition.Manual;
                dlg.Location = new Point(targetX, targetY);
            }
            catch
            {
                dlg.StartPosition = FormStartPosition.CenterParent;
            }
        }

        internal void OnCalibrationProgressUpdate(FanCalibrationProgress prog)
        {
            if (IsDisposed) return;
            PulseWatchdogHeartbeat();

            string phaseText = !string.IsNullOrEmpty(prog.PhaseTitle) ? prog.PhaseTitle : "Calibrating fans...";
            if (_statusBarLabel != null)
            {
                SetLabelIfChanged(_statusBarLabel, "↻ " + phaseText + "  •  Graphs interactive (fan writes locked)");
            }

            FanStatus st = prog.LiveStatus;
            if (st.CpuTemp <= 0 && st.Fan1Rpm <= 0 && st.Fan2Rpm <= 0)
                return;

            _lastStatus = st;

            // Pace session history recording to _refreshIntervalMs so Live Trend's X-axis timeline stays accurate
            // while still redrawing live tiles, curve dot, and canvases responsively during the sweep.
            DateTime nowUtc = DateTime.UtcNow;
            int minSampleGapMs = Math.Max(200, _refreshIntervalMs - 40);
            if (_lastCalibrationGraphSampleUtc == DateTime.MinValue ||
                (nowUtc - _lastCalibrationGraphSampleUtc).TotalMilliseconds >= minSampleGapMs)
            {
                _sessionStats.Record(st);
                _lastCalibrationGraphSampleUtc = nowUtc;
            }

            if (_trayUpdateThrottle.TryBegin())
            {
                UpdateTrayIcons(st.CpuTemp, st.GpuTemp);
            }
            if (_overlayForm != null && _showOverlay)
            {
                _overlayForm.UpdateMetrics(st, "Calib", _hasDualFans, GetCurrentOsdPowerModeSummary(st));
            }

            if (!_isUnitTest && (!Visible || WindowState == FormWindowState.Minimized))
                return;

            ThemePalette pal = CurrentPalette;
            bool isXmas = (_themePref == ThemePreference.Xmas);
            Color tempFg = isXmas ? XmasText : (_isDarkMode ? DarkText : LightText);
            Color dimText = isXmas ? XmasTextDim : (_isDarkMode ? Color.FromArgb(0x93, 0x99, 0xB2) : Color.FromArgb(0x6C, 0x70, 0x86));
            Color warnRose = isXmas ? XmasRedDeep : Color.FromArgb(0xFB, 0x71, 0x85);
            string tUnit = TelemetrySessionStats.TempUnit(_useFahrenheit);
            string gpuLbl = st.GpuShortLabel;

            UpdateTelemetryTiles(st, tUnit, gpuLbl, false, false, "Calib", "Calib", pal, tempFg, dimText, warnRose);
            InvalidateAllMetricBoxes();

            int apuTemp = Math.Max(st.CpuTemp, st.GpuTemp);
            string apuSrc = (st.GpuTemp > st.CpuTemp) ? "iGPU" : "CPU";
            _lastHeaderFanRpm = st.Fan1Rpm;
            string sysSrc;
            int sysThermalSource = FanControllerService.ResolveSysThermalSource(st, apuTemp, _settings.SysIncludeDdrTemp, out sysSrc);

            if (_curveCanvas != null)
            {
                _curveCanvas.ApuProfile = _apuProfile;
                _curveCanvas.SysProfile = _sysProfile;
                _curveCanvas.CurrentApuTemp = apuTemp;
                _curveCanvas.CurrentSysTemp = sysThermalSource;
                _curveCanvas.CurrentApuSource = apuSrc;
                _curveCanvas.CurrentSysSource = sysSrc;
                _curveCanvas.CurrentFan1Rpm = st.Fan1Rpm;
                _curveCanvas.CurrentFan2Rpm = st.Fan2Rpm;
                _curveCanvas.UseFahrenheit = _useFahrenheit;
                if (_curveCanvas.Visible)
                    _curveCanvas.Invalidate();
            }
            if (_liveCanvas != null)
            {
                _liveCanvas.SampleIntervalMs = _refreshIntervalMs;
                _liveCanvas.UseFahrenheit = _useFahrenheit;
                _liveCanvas.Status = st;
                if (_liveCanvas.Visible)
                    _liveCanvas.Invalidate();
            }
            if (_perfCanvas != null)
            {
                _perfCanvas.SampleIntervalMs = _refreshIntervalMs;
                _perfCanvas.UpdateStatus(st);
                if (_perfCanvas.Visible)
                    _perfCanvas.Invalidate();
            }
        }

        internal void SetCalibrationRunningState(bool active)
        {
            if (IsDisposed) return;

            if (active)
            {
                if (_calibrationRunning) return;
                _calibrationRunning = true;
                _calibrationSavedTimerEnabled = _refreshTimer != null && _refreshTimer.Enabled;
                _lastCalibrationGraphSampleUtc = DateTime.MinValue;

                if (_controller != null) _controller.PauseForSuspend();
                if (_refreshTimer != null) _refreshTimer.Stop();
                PulseWatchdogHeartbeat();

                if (!_isUnitTest)
                {
                    if (_calibrationWatchdogKeepAlive == null)
                    {
                        _calibrationWatchdogKeepAlive = new System.Windows.Forms.Timer { Interval = 750 };
                        _calibrationWatchdogKeepAlive.Tick += (s, ev) => PulseWatchdogHeartbeat();
                    }
                    if (!_calibrationWatchdogKeepAlive.Enabled)
                        _calibrationWatchdogKeepAlive.Start();
                }

                UpdateWriteControlEnabledStates();
                RebuildDriversMenu();
                RebuildTrayContextMenus();
            }
            else
            {
                if (_calibrationWatchdogKeepAlive != null)
                {
                    _calibrationWatchdogKeepAlive.Stop();
                    _calibrationWatchdogKeepAlive.Dispose();
                    _calibrationWatchdogKeepAlive = null;
                }
                PulseWatchdogHeartbeat();

                if (_calibrationRunning)
                {
                    _calibrationRunning = false;
                    if (!_isSystemSuspended)
                    {
                        if (_controller != null) _controller.ResumeFromSuspend(false);
                        if (_refreshTimer != null && _calibrationSavedTimerEnabled)
                            _refreshTimer.Start();
                    }
                    UpdateWriteControlEnabledStates();
                    RebuildDriversMenu();
                    RebuildTrayContextMenus();
                }
            }
        }

        internal void ApplyCalibrationResult(FanCalibrationResult res)
        {
            if (IsDisposed || res == null || res.WasCanceled || res.WasThermalAborted)
                return;

            if (res.TargetFanId == 0)
            {
                _hasDualFans = res.HasDualFans;
                FanCurveProfile.ApuMinSpinPct = res.ApuMinSpinPct;
                FanCurveProfile.SysMinSpinPct = res.SysMinSpinPct;
                FanCurveProfile.ApuMaxRpm = res.ApuMaxRpm;
                FanCurveProfile.SysMaxRpm = res.SysMaxRpm;
            }
            else if (res.TargetFanId == 1)
            {
                FanCurveProfile.ApuMinSpinPct = res.ApuMinSpinPct;
                FanCurveProfile.ApuMaxRpm = res.ApuMaxRpm;
            }
            else if (res.TargetFanId == 2)
            {
                FanCurveProfile.SysMinSpinPct = res.SysMinSpinPct;
                FanCurveProfile.SysMaxRpm = res.SysMaxRpm;
            }

            if (res.ExtraChannels != null)
            {
                for (int e = 0; e < res.ExtraChannels.Length; e++)
                {
                    ExtraChannelCalibrationResult ec = res.ExtraChannels[e];
                    if (ec == null || ec.FanId < 3 || ec.FanId > 6) continue;
                    if (res.TargetFanId != 0 && res.TargetFanId != ec.FanId) continue;
                    FanCurveProfile.SetMinSpinPct(ec.FanId, ec.MinSpinPct);
                    if (!ec.SkippedNoTach && ec.MaxRpm > 0)
                        FanCurveProfile.SetMaxRpm(ec.FanId, ec.MaxRpm);
                }
            }
            FanCurveProfile.LastCalibratedDate = !string.IsNullOrEmpty(res.CalibratedAt)
                ? res.CalibratedAt
                : DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

            if (_controller != null) _controller.InvalidateAppliedCache();
            ApplyFanLayoutMode();
            UpdateCalibrationBadge();
            RefreshAutoTunedCurveAfterCalibration();
            SaveSettings();
            RebuildDriversMenu();
            NotifySafetyTrayAlertIfMinimized(
                "calibration",
                "MiniFanControl — Calibration Complete",
                string.Format("Calibrated spin floors: APU {0}%{1}.",
                    FanCurveProfile.ApuMinSpinPct,
                    _hasDualFans ? string.Format(", Sys {0}%", FanCurveProfile.SysMinSpinPct) : ""),
                ToolTipIcon.Info,
                5);

            if (_activeSetupAssistantDialog != null && !_activeSetupAssistantDialog.IsDisposed)
            {
                _activeSetupAssistantDialog.RefreshCalibBadge();
                _activeSetupAssistantDialog.RefreshLiveReadiness();
            }

            Action pending = _pendingCalibrationAppliedCallback;
            _pendingCalibrationAppliedCallback = null;
            if (pending != null)
            {
                try { pending(); }
                catch (Exception ex) { WatchdogSupervisor.LogWatchdogEvent("Calibration applied callback error: " + ex.Message); }
            }
        }

        private bool _showSetupAssistant
        {
            get { return _settings.ShowSetupAssistant; }
            set { _settings.ShowSetupAssistant = value; }
        }

        internal void ShowSetupAssistantDialog(bool manual)
        {
            if (_isUnitTest) return;
            if (_activeSetupAssistantDialog != null && !_activeSetupAssistantDialog.IsDisposed)
            {
                if (_activeSetupAssistantDialog.WindowState == FormWindowState.Minimized)
                    _activeSetupAssistantDialog.WindowState = FormWindowState.Normal;
                _activeSetupAssistantDialog.BringToFront();
                _activeSetupAssistantDialog.Activate();
                return;
            }

            SetupAssistantDialog dlg = new SetupAssistantDialog(this, _isDarkMode, _themePref, _showSetupAssistant, IsReadOnlyMonitoringMode, () => _lastStatus);
            dlg.FormClosed += (s, ev) =>
            {
                _showSetupAssistant = dlg.ShowOnStartupIfUncalibrated;
                SaveSettings();
                if (ReferenceEquals(_activeSetupAssistantDialog, dlg))
                    _activeSetupAssistantDialog = null;
                try { dlg.Dispose(); } catch { }
            };
            _activeSetupAssistantDialog = dlg;
            dlg.Show(this);
        }

        private void ToggleDualFanMode()
        {
            if (_calibrationRunning)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = Loc.T("Status_CalibStopLayout", "↻ Stop fan calibration before changing 1-Fan / 2-Fan layout");
                return;
            }
            _hasDualFans = !_hasDualFans;
            if (_controller != null) _controller.InvalidateAppliedCache();
            ApplyFanLayoutMode();
            SaveSettings();
            RebuildDriversMenu();
            RefreshStatus();
        }
    }
}
