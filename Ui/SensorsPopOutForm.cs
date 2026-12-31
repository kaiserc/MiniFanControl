using System;
using System.Drawing;
using System.Windows.Forms;

namespace MiniFanControl
{
    /// <summary>
    /// Detachable HWiNFO64-style live hardware sensors window hosting the shared LiveSensorsTableControl.
    /// Supports resizing, multi-column expansion on wide monitors, Always-On-Top pinning, PerMonitorV2 DPI scaling,
    /// and automatic re-docking back into MainForm when closed.
    /// </summary>
    public sealed class SensorsPopOutForm : Form
    {
        private readonly Func<ThemePalette> _paletteProvider;
        private readonly CheckBox _pinOnTopCb;
        private readonly Panel _hostPanel;
        private readonly Label _titleLabel;
        private LiveSensorsTableControl _table;
        private bool _closingForAppExit = false;

        public event EventHandler RedockRequested;

        public SensorsPopOutForm(string hardwareSummary, Func<ThemePalette> paletteProvider, Icon appIcon)
        {
            _paletteProvider = paletteProvider;
            Text = string.IsNullOrEmpty(hardwareSummary)
                ? "MiniFanControl — Live Sensors"
                : ("MiniFanControl — Live Sensors (" + hardwareSummary + ")");
            Font = new Font("Segoe UI", 9.0f, FontStyle.Regular);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(520, 380);
            ClientSize = new Size(760, 740);
            if (appIcon != null) Icon = appIcon;

            _titleLabel = new Label
            {
                Text = string.IsNullOrEmpty(hardwareSummary) ? "Live Hardware Sensors" : hardwareSummary,
                Font = new Font("Segoe UI", 9.25f, FontStyle.Bold),
                Location = new Point(10, 6),
                Size = new Size(540, 22),
                AutoEllipsis = true,
                UseMnemonic = false
            };
            Controls.Add(_titleLabel);

            _pinOnTopCb = new CheckBox
            {
                Text = Loc.T("PopOut_AlwaysOnTop", "Always on top"),
                Font = new Font("Segoe UI", 8.25f, FontStyle.Regular),
                Size = new Size(124, 22),
                Cursor = Cursors.Hand
            };
            Win11VisualStyle.EnableThemedCheckBox(_pinOnTopCb, () => GetPalette());
            _pinOnTopCb.CheckedChanged += (s, e) => { TopMost = _pinOnTopCb.Checked; };
            Controls.Add(_pinOnTopCb);

            _hostPanel = new Panel
            {
                Location = new Point(8, 32),
                Size = new Size(ClientSize.Width - 16, ClientSize.Height - 40),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            Controls.Add(_hostPanel);

            SizeChanged += (s, e) => LayoutChrome();
            DpiScaler.Attach(this, delegate(float sc) { LayoutChrome(); });
            LayoutChrome();
            ApplyTheme();
        }

        private ThemePalette GetPalette()
        {
            ThemePalette pal = _paletteProvider != null ? _paletteProvider() : null;
            return pal ?? ThemePalette.Resolve(ThemePreference.Dark, true);
        }

        public void AttachTable(LiveSensorsTableControl table)
        {
            if (table == null) return;
            _table = table;
            _table.IsPoppedOut = true;
            _table.Parent = _hostPanel;
            _table.Dock = DockStyle.Fill;
            _table.Visible = true;
            _table.ForceRefreshNow();
        }

        public void DetachTable()
        {
            if (_table != null && _table.Parent == _hostPanel)
            {
                _table.Dock = DockStyle.None;
                _table.IsPoppedOut = false;
                _table = null;
            }
        }

        public void CloseForAppExit()
        {
            _closingForAppExit = true;
            DetachTable();
            if (!IsDisposed) Close();
        }

        public void ApplyTheme()
        {
            ThemePalette pal = GetPalette();
            BackColor = pal.Bg;
            ForeColor = pal.Text;
            if (_titleLabel != null)
            {
                _titleLabel.BackColor = pal.Bg;
                _titleLabel.ForeColor = pal.Accent;
            }
            if (_pinOnTopCb != null)
            {
                _pinOnTopCb.BackColor = pal.Bg;
                _pinOnTopCb.ForeColor = pal.Text;
                _pinOnTopCb.Invalidate();
            }
            if (_hostPanel != null) _hostPanel.BackColor = pal.Bg;
            if (_table != null) _table.ApplyTheme(pal);
            if (IsHandleCreated && !IsDisposed)
            {
                Win11VisualStyle.ApplyWindowFrame(this, pal.IsDark, pal.Bg, pal.Text, pal.Border);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyTheme();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!_closingForAppExit && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                EventHandler h = RedockRequested;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        private void LayoutChrome()
        {
            float sc = DpiScaler.GetControlScale(this);
            int pad = DpiScaler.Scale(8, sc);
            int topH = DpiScaler.Scale(30, sc);
            int pinW = DpiScaler.Scale(116, sc);
            if (_pinOnTopCb != null)
            {
                _pinOnTopCb.Bounds = new Rectangle(Math.Max(pad, ClientSize.Width - pad - pinW), DpiScaler.Scale(5, sc), pinW, DpiScaler.Scale(22, sc));
            }
            if (_titleLabel != null)
            {
                _titleLabel.Bounds = new Rectangle(pad, DpiScaler.Scale(5, sc), Math.Max(DpiScaler.Scale(120, sc), ClientSize.Width - pad * 3 - pinW), DpiScaler.Scale(22, sc));
            }
            if (_hostPanel != null)
            {
                _hostPanel.Bounds = new Rectangle(pad, topH, Math.Max(40, ClientSize.Width - pad * 2), Math.Max(40, ClientSize.Height - topH - pad));
            }
        }
    }
}
