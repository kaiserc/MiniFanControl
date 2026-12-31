using System;
using System.Drawing;
using System.Windows.Forms;

namespace MiniFanControl
{
    /// <summary>
    /// Reusable theme-aware informational dialog (replaces stark white Win32 MessageBox dumps
    /// for About & Hardware Compatibility details) with one-click Copy Summary support.
    /// </summary>
    public class ThemedInfoDialog : Form
    {
        private readonly ThemePalette _palette;
        private string _bodyText;
        private Label _subtitleLabel;
        private TextBox _bodyBox;
        private Label _feedbackLabel;
        private Button _secondaryLeftBtn1;
        private Button _secondaryLeftBtn2;

        internal TextBox TestBodyBox { get { return _bodyBox; } }

        public void UpdateSummaryContent(string subtitle, string bodyText, string feedback = null)
        {
            _bodyText = bodyText ?? "";
            if (_subtitleLabel != null && subtitle != null)
                _subtitleLabel.Text = subtitle;
            if (_bodyBox != null)
            {
                _bodyBox.Text = _bodyText.Replace("\r\n", "\n").Replace("\n", "\r\n");
                _bodyBox.SelectionStart = 0;
                _bodyBox.SelectionLength = 0;
            }
            if (_feedbackLabel != null && feedback != null)
            {
                _feedbackLabel.ForeColor = _palette.Success;
                _feedbackLabel.Text = feedback;
            }
        }

        public void SetLeftAction1Text(string text, bool highlight = false)
        {
            if (_secondaryLeftBtn1 == null) return;
            _secondaryLeftBtn1.Text = text ?? "";
            if (highlight)
                Win11VisualStyle.StylePillButton(_secondaryLeftBtn1, _palette, true, _palette.Danger, Color.White);
            else
                Win11VisualStyle.StyleModernButton(_secondaryLeftBtn1, _palette.Surface2, _palette.Text, _palette.Border, _palette.IsDark);
        }

        public ThemedInfoDialog(
            string windowTitle,
            string heading,
            string subtitle,
            string bodyText,
            ThemePreference themePref,
            bool darkMode,
            int width = 620,
            int height = 470,
            string primaryActionText = null,
            Action primaryAction = null,
            string leftAction1Text = null,
            Action<ThemedInfoDialog> leftAction1 = null,
            bool leftAction1Highlight = false,
            string leftAction2Text = null,
            Action<ThemedInfoDialog> leftAction2 = null)
        {
            _palette = ThemePalette.Resolve(themePref, darkMode);
            _bodyText = bodyText ?? "";

            Text = windowTitle ?? "MiniFanControl";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(width, height);
            BackColor = _palette.Bg;
            ForeColor = _palette.Text;
            Font = new Font("Segoe UI", 9.0f, FontStyle.Regular);

            Label titleLbl = new Label
            {
                Text = heading ?? windowTitle ?? "MiniFanControl",
                Font = new Font("Segoe UI", 12.0f, FontStyle.Bold),
                ForeColor = _palette.Accent,
                BackColor = _palette.Bg,
                Location = new Point(18, 14),
                Size = new Size(width - 36, 24),
                UseMnemonic = false
            };
            Controls.Add(titleLbl);

            int cardTop = 44;
            if (!string.IsNullOrEmpty(subtitle))
            {
                _subtitleLabel = new Label
                {
                    Text = subtitle,
                    Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                    ForeColor = _palette.TextDim,
                    BackColor = _palette.Bg,
                    Location = new Point(18, 40),
                    Size = new Size(width - 36, 18),
                    UseMnemonic = false
                };
                Controls.Add(_subtitleLabel);
                cardTop = 64;
            }

            int cardH = height - cardTop - 56;
            Panel card = new DoubleBufferedPanel
            {
                Location = new Point(18, cardTop),
                Size = new Size(width - 36, cardH),
                BackColor = _palette.Surface
            };
            card.Paint += (s, e) =>
            {
                if (!SystemInformation.HighContrast)
                {
                    Win11VisualStyle.DrawRoundedCardBorder(e.Graphics, card.ClientRectangle, _palette.Border, 8, 1f);
                }
            };
            Controls.Add(card);

            _bodyBox = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = true,
                BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 8.75f, FontStyle.Regular),
                BackColor = _palette.Surface,
                ForeColor = _palette.Text,
                Location = new Point(10, 10),
                Size = new Size(card.Width - 20, card.Height - 20),
                Text = _bodyText.Replace("\r\n", "\n").Replace("\n", "\r\n"),
                TabStop = true
            };
            _bodyBox.SelectionStart = 0;
            _bodyBox.SelectionLength = 0;
            Win11VisualStyle.ApplyDarkExplorerTheme(_bodyBox, _palette.IsDark);
            card.Controls.Add(_bodyBox);

            int btnY = height - 42;
            bool hasPrimaryAction = !string.IsNullOrEmpty(primaryActionText) && primaryAction != null;
            int rightEdge = width - 18;
            float sysScale = Math.Max(1.0f, DpiScaler.GetSystemDpi() / (float)DpiScaler.BASE_DPI);

