using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MiniFanControl
{
    /// <summary>
    /// Zero-dependency native PerMonitorV2 High-DPI awareness and deterministic 96-DPI-baseline
    /// scaling engine for Windows 10/11 (100%–250%+ / 4K displays).
    /// Compatible with both .NET Framework 4.8 (csc.exe) and .NET 10.0-windows.
    /// </summary>
    public static class DpiScaler
    {
        public const int BASE_DPI = 96;
        private const int WM_DPICHANGED = 0x02E0;
        private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);
        private const int PROCESS_PER_MONITOR_DPI_AWARE = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        private static extern IntPtr GetThreadDpiAwarenessContext();

        [DllImport("user32.dll")]
        private static extern bool AreDpiAwarenessContextsEqual(IntPtr dpiContextA, IntPtr dpiContextB);

        [DllImport("shcore.dll")]
        private static extern int SetProcessDpiAwareness(int awareness);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

        private static bool _awarenessInitialized = false;
        private static bool _perMonitorV2Enabled = false;

        public static bool IsPerMonitorV2Enabled { get { return _perMonitorV2Enabled; } }

        /// <summary>
        /// Activates native PerMonitorV2 DPI awareness before any WinForms window is created.
        /// Falls back gracefully to PerMonitor (Win 8.1) or System DPI (Win 7) on older OS builds.
        /// </summary>
        public static bool EnablePerMonitorV2Awareness()
        {
            if (_awarenessInitialized) return _perMonitorV2Enabled;
            _awarenessInitialized = true;
            try
            {
                if (SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
                {
                    _perMonitorV2Enabled = true;
                    return true;
                }
                // If already configured by app.manifest, verify whether PerMonitorV2 is genuinely active
                // rather than assuming E_ACCESSDENIED means PMv2 on older pre-1703 Windows builds.
                IntPtr currentCtx = GetThreadDpiAwarenessContext();
                if (currentCtx != IntPtr.Zero && AreDpiAwarenessContextsEqual(currentCtx, DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
                {
                    _perMonitorV2Enabled = true;
                    return true;
                }
            }
            catch { }

            try
            {
                SetProcessDpiAwareness(PROCESS_PER_MONITOR_DPI_AWARE);
                return _perMonitorV2Enabled;
            }
            catch { }

            try
            {
                SetProcessDPIAware();
            }
            catch { }
            return _perMonitorV2Enabled;
        }

        public static int ClampDpi(int dpi)
        {
            if (dpi < 96) return 96;
            if (dpi > 384) return 384;
            return dpi;
        }

        public static int GetSystemDpi()
        {
            try
            {
                uint d = GetDpiForSystem();
                if (d >= 96 && d <= 384) return (int)d;
            }
            catch { }
            return BASE_DPI;
        }

        public static int GetWindowDpi(IntPtr hwnd)
        {
            if (hwnd != IntPtr.Zero)
            {
                try
                {
                    uint d = GetDpiForWindow(hwnd);
                    if (d >= 96 && d <= 384) return (int)d;
                }
                catch { }
            }
            return GetSystemDpi();
        }

        public static int Scale(int logicalPx, float scale)
        {
            if (Math.Abs(scale - 1.0f) < 0.001f) return logicalPx;
            return (int)Math.Round(logicalPx * scale);
        }

        public static float ScaleF(float logicalPx, float scale)
        {
            if (Math.Abs(scale - 1.0f) < 0.001f) return logicalPx;
            return logicalPx * scale;
        }

        public static Size ScaleSize(Size s, float scale)
        {
            if (s == Size.Empty || Math.Abs(scale - 1.0f) < 0.001f) return s;
            return new Size(
                s.Width > 0 ? Math.Max(1, Scale(s.Width, scale)) : 0,
                s.Height > 0 ? Math.Max(1, Scale(s.Height, scale)) : 0);
        }

        public static Point ScalePoint(Point p, float scale)
        {
            if (Math.Abs(scale - 1.0f) < 0.001f) return p;
            return new Point(Scale(p.X, scale), Scale(p.Y, scale));
        }

        public static Padding ScalePadding(Padding p, float scale)
        {
            if (p == Padding.Empty || Math.Abs(scale - 1.0f) < 0.001f) return p;
            return new Padding(
                Scale(p.Left, scale),
                Scale(p.Top, scale),
                Scale(p.Right, scale),
                Scale(p.Bottom, scale));
        }

        /// <summary>
        /// Computes the initial 96-DPI logical ClientSize for a resizable top-level window so that,
        /// once scaled by the active monitor DPI (e.g. 1.75x on 4K or 1.25x-1.5x on 1440p), the
        /// resulting outer window fits cleanly inside the monitor's WorkingArea without clipping
        /// bottom controls (Options / Status / Buttons) behind the taskbar.
        /// </summary>
        public static Size ComputeInitialLogicalClientSize(
            int idealLogicalW,
            int idealLogicalH,
            int minLogicalW,
            int minLogicalH,
            int minNoScrollLogicalH,
            int scrollBarLogicalW,
            Rectangle physicalWorkingArea,
            float monitorScale,
            int frameBorderLogicalW = 24,
            int titleBarLogicalH = 44)
        {
            float s = (monitorScale >= 1.0f && monitorScale <= 4.0f) ? monitorScale : 1.0f;
            int availLogicalW = physicalWorkingArea.Width > 0
                ? (int)Math.Floor(physicalWorkingArea.Width / s)
                : Math.Max(idealLogicalW + frameBorderLogicalW, 1280);
            int availLogicalH = physicalWorkingArea.Height > 0
                ? (int)Math.Floor(physicalWorkingArea.Height / s)
                : Math.Max(idealLogicalH + titleBarLogicalH, 1024);

            int desiredH = Math.Min(idealLogicalH, Math.Max(minLogicalH, availLogicalH - titleBarLogicalH));
            int extraScrollW = (desiredH < minNoScrollLogicalH) ? (Math.Max(0, scrollBarLogicalW) + 4) : 0;
            int desiredW = Math.Min(idealLogicalW + extraScrollW, Math.Max(minLogicalW, availLogicalW - frameBorderLogicalW));
            return new Size(desiredW, desiredH);
        }

        /// <summary>
        /// Clamps a DPI-scaled ClientSize so the outer window (ClientSize + non-client frame)
        /// stays completely inside the target monitor's WorkingArea on High-DPI displays.
        /// </summary>
        public static Size ClampScaledClientSizeToWorkingArea(
            Size scaledClientSize,
            Size nonClientFrameSize,
            Rectangle workingArea,
            int minClientW = 320,
            int minClientH = 240)
        {
            if (workingArea.Width <= 0 || workingArea.Height <= 0)
                return scaledClientSize;
            int ncW = Math.Max(0, nonClientFrameSize.Width);
            int ncH = Math.Max(0, nonClientFrameSize.Height);
            int maxClientW = Math.Max(minClientW, workingArea.Width - ncW - 8);
            int maxClientH = Math.Max(minClientH, workingArea.Height - ncH - 8);
            return new Size(
                Math.Min(scaledClientSize.Width, maxClientW),
                Math.Min(scaledClientSize.Height, maxClientH));
        }

        private sealed class ControlBaseline
        {
            public Point Location;
            public Size Size;
            public Padding Padding;
            public Padding Margin;
            public Size MinimumSize;
            public Size MaximumSize;
            public bool AutoSize;
            public float FontSizePt;
        }

        private sealed class FormDpiState
        {
            public readonly Form Form;
            public readonly Action<float> OnScaleChanged;
            public readonly Dictionary<Control, ControlBaseline> Baselines = new Dictionary<Control, ControlBaseline>();
            public Size FormClientSize96;
            public Size FormMinSize96;
            public Size FormMaxSize96;
            public int CurrentDpi = BASE_DPI;
            public int SimulatedDpiOverride = 0;
            public bool BaselineCaptured = false;
            public bool IsApplying = false;
            public PerMonitorNativeWindow NativeHook;

            public FormDpiState(Form form, Action<float> onScaleChanged)
            {
                Form = form;
                OnScaleChanged = onScaleChanged;
            }
        }

        private sealed class PerMonitorNativeWindow : NativeWindow
        {
            private readonly FormDpiState _state;

            public PerMonitorNativeWindow(FormDpiState state)
            {
                _state = state;
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_DPICHANGED && !_state.IsApplying)
                {
                    int newDpi = ClampDpi((int)(m.WParam.ToInt64() & 0xFFFF));
                    Rectangle? suggested = null;
                    if (m.LParam != IntPtr.Zero)
                    {
                        try
                        {
                            RECT r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                            int w = r.Right - r.Left;
                            int h = r.Bottom - r.Top;
                            if (w > 100 && h > 80)
                                suggested = new Rectangle(r.Left, r.Top, w, h);
                        }
                        catch { }
                    }
                    ApplyStateDpi(_state, newDpi, suggested, true);
                    m.Result = IntPtr.Zero;
                    return;
                }
                base.WndProc(ref m);
            }
        }

        private static readonly object _statesLock = new object();
        private static readonly Dictionary<Form, FormDpiState> _formStates = new Dictionary<Form, FormDpiState>();

        /// <summary>
        /// Returns the effective DPI for a control (checking any attached PerMonitorV2 form state
        /// or simulated test DPI first, then native GetDpiForWindow).
        /// </summary>
        public static int GetControlDpi(Control ctrl)
        {
            if (ctrl == null) return BASE_DPI;

            Form top = ctrl as Form;
            if (top == null)
            {
                try { top = ctrl.FindForm(); } catch { top = null; }
            }
            if (top != null)
            {
                lock (_statesLock)
                {
                    FormDpiState st;
                    if (_formStates.TryGetValue(top, out st))
                    {
                        if (st.SimulatedDpiOverride >= 96) return st.SimulatedDpiOverride;
                        if (st.CurrentDpi >= 96) return st.CurrentDpi;
                    }
                }
            }

            if (ctrl.IsHandleCreated)
                return GetWindowDpi(ctrl.Handle);
            if (top != null && top.IsHandleCreated)
                return GetWindowDpi(top.Handle);
            return BASE_DPI;
        }

        public static float GetControlScale(Control ctrl)
        {
            return GetControlDpi(ctrl) / (float)BASE_DPI;
        }

        /// <summary>
        /// Attaches PerMonitorV2 automatic DPI scaling (initial monitor DPI + live WM_DPICHANGED
        /// monitor-move rescaling) to a WinForms Form whose controls were built in 96-DPI logical coordinates.
        /// </summary>
        public static void Attach(Form form, Action<float> onScaleChanged = null)
        {
            if (form == null) return;
            FormDpiState state;
            lock (_statesLock)
            {
                if (_formStates.ContainsKey(form))
                    return;
                state = new FormDpiState(form, onScaleChanged);
                _formStates[form] = state;
            }

            CaptureBaseline(state);

            form.HandleCreated += (s, e) =>
            {
                try
                {
                    if (form.IsDisposed || !form.IsHandleCreated) return;
                    if (state.NativeHook == null)
                        state.NativeHook = new PerMonitorNativeWindow(state);
                    if (state.NativeHook.Handle != form.Handle)
                        state.NativeHook.AssignHandle(form.Handle);

                    int dpi = (state.SimulatedDpiOverride >= 96)
                        ? state.SimulatedDpiOverride
                        : GetWindowDpi(form.Handle);
                    ApplyStateDpi(state, dpi, null, false);
                }
                catch { }
            };

            form.HandleDestroyed += (s, e) =>
            {
                try
                {
                    if (state.NativeHook != null && state.NativeHook.Handle != IntPtr.Zero)
                        state.NativeHook.ReleaseHandle();
                }
                catch { }
            };

            form.Disposed += (s, e) =>
            {
                try
                {
                    if (state.NativeHook != null && state.NativeHook.Handle != IntPtr.Zero)
                        state.NativeHook.ReleaseHandle();
                }
                catch { }
                lock (_statesLock)
                {
                    _formStates.Remove(form);
                }
            };

            if (form.IsHandleCreated)
            {
                state.NativeHook = new PerMonitorNativeWindow(state);
                state.NativeHook.AssignHandle(form.Handle);
                int dpi = GetWindowDpi(form.Handle);
                ApplyStateDpi(state, dpi, null, false);
            }
        }

        /// <summary>
        /// Deterministically applies a target DPI (e.g. 96, 120, 144, 192) to an attached Form
        /// for automated High-DPI layout & anti-clipping verification.
        /// </summary>
        internal static float ApplyFormScaleForTest(Form form, int simulatedDpi)
        {
            if (form == null) return 1.0f;
            FormDpiState state;
            lock (_statesLock)
            {
                if (!_formStates.TryGetValue(form, out state))
                {
                    state = new FormDpiState(form, null);
                    _formStates[form] = state;
                    CaptureBaseline(state);
                }
            }
            int clamped = ClampDpi(simulatedDpi);
            state.SimulatedDpiOverride = clamped;
            ApplyStateDpi(state, clamped, null, false);
            return clamped / (float)BASE_DPI;
        }

        /// <summary>
        /// Captures 96-DPI baseline geometry for any controls added dynamically after initial Attach().
        /// </summary>
        public static void RegisterDynamicControl(Form form, Control ctrl)
        {
            if (form == null || ctrl == null) return;
            FormDpiState state;
            lock (_statesLock)
            {
                if (!_formStates.TryGetValue(form, out state))
                    return;
            }
            CaptureControlTree(state, ctrl);
        }

        private static void CaptureBaseline(FormDpiState state)
        {
            if (state.BaselineCaptured) return;
            Form f = state.Form;
            state.FormClientSize96 = f.ClientSize;
            state.FormMinSize96 = f.MinimumSize;
            state.FormMaxSize96 = f.MaximumSize;
            for (int i = 0; i < f.Controls.Count; i++)
            {
                CaptureControlTree(state, f.Controls[i]);
            }
            state.BaselineCaptured = true;
        }

        private static void CaptureControlTree(FormDpiState state, Control ctrl)
        {
            if (ctrl == null) return;
            if (!state.Baselines.ContainsKey(ctrl))
            {
                state.Baselines[ctrl] = new ControlBaseline
                {
                    Location = ctrl.Location,
                    Size = ctrl.Size,
                    Padding = ctrl.Padding,
                    Margin = ctrl.Margin,
                    MinimumSize = ctrl.MinimumSize,
                    MaximumSize = ctrl.MaximumSize,
                    AutoSize = ctrl.AutoSize,
                    FontSizePt = (ctrl.Font != null && ctrl.Font.Unit == GraphicsUnit.Point) ? ctrl.Font.Size : 0f
                };
            }
            for (int i = 0; i < ctrl.Controls.Count; i++)
            {
                CaptureControlTree(state, ctrl.Controls[i]);
            }
        }

        private static void ApplyStateDpi(FormDpiState state, int targetDpi, Rectangle? suggestedBounds, bool refreshPointFonts)
        {
            if (state == null || state.Form == null || state.Form.IsDisposed) return;
            targetDpi = ClampDpi(targetDpi);
            if (!state.BaselineCaptured) CaptureBaseline(state);

            bool dpiChanged = (targetDpi != state.CurrentDpi);
            if (!dpiChanged && !suggestedBounds.HasValue)
                return;

            float prevScale = state.CurrentDpi / (float)BASE_DPI;
            float scale = targetDpi / (float)BASE_DPI;
            state.CurrentDpi = targetDpi;

            Form f = state.Form;
            state.IsApplying = true;
            f.SuspendLayout();
            try
            {
                // Release Max/Min temporarily so ClientSize / Bounds can resize smoothly
                f.MaximumSize = Size.Empty;
                f.MinimumSize = Size.Empty;

                if (suggestedBounds.HasValue)
                {
                    f.Bounds = suggestedBounds.Value;
                }
                else
                {
                    // Preserve user-resized logical dimensions when transitioning dynamically
                    int logicalW = Math.Max(state.FormClientSize96.Width, (int)Math.Round(f.ClientSize.Width / Math.Max(0.5f, prevScale)));
                    int logicalH = Math.Max(state.FormClientSize96.Height, (int)Math.Round(f.ClientSize.Height / Math.Max(0.5f, prevScale)));
                    if (f.FormBorderStyle == FormBorderStyle.FixedDialog || f.FormBorderStyle == FormBorderStyle.FixedSingle)
                    {
                        logicalW = state.FormClientSize96.Width;
                        logicalH = state.FormClientSize96.Height;
                    }
                    Size targetClientSize = new Size(Scale(logicalW, scale), Scale(logicalH, scale));
                    if (state.SimulatedDpiOverride < BASE_DPI && f.FormBorderStyle == FormBorderStyle.Sizable)
                    {
                        try
                        {
                            Screen scr = Screen.FromControl(f);
                            Rectangle wa = (scr != null) ? scr.WorkingArea : Rectangle.Empty;
                            if (wa.Width > 0 && wa.Height > 0)
                            {
                                int ncW = f.IsHandleCreated ? Math.Max(0, f.Width - f.ClientSize.Width) : Scale(16, scale);
                                int ncH = f.IsHandleCreated ? Math.Max(0, f.Height - f.ClientSize.Height) : Scale(40, scale);
                                targetClientSize = ClampScaledClientSizeToWorkingArea(
                                    targetClientSize, new Size(ncW, ncH), wa, Scale(320, scale), Scale(240, scale));
                            }
                        }
                        catch { }
                    }
                    f.ClientSize = targetClientSize;
                }

                if (state.FormMinSize96 != Size.Empty)
                {
                    Size scaledMin = ScaleSize(state.FormMinSize96, scale);
                    if (state.SimulatedDpiOverride < BASE_DPI)
                    {
                        try
                        {
                            Screen scr = Screen.FromControl(f);
                            if (scr != null && scr.WorkingArea.Width > 0 && scr.WorkingArea.Height > 0)
                            {
                                scaledMin = new Size(
                                    Math.Min(scaledMin.Width, Math.Max(320, scr.WorkingArea.Width - 8)),
                                    Math.Min(scaledMin.Height, Math.Max(240, scr.WorkingArea.Height - 8)));
                            }
                        }
                        catch { }
                    }
                    f.MinimumSize = scaledMin;
                }
                if (state.FormMaxSize96 != Size.Empty)
                    f.MaximumSize = ScaleSize(state.FormMaxSize96, scale);

                // Keep live scaled windows inside the monitor's WorkingArea (prevents bottom controls clipping behind taskbar)
                if (state.SimulatedDpiOverride < BASE_DPI && !suggestedBounds.HasValue && f.WindowState == FormWindowState.Normal)
                {
                    try
                    {
                        Screen scr = Screen.FromControl(f);
                        if (scr != null && scr.WorkingArea.Width > 0 && scr.WorkingArea.Height > 0)
                        {
                            Rectangle wa = scr.WorkingArea;
                            int curX = f.Left;
                            int curY = f.Top;
                            if (f.StartPosition == FormStartPosition.CenterScreen && !f.Visible)
                            {
                                curX = wa.Left + Math.Max(0, (wa.Width - f.Width) / 2);
                                curY = wa.Top + Math.Max(0, (wa.Height - f.Height) / 2);
                            }
                            else
                            {
                                if (curX + f.Width > wa.Right) curX = Math.Max(wa.Left, wa.Right - f.Width);
                                if (curY + f.Height > wa.Bottom) curY = Math.Max(wa.Top, wa.Bottom - f.Height);
                                if (curX < wa.Left) curX = wa.Left;
                                if (curY < wa.Top) curY = wa.Top;
                            }
                            if (curX != f.Left || curY != f.Top)
                                f.Location = new Point(curX, curY);
                        }
                    }
                    catch { }
                }

                foreach (KeyValuePair<Control, ControlBaseline> kv in state.Baselines)
                {
                    Control c = kv.Key;
                    if (c == null || c.IsDisposed) continue;
                    ControlBaseline b = kv.Value;

                    c.MinimumSize = ScaleSize(b.MinimumSize, scale);
                    c.MaximumSize = ScaleSize(b.MaximumSize, scale);
                    c.Padding = ScalePadding(b.Padding, scale);
                    c.Margin = ScalePadding(b.Margin, scale);
                    c.Location = ScalePoint(b.Location, scale);

                    if (c is TextBoxBase)
                    {
                        // WinForms TextBoxBase.AutoSize defaults to true even for Multiline TextBoxes
                        // and never auto-sizes width; always scale TextBox dimensions explicitly.
                        Size scaledSz = ScaleSize(b.Size, scale);
                        if (((TextBoxBase)c).Multiline)
                        {
                            c.Size = scaledSz;
                        }
                        else
                        {
                            c.Width = scaledSz.Width;
                        }
                    }
                    else if (!b.AutoSize)
                    {
                        Size scaledSz = ScaleSize(b.Size, scale);
                        if (c is ComboBox)
                        {
                            // ComboBox DropDownList height is governed by font metrics; only scale width
                            c.Width = scaledSz.Width;
                        }
                        else
                        {
                            c.Size = scaledSz;
                        }
                    }

                    if (refreshPointFonts && b.FontSizePt > 0f && c.Font != null && c.Font.Unit == GraphicsUnit.Point)
                    {
                        try
                        {
                            // Force Win32 WM_SETFONT with a fresh HFONT matching the new monitor DPI
                            c.Font = new Font(c.Font.FontFamily, b.FontSizePt, c.Font.Style, GraphicsUnit.Point);
                        }
                        catch { }
                    }
                }
            }
            finally
            {
                f.ResumeLayout(true);
                state.IsApplying = false;
            }

            if (state.OnScaleChanged != null)
            {
                try { state.OnScaleChanged(scale); } catch { }
            }
            try { f.Invalidate(true); } catch { }
        }
    }
}
