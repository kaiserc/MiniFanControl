using System;
using System.Drawing;
using System.Windows.Forms;

namespace MiniFanControl
{
    /// <summary>
    /// Detachable resizable pop-out window for Live Trend and Live Performance monitor panels.
    /// Mirrors SensorsPopOutForm chrome: PerMonitorV2 DPI scaling, live theme synchronization,
    /// Always-On-Top pinning, and automatic re-docking back into MainForm when closed.
    /// </summary>
    public sealed class PanelPopOutForm : Form
    {
        private readonly Func<ThemePalette> _paletteProvider;
        private readonly CheckBox _pinOnTopCb;
        private readonly Panel _hostPanel;
        private readonly Label _titleLabel;
        private Control _hostedControl;
        private bool _closingForAppExit = false;

        public event EventHandler RedockRequested;

        public PanelPopOutForm(string panelTitle, string hardwareSummary, Size initialClientSize, Func<ThemePalette> paletteProvider, Icon appIcon)
        {
            _paletteProvider = paletteProvider;
            string cleanTitle = string.IsNullOrEmpty(panelTitle) ? "Live Monitor" : panelTitle;
            Text = string.IsNullOrEmpty(hardwareSummary)
                ? ("MiniFanControl — " + cleanTitle)
                : ("MiniFanControl — " + cleanTitle + " (" + hardwareSummary + ")");
            Font = new Font("Segoe UI", 9.0f, FontStyle.Regular);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(520, 340);
            ClientSize = new Size(
                Math.Max(520, initialClientSize.Width),
                Math.Max(340, initialClientSize.Height));
            if (appIcon != null) Icon = appIcon;

            string bannerText = string.IsNullOrEmpty(hardwareSummary)
                ? cleanTitle
                : (cleanTitle + "  •  " + hardwareSummary);
            _titleLabel = new Label
            {
                Text = bannerText,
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

        public void AttachControl(Control control)
        {
            if (control == null) return;
            _hostedControl = control;
            _hostedControl.Parent = _hostPanel;
            _hostedControl.Dock = DockStyle.Fill;
            _hostedControl.Visible = true;
            _hostedControl.Invalidate();
        }

        public void DetachControl()
        {
            if (_hostedControl != null && _hostedControl.Parent == _hostPanel)
            {
                _hostedControl.Dock = DockStyle.None;
                _hostedControl = null;
            }
        }

        public void CloseForAppExit()
        {
            _closingForAppExit = true;
            DetachControl();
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
            if (_hostedControl != null) _hostedControl.Invalidate();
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
