using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace MiniFanControl
{
    public partial class MainForm
    {
        internal static string FormatRpmText(int rpm, bool manualSliderOverride, int manualPct, bool isRamping, int minSpinPct = -1)
        {
            return DashboardSessionPresenter.FormatRpmText(rpm, manualSliderOverride, manualPct, isRamping, minSpinPct);
        }

        private int _uiSamplePending = 0;

        private void OnHardwareWorkerSample(FanStatus st)
        {
            Interlocked.Exchange(ref _uiSamplePending, 0);
            try
            {
                _lastStatus = st;
                if ((DateTime.UtcNow - _lastWorkerSampleUtc).TotalMilliseconds < 4500)
                {
                    PulseWatchdogHeartbeat();
                }
                ApplyStatusToUi(st);
                FanCurveProfile curApu = _apuProfile;
                FanCurveProfile curSys = _sysProfile;
                string wsMsg;
                WorkloadSwitchAction wsAction = AutomationCoordinator.EvaluateAndApplyWorkloadSwitch(
                    _workloadSwitcher,
                    _controller,
                    st,
                    IsReadOnlyMonitoringMode || _isSystemSuspended,
                    _antiCheatMonitor.IsPaused,
                    FindProfileByName,
                    ref curApu,
                    ref curSys,
                    out wsMsg);
                if (wsAction != WorkloadSwitchAction.None)
                {
                    _apuProfile = curApu;
                    _sysProfile = curSys;
                    bool osdChanged = ApplyWorkloadOsdTransition(wsAction, _workloadSwitcher.TargetOsdPresetName);
                    if (osdChanged && wsAction == WorkloadSwitchAction.ApplyWorkloadProfile && !string.IsNullOrEmpty(wsMsg))
                    {
                        wsMsg = wsMsg + " • OSD: " + _workloadSwitcher.TargetOsdPresetName;
                    }
                    if (!string.IsNullOrEmpty(wsMsg) && _statusBarLabel != null)
                        _statusBarLabel.Text = wsMsg;
                }
            }
            catch (Exception ex)
            {
                WatchdogSupervisor.LogWatchdogEvent("OnHardwareWorkerSample UI update error: " + ex.Message);
            }
        }

        private void OnHardwareWorkerError(Exception ex)
        {
            _errorBanner.Text = "⚠️ " + ex.Message;
            _errorBanner.Visible = true;
            _statusBarLabel.ForeColor = _isDarkMode ? ErrorFgDark : ErrorFgLight;
            _statusBarLabel.Text = Loc.T("Status_DriverProbeNotice", "⚠️ Driver/Hardware probe notice (see banner)");
        }

        private static void SetLabelIfChanged(Label lbl, string text)
        {
            if (lbl != null && lbl.Text != text) lbl.Text = text;
        }

        private static void SetLabelIfChanged(Label lbl, string text, Color foreColor)
        {
            if (lbl == null) return;
            if (lbl.ForeColor.ToArgb() != foreColor.ToArgb()) lbl.ForeColor = foreColor;
            if (lbl.Text != text) lbl.Text = text;
        }

        private void ApplyStatusToUi(FanStatus st)
        {
            if (!string.IsNullOrEmpty(_lastHardwareWriteError))
            {
                string errText = string.Format("⚠️ Hardware Write Verification Failed: {0} (Failures: {1}, Retrying...)", _lastHardwareWriteError, _consecutiveWriteFailures);
                SetLabelIfChanged(_errorBanner, errText);
                if (!_errorBanner.Visible) _errorBanner.Visible = true;
                SetLabelIfChanged(_statusBarLabel, string.Format("⚠️ Hardware write rejected ({0} retries)", _consecutiveWriteFailures), _isDarkMode ? ErrorFgDark : ErrorFgLight);
            }
            else
            {
                if (_errorBanner.Visible) _errorBanner.Visible = false;
            }
            _sessionStats.Record(st);
            if (_sessionLogger.IsLogging)
                _sessionLogger.WriteSample(st);
            if (!_isUnitTest && _mqttPublisher.IsEnabled)
            {
                string hwProfName = _demoMode
                    ? "Demo Mode"
                    : (_hw != null && _hw.Profile != null ? _hw.Profile.DisplayName : (_sysInfo != null ? _sysInfo.GetCompactSummary() : "Unknown"));
                bool isRo = !_demoMode && (_hw == null || _hw.Profile == null || !_hw.Profile.AllowsActiveWriteControl);
                bool failsafe = _controller != null && _controller.ReadOnlyFailsafeLatched;
                _mqttPublisher.EnqueueSample(
                    st,
                    _apuProfile != null ? _apuProfile.Name : "Balanced",
                    _sysProfile != null ? _sysProfile.Name : "Balanced",
                    hwProfName,
                    isRo,
                    failsafe,
                    _hasDualFans);
            }

            DateTime nowUtc = DateTime.UtcNow;
            bool isRamping = nowUtc < _rampUntil;

            string gpuLbl = st.GpuShortLabel;
            // Throttle synchronous Shell_NotifyIconW IPC (tray icons <= 1 Hz, tooltip text <= 0.33 Hz) so
            // high-frequency 100ms polling never blocks the UI thread waiting on explorer.exe under GPU/AI load.
            if (_trayUpdateThrottle.TryBegin())
            {
                UpdateTrayIcons(st.CpuTemp, st.GpuTemp);
            }
            if (_trayTooltipThrottle.TryBegin())
            {
                if (_cpuTrayIcon != null && _cpuTrayIcon.Visible)
                {
                    string tip = DashboardSessionPresenter.FormatTrayTooltip(false, st.CpuTemp, st.GpuTemp, st.Fan1Rpm, st.Fan2Rpm, _useFahrenheit, gpuLbl, UseDesktopCpuFanLabel);
                    if (_cpuTrayIcon.Text != tip) _cpuTrayIcon.Text = tip;
                }

                if (_gpuTrayIcon != null && _gpuTrayIcon.Visible)
                {
                    string tip = DashboardSessionPresenter.FormatTrayTooltip(true, st.CpuTemp, st.GpuTemp, st.Fan1Rpm, st.Fan2Rpm, _useFahrenheit, gpuLbl, UseDesktopCpuFanLabel);
                    if (_gpuTrayIcon.Text != tip) _gpuTrayIcon.Text = tip;
                }
            }

            bool biosAutoActive = _biosAutoControlActive;
            string apuModeName = biosAutoActive ? "BIOS Auto" : (_apuManualOverride ? "Man" : (_apuProfile != null ? _apuProfile.Name : st.Mode));
            string sysModeName = biosAutoActive ? "BIOS Auto" : (_sysManualOverride ? "Man" : (_sysProfile != null ? _sysProfile.Name : st.Mode));

            if (_overlayForm != null)
            {
                _overlayForm.SampleIntervalMs = _refreshIntervalMs;
                if (_showOverlay)
                {
                    _overlayForm.IsReadOnlyMode = IsReadOnlyMonitoringMode;
                    _overlayForm.UpdateMetrics(st, GetCurrentOsdModeSummary(st), _hasDualFans, GetCurrentOsdPowerModeSummary(st));
                }
                else if (_overlayForm.Visible || _overlayForm.IsNativeWindowVisible())
                {
                    _overlayForm.Hide();
                }
            }

            if (!Visible || WindowState == FormWindowState.Minimized)
            {
                return;
            }

            string tUnit = TelemetrySessionStats.TempUnit(_useFahrenheit);
            string winTitle = DashboardSessionPresenter.FormatWindowTitle(st.CpuTemp, st.GpuTemp, _useFahrenheit, gpuLbl);
            if (Text != winTitle) Text = winTitle;

            if (_hwSubLabel != null && !string.IsNullOrEmpty(st.RadeonSoftwareVer))
            {
                string drvTag = st.RadeonAdrenalinInstalled
                    ? ("Radeon Software " + st.RadeonSoftwareVer)
                    : ("Radeon Driver-Only " + st.RadeonSoftwareVer);
                if (_hwSubLabel.Text.IndexOf("Radeon Software", StringComparison.Ordinal) < 0 &&
                    _hwSubLabel.Text.IndexOf("Radeon Driver-Only", StringComparison.Ordinal) < 0)
                    _hwSubLabel.Text = _hwSubLabel.Text + " • " + drvTag;
            }
            if (!_demoMode && !NativeInpOut.IsDriverOpen() &&
                _errorBanner != null && string.IsNullOrEmpty(_uiWriteErrorBannerDetail))
            {
                _errorBanner.Text = Loc.T("Banner_NoKernelDriver", "⚠ No active kernel driver (Windows 11 HVCI may have blocked InpOut64) — click here to install HVCI-safe PawnIO (pawnio.eu) or inspect Kernel Driver Status.");
                _errorBanner.Cursor = Cursors.Hand;
                if (!_errorBanner.Visible) _errorBanner.Visible = true;
            }
            else if (!_demoMode && NativeInpOut.IsDriverOpen() && EcBusMutex.UsesLocalNamespaceFallback &&
                _errorBanner != null && string.IsNullOrEmpty(_uiWriteErrorBannerDetail))
            {
                _errorBanner.Text = Loc.T("Banner_LocalMutexFallback", "⚠ Cross-session Global\\Access_EC mutex unavailable (Local\\ fallback active) — HWiNFO64/CapFrameX bus coordination is degraded. Run as Administrator for full synchronization.");
                _errorBanner.Cursor = Cursors.Default;
                if (!_errorBanner.Visible) _errorBanner.Visible = true;
            }
            else if (!_demoMode && NativeInpOut.IsDriverOpen() && !EcBusMutex.UsesLocalNamespaceFallback &&
                _errorBanner != null && _errorBanner.Visible &&
                _errorBanner.Text != null && (_errorBanner.Text.Contains("pawnio.eu") || _errorBanner.Text.Contains("Local\\ fallback")))
            {
                _errorBanner.Visible = false;
                _errorBanner.Cursor = Cursors.Default;
            }

            int apuMaxTemp = Math.Max(st.CpuTemp, st.GpuTemp);
            _lastHeaderFanRpm = st.Fan1Rpm;
            bool curDesktopTarget = IsDesktopThermalPlatform(st);
            if (curDesktopTarget != _lastDesktopTargetPlatform)
            {
                _lastDesktopTargetPlatform = curDesktopTarget;
                PopulateFanTargetCombo();
            }
            string apuSrc;
            int apuTemp = ResolveFanThermalTarget(1, st, apuMaxTemp, out apuSrc);
            string sysSrc;
            int sysThermalSource = ResolveFanThermalTarget(2, st, apuMaxTemp, out sysSrc);
            if (_curveCanvas != null)
            {
                FanCurveProfile activeExProf = _curveCanvas.EditFanId >= 3 && _controller != null
                    ? _controller.GetExtraFanProfile(_curveCanvas.EditFanId)
                    : _sysProfile;
                int extraTemp = sysThermalSource;
                string extraSrc = sysSrc;
                int extraRpm = 0;
                bool extraHasTach = true;
                string extraLabel = string.Format("Fan {0}", _curveCanvas.EditFanId);
                if (_curveCanvas.EditFanId >= 3)
                {
                    extraTemp = ResolveFanThermalTarget(_curveCanvas.EditFanId, st, apuMaxTemp, out extraSrc);
                    int exIdx = _curveCanvas.EditFanId - 3;
                    if (st.ExtraFans != null && exIdx >= 0 && exIdx < st.ExtraFans.Length)
                    {
                        FanChannelReading exR = st.ExtraFans[exIdx];
                        if (!string.IsNullOrEmpty(exR.Label)) extraLabel = exR.Label;
                        extraRpm = exR.Rpm;
                        extraHasTach = exR.HasTachometer;
                    }
                    else
                    {
                        extraLabel = _sessionStats.GetExtraFanLabel(_curveCanvas.EditFanId);
                    }
                }
                Color extraCol = TelemetryTileControl.ResolveSeriesColor(10 + Math.Max(0, _curveCanvas.EditFanId - 3), CurrentPalette);

                int activeSoftMax = _curveCanvas.EditFanId == 1
                    ? _settings.ApuSoftMaxPct
                    : (_curveCanvas.EditFanId == 2 ? _settings.SysSoftMaxPct : (_controller != null ? _controller.GetExtraSoftMaxPct(_curveCanvas.EditFanId) : 100));
                AcousticAvoidBand[] activeAvoid = _curveCanvas.EditFanId == 1
                    ? (_controller != null ? _controller.ApuAvoidBands : null)
                    : (_curveCanvas.EditFanId == 2
                        ? (_controller != null ? _controller.SysAvoidBands : null)
                        : (_controller != null ? _controller.GetExtraAvoidBands(_curveCanvas.EditFanId) : null));

                bool curveChanged =
                    !ReferenceEquals(_curveCanvas.ApuProfile, _apuProfile) ||
                    !ReferenceEquals(_curveCanvas.SysProfile, _sysProfile) ||
                    !ReferenceEquals(_curveCanvas.ActiveExtraProfile, activeExProf) ||
                    _curveCanvas.CurrentApuTemp != apuTemp ||
                    _curveCanvas.CurrentSysTemp != sysThermalSource ||
                    _curveCanvas.CurrentExtraTemp != extraTemp ||
                    _curveCanvas.CurrentApuSource != apuSrc ||
                    _curveCanvas.CurrentSysSource != sysSrc ||
                    _curveCanvas.CurrentExtraSource != extraSrc ||
                    _curveCanvas.ActiveExtraFanLabel != extraLabel ||
                    _curveCanvas.ActiveExtraHasTach != extraHasTach ||
                    _curveCanvas.CurrentFan1Rpm != st.Fan1Rpm ||
                    _curveCanvas.CurrentFan2Rpm != st.Fan2Rpm ||
                    _curveCanvas.CurrentExtraRpm != extraRpm ||
                    _curveCanvas.ActiveSoftMaxPct != activeSoftMax ||
                    !ReferenceEquals(_curveCanvas.ActiveAvoidBands, activeAvoid) ||
                    _curveCanvas.UseFahrenheit != _useFahrenheit;
                _curveCanvas.ApuProfile = _apuProfile;
                _curveCanvas.SysProfile = _sysProfile;
                _curveCanvas.ActiveExtraProfile = activeExProf;
                _curveCanvas.CurrentApuTemp = apuTemp;
                _curveCanvas.CurrentSysTemp = sysThermalSource;
                _curveCanvas.CurrentExtraTemp = extraTemp;
                _curveCanvas.CurrentApuSource = apuSrc;
                _curveCanvas.CurrentSysSource = sysSrc;
                _curveCanvas.CurrentExtraSource = extraSrc;
                _curveCanvas.ActiveExtraFanLabel = extraLabel;
                _curveCanvas.ActiveExtraHasTach = extraHasTach;
                _curveCanvas.ActiveExtraColor = extraCol;
                _curveCanvas.CurrentFan1Rpm = st.Fan1Rpm;
                _curveCanvas.CurrentFan2Rpm = st.Fan2Rpm;
                _curveCanvas.CurrentExtraRpm = extraRpm;
                _curveCanvas.ActiveSoftMaxPct = activeSoftMax;
                _curveCanvas.ActiveAvoidBands = activeAvoid;
                _curveCanvas.UseFahrenheit = _useFahrenheit;
                if (curveChanged && !_showingLiveTelemetry && !_showingPerfGraph && !_showingOsdConfig)
                    _curveCanvas.Invalidate();
            }
            if (_liveCanvas != null)
            {
                _liveCanvas.SampleIntervalMs = _refreshIntervalMs;
                _liveCanvas.UseFahrenheit = _useFahrenheit;
                _liveCanvas.Status = st;
                if (_liveCanvas.Visible || (_trendPopOutForm != null && !_trendPopOutForm.IsDisposed && _trendPopOutForm.Visible))
                    _liveCanvas.Invalidate();
            }
            if (_perfCanvas != null)
            {
                _perfCanvas.SampleIntervalMs = _refreshIntervalMs;
                _perfCanvas.UpdateStatus(st);
                if (_perfCanvas.Visible || (_perfPopOutForm != null && !_perfPopOutForm.IsDisposed && _perfPopOutForm.Visible))
                {
                    _perfCanvas.Invalidate();
                    if (_showingPerfGraph) UpdateCurveHint();
                }
            }
            UpdatePerCoreClockProbingDemand();
            if (_sensorsTable != null && (_sensorsTable.Visible || (_sensorsPopOutForm != null && !_sensorsPopOutForm.IsDisposed && _sensorsPopOutForm.Visible)))
            {
                string[] fanTargets = new string[6];
                for (int fi = 1; fi <= 6; fi++)
                    fanTargets[fi - 1] = FormatFanThermalTargetCompact(fi, st);
                string sysTitle = _sysInfo != null ? _sysInfo.GetCompactSummary() : "System";
                string cpuTitle = _sysInfo != null && !string.IsNullOrEmpty(_sysInfo.CpuName) ? _sysInfo.CpuName : "CPU";
                string boardTitle = _sysInfo != null && !string.IsNullOrEmpty(_sysInfo.BaseBoard) ? _sysInfo.BaseBoard : "Motherboard";
                bool isDesktopPlatform = IsDesktopThermalPlatform(st) || (!_demoMode && MotherboardSuperIoCatalog.IsDesktopMotherboardVendor(_sysInfo));
                _sensorsTable.SetHardwareContext(sysTitle, cpuTitle, boardTitle, PrimaryFanDisplayName, SecondaryFanDisplayName, _hasDualFans, isDesktopPlatform);
                _sensorsTable.UpdateData(st, _sessionStats, _useFahrenheit, fanTargets);
            }

            ThemePalette pal = CurrentPalette;
            Color tempFg = pal.Text;
            Color dimText = pal.TextDim;
            Color rampColor = pal.Warning;

            Color autoColor = pal.IsStandbyOled ? pal.SecondaryAccent : (pal.IsXmas ? XmasRed : pal.Success);
            Color manColor = pal.IsXmas ? XmasBlack : (pal.IsRadeon ? Color.FromArgb(0xFB, 0x71, 0x85) : pal.Accent);
            Color warnRose = pal.Danger;

            bool readOnlyMonitor = IsReadOnlyMonitoringMode;

            if (readOnlyMonitor)
                SetLabelIfChanged(_modeLabel, "Read-Only Monitoring (Motherboard Auto)");
            else if (biosAutoActive)
                SetLabelIfChanged(_modeLabel, "BIOS Auto (Motherboard Fan Control)");
            else if (!_hasDualFans || apuModeName == sysModeName)
                SetLabelIfChanged(_modeLabel, apuModeName);
            else
                SetLabelIfChanged(_modeLabel, string.Format("{0} / {1}", apuModeName, sysModeName));

            UpdateCurveTabStyles();
            UpdateModeButtonStyles(biosAutoActive ? -1 : st.ModeCode);
            int liveBiosCode = (st.ModeCode >= 0 && st.ModeCode <= 2)
                ? st.ModeCode
                : (_controller != null ? _controller.BiosPowerModeOverride : -1);
            UpdateBiosPowerModeStyles(liveBiosCode);

            if (readOnlyMonitor)
            {
                SetLabelIfChanged(_pct1Label, "Read-Only", dimText);
            }
            else if (_emergencyThermalActive)
            {
                SetLabelIfChanged(_pct1Label, "100% (Throttling)", pal.Warning);
            }
            else if (biosAutoActive)
            {
                SetLabelIfChanged(_pct1Label, "BIOS Auto", autoColor);
            }
            else if (_apuManualOverride)
            {
                SetLabelIfChanged(_pct1Label, string.Format("{0}% (Man)", st.Fan1Pct), manColor);
            }
            else
            {
                int apuEval = _apuProfile != null ? _apuProfile.EvaluateApu(apuTemp) : st.Fan1Pct;
                string apuTag = ShortModeTag(_apuProfile, apuModeName);
                FanThermalSource fan1Sel = _settings.GetFanThermalSource(1);
                string apuSrcTag = (fan1Sel != FanThermalSource.Auto && fan1Sel != FanThermalSource.CpuOnly && !string.IsNullOrEmpty(apuSrc) && apuTemp > 0)
                    ? string.Format(" • {0} {1}{2}", apuSrc, TelemetrySessionStats.ToDisplayTemp(apuTemp, _useFahrenheit), tUnit)
                    : "";
                string pct1Txt = (st.Fan1Manual == 0) ? string.Format("Auto ({0}{1})", apuTag, apuSrcTag) : string.Format("{0}% ({1}{2})", apuEval, apuTag, apuSrcTag);
                SetLabelIfChanged(_pct1Label, pct1Txt, autoColor);
            }

            if (!_hasDualFans)
            {
                SetLabelIfChanged(_pct2Label, "Disabled", dimText);
            }
            else if (readOnlyMonitor)
            {
                SetLabelIfChanged(_pct2Label, "Read-Only", dimText);
            }
            else if (_emergencyThermalActive)
            {
                SetLabelIfChanged(_pct2Label, "100% (Throttling)", pal.Warning);
            }
            else if (biosAutoActive)
            {
                SetLabelIfChanged(_pct2Label, "BIOS Auto", autoColor);
            }
            else if (_sysManualOverride)
            {
                SetLabelIfChanged(_pct2Label, string.Format("{0}% (Man)", st.Fan2Pct), manColor);
            }
            else
            {
                int sysEval = _sysProfile != null ? _sysProfile.EvaluateSys(sysThermalSource) : st.Fan2Pct;
                string srcTag = (!string.IsNullOrEmpty(sysSrc) && sysThermalSource > 0)
                    ? string.Format(" • {0} {1}{2}", sysSrc, TelemetrySessionStats.ToDisplayTemp(sysThermalSource, _useFahrenheit), tUnit)
                    : "";
                string sysTag = ShortModeTag(_sysProfile, sysModeName);
                string pct2Txt = (st.Fan2Manual == 0) ? string.Format("Auto ({0}{1})", sysTag, srcTag) : string.Format("{0}% ({1}{2})", sysEval, sysTag, srcTag);
                SetLabelIfChanged(_pct2Label, pct2Txt, autoColor);
            }

            UpdateTelemetryTiles(st, tUnit, gpuLbl, readOnlyMonitor, biosAutoActive, apuModeName, sysModeName, pal, tempFg, dimText, warnRose);

            if (!_emergencyThermalActive)
            {
                _wasEmergencyThermalActiveForAlert = false;
            }
            else if (!_wasEmergencyThermalActiveForAlert)
            {
                _wasEmergencyThermalActiveForAlert = true;
                NotifySafetyTrayAlertIfMinimized(
                    "tripwire",
                    "MiniFanControl — Thermal Tripwire Active",
                    string.Format("APU reached {0}{1} (>=90°C). Fans forced to 100% until cooled below 75°C.",
                        TelemetrySessionStats.ToDisplayTemp(apuTemp, _useFahrenheit), tUnit),
                    ToolTipIcon.Warning,
                    60);
            }

            StatusBarSummary bar = DashboardSessionPresenter.BuildStatusBarSummary(
                _emergencyThermalActive,
                apuTemp,
                _useFahrenheit,
                ReadOnlyFailsafeLatched,
                _lastHardwareWriteError,
                _consecutiveWriteFailures,
                readOnlyMonitor,
                isRamping,
                isRamping ? (_rampUntil - nowUtc).TotalSeconds : 0.0,
                _pendingActionText,
                biosAutoActive,
                _demoMode,
                DateTime.Now);
            Color barColor = bar.Tone == StatusBarTone.Warning
                ? rampColor
                : (bar.Tone == StatusBarTone.Error
                    ? (_isDarkMode ? ErrorFgDark : ErrorFgLight)
                    : (bar.Tone == StatusBarTone.Success ? autoColor : dimText));
            SetLabelIfChanged(_statusBarLabel, bar.Text, barColor);
        }

        private void RefreshStatus()
        {
            if (_controller != null) _controller.RequestImmediateRefresh();
        }

        internal static string ShortModeTag(FanCurveProfile profile, string fallbackModeName = "Auto")
        {
            return DashboardSessionPresenter.ShortModeTag(profile, fallbackModeName);
        }

        internal static string ShortModeTag(string modeName)
        {
            return DashboardSessionPresenter.ShortModeTag(modeName);
        }
    }
}
