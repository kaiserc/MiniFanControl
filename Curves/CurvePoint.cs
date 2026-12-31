using System;
using System.Collections.Generic;
using System.Globalization;

namespace MiniFanControl
{
    public struct CurvePoint
    {
        public int Temp;
        public int Pct;

        public CurvePoint(int temp, int pct)
        {
            Temp = temp;
            Pct = pct;
        }
    }

    public class FanCurveProfile
    {
        public const int MIN_SPIN_PCT = 30;
        public const int MIN_CALIBRATED_FLOOR_PCT = 5; // Desktop 4-pin PWM fans often spin cleanly at 5-10% PWM
        public static int ApuMinSpinPct = 30;
        public static int SysMinSpinPct = 30;
        public static int ApuMaxRpm = 3150;
        public static int SysMaxRpm = 1940;
        public static readonly int[] ExtraMinSpinPct = new int[] { 30, 30, 30, 30 }; // Fans 3..6
        public static readonly int[] ExtraMaxRpm = new int[] { 2100, 2100, 2100, 2100 };
        public static string LastCalibratedDate = "";

        public static int GetMinSpinPct(int fanId)
        {
            if (fanId == 1) return ApuMinSpinPct;
            if (fanId == 2) return SysMinSpinPct;
            int idx = fanId - 3;
            return (idx >= 0 && idx < ExtraMinSpinPct.Length) ? ExtraMinSpinPct[idx] : MIN_SPIN_PCT;
        }

        public static void SetMinSpinPct(int fanId, int pct)
        {
            int clamped = Math.Max(MIN_CALIBRATED_FLOOR_PCT, Math.Min(50, pct));
            if (fanId == 1) ApuMinSpinPct = clamped;
            else if (fanId == 2) SysMinSpinPct = clamped;
            else
            {
                int idx = fanId - 3;
                if (idx >= 0 && idx < ExtraMinSpinPct.Length) ExtraMinSpinPct[idx] = clamped;
            }
        }

        public static int GetMaxRpm(int fanId)
        {
            if (fanId == 1) return ApuMaxRpm;
            if (fanId == 2) return SysMaxRpm;
            int idx = fanId - 3;
            return (idx >= 0 && idx < ExtraMaxRpm.Length) ? ExtraMaxRpm[idx] : 2100;
        }

        public static void SetMaxRpm(int fanId, int rpm)
        {
            int clamped = Math.Max(0, Math.Min(15000, rpm));
            if (fanId == 1) ApuMaxRpm = clamped;
            else if (fanId == 2) SysMaxRpm = clamped;
            else
            {
                int idx = fanId - 3;
                if (idx >= 0 && idx < ExtraMaxRpm.Length) ExtraMaxRpm[idx] = clamped;
            }
        }

        public static string FormatCalibrationStatusBadge(bool hasDualFans, out bool isCalibrated, out bool isStale)
        {
            isCalibrated = false;
            isStale = false;
            string raw = (LastCalibratedDate ?? "").Trim();
            if (string.IsNullOrEmpty(raw))
            {
                return Loc.T("Calib_Badge_Uncalibrated", "○ Uncalibrated (Default 30% min — Click to Calibrate)");
            }

            isCalibrated = true;
            string shortDate = raw.Length >= 10 ? raw.Substring(0, 10) : raw;
            DateTime parsedDt;
            if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out parsedDt))
            {
                shortDate = parsedDt.ToString("yyyy-MM-dd");
                if ((DateTime.Now - parsedDt).TotalDays > 180)
                {
                    isStale = true;
                }
            }

            string minPart = hasDualFans
                ? string.Format(Loc.T("Calib_Badge_MinDual", "Min {0}%/{1}%"), ApuMinSpinPct, SysMinSpinPct)
                : string.Format(Loc.T("Calib_Badge_MinSingle", "Min {0}%"), ApuMinSpinPct);

            if (isStale)
                return string.Format(Loc.T("Calib_Badge_Stale", "⚠ Calibrated {0} (>6m ago • {1} — Re-Calibrate)"), shortDate, minPart);

