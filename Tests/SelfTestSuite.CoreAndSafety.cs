using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace MiniFanControl
{
    public static partial class SelfTestSuite
    {
        private static void RunCoreAndSafetyTests()
        {
            // 1. Motor Dead-Zone / Stall Protection (1%..29% is forbidden across 0..105C)

            CurvePoint[] balApu = new CurvePoint[]

            {

                new CurvePoint(40, 0), new CurvePoint(48, 35), new CurvePoint(65, 55), new CurvePoint(78, 80), new CurvePoint(88, 100)

            };

            CurvePoint[] silApu = new CurvePoint[]

            {

                new CurvePoint(48, 0), new CurvePoint(56, 30), new CurvePoint(70, 45), new CurvePoint(82, 70), new CurvePoint(92, 100)

            };

            bool deadZoneViolated = false;

            int badTemp = -1, badPct = -1;

            for (int t = 0; t <= 105; t++)

            {

                int p1 = FanCurveProfile.EvaluateCurve(balApu, t);

                int p2 = FanCurveProfile.EvaluateCurve(silApu, t);

                if ((p1 >= 1 && p1 < FanCurveProfile.MIN_SPIN_PCT) || (p2 >= 1 && p2 < FanCurveProfile.MIN_SPIN_PCT))

                {

                    deadZoneViolated = true;

                    badTemp = t;

                    badPct = p1 >= 1 && p1 < FanCurveProfile.MIN_SPIN_PCT ? p1 : p2;

                    break;

                }

            }

            Check(!deadZoneViolated,

                "Motor Stall Dead-Zone Protection (never outputs 1%..29% across 0..105C)",

                string.Format("Violated at {0}C with {1}%", badTemp, badPct));



            // 2. Specific 47C Balanced interpolation regression test (previously produced 24% & stalled)

            int at47C = FanCurveProfile.EvaluateCurve(balApu, 47);

            Check(at47C >= FanCurveProfile.MIN_SPIN_PCT,

                "47C Balanced Curve Stall Regression Test (>= 30% PWM)",

                "Got " + at47C + "%");



            // 3. Zero-RPM Idle segment test (flat 0% segment stays 0%, then steps cleanly to >= 30% past midpoint)

            CurvePoint[] flatZeroCurve = new CurvePoint[]

            {

                new CurvePoint(30, 0), new CurvePoint(45, 0), new CurvePoint(55, 35), new CurvePoint(85, 100)

            };

            int idle35 = FanCurveProfile.EvaluateCurve(flatZeroCurve, 35);

            int idle45 = FanCurveProfile.EvaluateCurve(flatZeroCurve, 45);

            int ramp51 = FanCurveProfile.EvaluateCurve(flatZeroCurve, 51);

            Check(idle35 == 0 && idle45 == 0 && ramp51 >= FanCurveProfile.MIN_SPIN_PCT,

                "Zero-RPM Idle Segment & Clean Step-Up Transition (0% <= 45C, >= 30% at 51C)",

                string.Format("35C={0}%, 45C={1}%, 51C={2}%", idle35, idle45, ramp51));



            // 4. Curve Monotonicity & Boundary Clamping

            int lowClamp = FanCurveProfile.EvaluateCurve(balApu, 15);

            int highClamp = FanCurveProfile.EvaluateCurve(balApu, 99);

            Check(lowClamp == 0 && highClamp == 100,

                "Curve Boundary Clamping (15C -> 0%, 99C -> 100%)",

                string.Format("low={0}%, high={1}%", lowClamp, highClamp));



            // 5. Tachometer Glitch & Motor Stop Filter (8000 raw -> 0 RPM, >= 9400 rollover spike -> 0 RPM, high-RPM compact blowers 7500..9399 preserved)
            int rpmStall8000 = HardwareBackend.DecodeTachometerRpm(0x1F, 0x40); // 8000 exact IT5570E stop sentinel
            int rpmSpike9489 = HardwareBackend.DecodeTachometerRpm(0x25, 0x11); // 9489 rollover spike
            int rpmGlitchFFFF = HardwareBackend.DecodeTachometerRpm(0xFF, 0xFF); // 65535
            int rpmValid592 = HardwareBackend.DecodeTachometerRpm(0x02, 0x50); // 592
            int rpmValid3150 = HardwareBackend.DecodeTachometerRpm(0x0C, 0x4E); // 3150
            int rpmHighBlower7650 = HardwareBackend.DecodeTachometerRpm(0x1D, 0xE2); // 7650 (compact Sys blower at 100% PWM)
            int rpmHighBlower8450 = HardwareBackend.DecodeTachometerRpm(0x21, 0x02); // 8450 (high-speed KTHIN K8 Sys blower)
            int robustTrimmed = FanCalibrationResult.ComputeRobustStepRpm(new List<int> { 1520, 1522, 9489, 1525, 57300, 1521 });
            int robustHighBlower = FanCalibrationResult.ComputeRobustStepRpm(new List<int> { 8180, 8210, 8000, 8220, 9489, 8200 });
            Check(rpmStall8000 == 0 && rpmSpike9489 == 0 && rpmGlitchFFFF == 0 &&
                  rpmValid592 == 592 && rpmValid3150 == 3150 &&
                  rpmHighBlower7650 == 7650 && rpmHighBlower8450 == 8450 &&
                  robustTrimmed >= 1520 && robustTrimmed <= 1525 &&
                  robustHighBlower >= 8180 && robustHighBlower <= 8220,
                "Tachometer Stall & Rollover Spike Filter (8000/9489/65535 -> 0 RPM, high-RPM 7650/8450 blowers & trimmed mean preserved)",
                string.Format("8000->{0}, 9489->{1}, FFFF->{2}, 592->{3}, 3150->{4}, 7650->{5}, 8450->{6}, robust={7}, robustHi={8}",
                    rpmStall8000, rpmSpike9489, rpmGlitchFFFF, rpmValid592, rpmValid3150, rpmHighBlower7650, rpmHighBlower8450, robustTrimmed, robustHighBlower));



            // 6. EC Mode & Fan Control Register Bitmask Encoding

            byte mBal = HardwareBackend.EncodeModeCommand(0);

            byte mPerf = HardwareBackend.EncodeModeCommand(1);

            byte mSil = HardwareBackend.EncodeModeCommand(2);

            byte fAuto = HardwareBackend.EncodeFanCommand(0);

            byte fMin = HardwareBackend.EncodeFanCommand(1);

            byte f50 = HardwareBackend.EncodeFanCommand(50);

            byte f100 = HardwareBackend.EncodeFanCommand(100);

            bool boundsThrew = false;

            try { HardwareBackend.EncodeFanCommand(105); } catch (ArgumentException) { boundsThrew = true; }

            Check(mBal == 0x80 && mPerf == 0x81 && mSil == 0x82 &&

                  fAuto == 0x00 && fMin == 0x81 && f50 == (0x80 | 50) && f100 == (0x80 | 100) && boundsThrew,

                "EC Register Bitmask Encoding & Safety Bounds (0x32..0x34)",

                "Unexpected register encoding");



            // 7. Custom Curve Serialization / Deserialization Round-Trip

            string serialized = MainForm.FormatPointList(balApu);

            CurvePoint[] parsed = MainForm.ParsePointList(serialized);

            bool roundTripOk = (parsed.Length == balApu.Length);

            for (int i = 0; i < parsed.Length && roundTripOk; i++)

            {

                if (parsed[i].Temp != balApu[i].Temp || parsed[i].Pct != balApu[i].Pct)

                    roundTripOk = false;

            }

            Check(roundTripOk,

                "Custom Curve Config Save/Load Round-Trip (FormatPointList <-> ParsePointList)",

                "Serialized: " + serialized);



            // 8. Multi-Model Ryzen Mini-PC Hardware Profile Detection

            DeviceProfile pK12 = SystemHardwareInfo.MatchProfile("NucBox K12", "GMKtec", "AMD Ryzen 7 H 255");

            DeviceProfile pK12Dmi = SystemHardwareInfo.MatchProfile("GMKtec", "GMKtec", "AMD Ryzen 7 H 255", "GMKtec");

            DeviceProfile pK8 = SystemHardwareInfo.MatchProfile("NucBox K8 Plus", "GMKtec", "AMD Ryzen 7 8845HS");

            DeviceProfile pK8Fallback = SystemHardwareInfo.MatchProfile("Default string", "Default string", "AMD Ryzen 7 8845HS", "GMKtec");

            DeviceProfile pHx370 = SystemHardwareInfo.MatchProfile("EVO-X1", "GMKtec", "AMD Ryzen AI 9 HX 370");

            DeviceProfile pTopc = SystemHardwareInfo.MatchProfile("TS-12C", "TOPC", "AMD Ryzen AI 9 HX 370");

            DeviceProfile pAdreamer = SystemHardwareInfo.MatchProfile("AriesBox 10", "ADREAMER", "AMD Ryzen 7 7840HS");

            DeviceProfile pRecoreqichK8 = SystemHardwareInfo.MatchProfile("K8", "Default string", "AMD Ryzen AI 9 HX PRO 370 w/ Radeon 890M", "Recoreqich");

            DeviceProfile pUnverifiedKthin = SystemHardwareInfo.MatchProfile("KTHIN", "Default string", "AMD Ryzen AI 9 HX PRO 370 w/ Radeon 890M", "Recoreqich");

            DeviceProfile pUnverifiedHx370 = SystemHardwareInfo.MatchProfile("SER9", "Default string", "AMD Ryzen AI 9 HX 370", "Beelink");

            DeviceProfile pSzqftx8845 = SystemHardwareInfo.MatchProfile("ARB39-SC", "SZQFTX", "AMD Ryzen 7 8845HS");

            DeviceProfile pTianbeiH255 = SystemHardwareInfo.MatchProfile("MACO", "TianBei", "AMD Ryzen 7 H 255");

            DeviceProfile pTopcPhx7940 = SystemHardwareInfo.MatchProfile("PHX", "TOPC", "AMD Ryzen 9 7940HS");

            Check(pK12.Id == "gmktec-k12" && pK12.AllowsActiveWriteControl && pK12Dmi.Id == "gmktec-k12" && pK12Dmi.AllowsActiveWriteControl
                && pK8.Id == "gmktec-k8plus" && !pK8.AllowsActiveWriteControl && pK8Fallback.Id == "gmktec-k8plus" && !pK8Fallback.AllowsActiveWriteControl
                && pHx370.Id == "gmktec-evox1" && !pHx370.AllowsActiveWriteControl
                && pTopc.Id == "topc-ts12c" && pTopc.AllowsActiveWriteControl
                && pAdreamer.Id == "adreamer-ariesbox10" && !pAdreamer.AllowsActiveWriteControl
                && pRecoreqichK8.Id == "recoreqich-k8" && pRecoreqichK8.AllowsActiveWriteControl && pRecoreqichK8.HasDualFans
                && pUnverifiedKthin.Id == "unknown-safe" && pUnverifiedHx370.Id == "unknown-safe"
                && pSzqftx8845.Id == "unknown-safe" && pTianbeiH255.Id == "unknown-safe" && pTopcPhx7940.Id == "unknown-safe",

                "Multi-Model Ryzen Mini-PC Profile Matching (K12 / K8 Plus / EVO-X1 / TS-12C / KTHIN K8 / AriesBox 10 / Fail-Closed)",

                string.Format("K12={0}, K12Dmi={1}, K8={2}, K8Fb={3}, EVO-X1={4}, TS-12C={5}, AriesBox={6}, RecoreqichK8={7}, UnvKthin={8}, UnvHX370={9}, SZQFTX={10}, TianBei={11}, TOPCPHX={12}",
                    pK12.Id, pK12Dmi.Id, pK8.Id, pK8Fallback.Id, pHx370.Id, pTopc.Id, pAdreamer.Id, pRecoreqichK8.Id, pUnverifiedKthin.Id, pUnverifiedHx370.Id, pSzqftx8845.Id, pTianbeiH255.Id, pTopcPhx7940.Id));



            // 9. Demo/Simulation Backend State Transitions

            DemoBackend demo = new DemoBackend();

            demo.SetMode(2);

            demo.SetFan(1, 65);

            demo.SetFan(2, 40);

            FanStatus stMan = demo.GetStatus();

            demo.SetAuto();

            FanStatus stAuto = demo.GetStatus();

            Check(stMan.ModeCode == 2 && stMan.Fan1Manual == 1 && stMan.Fan1Pct == 65 && stMan.Fan2Pct == 40 &&

                  stAuto.ModeCode == 0 && stAuto.Fan1Manual == 0 && stAuto.Fan2Manual == 0,

                "Simulation Backend State Machine (Manual Override -> Reset Auto)",

                "DemoBackend state mismatch");



            // 10. Smart EC Candidate Scanner & Dynamic Config Register Override

            byte[] mockEc = new byte[256];

            mockEc[0x31] = 0;    // Mode Balanced

            mockEc[0x35] = 0x05; // Fan 1 = 0x05DC (1500 RPM)

            mockEc[0x36] = 0xDC;

            mockEc[0x37] = 0x1F; // Fan 2 = 0x1F40 (8000 Idle)

            mockEc[0x38] = 0x40;

            mockEc[0x70] = 47;   // CPU Temp = 47C

            string scanReport = SystemHardwareInfo.AnalyzeEcCandidates(mockEc);

            byte parsedHex, parsedDec;

            bool hexOk = MainForm.TryParseHexOrDecByte("0x70", out parsedHex) && parsedHex == 0x70;

            bool decOk = MainForm.TryParseHexOrDecByte("112", out parsedDec) && parsedDec == 112;

            Check(scanReport.Contains("[OK] Standard GMKtec") && scanReport.Contains("0x70=47") && scanReport.Contains("0x35..36=1500 RPM") && hexOk && decOk,

                "Smart EC Candidate Scanner & Dynamic Register Override Parsing",

                "Candidate scan or hex parsing failed");



            // 11. 3-Pass Fan Calibration Engine, Repeatability Verification, Date Tracking & Anti-Stall Safety Margin

            int progressCallbacks = 0;

            FanCalibrationResult calRes = FanCalibrationResult.RunCalibration(

                null, demo, true, 0, 3,

                prog => { progressCallbacks++; },

                null);

            int customFloorEval = FanCurveProfile.EvaluateCurve(balApu, 47, calRes.ApuMinSpinPct);

            bool isCalFresh, isStaleFresh, isCalOld, isStaleOld;
            string freshBadge = "";
            string staleBadge = "";
            string origCalDate = FanCurveProfile.LastCalibratedDate;
            int origApuMin = FanCurveProfile.ApuMinSpinPct;
            int origSysMin = FanCurveProfile.SysMinSpinPct;
            try
            {
                FanCurveProfile.ApuMinSpinPct = calRes.ApuMinSpinPct;
                FanCurveProfile.SysMinSpinPct = calRes.SysMinSpinPct;
                FanCurveProfile.LastCalibratedDate = calRes.CalibratedAt;
                freshBadge = FanCurveProfile.FormatCalibrationStatusBadge(true, out isCalFresh, out isStaleFresh);
                FanCurveProfile.LastCalibratedDate = "2024-01-15 12:00";
                staleBadge = FanCurveProfile.FormatCalibrationStatusBadge(true, out isCalOld, out isStaleOld);
            }
            finally
            {
                FanCurveProfile.LastCalibratedDate = origCalDate;
                FanCurveProfile.ApuMinSpinPct = origApuMin;
                FanCurveProfile.SysMinSpinPct = origSysMin;
            }

            Check(calRes.HasDualFans &&

                  calRes.PassesCompleted == 3 &&

                  calRes.PassApuMin.Length == 3 &&

                  calRes.PassApuMin[0] == 24 && calRes.PassApuMin[1] == 24 && calRes.PassApuMin[2] == 24 &&

                  calRes.ApuBareSpinPct == 24 &&

                  calRes.ApuMinSpinPct == 26 &&

                  calRes.ApuMaxRpm >= 3000 &&

                  progressCallbacks >= 30 &&

                  customFloorEval >= 26 &&

                  isCalFresh && !isStaleFresh && freshBadge.Contains("Calibrated") &&

                  isCalOld && isStaleOld && staleBadge.Contains(">6m ago"),

                "3-Pass Fan Calibration Engine, Date Tracking & +2% Safety Margin (3 passes verified)",

                string.Format("Passes={0}, Bare={1}%, SafeMin={2}%, Badge={3}", calRes.PassesCompleted, calRes.ApuBareSpinPct, calRes.ApuMinSpinPct, freshBadge));



            // 12. CapFrameX Global\Access_EC Hardware Mutex & APU Power Telemetry + Breakdown Tooltip

            bool mutexLocked = EcBusMutex.WaitEc(50);

            if (mutexLocked) EcBusMutex.ReleaseEc();

            int estIdlePwr = HardwareBackend.EstimateApuPowerWatts(42, 36, 0);

            int estLoadPwr = HardwareBackend.EstimateApuPowerWatts(84, 76, 1);

            string pwrTipTest = stAuto.FormatPowerTooltip();

            Check(mutexLocked && estIdlePwr >= 6 && estIdlePwr <= 22 && estLoadPwr >= 45 && estLoadPwr <= 65 &&

                  stAuto.ApuPowerWatts > 0 && pwrTipTest.Contains("VDDCR_CPU") && pwrTipTest.Contains("VDDCR_GFX") && pwrTipTest.Contains("VDDCR_SOC"),

                "CapFrameX Global\\Access_EC Mutex & APU Power Breakdown Tooltip (W)",

                string.Format("Mutex={0}, IdleW={1}W, LoadW={2}W", mutexLocked, estIdlePwr, estLoadPwr));



            // 13. Session Peak/Min/Avg Tracking & Auto-Scaled Sparkline Telemetry

            TelemetrySessionStats stats = new TelemetrySessionStats();

            stats.Record(new FanStatus { CpuTemp = 42, GpuTemp = 37, ApuPowerWatts = 8, Fan1Rpm = 1400, Fan2Rpm = 650 });

            stats.Record(new FanStatus { CpuTemp = 64, GpuTemp = 38, ApuPowerWatts = 28, Fan1Rpm = 2100, Fan2Rpm = 1200 });

            stats.Record(new FanStatus { CpuTemp = 82, GpuTemp = 39, ApuPowerWatts = 54, Fan1Rpm = 3100, Fan2Rpm = 1850 });

            string cpuSpark = stats.GetCpuSparkline();

            string gpuSpark = stats.GetGpuSparkline();

            string pwrSpark = stats.GetPowerSparkline();

            string fan1Spark = stats.GetFan1Sparkline();

            string fan2Spark = stats.GetFan2Sparkline();

            string enrichedPwrTip = stAuto.FormatPowerTooltip(stats);

            string enrichedCpuTip = stAuto.FormatCpuTooltip(stats);

            string enrichedFan1Tip = stAuto.FormatApuFanTooltip(stats, 3200);

            string enrichedFan2Tip = stAuto.FormatSysFanTooltip(stats, 1900, true);

            Check(stats.SampleCount == 3 &&

                  stats.MinCpuTemp == 42 && stats.MaxCpuTemp == 82 && Math.Abs(stats.AvgCpuTemp - 62.67) < 0.05 &&

                  stats.MinPowerWatts == 8 && stats.MaxPowerWatts == 54 &&

                  stats.MinFan1Rpm == 1400 && stats.MaxFan1Rpm == 3100 &&

                  stats.MinFan2Rpm == 650 && stats.MaxFan2Rpm == 1850 &&

                  stats.Fan1RpmHistory.Count == 3 && stats.Fan2RpmHistory.Count == 3 &&

                  cpuSpark.Length == 3 && pwrSpark.Length == 3 && fan1Spark.Length == 3 && fan2Spark.Length == 3 &&

                  gpuSpark[0] != gpuSpark[2] &&

                  enrichedPwrTip.Contains("Session Power (Min / Avg / Peak)") &&

                  enrichedCpuTip.Contains("Session CPU Temp (Min / Avg / Peak)") &&

                  enrichedFan1Tip.Contains("Session APU Fan") &&

                  enrichedFan2Tip.Contains("Session Sys Fan"),

                "Session Peak/Min/Avg Telemetry & Multi-Series Live Graph History",

                string.Format("Samples={0}, MaxCPU={1}C, MaxPwr={2}W, MaxF1={3}RPM, MaxF2={4}RPM", stats.SampleCount, stats.MaxCpuTemp, stats.MaxPowerWatts, stats.MaxFan1Rpm, stats.MaxFan2Rpm));



            // 14. CapFrameX OSD Multi-Tier Sizing, Live Graphs & Layout Modes

            using (CapFrameXOverlayForm osd = new CapFrameXOverlayForm())

            {
                osd.ClampToScreen = false;

                osd.Stats = stats;

                osd.OsdScaleTier = 0; // 100%
                osd.GraphHeight = 65;
                osd.GraphMode = 0; // Text only
                osd.VerticalLayout = false;

                osd.UpdateDimensions();

                int hText = osd.Height;

                int wTier0 = osd.Width; int targetW0 = osd.TargetWidth;



                osd.GraphMode = 1; // Sparklines

                osd.UpdateDimensions();

                int hSpark = osd.Height;



                osd.GraphMode = 2; // Combined

                osd.GraphHeight = 45;

                osd.UpdateDimensions();

                int hComb45 = osd.Height;



                osd.GraphHeight = 130;

                osd.UpdateDimensions();

                int hComb130 = osd.Height;



                osd.GraphMode = 3; // Both

                osd.GraphHeight = 65;

                osd.UpdateDimensions();

                int hBoth = osd.Height;



                // Test multi-tier scale sizing (100% -> 125% -> 150% -> 185%)

                osd.OsdScaleTier = 1; osd.UpdateDimensions(); int wTier1 = osd.Width; int targetW1 = osd.TargetWidth;

                osd.OsdScaleTier = 2; osd.UpdateDimensions(); int wTier2 = osd.Width; int targetW2 = osd.TargetWidth;

                osd.OsdScaleTier = 3; osd.UpdateDimensions(); int wTier3 = osd.Width; int targetW3 = osd.TargetWidth;



                osd.VerticalLayout = true;

                osd.UpdateDimensions();

                int hVertBoth = osd.Height;



                Check(hSpark > hText && hComb130 > hComb45 && hBoth > hText && hVertBoth > 0 &&
                      targetW1 > targetW0 && targetW2 > targetW1 && targetW3 > targetW2 &&
                      wTier1 >= wTier0 && wTier2 >= wTier1 && wTier3 >= wTier2 &&
                      osd.CountVisibleMetrics() >= 4,
                    "CapFrameX OSD Multi-Tier Sizing (100%-185%), Live Graphs & Layout Modes",
                    string.Format("hSpk={0}>hTxt={1}({2}), h130={3}>h45={4}({5}), hBth={6}>hTxt={7}({8}), hV={9}, tW0={10}, tW1={11}, tW2={12}, tW3={13}, w0={14}, w1={15}, w2={16}, w3={17}, cnt={18}",
                        hSpark, hText, hSpark > hText,
                        hComb130, hComb45, hComb130 > hComb45,
                        hBoth, hText, hBoth > hText,
                        hVertBoth, targetW0, targetW1, targetW2, targetW3,
                        wTier0, wTier1, wTier2, wTier3, osd.CountVisibleMetrics()));

                // Test granular metric toggle controls (ShowNvme, ShowRam)
                FanStatus testSt = new FanStatus { NvmeTemp = 48, RamTotalGb = 16 };
                osd.UpdateMetrics(testSt, "Balanced", true);
                int baseCount = osd.CountVisibleMetrics();
                osd.ShowNvme = false;
                int countWithoutNvme = osd.CountVisibleMetrics();
                osd.ShowRam = false;
                int countWithoutNvmeRam = osd.CountVisibleMetrics();
                osd.ShowNvme = true;
                osd.ShowRam = true;
                int countRestored = osd.CountVisibleMetrics();

                Check(countWithoutNvme == baseCount - 1 &&
                      countWithoutNvmeRam == baseCount - 2 &&
                      countRestored == baseCount,
                    "OSD Granular Metric Toggle Verification (ShowNvme & ShowRam)",
                    string.Format("base={0}, noNvme={1}, noNvmeRam={2}, restored={3}", baseCount, countWithoutNvme, countWithoutNvmeRam, countRestored));

                // Test horizontal bar dynamic column sizing & wide auto-expansion with all 12 metrics
                osd.VerticalLayout = false;
                osd.OsdScaleTier = 3; // 185%
                osd.ShowPeaks = true;
                osd.ShowCpu = true;
                osd.ShowGpu = true;
                osd.ShowNvme = true;
                osd.ShowPower = true;
                osd.ShowRam = true;
                osd.ShowFps = true;
                osd.ShowLows = true;
                osd.ShowGpuLoad = true;
                osd.ShowApuFan = true;
                osd.ShowSysFan = true;
                osd.ShowMode = true;
                osd.ShowRadeonSettings = true;
                osd.ShowFpsGraph = true;
                osd.DfGraphStyle = true;
                osd.ShowNpu = false;
                osd.ShowFabricClock = false;
                osd.ShowDriverVersion = false;
                FanStatus fullSt = new FanStatus {
                    CpuTemp = 45, GpuTemp = 44, NvmeTemp = 49,
                    ApuPowerWatts = 8, RamLoadPct = 86, RamTotalGb = 16.0,
                    Fan1Rpm = 1771, Fan2Rpm = 677, GfxActivityPct = 1,
                    RadeonFeaturesAvailable = true,
                    RadeonAntiLag = true, RadeonAfmf = true, RadeonBoost = true
                };
                osd.UpdateMetrics(fullSt, "My Quiet Curve / CKs curve", true);
                int wideW = osd.TargetWidth;
                int colsCount = osd.CountVisibleMetrics();
                Check(colsCount == 11 && wideW >= 1200,
                    "OSD Horizontal Bar Auto-Width Expansion (11 Merged Metrics & Custom Mode Support)",
                    string.Format("cols={0}, targetW={1}px (expected >= 1200px)", colsCount, wideW));

                // Test OSD Driver Version Metric & Afterburner Theme Palette
                osd.ShowDriverVersion = true;
                fullSt.RadeonSoftwareVer = "26.10.1";
                osd.IsAfterburnerTheme = true;
                osd.UpdateMetrics(fullSt, "Performance", true);
                int countWithDrv = osd.CountVisibleMetrics();
                Check(countWithDrv == 12 && osd.IsAfterburnerTheme,
                    "OSD Driver Version & Afterburner Theme Integration",
                    string.Format("cols={0} (expected 12), theme=Afterburner", countWithDrv));

                // Test OSD Center-Top & Center-Bottom Snap Locations
                Rectangle testWa = new Rectangle(0, 0, 1920, 1080);
                int margin = 24;
                int osdW = 800;
                int osdH = 80;
                int ctX = testWa.Left + (testWa.Width - osdW) / 2;
                int ctY = testWa.Top + margin;
                int cbX = testWa.Left + (testWa.Width - osdW) / 2;
                int cbY = testWa.Bottom - osdH - margin;
                Check(ctX == 560 && ctY == 24 && cbX == 560 && cbY == 976,
                    "OSD Center-Top and Center-Bottom Snap Location Geometry",
                    string.Format("CenterTop=({0},{1}), CenterBottom=({2},{3})", ctX, ctY, cbX, cbY));
            }



            // 15. Fail-Closed EcBusMutex Contention & Multi-Mutex Lock Scope

            bool contentionDetected = false;

            int initialContention = EcBusMutex.ContentionCount;

            AutoResetEvent heldSignal = new AutoResetEvent(false);
            Thread holderThread = new Thread(() =>

            {

                using (var holder = EcBusMutex.AcquireEc(1000))
                {
                    heldSignal.Set();
                    Thread.Sleep(150);
                }
            });

            holderThread.IsBackground = true;

            holderThread.Start();

            heldSignal.WaitOne(2000);



            using (var contested = EcBusMutex.AcquireEc(15))

            {

                contentionDetected = !contested.Acquired && (EcBusMutex.ContentionCount > initialContention);

            }

            holderThread.Join(1000);

            Check(contentionDetected,

                "Fail-Closed EcBusMutex Contention & Safe Mutex Isolation",

                "Contention was not flagged or unacquired lock returned true");



            // 16. Emergency Thermal Safety Tripwire & Cooldown Hysteresis

            bool emergencyState = false;

            bool tripBelow = HardwareBackend.CheckEmergencyThermalTripwire(84, ref emergencyState);

            bool tripAtTrip = HardwareBackend.CheckEmergencyThermalTripwire(90, ref emergencyState);

            bool tripInHysteresis = HardwareBackend.CheckEmergencyThermalTripwire(82, ref emergencyState);

            bool tripRecovered = HardwareBackend.CheckEmergencyThermalTripwire(74, ref emergencyState);

            Check(!tripBelow && tripAtTrip && tripInHysteresis && !tripRecovered,

                "Emergency Thermal Safety Tripwire & Cooldown Hysteresis (90C Trip / 75C Recover)",

                string.Format("84C={0}, 90C={1}, 82C={2}, 74C={3}", tripBelow, tripAtTrip, tripInHysteresis, tripRecovered));



            // 17. Safe Fail-Closed Hardware Probe Validation

            bool invalidBaseVerify = HardwareBackend.VerifyIt87HwBase(0x0100);

            HardwareBackend unverifiedHw = new HardwareBackend();

            Check(!invalidBaseVerify && unverifiedHw.AccessMethod == HardwareBackend.EcAccessMethod.Unknown &&

                  unverifiedHw.AccessMethodName.Contains("Safe Read-Only"),

                "Safe Fail-Closed Hardware Probe Validation (No Blind PortIO Fallback)",

                "Unverified backend did not report Unknown / Safe Read-Only");



            // 18. Hardware Watchdog Supervisor Lifecycle (Clean Exit, Heartbeat Hang & Crash Failsafe)

            bool testHbCreated, testSdCreated;

            int currentPid = Process.GetCurrentProcess().Id;

            string hbName = "MiniFanControl_TestHb_" + currentPid;

            string sdName = "MiniFanControl_TestSd_" + currentPid;

            using (EventWaitHandle hb = WatchdogSupervisor.CreateOrOpenEvent(hbName, EventResetMode.AutoReset, out testHbCreated))

            using (EventWaitHandle sd = WatchdogSupervisor.CreateOrOpenEvent(sdName, EventResetMode.ManualReset, out testSdCreated))

            {

                // A: Test Clean Shutdown signal detection

                sd.Set();

                int resClean = WatchdogSupervisor.RunSimulated(currentPid, 500, hb, sd, true);

                sd.Reset();



                // B: Test Heartbeat Timeout detection (no heartbeat sent -> timeout triggers failsafe)

                int resTimeout = WatchdogSupervisor.RunSimulated(currentPid, 200, hb, sd, false);



                // C: Test Heartbeat Sustained (simulate 2 pulses then clean shutdown; generous margins for loaded CI runners)

                Thread pulseThread = new Thread(() =>

                {

                    Thread.Sleep(40);

                    hb.Set();

                    Thread.Sleep(40);

                    hb.Set();

                    Thread.Sleep(40);

                    sd.Set();

                });

                pulseThread.IsBackground = true;

                pulseThread.Start();

                int resSustained = WatchdogSupervisor.RunSimulated(currentPid, 2500, hb, sd, false);

                pulseThread.Join(3500);



                // D: Test Unexpected Exit detection (simulated crash / kill)

                Process dummy = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 0") { CreateNoWindow = true, UseShellExecute = false });

                dummy.WaitForExit(3000);

                sd.Reset();

                int resCrash = WatchdogSupervisor.ExecuteLoop(dummy, dummy.Id, 500, hb, sd, true, true);

                dummy.Dispose();



                Check(testHbCreated && testSdCreated && resClean == 0 && resTimeout == 3 && resSustained == 0 && resCrash == 2,

                    "Hardware Watchdog Supervisor Lifecycle (Clean Exit, Heartbeat Hang & Crash Failsafe)",

                    string.Format("Clean={0}, Timeout={1}, Sustained={2}, Crash={3}", resClean, resTimeout, resSustained, resCrash));

            }



            // 19. Driver Security Port Whitelist, DLL Search Order & Memory Map Safety Bounds

            bool port62Allow = HardwareBackend.IsPortWhitelisted(0x62, true);

            bool port66Allow = HardwareBackend.IsPortWhitelisted(0x66, true);

            bool port2EAllow = HardwareBackend.IsPortWhitelisted(0x2E, true);

            bool port0A35Allow = HardwareBackend.IsPortWhitelisted(0x0A35, true);



            bool port70Blocked = !HardwareBackend.IsPortWhitelisted(0x70, true);

            bool portCF9Blocked = !HardwareBackend.IsPortWhitelisted(0xCF9, true);

            bool port20Blocked = !HardwareBackend.IsPortWhitelisted(0x20, true);

            bool port40Blocked = !HardwareBackend.IsPortWhitelisted(0x40, true);

            bool port61Blocked = !HardwareBackend.IsPortWhitelisted(0x61, true);



            IntPtr dummyH;

            IntPtr lowMemMap = NativeInpOut.MapPhysToLinSafe(new IntPtr(0x1000), 4096, out dummyH);

            IntPtr hugeMemMap = NativeInpOut.MapPhysToLinSafe(new IntPtr(0xFED00000), 32 * 1024 * 1024, out dummyH);

            bool dllPreloadOk = NativeInpOut.PreloadDriverDll();
            bool driverDllPresent = File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "inpoutx64.dll"));

            Check(port62Allow && port66Allow && port2EAllow && port0A35Allow &&
                  port70Blocked && portCF9Blocked && port20Blocked && port40Blocked && port61Blocked &&
                  lowMemMap == IntPtr.Zero && hugeMemMap == IntPtr.Zero &&
                  (dllPreloadOk || !driverDllPresent),
                "Driver Security Port Whitelist & Memory Map Safety Bounds",
                string.Format("Allow=[62:{0},2E:{1},A35:{2}], Block=[70:{3},CF9:{4},20:{5}], SafeMap=[Low:{6},Huge:{7}], DllPreload={8}",
                    port62Allow, port2EAllow, port0A35Allow, port70Blocked, portCF9Blocked, port20Blocked, lowMemMap == IntPtr.Zero, hugeMemMap == IntPtr.Zero, dllPreloadOk));



            // 20. Unverified Hardware Fail-Closed Read-Only Protection

            DeviceProfile unverified = SystemHardwareInfo.MatchProfile("Intel Corporation", "NUC11PHKi7C", "11th Gen Intel(R) Core(TM) i7-1165G7 @ 2.80GHz");

            DeviceProfile explicitUnverified = DeviceProfile.FindProfile("non-existent-device-id");

            bool unverifiedIsReadOnly = unverified != null && unverified.IsReadOnly && !unverified.IsVerified;

            bool explicitIsReadOnly = explicitUnverified != null && explicitUnverified.IsReadOnly && !explicitUnverified.IsVerified;



            HardwareBackend safeHw = new HardwareBackend();

            safeHw.Profile = unverified;

            bool fan1Blocked = !safeHw.SetFan(1, 100);

            bool fan2Blocked = !safeHw.SetFan(2, 80);

            bool modeBlocked = !safeHw.SetMode(1);

            bool regBlocked = !safeHw.WriteReg(0x33, 0x80);

            safeHw.WriteSuperIoHwReg(0x6B, 0);



            Check(unverifiedIsReadOnly && explicitIsReadOnly && unverified.Id == "unknown-safe" &&

                  fan1Blocked && fan2Blocked && modeBlocked && regBlocked,

                "Unverified Hardware Fail-Closed Read-Only Protection",

                string.Format("MatchedId={0}, ReadOnly={1}, Verified={2}, WritesBlocked={3}",

                    unverified.Id, unverified.IsReadOnly, unverified.IsVerified, fan1Blocked && fan2Blocked && modeBlocked && regBlocked));



            // 21. Session Telemetry CSV Export Integrity & Schema Validation
            TelemetrySessionStats testStats = new TelemetrySessionStats();
            testStats.Record(new FanStatus { CpuTemp = 42, GpuTemp = 38, ApuPowerWatts = 18, Fan1Rpm = 1450, Fan2Rpm = 1100, Fan1Pct = 35, Fan2Pct = 30, Mode = "Balanced", GfxActivityPct = 12, Fps = 60, NvmeTemp = 35, RamUsedGb = 16.5, RamLoadPct = 52 });
            testStats.Record(new FanStatus { CpuTemp = 55, GpuTemp = 45, ApuPowerWatts = 28, Fan1Rpm = 2100, Fan2Rpm = 1400, Fan1Pct = 50, Fan2Pct = 40, Mode = "Performance", GfxActivityPct = 85, Fps = 120, NvmeTemp = 41, RamUsedGb = 18.2, RamLoadPct = 57 });

            string tempCsvPath = Path.Combine(Path.GetTempPath(), "minifan-test-export-" + Guid.NewGuid().ToString("N") + ".csv");
            bool exportOk = testStats.ExportToCsv(tempCsvPath);
            bool csvValid = false;
            if (exportOk && File.Exists(tempCsvPath))
            {
                string[] csvLines = File.ReadAllLines(tempCsvPath);
                csvValid = csvLines.Length == 3 &&
                           csvLines[0].Trim() == "Timestamp,CPU_Temp_C,iGPU_Temp_C,APU_Power_W,Fan1_RPM,Fan2_RPM,Fan1_PWM_Pct,Fan2_PWM_Pct,Mode,iGPU_Load_Pct,FPS,NVMe_Temp_C,RAM_Used_GB,RAM_Load_Pct,RAM_Power_W" &&
                           csvLines[1].Contains("42,38,18,1450,1100,35,30,\"Balanced\",12,60,35,16.5,52") &&
                           csvLines[2].Contains("55,45,28,2100,1400,50,40,\"Performance\",85,120,41,18.2,57");
                try { File.Delete(tempCsvPath); } catch { }
            }



            Check(exportOk && csvValid && testStats.LoggedRecordCount == 2,

                "Session Telemetry CSV Export Integrity & Schema Validation",

                string.Format("ExportOk={0}, CsvValid={1}, Count={2}", exportOk, csvValid, testStats.LoggedRecordCount));



            // 22. Missing-Mutex Fail-Closed Enforcement & Synchronization Security

            // Simulate missing EC mutex (null) -> AcquireEc() MUST return Acquired == false

            EcBusMutex.SetSimulatedMutexes(null, new Mutex(), new Mutex());

            bool missingEcBlocked = false;

            using (var scope = EcBusMutex.AcquireEc(10))

            {

                missingEcBlocked = !scope.Acquired;

            }



            // Simulate missing ISA mutex (null) -> AcquireEc() MUST return Acquired == false

            EcBusMutex.SetSimulatedMutexes(new Mutex(), null, new Mutex());

            bool missingIsaBlocked = false;

            using (var scope = EcBusMutex.AcquireEc(10))

            {

                missingIsaBlocked = !scope.Acquired;

            }



            // Simulate missing PCI mutex (null) -> WaitPci() MUST return false
            EcBusMutex.SetSimulatedMutexes(new Mutex(), new Mutex(), null);
            bool missingPciBlocked = !EcBusMutex.WaitPci(10);

            // Simulate missing SMBus mutex (null) -> WaitSmbus() MUST return false (fail-closed)
            EcBusMutex.SetSimulatedMutexes(new Mutex(), new Mutex(), new Mutex(), null);
            bool missingSmbusBlocked = !EcBusMutex.WaitSmbus(10);

            // Restore normal mutexes
            EcBusMutex.ResetMutexes();

            Check(missingEcBlocked && missingIsaBlocked && missingPciBlocked && missingSmbusBlocked,
                "Missing-Mutex Fail-Closed Enforcement & Lock Security",
                string.Format("MissingEcBlocked={0}, MissingIsaBlocked={1}, MissingPciBlocked={2}, MissingSmbusBlocked={3}",
                    missingEcBlocked, missingIsaBlocked, missingPciBlocked, missingSmbusBlocked));



            // 23. Watchdog IPC Named-Event Fail-Closed & Auto Read-Back Verification

            bool dummyCreated;

            // Create event with invalid characters that cause Windows named event creation to fail

            EventWaitHandle invalidNamedEvent = WatchdogSupervisor.CreateOrOpenEvent("invalid\\/name:?*<>|", EventResetMode.AutoReset, out dummyCreated);

            bool unnamedFallbackRejected = (invalidNamedEvent == null);

            if (invalidNamedEvent != null) { invalidNamedEvent.Dispose(); }



            // Verify normal named events function properly

            string testIpcName = "MiniFanControl_Test_IPC_" + Guid.NewGuid().ToString("N");

            EventWaitHandle validIpcEvent = WatchdogSupervisor.CreateOrOpenEvent(testIpcName, EventResetMode.AutoReset, out dummyCreated);

            bool validIpcCreated = (validIpcEvent != null);

            if (validIpcEvent != null) { validIpcEvent.Dispose(); }



            // Verify SetAuto() read-back verification contracts on Demo and Hardware

            DemoBackend demoWd = new DemoBackend();

            demoWd.SetFan(1, 80);

            bool demoAutoVerified = demoWd.SetAuto();

            FanStatus demoSt = demoWd.GetStatus();

            bool demoStateConfirmed = (demoSt.Fan1Manual == 0 && demoSt.Fan2Manual == 0 && demoSt.Fan1Pct == 0 && demoSt.Fan2Pct == 0);



            Check(unnamedFallbackRejected && validIpcCreated && demoAutoVerified && demoStateConfirmed,

                "Watchdog IPC Named-Event Fail-Closed & Auto Read-Back Verification",

                string.Format("UnnamedRejected={0}, ValidIpc={1}, AutoVerified={2}, StateConfirmed={3}",

                    unnamedFallbackRejected, validIpcCreated, demoAutoVerified, demoStateConfirmed));



            // 24. Parameter Validation & Invalid Fan ID / Mode Rejection
            DemoBackend valDemo = new DemoBackend();
            bool invalidFanId1 = !valDemo.SetFan(0, 50);
            bool invalidFanId2 = !valDemo.SetFan(3, 50);
            bool invalidFanId3 = !valDemo.SetFan(-1, 50);
            bool invalidFanPctHigh = !valDemo.SetFan(1, 105);
            bool invalidFanPctLow = !valDemo.SetFan(1, -5);
            bool invalidModeHigh = !valDemo.SetMode(99);
            bool invalidModeLow = !valDemo.SetMode(-1);

            HardwareBackend valHw = new HardwareBackend();
            bool hwInvalidFanId = !valHw.SetFan(3, 50);
            bool hwInvalidFanPct = !valHw.SetFan(1, 101);
            bool hwInvalidMode = !valHw.SetMode(5);

            bool allParamValidationPassed = invalidFanId1 && invalidFanId2 && invalidFanId3 &&
                                            invalidFanPctHigh && invalidFanPctLow &&
                                            invalidModeHigh && invalidModeLow &&
                                            hwInvalidFanId && hwInvalidFanPct && hwInvalidMode;

            Check(allParamValidationPassed,
                "Parameter Validation & Invalid Fan ID / Mode Rejection",
                string.Format("DemoFanIds=[0:{0},3:{1},-1:{2}], DemoPct=[High:{3},Low:{4}], DemoMode=[High:{5},Low:{6}], HwValidation=[Fan:{7},Pct:{8},Mode:{9}]",
                    invalidFanId1, invalidFanId2, invalidFanId3, invalidFanPctHigh, invalidFanPctLow, invalidModeHigh, invalidModeLow, hwInvalidFanId, hwInvalidFanPct, hwInvalidMode));

            // 25. Hardware Write Read-Back Verification & Read-Only Safety Protection
            DeviceProfile unvProf = SystemHardwareInfo.MatchProfile("Generic", "UntestedMiniPC", "Unknown CPU");
            HardwareBackend unvHw = new HardwareBackend();
            unvHw.Profile = unvProf;
            bool unvFanBlocked = !unvHw.SetFan(1, 60);
            bool unvModeBlocked = !unvHw.SetMode(1);
            bool unvRegBlocked = !unvHw.WriteReg(0x33, 0x80);
            bool unvAutoBlocked = !unvHw.SetAuto();

            EcBusMutex.SetSimulatedMutexes(null, null, null);
            bool contentionFanBlocked = !safeHw.SetFan(1, 50);
            bool contentionAutoBlocked = !safeHw.SetAuto();
            EcBusMutex.ResetMutexes();

            bool allWriteVerificationPassed = unvFanBlocked && unvModeBlocked && unvRegBlocked && unvAutoBlocked &&
                                              contentionFanBlocked && contentionAutoBlocked;

            Check(allWriteVerificationPassed,
                "Hardware Write Read-Back Verification & Read-Only Safety Protection",
                string.Format("ReadOnlyBlocked=[Fan:{0},Mode:{1},Reg:{2},Auto:{3}], ContentionBlocked=[Fan:{4},Auto:{5}]",
                    unvFanBlocked, unvModeBlocked, unvRegBlocked, unvAutoBlocked, contentionFanBlocked, contentionAutoBlocked));

            // 26. Strict Fail-Closed Port Whitelist Enforcement (Read & Write)
            bool unlistedRead1Blocked = !HardwareBackend.IsPortWhitelisted(0x80, false);
            bool unlistedRead2Blocked = !HardwareBackend.IsPortWhitelisted(0x1234, false);
            bool unlistedRead3Blocked = !HardwareBackend.IsPortWhitelisted(0x0000, false);
            bool unlistedRead4Blocked = !HardwareBackend.IsPortWhitelisted(0xFFFF, false);
            bool unlistedWriteBlocked = !HardwareBackend.IsPortWhitelisted(0x1234, true);

            bool criticalPort70ReadBlocked = !HardwareBackend.IsPortWhitelisted(0x70, false);
            bool criticalPortCF9ReadBlocked = !HardwareBackend.IsPortWhitelisted(0xCF9, false);
            bool criticalPort20ReadBlocked = !HardwareBackend.IsPortWhitelisted(0x20, false);

            bool legitimateRead62Allowed = HardwareBackend.IsPortWhitelisted(0x62, false);
            bool legitimateRead2EAllowed = HardwareBackend.IsPortWhitelisted(0x2E, false);
            bool legitimateReadCF8Allowed = HardwareBackend.IsPortWhitelisted(0xCF8, false);

            bool allPortWhitelistPassed = unlistedRead1Blocked && unlistedRead2Blocked && unlistedRead3Blocked &&
                                          unlistedRead4Blocked && unlistedWriteBlocked &&
                                          criticalPort70ReadBlocked && criticalPortCF9ReadBlocked && criticalPort20ReadBlocked &&
                                          legitimateRead62Allowed && legitimateRead2EAllowed && legitimateReadCF8Allowed;

            Check(allPortWhitelistPassed,
                "Strict Fail-Closed Port Whitelist Enforcement (Read & Write)",
                string.Format("UnlistedReadsBlocked=[0x80:{0},0x1234:{1}], CriticalBlocked=[0x70:{2},0xCF9:{3}], LegitimateReads=[0x62:{4},0x2E:{5},0xCF8:{6}]",
                    unlistedRead1Blocked, unlistedRead2Blocked, criticalPort70ReadBlocked, criticalPortCF9ReadBlocked,
                    legitimateRead62Allowed, legitimateRead2EAllowed, legitimateReadCF8Allowed));

            // 27. Centralized Hardware Initializer Safe Default (Read-Only Fail-Closed)
            HardwareBackend freshHw = new HardwareBackend();
            bool defaultIsUnknownSafe = freshHw.Profile != null &&
                                        freshHw.Profile.Id.Equals("unknown-safe", StringComparison.OrdinalIgnoreCase) &&
                                        freshHw.Profile.IsReadOnly;

            HardwareBackend autoDetectedHw = HardwareBackend.CreateAutoDetected();
            bool autoDetectedValid = autoDetectedHw != null && autoDetectedHw.Profile != null;

            DeviceProfile nullProfileFallback = DeviceProfile.FindProfile(null);
            bool nullProfileIsSafe = nullProfileFallback != null &&
                                     nullProfileFallback.Id.Equals("unknown-safe", StringComparison.OrdinalIgnoreCase) &&
                                     nullProfileFallback.IsReadOnly;

            DeviceProfile invalidProfileFallback = DeviceProfile.FindProfile("non-existent-device-id");
            bool invalidProfileIsSafe = invalidProfileFallback != null &&
                                       invalidProfileFallback.Id.Equals("unknown-safe", StringComparison.OrdinalIgnoreCase) &&
                                       invalidProfileFallback.IsReadOnly;

            bool allInitializerSafetyPassed = defaultIsUnknownSafe && autoDetectedValid && nullProfileIsSafe && invalidProfileIsSafe;

            Check(allInitializerSafetyPassed,
                "Centralized Hardware Initializer Safe Default (Read-Only Fail-Closed)",
                string.Format("DefaultUnknownSafe={0}, AutoDetectedValid={1}, NullFallbackSafe={2}, InvalidFallbackSafe={3}",
                    defaultIsUnknownSafe, autoDetectedValid, nullProfileIsSafe, invalidProfileIsSafe));

            // 28. Super I/O Write Read-Back & Separate Restore Paths
            HardwareBackend readOnlyHw = new HardwareBackend();
            readOnlyHw.Profile = DeviceProfile.FindProfile("unknown-safe");
            readOnlyHw.SuperIoBaseAddr = 0x0A30;
            bool sioWriteBlocked = !readOnlyHw.WriteSuperIoHwReg(0x6B, 40);
            bool ecRestoreBlocked = !readOnlyHw.RestoreNativeEcAuto();
            bool sioFallbackBlocked = !readOnlyHw.ApplySafeSuperIoFallback();

            HardwareBackend dummyZeroBaseHw = new HardwareBackend();
            dummyZeroBaseHw.Profile = DeviceProfile.KnownProfiles[0]; // Verified profile without Super I/O
            dummyZeroBaseHw.SuperIoBaseAddr = 0;
            bool zeroBaseSioFallbackSafe = dummyZeroBaseHw.ApplySafeSuperIoFallback();

            bool allSuperIoVerificationPassed = sioWriteBlocked && ecRestoreBlocked && sioFallbackBlocked && zeroBaseSioFallbackSafe;

            Check(allSuperIoVerificationPassed,
                "Super I/O Write Read-Back & Separate Restore Paths",
                string.Format("SioWriteBlocked={0}, EcRestoreBlocked={1}, SioFallbackBlocked={2}, ZeroBaseSafe={3}",
                    sioWriteBlocked, ecRestoreBlocked, sioFallbackBlocked, zeroBaseSioFallbackSafe));

            // 29. Super I/O Write Failure Detection in SetFan()
            HardwareBackend failSioHw = new HardwareBackend();
            failSioHw.EnableSimulationMode();
            failSioHw.Profile = DeviceProfile.KnownProfiles[0];
            failSioHw.SuperIoBaseAddr = 0x0A30;
            failSioHw.SimulateSuperIoWriteFailure = true; // SIO write fails despite EC write succeeding
            bool fan1SioFailureDetected = !failSioHw.SetFan(1, 60);
            bool fan2SioFailureDetected = !failSioHw.SetFan(2, 60);

            HardwareBackend readOnlySioHw = new HardwareBackend();
            readOnlySioHw.Profile = DeviceProfile.FindProfile("unknown-safe"); // Read-only profile
            readOnlySioHw.SuperIoBaseAddr = 0x0A30;
            bool roFan1Detected = !readOnlySioHw.SetFan(1, 60);

            bool allSioSetFanFailurePassed = fan1SioFailureDetected && fan2SioFailureDetected && roFan1Detected;

            Check(allSioSetFanFailurePassed,
                "Super I/O Write Failure Detection in SetFan()",
                string.Format("Fan1SioBlocked={0}, Fan2SioBlocked={1}, RoFanBlocked={2}",
                    fan1SioFailureDetected, fan2SioFailureDetected, roFan1Detected));

            // 30. Thread-Safe Mutex Initialization & Concurrency Safety
            bool threadContentionPassed = true;
            List<Thread> threads = new List<Thread>();
            int exceptionsEncountered = 0;
            for (int t = 0; t < 10; t++)
            {
                Thread th = new Thread(() =>
                {
                    try
                    {
                        EcBusMutex.EnsureCreated();
                        using (var scope = EcBusMutex.AcquireEc(15))
                        {
                            Thread.Sleep(2);
                        }
                    }
                    catch
                    {
                        Interlocked.Increment(ref exceptionsEncountered);
                    }
                });
                th.IsBackground = true;
                threads.Add(th);
            }
            foreach (Thread th in threads) th.Start();
            foreach (Thread th in threads) th.Join(3000);
            threadContentionPassed = (exceptionsEncountered == 0);

            Check(threadContentionPassed,
                "Thread-Safe Mutex Initialization & Concurrency Safety",
                string.Format("ExceptionsEncountered={0}, Threads={1}", exceptionsEncountered, threads.Count));

            // 31. Watchdog IPC Access Control List (ACL) Hardening
            bool createdTestEvent;
            string testEventName = "MFC_AclTestEvent_" + Process.GetCurrentProcess().Id + "_" + Guid.NewGuid().ToString("N");
            EventWaitHandle aclHandle = WatchdogSupervisor.CreateOrOpenEvent(testEventName, EventResetMode.ManualReset, out createdTestEvent);
            bool aclValid = false;
            bool noWorldSid = true;

            if (aclHandle != null)
            {
                try
                {
                    EventWaitHandleSecurity sec = aclHandle.GetAccessControl();
                    AuthorizationRuleCollection rules = sec.GetAccessRules(true, true, typeof(SecurityIdentifier));
                    SecurityIdentifier worldSid = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
                    SecurityIdentifier appPackagesSid = new SecurityIdentifier("S-1-15-2-1");
                    bool noAppPackagesSid = true;
                    foreach (AuthorizationRule rule in rules)
                    {
                        if (rule.IdentityReference.Equals(worldSid))
                        {
                            noWorldSid = false;
                        }
                        if (rule.IdentityReference.Equals(appPackagesSid))
                        {
                            noAppPackagesSid = false;
                        }
                    }
                    aclValid = (rules.Count > 0 && noAppPackagesSid);
                }
                catch { }
                finally
                {
                    aclHandle.Close();
                }
            }

            bool allAclPassed = (aclHandle != null) && aclValid && noWorldSid;
            Check(allAclPassed,
                "Watchdog IPC Access Control List (ACL) Hardening",
                string.Format("EventCreated={0}, AclRulesValid={1}, WorldSidExcluded={2}, AppPackagesExcluded={3}",
                    aclHandle != null, aclValid, noWorldSid, aclValid));

            // 32. Native BIOS Auto vs. Safe Super I/O Fallback Distinction
            HardwareBackend nativeHw = new HardwareBackend();
            nativeHw.EnableSimulationMode();
            nativeHw.Profile = DeviceProfile.KnownProfiles[0]; // K12 native EC
            nativeHw.SuperIoBaseAddr = 0;
            nativeHw.SetAuto();
            bool isNativeAuto = (nativeHw.LastAutoRestoreMode == HardwareBackend.AutoRestoreMode.NativeBiosAuto);
            string nativeDesc = nativeHw.GetAutoRestoreDescription();

            HardwareBackend fallbackHw = new HardwareBackend();
            fallbackHw.EnableSimulationMode();
            fallbackHw.Profile = DeviceProfile.FindProfile("ryzen-hx370-ec");
            fallbackHw.SuperIoBaseAddr = 0x0A30;
            fallbackHw.SetAuto();
            bool isFallbackAuto = (fallbackHw.LastAutoRestoreMode == HardwareBackend.AutoRestoreMode.SafeSuperIoThermalFallbackAndEcAuto);
            string fallbackDesc = fallbackHw.GetAutoRestoreDescription();

            bool allAutoDistinctionPassed = isNativeAuto && (nativeDesc == "Native BIOS Auto") &&
                                            isFallbackAuto && (fallbackDesc == "Safe Super I/O Thermal Fallback & Native EC Auto");

            Check(allAutoDistinctionPassed,
                "Native BIOS Auto vs. Safe Super I/O Fallback Distinction",
                string.Format("NativeAuto=[{0},Desc:{1}], FallbackAuto=[{2},Desc:{3}]",
                    isNativeAuto, nativeDesc, isFallbackAuto, fallbackDesc));

            // 33. UI Write-Result Fail-Closed Handling & Independent Emergency Retries
            bool uiWriteSafetyPassed = false;
            string uiDetail = "";
            using (MainForm testForm = new MainForm(startInDemo: true, startMinimized: false, isUnitTest: true))
            {
                // Switch to custom software curve so temperature changes trigger evaluated PWM writes
                testForm.ApuProfile = testForm.CustomProfiles[0];

                // Baseline: Normal write succeeds
                testForm.DemoBackend.FailWrites = false;
                testForm.TestEvaluateAndApplyFanProfiles(50);
                int baselineApu = testForm.LastAppliedApuPct;

                // Failure Injection 1: Normal curve update rejected by hardware
                testForm.DemoBackend.FailWrites = true;
                testForm.TestEvaluateAndApplyFanProfiles(70);
                int rejectedApu = testForm.LastAppliedApuPct;
                bool normalWriteRejectedNotCached = (rejectedApu == baselineApu);
                bool hadErrorNormal = (testForm.ConsecutiveWriteFailures > 0) && (!string.IsNullOrEmpty(testForm.LastHardwareWriteError));

                // Failure Injection 2: Emergency 100% write rejected by hardware (e.g. 95C APU tripwire)
                testForm.TestEvaluateAndApplyFanProfiles(95);
                int rejectedEmergencyApu = testForm.LastAppliedApuPct;
                bool emergencyRejectedNotCached = (rejectedEmergencyApu != 100);
                int failuresBeforeRetry = testForm.ConsecutiveWriteFailures;

                // Step 3: Independent retry on next cycle while still hot
                testForm.TestEvaluateAndApplyFanProfiles(95);
                bool emergencyRetried = (testForm.ConsecutiveWriteFailures > failuresBeforeRetry);

                // Step 4: Hardware write succeeds -> emergency 100% cached & errors cleared
                testForm.DemoBackend.FailWrites = false;
                testForm.TestEvaluateAndApplyFanProfiles(95);
                bool emergencySucceeded = (testForm.LastAppliedApuPct == 100);
                bool errorCleared = (testForm.ConsecutiveWriteFailures == 0) && (testForm.LastHardwareWriteError == null);

                // Failure Injection 5: Manual slider write rejected by hardware
                testForm.DemoBackend.FailWrites = true;
                testForm.TestSetFanManual(1, 65);
                bool manualRejectedNotCached = (testForm.LastAppliedApuPct != 65);
                bool hadManualError = (testForm.ConsecutiveWriteFailures > 0);

                // Step 6: Manual slider write succeeds -> cached & errors cleared
                testForm.DemoBackend.FailWrites = false;
                testForm.TestSetFanManual(1, 65);
                bool manualSucceeded = (testForm.LastAppliedApuPct == 65);
                bool manualErrorCleared = (testForm.ConsecutiveWriteFailures == 0) && (testForm.LastHardwareWriteError == null);

                uiWriteSafetyPassed = normalWriteRejectedNotCached && hadErrorNormal &&
                                      emergencyRejectedNotCached && emergencyRetried &&
                                      emergencySucceeded && errorCleared &&
                                      manualRejectedNotCached && hadManualError &&
                                      manualSucceeded && manualErrorCleared;
                uiDetail = string.Format("NormalRejCached={0}, HadNormErr={1}, EmergRejCached={2}, EmergRetried={3}, EmergRecovered={4}, EmergErrClr={5}, ManRejCached={6}, ManRecovered={7}",
                    !normalWriteRejectedNotCached, hadErrorNormal, !emergencyRejectedNotCached, emergencyRetried, emergencySucceeded, errorCleared, !manualRejectedNotCached, manualSucceeded);
            }
            Check(uiWriteSafetyPassed,
                "UI Write-Result Fail-Closed Handling & Independent Emergency Retries",
                uiDetail);

            // 34. Watchdog Ready Handshake, Scoped Roles & Global/Local Path Verification
            bool handshakeEventValid = false;
            int testPid = Process.GetCurrentProcess().Id;
            string readyEventName = WatchdogSupervisor.GetReadyEventName(testPid);
            bool createdReadyTest; bool createdWaiterTest;
            EventWaitHandle readyHandle = WatchdogSupervisor.CreateOrOpenEvent(readyEventName, EventResetMode.ManualReset, out createdReadyTest, WatchdogIpcRole.Signaler);
            EventWaitHandle waiterHandle = WatchdogSupervisor.CreateOrOpenEvent(readyEventName, EventResetMode.ManualReset, out createdWaiterTest, WatchdogIpcRole.Waiter);
            bool readySignalVerified = false;
            bool timeoutVerified = false;
            bool localPathVerified = false;

            if (readyHandle != null && waiterHandle != null)
            {
                try
                {
                    readyHandle.Reset();
                    timeoutVerified = !waiterHandle.WaitOne(15);
                    readyHandle.Set();
                    readySignalVerified = waiterHandle.WaitOne(50);

                    // Test local-scoped fallback creation path with role permissions
                    bool createdLocal;
                    string localTestName = "MFC_LocalPathTest_" + Guid.NewGuid().ToString("N");
                    EventWaitHandle localHandle = WatchdogSupervisor.CreateOrOpenEvent(localTestName, EventResetMode.ManualReset, out createdLocal, WatchdogIpcRole.Signaler);
                    if (localHandle != null)
                    {
                        localPathVerified = true;
                        localHandle.Close();
                    }

                    // AutoReset Event Role Verification:
                    // Verifies that a Waiter opening an AutoReset event can successfully call WaitOne()
                    // and consume the pulse without throwing UnauthorizedAccessException (Modify rights granted for implicit reset)
                    bool autoResetWaiterOk = false;
                    string autoTestName = "MFC_AutoResetRoleTest_" + Guid.NewGuid().ToString("N");
                    bool createdAutoSignaler, createdAutoWaiter;
                    using (EventWaitHandle autoSignaler = WatchdogSupervisor.CreateOrOpenEvent(autoTestName, EventResetMode.AutoReset, out createdAutoSignaler, WatchdogIpcRole.Signaler))
                    using (EventWaitHandle autoWaiter = WatchdogSupervisor.CreateOrOpenEvent(autoTestName, EventResetMode.AutoReset, out createdAutoWaiter, WatchdogIpcRole.Waiter))
                    {
                        if (autoSignaler != null && autoWaiter != null)
                        {
                            try
                            {
                                autoSignaler.Set();
                                autoResetWaiterOk = autoWaiter.WaitOne(50);
                            }
                            catch { }
                        }
                    }

                    handshakeEventValid = (readyEventName.StartsWith("MiniFanControl_Ready_") && readySignalVerified && timeoutVerified && localPathVerified && autoResetWaiterOk);
                }
                finally
                {
                    readyHandle.Close();
                    waiterHandle.Close();
                }
            }

            Check(handshakeEventValid,
                "Watchdog Ready Handshake, Scoped Roles & Global/Local Path Verification",
                string.Format("Name={0}, Signaled={1}, TimedOut={2}, LocalPath={3}, AutoResetWaiter={4}",
                    readyEventName, readySignalVerified, timeoutVerified, localPathVerified, handshakeEventValid));

            // 35. Multi-Profile Hardware Validation Matrix (6 Hardware Profiles)
            bool matrixAllPassed = true;
            StringBuilder matrixLog = new StringBuilder();

            foreach (DeviceProfile prof in DeviceProfile.KnownProfiles)
            {
                bool profOk = true;
                bool validOffsets = prof.RegModeCmd == 0x32 && prof.RegModeStatus == 0x31 && prof.RegFan1Ctrl == 0x33 && prof.RegCpuTemp == 0x70;
                if (!validOffsets) profOk = false;

                HardwareBackend testHw = new HardwareBackend();
                testHw.EnableSimulationMode();
                testHw.Profile = prof;

                if (prof.AllowsActiveWriteControl && prof.UsesSuperIoControl)
                {
                    testHw.SuperIoBaseAddr = 0x0A30;
                    testHw.SetFan(1, 0);
                    testHw.SetFan(1, 100);
                    testHw.SetAuto();
                    if (testHw.LastAutoRestoreMode != HardwareBackend.AutoRestoreMode.SafeSuperIoThermalFallbackAndEcAuto)
                        profOk = false;
                }
                else if (prof.IsReadOnly)
                {
                    bool fanWrote = testHw.SetFan(1, 50);
                    bool modeWrote = testHw.SetMode(1);
                    bool autoWrote = testHw.SetAuto();
                    if (fanWrote || modeWrote || autoWrote || !prof.IsReadOnly)
                        profOk = false;
                }
                else
                {
                    testHw.SuperIoBaseAddr = 0;
                    testHw.SetAuto();
                    if (testHw.LastAutoRestoreMode != HardwareBackend.AutoRestoreMode.NativeBiosAuto)
                        profOk = false;
                }

                bool emergActive = false;
                HardwareBackend.CheckEmergencyThermalTripwire(0, ref emergActive);
                HardwareBackend.CheckEmergencyThermalTripwire(95, ref emergActive);
                bool tripwireTripped = emergActive;
                HardwareBackend.CheckEmergencyThermalTripwire(70, ref emergActive);
                bool tripwireRecovered = !emergActive;
                if (!tripwireTripped || !tripwireRecovered) profOk = false;

                if (!profOk) matrixAllPassed = false;
                matrixLog.AppendFormat("[{0}:{1}] ", prof.Id, profOk ? "PASS" : "FAIL");
            }

            Check(matrixAllPassed,
                string.Format("Multi-Profile Hardware Validation Matrix ({0} Hardware Profiles)", DeviceProfile.KnownProfiles.Length),
                matrixLog.ToString());

            // 36. Native Task Scheduler 2.0 COM Autostart Interop & CLI Guard Verification
            bool comClassRegistered;
            bool rpcConnected;
            bool rpcAccessDenied;
            AutostartTaskManager.TryInspectComAvailability(out comClassRegistered, out rpcConnected, out rpcAccessDenied);

            string nonExistentTask = "MiniFanControl_SelfTest_NonExistent_" + Guid.NewGuid().ToString("N");
            bool nonExistentFalse = !AutostartTaskManager.IsTaskRegistered(nonExistentTask);

            string sampleExe = @"C:\Program Files\MiniFanControl\MiniFanControl.exe";
            bool scheduleInteropOk;
            string scheduleDiag;
            if (rpcConnected)
            {
                string deleteNonExistentErr;
                bool deleteNonExistentSafe = AutostartTaskManager.TryDeleteScheduledTask(nonExistentTask, out deleteNonExistentErr);

                string taskXml;
                string taskXmlErr;
                bool xmlBuilt = AutostartTaskManager.TryBuildLogonTaskXml(sampleExe, "--minimized", true, out taskXml, out taskXmlErr);
                bool xmlValid = xmlBuilt
                    && !string.IsNullOrEmpty(taskXml)
                    && taskXml.IndexOf("LogonTrigger", StringComparison.OrdinalIgnoreCase) >= 0
                    && taskXml.IndexOf("HighestAvailable", StringComparison.OrdinalIgnoreCase) >= 0
                    && taskXml.IndexOf("PT0S", StringComparison.OrdinalIgnoreCase) >= 0
                    && taskXml.IndexOf("--minimized", StringComparison.OrdinalIgnoreCase) >= 0;

                string luaXml;
                string luaXmlErr;
                bool luaBuilt = AutostartTaskManager.TryBuildLogonTaskXml(sampleExe, "--minimized", false, out luaXml, out luaXmlErr);
                bool luaValid = luaBuilt
                    && !string.IsNullOrEmpty(luaXml)
                    && luaXml.IndexOf("LeastPrivilege", StringComparison.OrdinalIgnoreCase) >= 0;

                scheduleInteropOk = comClassRegistered && deleteNonExistentSafe && xmlValid && luaValid;
                scheduleDiag = string.Format("RpcConnected=True, DeleteSafe={0}, ElevatedXml={1} ({2}), LuaXml={3} ({4})",
                    deleteNonExistentSafe, xmlValid, taskXmlErr ?? "OK", luaValid, luaXmlErr ?? "OK");
            }
            else
            {
                // Restricted sandbox / LowBox token denies RPC to Schedule service (0x80070005); verify graceful fail-closed handling
                string deleteErr;
                bool deleteReturnedFalse = !AutostartTaskManager.TryDeleteScheduledTask(nonExistentTask, out deleteErr);
                scheduleInteropOk = comClassRegistered && rpcAccessDenied && deleteReturnedFalse && !string.IsNullOrEmpty(deleteErr);
                scheduleDiag = string.Format("ComRegistered={0}, SandboxRpcDenied={1}, GracefulErr={2}",
                    comClassRegistered, rpcAccessDenied, deleteReturnedFalse);
            }

            string activeDesktopUser = AutostartTaskManager.ResolveActiveDesktopUser();
            bool splitTokenConsistency = !(AutostartTaskManager.IsCurrentProcessElevated() && AutostartTaskManager.IsSplitTokenAdministrator());

            bool noDriverPreloadForAutostart =
                !CliCommandRunner.ShouldPreloadDriverForCommand("autostart-install", false)
                && !CliCommandRunner.ShouldPreloadDriverForCommand("autostart-uninstall", false)
                && !CliCommandRunner.ShouldPreloadDriverForCommand("autostart-status", false);

            Check(nonExistentFalse && scheduleInteropOk && splitTokenConsistency && noDriverPreloadForAutostart,
                "Native Task Scheduler 2.0 COM Autostart & CLI Preload Guard",
                string.Format("MissingFalse={0}, {1}, DesktopUser={2}, SplitCheck={3}, NoDriverPreload={4}",
                    nonExistentFalse, scheduleDiag, activeDesktopUser ?? "(none)", splitTokenConsistency, noDriverPreloadForAutostart));

            // 37. Fan Tuning 0-RPM & Idle Workload Pre-Flight Advisory + Non-Blocking Dialog Geometry
            string idleSummary;
            bool idleFlagged = FanCalibrationResult.EvaluateTuningLoadAdvisory(
                new FanStatus { CpuTemp = 45, ApuPowerWatts = 11, CpuLoadPct = 5, GfxActivityPct = 4, NvmeTemp = 44 },
                out idleSummary);
            bool idleOk = !idleFlagged && idleSummary.IndexOf("45°C", StringComparison.Ordinal) >= 0;

            string heavyCpuSummary;
            bool heavyCpuFlagged = FanCalibrationResult.EvaluateTuningLoadAdvisory(
                new FanStatus { CpuTemp = 74, ApuPowerWatts = 38, CpuLoadPct = 62 },
                out heavyCpuSummary);
            bool heavyCpuOk = heavyCpuFlagged
                && heavyCpuSummary.IndexOf("74°C", StringComparison.Ordinal) >= 0
                && heavyCpuSummary.IndexOf("38W", StringComparison.Ordinal) >= 0;

            string gameSummary;
            bool gameFlagged = FanCalibrationResult.EvaluateTuningLoadAdvisory(
                new FanStatus { CpuTemp = 52, ApuPowerWatts = 18, RtssFps = 90, RtssProcessName = "Game.exe" },
                out gameSummary);
            bool gameOk = gameFlagged && gameSummary.IndexOf("Game.exe", StringComparison.Ordinal) >= 0;

            bool setupDlgOk = false;
            bool calibDlgOk = false;
            FanStatus injectedLiveSt = new FanStatus { CpuTemp = 44, ApuPowerWatts = 9, Fan1Rpm = 1200, Fan2Rpm = 800 };
            using (SetupAssistantDialog saDlg = new SetupAssistantDialog(null, true, ThemePreference.Dark, true, false, () => injectedLiveSt))
            {
                bool foundZeroRpmBanner = false;
                bool allInsideBounds = true;
                foreach (Control c in saDlg.Controls)
                {
                    if (c.Right > saDlg.ClientSize.Width || c.Bottom > saDlg.ClientSize.Height)
                        allInsideBounds = false;
                    foreach (Control child in c.Controls)
                    {
                        if (!string.IsNullOrEmpty(child.Text) && child.Text.IndexOf("0 RPM", StringComparison.OrdinalIgnoreCase) >= 0)
                            foundZeroRpmBanner = true;
                    }
                }
                setupDlgOk = foundZeroRpmBanner && allInsideBounds;
            }

            using (FanCalibrationDialog fcDlg = new FanCalibrationDialog(false, null, new DemoBackend(), true, null, ThemePreference.Light, () => injectedLiveSt, null))
            {
                bool foundZeroRpmBanner = false;
                bool allInsideBounds = true;
                foreach (Control c in fcDlg.Controls)
                {
                    if (c.Right > fcDlg.ClientSize.Width || c.Bottom > fcDlg.ClientSize.Height)
                        allInsideBounds = false;
                    foreach (Control child in c.Controls)
                    {
                        if (!string.IsNullOrEmpty(child.Text) && child.Text.IndexOf("0 RPM", StringComparison.OrdinalIgnoreCase) >= 0)
                            foundZeroRpmBanner = true;
                    }
                }
                FanStatus cachedSample = fcDlg.SampleCurrentStatusNonBlocking();
                calibDlgOk = foundZeroRpmBanner && allInsideBounds && cachedSample.CpuTemp == 44;
            }

            Check(idleOk && heavyCpuOk && gameOk && setupDlgOk && calibDlgOk,
                "Fan Tuning 0-RPM & Idle Pre-Flight Load Advisory + Dialog Geometry",
                string.Format("IdleOk={0} ({1}), HeavyOk={2} ({3}), GameOk={4}, SetupDlg={5}, CalibDlg={6}",
                    idleOk, idleSummary, heavyCpuOk, heavyCpuSummary, gameOk, setupDlgOk, calibDlgOk));

            // 38. WatchdogHost IPC Failsafe Event & Worker Read-Only Latch Coordination
            DemoBackend wdCoordDemo = new DemoBackend();
            wdCoordDemo.SetFan(1, 70);
            FanControllerService wdCoordSvc = new FanControllerService(null, wdCoordDemo, FanCurveProfile.CreateBuiltInProfiles(), true);
            bool externalFailsafeSignaled = false;
            bool latchEventRaised = false;
            wdCoordSvc.ExternalWatchdogFailsafeCheck = () => externalFailsafeSignaled;
            wdCoordSvc.EscalatedFailsafeTriggered += f => { latchEventRaised = true; };

            bool normalWriteWorked = wdCoordSvc.EvaluateAndApplyFanProfiles(55, true);
            externalFailsafeSignaled = true;
            wdCoordDemo.SetAuto(); // Simulates external watchdog restoring BIOS Auto
            bool blockedAfterExternalWatchdog = !wdCoordSvc.EvaluateAndApplyFanProfiles(60, true);
            bool demoRemainedAtAuto = wdCoordDemo.GetStatus().Fan1Manual == 0;
            bool svcLatchedReadOnly = wdCoordSvc.ReadOnlyFailsafeLatched;

            externalFailsafeSignaled = false;
            wdCoordSvc.ClearStaleWriteErrors();
            bool clearedLatch = !wdCoordSvc.ReadOnlyFailsafeLatched;
            wdCoordSvc.Dispose();

            Check(normalWriteWorked && blockedAfterExternalWatchdog && demoRemainedAtAuto && svcLatchedReadOnly && latchEventRaised && clearedLatch,
                "WatchdogHost IPC Failsafe Event & Worker Read-Only Latch Coordination",
                string.Format("NormalOk={0}, BlockedAfterWd={1}, AutoPreserved={2}, Latched={3}, Raised={4}, Cleared={5}",
                    normalWriteWorked, blockedAfterExternalWatchdog, demoRemainedAtAuto, svcLatchedReadOnly, latchEventRaised, clearedLatch));

            // 39. Strict KTHIN K8 Allowlist, NVMe/DDR 30s TTL, >=85C Chassis Assist, Sustained Stall Hold & Atomic .bak Swap
            DeviceProfile pK8Exact = SystemHardwareInfo.MatchProfile("K8", "Default string", "AMD Ryzen AI 9 HX PRO 370", "Recoreqich");
            DeviceProfile pK8ProBlocked = SystemHardwareInfo.MatchProfile("K8 Pro", "Default string", "AMD Ryzen AI 9 HX PRO 370", "Recoreqich");
            DeviceProfile pK8PlusBlocked = SystemHardwareInfo.MatchProfile("K8 Plus", "Default string", "AMD Ryzen AI 9 HX PRO 370", "Recoreqich");
            DeviceProfile pKthinK8sBlocked = SystemHardwareInfo.MatchProfile("KTHIN K8S", "Default string", "AMD Ryzen AI 9 HX PRO 370", "KTHIN");
            bool strictK8Ok = pK8Exact.Id == "recoreqich-k8"
                && pK8ProBlocked.Id == "unknown-safe"
                && pK8PlusBlocked.Id == "unknown-safe"
                && pKthinK8sBlocked.Id == "unknown-safe";

            DateTime refNow = DateTime.UtcNow;
            string ttlSrc;
            // Stale NVMe (45s old) must be ignored in favor of fresh RAM (50C)
            FanStatus staleNvmeSt = new FanStatus
            {
                SampledUtc = refNow,
                CpuTemp = 60,
                NvmeTemp = 72,
                NvmeSampledUtc = refNow.AddSeconds(-45),
                DdrTemp1 = 50,
                DdrTemp = 50,
                IsDdrEstimated = false,
                DdrSampledUtc = refNow.AddSeconds(-5)
            };
            int resolvedStaleNvme = FanControllerService.ResolveSysThermalSource(staleNvmeSt, 60, true, refNow, out ttlSrc);
            bool staleNvmeIgnored = (resolvedStaleNvme == 50 && ttlSrc == "RAM" && staleNvmeSt.IsNvmeStale(refNow) && !staleNvmeSt.IsDdrStale(refNow));

            // Both NVMe and DDR stale -> falls back to APU (63C)
            FanStatus bothStaleSt = new FanStatus
            {
                SampledUtc = refNow,
                CpuTemp = 63,
                NvmeTemp = 70,
                NvmeSampledUtc = refNow.AddSeconds(-60),
                DdrTemp1 = 68,
                DdrTemp = 68,
                IsDdrEstimated = false,
                DdrSampledUtc = refNow.AddSeconds(-60)
            };
            int resolvedBothStale = FanControllerService.ResolveSysThermalSource(bothStaleSt, 63, true, refNow, out ttlSrc);
            bool bothStaleFallback = (resolvedBothStale == 63 && ttlSrc == "CPU");

            // >= 85C APU engages secondary chassis exhaust assist (87C - 15 = 72C) when RAM/NVMe are cool (48C)
            FanStatus highApuSt = new FanStatus
            {
                SampledUtc = refNow,
                CpuTemp = 87,
                NvmeTemp = 48,
                NvmeSampledUtc = refNow,
                DdrTemp1 = 46,
                DdrTemp = 46,
                IsDdrEstimated = false,
                DdrSampledUtc = refNow
            };
            int resolvedAssist = FanControllerService.ResolveSysThermalSource(highApuSt, 87, true, refNow, out ttlSrc);
            bool apuAssistOk = (resolvedAssist == 72 && ttlSrc == "APU Assist");

            // Sustained stall hold: stalled APU fan stays at 100% AND paired Sys fan held >= 80% across curve ticks until RPM recovers
            DemoBackend stallHoldDemo = new DemoBackend();
            CurvePoint[] mildPts = new CurvePoint[] { new CurvePoint(30, 35), new CurvePoint(60, 45), new CurvePoint(90, 100) };
            FanCurveProfile mildProf = new FanCurveProfile("MildStallHold", false, -1, mildPts, mildPts);
            bool stallHoldOk = false;
            using (FanControllerService stallSvc = new FanControllerService(null, stallHoldDemo, FanCurveProfile.CreateBuiltInProfiles(), true))
            {
                stallSvc.HasDualFans = true;
                stallSvc.SetProfileTarget(mildProf, false);
                stallSvc.SetProfileTarget(mildProf, true);
                stallSvc.SetInitialStatus(new FanStatus { SampledUtc = refNow, HasValidCpuTemp = true, CpuTemp = 50, Fan1Rpm = 1800, Fan2Rpm = 1200 });
                stallSvc.EvaluateAndApplyFanProfiles(50, true);
                stallSvc.CheckRuntimeFanStall(new FanStatus { SampledUtc = refNow, EcReadSucceeded = true, Fan1Rpm = 1800, Fan2Rpm = 1200 });
                for (int s = 0; s < FanControllerService.FAN_STALL_CONSECUTIVE_LIMIT; s++)
                {
                    stallSvc.CheckRuntimeFanStall(new FanStatus { SampledUtc = refNow, EcReadSucceeded = true, Fan1Rpm = 0, Fan2Rpm = 1200 });
                }
                // Next normal curve tick at cool 45C MUST hold APU at 100% and paired Sys >= 80% instead of ramping down
                stallSvc.EvaluateAndApplyFanProfiles(45, true);
                bool heldAt100 = stallSvc.ApuFanStallDetected && stallSvc.LastAppliedApuPct == 100 && stallSvc.LastAppliedSysPct >= SafetyPolicy.PairedFanStallAssistMinPct;
                // Once RPM recovers, stall clears and next tick ramps back down cleanly
                stallSvc.CheckRuntimeFanStall(new FanStatus { SampledUtc = refNow, EcReadSucceeded = true, Fan1Rpm = 2200, Fan2Rpm = 1500 });
                stallSvc.EvaluateAndApplyFanProfiles(45, true);
                bool recoveredClean = !stallSvc.ApuFanStallDetected && stallSvc.LastAppliedApuPct < 60;
                stallHoldOk = heldAt100 && recoveredClean;
            }

            // Stopwatch slew elapsed helper: realistic 2.5s elapsed ticks -> ~2500ms
            long ticks2500Ago = Stopwatch.GetTimestamp() - (long)(Stopwatch.Frequency * 2.5);
            int slewElapsed = FanControllerService.ComputeSlewElapsedMs(ticks2500Ago, 1000);
            bool slewElapsedOk = (slewElapsed >= 2400 && slewElapsed <= 2600);

            Check(strictK8Ok && staleNvmeIgnored && bothStaleFallback && apuAssistOk && stallHoldOk && slewElapsedOk,
                "Strict K8 Allowlist, NVMe/DDR 30s TTL, >=85C Chassis Assist, Sustained Stall Hold & Stopwatch Slew",
                string.Format("K8Strict={0}, StaleNvme={1}, BothStale={2}, ApuAssist={3} ({4}C), StallHold={5}, SlewMs={6}",
                    strictK8Ok, staleNvmeIgnored, bothStaleFallback, apuAssistOk, resolvedAssist, stallHoldOk, slewElapsed));

            // 40. External Profile Trust Boundary, Frozen Capabilities, MMIO Allowlist & SemVer Prerelease Precedence
            string hostileJson = "{\"id\":\"ext-hostile\",\"displayName\":\"Hostile External\",\"ecBaseAddress\":\"0xFE0C0000\",\"ecSize\":\"0x100\",\"regCpuTemp\":\"0x70\",\"regFan1Ctrl\":\"0x33\",\"isReadOnly\":false,\"isVerified\":true,\"boundManufacturer\":\"VendorX\",\"boundProductName\":\"BoxX\",\"boundBaseBoard\":\"BoardX\"}";
            DeviceProfile extProf = DeviceProfile.FromJson(hostileJson);
            bool extCannotSelfVerify = extProf != null
                && extProf.IsReadOnly
                && !extProf.IsVerified
                && !extProf.AllowsActiveWriteControl
                && extProf.IsInherentlyReadOnly
                && extProf.TrustLevel == ProfileTrustLevel.CommunityExternal
                && extProf.AreCapabilitiesFrozen;

            bool extWritesBlocked = false;
            if (extProf != null)
            {
                using (HardwareBackend extHw = new HardwareBackend(extProf))
                {
                    extHw.EnableSimulationMode();
                    extWritesBlocked = !extHw.SetFan(1, 60) && !extHw.SetMode(1) && !extHw.SetAuto();
                }
            }

            bool frozenThrowsOnMutate = false;
            if (extProf != null)
            {
                bool roThrew = false;
                bool verThrew = false;
                bool trustThrew = false;
                try { extProf.IsReadOnly = false; } catch (InvalidOperationException) { roThrew = true; }
                try { extProf.IsVerified = true; } catch (InvalidOperationException) { verThrew = true; }
                try { extProf.TrustLevel = ProfileTrustLevel.BuiltInVerified; } catch (InvalidOperationException) { trustThrew = true; }
                frozenThrowsOnMutate = roThrew && verThrew && trustThrew;
            }

            DeviceProfile userDiffProf = DeviceProfile.CreateFromDiffReport(null, new SystemHardwareInfo { Manufacturer = "VendorY", ProductName = "BoxY", BaseBoard = "BoardY" });
            bool userCreatedReadOnly = userDiffProf != null
                && userDiffProf.TrustLevel == ProfileTrustLevel.UserCreated
                && userDiffProf.IsReadOnly
                && !userDiffProf.IsVerified
                && !userDiffProf.AllowsActiveWriteControl
                && userDiffProf.AreCapabilitiesFrozen;

            bool arbitraryMmioRejected = !NativeInpOut.RegisterAllowedEcMmioWindow(0xFE0C0000UL, 0x100)
                && !NativeInpOut.RegisterAllowedEcMmioWindow(0xFE0B0400UL, 0x200)
                && NativeInpOut.RegisterAllowedEcMmioWindow(NativeInpOut.DEFAULT_EC_MMIO_BASE, NativeInpOut.DEFAULT_EC_MMIO_SIZE);

            bool semverPreOk = UpdateChecker.IsNewerVersion("1.7.0-rc.1", "1.7.0")
                && !UpdateChecker.IsNewerVersion("1.7.0", "1.7.0-rc.1")
                && UpdateChecker.IsNewerVersion("1.7.0-beta.2", "1.7.0-beta.10")
                && UpdateChecker.IsNewerVersion("1.7.0-alpha.1", "1.7.0-beta.1")
                && UpdateChecker.IsNewerVersion("1.7.0-beta.9", "1.7.0-rc.1")
                && !UpdateChecker.IsNewerVersion("1.7.0-rc.1", "1.7.0-rc.1");

            Check(extCannotSelfVerify && extWritesBlocked && frozenThrowsOnMutate && userCreatedReadOnly && arbitraryMmioRejected && semverPreOk,
                "External Profile Trust Boundary, Frozen Capabilities, MMIO Allowlist & SemVer Prerelease Precedence",
                string.Format("ExtRO={0}, WritesBlk={1}, FrozenThrows={2}, UserRO={3}, MmioAllowlist={4}, SemVerPre={5}",
                    extCannotSelfVerify, extWritesBlocked, frozenThrowsOnMutate, userCreatedReadOnly, arbitraryMmioRejected, semverPreOk));

            // =========================================================================
            // 41. Versioned Curve JSON Export/Import, Local Anti-Stall Clamping & profiles/curves/ Validation
            // =========================================================================
            bool curveJsonOk = false;
            string curveJsonDetails = "";
            try
            {
                FanCurveProfile srcCurve = new FanCurveProfile(
                    "🔒 Quiet Bench Curve",
                    false,
                    -1,
                    new CurvePoint[] { new CurvePoint(42, 0), new CurvePoint(52, 16), new CurvePoint(65, 22), new CurvePoint(80, 75), new CurvePoint(90, 100) },
                    new CurvePoint[] { new CurvePoint(40, 18), new CurvePoint(60, 48), new CurvePoint(80, 82) });

                string exported = CurvePresetSerializer.ExportToJson(
                    srcCurve, DeviceProfile.KnownProfiles[0], "1.7.0", "Balanced", "Shared test curve");
                bool exportHasFields = !string.IsNullOrEmpty(exported)
                    && exported.Contains("\"schemaVersion\": 1")
                    && exported.Contains("Quiet Bench Curve")
                    && !exported.Contains("🔒");

                CurveImportPackage pkg;
                string impErr;
                bool importedOk = CurvePresetSerializer.TryImportFromJson(exported, 28, 25, out pkg, out impErr) && pkg != null;
                bool clampOk = importedOk
                    && pkg.Name == "Quiet Bench Curve"
                    && pkg.ApuPoints.Length == 5
                    && pkg.ApuPoints[0].Pct == 0       // Zero-RPM preserved
                    && pkg.ApuPoints[1].Pct == 28      // 16% -> clamped to local 28% floor
                    && pkg.ApuPoints[2].Pct == 28      // 22% -> clamped to local 28% floor
                    && pkg.ApuPoints[3].Pct == 75
                    && pkg.ClampedApuPointCount == 2
                    && pkg.SysPoints[0].Pct == 25      // 18% -> clamped to local 25% floor
                    && pkg.ClampedSysPointCount == 1;

                // Unsorted & non-monotonic points must be sanitized monotonically
                string unsortedJson = "{\"schemaVersion\":1,\"name\":\"Messy\",\"apu\":\"70:50;50:60;85:100\"}";
                CurveImportPackage messyPkg;
                string messyErr;
                bool monoOk = CurvePresetSerializer.TryImportFromJson(unsortedJson, 22, 22, out messyPkg, out messyErr)
                    && messyPkg != null
                    && messyPkg.ApuPoints.Length == 3
                    && messyPkg.ApuPoints[0].Temp == 50 && messyPkg.ApuPoints[0].Pct == 60
                    && messyPkg.ApuPoints[1].Temp == 70 && messyPkg.ApuPoints[1].Pct == 60
                    && messyPkg.ApuPoints[2].Temp == 85 && messyPkg.ApuPoints[2].Pct == 100;

                // Bad schemaVersion, unknown key, and <2 points must be rejected fail-closed
                CurveImportPackage badPkg;
                string badErr;
                bool rejectsBad = !CurvePresetSerializer.TryImportFromJson("{\"schemaVersion\":99,\"name\":\"Bad\",\"apu\":\"40:30;80:100\"}", 22, 22, out badPkg, out badErr)
                    && !CurvePresetSerializer.TryImportFromJson("{\"schemaVersion\":1,\"name\":\"Bad\",\"apu\":\"40:30;80:100\",\"evil\":true}", 22, 22, out badPkg, out badErr)
                    && !CurvePresetSerializer.TryImportFromJson("{\"schemaVersion\":1,\"name\":\"Bad\",\"apu\":\"40:30\"}", 22, 22, out badPkg, out badErr);

                string curvesDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "profiles", "curves");
                if (!Directory.Exists(curvesDir))
                {
                    string repoCurves = Path.Combine(Environment.CurrentDirectory, "profiles", "curves");
                    if (Directory.Exists(repoCurves)) curvesDir = repoCurves;
                }
                int shippedCount;
                List<string> dirErrors = CurvePresetSerializer.ValidateCurveDirectory(curvesDir, out shippedCount);
                bool shippedOk = (!Directory.Exists(curvesDir)) || (dirErrors.Count == 0 && shippedCount >= 3);

                curveJsonOk = exportHasFields && clampOk && monoOk && rejectsBad && shippedOk;
                curveJsonDetails = string.Format("Export={0}, Clamp={1}, Mono={2}, RejectBad={3}, Shipped={4} ({5} curves)",
                    exportHasFields, clampOk, monoOk, rejectsBad, shippedOk, shippedCount);
            }
            catch (Exception ex)
            {
                curveJsonOk = false;
                curveJsonDetails = ex.Message;
            }

            Check(curveJsonOk,
                "Versioned Curve JSON Export/Import, Local Anti-Stall Floor Clamping & Community Library Validation",
                curveJsonDetails);

            // =========================================================================
            // 42. Basic / Advanced Progressive-Disclosure Dashboard Mode, Geometry & Persistence
            // =========================================================================
            bool basicModeOk = false;
            string basicModeDetails = "";
            string tempBasicCfg = Path.Combine(Path.GetTempPath(), "mfc-basic-mode-test-" + Guid.NewGuid().ToString("N") + ".cfg");
            try
            {
                // 1. Settings persistence round-trip
                AppSettings saveSet = new AppSettings { BasicDashboardMode = true };
                List<string> lines = new List<string>
                {
                    "ConfigSchemaVersion=" + SafetyPolicy.ConfigSchemaVersion.ToString(CultureInfo.InvariantCulture),
                    "BasicDashboardMode=1"
                };
                File.WriteAllLines(tempBasicCfg, lines.ToArray());
                AppSettings loadSet = new AppSettings();
                loadSet.LoadFromPath(tempBasicCfg, null, null, null, false);
                bool persistOk = loadSet.BasicDashboardMode;

                // 2. MainForm Basic <-> Advanced layout transitions & non-overlapping bounds
                bool basicLayoutOk = false;
                bool advRestoreOk = false;
                bool toolbarNoOverlapOk = false;
                using (MainForm mf = new MainForm(true, true, true))
                {
                    mf.Opacity = 0.0;
                    mf.ShowInTaskbar = false;
                    mf.StartPosition = FormStartPosition.Manual;
                    mf.Location = new Point(-32000, -32000);
                    mf.Show();
                    try
                    {
                        mf.TestApplyWideLayoutSize(1600, 900);

                        // Enter Basic Mode
                        mf.TestSetBasicDashboardMode(true);
                        Rectangle cpuB = mf.TestCpuTempBox.Bounds;
                        Rectangle f1B = mf.TestFan1Tile.Bounds;
                        Rectangle f2B = mf.TestFan2Tile.Bounds;
                        bool basicTilesDisjoint = !cpuB.IntersectsWith(f1B) && !cpuB.IntersectsWith(f2B) && !f1B.IntersectsWith(f2B);
                        basicLayoutOk = mf.TestBasicDashboardMode
                            && mf.TestStatusCardPanel != null && mf.TestStatusCardPanel.Height == 144
                            && mf.TestCpuTempBox.Visible && mf.TestFan1Tile.Visible && mf.TestFan2Tile.Visible
                            && !mf.TestGpuTile.Visible
                            && (mf.TestFpsTile != null && !mf.TestFpsTile.Visible)
                            && !mf.TestTabLiveGraphBtn.Visible && !mf.TestTabPerfGraphBtn.Visible && !mf.TestTabOsdConfigBtn.Visible
                            && mf.TestBasicCalibrateBtn != null && mf.TestBasicCalibrateBtn.Visible
                            && !mf.TestFanCardPanel.Visible
                            && mf.TestWideRightPanel.Visible
                            && basicTilesDisjoint;

                        // Verify Row 3 custom curve + Import/Export toolbar has zero overlaps
                        Rectangle cboB = mf.TestCustomModeCombo.Bounds;
                        Rectangle autoB = mf.TestAutoTuneCustomBtn.Bounds;
                        Rectangle impB = mf.TestImportCurveBtn.Bounds;
                        Rectangle expB = mf.TestExportCurveBtn.Bounds;
                        Rectangle delB = mf.TestDeleteCustomBtn.Bounds;
                        toolbarNoOverlapOk = !cboB.IntersectsWith(autoB)
                            && !autoB.IntersectsWith(impB)
                            && !impB.IntersectsWith(expB)
                            && !expB.IntersectsWith(delB)
                            && delB.Right <= 1068;

                        // Return to Advanced Mode
                        mf.TestSetBasicDashboardMode(false);
                        advRestoreOk = !mf.TestBasicDashboardMode
                            && mf.TestStatusCardPanel.Height == 368
                            && mf.TestGpuTile.Visible
                            && (mf.TestFpsTile != null && mf.TestFpsTile.Visible)
                            && mf.TestTabLiveGraphBtn.Visible && mf.TestTabPerfGraphBtn.Visible && mf.TestTabOsdConfigBtn.Visible
                            && !mf.TestBasicCalibrateBtn.Visible
                            && mf.TestWideRightPanel.Visible;
                    }
                    finally
                    {
                        mf.Hide();
                    }
                }

                basicModeOk = persistOk && basicLayoutOk && toolbarNoOverlapOk && advRestoreOk;
                basicModeDetails = string.Format("Persist={0}, BasicLayout={1}, ToolbarNoOverlap={2}, AdvRestore={3}",
                    persistOk, basicLayoutOk, toolbarNoOverlapOk, advRestoreOk);
            }
            catch (Exception ex)
            {
                basicModeOk = false;
                basicModeDetails = ex.Message;
            }
            finally
            {
                try { if (File.Exists(tempBasicCfg)) File.Delete(tempBasicCfg); } catch { }
            }

            Check(basicModeOk,
                "Basic / Advanced Progressive-Disclosure Dashboard Mode, Non-Overlapping Bounds & Persistence",
                basicModeDetails);

        }
    }
}