            Button closeBtn = new Button
            {
                Text = Loc.T("Btn_Close", "Close"),
                DialogResult = DialogResult.OK,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Location = new Point(rightEdge - 88, btnY),
                Size = new Size(88, 28),
                Cursor = Cursors.Hand
            };
            Win11VisualStyle.StylePillButton(closeBtn, _palette, !hasPrimaryAction);
            Controls.Add(closeBtn);
            rightEdge -= 96;

            if (hasPrimaryAction)
            {
                int measured96;
                using (Font measureFont = new Font("Segoe UI", 8.5f, FontStyle.Bold))
                {
                    measured96 = (int)Math.Ceiling(TextRenderer.MeasureText(primaryActionText, measureFont).Width / sysScale);
                }
                int actW = Math.Max(128, measured96 + 22);
                Button actionBtn = new Button
                {
                    Text = primaryActionText,
                    Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                    Location = new Point(rightEdge - actW, btnY),
                    Size = new Size(actW, 28),
                    Cursor = Cursors.Hand
                };
                Win11VisualStyle.StylePillButton(actionBtn, _palette, true);
                actionBtn.Click += (s, e) =>
                {
                    try { primaryAction(); } catch { }
                };
                Controls.Add(actionBtn);
                rightEdge -= (actW + 8);
            }

            Button copyBtn = new Button
            {
                Text = Loc.T("ThemedInfo_CopySummary", "Copy Summary"),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Location = new Point(rightEdge - 112, btnY),
                Size = new Size(112, 28),
                Cursor = Cursors.Hand
            };
            Win11VisualStyle.StyleModernButton(copyBtn, _palette.Surface2, _palette.Text, _palette.Border, _palette.IsDark);
            copyBtn.Click += (s, e) =>
            {
                try
                {
                    Clipboard.SetText(_bodyText);
                    if (_feedbackLabel != null)
                    {
                        _feedbackLabel.ForeColor = _palette.Success;
                        _feedbackLabel.Text = Loc.T("ThemedInfo_Copied", "✓ Copied summary to clipboard.");
                    }
                }
                catch (Exception ex)
                {
                    if (_feedbackLabel != null)
                    {
                        _feedbackLabel.ForeColor = _palette.Danger;
                        _feedbackLabel.Text = Loc.F("ThemedInfo_ClipboardErr", "Clipboard error: {0}", ex.Message);
                    }
                }
            };
            Controls.Add(copyBtn);
            rightEdge -= 120;

            int leftEdge = 18;
            if (!string.IsNullOrEmpty(leftAction1Text) && leftAction1 != null)
            {
                int m1;
                using (Font mf = new Font("Segoe UI", 8.5f, FontStyle.Bold))
                    m1 = (int)Math.Ceiling(TextRenderer.MeasureText(leftAction1Text, mf).Width / sysScale);
                int w1 = Math.Max(126, m1 + 22);
                _secondaryLeftBtn1 = new Button
                {
                    Text = leftAction1Text,
                    Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                    Location = new Point(leftEdge, btnY),
                    Size = new Size(w1, 28),
                    Cursor = Cursors.Hand
                };
                SetLeftAction1Text(leftAction1Text, leftAction1Highlight);
                _secondaryLeftBtn1.Click += (s, e) =>
                {
                    try { leftAction1(this); } catch { }
                };
                Controls.Add(_secondaryLeftBtn1);
                leftEdge += w1 + 8;
            }

            if (!string.IsNullOrEmpty(leftAction2Text) && leftAction2 != null)
            {
                int m2;
                using (Font mf = new Font("Segoe UI", 8.5f, FontStyle.Bold))
                    m2 = (int)Math.Ceiling(TextRenderer.MeasureText(leftAction2Text, mf).Width / sysScale);
                int w2 = Math.Max(104, m2 + 20);
                _secondaryLeftBtn2 = new Button
                {
                    Text = leftAction2Text,
                    Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                    Location = new Point(leftEdge, btnY),
                    Size = new Size(w2, 28),
                    Cursor = Cursors.Hand
                };
                Win11VisualStyle.StyleModernButton(_secondaryLeftBtn2, _palette.Surface2, _palette.Text, _palette.Border, _palette.IsDark);
                _secondaryLeftBtn2.Click += (s, e) =>
                {
                    try { leftAction2(this); } catch { }
                };
                Controls.Add(_secondaryLeftBtn2);
                leftEdge += w2 + 8;
            }

            _feedbackLabel = new Label
            {
                Text = "",
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                ForeColor = _palette.Success,
                BackColor = _palette.Bg,
                Location = new Point(leftEdge, btnY + 6),
                Size = new Size(Math.Max(20, rightEdge - leftEdge), 18),
                Visible = (rightEdge - leftEdge) >= 60,
                UseMnemonic = false
            };
            Controls.Add(_feedbackLabel);

            AcceptButton = closeBtn;
            CancelButton = closeBtn;
            DpiScaler.Attach(this);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_palette != null)
            {
                Win11VisualStyle.ApplyWindowFrame(this, _palette.IsDark, _palette.Bg, _palette.Text, _palette.WindowBorder);
            }
        }
    }
}
