using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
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

        public enum SensorValueKind
        {
            Generic = 0,
            Temperature = 1,
            Voltage = 2,
            Power = 3,
            Clock = 4,
            Percent = 5,
            Fan = 6,
            Fps = 7,
            Flag = 8
        }

        public enum SensorSeverity
        {
            Normal = 0,
            Warning = 1,
            Danger = 2,
            Good = 3
        }

        public sealed class SensorRow
        {
            public bool IsGroupHeader;
            public string GroupKey;
            public string Name;
            public string Current;
            public string Min;
            public string Max;
            public string Avg;
            public SensorValueKind Kind;
            public SensorSeverity Severity;
            public bool ChangedSinceLastTick;
            public int IndentLevel;
        }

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

        private FanStatus _lastStatus;
        private TelemetrySessionStats _lastStats;
        private string _systemTitle = "System";
        private string _cpuTitle = "CPU";
        private string _boardTitle = "Motherboard";
        private string _primaryFanLabel = "APU Fan";
        private string _secondaryFanLabel = "Sys Fan";
        private string[] _fanTargetSummaries = new string[6];
        private bool _hasDualFans = true;
        private bool _useFahrenheit = false;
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
                    if (_pauseBtn != null) _pauseBtn.Text = _isPaused ? "▶ Resume" : "Pause";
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

            _simpleBtn = CreateHeaderButton("Simple");
            _simpleBtn.Click += (s, e) => { SimpleView = true; };
            Controls.Add(_simpleBtn);

            _fullBtn = CreateHeaderButton("Full");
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
                try { SendMessage(_filterBox.Handle, EM_SETCUEBANNER, (IntPtr)1, "Filter sensors..."); } catch { }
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

            _colsBtn = CreateHeaderButton("Cols: Auto");
            _colsBtn.Click += (s, e) =>
            {
                ColumnMode = (_columnMode + 1) % 3;
            };
            Controls.Add(_colsBtn);

            _pauseBtn = CreateHeaderButton("Pause");
            _pauseBtn.Click += (s, e) => { IsPaused = !IsPaused; };
            Controls.Add(_pauseBtn);

            _resetBtn = CreateHeaderButton("Reset");
            _resetBtn.Click += (s, e) =>
            {
                EventHandler h = ResetPeaksRequested;
                if (h != null) h(this, EventArgs.Empty);
            };
            Controls.Add(_resetBtn);

            _copyBtn = CreateHeaderButton("Copy");
            _copyBtn.Click += (s, e) => CopyTableToClipboard();
            Controls.Add(_copyBtn);

            _popOutBtn = CreateHeaderButton("⧉ Pop Out");
            _popOutBtn.Click += (s, e) =>
            {
                EventHandler h = PopOutToggleRequested;
                if (h != null) h(this, EventArgs.Empty);
            };
            Controls.Add(_popOutBtn);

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

        private void UpdatePopOutButtonText()
        {
            if (_popOutBtn != null)
                _popOutBtn.Text = _isPoppedOut ? "↙ Dock" : "⧉ Pop Out";
        }

        private void UpdateColsButtonText()
        {
            if (_colsBtn == null) return;
            if (_columnMode == 1) _colsBtn.Text = "Cols: 1";
            else if (_columnMode == 2) _colsBtn.Text = "Cols: 2";
            else _colsBtn.Text = "Cols: Auto";
        }

        public void SetHardwareContext(
            string systemTitle,
            string cpuTitle,
            string boardTitle,
            string primaryFanLabel,
            string secondaryFanLabel,
            bool hasDualFans)
        {
            _systemTitle = !string.IsNullOrEmpty(systemTitle) ? systemTitle : "System";
            _cpuTitle = !string.IsNullOrEmpty(cpuTitle) ? cpuTitle : "CPU";
            _boardTitle = !string.IsNullOrEmpty(boardTitle) ? boardTitle : "Motherboard";
            _primaryFanLabel = !string.IsNullOrEmpty(primaryFanLabel) ? primaryFanLabel : "APU Fan";
            _secondaryFanLabel = !string.IsNullOrEmpty(secondaryFanLabel) ? secondaryFanLabel : "Sys Fan";
            _hasDualFans = hasDualFans;
        }

        public void UpdateData(
            FanStatus st,
            TelemetrySessionStats stats,
            bool useFahrenheit,
            string[] fanTargetSummaries)
        {
            _lastStatus = st;
            _lastStats = stats;
            _useFahrenheit = useFahrenheit;
            if (fanTargetSummaries != null)
            {
                for (int i = 0; i < _fanTargetSummaries.Length && i < fanTargetSummaries.Length; i++)
                    _fanTargetSummaries[i] = fanTargetSummaries[i];
            }
            if (_isPaused) return;
            if (!Visible) return;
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
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Sensor\tCurrent\tMinimum\tMaximum\tAverage");
            for (int i = 0; i < _rows.Count; i++)
            {
                SensorRow r = _rows[i];
                if (r.IsGroupHeader)
                {
                    sb.AppendFormat("[{0}]\r\n", r.Name);
                }
                else
                {
                    sb.AppendFormat("{0}\t{1}\t{2}\t{3}\t{4}\r\n",
                        r.Name, r.Current, r.Min, r.Max, r.Avg);
                }
            }
            return sb.ToString();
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
                    if (_copyBtn != null) _copyBtn.Text = "✓ Copied";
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
            int n = _rows.Count;
            if (n <= 1) return n;
            int split = (n + 1) / 2;
            // Avoid leaving a group header orphaned as the last row of Column 1 while its children start Column 2.
            if (split > 1 && split < n && _rows[split - 1].IsGroupHeader && !_rows[split].IsGroupHeader)
            {
                split--;
            }
            return split;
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
            _rows.Clear();
            FanStatus st = _lastStatus;
            TelemetrySessionStats s = _lastStats;
            string tUnit = TelemetrySessionStats.TempUnit(_useFahrenheit);

            if (_simpleView)
            {
                BuildSimpleRows(st, s, tUnit);
            }
            else
            {
                BuildFullRows(st, s, tUnit);
            }

            if (trackDeltas)
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    SensorRow r = _rows[i];
                    if (r.IsGroupHeader) continue;
                    string key = (r.GroupKey ?? "") + "|" + (r.Name ?? "");
                    string prev;
                    if (_prevCurrentValues.TryGetValue(key, out prev) && prev != r.Current)
                        r.ChangedSinceLastTick = true;
                    _prevCurrentValues[key] = r.Current ?? "";
                }
            }

            UpdateScrollBounds();
        }

        private bool MatchesFilter(string groupName, string sensorName)
        {
            if (string.IsNullOrEmpty(_filterText)) return true;
            if (!string.IsNullOrEmpty(sensorName) && sensorName.IndexOf(_filterText, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (!string.IsNullOrEmpty(groupName) && groupName.IndexOf(_filterText, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            return false;
        }

        private void AddRow(string groupKey, string name, string cur, string min, string max, string avg,
            SensorValueKind kind, SensorSeverity sev = SensorSeverity.Normal, int indent = 0)
        {
            if (!MatchesFilter(groupKey, name)) return;
            _rows.Add(new SensorRow
            {
                IsGroupHeader = false,
                GroupKey = groupKey,
                Name = name,
                Current = cur ?? "--",
                Min = min ?? "--",
                Max = max ?? "--",
                Avg = avg ?? "--",
                Kind = kind,
                Severity = sev,
                IndentLevel = indent
            });
        }

        private bool BeginGroup(string groupKey, string displayTitle)
        {
            // When a search filter is active, always auto-expand groups so matches are visible
            bool collapsed = string.IsNullOrEmpty(_filterText) && _collapsedGroups.Contains(groupKey);
            _rows.Add(new SensorRow
            {
                IsGroupHeader = true,
                GroupKey = groupKey,
                Name = displayTitle
            });
            return !collapsed;
        }

        private void PruneEmptyGroupIfNeeded(int headerIdx)
        {
            if (headerIdx >= 0 && headerIdx < _rows.Count && _rows[headerIdx].IsGroupHeader)
            {
                bool hasChild = (headerIdx + 1 < _rows.Count && !_rows[headerIdx + 1].IsGroupHeader);
                bool collapsedNoFilter = string.IsNullOrEmpty(_filterText) && _collapsedGroups.Contains(_rows[headerIdx].GroupKey);
                if (!hasChild && !collapsedNoFilter)
                {
                    _rows.RemoveAt(headerIdx);
                }
            }
        }

        private string FmtTemp(int tempC, string tUnit)
        {
            if (tempC <= 0 || tempC == int.MaxValue) return "--";
            return string.Format(CultureInfo.InvariantCulture, "{0}{1}", TelemetrySessionStats.ToDisplayTemp(tempC, _useFahrenheit), tUnit);
        }

        private string FmtTempAvg(double avgC, string tUnit)
        {
            if (avgC <= 0.0) return "--";
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0}{1}", TelemetrySessionStats.ToDisplayTemp(avgC, _useFahrenheit), tUnit);
        }

        private static string FmtInt(int val, string suffix)
        {
            if (val < 0 || val == int.MaxValue) return "--";
            return string.Format(CultureInfo.InvariantCulture, "{0}{1}", val, suffix);
        }

        private static string FmtPosInt(int val, string suffix)
        {
            if (val <= 0 || val == int.MaxValue) return "--";
            return string.Format(CultureInfo.InvariantCulture, "{0}{1}", val, suffix);
        }

        private static string FmtAvg(double val, string fmt, string suffix)
        {
            if (val <= 0.0 || val >= double.MaxValue * 0.5) return "--";
            return string.Format(CultureInfo.InvariantCulture, "{0:" + fmt + "}{1}", val, suffix);
        }

        private static SensorSeverity TempSev(int tempC, int warnC, int dangerC)
        {
            if (tempC <= 0) return SensorSeverity.Normal;
            if (tempC >= dangerC) return SensorSeverity.Danger;
            if (tempC >= warnC) return SensorSeverity.Warning;
            return SensorSeverity.Normal;
        }

        private void BuildSimpleRows(FanStatus st, TelemetrySessionStats s, string tUnit)
        {
            const string g = "Simple";

            // CPU
            AddRow(g, "CPU Temperature (Tctl/Tdie)",
                FmtTemp(st.CpuTemp, tUnit),
                s != null ? FmtTemp(s.MinCpuTemp, tUnit) : "--",
                s != null ? FmtTemp(s.MaxCpuTemp, tUnit) : "--",
                s != null ? FmtTempAvg(s.AvgCpuTemp, tUnit) : "--",
                SensorValueKind.Temperature, TempSev(st.CpuTemp, 75, 88));

            AddRow(g, "CPU Utilization",
                string.Format(CultureInfo.InvariantCulture, "{0}%", Math.Max(0, st.CpuLoadPct)),
                s != null ? FmtInt(s.MinCpuLoad, "%") : "--",
                s != null && s.MaxCpuLoad > 0 ? FmtInt(s.MaxCpuLoad, "%") : "--",
                s != null && s.SampleCount > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.AvgCpuLoad) : "--",
                SensorValueKind.Percent);

            AddRow(g, "CPU Peak Clock",
                FmtPosInt(st.CpuClockMhz, " MHz"),
                s != null ? FmtPosInt(s.MinCpuClockMhz, " MHz") : "--",
                s != null ? FmtPosInt(s.MaxCpuClockMhz, " MHz") : "--",
                s != null ? FmtAvg(s.AvgCpuClockMhz, "0", " MHz") : "--",
                SensorValueKind.Clock);

            // GPU / iGPU
            string gpuLbl = st.GpuShortLabel;
            if (st.GpuTemp > 0)
            {
                AddRow(g, gpuLbl + " Temperature",
                    FmtTemp(st.GpuTemp, tUnit),
                    s != null ? FmtTemp(s.MinGpuTemp, tUnit) : "--",
                    s != null ? FmtTemp(s.MaxGpuTemp, tUnit) : "--",
                    s != null ? FmtTempAvg(s.AvgGpuTemp, tUnit) : "--",
                    SensorValueKind.Temperature, TempSev(st.GpuTemp, 70, 84));
            }
            AddRow(g, gpuLbl + " Utilization",
                string.Format(CultureInfo.InvariantCulture, "{0}%", Math.Max(0, st.GfxActivityPct)),
                s != null ? FmtInt(s.MinGpuLoad, "%") : "--",
                s != null && s.MaxGpuLoad > 0 ? FmtInt(s.MaxGpuLoad, "%") : "--",
                s != null && s.SampleCount > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.AvgGpuLoad) : "--",
                SensorValueKind.Percent);

            if (st.HasNpu || st.NpuActivityPct > 0 || st.NpuClockMhz > 0)
            {
                int npuPct = Math.Max(0, st.NpuActivityPct);
                string npuCur = st.NpuClockMhz > 0
                    ? string.Format(CultureInfo.InvariantCulture, "{0}% ({1} MHz)", npuPct, st.NpuClockMhz)
                    : string.Format(CultureInfo.InvariantCulture, "{0}% (Idle)", npuPct);
                AddRow(g, "NPU AI Engine",
                    npuCur,
                    (s != null && s.NpuSampleCount > 0) ? FmtInt(s.MinNpuActivityPct, "%") : "--",
                    (s != null && s.NpuSampleCount > 0) ? FmtInt(s.MaxNpuActivityPct, "%") : "--",
                    (s != null && s.NpuSampleCount > 0) ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.AvgNpuActivityPct) : "--",
                    SensorValueKind.Percent);
            }

            // Power
            int pwrW = st.IsDiscreteGpu ? st.TotalSystemPowerWatts : st.ApuPowerWatts;
            if (pwrW > 0)
            {
                AddRow(g, st.IsDiscreteGpu ? "Total System Power (Est)" : "APU Package Power",
                    FmtPosInt(pwrW, " W"),
                    s != null ? FmtPosInt(s.MinPowerWatts, " W") : "--",
                    s != null ? FmtPosInt(s.MaxPowerWatts, " W") : "--",
                    s != null ? FmtAvg(s.AvgPowerWatts, "0.0", " W") : "--",
                    SensorValueKind.Power);
            }

            // Memory & Storage
            if (st.DdrTemp > 0)
            {
                AddRow(g, "RAM Temperature (DDR5)",
                    FmtTemp(st.DdrTemp, tUnit),
                    s != null ? FmtTemp(s.MinDdrTemp, tUnit) : "--",
                    s != null ? FmtTemp(s.MaxDdrTemp, tUnit) : "--",
                    s != null ? FmtTempAvg(s.AvgDdrTemp, tUnit) : "--",
                    SensorValueKind.Temperature, TempSev(st.DdrTemp, SafetyPolicy.SysAutoOverrideDdrTempC, 75));
            }
            if (st.RamTotalGb > 0)
            {
                AddRow(g, "Memory Usage",
                    string.Format(CultureInfo.InvariantCulture, "{0:0.0} / {1:0.0} GB ({2}%)", st.RamUsedGb, st.RamTotalGb, st.RamLoadPct),
                    s != null ? FmtInt(s.MinRamLoad, "%") : "--",
                    s != null && s.MaxRamLoad > 0 ? FmtInt(s.MaxRamLoad, "%") : "--",
                    s != null && s.SampleCount > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.AvgRamLoad) : "--",
                    SensorValueKind.Percent, st.RamLoadPct >= 90 ? SensorSeverity.Warning : SensorSeverity.Normal);
            }
            if (st.NvmeTemp > 0)
            {
                AddRow(g, "NVMe SSD Temperature",
                    FmtTemp(st.NvmeTemp, tUnit),
                    s != null ? FmtTemp(s.MinNvmeTemp, tUnit) : "--",
                    s != null ? FmtTemp(s.MaxNvmeTemp, tUnit) : "--",
                    s != null ? FmtTempAvg(s.AvgNvmeTemp, tUnit) : "--",
                    SensorValueKind.Temperature, TempSev(st.NvmeTemp, 58, 70));
            }
            if (st.AmbientTemp > 0)
            {
                bool desk = st.IsDiscreteGpu;
                AddRow(g, "Chassis Ambient",
                    FmtTemp(st.AmbientTemp, tUnit),
                    s != null ? FmtTemp(s.MinAmbientTemp, tUnit) : "--",
                    s != null ? FmtTemp(s.MaxAmbientTemp, tUnit) : "--",
                    s != null ? FmtTempAvg(s.AvgAmbientTemp, tUnit) : "--",
                    SensorValueKind.Temperature, TempSev(st.AmbientTemp, desk ? 55 : 45, desk ? 65 : 55));
            }

            // Fans
            AddRow(g, _primaryFanLabel,
                string.Format(CultureInfo.InvariantCulture, "{0} RPM ({1}%)", st.Fan1Rpm, st.Fan1Pct),
                s != null ? FmtPosInt(s.MinFan1Rpm, " RPM") : "--",
                s != null ? FmtPosInt(s.MaxFan1Rpm, " RPM") : "--",
                s != null ? FmtAvg(s.AvgFan1Rpm, "0", " RPM") : "--",
                SensorValueKind.Fan);

            if (_hasDualFans)
            {
                AddRow(g, _secondaryFanLabel,
                    string.Format(CultureInfo.InvariantCulture, "{0} RPM ({1}%)", st.Fan2Rpm, st.Fan2Pct),
                    s != null ? FmtPosInt(s.MinFan2Rpm, " RPM") : "--",
                    s != null ? FmtPosInt(s.MaxFan2Rpm, " RPM") : "--",
                    s != null ? FmtAvg(s.AvgFan2Rpm, "0", " RPM") : "--",
                    SensorValueKind.Fan);
            }

            if (st.ExtraFans != null)
            {
                for (int i = 0; i < st.ExtraFans.Length; i++)
                {
                    FanChannelReading ex = st.ExtraFans[i];
                    int fid = ex.FanId >= 3 ? ex.FanId : (3 + i);
                    string lbl = !string.IsNullOrEmpty(ex.Label) ? ex.Label : string.Format("Fan {0}", fid);
                    string cur = ex.HasTachometer
                        ? string.Format(CultureInfo.InvariantCulture, "{0} RPM ({1}%)", ex.Rpm, ex.DutyPct)
                        : string.Format(CultureInfo.InvariantCulture, "{0}% PWM", ex.DutyPct);
                    AddRow(g, lbl, cur,
                        (ex.HasTachometer && s != null) ? FmtPosInt(s.GetMinExtraFanRpm(fid), " RPM") : "--",
                        (ex.HasTachometer && s != null) ? FmtPosInt(s.GetMaxExtraFanRpm(fid), " RPM") : "--",
                        (ex.HasTachometer && s != null) ? FmtAvg(s.GetAvgExtraFanRpm(fid), "0", " RPM") : "--",
                        SensorValueKind.Fan);
                }
            }

            // FPS (if active or seen in session)
            if (st.RtssFps > 0 || (s != null && s.MaxFps > 0))
            {
                double ft = st.RtssFrametimeMs > 0 ? st.RtssFrametimeMs : (st.RtssFps > 0 ? (1000.0 / st.RtssFps) : 0.0);
                string cur = st.RtssFps > 0
                    ? string.Format(CultureInfo.InvariantCulture, "{0} FPS ({1:0.0} ms)", st.RtssFps, ft)
                    : "Standby";
                AddRow(g, "Frame Rate (FPS)", cur,
                    s != null ? FmtPosInt(s.MinFps, " FPS") : "--",
                    s != null ? FmtPosInt(s.MaxFps, " FPS") : "--",
                    s != null ? FmtAvg(s.AvgFps, "0.0", " FPS") : "--",
                    SensorValueKind.Fps);
            }
        }

        private void BuildFullRows(FanStatus st, TelemetrySessionStats s, string tUnit)
        {
            // 1. CPU
            int hdr = _rows.Count;
            if (BeginGroup("CPU", "CPU: " + _cpuTitle))
            {
                AddRow("CPU", "CPU Package (Tctl/Tdie)",
                    FmtTemp(st.CpuTemp, tUnit),
                    s != null ? FmtTemp(s.MinCpuTemp, tUnit) : "--",
                    s != null ? FmtTemp(s.MaxCpuTemp, tUnit) : "--",
                    s != null ? FmtTempAvg(s.AvgCpuTemp, tUnit) : "--",
                    SensorValueKind.Temperature, TempSev(st.CpuTemp, 75, 88));

                if (st.CpuSocketTemp > 0)
                {
                    AddRow("CPU", "CPU Socket",
                        FmtTemp(st.CpuSocketTemp, tUnit),
                        s != null ? FmtTemp(s.MinCpuSocketTemp, tUnit) : "--",
                        s != null ? FmtTemp(s.MaxCpuSocketTemp, tUnit) : "--",
                        s != null ? FmtTempAvg(s.AvgCpuSocketTemp, tUnit) : "--",
                        SensorValueKind.Temperature, TempSev(st.CpuSocketTemp, 75, 88));
                }

                AddRow("CPU", "Total CPU Utilization",
                    string.Format(CultureInfo.InvariantCulture, "{0}%", Math.Max(0, st.CpuLoadPct)),
                    s != null ? FmtInt(s.MinCpuLoad, "%") : "--",
                    s != null && s.MaxCpuLoad > 0 ? FmtInt(s.MaxCpuLoad, "%") : "--",
                    s != null && s.SampleCount > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.AvgCpuLoad) : "--",
                    SensorValueKind.Percent);

                AddRow("CPU", "Peak Core Boost Clock",
                    FmtPosInt(st.CpuClockMhz, " MHz"),
                    s != null ? FmtPosInt(s.MinCpuClockMhz, " MHz") : "--",
                    s != null ? FmtPosInt(s.MaxCpuClockMhz, " MHz") : "--",
                    s != null ? FmtAvg(s.AvgCpuClockMhz, "0", " MHz") : "--",
                    SensorValueKind.Clock);

                int effCpuW = st.EffectiveCpuPowerWatts;
                if (effCpuW > 0 || (s != null && s.MaxCpuPkgPowerWatts > 0))
                {
                    AddRow("CPU", st.CpuPackagePowerWatts > 0 ? "CPU Package Power (RAPL)" : "CPU Core Power",
                        FmtPosInt(effCpuW, " W"),
                        s != null ? FmtPosInt(s.MinCpuPkgPowerWatts, " W") : "--",
                        s != null ? FmtPosInt(s.MaxCpuPkgPowerWatts, " W") : "--",
                        s != null ? FmtAvg(s.AvgCpuPkgPowerWatts, "0.0", " W") : "--",
                        SensorValueKind.Power);
                }
                if (st.SocPowerWatts > 0)
                {
                    AddRow("CPU", "SoC Power (VDDCR_SOC)", FmtPosInt(st.SocPowerWatts, " W"), "--", "--", "--", SensorValueKind.Power);
                }
                if (st.VcoreVolts > 0.0)
                {
                    AddRow("CPU", "CPU Vcore",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.000} V", st.VcoreVolts),
                        s != null ? FmtAvg(s.MinVcoreVolts, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.MaxVcoreVolts, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.AvgVcoreVolts, "0.000", " V") : "--",
                        SensorValueKind.Voltage);
                }
                if (st.VsocVolts > 0.0)
                {
                    AddRow("CPU", "CPU NB/SoC (VSOC)",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.000} V", st.VsocVolts),
                        s != null ? FmtAvg(s.MinVsocVolts, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.MaxVsocVolts, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.AvgVsocVolts, "0.000", " V") : "--",
                        SensorValueKind.Voltage);
                }
                if (st.VddTdcCurrentAmps > 0.1)
                {
                    AddRow("CPU", "CPU TDC Current",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.0} A", st.VddTdcCurrentAmps),
                        s != null ? FmtAvg(s.MinVrmCurrentAmps, "0.0", " A") : "--",
                        s != null ? FmtAvg(s.MaxVrmCurrentAmps, "0.0", " A") : "--",
                        s != null ? FmtAvg(s.AvgVrmCurrentAmps, "0.0", " A") : "--",
                        SensorValueKind.Power);
                }
                if (st.VddEdcCurrentAmps > 0.1)
                {
                    AddRow("CPU", "CPU EDC Current",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.0} A", st.VddEdcCurrentAmps),
                        s != null ? FmtAvg(s.MinVddEdcAmps, "0.0", " A") : "--",
                        s != null ? FmtAvg(s.MaxVddEdcAmps, "0.0", " A") : "--",
                        s != null ? FmtAvg(s.AvgVddEdcAmps, "0.0", " A") : "--",
                        SensorValueKind.Power);
                }
                AddRow("CPU", "Thermal Throttling (HTC / PROCHOT)",
                    (st.IsThermalThrottling || st.IsProchotAsserted) ? "YES" : "No",
                    "No",
                    (s != null && s.ThermalThrottleSampleCount > 0) ? "YES" : "No",
                    (s != null && s.SampleCount > 0) ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.ThermalThrottleSampleCount * 100.0 / s.SampleCount) : "0%",
                    SensorValueKind.Flag,
                    (st.IsThermalThrottling || st.IsProchotAsserted) ? SensorSeverity.Danger : SensorSeverity.Normal);
            }
            PruneEmptyGroupIfNeeded(hdr);

            // 2. Per-Core Clocks & Loads (collapsible)
            if (st.CpuCoreLoads != null && st.CpuCoreLoads.Length > 0)
            {
                hdr = _rows.Count;
                string coreHdr = string.Format(CultureInfo.InvariantCulture, "CPU Per-Core Clocks & Usage ({0} Cores)", st.CpuCoreLoads.Length);
                if (BeginGroup("Cores", coreHdr))
                {
                    for (int i = 0; i < st.CpuCoreLoads.Length; i++)
                    {
                        string archTag = "";
                        if (st.CpuIsHybrid && st.CpuCoreIsPerformance != null && i < st.CpuCoreIsPerformance.Length)
                        {
                            archTag = st.CpuCoreIsPerformance[i]
                                ? (" [" + (string.IsNullOrEmpty(st.CpuPerfCoreLabel) ? "P" : st.CpuPerfCoreLabel) + "]")
                                : (" [" + (string.IsNullOrEmpty(st.CpuEffCoreLabel) ? "E" : st.CpuEffCoreLabel) + "]");
                        }
                        if (st.CpuCoreClocksMhz != null && i < st.CpuCoreClocksMhz.Length && (st.CpuCoreClocksMhz[i] > 0 || (s != null && s.GetMaxCoreClock(i) > 0)))
                        {
                            AddRow("Cores", string.Format(CultureInfo.InvariantCulture, "Core {0} Clock{1}", i, archTag),
                                FmtPosInt(st.CpuCoreClocksMhz[i], " MHz"),
                                s != null ? FmtPosInt(s.GetMinCoreClock(i), " MHz") : "--",
                                s != null ? FmtPosInt(s.GetMaxCoreClock(i), " MHz") : "--",
                                s != null ? FmtAvg(s.GetAvgCoreClock(i), "0", " MHz") : "--",
                                SensorValueKind.Clock, SensorSeverity.Normal, 1);
                        }
                        AddRow("Cores", string.Format(CultureInfo.InvariantCulture, "Core {0} Usage{1}", i, archTag),
                            string.Format(CultureInfo.InvariantCulture, "{0}%", Math.Max(0, st.CpuCoreLoads[i])),
                            s != null ? FmtInt(s.GetMinCoreLoad(i), "%") : "--",
                            s != null ? FmtInt(s.GetMaxCoreLoad(i), "%") : "--",
                            s != null ? FmtAvg(s.GetAvgCoreLoad(i), "0.0", "%") : "--",
                            SensorValueKind.Percent, SensorSeverity.Normal, 1);
                    }
                }
                PruneEmptyGroupIfNeeded(hdr);
            }

            // 3. GPU / iGPU
            hdr = _rows.Count;
            string gpuTitle = !string.IsNullOrEmpty(st.GpuName) ? (st.GpuShortLabel + ": " + st.GpuName) : st.GpuShortLabel;
            if (BeginGroup("GPU", gpuTitle))
            {
                if (st.GpuTemp > 0)
                {
                    AddRow("GPU", "GPU Core Temperature",
                        FmtTemp(st.GpuTemp, tUnit),
                        s != null ? FmtTemp(s.MinGpuTemp, tUnit) : "--",
                        s != null ? FmtTemp(s.MaxGpuTemp, tUnit) : "--",
                        s != null ? FmtTempAvg(s.AvgGpuTemp, tUnit) : "--",
                        SensorValueKind.Temperature, TempSev(st.GpuTemp, 70, 84));
                }
                if (st.GpuHotspotTemp > 0)
                {
                    AddRow("GPU", "GPU Hot Spot Temperature",
                        FmtTemp(st.GpuHotspotTemp, tUnit),
                        s != null ? FmtTemp(s.MinGpuHotspotTemp, tUnit) : "--",
                        s != null ? FmtTemp(s.MaxGpuHotspotTemp, tUnit) : "--",
                        s != null ? FmtTempAvg(s.AvgGpuHotspotTemp, tUnit) : "--",
                        SensorValueKind.Temperature, TempSev(st.GpuHotspotTemp, 85, 98));
                }
                if (st.GpuMemTemp > 0)
                {
                    AddRow("GPU", "GPU Memory / VRAM Junction",
                        FmtTemp(st.GpuMemTemp, tUnit),
                        s != null ? FmtTemp(s.MinGpuMemTemp, tUnit) : "--",
                        s != null ? FmtTemp(s.MaxGpuMemTemp, tUnit) : "--",
                        s != null ? FmtTempAvg(s.AvgGpuMemTemp, tUnit) : "--",
                        SensorValueKind.Temperature, TempSev(st.GpuMemTemp, 82, 95));
                }
                AddRow("GPU", "GPU Core Load",
                    string.Format(CultureInfo.InvariantCulture, "{0}%", Math.Max(0, st.GfxActivityPct)),
                    s != null ? FmtInt(s.MinGpuLoad, "%") : "--",
                    s != null && s.MaxGpuLoad > 0 ? FmtInt(s.MaxGpuLoad, "%") : "--",
                    s != null && s.SampleCount > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.AvgGpuLoad) : "--",
                    SensorValueKind.Percent);

                if (st.GfxClockMhz > 0 || (s != null && s.MaxGfxClockMhz > 0))
                {
                    AddRow("GPU", "GPU Clock",
                        FmtPosInt(st.GfxClockMhz, " MHz"),
                        s != null ? FmtPosInt(s.MinGfxClockMhz, " MHz") : "--",
                        s != null ? FmtPosInt(s.MaxGfxClockMhz, " MHz") : "--",
                        s != null ? FmtAvg(s.AvgGfxClockMhz, "0", " MHz") : "--",
                        SensorValueKind.Clock);
                }
                if (st.GfxVoltageMv > 0 || (s != null && s.MaxGfxVoltageMv > 0))
                {
                    AddRow("GPU", "GPU Core Voltage",
                        st.GfxVoltageMv > 0 ? string.Format(CultureInfo.InvariantCulture, "{0} mV", st.GfxVoltageMv) : "--",
                        s != null ? FmtPosInt(s.MinGfxVoltageMv, " mV") : "--",
                        s != null ? FmtPosInt(s.MaxGfxVoltageMv, " mV") : "--",
                        s != null ? FmtAvg(s.AvgGfxVoltageMv, "0", " mV") : "--",
                        SensorValueKind.Voltage);
                }
                int effGpuW = st.EffectiveGpuPowerWatts;
                if (effGpuW > 0 || (s != null && s.MaxGpuPowerWatts > 0))
                {
                    AddRow("GPU", st.IsDiscreteGpu ? "GPU Board Power (TBP)" : "iGPU GFX Power",
                        FmtPosInt(effGpuW, " W"),
                        s != null ? FmtPosInt(s.MinGpuPowerWatts, " W") : "--",
                        s != null ? FmtPosInt(s.MaxGpuPowerWatts, " W") : "--",
                        s != null ? FmtAvg(s.AvgGpuPowerWatts, "0.0", " W") : "--",
                        SensorValueKind.Power);
                }
                if (st.GpuFanSupported)
                {
                    string pct = st.GpuFanPct >= 0 ? string.Format(CultureInfo.InvariantCulture, " ({0}%)", st.GpuFanPct) : "";
                    AddRow("GPU", "GPU Fan",
                        string.Format(CultureInfo.InvariantCulture, "{0} RPM{1}", st.GpuFanRpm, pct),
                        s != null ? FmtPosInt(s.MinGpuFanRpm, " RPM") : "--",
                        s != null ? FmtPosInt(s.MaxGpuFanRpm, " RPM") : "--",
                        s != null ? FmtAvg(s.AvgGpuFanRpm, "0", " RPM") : "--",
                        SensorValueKind.Fan);
                }
                if (!string.IsNullOrEmpty(st.RadeonFeaturesSummary))
                {
                    AddRow("GPU", "Active Radeon Features", st.RadeonFeaturesSummary, "--", "--", "--", SensorValueKind.Flag);
                }
            }
            PruneEmptyGroupIfNeeded(hdr);

            // 3b. NPU / AI Engine (collapsible, shown whenever NPU hardware is detected even at 0% idle)
            if (st.HasNpu || st.NpuActivityPct > 0 || st.NpuClockMhz > 0)
            {
                hdr = _rows.Count;
                string npuTitle = !string.IsNullOrEmpty(st.NpuName) ? ("NPU: " + st.NpuName) : "NPU: Ryzen AI Engine";
                if (BeginGroup("NPU", npuTitle))
                {
                    int npuPct = Math.Max(0, st.NpuActivityPct);
                    AddRow("NPU", "NPU Utilization",
                        string.Format(CultureInfo.InvariantCulture, "{0}%", npuPct),
                        (s != null && s.NpuSampleCount > 0) ? FmtInt(s.MinNpuActivityPct, "%") : "--",
                        (s != null && s.NpuSampleCount > 0) ? FmtInt(s.MaxNpuActivityPct, "%") : "--",
                        (s != null && s.NpuSampleCount > 0) ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.AvgNpuActivityPct) : "--",
                        SensorValueKind.Percent);
                    AddRow("NPU", "NPU Clock",
                        st.NpuClockMhz > 0 ? FmtPosInt(st.NpuClockMhz, " MHz") : "Idle (0 MHz)",
                        s != null ? FmtPosInt(s.MinNpuClockMhz, " MHz") : "--",
                        s != null ? FmtPosInt(s.MaxNpuClockMhz, " MHz") : "--",
                        s != null ? FmtAvg(s.AvgNpuClockMhz, "0", " MHz") : "--",
                        SensorValueKind.Clock);
                }
                PruneEmptyGroupIfNeeded(hdr);
            }

            // 4. Memory (DDR4 / DDR5)
            hdr = _rows.Count;
            if (BeginGroup("Memory", "Memory (DDR5 / System RAM)"))
            {
                if (st.DdrTemp > 0)
                {
                    AddRow("Memory", st.IsDdrEstimated ? "RAM Temp (Modeled)" : "RAM Hottest DIMM",
                        FmtTemp(st.DdrTemp, tUnit),
                        s != null ? FmtTemp(s.MinDdrTemp, tUnit) : "--",
                        s != null ? FmtTemp(s.MaxDdrTemp, tUnit) : "--",
                        s != null ? FmtTempAvg(s.AvgDdrTemp, tUnit) : "--",
                        SensorValueKind.Temperature, TempSev(st.DdrTemp, SafetyPolicy.SysAutoOverrideDdrTempC, 75));
                }
                if (st.DdrStickCount >= 2 && st.DdrTemp1 > 0 && st.DdrTemp2 > 0)
                {
                    AddRow("Memory", "DIMM Slot 1 (SPD Hub)",
                        FmtTemp(st.DdrTemp1, tUnit),
                        s != null ? FmtTemp(s.MinDdrTemp1, tUnit) : "--",
                        s != null ? FmtTemp(s.MaxDdrTemp1, tUnit) : "--",
                        s != null ? FmtTempAvg(s.AvgDdrTemp1, tUnit) : "--",
                        SensorValueKind.Temperature);
                    AddRow("Memory", "DIMM Slot 2 (SPD Hub)",
                        FmtTemp(st.DdrTemp2, tUnit),
                        s != null ? FmtTemp(s.MinDdrTemp2, tUnit) : "--",
                        s != null ? FmtTemp(s.MaxDdrTemp2, tUnit) : "--",
                        s != null ? FmtTempAvg(s.AvgDdrTemp2, tUnit) : "--",
                        SensorValueKind.Temperature);
                    AddRow("Memory", "Dual-Stick Spread (ΔT)",
                        string.Format(CultureInfo.InvariantCulture, "Δ{0}{1}", TelemetrySessionStats.ToDisplayTempDelta(st.DdrTempSpread, _useFahrenheit), tUnit),
                        "--", "--", "--", SensorValueKind.Temperature);
                }
                if (st.RamTotalGb > 0)
                {
                    AddRow("Memory", "Physical Memory Load",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.0}/{1:0.0}G ({2}%)", st.RamUsedGb, st.RamTotalGb, st.RamLoadPct),
                        s != null ? FmtInt(s.MinRamLoad, "%") : "--",
                        s != null && s.MaxRamLoad > 0 ? FmtInt(s.MaxRamLoad, "%") : "--",
                        s != null && s.SampleCount > 0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", s.AvgRamLoad) : "--",
                        SensorValueKind.Percent, st.RamLoadPct >= 90 ? SensorSeverity.Warning : SensorSeverity.Normal);
                }
                if (st.RamSpeedMhz > 0)
                {
                    AddRow("Memory", "Memory Transfer Rate",
                        string.Format(CultureInfo.InvariantCulture, "{0} MT/s", st.RamSpeedMhz), "--", "--", "--", SensorValueKind.Clock);
                }
                if (st.FabricClockMhz > 0)
                {
                    AddRow("Memory", st.IsFabricSynced ? "Infinity Fabric (FCLK 1:1)" : "Infinity Fabric (FCLK)",
                        FmtPosInt(st.FabricClockMhz, " MHz"),
                        s != null ? FmtPosInt(s.MinFabricClockMhz, " MHz") : "--",
                        s != null ? FmtPosInt(s.MaxFabricClockMhz, " MHz") : "--",
                        "--", SensorValueKind.Clock);
                }
                if (st.RamPowerWatts > 0)
                {
                    AddRow("Memory", "RAM Power (Estimated)",
                        string.Format(CultureInfo.InvariantCulture, "~{0:0.0} W", st.RamPowerWatts),
                        s != null ? FmtAvg(s.MinRamPowerWatts, "0.0", " W") : "--",
                        s != null ? FmtAvg(s.MaxRamPowerWatts, "0.0", " W") : "--",
                        s != null ? FmtAvg(s.AvgRamPowerWatts, "0.0", " W") : "--",
                        SensorValueKind.Power);
                }
            }
            PruneEmptyGroupIfNeeded(hdr);

            // 5. Storage (NVMe & SATA)
            hdr = _rows.Count;
            if (BeginGroup("Storage", "Storage (NVMe & SATA S.M.A.R.T.)"))
            {
                if (st.NvmeTemp > 0)
                {
                    string d1 = !string.IsNullOrEmpty(st.NvmeModel) ? st.NvmeModel : "NVMe SSD #1";
                    AddRow("Storage", d1 + " Temp",
                        FmtTemp(st.NvmeTemp, tUnit),
                        s != null ? FmtTemp(s.MinNvmeTemp, tUnit) : "--",
                        s != null ? FmtTemp(s.MaxNvmeTemp, tUnit) : "--",
                        s != null ? FmtTempAvg(s.AvgNvmeTemp, tUnit) : "--",
                        SensorValueKind.Temperature, TempSev(st.NvmeTemp, 58, 70));
                }
                if (st.NvmeHealthPct > 0)
                {
                    AddRow("Storage", "NVMe #1 Remaining Life",
                        string.Format(CultureInfo.InvariantCulture, "{0}% (Wear {1}%)", st.NvmeHealthPct, st.NvmeWearPct),
                        "--", "--", "--", SensorValueKind.Percent, st.NvmeHealthPct <= 20 ? SensorSeverity.Warning : SensorSeverity.Normal);
                }
                if (st.Nvme2Temp > 0)
                {
                    string d2 = !string.IsNullOrEmpty(st.Nvme2Model) ? st.Nvme2Model : "NVMe SSD #2";
                    AddRow("Storage", d2 + " Temp",
                        FmtTemp(st.Nvme2Temp, tUnit),
                        s != null ? FmtTemp(s.MinNvme2Temp, tUnit) : "--",
                        s != null ? FmtTemp(s.MaxNvme2Temp, tUnit) : "--",
                        s != null ? FmtTempAvg(s.AvgNvme2Temp, tUnit) : "--",
                        SensorValueKind.Temperature, TempSev(st.Nvme2Temp, 58, 70));
                }
                if (st.HddTemp > 0)
                {
                    string hddName = !string.IsNullOrEmpty(st.HddHottestModel) ? st.HddHottestModel : "SATA / HDD Hottest";
                    AddRow("Storage", hddName + " Temp",
                        FmtTemp(st.HddTemp, tUnit),
                        s != null ? FmtTemp(s.MinHddTemp, tUnit) : "--",
                        s != null ? FmtTemp(s.MaxHddTemp, tUnit) : "--",
                        s != null ? FmtTempAvg(s.AvgHddTemp, tUnit) : "--",
                        SensorValueKind.Temperature, TempSev(st.HddTemp, 48, 55));
                }
                if (st.NvmeTemp > 0)
                {
                    AddRow("Storage", "NVMe Throughput (R / W)",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.#}R/{1:0.#}W MB/s", st.NvmeReadMBs, st.NvmeWriteMBs),
                        string.Format(CultureInfo.InvariantCulture, "QD {0}", st.NvmeQueueDepth), "--", "--", SensorValueKind.Generic);
                }
                if (st.NvmePowerWatts > 0)
                {
                    AddRow("Storage", "NVMe Storage Power (Est)",
                        string.Format(CultureInfo.InvariantCulture, "~{0:0.0} W", st.NvmePowerWatts),
                        "--", "--", "--", SensorValueKind.Power);
                }
            }
            PruneEmptyGroupIfNeeded(hdr);

            // 6. Motherboard, Chassis & Power Rails
            hdr = _rows.Count;
            if (BeginGroup("Board", "Motherboard & Power Rails: " + _boardTitle))
            {
                int pwrW = st.IsDiscreteGpu ? st.TotalSystemPowerWatts : st.ApuPowerWatts;
                if (pwrW > 0)
                {
                    AddRow("Board", st.IsDiscreteGpu ? "Total System Power (Est)" : "APU Package Power (PPT)",
                        FmtPosInt(pwrW, " W"),
                        s != null ? FmtPosInt(s.MinPowerWatts, " W") : "--",
                        s != null ? FmtPosInt(s.MaxPowerWatts, " W") : "--",
                        s != null ? FmtAvg(s.AvgPowerWatts, "0.0", " W") : "--",
                        SensorValueKind.Power);
                }
                if (st.AmbientTemp > 0)
                {
                    bool desk = st.IsDiscreteGpu;
                    AddRow("Board", st.IsAmbientEstimated ? "Chassis Ambient [Est]" : "Chassis / Board Ambient",
                        FmtTemp(st.AmbientTemp, tUnit),
                        s != null ? FmtTemp(s.MinAmbientTemp, tUnit) : "--",
                        s != null ? FmtTemp(s.MaxAmbientTemp, tUnit) : "--",
                        s != null ? FmtTempAvg(s.AvgAmbientTemp, tUnit) : "--",
                        SensorValueKind.Temperature, TempSev(st.AmbientTemp, desk ? 55 : 45, desk ? 65 : 55));
                }
                if (st.PchTemp > 0)
                {
                    AddRow("Board", "Chipset / PCH",
                        FmtTemp(st.PchTemp, tUnit),
                        s != null ? FmtTemp(s.MinPchTemp, tUnit) : "--",
                        s != null ? FmtTemp(s.MaxPchTemp, tUnit) : "--",
                        s != null ? FmtTempAvg(s.AvgPchTemp, tUnit) : "--",
                        SensorValueKind.Temperature, TempSev(st.PchTemp, 70, 82));
                }
                if (st.VrmTemp > 0)
                {
                    AddRow("Board", st.IsVrmEstimated ? "VRM MOS [Est]" : "VRM MOS",
                        FmtTemp(st.VrmTemp, tUnit),
                        s != null ? FmtTemp(s.MinVrmTemp, tUnit) : "--",
                        s != null ? FmtTemp(s.MaxVrmTemp, tUnit) : "--",
                        s != null ? FmtTempAvg(s.AvgVrmTemp, tUnit) : "--",
                        SensorValueKind.Temperature, TempSev(st.VrmTemp, 80, 95));
                }
                if (st.Rail12V > 0.0)
                {
                    bool rail12Warn = (st.Rail12V < 11.40 || st.Rail12V > 12.60);
                    AddRow("Board", "ATX +12V Rail",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.000} V", st.Rail12V),
                        s != null ? FmtAvg(s.MinRail12V, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.MaxRail12V, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.AvgRail12V, "0.000", " V") : "--",
                        SensorValueKind.Voltage, rail12Warn ? SensorSeverity.Warning : SensorSeverity.Normal);
                }
                if (st.Rail5V > 0.0)
                {
                    bool rail5Warn = (st.Rail5V < 4.75 || st.Rail5V > 5.25);
                    AddRow("Board", "ATX +5V Rail",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.000} V", st.Rail5V),
                        s != null ? FmtAvg(s.MinRail5V, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.MaxRail5V, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.AvgRail5V, "0.000", " V") : "--",
                        SensorValueKind.Voltage, rail5Warn ? SensorSeverity.Warning : SensorSeverity.Normal);
                }
                if (st.Rail33V > 0.0)
                {
                    bool rail33Warn = (st.Rail33V < 3.135 || st.Rail33V > 3.465);
                    AddRow("Board", "ATX +3.3V Rail",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.000} V", st.Rail33V),
                        s != null ? FmtAvg(s.MinRail33V, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.MaxRail33V, "0.000", " V") : "--",
                        s != null ? FmtAvg(s.AvgRail33V, "0.000", " V") : "--",
                        SensorValueKind.Voltage, rail33Warn ? SensorSeverity.Warning : SensorSeverity.Normal);
                }
                if (st.DcInputVolts > 0.1)
                {
                    AddRow("Board", "DC Input Rail",
                        string.Format(CultureInfo.InvariantCulture, "{0:0.00} V", st.DcInputVolts),
                        s != null ? FmtAvg(s.MinDcInputVolts, "0.00", " V") : "--",
                        s != null ? FmtAvg(s.MaxDcInputVolts, "0.00", " V") : "--",
                        s != null ? FmtAvg(s.AvgDcInputVolts, "0.00", " V") : "--",
                        SensorValueKind.Voltage);
                }
            }
            PruneEmptyGroupIfNeeded(hdr);

            // 7. Cooling Fans (1..6)
            hdr = _rows.Count;
            if (BeginGroup("Fans", "Cooling Fans & Targets"))
            {
                AddRow("Fans", _primaryFanLabel + " Speed",
                    string.Format(CultureInfo.InvariantCulture, "{0} RPM", st.Fan1Rpm),
                    s != null ? FmtPosInt(s.MinFan1Rpm, " RPM") : "--",
                    s != null ? FmtPosInt(s.MaxFan1Rpm, " RPM") : "--",
                    s != null ? FmtAvg(s.AvgFan1Rpm, "0", " RPM") : "--",
                    SensorValueKind.Fan);
                AddRow("Fans", _primaryFanLabel + " PWM / Target",
                    string.Format(CultureInfo.InvariantCulture, "{0}%", st.Fan1Pct),
                    string.Format(CultureInfo.InvariantCulture, "Floor {0}%", FanCurveProfile.ApuMinSpinPct),
                    "100%",
                    !string.IsNullOrEmpty(_fanTargetSummaries[0]) ? _fanTargetSummaries[0] : "Auto",
                    SensorValueKind.Percent, SensorSeverity.Normal, 1);

                if (_hasDualFans)
                {
                    AddRow("Fans", _secondaryFanLabel + " Speed",
                        string.Format(CultureInfo.InvariantCulture, "{0} RPM", st.Fan2Rpm),
                        s != null ? FmtPosInt(s.MinFan2Rpm, " RPM") : "--",
                        s != null ? FmtPosInt(s.MaxFan2Rpm, " RPM") : "--",
                        s != null ? FmtAvg(s.AvgFan2Rpm, "0", " RPM") : "--",
                        SensorValueKind.Fan);
                    AddRow("Fans", _secondaryFanLabel + " PWM / Target",
                        string.Format(CultureInfo.InvariantCulture, "{0}%", st.Fan2Pct),
                        string.Format(CultureInfo.InvariantCulture, "Floor {0}%", FanCurveProfile.SysMinSpinPct),
                        "100%",
                        !string.IsNullOrEmpty(_fanTargetSummaries[1]) ? _fanTargetSummaries[1] : "Auto",
                        SensorValueKind.Percent, SensorSeverity.Normal, 1);
                }

                if (st.ExtraFans != null)
                {
                    for (int i = 0; i < st.ExtraFans.Length; i++)
                    {
                        FanChannelReading ex = st.ExtraFans[i];
                        int fid = ex.FanId >= 3 ? ex.FanId : (3 + i);
                        string lbl = !string.IsNullOrEmpty(ex.Label) ? ex.Label : string.Format("Fan {0}", fid);
                        AddRow("Fans", lbl + " Speed",
                            ex.HasTachometer ? string.Format(CultureInfo.InvariantCulture, "{0} RPM", ex.Rpm) : "PWM-Only",
                            (ex.HasTachometer && s != null) ? FmtPosInt(s.GetMinExtraFanRpm(fid), " RPM") : "--",
                            (ex.HasTachometer && s != null) ? FmtPosInt(s.GetMaxExtraFanRpm(fid), " RPM") : "--",
                            (ex.HasTachometer && s != null) ? FmtAvg(s.GetAvgExtraFanRpm(fid), "0", " RPM") : "--",
                            SensorValueKind.Fan);
                        int tIdx = fid - 1;
                        string tSum = (tIdx >= 0 && tIdx < _fanTargetSummaries.Length && !string.IsNullOrEmpty(_fanTargetSummaries[tIdx]))
                            ? _fanTargetSummaries[tIdx] : "Auto";
                        AddRow("Fans", lbl + " PWM / Target",
                            string.Format(CultureInfo.InvariantCulture, "{0}%", ex.DutyPct),
                            string.Format(CultureInfo.InvariantCulture, "Floor {0}%", FanCurveProfile.GetMinSpinPct(fid)),
                            "100%",
                            tSum,
                            SensorValueKind.Percent, SensorSeverity.Normal, 1);
                    }
                }
            }
            PruneEmptyGroupIfNeeded(hdr);

            // 8. PresentMon / Frame Pacing
            hdr = _rows.Count;
            string perfTitle = !string.IsNullOrEmpty(st.RtssProcessName)
                ? ("PresentMon / FPS [" + st.RtssProcessName + "]")
                : "PresentMon / Frame Pacing";
            if (BeginGroup("Perf", perfTitle))
            {
                AddRow("Perf", "Framerate",
                    st.RtssFps > 0 ? string.Format(CultureInfo.InvariantCulture, "{0} FPS", st.RtssFps) : "Standby",
                    s != null ? FmtPosInt(s.MinFps, " FPS") : "--",
                    s != null ? FmtPosInt(s.MaxFps, " FPS") : "--",
                    s != null ? FmtAvg(s.AvgFps, "0.0", " FPS") : "--",
                    SensorValueKind.Fps);

                double ft = st.RtssFrametimeMs > 0 ? st.RtssFrametimeMs : (st.RtssFps > 0 ? (1000.0 / st.RtssFps) : 0.0);
                AddRow("Perf", "Frame Time",
                    ft > 0.0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} ms", ft) : "--",
                    s != null ? FmtAvg(s.MinFrametimeMs, "0.0", " ms") : "--",
                    s != null ? FmtAvg(s.MaxFrametimeMs, "0.0", " ms") : "--",
                    s != null ? FmtAvg(s.AvgFrametimeMs, "0.0", " ms") : "--",
                    SensorValueKind.Fps);

                int p1 = st.RtssP1LowFps > 0 ? st.RtssP1LowFps : (s != null ? s.P1LowFps : 0);
                int p01 = st.RtssP01LowFps > 0 ? st.RtssP01LowFps : (s != null ? s.P01LowFps : 0);
                if (p1 > 0 || p01 > 0)
                {
                    AddRow("Perf", "Framerate 1% Low", p1 > 0 ? (p1 + " FPS") : "--", "--", "--", "--", SensorValueKind.Fps);
                    AddRow("Perf", "Framerate 0.1% Low", p01 > 0 ? (p01 + " FPS") : "--", "--", "--", "--", SensorValueKind.Fps);
                }
                if (st.DisplayLatencyMs > 0.0 || (s != null && s.MaxLatencyMs > 0.0))
                {
                    AddRow("Perf", "Display Latency (ETW)",
                        st.DisplayLatencyMs > 0.0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} ms", st.DisplayLatencyMs) : "--",
                        s != null ? FmtAvg(s.MinLatencyMs, "0.0", " ms") : "--",
                        s != null ? FmtAvg(s.MaxLatencyMs, "0.0", " ms") : "--",
                        s != null ? FmtAvg(s.AvgLatencyMs, "0.0", " ms") : "--",
                        SensorValueKind.Fps);
                }
                if (st.RenderLatencyMs > 0.0 || (s != null && s.MaxRenderLatencyMs > 0.0))
                {
                    AddRow("Perf", "Render Latency (ETW)",
                        st.RenderLatencyMs > 0.0 ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} ms", st.RenderLatencyMs) : "--",
                        s != null ? FmtAvg(s.MinRenderLatencyMs, "0.0", " ms") : "--",
                        s != null ? FmtAvg(s.MaxRenderLatencyMs, "0.0", " ms") : "--",
                        s != null ? FmtAvg(s.AvgRenderLatencyMs, "0.0", " ms") : "--",
                        SensorValueKind.Fps);
                }
                if (!string.IsNullOrEmpty(st.PresentFlipMode))
                {
                    AddRow("Perf", "Present Flip Mode", st.PresentFlipMode, "--", "--", "--", SensorValueKind.Flag);
                }
                if (!string.IsNullOrEmpty(st.FrameGenSummary))
                {
                    AddRow("Perf", "Frame Generation / Upscaler", st.FrameGenSummary, "--", "--", "--", SensorValueKind.Flag);
                }
            }
            PruneEmptyGroupIfNeeded(hdr);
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
                if (_copyBtn != null) _copyBtn.Text = "Copy";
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
