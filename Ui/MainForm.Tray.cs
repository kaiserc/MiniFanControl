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
            menu.Items.Add(Loc.T("Tray_ShowWindow", "Show Window"), null, (s, e) => RestoreFromTray());
            ToolStripMenuItem osdShowItem = new ToolStripMenuItem(
                _showOverlay ? Loc.T("Menu_OsdHide", "Hide In-Game OSD Overlay") : Loc.T("Menu_OsdShow", "Show In-Game OSD Overlay"),
                null,
                (s, e) =>
                {
                    if (_showOverlayCb != null) _showOverlayCb.Checked = !_showOverlayCb.Checked;
                    else SetOverlayVisible(!_showOverlay);
                });
            menu.Items.Add(osdShowItem);
            ToolStripMenuItem osdLockItem = new ToolStripMenuItem(
                _lockOverlay ? Loc.T("Menu_OsdUnlock", "Unlock OSD Overlay (Allow Mouse Drag)") : Loc.T("Menu_OsdLock", "Lock OSD Overlay (Click-Through Mode)"),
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
                string powerRootTitle = usesWinPower
                    ? Loc.T("Tray_PowerWin", "Power Mode (Windows)")
                    : Loc.T("Tray_PowerBios", "BIOS Power Mode (TDP)");
                powerSub = new ToolStripMenuItem(powerRootTitle);
                powerSub.ToolTipText = GetPowerBarTooltip(usesWinPower);
                powerSub.AutoToolTip = false;

                pSilent = new ToolStripMenuItem(
                    usesWinPower
                        ? Loc.T("Tray_PowerSilentWin", "🌙 Silent (Best Power Efficiency)")
                        : Loc.T("Tray_PowerSilentBios", "🌙 Silent (~35W TDP)"),
                    null, (s, e) => ApplyBiosPowerMode(2));
                pSilent.Checked = (activePower == 2);
                powerSub.DropDownItems.Add(pSilent);

                pBal = new ToolStripMenuItem(
                    usesWinPower
                        ? Loc.T("Btn_Balanced", "⚖ Balanced")
                        : Loc.T("Tray_PowerBalBios", "⚖ Balanced (~48W TDP)"),
                    null, (s, e) => ApplyBiosPowerMode(0));
                pBal.Checked = (activePower == 0);
                powerSub.DropDownItems.Add(pBal);

                pPerf = new ToolStripMenuItem(
                    usesWinPower
                        ? Loc.T("Tray_PowerPerfWin", "⚡ Performance (Best Performance)")
                        : Loc.T("Tray_PowerPerfBios", "⚡ Performance (~60W+ TDP)"),
                    null, (s, e) => ApplyBiosPowerMode(1));
                pPerf.Checked = (activePower == 1);
                powerSub.DropDownItems.Add(pPerf);

                menu.Items.Add(powerSub);
            }

            menu.Items.Add(new ToolStripSeparator());
            string curApuMode = (_apuProfile != null) ? _apuProfile.Name : "";
            string curveFmt = Loc.T("Tray_CurveFormat", "Fan Curve: {0}");
            ToolStripMenuItem mBal = new ToolStripMenuItem(string.Format(curveFmt, Loc.T("Mode_Balanced", "Balanced")), null, (s, e) => ApplyMode(0));
            mBal.Checked = curApuMode.Equals("Balanced", StringComparison.OrdinalIgnoreCase);
            menu.Items.Add(mBal);
            ToolStripMenuItem mPerf = new ToolStripMenuItem(string.Format(curveFmt, Loc.T("Mode_Performance", "Performance")), null, (s, e) => ApplyMode(1));
            mPerf.Checked = curApuMode.Equals("Performance", StringComparison.OrdinalIgnoreCase);
            menu.Items.Add(mPerf);
            ToolStripMenuItem mSilent = new ToolStripMenuItem(string.Format(curveFmt, Loc.T("Mode_Silent", "Silent")), null, (s, e) => ApplyMode(2));
            mSilent.Checked = curApuMode.Equals("Silent", StringComparison.OrdinalIgnoreCase);
            menu.Items.Add(mSilent);
            ToolStripMenuItem mAi = new ToolStripMenuItem(string.Format(curveFmt, Loc.T("Mode_AiWorkload", "AI Workload")), null, (s, e) => ApplyMode(3));
            mAi.Checked = curApuMode.Equals("AI Workload", StringComparison.OrdinalIgnoreCase);
            menu.Items.Add(mAi);
            List<KeyValuePair<ToolStripMenuItem, string>> customItems = new List<KeyValuePair<ToolStripMenuItem, string>>();
            if (_customProfiles.Count > 0)
            {
                menu.Items.Add(new ToolStripSeparator());
                string customFmt = Loc.T("Tray_CustomFormat", "Custom: {0}");
                foreach (FanCurveProfile cp in _customProfiles)
                {
                    FanCurveProfile captured = cp;
                    ToolStripMenuItem cItem = new ToolStripMenuItem(string.Format(customFmt, captured.Name), null, (s, e) => ActivateCustomProfile(captured));
                    cItem.Checked = curApuMode.Equals(captured.Name, StringComparison.OrdinalIgnoreCase);
                    menu.Items.Add(cItem);
                    customItems.Add(new KeyValuePair<ToolStripMenuItem, string>(cItem, captured.Name));
                }
            }

            Action syncTrayChecks = () =>
            {
                osdShowItem.Text = _showOverlay ? Loc.T("Menu_OsdHide", "Hide In-Game OSD Overlay") : Loc.T("Menu_OsdShow", "Show In-Game OSD Overlay");
                osdLockItem.Text = _lockOverlay ? Loc.T("Menu_OsdUnlock", "Unlock OSD Overlay (Allow Mouse Drag)") : Loc.T("Menu_OsdLock", "Lock OSD Overlay (Click-Through Mode)");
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
            ToolStripMenuItem linksItem = new ToolStripMenuItem(Loc.T("Tray_ToolsMenu", "Tools && Drivers"));
            linksItem.DropDownItems.Add(Loc.T("Menu_SetupAssistant", "✨ First-Time Setup Assistant && Auto-Tune Guide..."), null, (s, e) => ShowSetupAssistantDialog(true));
            linksItem.DropDownItems.Add(Loc.T("Tray_CalibrateIdle", "Calibrate Fans (Run When Idle)..."), null, (s, e) => RunGuiFanCalibration());
            linksItem.DropDownItems.Add(Loc.T("Menu_ExportProbe", "Export Hardware && EC Probe Report (for HX 370 / New PCs)..."), null, (s, e) => ExportHardwareProbeReport());
            linksItem.DropDownItems.Add(Loc.T("Menu_DetectedHardware", "Detected Hardware && Multi-Model Info..."), null, (s, e) => ShowHardwareCompatibilityDialog());
            linksItem.DropDownItems.Add(new ToolStripSeparator());
            linksItem.DropDownItems.Add(Loc.T("Menu_GmktecDrivers", "GMKtec Official Drivers && Manuals (K12 / Mini PCs)..."), null, (s, e) => OpenUrlSafe(URL_GMKTEC_DRIVERS));
            linksItem.DropDownItems.Add(Loc.T("Menu_AmdDrivers", "AMD Software: Adrenalin && Chipset Drivers..."), null, (s, e) => OpenUrlSafe(URL_AMD_DRIVERS));
            linksItem.DropDownItems.Add(new ToolStripSeparator());
            linksItem.DropDownItems.Add(string.Format(Loc.T("Menu_About", "About MiniFanControl v{0}..."), APP_VERSION), null, (s, e) => ShowAboutDialog());
            linksItem.DropDownItems.Add(Loc.T("Menu_SupportKofi", "☕ Support MiniFanControl (Ko-fi)..."), null, (s, e) => OpenUrlSafe(URL_KOFI_DONATE));
            menu.Items.Add(linksItem);
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem resetAutoItem = new ToolStripMenuItem(Loc.T("Tray_ResetAuto", "Reset to Auto"), null, (s, e) => ApplyAutoAll());
            resetAutoItem.Enabled = !_calibrationRunning;
            menu.Items.Add(resetAutoItem);
            menu.Items.Add(Loc.T("Tray_ExitRestore", "Exit (Restore BIOS Auto)"), null, (s, e) =>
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
                Text = Loc.T("Tray_DefaultCpuTip", "CPU Temperature - MiniFanControl"),
                Icon = baseCpu,
                ContextMenuStrip = CreateTrayContextMenu(),
                Visible = _showCpuTray
            };
            _cpuTrayIcon.DoubleClick += (s, e) => RestoreFromTray();

            _gpuTrayIcon = new NotifyIcon
            {
                Text = Loc.T("Tray_DefaultGpuTip", "iGPU Temperature - MiniFanControl"),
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
