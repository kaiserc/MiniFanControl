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
    public class FanCurveCanvas : Control
    {
        public const int MIN_TEMP = 30;
        public const int MAX_TEMP = 95;

        public FanCurveProfile ApuProfile;
        public FanCurveProfile SysProfile;
        public FanCurveProfile ActiveExtraProfile;
        private int _editFanId = 1; // 1 = APU, 2 = Sys, 3..6 = Extra NAS Fans
        public int EditFanId
        {
            get { return _editFanId; }
            set { _editFanId = Math.Max(1, Math.Min(6, value)); }
        }
        public bool EditSysFan
        {
            get { return _editFanId == 2; }
            set { _editFanId = value ? 2 : 1; }
        }
        public bool ShowSecondaryCurve = true;
        public int CurrentApuTemp = 45;
        public int CurrentSysTemp = 45;
        public int CurrentExtraTemp = 40;
        public string CurrentApuSource = "CPU";
        public string CurrentSysSource = "CPU";
        public string CurrentExtraSource = "Storage";
        public string ActiveExtraFanLabel = "Fan 3";
        public int CurrentFan1Rpm = 0;
        public int CurrentFan2Rpm = 0;
        public int CurrentExtraRpm = 0;
        public bool ActiveExtraHasTach = true;
        public Color ActiveExtraColor = Color.FromArgb(0x10, 0xB9, 0x81);
        public bool IsDarkMode = true;
        public bool IsRadeonTheme = false;
        public bool IsAfterburnerTheme = false;
        public bool IsXmasTheme = false;
        public bool IsStandbyOledTheme = false;
        public bool UseFahrenheit = false;
        public int ActiveSoftMaxPct = 100;
        public AcousticAvoidBand[] ActiveAvoidBands = null;

        public event EventHandler CurveModified;
        public event EventHandler BuiltInCurveDragStarted;

        private int _dragIndex = -1;
        private int _dragOriginTemp = 0;
        private int _dragOriginPct = 0;
        private int _hoverIndex = -1;
        private int _selectedIndex = -1;
        private CurvePoint[] _undoSnapshot = null;
        private int _undoFanId = 1;

        public bool CanUndo { get { return _undoSnapshot != null; } }

        private void CaptureUndoSnapshot()
        {
            CurvePoint[] pts = GetActivePoints();
            if (pts == null || pts.Length == 0) return;
            _undoSnapshot = FanCurveProfile.ClonePoints(pts);
            _undoFanId = _editFanId;
        }

        public bool UndoLastEdit()
        {
            if (_undoSnapshot == null || _undoFanId != _editFanId) return false;
            FanCurveProfile prof = GetActiveProfile();
            if (prof == null || prof.IsBuiltIn) return false;
            prof.SetPointsForFan(_editFanId, FanCurveProfile.ClonePoints(_undoSnapshot));
            _undoSnapshot = null;
            Invalidate();
            if (CurveModified != null) CurveModified(this, EventArgs.Empty);
            return true;
        }

        private static readonly Font AxisFont = new Font("Segoe UI", 7.25f, FontStyle.Regular);
        private static readonly Font PointTipFont = new Font("Segoe UI", 7.5f, FontStyle.Bold);

        public bool UseCpuFanLabel { get; set; }
        public string SecondaryFanLabel { get; set; }

        public FanCurveCanvas()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleName = "Fan Curve Editor";
            AccessibleDescription = "Interactive fan curve chart. Use Left/Right or PageUp/PageDown to select points, and Arrow keys to adjust temperature and fan percentage.";
            AccessibleRole = AccessibleRole.Chart;
            Cursor = Cursors.Cross;
        }

        private void SyncPointAccessibility(CurvePoint pt, int index, int total)
        {
            string priName = UseCpuFanLabel ? "CPU Fan" : "APU Fan";
            string secName = !string.IsNullOrEmpty(SecondaryFanLabel) ? SecondaryFanLabel : "System Fan";
            string fanTag = _editFanId >= 3
                ? (string.IsNullOrEmpty(ActiveExtraFanLabel) ? ("Fan " + _editFanId) : ActiveExtraFanLabel)
                : (_editFanId == 2 ? secName : priName);
            string unit = TelemetrySessionStats.TempUnit(UseFahrenheit);
            int dispT = TelemetrySessionStats.ToDisplayTemp(pt.Temp, UseFahrenheit);
            AccessibleName = string.Format("{0} Curve Editor - Point {1} of {2}: {3}{4} at {5}%",
                fanTag, index + 1, total, dispT, unit, pt.Pct);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            CurvePoint[] pts = GetActivePoints();
            if (pts != null && pts.Length > 0 && (_selectedIndex < 0 || _selectedIndex >= pts.Length))
            {
                _selectedIndex = 0;
            }
            if (pts != null && _selectedIndex >= 0 && _selectedIndex < pts.Length)
            {
                SyncPointAccessibility(pts[_selectedIndex], _selectedIndex, pts.Length);
            }
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left:
                case Keys.Right:
                case Keys.Up:
                case Keys.Down:
                case Keys.PageUp:
                case Keys.PageDown:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Control && e.KeyCode == Keys.Z)
            {
                if (UndoLastEdit())
                {
                    e.Handled = true;
                    return;
                }
            }
            CurvePoint[] pts = GetActivePoints();
            FanCurveProfile prof = GetActiveProfile();
            if (pts == null || pts.Length == 0 || prof == null) return;

            if (_selectedIndex < 0 || _selectedIndex >= pts.Length) _selectedIndex = 0;

            if (e.KeyCode == Keys.PageUp || e.KeyCode == Keys.OemOpenBrackets)
            {
                _selectedIndex = (_selectedIndex - 1 + pts.Length) % pts.Length;
                SyncPointAccessibility(pts[_selectedIndex], _selectedIndex, pts.Length);
                Invalidate();
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.PageDown || e.KeyCode == Keys.OemCloseBrackets)
            {
                _selectedIndex = (_selectedIndex + 1) % pts.Length;
                SyncPointAccessibility(pts[_selectedIndex], _selectedIndex, pts.Length);
                Invalidate();
                e.Handled = true;
                return;
            }

            int step = e.Control ? 1 : 5;
            int dTemp = 0;
            int dPct = 0;
            if (e.KeyCode == Keys.Left) dTemp = -(e.Control ? 1 : 2);
            else if (e.KeyCode == Keys.Right) dTemp = (e.Control ? 1 : 2);
            else if (e.KeyCode == Keys.Up) dPct = step;
            else if (e.KeyCode == Keys.Down) dPct = -step;

            if (dTemp != 0 || dPct != 0)
            {
                if (prof.IsBuiltIn && BuiltInCurveDragStarted != null)
                {
                    BuiltInCurveDragStarted(this, EventArgs.Empty);
                    pts = GetActivePoints();
                    if (pts == null || _selectedIndex >= pts.Length) return;
                }
                CaptureUndoSnapshot();

                CurvePoint cur = pts[_selectedIndex];
                int minT = (_selectedIndex == 0) ? MIN_TEMP : pts[_selectedIndex - 1].Temp + 2;
                int maxT = (_selectedIndex == pts.Length - 1) ? MAX_TEMP : pts[_selectedIndex + 1].Temp - 2;
                int newTemp = Math.Max(minT, Math.Min(maxT, cur.Temp + dTemp));
                int newPct = Math.Max(0, Math.Min(100, cur.Pct + dPct));
                pts[_selectedIndex] = new CurvePoint(newTemp, newPct);
                SyncPointAccessibility(pts[_selectedIndex], _selectedIndex, pts.Length);
                Invalidate();
                if (CurveModified != null) CurveModified(this, EventArgs.Empty);
                e.Handled = true;
            }
        }

        public FanCurveProfile GetActiveProfile()
        {
            if (_editFanId >= 3)
                return ActiveExtraProfile ?? SysProfile ?? ApuProfile;
            return _editFanId == 2 ? SysProfile : ApuProfile;
        }

        private CurvePoint[] GetActivePoints()
        {
            FanCurveProfile prof = GetActiveProfile();
            if (prof == null) return null;
            if (_editFanId >= 3)
            {
                if (!prof.IsBuiltIn)
                {
                    int idx = _editFanId - 3;
                    if (prof.ExtraPoints == null || idx < 0 || idx >= prof.ExtraPoints.Length || prof.ExtraPoints[idx] == null)
                    {
                        prof.SetPointsForFan(_editFanId, FanCurveProfile.ClonePoints(prof.SysPoints ?? prof.ApuPoints));
                    }
                }
                return prof.GetPointsForFan(_editFanId);
            }
            return _editFanId == 2 ? prof.SysPoints : prof.ApuPoints;
        }

        private CurvePoint[] GetSecondaryPoints()
        {
            if (_editFanId >= 3)
                return SysProfile != null ? SysProfile.SysPoints : (ApuProfile != null ? ApuProfile.ApuPoints : null);
            if (_editFanId == 2)
                return ApuProfile != null ? ApuProfile.ApuPoints : null;
            return SysProfile != null ? SysProfile.SysPoints : null;
        }

        private Rectangle GetPlotRect()
        {
            float sc = DpiScaler.GetControlScale(this);
            int left = DpiScaler.Scale(36, sc);
            int top = DpiScaler.Scale(12, sc);
            int right = Width - DpiScaler.Scale(14, sc);
            int bottom = Height - DpiScaler.Scale(22, sc);
            return new Rectangle(left, top, Math.Max(DpiScaler.Scale(40, sc), right - left), Math.Max(DpiScaler.Scale(30, sc), bottom - top));
        }

        private PointF PointToScreen(CurvePoint pt, Rectangle plot)
        {
            float tx = (float)(pt.Temp - MIN_TEMP) / (MAX_TEMP - MIN_TEMP);
            float ty = (float)pt.Pct / 100f;
            float x = plot.Left + tx * plot.Width;
            float y = plot.Bottom - ty * plot.Height;
            return new PointF(x, y);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            CurvePoint[] pts = GetActivePoints();
            FanCurveProfile prof = GetActiveProfile();
            if (pts == null || prof == null || e.Button != MouseButtons.Left)
                return;

            float hitR = 10f * DpiScaler.GetControlScale(this);
            float hitR2 = hitR * hitR;
            Rectangle plot = GetPlotRect();
            for (int i = 0; i < pts.Length; i++)
            {
                PointF p = PointToScreen(pts[i], plot);
                float dx = e.X - p.X;
                float dy = e.Y - p.Y;
                if (dx * dx + dy * dy <= hitR2)
                {
                    if (prof.IsBuiltIn && BuiltInCurveDragStarted != null)
                    {
                        BuiltInCurveDragStarted(this, EventArgs.Empty);
                    }
                    CaptureUndoSnapshot();
                    _dragIndex = i;
                    _dragOriginTemp = pts[i].Temp;
                    _dragOriginPct = pts[i].Pct;
                    Invalidate();
                    break;
                }
            }
        }

        /// <summary>
        /// Applies keyboard drag modifiers when adjusting curve control points:
        /// - Shift: snap to clean 5°C / 5% grid increments
        /// - Ctrl: lock Temperature axis (pure vertical fan % adjustment)
        /// - Alt: lock Fan % axis (pure horizontal temperature adjustment)
        /// </summary>
        internal static void ApplyDragModifiers(int rawTemp, int rawPct, int originTemp, int originPct, Keys modifiers, out int outTemp, out int outPct)
        {
            outTemp = rawTemp;
            outPct = rawPct;
            if ((modifiers & Keys.Shift) != 0)
            {
                outTemp = (int)Math.Round(outTemp / 5.0) * 5;
                outPct = (int)Math.Round(outPct / 5.0) * 5;
            }
            if ((modifiers & Keys.Control) != 0)
            {
                outTemp = originTemp;
            }
            else if ((modifiers & Keys.Alt) != 0)
            {
                outPct = originPct;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            CurvePoint[] pts = GetActivePoints();
            if (pts == null)
                return;

            Rectangle plot = GetPlotRect();

            if (_dragIndex >= 0 && _dragIndex < pts.Length)
            {
                float normX = (e.X - plot.Left) / (float)plot.Width;
                float normY = (plot.Bottom - e.Y) / (float)plot.Height;

                int rawTemp = (int)Math.Round(MIN_TEMP + normX * (MAX_TEMP - MIN_TEMP));
                int rawPct = (int)Math.Round(normY * 100f);

                int newTemp;
                int newPct;
                ApplyDragModifiers(rawTemp, rawPct, _dragOriginTemp, _dragOriginPct, Control.ModifierKeys, out newTemp, out newPct);

                int minT = (_dragIndex == 0) ? MIN_TEMP : pts[_dragIndex - 1].Temp + 2;
                int maxT = (_dragIndex == pts.Length - 1) ? MAX_TEMP : pts[_dragIndex + 1].Temp - 2;

                newTemp = Math.Max(minT, Math.Min(maxT, newTemp));
                newPct = Math.Max(0, Math.Min(100, newPct));

                pts[_dragIndex] = new CurvePoint(newTemp, newPct);
                Invalidate();
                return;
            }

            float hitR = 10f * DpiScaler.GetControlScale(this);
            float hitR2 = hitR * hitR;
            int found = -1;
            for (int i = 0; i < pts.Length; i++)
            {
                PointF p = PointToScreen(pts[i], plot);
                float dx = e.X - p.X;
                float dy = e.Y - p.Y;
                if (dx * dx + dy * dy <= hitR2)
                {
                    found = i;
                    break;
                }
            }
            if (found != _hoverIndex)
            {
                _hoverIndex = found;
                Cursor = _hoverIndex >= 0 ? Cursors.Hand : Cursors.Cross;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragIndex >= 0)
            {
                _dragIndex = -1;
                Invalidate();
                if (CurveModified != null)
                    CurveModified(this, EventArgs.Empty);
            }
        }

        private List<PointF> BuildScreenPolyline(CurvePoint[] pts, Rectangle plot)
        {
            List<PointF> list = new List<PointF>();
            list.Add(PointToScreen(new CurvePoint(MIN_TEMP, pts[0].Pct), plot));
            for (int i = 0; i < pts.Length; i++)
                list.Add(PointToScreen(pts[i], plot));
            list.Add(PointToScreen(new CurvePoint(MAX_TEMP, pts[pts.Length - 1].Pct), plot));
            return list;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            ThemePalette pal = ThemePalette.ResolveFromFlags(IsDarkMode, IsRadeonTheme, IsAfterburnerTheme, IsXmasTheme, IsStandbyOledTheme);
            Color bg = pal.CanvasBg;
            Color gridColor = pal.CanvasGrid;
            Color labelColor = pal.IsHighContrast ? SystemColors.WindowText : (IsStandbyOledTheme
                ? Color.FromArgb(0x8E, 0x8E, 0x93)
                : (IsXmasTheme
                    ? Color.FromArgb(0x18, 0x18, 0x1B)
                    : (IsAfterburnerTheme
                        ? Color.FromArgb(0x8A, 0x96, 0xA8)
                        : (IsRadeonTheme
                            ? Color.FromArgb(0xD6, 0xA8, 0xB4)
                            : (IsDarkMode ? Color.FromArgb(0x94, 0x99, 0xB0) : Color.FromArgb(0x47, 0x55, 0x69))))));

            Color apuColor = IsStandbyOledTheme
                ? Color.FromArgb(0xFF, 0x55, 0x22)
                : (IsXmasTheme
                    ? Color.FromArgb(0xDC, 0x26, 0x26)
                    : (IsAfterburnerTheme
                        ? Color.FromArgb(0x00, 0xE6, 0x76)
                        : (IsRadeonTheme
                            ? Color.FromArgb(0xF4, 0x3F, 0x5E)
                            : (IsDarkMode ? Color.FromArgb(0x89, 0xB4, 0xFA) : Color.FromArgb(0x25, 0x63, 0xEB)))));
            Color sysColor = IsStandbyOledTheme
                ? Color.FromArgb(0xE4, 0xE4, 0xE7)
                : (IsXmasTheme
                    ? Color.FromArgb(0x18, 0x18, 0x1B)
                    : (IsAfterburnerTheme
                        ? Color.FromArgb(0x00, 0xE5, 0xFF)
                        : (IsRadeonTheme
                            ? Color.FromArgb(0xFB, 0x92, 0x3C)
                            : (IsDarkMode ? Color.FromArgb(0x2D, 0xD4, 0xBF) : Color.FromArgb(0x0D, 0x94, 0x88)))));

            Color primaryColor = _editFanId >= 3 ? ActiveExtraColor : (_editFanId == 2 ? sysColor : apuColor);
            Color secondaryColor = _editFanId >= 3 ? sysColor : (_editFanId == 2 ? apuColor : sysColor);

            Color fillTop = Color.FromArgb(IsStandbyOledTheme ? 48 : (IsXmasTheme ? 38 : (IsDarkMode ? 65 : 45)), primaryColor.R, primaryColor.G, primaryColor.B);
            Color fillBot = Color.FromArgb(5, primaryColor.R, primaryColor.G, primaryColor.B);
            Color liveColor = IsStandbyOledTheme
                ? Color.FromArgb(0xFF, 0x55, 0x22)
                : (IsXmasTheme
                    ? Color.FromArgb(0xDC, 0x26, 0x26)
                    : (IsAfterburnerTheme
                        ? Color.FromArgb(0xFF, 0x91, 0x00)
                        : (IsRadeonTheme
                            ? Color.FromArgb(0xFA, 0xCC, 0x15)
                            : (IsDarkMode ? Color.FromArgb(0xA6, 0xE3, 0xA1) : Color.FromArgb(0x16, 0xA3, 0x4A)))));

            g.Clear(bg);
            Rectangle plot = GetPlotRect();
            if (IsXmasTheme && plot.Width > 120 && plot.Height > 80)
            {
                // Subtle decorative holiday snowflakes watermarked in the upper canvas corners
                Win11VisualStyle.DrawSnowflake(g, plot.Right - 36f, plot.Top + 34f, 22f, Color.FromArgb(24, 0xDC, 0x26, 0x26), 1.5f);
                Win11VisualStyle.DrawSnowflake(g, plot.Right - 76f, plot.Top + 56f, 11f, Color.FromArgb(20, 0x18, 0x18, 0x1B), 1.1f);
            }

            using (Brush lblBrush = new SolidBrush(labelColor))
            using (Pen gridPen = new Pen(gridColor, 1f))
            {
                for (int pct = 0; pct <= 100; pct += 25)
                {
                    float y = plot.Bottom - (pct / 100f) * plot.Height;
                    g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
                    string yStr = pct + "%";
                    SizeF sz = g.MeasureString(yStr, AxisFont);
                    g.DrawString(yStr, AxisFont, lblBrush, plot.Left - sz.Width - 3, y - sz.Height / 2);
                }

                for (int t = 30; t <= 90; t += 15)
                {
                    float x = plot.Left + ((float)(t - MIN_TEMP) / (MAX_TEMP - MIN_TEMP)) * plot.Width;
                    g.DrawLine(gridPen, x, plot.Top, x, plot.Bottom);
                    string xStr = TelemetrySessionStats.ToDisplayTemp(t, UseFahrenheit) + TelemetrySessionStats.TempUnit(UseFahrenheit);
                    SizeF sz = g.MeasureString(xStr, AxisFont);
                    g.DrawString(xStr, AxisFont, lblBrush, x - sz.Width / 2, plot.Bottom + 3);
                }
            }

            // Safety Zone 1: >=90°C Emergency Thermal Override danger band (forces 100% fan)
            if (!pal.IsHighContrast)
            {
                float x90 = plot.Left + ((float)(90 - MIN_TEMP) / (MAX_TEMP - MIN_TEMP)) * plot.Width;
                RectangleF dangerRect = new RectangleF(x90, plot.Top, Math.Max(2f, plot.Right - x90), plot.Height);
                Color dangerCol = Color.FromArgb(IsDarkMode ? 34 : 24, 0xEF, 0x44, 0x44);
                using (SolidBrush dangerBr = new SolidBrush(dangerCol))
                {
                    g.FillRectangle(dangerBr, dangerRect);
                }
                using (Pen dangerPen = new Pen(Color.FromArgb(IsDarkMode ? 130 : 120, 0xEF, 0x44, 0x44), 1f))
                {
                    dangerPen.DashStyle = DashStyle.Dot;
                    g.DrawLine(dangerPen, x90, plot.Top, x90, plot.Bottom);
                }
                using (SolidBrush dTxt = new SolidBrush(Color.FromArgb(IsDarkMode ? 190 : 185, 0xEF, 0x44, 0x44)))
                {
                    string maxTag = TelemetrySessionStats.ToDisplayTemp(90, UseFahrenheit) + TelemetrySessionStats.TempUnit(UseFahrenheit) + " MAX";
                    SizeF mSz = g.MeasureString(maxTag, AxisFont);
                    g.DrawString(maxTag, AxisFont, dTxt, Math.Min(plot.Right - mSz.Width - 2, x90 + 3), plot.Top + 2);
                }

                // Safety Zone 2: Calibrated Anti-Stall Minimum Spin Floor band
                int minFloorBand = FanCurveProfile.GetMinSpinPct(_editFanId);
                if (minFloorBand > 0 && minFloorBand < 60)
                {
                    float yFloor = plot.Bottom - (minFloorBand / 100f) * plot.Height;
                    using (SolidBrush floorBr = new SolidBrush(Color.FromArgb(IsDarkMode ? 18 : 14, 0xF5, 0x9E, 0x0B)))
                    {
                        g.FillRectangle(floorBr, plot.Left, yFloor, plot.Width, plot.Bottom - yFloor);
                    }
                    using (Pen floorPen = new Pen(Color.FromArgb(IsDarkMode ? 115 : 105, 0xF5, 0x9E, 0x0B), 1f))
                    {
                        floorPen.DashStyle = DashStyle.Dash;
                        g.DrawLine(floorPen, plot.Left, yFloor, plot.Right, yFloor);
                    }
                    using (SolidBrush fTxt = new SolidBrush(Color.FromArgb(IsDarkMode ? 175 : 165, 0xD9, 0x77, 0x06)))
                    {
                        string floorLabel = string.Format("Anti-Stall Floor {0}%", minFloorBand);
                        g.DrawString(floorLabel, AxisFont, fTxt, plot.Left + 4, yFloor - 13);
                    }
                }

                // Safety Zone 3: Acoustic Resonance Avoid Bands (if configured)
                if (ActiveAvoidBands != null && ActiveAvoidBands.Length > 0)
                {
                    for (int bi = 0; bi < ActiveAvoidBands.Length; bi++)
                    {
                        AcousticAvoidBand band = ActiveAvoidBands[bi];
                        if (band.MinPct < 10 || band.MaxPct > 95 || band.MinPct >= band.MaxPct) continue;
                        float yTopBand = plot.Bottom - (band.MaxPct / 100f) * plot.Height;
                        float yBotBand = plot.Bottom - (band.MinPct / 100f) * plot.Height;
                        using (SolidBrush avoidBr = new SolidBrush(Color.FromArgb(IsDarkMode ? 28 : 22, 0xA8, 0x55, 0xF7)))
                        {
                            g.FillRectangle(avoidBr, plot.Left, yTopBand, plot.Width, Math.Max(2f, yBotBand - yTopBand));
                        }
                        using (Pen avoidPen = new Pen(Color.FromArgb(IsDarkMode ? 120 : 110, 0xA8, 0x55, 0xF7), 1f))
                        {
                            avoidPen.DashStyle = DashStyle.Dot;
                            g.DrawLine(avoidPen, plot.Left, yTopBand, plot.Right, yTopBand);
                            g.DrawLine(avoidPen, plot.Left, yBotBand, plot.Right, yBotBand);
                        }
                        using (SolidBrush aTxt = new SolidBrush(Color.FromArgb(IsDarkMode ? 190 : 175, 0xA8, 0x55, 0xF7)))
                        {
                            g.DrawString(string.Format("Avoid {0}–{1}%", band.MinPct, band.MaxPct), AxisFont, aTxt, plot.Left + 4, yTopBand + 1);
                        }
                    }
                }

                // Safety Zone 4: Per-Fan Soft Max Ceiling (clamped >= calibrated anti-stall floor; bypassed at >=90°C emergency tripwire)
                if (ActiveSoftMaxPct >= 30 && ActiveSoftMaxPct < 100)
                {
                    int effectiveSoftMax = (minFloorBand >= FanCurveProfile.MIN_CALIBRATED_FLOOR_PCT && minFloorBand <= 50)
                        ? Math.Max(ActiveSoftMaxPct, minFloorBand)
                        : ActiveSoftMaxPct;
                    float yCap = plot.Bottom - (effectiveSoftMax / 100f) * plot.Height;
                    using (Pen capPen = new Pen(Color.FromArgb(IsDarkMode ? 150 : 135, 0x38, 0xBD, 0xF8), 1.2f))
                    {
                        capPen.DashStyle = DashStyle.DashDot;
                        g.DrawLine(capPen, plot.Left, yCap, plot.Right, yCap);
                    }
                    using (SolidBrush cTxt = new SolidBrush(Color.FromArgb(IsDarkMode ? 195 : 175, 0x02, 0x84, 0xC7)))
                    {
                        string capLabel = (effectiveSoftMax > ActiveSoftMaxPct)
                            ? string.Format("Soft Max {0}% (floor-clamped, 90°C exempt)", effectiveSoftMax)
                            : string.Format("Soft Max {0}% (90°C exempt)", effectiveSoftMax);
                        g.DrawString(capLabel, AxisFont, cTxt, plot.Left + 4, Math.Max(plot.Top + 2, yCap - 13));
                    }
                }
            }

            // Secondary (background) fan curve as dashed reference line
            CurvePoint[] secPts = ShowSecondaryCurve ? GetSecondaryPoints() : null;
            if (secPts != null && secPts.Length > 0)
            {
                List<PointF> secLine = BuildScreenPolyline(secPts, plot);
                using (Pen secPen = new Pen(Color.FromArgb(110, secondaryColor.R, secondaryColor.G, secondaryColor.B), 1.5f))
                {
                    secPen.DashStyle = DashStyle.Dash;
                    g.DrawLines(secPen, secLine.ToArray());
                }
            }

            // Primary (active editable) fan curve
            CurvePoint[] activePts = GetActivePoints();
            if (activePts != null && activePts.Length > 0)
            {
                List<PointF> pts = BuildScreenPolyline(activePts, plot);

                using (GraphicsPath areaPath = new GraphicsPath())
                {
                    areaPath.AddLines(pts.ToArray());
                    areaPath.AddLine(pts[pts.Count - 1].X, plot.Bottom, pts[0].X, plot.Bottom);
                    areaPath.CloseFigure();
                    using (LinearGradientBrush areaBrush = new LinearGradientBrush(
                        new Point(plot.Left, plot.Top),
                        new Point(plot.Left, plot.Bottom),
                        fillTop, fillBot))
                    {
                        g.FillPath(areaBrush, areaPath);
                    }
                }

                using (Pen curvePen = new Pen(primaryColor, 2.25f))
                {
                    g.DrawLines(curvePen, pts.ToArray());
                }

                // Live Temperature vertical marker + operating point on curve (using calibrated minSpinFloor)
                int activeTemp = _editFanId >= 3 ? CurrentExtraTemp : (_editFanId == 2 ? CurrentSysTemp : CurrentApuTemp);
                int clampedTemp = Math.Max(MIN_TEMP, Math.Min(MAX_TEMP, activeTemp));
                int minFloor = FanCurveProfile.GetMinSpinPct(_editFanId);
                int evalPct = FanCurveProfile.EvaluateCurve(activePts, activeTemp, minFloor);
                PointF livePt = PointToScreen(new CurvePoint(clampedTemp, evalPct), plot);

                using (Pen liveDash = new Pen(Color.FromArgb(140, liveColor.R, liveColor.G, liveColor.B), 1.2f))
                {
                    liveDash.DashStyle = DashStyle.Dot;
                    g.DrawLine(liveDash, livePt.X, plot.Top, livePt.X, plot.Bottom);
                }
                using (Brush liveBrush = new SolidBrush(liveColor))
                {
                    g.FillEllipse(liveBrush, livePt.X - 3.5f, livePt.Y - 3.5f, 7f, 7f);
                }

                // Live operating badge: Source Temp • Target Duty % • Live RPM (hidden while dragging/hovering a control point)
                if (_dragIndex < 0 && _hoverIndex < 0)
                {
                    int liveRpm = _editFanId >= 3 ? (ActiveExtraHasTach ? CurrentExtraRpm : 0) : (_editFanId == 2 ? CurrentFan2Rpm : CurrentFan1Rpm);
                    string srcTag = _editFanId >= 3
                        ? (string.IsNullOrEmpty(CurrentExtraSource) ? "Storage" : CurrentExtraSource)
                        : (_editFanId == 2
                            ? (string.IsNullOrEmpty(CurrentSysSource) ? "Sys" : CurrentSysSource)
                            : (string.IsNullOrEmpty(CurrentApuSource) ? "CPU" : CurrentApuSource));
                    string tempTxt = string.Format("{0} {1}{2}",
                        srcTag,
                        TelemetrySessionStats.ToDisplayTemp(activeTemp, UseFahrenheit),
                        TelemetrySessionStats.TempUnit(UseFahrenheit));
                    string badgeTxt = (_editFanId >= 3 && !ActiveExtraHasTach)
                        ? string.Format("{0} • {1}% (PWM-Only)", tempTxt, evalPct)
                        : (liveRpm > 0
                            ? string.Format("{0} • {1}% • {2} RPM", tempTxt, evalPct, liveRpm)
                            : string.Format("{0} • {1}%", tempTxt, evalPct));

                    SizeF bSz = g.MeasureString(badgeTxt, PointTipFont);
                    float bw = bSz.Width + 10f;
                    float bh = bSz.Height + 4f;
                    float bx = Math.Max(plot.Left + 2f, Math.Min(plot.Right - bw - 2f, livePt.X - bw / 2f));
                    float by = livePt.Y - bh - 9f;
                    if (by < plot.Top + 2f) by = livePt.Y + 9f;

                    Color badgeBg = IsDarkMode ? Color.FromArgb(232, 0x18, 0x18, 0x25) : Color.FromArgb(242, 0xFF, 0xFF, 0xFF);
                    Rectangle bRect = new Rectangle((int)Math.Round(bx), (int)Math.Round(by), (int)Math.Round(bw), (int)Math.Round(bh));
                    using (Brush bFill = new SolidBrush(badgeBg))
                    using (Brush bText = new SolidBrush(liveColor))
                    {
                        Win11VisualStyle.FillRoundedRect(g, bFill, bRect, 4);
                        Win11VisualStyle.DrawRoundedCardBorder(g, bRect, Color.FromArgb(210, liveColor.R, liveColor.G, liveColor.B), 4, 1.2f);
                        g.DrawString(badgeTxt, PointTipFont, bText, bx + 5f, by + 2f);
                    }
                }

                // Active drag alignment crosshair guides to axes
                if (_dragIndex >= 0 && _dragIndex < activePts.Length)
                {
                    PointF dp = PointToScreen(activePts[_dragIndex], plot);
                    using (Pen guidePen = new Pen(Color.FromArgb(145, primaryColor), 1f))
                    {
                        guidePen.DashStyle = DashStyle.Dash;
                        g.DrawLine(guidePen, plot.Left, dp.Y, plot.Right, dp.Y);
                        g.DrawLine(guidePen, dp.X, plot.Top, dp.X, plot.Bottom);
                    }
                }

                // Draggable control points
                int maxRpm = (_editFanId >= 3 && !ActiveExtraHasTach) ? 0 : FanCurveProfile.GetMaxRpm(_editFanId);
                for (int i = 0; i < activePts.Length; i++)
                {
                    PointF p = PointToScreen(activePts[i], plot);
                    bool activePt = (i == _dragIndex || i == _hoverIndex || (Focused && i == _selectedIndex));
                    float r = activePt ? 6f : 4.5f;

                    using (Brush ptBg = new SolidBrush(IsDarkMode ? Color.Black : Color.White))
                    using (Pen ptPen = new Pen(activePt ? Color.FromArgb(0xF9, 0xE2, 0xAF) : primaryColor, 2.2f))
                    {
                        g.FillEllipse(ptBg, p.X - r, p.Y - r, r * 2, r * 2);
                        g.DrawEllipse(ptPen, p.X - r, p.Y - r, r * 2, r * 2);
                    }

                    if (activePt)
                    {
                        string priShort = UseCpuFanLabel ? "CPU" : "APU";
                        string secShort = !string.IsNullOrEmpty(SecondaryFanLabel) ? SecondaryFanLabel : "Sys";
                        string fanTag = _editFanId >= 3
                            ? (string.IsNullOrEmpty(ActiveExtraFanLabel) ? ("Fan " + _editFanId) : ActiveExtraFanLabel)
                            : (_editFanId == 2 ? secShort : priShort);
                        int estRpm = (maxRpm > 0 && activePts[i].Pct > 0) ? (int)Math.Round((activePts[i].Pct / 100.0) * maxRpm) : 0;
                        string rpmPart = estRpm > 0 ? string.Format(" (~{0} RPM)", estRpm) : "";
                        string axisTag = "";
                        if (i == _dragIndex)
                        {
                            if ((Control.ModifierKeys & Keys.Control) != 0) axisTag = " [°C Locked]";
                            else if ((Control.ModifierKeys & Keys.Alt) != 0) axisTag = " [% Locked]";
                            else if ((Control.ModifierKeys & Keys.Shift) != 0) axisTag = " [5x Snap]";
                        }
                        string tip = string.Format("{0}: {1}{2} → {3}%{4}{5}",
                            fanTag,
                            TelemetrySessionStats.ToDisplayTemp(activePts[i].Temp, UseFahrenheit),
                            TelemetrySessionStats.TempUnit(UseFahrenheit),
                            activePts[i].Pct,
                            rpmPart,
                            axisTag);
                        SizeF sz = g.MeasureString(tip, PointTipFont);
                        int tw = (int)Math.Ceiling(sz.Width) + 10;
                        int th = (int)Math.Ceiling(sz.Height) + 4;
                        int bx = Math.Max(plot.Left + 2, Math.Min(plot.Right - tw - 2, (int)Math.Round(p.X - tw / 2f)));
                        int by = (int)Math.Round(p.Y - th - 10f);
                        if (by < plot.Top + 2) by = (int)Math.Round(p.Y + 10f);
                        Rectangle tipRect = new Rectangle(bx, by, tw, th);
                        Color tipBg = IsDarkMode ? Color.FromArgb(238, 0x14, 0x16, 0x22) : Color.FromArgb(245, 0xFF, 0xFF, 0xFF);
                        using (Brush bBg = new SolidBrush(tipBg))
                        using (Brush bFg = new SolidBrush(IsDarkMode ? Color.White : Color.Black))
                        {
                            Win11VisualStyle.FillRoundedRect(g, bBg, tipRect, 4);
                            Win11VisualStyle.DrawRoundedCardBorder(g, tipRect, primaryColor, 4, 1.2f);
                            g.DrawString(tip, PointTipFont, bFg, bx + 5, by + 2);
                        }
                    }
                }
            }

            // Inline Curve Legend (top-left of plot) so primary vs dashed secondary reference curve is unmistakable
            if (plot.Width > 220)
            {
                string priName = UseCpuFanLabel ? "CPU Fan" : "APU Fan";
                string secName = !string.IsNullOrEmpty(SecondaryFanLabel) ? SecondaryFanLabel : "Sys Fan";
                string priLabel = _editFanId >= 3
                    ? string.Format("{0} (Editing)", string.IsNullOrEmpty(ActiveExtraFanLabel) ? ("Fan " + _editFanId) : ActiveExtraFanLabel)
                    : (_editFanId == 2 ? (secName + " (Editing)") : (priName + " (Editing)"));
                string secLabel = _editFanId >= 3
                    ? (secName + " (Ref)")
                    : (_editFanId == 2 ? (priName + " (Ref)") : (secName + " (Ref)"));
                bool hasSec = (secPts != null && secPts.Length > 0);

                float legSc = DpiScaler.GetControlScale(this);
                Size priSz = TextRenderer.MeasureText(g, priLabel, AxisFont, Size.Empty, TextFormatFlags.NoPadding);
                Size secSz = hasSec ? TextRenderer.MeasureText(g, secLabel, AxisFont, Size.Empty, TextFormatFlags.NoPadding) : Size.Empty;
                int lineW = DpiScaler.Scale(12, legSc);
                int padL = DpiScaler.Scale(7, legSc);
                int gapL = DpiScaler.Scale(10, legSc);
                int legW = padL + lineW + DpiScaler.Scale(6, legSc) + priSz.Width + (hasSec ? (gapL + lineW + DpiScaler.Scale(6, legSc) + secSz.Width) : 0) + padL;
                int legH = Math.Max(DpiScaler.Scale(18, legSc), Math.Max(priSz.Height, secSz.Height) + DpiScaler.Scale(5, legSc));
                Rectangle legRect = new Rectangle(plot.Left + DpiScaler.Scale(6, legSc), plot.Top + DpiScaler.Scale(4, legSc), legW, legH);
                Color legBg = pal.IsHighContrast
                    ? SystemColors.Window
                    : Color.FromArgb(IsDarkMode ? 210 : 228, bg);
                using (SolidBrush legBr = new SolidBrush(legBg))
                {
                    Win11VisualStyle.FillRoundedRect(g, legBr, legRect, 4);
                }
                Win11VisualStyle.DrawRoundedCardBorder(g, legRect, gridColor, 4, 1f);

                int lx = legRect.X + padL;
                int ly = legRect.Y + legH / 2;
                using (Pen priPen = new Pen(primaryColor, 2.2f))
                {
                    g.DrawLine(priPen, lx, ly, lx + lineW, ly);
                }
                Rectangle priTxtRect = new Rectangle(lx + lineW + DpiScaler.Scale(4, legSc), legRect.Y, priSz.Width + 2, legH);
                TextRenderer.DrawText(g, priLabel, AxisFont, priTxtRect, pal.IsHighContrast ? SystemColors.WindowText : pal.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                if (hasSec)
                {
                    int sx = priTxtRect.Right + gapL;
                    using (Pen secLegPen = new Pen(secondaryColor, 1.6f))
                    {
                        secLegPen.DashStyle = DashStyle.Dash;
                        g.DrawLine(secLegPen, sx, ly, sx + lineW, ly);
                    }
                    Rectangle secTxtRect = new Rectangle(sx + lineW + DpiScaler.Scale(4, legSc), legRect.Y, secSz.Width + 2, legH);
                    TextRenderer.DrawText(g, secLabel, AxisFont, secTxtRect, labelColor,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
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
    }
}
