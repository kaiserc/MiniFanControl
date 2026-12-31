using System.Drawing;
using System.Windows.Forms;

namespace MiniFanControl
{
    public sealed partial class MainForm
    {
        private static bool IsPopOutFormActive(Form popOut)
        {
            return popOut != null
                && !popOut.IsDisposed
                && popOut.Visible
                && popOut.WindowState != FormWindowState.Minimized;
        }

        private void UpdateMonitorPanelsFromStatus(FanStatus st, bool mainFormVisible)
        {
            bool trendPopActive = _liveCanvas != null && _liveCanvas.IsPoppedOut
                && (_isUnitTest
                    ? (_trendPopOutForm != null && !_trendPopOutForm.IsDisposed && _trendPopOutForm.WindowState != FormWindowState.Minimized)
                    : IsPopOutFormActive(_trendPopOutForm));
            bool perfPopActive = _perfCanvas != null && _perfCanvas.IsPoppedOut
                && (_isUnitTest
                    ? (_perfPopOutForm != null && !_perfPopOutForm.IsDisposed && _perfPopOutForm.WindowState != FormWindowState.Minimized)
                    : IsPopOutFormActive(_perfPopOutForm));
            bool sensorsPopActive = _sensorsTable != null && _sensorsTable.IsPoppedOut
                && (_isUnitTest
                    ? (_sensorsPopOutForm != null && !_sensorsPopOutForm.IsDisposed && _sensorsPopOutForm.WindowState != FormWindowState.Minimized)
                    : IsPopOutFormActive(_sensorsPopOutForm));

            if (_liveCanvas != null && (mainFormVisible || trendPopActive))
            {
                _liveCanvas.SampleIntervalMs = _refreshIntervalMs;
                _liveCanvas.UseFahrenheit = _useFahrenheit;
                _liveCanvas.Status = st;
                if ((mainFormVisible && _liveCanvas.Visible) || trendPopActive)
                    _liveCanvas.Invalidate();
            }
            if (_perfCanvas != null && (mainFormVisible || perfPopActive))
            {
                _perfCanvas.SampleIntervalMs = _refreshIntervalMs;
                _perfCanvas.UpdateStatus(st);
                if ((mainFormVisible && _perfCanvas.Visible) || perfPopActive)
                {
                    _perfCanvas.Invalidate();
                    if (mainFormVisible && _showingPerfGraph) UpdateCurveHint();
                }
            }
            UpdatePerCoreClockProbingDemand();
            if (_sensorsTable != null && ((mainFormVisible && _sensorsTable.Visible) || sensorsPopActive))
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
            bool isDesktopPlatform = IsDesktopThermalPlatform(_lastStatus) || (!_demoMode && MotherboardSuperIoCatalog.IsDesktopMotherboardVendor(_sysInfo));
            _sensorsTable.SetHardwareContext(sysTitle, cpuTitle, boardTitle, PrimaryFanDisplayName, SecondaryFanDisplayName, _hasDualFans, isDesktopPlatform);
            _sensorsTable.UpdateData(_lastStatus, _sessionStats, _useFahrenheit, fanTargets);
            _sensorsTable.ForceRefreshNow();
        }

        private int PickFallbackWideRightMode()
        {
            return MainDashboardStatePresenter.ResolveWideRightFallbackMode(
                _liveCanvas != null && !_liveCanvas.IsPoppedOut,
                _perfCanvas != null && !_perfCanvas.IsPoppedOut,
                _sensorsTable != null && !_sensorsTable.IsPoppedOut);
        }

        private void ToggleSensorsPopOut()
        {
            if (_sensorsTable == null) return;
            MarkSensorsTabDiscovered();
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
    }
}
