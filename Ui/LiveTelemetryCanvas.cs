using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Text;
using System.Windows.Forms;

namespace MiniFanControl
{
    public class LiveTelemetryCanvas : Control
    {
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public TelemetrySessionStats Stats { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public FanStatus Status { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool IsDarkMode { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool IsRadeonTheme { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool IsAfterburnerTheme { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool IsXmasTheme { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool IsStandbyOledTheme { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool HasDualFans { get; set; }

        // 0 = All / Default (CPU), 1 = Highlight CPU Temp, 2 = Highlight iGPU Temp, 3 = Highlight Power W, 7 = RAM, 8 = FCLK, 9 = Ambient
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public int HighlightMetric { get; set; }

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public int SampleIntervalMs { get; set; }

        public bool UseCpuFanLabel = false;
        public string SecondaryFanShortLabel = null;

        public bool ShowCpu = true;
        public bool ShowGpu = true;
        public bool ShowRam = true;
        public bool ShowFabricClock = false;
        public bool ShowNvme = true;
        public bool ShowPower = true;
        public bool ShowAmbient = true;
        public bool ShowApuRpm = true;
        public bool ShowSysRpm = true;
        public bool ShowGpuFanRpm = true;
        public readonly bool[] ShowExtraFanRpm = new bool[] { true, true, true, true };
        public bool AutoScale = true;
        public bool UseFahrenheit = false;
        public bool IsPaused = false;
        public bool ShowRamPower { get { return ShowRam; } set { ShowRam = value; } }

        private bool _isPoppedOut = false;
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool IsPoppedOut
        {
            get { return _isPoppedOut; }
            set
            {
                if (_isPoppedOut != value)
                {
                    _isPoppedOut = value;
                    Invalidate();
                }
            }
        }

        public event EventHandler ResetPeaksRequested;
        public event EventHandler HighlightMetricChanged;
        public event EventHandler TrendVisibilityChanged;
        public event EventHandler PopOutToggleRequested;

        private int _hoverSampleIdx = -1;
        private int _hoverMouseX = -1;
        private int _hoverPillIdx = -1;
        private readonly ToolTip _pillToolTip;
        private string _lastPillTipText = "";
        private readonly Rectangle[] _pillRects = new Rectangle[21]; // 0..8: core metrics, 9: AutoZoom, 10: Reset, 11: Pause, 12: All, 13: Temps, 14: Cool, 15..18: Extra Fans 3..6, 19: Discrete GPU Fan RPM, 20: Pop Out / Dock
        private TelemetrySessionStats _pausedSnapshot;

        private static TelemetrySessionStats CaptureSnapshot(TelemetrySessionStats src)
        {
            if (src == null) return null;
            TelemetrySessionStats snap = new TelemetrySessionStats();
            if (src.CpuHistory != null) snap.CpuHistory.AddRange(src.CpuHistory);
            if (src.GpuHistory != null) snap.GpuHistory.AddRange(src.GpuHistory);
            if (src.RamTempHistory != null) snap.RamTempHistory.AddRange(src.RamTempHistory);
            if (src.RamPowerHistory != null) snap.RamPowerHistory.AddRange(src.RamPowerHistory);
            if (src.RamLoadHistory != null) snap.RamLoadHistory.AddRange(src.RamLoadHistory);
            if (src.FabricClockHistory != null) snap.FabricClockHistory.AddRange(src.FabricClockHistory);
            if (src.NvmeHistory != null) snap.NvmeHistory.AddRange(src.NvmeHistory);
            if (src.PowerHistory != null) snap.PowerHistory.AddRange(src.PowerHistory);
            if (src.AmbientHistory != null) snap.AmbientHistory.AddRange(src.AmbientHistory);
            if (src.Fan1RpmHistory != null) snap.Fan1RpmHistory.AddRange(src.Fan1RpmHistory);
            if (src.Fan2RpmHistory != null) snap.Fan2RpmHistory.AddRange(src.Fan2RpmHistory);
            if (src.GpuFanRpmHistory != null) snap.GpuFanRpmHistory.AddRange(src.GpuFanRpmHistory);
            for (int e = 0; e < TelemetrySessionStats.MAX_EXTRA_FANS; e++)
            {
                List<int> srcRpm = src.GetExtraFanRpmHistory(3 + e);
                List<int> dstRpm = snap.GetExtraFanRpmHistory(3 + e);
                if (srcRpm != null && dstRpm != null) dstRpm.AddRange(srcRpm);
                List<int> srcDuty = src.GetExtraFanDutyHistory(3 + e);
                List<int> dstDuty = snap.GetExtraFanDutyHistory(3 + e);
                if (srcDuty != null && dstDuty != null) dstDuty.AddRange(srcDuty);
            }
            return snap;
        }

        private void TogglePause()
        {
            IsPaused = !IsPaused;
            _pausedSnapshot = IsPaused ? CaptureSnapshot(Stats) : null;
            Invalidate();
        }

        private static readonly Font AxisFont = new Font("Segoe UI", 7.0f, FontStyle.Regular);
        private static readonly Font PillFontBold = new Font("Segoe UI", 7.25f, FontStyle.Bold);
        private static readonly Font PillFontReg = new Font("Segoe UI", 7.25f, FontStyle.Regular);
        private static readonly Font HudFont = new Font("Segoe UI", 7.5f, FontStyle.Bold);

        public LiveTelemetryCanvas()
        {
            DoubleBuffered = true;
            _pillToolTip = new ToolTip { InitialDelay = 350, AutoPopDelay = 8000, ShowAlways = true };
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleName = "Live Telemetry Trend Graph";
            AccessibleDescription = "Multi-sensor historical trend chart. Press R to reset session peaks.";
            AccessibleRole = AccessibleRole.Chart;
            IsDarkMode = true;
            HasDualFans = true;
            HighlightMetric = 0;
            Cursor = Cursors.Cross;
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.R && ResetPeaksRequested != null)
            {
                IsPaused = false;
                _pausedSnapshot = null;
                ResetPeaksRequested(this, EventArgs.Empty);
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.P || e.KeyCode == Keys.Space)
            {
                TogglePause();
                e.Handled = true;
            }
        }

        private int _legendRows = 1;
        private int _lastLegendBottom = 0;

        private Rectangle GetPlotRect()
        {
            float sc = DpiScaler.GetControlScale(this);
            int minTop = DpiScaler.Scale(_legendRows > 1 ? 48 : 30, sc);
            int top = Math.Max(minTop, _lastLegendBottom);
            return new Rectangle(
                DpiScaler.Scale(42, sc),
                top,
                Math.Max(DpiScaler.Scale(60, sc), Width - DpiScaler.Scale(92, sc)),
                Math.Max(DpiScaler.Scale(40, sc), Height - top - DpiScaler.Scale(20, sc)));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            bool needRepaint = (_hoverSampleIdx != -1 || _hoverPillIdx != -1);
            _hoverSampleIdx = -1;
            _hoverMouseX = -1;
            _hoverPillIdx = -1;
            if (needRepaint) Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _pillToolTip != null)
            {
                try { _pillToolTip.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int foundPill = -1;
            for (int i = 0; i < _pillRects.Length; i++)
            {
                if (_pillRects[i].Width > 0 && _pillRects[i].Contains(e.Location))
                {
                    foundPill = i;
                    break;
                }
            }
            bool pillChanged = (foundPill != _hoverPillIdx);
            _hoverPillIdx = foundPill;
            Cursor = foundPill >= 0 ? Cursors.Hand : Cursors.Cross;
            if (pillChanged && _pillToolTip != null)
            {
                string wantTip = (foundPill == 20)
                    ? (_isPoppedOut
                        ? Loc.T("Tip_Dock_Chart", "Snap this chart back into the main window")
                        : Loc.T("Tip_PopOut_Chart", "Detach into an always-on-top window (stays live even when main window is minimized or in tray)"))
                    : "";
                if (!string.Equals(wantTip, _lastPillTipText, StringComparison.Ordinal))
                {
                    _lastPillTipText = wantTip;
                    _pillToolTip.SetToolTip(this, wantTip);
                }
            }

            TelemetrySessionStats activeStats = (IsPaused && _pausedSnapshot != null) ? _pausedSnapshot : Stats;
            Rectangle plot = GetPlotRect();
            int count = (activeStats != null && activeStats.CpuHistory != null) ? activeStats.CpuHistory.Count : 0;
            if (count > 0 && plot.Contains(e.Location))
            {
                float normX = (float)(e.X - plot.Left) / Math.Max(1, plot.Width);
                int idx = count == 1 ? 0 : (int)Math.Round(normX * (count - 1));
                idx = Math.Max(0, Math.Min(count - 1, idx));
                if (idx != _hoverSampleIdx || Math.Abs(e.X - _hoverMouseX) > 1 || pillChanged)
                {
                    _hoverSampleIdx = idx;
                    _hoverMouseX = e.X;
                    Invalidate();
                }
            }
            else if (_hoverSampleIdx != -1 || pillChanged)
            {
                _hoverSampleIdx = -1;
                _hoverMouseX = -1;
                Invalidate();
            }
        }

        public void SaveGraphAsPng(string path)
        {
            try
            {
                using (Bitmap bmp = new Bitmap(Math.Max(1, Width), Math.Max(1, Height)))
                {
                    DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                    bmp.Save(path, ImageFormat.Png);
                }
            }
            catch { }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            if (e.Button == MouseButtons.Right)
            {
                ContextMenuStrip cm = new ContextMenuStrip();
                cm.Items.Add("Show All Trends", null, (s, args) =>
                {
                    ShowCpu = ShowGpu = ShowRam = ShowNvme = ShowPower = ShowAmbient = ShowApuRpm = ShowGpuFanRpm = true;
                    ShowSysRpm = HasDualFans;
                    for (int exi = 0; exi < ShowExtraFanRpm.Length; exi++) ShowExtraFanRpm[exi] = true;
                    Invalidate();
                    if (TrendVisibilityChanged != null) TrendVisibilityChanged(this, EventArgs.Empty);
                });
                cm.Items.Add("Temps Only (CPU / iGPU / RAM / NVMe / Chas)", null, (s, args) =>
                {
                    ShowCpu = ShowGpu = ShowRam = ShowNvme = ShowAmbient = true;
                    ShowPower = ShowApuRpm = ShowSysRpm = ShowGpuFanRpm = false;
                    for (int exi = 0; exi < ShowExtraFanRpm.Length; exi++) ShowExtraFanRpm[exi] = false;
                    Invalidate();
                    if (TrendVisibilityChanged != null) TrendVisibilityChanged(this, EventArgs.Empty);
                });
                cm.Items.Add("Power && Fans Only (PWR / APU / SYS / Extra)", null, (s, args) =>
                {
                    ShowCpu = ShowGpu = ShowRam = ShowNvme = ShowAmbient = false;
                    ShowPower = ShowApuRpm = ShowGpuFanRpm = true;
                    ShowSysRpm = HasDualFans;
                    for (int exi = 0; exi < ShowExtraFanRpm.Length; exi++) ShowExtraFanRpm[exi] = true;
                    Invalidate();
                    if (TrendVisibilityChanged != null) TrendVisibilityChanged(this, EventArgs.Empty);
                });
                cm.Items.Add(new ToolStripSeparator());
                cm.Items.Add("Save Live Graph Snapshot as PNG...", null, (s, args) =>
                {
                    using (SaveFileDialog sfd = new SaveFileDialog())
                    {
                        sfd.Filter = "PNG Image (*.png)|*.png";
                        sfd.FileName = string.Format("telemetry-graph-{0:yyyyMMdd-HHmmss}.png", DateTime.Now);
                        if (sfd.ShowDialog() == DialogResult.OK)
                        {
                            SaveGraphAsPng(sfd.FileName);
                        }
                    }
                });
                cm.Items.Add(new ToolStripSeparator());
                cm.Items.Add(IsPaused ? "▶ Resume Live Timeline" : "⏸ Pause / Freeze Timeline", null, (s, args) =>
                {
                    TogglePause();
                });
                cm.Items.Add("Reset Session Peaks", null, (s, args) =>
                {
                    IsPaused = false;
                    _pausedSnapshot = null;
                    if (ResetPeaksRequested != null) ResetPeaksRequested(this, EventArgs.Empty);
                });
                cm.Items.Add(new ToolStripSeparator());
                cm.Items.Add(_isPoppedOut ? "↙ Dock Live Trend Back Into Main Window" : "⧉ Pop Out Live Trend Window", null, (s, args) =>
                {
                    EventHandler h = PopOutToggleRequested;
                    if (h != null) h(this, EventArgs.Empty);
                });
                Win11VisualStyle.ApplyThemeToMenu(cm, ThemePalette.ResolveFromFlags(IsDarkMode, IsRadeonTheme, IsAfterburnerTheme, IsXmasTheme, IsStandbyOledTheme));
                cm.Closed += (s, args) =>
                {
                    if (IsHandleCreated && !IsDisposed)
                    {
                        try { BeginInvoke((Action)delegate { try { if (!cm.IsDisposed) cm.Dispose(); } catch { } }); } catch { }
                    }
                };
                cm.Show(this, e.Location);
                return;
            }

            if (e.Button != MouseButtons.Left) return;

            // 1. Priority check for Action & Quick-Filter Pills (Pop Out/Dock, Pause, Auto-Zoom, Reset, All, Temps, Cool)
            if (_pillRects[20].Width > 0 && _pillRects[20].Contains(e.Location))
            {
                EventHandler h = PopOutToggleRequested;
                if (h != null) h(this, EventArgs.Empty);
                return;
            }
            if (_pillRects[11].Width > 0 && _pillRects[11].Contains(e.Location))
            {
                TogglePause();
                return;
            }
            if (_pillRects[9].Width > 0 && _pillRects[9].Contains(e.Location))
            {
                AutoScale = !AutoScale;
                Invalidate();
                return;
            }
            if (_pillRects[10].Width > 0 && _pillRects[10].Contains(e.Location))
            {
                IsPaused = false;
                _pausedSnapshot = null;
                if (ResetPeaksRequested != null) ResetPeaksRequested(this, EventArgs.Empty);
                Invalidate();
                return;
            }
            if (_pillRects[12].Width > 0 && _pillRects[12].Contains(e.Location))
            {
                ShowCpu = ShowGpu = ShowRam = ShowNvme = ShowPower = ShowAmbient = ShowApuRpm = ShowGpuFanRpm = true;
                ShowSysRpm = HasDualFans;
                for (int ex = 0; ex < ShowExtraFanRpm.Length; ex++) ShowExtraFanRpm[ex] = true;
                if (TrendVisibilityChanged != null) TrendVisibilityChanged(this, EventArgs.Empty);
                Invalidate();
                return;
            }
            if (_pillRects[13].Width > 0 && _pillRects[13].Contains(e.Location))
            {
                ShowCpu = ShowGpu = ShowRam = ShowNvme = ShowAmbient = true;
                ShowPower = ShowApuRpm = ShowSysRpm = ShowGpuFanRpm = false;
                for (int ex = 0; ex < ShowExtraFanRpm.Length; ex++) ShowExtraFanRpm[ex] = false;
                if (HighlightMetric == 3 || HighlightMetric == 4 || HighlightMetric == 5 || (HighlightMetric >= 10 && HighlightMetric <= 14))
                {
                    HighlightMetric = 1;
                    if (HighlightMetricChanged != null) HighlightMetricChanged(this, EventArgs.Empty);
                }
                if (TrendVisibilityChanged != null) TrendVisibilityChanged(this, EventArgs.Empty);
                Invalidate();
                return;
            }
            if (_pillRects[14].Width > 0 && _pillRects[14].Contains(e.Location))
            {
                ShowCpu = ShowGpu = ShowRam = ShowNvme = ShowAmbient = false;
                ShowPower = ShowApuRpm = ShowGpuFanRpm = true;
                ShowSysRpm = HasDualFans;
                for (int ex = 0; ex < ShowExtraFanRpm.Length; ex++) ShowExtraFanRpm[ex] = true;
                if (HighlightMetric != 3 && HighlightMetric != 4 && HighlightMetric != 5 && !(HighlightMetric >= 10 && HighlightMetric <= 14))
                {
                    HighlightMetric = 4;
                    if (HighlightMetricChanged != null) HighlightMetricChanged(this, EventArgs.Empty);
                }
                if (TrendVisibilityChanged != null) TrendVisibilityChanged(this, EventArgs.Empty);
                Invalidate();
                return;
            }

            // Extra Fan Metric Pills (15..18 -> MetricKinds 10..13) + Discrete GPU Fan Pill (19 -> MetricKind 14)
            bool shiftHeld = (Control.ModifierKeys & Keys.Shift) != 0;
            if (_pillRects[19].Width > 0 && _pillRects[19].Contains(e.Location))
            {
                if (shiftHeld)
                {
                    ShowCpu = ShowGpu = ShowRam = ShowNvme = ShowPower = ShowAmbient = ShowApuRpm = ShowSysRpm = false;
                    for (int ex = 0; ex < ShowExtraFanRpm.Length; ex++) ShowExtraFanRpm[ex] = false;
                    ShowGpuFanRpm = true;
                    HighlightMetric = 14;
                    if (HighlightMetricChanged != null) HighlightMetricChanged(this, EventArgs.Empty);
                }
                else
                {
                    ShowGpuFanRpm = !ShowGpuFanRpm;
                    if (ShowGpuFanRpm)
                    {
                        HighlightMetric = 14;
                        if (HighlightMetricChanged != null) HighlightMetricChanged(this, EventArgs.Empty);
                    }
                    else if (HighlightMetric == 14)
                    {
                        HighlightMetric = 1;
                        if (HighlightMetricChanged != null) HighlightMetricChanged(this, EventArgs.Empty);
                    }
                }
                if (TrendVisibilityChanged != null) TrendVisibilityChanged(this, EventArgs.Empty);
                Invalidate();
                return;
            }
            for (int ex = 0; ex < 4; ex++)
            {
                int pIdx = 15 + ex;
                if (_pillRects[pIdx].Width > 0 && _pillRects[pIdx].Contains(e.Location))
                {
                    int metricId = 10 + ex;
                    if (shiftHeld)
                    {
                        ShowCpu = ShowGpu = ShowRam = ShowFabricClock = ShowNvme = ShowPower = ShowAmbient = ShowApuRpm = ShowSysRpm = false;
                        for (int k = 0; k < 4; k++) ShowExtraFanRpm[k] = (k == ex);
                        HighlightMetric = metricId;
                        if (HighlightMetricChanged != null) HighlightMetricChanged(this, EventArgs.Empty);
                        if (TrendVisibilityChanged != null) TrendVisibilityChanged(this, EventArgs.Empty);
                        Invalidate();
                        return;
                    }
                    bool curVis = ShowExtraFanRpm[ex];
                    bool curHl = (HighlightMetric == metricId);
                    if (!curVis) { ShowExtraFanRpm[ex] = true; HighlightMetric = metricId; }
                    else if (!curHl) { ShowExtraFanRpm[ex] = true; HighlightMetric = metricId; }
                    else { ShowExtraFanRpm[ex] = false; HighlightMetric = 0; }
                    if (HighlightMetricChanged != null) HighlightMetricChanged(this, EventArgs.Empty);
                    if (TrendVisibilityChanged != null) TrendVisibilityChanged(this, EventArgs.Empty);
                    Invalidate();
                    return;
                }
            }

            // 2. Metric Pills (0..8) — Shift+Click solos a single series; Left-click spotlights -> hides -> shows
            for (int i = 0; i < 9; i++)
            {
                if (_pillRects[i].Width > 0 && _pillRects[i].Contains(e.Location))
                {
                    int metricId = (i == 0) ? 1 : (i == 1 ? 2 : (i == 2 ? 7 : (i == 3 ? 8 : (i == 4 ? 6 : (i == 5 ? 3 : (i == 6 ? 9 : (i == 7 ? 4 : 5)))))));
                    if (shiftHeld)
                    {
                        ShowCpu = (i == 0);
                        ShowGpu = (i == 1);
                        ShowRam = (i == 2);
                        ShowFabricClock = (i == 3);
                        ShowNvme = (i == 4);
                        ShowPower = (i == 5);
                        ShowAmbient = (i == 6);
                        ShowApuRpm = (i == 7);
                        ShowSysRpm = (i == 8 && HasDualFans);
                        for (int k = 0; k < 4; k++) ShowExtraFanRpm[k] = false;
                        HighlightMetric = metricId;
                        if (HighlightMetricChanged != null) HighlightMetricChanged(this, EventArgs.Empty);
                        if (TrendVisibilityChanged != null) TrendVisibilityChanged(this, EventArgs.Empty);
                        Invalidate();
                        return;
                    }

                    bool curVisible = (i == 0) ? ShowCpu : (i == 1 ? ShowGpu : (i == 2 ? ShowRam : (i == 3 ? ShowFabricClock : (i == 4 ? ShowNvme : (i == 5 ? ShowPower : (i == 6 ? ShowAmbient : (i == 7 ? ShowApuRpm : ShowSysRpm)))))));
                    bool curHighlighted = (HighlightMetric == metricId);
                    bool newVisible;
                    int newHighlight = HighlightMetric;

                    if (!curVisible)
                    {
                        newVisible = true;
                        newHighlight = metricId;
                    }
                    else if (!curHighlighted)
                    {
                        newVisible = true;
                        newHighlight = metricId;
                    }
                    else
                    {
                        newVisible = false;
                        newHighlight = 0;
                    }

                    if (i == 0) ShowCpu = newVisible;
                    else if (i == 1) ShowGpu = newVisible;
                    else if (i == 2) ShowRam = newVisible;
                    else if (i == 3) ShowFabricClock = newVisible;
                    else if (i == 4) ShowNvme = newVisible;
                    else if (i == 5) ShowPower = newVisible;
                    else if (i == 6) ShowAmbient = newVisible;
                    else if (i == 7) ShowApuRpm = newVisible;
                    else if (i == 8) ShowSysRpm = newVisible;

                    HighlightMetric = newHighlight;
                    if (HighlightMetricChanged != null) HighlightMetricChanged(this, EventArgs.Empty);
                    if (TrendVisibilityChanged != null) TrendVisibilityChanged(this, EventArgs.Empty);
                    Invalidate();
                    return;
                }
            }
        }

        internal Rectangle TestGetPillRect(int idx)
        {
            if (idx >= 0 && idx < _pillRects.Length) return _pillRects[idx];
            return Rectangle.Empty;
        }

        internal void TestOnMouseDown(MouseEventArgs e)
        {
            OnMouseDown(e);
        }

        /// <summary>
        /// Computes the vertical plotting range (Watts) for the Live Trend Power series:
        /// - When Power is spotlighted (highlightMetric == 3) in Auto-Zoom, reuses leftMin..leftMax.
        /// - In Auto-Zoom overview, auto-scales to the visible Power range (min 20W span) so desktop
        ///   total power (e.g. 220-260W) animates cleanly without compressing the temperature axis.
        /// - In fixed 0-100 mode, preserves exact 0..100 for Mini PCs (&lt;= 100W) and rounds up to a
        ///   clean 50W desktop ceiling (e.g. 0..300W) whenever visible power exceeds 100W.
        /// </summary>
        internal static void ResolvePowerPlotRange(
            IList<int> powerHistory,
            int count,
            bool autoScale,
            int highlightMetric,
            float leftMin,
            float leftMax,
            out float pwrMin,
            out float pwrMax)
        {
            pwrMin = leftMin;
            pwrMax = leftMax;
            if (powerHistory == null || powerHistory.Count == 0 || count <= 0)
                return;

            int pLo = int.MaxValue;
            int pHi = int.MinValue;
            int limit = Math.Min(count, powerHistory.Count);
            for (int i = 0; i < limit; i++)
            {
                int v = powerHistory[i];
                if (v > 0)
                {
                    if (v < pLo) pLo = v;
                    if (v > pHi) pHi = v;
                }
            }
            if (pLo > pHi)
                return;

            if (autoScale)
            {
                if (highlightMetric == 3)
                {
                    pwrMin = leftMin;
                    pwrMax = leftMax;
                    return;
                }
                float span = Math.Max(16f, (pHi - pLo) * 0.25f);
                float pad = Math.Max(6f, span * 0.5f);
                pwrMin = Math.Max(0f, pLo - pad);
                pwrMax = pHi + pad;
                if (pwrMax - pwrMin < 20f)
                {
                    float mid = (pwrMin + pwrMax) * 0.5f;
                    pwrMin = Math.Max(0f, mid - 10f);
                    pwrMax = pwrMin + 20f;
                }
            }
            else
            {
                pwrMin = 0f;
                if (pHi <= 100)
                {
                    pwrMax = 100f;
                }
                else
                {
                    pwrMax = (float)(Math.Ceiling((pHi * 1.15) / 50.0) * 50.0);
                }
            }
        }

        private static PointF[] BuildSeriesPoints(List<int> list, int count, Rectangle plot, float scaleMin, float scaleMax, float multiplier = 1.0f)
        {
            PointF[] pts = new PointF[Math.Max(2, count)];
            float span = Math.Max(1f, scaleMax - scaleMin);
            if (count == 1)
            {
                float norm = (list[0] * multiplier - scaleMin) / span;
                norm = Math.Max(0f, Math.Min(1f, norm));
                float y = plot.Bottom - norm * plot.Height;
                pts[0] = new PointF(plot.Left, y);
                pts[1] = new PointF(plot.Right, y);
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    float x = plot.Left + (plot.Width * i) / (float)(count - 1);
                    int v = i < list.Count ? list[i] : list[list.Count - 1];
                    float norm = (v * multiplier - scaleMin) / span;
                    norm = Math.Max(0f, Math.Min(1f, norm));
                    float y = plot.Bottom - norm * plot.Height;
                    pts[i] = new PointF(x, y);
                }
            }
            return pts;
        }

        private void DrawSeriesLine(Graphics g, PointF[] pts, Rectangle plot, Color color, bool isHighlighted, bool isDashed)
        {
            if (pts == null || pts.Length < 2) return;

            if (isHighlighted)
            {
                using (GraphicsPath areaPath = new GraphicsPath())
                {
                    areaPath.AddLines(pts);
                    areaPath.AddLine(pts[pts.Length - 1].X, plot.Bottom, pts[0].X, plot.Bottom);
                    areaPath.CloseFigure();
                    using (LinearGradientBrush areaBr = new LinearGradientBrush(
                        new Point(plot.Left, plot.Top),
                        new Point(plot.Left, plot.Bottom),
                        Color.FromArgb(IsDarkMode ? 75 : 55, color),
                        Color.FromArgb(6, color)))
                    {
                        g.FillPath(areaBr, areaPath);
                    }
                }
                using (Pen glowPen = new Pen(Color.FromArgb(55, color), 5.0f))
                {
                    glowPen.LineJoin = LineJoin.Round;
                    g.DrawLines(glowPen, pts);
                }
            }

            using (Pen pen = new Pen(color, isHighlighted ? 2.5f : (isDashed ? 1.5f : 1.85f)))
            {
                pen.LineJoin = LineJoin.Round;
                if (isDashed) pen.DashStyle = DashStyle.Dash;
                g.DrawLines(pen, pts);
            }

            PointF last = pts[pts.Length - 1];
            float r = isHighlighted ? 4.2f : 2.8f;
            using (SolidBrush br = new SolidBrush(color))
            {
                g.FillEllipse(br, last.X - r, last.Y - r, r * 2f, r * 2f);
            }
        }

        private class CanvasEndpointBadge
        {
            public float TargetY;
            public float DisplayY;
            public string Text;
            public Color Color;
            public bool Highlighted;
        }

        private static void DrawCanvasBadges(Graphics g, Rectangle plot, List<CanvasEndpointBadge> badges, bool isDark, float sc)
        {
            if (badges == null || badges.Count == 0) return;

            Size sampleSz = TextRenderer.MeasureText(g, "88°C", AxisFont, Size.Empty, TextFormatFlags.NoPadding);
            int baseBh = Math.Max(DpiScaler.Scale(14, sc), sampleSz.Height + DpiScaler.Scale(3, sc));
            int padX = DpiScaler.Scale(4, sc);
            int radius = Math.Max(2, DpiScaler.Scale(3, sc));

            badges.Sort((a, b) => a.TargetY.CompareTo(b.TargetY));
            float minSpacing = baseBh + Math.Max(1.5f, 2f * sc);
            for (int i = 0; i < badges.Count; i++)
                badges[i].DisplayY = badges[i].TargetY;

            for (int i = 1; i < badges.Count; i++)
            {
                if (badges[i].DisplayY < badges[i - 1].DisplayY + minSpacing)
                    badges[i].DisplayY = badges[i - 1].DisplayY + minSpacing;
            }

            float maxBottom = plot.Bottom - (baseBh / 2f + 2f);
            if (badges[badges.Count - 1].DisplayY > maxBottom)
            {
                badges[badges.Count - 1].DisplayY = maxBottom;
                for (int i = badges.Count - 2; i >= 0; i--)
                {
                    if (badges[i].DisplayY > badges[i + 1].DisplayY - minSpacing)
                        badges[i].DisplayY = badges[i + 1].DisplayY - minSpacing;
                }
            }

            float minTop = plot.Top + (baseBh / 2f + 2f);
            for (int i = 0; i < badges.Count; i++)
            {
                if (badges[i].DisplayY < minTop)
                    badges[i].DisplayY = minTop;
            }

            Color bgPill = isDark ? Color.FromArgb(220, 15, 23, 42) : Color.FromArgb(235, 248, 250, 252);
            using (SolidBrush bgBr = new SolidBrush(bgPill))
            {
                for (int i = 0; i < badges.Count; i++)
                {
                    CanvasEndpointBadge b = badges[i];
                    Size sz = TextRenderer.MeasureText(g, b.Text, AxisFont, Size.Empty, TextFormatFlags.NoPadding);
                    int bw = sz.Width + padX * 2;
                    int bh = Math.Max(baseBh, sz.Height + DpiScaler.Scale(2, sc));
                    int bx = plot.Right - bw - Math.Max(2, DpiScaler.Scale(2, sc));
                    int by = (int)Math.Round(b.DisplayY - bh / 2f);
                    Rectangle badgeRect = new Rectangle(bx, by, bw, bh);

                    using (Pen tickPen = new Pen(Color.FromArgb(140, b.Color), 1f))
                    {
                        g.DrawLine(tickPen, plot.Right, b.TargetY, bx + bw, b.DisplayY);
                    }

                    Win11VisualStyle.FillRoundedRect(g, bgBr, badgeRect, radius);
                    Win11VisualStyle.DrawRoundedCardBorder(g, badgeRect, b.Highlighted ? b.Color : Color.FromArgb(150, b.Color), radius, b.Highlighted ? 1.5f : 1f);
                    TextRenderer.DrawText(g, b.Text, AxisFont, badgeRect, b.Color,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }
            }
        }

        private int MeasurePillHeight(Graphics g, float sc)
        {
            Size sz = TextRenderer.MeasureText(g, "Ag", PillFontBold, Size.Empty, TextFormatFlags.NoPadding);
            return Math.Max(DpiScaler.Scale(18, sc), sz.Height + DpiScaler.Scale(5, sc));
        }

        private int MeasurePillWidth(Graphics g, string text, bool highlighted, float sc)
        {
            Font f = highlighted ? PillFontBold : PillFontReg;
            Size sz = TextRenderer.MeasureText(g, text ?? "", f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return sz.Width + DpiScaler.Scale(9, sc);
        }

        private void DrawLegendPillAt(Graphics g, int idx, int x, int y, int w, int h, float sc, string text, Color seriesColor, bool active, bool highlighted)
        {
            Font f = highlighted ? PillFontBold : PillFontReg;
            Rectangle r = new Rectangle(x, y, w, h);
            _pillRects[idx] = r;
            bool hovered = (_hoverPillIdx == idx);
            int radius = Math.Max(3, DpiScaler.Scale(4, sc));

            ThemePalette pillPal = ThemePalette.ResolveFromFlags(IsDarkMode, IsRadeonTheme, IsAfterburnerTheme, IsXmasTheme, IsStandbyOledTheme);
            Color pillBg = !active
                ? pillPal.Surface2
                : (highlighted
                    ? Color.FromArgb(pillPal.IsDark ? 88 : 56, seriesColor)
                    : Color.FromArgb(hovered ? (pillPal.IsDark ? 54 : 36) : (pillPal.IsDark ? 32 : 22), seriesColor));
            Color borderCol = !active
                ? (hovered ? seriesColor : pillPal.Border)
                : ((highlighted || hovered) ? seriesColor : Color.FromArgb(140, seriesColor));
            Color textCol = !active
                ? pillPal.TextDim
                : (pillPal.IsDark ? Color.White : Color.Black);

            using (SolidBrush bgBr = new SolidBrush(pillBg))
            {
                Win11VisualStyle.FillRoundedRect(g, bgBr, r, radius);
            }
            Win11VisualStyle.DrawRoundedCardBorder(g, r, borderCol, radius, (highlighted || hovered) ? 1.4f : 1f);
            TextRenderer.DrawText(g, text, f, r, textCol,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        private void DrawFlowPill(Graphics g, int idx, ref int curX, ref int curY, int row1Y, int row2Y, int pillH, float sc, int actionRightLimit, string text, Color seriesColor, bool active, bool highlighted)
        {
            if (!active && text != null && text.StartsWith("●"))
                text = "○" + text.Substring(1);
            int w = MeasurePillWidth(g, text, highlighted, sc);
            int padEdge = DpiScaler.Scale(6, sc);
            int pillGap = DpiScaler.Scale(3, sc);

            // If pill exceeds row boundary (action buttons on row 1, or right edge on row 2), wrap to row 2
            int limit = (curY == row1Y) ? actionRightLimit : (Width - DpiScaler.Scale(10, sc));
            if (curX + w > limit && curX > padEdge)
            {
                curY = row2Y;
                curX = padEdge;
            }

            DrawLegendPillAt(g, idx, curX, curY, w, pillH, sc, text, seriesColor, active, highlighted);
            curX += w + pillGap;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color bg = IsStandbyOledTheme
                ? Color.FromArgb(0x0B, 0x0B, 0x0D)
                : (IsXmasTheme
                    ? Color.White
                    : (IsAfterburnerTheme
                        ? Color.FromArgb(0x13, 0x15, 0x19)
                        : (IsRadeonTheme
                            ? Color.FromArgb(0x16, 0x0A, 0x0E)
                            : (IsDarkMode ? Color.FromArgb(0x16, 0x16, 0x22) : Color.FromArgb(0xF8, 0xFA, 0xFC)))));
            Color gridColor = IsStandbyOledTheme
                ? Color.FromArgb(0x1E, 0x1E, 0x24)
                : (IsXmasTheme
                    ? Color.FromArgb(0xE4, 0xE4, 0xE7)
                    : (IsAfterburnerTheme
                        ? Color.FromArgb(0x28, 0x30, 0x3A)
                        : (IsRadeonTheme
                            ? Color.FromArgb(0x42, 0x1C, 0x26)
                            : (IsDarkMode ? Color.FromArgb(0x2D, 0x2F, 0x42) : Color.FromArgb(0xE2, 0xE8, 0xF0)))));
            Color labelColor = IsStandbyOledTheme
                ? Color.FromArgb(0x8E, 0x8E, 0x93)
                : (IsXmasTheme
                    ? Color.FromArgb(0x18, 0x18, 0x1B)
                    : (IsAfterburnerTheme
                        ? Color.FromArgb(0x8A, 0x96, 0xA8)
                        : (IsRadeonTheme
                            ? Color.FromArgb(0xD6, 0xA8, 0xB4)
                            : (IsDarkMode ? Color.FromArgb(0x94, 0x99, 0xB0) : Color.FromArgb(0x47, 0x55, 0x69)))));

            Color cpuColor = IsXmasTheme
                ? Color.FromArgb(0xDC, 0x26, 0x26)
                : (IsAfterburnerTheme
                    ? Color.FromArgb(0x00, 0xE6, 0x76)
                    : (IsRadeonTheme
                        ? Color.FromArgb(0xF4, 0x3F, 0x5E)
                        : (IsDarkMode ? Color.FromArgb(0x60, 0xA5, 0xFA) : Color.FromArgb(0x25, 0x63, 0xEB))));
            Color gpuColor = IsXmasTheme
                ? Color.FromArgb(0x18, 0x18, 0x1B)
                : (IsAfterburnerTheme
                    ? Color.FromArgb(0x00, 0xE5, 0xFF)
                    : (IsRadeonTheme
                        ? Color.FromArgb(0x38, 0xBD, 0xF8)
                        : (IsDarkMode ? Color.FromArgb(0x4A, 0xDE, 0x80) : Color.FromArgb(0x16, 0xA3, 0x4A))));
            Color nvmeColor = IsXmasTheme ? Color.FromArgb(0x99, 0x1B, 0x1B) : (IsDarkMode ? Color.FromArgb(0x22, 0xD3, 0xEE) : Color.FromArgb(0x08, 0x91, 0xB2));
            Color pwrColor = IsXmasTheme
                ? Color.FromArgb(0xEF, 0x44, 0x44)
                : (IsAfterburnerTheme
                    ? Color.FromArgb(0xFF, 0x91, 0x00)
                    : (IsRadeonTheme
                        ? Color.FromArgb(0xFB, 0x92, 0x3C)
                        : (IsDarkMode ? Color.FromArgb(0xFB, 0xBF, 0x24) : Color.FromArgb(0xD9, 0x77, 0x06))));
            Color ramColor = IsXmasTheme ? Color.FromArgb(0x3F, 0x3F, 0x46) : (IsDarkMode ? Color.FromArgb(0x81, 0x8C, 0xF8) : Color.FromArgb(0x4F, 0x46, 0xE5));
            Color fclkColor = IsXmasTheme ? Color.FromArgb(0x52, 0x52, 0x5B) : Color.FromArgb(0x10, 0xB9, 0x81);
            Color ambColor = IsXmasTheme ? Color.FromArgb(0x71, 0x71, 0x7A) : (IsDarkMode ? Color.FromArgb(0xE2, 0xE8, 0xF0) : Color.FromArgb(0x47, 0x55, 0x69));
            Color apuRpmColor = IsXmasTheme ? Color.FromArgb(0xB9, 0x1C, 0x1C) : (IsAfterburnerTheme ? Color.FromArgb(0x00, 0xE6, 0x76) : (IsDarkMode ? Color.FromArgb(0xC0, 0x84, 0xFC) : Color.FromArgb(0x7C, 0x3A, 0xED)));
            Color sysRpmColor = IsXmasTheme ? Color.FromArgb(0x09, 0x09, 0x0B) : (IsAfterburnerTheme ? Color.FromArgb(0x00, 0xE5, 0xFF) : (IsDarkMode ? Color.FromArgb(0x2D, 0xD4, 0xBF) : Color.FromArgb(0x0D, 0x94, 0x88)));

            g.Clear(bg);
            if (IsXmasTheme && ClientSize.Width > 180 && ClientSize.Height > 100)
            {
                Win11VisualStyle.DrawSnowflake(g, ClientSize.Width - 46f, 64f, 20f, Color.FromArgb(20, 0xDC, 0x26, 0x26), 1.4f);
            }

            TelemetrySessionStats data = (IsPaused && _pausedSnapshot != null) ? _pausedSnapshot : Stats;
            int count = (data != null && data.CpuHistory != null) ? data.CpuHistory.Count : 0;
            int lastCpu = count > 0 ? data.CpuHistory[count - 1] : 0;
            int lastGpu = (data != null && data.GpuHistory.Count > 0) ? data.GpuHistory[data.GpuHistory.Count - 1] : 0;
            int lastRamTemp = (data != null && data.RamTempHistory.Count > 0) ? data.RamTempHistory[data.RamTempHistory.Count - 1] : 0;
            int lastRamLoad = (data != null && data.RamLoadHistory.Count > 0) ? data.RamLoadHistory[data.RamLoadHistory.Count - 1] : 0;
            int lastFclk = (data != null && data.FabricClockHistory.Count > 0) ? data.FabricClockHistory[data.FabricClockHistory.Count - 1] : 0;
            int lastNvme = (data != null && data.NvmeHistory.Count > 0) ? data.NvmeHistory[data.NvmeHistory.Count - 1] : 0;
            int lastPwr = (data != null && data.PowerHistory.Count > 0) ? data.PowerHistory[data.PowerHistory.Count - 1] : 0;
            int lastAmb = (data != null && data.AmbientHistory.Count > 0 && data.AmbientHistory[data.AmbientHistory.Count - 1] > 0) ? data.AmbientHistory[data.AmbientHistory.Count - 1] : (Status.AmbientTemp > 0 ? Status.AmbientTemp : 0);
            int lastF1  = (data != null && data.Fan1RpmHistory.Count > 0) ? data.Fan1RpmHistory[data.Fan1RpmHistory.Count - 1] : 0;
            int lastF2  = (data != null && data.Fan2RpmHistory.Count > 0) ? data.Fan2RpmHistory[data.Fan2RpmHistory.Count - 1] : 0;
            int memClock = Status.RamSpeedMhz;
            string tUnit = TelemetrySessionStats.TempUnit(UseFahrenheit);
            string ramTempPart = (Status.DdrStickCount == 2 && Status.DdrTemp1 > 0 && Status.DdrTemp2 > 0 && Status.DdrTemp1 != Status.DdrTemp2)
                ? string.Format("{0}/{1}{2}", TelemetrySessionStats.ToDisplayTemp(Status.DdrTemp1, UseFahrenheit), TelemetrySessionStats.ToDisplayTemp(Status.DdrTemp2, UseFahrenheit), tUnit)
                : (lastRamTemp > 0 ? string.Format("{0}{1}", TelemetrySessionStats.ToDisplayTemp(lastRamTemp, UseFahrenheit), tUnit) : "");

            string ramPillText;
            if (!string.IsNullOrEmpty(ramTempPart))
            {
                ramPillText = string.Format("● RAM {0}", ramTempPart);
            }
            else if (Status.RamPowerWatts > 0)
            {
                ramPillText = string.Format("● RAM ~{0:0.0}W", Status.RamPowerWatts);
            }
            else
            {
                ramPillText = string.Format("● RAM {0}%", lastRamLoad);
            }

            for (int i = 0; i < _pillRects.Length; i++) _pillRects[i] = Rectangle.Empty;

            // 1. Right Action & Quick-Filter Pills (All, Temps, Cool | Pause, Auto-Zoom, Reset) — dynamically measured for PerMonitorV2 High-DPI
            float sc = DpiScaler.GetControlScale(this);
            int pillH = MeasurePillHeight(g, sc);
            int row1Y = DpiScaler.Scale(5, sc);
            int row2Y = row1Y + pillH + DpiScaler.Scale(4, sc);
            int pillGap = DpiScaler.Scale(3, sc);
            int groupGap = DpiScaler.Scale(6, sc);

            bool isAllPreset = ShowCpu && ShowGpu && ShowRam && ShowNvme && ShowPower && ShowApuRpm && (!HasDualFans || ShowSysRpm);
            bool isTempsPreset = ShowCpu && ShowGpu && ShowRam && ShowNvme && !ShowPower && !ShowApuRpm && !ShowSysRpm;
            bool isCoolPreset = !ShowCpu && !ShowGpu && !ShowRam && !ShowNvme && ShowPower && ShowApuRpm;

            string popOutTxt = _isPoppedOut ? "↙ Dock" : "⧉ Pop Out";
            string resetTxt = "Reset";
            string autoZoomTxt = AutoScale ? "Auto-Zoom" : "0–100";
            string pauseTxt = IsPaused ? "▶ Live" : "⏸ Pause";
            string coolTxt = "Cool";
            string tempsTxt = "Temps";
            string allTxt = "All";

            int popOutW = MeasurePillWidth(g, popOutTxt, _isPoppedOut, sc);
            int resetW = MeasurePillWidth(g, resetTxt, false, sc);
            int autoZoomW = MeasurePillWidth(g, autoZoomTxt, AutoScale, sc);
            int pauseW = MeasurePillWidth(g, pauseTxt, IsPaused, sc);
            int coolW = MeasurePillWidth(g, coolTxt, isCoolPreset, sc);
            int tempsW = MeasurePillWidth(g, tempsTxt, isTempsPreset, sc);
            int allW = MeasurePillWidth(g, allTxt, isAllPreset, sc);

            int popOutX = Width - popOutW - DpiScaler.Scale(6, sc);
            int resetX = popOutX - resetW - pillGap;
            int autoZoomX = resetX - autoZoomW - pillGap;
            int pauseX = autoZoomX - pauseW - pillGap;
            int coolX = pauseX - coolW - groupGap;
            int tempsX = coolX - tempsW - pillGap;
            int allX = tempsX - allW - pillGap;
            int actionLimit = allX - groupGap;

            Color popOutColor = _isPoppedOut ? (IsStandbyOledTheme ? Color.FromArgb(0xFF, 0x55, 0x22) : Color.FromArgb(0x22, 0xC5, 0x5E)) : labelColor;
            DrawLegendPillAt(g, 20, popOutX, row1Y, popOutW, pillH, sc, popOutTxt, popOutColor, true, _isPoppedOut);
            DrawLegendPillAt(g, 10, resetX, row1Y, resetW, pillH, sc, resetTxt, labelColor, true, false);
            DrawLegendPillAt(g, 9, autoZoomX, row1Y, autoZoomW, pillH, sc, autoZoomTxt, labelColor, true, AutoScale);
            DrawLegendPillAt(g, 11, pauseX, row1Y, pauseW, pillH, sc, pauseTxt, IsPaused ? pwrColor : labelColor, true, IsPaused);
            DrawLegendPillAt(g, 14, coolX, row1Y, coolW, pillH, sc, coolTxt, apuRpmColor, true, isCoolPreset);
            DrawLegendPillAt(g, 13, tempsX, row1Y, tempsW, pillH, sc, tempsTxt, gpuColor, true, isTempsPreset);
            DrawLegendPillAt(g, 12, allX, row1Y, allW, pillH, sc, allTxt, cpuColor, true, isAllPreset);

            // 2. Metric Pills (0..8 + Extra Fans 15..18) - flow left-to-right, wrapping cleanly to row 2 before actionLimit
            int curX = DpiScaler.Scale(6, sc);
            int curY = row1Y;
            DrawFlowPill(g, 0, ref curX, ref curY, row1Y, row2Y, pillH, sc, actionLimit, string.Format("● CPU {0}{1}", TelemetrySessionStats.ToDisplayTemp(lastCpu, UseFahrenheit), tUnit), cpuColor, ShowCpu, HighlightMetric == 1);
            string gpuPillLbl = Status.IsDiscreteGpu ? "GPU" : "iGPU";
            DrawFlowPill(g, 1, ref curX, ref curY, row1Y, row2Y, pillH, sc, actionLimit, string.Format("● {0} {1}{2}", gpuPillLbl, TelemetrySessionStats.ToDisplayTemp(lastGpu, UseFahrenheit), tUnit), gpuColor, ShowGpu, HighlightMetric == 2);
            DrawFlowPill(g, 2, ref curX, ref curY, row1Y, row2Y, pillH, sc, actionLimit, ramPillText, ramColor, ShowRam, HighlightMetric == 7);
            if (ShowFabricClock && lastFclk > 0)
            {
                DrawFlowPill(g, 3, ref curX, ref curY, row1Y, row2Y, pillH, sc, actionLimit, string.Format("● FCLK {0}M", lastFclk), fclkColor, ShowFabricClock, HighlightMetric == 8);
            }
            DrawFlowPill(g, 4, ref curX, ref curY, row1Y, row2Y, pillH, sc, actionLimit, string.Format("● NVMe {0}{1}", TelemetrySessionStats.ToDisplayTemp(lastNvme, UseFahrenheit), tUnit), nvmeColor, ShowNvme, HighlightMetric == 6);
            DrawFlowPill(g, 5, ref curX, ref curY, row1Y, row2Y, pillH, sc, actionLimit, string.Format("● Pwr {0}W", lastPwr), pwrColor, ShowPower, HighlightMetric == 3);
            if (lastAmb > 0)
            {
                DrawFlowPill(g, 6, ref curX, ref curY, row1Y, row2Y, pillH, sc, actionLimit, string.Format("● Chas {0}{1}", TelemetrySessionStats.ToDisplayTemp(lastAmb, UseFahrenheit), tUnit), ambColor, ShowAmbient, HighlightMetric == 9);
            }
            string priPill = UseCpuFanLabel ? string.Format("● CPU Fan {0}", lastF1) : string.Format("● APU {0}", lastF1);
            DrawFlowPill(g, 7, ref curX, ref curY, row1Y, row2Y, pillH, sc, actionLimit, priPill, apuRpmColor, ShowApuRpm, HighlightMetric == 4);
            if (HasDualFans)
            {
                string secTag = !string.IsNullOrEmpty(SecondaryFanShortLabel) ? SecondaryFanShortLabel : "Sys";
                DrawFlowPill(g, 8, ref curX, ref curY, row1Y, row2Y, pillH, sc, actionLimit, string.Format("● {0} {1}", secTag, lastF2), sysRpmColor, ShowSysRpm, HighlightMetric == 5);
            }

            ThemePalette livePal = ThemePalette.ResolveFromFlags(IsDarkMode, IsRadeonTheme, IsAfterburnerTheme, IsXmasTheme, IsStandbyOledTheme);
            int extraFanCount = (Status.ExtraFans != null && Status.ExtraFans.Length > 0)
                ? Math.Min(4, Status.ExtraFans.Length)
                : (data != null ? Math.Min(4, data.ActiveExtraFanCount) : 0);
            Color[] extraFanColors = new Color[4];
            for (int ex = 0; ex < extraFanCount; ex++)
            {
                int fid = 3 + ex;
                extraFanColors[ex] = TelemetryTileControl.ResolveSeriesColor(10 + ex, livePal);
                string rawExName = (Status.ExtraFans != null && ex < Status.ExtraFans.Length && !string.IsNullOrEmpty(Status.ExtraFans[ex].Label))
                    ? Status.ExtraFans[ex].Label
                    : (data != null ? data.GetExtraFanLabel(fid) : ("F" + fid));
                string exName = FormatShortFanPillLabel(rawExName, fid);
                bool hasTach = (Status.ExtraFans != null && ex < Status.ExtraFans.Length)
                    ? Status.ExtraFans[ex].HasTachometer
                    : (data == null || data.GetExtraFanHasTach(fid));
                string pillVal;
                if (!hasTach)
                {
                    List<int> dHist = data != null ? data.GetExtraFanDutyHistory(fid) : null;
                    int lastDuty = (dHist != null && dHist.Count > 0) ? dHist[dHist.Count - 1]
                        : ((Status.ExtraFans != null && ex < Status.ExtraFans.Length) ? Status.ExtraFans[ex].DutyPct : 0);
                    pillVal = string.Format("● {0} {1}%", exName, lastDuty);
                }
                else
                {
                    List<int> rHist = data != null ? data.GetExtraFanRpmHistory(fid) : null;
                    int lastRpm = (rHist != null && rHist.Count > 0) ? rHist[rHist.Count - 1]
                        : ((Status.ExtraFans != null && ex < Status.ExtraFans.Length) ? Status.ExtraFans[ex].Rpm : 0);
                    pillVal = string.Format("● {0} {1}", exName, lastRpm);
                }
                DrawFlowPill(g, 15 + ex, ref curX, ref curY, row1Y, row2Y, pillH, sc, actionLimit, pillVal, extraFanColors[ex], ShowExtraFanRpm[ex], HighlightMetric == (10 + ex));
            }
            bool hasGpuFanSeries = Status.IsDiscreteGpu && (Status.GpuFanSupported || (data != null && data.GpuFanRpmHistory.Count > 0));
            Color gpuFanColor = IsXmasTheme ? Color.FromArgb(0x09, 0x09, 0x0B) : (IsDarkMode ? Color.FromArgb(0xFB, 0x71, 0x85) : Color.FromArgb(0xE1, 0x1D, 0x48));
            if (hasGpuFanSeries)
            {
                int lastGpuFan = (data != null && data.GpuFanRpmHistory.Count > 0)
                    ? data.GpuFanRpmHistory[data.GpuFanRpmHistory.Count - 1]
                    : Math.Max(0, Status.GpuFanRpm);
                DrawFlowPill(g, 19, ref curX, ref curY, row1Y, row2Y, pillH, sc, actionLimit, string.Format("● GPU Fan {0}", lastGpuFan), gpuFanColor, ShowGpuFanRpm, HighlightMetric == 14);
            }

            int neededRows = (curY > row1Y) ? 2 : 1;
            _legendRows = neededRows;
            _lastLegendBottom = curY + pillH + DpiScaler.Scale(6, sc);
            Rectangle plot = GetPlotRect();

            // Compute Left Axis (Temp °C / Power W) & Right Axis (Fan RPM) scales
            float leftMin = 0f, leftMax = 100f;
            float rpmMin = 0f, rpmMax = 3000f;
            float fclkScaleMin = 0f, fclkScaleMax = 3000f;
            float pwrScaleMin = 0f, pwrScaleMax = 100f;

            if (AutoScale && count > 0)
            {
                int lo = int.MaxValue, hi = int.MinValue;
                int hl = HighlightMetric == 0 ? 1 : HighlightMetric;

                if (hl == 1 && ShowCpu && Stats.CpuHistory.Count > 0)
                {
                    // Spotlight CPU Temp (Auto-Zoom directly to CPU range, e.g. 45..65°C)
                    for (int i = 0; i < count && i < Stats.CpuHistory.Count; i++)
                    {
                        int v = Stats.CpuHistory[i];
                        if (v > 0)
                        {
                            if (v < lo) lo = v;
                            if (v > hi) hi = v;
                        }
                    }
                }
                else if (hl == 2 && ShowGpu && Stats.GpuHistory.Count > 0)
                {
                    // Spotlight iGPU Temp
                    for (int i = 0; i < count && i < Stats.GpuHistory.Count; i++)
                    {
                        int v = Stats.GpuHistory[i];
                        if (v > 0)
                        {
                            if (v < lo) lo = v;
                            if (v > hi) hi = v;
                        }
                    }
                }
                else if (hl == 3 && ShowPower && Stats.PowerHistory.Count > 0)
                {
                    // Spotlight APU Power W
                    for (int i = 0; i < count && i < Stats.PowerHistory.Count; i++)
                    {
                        int v = Stats.PowerHistory[i];
                        if (v > 0)
                        {
                            if (v < lo) lo = v;
                            if (v > hi) hi = v;
                        }
                    }
                }
                else if (hl == 6 && ShowNvme && Stats.NvmeHistory.Count > 0)
                {
                    // Spotlight NVMe Temp
                    for (int i = 0; i < count && i < Stats.NvmeHistory.Count; i++)
                    {
                        int v = Stats.NvmeHistory[i];
                        if (v > 0)
                        {
                            if (v < lo) lo = v;
                            if (v > hi) hi = v;
                        }
                    }
                }
                else if (hl == 7 && ShowRam)
                {
                    // Spotlight RAM
                    if (Stats.RamTempHistory.Count > 0 && Stats.RamTempHistory[count - 1] > 0)
                    {
                        for (int i = 0; i < count && i < Stats.RamTempHistory.Count; i++)
                        {
                            int v = Stats.RamTempHistory[i];
                            if (v > 0)
                            {
                                if (v < lo) lo = v;
                                if (v > hi) hi = v;
                            }
                        }
                    }
                    else if (Stats.RamPowerHistory.Count > 0)
                    {
                        for (int i = 0; i < count && i < Stats.RamPowerHistory.Count; i++)
                        {
                            int v = (int)Math.Round(Stats.RamPowerHistory[i] / 10.0);
                            if (v > 0)
                            {
                                if (v < lo) lo = v;
                                if (v > hi) hi = v;
                            }
                        }
                    }
                }
                else if (hl == 9 && ShowAmbient && Stats.AmbientHistory.Count > 0)
                {
                    // Spotlight Chassis Ambient
                    for (int i = 0; i < count && i < Stats.AmbientHistory.Count; i++)
                    {
                        int v = Stats.AmbientHistory[i];
                        if (v > 0)
                        {
                            if (v < lo) lo = v;
                            if (v > hi) hi = v;
                        }
                    }
                }
                else
                {
                    // Overview: Base scale on thermal sensors (exclude power W so baseline isn't pinned to 0)
                    for (int i = 0; i < count; i++)
                    {
                        if (ShowCpu && i < Stats.CpuHistory.Count && Stats.CpuHistory[i] > 0)
                        {
                            int v = Stats.CpuHistory[i];
                            if (v < lo) lo = v;
                            if (v > hi) hi = v;
                        }
                        if (ShowGpu && i < Stats.GpuHistory.Count && Stats.GpuHistory[i] > 0)
                        {
                            int v = Stats.GpuHistory[i];
                            if (v < lo) lo = v;
                            if (v > hi) hi = v;
                        }
                        if (ShowRam && i < Stats.RamTempHistory.Count && Stats.RamTempHistory[i] > 0)
                        {
                            int v = Stats.RamTempHistory[i];
                            if (v < lo) lo = v;
                            if (v > hi) hi = v;
                        }
                        if (ShowNvme && i < Stats.NvmeHistory.Count && Stats.NvmeHistory[i] > 0)
                        {
                            int v = Stats.NvmeHistory[i];
                            if (v < lo) lo = v;
                            if (v > hi) hi = v;
                        }
                        if (ShowAmbient && i < Stats.AmbientHistory.Count && Stats.AmbientHistory[i] > 0)
                        {
                            int v = Stats.AmbientHistory[i];
                            if (v < lo) lo = v;
                            if (v > hi) hi = v;
                        }
                    }
                }

                if (lo <= hi)
                {
                    leftMin = Math.Max(0f, lo - 4f);
                    leftMax = hi + 4f;
                    if (leftMax - leftMin < 12f)
                    {
                        float mid = (leftMin + leftMax) * 0.5f;
                        leftMin = Math.Max(0f, mid - 6f);
                        leftMax = leftMin + 12f;
                    }
                }

                // Right Axis: Fans or FCLK
                int rLo = int.MaxValue, rHi = int.MinValue;
                if (hl == 8 && ShowFabricClock && Stats.FabricClockHistory.Count > 0)
                {
                    // Spotlight FCLK (MHz)
                    for (int i = 0; i < count && i < Stats.FabricClockHistory.Count; i++)
                    {
                        int v = Stats.FabricClockHistory[i];
                        if (v > 0)
                        {
                            if (v < rLo) rLo = v;
                            if (v > rHi) rHi = v;
                        }
                    }
                }
                else
                {
                    // Fan Tachometers (strictly RPM, never MHz)
                    for (int i = 0; i < count; i++)
                    {
                        if (ShowApuRpm && i < Stats.Fan1RpmHistory.Count && Stats.Fan1RpmHistory[i] > 0)
                        {
                            int v = Stats.Fan1RpmHistory[i];
                            if (v < rLo) rLo = v;
                            if (v > rHi) rHi = v;
                        }
                        if (HasDualFans && ShowSysRpm && i < Stats.Fan2RpmHistory.Count && Stats.Fan2RpmHistory[i] > 0)
                        {
                            int v = Stats.Fan2RpmHistory[i];
                            if (v < rLo) rLo = v;
                            if (v > rHi) rHi = v;
                        }
                        for (int ex = 0; ex < extraFanCount; ex++)
                        {
                            int fid = 3 + ex;
                            if (!ShowExtraFanRpm[ex] || !Stats.GetExtraFanHasTach(fid)) continue;
                            List<int> rHist = Stats.GetExtraFanRpmHistory(fid);
                            if (rHist != null && i < rHist.Count && rHist[i] > 0)
                            {
                                int v = rHist[i];
                                if (v < rLo) rLo = v;
                                if (v > rHi) rHi = v;
                            }
                        }
                    }
                }

                if (rLo <= rHi)
                {
                    rpmMin = Math.Max(0f, rLo - 100f);
                    rpmMax = rHi + 100f;
                    if (rpmMax - rpmMin < 400f)
                    {
                        float rMid = (rpmMin + rpmMax) * 0.5f;
                        rpmMin = Math.Max(0f, rMid - 200f);
                        rpmMax = rpmMin + 400f;
                    }
                }

                // Fabric Clock separate scale if fans are active on right axis
                if (ShowFabricClock && Stats != null && Stats.FabricClockHistory.Count > 0)
                {
                    if (hl == 8)
                    {
                        fclkScaleMin = rpmMin;
                        fclkScaleMax = rpmMax;
                    }
                    else
                    {
                        int fLo = int.MaxValue, fHi = int.MinValue;
                        for (int i = 0; i < count && i < Stats.FabricClockHistory.Count; i++)
                        {
                            int v = Stats.FabricClockHistory[i];
                            if (v > 0)
                            {
                                if (v < fLo) fLo = v;
                                if (v > fHi) fHi = v;
                            }
                        }
                        if (fLo <= fHi)
                        {
                            fclkScaleMin = Math.Max(0f, fLo - 100f);
                            fclkScaleMax = fHi + 100f;
                        }
                    }
                }
            }

            // Dedicated Power (W) vertical scale so desktop total system power (150-600W+) moves smoothly
            // across the chart instead of clamping flat to the 68-100°C temperature axis ceiling, while
            // preserving 1:1 0..100 W scaling on compact Mini PCs in 0-100 mode.
            ResolvePowerPlotRange(
                data != null ? data.PowerHistory : null,
                count,
                AutoScale,
                HighlightMetric,
                leftMin,
                leftMax,
                out pwrScaleMin,
                out pwrScaleMax);
            if (!AutoScale && HighlightMetric == 3 && pwrScaleMax > leftMax)
            {
                leftMin = pwrScaleMin;
                leftMax = pwrScaleMax;
            }

            // Draw Grid & Dual Y-Axes + Time X-Axis
            using (Brush lblBrush = new SolidBrush(labelColor))
            using (Pen gridPen = new Pen(gridColor, 1f))
            {
                for (int step = 0; step <= 4; step++)
                {
                    float frac = step / 4f;
                    float y = plot.Bottom - frac * plot.Height;
                    g.DrawLine(gridPen, plot.Left, y, plot.Right, y);

                    int leftVal = (int)Math.Round(leftMin + frac * (leftMax - leftMin));
                    int hlTag = HighlightMetric == 0 ? 1 : HighlightMetric;
                    bool isTempAxis = (hlTag == 1 || hlTag == 2 || hlTag == 6 || hlTag == 9);
                    int dispLeftVal = (UseFahrenheit && isTempAxis) ? TelemetrySessionStats.ToDisplayTemp(leftVal, true) : leftVal;
                    string lUnit = (hlTag == 3) ? "W" : (isTempAxis ? tUnit : (UseFahrenheit ? "°F/W" : "°/W"));
                    string lStr = dispLeftVal + lUnit;
                    SizeF lSz = g.MeasureString(lStr, AxisFont);
                    g.DrawString(lStr, AxisFont, lblBrush, plot.Left - lSz.Width - 2, y - lSz.Height / 2);

                    int rVal = (int)Math.Round(rpmMin + frac * (rpmMax - rpmMin));
                    string rStr = (HighlightMetric == 8) ? (rVal + "M") : rVal.ToString();
                    SizeF rSz = g.MeasureString(rStr, AxisFont);
                    g.DrawString(rStr, AxisFont, lblBrush, plot.Right + 3, y - rSz.Height / 2);
                }

                double sampleSec = (SampleIntervalMs >= 100 && SampleIntervalMs <= 10000) ? (SampleIntervalMs / 1000.0) : 1.0;
                int totalWindowSec = Math.Max(10, (int)Math.Round(Math.Max(2, count) * sampleSec));
                for (int tStep = 0; tStep <= 4; tStep++)
                {
                    float frac = tStep / 4f;
                    float x = plot.Left + frac * plot.Width;
                    g.DrawLine(gridPen, x, plot.Top, x, plot.Bottom);
                    int secAgo = (int)Math.Round((1f - frac) * totalWindowSec);
                    string tStr = secAgo == 0 ? "Now" : string.Format("-{0}s", secAgo);
                    SizeF tSz = g.MeasureString(tStr, AxisFont);
                    g.DrawString(tStr, AxisFont, lblBrush, x - tSz.Width / 2, plot.Bottom + 3);
                }
            }

            if (count > 0)
            {
                PointF[] cpuPts = ShowCpu ? BuildSeriesPoints(data.CpuHistory, count, plot, leftMin, leftMax) : null;
                PointF[] gpuPts = ShowGpu ? BuildSeriesPoints(data.GpuHistory, count, plot, leftMin, leftMax) : null;
                PointF[] ramPts = null;
                if (ShowRam && data != null)
                {
                    if (data.RamTempHistory.Count > 0 && data.RamTempHistory[Math.Min(count - 1, data.RamTempHistory.Count - 1)] > 0)
                        ramPts = BuildSeriesPoints(data.RamTempHistory, count, plot, leftMin, leftMax);
                    else if (data.RamPowerHistory.Count > 0)
                        ramPts = BuildSeriesPoints(data.RamPowerHistory, count, plot, leftMin, leftMax, 0.1f);
                }
                PointF[] fclkPts = (ShowFabricClock && data != null && data.FabricClockHistory.Count > 0) ? BuildSeriesPoints(data.FabricClockHistory, count, plot, fclkScaleMin, fclkScaleMax) : null;
                PointF[] nvmePts = (ShowNvme && data != null && data.NvmeHistory.Count > 0) ? BuildSeriesPoints(data.NvmeHistory, count, plot, leftMin, leftMax) : null;
                PointF[] pwrPts = ShowPower ? BuildSeriesPoints(data.PowerHistory, count, plot, pwrScaleMin, pwrScaleMax) : null;
                PointF[] ambPts = (ShowAmbient && data != null && data.AmbientHistory.Count > 0) ? BuildSeriesPoints(data.AmbientHistory, count, plot, leftMin, leftMax) : null;
                PointF[] f1Pts  = ShowApuRpm ? BuildSeriesPoints(data.Fan1RpmHistory, count, plot, rpmMin, rpmMax) : null;
                PointF[] f2Pts  = (HasDualFans && ShowSysRpm) ? BuildSeriesPoints(data.Fan2RpmHistory, count, plot, rpmMin, rpmMax) : null;
                PointF[] gpuFanPts = (hasGpuFanSeries && ShowGpuFanRpm && data != null && data.GpuFanRpmHistory.Count > 0)
                    ? BuildSeriesPoints(data.GpuFanRpmHistory, count, plot, rpmMin, rpmMax) : null;
                PointF[][] exPts = new PointF[4][];
                bool[] exHasTachArr = new bool[4];
                for (int ex = 0; ex < extraFanCount; ex++)
                {
                    int fid = 3 + ex;
                    bool hasTach = (Status.ExtraFans != null && ex < Status.ExtraFans.Length)
                        ? Status.ExtraFans[ex].HasTachometer
                        : (data == null || data.GetExtraFanHasTach(fid));
                    exHasTachArr[ex] = hasTach;
                    if (!ShowExtraFanRpm[ex]) continue;
                    List<int> hist = hasTach ? data.GetExtraFanRpmHistory(fid) : data.GetExtraFanDutyHistory(fid);
                    if (hist != null && hist.Count > 0)
                    {
                        exPts[ex] = hasTach
                            ? BuildSeriesPoints(hist, count, plot, rpmMin, rpmMax)
                            : BuildSeriesPoints(hist, count, plot, 0f, 100f);
                    }
                }

                int hl = HighlightMetric == 0 ? 1 : HighlightMetric;

                // Draw non-highlighted series first, then the highlighted spotlight series on top
                for (int ex = extraFanCount - 1; ex >= 0; ex--)
                {
                    if (exPts[ex] != null && hl != (10 + ex))
                        DrawSeriesLine(g, exPts[ex], plot, extraFanColors[ex], false, true);
                }
                if (gpuFanPts != null && hl != 14) DrawSeriesLine(g, gpuFanPts, plot, gpuFanColor, false, true);
                if (f2Pts != null && hl != 5) DrawSeriesLine(g, f2Pts, plot, sysRpmColor, false, true);
                if (f1Pts != null && hl != 4) DrawSeriesLine(g, f1Pts, plot, apuRpmColor, false, true);
                if (ambPts != null && hl != 9) DrawSeriesLine(g, ambPts, plot, ambColor, false, false);
                if (pwrPts != null && hl != 3) DrawSeriesLine(g, pwrPts, plot, pwrColor, false, false);
                if (nvmePts != null && hl != 6) DrawSeriesLine(g, nvmePts, plot, nvmeColor, false, false);
                if (fclkPts != null && hl != 8) DrawSeriesLine(g, fclkPts, plot, fclkColor, false, true);
                if (ramPts != null && hl != 7) DrawSeriesLine(g, ramPts, plot, ramColor, false, false);
                if (gpuPts != null && hl != 2) DrawSeriesLine(g, gpuPts, plot, gpuColor, false, false);
                if (cpuPts != null && hl != 1) DrawSeriesLine(g, cpuPts, plot, cpuColor, false, false);

                if (hl == 1 && cpuPts != null) DrawSeriesLine(g, cpuPts, plot, cpuColor, true, false);
                else if (hl == 2 && gpuPts != null) DrawSeriesLine(g, gpuPts, plot, gpuColor, true, false);
                else if (hl == 7 && ramPts != null) DrawSeriesLine(g, ramPts, plot, ramColor, true, false);
                else if (hl == 8 && fclkPts != null) DrawSeriesLine(g, fclkPts, plot, fclkColor, true, false);
                else if (hl == 6 && nvmePts != null) DrawSeriesLine(g, nvmePts, plot, nvmeColor, true, false);
                else if (hl == 3 && pwrPts != null) DrawSeriesLine(g, pwrPts, plot, pwrColor, true, false);
                else if (hl == 9 && ambPts != null) DrawSeriesLine(g, ambPts, plot, ambColor, true, false);
                else if (hl == 4 && f1Pts != null) DrawSeriesLine(g, f1Pts, plot, apuRpmColor, true, false);
                else if (hl == 5 && f2Pts != null) DrawSeriesLine(g, f2Pts, plot, sysRpmColor, true, false);
                else if (hl >= 10 && hl <= 13 && exPts[hl - 10] != null) DrawSeriesLine(g, exPts[hl - 10], plot, extraFanColors[hl - 10], true, false);
                else if (hl == 14 && gpuFanPts != null) DrawSeriesLine(g, gpuFanPts, plot, gpuFanColor, true, false);

                // Endpoint trace badges anchored to the right tip of each curve
                List<CanvasEndpointBadge> badges = new List<CanvasEndpointBadge>();
                for (int ex = 0; ex < extraFanCount; ex++)
                {
                    if (exPts[ex] == null) continue;
                    int fid = 3 + ex;
                    List<int> hist = exHasTachArr[ex] ? data.GetExtraFanRpmHistory(fid) : data.GetExtraFanDutyHistory(fid);
                    if (hist != null && hist.Count > 0)
                    {
                        int v = hist[Math.Min(count - 1, hist.Count - 1)];
                        if (v > 0)
                        {
                            string bTxt = exHasTachArr[ex] ? (v + " RPM") : (v + "% PWM");
                            badges.Add(new CanvasEndpointBadge { TargetY = exPts[ex][exPts[ex].Length - 1].Y, Text = bTxt, Color = extraFanColors[ex], Highlighted = (hl == 10 + ex) });
                        }
                    }
                }
                if (f2Pts != null && data.Fan2RpmHistory.Count > 0)
                {
                    int v = data.Fan2RpmHistory[Math.Min(count - 1, data.Fan2RpmHistory.Count - 1)];
                    if (v > 0) badges.Add(new CanvasEndpointBadge { TargetY = f2Pts[f2Pts.Length - 1].Y, Text = v + " RPM", Color = sysRpmColor, Highlighted = (hl == 5) });
                }
                if (f1Pts != null && data.Fan1RpmHistory.Count > 0)
                {
                    int v = data.Fan1RpmHistory[Math.Min(count - 1, data.Fan1RpmHistory.Count - 1)];
                    if (v > 0) badges.Add(new CanvasEndpointBadge { TargetY = f1Pts[f1Pts.Length - 1].Y, Text = v + " RPM", Color = apuRpmColor, Highlighted = (hl == 4) });
                }
                if (ambPts != null && data.AmbientHistory.Count > 0)
                {
                    int v = data.AmbientHistory[Math.Min(count - 1, data.AmbientHistory.Count - 1)];
                    if (v > 0) badges.Add(new CanvasEndpointBadge { TargetY = ambPts[ambPts.Length - 1].Y, Text = TelemetrySessionStats.ToDisplayTemp(v, UseFahrenheit) + tUnit, Color = ambColor, Highlighted = (hl == 9) });
                }
                if (pwrPts != null && data.PowerHistory.Count > 0)
                {
                    int v = data.PowerHistory[Math.Min(count - 1, data.PowerHistory.Count - 1)];
                    if (v > 0) badges.Add(new CanvasEndpointBadge { TargetY = pwrPts[pwrPts.Length - 1].Y, Text = v + "W", Color = pwrColor, Highlighted = (hl == 3) });
                }
                if (nvmePts != null && data.NvmeHistory.Count > 0)
                {
                    int v = data.NvmeHistory[Math.Min(count - 1, data.NvmeHistory.Count - 1)];
                    if (v > 0) badges.Add(new CanvasEndpointBadge { TargetY = nvmePts[nvmePts.Length - 1].Y, Text = TelemetrySessionStats.ToDisplayTemp(v, UseFahrenheit) + tUnit, Color = nvmeColor, Highlighted = (hl == 6) });
                }
                if (fclkPts != null && data.FabricClockHistory.Count > 0)
                {
                    int v = data.FabricClockHistory[Math.Min(count - 1, data.FabricClockHistory.Count - 1)];
                    if (v > 0) badges.Add(new CanvasEndpointBadge { TargetY = fclkPts[fclkPts.Length - 1].Y, Text = v + " MHz", Color = fclkColor, Highlighted = (hl == 8) });
                }
                if (ramPts != null)
                {
                    if (data.RamTempHistory.Count > 0 && data.RamTempHistory[Math.Min(count - 1, data.RamTempHistory.Count - 1)] > 0)
                    {
                        int v = data.RamTempHistory[Math.Min(count - 1, data.RamTempHistory.Count - 1)];
                        badges.Add(new CanvasEndpointBadge { TargetY = ramPts[ramPts.Length - 1].Y, Text = TelemetrySessionStats.ToDisplayTemp(v, UseFahrenheit) + tUnit, Color = ramColor, Highlighted = (hl == 7) });
                    }
                    else if (data.RamPowerHistory.Count > 0)
                    {
                        int v = data.RamPowerHistory[Math.Min(count - 1, data.RamPowerHistory.Count - 1)];
                        if (v > 0) badges.Add(new CanvasEndpointBadge { TargetY = ramPts[ramPts.Length - 1].Y, Text = string.Format("{0:0.0}W", v / 10.0), Color = ramColor, Highlighted = (hl == 7) });
                    }
                }
                if (gpuPts != null && data.GpuHistory.Count > 0 && data.GpuHistory[Math.Min(count - 1, data.GpuHistory.Count - 1)] > 0)
                {
                    int v = data.GpuHistory[Math.Min(count - 1, data.GpuHistory.Count - 1)];
                    badges.Add(new CanvasEndpointBadge { TargetY = gpuPts[gpuPts.Length - 1].Y, Text = TelemetrySessionStats.ToDisplayTemp(v, UseFahrenheit) + tUnit, Color = gpuColor, Highlighted = (hl == 2) });
                }
                if (cpuPts != null && data.CpuHistory.Count > 0)
                {
                    int v = data.CpuHistory[Math.Min(count - 1, data.CpuHistory.Count - 1)];
                    badges.Add(new CanvasEndpointBadge { TargetY = cpuPts[cpuPts.Length - 1].Y, Text = TelemetrySessionStats.ToDisplayTemp(v, UseFahrenheit) + tUnit, Color = cpuColor, Highlighted = (hl == 1) });
                }

                DrawCanvasBadges(g, plot, badges, IsDarkMode, sc);

                // Subtle frozen-timeline pill indicator when Paused
                if (IsPaused)
                {
                    string pauseBadge = "⏸ TIMELINE PAUSED (Space/P to resume)";
                    Size pSz = TextRenderer.MeasureText(g, pauseBadge, HudFont, Size.Empty, TextFormatFlags.NoPadding);
                    int pw = pSz.Width + DpiScaler.Scale(14, sc);
                    int ph = Math.Max(DpiScaler.Scale(18, sc), pSz.Height + DpiScaler.Scale(5, sc));
                    int px = plot.Left + Math.Max(4, (plot.Width - pw) / 2);
                    int py = plot.Top + DpiScaler.Scale(6, sc);
                    Rectangle pRect = new Rectangle(px, py, pw, ph);
                    using (SolidBrush pBg = new SolidBrush(Color.FromArgb(225, IsDarkMode ? Color.FromArgb(0x2A, 0x1E, 0x0C) : Color.FromArgb(0xFF, 0xFB, 0xEB))))
                    {
                        Win11VisualStyle.FillRoundedRect(g, pBg, pRect, 4);
                    }
                    Win11VisualStyle.DrawRoundedCardBorder(g, pRect, pwrColor, 4, 1.2f);
                    TextRenderer.DrawText(g, pauseBadge, HudFont, pRect, pwrColor,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }

                // Hover Time-Scrub Crosshair & Readout Card
                if (_hoverSampleIdx >= 0 && _hoverSampleIdx < count)
                {
                    float cx = count == 1 ? plot.Left + plot.Width / 2f : plot.Left + (plot.Width * _hoverSampleIdx) / (float)(count - 1);
                    using (Pen crossPen = new Pen(Color.FromArgb(160, labelColor), 1.2f))
                    {
                        crossPen.DashStyle = DashStyle.Dot;
                        g.DrawLine(crossPen, cx, plot.Top, cx, plot.Bottom);
                    }

                    double hoverSampleSec = (SampleIntervalMs >= 100 && SampleIntervalMs <= 10000) ? (SampleIntervalMs / 1000.0) : 1.0;
                    int secAgo = (int)Math.Round((count - 1 - _hoverSampleIdx) * hoverSampleSec);
                    int hCpu = _hoverSampleIdx < data.CpuHistory.Count ? data.CpuHistory[_hoverSampleIdx] : 0;
                    int hGpu = _hoverSampleIdx < data.GpuHistory.Count ? data.GpuHistory[_hoverSampleIdx] : 0;
                    int hRamTemp = (data != null && _hoverSampleIdx < data.RamTempHistory.Count) ? data.RamTempHistory[_hoverSampleIdx] : 0;
                    int hRamLoad = (data != null && _hoverSampleIdx < data.RamLoadHistory.Count) ? data.RamLoadHistory[_hoverSampleIdx] : 0;
                    int hFclk = (data != null && _hoverSampleIdx < data.FabricClockHistory.Count) ? data.FabricClockHistory[_hoverSampleIdx] : 0;
                    int hNvme = (data != null && _hoverSampleIdx < data.NvmeHistory.Count) ? data.NvmeHistory[_hoverSampleIdx] : 0;
                    int hPwr = _hoverSampleIdx < data.PowerHistory.Count ? data.PowerHistory[_hoverSampleIdx] : 0;
                    int hAmb = (data != null && _hoverSampleIdx < data.AmbientHistory.Count) ? data.AmbientHistory[_hoverSampleIdx] : 0;
                    int hF1  = _hoverSampleIdx < data.Fan1RpmHistory.Count ? data.Fan1RpmHistory[_hoverSampleIdx] : 0;
                    int hF2  = _hoverSampleIdx < data.Fan2RpmHistory.Count ? data.Fan2RpmHistory[_hoverSampleIdx] : 0;

                    string hTempPart = (Status.DdrStickCount == 2 && Status.DdrTemp1 > 0 && Status.DdrTemp2 > 0 && Status.DdrTemp1 != Status.DdrTemp2)
                        ? string.Format("{0}/{1}{2}", TelemetrySessionStats.ToDisplayTemp(Status.DdrTemp1, UseFahrenheit), TelemetrySessionStats.ToDisplayTemp(Status.DdrTemp2, UseFahrenheit), tUnit)
                        : (hRamTemp > 0 ? string.Format("{0}{1}", TelemetrySessionStats.ToDisplayTemp(hRamTemp, UseFahrenheit), tUnit) : "");

                    string hPwrPart = Status.RamPowerWatts > 0 ? string.Format(" ~{0:0.0}W", Status.RamPowerWatts) : "";
                    string hNvmePwrPart = Status.NvmePowerWatts > 0 ? string.Format(" (~{0:0.0}W)", Status.NvmePowerWatts) : "";
                    string hSpdPart = memClock > 0
                        ? (Status.IsSystemRamSpeedRatedOnly ? string.Format(" @ {0} MT/s (Rated)", memClock) : string.Format(" @ {0} MT/s", memClock))
                        : "";
                    string hRamStr = !string.IsNullOrEmpty(hTempPart)
                        ? string.Format("RAM {0} {1}%{2}{3}", hTempPart, hRamLoad, hSpdPart, hPwrPart)
                        : string.Format("RAM {0}%{1}{2}", hRamLoad, hSpdPart, hPwrPart);

                    string f1HudLbl = UseCpuFanLabel ? "CPU Fan" : "APU";
                    string f2HudLbl = !string.IsNullOrEmpty(SecondaryFanShortLabel) ? SecondaryFanShortLabel : "Sys";
                    string gpuHudLbl = Status.IsDiscreteGpu ? "GPU" : "iGPU";
                    string fclkPart = (ShowFabricClock && hFclk > 0) ? string.Format(" • FCLK {0}MHz", hFclk) : "";
                    string ambPart = hAmb > 0 ? string.Format(" • Chas {0}{1}", TelemetrySessionStats.ToDisplayTemp(hAmb, UseFahrenheit), tUnit) : "";
                    string sysPart = (HasDualFans && hF2 > 0) ? string.Format(" • {0} {1} RPM", f2HudLbl, hF2) : "";
                    StringBuilder exHudSb = new StringBuilder();
                    for (int ex = 0; ex < extraFanCount; ex++)
                    {
                        int fid = 3 + ex;
                        string exName = data != null ? data.GetExtraFanLabel(fid) : ("F" + fid);
                        if (exHasTachArr[ex])
                        {
                            List<int> rHist = data != null ? data.GetExtraFanRpmHistory(fid) : null;
                            int hEx = (rHist != null && _hoverSampleIdx < rHist.Count) ? rHist[_hoverSampleIdx] : 0;
                            if (hEx > 0) exHudSb.AppendFormat(" • {0} {1} RPM", exName, hEx);
                        }
                        else
                        {
                            List<int> dHist = data != null ? data.GetExtraFanDutyHistory(fid) : null;
                            int hExD = (dHist != null && _hoverSampleIdx < dHist.Count) ? dHist[_hoverSampleIdx] : 0;
                            if (hExD > 0) exHudSb.AppendFormat(" • {0} {1}%", exName, hExD);
                        }
                    }

                    string hud = string.Format("{0}  |  CPU {1}{11} • {13} {2}{11} • {3}{4} • NVMe {5}{11}{6} • Pwr {7}W{8} • {14} {9} RPM{10}{12}",
                        secAgo == 0 ? (IsPaused ? "Frozen" : "Now") : "-" + secAgo + "s",
                        TelemetrySessionStats.ToDisplayTemp(hCpu, UseFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp(hGpu, UseFahrenheit),
                        hRamStr, fclkPart,
                        TelemetrySessionStats.ToDisplayTemp(hNvme, UseFahrenheit),
                        hNvmePwrPart, hPwr, ambPart, hF1, sysPart, tUnit, exHudSb.ToString(), gpuHudLbl, f1HudLbl);

                    Size hudSz = TextRenderer.MeasureText(g, hud, HudFont, new Size(520, 24), TextFormatFlags.NoPadding);
                    int boxW = hudSz.Width + 12;
                    int boxH = hudSz.Height + 6;
                    int boxX = Math.Max(plot.Left + 4, Math.Min(plot.Right - boxW - 4, (int)cx - boxW / 2));
                    int boxY = plot.Top + 4;

                    Color hudBg = IsDarkMode ? Color.FromArgb(232, 0x0F, 0x11, 0x1A) : Color.FromArgb(242, 255, 255, 255);
                    Color hudFg = IsDarkMode ? Color.White : Color.Black;
                    Rectangle hudRect = new Rectangle(boxX, boxY, boxW, boxH);
                    using (SolidBrush hBr = new SolidBrush(hudBg))
                    {
                        Win11VisualStyle.FillRoundedRect(g, hBr, hudRect, 4);
                    }
                    Win11VisualStyle.DrawRoundedCardBorder(g, hudRect, gridColor, 4, 1f);
                    TextRenderer.DrawText(g, hud, HudFont, new Point(boxX + 6, boxY + 3), hudFg, TextFormatFlags.NoPadding);
                }
            }

            using (Pen borderPen = new Pen(gridColor, 1f))
            {
                g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
            }
            if (Focused)
            {
                ControlPaint.DrawFocusRectangle(g, new Rectangle(2, 2, Math.Max(1, Width - 4), Math.Max(1, Height - 4)));
            }
        }

        internal static string FormatShortFanPillLabel(string label, int fanId)
        {
            if (string.IsNullOrEmpty(label)) return "F" + fanId;
            string s = label.Trim();
            if (s.Equals("REAR / BAY FAN", StringComparison.OrdinalIgnoreCase)) return "Rear/Bay";
            if (s.Equals("HDD BAY", StringComparison.OrdinalIgnoreCase) || s.Equals("HDD BAY FAN", StringComparison.OrdinalIgnoreCase)) return "HDD Bay";
            if (s.Equals("SSD FAN", StringComparison.OrdinalIgnoreCase)) return "SSD";
            if (s.Equals("PCIe FAN", StringComparison.OrdinalIgnoreCase) || s.Equals("PCIE FAN", StringComparison.OrdinalIgnoreCase)) return "PCIe";
            if (s.StartsWith("AUX FAN ", StringComparison.OrdinalIgnoreCase))
            {
                string suffix = s.Substring(8).Trim();
                if (!string.IsNullOrEmpty(suffix)) return "Aux " + suffix;
            }
            if (s.StartsWith("SYS FAN ", StringComparison.OrdinalIgnoreCase))
            {
                string suffix = s.Substring(8).Trim();
                if (!string.IsNullOrEmpty(suffix)) return ShortenChannelTag("Sys", suffix);
            }
            if (s.StartsWith("SYS_FAN", StringComparison.OrdinalIgnoreCase) && s.Length > 7)
            {
                string suffix = s.Substring(7).Trim('_', ' ');
                if (!string.IsNullOrEmpty(suffix)) return ShortenChannelTag("Sys", suffix);
            }
            if (s.StartsWith("CHA FAN ", StringComparison.OrdinalIgnoreCase))
            {
                string suffix = s.Substring(8).Trim();
                if (!string.IsNullOrEmpty(suffix)) return ShortenChannelTag("Cha", suffix);
            }
            if (s.StartsWith("CHA_FAN", StringComparison.OrdinalIgnoreCase) && s.Length > 7)
            {
                string suffix = s.Substring(7).Trim('_', ' ');
                if (!string.IsNullOrEmpty(suffix)) return ShortenChannelTag("Cha", suffix);
            }
            if (s.EndsWith(" FAN", StringComparison.OrdinalIgnoreCase) && s.Length > 4)
            {
                s = s.Substring(0, s.Length - 4).TrimEnd();
            }
            if (s.Length > 8)
            {
                s = s.Substring(0, 8).TrimEnd(' ', '/', '-', '•');
            }
            return string.IsNullOrEmpty(s) ? ("F" + fanId) : s;
        }

        private static string ShortenChannelTag(string prefix, string suffix)
        {
            string combined = prefix + " " + suffix;
            if (combined.Length <= 8) return combined;
            int idx = suffix.IndexOf('_');
            if (idx > 0)
            {
                string head = prefix + " " + suffix.Substring(0, idx);
                if (head.Length <= 8) return head;
            }
            return combined.Substring(0, 8).TrimEnd(' ', '_', '/', '-', '•');
        }
    }

}
