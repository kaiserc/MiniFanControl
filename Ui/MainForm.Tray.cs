using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MiniFanControl
{
    public partial class MainForm
    {
        private static bool IsMouseOverControl(Control c)
        {
            if (c == null || !c.IsHandleCreated || !c.Visible) return false;
            Point pt = c.PointToClient(Cursor.Position);
            return c.ClientRectangle.Contains(pt);
        }

        private static bool IsBoxHovered(Control box, Control title, Control label)
        {
            return IsMouseOverControl(box) || IsMouseOverControl(title) || IsMouseOverControl(label);
        }

        private void StartRampIndication(string actionDescription, int targetFan)
        {
            _pendingActionText = actionDescription;
            _rampTargetFan = targetFan;
            _rampUntil = DateTime.UtcNow.AddSeconds(4.5);
            if (_controller != null) _controller.SetRampUntil(_rampUntil);
            if (_refreshTimer != null)
            {
                _refreshTimer.Interval = FAST_REFRESH_MS;
            }
            RefreshStatus();
        }

        private int GetLiveActivePowerModeCode()
        {
            if (!IsReadOnlyMonitoringMode && IsUsingWindowsPowerMode())
            {
                int winCode = WindowsPowerMode.GetActiveModeCode();
                if (winCode >= 0 && winCode <= 2)
                {
                    _lastActiveBiosModeCode = winCode;
                    return winCode;
                }
            }
            if (_lastActiveBiosModeCode >= 0 && _lastActiveBiosModeCode <= 2)
                return _lastActiveBiosModeCode;
            if (_controller != null && _controller.BiosPowerModeOverride >= 0 && _controller.BiosPowerModeOverride <= 2)
                return _controller.BiosPowerModeOverride;
            return 0;
        }

        private ContextMenuStrip CreateTrayContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ShowItemToolTips = true;
            menu.Items.Add("Show Window", null, (s, e) => RestoreFromTray());
            ToolStripMenuItem osdShowItem = new ToolStripMenuItem(
                _showOverlay ? "Hide In-Game OSD Overlay" : "Show In-Game OSD Overlay",
                null,
                (s, e) =>
                {
                    if (_showOverlayCb != null) _showOverlayCb.Checked = !_showOverlayCb.Checked;
                    else SetOverlayVisible(!_showOverlay);
                });
            menu.Items.Add(osdShowItem);
            ToolStripMenuItem osdLockItem = new ToolStripMenuItem(
                _lockOverlay ? "Unlock OSD Overlay (Allow Drag)" : "Lock OSD Overlay (Click-Through)",
                null,
                (s, e) =>
                {
                    if (_lockOverlayCb != null) _lockOverlayCb.Checked = !_lockOverlayCb.Checked;
                    else SetOverlayLocked(!_lockOverlay);
                });
            menu.Items.Add(osdLockItem);

            bool readOnlyMonitor = IsReadOnlyMonitoringMode;
            bool usesWinPower = !readOnlyMonitor && IsUsingWindowsPowerMode();
            bool showPowerMenu = !readOnlyMonitor && (_demoMode || _hw == null || !_hw.IsSuperIoControlled || usesWinPower);
            ToolStripMenuItem powerSub = null;
            ToolStripMenuItem pSilent = null;
            ToolStripMenuItem pBal = null;
            ToolStripMenuItem pPerf = null;
            if (showPowerMenu)
            {
                menu.Items.Add(new ToolStripSeparator());
                int activePower = GetLiveActivePowerModeCode();
                string powerRootTitle = usesWinPower ? "Power Mode (Windows)" : "BIOS Power Mode (TDP)";
                powerSub = new ToolStripMenuItem(powerRootTitle);
                powerSub.ToolTipText = GetPowerBarTooltip(usesWinPower);
                powerSub.AutoToolTip = false;

                pSilent = new ToolStripMenuItem(
                    usesWinPower ? "🌙 Silent (Best Power Efficiency)" : "🌙 Silent (~35W TDP)",
                    null, (s, e) => ApplyBiosPowerMode(2));
                pSilent.Checked = (activePower == 2);
                powerSub.DropDownItems.Add(pSilent);

                pBal = new ToolStripMenuItem(
                    usesWinPower ? "⚖ Balanced" : "⚖ Balanced (~48W TDP)",
                    null, (s, e) => ApplyBiosPowerMode(0));
                pBal.Checked = (activePower == 0);
                powerSub.DropDownItems.Add(pBal);

                pPerf = new ToolStripMenuItem(
                    usesWinPower ? "⚡ Performance (Best Performance)" : "⚡ Performance (~60W+ TDP)",
                    null, (s, e) => ApplyBiosPowerMode(1));
                pPerf.Checked = (activePower == 1);
                powerSub.DropDownItems.Add(pPerf);

                menu.Items.Add(powerSub);
            }

            menu.Items.Add(new ToolStripSeparator());
            string curApuMode = (_apuProfile != null) ? _apuProfile.Name : "";
            ToolStripMenuItem mBal = new ToolStripMenuItem("Fan Curve: Balanced", null, (s, e) => ApplyMode(0));
            mBal.Checked = curApuMode.Equals("Balanced", StringComparison.OrdinalIgnoreCase);
            menu.Items.Add(mBal);
            ToolStripMenuItem mPerf = new ToolStripMenuItem("Fan Curve: Performance", null, (s, e) => ApplyMode(1));
            mPerf.Checked = curApuMode.Equals("Performance", StringComparison.OrdinalIgnoreCase);
            menu.Items.Add(mPerf);
            ToolStripMenuItem mSilent = new ToolStripMenuItem("Fan Curve: Silent", null, (s, e) => ApplyMode(2));
            mSilent.Checked = curApuMode.Equals("Silent", StringComparison.OrdinalIgnoreCase);
            menu.Items.Add(mSilent);
            ToolStripMenuItem mAi = new ToolStripMenuItem("Fan Curve: AI Workload", null, (s, e) => ApplyMode(3));
            mAi.Checked = curApuMode.Equals("AI Workload", StringComparison.OrdinalIgnoreCase);
            menu.Items.Add(mAi);
            List<KeyValuePair<ToolStripMenuItem, string>> customItems = new List<KeyValuePair<ToolStripMenuItem, string>>();
            if (_customProfiles.Count > 0)
            {
                menu.Items.Add(new ToolStripSeparator());
                foreach (FanCurveProfile cp in _customProfiles)
                {
                    FanCurveProfile captured = cp;
                    ToolStripMenuItem cItem = new ToolStripMenuItem("Custom: " + captured.Name, null, (s, e) => ActivateCustomProfile(captured));
                    cItem.Checked = curApuMode.Equals(captured.Name, StringComparison.OrdinalIgnoreCase);
                    menu.Items.Add(cItem);
                    customItems.Add(new KeyValuePair<ToolStripMenuItem, string>(cItem, captured.Name));
                }
            }

            Action syncTrayChecks = () =>
            {
                osdShowItem.Text = _showOverlay ? "Hide In-Game OSD Overlay" : "Show In-Game OSD Overlay";
                osdLockItem.Text = _lockOverlay ? "Unlock OSD Overlay (Allow Drag)" : "Lock OSD Overlay (Click-Through)";
                if (pSilent != null && pBal != null && pPerf != null)
                {
                    int livePower = GetLiveActivePowerModeCode();
                    pSilent.Checked = (livePower == 2);
                    pBal.Checked = (livePower == 0);
                    pPerf.Checked = (livePower == 1);
                    UpdateBiosPowerModeStyles(livePower);
                }
                string activeCurve = (_apuProfile != null) ? _apuProfile.Name : "";
                mBal.Checked = activeCurve.Equals("Balanced", StringComparison.OrdinalIgnoreCase);
                mPerf.Checked = activeCurve.Equals("Performance", StringComparison.OrdinalIgnoreCase);
                mSilent.Checked = activeCurve.Equals("Silent", StringComparison.OrdinalIgnoreCase);
                mAi.Checked = activeCurve.Equals("AI Workload", StringComparison.OrdinalIgnoreCase);
                for (int ci = 0; ci < customItems.Count; ci++)
                {
                    customItems[ci].Key.Checked = activeCurve.Equals(customItems[ci].Value, StringComparison.OrdinalIgnoreCase);
                }
            };
            menu.Opening += (s, e) => syncTrayChecks();
            if (powerSub != null) powerSub.DropDownOpening += (s, e) => syncTrayChecks();
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem linksItem = new ToolStripMenuItem("Tools && Drivers");
            linksItem.DropDownItems.Add("✨ Setup Assistant & Auto-Tune Guide...", null, (s, e) => ShowSetupAssistantDialog(true));
            linksItem.DropDownItems.Add("Calibrate Fans (Run When Idle)...", null, (s, e) => RunGuiFanCalibration());
            linksItem.DropDownItems.Add("Export Hardware && EC Probe Report...", null, (s, e) => ExportHardwareProbeReport());
            linksItem.DropDownItems.Add("Detected Hardware && Multi-Model Info...", null, (s, e) => ShowHardwareCompatibilityDialog());
            linksItem.DropDownItems.Add(new ToolStripSeparator());
            linksItem.DropDownItems.Add("GMKtec Official Drivers && Manuals...", null, (s, e) => OpenUrlSafe(URL_GMKTEC_DRIVERS));
            linksItem.DropDownItems.Add("AMD Software: Adrenalin && Chipset Drivers...", null, (s, e) => OpenUrlSafe(URL_AMD_DRIVERS));
            linksItem.DropDownItems.Add(new ToolStripSeparator());
            linksItem.DropDownItems.Add("About MiniFanControl v" + APP_VERSION + "...", null, (s, e) => ShowAboutDialog());
            linksItem.DropDownItems.Add("☕ Support MiniFanControl (Ko-fi)...", null, (s, e) => OpenUrlSafe(URL_KOFI_DONATE));
            menu.Items.Add(linksItem);
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem resetAutoItem = new ToolStripMenuItem("Reset to Auto", null, (s, e) => ApplyAutoAll());
            resetAutoItem.Enabled = !_calibrationRunning;
            menu.Items.Add(resetAutoItem);
            menu.Items.Add("Exit (Restore BIOS Auto)", null, (s, e) =>
            {
                _forceFullExit = true;
                if (_cpuTrayIcon != null) _cpuTrayIcon.Visible = false;
                if (_gpuTrayIcon != null) _gpuTrayIcon.Visible = false;
                Close();
            });
            Win11VisualStyle.ApplyThemeToMenu(menu, CurrentPalette);
            return menu;
        }

        private void RebuildTrayContextMenus()
        {
            if (_cpuTrayIcon != null)
            {
                ContextMenuStrip oldCpu = _cpuTrayIcon.ContextMenuStrip;
                _cpuTrayIcon.ContextMenuStrip = CreateTrayContextMenu();
                SafeDisposeContextMenuDeferred(oldCpu);
            }
            if (_gpuTrayIcon != null)
            {
                ContextMenuStrip oldGpu = _gpuTrayIcon.ContextMenuStrip;
                _gpuTrayIcon.ContextMenuStrip = CreateTrayContextMenu();
                SafeDisposeContextMenuDeferred(oldGpu);
            }
        }

        private void InitTrayIcons()
        {
            Icon baseCpu = (Icon != null) ? (Icon)Icon.Clone() : SystemIcons.Application;
            Icon baseGpu = (Icon != null) ? (Icon)Icon.Clone() : SystemIcons.Application;
            _cpuTrayIcon = new NotifyIcon
            {
                Text = "CPU Temperature - MiniFanControl",
                Icon = baseCpu,
                ContextMenuStrip = CreateTrayContextMenu(),
                Visible = _showCpuTray
            };
            _cpuTrayIcon.DoubleClick += (s, e) => RestoreFromTray();

            _gpuTrayIcon = new NotifyIcon
            {
                Text = "iGPU Temperature - MiniFanControl",
                Icon = baseGpu,
                ContextMenuStrip = CreateTrayContextMenu(),
                Visible = _showGpuTray
            };
            _gpuTrayIcon.DoubleClick += (s, e) => RestoreFromTray();
        }

        private void UpdateTrayIcons(int cpuTemp, int gpuTemp)
        {
            TrayIconRenderer.UpdateIconSlot(_cpuTrayIcon, Icon, cpuTemp, _isTaskbarDark, false, ref _lastCpuIconKey, ref _cpuIconHandle);
            TrayIconRenderer.UpdateIconSlot(_gpuTrayIcon, Icon, gpuTemp, _isTaskbarDark, true, ref _lastGpuIconKey, ref _gpuIconHandle);

            if (_cpuTrayIcon != null && _cpuTrayIcon.Visible != _showCpuTray)
                _cpuTrayIcon.Visible = _showCpuTray;
            if (_gpuTrayIcon != null && _gpuTrayIcon.Visible != _showGpuTray)
                _gpuTrayIcon.Visible = _showGpuTray;
        }
    }
}
