using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MiniFanControl
{
    public class FanCalibrationDialog : Form
    {
        public FanCalibrationResult Result { get; private set; }
        public bool IsCalibrationRunning { get { return _isRunning; } }
        public event Action<FanCalibrationResult> CalibrationApplied;

        private readonly HardwareBackend _hw;
        private readonly DemoBackend _demo;
        private readonly bool _demoMode;
        private readonly Action<FanCalibrationProgress> _hostProgressCallback;
        private readonly Func<FanStatus> _liveStatusProvider;
        private readonly Action<bool> _calibrationActiveCallback;
        private readonly ThemePalette _palette;

        private RadioButton _threePassRb;
        private RadioButton _onePassRb;
        private ComboBox _targetFanCombo;
        private readonly List<int> _targetFanIds = new List<int>();
        private Label _phaseLabel;
        private Label _liveTelemetryLabel;
        private ProgressBar _progressBar;
        private TextBox _logBox;
        private Button _startBtn;
        private Button _cancelBtn;
        private Button _applyBtn;
        private System.Windows.Forms.Timer _preFlightTimer;

        private volatile bool _isRunning;
        private volatile bool _cancelRequested;
        private bool _activeNotified;
        private bool _appliedEmitted;
        private Thread _workerThread;

        public FanCalibrationDialog(
            bool darkMode,
            HardwareBackend hw,
            DemoBackend demo,
            bool demoMode,
            Action<FanCalibrationProgress> hostProgressCallback,
            ThemePreference themePref = ThemePreference.System,
            Func<FanStatus> liveStatusProvider = null,
            Action<bool> calibrationActiveCallback = null)
        {
            _hw = hw;
            _demo = demo;
            _demoMode = demoMode;
            _hostProgressCallback = hostProgressCallback;
            _liveStatusProvider = liveStatusProvider;
            _calibrationActiveCallback = calibrationActiveCallback;
            _palette = ThemePalette.Resolve(themePref, darkMode);

            Text = Loc.T("Calib_Title", "MiniFanControl — Real-Time Fan Calibration");
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(820, 560);
            MinimumSize = new Size(720, 520);
            BackColor = _palette.Bg;
            ForeColor = _palette.Text;
            Font = new Font("Segoe UI", 9.0f, FontStyle.Regular);

            Color surface = _palette.Surface;
            Color accent  = _palette.Accent;
            Color dimFg   = _palette.TextDim;
            int innerW = 792;
            bool isDesktopCpuFan = (!_demoMode && _hw != null && _hw.IsActiveSuperIoNuvoton);

            string lastCalInfo = string.IsNullOrEmpty(FanCurveProfile.LastCalibratedDate)
                ? Loc.T("Calib_NeverCalibrated", "Current Status: Never calibrated (using default 30% minimum spin floor).")
                : string.Format(Loc.T("Calib_LastCalibrated", "Last Calibrated: {0}  •  Saved Floor: {5} {1}% ({2} RPM) / Sys {3}% ({4} RPM)"),
                    FanCurveProfile.LastCalibratedDate,
                    FanCurveProfile.ApuMinSpinPct, FanCurveProfile.ApuMaxRpm,
                    FanCurveProfile.SysMinSpinPct, FanCurveProfile.SysMaxRpm,
                    isDesktopCpuFan ? "CPU" : "APU");

            Label introLbl = new Label
            {
                Text = lastCalInfo + "\r\n" + Loc.T("Calib_IntroDetail", "Waits for full 0 RPM coast-down (up to 35s from 100%) and 5.0s+ stabilization per step (+2% margin)."),
                Location = new Point(14, 10),
                Size = new Size(innerW, 34),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = dimFg,
                UseMnemonic = false
            };
            Controls.Add(introLbl);

            // Prominent 0-RPM & Idle-System Safety Callout Banner
            Color warnBg = _palette.IsDark ? Color.FromArgb(0x2B, 0x1F, 0x0E) : Color.FromArgb(0xFF, 0xFB, 0xEB);
            Color warnBorder = _palette.IsDark ? Color.FromArgb(0xB4, 0x53, 0x09) : Color.FromArgb(0xF5, 0x9E, 0x0B);
            Color warnHeaderFg = _palette.IsDark ? Color.FromArgb(0xFB, 0xBF, 0x24) : Color.FromArgb(0x9A, 0x34, 0x12);
            Color warnBodyFg = _palette.IsDark ? Color.FromArgb(0xFD, 0xE6, 0x8A) : Color.FromArgb(0x78, 0x35, 0x0F);

            DoubleBufferedPanel safetyPanel = new DoubleBufferedPanel
            {
                Location = new Point(14, 48),
                Size = new Size(innerW, 54),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = warnBg
            };
            safetyPanel.Paint += (s, e) =>
            {
                Win11VisualStyle.DrawRoundedCardBorder(e.Graphics, safetyPanel.ClientRectangle, warnBorder, 8, 1.0f);
            };
            safetyPanel.Resize += (s, e) => safetyPanel.Invalidate();
            Controls.Add(safetyPanel);

            Label safetyTitle = new Label
            {
                Text = Loc.T("Calib_SafetyTitle", "⚠ Fans Will Briefly Drop to 0 RPM — Run Only When Idle"),
                Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
                ForeColor = warnHeaderFg,
                Location = new Point(12, 6),
                Size = new Size(innerW - 24, 18),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                UseMnemonic = false
            };
            safetyPanel.Controls.Add(safetyTitle);

            Label safetyBody = new Label
            {
                Text = Loc.T("Calib_SafetyBody", "Close games and heavy workloads first (CPU ≥88°C, NVMe ≥78°C, HDD ≥55°C auto-abort). Or pick one fan below to keep other fans cooling."),
                Font = new Font("Segoe UI", 8.0f, FontStyle.Regular),
                ForeColor = warnBodyFg,
                Location = new Point(12, 24),
                Size = new Size(innerW - 24, 26),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                UseMnemonic = false
            };
            safetyPanel.Controls.Add(safetyBody);

            _threePassRb = new RadioButton
            {
                Text = Loc.T("Calib_ThreePass", "3-Pass Verification (Recommended — 3× min-spin check)"),
                Location = new Point(16, 108),
                Size = new Size(382, 22),
                Checked = true,
                ForeColor = _palette.Text,
                BackColor = _palette.Bg,
                Font = new Font("Segoe UI", 8.75f, FontStyle.Bold)
            };
            Controls.Add(_threePassRb);

            _onePassRb = new RadioButton
            {
                Text = Loc.T("Calib_OnePass", "1-Pass Standard"),
                Location = new Point(404, 108),
                Size = new Size(138, 22),
                ForeColor = _palette.Text,
                BackColor = _palette.Bg,
                Checked = false
            };
            Controls.Add(_onePassRb);

            Label targetLbl = new Label
            {
                Text = Loc.T("Calib_TargetFan", "Target Fan:"),
                Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
                ForeColor = _palette.Text,
                Location = new Point(14, 138),
                Size = new Size(76, 22),
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false
            };
            Controls.Add(targetLbl);

            _targetFanCombo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 8.75f, FontStyle.Regular),
                Location = new Point(92, 136),
                Size = new Size(innerW - 78, 24),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            Win11VisualStyle.EnableThemedComboBox(_targetFanCombo, () => _palette);
            Win11VisualStyle.ApplyDarkComboTheme(_targetFanCombo, _palette);
            PopulateTargetFanChoices();
            Controls.Add(_targetFanCombo);

            _phaseLabel = new Label
            {
                Text = Loc.T("Calib_Ready", "Ready — Close heavy apps, then click 'Start Calibration'"),
                Font = new Font("Segoe UI", 9.25f, FontStyle.Bold),
                ForeColor = accent,
                Location = new Point(14, 166),
                Size = new Size(innerW, 20),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                UseMnemonic = false
            };
            Controls.Add(_phaseLabel);

            _progressBar = new ProgressBar
            {
                Location = new Point(14, 190),
                Size = new Size(innerW, 18),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Minimum = 0,
                Maximum = 100,
                Value = 0
            };
            Controls.Add(_progressBar);

            _liveTelemetryLabel = new Label
            {
                Text = isDesktopCpuFan
                    ? Loc.T("Calib_LiveInitCpu", "Live Telemetry: CPU Fan: -- RPM  |  Sys Fan: -- RPM  |  CPU: --°C  |  Power: --W")
                    : Loc.T("Calib_LiveInitApu", "Live Telemetry: APU Fan: -- RPM  |  Sys Fan: -- RPM  |  CPU: --°C  |  Power: --W"),
                Font = new Font("Consolas", 9.0f, FontStyle.Bold),
                BackColor = surface,
                ForeColor = _palette.IsDark ? _palette.SecondaryAccent : _palette.Text,
                BorderStyle = BorderStyle.FixedSingle,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(6, 0, 0, 0),
                Location = new Point(14, 214),
                Size = new Size(innerW, 26),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                UseMnemonic = false
            };
            Controls.Add(_liveTelemetryLabel);

            _logBox = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 8.5f, FontStyle.Regular),
                BackColor = _palette.TileBg,
                ForeColor = _palette.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(14, 246),
                Size = new Size(innerW, 258),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Text = Loc.T("Calib_LogIntro",
                       "Before starting: Ensure your PC / NAS is idle (close games, scrubs & heavy tasks).\r\n" +
                       "• Tip: Pick a single fan in 'Target Fan' to calibrate one fan while other fans keep cooling.\r\n" +
                       "• Phase 1: Commands stop PWM (0% Super I/O / 1% EC) until rotors stop or settle at hardware floor.\r\n" +
                       "• Phase 2: Full curve sweep (5%..100%) with stabilization settle for desktop PWM & NAS fans.\r\n" +
                       "• Thermal Aborts: CPU >=88°C, NVMe >=78°C, or SATA HDD >=55°C immediately force 100% cooling.\r\n")
            };
            Win11VisualStyle.ApplyDarkExplorerTheme(_logBox, _palette.IsDark);
            Controls.Add(_logBox);

            _startBtn = new Button
            {
                Text = Loc.T("Calib_StartBtn", "▶ Start Calibration"),
                Font = new Font("Segoe UI", 9.0f, FontStyle.Bold),
                Location = new Point(14, 516),
                Size = new Size(168, 30),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                Cursor = Cursors.Hand
            };
            Win11VisualStyle.StylePillButton(_startBtn, _palette, true);
            _startBtn.Click += (s, e) => ConfirmAndStartCalibration();
            Controls.Add(_startBtn);

            _cancelBtn = new Button
            {
                Text = Loc.T("Calib_StopCancelBtn", "Stop / Cancel"),
                Location = new Point(190, 516),
                Size = new Size(126, 30),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                Cursor = Cursors.Hand
            };
            Win11VisualStyle.StyleModernButton(_cancelBtn, _palette.Surface2, _palette.Text, _palette.Border, _palette.IsDark);
            _cancelBtn.Click += (s, e) =>
            {
                if (_isRunning)
                {
                    _cancelRequested = true;
                    _phaseLabel.ForeColor = _palette.Accent;
                    _phaseLabel.Text = Loc.T("Calib_Stopping", "Stopping calibration and restoring Auto mode...");
                }
                else
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                }
            };
            Controls.Add(_cancelBtn);

            _applyBtn = new Button
            {
                Text = Loc.T("Calib_ApplyBtn", "✓ Apply & Save Calibration"),
                UseMnemonic = false,
                Font = new Font("Segoe UI", 9.0f, FontStyle.Bold),
                Location = new Point(14 + innerW - 188, 516),
                Size = new Size(188, 30),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                Enabled = false,
                Cursor = Cursors.Hand
            };
            Win11VisualStyle.StylePillButton(_applyBtn, _palette, true, _palette.Success, _palette.IsXmas ? Color.White : Color.Black);
            _applyBtn.Click += (s, e) =>
            {
                if (!_appliedEmitted && Result != null && !Result.WasCanceled && !Result.WasThermalAborted)
                {
                    _appliedEmitted = true;
                    if (CalibrationApplied != null)
                        CalibrationApplied(Result);
                }
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(_applyBtn);

            RefreshPreFlightTelemetry();
            if (_liveStatusProvider != null || _demoMode)
            {
                _preFlightTimer = new System.Windows.Forms.Timer { Interval = 1500 };
                _preFlightTimer.Tick += (s, e) =>
                {
                    if (!_isRunning)
                        RefreshPreFlightTelemetry();
                };
                _preFlightTimer.Start();
            }
            FormClosing += OnDialogClosing;
            DpiScaler.Attach(this);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _preFlightTimer != null)
            {
                _preFlightTimer.Stop();
                _preFlightTimer.Dispose();
                _preFlightTimer = null;
            }
            base.Dispose(disposing);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_palette != null)
            {
                Win11VisualStyle.ApplyWindowFrame(this, _palette.IsDark, _palette.Bg, _palette.Text, _palette.WindowBorder);
            }
        }

        internal FanStatus SampleCurrentStatusNonBlocking()
        {
            // Never invoke live hardware EC/Super I/O reads synchronously on the WinForms UI thread;
            // consume the cached HardwareWorker snapshot via _liveStatusProvider (or DemoBackend in demo mode).
            try
            {
                if (_liveStatusProvider != null)
                    return _liveStatusProvider();
                if (_demoMode && _demo != null)
                    return _demo.GetStatus();
            }
            catch (Exception ex)
            {
                WatchdogSupervisor.LogWatchdogEvent("Pre-flight status read failed: " + ex.Message);
            }
            return new FanStatus();
        }

        private void RefreshPreFlightTelemetry()
        {
            if (IsDisposed || _isRunning) return;

            FanStatus st = SampleCurrentStatusNonBlocking();
            if (st.CpuTemp > 0 || st.Fan1Rpm > 0 || st.Fan2Rpm > 0)
            {
                string f1Tag = (!_demoMode && _hw != null && _hw.IsActiveSuperIoNuvoton) ? "CPU Fan" : "APU Fan";
                string telem = string.Format(
                    Loc.T("Calib_LivePreFlight", "Live: {4}: {0,4} RPM | Sys Fan: {1,4} RPM | CPU: {2}°C | Power: {3}W"),
                    st.Fan1Rpm, st.Fan2Rpm, st.CpuTemp, st.ApuPowerWatts, f1Tag);
                if (_liveTelemetryLabel.Text != telem)
                    _liveTelemetryLabel.Text = telem;
            }

            string summary;
            bool heavy = FanCalibrationResult.EvaluateTuningLoadAdvisory(st, out summary);
            string phaseTxt;
            Color phaseFg;
            if (heavy)
            {
                phaseFg = _palette.IsDark ? Color.FromArgb(0xFB, 0x92, 0x3C) : Color.FromArgb(0xC2, 0x41, 0x0C);
                phaseTxt = string.Format(Loc.T("Calib_LoadWarning", "⚠ Active load detected ({0}) — let PC idle before calibrating"), summary);
            }
            else if (st.CpuTemp > 0)
            {
                phaseFg = _palette.Accent;
                phaseTxt = string.Format(Loc.T("Calib_IdleOk", "✓ Idle check OK ({0}) — click 'Start Calibration' when ready"), summary);
            }
            else
            {
                return;
            }
            if (_phaseLabel.ForeColor.ToArgb() != phaseFg.ToArgb()) _phaseLabel.ForeColor = phaseFg;
            if (_phaseLabel.Text != phaseTxt) _phaseLabel.Text = phaseTxt;
        }

        private void ConfirmAndStartCalibration()
        {
            if (_isRunning) return;

            FanStatus st = SampleCurrentStatusNonBlocking();
            string loadSummary;
            bool isHeavyLoad = FanCalibrationResult.EvaluateTuningLoadAdvisory(st, out loadSummary);

            if (isHeavyLoad)
            {
                DialogResult warnDr = MessageBox.Show(
                    this,
                    string.Format(Loc.T("Calib_ConfirmHeavyBody",
                        "Active workload or elevated temperature detected ({0}).\n\n" +
                        "During calibration, your fans will drop to 0 RPM for a short while (up to 35s per pass) to measure their exact spin-up floor. " +
                        "Running calibration under heavy load can cause rapid heat buildup or trigger an 88°C thermal safety abort.\n\n" +
                        "It is safer and preferred to close games, benchmarks, or background workloads and let the PC idle first.\n\n" +
                        "Do you still want to start fan calibration right now?"), loadSummary),
                    Loc.T("Calib_ConfirmHeavyTitle", "MiniFanControl — Heavy Load Detected (0 RPM Phase)"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (warnDr != DialogResult.Yes)
                {
                    RefreshPreFlightTelemetry();
                    return;
                }
            }
            else
            {
                DialogResult confirmDr = MessageBox.Show(
                    this,
                    Loc.T("Calib_ConfirmNormalBody",
                        "During calibration, your fans will drop to 0 RPM for a short while at the start of each pass to measure their exact motor spin-up floor, then sweep up to 100%.\n\n" +
                        "• Make sure no games, benchmarks, or heavy tasks are running.\n" +
                        "• Automatic 88°C thermal safety abort remains active throughout.\n\n" +
                        "Start fan calibration now?"),
                    Loc.T("Calib_ConfirmNormalTitle", "MiniFanControl — Fan Calibration Notice (0 RPM Phase)"),
                    MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Information,
                    MessageBoxDefaultButton.Button1);
                if (confirmDr != DialogResult.OK)
                    return;
            }

            StartCalibrationAsync();
        }

        private void NotifyCalibrationActive(bool active)
        {
            if (_activeNotified == active) return;
            _activeNotified = active;
            if (_calibrationActiveCallback != null)
            {
                try { _calibrationActiveCallback(active); }
                catch (Exception ex)
                {
                    WatchdogSupervisor.LogWatchdogEvent((active ? "Calibration pre-start" : "Calibration post-finish") + " hook error: " + ex.Message);
                }
            }
        }

        public void RequestStopAndWait(int joinTimeoutMs = 1500)
        {
            if (_isRunning)
            {
                _cancelRequested = true;
                Thread wt = _workerThread;
                if (wt != null && wt.IsAlive)
                {
                    try { wt.Join(Math.Max(100, joinTimeoutMs)); } catch { }
                }
                _isRunning = false;
            }
            NotifyCalibrationActive(false);
        }

        private void PopulateTargetFanChoices()
        {
            _targetFanIds.Clear();
            _targetFanCombo.Items.Clear();

            FanChannelDescriptor[] channels = null;
            if (_demoMode && _demo != null && _demo.SimulatedFanCount > 2)
                channels = _demo.GetSimulatedFanChannels();
            else if (!_demoMode && _hw != null && _hw.Profile != null && (_hw.Profile.FanCount > 2 || _hw.Profile.HasExplicitSuperIoChannelMap()))
                channels = _hw.Profile.GetEffectiveFanChannels();

            FanChannelDescriptor ch1 = (channels != null) ? Array.Find(channels, c => c != null && c.FanId == 1) : null;
            FanChannelDescriptor ch2 = (channels != null) ? Array.Find(channels, c => c != null && c.FanId == 2) : null;
            bool fan1Writable = (ch1 == null || ch1.IsWritable);
            bool fan2Writable = (ch2 == null || ch2.IsWritable);

            int writableTachCount = 0;
            if (channels != null)
            {
                for (int i = 0; i < channels.Length; i++)
                {
                    if (channels[i] != null && channels[i].IsWritable && channels[i].HasTachometer)
                        writableTachCount++;
                }
            }
            else
            {
                writableTachCount = 2;
            }

            _targetFanCombo.Items.Add(string.Format(Loc.T("Calib_TargetAll", "All Writable Tach Fans ({0} channels — Full System Sweep)"), Math.Max(1, writableTachCount)));
            _targetFanIds.Add(0);

            string targetFanFmt = Loc.T("Calib_TargetFanN", "Fan {0} Only — {1} (keeps other fans cooling)");
            if (fan1Writable)
            {
                string f1Lbl = (ch1 != null && !string.IsNullOrEmpty(ch1.Label)) ? ch1.Label : "APU / CPU Fan";
                _targetFanCombo.Items.Add(string.Format(targetFanFmt, 1, f1Lbl));
                _targetFanIds.Add(1);
            }
            if (fan2Writable)
            {
                string f2Lbl = (ch2 != null && !string.IsNullOrEmpty(ch2.Label)) ? ch2.Label : "Sys / RAM Fan";
                _targetFanCombo.Items.Add(string.Format(targetFanFmt, 2, f2Lbl));
                _targetFanIds.Add(2);
            }

            if (channels != null)
            {
                for (int i = 0; i < channels.Length; i++)
                {
                    FanChannelDescriptor ch = channels[i];
                    if (ch == null || ch.FanId < 3 || !ch.IsWritable) continue;
                    string lbl = !string.IsNullOrEmpty(ch.Label) ? ch.Label : ("Fan " + ch.FanId);
                    if (!ch.HasTachometer) continue; // PWM-only channels have no tach to sweep individually
                    _targetFanCombo.Items.Add(string.Format(targetFanFmt, ch.FanId, lbl));
                    _targetFanIds.Add(ch.FanId);
                }
            }

            _targetFanCombo.SelectedIndex = 0;
        }

        private int GetSelectedTargetFanId()
        {
            if (_targetFanCombo == null) return 0;
            int idx = _targetFanCombo.SelectedIndex;
            return (idx >= 0 && idx < _targetFanIds.Count) ? _targetFanIds[idx] : 0;
        }

        private void StartCalibrationAsync()
        {
            if (_isRunning) return;
            _isRunning = true;
            _cancelRequested = false;
            _appliedEmitted = false;
            Result = null;
            if (_preFlightTimer != null) _preFlightTimer.Stop();

            NotifyCalibrationActive(true);

            _phaseLabel.ForeColor = _palette.Accent;
            _startBtn.Enabled = false;
            _applyBtn.Enabled = false;
            _threePassRb.Enabled = false;
            _onePassRb.Enabled = false;
            if (_targetFanCombo != null) _targetFanCombo.Enabled = false;
            _cancelBtn.Text = Loc.T("Calib_StopBtn", "Stop Calibration");
            _progressBar.Value = 0;
            _logBox.Clear();

            int passes = _threePassRb.Checked ? 3 : 1;
            int stepDelayMs = _demoMode ? 350 : 5000; // 5-second stabilization wait before fan measurement
            int targetFanId = GetSelectedTargetFanId();

            _workerThread = new Thread(() =>
            {
                try
                {
                    FanCalibrationResult res = FanCalibrationResult.RunCalibration(
                        _hw,
                        _demo,
                        _demoMode,
                        stepDelayMs,
                        passes,
                        OnWorkerProgress,
                        () => _cancelRequested,
                        targetFanId);

                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke(new Action(() => OnWorkerFinished(res, null)));
                    }
                }
                catch (Exception ex)
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke(new Action(() => OnWorkerFinished(null, ex)));
                    }
                }
            });
            _workerThread.IsBackground = true;
            _workerThread.Start();
        }

        private void OnWorkerProgress(FanCalibrationProgress prog)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed) return;
                    _progressBar.Value = Math.Max(0, Math.Min(100, prog.ProgressPercent));
                    if (!string.IsNullOrEmpty(prog.PhaseTitle))
                    {
                        _phaseLabel.ForeColor = _palette.Accent;
                        _phaseLabel.Text = prog.PhaseTitle;
                    }

                    FanStatus st = prog.LiveStatus;
                    if (st.CpuTemp > 0 || st.Fan1Rpm > 0 || st.Fan2Rpm > 0)
                    {
                        StringBuilder liveSb = new StringBuilder();
                        string f1Tag = (!_demoMode && _hw != null && _hw.IsActiveSuperIoNuvoton) ? "CPU Fan" : "APU";
                        liveSb.AppendFormat("Live: {2}: {0} | Sys: {1}", st.Fan1Rpm, st.Fan2Rpm, f1Tag);
                        if (st.ExtraFans != null && st.ExtraFans.Length > 0)
                        {
                            for (int i = 0; i < st.ExtraFans.Length; i++)
                            {
                                FanChannelReading ex = st.ExtraFans[i];
                                if (!ex.HasTachometer)
                                    liveSb.AppendFormat(" | {0}: PWM", ex.Label ?? ("F" + ex.FanId));
                                else
                                    liveSb.AppendFormat(" | {0}: {1}", ex.Label ?? ("F" + ex.FanId), ex.Rpm);
                            }
                        }
                        liveSb.AppendFormat(" RPM | CPU: {0}°C", st.CpuTemp);
                        _liveTelemetryLabel.Text = liveSb.ToString();
                    }

                    if (!string.IsNullOrEmpty(prog.LogLine))
                    {
                        _logBox.AppendText(prog.LogLine + "\r\n");
                    }

                    if (_hostProgressCallback != null)
                        _hostProgressCallback(prog);
                }));
            }
            catch { }
        }

        private void OnWorkerFinished(FanCalibrationResult res, Exception error)
        {
            _isRunning = false;
            NotifyCalibrationActive(false);

            if (IsDisposed) return;

            _startBtn.Enabled = true;
            _startBtn.Text = Loc.T("Calib_RerunBtn", "↻ Re-Run Calibration");
            _threePassRb.Enabled = true;
            _onePassRb.Enabled = true;
            if (_targetFanCombo != null) _targetFanCombo.Enabled = true;
            _cancelBtn.Text = Loc.T("Btn_Close", "Close");

            if (error != null)
            {
                _phaseLabel.ForeColor = _palette.IsDark ? Color.FromArgb(0xFB, 0x92, 0x3C) : Color.FromArgb(0xC2, 0x41, 0x0C);
                _phaseLabel.Text = string.Format(Loc.T("Calib_Error", "⚠ Calibration Error: {0}"), error.Message);
                _logBox.AppendText("\r\nERROR: " + error.Message + "\r\n");
                return;
            }

            if (res == null || res.WasCanceled || res.WasThermalAborted)
            {
                _phaseLabel.ForeColor = _palette.IsDark ? Color.FromArgb(0xFB, 0x92, 0x3C) : Color.FromArgb(0xC2, 0x41, 0x0C);
                string abortWhy = (res != null && !string.IsNullOrEmpty(res.ThermalAbortReason))
                    ? res.ThermalAbortReason
                    : string.Format("APU hit {0}°C", res != null ? res.ThermalAbortTempC : 0);
                _phaseLabel.Text = (res != null && res.WasThermalAborted)
                    ? string.Format(Loc.T("Calib_ThermalAbort", "⚠ Thermal safety abort ({0}) — Fans restored to Auto."), abortWhy)
                    : Loc.T("Calib_Canceled", "Calibration canceled — Fans restored to Auto.");
                if (res != null) _logBox.AppendText("\r\n" + res.SummaryReport);
                return;
            }

            Result = res;
            _progressBar.Value = 100;
            _phaseLabel.ForeColor = _palette.IsDark ? Color.FromArgb(0x4A, 0xDE, 0x80) : Color.FromArgb(0x15, 0x80, 0x3D);
            StringBuilder doneSb = new StringBuilder();
            string f1DoneTag = (!_demoMode && _hw != null && _hw.IsActiveSuperIoNuvoton) ? "CPU Fan" : "APU";
            if (res.TargetFanId == 1)
            {
                doneSb.AppendFormat(Loc.T("Calib_DoneFan1", "✓ Fan 1 ({2}) Calibrated! Safe Min: {0}% ({1} RPM Max)"), res.ApuMinSpinPct, res.ApuMaxRpm, f1DoneTag);
            }
            else if (res.TargetFanId == 2)
            {
                doneSb.AppendFormat(Loc.T("Calib_DoneFan2", "✓ Fan 2 (Sys) Calibrated! Safe Min: {0}% ({1} RPM Max)"), res.SysMinSpinPct, res.SysMaxRpm);
            }
            else if (res.TargetFanId >= 3 && res.ExtraChannels != null && res.ExtraChannels.Length > 0)
            {
                ExtraChannelCalibrationResult ec = res.ExtraChannels[0];
                doneSb.AppendFormat(Loc.T("Calib_DoneExtra", "✓ {0} Calibrated! Safe Min: {1}% ({2} RPM Max)"), ec.Label, ec.MinSpinPct, ec.MaxRpm);
            }
            else
            {
                doneSb.AppendFormat(Loc.T("Calib_DoneAll", "✓ Calibration Complete! Safe Min: {2} {0}% | Sys {1}"),
                    res.ApuMinSpinPct, res.HasDualFans ? res.SysMinSpinPct + "%" : "1-Fan", f1DoneTag);
                if (res.ExtraChannels != null && res.ExtraChannels.Length > 0)
                {
                    for (int i = 0; i < res.ExtraChannels.Length; i++)
                    {
                        ExtraChannelCalibrationResult ec = res.ExtraChannels[i];
                        if (ec == null) continue;
                        doneSb.AppendFormat(" | {0} {1}", ec.Label, ec.SkippedNoTach ? (ec.MinSpinPct + "% assumed (No Tach)") : (ec.MinSpinPct + "%"));
                    }
                }
            }
            _phaseLabel.Text = doneSb.ToString();
            _logBox.AppendText("\r\n" + res.SummaryReport);
            _applyBtn.Enabled = true;
            _applyBtn.Focus();
        }

        private void OnDialogClosing(object sender, FormClosingEventArgs e)
        {
            if (_preFlightTimer != null)
            {
                _preFlightTimer.Stop();
            }
            RequestStopAndWait(1200);
        }
    }
}
