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
        internal Button TestTabApuCurveBtn { get { return _tabApuCurveBtn; } }
        internal Button TestTabSysCurveBtn { get { return _tabSysCurveBtn; } }
        internal Button TestTabOsdConfigBtn { get { return _tabOsdConfigBtn; } }
        internal Panel TestModeCardPanel { get { return _modeCardPanel; } }
        internal Panel TestWideRightPanel { get { return _wideRightPanel; } }
        internal Panel TestFanCardPanel { get { return _fanCardPanel; } }
        internal Panel TestOsdMetricsScrollPanel { get { return _osdConfigPanel != null ? _osdConfigPanel.MetricsScrollPanel : null; } }
        internal Label TestManualFanHeaderLabel { get { return _manualFanHeaderLabel; } }
        internal bool TestManualFanControlVisible { get { return _manualFanControlVisible; } }
        internal LiveTelemetryCanvas TestLiveCanvas { get { return _liveCanvas; } }
        internal LivePerformanceCanvas TestPerfCanvas { get { return _perfCanvas; } }
        internal Button TestAutoTuneCustomBtn { get { return _autoTuneCustomBtn; } }
        internal Button TestDeleteCustomBtn { get { return _deleteCustomBtn; } }
        internal ComboBox TestCustomModeCombo { get { return _customModeCombo; } }
        internal ComboBox TestSamplingCombo { get { return _samplingCombo; } }
        internal int TestRefreshIntervalMs { get { return _refreshIntervalMs; } }
        internal void TestSetRefreshInterval(int ms) { SetRefreshInterval(ms); }
        internal void TestRunGuiCalibration() { RunGuiFanCalibration(); }
        internal void TestRunAutoTuneCurve() { RunAutoTuneCurve(); }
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
