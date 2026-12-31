using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MiniFanControl
{
    public partial class MainForm
    {
        private void EnsureProtectedExamplesPresent()
        {
            List<FanCurveProfile> examples = FanCurveProfile.CreateProtectedExamples();
            int insertPos = 0;
            for (int i = 0; i < examples.Count; i++)
            {
                FanCurveProfile ex = examples[i];
                FanCurveProfile existing = null;
                foreach (FanCurveProfile cp in _customProfiles)
                {
                    if (cp.Name.Equals(ex.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        existing = cp;
                        break;
                    }
                }

                if (existing != null)
                {
                    existing.IsProtectedExample = true;
                    existing.ShortTag = ex.ShortTag;
                    existing.DefaultApuPoints = FanCurveProfile.ClonePoints(ex.DefaultApuPoints);
                    existing.DefaultSysPoints = FanCurveProfile.ClonePoints(ex.DefaultSysPoints);
                }
                else
                {
                    if (insertPos <= _customProfiles.Count)
                        _customProfiles.Insert(insertPos, ex);
                    else
                        _customProfiles.Add(ex);
                    insertPos++;
                }
            }
        }

        private void UpdateCustomRowButtons()
        {
            if (_deleteCustomBtn == null) return;
            bool isProtected = false;
            if (_customModeCombo != null)
            {
                int idx = _customModeCombo.SelectedIndex;
                if (idx >= 0 && idx < _customProfiles.Count)
                {
                    isProtected = _customProfiles[idx].IsProtectedExample;
                }
            }
            _deleteCustomBtn.Text = isProtected
                ? Loc.T("Btn_Reset", "Reset")
                : Loc.T("Btn_Del", "Del");
            if (_uiToolTip != null)
            {
                _uiToolTip.SetToolTip(_deleteCustomBtn, isProtected
                    ? Loc.T("Tip_ResetProtectedCurve", "Protected reference curve (🔒 cannot be deleted). Click Reset to restore its factory curve points.")
                    : Loc.T("Tip_DeleteCustomCurve", "Deletes the currently selected custom curve profile."));
            }
        }

        private int GetActiveBiosPowerModeCode()
        {
            if (_controller != null && _controller.BiosPowerModeOverride >= 0 && _controller.BiosPowerModeOverride <= 2)
                return _controller.BiosPowerModeOverride;
            if (_lastStatus.ModeCode >= 0 && _lastStatus.ModeCode <= 2)
                return _lastStatus.ModeCode;
            if (_lastActiveBiosModeCode >= 0 && _lastActiveBiosModeCode <= 2)
                return _lastActiveBiosModeCode;
            return -1;
        }

        private FanCurveProfile FindAutoTunedProfile()
        {
            foreach (FanCurveProfile cp in _customProfiles)
            {
                if (!cp.IsProtectedExample && cp.Name.StartsWith("✨ Auto-Tuned", StringComparison.OrdinalIgnoreCase))
                    return cp;
            }
            return null;
        }

        internal FanStatus LastStatus
        {
            get { return _lastStatus; }
        }

        public bool RunAutoTuneCurveInteractive(IWin32Window owner = null, bool fromSetupAssistant = false)
        {
            if (_calibrationRunning)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = Loc.T("Status_CalibLockAutoTune", "↻ Fan calibration running — Auto-Tune will unlock as soon as calibration finishes");
                return false;
            }
            if (!_isUnitTest)
            {
                string loadSummary;
                bool isHeavyLoad = FanCalibrationResult.EvaluateTuningLoadAdvisory(_lastStatus, out loadSummary);
                bool isUncalibrated = string.IsNullOrEmpty(FanCurveProfile.LastCalibratedDate);
                IWin32Window parentWin = owner ?? this;

                if (isHeavyLoad)
                {
                    string extraCalTip = isUncalibrated
                        ? "\n\nTip: Your fans are not calibrated yet (using default 30% minimum floor). Once your PC is idle, run Fan Calibration first — note that fans briefly drop to 0 RPM during calibration."
                        : "";
                    DialogResult dr = MessageBox.Show(
                        parentWin,
                        "Active workload or elevated temperature detected (" + loadSummary + ").\n\n" +
                        "Auto-Tune synthesizes your curve around an idle thermal baseline — tuning while heavy apps or games are running can skew your idle fan speeds.\n" +
                        "It is safer and preferred to run fan tuning when nothing heavy is running." +
                        extraCalTip + "\n\n" +
                        "Do you still want to generate an Auto-Tuned curve right now?",
                        "MiniFanControl — Fan Tuning Best Run at Idle",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2);
                    if (dr != DialogResult.Yes)
                        return false;
                }
                else if (isUncalibrated && !fromSetupAssistant && !IsReadOnlyMonitoringMode)
                {
                    DialogResult dr = MessageBox.Show(
                        parentWin,
                        "Your fans have not been calibrated yet (Auto-Tune will use the generic 30% anti-stall floor).\n\n" +
                        "Would you like to run Fan Calibration first to measure your exact quiet spin-up floor?\n" +
                        "• Important: During calibration, fans will drop to 0 RPM for a short while — only calibrate when your PC is idle with no heavy load running.\n\n" +
                        "Click Yes to open Fan Calibration, No to Auto-Tune now with the 30% floor, or Cancel.",
                        "MiniFanControl — Fan Tuning & 0 RPM Calibration Notice",
                        MessageBoxButtons.YesNoCancel,
                        MessageBoxIcon.Information,
                        MessageBoxDefaultButton.Button1);
                    if (dr == DialogResult.Cancel)
                        return false;
                    if (dr == DialogResult.Yes)
                    {
                        RunGuiFanCalibration(() =>
                        {
                            if (!IsDisposed && !string.IsNullOrEmpty(FanCurveProfile.LastCalibratedDate))
                                RunAutoTuneCurve(fromSetupAssistant);
                        });
                        return false;
                    }
                }
            }

            RunAutoTuneCurve(fromSetupAssistant);
            return true;
        }

        public void RunAutoTuneCurve()
        {
            RunAutoTuneCurve(false);
        }

        public void RunAutoTuneCurve(bool applyToAllFans)
        {
            string summary;
            int biosCode = GetActiveBiosPowerModeCode();
            bool isDesk = IsDesktopThermalPlatform(_lastStatus) || (!_demoMode && MotherboardSuperIoCatalog.IsDesktopMotherboardVendor(_sysInfo));
            FanCurveProfile tuned = FanCurveProfile.SynthesizeAutoTunedCurve(_lastStatus, _sessionStats, out summary, biosCode, isDesk);
            int editFanId = _curveCanvas != null ? _curveCanvas.EditFanId : 1;

            FanCurveProfile target = FindAutoTunedProfile();
            if (target != null)
            {
                target.Name = tuned.Name;
                if (applyToAllFans)
                {
                    target.ApuPoints = FanCurveProfile.ClonePoints(tuned.ApuPoints);
                    target.SysPoints = FanCurveProfile.ClonePoints(tuned.SysPoints);
                    for (int fid = 3; fid <= 6; fid++)
                    {
                        if (fid <= 2 + _visibleExtraFanCount || (target.ExtraPoints != null && target.ExtraPoints[fid - 3] != null))
                            target.SetPointsForFan(fid, FanCurveProfile.BuildExtraAutoTunedPoints(tuned.SysPoints, fid));
                    }
                }
                else if (editFanId == 1)
                {
                    target.ApuPoints = FanCurveProfile.ClonePoints(tuned.ApuPoints);
                }
                else if (editFanId == 2)
                {
                    target.SysPoints = FanCurveProfile.ClonePoints(tuned.SysPoints);
                }
                else
                {
                    target.SetPointsForFan(editFanId, FanCurveProfile.BuildExtraAutoTunedPoints(tuned.SysPoints, editFanId));
                }
            }
            else
            {
                target = tuned;
                if (applyToAllFans)
                {
                    for (int fid = 3; fid <= 2 + _visibleExtraFanCount && fid <= 6; fid++)
                        target.SetPointsForFan(fid, FanCurveProfile.BuildExtraAutoTunedPoints(tuned.SysPoints, fid));
                }
                else if (editFanId >= 3)
                {
                    target.SetPointsForFan(editFanId, FanCurveProfile.BuildExtraAutoTunedPoints(tuned.SysPoints, editFanId));
                }
                _customProfiles.Add(target);
            }

            if (_showingLiveTelemetry || _showingPerfGraph || _showingOsdConfig)
            {
                SetGraphViewMode(false, false, 0);
            }

            string rampDesc;
            int rampFanId = 0;
            if (applyToAllFans)
            {
                if (_controller != null)
                {
                    _controller.SetProfileTarget(target, false);
                    if (_hasDualFans)
                        _controller.SetProfileTarget(target, true);
                    for (int fid = 3; fid <= 2 + _visibleExtraFanCount && fid <= 6; fid++)
                    {
                        _controller.SetExtraFanProfile(fid, target);
                        SyncExtraFanSliderVisual(fid, 0);
                    }
                }
                rampDesc = _visibleExtraFanCount > 0
                    ? ("All Fans → " + target.Name)
                    : (_hasDualFans ? (PrimaryFanDisplayName + " + " + SecondaryFanDisplayName + " → " + target.Name) : (PrimaryFanDisplayName + " → " + target.Name));
            }
            else if (editFanId >= 3)
            {
                if (_controller != null)
                    _controller.SetExtraFanProfile(editFanId, target);
                SyncExtraFanSliderVisual(editFanId, 0);
                rampDesc = GetExtraFanShortLabel(editFanId) + " → " + target.Name;
                rampFanId = editFanId;
            }
            else
            {
                bool editSys = (editFanId == 2);
                if (_controller != null)
                    _controller.SetProfileTarget(target, editSys);
                rampDesc = (editSys ? SecondaryFanDisplayName : PrimaryFanDisplayName) + " → " + target.Name;
                rampFanId = editFanId;
            }

            if (_curveCanvas != null)
            {
                _curveCanvas.ApuProfile = _apuProfile;
                _curveCanvas.SysProfile = _sysProfile;
                if (_curveCanvas.EditFanId >= 3 && _controller != null)
                    _curveCanvas.ActiveExtraProfile = _controller.GetExtraFanProfile(_curveCanvas.EditFanId);
                _curveCanvas.Invalidate();
            }
            PopulateCustomCombo();
            UpdateCurveTabStyles();
            UpdateModeButtonStyles(_lastSelectedModeCode);
            UpdateCurveHint();
            SaveSettings();
            StartRampIndication(rampDesc, rampFanId);

            if (_statusBarLabel != null)
            {
                _statusBarLabel.Text = summary;
            }
            if (_curveHintLabel != null)
            {
                _curveHintLabel.Text = summary;
            }
        }

        private bool IsAnyExtraFanUsingProfile(FanCurveProfile profile)
        {
            if (profile == null || _controller == null) return false;
            for (int fid = 3; fid <= 6; fid++)
            {
                if (_controller.GetExtraFanProfile(fid) == profile)
                    return true;
            }
            return false;
        }

        private void RefreshAutoTunedCurveAfterCalibration()
        {
            FanCurveProfile target = FindAutoTunedProfile();
            if (target == null) return;

            string summary;
            int biosCode = GetActiveBiosPowerModeCode();
            bool isDesk = IsDesktopThermalPlatform(_lastStatus) || (!_demoMode && MotherboardSuperIoCatalog.IsDesktopMotherboardVendor(_sysInfo));
            FanCurveProfile tuned = FanCurveProfile.SynthesizeAutoTunedCurve(_lastStatus, _sessionStats, out summary, biosCode, isDesk);
            target.Name = tuned.Name;
            target.ApuPoints = FanCurveProfile.ClonePoints(tuned.ApuPoints);
            target.SysPoints = FanCurveProfile.ClonePoints(tuned.SysPoints);
            for (int fid = 3; fid <= 6; fid++)
            {
                bool usedByExtra = (_controller != null && _controller.GetExtraFanProfile(fid) == target);
                bool hasExtraPts = (target.ExtraPoints != null && (fid - 3) < target.ExtraPoints.Length && target.ExtraPoints[fid - 3] != null);
                if (usedByExtra || hasExtraPts)
                    target.SetPointsForFan(fid, FanCurveProfile.BuildExtraAutoTunedPoints(tuned.SysPoints, fid));
            }

            PopulateCustomCombo();
            if (_apuProfile == target || _sysProfile == target || IsAnyExtraFanUsingProfile(target))
            {
                if (_controller != null) _controller.InvalidateAppliedCache();
                if (_curveCanvas != null)
                    _curveCanvas.Invalidate();
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = summary;
                if (_curveHintLabel != null)
                    _curveHintLabel.Text = summary;
            }
        }

        private string GetExtraFanShortLabel(int fanId)
        {
            int idx = fanId - 3;
            if (_lastStatus.ExtraFans != null && idx >= 0 && idx < _lastStatus.ExtraFans.Length && !string.IsNullOrEmpty(_lastStatus.ExtraFans[idx].Label))
                return _lastStatus.ExtraFans[idx].Label;
            return _sessionStats != null ? _sessionStats.GetExtraFanLabel(fanId) : string.Format("Fan {0}", fanId);
        }

        private void SyncExtraFanSliderVisual(int fanId, int pct)
        {
            int idx = fanId - 3;
            if (idx < 0 || idx >= _extraFanSliders.Length) return;
            if (_extraFanSliders[idx] != null)
            {
                int clamped = Math.Max(_extraFanSliders[idx].Minimum, Math.Min(_extraFanSliders[idx].Maximum, pct));
                if (_extraFanSliders[idx].Value != clamped) _extraFanSliders[idx].Value = clamped;
            }
            if (_extraFanSliderPcts[idx] != null)
            {
                _extraFanSliderPcts[idx].Text = pct <= 0 ? "Auto" : string.Format("{0}%", pct);
            }
        }

        private FanCurveProfile GetSelectedTabProfile()
        {
            if (_curveCanvas != null)
            {
                if (_curveCanvas.EditFanId >= 3)
                    return (_controller != null ? _controller.GetExtraFanProfile(_curveCanvas.EditFanId) : null) ?? _sysProfile ?? _builtInProfiles[0];
                if (_curveCanvas.EditSysFan)
                    return _sysProfile ?? _builtInProfiles[0];
            }
            return _apuProfile ?? _builtInProfiles[0];
        }

        private static readonly FanThermalSource[] FanTargetOptions = new FanThermalSource[]
        {
            FanThermalSource.Auto,
            FanThermalSource.CpuOnly,
            FanThermalSource.GpuOnly,
            FanThermalSource.CpuGpu,
            FanThermalSource.ChassisAmbient,
            FanThermalSource.VrmOrPch,
            FanThermalSource.RamOnly,
            FanThermalSource.RamAndNvme,
            FanThermalSource.NvmeMax,
            FanThermalSource.HddMax,
            FanThermalSource.StorageMax
        };

        private bool IsDesktopThermalPlatform(FanStatus st)
        {
            return st.IsDiscreteGpu
                || (!_demoMode && _hw != null && (_hw.IsActiveSuperIoNuvoton
                    || (_hw.IsSuperIoControlled && MotherboardSuperIoCatalog.IsDesktopMotherboardVendor(_sysInfo))));
        }

        private FanChannelDescriptor GetFanChannelDescriptor(int fanId)
        {
            if (!_demoMode && _hw != null && _hw.Profile != null && _hw.Profile.HasExplicitSuperIoChannelMap())
                return _hw.Profile.GetFanChannel(fanId);
            if (_demoMode && _demo != null && _demo.SimulatedFanCount > 2)
            {
                FanChannelDescriptor[] sim = _demo.GetSimulatedFanChannels();
                if (sim != null)
                {
                    for (int i = 0; i < sim.Length; i++)
                    {
                        if (sim[i] != null && sim[i].FanId == fanId) return sim[i];
                    }
                }
            }
            return null;
        }

        private int ResolveFanThermalTarget(int fanId, FanStatus st, int effectiveApuTemp, out string sourceLabel)
        {
            bool desktop = IsDesktopThermalPlatform(st);
            FanChannelDescriptor desc = GetFanChannelDescriptor(fanId);
            FanThermalSource userOverride = _settings.GetFanThermalSource(fanId);
            DateTime nowUtc = st.SampledUtc != DateTime.MinValue ? st.SampledUtc : DateTime.UtcNow;
            return FanControllerService.ResolveChannelThermalSource(
                desc, st, effectiveApuTemp, _settings.SysIncludeDdrTemp, nowUtc, out sourceLabel, userOverride, desktop, fanId);
        }

        private string FormatFanThermalTargetSummary(int fanId, FanStatus st)
        {
            bool desktop = IsDesktopThermalPlatform(st);
            FanChannelDescriptor desc = GetFanChannelDescriptor(fanId);
            FanThermalSource sel = _settings.GetFanThermalSource(fanId);
            FanThermalSource defSrc = FanControllerService.ResolveDefaultThermalSource(fanId, desc, desktop);
            string liveSrc;
            int liveTemp = ResolveFanThermalTarget(fanId, st, Math.Max(st.CpuTemp, st.GpuTemp), out liveSrc);
            string cfgLabel = (sel == FanThermalSource.Auto)
                ? string.Format("Auto ({0})", FormatShortThermalSourceLabel(defSrc))
                : FanChannelDescriptor.GetThermalSourceLabel(sel);
            if (liveTemp > 0 && !string.IsNullOrEmpty(liveSrc))
            {
                return string.Format("{0} — Live {1} {2}{3}",
                    cfgLabel, liveSrc, TelemetrySessionStats.ToDisplayTemp(liveTemp, _useFahrenheit), TelemetrySessionStats.TempUnit(_useFahrenheit));
            }
            return cfgLabel;
        }

        private string FormatFanThermalTargetCompact(int fanId, FanStatus st)
        {
            bool desktop = IsDesktopThermalPlatform(st);
            FanChannelDescriptor desc = GetFanChannelDescriptor(fanId);
            FanThermalSource sel = _settings.GetFanThermalSource(fanId);
            FanThermalSource effective = (sel == FanThermalSource.Auto)
                ? FanControllerService.ResolveDefaultThermalSource(fanId, desc, desktop)
                : sel;
            return MainDashboardStatePresenter.FormatCompactThermalTargetTag(effective);
        }

        private static string FormatShortThermalSourceLabel(FanThermalSource src)
        {
            return MainDashboardStatePresenter.FormatShortThermalSourceLabel(src);
        }

        private void PopulateFanTargetCombo()
        {
            if (_fanTargetCombo == null) return;
            int editFanId = _curveCanvas != null ? _curveCanvas.EditFanId : 1;
            bool desktop = IsDesktopThermalPlatform(_lastStatus);
            FanChannelDescriptor desc = GetFanChannelDescriptor(editFanId);
            FanThermalSource defaultSrc = FanControllerService.ResolveDefaultThermalSource(editFanId, desc, desktop);
            FanThermalSource currentSel = _settings.GetFanThermalSource(editFanId);

            _suppressTargetComboEvent = true;
            _fanTargetCombo.Items.Clear();
            int selIdx = 0;
            for (int i = 0; i < FanTargetOptions.Length; i++)
            {
                FanThermalSource opt = FanTargetOptions[i];
                string text = (opt == FanThermalSource.Auto)
                    ? string.Format("Auto ({0})", FormatShortThermalSourceLabel(defaultSrc))
                    : FanChannelDescriptor.GetThermalSourceLabel(opt);
                _fanTargetCombo.Items.Add(text);
                if (opt == currentSel) selIdx = i;
            }
            if (_fanTargetCombo.Items.Count > 0)
                _fanTargetCombo.SelectedIndex = selIdx;
            _suppressTargetComboEvent = false;
        }

        private void OnFanTargetComboSelected(object sender, EventArgs e)
        {
            if (_suppressTargetComboEvent || _fanTargetCombo == null) return;
            int idx = _fanTargetCombo.SelectedIndex;
            if (idx < 0 || idx >= FanTargetOptions.Length) return;
            int editFanId = _curveCanvas != null ? _curveCanvas.EditFanId : 1;
            FanThermalSource chosen = FanTargetOptions[idx];
            SetFanThermalSourceTarget(editFanId, chosen);
        }

        private void SetFanThermalSourceTarget(int fanId, FanThermalSource chosen)
        {
            if (fanId < 1 || fanId > 6) return;
            _settings.SetFanThermalSource(fanId, chosen);
            if (_controller != null) _controller.SetFanThermalSource(fanId, chosen);
            SaveSettings();
            if (_statusBarLabel != null)
            {
                string fanName = fanId >= 3 ? GetExtraFanShortLabel(fanId) : (fanId == 2 ? SecondaryFanDisplayName : PrimaryFanDisplayName);
                FanChannelDescriptor desc = GetFanChannelDescriptor(fanId);
                FanThermalSource eff = chosen == FanThermalSource.Auto
                    ? FanControllerService.ResolveDefaultThermalSource(fanId, desc, IsDesktopThermalPlatform(_lastStatus))
                    : chosen;
                _statusBarLabel.Text = string.Format("✓ {0} temperature target set to {1}", fanName, FanChannelDescriptor.GetThermalSourceLabel(eff));
            }
            RefreshStatus();
        }

        private void PopulateCustomCombo()
        {
            _suppressComboEvent = true;
            _customModeCombo.Items.Clear();
            FanCurveProfile tabProf = GetSelectedTabProfile();
            int selIdx = 0;
            for (int i = 0; i < _customProfiles.Count; i++)
            {
                _customModeCombo.Items.Add(_customProfiles[i].Name);
                if (tabProf == _customProfiles[i])
                    selIdx = i;
            }
            if (_customModeCombo.Items.Count > 0)
                _customModeCombo.SelectedIndex = selIdx;
            _suppressComboEvent = false;
            PopulateFanTargetCombo();
            UpdateCustomRowButtons();
            UpdateCurveTabStyles();
            UpdateCurveHint();
        }

        private void OnCustomComboSelected(object sender, EventArgs e)
        {
            UpdateCustomRowButtons();
            if (_suppressComboEvent) return;
            int idx = _customModeCombo.SelectedIndex;
            if (idx >= 0 && idx < _customProfiles.Count)
            {
                ActivateCustomProfile(_customProfiles[idx]);
            }
        }

        private void ActivateCustomProfile(FanCurveProfile profile)
        {
            if (profile == null) return;
            if (_calibrationRunning)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = Loc.T("Status_CalibLockCustom", "↻ Fan calibration running — custom curve activation is locked until the sweep finishes");
                return;
            }
            int editFanId = _curveCanvas != null ? _curveCanvas.EditFanId : 1;
            if (editFanId >= 3)
            {
                if (_controller != null) _controller.SetExtraFanProfile(editFanId, profile);
                SyncExtraFanSliderVisual(editFanId, 0);
                if (_curveCanvas != null)
                {
                    _curveCanvas.ActiveExtraProfile = profile;
                    _curveCanvas.Invalidate();
                }
            }
            else
            {
                bool editSys = (editFanId == 2);
                if (_controller != null) _controller.SetProfileTarget(profile, editSys);
                if (_curveCanvas != null)
                {
                    _curveCanvas.ApuProfile = _apuProfile;
                    _curveCanvas.SysProfile = _sysProfile;
                    _curveCanvas.Invalidate();
                }
            }
            PopulateCustomCombo();
            UpdateModeButtonStyles(_lastSelectedModeCode);
            RebuildTrayContextMenus();
            SaveSettings();
            string fanLabel = editFanId >= 3 ? GetExtraFanShortLabel(editFanId) : (editFanId == 2 ? SecondaryFanDisplayName : PrimaryFanDisplayName);
            StartRampIndication(fanLabel + " → " + profile.Name, editFanId);
        }

        private void PromptCreateCustomMode()
        {
            string suggested = string.Format("Custom {0}", _customProfiles.Count + 1);
            using (NewModeDialog dlg = new NewModeDialog(_isDarkMode, suggested, _themePref))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.ModeName))
                {
                    FanCurveProfile baseProf = GetSelectedTabProfile();
                    FanCurveProfile created = baseProf.CloneAsCustom(dlg.ModeName);
                    _customProfiles.Add(created);
                    ActivateCustomProfile(created);
                }
            }
        }

        private void DeleteSelectedCustomMode()
        {
            int idx = _customModeCombo.SelectedIndex;
            if (idx < 0 || idx >= _customProfiles.Count) return;

            FanCurveProfile selected = _customProfiles[idx];
            if (selected.IsProtectedExample)
            {
                selected.ResetToDefaults();
                if (_controller != null) _controller.InvalidateAppliedCache();
                if (_curveCanvas != null)
                {
                    _curveCanvas.ApuProfile = _apuProfile;
                    _curveCanvas.SysProfile = _sysProfile;
                    _curveCanvas.Invalidate();
                }
                PopulateCustomCombo();
                UpdateModeButtonStyles(_lastSelectedModeCode);
                SaveSettings();
                RefreshStatus();
                if (_statusBarLabel != null)
                {
                    _statusBarLabel.Text = Loc.F("Status_ResetExampleCurve", "✓ Reset protected example curve to factory defaults: {0}", selected.Name);
                }
                return;
            }

            if (_customProfiles.Count <= 1)
            {
                MessageBox.Show(this, "At least one custom curve profile is kept.", "MiniFanControl",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            FanCurveProfile removed = selected;
            _customProfiles.RemoveAt(idx);
            if (_controller != null) _controller.OnProfileRemoved(removed);
            if (_curveCanvas != null)
            {
                _curveCanvas.ApuProfile = _apuProfile;
                _curveCanvas.SysProfile = _sysProfile;
                if (_curveCanvas.EditFanId >= 3 && _controller != null)
                    _curveCanvas.ActiveExtraProfile = _controller.GetExtraFanProfile(_curveCanvas.EditFanId);
                _curveCanvas.Invalidate();
            }
            PopulateCustomCombo();
            UpdateModeButtonStyles(_lastSelectedModeCode);
            RebuildTrayContextMenus();
            SaveSettings();
            RefreshStatus();
        }

        private void UpdateCurveTabStyles()
        {
            if (_tabApuCurveBtn == null || _tabSysCurveBtn == null || _curveCanvas == null)
                return;

            string priShort = PrimaryFanShortTag;
            string priFull = PrimaryFanDisplayName;
            string secFull = SecondaryFanDisplayName;
            string secShort = (secFull != "Sys Fan") ? LiveTelemetryCanvas.FormatShortFanPillLabel(secFull, 2) : "Sys";
            if (IsReadOnlyMonitoringMode)
            {
                string roApu = string.Format("● {0}: Read-Only", priShort);
                string roSys = string.Format("● {0}: Read-Only", secShort);
                if (_tabApuCurveBtn.Text != roApu) _tabApuCurveBtn.Text = roApu;
                if (_tabSysCurveBtn.Text != roSys) _tabSysCurveBtn.Text = roSys;
            }
            else
            {
                string apuTag = _apuManualOverride ? "Manual" : ShortModeTag(_apuProfile, "Balanced");
                string sysTag = _sysManualOverride ? "Manual" : ShortModeTag(_sysProfile, "Balanced");
                bool compactTabs = (_visibleExtraFanCount >= 2 && !_basicDashboardMode);
                string apuTxt = compactTabs ? string.Format("● {0}: {1}", priShort, apuTag) : string.Format("● {0}: {1}", priFull, apuTag);
                string sysTxt = compactTabs ? string.Format("● {0}: {1}", secShort, sysTag) : string.Format("● {0}: {1}", secFull, sysTag);
                if (_tabApuCurveBtn.Text != apuTxt) _tabApuCurveBtn.Text = apuTxt;
                if (_tabSysCurveBtn.Text != sysTxt) _tabSysCurveBtn.Text = sysTxt;
            }
            for (int e = 0; e < _tabExtraCurveBtns.Length; e++)
            {
                Button exBtn = _tabExtraCurveBtns[e];
                if (exBtn == null || e >= _visibleExtraFanCount) continue;
                int fid = 3 + e;
                string lbl = GetExtraFanShortLabel(fid);
                if (lbl.Length > 10 && _visibleExtraFanCount >= 3) lbl = lbl.Substring(0, 9).TrimEnd() + "…";
                string tag;
                if (IsReadOnlyMonitoringMode) tag = "RO";
                else if (_controller != null && _controller.IsExtraFanManual(fid)) tag = "Man";
                else tag = ShortModeTag(_controller != null ? _controller.GetExtraFanProfile(fid) : _sysProfile, "Bal");
                string txt = string.Format("● {0}: {1}", lbl, tag);
                if (exBtn.Text != txt) exBtn.Text = txt;
            }
            if (_tabLiveGraphBtn != null)
            {
                string hlTag = _highlightedMetric == 2 ? " (iGPU)"
                    : (_highlightedMetric == 6 ? " (NVMe)"
                    : (_highlightedMetric == 3 ? " (Pwr)"
                    : (_highlightedMetric == 7 ? " (RAM)"
                    : (_highlightedMetric == 4 ? " (APU)"
                    : (_highlightedMetric == 5 ? " (Sys)"
                    : (_highlightedMetric >= 10 && _highlightedMetric <= 13 ? string.Format(" ({0})", GetExtraFanShortLabel(_highlightedMetric - 7))
                    : (_highlightedMetric == 1 ? " (CPU)" : "")))))));
                string liveTxt = _showingLiveTelemetry ? ("● Live" + hlTag) : (_visibleExtraFanCount >= 3 ? "● Trend" : "● Live Trend");
                if (_tabLiveGraphBtn.Text != liveTxt) _tabLiveGraphBtn.Text = liveTxt;
            }
            if (_tabPerfGraphBtn != null)
            {
                int curFps = _lastStatus.RtssFps;
                string perfTxt = (curFps > 0) ? string.Format("● Perf: {0}", curFps) : Loc.T("Tab_LivePerf", "● Live Perf");
                if (_tabPerfGraphBtn.Text != perfTxt) _tabPerfGraphBtn.Text = perfTxt;
            }

            ThemePalette pal = CurrentPalette;
            bool isRadeon = pal.IsRadeon;
            bool isXmas = pal.IsXmas;
            bool isStandby = pal.IsStandbyOled;
            Color apuAccent = pal.Accent;
            Color sysAccent = pal.SecondaryAccent;
            Color liveAccent = isStandby
                ? pal.Accent
                : (isXmas
                    ? ((_highlightedMetric == 1 || _highlightedMetric == 3 || _highlightedMetric == 4 || _highlightedMetric == 6) ? XmasRed : XmasBlack)
                    : (_highlightedMetric == 2
                        ? (isRadeon ? Color.FromArgb(0x38, 0xBD, 0xF8) : Color.FromArgb(0x22, 0xC5, 0x5E))
                        : (_highlightedMetric == 6
                            ? (_isDarkMode ? Color.FromArgb(0x22, 0xD3, 0xEE) : Color.FromArgb(0x08, 0x91, 0xB2))
                            : (_highlightedMetric == 3
                                ? (isRadeon ? RadeonOrange : Color.FromArgb(0xF5, 0x9E, 0x0B))
                                : (_highlightedMetric == 7
                                    ? Color.FromArgb(0x81, 0x8C, 0xF8)
                                    : (_highlightedMetric == 4
                                        ? Color.FromArgb(0xC0, 0x84, 0xFC)
                                        : (_highlightedMetric == 5
                                            ? Color.FromArgb(0x2D, 0xD4, 0xBF)
                                            : apuAccent)))))));
            Color activeFg = pal.ActiveFg;
            Color liveFg = isStandby ? activeFg : (isXmas ? Color.White : ((_highlightedMetric == 2 || _highlightedMetric == 3 || _highlightedMetric == 6 || _highlightedMetric == 7) ? Color.Black : activeFg));

            bool osdActive = _showingOsdConfig;
            bool sensorsActive = !osdActive && _showingSensorsTable;
            bool perfActive = !osdActive && !sensorsActive && _showingPerfGraph;
            bool liveActive = !osdActive && !sensorsActive && !perfActive && _showingLiveTelemetry;
            bool apuActive = !osdActive && !sensorsActive && !perfActive && !liveActive && _curveCanvas.EditFanId == 1;
            bool sysActive = !osdActive && !sensorsActive && !perfActive && !liveActive && _curveCanvas.EditFanId == 2;

            if (_tabLiveGraphBtn != null)
            {
                string trendBase = Loc.T("Tab_LiveTrend", "● Live Trend");
                string trendClean = trendBase.TrimStart('•', '●', ' ');
                string liveTxt = (_liveCanvas != null && _liveCanvas.IsPoppedOut)
                    ? ("⧉ " + trendClean)
                    : (Loc.CurrentLanguageCode == "en" ? "● Live Trend" : trendBase);
                if (_tabLiveGraphBtn.Text != liveTxt) _tabLiveGraphBtn.Text = liveTxt;
                Win11VisualStyle.StylePillButton(_tabLiveGraphBtn, pal, liveActive, liveAccent, liveFg);
                Font f = liveActive ? TabFontBold : TabFontRegular;
                if (_tabLiveGraphBtn.Font != f) _tabLiveGraphBtn.Font = f;
            }
            if (_tabPerfGraphBtn != null)
            {
                string perfBase = Loc.T("Tab_LivePerf", "● Live Perf");
                string perfClean = perfBase.TrimStart('•', '●', ' ');
                string perfTxt = (_perfCanvas != null && _perfCanvas.IsPoppedOut)
                    ? ("⧉ " + perfClean)
                    : (Loc.CurrentLanguageCode == "en" ? "● Live Perf" : perfBase);
                if (_tabPerfGraphBtn.Text != perfTxt) _tabPerfGraphBtn.Text = perfTxt;
                Color perfAcc = isStandby ? pal.Accent
                    : (isXmas ? XmasRed
                    : (isRadeon ? pal.SecondaryAccent
                    : (pal.IsAfterburner ? pal.SecondaryAccent : Color.FromArgb(0x22, 0xD3, 0xEE))));
                Color perfFg = isStandby ? activeFg : ((isXmas || isRadeon) ? Color.White : Color.Black);
                Win11VisualStyle.StylePillButton(_tabPerfGraphBtn, pal, perfActive, perfAcc, perfFg);
                Font f = perfActive ? TabFontBold : TabFontRegular;
                if (_tabPerfGraphBtn.Font != f) _tabPerfGraphBtn.Font = f;
            }
            if (_tabSensorsBtn != null)
            {
                bool sensPopped = (_sensorsTable != null && _sensorsTable.IsPoppedOut);
                bool showBadge = DashboardSessionPresenter.ShouldShowSensorsNewBadge(
                    _settings != null && _settings.SensorsTabDiscovered, sensPopped, sensorsActive);
                string sensTxt;
                if (Loc.CurrentLanguageCode == "en")
                {
                    sensTxt = DashboardSessionPresenter.FormatSensorsTabLabel(sensPopped, showBadge, false);
                }
                else
                {
                    string sensBase = Loc.T("Tab_Sensors", "● Sensors");
                    string sensClean = sensBase.TrimStart('•', '●', ' ');
                    sensTxt = sensPopped ? ("⧉ " + sensClean) : sensBase;
                    if (showBadge) sensTxt += " ★";
                }
                if (_tabSensorsBtn.Text != sensTxt) _tabSensorsBtn.Text = sensTxt;
                Color sensAcc = isStandby ? pal.Accent
                    : (isXmas ? XmasRed
                    : (isRadeon ? pal.Accent
                    : (pal.IsAfterburner ? pal.Accent : Color.FromArgb(0xF5, 0x9E, 0x0B))));
                Color sensFg = isStandby ? activeFg : ((isXmas || isRadeon) ? Color.White : Color.Black);
                Win11VisualStyle.StylePillButton(_tabSensorsBtn, pal, sensorsActive, sensAcc, sensFg);
                Font f = sensorsActive ? TabFontBold : TabFontRegular;
                if (_tabSensorsBtn.Font != f) _tabSensorsBtn.Font = f;
            }
            if (_tabOsdConfigBtn != null)
            {
                string osdTxt = Loc.CurrentLanguageCode == "en" ? "● OSD Studio" : Loc.T("Tab_OsdStudio", "● OSD Studio");
                if (_tabOsdConfigBtn.Text != osdTxt) _tabOsdConfigBtn.Text = osdTxt;
            }
            Win11VisualStyle.StylePillButton(_tabApuCurveBtn, pal, apuActive, apuAccent, activeFg);
            {
                Font f = apuActive ? TabFontBold : TabFontRegular;
                if (_tabApuCurveBtn.Font != f) _tabApuCurveBtn.Font = f;
            }
            Win11VisualStyle.StylePillButton(_tabSysCurveBtn, pal, sysActive, sysAccent, activeFg);
            {
                Font f = sysActive ? TabFontBold : TabFontRegular;
                if (_tabSysCurveBtn.Font != f) _tabSysCurveBtn.Font = f;
            }
            for (int e = 0; e < _tabExtraCurveBtns.Length; e++)
            {
                Button exBtn = _tabExtraCurveBtns[e];
                if (exBtn == null || !exBtn.Visible) continue;
                bool exActive = !osdActive && !sensorsActive && !perfActive && !liveActive && _curveCanvas.EditFanId == (3 + e);
                Color exAcc = isStandby ? pal.SecondaryAccent : TelemetryTileControl.ResolveSeriesColor(10 + e, pal);
                Color exFg = (pal.IsAfterburner || isStandby) ? Color.Black : Color.White;
                Win11VisualStyle.StylePillButton(exBtn, pal, exActive, exAcc, exFg);
                Font f = exActive ? TabFontBold : TabFontRegular;
                if (exBtn.Font != f) exBtn.Font = f;
            }
            if (_tabOsdConfigBtn != null)
            {
                Win11VisualStyle.StylePillButton(_tabOsdConfigBtn, pal, osdActive, isRadeon ? RadeonAccent : apuAccent, activeFg);
                Font f = osdActive ? TabFontBold : TabFontRegular;
                if (_tabOsdConfigBtn.Font != f) _tabOsdConfigBtn.Font = f;
            }
        }


        private void UpdateCurveHint()
        {
            if (_curveHintLabel == null || _curveCanvas == null) return;
            string nextHint;
            if (_showingOsdConfig)
            {
                if (!_demoMode && !_lastStatus.RadeonFeaturesAvailable)
                    nextHint = "OSD Overlay Studio — ℹ No AMD display driver detected: Radeon iGPU sensors & OSD feature pills are unavailable";
                else if (!_demoMode && _lastStatus.RadeonFeaturesAvailable && !_lastStatus.RadeonAdrenalinInstalled)
                    nextHint = "OSD Overlay Studio — ℹ AMD Minimal/Driver-Only install: FreeSync & iGPU sensors work, but RIS/AFMF/per-game FSR pills need Adrenalin";
                else
                    nextHint = "OSD Overlay Studio — configure live graphs, placement, opacity and telemetry metrics";
            }
            else if (_showingSensorsTable)
            {
                nextHint = "Live Hardware Sensors (HWiNFO64 Style) — switch Simple/Full, filter by keyword, click headers to collapse, or Pop Out to a standalone window";
            }
            else if (_showingPerfGraph)
            {
                int curFps = _lastStatus.RtssFps;
                double curFt = _lastStatus.RtssFrametimeMs > 0 ? _lastStatus.RtssFrametimeMs : (curFps > 0 ? (1000.0 / curFps) : 0.0);
                string game = CapFrameXOverlayForm.FormatGameName(_lastStatus.RtssProcessName);
                string gameTag = !string.IsNullOrEmpty(game) ? ("🎮 " + game) : (_lastStatus.RtssRunning ? "RTSS Active (Desktop / Idle)" : "RTSS Standby");
                nextHint = string.Format("Live Performance Analysis — {0} • {1} FPS • {2:0.0} ms frametime — hover to scrub timeline, right-click to export PNG",
                    gameTag, curFps > 0 ? curFps.ToString() : "--", curFt);
            }
            else if (_showingLiveTelemetry)
            {
                string hlName = _highlightedMetric == 2 ? "iGPU Temp"
                    : (_highlightedMetric == 7 ? "RAM"
                    : (_highlightedMetric == 8 ? "Infinity Fabric (FCLK)"
                    : (_highlightedMetric == 6 ? "NVMe Temp"
                    : (_highlightedMetric == 3 ? "APU Power"
                    : (_highlightedMetric == 9 ? "Chassis Ambient Temp"
                    : (_highlightedMetric == 4 ? (PrimaryFanDisplayName + " Speed")
                    : (_highlightedMetric == 5 ? (SecondaryFanDisplayName + " Speed")
                    : (_highlightedMetric >= 10 && _highlightedMetric <= 13 ? (GetExtraFanShortLabel(_highlightedMetric - 7) + " Speed")
                    : (_highlightedMetric == 14 ? "GPU Fan Speed" : "CPU Temp")))))))));
                nextHint = string.Format("Spotlighting {0} — click pills to toggle • Shift+click to solo • Space/P = Pause • right-click for PNG export", hlName);
            }
            else if (_biosAutoControlActive)
            {
                nextHint = "BIOS Auto active — motherboard BIOS is controlling fans (click any mode, custom curve, or slider to resume MiniFanControl)";
            }
            else
            {
                FanCurveProfile prof = GetSelectedTabProfile();
                string whichFan = _curveCanvas.EditFanId >= 3 ? GetExtraFanShortLabel(_curveCanvas.EditFanId) : (_curveCanvas.EditSysFan ? SecondaryFanDisplayName : PrimaryFanDisplayName);
                if (prof.IsBuiltIn)
                {
                    nextHint = string.Format("{0}: '{1}' — drag points to customize (Shift = 5°/5% snap • PgUp/PgDn + Arrows = nudge)", whichFan, prof.Name);
                }
                else
                {
                    nextHint = string.Format("Editing {0} curve '{1}' — Shift = 5°/5% snap • Ctrl+Z = undo • PgUp/PgDn + Arrows = nudge", whichFan, prof.Name);
                }
            }
            if (_curveHintLabel.Text != nextHint) _curveHintLabel.Text = nextHint;
        }

        private void UpdateCalibrationBadge()
        {
            if (_fan1Slider != null) _fan1Slider.FloorThreshold = FanCurveProfile.ApuMinSpinPct;
            if (_fan2Slider != null) _fan2Slider.FloorThreshold = FanCurveProfile.SysMinSpinPct;
            for (int e = 0; e < _extraFanSliders.Length; e++)
            {
                if (_extraFanSliders[e] != null)
                    _extraFanSliders[e].FloorThreshold = FanCurveProfile.GetMinSpinPct(3 + e);
            }
            if (_calibBadgeLabel == null) return;
            ThemePalette pal = CurrentPalette;
            _calibBadgeLabel.BackColor = pal.Bg;
            if (IsReadOnlyMonitoringMode)
            {
                _calibBadgeLabel.Text = Loc.T("Badge_ReadOnlyMonitoring", "👁️ Safe Read-Only Monitoring (Fan writes disabled)");
                _calibBadgeLabel.ForeColor = pal.TextDim;
                return;
            }
            bool isCalibrated, isStale;
            _calibBadgeLabel.Text = FanCurveProfile.FormatCalibrationStatusBadge(_hasDualFans, out isCalibrated, out isStale);
            if (!isCalibrated)
            {
                _calibBadgeLabel.ForeColor = pal.TextDim;
            }
            else if (isStale)
            {
                _calibBadgeLabel.ForeColor = pal.Warning;
            }
            else
            {
                _calibBadgeLabel.ForeColor = pal.Success;
            }
        }


        private void UpdateModeButtonStyles(int activeCode)
        {
            _lastSelectedModeCode = activeCode;
            ThemePalette pal = CurrentPalette;
            int editFanId = _curveCanvas != null ? _curveCanvas.EditFanId : 1;
            Color accent = editFanId >= 3
                ? TelemetryTileControl.ResolveSeriesColor(10 + (editFanId - 3), pal)
                : (editFanId == 2 ? pal.SecondaryAccent : pal.Accent);

            FanCurveProfile tabProf = GetSelectedTabProfile();
            bool tabManual = editFanId >= 3
                ? (_controller != null && _controller.IsExtraFanManual(editFanId))
                : (editFanId == 2 ? _sysManualOverride : _apuManualOverride);
            bool biosAuto = _biosAutoControlActive;

            for (int i = 0; i < _modeButtons.Length; i++)
            {
                if (_modeButtons[i] == null) continue;
                bool isSelected = (!biosAuto && !tabManual && tabProf != null && tabProf.IsBuiltIn && tabProf.BuiltInCode == i);
                Win11VisualStyle.StylePillButton(_modeButtons[i], pal, isSelected, accent, pal.ActiveFg);
                Font f = isSelected ? ModeFontBold : ModeFontRegular;
                if (_modeButtons[i].Font != f) _modeButtons[i].Font = f;
            }

            if (_activateCustomBtn != null)
            {
                bool customActive = (!biosAuto && !tabManual && tabProf != null && !tabProf.IsBuiltIn);
                Win11VisualStyle.StylePillButton(_activateCustomBtn, pal, customActive, accent, pal.ActiveFg);
            }

            if (_allAutoBtn != null)
            {
                string autoLbl = biosAuto
                    ? Loc.T("Btn_BiosAuto", "✓ BIOS Auto")
                    : Loc.T("Btn_ResetAuto", "Reset Auto");
                if (_allAutoBtn.Text != autoLbl) _allAutoBtn.Text = autoLbl;
                if (biosAuto)
                {
                    Win11VisualStyle.StylePillButton(_allAutoBtn, pal, true, pal.Success, pal.ActiveFg);
                }
                else
                {
                    Win11VisualStyle.StyleModernButton(_allAutoBtn, pal.Surface2, pal.Text, pal.Border, pal.IsDark);
                }
            }
        }

        private static readonly Font BiosModeFontBold = new Font("Segoe UI", 8.0f, FontStyle.Bold);
        private static readonly Font BiosModeFontRegular = new Font("Segoe UI", 8.0f, FontStyle.Regular);
        private bool _lastPowerBarIsWinMode = false;

        private bool IsUsingWindowsPowerMode()
        {
            return (!_demoMode && _hw != null && _hw.IsSuperIoControlled && WindowsPowerMode.IsSupported());
        }

        private static string GetPowerBarTooltip(bool usesWinPower)
        {
            if (usesWinPower)
            {
                return "Windows Power Mode (Synced with Windows Settings → System → Power mode)\r\n" +
                       "• 🌙 Silent (Best Power Efficiency)  |  ⚖ Balanced  |  ⚡ Perf (Best Performance)\r\n" +
                       "• Safely adjusts AMD Ryzen boost & power behavior via Windows / AMD PPM kernel driver.\r\n" +
                       "• Adapts ✨ Auto-Tuned fan curves automatically; leaves Custom Curves & 🔒 presets untouched.";
            }
            return "BIOS Power Mode (EC 0x31/0x32) — Live APU TDP Preset!\r\n" +
                   "• 🌙 Silent (~35W)  |  ⚖ Balanced (~48W)  |  ⚡ Perf (~60W+ Peak)\r\n" +
                   "• When ✨ Auto-Tuned is active, switching BIOS Power also adapts your Auto-Tuned fan knee automatically.\r\n" +
                   "• When using a manual Custom Curve or 🔒 preset, switching BIOS Power changes TDP without replacing your curve.";
        }

        private void RefreshPowerBarCapabilityUi()
        {
            if (_biosPowerLabel == null) return;
            bool readOnlyMonitor = IsReadOnlyMonitoringMode;
            bool usesWinPower = !readOnlyMonitor && IsUsingWindowsPowerMode();
            bool shouldShow = !readOnlyMonitor && (_demoMode || _hw == null || !_hw.IsSuperIoControlled || usesWinPower);
            int titleLabelW = 678;
            int subLabelW = shouldShow ? 620 : 678;
            if (_hwBadgeLabel != null && _hwBadgeLabel.Width != titleLabelW)
                _hwBadgeLabel.Size = new Size(titleLabelW, _hwBadgeLabel.Height);
            if (_hwSubLabel != null && _hwSubLabel.Width != subLabelW)
                _hwSubLabel.Size = new Size(subLabelW, _hwSubLabel.Height);

            if (_biosPowerLabel.Visible != shouldShow || _lastPowerBarIsWinMode != usesWinPower)
            {
                _lastPowerBarIsWinMode = usesWinPower;
                _biosPowerLabel.Visible = shouldShow;
                _biosPowerLabel.Text = usesWinPower ? "Power:" : "BIOS:";
                string tip = GetPowerBarTooltip(usesWinPower);
                if (_uiToolTip != null) _uiToolTip.SetToolTip(_biosPowerLabel, tip);
                for (int i = 0; i < _biosModeButtons.Length; i++)
                {
                    if (_biosModeButtons[i] != null)
                    {
                        _biosModeButtons[i].Visible = shouldShow;
                        if (_uiToolTip != null) _uiToolTip.SetToolTip(_biosModeButtons[i], tip);
                    }
                }
            }
        }

        private void UpdateBiosPowerModeStyles(int activeCode)
        {
            RefreshPowerBarCapabilityUi();
            if (activeCode >= 0 && activeCode <= 2)
                _lastActiveBiosModeCode = activeCode;

            ThemePalette pal = CurrentPalette;
            for (int i = 0; i < _biosModeButtons.Length; i++)
            {
                Button b = _biosModeButtons[i];
                if (b == null) continue;
                bool isActive = (i == _lastActiveBiosModeCode);
                Win11VisualStyle.StylePillButton(b, pal, isActive);
                Font targetFont = isActive ? BiosModeFontBold : BiosModeFontRegular;
                if (b.Font != targetFont)
                    b.Font = targetFont;
            }
        }

        private void ApplyBiosPowerMode(int code)
        {
            if (code < 0 || code > 2) return;
            if (_calibrationRunning)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = Loc.T("Status_CalibLockPowerMode", "↻ Fan calibration running — power mode writes are locked until the sweep finishes");
                return;
            }
            bool usesWinPower = IsUsingWindowsPowerMode();
            string[] ecNames = { "Balanced (~48W)", "Performance (~60W+)", "Silent (~35W)" };
            try
            {
                bool ok = usesWinPower
                    ? WindowsPowerMode.SetModeCode(code)
                    : (_controller != null && _controller.SetBiosPowerMode(code));

                if (!ok)
                {
                    if (_errorBanner != null)
                    {
                        _errorBanner.Text = usesWinPower
                            ? "⚠ Windows Power Mode could not be changed (ensure Windows Power Plan is set to Balanced)."
                            : "⚠ BIOS Power Mode change was not accepted by hardware EC.";
                        _errorBanner.Visible = true;
                    }
                    return;
                }

                UpdateBiosPowerModeStyles(code);
                RebuildTrayContextMenus();

                // If Auto-Tuned is active on any fan, adapt its TDP knee automatically for the new Power Mode
                // while leaving hand-edited custom curves and protected reference presets untouched.
                FanCurveProfile autoTuned = FindAutoTunedProfile();
                if (autoTuned != null && (_apuProfile == autoTuned || _sysProfile == autoTuned || IsAnyExtraFanUsingProfile(autoTuned)))
                {
                    string summary;
                    bool isDesk = IsDesktopThermalPlatform(_lastStatus) || (!_demoMode && MotherboardSuperIoCatalog.IsDesktopMotherboardVendor(_sysInfo));
                    FanCurveProfile adapted = FanCurveProfile.SynthesizeAutoTunedCurve(_lastStatus, _sessionStats, out summary, code, isDesk);
                    autoTuned.Name = adapted.Name;
                    autoTuned.ApuPoints = FanCurveProfile.ClonePoints(adapted.ApuPoints);
                    autoTuned.SysPoints = FanCurveProfile.ClonePoints(adapted.SysPoints);
                    for (int fid = 3; fid <= 6; fid++)
                    {
                        if ((_controller != null && _controller.GetExtraFanProfile(fid) == autoTuned) ||
                            (autoTuned.ExtraPoints != null && (fid - 3) < autoTuned.ExtraPoints.Length && autoTuned.ExtraPoints[fid - 3] != null))
                            autoTuned.SetPointsForFan(fid, FanCurveProfile.BuildExtraAutoTunedPoints(adapted.SysPoints, fid));
                    }
                    if (_controller != null) _controller.InvalidateAppliedCache();
                    PopulateCustomCombo();
                    UpdateCurveTabStyles();
                    if (_curveCanvas != null) _curveCanvas.Invalidate();
                    if (_curveHintLabel != null) _curveHintLabel.Text = summary;
                }

                SaveSettings();
                string label = usesWinPower
                    ? ("Windows Power Mode → " + WindowsPowerMode.GetModeDisplayName(code))
                    : ("BIOS Power Mode → " + ecNames[code]);
                StartRampIndication(label, 0);
            }
            catch (Exception ex)
            {
                _errorBanner.Text = "⚠ " + ex.Message;
                _errorBanner.Visible = true;
            }
        }

    }
}
