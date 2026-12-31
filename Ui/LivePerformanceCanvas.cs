using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace MiniFanControl
{
    public class LivePerformanceCanvas : Control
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
        public bool SplitView { get; set; }
        public bool DfZoomedFrametime { get; set; }
        public bool DfCornerInset { get; set; }
        public int SampleIntervalMs { get; set; }
        private Rectangle _lastCornerInsetRect = Rectangle.Empty;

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
        public event EventHandler PopOutToggleRequested;

        private int _hoverMouseX = -1;
        private int _hoverMouseY = -1;
        private int _hoverSampleIdx = -1;
        private int _hoverPillIdx = -1;
        private readonly ToolTip _pillToolTip;
        private string _lastPillTipText = "";

        private readonly Rectangle[] _pillRects = new Rectangle[4]; // 0: View Toggle, 1: Reset Peaks, 2: Save PNG, 3: Pop Out / Dock

        private int _currentFtCeiling = 50;
        private int _ftCeilingHoldCounter = 0;
        private int _currentFpsCeiling = 80;
        private int _fpsCeilingHoldCounter = 0;

        private static readonly Font FontTitle = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        private static readonly Font FontHeader = new Font("Segoe UI", 7.75f, FontStyle.Bold);
        private static readonly Font FontAxis = new Font("Segoe UI", 7.0f, FontStyle.Regular);
        private static readonly Font FontPill = new Font("Segoe UI", 7.0f, FontStyle.Bold);
        private static readonly Font FontBadge = new Font("Segoe UI", 7.5f, FontStyle.Bold);
        private static readonly Font FontHud = new Font("Segoe UI", 7.25f, FontStyle.Bold);
        private static readonly Font FontStandby = new Font("Segoe UI", 9.0f, FontStyle.Regular);

        public LivePerformanceCanvas()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleName = "Live Performance Frametime and Framerate Graph";
            AccessibleDescription = "Real-time FPS and frametime chart. Press V to toggle split view or R to reset session peaks.";
            AccessibleRole = AccessibleRole.Chart;
            IsDarkMode = true;
            SplitView = true; // Default to Digital Foundry split twin graph view
            DfZoomedFrametime = false;
            DfCornerInset = false;
            SampleIntervalMs = 1000;
            Cursor = Cursors.Cross;
            _pillToolTip = new ToolTip { InitialDelay = 350, AutoPopDelay = 8000, ShowAlways = true };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _pillToolTip != null)
            {
                try { _pillToolTip.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        private string FormatTimeAgo(int samplesAgo)
        {
            return DfGraphMath.FormatSampleTimeAgo(samplesAgo, SampleIntervalMs);
        }

        private void CycleViewMode()
        {
            if (SplitView && !DfZoomedFrametime && !DfCornerInset)
            {
                DfZoomedFrametime = true; // Split (DF) -> DF Zoom
            }
            else if (SplitView && DfZoomedFrametime && !DfCornerInset)
            {
                DfZoomedFrametime = true;
                DfCornerInset = true; // DF Zoom -> DF Corner Inset
            }
            else if (SplitView && DfCornerInset)
            {
                SplitView = false;
                DfZoomedFrametime = false;
                DfCornerInset = false; // DF Corner -> Combined
            }
            else
            {
                SplitView = true;
                DfZoomedFrametime = false;
                DfCornerInset = false; // Combined -> Split (DF)
            }
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.V)
            {
                CycleViewMode();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.R && ResetPeaksRequested != null)
            {
                ResetPeaksRequested(this, EventArgs.Empty);
                e.Handled = true;
            }
        }

        public void UpdateStatus(FanStatus st)
        {
            Status = st;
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

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverSampleIdx != -1 || _hoverMouseX != -1 || _hoverPillIdx != -1)
            {
                _hoverSampleIdx = -1;
                _hoverMouseX = -1;
                _hoverMouseY = -1;
                _hoverPillIdx = -1;
                Invalidate();
            }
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
                string wantTip = (foundPill == 3)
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

            _hoverMouseX = e.X;
            _hoverMouseY = e.Y;

            int total = (Stats != null && Stats.FpsHistory != null) ? Stats.FpsHistory.Count : 0;
            if (total > 0 && e.X >= 42 && e.X <= Width - 46)
            {
                int take = Math.Min(total, 120);
                int start = total - take;
                float normX = (float)(e.X - 42) / Math.Max(1, Width - 88);
                normX = Math.Max(0f, Math.Min(1f, normX));
                int idx = start + (int)Math.Round(normX * (take - 1));
                idx = Math.Max(0, Math.Min(total - 1, idx));
                if (idx != _hoverSampleIdx)
                {
                    _hoverSampleIdx = idx;
                    Invalidate();
                }
            }
            else if (_hoverSampleIdx != -1)
            {
                _hoverSampleIdx = -1;
                Invalidate();
            }
            else
            {
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            if (e.Button == MouseButtons.Right)
            {
                ContextMenuStrip cm = new ContextMenuStrip();
                cm.Items.Add("Split (DF — Full 120-Sample Timeline)", null, (s, args) =>
                {
                    SplitView = true;
                    DfZoomedFrametime = false;
                    DfCornerInset = false;
                    Invalidate();
                });
                cm.Items.Add("DF Zoom (Zoomed 30-Sample Frame-Time + Full FPS)", null, (s, args) =>
                {
                    SplitView = true;
                    DfZoomedFrametime = true;
                    DfCornerInset = false;
                    Invalidate();
                });
                cm.Items.Add("DF Corner (Compact Frame-Time Inset in Top-Left of FPS)", null, (s, args) =>
                {
                    SplitView = true;
                    DfZoomedFrametime = true;
                    DfCornerInset = true;
                    Invalidate();
                });
                cm.Items.Add("Combined Unified Timeline", null, (s, args) =>
                {
                    SplitView = false;
                    DfZoomedFrametime = false;
                    DfCornerInset = false;
                    Invalidate();
                });
                cm.Items.Add(new ToolStripSeparator());
                cm.Items.Add("Save Performance Benchmark Snapshot as PNG...", null, (s, args) =>
                {
                    using (SaveFileDialog sfd = new SaveFileDialog())
                    {
                        sfd.Filter = "PNG Image (*.png)|*.png";
                        sfd.FileName = string.Format("performance-benchmark-{0:yyyyMMdd-HHmmss}.png", DateTime.Now);
                        if (sfd.ShowDialog() == DialogResult.OK)
                        {
                            SaveGraphAsPng(sfd.FileName);
                        }
                    }
                });
                cm.Items.Add(new ToolStripSeparator());
                cm.Items.Add("Reset Session Peaks && Averages", null, (s, args) =>
                {
                    if (ResetPeaksRequested != null) ResetPeaksRequested(this, EventArgs.Empty);
                });
                cm.Items.Add(new ToolStripSeparator());
                cm.Items.Add(_isPoppedOut ? "↙ Dock Live Performance Back Into Main Window" : "⧉ Pop Out Live Performance Window", null, (s, args) =>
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

            for (int i = 0; i < _pillRects.Length; i++)
            {
                if (_pillRects[i].Width > 0 && _pillRects[i].Contains(e.Location))
                {
                    if (i == 0) // View Toggle (Split DF -> DF Zoom -> Combined)
                    {
                        CycleViewMode();
                    }
                    else if (i == 1) // Reset Peaks
                    {
                        if (ResetPeaksRequested != null) ResetPeaksRequested(this, EventArgs.Empty);
                        Invalidate();
                    }
                    else if (i == 2) // Save PNG
                    {
                        using (SaveFileDialog sfd = new SaveFileDialog())
                        {
                            sfd.Filter = "PNG Image (*.png)|*.png";
                            sfd.FileName = string.Format("performance-benchmark-{0:yyyyMMdd-HHmmss}.png", DateTime.Now);
                            if (sfd.ShowDialog() == DialogResult.OK)
                            {
                                SaveGraphAsPng(sfd.FileName);
                            }
                        }
                    }
                    else if (i == 3) // Pop Out / Dock
                    {
                        EventHandler h = PopOutToggleRequested;
                        if (h != null) h(this, EventArgs.Empty);
                    }
                    return;
                }
            }
        }

        private int GetTopRibbonHeight(Graphics g, float sc)
        {
            int pillTextH = TextRenderer.MeasureText(g, "Pop", FontPill, Size.Empty, TextFormatFlags.NoPadding).Height;
            int titleTextH = TextRenderer.MeasureText(g, "FPS", FontTitle, Size.Empty, TextFormatFlags.NoPadding).Height;
            int contentH = Math.Max(pillTextH + DpiScaler.Scale(8, sc), titleTextH + DpiScaler.Scale(6, sc));
            return Math.Max(DpiScaler.Scale(36, sc), contentH + DpiScaler.Scale(12, sc));
        }

        private int GetBottomFooterHeight(Graphics g, float sc)
        {
            int axisH = TextRenderer.MeasureText(g, "Now", FontAxis, Size.Empty, TextFormatFlags.NoPadding).Height;
            return Math.Max(DpiScaler.Scale(20, sc), axisH + DpiScaler.Scale(6, sc));
        }

        private int GetSectionHeaderHeight(Graphics g, float sc)
        {
            int hdrH = TextRenderer.MeasureText(g, "FPS", FontHeader, Size.Empty, TextFormatFlags.NoPadding).Height;
            return Math.Max(DpiScaler.Scale(20, sc), DpiScaler.Scale(4, sc) + hdrH + DpiScaler.Scale(4, sc));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color bg = IsStandbyOledTheme ? Color.FromArgb(0x0B, 0x0B, 0x0D)
                : (IsXmasTheme ? Color.White
                : (IsRadeonTheme ? Color.FromArgb(0x10, 0x08, 0x0A)
                : (IsAfterburnerTheme ? Color.FromArgb(0x11, 0x14, 0x18)
                : (IsDarkMode ? Color.FromArgb(0x11, 0x11, 0x1B) : Color.FromArgb(0xF8, 0xFA, 0xFC)))));

            Color borderCol = IsStandbyOledTheme ? Color.FromArgb(0x26, 0x26, 0x2B)
                : (IsXmasTheme ? Color.FromArgb(0x27, 0x27, 0x2A)
                : (IsRadeonTheme ? Color.FromArgb(0x60, 0xED, 0x1C, 0x24)
                : (IsAfterburnerTheme ? Color.FromArgb(0x60, 0x00, 0xE5, 0xFF)
                : (IsDarkMode ? Color.FromArgb(0x31, 0x32, 0x44) : Color.FromArgb(0xCB, 0xD5, 0xE1)))));

            using (SolidBrush bgBr = new SolidBrush(bg))
            {
                g.FillRectangle(bgBr, ClientRectangle);
            }
            using (Pen bPen = new Pen(borderCol, 1f))
            {
                g.DrawRectangle(bPen, 0, 0, Width - 1, Height - 1);
            }

            // 1. Draw Top Status Ribbon & HUD Badges (y = 4 to y = 32)
            try
            {
                RenderCore(g);
            }
            catch { }
        }

        internal void RenderForTest(Graphics g)
        {
            RenderCore(g);
        }

        private void RenderCore(Graphics g)
        {
            float sc = DpiScaler.GetControlScale(this);
            int ribbonH = GetTopRibbonHeight(g, sc);
            int footerH = GetBottomFooterHeight(g, sc);
            int sectionHdrH = GetSectionHeaderHeight(g, sc);

            DrawTopRibbon(g, sc, ribbonH);

            // 2. Draw Graphs
            int bodyH = Math.Max(40, Height - ribbonH - footerH);
            if (SplitView && DfCornerInset)
            {
                // Authentic Digital Foundry Corner-Inset Layout:
                // Full panoramic FRAME-RATE (FPS) graph with compact un-stretched FRAME-TIME (MS) box in top-left corner
                Rectangle fullFpsRect = new Rectangle(4, ribbonH, Width - 8, bodyH);
                int insetW = Math.Max(DpiScaler.Scale(220, sc), Math.Min(DpiScaler.Scale(340, sc), (int)(fullFpsRect.Width * 0.30)));
                int insetH = Math.Max(DpiScaler.Scale(110, sc), Math.Min(DpiScaler.Scale(168, sc), (int)(fullFpsRect.Height * 0.34)));
                Rectangle insetRect = new Rectangle(fullFpsRect.X + DpiScaler.Scale(12, sc), fullFpsRect.Y + sectionHdrH + DpiScaler.Scale(4, sc), insetW, insetH);
                _lastCornerInsetRect = insetRect;

                DrawDfFramerateSection(g, fullFpsRect);
                DrawDfFrametimeSection(g, insetRect, true);
            }
            else if (SplitView)
            {
                _lastCornerInsetRect = Rectangle.Empty;
                // Top Half: FRAME-TIME (MS)
                int ftTop = ribbonH;
                int ftH = bodyH / 2;
                Rectangle ftRect = new Rectangle(4, ftTop, Width - 8, ftH);
                DrawDfFrametimeSection(g, ftRect, false);

                // Bottom Half: FRAME-RATE (FPS)
                int fpsTop = ftTop + ftH + 4;
                int fpsH = Math.Max(20, Height - footerH - fpsTop);
                Rectangle fpsRect = new Rectangle(4, fpsTop, Width - 8, fpsH);
                DrawDfFramerateSection(g, fpsRect);
            }
            else
            {
                // Single Unified Combined Graph
                Rectangle combRect = new Rectangle(4, ribbonH, Width - 8, bodyH);
                DrawCombinedPerformanceSection(g, combRect);
            }

            // 3. Draw Bottom Timeline Reference
            DrawBottomTimeline(g, sc, footerH);
        }

        private static float SampleSmoothedFps(List<int> history, int start, int take, int i, int curFps)
        {
            return DfGraphMath.SampleSmoothedFpsGaussian5Pt(history, start, take, i, curFps);
        }

        private int ComputeRollingAvgFps(int curFps)
        {
            if (Status.RtssAvgFps > 0) return Status.RtssAvgFps;
            if (Stats != null && Stats.FpsHistory != null && Stats.FpsHistory.Count > 0)
            {
                int total = Stats.FpsHistory.Count;
                int start = Math.Max(0, total - 120);
                long sum = 0;
                int cnt = 0;
                for (int i = start; i < total; i++)
                {
                    int v = Stats.FpsHistory[i];
                    if (v > 0) { sum += v; cnt++; }
                }
                if (cnt > 0) return (int)Math.Round((double)sum / cnt);
            }
            return (Stats != null && Stats.AvgFps > 0) ? (int)Math.Round(Stats.AvgFps) : curFps;
        }

        private void DrawTopRibbon(Graphics g, float sc, int ribbonH)
        {
            int curFps = Status.RtssFps > 0 ? Status.RtssFps : ((Stats != null && Stats.FpsHistory.Count > 0) ? Stats.FpsHistory[Stats.FpsHistory.Count - 1] : 0);
            double curFt = Status.RtssFrametimeMs > 0 ? Status.RtssFrametimeMs : (curFps > 0 ? (1000.0 / curFps) : ((Stats != null && Stats.FrametimeHistory.Count > 0) ? Stats.FrametimeHistory[Stats.FrametimeHistory.Count - 1] / 10.0 : 0.0));
            int avgFps = ComputeRollingAvgFps(curFps);
            int low01 = Status.RtssP01LowFps > 0 ? Status.RtssP01LowFps : ((Stats != null && Stats.P01LowFps > 0) ? Stats.P01LowFps : 0);
            int low1 = Status.RtssP1LowFps > 0 ? Status.RtssP1LowFps : ((Stats != null && Stats.P1LowFps > 0) ? Stats.P1LowFps : 0);

            string game = CapFrameXOverlayForm.FormatGameName(Status.RtssProcessName);
            bool isGameActive = !string.IsNullOrEmpty(game) && curFps > 0;
            string gameTag = isGameActive
                ? ("🎮 " + game)
                : (Status.RtssRunning
                    ? "⏱ RTSS Active (Desktop / Idle)"
                    : (Status.EtwLatencyActive ? "⏱ ETW Active (Hook-Free)" : "⏱ RTSS / ETW Standby"));

            Color textCol = IsStandbyOledTheme ? Color.FromArgb(0xF4, 0xF4, 0xF5)
                : (IsXmasTheme ? Color.FromArgb(0x09, 0x09, 0x0B)
                : (IsRadeonTheme ? Color.FromArgb(0xFD, 0xBA, 0x74)
                : (IsAfterburnerTheme ? Color.FromArgb(0x00, 0xE5, 0xFF)
                : (IsDarkMode ? Color.FromArgb(0xCD, 0xD6, 0xF4) : Color.FromArgb(0x0F, 0x17, 0x2A)))));

            Color dimCol = IsStandbyOledTheme ? Color.FromArgb(0x8E, 0x8E, 0x93)
                : (IsDarkMode ? Color.FromArgb(0x94, 0xA3, 0xB8) : Color.FromArgb(0x64, 0x74, 0x8B));
            Color dotCol = isGameActive ? (IsStandbyOledTheme ? Color.FromArgb(0xFF, 0x55, 0x22) : Color.FromArgb(0x22, 0xC5, 0x5E)) : (Status.RtssRunning ? Color.FromArgb(0xF5, 0x9E, 0x0B) : Color.FromArgb(0x94, 0xA3, 0xB8));

            // 1. Lay out & draw Right-aligned Action Pills FIRST so we know the exact safe boundary (rightLimit)
            ThemePalette pal = ThemePalette.ResolveFromFlags(IsDarkMode, IsRadeonTheme, IsAfterburnerTheme, IsXmasTheme, IsStandbyOledTheme);
            int pillTextH = TextRenderer.MeasureText(g, "Pop", FontPill, Size.Empty, TextFormatFlags.NoPadding).Height;
            int pillH = Math.Max(DpiScaler.Scale(22, sc), pillTextH + DpiScaler.Scale(6, sc));
            int pillY = Math.Max(2, (ribbonH - pillH) / 2);
            int rightX = Width - DpiScaler.Scale(8, sc);
            int pillPadW = DpiScaler.Scale(14, sc);
            int pillGap = DpiScaler.Scale(6, sc);

            Color popAccent = _isPoppedOut
                ? (pal.IsStandbyOled || pal.IsXmas || pal.IsRadeon || pal.IsAfterburner ? pal.Accent : Color.FromArgb(0x22, 0xC5, 0x5E))
                : (pal.IsStandbyOled ? pal.SecondaryAccent : (pal.IsXmas || pal.IsRadeon || pal.IsAfterburner ? pal.Accent : Color.FromArgb(0x38, 0xBD, 0xF8)));
            Color pngAccent = (pal.IsStandbyOled || pal.IsXmas || pal.IsRadeon || pal.IsAfterburner) ? pal.SecondaryAccent : Color.FromArgb(0x22, 0xD3, 0xEE);
            Color resetAccent = (pal.IsStandbyOled || pal.IsXmas || pal.IsRadeon || pal.IsAfterburner) ? pal.Warning : Color.FromArgb(0xF5, 0x9E, 0x0B);
            Color viewAccent = (pal.IsStandbyOled || pal.IsXmas || pal.IsRadeon || pal.IsAfterburner)
                ? pal.Accent
                : ((SplitView && (DfZoomedFrametime || DfCornerInset)) ? Color.FromArgb(0x22, 0xD3, 0xEE) : Color.FromArgb(0x38, 0xBD, 0xF8));

            string popTxt = _isPoppedOut ? "↙ Dock" : "⧉ Pop Out";
            Size popSz = TextRenderer.MeasureText(g, popTxt, FontPill, Size.Empty, TextFormatFlags.NoPadding);
            int popW = popSz.Width + pillPadW;
            rightX -= popW;
            _pillRects[3] = new Rectangle(rightX, pillY, popW, pillH);
            DrawActionPill(g, _pillRects[3], popTxt, _isPoppedOut, popAccent, _hoverPillIdx == 3);

            rightX -= pillGap;
            string pngTxt = "💾 Snapshot";
            Size pngSz = TextRenderer.MeasureText(g, pngTxt, FontPill, Size.Empty, TextFormatFlags.NoPadding);
            int pngW = pngSz.Width + pillPadW;
            rightX -= pngW;
            _pillRects[2] = new Rectangle(rightX, pillY, pngW, pillH);
            DrawActionPill(g, _pillRects[2], pngTxt, false, pngAccent, _hoverPillIdx == 2);

            rightX -= pillGap;
            string resetTxt = "↺ Reset";
            Size resetSz = TextRenderer.MeasureText(g, resetTxt, FontPill, Size.Empty, TextFormatFlags.NoPadding);
            int resetW = resetSz.Width + pillPadW;
            rightX -= resetW;
            _pillRects[1] = new Rectangle(rightX, pillY, resetW, pillH);
            DrawActionPill(g, _pillRects[1], resetTxt, false, resetAccent, _hoverPillIdx == 1);

            rightX -= pillGap;
            string viewTxt = !SplitView ? "◰ Combined" : (DfCornerInset ? "◰ DF Corner" : (DfZoomedFrametime ? "🔍 DF Zoom" : "◫ Split (DF)"));
            Size viewSz = TextRenderer.MeasureText(g, viewTxt, FontPill, Size.Empty, TextFormatFlags.NoPadding);
            int viewW = viewSz.Width + pillPadW;
            rightX -= viewW;
            _pillRects[0] = new Rectangle(rightX, pillY, viewW, pillH);
            DrawActionPill(g, _pillRects[0], viewTxt, true, viewAccent, _hoverPillIdx == 0);

            int leftLimit = rightX - DpiScaler.Scale(10, sc);

            // 2. Left Status Dot + Title (clamped cleanly before leftLimit so it never overlaps pills)
            int dotSz = DpiScaler.Scale(8, sc);
            using (SolidBrush dotBr = new SolidBrush(dotCol))
            {
                g.FillEllipse(dotBr, DpiScaler.Scale(10, sc), (ribbonH - dotSz) / 2, dotSz, dotSz);
            }
            int titleX = DpiScaler.Scale(22, sc);
            int titleAvailW = Math.Max(40, Math.Min(DpiScaler.Scale(260, sc), leftLimit - titleX - 2));
            Size titleMeasured = TextRenderer.MeasureText(g, gameTag, FontTitle, new Size(titleAvailW, ribbonH), TextFormatFlags.NoPadding);
            int titleW = Math.Min(titleAvailW, titleMeasured.Width + 2);
            int textY = Math.Max(2, (ribbonH - titleMeasured.Height) / 2);
            TextRenderer.DrawText(g, gameTag, FontTitle, new Rectangle(titleX, 0, titleW, ribbonH), isGameActive ? textCol : dimCol,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            int x = titleX + titleW + DpiScaler.Scale(12, sc);

            // 3. Live FPS & Stats Badges (only draw each badge if it fits cleanly before leftLimit)
            if (curFps > 0)
            {
                Color fpsCol = Color.FromArgb(0x38, 0xBD, 0xF8);
                string fpsStr = string.Format("FPS: {0}", curFps);
                int wFps = TextRenderer.MeasureText(g, fpsStr, FontBadge, Size.Empty, TextFormatFlags.NoPadding).Width;
                if (x + wFps <= leftLimit)
                {
                    TextRenderer.DrawText(g, fpsStr, FontBadge, new Point(x, textY), fpsCol, TextFormatFlags.NoPadding);
                    x += wFps + DpiScaler.Scale(10, sc);
                }

                Color ftCol = Color.FromArgb(0x22, 0xD3, 0xEE);
                string ftStr = string.Format("FT: {0:0.0} ms", curFt);
                int wFt = TextRenderer.MeasureText(g, ftStr, FontBadge, Size.Empty, TextFormatFlags.NoPadding).Width;
                if (x + wFt <= leftLimit)
                {
                    TextRenderer.DrawText(g, ftStr, FontBadge, new Point(x, textY), ftCol, TextFormatFlags.NoPadding);
                    x += wFt + DpiScaler.Scale(10, sc);
                }

                if (avgFps > 0)
                {
                    string avgStr = string.Format("Avg: {0}", avgFps);
                    int wAvg = TextRenderer.MeasureText(g, avgStr, FontTitle, Size.Empty, TextFormatFlags.NoPadding).Width;
                    if (x + wAvg <= leftLimit)
                    {
                        TextRenderer.DrawText(g, avgStr, FontTitle, new Point(x, textY), Color.FromArgb(0x93, 0xC5, 0xFD), TextFormatFlags.NoPadding);
                        x += wAvg + DpiScaler.Scale(10, sc);
                    }
                }

                if (low01 > 0)
                {
                    Color lowCol = Color.FromArgb(0xFB, 0x71, 0x85);
                    string lowStr = string.Format("0.1%: {0}", low01);
                    int wL01 = TextRenderer.MeasureText(g, lowStr, FontTitle, Size.Empty, TextFormatFlags.NoPadding).Width;
                    if (x + wL01 <= leftLimit)
                    {
                        TextRenderer.DrawText(g, lowStr, FontTitle, new Point(x, textY), lowCol, TextFormatFlags.NoPadding);
                        x += wL01 + DpiScaler.Scale(10, sc);
                    }
                }

                if (low1 > 0)
                {
                    Color low1Col = Color.FromArgb(0xFB, 0x92, 0x3C);
                    string low1Str = string.Format("1%: {0}", low1);
                    int wL1 = TextRenderer.MeasureText(g, low1Str, FontTitle, Size.Empty, TextFormatFlags.NoPadding).Width;
                    if (x + wL1 <= leftLimit)
                    {
                        TextRenderer.DrawText(g, low1Str, FontTitle, new Point(x, textY), low1Col, TextFormatFlags.NoPadding);
                        x += wL1 + DpiScaler.Scale(10, sc);
                    }
                }

                if (Status.DisplayLatencyMs > 0.0)
                {
                    Color latCol = (Status.DisplayLatencyMs <= 15.0)
                        ? Color.FromArgb(0x4A, 0xDE, 0x80)
                        : (Status.DisplayLatencyMs <= 30.0 ? Color.FromArgb(0xFB, 0xBF, 0x24) : Color.FromArgb(0xFB, 0x71, 0x85));
                    string latStr = string.Format("Lat: {0:0.0}ms", Status.DisplayLatencyMs);
                    if (!string.IsNullOrEmpty(Status.PresentFlipMode))
                        latStr += " (" + Status.PresentFlipMode + ")";
                    int wLat = TextRenderer.MeasureText(g, latStr, FontTitle, Size.Empty, TextFormatFlags.NoPadding).Width;
                    if (x + wLat <= leftLimit)
                    {
                        TextRenderer.DrawText(g, latStr, FontTitle, new Point(x, textY), latCol, TextFormatFlags.NoPadding);
                    }
                }
            }
            else if (leftLimit - x >= 60)
            {
                TextRenderer.DrawText(g, "(Waiting for 3D Application / RTSS Frame Stream)", FontAxis, new Rectangle(x, 0, leftLimit - x, ribbonH), dimCol,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }
        }

        private void DrawActionPill(Graphics g, Rectangle rect, string text, bool isHighlighted, Color accent, bool isHovered = false)
        {
            ThemePalette pal = ThemePalette.ResolveFromFlags(IsDarkMode, IsRadeonTheme, IsAfterburnerTheme, IsXmasTheme, IsStandbyOledTheme);
            Color pillBg = isHighlighted
                ? Color.FromArgb(isHovered ? 68 : 42, accent.R, accent.G, accent.B)
                : (isHovered
                    ? Color.FromArgb(pal.IsDark ? 45 : 32, accent.R, accent.G, accent.B)
                    : pal.Surface2);

            Color pillBorder = (isHighlighted || isHovered) ? accent : pal.Border;
            Color pillText = (isHighlighted || isHovered) ? (pal.IsDark ? Color.White : Color.Black) : pal.Text;

            using (SolidBrush bgBr = new SolidBrush(pillBg))
            {
                Win11VisualStyle.FillRoundedRect(g, bgBr, rect, 4);
            }
            Win11VisualStyle.DrawRoundedCardBorder(g, rect, pillBorder, 4, (isHighlighted || isHovered) ? 1.3f : 1f);
            TextRenderer.DrawText(g, text, FontPill, rect, pillText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        private void DrawDfFrametimeSection(Graphics g, Rectangle rect, bool compactCorner = false)
        {
            ThemePalette pal = ThemePalette.ResolveFromFlags(IsDarkMode, IsRadeonTheme, IsAfterburnerTheme, IsXmasTheme, IsStandbyOledTheme);
            Color cardFill = compactCorner
                ? Color.FromArgb(pal.IsDark ? 236 : 242, pal.TileBg)
                : (pal.IsDark ? pal.TileBg : pal.CanvasBg);
            Color cardBorder = compactCorner
                ? Color.FromArgb(175, pal.Accent)
                : pal.Border;
            using (SolidBrush cardBr = new SolidBrush(cardFill))
            using (Pen bPen = new Pen(cardBorder, compactCorner ? 1.2f : 1f))
            {
                g.FillRectangle(cardBr, rect);
                g.DrawRectangle(bPen, rect);
            }

            double curFt = Status.RtssFrametimeMs > 0 ? Status.RtssFrametimeMs : (Status.RtssFps > 0 ? (1000.0 / Status.RtssFps) : ((Stats != null && Stats.FrametimeHistory.Count > 0) ? Stats.FrametimeHistory[Stats.FrametimeHistory.Count - 1] / 10.0 : 0.0));

            // Section Header
            string ftScope = DfZoomedFrametime ? "DF ZOOM (LAST 30 SAMPLES)" : "JITTER / STUTTER ANALYSIS";
            string ftHdr = compactCorner
                ? (curFt > 0 ? string.Format("FRAME-TIME (MS)  •  {0:0.0} ms", curFt) : "FRAME-TIME (MS)")
                : (curFt > 0
                    ? string.Format("FRAME-TIME (MS)  •  NOW: {0:0.0} ms  •  {1}", curFt, ftScope)
                    : "FRAME-TIME (MS)  •  JITTER / STUTTER ANALYSIS");
            float sc = DpiScaler.GetControlScale(this);
            int hdrTop = GetSectionHeaderHeight(g, sc);
            int botPad = DpiScaler.Scale(6, sc);
            TextRenderer.DrawText(g, ftHdr, FontHeader, new Point(rect.X + DpiScaler.Scale(8, sc), rect.Y + DpiScaler.Scale(4, sc)), Color.FromArgb(0x22, 0xD3, 0xEE), TextFormatFlags.NoPadding);

            Rectangle plot = compactCorner
                ? new Rectangle(rect.X + DpiScaler.Scale(34, sc), rect.Y + hdrTop, Math.Max(20, rect.Width - DpiScaler.Scale(78, sc)), Math.Max(10, rect.Height - hdrTop - botPad))
                : new Rectangle(rect.X + DpiScaler.Scale(38, sc), rect.Y + hdrTop, Math.Max(20, rect.Width - DpiScaler.Scale(84, sc)), Math.Max(10, rect.Height - hdrTop - botPad));

            // Dynamic ceiling tracking
            int targetFtCeiling = DfGraphMath.CalculateFrametimeCeiling(curFt, (Stats != null) ? Stats.FrametimeHistory : null);
            int ftCeiling = DfGraphMath.UpdateCeilingWithHysteresis(targetFtCeiling, ref _currentFtCeiling, ref _ftCeilingHoldCounter, 12);

            // Plot Grid & Reference Guides
            using (Pen gridPen = new Pen(IsDarkMode ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0), 1f) { DashStyle = DashStyle.Dash })
            using (Pen divPen = new Pen(IsDarkMode ? Color.FromArgb(50, 255, 255, 255) : Color.FromArgb(50, 0, 0, 0), 1f))
            {
                // Center dividing line
                int midX = plot.Left + plot.Width / 2;
                g.DrawLine(divPen, midX, plot.Top, midX, plot.Bottom);
                g.DrawLine(divPen, plot.Right, plot.Top, plot.Right, plot.Bottom);

                // Horizontal midpoint line
                float midY = plot.Top + plot.Height / 2f;
                g.DrawLine(gridPen, plot.Left, midY, plot.Right, midY);

                // 16.6 ms guide line (60 FPS)
                if (16.6f <= ftCeiling)
                {
                    float y16 = plot.Bottom - (16.6f / ftCeiling) * plot.Height;
                    using (Pen p16 = new Pen(Color.FromArgb(DfZoomedFrametime ? 75 : 45, 0x22, 0xC5, 0x5E), 1f) { DashStyle = DashStyle.Dot })
                    {
                        g.DrawLine(p16, plot.Left, y16, plot.Right, y16);
                    }
                    if (DfZoomedFrametime)
                    {
                        TextRenderer.DrawText(g, "16.6", FontAxis, new Point(rect.X + 4, (int)Math.Round(y16) - 6), Color.FromArgb(160, 0x22, 0xC5, 0x5E), TextFormatFlags.NoPadding);
                    }
                }

                // 33.3 ms guide line (30 FPS)
                if (33.3f <= ftCeiling)
                {
                    float y33 = plot.Bottom - (33.3f / ftCeiling) * plot.Height;
                    using (Pen p33 = new Pen(Color.FromArgb(DfZoomedFrametime ? 75 : 45, 0xF5, 0x9E, 0x0B), 1f) { DashStyle = DashStyle.Dot })
                    {
                        g.DrawLine(p33, plot.Left, y33, plot.Right, y33);
                    }
                    if (DfZoomedFrametime)
                    {
                        TextRenderer.DrawText(g, "33.3", FontAxis, new Point(rect.X + 4, (int)Math.Round(y33) - 6), Color.FromArgb(170, 0xF5, 0x9E, 0x0B), TextFormatFlags.NoPadding);
                    }
                }
            }

            // Right Axis Labels: ftCeiling (top), mid (middle), 0 (bottom) - Standard upward stutter scale
            Color axisCol = IsDarkMode ? Color.FromArgb(0x94, 0xA3, 0xB8) : Color.FromArgb(0x64, 0x74, 0x8B);
            TextRenderer.DrawText(g, ftCeiling + " ms", FontAxis, new Point(plot.Right + 4, plot.Top - 2), axisCol, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, (ftCeiling / 2) + " ms", FontAxis, new Point(plot.Right + 4, (int)Math.Round(plot.Top + plot.Height / 2f - 6)), axisCol, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "0 ms", FontAxis, new Point(plot.Right + 4, plot.Bottom - 10), axisCol, TextFormatFlags.NoPadding);

            if (Stats == null || Stats.FrametimeHistory == null || Stats.FrametimeHistory.Count == 0)
            {
                TextRenderer.DrawText(g, "Waiting for RTSS frame samples...", FontStandby, plot, axisCol, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            int total = Stats.FrametimeHistory.Count;
            int maxWindow = DfZoomedFrametime ? 30 : 120;
            int take = Math.Min(total, maxWindow);
            int start = total - take;

            PointF[] pts = new PointF[Math.Max(2, take)];
            if (take == 1)
            {
                float ftMs = (start < Stats.FrametimeHistory.Count && Stats.FrametimeHistory[start] > 0)
                    ? Stats.FrametimeHistory[start] / 10.0f
                    : 16.6f;
                float norm = Math.Max(0f, Math.Min(1f, ftMs / (float)ftCeiling));
                float y = plot.Bottom - norm * plot.Height;
                pts[0] = new PointF(plot.Left, y);
                pts[1] = new PointF(plot.Right, y);
            }
            else
            {
                for (int i = 0; i < take; i++)
                {
                    int idx = start + i;
                    float ftMs = (idx < Stats.FrametimeHistory.Count && Stats.FrametimeHistory[idx] > 0)
                        ? Stats.FrametimeHistory[idx] / 10.0f
                        : 16.6f;
                    float norm = Math.Max(0f, Math.Min(1f, ftMs / (float)ftCeiling));
                    float x = plot.Left + (plot.Width * i) / (float)(take - 1);
                    float y = plot.Bottom - norm * plot.Height;
                    pts[i] = new PointF(x, y);
                }
            }

            // Neon Cyan / Lime Jitter Line
            Color ftCol = Color.FromArgb(0x22, 0xD3, 0xEE);
            using (Pen ftPen = new Pen(ftCol, 1.6f))
            {
                ftPen.LineJoin = LineJoin.Round;
                g.DrawLines(ftPen, pts);
            }

            // Endpoint Badge
            if (pts.Length > 0 && curFt > 0)
            {
                PointF last = pts[pts.Length - 1];
                using (SolidBrush dotBr = new SolidBrush(ftCol))
                {
                    g.FillEllipse(dotBr, last.X - 3f, last.Y - 3f, 6f, 6f);
                }

                string badgeTxt = string.Format("{0:0.0} ms", curFt);
                Size bSz = TextRenderer.MeasureText(g, badgeTxt, FontBadge, Size.Empty, TextFormatFlags.NoPadding);
                int bw = bSz.Width + 8;
                int bh = Math.Max(15, bSz.Height + 3);
                int bx = (int)Math.Round(last.X - bw - 8);
                if (bx < plot.Left + 2) bx = plot.Left + 2;
                int by = (int)Math.Round(last.Y - bh / 2f);
                if (by < plot.Top + 1) by = plot.Top + 1;
                if (by + bh > plot.Bottom - 1) by = plot.Bottom - 1 - bh;
                Rectangle badgeRect = new Rectangle(bx, by, bw, bh);

                using (Pen tickPen = new Pen(Color.FromArgb(180, ftCol), 1f))
                {
                    g.DrawLine(tickPen, last.X, last.Y, bx + bw, by + bh / 2f);
                }
                using (SolidBrush bBg = new SolidBrush(Color.FromArgb(235, 10, 14, 20)))
                using (Pen bBorder = new Pen(ftCol, 1.2f))
                {
                    g.FillRectangle(bBg, badgeRect);
                    g.DrawRectangle(bBorder, badgeRect);
                }
                TextRenderer.DrawText(g, badgeTxt, FontBadge, badgeRect, ftCol,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }

            // Hover crosshair and HUD tooltip
            if (_hoverMouseX >= plot.Left && _hoverMouseX <= plot.Right && rect.Contains(_hoverMouseX, _hoverMouseY))
            {
                using (Pen crossPen = new Pen(Color.FromArgb(160, 255, 255, 255), 1f) { DashStyle = DashStyle.Dot })
                {
                    g.DrawLine(crossPen, _hoverMouseX, plot.Top, _hoverMouseX, plot.Bottom);
                }
                float normX = (float)(_hoverMouseX - plot.Left) / Math.Max(1, plot.Width);
                normX = Math.Max(0f, Math.Min(1f, normX));
                int sIdx = start + (int)Math.Round(normX * (take - 1));
                sIdx = Math.Max(0, Math.Min(total - 1, sIdx));

                int samplesAgo = take - 1 - (sIdx - start);
                double ft = (sIdx < Stats.FrametimeHistory.Count && Stats.FrametimeHistory[sIdx] > 0)
                    ? Stats.FrametimeHistory[sIdx] / 10.0
                    : 16.6;
                int equivFps = ft > 0 ? (int)Math.Round(1000.0 / ft) : 0;
                string latHud = (Status.DisplayLatencyMs > 0.0)
                    ? string.Format(" | Lat: {0:0.0} ms{1}", Status.DisplayLatencyMs, !string.IsNullOrEmpty(Status.PresentFlipMode) ? (" • " + Status.PresentFlipMode) : "")
                    : "";
                string hud = string.Format("{0} | Frametime: {1:0.0} ms (~{2} FPS){3}", FormatTimeAgo(samplesAgo), ft, equivFps, latHud);

                DrawHoverHud(g, plot, hud, _hoverMouseX, _hoverMouseY);
            }
        }

        private void DrawDfFramerateSection(Graphics g, Rectangle rect)
        {
            ThemePalette pal = ThemePalette.ResolveFromFlags(IsDarkMode, IsRadeonTheme, IsAfterburnerTheme, IsXmasTheme, IsStandbyOledTheme);
            using (SolidBrush cardBr = new SolidBrush(pal.IsDark ? pal.TileBg : pal.CanvasBg))
            using (Pen bPen = new Pen(pal.Border, 1f))
            {
                g.FillRectangle(cardBr, rect);
                g.DrawRectangle(bPen, rect);
            }

            int total = (Stats != null && Stats.FpsHistory != null) ? Stats.FpsHistory.Count : 0;
            int take = Math.Min(total, 120);
            int start = total - take;

            int curFps = Status.RtssFps > 0 ? Status.RtssFps : ((total > 0 && Stats.FpsHistory[total - 1] > 0) ? Stats.FpsHistory[total - 1] : 0);
            int avgFps = ComputeRollingAvgFps(curFps);
            int low1 = Status.RtssP1LowFps > 0 ? Status.RtssP1LowFps : ((Stats != null && Stats.P1LowFps > 0) ? Stats.P1LowFps : 0);
            int low01 = Status.RtssP01LowFps > 0 ? Status.RtssP01LowFps : ((Stats != null && Stats.P01LowFps > 0) ? Stats.P01LowFps : 0);

            // Section Header (matches Overlay: Live, Avg, 1% Low, 0.1% Low)
            string fpsHdr = curFps > 0
                ? string.Format("FRAME-RATE (FPS)  •  LIVE: {0} FPS  •  AVG: {1}  •  1% LOW: {2}  •  0.1% LOW: {3}",
                    curFps, avgFps, low1 > 0 ? low1.ToString() : "--", low01 > 0 ? low01.ToString() : "--")
                : "FRAME-RATE (FPS)  •  RUNNING BENCHMARK HISTORY";
            float sc = DpiScaler.GetControlScale(this);
            int hdrTop = GetSectionHeaderHeight(g, sc);
            int botPad = DpiScaler.Scale(6, sc);
            TextRenderer.DrawText(g, fpsHdr, FontHeader, new Point(rect.X + DpiScaler.Scale(8, sc), rect.Y + DpiScaler.Scale(4, sc)), Color.FromArgb(0x38, 0xBD, 0xF8), TextFormatFlags.NoPadding);

            Rectangle plot = new Rectangle(rect.X + DpiScaler.Scale(38, sc), rect.Y + hdrTop, Math.Max(20, rect.Width - DpiScaler.Scale(84, sc)), Math.Max(10, rect.Height - hdrTop - botPad));

            // Dynamic ceiling tracking
            int targetFpsCeiling = DfGraphMath.CalculateFpsCeiling(curFps, (Stats != null) ? Stats.FpsHistory : null);
            int fpsCeiling = DfGraphMath.UpdateCeilingWithHysteresis(targetFpsCeiling, ref _currentFpsCeiling, ref _fpsCeilingHoldCounter, 12);
            int[] levels = DfGraphMath.GetFpsAxisLevels(fpsCeiling);

            // Plot Grid & Reference Guides
            using (Pen gridPen = new Pen(IsDarkMode ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0), 1f) { DashStyle = DashStyle.Dash })
            using (Pen divPen = new Pen(IsDarkMode ? Color.FromArgb(50, 255, 255, 255) : Color.FromArgb(50, 0, 0, 0), 1f))
            {
                int midX = plot.Left + plot.Width / 2;
                g.DrawLine(divPen, midX, plot.Top, midX, plot.Bottom);
                g.DrawLine(divPen, plot.Right, plot.Top, plot.Right, plot.Bottom);

                for (int i = 0; i < levels.Length; i++)
                {
                    float norm = (float)levels[i] / fpsCeiling;
                    float y = plot.Bottom - norm * plot.Height;
                    g.DrawLine(gridPen, plot.Left, y, plot.Right, y);

                    // Right Axis Label
                    Color aCol = (levels[i] == 60) ? Color.FromArgb(0x22, 0xC5, 0x5E) : (IsDarkMode ? Color.FromArgb(0x94, 0xA3, 0xB8) : Color.FromArgb(0x64, 0x74, 0x8B));
                    TextRenderer.DrawText(g, levels[i].ToString(), FontAxis, new Point(plot.Right + 4, (int)Math.Round(y - 6)), aCol, TextFormatFlags.NoPadding);
                }
            }

            if (total == 0)
            {
                Color axisCol = IsDarkMode ? Color.FromArgb(0x94, 0xA3, 0xB8) : Color.FromArgb(0x64, 0x74, 0x8B);
                TextRenderer.DrawText(g, "Waiting for RTSS frame samples...", FontStandby, plot, axisCol, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            // 1. 0.1% Low Translucent Area & Line
            Color lowCol = IsDarkMode ? Color.FromArgb(0xFB, 0x71, 0x85) : Color.FromArgb(0xE1, 0x1D, 0x48); // Rose
            if (Stats.P01LowHistory != null && Stats.P01LowHistory.Count > 0)
            {
                PointF[] lowPts = new PointF[Math.Max(2, take)];
                if (take == 1)
                {
                    int lowVal = (start < Stats.P01LowHistory.Count && Stats.P01LowHistory[start] > 0)
                        ? Stats.P01LowHistory[start]
                        : (int)Math.Max(1, Math.Round(curFps * 0.75));
                    float norm = Math.Max(0f, Math.Min(1f, (float)lowVal / fpsCeiling));
                    float y = plot.Bottom - norm * plot.Height;
                    lowPts[0] = new PointF(plot.Left, y);
                    lowPts[1] = new PointF(plot.Right, y);
                }
                else
                {
                    for (int i = 0; i < take; i++)
                    {
                        int idx = start + i;
                        int lowVal = (idx < Stats.P01LowHistory.Count && Stats.P01LowHistory[idx] > 0)
                            ? Stats.P01LowHistory[idx]
                            : (int)Math.Max(1, Math.Round(curFps * 0.75));
                        float norm = Math.Max(0f, Math.Min(1f, (float)lowVal / fpsCeiling));
                        float x = plot.Left + (plot.Width * i) / (float)(take - 1);
                        float y = plot.Bottom - norm * plot.Height;
                        lowPts[i] = new PointF(x, y);
                    }
                }

                // Fill underneath 0.1% low
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddLines(lowPts);
                    path.AddLine(plot.Right, plot.Bottom, plot.Left, plot.Bottom);
                    path.CloseFigure();
                    using (SolidBrush lowFill = new SolidBrush(Color.FromArgb(IsDarkMode ? 28 : 24, lowCol.R, lowCol.G, lowCol.B)))
                    {
                        g.FillPath(lowFill, path);
                    }
                }
                using (Pen lowPen = new Pen(Color.FromArgb(IsDarkMode ? 175 : 200, lowCol), 1.25f) { DashStyle = DashStyle.Dot })
                {
                    g.DrawLines(lowPen, lowPts);
                }
            }

            // 1b. 1% Low Dashed Line (Amber Orange — clearly separated from 0.1% Low Rose floor in both themes)
            Color p1Col = IsDarkMode ? Color.FromArgb(0xFB, 0x92, 0x3C) : Color.FromArgb(0xEA, 0x58, 0x0C);
            if (Stats.P1LowHistory != null && Stats.P1LowHistory.Count > 0)
            {
                PointF[] p1Pts = new PointF[Math.Max(2, take)];
                if (take == 1)
                {
                    int p1Val = (start < Stats.P1LowHistory.Count && Stats.P1LowHistory[start] > 0)
                        ? Stats.P1LowHistory[start]
                        : (low1 > 0 ? low1 : (int)Math.Max(1, Math.Round(curFps * 0.88)));
                    float norm = Math.Max(0f, Math.Min(1f, (float)p1Val / fpsCeiling));
                    float y = plot.Bottom - norm * plot.Height;
                    p1Pts[0] = new PointF(plot.Left, y);
                    p1Pts[1] = new PointF(plot.Right, y);
                }
                else
                {
                    for (int i = 0; i < take; i++)
                    {
                        int idx = start + i;
                        int p1Val = (idx < Stats.P1LowHistory.Count && Stats.P1LowHistory[idx] > 0)
                            ? Stats.P1LowHistory[idx]
                            : (low1 > 0 ? low1 : (int)Math.Max(1, Math.Round(curFps * 0.88)));
                        float norm = Math.Max(0f, Math.Min(1f, (float)p1Val / fpsCeiling));
                        float x = plot.Left + (plot.Width * i) / (float)(take - 1);
                        float y = plot.Bottom - norm * plot.Height;
                        p1Pts[i] = new PointF(x, y);
                    }
                }
                using (Pen p1Pen = new Pen(Color.FromArgb(IsDarkMode ? 190 : 210, p1Col), 1.35f) { DashStyle = DashStyle.Dash })
                {
                    g.DrawLines(p1Pen, p1Pts);
                }
            }

            // 2. Avg FPS Dashed Line
            Color avgCol = IsDarkMode ? Color.FromArgb(0x93, 0xC5, 0xFD) : Color.FromArgb(0x25, 0x63, 0xEB);
            if (Stats.AvgFpsHistory != null && Stats.AvgFpsHistory.Count > 0)
            {
                PointF[] avgPts = new PointF[Math.Max(2, take)];
                if (take == 1)
                {
                    int aVal = (start < Stats.AvgFpsHistory.Count && Stats.AvgFpsHistory[start] > 0) ? Stats.AvgFpsHistory[start] : avgFps;
                    float norm = Math.Max(0f, Math.Min(1f, (float)aVal / fpsCeiling));
                    float y = plot.Bottom - norm * plot.Height;
                    avgPts[0] = new PointF(plot.Left, y);
                    avgPts[1] = new PointF(plot.Right, y);
                }
                else
                {
                    for (int i = 0; i < take; i++)
                    {
                        int idx = start + i;
                        int aVal = (idx < Stats.AvgFpsHistory.Count && Stats.AvgFpsHistory[idx] > 0) ? Stats.AvgFpsHistory[idx] : avgFps;
                        float norm = Math.Max(0f, Math.Min(1f, (float)aVal / fpsCeiling));
                        float x = plot.Left + (plot.Width * i) / (float)(take - 1);
                        float y = plot.Bottom - norm * plot.Height;
                        avgPts[i] = new PointF(x, y);
                    }
                }
                using (Pen avgPen = new Pen(avgCol, 1.4f) { DashStyle = DashStyle.Dash })
                {
                    g.DrawLines(avgPen, avgPts);
                }
            }

            // 3. Live Instantaneous FPS Line (smooth DF rolling average, leading edge exact to live FPS)
            Color fpsCol = IsDarkMode ? Color.FromArgb(0x38, 0xBD, 0xF8) : Color.FromArgb(0x02, 0x84, 0xC7);
            PointF[] fpsPts = new PointF[Math.Max(2, take)];
            if (take == 1)
            {
                float fVal = (curFps > 0) ? curFps : ((start < Stats.FpsHistory.Count && Stats.FpsHistory[start] > 0) ? Stats.FpsHistory[start] : 0);
                float norm = Math.Max(0f, Math.Min(1f, fVal / fpsCeiling));
                float y = plot.Bottom - norm * plot.Height;
                fpsPts[0] = new PointF(plot.Left, y);
                fpsPts[1] = new PointF(plot.Right, y);
            }
            else
            {
                for (int i = 0; i < take; i++)
                {
                    float fVal = SampleSmoothedFps(Stats.FpsHistory, start, take, i, curFps);
                    float norm = Math.Max(0f, Math.Min(1f, fVal / fpsCeiling));
                    float x = plot.Left + (plot.Width * i) / (float)(take - 1);
                    float y = plot.Bottom - norm * plot.Height;
                    fpsPts[i] = new PointF(x, y);
                }
            }

            using (Pen fpsPen = new Pen(fpsCol, 1.8f))
            {
                fpsPen.LineJoin = LineJoin.Round;
                g.DrawLines(fpsPen, fpsPts);
            }

            // Endpoint Badge
            if (fpsPts.Length > 0 && curFps > 0)
            {
                PointF last = fpsPts[fpsPts.Length - 1];
                using (SolidBrush dotBr = new SolidBrush(fpsCol))
                {
                    g.FillEllipse(dotBr, last.X - 3.5f, last.Y - 3.5f, 7f, 7f);
                }

                string badgeTxt = string.Format("{0} FPS", curFps);
                Size bSz = TextRenderer.MeasureText(g, badgeTxt, FontBadge, Size.Empty, TextFormatFlags.NoPadding);
                int bw = bSz.Width + 8;
                int bh = Math.Max(15, bSz.Height + 3);
                int bx = (int)Math.Round(last.X - bw - 8);
                if (bx < plot.Left + 2) bx = plot.Left + 2;
                int by = (int)Math.Round(last.Y - bh / 2f);
                if (by < plot.Top + 1) by = plot.Top + 1;
                if (by + bh > plot.Bottom - 1) by = plot.Bottom - 1 - bh;
                Rectangle badgeRect = new Rectangle(bx, by, bw, bh);

                using (Pen tickPen = new Pen(Color.FromArgb(180, fpsCol), 1f))
                {
                    g.DrawLine(tickPen, last.X, last.Y, bx + bw, by + bh / 2f);
                }
                using (SolidBrush bBg = new SolidBrush(Color.FromArgb(235, 10, 14, 20)))
                using (Pen bBorder = new Pen(fpsCol, 1.2f))
                {
                    g.FillRectangle(bBg, badgeRect);
                    g.DrawRectangle(bBorder, badgeRect);
                }
                TextRenderer.DrawText(g, badgeTxt, FontBadge, badgeRect, fpsCol,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }

            // Hover crosshair and HUD tooltip (suppressed when mouse is over the DF Corner inset box)
            bool mouseInCornerInset = (SplitView && DfCornerInset && !_lastCornerInsetRect.IsEmpty && _lastCornerInsetRect.Contains(_hoverMouseX, _hoverMouseY));
            if (!mouseInCornerInset && _hoverMouseX >= plot.Left && _hoverMouseX <= plot.Right && rect.Contains(_hoverMouseX, _hoverMouseY))
            {
                using (Pen crossPen = new Pen(Color.FromArgb(160, 255, 255, 255), 1f) { DashStyle = DashStyle.Dot })
                {
                    g.DrawLine(crossPen, _hoverMouseX, plot.Top, _hoverMouseX, plot.Bottom);
                }
                float normX = (float)(_hoverMouseX - plot.Left) / Math.Max(1, plot.Width);
                normX = Math.Max(0f, Math.Min(1f, normX));
                int sIdx = start + (int)Math.Round(normX * (take - 1));
                sIdx = Math.Max(0, Math.Min(total - 1, sIdx));

                int samplesAgo = take - 1 - (sIdx - start);
                int f = (sIdx < Stats.FpsHistory.Count) ? Stats.FpsHistory[sIdx] : 0;
                int a = (sIdx < Stats.AvgFpsHistory.Count) ? Stats.AvgFpsHistory[sIdx] : 0;
                int l1 = (Stats.P1LowHistory != null && sIdx < Stats.P1LowHistory.Count && Stats.P1LowHistory[sIdx] > 0) ? Stats.P1LowHistory[sIdx] : low1;
                int l01 = (sIdx < Stats.P01LowHistory.Count) ? Stats.P01LowHistory[sIdx] : 0;
                string hud = string.Format("{0} | Live: {1} FPS • Avg: {2} • 1%: {3} • 0.1%: {4}",
                    FormatTimeAgo(samplesAgo), f, a, l1 > 0 ? l1.ToString() : "--", l01 > 0 ? l01.ToString() : "--");

                DrawHoverHud(g, plot, hud, _hoverMouseX, _hoverMouseY);
            }
        }

        private void DrawCombinedPerformanceSection(Graphics g, Rectangle rect)
        {
            ThemePalette pal = ThemePalette.ResolveFromFlags(IsDarkMode, IsRadeonTheme, IsAfterburnerTheme, IsXmasTheme, IsStandbyOledTheme);
            using (SolidBrush cardBr = new SolidBrush(pal.IsDark ? pal.TileBg : pal.CanvasBg))
            using (Pen bPen = new Pen(pal.Border, 1f))
            {
                g.FillRectangle(cardBr, rect);
                g.DrawRectangle(bPen, rect);
            }

            int curFps = Status.RtssFps > 0 ? Status.RtssFps : ((Stats != null && Stats.FpsHistory.Count > 0) ? Stats.FpsHistory[Stats.FpsHistory.Count - 1] : 0);
            double curFt = Status.RtssFrametimeMs > 0 ? Status.RtssFrametimeMs : (curFps > 0 ? (1000.0 / curFps) : 0.0);

            string hdr = string.Format("COMBINED PERFORMANCE TIMELINE  •  LIVE: {0} FPS  •  FRAMETIME: {1:0.0} ms", curFps, curFt);
            Color hdrCol = (pal.IsStandbyOled || pal.IsXmas || pal.IsRadeon || pal.IsAfterburner) ? pal.Accent : Color.FromArgb(0x38, 0xBD, 0xF8);
            float sc = DpiScaler.GetControlScale(this);
            int hdrTop = GetSectionHeaderHeight(g, sc) + DpiScaler.Scale(2, sc);
            int botPad = DpiScaler.Scale(8, sc);
            TextRenderer.DrawText(g, hdr, FontHeader, new Point(rect.X + DpiScaler.Scale(8, sc), rect.Y + DpiScaler.Scale(4, sc)), hdrCol, TextFormatFlags.NoPadding);

            Rectangle plot = new Rectangle(rect.X + DpiScaler.Scale(44, sc), rect.Y + hdrTop, Math.Max(20, rect.Width - DpiScaler.Scale(92, sc)), Math.Max(10, rect.Height - hdrTop - botPad));

            int total = (Stats != null && Stats.FpsHistory != null) ? Stats.FpsHistory.Count : 0;
            int take = Math.Min(total, 120);
            int start = total - take;

            int targetFpsCeiling = CapFrameXOverlayForm.CalculateDfCeiling(curFps, (Stats != null) ? Stats.FpsHistory : null);
            int fpsCeiling = Math.Max(60, targetFpsCeiling);
            float ftCeiling = 50f;

            // Horizontal Grid Lines & Dual Axes
            using (Pen gridPen = new Pen(IsDarkMode ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(30, 0, 0, 0), 1f) { DashStyle = DashStyle.Dash })
            {
                int steps = 4;
                for (int i = 0; i <= steps; i++)
                {
                    float norm = (float)i / steps;
                    float y = plot.Bottom - norm * plot.Height;
                    g.DrawLine(gridPen, plot.Left, y, plot.Right, y);

                    // Left Axis: FPS
                    int fpsVal = (int)Math.Round(norm * fpsCeiling);
                    TextRenderer.DrawText(g, fpsVal.ToString(), FontAxis, new Point(rect.X + 6, (int)Math.Round(y - 6)), Color.FromArgb(0x38, 0xBD, 0xF8), TextFormatFlags.NoPadding);

                    // Right Axis: Frametime ms
                    float ftVal = norm * ftCeiling;
                    TextRenderer.DrawText(g, string.Format("{0:0} ms", ftVal), FontAxis, new Point(plot.Right + 4, (int)Math.Round(y - 6)), Color.FromArgb(0x22, 0xD3, 0xEE), TextFormatFlags.NoPadding);
                }
            }

            if (total == 0)
            {
                Color axisCol = IsDarkMode ? Color.FromArgb(0x94, 0xA3, 0xB8) : Color.FromArgb(0x64, 0x74, 0x8B);
                TextRenderer.DrawText(g, "Waiting for RTSS frame samples...", FontStandby, plot, axisCol, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            // 1. Frametime Series (Right axis, plotted as Amber/Cyan line)
            Color ftCol = Color.FromArgb(0x22, 0xD3, 0xEE);
            PointF[] ftPts = new PointF[Math.Max(2, take)];
            if (take == 1)
            {
                float ftMs = (start < Stats.FrametimeHistory.Count && Stats.FrametimeHistory[start] > 0) ? Stats.FrametimeHistory[start] / 10.0f : 16.6f;
                float norm = Math.Max(0f, Math.Min(1f, ftMs / ftCeiling));
                float y = plot.Bottom - norm * plot.Height;
                ftPts[0] = new PointF(plot.Left, y);
                ftPts[1] = new PointF(plot.Right, y);
            }
            else
            {
                for (int i = 0; i < take; i++)
                {
                    int idx = start + i;
                    float ftMs = (idx < Stats.FrametimeHistory.Count && Stats.FrametimeHistory[idx] > 0) ? Stats.FrametimeHistory[idx] / 10.0f : 16.6f;
                    float norm = Math.Max(0f, Math.Min(1f, ftMs / ftCeiling));
                    float x = plot.Left + (plot.Width * i) / (float)(take - 1);
                    float y = plot.Bottom - norm * plot.Height;
                    ftPts[i] = new PointF(x, y);
                }
            }
            using (Pen ftPen = new Pen(Color.FromArgb(160, ftCol), 1.4f) { DashStyle = DashStyle.Dash })
            {
                g.DrawLines(ftPen, ftPts);
            }

            // 2. Live FPS Series (Left axis, smooth DF rolling average matching Overlay)
            Color fpsCol = Color.FromArgb(0x38, 0xBD, 0xF8);
            PointF[] fpsPts = new PointF[Math.Max(2, take)];
            if (take == 1)
            {
                float fVal = (curFps > 0) ? curFps : ((start < Stats.FpsHistory.Count && Stats.FpsHistory[start] > 0) ? Stats.FpsHistory[start] : 0);
                float norm = Math.Max(0f, Math.Min(1f, fVal / fpsCeiling));
                float y = plot.Bottom - norm * plot.Height;
                fpsPts[0] = new PointF(plot.Left, y);
                fpsPts[1] = new PointF(plot.Right, y);
            }
            else
            {
                for (int i = 0; i < take; i++)
                {
                    float fVal = SampleSmoothedFps(Stats.FpsHistory, start, take, i, curFps);
                    float norm = Math.Max(0f, Math.Min(1f, fVal / fpsCeiling));
                    float x = plot.Left + (plot.Width * i) / (float)(take - 1);
                    float y = plot.Bottom - norm * plot.Height;
                    fpsPts[i] = new PointF(x, y);
                }
            }
            using (Pen fpsPen = new Pen(fpsCol, 2.0f))
            {
                fpsPen.LineJoin = LineJoin.Round;
                g.DrawLines(fpsPen, fpsPts);
            }

            // Hover crosshair and HUD
            if (_hoverMouseX >= plot.Left && _hoverMouseX <= plot.Right && rect.Contains(_hoverMouseX, _hoverMouseY))
            {
                using (Pen crossPen = new Pen(Color.FromArgb(160, 255, 255, 255), 1f) { DashStyle = DashStyle.Dot })
                {
                    g.DrawLine(crossPen, _hoverMouseX, plot.Top, _hoverMouseX, plot.Bottom);
                }
                float normX = (float)(_hoverMouseX - plot.Left) / Math.Max(1, plot.Width);
                normX = Math.Max(0f, Math.Min(1f, normX));
                int sIdx = start + (int)Math.Round(normX * (take - 1));
                sIdx = Math.Max(0, Math.Min(total - 1, sIdx));

                int samplesAgo = take - 1 - (sIdx - start);
                int f = (sIdx < Stats.FpsHistory.Count) ? Stats.FpsHistory[sIdx] : 0;
                double ft = (sIdx < Stats.FrametimeHistory.Count && Stats.FrametimeHistory[sIdx] > 0) ? Stats.FrametimeHistory[sIdx] / 10.0 : 0.0;
                string hud = string.Format("{0} | FPS: {1} • Frametime: {2:0.0} ms", FormatTimeAgo(samplesAgo), f, ft);

                DrawHoverHud(g, plot, hud, _hoverMouseX, _hoverMouseY);
            }
        }

        private void DrawBottomTimeline(Graphics g, float sc, int footerH)
        {
            Color tCol = IsDarkMode ? Color.FromArgb(0x64, 0x74, 0x8B) : Color.FromArgb(0x94, 0xA3, 0xB8);
            int y = Height - footerH + DpiScaler.Scale(2, sc);
            int left = DpiScaler.Scale(44, sc);
            int right = Width - DpiScaler.Scale(46, sc);
            int span = Math.Max(10, right - left);
            int lblW = DpiScaler.Scale(52, sc);
            int lblH = Math.Max(DpiScaler.Scale(14, sc), footerH - DpiScaler.Scale(2, sc));

            string[] markers = new string[]
            {
                FormatTimeAgo(120),
                FormatTimeAgo(90),
                FormatTimeAgo(60),
                FormatTimeAgo(30),
                FormatTimeAgo(15),
                "Now"
            };
            float[] pos = new float[] { 0f, 0.25f, 0.50f, 0.75f, 0.875f, 1f };

            for (int i = 0; i < markers.Length; i++)
            {
                int x = left + (int)Math.Round(pos[i] * span);
                TextFormatFlags flags = (i == 0) ? TextFormatFlags.Left : (i == markers.Length - 1 ? TextFormatFlags.Right : TextFormatFlags.HorizontalCenter);
                TextRenderer.DrawText(g, markers[i], FontAxis, new Rectangle(x - lblW / 2, y, lblW, lblH), tCol, flags);
            }
        }

        private void DrawHoverHud(Graphics g, Rectangle plot, string text, int mouseX, int mouseY)
        {
            Size sz = TextRenderer.MeasureText(g, text, FontHud, Size.Empty, TextFormatFlags.NoPadding);
            int w = sz.Width + 14;
            int h = Math.Max(18, sz.Height + 5);
            int x = mouseX + 12;
            if (x + w > plot.Right) x = mouseX - w - 12;
            if (x < plot.Left + 2) x = plot.Left + 2;

            int y = mouseY - h / 2;
            if (y < plot.Top + 2) y = plot.Top + 2;
            if (y + h > plot.Bottom - 2) y = plot.Bottom - 2 - h;

            Rectangle rect = new Rectangle(x, y, w, h);
            using (SolidBrush bgBr = new SolidBrush(Color.FromArgb(235, 15, 23, 42)))
            using (Pen borderPen = new Pen(Color.FromArgb(0x38, 0xBD, 0xF8), 1.2f))
            {
                g.FillRectangle(bgBr, rect);
                g.DrawRectangle(borderPen, rect);
            }
            TextRenderer.DrawText(g, text, FontHud, rect, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }
}
