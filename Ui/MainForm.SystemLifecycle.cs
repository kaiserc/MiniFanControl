using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace MiniFanControl
{
    public partial class MainForm
    {
        private void CheckWatchdogHealth()
        {
            if (_resourcesCleanedUp) return;
            int exitedPid;
            int exitCode;
            if (!_watchdogHost.CheckUnexpectedExit(out exitedPid, out exitCode))
                return;

            WatchdogSupervisor.LogWatchdogEvent(string.Format("ALERT: Safety watchdog supervisor process PID {0} exited unexpectedly (code {1}). Attempting automatic restart...",
                exitedPid, exitCode));
            if (IsHandleCreated && !IsDisposed)
            {
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (_resourcesCleanedUp || IsDisposed) return;
                        if (_errorBanner != null)
                        {
                            _errorBanner.Text = Loc.F("Banner_WatchdogStopped", "⚠️ Safety Watchdog process stopped (ExitCode: {0}). Restarting supervisor...", exitCode);
                            _errorBanner.Visible = true;
                        }
                        StartWatchdogSupervisor();
                    }));
                }
                catch { }
            }
        }

        private void OnProcessOrCrashExit(object sender, EventArgs e)
        {
            bool restored = RestoreHardwareSafeAutoIfNeeded();
            if (restored)
            {
                StopWatchdogSupervisorGracefully();
            }
            try { _sessionLogger.Dispose(); } catch { }
            try { _mqttPublisher.Dispose(); } catch { }
            try { EtwLatencyMonitor.Shutdown(); } catch { }
            try { CpuCoreSensor.Shutdown(); } catch { }
        }

        private volatile bool _isSystemSuspended = false;
        private volatile bool _isDisplayOff = false;

        internal void TestHandleModernStandbySettingChange(Guid settingGuid, byte data)
        {
            if (settingGuid == GUID_CONSOLE_DISPLAY_STATE || settingGuid == GUID_MONITOR_POWER_ON)
            {
                // Display state notification (0 = Off, 1 = On, 2 = Dimmed).
                // Note: Monitor screen timeout is NOT system sleep! Keep worker and fan curves running.
                if (data == 0)
                {
                    _isDisplayOff = true;
                    if (_overlayForm != null && _overlayForm.Visible) _overlayForm.Visible = false;
                }
                else if (data == 1)
                {
                    _isDisplayOff = false;
                    if (_overlayForm != null && _showOverlay) _overlayForm.Visible = true;
                }
            }
            else if (settingGuid == GUID_LOW_POWER_EPOCH)
            {
                // GUID_LOW_POWER_EPOCH: 1 = Entering Low Power Epoch (Connected Standby / Sleep)
                //                        0 = Exiting Low Power Epoch (Resume / Wake)
                if (data == 1) OnPowerSuspend();
                else if (data == 0) OnPowerResume();
            }
        }

        private void OnPowerResumeIfEpochCurrent(int expectedEpoch)
        {
            if (Volatile.Read(ref _powerEventEpoch) != expectedEpoch)
            {
                WatchdogSupervisor.LogWatchdogEvent("Skipping stale queued OnPowerResume (superseded by newer suspend/resume event).");
                return;
            }
            OnPowerResume();
        }

        private uint OnNativeSuspendResumeNotification(IntPtr context, uint type, IntPtr setting)
        {
            try
            {
                if (type == PBT_APMSUSPEND)
                {
                    // Advance epoch immediately so any already-queued BeginInvoke(OnPowerResume)
                    // from a brief dark wake cannot run AFTER PBT_APMSUSPEND and un-suspend the app.
                    Interlocked.Increment(ref _powerEventEpoch);
                    WatchdogSupervisor.LogWatchdogEvent("PowerRegisterSuspendResumeNotification: PBT_APMSUSPEND (Modern Standby S0ix / Sleep entry).");
                    // Execute synchronously BEFORE returning so watchdog shutdown and SilentSleepStandby
                    // complete before Windows freezes threads for S0ix DRIPS.
                    OnPowerSuspend();
                }
                else if (type == PBT_APMRESUMEAUTOMATIC || type == PBT_APMRESUMESUSPEND)
                {
                    int resumeEpoch = Interlocked.Increment(ref _powerEventEpoch);
                    WatchdogSupervisor.LogWatchdogEvent(string.Format("PowerRegisterSuspendResumeNotification: Resume (0x{0:X4}).", type));
                    if (IsHandleCreated && !IsDisposed && InvokeRequired)
                    {
                        try { BeginInvoke((Action)(() => OnPowerResumeIfEpochCurrent(resumeEpoch))); }
                        catch { OnPowerResumeIfEpochCurrent(resumeEpoch); }
                    }
                    else
                    {
                        OnPowerResumeIfEpochCurrent(resumeEpoch);
                    }
                }
            }
            catch (Exception ex)
            {
                WatchdogSupervisor.LogWatchdogEvent("Native suspend/resume callback error: " + ex.Message);
            }
            return 0u;
        }

        private void OnPowerSuspend()
        {
            lock (_powerStateLock)
            {
                if (_isSystemSuspended) return;
                _isSystemSuspended = true;

                WatchdogSupervisor.LogWatchdogEvent("Power state: System suspending / entering sleep. Pausing hardware worker and putting fans into safe standby auto.");

                FanCalibrationDialog activeCalDlg = _activeCalibrationDialog;
                if (activeCalDlg != null && !activeCalDlg.IsDisposed && activeCalDlg.IsCalibrationRunning)
                {
                    activeCalDlg.RequestStopAndWait(1000);
                }
                if (_controller != null) _controller.PauseForSuspend();
                if (_refreshTimer != null)
                {
                    if (IsHandleCreated && !IsDisposed && InvokeRequired)
                    {
                        try { BeginInvoke((Action)(() => { if (_refreshTimer != null) _refreshTimer.Stop(); })); } catch { }
                    }
                    else
                    {
                        _refreshTimer.Stop();
                    }
                }

                StopWatchdogSupervisorGracefully();
                StopSingleInstanceWakeListener();

                if (!_demoMode && _hw != null)
                {
                    try
                    {
                        bool isSuperIo = (_hw.SuperIoBaseAddr != 0 || _hw.AccessMethod == HardwareBackend.EcAccessMethod.SuperIo2E || _hw.AccessMethod == HardwareBackend.EcAccessMethod.SuperIo4E);
                        if (_silentSleepStandby)
                        {
                            _hw.SetFan(1, 0);
                            if (_hasDualFans) _hw.SetFan(2, 0);
                        }
                        else
                        {
                            if (isSuperIo)
                            {
                                _hw.SetAuto();
                            }
                            else
                            {
                                _hw.SetFan(1, 0);
                                if (_hasDualFans)
                                {
                                    _hw.SetFan(2, 0);
                                }
                                _hw.SetAuto();
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        WatchdogSupervisor.LogWatchdogEvent("Error putting fans to safe auto on suspend: " + ex.Message);
                    }
                }
            }
        }

        private void OnPowerResume()
        {
            lock (_powerStateLock)
            {
                if (!_isSystemSuspended) return;
                _isSystemSuspended = false;

                WatchdogSupervisor.LogWatchdogEvent("Power state: System resumed from sleep / standby. Reinitializing hardware state and resuming worker.");

                _safeExitRestored = false;

                if (_controller != null) _controller.ResumeFromSuspend(true);
                else if (_hw != null) _hw.ReinitializeHardwareAfterResume();

                if (!_isUnitTest)
                {
                    StartWatchdogSupervisor();
                    StartSingleInstanceWakeListener();
                }

                if (_refreshTimer != null)
                {
                    if (IsHandleCreated && !IsDisposed && InvokeRequired)
                    {
                        try { BeginInvoke((Action)(() => { if (_refreshTimer != null && !_isSystemSuspended) _refreshTimer.Start(); })); } catch { }
                    }
                    else
                    {
                        _refreshTimer.Start();
                    }
                }
            }
        }

        private bool RestoreHardwareSafeAutoIfNeeded()
        {
            if (_safeExitRestored) return true;
            _safeExitRestored = true;
            StopSingleInstanceWakeListener();
            bool restored = true;
            if (_controller != null)
            {
                _controller.BeginShutdownWriteInhibit();
                _controller.Stop(1000);
                restored = _controller.RestoreSafeAutoOnExit(_restoreAutoOnExit);
            }
            return restored;
        }

        private void StartWatchdogSupervisor()
        {
            _watchdogHost.Start(_demoMode);
        }

        private void PulseWatchdogHeartbeat()
        {
            _watchdogHost.PulseHeartbeat();
        }

        private void StopWatchdogSupervisorGracefully()
        {
            _watchdogHost.StopGracefully();
        }

        private EventWaitHandle _showAppEvent = null;
        private Thread _showAppThread = null;
        private volatile bool _wakeListenerRunning = false;

        private void StartSingleInstanceWakeListener()
        {
            if (_showAppThread != null && _showAppThread.IsAlive) return;
            try
            {
                bool createdNew;
                _showAppEvent = WatchdogSupervisor.CreateOrOpenEvent("MiniFanControl_ShowMainWindow", EventResetMode.AutoReset, out createdNew, WatchdogIpcRole.Signaler);
                if (_showAppEvent != null)
                {
                    _wakeListenerRunning = true;
                    _showAppThread = new Thread(() =>
                    {
                        while (_wakeListenerRunning)
                        {
                            try
                            {
                                if (_showAppEvent.WaitOne(1000))
                                {
                                    if (IsHandleCreated && !IsDisposed)
                                    {
                                        BeginInvoke((Action)(() =>
                                        {
                                            RestoreFromTray();
                                            Show();
                                            WindowState = FormWindowState.Normal;
                                            BringToFront();
                                            Activate();
                                        }));
                                    }
                                }
                            }
                            catch { break; }
                        }
                    })
                    {
                        IsBackground = true,
                        Name = "MiniFanControl.ShowAppListener"
                    };
                    _showAppThread.Start();
                }
            }
            catch { }
        }

        private void StopSingleInstanceWakeListener()
        {
            _wakeListenerRunning = false;
            try
            {
                if (_showAppEvent != null)
                {
                    _showAppEvent.Close();
                    _showAppEvent = null;
                }
            }
            catch { }
        }

        private void UpdateGlobalHotkeysRegistration()
        {
            if (!IsHandleCreated) return;
            UnregisterGlobalHotkeys();
            if (!_enableGlobalHotkeys) return;

            try
            {
                uint mods = MOD_CONTROL | MOD_ALT | MOD_NOREPEAT;
                bool ok1 = RegisterHotKey(Handle, HOTKEY_TOGGLE_OSD, mods, VK_F9);
                bool ok2 = RegisterHotKey(Handle, HOTKEY_CYCLE_MODE, mods, VK_F10);
                bool ok3 = RegisterHotKey(Handle, HOTKEY_LOCK_OSD,   mods, VK_F11);
                bool ok4 = RegisterHotKey(Handle, HOTKEY_RESET_AUTO, mods, VK_F12);
                _hotkeysRegistered = (ok1 || ok2 || ok3 || ok4);
            }
            catch
            {
                _hotkeysRegistered = false;
            }
        }

        private void UnregisterGlobalHotkeys()
        {
            if (!IsHandleCreated) return;
            try
            {
                UnregisterHotKey(Handle, HOTKEY_TOGGLE_OSD);
                UnregisterHotKey(Handle, HOTKEY_CYCLE_MODE);
                UnregisterHotKey(Handle, HOTKEY_LOCK_OSD);
                UnregisterHotKey(Handle, HOTKEY_RESET_AUTO);
            }
            catch { }
            _hotkeysRegistered = false;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyWin11WindowFrame();
            UpdateGlobalHotkeysRegistration();
            RegisterModernStandbyNotifications();
        }

        private void OnAntiCheatPause(string antiCheatName)
        {
            if (_controller != null) _controller.PauseForSuspend();
            StopWatchdogSupervisorGracefully();
            AntiCheatMonitor.ExecuteSafePauseHandoff(
                delegate { return _hw != null && _hw.SetAuto(true); },
                delegate { NativeInpOut.Shutdown(); },
                delegate(string svc) { return DriverServiceManager.StopDriverService(svc); },
                NativeInpOut.ActiveDriver);

            if (_overlayForm != null && _overlayForm.Visible)
            {
                _overlayForm.Visible = false;
                _osdHiddenForAntiCheat = true;
            }
            if (_errorBanner != null)
            {
                _errorBanner.Text = Loc.F("Banner_AntiCheatPause", "🛡️ Anti-Cheat Safe Pause ({0}) — BIOS Auto restored & legacy kernel driver unloaded until game exits.", antiCheatName);
                _errorBanner.Visible = true;
            }
            if (_statusBarLabel != null)
            {
                _statusBarLabel.Text = Loc.F("Status_PausedForAntiCheat", "🛡️ Paused for {0} (BIOS Auto active)", antiCheatName);
            }
        }

        private void OnAntiCheatResume()
        {
            if (_errorBanner != null && _errorBanner.Text != null && _errorBanner.Text.Contains("Anti-Cheat Safe Pause"))
            {
                _errorBanner.Visible = false;
            }
            if (_controller != null) _controller.ResumeFromSuspend(true);
            StartWatchdogSupervisor();
            if (_osdHiddenForAntiCheat && _overlayForm != null && _showOverlay)
            {
                _overlayForm.Visible = true;
            }
            _osdHiddenForAntiCheat = false;
            if (_statusBarLabel != null)
            {
                _statusBarLabel.Text = Loc.T("Status_AntiCheatResumed", "✓ Anti-cheat exited — hardware fan control resumed");
            }
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            UnregisterModernStandbyNotifications();
            UnregisterGlobalHotkeys();
            base.OnHandleDestroyed(e);
        }

        private void RegisterModernStandbyNotifications()
        {
            if (_isUnitTest || !IsHandleCreated || Handle == IntPtr.Zero) return;
            UnregisterModernStandbyNotifications();
            try
            {
                Guid gDisplay = GUID_CONSOLE_DISPLAY_STATE;
                _hDisplayStateNotify = RegisterPowerSettingNotification(Handle, ref gDisplay, 0);
                Guid gMonitor = GUID_MONITOR_POWER_ON;
                _hMonitorPowerNotify = RegisterPowerSettingNotification(Handle, ref gMonitor, 0);
                Guid gEpoch = GUID_LOW_POWER_EPOCH;
                _hLowPowerEpochNotify = RegisterPowerSettingNotification(Handle, ref gEpoch, 0);

                // Register powrprof.dll Modern Standby (S0ix) suspend/resume callback so Windows 11
                // delivers PBT_APMSUSPEND / PBT_APMRESUMEAUTOMATIC even when legacy S3 WM_POWERBROADCAST does not fire.
                _suspendResumeCallback = new DeviceNotifyCallbackRoutine(OnNativeSuspendResumeNotification);
                DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS sub = new DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS
                {
                    Callback = Marshal.GetFunctionPointerForDelegate(_suspendResumeCallback),
                    Context = IntPtr.Zero
                };
                IntPtr hReg;
                if (PowerRegisterSuspendResumeNotification(DEVICE_NOTIFY_CALLBACK, ref sub, out hReg) == 0u)
                {
                    _hSuspendResumeNotify = hReg;
                }
            }
            catch { }
        }

        private void UnregisterModernStandbyNotifications()
        {
            try
            {
                if (_hSuspendResumeNotify != IntPtr.Zero)
                {
                    PowerUnregisterSuspendResumeNotification(_hSuspendResumeNotify);
                    _hSuspendResumeNotify = IntPtr.Zero;
                }
                _suspendResumeCallback = null;
                if (_hDisplayStateNotify != IntPtr.Zero)
                {
                    UnregisterPowerSettingNotification(_hDisplayStateNotify);
                    _hDisplayStateNotify = IntPtr.Zero;
                }
                if (_hMonitorPowerNotify != IntPtr.Zero)
                {
                    UnregisterPowerSettingNotification(_hMonitorPowerNotify);
                    _hMonitorPowerNotify = IntPtr.Zero;
                }
                if (_hLowPowerEpochNotify != IntPtr.Zero)
                {
                    UnregisterPowerSettingNotification(_hLowPowerEpochNotify);
                    _hLowPowerEpochNotify = IntPtr.Zero;
                }
            }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (WM_TASKBARCREATED != 0 && m.Msg == WM_TASKBARCREATED)
            {
                RestoreTrayIconsAfterExplorerRestart();
            }
            if (m.Msg == WM_POWERBROADCAST)
            {
                int pbt = m.WParam.ToInt32();
                if (pbt == PBT_APMSUSPEND)
                {
                    OnPowerSuspend();
                }
                else if (pbt == PBT_APMRESUMEAUTOMATIC || pbt == PBT_APMRESUMESUSPEND)
                {
                    OnPowerResume();
                }
                else if (pbt == PBT_POWERSETTINGCHANGE && m.LParam != IntPtr.Zero)
                {
                    try
                    {
                        POWERBROADCAST_SETTING pbs = (POWERBROADCAST_SETTING)Marshal.PtrToStructure(m.LParam, typeof(POWERBROADCAST_SETTING));
                        if (pbs.PowerSetting == GUID_CONSOLE_DISPLAY_STATE || pbs.PowerSetting == GUID_MONITOR_POWER_ON)
                        {
                            if (pbs.Data == 0) // Display Off (Screen timeout) -> Keep fans & worker running!
                            {
                                WatchdogSupervisor.LogWatchdogEvent(string.Format("Power notification: Display off (Setting: {0}). Keeping fan curves and hardware worker active.", pbs.PowerSetting));
                                _isDisplayOff = true;
                                if (_overlayForm != null && _overlayForm.Visible) _overlayForm.Visible = false;
                            }
                            else if (pbs.Data == 1) // Display On (Screen awake)
                            {
                                WatchdogSupervisor.LogWatchdogEvent(string.Format("Power notification: Display on (Setting: {0}). Restoring OSD visibility.", pbs.PowerSetting));
                                _isDisplayOff = false;
                                if (_overlayForm != null && _showOverlay) _overlayForm.Visible = true;
                            }
                        }
                        else if (pbs.PowerSetting == GUID_LOW_POWER_EPOCH)
                        {
                            if (pbs.Data == 1) // 1 = Entering Low Power Epoch (Connected Standby / Sleep)
                            {
                                WatchdogSupervisor.LogWatchdogEvent("Power notification: Entering Low Power Epoch (Modern Standby sleep). Suspending worker.");
                                OnPowerSuspend();
                            }
                            else if (pbs.Data == 0) // 0 = Exiting Low Power Epoch (Resume / Wake)
                            {
                                WatchdogSupervisor.LogWatchdogEvent("Power notification: Exiting Low Power Epoch (Resume). Resuming worker.");
                                OnPowerResume();
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        WatchdogSupervisor.LogWatchdogEvent("Power setting change notification parse error: " + ex.Message);
                    }
                }
            }
            else if (m.Msg == WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HOTKEY_TOGGLE_OSD)
                {
                    if (_showOverlayCb != null) _showOverlayCb.Checked = !_showOverlayCb.Checked;
                    else SetOverlayVisible(!_showOverlay);
                    return;
                }
                else if (id == HOTKEY_CYCLE_MODE)
                {
                    int nextCode = (_lastSelectedModeCode + 1) % 3;
                    ApplyMode(nextCode);
                    return;
                }
                else if (id == HOTKEY_LOCK_OSD)
                {
                    if (_lockOverlayCb != null) _lockOverlayCb.Checked = !_lockOverlayCb.Checked;
                    else SetOverlayLocked(!_lockOverlay);
                    return;
                }
                else if (id == HOTKEY_RESET_AUTO)
                {
                    if (!_calibrationRunning)
                        ApplyAutoAll();
                    return;
                }
            }
            base.WndProc(ref m);
        }
    }
}
