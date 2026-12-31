using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MiniFanControl
{
    /// <summary>
    /// HWiNFO64-inspired live hardware sensors table with Current / Minimum / Maximum / Average
    /// columns, collapsible hardware groups, Simple / Full view toggle, live search filter,
    /// multi-column split layout when wide, clipboard snapshot export, and detachable Pop-Out window support.
    /// Zero-flicker custom owner-drawn rendering across all 6 UI themes and PerMonitorV2 DPI scaling.
    /// </summary>
    public sealed class LiveSensorsTableControl : DoubleBufferedPanel
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
        private const int EM_SETCUEBANNER = 0x1501;

        private static readonly Font HeaderBtnFont   = new Font("Segoe UI", 8.0f, FontStyle.Bold);
        private static readonly Font ColHeaderFont   = new Font("Segoe UI", 8.0f, FontStyle.Bold);
        private static readonly Font GroupFont       = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        private static readonly Font RowNameFont     = new Font("Segoe UI", 8.25f, FontStyle.Regular);
        private static readonly Font RowNameSimple   = new Font("Segoe UI", 8.75f, FontStyle.Regular);
        private static readonly Font MonoFont        = CreateMonoFont(8.25f, FontStyle.Regular);
        private static readonly Font MonoFontBold    = CreateMonoFont(8.25f, FontStyle.Bold);
        private static readonly Font MonoSimpleBold  = CreateMonoFont(8.75f, FontStyle.Bold);
        private static readonly Font FooterFont      = new Font("Segoe UI", 7.75f, FontStyle.Regular);

        private readonly List<SensorRow> _rows = new List<SensorRow>(128);
        private readonly HashSet<string> _collapsedGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _prevCurrentValues = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<int, Rectangle> _groupHitRects = new Dictionary<int, Rectangle>();

        private readonly VScrollBar _vScroll;
        private readonly TextBox _filterBox;
        private readonly Button _simpleBtn;
        private readonly Button _fullBtn;
        private readonly Button _colsBtn;
        private readonly Button _pauseBtn;
        private readonly Button _resetBtn;
        private readonly Button _copyBtn;
        private readonly Button _popOutBtn;
        private readonly ToolTip _toolTip;

        private FanStatus _lastStatus;
        private TelemetrySessionStats _lastStats;
        private readonly SensorsTableContext _context = new SensorsTableContext();
        private bool _simpleView = false;
        private bool _isPaused = false;
        private bool _isPoppedOut = false;
        private int _columnMode = 0; // 0 = Auto (2 cols when >= 1040px & Full), 1 = 1-Col, 2 = 2-Col
        private int _scrollRow = 0;
        private int _hoverRowIdx = -1;
        private int _selectedRowIdx = -1;
        private string _filterText = "";
        private DateTime _copyFlashUntilUtc = DateTime.MinValue;

        public Func<ThemePalette> PaletteProvider { get; set; }

        public event EventHandler ResetPeaksRequested;
        public event EventHandler PopOutToggleRequested;
        public event EventHandler SimpleViewChanged;

        public bool SimpleView
        {
            get { return _simpleView; }
            set
            {
                if (_simpleView != value)
                {
                    _simpleView = value;
                    _scrollRow = 0;
                    RebuildRows(false);
                    UpdateToolbarStyles();
                    LayoutChrome();
                    Invalidate();
                    EventHandler h = SimpleViewChanged;
                    if (h != null) h(this, EventArgs.Empty);
                }
            }
        }

        public bool IsPoppedOut
        {
            get { return _isPoppedOut; }
            set
            {
                if (_isPoppedOut != value)
                {
                    _isPoppedOut = value;
                    UpdatePopOutButtonText();
                    UpdateToolbarStyles();
                    LayoutChrome();
                    Invalidate();
                }
            }
        }

        public bool IsPaused
        {
            get { return _isPaused; }
            set
            {
                if (_isPaused != value)
                {
                    _isPaused = value;
                    if (_pauseBtn != null) _pauseBtn.Text = _isPaused ? Loc.T("Sensors_Resume", "▶ Resume") : Loc.T("Sensors_Pause", "Pause");
                    UpdateToolbarStyles();
                    LayoutChrome();
                    Invalidate();
                }
            }
        }

        public int ColumnMode
        {
            get { return _columnMode; }
            set
            {
                int clamped = Math.Max(0, Math.Min(2, value));
                if (_columnMode != clamped)
                {
                    _columnMode = clamped;
                    UpdateColsButtonText();
                    LayoutChrome();
                    UpdateScrollBounds();
                    Invalidate();
                }
            }
        }

        public string FilterText
        {
            get { return _filterText; }
            set
            {
                string next = value ?? "";
                if (_filterText != next)
                {
                    _filterText = next;
                    if (_filterBox != null && _filterBox.Text != next)
                        _filterBox.Text = next;
                    _scrollRow = 0;
                    RebuildRows(false);
                    Invalidate();
                }
            }
        }

        public int VisibleRowCount { get { return _rows.Count; } }

        internal IList<SensorRow> TestRows { get { return _rows; } }
        internal Button TestSimpleBtn { get { return _simpleBtn; } }
        internal Button TestFullBtn { get { return _fullBtn; } }
        internal Button TestPopOutBtn { get { return _popOutBtn; } }
        internal TextBox TestFilterBox { get { return _filterBox; } }

        public LiveSensorsTableControl()
        {
            TabStop = true;
            AccessibleName = "Live Hardware Sensors Table";
            AccessibleDescription = "HWiNFO64-style live sensor table showing Current, Minimum, Maximum, and Average readings across all monitored hardware.";
            AccessibleRole = AccessibleRole.Table;

            _simpleBtn = CreateHeaderButton(Loc.T("Sensors_Simple", "Simple"));
            _simpleBtn.Click += (s, e) => { SimpleView = true; };
            Controls.Add(_simpleBtn);

            _fullBtn = CreateHeaderButton(Loc.T("Sensors_Full", "Full"));
            _fullBtn.Click += (s, e) => { SimpleView = false; };
            Controls.Add(_fullBtn);

            _filterBox = new TextBox
            {
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Regular),
                AccessibleName = "Filter Sensors"
            };
            _filterBox.HandleCreated += (s, e) =>
            {
                try { SendMessage(_filterBox.Handle, EM_SETCUEBANNER, (IntPtr)1, Loc.T("Sensors_FilterHint", "Filter sensors...")); } catch { }
            };
            _filterBox.TextChanged += (s, e) =>
            {
                _filterText = (_filterBox.Text ?? "").Trim();
                _scrollRow = 0;
                RebuildRows(false);
                Invalidate();
            };
            _filterBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape && !string.IsNullOrEmpty(_filterBox.Text))
                {
                    _filterBox.Text = "";
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            };
            Controls.Add(_filterBox);

            _colsBtn = CreateHeaderButton(Loc.T("Sensors_ColsAuto", "Cols: Auto"));
            _colsBtn.Click += (s, e) =>
            {
                ColumnMode = (_columnMode + 1) % 3;
            };
            Controls.Add(_colsBtn);

            _pauseBtn = CreateHeaderButton(Loc.T("Sensors_Pause", "Pause"));
            _pauseBtn.Click += (s, e) => { IsPaused = !IsPaused; };
            Controls.Add(_pauseBtn);

            _resetBtn = CreateHeaderButton(Loc.T("Btn_Reset", "Reset"));
            _resetBtn.Click += (s, e) =>
            {
                EventHandler h = ResetPeaksRequested;
                if (h != null) h(this, EventArgs.Empty);
            };
            Controls.Add(_resetBtn);

            _copyBtn = CreateHeaderButton(Loc.T("Sensors_Copy", "Copy"));
            _copyBtn.Click += (s, e) => CopyTableToClipboard();
            Controls.Add(_copyBtn);

            _popOutBtn = CreateHeaderButton(Loc.T("Sensors_PopOut", "⧉ Pop Out"));
            _popOutBtn.Click += (s, e) =>
            {
                EventHandler h = PopOutToggleRequested;
                if (h != null) h(this, EventArgs.Empty);
            };
            Controls.Add(_popOutBtn);

            _toolTip = new ToolTip { InitialDelay = 350, AutoPopDelay = 8000, ShowAlways = true };
            UpdatePopOutButtonText();

            _vScroll = new VScrollBar
            {
                Minimum = 0,
                Maximum = 0,
                SmallChange = 1,
                LargeChange = 10,
                Visible = false
            };
            _vScroll.Scroll += (s, e) =>
            {
                _scrollRow = Math.Max(0, e.NewValue);
                Invalidate();
            };
            Controls.Add(_vScroll);

            SizeChanged += (s, e) =>
            {
                LayoutChrome();
                UpdateScrollBounds();
                Invalidate();
            };

            LayoutChrome();
            UpdateToolbarStyles();
        }

        private static Button CreateHeaderButton(string text)
        {
            Button b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                Font = HeaderBtnFont,
                TextAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand,
                Padding = new Padding(0),
                UseMnemonic = false
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        private int MeasureHeaderButtonWidth(Button btn, float sc, int minLogicalW)
        {
            string txt = (btn != null && btn.Text != null) ? btn.Text : "";
            Font f = (btn != null && btn.Font != null) ? btn.Font : HeaderBtnFont;
            Size sz = TextRenderer.MeasureText(txt, f, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            return Math.Max(DpiScaler.Scale(minLogicalW, sc), sz.Width + DpiScaler.Scale(16, sc));
        }

        public void ApplyLocalization()
        {
            if (_simpleBtn != null) _simpleBtn.Text = Loc.T("Sensors_Simple", "Simple");
            if (_fullBtn != null) _fullBtn.Text = Loc.T("Sensors_Full", "Full");
            if (_pauseBtn != null) _pauseBtn.Text = _isPaused ? Loc.T("Sensors_Resume", "▶ Resume") : Loc.T("Sensors_Pause", "Pause");
            if (_resetBtn != null) _resetBtn.Text = Loc.T("Btn_Reset", "Reset");
            if (_copyBtn != null && _copyFlashUntilUtc == DateTime.MinValue) _copyBtn.Text = Loc.T("Sensors_Copy", "Copy");
            if (_filterBox != null && _filterBox.IsHandleCreated)
            {
                try { SendMessage(_filterBox.Handle, EM_SETCUEBANNER, (IntPtr)1, Loc.T("Sensors_FilterHint", "Filter sensors...")); } catch { }
            }
            UpdateColsButtonText();
            UpdatePopOutButtonText();
            LayoutChrome();
            Invalidate();
        }

        private void UpdatePopOutButtonText()
        {
            if (_popOutBtn != null)
            {
                _popOutBtn.Text = _isPoppedOut ? Loc.T("Sensors_Dock", "↙ Dock") : Loc.T("Sensors_PopOut", "⧉ Pop Out");
                if (_toolTip != null)
                {
                    _toolTip.SetToolTip(_popOutBtn, _isPoppedOut
                        ? Loc.T("Tip_Dock_Sensors", "Snap the Sensors table back into the main window")
                        : Loc.T("Tip_PopOut_Sensors", "Detach into an always-on-top window (stays live even when main window is minimized or in tray)"));
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _toolTip != null)
            {
                try { _toolTip.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        private void UpdateColsButtonText()
        {
            if (_colsBtn == null) return;
            if (_columnMode == 1) _colsBtn.Text = Loc.T("Sensors_Cols1", "Cols: 1");
            else if (_columnMode == 2) _colsBtn.Text = Loc.T("Sensors_Cols2", "Cols: 2");
            else _colsBtn.Text = Loc.T("Sensors_ColsAuto", "Cols: Auto");
        }

        public void SetHardwareContext(
            string systemTitle,
            string cpuTitle,
            string boardTitle,
            string primaryFanLabel,
            string secondaryFanLabel,
            bool hasDualFans,
            bool isDesktopPlatform = false)
        {
            _context.SystemTitle = !string.IsNullOrEmpty(systemTitle) ? systemTitle : "System";
            _context.CpuTitle = !string.IsNullOrEmpty(cpuTitle) ? cpuTitle : "CPU";
            _context.BoardTitle = !string.IsNullOrEmpty(boardTitle) ? boardTitle : "Motherboard";
            _context.PrimaryFanLabel = !string.IsNullOrEmpty(primaryFanLabel) ? primaryFanLabel : "APU Fan";
            _context.SecondaryFanLabel = !string.IsNullOrEmpty(secondaryFanLabel) ? secondaryFanLabel : "Sys Fan";
            _context.HasDualFans = hasDualFans;
            _context.IsDesktopPlatform = isDesktopPlatform;
        }

        public void UpdateData(
            FanStatus st,
            TelemetrySessionStats stats,
            bool useFahrenheit,
            string[] fanTargetSummaries)
        {
            _lastStatus = st;
            _lastStats = stats;
            _context.UseFahrenheit = useFahrenheit;
            if (fanTargetSummaries != null)
            {
                for (int i = 0; i < _context.FanTargetSummaries.Length && i < fanTargetSummaries.Length; i++)
                    _context.FanTargetSummaries[i] = fanTargetSummaries[i];
            }
            if (_isPaused) return;
            if (!Visible && !_isPoppedOut) return;
            RebuildRows(true);
            Invalidate();
        }

        public void ForceRefreshNow()
        {
            RebuildRows(false);
            LayoutChrome();
            UpdateToolbarStyles();
            Invalidate();
        }

        public void ApplyTheme(ThemePalette pal)
        {
            if (pal == null) return;
            BackColor = pal.Surface;
            UpdateToolbarStyles();
            Invalidate();
        }

        public void ToggleGroup(string groupKey)
        {
            if (string.IsNullOrEmpty(groupKey)) return;
            if (_collapsedGroups.Contains(groupKey))
                _collapsedGroups.Remove(groupKey);
            else
                _collapsedGroups.Add(groupKey);
            RebuildRows(false);
            Invalidate();
        }

        public bool IsGroupCollapsed(string groupKey)
        {
            return !string.IsNullOrEmpty(groupKey) && _collapsedGroups.Contains(groupKey);
        }

        public string BuildClipboardText()
        {
            return LiveSensorsRowBuilder.BuildClipboardText(_rows);
        }

        private void CopyTableToClipboard()
        {
            try
            {
                string txt = BuildClipboardText();
                if (!string.IsNullOrEmpty(txt))
                {
                    Clipboard.SetText(txt);
                    _copyFlashUntilUtc = DateTime.UtcNow.AddSeconds(2.0);
                    if (_copyBtn != null) _copyBtn.Text = Loc.T("Sensors_Copied", "✓ Copied");
                    LayoutChrome();
                    Invalidate();
                }
            }
            catch { }
        }

        private ThemePalette GetPalette()
        {
            ThemePalette pal = PaletteProvider != null ? PaletteProvider() : null;
            return pal ?? ThemePalette.Resolve(ThemePreference.Dark, true);
        }

        private void UpdateToolbarStyles()
        {
            ThemePalette pal = GetPalette();
            BackColor = pal.Surface;
            Win11VisualStyle.StylePillButton(_simpleBtn, pal, _simpleView);
            Win11VisualStyle.StylePillButton(_fullBtn, pal, !_simpleView);
            Win11VisualStyle.StyleModernButton(_colsBtn, pal.Surface2, pal.Text, pal.Border, pal.IsDark);
            Win11VisualStyle.StyleModernButton(_pauseBtn,
                _isPaused ? pal.Warning : pal.Surface2,
                _isPaused ? Color.Black : pal.Text,
                _isPaused ? pal.Warning : pal.Border,
                pal.IsDark);
            Win11VisualStyle.StyleModernButton(_resetBtn, pal.Surface2, pal.Text, pal.Border, pal.IsDark);
            Win11VisualStyle.StyleModernButton(_copyBtn, pal.Surface2, pal.Text, pal.Border, pal.IsDark);
            Win11VisualStyle.StyleModernButton(_popOutBtn,
                _isPoppedOut ? pal.Accent : pal.Surface2,
                _isPoppedOut ? pal.ActiveFg : pal.Text,
                _isPoppedOut ? pal.Accent : pal.Border,
                pal.IsDark || _isPoppedOut);

            if (_filterBox != null)
            {
                _filterBox.BackColor = pal.IsDark ? pal.Bg : Color.White;
                _filterBox.ForeColor = pal.Text;
            }
            if (_colsBtn != null)
            {
                _colsBtn.Visible = !_simpleView;
            }
            if (_vScroll != null)
            {
                Win11VisualStyle.ApplyDarkExplorerTheme(_vScroll, pal.IsDark);
            }
            UpdateColsButtonText();
            UpdatePopOutButtonText();
        }

        private int GetHeaderHeight(float sc) { return DpiScaler.Scale(32, sc); }
        private int GetColHeaderHeight(float sc) { return DpiScaler.Scale(22, sc); }
        private int GetFooterHeight(float sc) { return DpiScaler.Scale(20, sc); }
        private int GetRowHeight(float sc) { return DpiScaler.Scale(_simpleView ? 24 : 20, sc); }

        private int GetEffectiveColumnCount()
        {
            if (_simpleView) return 1;
            if (_columnMode == 1) return 1;
            float sc = DpiScaler.GetControlScale(this);
            if (_columnMode == 2) return ClientSize.Width >= DpiScaler.Scale(920, sc) ? 2 : 1;
            return ClientSize.Width >= DpiScaler.Scale(980, sc) ? 2 : 1;
        }

        private void LayoutChrome()
        {
            int cw = ClientSize.Width;
            int ch = ClientSize.Height;
            if (cw <= 0 || ch <= 0) return;

            float sc = DpiScaler.GetControlScale(this);
            int pad = DpiScaler.Scale(6, sc);
            int topY = DpiScaler.Scale(4, sc);
            int btnH = DpiScaler.Scale(24, sc);
            int gap = DpiScaler.Scale(4, sc);

            // Left: Simple | Full segmented toggle (measured dynamically so bold text never clips or wraps)
            int x = pad;
            int wSimple = MeasureHeaderButtonWidth(_simpleBtn, sc, 60);
            int wFull = MeasureHeaderButtonWidth(_fullBtn, sc, 46);
            _simpleBtn.Bounds = new Rectangle(x, topY, wSimple, btnH); x += wSimple + DpiScaler.Scale(2, sc);
            _fullBtn.Bounds = new Rectangle(x, topY, wFull, btnH); x += wFull + DpiScaler.Scale(8, sc);

            // Right: PopOut | Copy | Reset | Pause | [Cols]
            int wPop = MeasureHeaderButtonWidth(_popOutBtn, sc, 76);
            int wCopy = MeasureHeaderButtonWidth(_copyBtn, sc, 54);
            int wReset = MeasureHeaderButtonWidth(_resetBtn, sc, 56);
            int wPause = MeasureHeaderButtonWidth(_pauseBtn, sc, 60);
            int wCols = MeasureHeaderButtonWidth(_colsBtn, sc, 74);

            int rx = cw - pad;
            rx -= wPop; _popOutBtn.Bounds = new Rectangle(rx, topY, wPop, btnH); rx -= gap;
            rx -= wCopy; _copyBtn.Bounds = new Rectangle(rx, topY, wCopy, btnH); rx -= gap;
            rx -= wReset; _resetBtn.Bounds = new Rectangle(rx, topY, wReset, btnH); rx -= gap;
            rx -= wPause; _pauseBtn.Bounds = new Rectangle(rx, topY, wPause, btnH); rx -= gap;
            if (!_simpleView && rx - x >= wCols + DpiScaler.Scale(68, sc))
            {
                rx -= wCols;
                _colsBtn.Bounds = new Rectangle(rx, topY, wCols, btnH);
                _colsBtn.Visible = true;
                rx -= gap;
            }
            else
            {
                _colsBtn.Visible = false;
            }

            // Middle: live search/filter box
            int availFilter = rx - x - DpiScaler.Scale(4, sc);
            int filterW = Math.Max(DpiScaler.Scale(64, sc), Math.Min(DpiScaler.Scale(240, sc), availFilter));
            _filterBox.Bounds = new Rectangle(x, topY + DpiScaler.Scale(1, sc), filterW, btnH - DpiScaler.Scale(2, sc));
            _filterBox.Visible = (availFilter >= DpiScaler.Scale(64, sc));

            // Scrollbar on right of table body
            int bodyTop = GetHeaderHeight(sc) + GetColHeaderHeight(sc);
            int bodyH = Math.Max(10, ch - bodyTop - GetFooterHeight(sc));
            int sbW = SystemInformation.VerticalScrollBarWidth;
            _vScroll.Bounds = new Rectangle(cw - sbW - 1, bodyTop, sbW, bodyH);
        }

        private int GetTwoColSplitIndex()
        {
            return LiveSensorsRowBuilder.ComputeTwoColSplitIndex(_rows);
        }

        private void UpdateScrollBounds()
        {
            float sc = DpiScaler.GetControlScale(this);
            int bodyTop = GetHeaderHeight(sc) + GetColHeaderHeight(sc);
            int bodyH = Math.Max(1, ClientSize.Height - bodyTop - GetFooterHeight(sc));
            int rowH = Math.Max(12, GetRowHeight(sc));
            int visiblePerCol = Math.Max(1, bodyH / rowH);
            int cols = GetEffectiveColumnCount();
            int split = cols == 2 ? GetTwoColSplitIndex() : _rows.Count;
            int rowsPerCol = cols == 2 ? Math.Max(split, _rows.Count - split) : _rows.Count;

            if (rowsPerCol <= visiblePerCol)
            {
                _scrollRow = 0;
                _vScroll.Visible = false;
                _vScroll.Maximum = 0;
                _vScroll.Value = 0;
            }
            else
            {
                int maxScroll = Math.Max(0, rowsPerCol - visiblePerCol);
                if (_scrollRow > maxScroll) _scrollRow = maxScroll;
                _vScroll.Minimum = 0;
                _vScroll.LargeChange = Math.Max(1, visiblePerCol);
                _vScroll.SmallChange = 1;
                _vScroll.Maximum = maxScroll + _vScroll.LargeChange - 1;
                _vScroll.Value = Math.Max(_vScroll.Minimum, Math.Min(maxScroll, _scrollRow));
                _vScroll.Visible = true;
            }
        }

        private void RebuildRows(bool trackDeltas)
        {
            LiveSensorsRowBuilder.PopulateRows(
                _rows, _lastStatus, _lastStats, _context,
                _simpleView, _filterText, _collapsedGroups, _prevCurrentValues, trackDeltas);
            UpdateScrollBounds();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!_vScroll.Visible) return;
            int deltaRows = e.Delta > 0 ? -3 : 3;
            int maxVal = Math.Max(0, _vScroll.Maximum - _vScroll.LargeChange + 1);
            int next = Math.Max(0, Math.Min(maxVal, _scrollRow + deltaRows));
            if (next != _scrollRow)
            {
                _scrollRow = next;
                _vScroll.Value = next;
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = HitTestRow(e.Location);
            if (hit != _hoverRowIdx)
            {
                _hoverRowIdx = hit;
                Cursor = (hit >= 0 && hit < _rows.Count && _rows[hit].IsGroupHeader) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverRowIdx != -1)
            {
                _hoverRowIdx = -1;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button == MouseButtons.Right)
            {
                EventHandler h = ResetPeaksRequested;
                if (h != null) h(this, EventArgs.Empty);
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                int hit = HitTestRow(e.Location);
                if (hit >= 0 && hit < _rows.Count)
                {
                    _selectedRowIdx = hit;
                    if (_rows[hit].IsGroupHeader)
                    {
                        ToggleGroup(_rows[hit].GroupKey);
                    }
                    else
                    {
                        Invalidate();
                    }
                }
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up:
                case Keys.Down:
                case Keys.PageUp:
                case Keys.PageDown:
                case Keys.Home:
                case Keys.End:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_rows.Count == 0) return;
            if (e.KeyCode == Keys.Down)
            {
                _selectedRowIdx = Math.Min(_rows.Count - 1, _selectedRowIdx + 1);
                EnsureSelectedVisible();
                Invalidate();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Up)
            {
                _selectedRowIdx = Math.Max(0, _selectedRowIdx - 1);
                EnsureSelectedVisible();
                Invalidate();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                if (_selectedRowIdx >= 0 && _selectedRowIdx < _rows.Count && _rows[_selectedRowIdx].IsGroupHeader)
                {
                    ToggleGroup(_rows[_selectedRowIdx].GroupKey);
                    e.Handled = true;
                }
            }
            else if (e.KeyCode == Keys.Home)
            {
                _selectedRowIdx = 0;
                _scrollRow = 0;
                if (_vScroll.Visible) _vScroll.Value = 0;
                Invalidate();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.End)
            {
                _selectedRowIdx = _rows.Count - 1;
                EnsureSelectedVisible();
                Invalidate();
                e.Handled = true;
            }
        }

        private void EnsureSelectedVisible()
        {
            if (!_vScroll.Visible || _selectedRowIdx < 0) return;
            float sc = DpiScaler.GetControlScale(this);
            int cols = GetEffectiveColumnCount();
            int split = cols == 2 ? GetTwoColSplitIndex() : _rows.Count;
            int localIdx = cols == 2 && _selectedRowIdx >= split ? (_selectedRowIdx - split) : _selectedRowIdx;
            int bodyTop = GetHeaderHeight(sc) + GetColHeaderHeight(sc);
            int bodyH = Math.Max(1, ClientSize.Height - bodyTop - GetFooterHeight(sc));
            int vis = Math.Max(1, bodyH / Math.Max(12, GetRowHeight(sc)));
            int maxVal = Math.Max(0, _vScroll.Maximum - _vScroll.LargeChange + 1);
            if (localIdx < _scrollRow) _scrollRow = Math.Max(0, localIdx);
            else if (localIdx >= _scrollRow + vis) _scrollRow = Math.Min(maxVal, localIdx - vis + 1);
            _vScroll.Value = Math.Max(0, Math.Min(maxVal, _scrollRow));
        }

        private int HitTestRow(Point pt)
        {
            foreach (KeyValuePair<int, Rectangle> kv in _groupHitRects)
            {
                if (kv.Value.Contains(pt)) return kv.Key;
            }
            float sc = DpiScaler.GetControlScale(this);
            int bodyTop = GetHeaderHeight(sc) + GetColHeaderHeight(sc);
            int bodyBot = ClientSize.Height - GetFooterHeight(sc);
            if (pt.Y < bodyTop || pt.Y >= bodyBot) return -1;
            int sbW = _vScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0;
            int usableW = Math.Max(1, ClientSize.Width - sbW - 2);
            int cols = GetEffectiveColumnCount();
            int rowH = Math.Max(12, GetRowHeight(sc));
            int localRow = (pt.Y - bodyTop) / rowH + _scrollRow;
            int split = cols == 2 ? GetTwoColSplitIndex() : _rows.Count;
            int col = (cols == 2 && pt.X >= usableW / 2) ? 1 : 0;
            int colStart = (col == 0) ? 0 : split;
            int colCount = (col == 0) ? split : (_rows.Count - split);
            if (localRow < 0 || localRow >= colCount) return -1;
            int idx = colStart + localRow;
            return (idx >= 0 && idx < _rows.Count) ? idx : -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            if (_copyFlashUntilUtc != DateTime.MinValue && DateTime.UtcNow > _copyFlashUntilUtc)
            {
                _copyFlashUntilUtc = DateTime.MinValue;
                if (_copyBtn != null) _copyBtn.Text = Loc.T("Sensors_Copy", "Copy");
                LayoutChrome();
            }

            ThemePalette pal = GetPalette();
            int cw = ClientSize.Width;
            int ch = ClientSize.Height;
            if (cw <= 0 || ch <= 0) return;

            float sc = DpiScaler.GetControlScale(this);
            int hdrH = GetHeaderHeight(sc);
            int colHdrH = GetColHeaderHeight(sc);
            int ftrH = GetFooterHeight(sc);
            int rowH = Math.Max(12, GetRowHeight(sc));
            int sbW = _vScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0;
            int usableW = Math.Max(10, cw - sbW - 2);
            int cols = GetEffectiveColumnCount();
            int colW = cols == 2 ? (usableW / 2) : usableW;

            Color bg = pal.IsDark ? pal.Bg : Color.White;
            Color altRowBg = pal.IsDark
                ? Win11VisualStyle.Blend(pal.Bg, pal.Surface, 0.45f)
                : (pal.IsXmas ? Color.FromArgb(0xFA, 0xFA, 0xFA) : Color.FromArgb(0xF8, 0xFA, 0xFC));
            Color groupBg = pal.IsDark
                ? Win11VisualStyle.Blend(pal.Surface, pal.Accent, 0.14f)
                : (pal.IsXmas ? Win11VisualStyle.Blend(Color.FromArgb(0xF4, 0xF4, 0xF5), pal.Accent, 0.08f) : Color.FromArgb(0xEE, 0xF2, 0xF7));
            Color colHdrBg = pal.Surface2;
            Color gridLine = pal.IsDark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(26, 0, 0, 0);
            Color hoverBg = Win11VisualStyle.Blend(bg, pal.Accent, pal.IsDark ? 0.18f : 0.10f);
            Color deltaBg = pal.IsStandbyOled
                ? Color.FromArgb(72, 0xFF, 0x55, 0x22)
                : (pal.IsXmas
                    ? Color.FromArgb(42, 0xDC, 0x26, 0x26)
                    : (pal.IsRadeon
                        ? Color.FromArgb(75, 0xF9, 0x73, 0x16)
                        : (pal.IsAfterburner
                            ? Color.FromArgb(55, 0x00, 0xE6, 0x76)
                            : (pal.IsDark ? Color.FromArgb(62, 0xF5, 0x9E, 0x0B) : Color.FromArgb(42, 0xEA, 0x58, 0x0C)))));

            // Toolbar background
            using (SolidBrush topBr = new SolidBrush(pal.Surface))
            {
                g.FillRectangle(topBr, 0, 0, cw, hdrH);
            }

            // Table body background
            int bodyTop = hdrH + colHdrH;
            int bodyH = Math.Max(0, ch - bodyTop - ftrH);
            using (SolidBrush bodyBr = new SolidBrush(bg))
            {
                g.FillRectangle(bodyBr, 1, bodyTop, Math.Max(0, cw - 2), bodyH);
            }

            // Column Header Strip (drawn once per column pane)
            using (SolidBrush chBr = new SolidBrush(colHdrBg))
            {
                g.FillRectangle(chBr, 1, hdrH, Math.Max(0, cw - 2), colHdrH);
            }

            _groupHitRects.Clear();
            int split = cols == 2 ? GetTwoColSplitIndex() : _rows.Count;
            int visRows = Math.Max(1, bodyH / rowH + 1);

            for (int c = 0; c < cols; c++)
            {
                int paneX = 1 + c * colW;
                int paneW = (c == cols - 1) ? (usableW - c * colW) : colW;

                // Compute 5-column widths within pane
                int numColW = cols == 1
                    ? Math.Max(DpiScaler.Scale(68, sc), Math.Min(DpiScaler.Scale(106, sc), paneW / 7))
                    : Math.Max(DpiScaler.Scale(58, sc), Math.Min(DpiScaler.Scale(82, sc), paneW / 7));
                int curColW = cols == 1
                    ? Math.Max(DpiScaler.Scale(96, sc), Math.Min(DpiScaler.Scale(176, sc), paneW / 4))
                    : Math.Max(DpiScaler.Scale(78, sc), Math.Min(DpiScaler.Scale(128, sc), paneW / 4));
                int sensorColW = Math.Max(DpiScaler.Scale(90, sc), paneW - curColW - numColW * 3 - DpiScaler.Scale(8, sc));

                int xSensor = paneX + DpiScaler.Scale(6, sc);
                int xCur = paneX + sensorColW + DpiScaler.Scale(6, sc);
                int xMin = xCur + curColW;
                int xMax = xMin + numColW;
                int xAvg = xMax + numColW;

                // Column header text
                TextFormatFlags leftFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
                TextFormatFlags rightFlags = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
                int padR = DpiScaler.Scale(6, sc);

                TextRenderer.DrawText(g, "Sensor", ColHeaderFont, new Rectangle(xSensor, hdrH, sensorColW, colHdrH), pal.TextDim, leftFlags);
                TextRenderer.DrawText(g, "Current", ColHeaderFont, new Rectangle(xCur, hdrH, curColW - padR, colHdrH), pal.TextDim, rightFlags);
                TextRenderer.DrawText(g, "Min", ColHeaderFont, new Rectangle(xMin, hdrH, numColW - padR, colHdrH), pal.TextDim, rightFlags);
                TextRenderer.DrawText(g, "Max", ColHeaderFont, new Rectangle(xMax, hdrH, numColW - padR, colHdrH), pal.TextDim, rightFlags);
                TextRenderer.DrawText(g, "Avg", ColHeaderFont, new Rectangle(xAvg, hdrH, numColW - padR, colHdrH), pal.TextDim, rightFlags);

                // Rows for this pane
                GraphicsState gs = g.Save();
                try
                {
                    g.SetClip(new Rectangle(paneX, bodyTop, paneW, bodyH));
                    int colStart = (c == 0) ? 0 : split;
                    int colCount = (c == 0) ? split : (_rows.Count - split);
                    for (int rLocal = 0; rLocal < visRows; rLocal++)
                    {
                        int srcLocal = _scrollRow + rLocal;
                        if (srcLocal >= colCount) break;
                        int rowIdx = colStart + srcLocal;
                        if (rowIdx >= _rows.Count) break;

                        SensorRow row = _rows[rowIdx];
                        int y = bodyTop + rLocal * rowH;
                        Rectangle rowRect = new Rectangle(paneX, y, paneW, rowH);

                        if (row.IsGroupHeader)
                        {
                            _groupHitRects[rowIdx] = rowRect;
                            using (SolidBrush gb = new SolidBrush(rowIdx == _hoverRowIdx ? hoverBg : groupBg))
                            {
                                g.FillRectangle(gb, rowRect);
                            }
                            using (SolidBrush acc = new SolidBrush(pal.Accent))
                            {
                                g.FillRectangle(acc, paneX + 1, y + 2, Math.Max(2, DpiScaler.Scale(3, sc)), rowH - 4);
                            }
                            bool collapsed = string.IsNullOrEmpty(_filterText) && _collapsedGroups.Contains(row.GroupKey);
                            string chevron = collapsed ? "▸ " : "▾ ";
                            TextRenderer.DrawText(g, chevron + row.Name, GroupFont,
                                new Rectangle(xSensor + DpiScaler.Scale(3, sc), y, paneW - DpiScaler.Scale(12, sc), rowH),
                                pal.Text, leftFlags);
                        }
                        else
                        {
                            Color rBg = (rowIdx == _hoverRowIdx || rowIdx == _selectedRowIdx)
                                ? hoverBg
                                : ((srcLocal % 2 == 1) ? altRowBg : bg);
                            using (SolidBrush rb = new SolidBrush(rBg))
                            {
                                g.FillRectangle(rb, rowRect);
                            }

                            // Subtle HWiNFO-style current-cell highlight when value changed or warning/danger
                            if (row.Severity == SensorSeverity.Danger)
                            {
                                using (SolidBrush db = new SolidBrush(Color.FromArgb(pal.IsDark ? 85 : 48, pal.Danger)))
                                    g.FillRectangle(db, xCur, y + 1, curColW - 2, rowH - 2);
                            }
                            else if (row.Severity == SensorSeverity.Warning)
                            {
                                using (SolidBrush wb = new SolidBrush(Color.FromArgb(pal.IsDark ? 75 : 42, pal.Warning)))
                                    g.FillRectangle(wb, xCur, y + 1, curColW - 2, rowH - 2);
                            }
                            else if (row.ChangedSinceLastTick)
                            {
                                using (SolidBrush cb = new SolidBrush(deltaBg))
                                    g.FillRectangle(cb, xCur, y + 1, curColW - 2, rowH - 2);
                            }

                            // Kind color indicator dot
                            int indentPx = DpiScaler.Scale(row.IndentLevel * 12, sc);
                            Color kindCol = ResolveKindColor(row.Kind, pal);
                            int dotSz = Math.Max(4, DpiScaler.Scale(5, sc));
                            using (SolidBrush dotBr = new SolidBrush(kindCol))
                            {
                                g.FillEllipse(dotBr, xSensor + indentPx, y + (rowH - dotSz) / 2, dotSz, dotSz);
                            }

                            int nameX = xSensor + indentPx + dotSz + DpiScaler.Scale(5, sc);
                            int nameW = Math.Max(20, xCur - nameX - DpiScaler.Scale(4, sc));
                            Font nameF = _simpleView ? RowNameSimple : RowNameFont;
                            Font curF = _simpleView ? MonoSimpleBold : MonoFontBold;
                            Color curFg = row.Severity == SensorSeverity.Danger
                                ? pal.Danger
                                : (row.Severity == SensorSeverity.Warning ? pal.Warning : pal.Text);

                            TextRenderer.DrawText(g, row.Name, nameF, new Rectangle(nameX, y, nameW, rowH), pal.Text, leftFlags);
                            TextRenderer.DrawText(g, row.Current, curF, new Rectangle(xCur, y, curColW - padR, rowH), curFg, rightFlags);
                            TextRenderer.DrawText(g, row.Min, MonoFont, new Rectangle(xMin, y, numColW - padR, rowH), pal.TextDim, rightFlags);
                            TextRenderer.DrawText(g, row.Max, MonoFont, new Rectangle(xMax, y, numColW - padR, rowH), pal.TextDim, rightFlags);
                            TextRenderer.DrawText(g, row.Avg, MonoFont, new Rectangle(xAvg, y, numColW - padR, rowH), pal.TextDim, rightFlags);
                        }

                        using (Pen lp = new Pen(gridLine, 1f))
                        {
                            g.DrawLine(lp, paneX, y + rowH - 1, paneX + paneW, y + rowH - 1);
                        }
                    }
                }
                finally
                {
                    g.Restore(gs);
                }

                // Pane divider line in 2-column mode
                if (cols == 2 && c == 0)
                {
                    using (Pen divP = new Pen(pal.Border, 1.2f))
                    {
                        g.DrawLine(divP, paneX + paneW, hdrH, paneX + paneW, ch - ftrH);
                    }
                }
            }

            // Footer status bar (HWiNFO64-style elapsed session timer + row count)
            int ftrY = ch - ftrH;
            using (SolidBrush fb = new SolidBrush(pal.Surface))
            {
                g.FillRectangle(fb, 1, ftrY, Math.Max(0, cw - 2), ftrH - 1);
            }
            using (Pen fp = new Pen(pal.Border, 1f))
            {
                g.DrawLine(fp, 1, hdrH, cw - 2, hdrH);
                g.DrawLine(fp, 1, bodyTop, cw - 2, bodyTop);
                g.DrawLine(fp, 1, ftrY, cw - 2, ftrY);
            }

            TimeSpan elapsed = (_lastStats != null && _lastStats.SessionStartedUtc != DateTime.MinValue)
                ? (DateTime.UtcNow - _lastStats.SessionStartedUtc)
                : TimeSpan.Zero;
            if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
            string timerStr = string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", (int)elapsed.TotalHours, elapsed.Minutes, elapsed.Seconds);
            string modeLabel = _simpleView
                ? "Simple View"
                : (cols == 2
                    ? "Full HWiNFO View (2-Col)"
                    : (_columnMode == 2 ? "Full HWiNFO View (Pop Out or widen for 2-Col)" : "Full HWiNFO View"));
            string footerLeft = string.Format(CultureInfo.InvariantCulture, "{0} • {1} rows{2} • Right-click to reset Min/Max",
                modeLabel, _rows.Count, _isPaused ? " • PAUSED" : "");
            TextRenderer.DrawText(g, footerLeft, FooterFont,
                new Rectangle(DpiScaler.Scale(6, sc), ftrY, Math.Max(40, cw - DpiScaler.Scale(80, sc)), ftrH),
                pal.TextDim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, "⏱ " + timerStr, FooterFont,
                new Rectangle(cw - DpiScaler.Scale(78, sc), ftrY, DpiScaler.Scale(72, sc), ftrH),
                pal.TextDim, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            // Outer border
            Win11VisualStyle.DrawRoundedCardBorder(g, new Rectangle(0, 0, cw, ch), pal.Border, DpiScaler.Scale(6, sc), 1f);
        }

        private static Color ResolveKindColor(SensorValueKind kind, ThemePalette pal)
        {
            if (pal.IsStandbyOled)
            {
                switch (kind)
                {
                    case SensorValueKind.Temperature:
                    case SensorValueKind.Power:
                    case SensorValueKind.Fps:
                        return pal.Accent; // Signal Vermilion Orange
                    case SensorValueKind.Clock:
                    case SensorValueKind.Fan:
                        return Color.FromArgb(0xE4, 0xE4, 0xE7); // Titanium Silver
                    case SensorValueKind.Percent:
                    case SensorValueKind.Voltage:
                        return Color.FromArgb(0xA1, 0xA1, 0xAA); // Brushed Steel
                    default:
                        return pal.TextDim;
                }
            }
            if (pal.IsXmas)
            {
                switch (kind)
                {
                    case SensorValueKind.Temperature:
                    case SensorValueKind.Power:
                    case SensorValueKind.Fps:
                        return pal.Accent; // Crimson
                    case SensorValueKind.Flag:
                        return pal.TextDim;
                    default:
                        return pal.SecondaryAccent; // Charcoal
                }
            }
            if (pal.IsAfterburner)
            {
                switch (kind)
                {
                    case SensorValueKind.Temperature:
                    case SensorValueKind.Power:
                        return pal.Warning; // Amber
                    case SensorValueKind.Clock:
                    case SensorValueKind.Percent:
                        return pal.Accent; // Toxic Green
                    case SensorValueKind.Fan:
                    case SensorValueKind.Fps:
                    case SensorValueKind.Voltage:
                        return pal.SecondaryAccent; // Electric Cyan
                    default:
                        return pal.TextDim;
                }
            }
            if (pal.IsRadeon)
            {
                switch (kind)
                {
                    case SensorValueKind.Temperature:
                    case SensorValueKind.Clock:
                        return pal.Accent; // Crimson
                    case SensorValueKind.Power:
                    case SensorValueKind.Voltage:
                        return pal.SecondaryAccent; // Adrenalin Orange
                    case SensorValueKind.Percent:
                    case SensorValueKind.Fan:
                    case SensorValueKind.Fps:
                        return Color.FromArgb(0xFD, 0xA4, 0xAF); // Rose Highlight
                    default:
                        return pal.TextDim;
                }
            }
            switch (kind)
            {
                case SensorValueKind.Temperature: return pal.IsDark ? Color.FromArgb(0xFB, 0x92, 0x3C) : Color.FromArgb(0xEA, 0x58, 0x0C);
                case SensorValueKind.Voltage: return pal.IsDark ? Color.FromArgb(0xFA, 0xCC, 0x15) : Color.FromArgb(0xCA, 0x8A, 0x04);
                case SensorValueKind.Power: return pal.IsDark ? Color.FromArgb(0xF5, 0x9E, 0x0B) : Color.FromArgb(0xD9, 0x77, 0x06);
                case SensorValueKind.Clock: return pal.IsDark ? Color.FromArgb(0x89, 0xB4, 0xFA) : Color.FromArgb(0x25, 0x63, 0xEB);
                case SensorValueKind.Percent: return pal.IsDark ? Color.FromArgb(0x22, 0xC5, 0x5E) : Color.FromArgb(0x16, 0xA3, 0x4A);
                case SensorValueKind.Fan: return pal.IsDark ? Color.FromArgb(0x2D, 0xD4, 0xBF) : Color.FromArgb(0x0D, 0x94, 0x88);
                case SensorValueKind.Fps: return pal.IsDark ? Color.FromArgb(0x38, 0xBD, 0xF8) : Color.FromArgb(0x02, 0x84, 0xC7);
                case SensorValueKind.Flag: return pal.TextDim;
                default: return pal.Accent;
            }
        }

        private static Font CreateMonoFont(float ptSize, FontStyle style)
        {
            try
            {
                using (FontFamily probe = new FontFamily("Consolas"))
                {
                    if (probe != null) return new Font("Consolas", ptSize, style);
                }
            }
            catch { }
            try
            {
                using (FontFamily probe = new FontFamily("Cascadia Mono"))
                {
                    if (probe != null) return new Font("Cascadia Mono", ptSize, style);
                }
            }
            catch { }
            return new Font("Segoe UI", ptSize, style);
        }
    }
}
