using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Forms;

namespace MiniFanControl
{
    public partial class MainForm
    {
        // =========================================================================
        // Internal unit-test & layout-verification seams (isolated from runtime UI)
        // =========================================================================

        internal bool TestEvaluateAndApplyFanProfiles(int apuTemp) { return _controller != null && _controller.EvaluateAndApplyFanProfiles(apuTemp); }
        internal void TestSetFanManual(int fanId, int pct) { ApplyFan(fanId, pct); }
        internal void TestApplyAutoAll() { ApplyAutoAll(); }
        internal FanCurveProfile ApuProfile
        {
            get { return _controller != null ? _controller.ApuProfile : _builtInProfiles[0]; }
            set { if (_controller != null) _controller.ApuProfile = value; }
        }
        internal List<FanCurveProfile> CustomProfiles { get { return _customProfiles; } }
        internal Label TestCpuTempLabel { get { return _cpuTile != null ? _cpuTile.ValueLabel : null; } }
        internal Panel TestCpuTempBox { get { return _cpuTile; } }
        internal string TestResolveTooltipText(Control c) { return ResolveTooltipText(c); }
        internal Label TestFan1RpmLabel { get { return _fan1Tile != null ? _fan1Tile.ValueLabel : null; } }
        internal Label TestOsdOpacityLabel { get { return _osdConfigPanel != null ? _osdConfigPanel.OpacityLabel : null; } }
        internal Label TestOsdSnapLabel { get { return _osdConfigPanel != null ? _osdConfigPanel.SnapLabel : null; } }
        internal Label TestOsdMetricsHeaderLabel { get { return _osdConfigPanel != null ? _osdConfigPanel.MetricsHeaderLabel : null; } }
        internal Button TestOsdQuickPosBc { get { return _osdConfigPanel != null ? _osdConfigPanel.QuickPosBc : null; } }
        internal Button TestOsdQuickPosBr { get { return _osdConfigPanel != null ? _osdConfigPanel.QuickPosBr : null; } }
        internal CheckBox TestAutostartCb { get { return _autostartCb; } }
        internal CheckBox TestAlwaysOnTopCb { get { return _alwaysOnTopCb; } }
        internal Button TestTabLiveGraphBtn { get { return _tabLiveGraphBtn; } }
        internal Button TestTabPerfGraphBtn { get { return _tabPerfGraphBtn; } }
        internal Button TestTabSensorsBtn { get { return _tabSensorsBtn; } }
        internal Button TestTabApuCurveBtn { get { return _tabApuCurveBtn; } }
        internal Button TestTabSysCurveBtn { get { return _tabSysCurveBtn; } }
        internal Button TestTabOsdConfigBtn { get { return _tabOsdConfigBtn; } }
        internal Button TestWideSensorsBtn { get { return _wideSensorsBtn; } }
        internal LiveSensorsTableControl TestSensorsTable { get { return _sensorsTable; } }
        internal SensorsPopOutForm TestSensorsPopOutForm { get { return _sensorsPopOutForm; } }
        internal PanelPopOutForm TestTrendPopOutForm { get { return _trendPopOutForm; } }
        internal PanelPopOutForm TestPerfPopOutForm { get { return _perfPopOutForm; } }
        internal void TestSetSensorsViewMode(bool show) { SetGraphViewMode(false, false, show, 0); }
        internal void TestToggleSensorsPopOut() { ToggleSensorsPopOut(); }
        internal void TestToggleLiveTrendPopOut() { ToggleLiveTrendPopOut(); }
        internal void TestToggleLivePerfPopOut() { ToggleLivePerfPopOut(); }
        internal void TestApplyStatusToUi(FanStatus st) { ApplyStatusToUi(st); }
        internal Panel TestModeCardPanel { get { return _modeCardPanel; } }
        internal Panel TestWideRightPanel { get { return _wideRightPanel; } }
        internal Panel TestFanCardPanel { get { return _fanCardPanel; } }
        internal Panel TestOsdMetricsScrollPanel { get { return _osdConfigPanel != null ? _osdConfigPanel.MetricsScrollPanel : null; } }
        internal Label TestManualFanHeaderLabel { get { return _manualFanHeaderLabel; } }
        internal bool TestManualFanControlVisible { get { return _manualFanControlVisible; } }
        internal LiveTelemetryCanvas TestLiveCanvas { get { return _liveCanvas; } }
        internal LivePerformanceCanvas TestPerfCanvas { get { return _perfCanvas; } }
        internal Button TestAutoTuneCustomBtn { get { return _autoTuneCustomBtn; } }
        internal Button TestImportCurveBtn { get { return _importCurveBtn; } }
        internal Button TestExportCurveBtn { get { return _exportCurveBtn; } }
        internal Button TestDeleteCustomBtn { get { return _deleteCustomBtn; } }
        internal Button TestViewModeToggleBtn { get { return _viewModeToggleBtn; } }
        internal Button TestBasicCalibrateBtn { get { return _basicCalibrateBtn; } }
        internal Panel TestStatusCardPanel { get { return _statusCardPanel; } }
        internal TelemetryTileControl TestGpuTile { get { return _gpuTile; } }
        internal TelemetryTileControl TestPowerTile { get { return _pwrTile; } }
        internal TelemetryTileControl TestAmbientTile { get { return _ambientTile; } }
        internal TelemetryTileControl TestFpsTile { get { return _fpsTile; } }
        internal TelemetryTileControl TestFan1Tile { get { return _fan1Tile; } }
        internal TelemetryTileControl TestFan2Tile { get { return _fan2Tile; } }
        internal TelemetryTileControl[] TestExtraFanTiles { get { return _extraFanTiles; } }
        internal bool TestShowingPerfGraph { get { return _showingPerfGraph; } }
        internal bool TestWideRightShowPerf { get { return _wideRightShowPerf; } }
        internal void TestActivateTelemetryTile(int metricKind) { OnTelemetryTileActivated(metricKind); }
        internal void TestSetHasDualFans(bool dual)
        {
            _hasDualFans = dual;
            if (_controller != null) _controller.HasDualFans = dual;
            ApplyFanLayoutMode();
            UpdateWideLayout();
        }
        internal void TestUpdateTelemetryWithStatus(FanStatus st)
        {
            _lastStatus = st;
            _sessionStats.Record(st);
            bool curDesktop = IsDesktopThermalPlatform(st);
            if (curDesktop != _lastDesktopTargetPlatform)
            {
                _lastDesktopTargetPlatform = curDesktop;
                PopulateFanTargetCombo();
            }
            ThemePalette pal = CurrentPalette;
            string tUnit = TelemetrySessionStats.TempUnit(_useFahrenheit);
            string sysSrc;
            int sysTemp = ResolveFanThermalTarget(2, st, Math.Max(st.CpuTemp, st.GpuTemp), out sysSrc);
            if (_pct2Label != null)
            {
                string srcTag = (!string.IsNullOrEmpty(sysSrc) && sysTemp > 0)
                    ? string.Format(" • {0} {1}{2}", sysSrc, TelemetrySessionStats.ToDisplayTemp(sysTemp, _useFahrenheit), tUnit)
                    : "";
                _pct2Label.Text = string.Format("{0}% (Bal{1})", st.Fan2Pct > 0 ? st.Fan2Pct : 24, srcTag);
            }
            UpdateTelemetryTiles(
                st,
                tUnit,
                st.GpuShortLabel,
                IsReadOnlyMonitoringMode,
                false,
                "Balanced",
                "Balanced",
                pal,
                pal.Text,
                pal.TextDim,
                pal.Danger);
            if (_sensorsTable != null && (_sensorsTable.Visible || _sensorsTable.IsPoppedOut))
                PushSensorsTableSnapshot();
        }
        internal void TestSetVisibleExtraFanCount(int count)
        {
            _visibleExtraFanCount = Math.Max(0, Math.Min(4, count));
            ApplyFanLayoutMode();
            UpdateWideLayout();
        }
        internal bool TestBasicDashboardMode { get { return _basicDashboardMode; } }
        internal void TestSetBasicDashboardMode(bool basic) { SetBasicDashboardMode(basic, false); }
        internal ComboBox TestFanTargetCombo { get { return _fanTargetCombo; } }
        internal FanThermalSource TestGetFanThermalSource(int fanId) { return _settings.GetFanThermalSource(fanId); }
        internal void TestSetFanThermalSource(int fanId, FanThermalSource src)
        {
            SetFanThermalSourceTarget(fanId, src);
            PopulateFanTargetCombo();
        }
        internal ComboBox TestCustomModeCombo { get { return _customModeCombo; } }
        internal ComboBox TestSamplingCombo { get { return _samplingCombo; } }
        internal int TestRefreshIntervalMs { get { return _refreshIntervalMs; } }
        internal void TestSetRefreshInterval(int ms) { SetRefreshInterval(ms); }
        internal void TestRunGuiCalibration() { RunGuiFanCalibration(); }
        internal void TestRunGuiCalibration(Action onApplied) { RunGuiFanCalibration(onApplied); }
        internal FanCalibrationDialog TestActiveCalibrationDialog { get { return _activeCalibrationDialog; } }
        internal void TestSetCalibrationRunning(bool active) { SetCalibrationRunningState(active); }
        internal void TestFeedCalibrationProgress(FanCalibrationProgress prog) { OnCalibrationProgressUpdate(prog); }
        internal void TestApplyCalibrationResult(FanCalibrationResult res) { ApplyCalibrationResult(res); }
        internal TelemetrySessionStats TestSessionStats { get { return _sessionStats; } }
        internal FanCurveCanvas TestCurveCanvas { get { return _curveCanvas; } }
        internal ModernSlider TestFan1Slider { get { return _fan1Slider; } }
        internal ModernSlider TestFan2Slider { get { return _fan2Slider; } }
        internal Button TestAllAutoBtn { get { return _allAutoBtn; } }
        internal Button TestWideTrendBtn { get { return _wideTrendBtn; } }
        internal Button TestWidePerfBtn { get { return _widePerfBtn; } }
        internal Button[] TestBiosModeButtons { get { return _biosModeButtons; } }
        internal Button[] TestModeButtons { get { return _modeButtons; } }
        internal void TestApplyMode(int code) { ApplyMode(code); }
        internal void TestRunAutoTuneCurve() { RunAutoTuneCurve(); }
        internal void TestRunAutoTuneCurve(bool applyToAllFans) { RunAutoTuneCurve(applyToAllFans); }
        internal FanCurveProfile TestSysProfile { get { return _controller != null ? _controller.SysProfile : _builtInProfiles[0]; } }
        internal FanCurveProfile TestGetExtraFanProfile(int fanId) { return _controller != null ? _controller.GetExtraFanProfile(fanId) : _builtInProfiles[0]; }
        internal void TestActivateCustomProfile(FanCurveProfile profile) { ActivateCustomProfile(profile); }
        internal void TestSelectCurveFanTab(int fanId)
        {
            if (_curveCanvas != null)
            {
                _curveCanvas.EditFanId = fanId;
                if (fanId >= 3 && _controller != null)
                    _curveCanvas.ActiveExtraProfile = _controller.GetExtraFanProfile(fanId);
            }
            SetGraphViewMode(false, false, 0);
            PopulateCustomCombo();
        }
        internal void TestDeleteSelectedCustomMode() { DeleteSelectedCustomMode(); }
        internal void TestSetGraphViewMode(bool showLive, bool showPerf, int hl) { SetGraphViewMode(showLive, showPerf, hl); }
        internal void TestSetOsdConfigViewMode(bool show) { SetOsdConfigViewMode(show); }

