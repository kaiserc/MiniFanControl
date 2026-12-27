using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace MiniFanControl
{
    public enum AppLanguage
    {
        Auto = 0,
        English = 1,
        Chinese = 2,
        German = 3,
        Spanish = 4,
        French = 5,
        Japanese = 6,
        Korean = 7
    }

    /// <summary>
    /// Zero-dependency standalone localization engine for MiniFanControl.
    /// Provides built-in translations for English, Chinese (Simplified), German, Spanish, French, Japanese, and Korean.
    /// Supports drop-in community language JSON files from the 'lang/' directory.
    /// </summary>
    public static class Loc
    {
        public static AppLanguage CurrentLanguage { get; private set; }
        public static string CurrentLanguageCode { get; private set; }

        private static readonly Dictionary<string, string> _stringsEn = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _stringsZh = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _stringsDe = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _stringsEs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _stringsFr = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _stringsJa = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _stringsKo = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _stringsCustom = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        static Loc()
        {
            CurrentLanguage = AppLanguage.Auto;
            CurrentLanguageCode = "en";
            InitBuiltInStrings();
            DetectAndSetLanguage(AppLanguage.Auto);
        }

        public static void SetLanguage(AppLanguage lang)
        {
            CurrentLanguage = lang;
            if (lang == AppLanguage.Auto)
            {
                string iso = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
                switch (iso)
                {
                    case "zh": CurrentLanguageCode = "zh"; break;
                    case "de": CurrentLanguageCode = "de"; break;
                    case "es": CurrentLanguageCode = "es"; break;
                    case "fr": CurrentLanguageCode = "fr"; break;
                    case "ja": CurrentLanguageCode = "ja"; break;
                    case "ko": CurrentLanguageCode = "ko"; break;
                    default: CurrentLanguageCode = "en"; break;
                }
            }
            else
            {
                switch (lang)
                {
                    case AppLanguage.Chinese: CurrentLanguageCode = "zh"; break;
                    case AppLanguage.German: CurrentLanguageCode = "de"; break;
                    case AppLanguage.Spanish: CurrentLanguageCode = "es"; break;
                    case AppLanguage.French: CurrentLanguageCode = "fr"; break;
                    case AppLanguage.Japanese: CurrentLanguageCode = "ja"; break;
                    case AppLanguage.Korean: CurrentLanguageCode = "ko"; break;
                    default: CurrentLanguageCode = "en"; break;
                }
            }

            // Attempt to load external community language file if present in 'lang/'
            LoadExternalLanguage(CurrentLanguageCode);
        }

        public static void DetectAndSetLanguage(AppLanguage lang)
        {
            SetLanguage(lang);
        }

        public static string T(string key, string fallback = null)
        {
            if (string.IsNullOrEmpty(key)) return "";

            // 1. Check custom loaded community strings
            if (_stringsCustom.ContainsKey(key) && !string.IsNullOrEmpty(_stringsCustom[key]))
                return _stringsCustom[key];

            // 2. Check active language dictionary
            Dictionary<string, string> dict = GetDictionaryForCode(CurrentLanguageCode);
            if (dict != null && dict.ContainsKey(key) && !string.IsNullOrEmpty(dict[key]))
                return dict[key];

            // 3. Fallback to English dictionary
            if (_stringsEn.ContainsKey(key) && !string.IsNullOrEmpty(_stringsEn[key]))
                return _stringsEn[key];

            // 4. Return fallback or key
            return fallback ?? key;
        }

        public static string Get(string key, string fallback = null)
        {
            return T(key, fallback);
        }

        public static string F(string key, params object[] args)
        {
            string fmt = T(key);
            try
            {
                return string.Format(CultureInfo.CurrentCulture, fmt, args);
            }
            catch
            {
                return fmt;
            }
        }

        private static Dictionary<string, string> GetDictionaryForCode(string code)
        {
            switch (code)
            {
                case "zh": return _stringsZh;
                case "de": return _stringsDe;
                case "es": return _stringsEs;
                case "fr": return _stringsFr;
                case "ja": return _stringsJa;
                case "ko": return _stringsKo;
                default: return _stringsEn;
            }
        }

        public static void LoadCustomJson(string json)
        {
            _stringsCustom.Clear();
            ParseJsonStrings(json, _stringsCustom);
        }

        public static void ClearCustomStrings()
        {
            _stringsCustom.Clear();
        }

        private static readonly Regex PlaceholderRegex = new Regex(@"(?<!\{)(?:\{\{)*\{([0-9]+)(?:,-?[0-9]+)?(?::[^}]+)?\}", RegexOptions.Compiled);

        public static bool ValidateFormatPlaceholders(string templateValue, string translatedValue, out string error)
        {
            error = null;
            string tmpl = templateValue ?? "";
            string trans = translatedValue ?? "";

            HashSet<int> tmplIndices = ExtractPlaceholderIndices(tmpl);
            HashSet<int> transIndices = ExtractPlaceholderIndices(trans);

            int maxIndex = -1;
            foreach (int idx in tmplIndices)
            {
                if (idx > maxIndex) maxIndex = idx;
                if (!transIndices.Contains(idx))
                {
                    error = string.Format(CultureInfo.InvariantCulture, "Missing format placeholder '{{{0}}}'", idx);
                    return false;
                }
            }
            foreach (int idx in transIndices)
            {
                if (idx > maxIndex) maxIndex = idx;
                if (!tmplIndices.Contains(idx))
                {
                    error = string.Format(CultureInfo.InvariantCulture, "Unexpected extra format placeholder '{{{0}}}'", idx);
                    return false;
                }
            }

            // Exercise string.Format with numeric dummy args (valid for {0}, {0:0.0}, {0:F1}, {0:X2}, {0,4})
            // to catch stray unescaped '{' or '}' braces and malformed format specifiers.
            if (maxIndex >= 0 || trans.IndexOf('{') >= 0 || trans.IndexOf('}') >= 0)
            {
                object[] dummyArgs = new object[Math.Max(1, maxIndex + 1)];
                for (int i = 0; i < dummyArgs.Length; i++) dummyArgs[i] = 0;
                try
                {
                    string.Format(CultureInfo.InvariantCulture, trans, dummyArgs);
                }
                catch (FormatException ex)
                {
                    error = "Invalid format string syntax: " + ex.Message;
                    return false;
                }
            }
            return true;
        }

        private static HashSet<int> ExtractPlaceholderIndices(string value)
        {
            HashSet<int> indices = new HashSet<int>();
            if (string.IsNullOrEmpty(value)) return indices;
            MatchCollection matches = PlaceholderRegex.Matches(value);
            for (int i = 0; i < matches.Count; i++)
            {
                int idx;
                if (int.TryParse(matches[i].Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out idx))
                {
                    indices.Add(idx);
                }
            }
            return indices;
        }

        public static bool ValidateLanguageFiles(string langDir, out List<string> errors)
        {
            List<string> ignoredCoverage;
            return ValidateLanguageFiles(langDir, out errors, out ignoredCoverage);
        }

        public static bool ValidateLanguageFiles(string langDir, out List<string> errors, out List<string> coverageLines)
        {
            errors = new List<string>();
            coverageLines = new List<string>();
            if (string.IsNullOrEmpty(langDir) || !Directory.Exists(langDir))
            {
                errors.Add("Language directory does not exist: " + langDir);
                return false;
            }

            string templatePath = Path.Combine(langDir, "template.json");
            if (!File.Exists(templatePath))
            {
                errors.Add("Master template.json missing from " + langDir);
                return false;
            }

            // 1. Parse template.json to extract master required keys
            Dictionary<string, string> templateKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string templateContent = File.ReadAllText(templatePath, Encoding.UTF8);
                ParseJsonStrings(templateContent, templateKeys);
            }
            catch (Exception ex)
            {
                errors.Add("Failed to parse template.json: " + ex.Message);
                return false;
            }

            // Remove metadata comments
            templateKeys.Remove("_comment");

            if (templateKeys.Count == 0)
            {
                errors.Add("template.json contains 0 valid string keys");
                return false;
            }

            // 2. Scan all *.json files in langDir
            string[] jsonFiles = Directory.GetFiles(langDir, "*.json");
            Array.Sort(jsonFiles, StringComparer.OrdinalIgnoreCase);
            foreach (string file in jsonFiles)
            {
                string fileName = Path.GetFileName(file);
                if (fileName.Equals("template.json", StringComparison.OrdinalIgnoreCase)) continue;

                try
                {
                    string content = File.ReadAllText(file, Encoding.UTF8);
                    Dictionary<string, string> fileDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    ParseJsonStrings(content, fileDict);

                    int present = 0;
                    // Verify each master key exists, is non-empty, and preserves format placeholders
                    foreach (string masterKey in templateKeys.Keys)
                    {
                        if (!fileDict.ContainsKey(masterKey) || string.IsNullOrEmpty(fileDict[masterKey]))
                        {
                            errors.Add(string.Format("{0}: Missing required translation key '{1}'", fileName, masterKey));
                        }
                        else
                        {
                            present++;
                            string fmtErr;
                            if (!ValidateFormatPlaceholders(templateKeys[masterKey], fileDict[masterKey], out fmtErr))
                            {
                                errors.Add(string.Format("{0}: Key '{1}' placeholder error: {2}", fileName, masterKey, fmtErr));
                            }
                        }
                    }
                    double pct = (present * 100.0) / templateKeys.Count;
                    coverageLines.Add(string.Format(CultureInfo.InvariantCulture, "{0}: {1}/{2} keys ({3:0.0}%)", fileName, present, templateKeys.Count, pct));
                }
                catch (Exception ex)
                {
                    errors.Add(string.Format("{0}: Failed to parse JSON: {1}", fileName, ex.Message));
                }
            }

            return errors.Count == 0;
        }

        public static bool LoadExternalLanguage(string code)
        {
            try
            {
                _stringsCustom.Clear();
                string appDir = AppDomain.CurrentDomain.BaseDirectory;
                string langDir = Path.Combine(appDir, "lang");
                if (!Directory.Exists(langDir)) return false;

                string jsonPath = Path.Combine(langDir, code + ".json");
                if (File.Exists(jsonPath))
                {
                    string text = File.ReadAllText(jsonPath, Encoding.UTF8);
                    ParseJsonStrings(text, _stringsCustom);
                    return _stringsCustom.Count > 0;
                }
            }
            catch { }
            return false;
        }

        private static void ParseJsonStrings(string json, Dictionary<string, string> dict)
        {
            SimpleJson.ParseFlatObject(json, dict, stringsOnly: true);
        }

        private static void InitBuiltInStrings()
        {
            // English (Default Master)
            _stringsEn["Mode_Balanced"] = "Balanced";
            _stringsEn["Mode_Performance"] = "Performance";
            _stringsEn["Mode_Silent"] = "Silent";
            _stringsEn["Mode_AiWorkload"] = "AI Workload";
            _stringsEn["Btn_Balanced"] = "⚖ Balanced";
            _stringsEn["Btn_Performance"] = "⚡ Performance";
            _stringsEn["Btn_Silent"] = "🌙 Silent";
            _stringsEn["Btn_AiWorkload"] = "🤖 AI Workload";
            _stringsEn["Section_Telemetry"] = "System Telemetry & Live Hardware Sensors";
            _stringsEn["Section_Curves"] = "Modes, Fan Curves & Live Telemetry Graph";
            _stringsEn["Section_Manual"] = "Manual Fan Control";
            _stringsEn["Section_Options"] = "Options";
            _stringsEn["Label_CpuTemp"] = "CPU TEMP";
            _stringsEn["Label_GpuTemp"] = "iGPU TEMP";
            _stringsEn["Label_NvmeTemp"] = "NVMe TEMP";
            _stringsEn["Label_ApuPower"] = "POWER •";
            _stringsEn["Label_RamPower"] = "RAM POWER";
            _stringsEn["Label_ApuFan"] = "APU FAN";
            _stringsEn["Label_SysFan"] = "SYS FAN";
            _stringsEn["Label_Custom"] = "Custom:";
            _stringsEn["Btn_UseCurve"] = "Use Curve";
            _stringsEn["Btn_AutoTune"] = "✨ Auto-Tune";
            _stringsEn["Btn_New"] = "+ New";
            _stringsEn["Btn_Del"] = "Del";
            _stringsEn["Btn_Reset"] = "Reset";
            _stringsEn["Tab_LiveTrend"] = "• Live Trend";
            _stringsEn["Tab_LivePerf"] = "• Live Perf";
            _stringsEn["Tab_OsdStudio"] = "• OSD Studio";
            _stringsEn["Osd_VrmCurrent"] = "VRM Current (TDC/EDC)";
            _stringsEn["Osd_FabricClock"] = "Infinity Fabric (FCLK)";
            _stringsEn["Osd_RyzenNpu"] = "Ryzen AI NPU Load";
            _stringsEn["Osd_GameTitle"] = "Active Game Title";
            _stringsEn["SetupAssistant.Title"] = "MiniFanControl — First-Time Setup Assistant & Auto-Tune Guide";
            _stringsEn["SetupAssistant.Welcome"] = "🚀 Welcome to MiniFanControl";
            _stringsEn["SetupAssistant.Subtitle"] = "Follow these two quick steps when your PC is idle to tune optimal cooling acoustics.";
            _stringsEn["SetupAssistant.SafetyHeader"] = "⚠ Important: Fans Will Briefly Drop to 0 RPM — Tune Only When Idle";
            _stringsEn["SetupAssistant.Step1Header"] = "Step 1: Measure Motor Stall Floor";
            _stringsEn["SetupAssistant.Step1Btn"] = "1. Run 3-Pass Calibration Wizard...";
            _stringsEn["SetupAssistant.Step2Header"] = "Step 2: Synthesize Auto-Tuned Fan Curve";
            _stringsEn["SetupAssistant.Step2Btn"] = "2. ✨ Generate Auto-Tuned Curve";
            _stringsEn["SetupAssistant.Step3Header"] = "Step 3: Monitor in Games & Everyday Work";
            _stringsEn["SetupAssistant.ShowOnStartup"] = "Show this Setup Assistant on launch if uncalibrated";
            _stringsEn["SetupAssistant.DoneBtn"] = "Done & Start Using App";
            _stringsEn["ReadOnly_Banner_Sio"] = "Read-Only • Standard {0} Detected (Tools & Drivers → Verify & Enable Control) • {1}";
            _stringsEn["ReadOnly_Banner_External"] = "Read-Only • Profile '{0}' Ready (Tools & Drivers → Unlock Experimental Control) • {1}";
            _stringsEn["ReadOnly_Banner_Safe"] = "Safe Read-Only Monitoring (Fan writes disabled) • Driver: {0}";
            _stringsEn["ReadOnly_QuickPair_Title"] = "MiniFanControl — Standard Super I/O Unlock Available";
            _stringsEn["ReadOnly_QuickPair_Body"] = "Standard Super I/O Detected — Safe Pairing Unlock Available!\n\nYour system ({0}) is starting in Safe Read-Only Monitoring Mode, and MiniFanControl detected a datasheet-standard {1} Super I/O @ 0x{2:X4}.\n\nYou can unlock active multi-fan control right now with a non-destructive Per-Channel Safe Pairing Test (snapshots BIOS SmartFan registers, verifies PWM response on eligible fan headers, restores BIOS, and binds your active fans).{3}\n\n• Click YES to run the Safe Pairing Test and enable fan control now.\n• Click NO to submit a PII-redacted Hardware Profile Report to GitHub instead.\n• Click CANCEL to stay in Safe Read-Only Mode (you can pair anytime from Tools & Drivers).";
            _stringsEn["Wizard_Title"] = "MiniFanControl — Verify Super I/O Headers & AIO Pump Protection";
            _stringsEn["Wizard_Header"] = "🛡 Confirm Fan Headers, Roles & AIO Pump Protection";
            _stringsEn["Wizard_InfoBanner"] = "Check 'Protect as AIO Pump' on ANY header wired to a liquid cooler pump (including non-MSI boards using Ch3/Ch4). Protected pump headers are NEVER probed during pairing and remain strictly read-only at the hardware write choke point. For controllable fans, confirm the temperature source each header cools before enabling curves.";
            _stringsEn["Wizard_ProtectPump"] = "Protect as AIO Pump";
            _stringsEn["Wizard_RefreshBtn"] = "↻ Refresh RPMs";
            _stringsEn["Wizard_ConfirmBtn"] = "🛡 Verify & Pair Selected Headers";
            _stringsEn["Wizard_SaveBtn"] = "✓ Save & Re-Verify Headers";
            _stringsEn["Wizard_CancelBtn"] = "Cancel";
            _stringsEn["Menu_SetupAssistant"] = "✨ First-Time Setup Assistant && Auto-Tune Guide...";
            _stringsEn["Menu_VerifySuperIo"] = "🔓 Verify && Enable Standard Super I/O Control ({0} — Safe Pairing Test)...";
            _stringsEn["Menu_ConfigureHeaders"] = "🛡 Configure Super I/O Headers && AIO Pump Protection...";
            _stringsEn["Menu_UnlockExternal"] = "🔓 Unlock Experimental Control for '{0}' (SHA-256 + DMI Bound)...";
            _stringsEn["Menu_RevokeUnlock"] = "🔒 Revoke Local Control Unlock (Return to Safe Read-Only)";
            _stringsEn["Menu_SubmitHardware"] = "🚀 Submit Hardware Profile to GitHub (1-Click)...";
            _stringsEn["Btn_Basic"] = "◉ Basic";
            _stringsEn["Btn_Advanced"] = "✦ Advanced";
            _stringsEn["Btn_ToolsDrivers"] = "Tools && Drivers ▾";
            _stringsEn["Btn_CalibrateBasic"] = "🎯 Calibrate Fans (3-Pass)";
            _stringsEn["Btn_ResetAuto"] = "Reset Auto";
            _stringsEn["Btn_BiosAuto"] = "✓ BIOS Auto";
            _stringsEn["Btn_Close"] = "Close";
            _stringsEn["Btn_Auto"] = "Auto";
            _stringsEn["Btn_Config"] = "⚙ Config...";
            _stringsEn["Tab_Sensors"] = "● Sensors";
            _stringsEn["Label_Target"] = "Target:";
            _stringsEn["Label_Sampling"] = "Sampling:";
            _stringsEn["Label_ManualFan1"] = "APU / CPU Fan:";
            _stringsEn["Label_ManualFan2"] = "Sys / RAM Fan:";
            _stringsEn["Section_CurvesBasic"] = "Fan Modes & Curves (Basic Mode)";
            _stringsEn["Opt_ShowCpuTray"] = "Show CPU temp in taskbar";
            _stringsEn["Opt_ShowGpuTray"] = "Show iGPU temp in taskbar";
            _stringsEn["Opt_ShowOsd"] = "Show In-Game OSD overlay";
            _stringsEn["Opt_LockOsd"] = "Lock OSD (click-through)";
            _stringsEn["Opt_Autostart"] = "Start automatically on Windows login";
            _stringsEn["Opt_AlwaysOnTop"] = "Keep app on top";
            _stringsEn["Opt_UseFahrenheit"] = "Use Fahrenheit (°F)";
            _stringsEn["Opt_CloseToTray"] = "Close button minimizes to tray";
            _stringsEn["Status_ModeLabel"] = "Mode:";
            _stringsEn["Status_ApuFanLabel"] = "APU Fan:";
            _stringsEn["Status_SysFanLabel"] = "Sys Fan:";
            _stringsEn["Menu_WhatsNew"] = "★ What's New in v{0} (Sensors, Pop-Outs && Targets)...";
            _stringsEn["Menu_DockSensors"] = "↙ Dock Live Sensors Table Back Into Main Window";
            _stringsEn["Menu_PopOutSensors"] = "⧉ Pop Out Live Sensors Table (HWiNFO64 Style)...";
            _stringsEn["Menu_DockTrend"] = "↙ Dock Live Trend Graph Back Into Main Window";
            _stringsEn["Menu_PopOutTrend"] = "⧉ Pop Out Live Trend Graph...";
            _stringsEn["Menu_DockPerf"] = "↙ Dock Live Performance Graph Back Into Main Window";
            _stringsEn["Menu_PopOutPerf"] = "⧉ Pop Out Live Performance Graph...";
            _stringsEn["Menu_CalibrateUncalibrated"] = "Calibrate Fans (Not Yet Calibrated — Default 30% Min)...";
            _stringsEn["Menu_CalibrateDone"] = "Calibrate Fans (✓ Last: {0} • Min {1}%)...";
            _stringsEn["Menu_FanLayout2"] = "Fan Layout: 2 Fans (APU + Sys) — Click for 1-Fan Mode";
            _stringsEn["Menu_FanLayout1"] = "Fan Layout: 1 Fan (APU Only) — Click for 2-Fan Mode";
            _stringsEn["Menu_DemoFanLayout"] = "🧪 Demo Fan Layout ({0})";
            _stringsEn["Menu_DemoLayout2"] = "2-Fan Mini PC (Standard APU + Sys)";
            _stringsEn["Menu_DemoLayout3"] = "3-Fan NAS (AOOSTAR WTR MAX — APU + SSD + HDD Bay)";
            _stringsEn["Menu_DemoLayout4"] = "4-Fan NAS (Minisforum N5 — + PWM-Only PCIe Fan)";
            _stringsEn["Menu_DemoLayout6"] = "6-Fan NAS Workstation (APU + Sys + 2x HDD + PCIe + Rear)";
            _stringsEn["Menu_OsdHide"] = "Hide In-Game OSD Overlay";
            _stringsEn["Menu_OsdShow"] = "Show In-Game OSD Overlay";
            _stringsEn["Menu_OsdLayoutVert"] = "OSD Layout: Vertical Stack — Click for Horizontal Bar";
            _stringsEn["Menu_OsdLayoutHoriz"] = "OSD Layout: Horizontal Bar — Click for Vertical Stack";
            _stringsEn["Menu_OsdUnlock"] = "Unlock OSD Overlay (Allow Mouse Drag)";
            _stringsEn["Menu_OsdLock"] = "Lock OSD Overlay (Click-Through Mode)";
            _stringsEn["Menu_OsdConfig"] = "Configure OSD Overlay Studio...";
            _stringsEn["Menu_ResetPeaksWithStats"] = "Reset Session Peaks (Max CPU {0}°C • iGPU {1}°C • NVMe {2}°C • {3}W)";
            _stringsEn["Menu_ResetPeaks"] = "Reset Session Peak (Max °C / W) Stats";
            _stringsEn["Menu_ExportCsv"] = "📊 Export Session Telemetry (CSV / JSONL — {0} samples)...";
            _stringsEn["Menu_SessionSummaryRuns"] = "📋 Gaming && Thermal Session Summary ({0} runs)...";
            _stringsEn["Menu_SessionSummary"] = "📋 Gaming && Thermal Session Summary Report...";
            _stringsEn["Menu_StopDiskLog"] = "⏹ Stop Live Disk Log ({0} • {1} rows)";
            _stringsEn["Menu_StartDiskLog"] = "⏺ Start Continuous Disk Session Log";
            _stringsEn["Menu_DiskLogCsv"] = "CSV Log (.csv — Excel / CapFrameX compatible)";
            _stringsEn["Menu_DiskLogJsonl"] = "JSONL Log (.jsonl — Grafana / scripts)";
            _stringsEn["Menu_DiskLogOpenFolder"] = "📂 Open Session Logs Folder...";
            _stringsEn["Menu_DiskLogClear"] = "🗑 Clear Saved Session Logs...";
            _stringsEn["Menu_MqttEnabled"] = "📡 MQTT && Home Assistant ({0})...";
            _stringsEn["Menu_MqttDisabled"] = "📡 MQTT && Home Assistant Telemetry (Disabled)...";
            _stringsEn["Menu_AutoTuneCurve"] = "✨ Auto-Tune Optimal Fan Curve (from Telemetry && Calibration)...";
            _stringsEn["Menu_SwitchToAdvanced"] = "✦ Switch to Advanced Dashboard (Full 8 Sensors && OSD Studio)";
            _stringsEn["Menu_SwitchToBasic"] = "◉ Switch to Basic Dashboard (3-Tile Essentials)";
            _stringsEn["Menu_ExportCurveJson"] = "💾 Export Active Fan Curve to JSON File...";
            _stringsEn["Menu_ImportCurveJson"] = "📂 Import Fan Curve from JSON File...";
            _stringsEn["Menu_CopyCurve"] = "📋 Copy Active Fan Curve to Clipboard (Share Curve)...";
            _stringsEn["Menu_ImportCurveClip"] = "📥 Import Fan Curve from Clipboard...";
            _stringsEn["Menu_ExitSafety"] = "Exit Safety: Restore BIOS Auto on Close ({0})";
            _stringsEn["Menu_StateEnabled"] = "✓ Enabled";
            _stringsEn["Menu_StateDisabled"] = "Disabled";
            _stringsEn["Menu_StateActive"] = "✓ Active";
            _stringsEn["Menu_StateDisabledKeepPwm"] = "Disabled (Keep Custom PWM)";
            _stringsEn["Menu_CloseToTray"] = "Window Close: Minimize to System Tray ({0})";
            _stringsEn["Menu_StateEnabledKeepCurves"] = "✓ Enabled (Keep Curves)";
            _stringsEn["Menu_StateDisabledCloseExits"] = "Disabled (Close Exits)";
            _stringsEn["Menu_SleepBehavior"] = "Sleep Behavior: Silent Standby Coast-Down ({0})";
            _stringsEn["Menu_StateSilentSleep"] = "✓ Silent Zero-RPM (No Kickstart)";
            _stringsEn["Menu_StateBiosAutoSleep"] = "BIOS Auto (2-4s Kickstart)";
            _stringsEn["Menu_GlobalHotkeys"] = "Global Hotkeys Ctrl+Alt+F9..F12 ({0})";
            _stringsEn["Menu_DemoMode"] = "Offline Demo / Simulation Mode ({0})";
            _stringsEn["Menu_HardwareProfile"] = "Hardware Profile && EC Target";
            _stringsEn["Menu_ProfileAutoDetect"] = "Auto-Detect: {0} (Active)";
            _stringsEn["Menu_ExportProbe"] = "Export Hardware && EC Probe Report (for HX 370 / New PCs)...";
            _stringsEn["Menu_EcScanner"] = "🔬 EC Motherboard Telemetry && Differential Scanner (Tier 2 Discovery)...";
            _stringsEn["Menu_DetectedHardware"] = "Detected Hardware && Multi-Model Info...";
            _stringsEn["Menu_GmktecDrivers"] = "GMKtec Official Drivers && Manuals (K12 / Mini PCs)...";
            _stringsEn["Menu_AmdDrivers"] = "AMD Software: Adrenalin && Chipset Drivers...";
            _stringsEn["Menu_KernelSecurity"] = "🛡️ Kernel Driver && HVCI Security Status...";
            _stringsEn["Menu_ServiceActive"] = "⚙ Background Service Mode (Active — Resumes on Close)...";
            _stringsEn["Menu_ServiceInstalled"] = "⚙ Background Service Mode (Installed)...";
            _stringsEn["Menu_ServiceEnable"] = "⚙ Enable Background Service Mode (Zero-UI / Boot Autostart)...";
            _stringsEn["Menu_AntiCheatPause"] = "🎮 Auto-Pause for Anti-Cheat (EAC / BattlEye)";
            _stringsEn["Menu_AutoSwitchWorkloads"] = "🤖 Auto-Switch Profiles for Games && AI Workloads";
            _stringsEn["Menu_SlewRate"] = "🔇 Smooth Acoustic Slew-Rate Limiting (Tripwire Exempt)";
            _stringsEn["Menu_AcousticLimitsActive"] = "🎛 Acoustic Limits (Max % && Avoid Bands — Active)...";
            _stringsEn["Menu_AcousticLimits"] = "🎛 Acoustic Limits (Max % && Resonance Avoid Bands)...";
            _stringsEn["Menu_CoupleDdrSysFan"] = "🧬 Couple DDR4/DDR5 SPD Temp into Sys Fan Curve";
            _stringsEn["Menu_ExcludeUsb"] = "🔌 Exclude USB Drives from Storage SMART Polling";
            _stringsEn["Menu_SafetyTrayAlerts"] = "🔔 Safety Alerts in System Tray When Minimized";
            _stringsEn["Menu_LanguageAuto"] = "Auto (System Default)";
            _stringsEn["Menu_CheckUpdates"] = "↻ Check for Updates (GitHub Releases)...";
            _stringsEn["Menu_About"] = "About MiniFanControl v{0}...";
            _stringsEn["Menu_SupportKofi"] = "☕ Support MiniFanControl (Ko-fi)...";
            _stringsEn["MenuTip_SetupAssistant"] = "Opens the 2-step guided setup to calibrate your fan spin-up floor and generate an Auto-Tuned curve.\r\n⚠ Fans drop to 0 RPM briefly during calibration — best run when your PC is idle.";
            _stringsEn["MenuTip_WhatsNew"] = "Quick overview of the HWiNFO64-style Sensors tab, detachable Pop-Out windows, per-fan Temperature Target selector, and Standby OLED theme.";
            _stringsEn["MenuTip_PopOutSensors"] = "Detaches the live Current / Min / Max / Avg hardware sensors table into its own resizable window (ideal for a 2nd monitor).";
            _stringsEn["MenuTip_PopOutTrend"] = "Detaches the multi-sensor historical Live Trend chart into its own resizable floating window.";
            _stringsEn["MenuTip_PopOutPerf"] = "Detaches the real-time FPS & frametime Live Performance chart into its own resizable floating window.";
            _stringsEn["MenuTip_Calibrate"] = "Measures each fan's real minimum spin-up PWM floor (+2% safety margin) and max RPM.\r\n⚠ Fans drop to 0 RPM briefly per pass — run when idle with no games or heavy tasks running.";
            _stringsEn["MenuTip_FanLayout"] = "Switch between dual-fan layout (APU cooler + RAM/NVMe Sys fan) and single-fan Mini PC layout.";
            _stringsEn["MenuTip_OsdToggle"] = "Show or hide the hook-free floating In-Game OSD overlay (hotkey: Ctrl+Alt+F9).";
            _stringsEn["MenuTip_OsdLayout"] = "Toggle the In-Game OSD between a compact Vertical Stack and a wide top/bottom Horizontal Bar.";
            _stringsEn["MenuTip_OsdLock"] = "When locked, mouse clicks pass straight through the OSD to your game. Unlock to reposition it by dragging.";
            _stringsEn["MenuTip_OsdConfig"] = "Jump to the OSD Studio tab to choose visible sensors, graph modes, scale tier (100%–185%), opacity, and quick snaps.";
            _stringsEn["MenuTip_ResetPeaks"] = "Clears recorded session Min / Avg / Peak temperatures, power, FPS lows, and RPM stats.";
            _stringsEn["MenuTip_ExportCsv"] = "Saves all recorded live telemetry samples from this session to a CSV or JSONL file for Excel or benchmark analysis.";
            _stringsEn["MenuTip_SessionSummary"] = "Views or exports a structured summary of session peaks/averages, thermal safety events, and per-game Run History (.txt / .json).";
            _stringsEn["MenuTip_DiskLog"] = "Streams live telemetry samples to disk in CSV or JSONL with automatic 10 MB / daily rotation & 10-file retention under %LocalAppData%\\MiniFanControl\\logs\\.";
            _stringsEn["MenuTip_Mqtt"] = "Configure opt-in read-only MQTT 3.1.1 telemetry publishing & Home Assistant Auto-Discovery (shared by GUI and MiniFanControlService).";
            _stringsEn["MenuTip_AutoTune"] = "Synthesizes a quiet 5-point fan curve around your calibrated spin floor and current BIOS TDP envelope.\r\n⚠ Best run when your PC is idle so your idle thermal baseline is accurate.";
            _stringsEn["MenuTip_DashboardMode"] = "Toggles between Basic Mode (CPU + Fan tiles, simplified curve, Calibrate & Auto-Tune) and Advanced Mode (all 8 sensors, Live Trend, Perf, OSD Studio & manual sliders).";
            _stringsEn["MenuTip_ExportCurveJson"] = "Saves the active APU + Sys curve to a shareable versioned .json file (schemaVersion 1) with hardware & calibration metadata.";
            _stringsEn["MenuTip_ImportCurveJson"] = "Loads a shared MiniFanControl curve (.json) file and automatically clamps non-zero points to your local calibrated anti-stall floor.";
            _stringsEn["MenuTip_CopyCurve"] = "Copies your active APU & Sys fan curve points to the clipboard so you can back them up or share them.";
            _stringsEn["MenuTip_ImportCurveClip"] = "Loads a shared MiniFanControl fan curve from your clipboard.";
            _stringsEn["MenuTip_ExitSafety"] = "Controls what happens when MiniFanControl completely exits (not minimized).\r\n• Enabled (Recommended): Restores safe BIOS Auto fan control on exit/crash.\r\n• Disabled: Leaves your last manual/curve PWM active after exit.";
            _stringsEn["MenuTip_CloseToTray"] = "Controls what clicking the window 'X' button does (same setting as the Options checkbox).\r\n• Enabled: Hides the full GUI into the system tray so tray temps, OSD, and curves stay live.\r\n• Disabled: Fully exits the GUI.";
            _stringsEn["MenuTip_SleepBehavior"] = "Controls fan behavior when Windows enters Sleep / Modern Standby.\r\n• Silent Zero-RPM: Gently coasts fans down without a noisy 2–4s BIOS fan burst.\r\n• BIOS Auto: Hands fans straight back to motherboard firmware during sleep.";
            _stringsEn["MenuTip_GlobalHotkeys"] = "Enables system-wide shortcuts while gaming: Ctrl+Alt+F9 (OSD), F10 (Balanced), F11 (Performance), F12 (Silent / Reset Auto).";
            _stringsEn["MenuTip_DemoMode"] = "Runs synthetic sensors and simulated fans without touching real hardware — useful for testing curves, OSD, and themes safely.";
            _stringsEn["MenuTip_HardwareProfile"] = "View or override the detected Mini PC hardware profile and EC/Super I/O register map (Auto-Detect is recommended).";
            _stringsEn["MenuTip_VerifySuperIo"] = "Runs a non-destructive per-channel pairing test on your standard Super I/O chip (captures BIOS state, verifies PWM response, restores BIOS) to unlock independent multi-fan control.";
            _stringsEn["MenuTip_UnlockExternal"] = "Explicitly authorizes active fan writes for this community or scanned profile on this motherboard only (auto-revokes if the JSON changes).";
            _stringsEn["MenuTip_ConfigureHeaders"] = "Inspect detected fan headers, mark/unmark read-only AIO pump headers (for non-MSI Ch3/Ch4 pump wiring), and confirm each fan's temperature target source.";
            _stringsEn["MenuTip_RevokeUnlock"] = "Restores BIOS Auto and revokes local Tier 2 / Tier 3 write authorization on this motherboard.";
            _stringsEn["MenuTip_ExportProbe"] = "Saves a full 256-byte EC/Super I/O diagnostic dump (ec-probe-report.txt) for troubleshooting or verifying new Mini PCs.";
            _stringsEn["MenuTip_EcScanner"] = "Interactive scanner that watches EC registers change under load to discover fan/sensor offsets on new Mini PC models.";
            _stringsEn["MenuTip_SubmitHardware"] = "Generates a PII-redacted hardware JSON report and opens a pre-filled GitHub Issue to request native support for your Mini PC.";
            _stringsEn["MenuTip_DetectedHardware"] = "Displays your detected motherboard DMI info, active EC/Super I/O controller, and supported Ryzen Mini PC models.";
            _stringsEn["MenuTip_GmktecDrivers"] = "Opens GMKtec's official driver and BIOS downloads page in your web browser.";
            _stringsEn["MenuTip_AmdDrivers"] = "Opens AMD's official Adrenalin & Ryzen chipset driver downloads page in your web browser.";
            _stringsEn["MenuTip_KernelSecurity"] = "Inspect active driver (PawnIO HVCI-safe / InpOut64 / Read-Only), SHA256 pin verification, and EC mutex status.";
            _stringsEn["MenuTip_ServiceMode"] = "Runs your saved curves headlessly as a Windows Service (~3–5 MB RAM, 0% CPU) starting at Windows boot.\r\n• Unlike 'Minimize to Tray', you can fully close the GUI and curves keep running.\r\n• Opening the GUI pauses the service; closing it hands control right back.";
            _stringsEn["MenuTip_AntiCheat"] = "Automatically restores BIOS Auto (and unloads legacy non-PawnIO drivers) whenever Easy Anti-Cheat or BattlEye is running, then resumes curves on exit.";
            _stringsEn["MenuTip_AutoSwitch"] = "Automatically switches to Performance mode when games launch and AI Workload mode during local LLM / NPU activity, then returns cleanly after cooldown.";
            _stringsEn["MenuTip_SlewRate"] = "Limits abrupt PWM jumps (+15%/s up, -8%/s down) for quieter fan acoustics on transient load spikes. Emergency >=90°C tripwire always bypasses instantly.";
            _stringsEn["MenuTip_AcousticLimits"] = "Configure per-fan soft max % ceilings and acoustic resonance avoid bands (e.g. skip noisy 42–48% cabinet hum). Emergency >=90°C tripwire always overrides.";
            _stringsEn["MenuTip_CoupleDdr"] = "Tracks the highest temperature across RAM SO-DIMM sticks (DDR5 SPD5118 or DDR4 JC42.4) and NVMe SSDs for Sys Fan control (falls back to APU only if neither sensor is available).";
            _stringsEn["MenuTip_ExcludeUsb"] = "Skips external USB HDD/SSD enclosures during NVMe/SATA temperature polling to prevent drive spin-up wakeups and USB bridge latency.";
            _stringsEn["MenuTip_SafetyTray"] = "Shows Windows tray notifications for thermal tripwire, failsafe latch, sensor loss, fan stall, or calibration completion while minimized.";
            _stringsEn["MenuTip_Language"] = "Choose the UI language (supports Auto, English, Korean, Chinese, German, Spanish, French, Japanese, and custom lang/*.json files).";
            _stringsEn["MenuTip_CheckUpdates"] = "Manually checks GitHub Releases for a newer version of MiniFanControl (never phones home automatically).";
            _stringsEn["MenuTip_About"] = "Version info, active hardware profile, driver status, and project links.";
            _stringsEn["MenuTip_SupportKofi"] = "Optional donation to support open-source development & code signing (MiniFanControl is always 100% free & open source).";
            _stringsEn["Tip_Init_CpuEc"] = "APU / CPU Package Temperature (EC Register 0x70 • Tctl/Tdie)\r\n• Thermal Throttling Protection: Boosts both fans to 100% at ≥90°C and holds until ≤75°C (15°C cooldown hysteresis).\r\n• BIOS Power Modes (EC 0x31/0x32): Silent, Balanced (~47–53W), and Performance (~59W+) are the native BIOS TDP presets.\r\n• EC Slew-Rate Limiting: IT5570E firmware ramps fan speed smoothly (~4–5%/s, ~15–20s to max) in both BIOS Auto and Custom Curves.\r\n• Tip: Use the BIOS Power bar at the top (Silent / Balanced / Perf) to change TDP independently of any Custom Fan Curve.\r\nLeft-click to highlight CPU Trend • Click again to open APU Fan curve • Right-click to reset peaks.";
            _stringsEn["Tip_Init_CpuSio"] = "APU / CPU Package Temperature (Tctl/Tdie)\r\n• Thermal Throttling Protection: Boosts both fans to 100% at ≥90°C and holds until ≤75°C (15°C cooldown hysteresis).\r\nLeft-click to highlight CPU Trend • Click again to open APU Fan curve • Right-click to reset peaks.";
            _stringsEn["Tip_Init_Igpu"] = "Integrated Radeon Graphics Temperature (AMD ADL2 PMLog GFX/SoC Sensor)\r\nLeft-click to highlight iGPU Trend • Click again to open APU Fan curve • Right-click to reset peaks.";
            _stringsEn["Tip_Init_Ram"] = "DDR5 Memory Temperature, Dual-Stick Delta, Capacity & Speed\r\nLeft-click to highlight RAM Trend • Click again to open Sys Fan curve • Right-click to reset peaks.";
            _stringsEn["Tip_Init_Nvme"] = "NVMe Storage Temperature, Health, Power & I/O Throughput\r\nLeft-click to highlight NVMe Trend • Click again to open Sys Fan curve • Right-click to reset peaks.";
            _stringsEn["Tip_Init_Power"] = "APU Package Power (CPU + iGPU + SoC Telemetry & VRM Limits)\r\nLeft-click to highlight Power Trend on the big graph • Right-click to reset peaks.";
            _stringsEn["Tip_Init_Chassis"] = "Motherboard Chassis Ambient, Chipset (PCH) & VRM Temperature\r\nLeft-click to toggle Live Trend • Right-click to reset peaks.";
            _stringsEn["Tip_Init_Fps"] = "Live Frame Rate (FPS), Frametime, 1%/0.1% Lows & Latency (RTSS / Native ETW)\r\nLeft-click to toggle Live Perf / Live Trend • Right-click to reset peaks.";
            _stringsEn["Tip_Init_ApuFan"] = "APU / CPU Fan Tachometer & Active Duty\r\nLeft-click to highlight APU Fan • Click again to open APU Fan curve • Right-click to reset peaks.";
            _stringsEn["Tip_Init_SysFan"] = "System RAM / NVMe Fan Tachometer & Active Duty\r\nLeft-click to highlight Sys Fan • Click again to open Sys Fan curve • Right-click to reset peaks.";
            _stringsEn["Tip_Init_ExtraFan"] = "Extra NAS Fan {0} Tachometer & Active Duty\r\nLeft-click to highlight on Live Trend • Click again to open its Tuning Tab.";
            _stringsEn["Tip_RecentTrend90s"] = "Recent Trend (~90s): {0}";
            _stringsEn["Tip_CalibratedCeiling"] = "Calibrated Hardware Ceiling: ~{0} RPM";
            _stringsEn["Tip_TempTarget"] = "• Temperature Target: {0}";
            _stringsEn["Tip_HwChannelSio"] = "• Hardware Channel: Super I/O Channel {0}";
            _stringsEn["Tip_HwSensorIt8613Apu"] = "• Hardware Sensor: IT8613E Super I/O Register 0x0E/0x19 (High/Low Tachometer Byte)";
            _stringsEn["Tip_HwSensorIt8613Sys"] = "• Hardware Sensor: IT8613E Super I/O Register 0x0F/0x1A (High/Low Tachometer Byte)";
            _stringsEn["Tip_HwSensorEc"] = "• Hardware Sensor: EC Register 0x{0:X2}/0x{1:X2} (High/Low Tachometer Byte)";
            _stringsEn["Tip_MinSpinEcMode"] = "• Minimum Spin Floor: ~{0}% PWM • Active EC Mode: {1}";
            _stringsEn["Tip_MinSpinActiveMode"] = "• Minimum Spin Floor: ~{0}% PWM • Active Mode: {1}";
            _stringsEn["Tip_Foot_ApuFan"] = "Left-click to spotlight APU Fan on big graph • Right-click to reset peaks.";
            _stringsEn["Tip_Foot_SysFan"] = "Left-click to spotlight on Live Trend • Right-click to reset peaks.";
            _stringsEn["Tip_Foot_ExtraFan"] = "Left-click to spotlight on Live Trend • Click again to open its Tuning Tab.";
            _stringsEn["Tip_Foot_Chassis"] = "Left-click to toggle Live Trend • Right-click to reset peaks.";
            _stringsEn["Tip_Foot_Fps"] = "Left-click to toggle Live Perf / Live Trend • Right-click to reset peaks.";
            _stringsEn["Tip_Cpu_TitleDesktop"] = "CPU Package Temperature: {0}°C (AMD SMN Tctl/Tdie)";
            _stringsEn["Tip_Cpu_TitleApu"] = "APU / CPU Package Temperature: {0}°C (EC Register 0x70 • Tctl/Tdie)";
            _stringsEn["Tip_Cpu_Load"] = "  • CPU Total Load                      : {0}%";
            _stringsEn["Tip_Cpu_Clock"] = "  • CPU Effective Clock{0}: {1} MHz ({2:0.00} GHz)";
            _stringsEn["Tip_Cpu_Power"] = "  • CPU Package Power ({0})     : {1} W";
            _stringsEn["Tip_Cpu_Socket"] = "  • Motherboard CPU Socket Temp         : {0}°C";
            _stringsEn["Tip_Cpu_Throttle"] = "  • Thermal Throttling (HTC / PROCHOT)   : {0}";
            _stringsEn["Tip_Cpu_ThrottleYes"] = "⚠️ YES (Active)";
            _stringsEn["Tip_Cpu_ThrottleNo"] = "No (Normal)";
            _stringsEn["Tip_Cpu_Session"] = "Session CPU Temp (Min / Avg / Peak): {0}°C / {1:0.0}°C / {2}°C{3}  (Click box to reset)";
            _stringsEn["Tip_Cpu_PeakLoad"] = " (Peak Load: {0}%)";
            _stringsEn["Tip_Cpu_Note"] = "Primary thermal input used by hardware and custom fan curves.";
            _stringsEn["Tip_Gpu_Title"] = "{0} Temperature: {1}°C{2}";
            _stringsEn["Tip_Gpu_Integrated"] = "Integrated Radeon Graphics";
            _stringsEn["Tip_Gpu_Discrete"] = "Discrete GPU";
            _stringsEn["Tip_Gpu_HotspotSuffix"] = " (Hotspot: {0}°C)";
            _stringsEn["Tip_Gpu_Clock"] = "  • Core Clock (PMLOG_CLK_GFXCLK)         : {0} MHz";
            _stringsEn["Tip_Gpu_Activity"] = "  • {0} Activity (PMLOG_ACTIVITY_GFX)     : {1}%";
            _stringsEn["Tip_Gpu_Power"] = "  • {0} Power                             : {1} W{2}";
            _stringsEn["Tip_Gpu_Voltage"] = "  • Core Voltage (PMLOG_GFX_VOLTAGE)      : {0} mV";
            _stringsEn["Tip_Gpu_Hotspot"] = "  • Junction Hotspot (PMLOG_HOTSPOT)      : {0} °C{1}";
            _stringsEn["Tip_Gpu_Vram"] = "  • VRAM / Memory Temp (PMLOG_TEMP_MEM)   : {0} °C";
            _stringsEn["Tip_Gpu_Fan"] = "  • GPU Onboard Fan                       : {0} RPM{1}";
            _stringsEn["Tip_Gpu_Npu"] = "  • Ryzen AI NPU (PMLOG_NPU_BUSY_AVG)     : {0}%{1}";
            _stringsEn["Tip_Gpu_Session"] = "Session {0} Temp (Min / Avg / Peak): {1}°C / {2:0.0}°C / {3}°C  (Click box to reset)";
            _stringsEn["Tip_Gpu_SessionPeaks"] = "Session Peaks: Hotspot ▲{0}°C{1}";
            _stringsEn["Tip_Gpu_Driver"] = "Radeon Software Driver: {0}";
            _stringsEn["Tip_Gpu_NoteDiscrete"] = "Reads live discrete GPU telemetry via AMD ADL2 / NVIDIA NVML.";
            _stringsEn["Tip_Gpu_NoteIgpu"] = "Reads live Radeon iGPU telemetry via AMD ADL2 (atiadlxx.dll).";
            _stringsEn["Tip_Pwr_DesktopTitle"] = "Total System Power (Est): {0} W  (CPU/GPU measured + RAM/NVMe est)";
            _stringsEn["Tip_Pwr_DesktopSession"] = "Session Power (Min / Avg / Peak): {0}W / {1:0.0}W / {2}W  (Right-click to reset)";
            _stringsEn["Tip_Pwr_DesktopBreakdown"] = "Component Power Breakdown (Desktop System):";
            _stringsEn["Tip_Pwr_DesktopCpu"] = "  • CPU Package Power (RAPL PPT)          : {0} W{1}";
            _stringsEn["Tip_Pwr_DesktopGpu"] = "  • Discrete GPU Board Power              : {0} W{1}";
            _stringsEn["Tip_Pwr_DesktopRam"] = "  • DDR5 Memory Modules                   : ~{0:0.0} W";
            _stringsEn["Tip_Pwr_DesktopNvme"] = "  • NVMe Storage                          : ~{0:0.0} W";
            _stringsEn["Tip_Pwr_RailsHeader"] = "Motherboard ATX PSU & CPU Voltage Rails (Super I/O):";
            _stringsEn["Tip_Pwr_BoardThermalsHeader"] = "Motherboard Power Delivery & Thermals:";
            _stringsEn["Tip_Pwr_VrmTemp"] = "  • VRM MOS Temperature                   : {0} °C";
            _stringsEn["Tip_Pwr_PchTemp"] = "  • Chipset / PCH Temperature             : {0} °C";
            _stringsEn["Tip_Pwr_AmbTemp"] = "  • Board Ambient Temperature             : {0} °C";
            _stringsEn["Tip_Pwr_DesktopNote"] = "Note: Sums measured CPU + GPU + RAM + NVMe power (excludes PSU AC/DC efficiency loss, fans & RGB).";
            _stringsEn["Tip_Pwr_ApuTitle"] = "Total APU Package Power (PPT): {0} W";
            _stringsEn["Tip_Pwr_ActiveEnvelope"] = "Active EC Power Envelope: {0}";
            _stringsEn["Tip_Pwr_ApuSession"] = "Session Power (Min / Avg / Peak): {0}W / {1:0.0}W / {2}W  (Click box to reset)";
            _stringsEn["Tip_Pwr_ApuWhatIs"] = "What this figure is made up of (AMD Ryzen APU Socket):";
            _stringsEn["Tip_Pwr_DirectSensors"] = "Direct Sensor Readings (Measured AMD APU Package PMLOG):";
            _stringsEn["Tip_Pwr_EstSensors"] = "Algorithmic Breakdown [Estimated - Individual Rail Telemetry Unexposed]:";
            _stringsEn["Tip_Pwr_DeepSilicon"] = "Deep Silicon Telemetry (Tier 3 AMD SMU / SMN 0xCF8/0xCFC):";
            _stringsEn["Tip_Pwr_SensorSource"] = "Sensor Source: {0}";
            _stringsEn["Tip_Pwr_ApuNote"] = "Note: Measures APU silicon package power only. Excludes DDR5, NVMe, fans & DC losses.";
            _stringsEn["Tip_ApuFan_Title"] = "APU / CPU Fan Tachometer: {0} RPM (PWM Duty: {1}%)";
            _stringsEn["Tip_ApuFan_Session"] = "Session APU Fan (Min / Avg / Peak): {0} RPM / {1:0} RPM / {2} RPM  (Click box to reset)";
            _stringsEn["Tip_SysFan_SingleDisabled"] = "Single-fan mini PC configuration.\r\nSystem RAM/NVMe secondary fan is disabled.";
            _stringsEn["Tip_SysFan_HeaderDesktop"] = "Chassis / System Fan Tachometer";
            _stringsEn["Tip_SysFan_HeaderMini"] = "System RAM / NVMe Fan Tachometer";
            _stringsEn["Tip_SysFan_Title"] = "{0}: {1} RPM (PWM Duty: {2}%)";
            _stringsEn["Tip_SysFan_Session"] = "Session {0} (Min / Avg / Peak): {1} RPM / {2:0} RPM / {3} RPM  (Click box to reset)";
            _stringsEn["Tip_SysFan_NvmeCoupling"] = "• NVMe Thermal Coupling: Active (M.2 Temp: {0}°C)";
            _stringsEn["Tip_ExtraFan_PwmOnlyTitle"] = "{0}: PWM-Only Header (Duty: {1}% — RPM Feedback Unavailable)";
            _stringsEn["Tip_ExtraFan_PwmOnlyMinDuty"] = "• Minimum Duty: 30% assumed (spin-up & mechanical stall cannot be verified without tachometer).";
            _stringsEn["Tip_ExtraFan_PwmOnlyStall"] = "• Stall Guard: Exempted (no tachometer feedback on this hardware header).";
            _stringsEn["Tip_ExtraFan_TachTitle"] = "{0} Tachometer: {1} RPM (PWM Duty: {2}%)";
            _stringsEn["Tip_ExtraFan_ControlState"] = "• Control State: {0}";
            _stringsEn["Tip_ExtraFan_StateReadOnly"] = "Read-Only Telemetry";
            _stringsEn["Tip_ExtraFan_StateManual"] = "Active Software PWM";
            _stringsEn["Tip_ExtraFan_StateBios"] = "Motherboard / BIOS Auto";
            _stringsEn["Tip_ExtraFan_StorageCtx"] = "• Storage Thermal Context: NVMe {0}°C{1}";
            _stringsEn["Tip_Nvme_MultiTitle"] = "NVMe Storage ({0} Drives Detected • ~{1:0.0}W):";
            _stringsEn["Tip_Nvme_SingleTitle"] = "NVMe Storage: {0}";
            _stringsEn["Tip_Nvme_LiveTempPwr"] = "• Live Composite Temperature: {0} • Estimated Power: ~{1:0.0} W";
            _stringsEn["Tip_Nvme_Throughput"] = "• Real-Time Throughput: {0:0.0} MB/s Read • {1:0.0} MB/s Write{2}";
            _stringsEn["Tip_Nvme_Health"] = "• Drive Health: {0}% ({1}% Lifetime Wear)";
            _stringsEn["Tip_Nvme_Spare"] = "• Available Spare Blocks: {0}%";
            _stringsEn["Tip_Nvme_Smart"] = "• SMART Reliability Status: {0}";
            _stringsEn["Tip_Nvme_SmartHealthy"] = "Healthy (0x00)";
            _stringsEn["Tip_Nvme_SmartWarn"] = "WARNING (0x{0:X2})";
            _stringsEn["Tip_Nvme_SataArray"] = "SATA / HDD Array ({0} Drives Detected): Hottest {1}{2}";
            _stringsEn["Tip_Nvme_Session"] = "Session NVMe Temp (Min / Avg / Peak): {0}°C / {1:0.0}°C / {2}°C  (Click box to reset)";
            _stringsEn["Tip_Nvme_Note"] = "Query Method: Native Windows IOCTL_STORAGE_QUERY_PROPERTY & IOCTL_DISK_PERFORMANCE.\r\nMulti-drive enumeration accommodates multiple M.2 NVMe slots (PhysicalDrive0-3 / C:).\r\nCoupled to Fan 2 (Sys Fan) for proactive M.2 SSD cooling.\r\nLeft-click to spotlight NVMe on the big graph • Right-click to reset peaks.";
            _stringsEn["Tip_Ram_Title"] = "System Physical Memory: {0:F1} GB Used / {1:F1} GB Total ({2}% Load)";
            _stringsEn["Tip_Ram_Avail"] = "• Available Physical RAM: {0:F1} GB";
            _stringsEn["Tip_Ram_Speed"] = "• Memory Speed (Dual Data Rate): {0} MT/s ({1})";
            _stringsEn["Tip_Ram_BaseClk"] = "  - Base Memory Clock (PMLOG_CLK_MEMCLK): {0} MHz (Real MCLK • {1} MT/s Dual Data Rate)";
            _stringsEn["Tip_Ram_DualHeader"] = "• DDR5 SPD Hub Temperatures (Dual Stacked SO-DIMMs):";
            _stringsEn["Tip_Ram_Dimm0"] = "  - DIMM 0 (Channel A / Bottom Stick): {0}°C (SPD5118 Hub{1})";
            _stringsEn["Tip_Ram_Dimm1"] = "  - DIMM 1 (Channel B / Top Stick)   : {0}°C (SPD5118 Hub{1})";
            _stringsEn["Tip_Ram_Delta"] = "  - Stack Thermal Differential (ΔT)  : {0}°C";
            _stringsEn["Tip_Ram_SingleSpd"] = "• DDR5 SPD Hub Temperature: {0}°C ({1} SO-DIMM • JEDEC JESD300 PMIC{2})";
            _stringsEn["Tip_Ram_SingleWord"] = "Single";
            _stringsEn["Tip_Ram_CompositeWord"] = "Composite";
            _stringsEn["Tip_Ram_PeakSuffix"] = " • Peak: {0}°C";
            _stringsEn["Tip_Ram_EstPower"] = "• Estimated DDR5 Power: ~{0:F1} W ({1}x SO-DIMMs @ 1.1V JEDEC PMIC)";
            _stringsEn["Tip_Ram_SocPower"] = "• APU Memory Controller & Fabric (VDD_SOC): {0} W";
            _stringsEn["Tip_Ram_Fclk"] = "• Infinity Fabric Clock (FCLK): {0} MHz ({1})";
            _stringsEn["Tip_Ram_FclkSynced"] = "1:1 Fabric Synchronized";
            _stringsEn["Tip_Ram_FclkAsync"] = "Asynchronous";
            _stringsEn["Tip_Ram_Session"] = "Session RAM Power (Min / Avg / Peak): ~{0:0.0}W / ~{1:0.0}W / ~{2:0.0}W  (Click box to reset)";
            _stringsEn["Tip_Ram_Note"] = "Query Method: Win32 GlobalMemoryStatusEx (sub-microsecond latency, zero overhead).\r\nNote: Physical RAM sticks use motherboard/on-DIMM PMIC rails without public Win32 shunt sensors;\r\nMemory controller power is tracked by APU SoC rail.\r\nLeft-click to spotlight RAM Power on the big graph • Right-click to reset peaks.";
            _stringsEn["Tip_Chassis_Title"] = "Chassis Ambient Temperature ({0}): {1}{2}{3}";
            _stringsEn["Tip_Chassis_SrcNct"] = "Motherboard Thermistor";
            _stringsEn["Tip_Chassis_SrcIte"] = "IT8613 Sensor 4";
            _stringsEn["Tip_Chassis_Session"] = "\r\nSession Min/Max: {0}{3} / {1}{3} (Avg {2:0.0}{3})";
            _stringsEn["Tip_Chassis_Pch"] = "\r\nChipset / PCH Temperature: {0}{1}{2}";
            _stringsEn["Tip_Chassis_Vrm"] = "\r\nVRM MOS Temperature: {0}{1}{2}";
            _stringsEn["Tip_Fps_Live"] = "Live Frame Rate: {0} FPS ({1:0.0} ms frametime)";
            _stringsEn["Tip_Fps_Session"] = "\r\nSession Min / Avg / Max: {0} / {1:0.0} / {2} FPS";
            _stringsEn["Tip_Fps_Lows"] = "\r\nPercentile Lows:";
            _stringsEn["Tip_Fps_Latency"] = "\r\nLatency:";
            _stringsEn["Tip_Fps_Process"] = "\r\nActive Process: {0}";
            _stringsEn["Tip_Fps_FrameGen"] = "\r\nFrame Generation: {0}";
            _stringsEn["Tip_Fps_Standby"] = "Live Frame Rate: Standby (No active 3D game detected)";
            _stringsEn["Tip_Fps_LastSession"] = "\r\nLast Session Min / Avg / Max: {0} / {1:0.0} / {2} FPS";
            _stringsEn["Tip_Fps_CaptureSource"] = "\r\nCapture Source: {0}";
            _stringsEn["SetupAssistant.ReadOnlySubtitle"] = "Unverified hardware detected — running in Safe Read-Only Monitoring Mode (fan writes disabled).";
            _stringsEn["SetupAssistant.SafetyDesc"] = "Calibration stops fans to 0 RPM for a short while to find their spin-up floor, and Auto-Tune reads your idle temperature. If heavy apps or games are running, click 'Done & Start Using App' and tune later when idle (Tools & Drivers menu).";
            _stringsEn["SetupAssistant.Step1Desc"] = "Mini PC blower fans stall below a specific PWM threshold. The 3-pass wizard briefly coasts fans to 0 RPM, then steps up to measure your exact spin-up % (+2% safety margin, 88°C thermal auto-abort active) — unlocking quiet low-speed operation when run on an idle PC.";
            _stringsEn["SetupAssistant.Step2Desc"] = "Auto-Tune reads your measured calibration floor, observed idle baseline (anti-hunting), and APU TDP power envelope (acoustic knee) to build a custom 5-point APU and Sys fan curve. Run Auto-Tune at idle right after calibration for the quietest acoustics and 100% safety.";
            _stringsEn["SetupAssistant.Step2Success"] = "✓ Auto-Tuned Curve Active! (APU Min: {0}%, Sys Min: {1}%)";
            _stringsEn["SetupAssistant.Step3Desc"] = "• Press Ctrl+Alt+F9 anytime to toggle the transparent in-game OSD overlay.\r\n• Customize points on the curve canvas or switch to 'Balanced' / 'Performance' tabs.\r\n• Click 'Reset Auto' anytime to safely revert to native BIOS automatic control.";
            _stringsEn["SetupAssistant.ReadOnlyReadiness"] = "ℹ Safe Read-Only Mode active — fan tuning is disabled on unverified hardware.";
            _stringsEn["SetupAssistant.IdleHint"] = "• Ensure no heavy workloads or games are running before starting Step 1.";
            _stringsEn["SetupAssistant.LoadWarning"] = "⚠ Active load detected ({0}) — close heavy tasks and wait for idle before tuning.";
            _stringsEn["SetupAssistant.IdleOk"] = "✓ Idle check: System looks idle ({0}) — safe to run fan tuning now.";
            _stringsEn["SetupAssistant.ReadOnlyBadge"] = "👁️ Read-Only (Writes Disabled)";
            _stringsEn["Calib_Badge_Uncalibrated"] = "○ Uncalibrated (Default 30% min — Click to Calibrate)";
            _stringsEn["Calib_Badge_MinDual"] = "Min {0}%/{1}%";
            _stringsEn["Calib_Badge_MinSingle"] = "Min {0}%";
            _stringsEn["Calib_Badge_Stale"] = "⚠ Calibrated {0} (>6m ago • {1} — Re-Calibrate)";
            _stringsEn["Calib_Badge_Fresh"] = "✓ Calibrated {0} ({1})";
            _stringsEn["Tip_CalibBadge"] = "Shows when your fans were last calibrated and their minimum anti-stall PWM %.\r\nClick to run the 3-pass real-time Fan Calibration Wizard.\r\n⚠ Fans drop to 0 RPM briefly during calibration — run when idle with no heavy load.";
            _stringsEn["Calib_Title"] = "MiniFanControl — Real-Time Fan Calibration";
            _stringsEn["Calib_NeverCalibrated"] = "Current Status: Never calibrated (using default 30% minimum spin floor).";
            _stringsEn["Calib_LastCalibrated"] = "Last Calibrated: {0}  •  Saved Floor: {5} {1}% ({2} RPM) / Sys {3}% ({4} RPM)";
            _stringsEn["Calib_IntroDetail"] = "Waits for full 0 RPM coast-down (up to 35s from 100%) and 5.0s+ stabilization per step (+2% margin).";
            _stringsEn["Calib_SafetyTitle"] = "⚠ Fans Will Briefly Drop to 0 RPM — Run Only When Idle";
            _stringsEn["Calib_SafetyBody"] = "Close games and heavy workloads first (CPU ≥88°C, NVMe ≥78°C, HDD ≥55°C auto-abort). Or pick one fan below to keep other fans cooling.";
            _stringsEn["Calib_ThreePass"] = "3-Pass Verification (Recommended — 3× min-spin check)";
            _stringsEn["Calib_OnePass"] = "1-Pass Standard";
            _stringsEn["Calib_TargetFan"] = "Target Fan:";
            _stringsEn["Calib_Ready"] = "Ready — Close heavy apps, then click 'Start Calibration'";
            _stringsEn["Calib_LiveInitCpu"] = "Live Telemetry: CPU Fan: -- RPM  |  Sys Fan: -- RPM  |  CPU: --°C  |  Power: --W";
            _stringsEn["Calib_LiveInitApu"] = "Live Telemetry: APU Fan: -- RPM  |  Sys Fan: -- RPM  |  CPU: --°C  |  Power: --W";
            _stringsEn["Calib_LogIntro"] = "Before starting: Ensure your PC / NAS is idle (close games, scrubs & heavy tasks).\r\n• Tip: Pick a single fan in 'Target Fan' to calibrate one fan while other fans keep cooling.\r\n• Phase 1: Commands stop PWM (0% Super I/O / 1% EC) until rotors stop or settle at hardware floor.\r\n• Phase 2: Full curve sweep (5%..100%) with stabilization settle for desktop PWM & NAS fans.\r\n• Thermal Aborts: CPU >=88°C, NVMe >=78°C, or SATA HDD >=55°C immediately force 100% cooling.\r\n";
            _stringsEn["Calib_StartBtn"] = "▶ Start Calibration";
            _stringsEn["Calib_StopCancelBtn"] = "Stop / Cancel";
            _stringsEn["Calib_StopBtn"] = "Stop Calibration";
            _stringsEn["Calib_RerunBtn"] = "↻ Re-Run Calibration";
            _stringsEn["Calib_ApplyBtn"] = "✓ Apply & Save Calibration";
            _stringsEn["Calib_Stopping"] = "Stopping calibration and restoring Auto mode...";
            _stringsEn["Calib_LivePreFlight"] = "Live: {4}: {0,4} RPM | Sys Fan: {1,4} RPM | CPU: {2}°C | Power: {3}W";
            _stringsEn["Calib_LoadWarning"] = "⚠ Active load detected ({0}) — let PC idle before calibrating";
            _stringsEn["Calib_IdleOk"] = "✓ Idle check OK ({0}) — click 'Start Calibration' when ready";
            _stringsEn["Calib_ConfirmHeavyTitle"] = "MiniFanControl — Heavy Load Detected (0 RPM Phase)";
            _stringsEn["Calib_ConfirmHeavyBody"] = "Active workload or elevated temperature detected ({0}).\n\nDuring calibration, your fans will drop to 0 RPM for a short while (up to 35s per pass) to measure their exact spin-up floor. Running calibration under heavy load can cause rapid heat buildup or trigger an 88°C thermal safety abort.\n\nIt is safer and preferred to close games, benchmarks, or background workloads and let the PC idle first.\n\nDo you still want to start fan calibration right now?";
            _stringsEn["Calib_ConfirmNormalTitle"] = "MiniFanControl — Fan Calibration Notice (0 RPM Phase)";
            _stringsEn["Calib_ConfirmNormalBody"] = "During calibration, your fans will drop to 0 RPM for a short while at the start of each pass to measure their exact motor spin-up floor, then sweep up to 100%.\n\n• Make sure no games, benchmarks, or heavy tasks are running.\n• Automatic 88°C thermal safety abort remains active throughout.\n\nStart fan calibration now?";
            _stringsEn["Calib_TargetAll"] = "All Writable Tach Fans ({0} channels — Full System Sweep)";
            _stringsEn["Calib_TargetFanN"] = "Fan {0} Only — {1} (keeps other fans cooling)";
            _stringsEn["Calib_Error"] = "⚠ Calibration Error: {0}";
            _stringsEn["Calib_ThermalAbort"] = "⚠ Thermal safety abort ({0}) — Fans restored to Auto.";
            _stringsEn["Calib_Canceled"] = "Calibration canceled — Fans restored to Auto.";
            _stringsEn["Calib_DoneFan1"] = "✓ Fan 1 ({2}) Calibrated! Safe Min: {0}% ({1} RPM Max)";
            _stringsEn["Calib_DoneFan2"] = "✓ Fan 2 (Sys) Calibrated! Safe Min: {0}% ({1} RPM Max)";
            _stringsEn["Calib_DoneExtra"] = "✓ {0} Calibrated! Safe Min: {1}% ({2} RPM Max)";
            _stringsEn["Calib_DoneAll"] = "✓ Calibration Complete! Safe Min: {2} {0}% | Sys {1}";
            _stringsEn["NewMode_Title"] = "Add Custom Fan Mode";
            _stringsEn["NewMode_Label"] = "Mode Name:";
            _stringsEn["NewMode_Create"] = "Create";
            _stringsEn["NewMode_InvalidNameBody"] = "Profile name cannot contain the characters: |, ;, or =";
            _stringsEn["NewMode_InvalidNameTitle"] = "Invalid Name";
            _stringsEn["Kernel_TitleStartup"] = "MiniFanControl — Hardware Driver Setup (PawnIO Recommended)";
            _stringsEn["Kernel_TitleStatus"] = "MiniFanControl — Kernel Driver & HVCI Security Status";
            _stringsEn["Kernel_HeadingStartup"] = "🛡 Kernel Driver Needed for Fan Control & EC Telemetry";
            _stringsEn["Kernel_HeadingStatus"] = "🛡 Kernel Driver, PawnIO & HVCI Security Status";
            _stringsEn["Kernel_SubStartup"] = "MiniFanControl could not open a kernel hardware driver on this PC. Safe Read-Only monitoring works, but fan curves & EC telemetry require PawnIO.";
            _stringsEn["Kernel_SubStatus"] = "Inspect active kernel driver verification, Windows 11 Memory Integrity (HVCI) compatibility, and signed PawnIO modules.";
            _stringsEn["Kernel_GuideHeader"] = "Recommended: HVCI-Safe PawnIO Driver (Free, Open-Source & EV-Signed)";
            _stringsEn["Kernel_DownloadBtn"] = "Download PawnIO (pawnio.eu)";
            _stringsEn["Kernel_VisitBtn"] = "Visit pawnio.eu";
            _stringsEn["Kernel_RecheckBtn"] = "↻ Re-check Driver";
            _stringsEn["Kernel_CopyBtn"] = "Copy Diagnostics";
            _stringsEn["Kernel_ReadOnlyBtn"] = "Read-Only";
            _stringsEn["Kernel_ContinueBtn"] = "Continue";
            _stringsEn["Kernel_DontAskAgain"] = "Don't show this driver prompt on startup again (you can always open it from Tools & Drivers)";
            _stringsEn["Kernel_CopiedOk"] = "✓ Driver diagnostics copied to clipboard.";
            _stringsEn["Kernel_OpenedUrl"] = "Opened https://pawnio.eu — install PawnIO, then click 'Re-check Driver' to activate immediately.";
            _stringsEn["Kernel_StatusPawnActive"] = "STATUS: PawnIO Active (HVCI / Memory Integrity Compatible)";
            _stringsEn["Kernel_StatusLegacyActive"] = "STATUS: {0} Active (SHA256 Verified)";
            _stringsEn["Kernel_StatusNotAdmin"] = "STATUS: No Kernel Driver Loaded (Not Running as Administrator)";
            _stringsEn["Kernel_StatusBlockedHvci"] = "STATUS: Blocked by Windows 11 Memory Integrity (HVCI)";
            _stringsEn["Kernel_StatusNone"] = "STATUS: No Kernel Driver Loaded (Safe Read-Only Mode)";
            _stringsEn["Mqtt_Title"] = "MQTT & Home Assistant Telemetry";
            _stringsEn["Mqtt_Header"] = "📡  MQTT & Home Assistant Discovery (Read-Only Telemetry)";
            _stringsEn["Mqtt_Subtitle"] = "Publishes live temps, power, fan RPM/duty, active mode & safety flags over MQTT 3.1.1.\nWorks in both GUI and MiniFanControlService (passwords encrypted via Windows DPAPI).";
            _stringsEn["Mqtt_EnableCb"] = "Enable MQTT telemetry publisher (opt-in, strictly outbound read-only)";
            _stringsEn["Mqtt_Host"] = "Broker Host / IP:";
            _stringsEn["Mqtt_Port"] = "Port:";
            _stringsEn["Mqtt_TlsCb"] = "Use TLS encryption (mqtts — validates server certificate, typical port 8883)";
            _stringsEn["Mqtt_User"] = "Username (optional):";
            _stringsEn["Mqtt_Password"] = "Password:";
            _stringsEn["Mqtt_TlsWarn"] = "⚠ Warning: Credentials are sent unencrypted when TLS is off. Enable TLS (port 8883) on shared networks.";
            _stringsEn["Mqtt_TopicPrefix"] = "Topic Prefix:";
            _stringsEn["Mqtt_NodeId"] = "Node ID:";
            _stringsEn["Mqtt_Interval"] = "Publish Interval (s):";
            _stringsEn["Mqtt_IntervalHint"] = "(1–300 s; default 5 s)";
            _stringsEn["Mqtt_HaDiscovery"] = "Home Assistant MQTT Auto-Discovery (retained sensor + binary_sensor configs)";
            _stringsEn["Mqtt_HaPrefix"] = "HA Discovery Prefix:";
            _stringsEn["Mqtt_ActiveApp"] = "Include active game / application process name in telemetry JSON (privacy opt-in)";
            _stringsEn["Mqtt_StatusPrefix"] = "Status: {0}";
            _stringsEn["Mqtt_TestBtn"] = "🔌 Test Connection";
            _stringsEn["Mqtt_SaveBtn"] = "Save & Apply";
            _stringsEn["Tray_ShowWindow"] = "Show Window";
            _stringsEn["Tray_PowerWin"] = "Power Mode (Windows)";
            _stringsEn["Tray_PowerBios"] = "BIOS Power Mode (TDP)";
            _stringsEn["Tray_PowerSilentWin"] = "🌙 Silent (Best Power Efficiency)";
            _stringsEn["Tray_PowerSilentBios"] = "🌙 Silent (~35W TDP)";
            _stringsEn["Tray_PowerBalBios"] = "⚖ Balanced (~48W TDP)";
            _stringsEn["Tray_PowerPerfWin"] = "⚡ Performance (Best Performance)";
            _stringsEn["Tray_PowerPerfBios"] = "⚡ Performance (~60W+ TDP)";
            _stringsEn["Tray_CurveFormat"] = "Fan Curve: {0}";
            _stringsEn["Tray_CustomFormat"] = "Custom: {0}";
            _stringsEn["Tray_ToolsMenu"] = "Tools && Drivers";
            _stringsEn["Tray_CalibrateIdle"] = "Calibrate Fans (Run When Idle)...";
            _stringsEn["Tray_ResetAuto"] = "Reset to Auto";
            _stringsEn["Tray_ExitRestore"] = "Exit (Restore BIOS Auto)";
            _stringsEn["OsdStudio_Title"] = "OSD OVERLAY STUDIO";
            _stringsEn["OsdStudio_PresetMinimal"] = "Minimal FPS";
            _stringsEn["OsdStudio_PresetCompact"] = "Compact";
            _stringsEn["OsdStudio_PresetFull"] = "Full Audit";
            _stringsEn["OsdStudio_PresetOled"] = "OLED Safe";
            _stringsEn["OsdStudio_Active"] = "● OSD Active";
            _stringsEn["OsdStudio_Hidden"] = "○ OSD Hidden";
            _stringsEn["OsdStudio_Locked"] = "Locked (Click-Thru)";
            _stringsEn["OsdStudio_Unlocked"] = "Unlocked (Drag)";
            _stringsEn["OsdStudio_GraphMode"] = "Live Graph Display Mode:";
            _stringsEn["OsdStudio_GraphHeight"] = "Combined Live Graph Height:";
            _stringsEn["OsdStudio_Both"] = "Both (All)";
            _stringsEn["OsdStudio_Combined"] = "Combined";
            _stringsEn["OsdStudio_Sparklines"] = "Sparklines";
            _stringsEn["OsdStudio_TextOnly"] = "Text Only";
            _stringsEn["OsdStudio_GraphsOnly"] = "Graphs Only";
            _stringsEn["OsdStudio_Scale"] = "Overlay Scale Tier:";
            _stringsEn["OsdStudio_Layout"] = "Layout Direction:";
            _stringsEn["OsdStudio_LayoutH"] = "▬ Horizontal";
            _stringsEn["OsdStudio_LayoutV"] = "▮ Vertical Stack";
            _stringsEn["OsdStudio_LayoutStrip"] = "⬌ Edge Strip";
            _stringsEn["OsdStudio_Opacity"] = "Opacity:";
            _stringsEn["OsdStudio_QuickSnap"] = "Quick Snap:";
            _stringsEn["OsdStudio_SnapTL"] = "Top-Left";
            _stringsEn["OsdStudio_SnapTC"] = "Center-Top";
            _stringsEn["OsdStudio_SnapTR"] = "Top-Right";
            _stringsEn["OsdStudio_SnapBL"] = "Bottom-Left";
            _stringsEn["OsdStudio_SnapBC"] = "Center-Bottom";
            _stringsEn["OsdStudio_SnapBR"] = "Bottom-Right";
            _stringsEn["OsdStudio_Metrics"] = "Metrics:";
            _stringsEn["OsdStudio_CatAll"] = "All";
            _stringsEn["OsdStudio_CatCpuPower"] = "CPU & Power";
            _stringsEn["OsdStudio_CatGpuRam"] = "iGPU & RAM";
            _stringsEn["OsdStudio_CatStorageFans"] = "Storage & Fans";
            _stringsEn["OsdStudio_CatFpsGraphs"] = "FPS & Graphs";
            _stringsEn["OsdStudio_SelectAll"] = "Select All";
            _stringsEn["OsdStudio_DeselectAll"] = "Deselect All";
            _stringsEn["OsdStudio_Defaults"] = "Defaults";
            _stringsEn["OsdStudio_TipFooter"] = "Tip: Drag OSD with mouse. Right-click for options. Ctrl+Alt+F9 toggles.";

            // Chinese Simplified (简体中文)
            _stringsZh["Mode_Balanced"] = "平衡模式";
            _stringsZh["Mode_Performance"] = "高性能";
            _stringsZh["Mode_Silent"] = "静音模式";
            _stringsZh["Mode_AiWorkload"] = "AI工作负载";
            _stringsZh["Btn_Balanced"] = "⚖ 平衡";
            _stringsZh["Btn_Performance"] = "⚡ 性能";
            _stringsZh["Btn_Silent"] = "🌙 静音";
            _stringsZh["Btn_AiWorkload"] = "🤖 AI负载";
            _stringsZh["Section_Telemetry"] = "系统硬件遥测与实时传感器";
            _stringsZh["Section_Curves"] = "模式配置、风扇曲线与实时趋势图";
            _stringsZh["Section_Manual"] = "手动风扇调节";
            _stringsZh["Section_Options"] = "设置与选项";
            _stringsZh["Label_CpuTemp"] = "CPU 温度";
            _stringsZh["Label_GpuTemp"] = "iGPU 显卡温度";
            _stringsZh["Label_NvmeTemp"] = "固态硬盘温度";
            _stringsZh["Label_ApuPower"] = "APU 功耗";
            _stringsZh["Label_RamPower"] = "内存功耗";
            _stringsZh["Label_ApuFan"] = "处理器风扇";
            _stringsZh["Label_SysFan"] = "系统风扇";
            _stringsZh["Label_Custom"] = "自定义曲线:";
            _stringsZh["Btn_UseCurve"] = "启用曲线";
            _stringsZh["Btn_AutoTune"] = "✨ 智能调优";
            _stringsZh["Btn_New"] = "+ 新建";
            _stringsZh["Btn_Del"] = "删除";
            _stringsZh["Btn_Reset"] = "重置";
            _stringsZh["Tab_LiveTrend"] = "• 实时图表";
            _stringsZh["Tab_LivePerf"] = "• 游戏性能";
            _stringsZh["Tab_OsdStudio"] = "• OSD悬浮窗工作室";
            _stringsZh["Osd_VrmCurrent"] = "供电电流 (TDC/EDC)";
            _stringsZh["Osd_FabricClock"] = "总线频率 (FCLK)";
            _stringsZh["Osd_RyzenNpu"] = "Ryzen AI NPU 负载";
            _stringsZh["Osd_GameTitle"] = "当前游戏标题";

            // German (Deutsch)
            _stringsDe["Mode_Balanced"] = "Ausbalanciert";
            _stringsDe["Mode_Performance"] = "Leistung";
            _stringsDe["Mode_Silent"] = "Leise";
            _stringsDe["Mode_AiWorkload"] = "KI-Workload";
            _stringsDe["Btn_Balanced"] = "⚖ Ausbalanciert";
            _stringsDe["Btn_Performance"] = "⚡ Leistung";
            _stringsDe["Btn_Silent"] = "🌙 Leise";
            _stringsDe["Btn_AiWorkload"] = "🤖 KI-Workload";
            _stringsDe["Section_Telemetry"] = "Systemtelemetrie & Hardware-Sensoren";
            _stringsDe["Section_Curves"] = "Modi, Lüfterkurven & Live-Diagramm";
            _stringsDe["Section_Manual"] = "Manuelle Lüftersteuerung";
            _stringsDe["Section_Options"] = "Optionen";
            _stringsDe["Label_CpuTemp"] = "CPU TEMP";
            _stringsDe["Label_GpuTemp"] = "iGPU TEMP";
            _stringsDe["Label_NvmeTemp"] = "NVMe TEMP";
            _stringsDe["Label_ApuPower"] = "LEISTUNG •";
            _stringsDe["Label_RamPower"] = "RAM LEISTUNG";
            _stringsDe["Label_ApuFan"] = "APU LÜFTER";
            _stringsDe["Label_SysFan"] = "SYS LÜFTER";
            _stringsDe["Label_Custom"] = "Benutzerdefiniert:";
            _stringsDe["Btn_UseCurve"] = "Aktivieren";
            _stringsDe["Btn_AutoTune"] = "✨ Auto-Tune";
            _stringsDe["Btn_New"] = "+ Neu";
            _stringsDe["Btn_Del"] = "Löschen";
            _stringsDe["Btn_Reset"] = "Reset";
            _stringsDe["Tab_LiveTrend"] = "• Live-Trend";
            _stringsDe["Tab_LivePerf"] = "• Live-Leistung";
            _stringsDe["Tab_OsdStudio"] = "• OSD Studio";
            _stringsDe["Osd_VrmCurrent"] = "VRM Stromstärke (TDC/EDC)";
            _stringsDe["Osd_FabricClock"] = "Infinity Fabric (FCLK)";
            _stringsDe["Osd_RyzenNpu"] = "Ryzen AI NPU Auslastung";
            _stringsDe["Osd_GameTitle"] = "Aktiver Spieletitel";

            // Spanish (Español)
            _stringsEs["Mode_Balanced"] = "Equilibrado";
            _stringsEs["Mode_Performance"] = "Rendimiento";
            _stringsEs["Mode_Silent"] = "Silencioso";
            _stringsEs["Mode_AiWorkload"] = "Carga de IA";
            _stringsEs["Btn_Balanced"] = "⚖ Equilibrado";
            _stringsEs["Btn_Performance"] = "⚡ Rendimiento";
            _stringsEs["Btn_Silent"] = "🌙 Silencioso";
            _stringsEs["Btn_AiWorkload"] = "🤖 Carga IA";
            _stringsEs["Section_Telemetry"] = "Telemetría del sistema y sensores en vivo";
            _stringsEs["Section_Curves"] = "Modos, curvas de ventilador y gráfico en vivo";
            _stringsEs["Section_Manual"] = "Control manual de ventiladores";
            _stringsEs["Section_Options"] = "Opciones";
            _stringsEs["Label_CpuTemp"] = "TEMP CPU";
            _stringsEs["Label_GpuTemp"] = "TEMP iGPU";
            _stringsEs["Label_NvmeTemp"] = "TEMP NVMe";
            _stringsEs["Label_ApuPower"] = "POTENCIA •";
            _stringsEs["Label_RamPower"] = "POTENCIA RAM";
            _stringsEs["Label_ApuFan"] = "VENTILADOR APU";
            _stringsEs["Label_SysFan"] = "VENTILADOR SYS";
            _stringsEs["Label_Custom"] = "Personalizado:";
            _stringsEs["Btn_UseCurve"] = "Usar curva";
            _stringsEs["Btn_AutoTune"] = "✨ Auto-Ajuste";
            _stringsEs["Btn_New"] = "+ Nueva";
            _stringsEs["Btn_Del"] = "Borrar";
            _stringsEs["Btn_Reset"] = "Restablecer";
            _stringsEs["Tab_LiveTrend"] = "• Tendencia en vivo";
            _stringsEs["Tab_LivePerf"] = "• Rendimiento en vivo";
            _stringsEs["Tab_OsdStudio"] = "• Estudio OSD";
            _stringsEs["Osd_VrmCurrent"] = "Corriente VRM (TDC/EDC)";
            _stringsEs["Osd_FabricClock"] = "Infinity Fabric (FCLK)";
            _stringsEs["Osd_RyzenNpu"] = "Carga Ryzen AI NPU";
            _stringsEs["Osd_GameTitle"] = "Título del juego activo";

            // French (Français)
            _stringsFr["Mode_Balanced"] = "Équilibré";
            _stringsFr["Mode_Performance"] = "Performance";
            _stringsFr["Mode_Silent"] = "Silencieux";
            _stringsFr["Mode_AiWorkload"] = "Charge IA";
            _stringsFr["Btn_Balanced"] = "⚖ Équilibré";
            _stringsFr["Btn_Performance"] = "⚡ Performance";
            _stringsFr["Btn_Silent"] = "🌙 Silencieux";
            _stringsFr["Btn_AiWorkload"] = "🤖 Charge IA";
            _stringsFr["Section_Telemetry"] = "Télémétrie système et capteurs matériels";
            _stringsFr["Section_Curves"] = "Modes, courbes de ventilation et graphique en direct";
            _stringsFr["Section_Manual"] = "Contrôle manuel des ventilateurs";
            _stringsFr["Section_Options"] = "Options";
            _stringsFr["Label_CpuTemp"] = "TEMP CPU";
            _stringsFr["Label_GpuTemp"] = "TEMP iGPU";
            _stringsFr["Label_NvmeTemp"] = "TEMP NVMe";
            _stringsFr["Label_ApuPower"] = "PUISSANCE •";
            _stringsFr["Label_RamPower"] = "PUISSANCE RAM";
            _stringsFr["Label_ApuFan"] = "VENTILATEUR APU";
            _stringsFr["Label_SysFan"] = "VENTILATEUR SYS";
            _stringsFr["Label_Custom"] = "Personnalisé :";
            _stringsFr["Btn_UseCurve"] = "Appliquer";
            _stringsFr["Btn_AutoTune"] = "✨ Auto-Tune";
            _stringsFr["Btn_New"] = "+ Nouveau";
            _stringsFr["Btn_Del"] = "Suppr";
            _stringsFr["Btn_Reset"] = "Réinit";
            _stringsFr["Tab_LiveTrend"] = "• Tendance en direct";
            _stringsFr["Tab_LivePerf"] = "• Performances en direct";
            _stringsFr["Tab_OsdStudio"] = "• Studio OSD";
            _stringsFr["Osd_VrmCurrent"] = "Courant VRM (TDC/EDC)";
            _stringsFr["Osd_FabricClock"] = "Infinity Fabric (FCLK)";
            _stringsFr["Osd_RyzenNpu"] = "Charge Ryzen AI NPU";
            _stringsFr["Osd_GameTitle"] = "Titre du jeu actif";

            // Japanese (日本語)
            _stringsJa["Mode_Balanced"] = "バランス";
            _stringsJa["Mode_Performance"] = "パフォーマンス";
            _stringsJa["Mode_Silent"] = "静音";
            _stringsJa["Mode_AiWorkload"] = "AIワークロード";
            _stringsJa["Btn_Balanced"] = "⚖ バランス";
            _stringsJa["Btn_Performance"] = "⚡ 性能";
            _stringsJa["Btn_Silent"] = "🌙 静音";
            _stringsJa["Btn_AiWorkload"] = "🤖 AI負荷";
            _stringsJa["Section_Telemetry"] = "システムテレメトリとライブセンサー";
            _stringsJa["Section_Curves"] = "モード、ファンカーブ、リアルタイムグラフ";
            _stringsJa["Section_Manual"] = "手動ファン制御";
            _stringsJa["Section_Options"] = "設定・オプション";
            _stringsJa["Label_CpuTemp"] = "CPU 温度";
            _stringsJa["Label_GpuTemp"] = "iGPU 温度";
            _stringsJa["Label_NvmeTemp"] = "NVMe 温度";
            _stringsJa["Label_ApuPower"] = "APU 電力 •";
            _stringsJa["Label_RamPower"] = "RAM 電力";
            _stringsJa["Label_ApuFan"] = "APU ファン";
            _stringsJa["Label_SysFan"] = "システムファン";
            _stringsJa["Label_Custom"] = "カスタム:";
            _stringsJa["Btn_UseCurve"] = "適用";
            _stringsJa["Btn_AutoTune"] = "✨ 自動最適化";
            _stringsJa["Btn_New"] = "+ 新規";
            _stringsJa["Btn_Del"] = "削除";
            _stringsJa["Btn_Reset"] = "リセット";
            _stringsJa["Tab_LiveTrend"] = "• ライブ推移";
            _stringsJa["Tab_LivePerf"] = "• ライブパフォーマンス";
            _stringsJa["Tab_OsdStudio"] = "• OSD スタジオ";
            _stringsJa["Osd_VrmCurrent"] = "VRM 電流 (TDC/EDC)";
            _stringsJa["Osd_FabricClock"] = "バス周波数 (FCLK)";
            _stringsJa["Osd_RyzenNpu"] = "Ryzen AI NPU 負荷";
            _stringsJa["Osd_GameTitle"] = "アクティブなゲーム名";

            // Korean (한국어) — Built-in full core + onboarding/wizard/menu strings
            _stringsKo["Mode_Balanced"] = "균형";
            _stringsKo["Mode_Performance"] = "고성능";
            _stringsKo["Mode_Silent"] = "저소음";
            _stringsKo["Mode_AiWorkload"] = "AI 워크로드";
            _stringsKo["Btn_Balanced"] = "⚖ 균형";
            _stringsKo["Btn_Performance"] = "⚡ 고성능";
            _stringsKo["Btn_Silent"] = "🌙 저소음";
            _stringsKo["Btn_AiWorkload"] = "🤖 AI 워크로드";
            _stringsKo["Section_Telemetry"] = "시스템 텔레메트리 및 실시간 하드웨어 센서";
            _stringsKo["Section_Curves"] = "모드, 팬 곡선 및 실시간 그래프";
            _stringsKo["Section_Manual"] = "수동 팬 제어";
            _stringsKo["Section_Options"] = "옵션";
            _stringsKo["Label_CpuTemp"] = "CPU 온도";
            _stringsKo["Label_GpuTemp"] = "iGPU 온도";
            _stringsKo["Label_NvmeTemp"] = "NVMe 온도";
            _stringsKo["Label_ApuPower"] = "전력 •";
            _stringsKo["Label_RamPower"] = "RAM 전력";
            _stringsKo["Label_ApuFan"] = "APU 팬";
            _stringsKo["Label_SysFan"] = "시스템 팬";
            _stringsKo["Label_Custom"] = "사용자 지정:";
            _stringsKo["Btn_UseCurve"] = "곡선 적용";
            _stringsKo["Btn_AutoTune"] = "✨ 자동 튜닝";
            _stringsKo["Btn_New"] = "+ 새로 만들기";
            _stringsKo["Btn_Del"] = "삭제";
            _stringsKo["Btn_Reset"] = "초기화";
            _stringsKo["Tab_LiveTrend"] = "• 실시간 추세";
            _stringsKo["Tab_LivePerf"] = "• 실시간 성능";
            _stringsKo["Tab_OsdStudio"] = "• OSD 스튜디오";
            _stringsKo["Osd_VrmCurrent"] = "VRM 전류 (TDC/EDC)";
            _stringsKo["Osd_FabricClock"] = "Infinity Fabric (FCLK)";
            _stringsKo["Osd_RyzenNpu"] = "Ryzen AI NPU 부하";
            _stringsKo["Osd_GameTitle"] = "실행 중인 게임 제목";
            _stringsKo["SetupAssistant.Title"] = "MiniFanControl — 초기 설정 도우미 및 자동 튜닝 가이드";
            _stringsKo["SetupAssistant.Welcome"] = "🚀 MiniFanControl에 오신 것을 환영합니다";
            _stringsKo["SetupAssistant.Subtitle"] = "PC가 유휴 상태일 때 아래 두 단계를 진행하여 최적의 저소음 쿨링을 설정하세요.";
            _stringsKo["SetupAssistant.SafetyHeader"] = "⚠ 주의: 팬이 잠시 0 RPM으로 멈춥니다 — PC 유휴 상태에서만 진행하세요";
            _stringsKo["SetupAssistant.Step1Header"] = "1단계: 최소 회전(스톨 방지) 바닥값 측정";
            _stringsKo["SetupAssistant.Step1Btn"] = "1. 3단계 팬 캘리브레이션 마법사 실행...";
            _stringsKo["SetupAssistant.Step2Header"] = "2단계: 자동 튜닝 팬 곡선 생성";
            _stringsKo["SetupAssistant.Step2Btn"] = "2. ✨ 자동 튜닝 팬 곡선 생성";
            _stringsKo["SetupAssistant.Step3Header"] = "3단계: 게임 및 일상 작업 중 모니터링";
            _stringsKo["SetupAssistant.ShowOnStartup"] = "캘리브레이션 미완료 시 시작할 때 이 설정 도우미 표시";
            _stringsKo["SetupAssistant.DoneBtn"] = "완료 및 앱 사용 시작";
            _stringsKo["ReadOnly_Banner_Sio"] = "읽기 전용 • 표준 {0} 감지됨 (Tools & Drivers → 팬 제어 확인 및 활성화) • {1}";
            _stringsKo["ReadOnly_Banner_External"] = "읽기 전용 • '{0}' 프로필 준비됨 (Tools & Drivers → 실험적 제어 잠금 해제) • {1}";
            _stringsKo["ReadOnly_Banner_Safe"] = "안전한 읽기 전용 모니터링 (팬 쓰기 비활성화) • 드라이버: {0}";
            _stringsKo["ReadOnly_QuickPair_Title"] = "MiniFanControl — 표준 Super I/O 팬 제어 활성화 가능";
            _stringsKo["ReadOnly_QuickPair_Body"] = "표준 Super I/O 칩 감지 — 안전한 페어링으로 팬 제어를 활성화할 수 있습니다!\n\n현재 시스템({0})은 안전한 읽기 전용 모드로 시작되었으며, 표준 {1} Super I/O (0x{2:X4})가 감지되었습니다.\n\n채널별 안전 페어링 테스트를 실행하여 BIOS 설정을 백업·검증·복원한 뒤 멀티 팬 제어를 즉시 활성화할 수 있습니다.{3}\n\n• [예] 지금 안전 페어링 테스트를 실행하고 팬 제어 활성화\n• [아니요] 대신 GitHub에 하드웨어 프로필 리포트 제출\n• [취소] 읽기 전용 모드 유지 (언제든 Tools & Drivers 메뉴에서 활성화 가능)";
            _stringsKo["Wizard_Title"] = "MiniFanControl — Super I/O 팬 헤더 확인 및 수랭 펌프 보호";
            _stringsKo["Wizard_Header"] = "🛡 팬 헤더, 역할 및 AIO 수랭 펌프 보호 확인";
            _stringsKo["Wizard_InfoBanner"] = "수랭 쿨러 펌프가 연결된 헤더에는 반드시 'AIO 펌프 보호'를 체크하세요. 보호된 펌프 헤더는 페어링 시 테스트하지 않으며 하드웨어 수준에서 읽기 전용으로 고정됩니다. 제어 가능한 팬은 냉각 기준 온도 센서를 확인하세요.";
            _stringsKo["Wizard_ProtectPump"] = "AIO 펌프 보호 (읽기 전용)";
            _stringsKo["Wizard_RefreshBtn"] = "↻ RPM 새로고침";
            _stringsKo["Wizard_ConfirmBtn"] = "🛡 선택한 헤더 검증 및 페어링";
            _stringsKo["Wizard_SaveBtn"] = "✓ 저장 및 헤더 재검증";
            _stringsKo["Wizard_CancelBtn"] = "취소";
            _stringsKo["Menu_SetupAssistant"] = "✨ 초기 설정 도우미 및 자동 튜닝 가이드...";
            _stringsKo["Menu_VerifySuperIo"] = "🔓 표준 Super I/O 팬 제어 확인 및 활성화 ({0} — 안전 페어링)...";
            _stringsKo["Menu_ConfigureHeaders"] = "🛡 Super I/O 팬 헤더 및 AIO 펌프 보호 설정...";
            _stringsKo["Menu_UnlockExternal"] = "🔓 '{0}' 프로필 실험적 팬 제어 잠금 해제 (SHA-256 + DMI 바인딩)...";
            _stringsKo["Menu_RevokeUnlock"] = "🔒 로컬 팬 제어 잠금 해제 취소 (읽기 전용으로 복귀)";
            _stringsKo["Menu_SubmitHardware"] = "🚀 GitHub에 하드웨어 프로필 제출 (원클릭)...";
            _stringsKo["Btn_Basic"] = "◉ 기본";
            _stringsKo["Btn_Advanced"] = "✦ 고급";
            _stringsKo["Btn_ToolsDrivers"] = "도구 및 드라이버 ▾";
            _stringsKo["Btn_CalibrateBasic"] = "🎯 팬 캘리브레이션 (3단계)";
            _stringsKo["Btn_ResetAuto"] = "자동 복원";
            _stringsKo["Btn_BiosAuto"] = "✓ BIOS 자동";
            _stringsKo["Btn_Close"] = "닫기";
            _stringsKo["Btn_Auto"] = "자동";
            _stringsKo["Btn_Config"] = "⚙ 설정...";
            _stringsKo["Tab_Sensors"] = "● 센서";
            _stringsKo["Label_Target"] = "기준:";
            _stringsKo["Label_Sampling"] = "샘플링:";
            _stringsKo["Label_ManualFan1"] = "APU / CPU 팬:";
            _stringsKo["Label_ManualFan2"] = "시스템 / RAM 팬:";
            _stringsKo["Section_CurvesBasic"] = "팬 모드 및 곡선 (기본 모드)";
            _stringsKo["Opt_ShowCpuTray"] = "작업 표시줄에 CPU 온도 표시";
            _stringsKo["Opt_ShowGpuTray"] = "작업 표시줄에 iGPU 온도 표시";
            _stringsKo["Opt_ShowOsd"] = "인게임 OSD 오버레이 표시";
            _stringsKo["Opt_LockOsd"] = "OSD 잠금 (클릭 통과)";
            _stringsKo["Opt_Autostart"] = "Windows 로그인 시 자동 시작";
            _stringsKo["Opt_AlwaysOnTop"] = "항상 위에 표시";
            _stringsKo["Opt_UseFahrenheit"] = "화씨 온도 사용 (°F)";
            _stringsKo["Opt_CloseToTray"] = "닫기 버튼으로 트레이에 최소화";
            _stringsKo["Status_ModeLabel"] = "모드:";
            _stringsKo["Status_ApuFanLabel"] = "APU 팬:";
            _stringsKo["Status_SysFanLabel"] = "시스템 팬:";
            _stringsKo["Menu_WhatsNew"] = "★ v{0} 새로운 기능 (센서, 팝아웃 및 온도 기준)...";
            _stringsKo["Menu_DockSensors"] = "↙ 실시간 센서 표를 메인 창에 다시 도킹";
            _stringsKo["Menu_PopOutSensors"] = "⧉ 실시간 센서 표 팝아웃 (HWiNFO64 스타일)...";
            _stringsKo["Menu_DockTrend"] = "↙ 실시간 추세 그래프를 메인 창에 다시 도킹";
            _stringsKo["Menu_PopOutTrend"] = "⧉ 실시간 추세 그래프 팝아웃...";
            _stringsKo["Menu_DockPerf"] = "↙ 실시간 성능 그래프를 메인 창에 다시 도킹";
            _stringsKo["Menu_PopOutPerf"] = "⧉ 실시간 성능 그래프 팝아웃...";
            _stringsKo["Menu_CalibrateUncalibrated"] = "팬 캘리브레이션 (미완료 — 기본 최소 30%)...";
            _stringsKo["Menu_CalibrateDone"] = "팬 캘리브레이션 (✓ 최근: {0} • 최소 {1}%)...";
            _stringsKo["Menu_FanLayout2"] = "팬 구성: 2팬 (APU + 시스템) — 클릭하여 1팬 모드로 전환";
            _stringsKo["Menu_FanLayout1"] = "팬 구성: 1팬 (APU 전용) — 클릭하여 2팬 모드로 전환";
            _stringsKo["Menu_DemoFanLayout"] = "🧪 데모 팬 구성 ({0})";
            _stringsKo["Menu_DemoLayout2"] = "2팬 미니 PC (표준 APU + 시스템)";
            _stringsKo["Menu_DemoLayout3"] = "3팬 NAS (AOOSTAR WTR MAX — APU + SSD + HDD 베이)";
            _stringsKo["Menu_DemoLayout4"] = "4팬 NAS (Minisforum N5 — PWM 전용 PCIe 팬 포함)";
            _stringsKo["Menu_DemoLayout6"] = "6팬 NAS 워크스테이션 (APU + 시스템 + HDD 2개 + PCIe + 후면)";
            _stringsKo["Menu_OsdHide"] = "인게임 OSD 오버레이 숨기기";
            _stringsKo["Menu_OsdShow"] = "인게임 OSD 오버레이 표시";
            _stringsKo["Menu_OsdLayoutVert"] = "OSD 배치: 세로 스택 — 클릭하여 가로 막대로 전환";
            _stringsKo["Menu_OsdLayoutHoriz"] = "OSD 배치: 가로 막대 — 클릭하여 세로 스택으로 전환";
            _stringsKo["Menu_OsdUnlock"] = "OSD 오버레이 잠금 해제 (마우스 드래그 이동 허용)";
            _stringsKo["Menu_OsdLock"] = "OSD 오버레이 잠금 (클릭 통과 모드)";
            _stringsKo["Menu_OsdConfig"] = "OSD 오버레이 스튜디오 설정...";
            _stringsKo["Menu_ResetPeaksWithStats"] = "세션 최고치 초기화 (최대 CPU {0}°C • iGPU {1}°C • NVMe {2}°C • {3}W)";
            _stringsKo["Menu_ResetPeaks"] = "세션 최고치 (최대 °C / W) 통계 초기화";
            _stringsKo["Menu_ExportCsv"] = "📊 세션 텔레메트리 내보내기 (CSV / JSONL — {0}개 샘플)...";
            _stringsKo["Menu_SessionSummaryRuns"] = "📋 게이밍 및 발열 세션 요약 ({0}회 기록)...";
            _stringsKo["Menu_SessionSummary"] = "📋 게이밍 및 발열 세션 요약 리포트...";
            _stringsKo["Menu_StopDiskLog"] = "⏹ 실시간 디스크 로그 중지 ({0} • {1}행)";
            _stringsKo["Menu_StartDiskLog"] = "⏺ 연속 디스크 세션 로그 시작";
            _stringsKo["Menu_DiskLogCsv"] = "CSV 로그 (.csv — Excel / CapFrameX 호환)";
            _stringsKo["Menu_DiskLogJsonl"] = "JSONL 로그 (.jsonl — Grafana / 스크립트용)";
            _stringsKo["Menu_DiskLogOpenFolder"] = "📂 세션 로그 폴더 열기...";
            _stringsKo["Menu_DiskLogClear"] = "🗑 저장된 세션 로그 삭제...";
            _stringsKo["Menu_MqttEnabled"] = "📡 MQTT 및 Home Assistant ({0})...";
            _stringsKo["Menu_MqttDisabled"] = "📡 MQTT 및 Home Assistant 텔레메트리 (비활성화)...";
            _stringsKo["Menu_AutoTuneCurve"] = "✨ 최적 팬 곡선 자동 튜닝 (텔레메트리 및 캘리브레이션 기반)...";
            _stringsKo["Menu_SwitchToAdvanced"] = "✦ 고급 대시보드로 전환 (전체 8개 센서 및 OSD 스튜디오)";
            _stringsKo["Menu_SwitchToBasic"] = "◉ 기본 대시보드로 전환 (핵심 3타일 보기)";
            _stringsKo["Menu_ExportCurveJson"] = "💾 현재 팬 곡선을 JSON 파일로 내보내기...";
            _stringsKo["Menu_ImportCurveJson"] = "📂 JSON 파일에서 팬 곡선 가져오기...";
            _stringsKo["Menu_CopyCurve"] = "📋 현재 팬 곡선을 클립보드에 복사 (곡선 공유)...";
            _stringsKo["Menu_ImportCurveClip"] = "📥 클립보드에서 팬 곡선 가져오기...";
            _stringsKo["Menu_ExitSafety"] = "종료 안전: 앱 종료 시 BIOS 자동 복원 ({0})";
            _stringsKo["Menu_StateEnabled"] = "✓ 사용 중";
            _stringsKo["Menu_StateDisabled"] = "비활성화";
            _stringsKo["Menu_StateActive"] = "✓ 활성";
            _stringsKo["Menu_StateDisabledKeepPwm"] = "비활성화 (사용자 PWM 유지)";
            _stringsKo["Menu_CloseToTray"] = "창 닫기 동작: 시스템 트레이로 최소화 ({0})";
            _stringsKo["Menu_StateEnabledKeepCurves"] = "✓ 사용 중 (곡선 유지)";
            _stringsKo["Menu_StateDisabledCloseExits"] = "비활성화 (닫기 시 앱 종료)";
            _stringsKo["Menu_SleepBehavior"] = "절전 동작: 저소음 대기 자연 감속 ({0})";
            _stringsKo["Menu_StateSilentSleep"] = "✓ 무소음 0-RPM (급가속 없음)";
            _stringsKo["Menu_StateBiosAutoSleep"] = "BIOS 자동 (2~4초 급가속)";
            _stringsKo["Menu_GlobalHotkeys"] = "전역 단축키 Ctrl+Alt+F9..F12 ({0})";
            _stringsKo["Menu_DemoMode"] = "오프라인 데모 / 시뮬레이션 모드 ({0})";
            _stringsKo["Menu_HardwareProfile"] = "하드웨어 프로필 및 EC 대상";
            _stringsKo["Menu_ProfileAutoDetect"] = "자동 감지: {0} (활성)";
            _stringsKo["Menu_ExportProbe"] = "하드웨어 및 EC 프로브 리포트 내보내기 (HX 370 / 신규 PC용)...";
            _stringsKo["Menu_EcScanner"] = "🔬 EC 메인보드 텔레메트리 및 차분 스캐너 (Tier 2 탐색)...";
            _stringsKo["Menu_DetectedHardware"] = "감지된 하드웨어 및 지원 모델 정보...";
            _stringsKo["Menu_GmktecDrivers"] = "GMKtec 공식 드라이버 및 매뉴얼 (K12 / 미니 PC)...";
            _stringsKo["Menu_AmdDrivers"] = "AMD Software: Adrenalin 및 칩셋 드라이버...";
            _stringsKo["Menu_KernelSecurity"] = "🛡️ 커널 드라이버 및 HVCI 보안 상태...";
            _stringsKo["Menu_ServiceActive"] = "⚙ 백그라운드 서비스 모드 (활성 — 종료 시 자동 인계)...";
            _stringsKo["Menu_ServiceInstalled"] = "⚙ 백그라운드 서비스 모드 (설치됨)...";
            _stringsKo["Menu_ServiceEnable"] = "⚙ 백그라운드 서비스 모드 활성화 (무UI / 부팅 자동 시작)...";
            _stringsKo["Menu_AntiCheatPause"] = "🎮 안티치트 감지 시 자동 일시 중지 (EAC / BattlEye)";
            _stringsKo["Menu_AutoSwitchWorkloads"] = "🤖 게임 및 AI 워크로드 프로필 자동 전환";
            _stringsKo["Menu_SlewRate"] = "🔇 부드러운 저소음 속도 변화율 제한 (비상 과열 예외)";
            _stringsKo["Menu_AcousticLimitsActive"] = "🎛 소음 제한 (최대 % 및 공진 회피 구간 — 사용 중)...";
            _stringsKo["Menu_AcousticLimits"] = "🎛 소음 제한 (최대 % 및 공진 회피 구간)...";
            _stringsKo["Menu_CoupleDdrSysFan"] = "🧬 DDR4/DDR5 SPD 온도를 시스템 팬 곡선에 연동";
            _stringsKo["Menu_ExcludeUsb"] = "🔌 외장 USB 드라이브를 스토리지 SMART 조회에서 제외";
            _stringsKo["Menu_SafetyTrayAlerts"] = "🔔 최소화 시 시스템 트레이 안전 알림 표시";
            _stringsKo["Menu_LanguageAuto"] = "자동 (시스템 기본값)";
            _stringsKo["Menu_CheckUpdates"] = "↻ 업데이트 확인 (GitHub Releases)...";
            _stringsKo["Menu_About"] = "MiniFanControl v{0} 정보...";
            _stringsKo["Menu_SupportKofi"] = "☕ MiniFanControl 후원하기 (Ko-fi)...";
            _stringsKo["MenuTip_SetupAssistant"] = "팬 최소 회전 바닥값을 측정하고 자동 튜닝 곡선을 생성하는 2단계 설정 마법사를 엽니다.\r\n⚠ 캘리브레이션 중 팬이 잠시 0 RPM으로 멈춥니다 — PC가 유휴 상태일 때 실행하세요.";
            _stringsKo["MenuTip_WhatsNew"] = "HWiNFO64 스타일 센서 탭, 분리 가능한 팝아웃 창, 팬별 온도 기준 선택기, 스탠바이 OLED 테마의 핵심 기능을 안내합니다.";
            _stringsKo["MenuTip_PopOutSensors"] = "현재 / 최소 / 최대 / 평균 하드웨어 센서 표를 크기 조절 가능한 별도 창으로 분리합니다 (보조 모니터에 적합).";
            _stringsKo["MenuTip_PopOutTrend"] = "다중 센서 기록 실시간 추세 차트를 크기 조절 가능한 별도 플로팅 창으로 분리합니다.";
            _stringsKo["MenuTip_PopOutPerf"] = "실시간 FPS 및 프레임타임 성능 차트를 크기 조절 가능한 별도 플로팅 창으로 분리합니다.";
            _stringsKo["MenuTip_Calibrate"] = "각 팬의 실제 최소 시동 PWM 바닥값(+2% 안전 마진)과 최대 RPM을 측정합니다.\r\n⚠ 각 단계마다 팬이 잠시 0 RPM으로 멈춥니다 — 게임이나 무거운 작업이 없는 유휴 상태에서 실행하세요.";
            _stringsKo["MenuTip_FanLayout"] = "듀얼 팬 구성(APU 쿨러 + RAM/NVMe 시스템 팬)과 싱글 팬 미니 PC 구성 간에 전환합니다.";
            _stringsKo["MenuTip_OsdToggle"] = "인젝션 없는 플로팅 인게임 OSD 오버레이를 표시하거나 숨깁니다 (단축키: Ctrl+Alt+F9).";
            _stringsKo["MenuTip_OsdLayout"] = "인게임 OSD를 컴팩트한 세로 스택과 상단/하단 가로 막대 사이에서 전환합니다.";
            _stringsKo["MenuTip_OsdLock"] = "잠금 상태에서는 마우스 클릭이 OSD를 통과해 게임으로 전달됩니다. 위치를 옮기려면 잠금을 해제하세요.";
            _stringsKo["MenuTip_OsdConfig"] = "OSD 스튜디오 탭으로 이동하여 표시 센서, 그래프 모드, 크기 배율(100%~185%), 투명도, 빠른 스냅을 설정합니다.";
            _stringsKo["MenuTip_ResetPeaks"] = "현재 세션에 기록된 최소 / 평균 / 최고 온도, 전력, FPS 하위 백분위, RPM 통계를 초기화합니다.";
            _stringsKo["MenuTip_ExportCsv"] = "이번 세션에서 기록된 모든 실시간 텔레메트리 샘플을 Excel 또는 벤치마크 분석용 CSV/JSONL 파일로 저장합니다.";
            _stringsKo["MenuTip_SessionSummary"] = "세션 최고치/평균치, 열 안전 이벤트, 게임별 실행 기록 요약 리포트를 보거나 내보냅니다 (.txt / .json).";
            _stringsKo["MenuTip_DiskLog"] = "실시간 텔레메트리 샘플을 10MB/일일 자동 분할 및 10개 파일 보관 정책으로 디스크(CSV/JSONL)에 연속 기록합니다.";
            _stringsKo["MenuTip_Mqtt"] = "선택적 읽기 전용 MQTT 3.1.1 텔레메트리 발행 및 Home Assistant 자동 검색을 설정합니다 (GUI와 서비스 공유).";
            _stringsKo["MenuTip_AutoTune"] = "측정된 최소 회전 바닥값과 현재 BIOS TDP 한계에 맞춰 조용한 5포인트 팬 곡선을 자동 생성합니다.\r\n⚠ 정확한 유휴 온도 기준을 위해 PC가 유휴 상태일 때 실행하세요.";
            _stringsKo["MenuTip_DashboardMode"] = "기본 모드(CPU + 팬 타일, 간편 곡선)와 고급 모드(전체 8개 센서, 실시간 추세/성능, OSD 스튜디오, 수동 슬라이더) 사이를 전환합니다.";
            _stringsKo["MenuTip_ExportCurveJson"] = "현재 활성 APU + 시스템 곡선을 하드웨어 및 캘리브레이션 메타데이터가 포함된 공유용 .json 파일로 저장합니다.";
            _stringsKo["MenuTip_ImportCurveJson"] = "공유된 MiniFanControl 곡선(.json) 파일을 불러오며, 0이 아닌 지점은 내 PC의 스톨 방지 최소 바닥값으로 자동 보정됩니다.";
            _stringsKo["MenuTip_CopyCurve"] = "현재 APU 및 시스템 팬 곡선 포인트를 백업하거나 공유할 수 있도록 클립보드에 복사합니다.";
            _stringsKo["MenuTip_ImportCurveClip"] = "클립보드에서 공유된 MiniFanControl 팬 곡선을 불러옵니다.";
            _stringsKo["MenuTip_ExitSafety"] = "MiniFanControl이 완전히 종료될 때(최소화 제외)의 팬 동작을 제어합니다.\r\n• 사용 중(권장): 종료/비정상 종료 시 안전한 BIOS 자동 제어로 복원합니다.\r\n• 비활성화: 종료 후에도 마지막 수동/곡선 PWM을 유지합니다.";
            _stringsKo["MenuTip_CloseToTray"] = "창의 'X' 버튼 클릭 시 동작을 제어합니다(옵션 체크박스와 동일).\r\n• 사용 중: 트레이 온도, OSD, 팬 곡선을 유지한 채 시스템 트레이로 숨깁니다.\r\n• 비활성화: 앱을 완전히 종료합니다.";
            _stringsKo["MenuTip_SleepBehavior"] = "Windows 절전/모던 스탠바이 진입 시 팬 동작을 제어합니다.\r\n• 무소음 0-RPM: 시끄러운 2~4초 BIOS 급가속 없이 부드럽게 감속합니다.\r\n• BIOS 자동: 절전 중 메인보드 펌웨어로 제어권을 넘깁니다.";
            _stringsKo["MenuTip_GlobalHotkeys"] = "게임 중에도 동작하는 전역 단축키를 활성화합니다: Ctrl+Alt+F9 (OSD), F10 (균형), F11 (고성능), F12 (저소음 / 자동 복원).";
            _stringsKo["MenuTip_DemoMode"] = "실제 하드웨어를 건드리지 않고 가상 센서와 시뮬레이션 팬으로 동작합니다 — 곡선, OSD, 테마 테스트에 유용합니다.";
            _stringsKo["MenuTip_HardwareProfile"] = "감지된 미니 PC 하드웨어 프로필 및 EC/Super I/O 레지스터 맵을 확인하거나 수동 지정합니다 (자동 감지 권장).";
            _stringsKo["MenuTip_VerifySuperIo"] = "표준 Super I/O 칩에서 비파괴 채널별 페어링 테스트(BIOS 백업 → PWM 응답 확인 → BIOS 복원)를 실행하여 독립 멀티 팬 제어를 활성화합니다.";
            _stringsKo["MenuTip_UnlockExternal"] = "이 메인보드에서만 해당 커뮤니티/스캔 프로필의 팬 쓰기 제어를 명시적으로 허용합니다 (JSON이 변경되면 자동 취소).";
            _stringsKo["MenuTip_ConfigureHeaders"] = "감지된 팬 헤더를 확인하고 AIO 수랭 펌프 읽기 전용 보호 및 각 팬의 기준 온도 센서를 설정합니다.";
            _stringsKo["MenuTip_RevokeUnlock"] = "BIOS 자동 제어로 복원하고 이 메인보드의 로컬 Tier 2 / Tier 3 팬 쓰기 권한을 취소합니다.";
            _stringsKo["MenuTip_ExportProbe"] = "문제 해결이나 신규 미니 PC 검증을 위한 256바이트 EC/Super I/O 진단 덤프(ec-probe-report.txt)를 저장합니다.";
            _stringsKo["MenuTip_EcScanner"] = "부하 변화에 따른 EC 레지스터 변동을 실시간 감시하여 신규 미니 PC의 팬/센서 오프셋을 탐색하는 대화형 스캐너입니다.";
            _stringsKo["MenuTip_SubmitHardware"] = "개인정보가 제거된 하드웨어 JSON 리포트를 생성하고 내 미니 PC의 공식 지원을 요청할 수 있는 GitHub 이슈를 엽니다.";
            _stringsKo["MenuTip_DetectedHardware"] = "감지된 메인보드 DMI 정보, 활성 EC/Super I/O 컨트롤러 및 지원되는 Ryzen 미니 PC 모델 목록을 표시합니다.";
            _stringsKo["MenuTip_GmktecDrivers"] = "웹 브라우저에서 GMKtec 공식 드라이버 및 BIOS 다운로드 페이지를 엽니다.";
            _stringsKo["MenuTip_AmdDrivers"] = "웹 브라우저에서 AMD 공식 Adrenalin 및 Ryzen 칩셋 드라이버 다운로드 페이지를 엽니다.";
            _stringsKo["MenuTip_KernelSecurity"] = "활성 드라이버(PawnIO HVCI 호환 / InpOut64 / 읽기 전용), SHA-256 검증 상태, EC 뮤텍스 상태를 확인합니다.";
            _stringsKo["MenuTip_ServiceMode"] = "저장된 팬 곡선을 부팅 시 시작되는 경량 Windows 서비스(~3~5MB RAM, 0% CPU)로 백그라운드 실행합니다.\r\n• 트레이 최소화와 달리 GUI를 완전히 닫아도 팬 곡선이 유지됩니다.\r\n• GUI를 열면 서비스가 일시 정지되고, 닫으면 즉시 제어권을 다시 인계합니다.";
            _stringsKo["MenuTip_AntiCheat"] = "Easy Anti-Cheat 또는 BattlEye가 실행되면 자동으로 BIOS 자동 제어로 복원(구형 비-PawnIO 드라이버 언로드)하고, 게임 종료 시 곡선을 재개합니다.";
            _stringsKo["MenuTip_AutoSwitch"] = "게임 실행 시 고성능 모드, 로컬 LLM/NPU 작업 시 AI 워크로드 모드로 자동 전환하고 종료 후 쿨다운을 거쳐 원래 모드로 복귀합니다.";
            _stringsKo["MenuTip_SlewRate"] = "순간 부하 스파이크 시 급격한 팬 속도 변화(+15%/초 상승, -8%/초 하강)를 완화하여 소음을 줄입니다. ≥90°C 비상 과열 보호는 즉시 작동합니다.";
            _stringsKo["MenuTip_AcousticLimits"] = "팬별 최대 % 상한선과 공진 소음 회피 구간(예: 시끄러운 42~48% 구간 건너뛰기)을 설정합니다. ≥90°C 비상 과열 시에는 제한이 자동 해제됩니다.";
            _stringsKo["MenuTip_CoupleDdr"] = "시스템 팬 제어 시 RAM SO-DIMM(DDR5 SPD5118 / DDR4 JC42.4)과 NVMe SSD 중 최고 온도를 추적합니다.";
            _stringsKo["MenuTip_ExcludeUsb"] = "외장 USB HDD/SSD 인클로저의 불필요한 스핀업 깨어남과 USB 브리지 지연을 방지하기 위해 SMART 온도 조회에서 제외합니다.";
            _stringsKo["MenuTip_SafetyTray"] = "최소화 상태에서 과열 비상 보호, 페일세이프, 센서 손실, 팬 정지 또는 캘리브레이션 완료 시 Windows 트레이 알림을 표시합니다.";
            _stringsKo["MenuTip_Language"] = "UI 언어를 선택합니다 (자동, 영어, 한국어, 중국어, 독일어, 스페인어, 프랑스어, 일본어 및 사용자 정의 lang/*.json 지원).";
            _stringsKo["MenuTip_CheckUpdates"] = "GitHub Releases에서 MiniFanControl 최신 버전을 수동으로 확인합니다 (자동 통신 없음).";
            _stringsKo["MenuTip_About"] = "버전 정보, 활성 하드웨어 프로필, 드라이버 상태 및 프로젝트 링크를 표시합니다.";
            _stringsKo["MenuTip_SupportKofi"] = "오픈소스 개발 및 코드 서명을 지원하는 선택적 후원입니다 (MiniFanControl은 항상 100% 무료 오픈소스입니다).";
            _stringsKo["Tip_Init_CpuEc"] = "APU / CPU 패키지 온도 (EC 레지스터 0x70 • Tctl/Tdie)\r\n• 과열 스로틀링 보호: ≥90°C 도달 시 양쪽 팬을 100%로 즉시 가속하고 ≤75°C까지 유지합니다 (15°C 쿨다운 히스테리시스).\r\n• BIOS 전력 모드 (EC 0x31/0x32): 저소음, 균형(~47~53W), 고성능(~59W+)은 네이티브 BIOS TDP 프리셋입니다.\r\n• EC 속도 변화율 제한: IT5570E 펌웨어는 BIOS 자동 및 사용자 곡선 모두에서 팬 속도를 부드럽게 증감(~4~5%/초)합니다.\r\n• 팁: 상단 BIOS 전력 바(저소음 / 균형 / 고성능)로 사용자 팬 곡선과 독립적으로 TDP를 변경할 수 있습니다.\r\n좌클릭: CPU 추세 강조 • 다시 클릭: APU 팬 곡선 열기 • 우클릭: 최고치 초기화.";
            _stringsKo["Tip_Init_CpuSio"] = "APU / CPU 패키지 온도 (Tctl/Tdie)\r\n• 과열 스로틀링 보호: ≥90°C 도달 시 팬을 100%로 즉시 가속하고 ≤75°C까지 유지합니다 (15°C 쿨다운 히스테리시스).\r\n좌클릭: CPU 추세 강조 • 다시 클릭: APU 팬 곡선 열기 • 우클릭: 최고치 초기화.";
            _stringsKo["Tip_Init_Igpu"] = "내장 Radeon 그래픽 온도 (AMD ADL2 PMLog GFX/SoC 센서)\r\n좌클릭: iGPU 추세 강조 • 다시 클릭: APU 팬 곡선 열기 • 우클릭: 최고치 초기화.";
            _stringsKo["Tip_Init_Ram"] = "DDR5 메모리 온도, 듀얼 스틱 온도차, 용량 및 클럭 속도\r\n좌클릭: RAM 추세 강조 • 다시 클릭: 시스템 팬 곡선 열기 • 우클릭: 최고치 초기화.";
            _stringsKo["Tip_Init_Nvme"] = "NVMe 스토리지 온도, 수명 상태, 추정 전력 및 읽기/쓰기 처리량\r\n좌클릭: NVMe 추세 강조 • 다시 클릭: 시스템 팬 곡선 열기 • 우클릭: 최고치 초기화.";
            _stringsKo["Tip_Init_Power"] = "APU 패키지 전력 (CPU + iGPU + SoC 텔레메트리 및 VRM 한계)\r\n좌클릭: 큰 그래프에서 전력 추세 강조 • 우클릭: 최고치 초기화.";
            _stringsKo["Tip_Init_Chassis"] = "메인보드 섀시 주변 온도, 칩셋(PCH) 및 VRM 전원부 온도\r\n좌클릭: 실시간 추세 전환 • 우클릭: 최고치 초기화.";
            _stringsKo["Tip_Init_Fps"] = "실시간 프레임 속도(FPS), 프레임타임, 1%/0.1% 하위 프레임 및 지연 시간 (RTSS / 기본 ETW)\r\n좌클릭: 실시간 성능 / 추세 전환 • 우클릭: 최고치 초기화.";
            _stringsKo["Tip_Init_ApuFan"] = "APU / CPU 팬 회전수(RPM) 및 현재 PWM 듀티\r\n좌클릭: APU 팬 강조 • 다시 클릭: APU 팬 곡선 열기 • 우클릭: 최고치 초기화.";
            _stringsKo["Tip_Init_SysFan"] = "시스템 RAM / NVMe 팬 회전수(RPM) 및 현재 PWM 듀티\r\n좌클릭: 시스템 팬 강조 • 다시 클릭: 시스템 팬 곡선 열기 • 우클릭: 최고치 초기화.";
            _stringsKo["Tip_Init_ExtraFan"] = "추가 팬 {0} 회전수(RPM) 및 현재 PWM 듀티\r\n좌클릭: 실시간 추세 강조 • 다시 클릭: 해당 팬 튜닝 탭 열기.";
            _stringsKo["Tip_RecentTrend90s"] = "최근 추세 (~90초): {0}";
            _stringsKo["Tip_CalibratedCeiling"] = "캘리브레이션된 최대 회전수: ~{0} RPM";
            _stringsKo["Tip_TempTarget"] = "• 기준 온도 센서: {0}";
            _stringsKo["Tip_HwChannelSio"] = "• 하드웨어 채널: Super I/O 채널 {0}";
            _stringsKo["Tip_HwSensorIt8613Apu"] = "• 하드웨어 센서: IT8613E Super I/O 레지스터 0x0E/0x19 (타코미터 상위/하위 바이트)";
            _stringsKo["Tip_HwSensorIt8613Sys"] = "• 하드웨어 센서: IT8613E Super I/O 레지스터 0x0F/0x1A (타코미터 상위/하위 바이트)";
            _stringsKo["Tip_HwSensorEc"] = "• 하드웨어 센서: EC 레지스터 0x{0:X2}/0x{1:X2} (타코미터 상위/하위 바이트)";
            _stringsKo["Tip_MinSpinEcMode"] = "• 최소 회전 바닥값: ~{0}% PWM • 활성 EC 모드: {1}";
            _stringsKo["Tip_MinSpinActiveMode"] = "• 최소 회전 바닥값: ~{0}% PWM • 활성 모드: {1}";
            _stringsKo["Tip_Foot_ApuFan"] = "좌클릭: 큰 그래프에서 APU 팬 강조 • 우클릭: 최고치 초기화.";
            _stringsKo["Tip_Foot_SysFan"] = "좌클릭: 실시간 추세에서 강조 • 우클릭: 최고치 초기화.";
            _stringsKo["Tip_Foot_ExtraFan"] = "좌클릭: 실시간 추세에서 강조 • 다시 클릭: 해당 팬 튜닝 탭 열기.";
            _stringsKo["Tip_Foot_Chassis"] = "좌클릭: 실시간 추세 전환 • 우클릭: 최고치 초기화.";
            _stringsKo["Tip_Foot_Fps"] = "좌클릭: 실시간 성능 / 추세 전환 • 우클릭: 최고치 초기화.";
            _stringsKo["Tip_Cpu_TitleDesktop"] = "CPU 패키지 온도: {0}°C (AMD SMN Tctl/Tdie)";
            _stringsKo["Tip_Cpu_TitleApu"] = "APU / CPU 패키지 온도: {0}°C (EC 레지스터 0x70 • Tctl/Tdie)";
            _stringsKo["Tip_Cpu_Load"] = "  • CPU 전체 사용률                     : {0}%";
            _stringsKo["Tip_Cpu_Clock"] = "  • CPU 유효 클럭{0}: {1} MHz ({2:0.00} GHz)";
            _stringsKo["Tip_Cpu_Power"] = "  • CPU 패키지 전력 ({0})       : {1} W";
            _stringsKo["Tip_Cpu_Socket"] = "  • 메인보드 CPU 소켓 온도              : {0}°C";
            _stringsKo["Tip_Cpu_Throttle"] = "  • 발열 스로틀링 (HTC / PROCHOT)       : {0}";
            _stringsKo["Tip_Cpu_ThrottleYes"] = "⚠️ 예 (발생 중)";
            _stringsKo["Tip_Cpu_ThrottleNo"] = "아니요 (정상)";
            _stringsKo["Tip_Cpu_Session"] = "세션 CPU 온도 (최소 / 평균 / 최고): {0}°C / {1:0.0}°C / {2}°C{3}  (클릭하여 초기화)";
            _stringsKo["Tip_Cpu_PeakLoad"] = " (최고 사용률: {0}%)";
            _stringsKo["Tip_Cpu_Note"] = "하드웨어 및 사용자 지정 팬 곡선 제어의 주 온도 기준 센서입니다.";
            _stringsKo["Tip_Gpu_Title"] = "{0} 온도: {1}°C{2}";
            _stringsKo["Tip_Gpu_Integrated"] = "내장 Radeon 그래픽";
            _stringsKo["Tip_Gpu_Discrete"] = "외장 그래픽카드 (dGPU)";
            _stringsKo["Tip_Gpu_HotspotSuffix"] = " (핫스팟: {0}°C)";
            _stringsKo["Tip_Gpu_Clock"] = "  • 코어 클럭 (PMLOG_CLK_GFXCLK)          : {0} MHz";
            _stringsKo["Tip_Gpu_Activity"] = "  • {0} 사용률 (PMLOG_ACTIVITY_GFX)       : {1}%";
            _stringsKo["Tip_Gpu_Power"] = "  • {0} 소비 전력                         : {1} W{2}";
            _stringsKo["Tip_Gpu_Voltage"] = "  • 코어 전압 (PMLOG_GFX_VOLTAGE)         : {0} mV";
            _stringsKo["Tip_Gpu_Hotspot"] = "  • 정션 핫스팟 (PMLOG_HOTSPOT)           : {0} °C{1}";
            _stringsKo["Tip_Gpu_Vram"] = "  • VRAM / 메모리 온도 (PMLOG_TEMP_MEM)   : {0} °C";
            _stringsKo["Tip_Gpu_Fan"] = "  • GPU 자체 쿨링 팬                      : {0} RPM{1}";
            _stringsKo["Tip_Gpu_Npu"] = "  • Ryzen AI NPU 사용률 (PMLOG_NPU_BUSY_AVG): {0}%{1}";
            _stringsKo["Tip_Gpu_Session"] = "세션 {0} 온도 (최소 / 평균 / 최고): {1}°C / {2:0.0}°C / {3}°C  (클릭하여 초기화)";
            _stringsKo["Tip_Gpu_SessionPeaks"] = "세션 최고치: 핫스팟 ▲{0}°C{1}";
            _stringsKo["Tip_Gpu_Driver"] = "Radeon Software 드라이버: {0}";
            _stringsKo["Tip_Gpu_NoteDiscrete"] = "AMD ADL2 / NVIDIA NVML을 통해 실시간 외장 GPU 텔레메트리를 읽어옵니다.";
            _stringsKo["Tip_Gpu_NoteIgpu"] = "AMD ADL2 (atiadlxx.dll)를 통해 실시간 Radeon 내장 그래픽 텔레메트리를 읽어옵니다.";
            _stringsKo["Tip_Pwr_DesktopTitle"] = "총 시스템 소비 전력 (추정): {0} W  (CPU/GPU 실측 + RAM/NVMe 추정)";
            _stringsKo["Tip_Pwr_DesktopSession"] = "세션 전력 (최소 / 평균 / 최고): {0}W / {1:0.0}W / {2}W  (우클릭하여 초기화)";
            _stringsKo["Tip_Pwr_DesktopBreakdown"] = "부품별 전력 내역 (데스크톱 시스템):";
            _stringsKo["Tip_Pwr_DesktopCpu"] = "  • CPU 패키지 전력 (RAPL PPT)            : {0} W{1}";
            _stringsKo["Tip_Pwr_DesktopGpu"] = "  • 외장 GPU 보드 전력                    : {0} W{1}";
            _stringsKo["Tip_Pwr_DesktopRam"] = "  • DDR5 메모리 모듈                      : ~{0:0.0} W";
            _stringsKo["Tip_Pwr_DesktopNvme"] = "  • NVMe 스토리지                         : ~{0:0.0} W";
            _stringsKo["Tip_Pwr_RailsHeader"] = "메인보드 ATX 전원 및 CPU 전압 레일 (Super I/O):";
            _stringsKo["Tip_Pwr_BoardThermalsHeader"] = "메인보드 전원부 및 발열 정보:";
            _stringsKo["Tip_Pwr_VrmTemp"] = "  • VRM MOS 전원부 온도                   : {0} °C";
            _stringsKo["Tip_Pwr_PchTemp"] = "  • 칩셋 / PCH 온도                       : {0} °C";
            _stringsKo["Tip_Pwr_AmbTemp"] = "  • 보드 주변 온도                        : {0} °C";
            _stringsKo["Tip_Pwr_DesktopNote"] = "참고: 측정된 CPU + GPU + RAM + NVMe 전력의 합계입니다 (파워서플라이 효율 손실, 팬, RGB 제외).";
            _stringsKo["Tip_Pwr_ApuTitle"] = "총 APU 패키지 전력 (PPT): {0} W";
            _stringsKo["Tip_Pwr_ActiveEnvelope"] = "활성 EC 전력 한계: {0}";
            _stringsKo["Tip_Pwr_ApuSession"] = "세션 전력 (최소 / 평균 / 최고): {0}W / {1:0.0}W / {2}W  (클릭하여 초기화)";
            _stringsKo["Tip_Pwr_ApuWhatIs"] = "이 수치의 구성 내역 (AMD Ryzen APU 소켓):";
            _stringsKo["Tip_Pwr_DirectSensors"] = "직접 센서 실측치 (AMD APU 패키지 PMLOG):";
            _stringsKo["Tip_Pwr_EstSensors"] = "알고리즘 추정 내역 [추정치 — 개별 레일 텔레메트리 미노출]:";
            _stringsKo["Tip_Pwr_DeepSilicon"] = "심층 실리콘 텔레메트리 (Tier 3 AMD SMU / SMN 0xCF8/0xCFC):";
            _stringsKo["Tip_Pwr_SensorSource"] = "센서 출처: {0}";
            _stringsKo["Tip_Pwr_ApuNote"] = "참고: APU 실리콘 패키지 전력만 측정합니다. DDR5, NVMe, 팬 및 DC 손실은 제외됩니다.";
            _stringsKo["Tip_ApuFan_Title"] = "APU / CPU 팬 타코미터: {0} RPM (PWM 듀티: {1}%)";
            _stringsKo["Tip_ApuFan_Session"] = "세션 APU 팬 (최소 / 평균 / 최고): {0} RPM / {1:0} RPM / {2} RPM  (클릭하여 초기화)";
            _stringsKo["Tip_SysFan_SingleDisabled"] = "싱글 팬 미니 PC 구성입니다.\r\n보조 시스템 RAM/NVMe 팬은 비활성화되어 있습니다.";
            _stringsKo["Tip_SysFan_HeaderDesktop"] = "섀시 / 시스템 팬 타코미터";
            _stringsKo["Tip_SysFan_HeaderMini"] = "시스템 RAM / NVMe 팬 타코미터";
            _stringsKo["Tip_SysFan_Title"] = "{0}: {1} RPM (PWM 듀티: {2}%)";
            _stringsKo["Tip_SysFan_Session"] = "세션 {0} (최소 / 평균 / 최고): {1} RPM / {2:0} RPM / {3} RPM  (클릭하여 초기화)";
            _stringsKo["Tip_SysFan_NvmeCoupling"] = "• NVMe 온도 연동: 활성 (M.2 온도: {0}°C)";
            _stringsKo["Tip_ExtraFan_PwmOnlyTitle"] = "{0}: PWM 전용 헤더 (듀티: {1}% — RPM 피드백 미지원)";
            _stringsKo["Tip_ExtraFan_PwmOnlyMinDuty"] = "• 최소 듀티: 30% 가정 (타코미터가 없어 시동 및 정지 여부를 검증할 수 없음).";
            _stringsKo["Tip_ExtraFan_PwmOnlyStall"] = "• 스톨 보호: 예외 처리 (이 헤더에 타코미터 피드백 없음).";
            _stringsKo["Tip_ExtraFan_TachTitle"] = "{0} 타코미터: {1} RPM (PWM 듀티: {2}%)";
            _stringsKo["Tip_ExtraFan_ControlState"] = "• 제어 상태: {0}";
            _stringsKo["Tip_ExtraFan_StateReadOnly"] = "읽기 전용 텔레메트리";
            _stringsKo["Tip_ExtraFan_StateManual"] = "소프트웨어 PWM 제어 중";
            _stringsKo["Tip_ExtraFan_StateBios"] = "메인보드 / BIOS 자동";
            _stringsKo["Tip_ExtraFan_StorageCtx"] = "• 스토리지 온도 참고: NVMe {0}°C{1}";
            _stringsKo["Tip_Nvme_MultiTitle"] = "NVMe 스토리지 ({0}개 드라이브 감지됨 • ~{1:0.0}W):";
            _stringsKo["Tip_Nvme_SingleTitle"] = "NVMe 스토리지: {0}";
            _stringsKo["Tip_Nvme_LiveTempPwr"] = "• 실시간 종합 온도: {0} • 추정 전력: ~{1:0.0} W";
            _stringsKo["Tip_Nvme_Throughput"] = "• 실시간 처리량: 읽기 {0:0.0} MB/s • 쓰기 {1:0.0} MB/s{2}";
            _stringsKo["Tip_Nvme_Health"] = "• 드라이브 수명 상태: {0}% (사용 마모도 {1}%)";
            _stringsKo["Tip_Nvme_Spare"] = "• 예비 블록 잔여량: {0}%";
            _stringsKo["Tip_Nvme_Smart"] = "• SMART 신뢰성 상태: {0}";
            _stringsKo["Tip_Nvme_SmartHealthy"] = "정상 (0x00)";
            _stringsKo["Tip_Nvme_SmartWarn"] = "경고 (0x{0:X2})";
            _stringsKo["Tip_Nvme_SataArray"] = "SATA / HDD 배열 ({0}개 감지됨): 최고 온도 {1}{2}";
            _stringsKo["Tip_Nvme_Session"] = "세션 NVMe 온도 (최소 / 평균 / 최고): {0}°C / {1:0.0}°C / {2}°C  (클릭하여 초기화)";
            _stringsKo["Tip_Nvme_Note"] = "조회 방식: 기본 Windows IOCTL_STORAGE_QUERY_PROPERTY 및 IOCTL_DISK_PERFORMANCE.\r\n다중 M.2 NVMe 슬롯(PhysicalDrive0-3 / C:)을 자동 열거합니다.\r\n능동적인 M.2 SSD 냉각을 위해 팬 2(시스템 팬)와 연동됩니다.\r\n좌클릭: 큰 그래프에서 NVMe 강조 • 우클릭: 최고치 초기화.";
            _stringsKo["Tip_Ram_Title"] = "시스템 물리 메모리: {0:F1} GB 사용 / 총 {1:F1} GB ({2}% 사용)";
            _stringsKo["Tip_Ram_Avail"] = "• 사용 가능한 물리 RAM: {0:F1} GB";
            _stringsKo["Tip_Ram_Speed"] = "• 메모리 속도 (DDR): {0} MT/s ({1})";
            _stringsKo["Tip_Ram_BaseClk"] = "  - 기본 메모리 클럭 (PMLOG_CLK_MEMCLK): {0} MHz (실제 MCLK • {1} MT/s DDR)";
            _stringsKo["Tip_Ram_DualHeader"] = "• DDR5 SPD 허브 온도 (듀얼 적층 SO-DIMM):";
            _stringsKo["Tip_Ram_Dimm0"] = "  - DIMM 0 (채널 A / 하단 슬롯): {0}°C (SPD5118 허브{1})";
            _stringsKo["Tip_Ram_Dimm1"] = "  - DIMM 1 (채널 B / 상단 슬롯)   : {0}°C (SPD5118 허브{1})";
            _stringsKo["Tip_Ram_Delta"] = "  - 슬롯 간 온도 차 (ΔT)           : {0}°C";
            _stringsKo["Tip_Ram_SingleSpd"] = "• DDR5 SPD 허브 온도: {0}°C ({1} SO-DIMM • JEDEC JESD300 PMIC{2})";
            _stringsKo["Tip_Ram_SingleWord"] = "싱글";
            _stringsKo["Tip_Ram_CompositeWord"] = "통합";
            _stringsKo["Tip_Ram_PeakSuffix"] = " • 최고: {0}°C";
            _stringsKo["Tip_Ram_EstPower"] = "• 추정 DDR5 전력: ~{0:F1} W (SO-DIMM {1}개 @ 1.1V JEDEC PMIC)";
            _stringsKo["Tip_Ram_SocPower"] = "• APU 메모리 컨트롤러 및 패브릭 (VDD_SOC): {0} W";
            _stringsKo["Tip_Ram_Fclk"] = "• Infinity Fabric 클럭 (FCLK): {0} MHz ({1})";
            _stringsKo["Tip_Ram_FclkSynced"] = "1:1 패브릭 동기화";
            _stringsKo["Tip_Ram_FclkAsync"] = "비동기";
            _stringsKo["Tip_Ram_Session"] = "세션 RAM 전력 (최소 / 평균 / 최고): ~{0:0.0}W / ~{1:0.0}W / ~{2:0.0}W  (클릭하여 초기화)";
            _stringsKo["Tip_Ram_Note"] = "조회 방식: Win32 GlobalMemoryStatusEx (마이크로초 미만 지연, 오버헤드 없음).\r\n참고: 물리 RAM 모듈은 공개 Win32 션트 센서가 없는 온-DIMM PMIC 전원을 사용하며,\r\n메모리 컨트롤러 전력은 APU SoC 레일에서 별도로 추적됩니다.\r\n좌클릭: 큰 그래프에서 RAM 강조 • 우클릭: 최고치 초기화.";
            _stringsKo["Tip_Chassis_Title"] = "섀시 주변 온도 ({0}): {1}{2}{3}";
            _stringsKo["Tip_Chassis_SrcNct"] = "메인보드 온도 센서";
            _stringsKo["Tip_Chassis_SrcIte"] = "IT8613 센서 4";
            _stringsKo["Tip_Chassis_Session"] = "\r\n세션 최소/최고: {0}{3} / {1}{3} (평균 {2:0.0}{3})";
            _stringsKo["Tip_Chassis_Pch"] = "\r\n칩셋 / PCH 온도: {0}{1}{2}";
            _stringsKo["Tip_Chassis_Vrm"] = "\r\nVRM MOS 전원부 온도: {0}{1}{2}";
            _stringsKo["Tip_Fps_Live"] = "실시간 프레임 속도: {0} FPS ({1:0.0} ms 프레임타임)";
            _stringsKo["Tip_Fps_Session"] = "\r\n세션 최소 / 평균 / 최고: {0} / {1:0.0} / {2} FPS";
            _stringsKo["Tip_Fps_Lows"] = "\r\n하위 백분위 프레임:";
            _stringsKo["Tip_Fps_Latency"] = "\r\n지연 시간:";
            _stringsKo["Tip_Fps_Process"] = "\r\n실행 중인 프로세스: {0}";
            _stringsKo["Tip_Fps_FrameGen"] = "\r\n프레임 생성: {0}";
            _stringsKo["Tip_Fps_Standby"] = "실시간 프레임 속도: 대기 중 (실행 중인 3D 게임 없음)";
            _stringsKo["Tip_Fps_LastSession"] = "\r\n최근 세션 최소 / 평균 / 최고: {0} / {1:0.0} / {2} FPS";
            _stringsKo["Tip_Fps_CaptureSource"] = "\r\n캡처 소스: {0}";
            _stringsKo["SetupAssistant.ReadOnlySubtitle"] = "미검증 하드웨어가 감지되었습니다 — 안전한 읽기 전용 모니터링 모드로 실행 중입니다 (팬 쓰기 비활성화).";
            _stringsKo["SetupAssistant.SafetyDesc"] = "캘리브레이션은 팬의 최소 시동 바닥값을 찾기 위해 잠시 0 RPM으로 정지시키며, 자동 튜닝은 유휴 온도를 측정합니다. 게임이나 무거운 작업이 실행 중이라면 '완료 및 앱 사용 시작'을 누른 뒤 유휴 상태일 때 도구 및 드라이버 메뉴에서 진행하세요.";
            _stringsKo["SetupAssistant.Step1Desc"] = "미니 PC 및 PWM 팬은 특정 PWM 임계값 이하에서 회전이 멈춥니다. 3단계 마법사는 팬을 잠시 0 RPM으로 멈춘 뒤 단계적으로 올려 정확한 최소 회전 %(+2% 안전 마진, 88°C 과열 자동 중단 보호)을 측정하여 유휴 시 저소음 운용을 가능하게 합니다.";
            _stringsKo["SetupAssistant.Step2Desc"] = "자동 튜닝은 측정된 최소 회전 바닥값, 유휴 기준 온도(헌팅 방지) 및 APU TDP 전력 한계를 분석하여 최적의 5포인트 APU/시스템 팬 곡선을 생성합니다. 가장 조용하고 안전한 설정을 위해 캘리브레이션 직후 유휴 상태에서 실행하세요.";
            _stringsKo["SetupAssistant.Step2Success"] = "✓ 자동 튜닝 곡선 적용됨! (APU 최소: {0}%, 시스템 최소: {1}%)";
            _stringsKo["SetupAssistant.Step3Desc"] = "• 언제든 Ctrl+Alt+F9를 눌러 투명 인게임 OSD 오버레이를 켜거나 끌 수 있습니다.\r\n• 곡선 그래프에서 포인트를 직접 드래그하거나 '균형' / '고성능' 모드로 전환하세요.\r\n• 언제든 '자동 복원'을 클릭하면 기본 BIOS 자동 팬 제어로 안전하게 되돌아갑니다.";
            _stringsKo["SetupAssistant.ReadOnlyReadiness"] = "ℹ 안전한 읽기 전용 모드 활성 — 미검증 하드웨어에서는 팬 튜닝이 비활성화됩니다.";
            _stringsKo["SetupAssistant.IdleHint"] = "• 1단계를 시작하기 전에 게임이나 무거운 작업이 실행 중이지 않은지 확인하세요.";
            _stringsKo["SetupAssistant.LoadWarning"] = "⚠ 활성 부하 감지됨 ({0}) — 튜닝 전 무거운 작업을 닫고 유휴 상태가 될 때까지 기다리세요.";
            _stringsKo["SetupAssistant.IdleOk"] = "✓ 유휴 확인: 시스템이 유휴 상태입니다 ({0}) — 지금 안전하게 팬 튜닝을 실행할 수 있습니다.";
            _stringsKo["SetupAssistant.ReadOnlyBadge"] = "👁️ 읽기 전용 (쓰기 비활성화)";
            _stringsKo["Calib_Badge_Uncalibrated"] = "○ 미캘리브레이션 (기본 최소 30% — 클릭하여 캘리브레이션)";
            _stringsKo["Calib_Badge_MinDual"] = "최소 {0}%/{1}%";
            _stringsKo["Calib_Badge_MinSingle"] = "최소 {0}%";
            _stringsKo["Calib_Badge_Stale"] = "⚠ 캘리브레이션 {0} (6개월 경과 • {1} — 재캘리브레이션 권장)";
            _stringsKo["Calib_Badge_Fresh"] = "✓ 캘리브레이션 완료 {0} ({1})";
            _stringsKo["Tip_CalibBadge"] = "팬이 마지막으로 캘리브레이션된 날짜와 최소 스톨 방지 PWM %를 표시합니다.\r\n클릭하여 3단계 실시간 팬 캘리브레이션 마법사를 실행합니다.\r\n⚠ 캘리브레이션 중 팬이 잠시 0 RPM으로 멈춥니다 — 유휴 상태에서 실행하세요.";
            _stringsKo["Calib_Title"] = "MiniFanControl — 실시간 팬 캘리브레이션";
            _stringsKo["Calib_NeverCalibrated"] = "현재 상태: 캘리브레이션 미실시 (기본 최소 회전 바닥값 30% 사용 중).";
            _stringsKo["Calib_LastCalibrated"] = "최근 캘리브레이션: {0}  •  저장된 최소 바닥값: {5} {1}% ({2} RPM) / 시스템 {3}% ({4} RPM)";
            _stringsKo["Calib_IntroDetail"] = "완전 정지(0 RPM, 100%에서 최대 35초) 및 단계별 5.0초 이상 안정화 대기 후 측정합니다 (+2% 안전 마진).";
            _stringsKo["Calib_SafetyTitle"] = "⚠ 팬이 잠시 0 RPM으로 멈춥니다 — PC가 유휴 상태일 때만 실행하세요";
            _stringsKo["Calib_SafetyBody"] = "먼저 게임과 무거운 작업을 종료하세요 (CPU ≥88°C, NVMe ≥78°C, HDD ≥55°C 시 자동 중단). 또는 아래에서 팬 하나만 선택해 나머지 팬의 냉각을 유지하세요.";
            _stringsKo["Calib_ThreePass"] = "3단계 검증 (권장 — 최소 회전 3회 교차 측정)";
            _stringsKo["Calib_OnePass"] = "1단계 표준";
            _stringsKo["Calib_TargetFan"] = "대상 팬:";
            _stringsKo["Calib_Ready"] = "준비 완료 — 무거운 앱을 닫은 후 '캘리브레이션 시작'을 클릭하세요";
            _stringsKo["Calib_LiveInitCpu"] = "실시간 텔레메트리: CPU 팬: -- RPM  |  시스템 팬: -- RPM  |  CPU: --°C  |  전력: --W";
            _stringsKo["Calib_LiveInitApu"] = "실시간 텔레메트리: APU 팬: -- RPM  |  시스템 팬: -- RPM  |  CPU: --°C  |  전력: --W";
            _stringsKo["Calib_LogIntro"] = "시작 전 안내: PC / NAS가 유휴 상태인지 확인하세요 (게임, 스크럽 및 무거운 작업 종료).\r\n• 팁: '대상 팬'에서 단일 팬을 선택하면 나머지 팬은 냉각을 유지한 채 하나씩 캘리브레이션할 수 있습니다.\r\n• 1단계: 정지 PWM(Super I/O 0% / EC 1%)을 인가하여 팬이 완전히 멈추거나 하드웨어 바닥값에 도달할 때까지 대기합니다.\r\n• 2단계: 데스크톱 PWM 및 NAS 팬 안정화 대기를 포함하여 전체 구간(5%~100%)을 스윕 측정합니다.\r\n• 과열 자동 중단: CPU ≥88°C, NVMe ≥78°C 또는 SATA HDD ≥55°C 도달 시 즉시 100% 냉각으로 전환합니다.\r\n";
            _stringsKo["Calib_StartBtn"] = "▶ 캘리브레이션 시작";
            _stringsKo["Calib_StopCancelBtn"] = "중지 / 취소";
            _stringsKo["Calib_StopBtn"] = "캘리브레이션 중지";
            _stringsKo["Calib_RerunBtn"] = "↻ 캘리브레이션 다시 실행";
            _stringsKo["Calib_ApplyBtn"] = "✓ 캘리브레이션 적용 및 저장";
            _stringsKo["Calib_Stopping"] = "캘리브레이션을 중지하고 자동 모드로 복원하는 중...";
            _stringsKo["Calib_LivePreFlight"] = "실시간: {4}: {0,4} RPM | 시스템 팬: {1,4} RPM | CPU: {2}°C | 전력: {3}W";
            _stringsKo["Calib_LoadWarning"] = "⚠ 활성 부하 감지됨 ({0}) — 캘리브레이션 전 PC가 유휴 상태가 되도록 기다리세요";
            _stringsKo["Calib_IdleOk"] = "✓ 유휴 확인 정상 ({0}) — 준비되면 '캘리브레이션 시작'을 클릭하세요";
            _stringsKo["Calib_ConfirmHeavyTitle"] = "MiniFanControl — 고부하 감지됨 (0 RPM 단계 주의)";
            _stringsKo["Calib_ConfirmHeavyBody"] = "활성 작업 또는 높은 온도가 감지되었습니다 ({0}).\n\n캘리브레이션 중 팬이 정확한 최소 시동 바닥값을 측정하기 위해 잠시 0 RPM으로 멈춥니다(단계당 최대 35초). 고부하 상태에서 실행하면 온도가 급상승하거나 88°C 과열 안전 중단이 발생할 수 있습니다.\n\n게임, 벤치마크, 백그라운드 작업을 종료하고 PC가 유휴 상태가 된 뒤 실행하는 것이 안전합니다.\n\n그래도 지금 바로 팬 캘리브레이션을 시작하시겠습니까?";
            _stringsKo["Calib_ConfirmNormalTitle"] = "MiniFanControl — 팬 캘리브레이션 안내 (0 RPM 단계)";
            _stringsKo["Calib_ConfirmNormalBody"] = "캘리브레이션 중 각 단계 시작 시 정확한 최소 회전 바닥값 측정을 위해 팬이 잠시 0 RPM으로 멈춘 뒤 100%까지 단계적으로 올라갑니다.\n\n• 게임, 벤치마크 또는 무거운 작업이 실행 중이지 않은지 확인하세요.\n• 전 과정에서 88°C 자동 과열 안전 중단 보호가 상시 작동합니다.\n\n지금 팬 캘리브레이션을 시작할까요?";
            _stringsKo["Calib_TargetAll"] = "제어 가능한 모든 타코미터 팬 ({0}개 채널 — 전체 시스템 스윕)";
            _stringsKo["Calib_TargetFanN"] = "팬 {0} 단독 — {1} (나머지 팬 냉각 유지)";
            _stringsKo["Calib_Error"] = "⚠ 캘리브레이션 오류: {0}";
            _stringsKo["Calib_ThermalAbort"] = "⚠ 과열 안전 중단 ({0}) — 팬을 자동 모드로 복원했습니다.";
            _stringsKo["Calib_Canceled"] = "캘리브레이션이 취소되었습니다 — 팬을 자동 모드로 복원했습니다.";
            _stringsKo["Calib_DoneFan1"] = "✓ 팬 1 ({2}) 캘리브레이션 완료! 안전 최소: {0}% (최대 {1} RPM)";
            _stringsKo["Calib_DoneFan2"] = "✓ 팬 2 (시스템) 캘리브레이션 완료! 안전 최소: {0}% (최대 {1} RPM)";
            _stringsKo["Calib_DoneExtra"] = "✓ {0} 캘리브레이션 완료! 안전 최소: {1}% (최대 {2} RPM)";
            _stringsKo["Calib_DoneAll"] = "✓ 캘리브레이션 완료! 안전 최소: {2} {0}% | 시스템 {1}";
            _stringsKo["NewMode_Title"] = "사용자 지정 팬 모드 추가";
            _stringsKo["NewMode_Label"] = "모드 이름:";
            _stringsKo["NewMode_Create"] = "만들기";
            _stringsKo["NewMode_InvalidNameBody"] = "프로필 이름에는 다음 문자를 포함할 수 없습니다: |, ;, =";
            _stringsKo["NewMode_InvalidNameTitle"] = "잘못된 이름";
            _stringsKo["Kernel_TitleStartup"] = "MiniFanControl — 하드웨어 드라이버 설정 (PawnIO 권장)";
            _stringsKo["Kernel_TitleStatus"] = "MiniFanControl — 커널 드라이버 및 HVCI 보안 상태";
            _stringsKo["Kernel_HeadingStartup"] = "🛡 팬 제어 및 EC 텔레메트리를 위해 커널 드라이버가 필요합니다";
            _stringsKo["Kernel_HeadingStatus"] = "🛡 커널 드라이버, PawnIO 및 HVCI 보안 상태";
            _stringsKo["Kernel_SubStartup"] = "이 PC에서 커널 하드웨어 드라이버를 열지 못했습니다. 안전한 읽기 전용 모니터링은 작동하지만 팬 곡선과 EC 텔레메트리에는 PawnIO가 필요합니다.";
            _stringsKo["Kernel_SubStatus"] = "활성 커널 드라이버 검증 상태, Windows 11 메모리 무결성(HVCI) 호환성 및 서명된 PawnIO 모듈을 확인합니다.";
            _stringsKo["Kernel_GuideHeader"] = "권장: HVCI 호환 PawnIO 드라이버 (무료, 오픈소스 및 EV 서명)";
            _stringsKo["Kernel_DownloadBtn"] = "PawnIO 다운로드 (pawnio.eu)";
            _stringsKo["Kernel_VisitBtn"] = "pawnio.eu 방문";
            _stringsKo["Kernel_RecheckBtn"] = "↻ 드라이버 다시 확인";
            _stringsKo["Kernel_CopyBtn"] = "진단 정보 복사";
            _stringsKo["Kernel_ReadOnlyBtn"] = "읽기 전용";
            _stringsKo["Kernel_ContinueBtn"] = "계속";
            _stringsKo["Kernel_DontAskAgain"] = "시작 시 이 드라이버 안내를 다시 표시하지 않음 (도구 및 드라이버 메뉴에서 언제든 열 수 있음)";
            _stringsKo["Kernel_CopiedOk"] = "✓ 드라이버 진단 정보를 클립보드에 복사했습니다.";
            _stringsKo["Kernel_OpenedUrl"] = "https://pawnio.eu 를 열었습니다 — PawnIO 설치 후 '드라이버 다시 확인'을 클릭하면 즉시 활성화됩니다.";
            _stringsKo["Kernel_StatusPawnActive"] = "상태: PawnIO 활성 (HVCI / 메모리 무결성 호환)";
            _stringsKo["Kernel_StatusLegacyActive"] = "상태: {0} 활성 (SHA-256 검증됨)";
            _stringsKo["Kernel_StatusNotAdmin"] = "상태: 커널 드라이버 미로드 (관리자 권한으로 실행되지 않음)";
            _stringsKo["Kernel_StatusBlockedHvci"] = "상태: Windows 11 메모리 무결성(HVCI)에 의해 차단됨";
            _stringsKo["Kernel_StatusNone"] = "상태: 커널 드라이버 미로드 (안전한 읽기 전용 모드)";
            _stringsKo["Mqtt_Title"] = "MQTT 및 Home Assistant 텔레메트리";
            _stringsKo["Mqtt_Header"] = "📡  MQTT 및 Home Assistant 자동 검색 (읽기 전용 텔레메트리)";
            _stringsKo["Mqtt_Subtitle"] = "실시간 온도, 전력, 팬 RPM/듀티, 활성 모드 및 안전 상태를 MQTT 3.1.1로 발행합니다.\nGUI와 MiniFanControlService 모두에서 동작하며 비밀번호는 Windows DPAPI로 암호화됩니다.";
            _stringsKo["Mqtt_EnableCb"] = "MQTT 텔레메트리 발행 활성화 (선택 사항, 아웃바운드 읽기 전용)";
            _stringsKo["Mqtt_Host"] = "브로커 호스트 / IP:";
            _stringsKo["Mqtt_Port"] = "포트:";
            _stringsKo["Mqtt_TlsCb"] = "TLS 암호화 사용 (mqtts — 서버 인증서 검증, 일반 포트 8883)";
            _stringsKo["Mqtt_User"] = "사용자 이름 (선택):";
            _stringsKo["Mqtt_Password"] = "비밀번호:";
            _stringsKo["Mqtt_TlsWarn"] = "⚠ 경고: TLS가 꺼져 있으면 인증 정보가 암호화되지 않은 상태로 전송됩니다. 공용 네트워크에서는 TLS(포트 8883)를 활성화하세요.";
            _stringsKo["Mqtt_TopicPrefix"] = "토픽 접두사:";
            _stringsKo["Mqtt_NodeId"] = "노드 ID:";
            _stringsKo["Mqtt_Interval"] = "발행 주기 (초):";
            _stringsKo["Mqtt_IntervalHint"] = "(1~300초; 기본 5초)";
            _stringsKo["Mqtt_HaDiscovery"] = "Home Assistant MQTT 자동 검색 (센서 및 binary_sensor 구성 유지)";
            _stringsKo["Mqtt_HaPrefix"] = "HA 검색 접두사:";
            _stringsKo["Mqtt_ActiveApp"] = "텔레메트리 JSON에 실행 중인 게임/앱 프로세스 이름 포함 (개인정보 선택)";
            _stringsKo["Mqtt_StatusPrefix"] = "상태: {0}";
            _stringsKo["Mqtt_TestBtn"] = "🔌 연결 테스트";
            _stringsKo["Mqtt_SaveBtn"] = "저장 및 적용";
            _stringsKo["Tray_ShowWindow"] = "창 표시";
            _stringsKo["Tray_PowerWin"] = "전원 모드 (Windows)";
            _stringsKo["Tray_PowerBios"] = "BIOS 전력 모드 (TDP)";
            _stringsKo["Tray_PowerSilentWin"] = "🌙 저소음 (최고 전원 효율)";
            _stringsKo["Tray_PowerSilentBios"] = "🌙 저소음 (~35W TDP)";
            _stringsKo["Tray_PowerBalBios"] = "⚖ 균형 (~48W TDP)";
            _stringsKo["Tray_PowerPerfWin"] = "⚡ 고성능 (최고 성능)";
            _stringsKo["Tray_PowerPerfBios"] = "⚡ 고성능 (~60W+ TDP)";
            _stringsKo["Tray_CurveFormat"] = "팬 곡선: {0}";
            _stringsKo["Tray_CustomFormat"] = "사용자 지정: {0}";
            _stringsKo["Tray_ToolsMenu"] = "도구 및 드라이버";
            _stringsKo["Tray_CalibrateIdle"] = "팬 캘리브레이션 (유휴 시 실행)...";
            _stringsKo["Tray_ResetAuto"] = "자동으로 복원";
            _stringsKo["Tray_ExitRestore"] = "종료 (BIOS 자동 복원)";
            _stringsKo["OsdStudio_Title"] = "OSD 오버레이 스튜디오";
            _stringsKo["OsdStudio_PresetMinimal"] = "미니멀 FPS";
            _stringsKo["OsdStudio_PresetCompact"] = "컴팩트";
            _stringsKo["OsdStudio_PresetFull"] = "전체 감사";
            _stringsKo["OsdStudio_PresetOled"] = "OLED 보호";
            _stringsKo["OsdStudio_Active"] = "● OSD 표시 중";
            _stringsKo["OsdStudio_Hidden"] = "○ OSD 숨김";
            _stringsKo["OsdStudio_Locked"] = "잠금 (클릭 통과)";
            _stringsKo["OsdStudio_Unlocked"] = "잠금 해제 (드래그)";
            _stringsKo["OsdStudio_GraphMode"] = "실시간 그래프 표시 모드:";
            _stringsKo["OsdStudio_GraphHeight"] = "통합 실시간 그래프 높이:";
            _stringsKo["OsdStudio_Both"] = "모두 표시";
            _stringsKo["OsdStudio_Combined"] = "통합 그래프";
            _stringsKo["OsdStudio_Sparklines"] = "스파크라인";
            _stringsKo["OsdStudio_TextOnly"] = "텍스트만";
            _stringsKo["OsdStudio_GraphsOnly"] = "그래프만";
            _stringsKo["OsdStudio_Scale"] = "오버레이 크기 배율:";
            _stringsKo["OsdStudio_Layout"] = "배치 방향:";
            _stringsKo["OsdStudio_LayoutH"] = "▬ 가로 막대";
            _stringsKo["OsdStudio_LayoutV"] = "▮ 세로 스택";
            _stringsKo["OsdStudio_LayoutStrip"] = "⬌ 상/하단 띠";
            _stringsKo["OsdStudio_Opacity"] = "투명도:";
            _stringsKo["OsdStudio_QuickSnap"] = "빠른 위치:";
            _stringsKo["OsdStudio_SnapTL"] = "좌측 상단";
            _stringsKo["OsdStudio_SnapTC"] = "상단 중앙";
            _stringsKo["OsdStudio_SnapTR"] = "우측 상단";
            _stringsKo["OsdStudio_SnapBL"] = "좌측 하단";
            _stringsKo["OsdStudio_SnapBC"] = "하단 중앙";
            _stringsKo["OsdStudio_SnapBR"] = "우측 하단";
            _stringsKo["OsdStudio_Metrics"] = "표시 항목:";
            _stringsKo["OsdStudio_CatAll"] = "전체";
            _stringsKo["OsdStudio_CatCpuPower"] = "CPU 및 전력";
            _stringsKo["OsdStudio_CatGpuRam"] = "iGPU 및 RAM";
            _stringsKo["OsdStudio_CatStorageFans"] = "스토리지 및 팬";
            _stringsKo["OsdStudio_CatFpsGraphs"] = "FPS 및 그래프";
            _stringsKo["OsdStudio_SelectAll"] = "모두 선택";
            _stringsKo["OsdStudio_DeselectAll"] = "모두 해제";
            _stringsKo["OsdStudio_Defaults"] = "기본값";
            _stringsKo["OsdStudio_TipFooter"] = "팁: 마우스로 OSD를 드래그해 이동하세요. 우클릭으로 빠른 옵션을 열며, Ctrl+Alt+F9로 표시를 전환합니다.";
        }
    }
}
