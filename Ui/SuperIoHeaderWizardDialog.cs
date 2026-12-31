using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MiniFanControl
{
    public struct HeaderTargetChoice
    {
        public FanThermalSource Source;
        public string Label;
        public string LocKey;

        public HeaderTargetChoice(FanThermalSource source, string label, string locKey = null)
        {
            Source = source;
            Label = label;
            LocKey = locKey;
        }

        public override string ToString()
        {
            return !string.IsNullOrEmpty(LocKey) ? Loc.T(LocKey, Label) : Label;
        }
    }

    /// <summary>
    /// Pure, HWND-free helper for the interactive Super I/O Header &amp; AIO Pump Protection Wizard.
    /// </summary>
    public static class SuperIoHeaderWizardHelper
    {
        public static readonly HeaderTargetChoice[] TargetChoices = new HeaderTargetChoice[]
        {
            new HeaderTargetChoice(FanThermalSource.Auto, "Auto (Platform Default)", "Wizard_Target_Auto"),
            new HeaderTargetChoice(FanThermalSource.CpuOnly, "CPU", "Wizard_Target_CpuOnly"),
            new HeaderTargetChoice(FanThermalSource.GpuOnly, "GPU", "Wizard_Target_GpuOnly"),
            new HeaderTargetChoice(FanThermalSource.CpuGpu, "CPU / GPU (Max)", "Wizard_Target_CpuGpu"),
            new HeaderTargetChoice(FanThermalSource.ChassisAmbient, "Chassis Ambient", "Wizard_Target_ChassisAmbient"),
            new HeaderTargetChoice(FanThermalSource.VrmOrPch, "VRM / Chipset", "Wizard_Target_VrmOrPch"),
            new HeaderTargetChoice(FanThermalSource.RamOnly, "RAM (DDR5)", "Wizard_Target_RamOnly"),
            new HeaderTargetChoice(FanThermalSource.RamAndNvme, "RAM & NVMe", "Wizard_Target_RamAndNvme"),
            new HeaderTargetChoice(FanThermalSource.NvmeMax, "NVMe SSD", "Wizard_Target_NvmeMax"),
            new HeaderTargetChoice(FanThermalSource.HddMax, "SATA HDD", "Wizard_Target_HddMax"),
            new HeaderTargetChoice(FanThermalSource.StorageMax, "Storage (Max)", "Wizard_Target_StorageMax")
        };

        /// <summary>
        /// Computes the default protected-pump physical channel set before the user edits checkboxes:
        /// includes built-in protected headers, previously user-protected headers, and heuristic pump candidates.
        /// </summary>
        public static int[] BuildInitialProtectedPumpChannels(IList<HardwareBackend.SuperIoHeaderCandidate> candidates)
        {
            if (candidates == null || candidates.Count == 0) return new int[0];
            List<int> list = new List<int>();
            for (int i = 0; i < candidates.Count; i++)
            {
                HardwareBackend.SuperIoHeaderCandidate c = candidates[i];
                if (c == null) continue;
                if (c.IsBuiltInProtectedPump || c.IsVendorAdvisoryPump || c.IsUserProtectedPump || c.IsLikelyAioPumpHeuristic)
                {
                    if (!list.Contains(c.PhysicalChannel))
                        list.Add(c.PhysicalChannel);
                }
            }
            list.Sort();
            return list.ToArray();
        }

        /// <summary>
        /// Maps user-confirmed thermal targets keyed by physical Super I/O channel (1..11) onto the
        /// final ordered FanId (1..6) of a verified DeviceProfile, skipping read-only/pump-protected headers.
        /// </summary>
        public static Dictionary<int, FanThermalSource> MapChannelTargetsToFanIds(
            DeviceProfile profile,
            IDictionary<int, FanThermalSource> channelTargets)
        {
            Dictionary<int, FanThermalSource> result = new Dictionary<int, FanThermalSource>();
            if (profile == null || profile.FanChannels == null || channelTargets == null)
                return result;

            for (int i = 0; i < profile.FanChannels.Length; i++)
            {
                FanChannelDescriptor d = profile.FanChannels[i];
                if (d == null || !d.IsWritable || d.SuperIoChannel <= 0 || d.FanId < 1 || d.FanId > 6)
                    continue;
                FanThermalSource src;
                if (channelTargets.TryGetValue(d.SuperIoChannel, out src))
                {
                    result[d.FanId] = src;
                }
            }
            return result;
        }
    }

    /// <summary>
    /// Interactive Tier 2 Super I/O Header &amp; AIO Pump Protection Wizard:
    /// lets users inspect live detected headers, explicitly mark ANY header as a read-only protected
    /// AIO pump before PWM probing begins, and confirm each controllable fan's thermal target source.
    /// Uses pure 96-DPI logical coordinates scaled cleanly by DpiScaler.Attach(this) (including 4K &amp; 1.25x text scale).
    /// </summary>
    public sealed class SuperIoHeaderWizardDialog : Form
    {
        private readonly ThemePalette _palette;
        private readonly List<HardwareBackend.SuperIoHeaderCandidate> _candidates;
        private readonly Func<List<HardwareBackend.SuperIoHeaderCandidate>> _refreshProvider;
        private readonly List<CheckBox> _pumpCheckBoxes = new List<CheckBox>();
        private readonly List<ComboBox> _targetCombos = new List<ComboBox>();
        private readonly List<Label> _speedLabels = new List<Label>();
        private readonly Label _validationLabel;
        private readonly Button _confirmBtn;

        public int[] SelectedProtectedPumpChannels { get; private set; }
        public Dictionary<int, FanThermalSource> SelectedChannelTargets { get; private set; }

        public SuperIoHeaderWizardDialog(
            string chipLabel,
            ushort baseAddr,
            string boardName,
            List<HardwareBackend.SuperIoHeaderCandidate> candidates,
            IDictionary<int, FanThermalSource> existingChannelTargets,
            bool isReconfigureMode,
            ThemePreference themePref,
            bool isDarkMode,
            Func<List<HardwareBackend.SuperIoHeaderCandidate>> refreshProvider = null)
        {
            _palette = ThemePalette.Resolve(themePref, isDarkMode);
            _candidates = candidates ?? new List<HardwareBackend.SuperIoHeaderCandidate>();
            _refreshProvider = refreshProvider;
            SelectedProtectedPumpChannels = new int[0];
            SelectedChannelTargets = new Dictionary<int, FanThermalSource>();

            Text = isReconfigureMode
                ? Loc.T("Wizard_TitleReconfigure", "MiniFanControl — Super I/O Headers & AIO Pump Protection")
                : Loc.T("Wizard_Title", "MiniFanControl — Verify Super I/O Headers & AIO Pump Protection");
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = _palette.Bg;
            ForeColor = _palette.Text;
            Font = new Font("Segoe UI", 9.0f, FontStyle.Regular);

            const int formW = 900;
            const int rowH = 52;
            int rowCount = Math.Max(1, _candidates.Count);
            int visibleRows = Math.Min(6, rowCount);
            int listH = visibleRows * rowH + 14;
            int formH = 276 + listH;
            ClientSize = new Size(formW, formH);
            MinimumSize = new Size(820, Math.Min(formH, 360));

            HandleCreated += (s, e) => Win11VisualStyle.ApplyWindowFrame(this, _palette.IsDark, _palette.Bg, _palette.Text, _palette.WindowBorder);

            // Header section (96-DPI logical coordinates — scaled cleanly by DpiScaler.Attach)
            Panel topPanel = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(formW, 74),
                BackColor = _palette.Surface,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            Label titleLbl = new Label
            {
                Text = Loc.T("Wizard_Header", "🛡 Confirm Fan Headers, Roles & AIO Pump Protection"),
                Font = new Font("Segoe UI", 12.0f, FontStyle.Bold),
                ForeColor = _palette.Text,
                Location = new Point(18, 12),
                Size = new Size(formW - 36, 28),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                UseMnemonic = false
            };
            string layoutHint = (_candidates.Count > 0 && !string.IsNullOrEmpty(_candidates[0].BoardLayoutSummary))
                ? _candidates[0].BoardLayoutSummary
                : Loc.T("Wizard_LayoutFallback", "Tier 2 User-Paired (Not Individually Bench-Verified)");
            Label subLbl = new Label
            {
                Text = string.Format("{0} @ 0x{1:X4}  •  {2}  •  {3}",
                    chipLabel ?? Loc.T("Wizard_ChipFallback", "Standard Super I/O"),
                    baseAddr,
                    string.IsNullOrEmpty(boardName) ? Loc.T("Wizard_BoardFallback", "Detected Motherboard") : boardName,
                    layoutHint),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                ForeColor = _palette.TextDim,
                Location = new Point(18, 44),
                Size = new Size(formW - 36, 22),
                AutoEllipsis = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                UseMnemonic = false
            };
            topPanel.Controls.Add(titleLbl);
            topPanel.Controls.Add(subLbl);
            Controls.Add(topPanel);

            // Safety callout banner (generous 3-line height for 1.25x+ Windows Text Scale)
            Label infoBanner = new Label
            {
                Text = Loc.T("Wizard_InfoBanner",
                       "Check 'Protect as AIO Pump' on ANY header wired to a liquid cooler pump (including non-MSI boards using Ch3/Ch4). " +
                       "Protected pump headers are NEVER probed during pairing and remain strictly read-only at the hardware write choke point. " +
                       "For controllable fans, confirm the temperature source each header cools before enabling curves."),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                ForeColor = _palette.Text,
                BackColor = _palette.Surface2,
                Location = new Point(18, 84),
                Size = new Size(formW - 36, 74),
                Padding = new Padding(12, 8, 12, 8),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                UseMnemonic = false
            };
            Controls.Add(infoBanner);

            // Column headers
            const int colHeaderY = 168;
            AddHeaderLabel(Loc.T("Wizard_ColHeader", "Header"), 24, colHeaderY, 165);
            AddHeaderLabel(Loc.T("Wizard_ColLiveSpeed", "Live Speed / Status"), 196, colHeaderY, 224);
            AddHeaderLabel(Loc.T("Wizard_ColPumpProtection", "AIO Pump Protection"), 428, colHeaderY, 224);
            AddHeaderLabel(Loc.T("Wizard_ColTempTarget", "Temp Target Source"), 660, colHeaderY, 210);

            // Scrollable header list panel
            Panel listPanel = new Panel
            {
                Location = new Point(18, 192),
                Size = new Size(formW - 36, listH),
                BackColor = _palette.Surface,
                AutoScroll = (rowCount > visibleRows),
                BorderStyle = BorderStyle.FixedSingle,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            Controls.Add(listPanel);

            int[] defaultProtected = SuperIoHeaderWizardHelper.BuildInitialProtectedPumpChannels(_candidates);
            int curY = 6;
            int rowInnerW = formW - 64;
            for (int i = 0; i < _candidates.Count; i++)
            {
                HardwareBackend.SuperIoHeaderCandidate c = _candidates[i];
                bool preChecked = Array.IndexOf(defaultProtected, c.PhysicalChannel) >= 0;

                Panel row = new Panel
                {
                    Location = new Point(6, curY),
                    Size = new Size(rowInnerW, rowH - 4),
                    BackColor = (i % 2 == 0) ? _palette.Surface : _palette.Surface2,
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
                };

                Label hdrLbl = new Label
                {
                    Text = string.Format("Ch{0}  {1}", c.PhysicalChannel, c.Label ?? string.Format("FAN {0}", c.PhysicalChannel)),
                    Font = new Font("Segoe UI", 9.0f, FontStyle.Bold),
                    ForeColor = _palette.Text,
                    Location = new Point(8, 5),
                    Size = new Size(162, 20),
                    AutoEllipsis = true,
                    UseMnemonic = false
                };
                string roleSub = c.IsBuiltInProtectedPump
                    ? Loc.T("Wizard_RoleBuiltInPump", "🛡 Built-in Pump Guard")
                    : (c.IsVendorAdvisoryPump
                        ? Loc.T("Wizard_RoleAdvisoryPump", "🛡 Vendor Advisory Pump")
                        : (c.IsLikelyAioPumpHeuristic
                            ? Loc.T("Wizard_RoleHeuristicPump", "⚠ High RPM — Possible Pump")
                            : (!c.SupportsPwmWrite
                                ? Loc.T("Wizard_RoleReadOnly", "Read-Only (No PWM)")
                                : Loc.T("Wizard_RoleControllable", "Controllable PWM"))));
                Label roleLbl = new Label
                {
                    Text = roleSub,
                    Font = new Font("Segoe UI", 8.0f, FontStyle.Regular),
                    ForeColor = (c.IsBuiltInProtectedPump || c.IsVendorAdvisoryPump || c.IsLikelyAioPumpHeuristic) ? _palette.Warning : _palette.TextDim,
                    Location = new Point(8, 25),
                    Size = new Size(166, 18),
                    AutoEllipsis = true,
                    UseMnemonic = false
                };
                row.Controls.Add(hdrLbl);
                row.Controls.Add(roleLbl);

                string speedStr = c.HasDutyReadout
                    ? string.Format("{0} RPM  •  {1}% ({2})", c.LiveRpm, c.LiveDutyPct,
                        c.LiveIsManual ? Loc.T("Wizard_ModeManual", "Manual") : Loc.T("Wizard_ModeBiosAuto", "BIOS Auto"))
                    : string.Format("{0} RPM", c.LiveRpm);
                Label spdLbl = new Label
                {
                    Text = speedStr,
                    Font = new Font("Consolas", 8.75f, FontStyle.Regular),
                    ForeColor = _palette.Text,
                    Location = new Point(176, 14),
                    Size = new Size(224, 22),
                    AutoEllipsis = true,
                    UseMnemonic = false
                };
                row.Controls.Add(spdLbl);

                CheckBox pumpCb = new CheckBox
                {
                    Text = c.IsBuiltInProtectedPump
                        ? Loc.T("Wizard_ProtectedPump", "Protected AIO Pump")
                        : Loc.T("Wizard_ProtectPump", "Protect as AIO Pump"),
                    Checked = preChecked || !c.SupportsPwmWrite,
                    Enabled = c.SupportsPwmWrite && !c.IsBuiltInProtectedPump,
                    ForeColor = (preChecked || c.IsBuiltInProtectedPump) ? _palette.Warning : _palette.Text,
                    Location = new Point(406, 12),
                    Size = new Size(222, 24),
                    UseMnemonic = false
                };
                if (!c.SupportsPwmWrite)
                {
                    pumpCb.Text = Loc.T("Wizard_TachOnly", "Tach-Only (Read-Only)");
                    pumpCb.ForeColor = _palette.TextDim;
                }
                Win11VisualStyle.EnableThemedCheckBox(pumpCb, () => _palette);
                row.Controls.Add(pumpCb);

                ComboBox targetCb = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                    Location = new Point(634, 11),
                    Size = new Size(194, 26),
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
                };
                Win11VisualStyle.EnableThemedComboBox(targetCb, () => _palette);
                for (int ti = 0; ti < SuperIoHeaderWizardHelper.TargetChoices.Length; ti++)
                {
                    targetCb.Items.Add(SuperIoHeaderWizardHelper.TargetChoices[ti]);
                }

                FanThermalSource initialSrc = FanThermalSource.Auto;
                if (existingChannelTargets != null && existingChannelTargets.ContainsKey(c.PhysicalChannel))
                    initialSrc = existingChannelTargets[c.PhysicalChannel];
                int selIdx = 0;
                for (int ti = 0; ti < SuperIoHeaderWizardHelper.TargetChoices.Length; ti++)
                {
                    if (SuperIoHeaderWizardHelper.TargetChoices[ti].Source == initialSrc)
                    {
                        selIdx = ti;
                        break;
                    }
                }
                targetCb.SelectedIndex = selIdx;
                targetCb.Enabled = c.SupportsPwmWrite && !pumpCb.Checked;
                row.Controls.Add(targetCb);

                int capturedIdx = i;
                pumpCb.CheckedChanged += (s, e) =>
                {
                    bool isProt = pumpCb.Checked;
                    if (_candidates[capturedIdx].SupportsPwmWrite)
                    {
                        pumpCb.ForeColor = isProt ? _palette.Warning : _palette.Text;
                        targetCb.Enabled = !isProt;
                    }
                    UpdateConfirmButtonState();
                };

                _pumpCheckBoxes.Add(pumpCb);
                _targetCombos.Add(targetCb);
                _speedLabels.Add(spdLbl);
                listPanel.Controls.Add(row);
                curY += rowH;
            }

            // Bottom validation & action bar (anchored to bottom, wide buttons for 1.25x+ text scale)
            int footerY = 212 + listH;
            int valWidth = _refreshProvider != null ? 378 : 512;
            _validationLabel = new Label
            {
                Text = "",
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                ForeColor = _palette.TextDim,
                Location = new Point(18, footerY + 12),
                Size = new Size(valWidth, 26),
                AutoEllipsis = true,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                UseMnemonic = false
            };
            Controls.Add(_validationLabel);

            if (_refreshProvider != null)
            {
                Button refreshBtn = new Button
                {
                    Text = Loc.T("Wizard_RefreshBtn", "↻ Refresh RPMs"),
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                    Location = new Point(formW - 490, footerY + 6),
                    Size = new Size(126, 34),
                    Cursor = Cursors.Hand,
                    Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                    UseMnemonic = false
                };
                refreshBtn.Click += (s, e) => RefreshLiveSpeeds();
                Win11VisualStyle.StyleModernButton(refreshBtn, _palette.Surface2, _palette.Text, _palette.Border, _palette.IsDark);
                Controls.Add(refreshBtn);
            }

            _confirmBtn = new Button
            {
                Text = isReconfigureMode
                    ? Loc.T("Wizard_SaveBtn", "✓ Save & Re-Verify Headers")
                    : Loc.T("Wizard_ConfirmBtn", "🛡 Verify & Pair Selected Headers"),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
                Location = new Point(formW - 356, footerY + 6),
                Size = new Size(242, 34),
                Cursor = Cursors.Hand,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                UseMnemonic = false
            };
            _confirmBtn.Click += (s, e) => CommitAndClose();
            Win11VisualStyle.StylePillButton(_confirmBtn, _palette, true);
            Controls.Add(_confirmBtn);

            Button cancelBtn = new Button
            {
                Text = Loc.T("Wizard_CancelBtn", "Cancel"),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.75f, FontStyle.Regular),
                Location = new Point(formW - 106, footerY + 6),
                Size = new Size(88, 34),
                Cursor = Cursors.Hand,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                DialogResult = DialogResult.Cancel
            };
            Win11VisualStyle.StylePillButton(cancelBtn, _palette, false);
            Controls.Add(cancelBtn);

            AcceptButton = _confirmBtn;
            CancelButton = cancelBtn;

            UpdateConfirmButtonState();
            DpiScaler.Attach(this);
        }

        private void RefreshLiveSpeeds()
        {
            if (_refreshProvider == null) return;
            try
            {
                List<HardwareBackend.SuperIoHeaderCandidate> fresh = _refreshProvider();
                if (fresh == null) return;
                for (int i = 0; i < _candidates.Count && i < _speedLabels.Count; i++)
                {
                    int ch = _candidates[i].PhysicalChannel;
                    for (int j = 0; j < fresh.Count; j++)
                    {
                        if (fresh[j].PhysicalChannel == ch)
                        {
                            HardwareBackend.SuperIoHeaderCandidate f = fresh[j];
                            _speedLabels[i].Text = f.HasDutyReadout
                                ? string.Format("{0} RPM  •  {1}% ({2})", f.LiveRpm, f.LiveDutyPct,
                                    f.LiveIsManual ? Loc.T("Wizard_ModeManual", "Manual") : Loc.T("Wizard_ModeBiosAuto", "BIOS Auto"))
                                : string.Format("{0} RPM", f.LiveRpm);
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        private void AddHeaderLabel(string text, int x, int y, int w)
        {
            Label lbl = new Label
            {
                Text = text,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                ForeColor = _palette.TextDim,
                Location = new Point(x, y),
                Size = new Size(w, 20),
                UseMnemonic = false
            };
            Controls.Add(lbl);
        }

        private void UpdateConfirmButtonState()
        {
            int controllable = 0;
            int protectedPumps = 0;
            for (int i = 0; i < _candidates.Count; i++)
            {
                HardwareBackend.SuperIoHeaderCandidate c = _candidates[i];
                bool isProt = c.IsBuiltInProtectedPump || _pumpCheckBoxes[i].Checked;
                if (c.SupportsPwmWrite && !isProt)
                    controllable++;
                else if (isProt && c.SupportsPwmWrite)
                    protectedPumps++;
            }

            if (controllable == 0)
            {
                _confirmBtn.Enabled = false;
                _validationLabel.ForeColor = _palette.Warning;
                _validationLabel.Text = Loc.T("Wizard_KeepOneFan", "⚠ Keep at least 1 controllable fan header unchecked to enable control.");
            }
            else
            {
                _confirmBtn.Enabled = true;
                _validationLabel.ForeColor = _palette.TextDim;
                _validationLabel.Text = Loc.F("Wizard_ReadySummary", "Ready: {0} controllable header(s) to probe  •  {1} protected AIO pump(s).",
                    controllable, protectedPumps);
            }
        }

        private void CommitAndClose()
        {
            List<int> prot = new List<int>();
            Dictionary<int, FanThermalSource> targets = new Dictionary<int, FanThermalSource>();
            for (int i = 0; i < _candidates.Count; i++)
            {
                HardwareBackend.SuperIoHeaderCandidate c = _candidates[i];
                bool isProt = c.IsBuiltInProtectedPump || _pumpCheckBoxes[i].Checked;
                if (isProt && c.SupportsPwmWrite)
                {
                    if (!prot.Contains(c.PhysicalChannel))
                        prot.Add(c.PhysicalChannel);
                }
                else if (c.SupportsPwmWrite && _targetCombos[i].SelectedIndex >= 0 && _targetCombos[i].SelectedIndex < SuperIoHeaderWizardHelper.TargetChoices.Length)
                {
                    targets[c.PhysicalChannel] = SuperIoHeaderWizardHelper.TargetChoices[_targetCombos[i].SelectedIndex].Source;
                }
            }
            prot.Sort();
            SelectedProtectedPumpChannels = prot.ToArray();
            SelectedChannelTargets = targets;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