        internal bool TestIsSystemSuspended { get { return _isSystemSuspended; } }
        internal bool TestIsDisplayOff { get { return _isDisplayOff; } }
        internal bool TestHwWorkerPaused { get { return _hwWorkerPaused; } }
        internal bool TestCloseToTray { get { return _closeToTray; } set { _closeToTray = value; } }
        internal bool TestSilentSleepStandby { get { return _silentSleepStandby; } set { _silentSleepStandby = value; } }
        internal void TestOnPowerSuspend() { OnPowerSuspend(); }
        internal void TestOnPowerResume() { OnPowerResume(); }
        internal uint TestInvokeSuspendResumeCallback(uint pbtType) { return OnNativeSuspendResumeNotification(IntPtr.Zero, pbtType, IntPtr.Zero); }
        internal int TestPowerEventEpoch { get { return Volatile.Read(ref _powerEventEpoch); } }
        internal void TestInvokePowerResumeForEpoch(int expectedEpoch) { OnPowerResumeIfEpochCurrent(expectedEpoch); }
        internal static Guid ConsoleDisplayStateGuid { get { return GUID_CONSOLE_DISPLAY_STATE; } }

        internal void TestApplyWideLayoutSize(int width, int height)
        {
            _testClientWidthOverride = width;
            _testClientHeightOverride = height;
            UpdateWideLayout();
        }
    }
}
