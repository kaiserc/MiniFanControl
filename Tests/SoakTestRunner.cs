using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;

namespace MiniFanControl
{
    public struct SoakTestResult
    {
        public bool Passed;
        public int Iterations;
        public double ElapsedSeconds;
        public int BaselineGdiHandles;
        public int FinalGdiHandles;
        public int BaselineUserHandles;
        public int FinalUserHandles;
        public int BaselineThreads;
        public int FinalThreads;
        public double BaselineManagedMb;
        public double FinalManagedMb;
        public string FailureReason;

        public int GdiDelta { get { return FinalGdiHandles - BaselineGdiHandles; } }
        public int UserDelta { get { return FinalUserHandles - BaselineUserHandles; } }
        public int ThreadDelta { get { return FinalThreads - BaselineThreads; } }
        public double ManagedDeltaMb { get { return FinalManagedMb - BaselineManagedMb; } }
    }

    /// <summary>
    /// Zero-dependency demo-mode soak test harness asserting that GDI handles, USER handles,
    /// thread count, and managed heap stay flat across sustained telemetry, fan-control,
    /// tray-icon, and Digital Foundry graph rendering cycles.
    /// </summary>
    public static class SoakTestRunner
    {
        [DllImport("user32.dll")]
        private static extern uint GetGuiResources(IntPtr hProcess, uint uiFlags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private const uint GR_GDIOBJECTS = 0;
        private const uint GR_USEROBJECTS = 1;

        public static SoakTestResult RunDemoSoak(int durationSeconds = 10, int maxIterations = 0)
        {
            SoakTestResult res = new SoakTestResult();
            int targetSec = Math.Max(1, Math.Min(3600, durationSeconds));
            Process proc = Process.GetCurrentProcess();

            DemoBackend demo = new DemoBackend();
            FanCurveProfile[] builtIns = FanCurveProfile.CreateBuiltInProfiles();
            CurvePoint[] pts = new CurvePoint[] { new CurvePoint(40, 32), new CurvePoint(65, 55), new CurvePoint(88, 100) };
            FanCurveProfile customCurve = new FanCurveProfile("SoakCurve", false, -1, pts, pts);
            TelemetrySessionStats stats = new TelemetrySessionStats();

            using (FanControllerService svc = new FanControllerService(null, demo, builtIns, true))
            using (LivePerformanceCanvas perfCanvas = new LivePerformanceCanvas())
            using (CapFrameXOverlayForm overlay = new CapFrameXOverlayForm())
            using (Bitmap renderTarget = new Bitmap(760, 320))
            using (Graphics g = Graphics.FromImage(renderTarget))
            {
                svc.ApuProfile = customCurve;
                svc.SysProfile = customCurve;
                svc.EnableSlewRateLimiting = true;
                svc.SysIncludeDdrTemp = true;
                svc.ApuSoftMaxPct = 85;
                svc.SysSoftMaxPct = 80;
                svc.ApuAvoidBands = FanControllerService.ParseAvoidBands("42-48, 65-70");
                svc.SysAvoidBands = FanControllerService.ParseAvoidBands("38-44");
                perfCanvas.Size = new Size(760, 320);

                // Warm-up passes so JIT, font caches, and static buffers settle before baseline capture
                for (int w = 0; w < 8; w++)
                {
                    ExecuteSingleSoakTick(demo, svc, stats, perfCanvas, overlay, g, w);
                }

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                proc.Refresh();
                res.BaselineGdiHandles = (int)GetGuiResources(proc.Handle, GR_GDIOBJECTS);
                res.BaselineUserHandles = (int)GetGuiResources(proc.Handle, GR_USEROBJECTS);
                res.BaselineThreads = proc.Threads.Count;
                res.BaselineManagedMb = Math.Round(GC.GetTotalMemory(true) / (1024.0 * 1024.0), 2);

                Stopwatch sw = Stopwatch.StartNew();
                int iter = 0;
                while ((maxIterations > 0 && iter < maxIterations) || (maxIterations <= 0 && sw.Elapsed.TotalSeconds < targetSec))
                {
                    ExecuteSingleSoakTick(demo, svc, stats, perfCanvas, overlay, g, iter);
                    iter++;
                }
                sw.Stop();

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                proc.Refresh();
                res.Iterations = iter;
                res.ElapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 2);
                res.FinalGdiHandles = (int)GetGuiResources(proc.Handle, GR_GDIOBJECTS);
                res.FinalUserHandles = (int)GetGuiResources(proc.Handle, GR_USEROBJECTS);
                res.FinalThreads = proc.Threads.Count;
                res.FinalManagedMb = Math.Round(GC.GetTotalMemory(true) / (1024.0 * 1024.0), 2);
            }

            const int MAX_GDI_DELTA = 25;
            const int MAX_USER_DELTA = 15;
            const int MAX_THREAD_DELTA = 4;
            const double MAX_MANAGED_MB_DELTA = 24.0;

            bool gdiOk = res.GdiDelta <= MAX_GDI_DELTA;
            bool userOk = res.UserDelta <= MAX_USER_DELTA;
            bool threadOk = res.ThreadDelta <= MAX_THREAD_DELTA;
            bool memOk = res.ManagedDeltaMb <= MAX_MANAGED_MB_DELTA;

            res.Passed = (res.Iterations > 0) && gdiOk && userOk && threadOk && memOk;
            if (!res.Passed)
            {
                res.FailureReason = string.Format(CultureInfo.InvariantCulture,
                    "Resource leak threshold exceeded (GDI delta={0}/{1}, USER delta={2}/{3}, Threads delta={4}/{5}, ManagedMB delta={6:0.00}/{7:0.00})",
                    res.GdiDelta, MAX_GDI_DELTA,
                    res.UserDelta, MAX_USER_DELTA,
                    res.ThreadDelta, MAX_THREAD_DELTA,
                    res.ManagedDeltaMb, MAX_MANAGED_MB_DELTA);
            }
            return res;
        }

        private static void ExecuteSingleSoakTick(
            DemoBackend demo,
            FanControllerService svc,
            TelemetrySessionStats stats,
            LivePerformanceCanvas perfCanvas,
            CapFrameXOverlayForm overlay,
            Graphics g,
            int tick)
        {
            FanStatus st = demo.GetStatus();
            svc.SetInitialStatus(st);
            svc.EvaluateAndApplyFanProfiles(Math.Max(st.CpuTemp, st.GpuTemp), st.HasValidCpuTemp || st.HasValidGpuTemp);
            svc.CheckRuntimeFanStall(st);
            stats.Record(st);

            perfCanvas.UpdateStatus(st);
            perfCanvas.RenderForTest(g);

            overlay.UpdateMetrics(st, "Soak", true, "Balanced");

            IntPtr rawIconHandle;
            using (Icon icon = TrayIconRenderer.RenderHighContrastTempIcon(st.CpuTemp, (tick % 2) == 0, (tick % 3) == 0, out rawIconHandle))
            {
                if (icon != null)
                {
                    int w = icon.Width;
                    if (w < 0) return;
                }
            }
            if (rawIconHandle != IntPtr.Zero)
            {
                try { DestroyIcon(rawIconHandle); } catch { }
            }
        }
    }
}