            return string.Format(Loc.T("Calib_Badge_Fresh", "✓ Calibrated {0} ({1})"), shortDate, minPart);
        }

        public string Name;
        public string ShortTag; // Locale-independent compact badge label (e.g. "Bal", "Perf", "24/7 LLM", "AutoTune")
        public bool IsBuiltIn;
        public int BuiltInCode; // 0=Balanced, 1=Performance, 2=Silent, 3=AI Workload, -1=Custom
        public bool IsProtectedExample;
        public CurvePoint[] ApuPoints; // Fan 1: APU (CPU + iGPU)
        public CurvePoint[] SysPoints; // Fan 2: System (RAM + NVMe)
        public CurvePoint[][] ExtraPoints; // Optional per-channel overrides for Fans 3..6 (index = fanId - 3); null falls back to SysPoints
        public CurvePoint[] DefaultApuPoints;
        public CurvePoint[] DefaultSysPoints;

        public CurvePoint[] GetPointsForFan(int fanId)
        {
            if (fanId == 1) return ApuPoints;
            if (fanId == 2) return SysPoints;
            int idx = fanId - 3;
            if (idx >= 0 && idx < 4 && ExtraPoints != null && idx < ExtraPoints.Length && ExtraPoints[idx] != null && ExtraPoints[idx].Length >= 2)
                return ExtraPoints[idx];
            return SysPoints;
        }

        public void SetPointsForFan(int fanId, CurvePoint[] pts)
        {
            if (fanId == 1) { ApuPoints = pts; return; }
            if (fanId == 2) { SysPoints = pts; return; }
            int idx = fanId - 3;
            if (idx >= 0 && idx < 4)
            {
                if (ExtraPoints == null) ExtraPoints = new CurvePoint[4][];
                ExtraPoints[idx] = pts;
            }
        }

        public int EvaluateFan(int fanId, int tempC)
        {
            return EvaluateCurve(GetPointsForFan(fanId), tempC, GetMinSpinPct(fanId));
        }

        public FanCurveProfile(string name, bool isBuiltIn, int builtInCode, CurvePoint[] apuPoints, CurvePoint[] sysPoints, bool isProtectedExample = false, string shortTag = null)
        {
            Name = name;
            ShortTag = shortTag;
            IsBuiltIn = isBuiltIn;
            BuiltInCode = builtInCode;
            ApuPoints = apuPoints;
            SysPoints = sysPoints ?? ClonePoints(apuPoints);
            IsProtectedExample = isProtectedExample;
            if (isProtectedExample)
            {
                DefaultApuPoints = ClonePoints(ApuPoints);
                DefaultSysPoints = ClonePoints(SysPoints);
            }
        }

        /// <summary>
        /// Returns the profile's explicit compact display tag (safe under localization),
        /// falling back to BuiltInCode or a clean truncated form of Name for custom user curves.
        /// </summary>
        public string GetShortTag()
        {
            if (!string.IsNullOrWhiteSpace(ShortTag)) return ShortTag;
            if (IsBuiltIn)
            {
                switch (BuiltInCode)
                {
                    case 0: return "Bal";
                    case 1: return "Perf";
                    case 2: return "Sil";
                    case 3: return "AI";
                }
            }
            if (string.IsNullOrEmpty(Name)) return "Auto";
            string clean = Name.Replace("🔒 ", "").Replace("✨ ", "").Trim();
            if (clean.StartsWith("Auto-Tuned", StringComparison.OrdinalIgnoreCase)) return "AutoTune";
            return clean.Length > 10 ? clean.Substring(0, 10).TrimEnd() : clean;
        }

        public void ResetToDefaults()
        {
            if (DefaultApuPoints != null && DefaultApuPoints.Length >= 2)
                ApuPoints = ClonePoints(DefaultApuPoints);
            if (DefaultSysPoints != null && DefaultSysPoints.Length >= 2)
                SysPoints = ClonePoints(DefaultSysPoints);
            ExtraPoints = null;
        }

        public static FanCurveProfile[] CreateBuiltInProfiles()
        {
            return new FanCurveProfile[]
            {
                new FanCurveProfile("Balanced", true, 0,
                    new CurvePoint[] { new CurvePoint(40, 0),  new CurvePoint(48, 35), new CurvePoint(65, 55), new CurvePoint(78, 80), new CurvePoint(88, 100) },
                    new CurvePoint[] { new CurvePoint(40, 35), new CurvePoint(55, 42), new CurvePoint(70, 52), new CurvePoint(80, 65), new CurvePoint(90, 80) },
                    false, "Bal"),
                new FanCurveProfile("Performance", true, 1,
                    new CurvePoint[] { new CurvePoint(38, 40), new CurvePoint(50, 55), new CurvePoint(62, 75), new CurvePoint(74, 92), new CurvePoint(84, 100) },
                    new CurvePoint[] { new CurvePoint(38, 45), new CurvePoint(52, 58), new CurvePoint(66, 72), new CurvePoint(78, 85), new CurvePoint(88, 100) },
                    false, "Perf"),
                new FanCurveProfile("Silent", true, 2,
                    new CurvePoint[] { new CurvePoint(48, 0),  new CurvePoint(56, 30), new CurvePoint(70, 45), new CurvePoint(82, 70), new CurvePoint(92, 100) },
                    new CurvePoint[] { new CurvePoint(45, 30), new CurvePoint(60, 34), new CurvePoint(72, 42), new CurvePoint(84, 52), new CurvePoint(92, 65) },
                    false, "Sil"),
                new FanCurveProfile("AI Workload", true, 3,
                    new CurvePoint[] { new CurvePoint(38, 35), new CurvePoint(48, 50), new CurvePoint(60, 70), new CurvePoint(72, 88), new CurvePoint(82, 100) },
                    new CurvePoint[] { new CurvePoint(35, 45), new CurvePoint(46, 60), new CurvePoint(58, 75), new CurvePoint(70, 90), new CurvePoint(80, 100) },
                    false, "AI")
            };
        }

        public static List<FanCurveProfile> CreateProtectedExamples()
        {
            List<FanCurveProfile> list = new List<FanCurveProfile>(4);

            // 1. True Zero-RPM Desktop Idle — 0% fan stop up to 48°C, stepping cleanly to spin floor at 54°C
            list.Add(new FanCurveProfile(
                "🔒 Zero-RPM Desktop Idle",
                false,
                -1,
                new CurvePoint[] { new CurvePoint(48, 0), new CurvePoint(54, 30), new CurvePoint(68, 48), new CurvePoint(80, 72), new CurvePoint(90, 100) },
                new CurvePoint[] { new CurvePoint(45, 30), new CurvePoint(58, 34), new CurvePoint(70, 42), new CurvePoint(82, 55), new CurvePoint(90, 70) },
                true, "0-RPM"));

            // 2. Gaming Sweet-Spot (Acoustic Knee) — holds below 58% PWM through 72°C where blower noise stays low
            list.Add(new FanCurveProfile(
                "🔒 Gaming Sweet-Spot (Acoustic Knee)",
                false,
                -1,
                new CurvePoint[] { new CurvePoint(42, 32), new CurvePoint(56, 44), new CurvePoint(72, 58), new CurvePoint(82, 82), new CurvePoint(90, 100) },
                new CurvePoint[] { new CurvePoint(42, 36), new CurvePoint(56, 46), new CurvePoint(70, 56), new CurvePoint(82, 72), new CurvePoint(90, 88) },
                true, "Gaming"));

            // 3. 24/7 Server / Local LLM Sustained — continuous low-RPM airflow with elevated Sys Fan for DDR5/NVMe
            list.Add(new FanCurveProfile(
                "🔒 24/7 Server / Local LLM Sustained",
                false,
                -1,
                new CurvePoint[] { new CurvePoint(38, 34), new CurvePoint(50, 46), new CurvePoint(64, 64), new CurvePoint(76, 84), new CurvePoint(86, 100) },
                new CurvePoint[] { new CurvePoint(36, 44), new CurvePoint(48, 56), new CurvePoint(60, 70), new CurvePoint(72, 85), new CurvePoint(84, 100) },
                true, "24/7 LLM"));

            // 4. Max Cooling / Benchmark — early aggressive ramp keeping APU under 75°C for max Zen 4/5 Boost clocks
            list.Add(new FanCurveProfile(
                "🔒 Max Cooling / Benchmark",
                false,
                -1,
                new CurvePoint[] { new CurvePoint(35, 45), new CurvePoint(46, 62), new CurvePoint(58, 78), new CurvePoint(70, 94), new CurvePoint(78, 100) },
                new CurvePoint[] { new CurvePoint(35, 50), new CurvePoint(48, 65), new CurvePoint(60, 80), new CurvePoint(72, 95), new CurvePoint(80, 100) },
                true, "MaxCool"));

            return list;
        }

        public static FanCurveProfile SynthesizeAutoTunedCurve(FanStatus status, TelemetrySessionStats stats, out string summary, int biosPowerModeCode = -1, bool isDesktopPlatform = false)
        {
            // 1. Calibrated Anti-Stall Floor
            int apuFloor = Math.Max(MIN_CALIBRATED_FLOOR_PCT, Math.Min(45, ApuMinSpinPct));
            int sysFloor = Math.Max(MIN_CALIBRATED_FLOOR_PCT, Math.Min(45, SysMinSpinPct));

            // 2. Idle Baseline Anchor (Anti-Hunting)
            int rawIdle = 42;
            if (stats != null && stats.SampleCount > 0 && stats.MinCpuTemp > 0)
                rawIdle = stats.MinCpuTemp;
            else if (status.CpuTemp > 0)
                rawIdle = Math.Min(48, status.CpuTemp);

            int clampedIdle = Math.Max(36, Math.Min(50, rawIdle));
            int idleTemp = Math.Max(38, Math.Min(48, clampedIdle + 2));
            int spinUpTemp = Math.Min(56, idleTemp + 6);
            int spinUpPct = Math.Min(50, apuFloor + 2);

            // 3. Power Envelope & Acoustic Efficiency Knee (clamped to realistic mini-PC APU 15..120W range)
            int observedTdp = 45;
            if (status.ApuPowerLimitWatts >= 15 && status.ApuPowerLimitWatts <= 120)
                observedTdp = status.ApuPowerLimitWatts;
            else if (stats != null && stats.MaxPowerWatts > 0)
                observedTdp = Math.Max(28, Math.Min(120, stats.MaxPowerWatts));
            else if (status.ApuPowerWatts > 0)
                observedTdp = Math.Max(28, Math.Min(120, status.ApuPowerWatts));

            int tdpWatts = observedTdp;
            string modeTag = "";
            if (biosPowerModeCode == 2)
            {
                // Silent BIOS TDP mode: prioritize quiet acoustics (~35W target)
                tdpWatts = 35;
                modeTag = "Silent ";
            }
            else if (biosPowerModeCode == 0)
            {
                // Balanced BIOS TDP mode (~48W target, or observed 38..53W)
                tdpWatts = (observedTdp >= 38 && observedTdp <= 53) ? observedTdp : 48;
                modeTag = "Balanced ";
            }
            else if (biosPowerModeCode == 1)
            {
                // Performance BIOS TDP mode (~60W+ target)
                tdpWatts = Math.Max(60, Math.Min(120, observedTdp));
                modeTag = "Perf ";
            }

            int kneeTemp;
            int kneePct;
            if (tdpWatts >= 54)
            {
                kneeTemp = 66;
                kneePct = Math.Max(spinUpPct + 14, 58);
            }
            else if (tdpWatts <= 35)
            {
                kneeTemp = 70;
                kneePct = Math.Max(spinUpPct + 10, 50);
            }
            else
            {
                kneeTemp = 68;
                kneePct = Math.Max(spinUpPct + 12, 54);
            }

            int observedPeakApu = Math.Max(status.CpuTemp, status.GpuTemp);
            if (stats != null && stats.SampleCount > 0)
                observedPeakApu = Math.Max(observedPeakApu, Math.Max(stats.MaxCpuTemp, stats.MaxGpuTemp));

            if (observedPeakApu >= 84)
            {
                kneeTemp = Math.Max(spinUpTemp + 8, kneeTemp - 2);
                kneePct = Math.Min(68, kneePct + 4);
            }

            // 4. Boost Headroom & TJMax Safety Ceiling
            int boostTemp = 80;
            int boostPct = Math.Max(kneePct + 16, Math.Min(88, kneePct + 24));
            int maxTemp = (tdpWatts >= 54) ? 88 : 90;

            CurvePoint[] apuPts = new CurvePoint[]
            {
                new CurvePoint(idleTemp, apuFloor),
                new CurvePoint(spinUpTemp, spinUpPct),
                new CurvePoint(kneeTemp, kneePct),
                new CurvePoint(boostTemp, boostPct),
                new CurvePoint(maxTemp, 100)
            };

            // 5. Coupled Sys Fan (DDR5 / NVMe / NPU) Curve
            int maxNvme = status.NvmeTemp;
            double maxRamPwr = status.RamPowerWatts;
            int maxNpu = status.NpuActivityPct;
            if (stats != null && stats.SampleCount > 0)
            {
                maxNvme = Math.Max(maxNvme, stats.MaxNvmeTemp);
                maxRamPwr = Math.Max(maxRamPwr, stats.MaxRamPowerWatts);
                maxNpu = Math.Max(maxNpu, stats.MaxNpuActivityPct);
            }

            int sysBoost = (maxNvme >= 60 || maxRamPwr >= 4.0 || maxNpu >= 20) ? 8 : 0;
            int sysP0 = sysFloor;
            int sysP1 = Math.Min(100, Math.Max(sysP0 + 4, sysFloor + 5 + sysBoost / 2));
            int sysP2 = Math.Min(100, Math.Max(sysP1 + 6, Math.Max(sysFloor + 14, 48) + sysBoost));
            int sysP3 = Math.Min(100, Math.Max(sysP2 + 8, Math.Max(sysFloor + 26, 64) + sysBoost));
            int sysP4 = Math.Min(100, Math.Max(sysP3 + 8, Math.Max(sysFloor + 38, 80) + sysBoost));

            CurvePoint[] sysPts = new CurvePoint[]
            {
                new CurvePoint(idleTemp, sysP0),
                new CurvePoint(spinUpTemp, sysP1),
                new CurvePoint(kneeTemp, sysP2),
                new CurvePoint(boostTemp, sysP3),
                new CurvePoint(maxTemp, sysP4)
            };

            string curveName = isDesktopPlatform
                ? string.Format("✨ Auto-Tuned ({0}Desktop • Min {1}%)", modeTag, apuFloor)
                : string.Format("✨ Auto-Tuned ({0}{1}W • Min {2}%)", modeTag, tdpWatts, apuFloor);
            summary = isDesktopPlatform
                ? string.Format("✓ Auto-Tuned for {0}Desktop (Idle ≤{1}°C @ {2}%, Knee {3}% @ {4}°C, 100% @ {5}°C)",
                    modeTag, idleTemp, apuFloor, kneePct, kneeTemp, maxTemp)
                : string.Format("✓ Auto-Tuned for {0}{1}W TDP (Idle ≤{2}°C @ {3}%, Knee {4}% @ {5}°C, 100% @ {6}°C)",
                    modeTag, tdpWatts, idleTemp, apuFloor, kneePct, kneeTemp, maxTemp);

            return new FanCurveProfile(curveName, false, -1, apuPts, sysPts, false, "AutoTune");
        }

        public static CurvePoint[] ClonePoints(CurvePoint[] src)
        {
            if (src == null) return new CurvePoint[0];
            CurvePoint[] copy = new CurvePoint[src.Length];
            Array.Copy(src, copy, src.Length);
            return copy;
        }

        public FanCurveProfile CloneAsCustom(string newName)
        {
            FanCurveProfile copy = new FanCurveProfile(newName, false, -1, ClonePoints(ApuPoints), ClonePoints(SysPoints));
            if (ExtraPoints != null)
            {
                copy.ExtraPoints = new CurvePoint[4][];
                for (int i = 0; i < 4 && i < ExtraPoints.Length; i++)
                {
                    if (ExtraPoints[i] != null)
                        copy.ExtraPoints[i] = ClonePoints(ExtraPoints[i]);
                }
            }
            return copy;
        }

        public static CurvePoint[] BuildExtraAutoTunedPoints(CurvePoint[] baseSysPoints, int fanId)
        {
            int floor = Math.Max(MIN_CALIBRATED_FLOOR_PCT, Math.Min(45, GetMinSpinPct(fanId)));
            if (baseSysPoints == null || baseSysPoints.Length < 2)
            {
                return new CurvePoint[]
                {
                    new CurvePoint(42, floor),
                    new CurvePoint(50, Math.Min(100, floor + 5)),
                    new CurvePoint(68, Math.Min(100, Math.Max(floor + 14, 48))),
                    new CurvePoint(80, Math.Min(100, Math.Max(floor + 26, 64))),
                    new CurvePoint(90, Math.Min(100, Math.Max(floor + 38, 80)))
                };
            }
            CurvePoint[] pts = ClonePoints(baseSysPoints);
            int p0 = floor;
            int p1 = Math.Min(100, Math.Max(p0 + 4, floor + 5));
            int p2 = Math.Min(100, Math.Max(p1 + 6, Math.Max(floor + 14, pts[Math.Min(2, pts.Length - 1)].Pct)));
            int p3 = Math.Min(100, Math.Max(p2 + 8, Math.Max(floor + 26, pts[Math.Min(3, pts.Length - 1)].Pct)));
            int p4 = Math.Min(100, Math.Max(p3 + 8, Math.Max(floor + 38, pts[pts.Length - 1].Pct)));
            int[] targets = new int[] { p0, p1, p2, p3, p4 };
            for (int i = 0; i < pts.Length; i++)
            {
                int pct = i < targets.Length ? targets[i] : Math.Max(floor, pts[i].Pct);
                pts[i] = new CurvePoint(pts[i].Temp, Math.Max(floor, Math.Min(100, pct)));
            }
            return pts;
        }

        public static int EvaluateCurve(CurvePoint[] points, int tempC)
        {
            return EvaluateCurve(points, tempC, MIN_SPIN_PCT);
        }

        public static int EvaluateCurve(CurvePoint[] points, int tempC, int minSpinFloor)
        {
            if (points == null || points.Length == 0)
                return 40;

            if (minSpinFloor < MIN_CALIBRATED_FLOOR_PCT || minSpinFloor > 50)
                minSpinFloor = MIN_SPIN_PCT;

            // Defensive thermal safety: ensure points are ordered by ascending temperature
            // and monotonically non-decreasing in PWM duty (avoid allocation on the normal valid path).
            CurvePoint[] evalPts = points;
            bool needsNormalize = false;
            for (int i = 0; i < points.Length - 1; i++)
            {
                if (points[i].Temp > points[i + 1].Temp || points[i].Pct > points[i + 1].Pct)
                {
                    needsNormalize = true;
                    break;
                }
            }
            if (needsNormalize)
            {
                evalPts = ClonePoints(points);
                Array.Sort(evalPts, delegate(CurvePoint a, CurvePoint b)
                {
                    int cmp = a.Temp.CompareTo(b.Temp);
                    return cmp != 0 ? cmp : a.Pct.CompareTo(b.Pct);
                });
                for (int i = 1; i < evalPts.Length; i++)
                {
                    if (evalPts[i].Pct < evalPts[i - 1].Pct)
                        evalPts[i] = new CurvePoint(evalPts[i].Temp, evalPts[i - 1].Pct);
                }
            }

            int rawPct;
            bool fromZeroSegment = false;

            if (tempC <= evalPts[0].Temp)
            {
                rawPct = evalPts[0].Pct;
            }
            else if (tempC >= evalPts[evalPts.Length - 1].Temp)
            {
                rawPct = evalPts[evalPts.Length - 1].Pct;
            }
            else
            {
                rawPct = evalPts[evalPts.Length - 1].Pct;
                for (int i = 0; i < evalPts.Length - 1; i++)
                {
                    CurvePoint p0 = evalPts[i];
                    CurvePoint p1 = evalPts[i + 1];
                    if (tempC >= p0.Temp && tempC <= p1.Temp)
                    {
                        if (p1.Temp <= p0.Temp)
                        {
                            rawPct = Math.Max(p0.Pct, p1.Pct);
                        }
                        else
                        {
                            fromZeroSegment = (p0.Pct == 0 && p1.Pct > 0);
                            double t = (double)(tempC - p0.Temp) / (p1.Temp - p0.Temp);
                            rawPct = (int)Math.Round(p0.Pct + t * (p1.Pct - p0.Pct));
                        }
                        break;
                    }
                }
            }

            rawPct = Math.Max(0, Math.Min(100, rawPct));
            if (rawPct == 0)
                return 0;

            // Fan motors stall below minSpinFloor (default 30% PWM on Mini PCs, or down to 5% on desktop PWM fans after calibration).
            // On a 0%->spin ramp, stay at 0% (Idle) until past midpoint, then step to >= minSpinFloor so the fan spins cleanly.
            int stepThreshold = Math.Max(4, (minSpinFloor * 3) / 5);
            if (fromZeroSegment && rawPct < stepThreshold)
                return 0;
            if (rawPct > 0 && rawPct < minSpinFloor)
                return minSpinFloor;

            return rawPct;
        }

        public int EvaluateApu(int tempC)
        {
            return EvaluateCurve(ApuPoints, tempC, ApuMinSpinPct);
        }

        public int EvaluateSys(int tempC)
        {
            return EvaluateCurve(SysPoints, tempC, SysMinSpinPct);
        }
    }

}
