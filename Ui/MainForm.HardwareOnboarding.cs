using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace MiniFanControl
{
    public partial class MainForm
    {
        private void SetHardwareProfile(string profileId)
        {
            if (_calibrationRunning)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = Loc.T("Status_CalibStopProfile", "↻ Calibration in progress — stop calibration before switching hardware profile");
                return;
            }
            _profileOverrideId = string.IsNullOrEmpty(profileId) ? "auto" : profileId;
            if (_profileOverrideId.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                _sysInfo.MatchedProfile = SystemHardwareInfo.MatchProfile(_sysInfo.ProductName, _sysInfo.BaseBoard, _sysInfo.CpuName, _sysInfo.Manufacturer, _sysInfo.BiosVersion);
            }
            else
            {
                DeviceProfile explicitProf = DeviceProfile.FindProfile(_profileOverrideId);
                if (explicitProf != null)
                {
                    _sysInfo.MatchedProfile = explicitProf;
                }
            }
            if (_hw != null)
            {
                _hw.Profile = _sysInfo.MatchedProfile;
                _hw.TryApplyStoredHardwareUnlock(_sysInfo);
            }
            _hasDualFans = _sysInfo.MatchedProfile.HasDualFans;
            if (_controller != null) _controller.ClearStaleWriteErrors();
            UpdateReadOnlyUiState();
            SaveSettings();
            RebuildDriversMenu();
            _statusBarLabel.Text = Loc.F("Status_ActiveProfile", "✓ Profile: {0}", _sysInfo.MatchedProfile.DisplayName);
            RefreshStatus();
        }

        private void RunInteractiveSuperIoPairingUnlock(bool skipConfirmation = false, bool isReconfigure = false)
        {
            if (_hw == null || _hw.SuperIoBaseAddr == 0 || !HardwareBackend.IsSupportedStandardSuperIoChip(_hw.SuperIoChipId))
            {
                MessageBox.Show(this,
                    "No datasheet-standard ITE (IT86xx/IT87xx) or Nuvoton (NCT668x/NCT679x) Super I/O chip is currently detected on this PC.\n\n" +
                    "If your PC uses a proprietary Embedded Controller (e.g. IT5570E/IT5571), use the EC Differential Scanner or drop a community JSON profile into the profiles\\ folder.",
                    "MiniFanControl — Standard Super I/O Pairing", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string chipLabel = HardwareBackend.GetSuperIoChipDisplayName(_hw.SuperIoChipId, _sysInfo);
            int[] selectedProtectedPumps = _hw.GetUserProtectedPumpChannels();
            Dictionary<int, FanThermalSource> selectedTargets = null;

            if (!_isUnitTest)
            {
                List<HardwareBackend.SuperIoHeaderCandidate> candidates = _hw.ScanSuperIoHeaderCandidates(_sysInfo);
                if (candidates.Count > 0)
                {
                    Dictionary<int, FanThermalSource> existingTargets = new Dictionary<int, FanThermalSource>();
                    if (_hw.Profile != null && _hw.Profile.FanChannels != null)
                    {
                        for (int i = 0; i < _hw.Profile.FanChannels.Length; i++)
                        {
                            FanChannelDescriptor d = _hw.Profile.FanChannels[i];
                            if (d != null && d.SuperIoChannel > 0 && d.FanId >= 1 && d.FanId <= 6)
                            {
                                existingTargets[d.SuperIoChannel] = _settings.GetFanThermalSource(d.FanId);
                            }
                        }
                    }

                    string boardName = _sysInfo != null
                        ? (!string.IsNullOrEmpty(_sysInfo.BaseBoard) ? _sysInfo.BaseBoard : _sysInfo.ProductName)
                        : "";
                    using (SuperIoHeaderWizardDialog wiz = new SuperIoHeaderWizardDialog(
                        chipLabel,
                        _hw.SuperIoBaseAddr,
                        boardName,
                        candidates,
                        existingTargets,
                        isReconfigure,
                        _themePref,
                        _isDarkMode,
                        () => _hw.ScanSuperIoHeaderCandidates(_sysInfo)))
                    {
                        if (wiz.ShowDialog(this) != DialogResult.OK)
                            return;
                        selectedProtectedPumps = wiz.SelectedProtectedPumpChannels;
                        selectedTargets = wiz.SelectedChannelTargets;
                    }
                }
                else if (!skipConfirmation)
                {
                    DialogResult confirm = MessageBox.Show(this,
                        string.Format(
                            "Detected standard silicon-documented Super I/O chip: {0} @ 0x{1:X4}\n\n" +
                            "The Per-Channel Safe Pairing Test (~2–8 seconds depending on fan count) will:\n" +
                            "1. Scan all active tachometer channels non-destructively.\n" +
                            "2. Snapshot your untouched BIOS SmartFan / SmartGuardian PWM registers.\n" +
                            "3. Independently probe and immediately restore each eligible PWM fan header (AIO pump headers stay read-only).\n" +
                            "4. Authorize only verified channels while keeping unverified or tach-only channels read-only.\n\n" +
                            "Safety guards (90°C emergency 100% tripwire, Global\\Access_EC mutex, and BIOS Auto restore on exit) remain active.\n\n" +
                            "Run Per-Channel Safe Pairing Test now?",
                            chipLabel, _hw.SuperIoBaseAddr),
                        "MiniFanControl — Verify & Enable Standard Super I/O Control",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button1);
                    if (confirm != DialogResult.Yes) return;
                }
            }

            DeviceProfile verifiedProf = null;
            string summary = null;
            bool ok = false;
            bool pausedForPairing = false;
            try
            {
                if (_controller != null)
                {
                    _controller.PauseForSuspend();
                    pausedForPairing = true;
                }
                PulseWatchdogHeartbeat();

                if (_isUnitTest)
                {
                    ok = _hw.RunSafeSuperIoPairingTest(_sysInfo, out verifiedProf, out summary, () => PulseWatchdogHeartbeat(), selectedProtectedPumps);
                }
                else
                {
                    ThemePalette pal = CurrentPalette;
                    using (Form progDlg = new Form())
                    {
                        progDlg.Text = Loc.T("Dlg_SafeSuperIoPairingTitle", "Safe Super I/O Pairing");
                        progDlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                        progDlg.ControlBox = false;
                        progDlg.MaximizeBox = false;
                        progDlg.MinimizeBox = false;
                        progDlg.StartPosition = FormStartPosition.CenterParent;
                        progDlg.ClientSize = new Size(410, 124);
                        progDlg.BackColor = pal.Bg;
                        progDlg.ForeColor = pal.Text;
                        progDlg.Font = new Font("Segoe UI", 9.0f, FontStyle.Regular);
                        progDlg.HandleCreated += (s, ev) => Win11VisualStyle.ApplyWindowFrame(progDlg, pal.IsDark, pal.Bg, pal.Text, pal.WindowBorder);

                        Label lbl = new Label
                        {
                            Text = string.Format("Probing & restoring {0} PWM channels safely…\r\nPlease wait (~2–8 seconds; BIOS settings are restored automatically).", chipLabel),
                            Location = new Point(18, 18),
                            Size = new Size(374, 42),
                            ForeColor = pal.Text,
                            UseMnemonic = false
                        };
                        ProgressBar bar = new ProgressBar
                        {
                            Style = ProgressBarStyle.Marquee,
                            MarqueeAnimationSpeed = 28,
                            Location = new Point(18, 72),
                            Size = new Size(374, 22)
                        };
                        progDlg.Controls.Add(lbl);
                        progDlg.Controls.Add(bar);

                        Exception workerEx = null;
                        progDlg.Shown += (s, ev) =>
                        {
                            ThreadPool.QueueUserWorkItem(_ =>
                            {
                                DeviceProfile p = null;
                                string sum = null;
                                bool res = false;
                                try
                                {
                                    res = _hw.RunSafeSuperIoPairingTest(_sysInfo, out p, out sum, () => PulseWatchdogHeartbeat(), selectedProtectedPumps);
                                }
                                catch (Exception ex)
                                {
                                    workerEx = ex;
                                }
                                finally
                                {
                                    verifiedProf = p;
                                    summary = sum;
                                    ok = res;
                                    try
                                    {
                                        if (!progDlg.IsDisposed)
                                            progDlg.BeginInvoke((Action)(() => { if (!progDlg.IsDisposed) progDlg.Close(); }));
                                    }
                                    catch { }
                                }
                            });
                        };

                        progDlg.ShowDialog(this);
                        if (workerEx != null)
                        {
                            ok = false;
                            summary = "Pairing error: " + workerEx.Message;
                        }
                    }
                }
            }
            finally
            {
                PulseWatchdogHeartbeat();
                if (pausedForPairing && _controller != null)
                {
                    _controller.ResumeFromSuspend(false);
                }
            }

            if (ok && verifiedProf != null)
            {
                _sysInfo.MatchedProfile = verifiedProf;
                _hw.Profile = verifiedProf;
                _hasDualFans = verifiedProf.HasDualFans;

                if (selectedTargets != null && selectedTargets.Count > 0)
                {
                    Dictionary<int, FanThermalSource> fanTargets = SuperIoHeaderWizardHelper.MapChannelTargetsToFanIds(verifiedProf, selectedTargets);
                    foreach (KeyValuePair<int, FanThermalSource> kv in fanTargets)
                    {
                        _settings.SetFanThermalSource(kv.Key, kv.Value);
                        if (_controller != null) _controller.SetFanThermalSource(kv.Key, kv.Value);
                    }
                    SaveSettings();
                }

                if (_controller != null) _controller.ClearStaleWriteErrors();
                UpdateReadOnlyUiState();
                ApplyFanLayoutMode();
                PopulateFanTargetCombo();
                RebuildDriversMenu();
                _statusBarLabel.Text = "✓ " + summary;
                RefreshStatus();
                if (DashboardSessionPresenter.ShouldOfferSetupAssistantAfterPairing(_isUnitTest, isReconfigure, FanCurveProfile.LastCalibratedDate))
                {
                    DialogResult nextRes = MessageBox.Show(this,
                        summary +
                        "\n\nNote: This board is locally User-Paired (standard Super I/O silicon recognized; motherboard not individually bench-verified)." +
                        "\nActive multi-fan control and your AIO pump protection settings are now saved for this motherboard!" +
                        "\n\nWould you like to open the 2-Step Setup Assistant now to calibrate your exact minimum fan spin-up speeds (down to 5% PWM) and generate an Auto-Tuned curve?",
                        "Standard Super I/O Paired — Ready for Calibration!",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Information,
                        MessageBoxDefaultButton.Button1);
                    if (nextRes == DialogResult.Yes)
                    {
                        ShowSetupAssistantDialog(true);
                    }
                }
                else
                {
                    MessageBox.Show(this,
                        summary + "\n\nNote: This board is locally User-Paired (standard Super I/O silicon recognized; motherboard not individually bench-verified).\nActive multi-fan control and your AIO pump protection settings are now saved for this motherboard!",
                        "Standard Super I/O Paired & Enabled", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            else
            {
                MessageBox.Show(this,
                    summary + "\n\nMiniFanControl remains in Safe Read-Only Monitoring Mode.",
                    "Safe Pairing Test Unsuccessful", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void RunInteractiveExternalProfileUnlock()
        {
            if (_hw == null || _hw.Profile == null) return;
            DeviceProfile src = _hw.Profile;
            if (src.TrustLevel != ProfileTrustLevel.CommunityExternal && src.TrustLevel != ProfileTrustLevel.UserCreated)
                return;

            if (!src.HasValidChannelMappings())
            {
                MessageBox.Show(this,
                    "This external profile contains conflicting or duplicate fan channel/register mappings and cannot be authorized.\n\n" +
                    "Please inspect the JSON file in profiles\\ and ensure every fan channel maps to a unique Super I/O channel or EC control register.",
                    "MiniFanControl — Invalid Profile Channel Mapping",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            string sha = HardwareUnlockStore.ComputeProfileContentSha256(src);
            string shortSha = sha.Length >= 16 ? sha.Substring(0, 16) : sha;
            string permSummary = src.BuildPermissionSummary();
            DialogResult confirm = MessageBox.Show(this,
                string.Format(
                    "Enable experimental fan control for community / scanned profile?\n\n" +
                    "• Profile: {0} ({1})\n" +
                    "• Trust Status: Locally Authorized Community Profile (Not Bench-Verified)\n" +
                    "• Motherboard: {2} / {3}\n" +
                    "• Content SHA-256: {4}...\n\n" +
                    "Hardware Permissions Requested:\n{5}\n\n" +
                    "Your approval is cryptographically bound to this exact file hash and motherboard DMI.\n" +
                    "If the JSON file is edited or copied to another PC, control automatically reverts to Safe Read-Only.\n\n" +
                    "Unlock active control for this profile?",
                    src.DisplayName, src.Id, _sysInfo.ProductName, _sysInfo.BaseBoard, shortSha, permSummary),
                "MiniFanControl — Authorize Community / Scanned Hardware Profile",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (confirm != DialogResult.Yes) return;

            HardwareUnlockStore.AuthorizeExternalProfile(src, _sysInfo);
            DeviceProfile authed = DeviceProfile.CreateUserAuthorizedProfile(src, _sysInfo);
            if (authed != null)
            {
                _sysInfo.MatchedProfile = authed;
                _hw.Profile = authed;
                _hasDualFans = authed.HasDualFans;
                if (_controller != null) _controller.ClearStaleWriteErrors();
                UpdateReadOnlyUiState();
                ApplyFanLayoutMode();
                RebuildDriversMenu();
                _statusBarLabel.Text = Loc.F("Status_AuthorizedProfile", "✓ Authorized Profile: {0} (SHA-256 + DMI bound)", authed.DisplayName);
                RefreshStatus();
            }
        }

        private void RevokeLocalHardwareUnlock()
        {
            if (_hw == null || _hw.Profile == null) return;
            try { _controller.ApplyAutoAll(); } catch { }

            if (_hw.Profile.TrustLevel == ProfileTrustLevel.VerifiedStandardSuperIo)
            {
                HardwareUnlockStore.RevokeSuperIo(_sysInfo, _hw.SuperIoChipId);
            }
            else if (_hw.Profile.TrustLevel == ProfileTrustLevel.UserAuthorizedExternal)
            {
                HardwareUnlockStore.RevokeExternalProfile(_hw.Profile.Id, _sysInfo);
            }

            SetHardwareProfile("auto");
            _statusBarLabel.Text = Loc.T("Status_UnlockRevoked", "🔒 Local unlock revoked — restored BIOS Auto & Safe Read-Only Mode");
        }

        private void UpdateReadOnlyUiState()
        {
            bool readOnly = IsReadOnlyMonitoringMode;
            if (readOnly && _controller != null)
            {
                _controller.ClearStaleWriteErrors();
            }
            if (readOnly && _errorBanner != null && _errorBanner.Visible)
            {
                _errorBanner.Visible = false;
            }
            if (_hwSubLabel != null && _sysInfo != null && _sysInfo.MatchedProfile != null)
            {
                string drvInfo = NativeInpOut.ActiveDriverName;
                if (readOnly)
                {
                    if (_hw != null && _hw.SuperIoBaseAddr != 0 && HardwareBackend.IsSupportedStandardSuperIoChip(_hw.SuperIoChipId))
                    {
                        _hwSubLabel.Text = string.Format(
                            Loc.T("ReadOnly_Banner_Sio", "Read-Only • Standard {0} Detected (Tools & Drivers → Verify & Enable Control) • {1}"),
                            HardwareBackend.GetSuperIoChipDisplayName(_hw.SuperIoChipId, _sysInfo), drvInfo);
                    }
                    else if (_hw != null && _hw.Profile != null && (_hw.Profile.TrustLevel == ProfileTrustLevel.CommunityExternal || _hw.Profile.TrustLevel == ProfileTrustLevel.UserCreated))
                    {
                        _hwSubLabel.Text = string.Format(
                            Loc.T("ReadOnly_Banner_External", "Read-Only • Profile '{0}' Ready (Tools & Drivers → Unlock Experimental Control) • {1}"),
                            _hw.Profile.Id, drvInfo);
                    }
                    else
                    {
                        _hwSubLabel.Text = string.Format(
                            Loc.T("ReadOnly_Banner_Safe", "Safe Read-Only Monitoring (Fan writes disabled) • Driver: {0}"),
                            drvInfo);
                    }
                }
                else
                {
                    _hwSubLabel.Text = string.Format("EC: {0} • {1}", _sysInfo.MatchedProfile.DisplayName, drvInfo);
                }
            }

            RefreshPowerBarCapabilityUi();
            UpdateCalibrationBadge();
            UpdateWriteControlEnabledStates();
        }

        internal static bool CanOfferQuickSuperIoPairingPrompt(bool isReadOnlyMode, ushort superIoBaseAddr, ushort superIoChipId)
        {
            return DashboardSessionPresenter.CanOfferQuickSuperIoPairingPrompt(isReadOnlyMode, superIoBaseAddr, superIoChipId);
        }

        private void ShowReadOnlyQualificationUpgradeNotice()
        {
            if (_isUnitTest || IsDisposed || _hw == null || _hw.Profile == null) return;
            _settings.ShownReadOnlyUpgradeNotice = true;
            SaveSettings();
            string profName = _hw.Profile.DisplayName ?? _hw.Profile.Id;

            if (CanOfferQuickSuperIoPairingPrompt(IsReadOnlyMonitoringMode, _hw.SuperIoBaseAddr, _hw.SuperIoChipId))
            {
                string chipLabel = HardwareBackend.GetSuperIoChipDisplayName(_hw.SuperIoChipId, _sysInfo);
                string pumpNote = _hw.IsActiveSuperIoNuvoton
                    ? "\n\nDesktop AIO Safety: Dedicated MSI PUMP FAN headers (Ch2) stay strictly read-only for pump protection. If your AIO pump is wired to another header, keep that header in Auto."
                    : "";
                DialogResult pairRes = MessageBox.Show(
                    this,
                    string.Format(
                        Loc.T("ReadOnly_QuickPair_Body",
                            "Standard Super I/O Detected — Safe Pairing Unlock Available!\n\n" +
                            "Your system ({0}) is starting in Safe Read-Only Monitoring Mode, " +
                            "and MiniFanControl detected a datasheet-standard {1} Super I/O @ 0x{2:X4}.\n\n" +
                            "You can unlock active multi-fan control right now with a non-destructive Per-Channel Safe Pairing Test " +
                            "(snapshots BIOS SmartFan registers, verifies PWM response on eligible fan headers, restores BIOS, and binds your active fans).{3}\n\n" +
                            "• Click YES to run the Safe Pairing Test and enable fan control now.\n" +
                            "• Click NO to submit a PII-redacted Hardware Profile Report to GitHub instead.\n" +
                            "• Click CANCEL to stay in Safe Read-Only Mode (you can pair anytime from Tools & Drivers)."),
                        profName, chipLabel, _hw.SuperIoBaseAddr, pumpNote),
                    Loc.T("ReadOnly_QuickPair_Title", "MiniFanControl — Standard Super I/O Unlock Available"),
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Information,
                    MessageBoxDefaultButton.Button1);
                if (pairRes == DialogResult.Yes)
                {
                    RunInteractiveSuperIoPairingUnlock(true);
                }
                else if (pairRes == DialogResult.No)
                {
                    SubmitHardwareProfileOnline();
                }
                return;
            }

            DialogResult res = MessageBox.Show(
                this,
                "Hardware Safety Qualification Notice:\n\n" +
                "Your detected system (" + profName + ") is currently running in Safe Read-Only Monitoring Mode pending physical EC/Super I/O verification.\n\n" +
                "All live telemetry, OSD overlays, session reports, and MQTT/Home Assistant publishing remain fully active, while active fan speed writes stay fail-closed until verified on real hardware.\n\n" +
                "Tip: Community JSON profiles (profiles\\) and the EC Differential Scanner are also available under Tools & Drivers.\n\n" +
                "Would you like to generate a PII-redacted Hardware Profile Report right now to help unlock verified native fan control for this model?",
                "MiniFanControl — Safe Read-Only Hardware Mode",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information,
                MessageBoxDefaultButton.Button2);
            if (res == DialogResult.Yes)
            {
                SubmitHardwareProfileOnline();
            }
        }

        internal void ShowWhatsNewDialog(bool manual)
        {
            if (IsDisposed) return;
            if (!string.Equals(_settings.LastSeenWhatsNewVersion, DashboardSessionPresenter.CurrentWhatsNewKey, StringComparison.OrdinalIgnoreCase))
            {
                _settings.LastSeenWhatsNewVersion = DashboardSessionPresenter.CurrentWhatsNewKey;
                SaveSettings();
            }
            if (_isUnitTest) return;

            bool isDesktop = IsDesktopThermalPlatform(_lastStatus) || (_hw != null && _hw.IsActiveSuperIoNuvoton);
            string body = DashboardSessionPresenter.BuildWhatsNewBody(APP_VERSION, isDesktop);
            bool openSensorsAfter = false;
            ThemedInfoDialog dlg = null;
            dlg = new ThemedInfoDialog(
                "What's New in MiniFanControl v" + APP_VERSION,
                "What's New in MiniFanControl v" + APP_VERSION,
                "Live Sensors Table • Detachable Pop-Out Windows • Per-Fan Temp Targets • Standby OLED",
                body,
                _themePref,
                _isDarkMode,
                680,
                480,
                "Open ● Sensors Tab",
                delegate
                {
                    openSensorsAfter = true;
                    if (dlg != null && !dlg.IsDisposed) dlg.Close();
                });
            using (dlg)
            {
                dlg.ShowDialog(this);
            }

            if (openSensorsAfter && !IsDisposed)
            {
                SetGraphViewMode(false, false, true, 0);
            }
        }

        private void MarkSensorsTabDiscovered()
        {
            if (_settings != null && !_settings.SensorsTabDiscovered)
            {
                _settings.SensorsTabDiscovered = true;
                SaveSettings();
            }
        }
    }
}
