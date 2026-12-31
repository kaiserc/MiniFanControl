using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace MiniFanControl
{
    /// <summary>
    /// Modern Win11-themed configuration dialog for opt-in read-only MQTT 3.1.1 telemetry
    /// publishing and Home Assistant MQTT Discovery (shared by GUI and MiniFanControlService).
    /// </summary>
    public sealed class MqttSettingsDialog : Form
    {
        private readonly MqttConfig _result;
        private readonly FanStatus _sampleStatus;
        private readonly string _hardwareProfile;
        private readonly bool _hasDualFans;
        private readonly ThemePalette _pal;

        private CheckBox _enabledCb;
        private TextBox _hostTb;
        private NumericUpDown _portNum;
        private CheckBox _tlsCb;
        private TextBox _userTb;
        private TextBox _passTb;
        private TextBox _prefixTb;
        private TextBox _nodeIdTb;
        private NumericUpDown _intervalNum;
        private CheckBox _haDiscoveryCb;
        private TextBox _haPrefixTb;
        private CheckBox _publishActiveAppCb;
        private Label _tlsWarningLbl;
        private Label _topicPreviewLbl;
        private Label _statusLbl;
        private Button _testBtn;
        private Button _saveBtn;
        private Button _cancelBtn;

        public MqttConfig UpdatedConfig { get { return _result; } }

        public MqttSettingsDialog(
            MqttConfig currentConfig,
            string liveStatusSummary,
            FanStatus sampleStatus,
            string hardwareProfile,
            bool hasDualFans,
            ThemePreference themePref,
            bool isDarkMode)
        {
            _result = (currentConfig != null) ? currentConfig.Clone() : new MqttConfig();
            _sampleStatus = sampleStatus;
            _hardwareProfile = hardwareProfile ?? "AMD Ryzen Mini PC";
            _hasDualFans = hasDualFans;
            _pal = ThemePalette.Resolve(themePref, isDarkMode);

            Text = Loc.T("Mqtt_Title", "MQTT & Home Assistant Telemetry");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(520, 534);
            Font = new Font("Segoe UI", 9f);
            BackColor = _pal.Bg;
            ForeColor = _pal.Text;

            BuildUi(liveStatusSummary);
            ApplyTheme();
            UpdatePreviewAndEnabledState();
            DpiScaler.Attach(this);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Win11VisualStyle.ApplyWindowFrame(this, _pal.IsDark, _pal.Bg, _pal.Text, _pal.WindowBorder);
        }

        private void BuildUi(string liveStatusSummary)
        {
            Label hdr = new Label
            {
                Text = Loc.T("Mqtt_Header", "📡  MQTT & Home Assistant Discovery (Read-Only Telemetry)"),
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                Location = new Point(16, 14),
                Size = new Size(488, 22),
                ForeColor = _pal.Accent,
                UseMnemonic = false
            };
            Controls.Add(hdr);

            Label sub = new Label
            {
                Text = Loc.T("Mqtt_Subtitle", "Publishes live temps, power, fan RPM/duty, active mode & safety flags over MQTT 3.1.1.\nWorks in both GUI and MiniFanControlService (passwords encrypted via Windows DPAPI)."),
                Font = new Font("Segoe UI", 8.25f),
                Location = new Point(16, 38),
                Size = new Size(488, 34),
                ForeColor = _pal.TextDim,
                UseMnemonic = false
            };
            Controls.Add(sub);

            _enabledCb = new CheckBox
            {
                Text = Loc.T("Mqtt_EnableCb", "Enable MQTT telemetry publisher (opt-in, strictly outbound read-only)"),
                Checked = _result.Enabled,
                Location = new Point(16, 78),
                Size = new Size(488, 22),
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                UseMnemonic = false
            };
            Win11VisualStyle.EnableThemedCheckBox(_enabledCb, () => _pal);
            _enabledCb.CheckedChanged += (s, e) => UpdatePreviewAndEnabledState();
            Controls.Add(_enabledCb);

            int y = 110;
            int lblX = 16, lblW = 140, ctlX = 160;

            AddLabel(Loc.T("Mqtt_Host", "Broker Host / IP:"), lblX, y + 3, lblW);
            _hostTb = AddTextBox(_result.Host ?? "", ctlX, y, 220);
            _hostTb.TextChanged += (s, e) => UpdatePreviewAndEnabledState();

            AddLabel(Loc.T("Mqtt_Port", "Port:"), 390, y + 3, 36);
            _portNum = AddNumeric(1, 65535, MqttConfig.ClampPort(_result.Port), 428, y, 76);

            y += 32;
            _tlsCb = new CheckBox
            {
                Text = Loc.T("Mqtt_TlsCb", "Use TLS encryption (mqtts — validates server certificate, typical port 8883)"),
                Checked = _result.UseTls,
                Location = new Point(ctlX, y),
                Size = new Size(344, 22),
                UseMnemonic = false
            };
            Win11VisualStyle.EnableThemedCheckBox(_tlsCb, () => _pal);
            _tlsCb.CheckedChanged += (s, e) =>
            {
                if (_tlsCb.Checked && _portNum.Value == 1883) _portNum.Value = 8883;
                else if (!_tlsCb.Checked && _portNum.Value == 8883) _portNum.Value = 1883;
                UpdatePreviewAndEnabledState();
            };
            Controls.Add(_tlsCb);

            y += 30;
            AddLabel(Loc.T("Mqtt_User", "Username (optional):"), lblX, y + 3, lblW);
            _userTb = AddTextBox(_result.Username ?? "", ctlX, y, 160);
            _userTb.TextChanged += (s, e) => UpdatePreviewAndEnabledState();

            AddLabel(Loc.T("Mqtt_Password", "Password:"), 330, y + 3, 64);
            _passTb = AddTextBox(_result.Password ?? "", 396, y, 108);
            _passTb.UseSystemPasswordChar = true;
            _passTb.TextChanged += (s, e) => UpdatePreviewAndEnabledState();

            y += 28;
            _tlsWarningLbl = new Label
            {
                Text = Loc.T("Mqtt_TlsWarn", "⚠ Warning: Credentials are sent unencrypted when TLS is off. Enable TLS (port 8883) on shared networks."),
                Location = new Point(16, y),
                Size = new Size(488, 28),
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                ForeColor = _pal.IsDark ? Color.FromArgb(0xFB, 0xBF, 0x24) : Color.FromArgb(0xB4, 0x53, 0x09),
                Visible = false,
                UseMnemonic = false
            };
            Controls.Add(_tlsWarningLbl);

            y += 34;
            AddLabel(Loc.T("Mqtt_TopicPrefix", "Topic Prefix:"), lblX, y + 3, lblW);
            _prefixTb = AddTextBox(_result.ResolvedTopicPrefix, ctlX, y, 160);
            _prefixTb.TextChanged += (s, e) => UpdatePreviewAndEnabledState();

            AddLabel(Loc.T("Mqtt_NodeId", "Node ID:"), 330, y + 3, 64);
            _nodeIdTb = AddTextBox(_result.NodeId ?? "", 396, y, 108);
            _nodeIdTb.TextChanged += (s, e) => UpdatePreviewAndEnabledState();

            y += 34;
            AddLabel(Loc.T("Mqtt_Interval", "Publish Interval (s):"), lblX, y + 3, lblW);
            _intervalNum = AddNumeric(1, 300, MqttConfig.ClampInterval(_result.PublishIntervalSeconds), ctlX, y, 76);
            AddLabel(Loc.T("Mqtt_IntervalHint", "(1–300 s; default 5 s)"), ctlX + 84, y + 3, 220, true);

            y += 34;
            _haDiscoveryCb = new CheckBox
            {
                Text = Loc.T("Mqtt_HaDiscovery", "Home Assistant MQTT Auto-Discovery (retained sensor + binary_sensor configs)"),
                Checked = _result.HomeAssistantDiscovery,
                Location = new Point(lblX, y),
                Size = new Size(488, 22),
                UseMnemonic = false
            };
            Win11VisualStyle.EnableThemedCheckBox(_haDiscoveryCb, () => _pal);
            _haDiscoveryCb.CheckedChanged += (s, e) => UpdatePreviewAndEnabledState();
            Controls.Add(_haDiscoveryCb);

            y += 28;
            AddLabel(Loc.T("Mqtt_HaPrefix", "HA Discovery Prefix:"), lblX, y + 3, lblW);
            _haPrefixTb = AddTextBox(_result.ResolvedHomeAssistantPrefix, ctlX, y, 160);
            _haPrefixTb.TextChanged += (s, e) => UpdatePreviewAndEnabledState();

            y += 30;
            _publishActiveAppCb = new CheckBox
            {
                Text = Loc.T("Mqtt_ActiveApp", "Include active game / application process name in telemetry JSON (privacy opt-in)"),
                Checked = _result.PublishActiveApp,
                Location = new Point(lblX, y),
                Size = new Size(488, 22),
                UseMnemonic = false
            };
            Win11VisualStyle.EnableThemedCheckBox(_publishActiveAppCb, () => _pal);
            Controls.Add(_publishActiveAppCb);

            y += 30;
            _topicPreviewLbl = new Label
            {
                Location = new Point(16, y),
                Size = new Size(488, 42),
                Font = new Font("Consolas", 8f),
                ForeColor = _pal.TextDim,
                BackColor = _pal.Surface,
                Padding = new Padding(8, 6, 8, 6),
                UseMnemonic = false
            };
            Controls.Add(_topicPreviewLbl);

            y += 48;
            _statusLbl = new Label
            {
                Text = string.Format(Loc.T("Mqtt_StatusPrefix", "Status: {0}"), string.IsNullOrEmpty(liveStatusSummary) ? "Idle" : liveStatusSummary),
                Location = new Point(16, y),
                Size = new Size(488, 36),
                Font = new Font("Segoe UI", 8.25f),
                ForeColor = _pal.Text,
                UseMnemonic = false
            };
            Controls.Add(_statusLbl);

            y += 44;
            _testBtn = new Button
            {
                Text = Loc.T("Mqtt_TestBtn", "🔌 Test Connection"),
                Location = new Point(16, y),
                Size = new Size(160, 32),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            _testBtn.Click += OnTestConnectionClick;
            Controls.Add(_testBtn);

            _saveBtn = new Button
            {
                Text = Loc.T("Mqtt_SaveBtn", "Save & Apply"),
                Location = new Point(296, y),
                Size = new Size(108, 32),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            _saveBtn.Click += (s, e) =>
            {
                ReadFieldsInto(_result);
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(_saveBtn);

            _cancelBtn = new Button
            {
                Text = Loc.T("Wizard_CancelBtn", "Cancel"),
                Location = new Point(412, y),
                Size = new Size(92, 32),
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.Cancel,
                Cursor = Cursors.Hand
            };
            Controls.Add(_cancelBtn);

            AcceptButton = _saveBtn;
            CancelButton = _cancelBtn;
        }

        private Label AddLabel(string text, int x, int y, int width, bool dim = false)
        {
            Label lbl = new Label
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(width, 20),
                ForeColor = dim ? _pal.TextDim : _pal.Text,
                UseMnemonic = false
            };
            Controls.Add(lbl);
            return lbl;
        }

        private TextBox AddTextBox(string initial, int x, int y, int width)
        {
            TextBox tb = new TextBox
            {
                Text = initial ?? "",
                Location = new Point(x, y),
                Size = new Size(width, 23),
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = _pal.Surface,
                ForeColor = _pal.Text
            };
            Controls.Add(tb);
            return tb;
        }

        private NumericUpDown AddNumeric(int min, int max, int val, int x, int y, int width)
        {
            NumericUpDown n = new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                Value = Math.Max(min, Math.Min(max, val)),
                Location = new Point(x, y),
                Size = new Size(width, 23),
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = _pal.Surface,
                ForeColor = _pal.Text
            };
            Controls.Add(n);
            return n;
        }

        private void ApplyTheme()
        {
            Win11VisualStyle.StyleModernButton(_testBtn, _pal.Surface2, _pal.Text, _pal.Border, _pal.IsDark);
            Win11VisualStyle.StylePillButton(_saveBtn, _pal, true);
            Win11VisualStyle.StyleModernButton(_cancelBtn, _pal.Surface2, _pal.Text, _pal.Border, _pal.IsDark);
        }

        private void ReadFieldsInto(MqttConfig target)
        {
            target.Enabled = _enabledCb.Checked;
            target.Host = (_hostTb.Text ?? "").Trim();
            target.Port = (int)_portNum.Value;
            target.UseTls = _tlsCb.Checked;
            target.Username = (_userTb.Text ?? "").Trim();
            target.Password = _passTb.Text ?? "";
            target.TopicPrefix = MqttConfig.SanitizeTopicPath(_prefixTb.Text);
            if (string.IsNullOrEmpty(target.TopicPrefix)) target.TopicPrefix = "minifancontrol";
            target.NodeId = MqttConfig.SanitizeSlug(_nodeIdTb.Text);
            target.PublishIntervalSeconds = (int)_intervalNum.Value;
            target.HomeAssistantDiscovery = _haDiscoveryCb.Checked;
            target.HomeAssistantPrefix = MqttConfig.SanitizeTopicPath(_haPrefixTb.Text);
            if (string.IsNullOrEmpty(target.HomeAssistantPrefix)) target.HomeAssistantPrefix = "homeassistant";
            target.PublishActiveApp = _publishActiveAppCb != null && _publishActiveAppCb.Checked;
        }

        internal bool IsPlaintextCredentialsWarningVisible
        {
            get { return _tlsWarningLbl != null && !_tlsCb.Checked && (!string.IsNullOrWhiteSpace(_userTb.Text) || !string.IsNullOrEmpty(_passTb.Text)) && !string.IsNullOrEmpty(_tlsWarningLbl.Text); }
        }

        private void UpdatePreviewAndEnabledState()
        {
            bool on = _enabledCb.Checked;
            _hostTb.Enabled = on;
            _portNum.Enabled = on;
            _tlsCb.Enabled = on;
            _userTb.Enabled = on;
            _passTb.Enabled = on;
            _prefixTb.Enabled = on;
            _nodeIdTb.Enabled = on;
            _intervalNum.Enabled = on;
            _haDiscoveryCb.Enabled = on;
            _haPrefixTb.Enabled = on && _haDiscoveryCb.Checked;
            if (_publishActiveAppCb != null) _publishActiveAppCb.Enabled = on;

            bool hasCredsWithoutTls = !_tlsCb.Checked
                && (!string.IsNullOrWhiteSpace(_userTb.Text) || !string.IsNullOrEmpty(_passTb.Text));
            if (_tlsWarningLbl != null)
            {
                _tlsWarningLbl.Visible = hasCredsWithoutTls;
                _tlsWarningLbl.Refresh();
            }

            MqttConfig tmp = new MqttConfig();
            ReadFieldsInto(tmp);
            _topicPreviewLbl.Text = string.Format(CultureInfo.InvariantCulture,
                "State: {0}\nAvail: {1}",
                tmp.StateTopic, tmp.AvailabilityTopic);
        }

        private void OnTestConnectionClick(object sender, EventArgs e)
        {
            MqttConfig probe = new MqttConfig();
            ReadFieldsInto(probe);
            probe.Enabled = true;

            _testBtn.Enabled = false;
            _statusLbl.ForeColor = _pal.TextDim;
            _statusLbl.Text = Loc.F("Mqtt_TestingConn", "Testing connection to {0}...", string.IsNullOrWhiteSpace(probe.Host) ? "(empty host)" : probe.Host);
            Application.DoEvents();

            string msg;
            bool ok = MqttTelemetryPublisher.TestConnection(probe, _sampleStatus, _hardwareProfile, _hasDualFans, out msg);
            _testBtn.Enabled = true;
            _statusLbl.ForeColor = ok ? Color.FromArgb(0x22, 0xC5, 0x5E) : Color.FromArgb(0xEF, 0x44, 0x44);
            _statusLbl.Text = (ok ? "✓ " : "✖ ") + msg;
        }
    }
}
