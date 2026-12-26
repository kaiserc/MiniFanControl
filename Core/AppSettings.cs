using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;

namespace MiniFanControl
{
    public class AppSettings
    {
        public bool ShowCpuTray = true;
        public bool ShowGpuTray = true;
        public bool ShowOverlay = false;
        public bool LockOverlay = false;
        public bool RestoreAutoOnExit = true;
        public bool CloseToTray = false;
        public bool UseFahrenheit = false;
        public bool ShowSetupAssistant = true;
        public bool ShowDriverInstallPrompt = true;
        public bool ShownReadOnlyUpgradeNotice = false;
        public string LastSeenWhatsNewVersion = "";
        public bool SensorsTabDiscovered = false;
        public bool AllowLegacyWinRing0 = false;
        public bool SilentSleepStandby = true;
        public bool AutoPauseForAntiCheat = false;
        public bool AutoSwitchWorkloads = false;
        public bool EnableSlewRateLimiting = false;
        public int SlewRateUpPctPerSec = SafetyPolicy.DefaultSlewRateMaxUpPctPerSec;
        public int SlewRateDownPctPerSec = SafetyPolicy.DefaultSlewRateMaxDownPctPerSec;
        public bool SysIncludeDdrTemp = true;
        public bool ExcludeUsbStorage = true;
        public int ApuSoftMaxPct = 100;
        public int SysSoftMaxPct = 100;
        public string ApuAvoidBands = "";
        public string SysAvoidBands = "";
        public readonly int[] ExtraSoftMaxPct = new int[] { 100, 100, 100, 100 }; // Fan 3..6
        public readonly string[] ExtraAvoidBands = new string[] { "", "", "", "" }; // Fan 3..6
        public readonly FanThermalSource[] FanThermalSources = new FanThermalSource[6]; // Fan 1..6 (Auto = hardware default)
        public bool EnableSafetyTrayNotifications = true;
        public bool BasicDashboardMode = false;
        public readonly List<WorkloadRule> WorkloadRules = new List<WorkloadRule>();
        public bool AlwaysOnTop = false;
        public bool EnableGlobalHotkeys = true;
        public bool HasDualFans = true;
        public string ProfileOverrideId = "auto";
        public int RefreshIntervalMs = 1000;
        public ThemePreference ThemePref = ThemePreference.StandbyOled;
        public string ApuModeName = "Balanced";
        public string SysModeName = "Balanced";
        public readonly string[] ExtraModeNames = new string[] { null, null, null, null }; // Fan 3..6
        public int BiosPowerMode = -1; // -1 = follow profile/BIOS default, 0 = Balanced, 1 = Performance, 2 = Silent
        public string LegacyCustomName = null;

        public int SchemaVersion = SafetyPolicy.ConfigSchemaVersion;
        public AppLanguage? LoadedLanguage = null;
        public int? LoadedApuMinSpinPct = null;
        public int? LoadedSysMinSpinPct = null;
        public int? LoadedApuMaxRpm = null;
        public int? LoadedSysMaxRpm = null;
        public int[] LoadedExtraMinSpinPct = null;
        public int[] LoadedExtraMaxRpm = null;
        public string LoadedLastCalibratedDate = null;
        public bool LoadedFromBackup = false;
        public string LastSaveError { get; private set; }

        public readonly OsdOverlayConfig Osd = new OsdOverlayConfig();
        public readonly MqttConfig Mqtt = new MqttConfig();

        /// <summary>
        /// Explicitly applies parsed settings that affect process-wide singletons
        /// (Loc language, FanCurveProfile calibration bounds, and NativeInpOut legacy driver opt-in).
        /// </summary>
        public void ApplyGlobalSideEffects()
        {
            if (LoadedLanguage.HasValue)
            {
                Loc.SetLanguage(LoadedLanguage.Value);
            }
            NativeInpOut.AllowLegacyWinRing0Fallback = AllowLegacyWinRing0;
            SystemStorageMemorySensor.ExcludeUsbStorage = ExcludeUsbStorage;
            if (LoadedApuMinSpinPct.HasValue) FanCurveProfile.ApuMinSpinPct = LoadedApuMinSpinPct.Value;
            if (LoadedSysMinSpinPct.HasValue) FanCurveProfile.SysMinSpinPct = LoadedSysMinSpinPct.Value;
            if (LoadedApuMaxRpm.HasValue) FanCurveProfile.ApuMaxRpm = LoadedApuMaxRpm.Value;
            if (LoadedSysMaxRpm.HasValue) FanCurveProfile.SysMaxRpm = LoadedSysMaxRpm.Value;
            if (LoadedExtraMinSpinPct != null)
            {
                for (int i = 0; i < LoadedExtraMinSpinPct.Length && i < FanCurveProfile.ExtraMinSpinPct.Length; i++)
                    FanCurveProfile.SetMinSpinPct(3 + i, LoadedExtraMinSpinPct[i]);
            }
            if (LoadedExtraMaxRpm != null)
            {
                for (int i = 0; i < LoadedExtraMaxRpm.Length && i < FanCurveProfile.ExtraMaxRpm.Length; i++)
                    FanCurveProfile.SetMaxRpm(3 + i, LoadedExtraMaxRpm[i]);
            }
            if (LoadedLastCalibratedDate != null) FanCurveProfile.LastCalibratedDate = LoadedLastCalibratedDate;
        }

        public static string GetSettingsPath()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string primary = Path.Combine(baseDir, "minifancontrol.cfg");
            string legacy = Path.Combine(baseDir, "k12-settings.cfg");

            if (File.Exists(primary)) return primary;
            if (File.Exists(legacy)) return legacy;

            string sharedConfig = AppPaths.GetSharedServiceConfigPath(false);
            if (AppPaths.IsInstalledInProgramFiles() && File.Exists(sharedConfig))
                return sharedConfig;

            string appDataConfig = Path.Combine(AppPaths.GetAppDataDir(false), "minifancontrol.cfg");
            if (File.Exists(appDataConfig)) return appDataConfig;

            if (AppPaths.IsInstalledInProgramFiles())
            {
                return Path.Combine(AppPaths.GetAppDataDir(true), "minifancontrol.cfg");
            }

            return primary;
        }

        /// <summary>
        /// Resolves the canonical config file path shared between the interactive GUI and
        /// MiniFanControlService (running as LocalSystem). Portable installs share the local
        /// folder config; Program Files installs share %ProgramData%\MiniFanControl\minifancontrol.cfg.
        /// </summary>
        public static string ResolveServiceConfigPath(bool ensureDir = false)
        {
            if (AppPaths.IsInstalledInProgramFiles())
            {
                return AppPaths.GetSharedServiceConfigPath(ensureDir);
            }
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "minifancontrol.cfg");
        }

        /// <summary>
        /// Copies an existing user config atomically to the shared service config path when
        /// they differ (e.g. Program Files GUI config -> %ProgramData%\MiniFanControl\minifancontrol.cfg).
        /// </summary>
        public static bool SyncConfigToServicePath(string sourceConfigPath)
        {
            if (string.IsNullOrEmpty(sourceConfigPath) || !File.Exists(sourceConfigPath)) return false;
            try
            {
                string targetPath = ResolveServiceConfigPath(true);
                string srcFull = Path.GetFullPath(sourceConfigPath);
                string dstFull = Path.GetFullPath(targetPath);
                if (srcFull.Equals(dstFull, StringComparison.OrdinalIgnoreCase)) return true;
                string[] lines = File.ReadAllLines(srcFull);
                WriteAllLinesAtomic(dstFull, lines);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static CurvePoint[] ParsePointList(string str)
        {
            List<CurvePoint> pts = new List<CurvePoint>();
            if (string.IsNullOrEmpty(str)) return pts.ToArray();
            foreach (string tok in str.Split(';'))
            {
                string[] kv = tok.Split(':');
                int t, p;
                if (kv.Length == 2 &&
                    int.TryParse(kv[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out t) &&
                    int.TryParse(kv[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out p))
                {
                    pts.Add(new CurvePoint(
                        Math.Max(FanCurveCanvas.MIN_TEMP, Math.Min(FanCurveCanvas.MAX_TEMP, t)),
                        Math.Max(0, Math.Min(100, p))));
                }
            }
            return pts.ToArray();
        }

        public const int CUSTOM_PROFILE_SCHEMA_VERSION = 1;

        private static readonly HashSet<string> CustomProfileJsonAllowedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "schemaVersion", "name", "apu", "sys", "fan3", "fan4", "fan5", "fan6"
        };

        /// <summary>
        /// Serializes a custom fan curve profile into a strict versioned single-line JSON object.
        /// </summary>
        public static string SerializeCustomProfileJson(FanCurveProfile cp)
        {
            if (cp == null) return "";
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "{{\"schemaVersion\":{0},\"name\":\"{1}\",\"apu\":\"{2}\",\"sys\":\"{3}\"",
                CUSTOM_PROFILE_SCHEMA_VERSION,
                SimpleJson.Escape(cp.Name ?? "Custom"),
                SimpleJson.Escape(FormatPointList(cp.ApuPoints)),
                SimpleJson.Escape(FormatPointList(cp.SysPoints)));
            if (cp.ExtraPoints != null)
            {
                for (int ei = 0; ei < 4 && ei < cp.ExtraPoints.Length; ei++)
                {
                    if (cp.ExtraPoints[ei] != null && cp.ExtraPoints[ei].Length >= 2)
                    {
                        sb.AppendFormat(CultureInfo.InvariantCulture,
                            ",\"fan{0}\":\"{1}\"",
                            3 + ei,
                            SimpleJson.Escape(FormatPointList(cp.ExtraPoints[ei])));
                    }
                }
            }
            sb.Append('}');
            return sb.ToString();
        }

        /// <summary>
        /// Parses a strict versioned JSON custom fan curve profile (schemaVersion 1).
        /// Rejects unknown keys, nested structures, and unsupported schema versions fail-closed.
        /// </summary>
        public static bool TryParseCustomProfileJson(string json, out FanCurveProfile profile, out string error)
        {
            profile = null;
            error = null;
            Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!SimpleJson.ParseFlatObjectStrict(json, fields, CustomProfileJsonAllowedKeys, out error, stringsOnly: false))
                return false;

            string sv;
            int schemaNum = 1;
            if (!fields.TryGetValue("schemaVersion", out sv) ||
                !int.TryParse(sv, NumberStyles.Integer, CultureInfo.InvariantCulture, out schemaNum) ||
                schemaNum != CUSTOM_PROFILE_SCHEMA_VERSION)
            {
                error = "Unsupported or missing custom profile schemaVersion.";
                return false;
            }

            string name, apuRaw, sysRaw;
            if (!fields.TryGetValue("name", out name) || string.IsNullOrWhiteSpace(name))
            {
                error = "Missing custom profile name.";
                return false;
            }
            if (!fields.TryGetValue("apu", out apuRaw))
            {
                error = "Missing custom profile APU points.";
                return false;
            }
            CurvePoint[] apuPts = ParsePointList(apuRaw);
            if (apuPts.Length < 2)
            {
                error = "Custom profile requires at least 2 valid APU points.";
                return false;
            }
            CurvePoint[] sysPts = fields.TryGetValue("sys", out sysRaw) ? ParsePointList(sysRaw) : FanCurveProfile.ClonePoints(apuPts);
            if (sysPts.Length < 2) sysPts = FanCurveProfile.ClonePoints(apuPts);

            profile = new FanCurveProfile(name.Trim(), false, -1, apuPts, sysPts);
            for (int ei = 0; ei < 4; ei++)
            {
                string extraRaw;
                if (fields.TryGetValue("fan" + (3 + ei).ToString(CultureInfo.InvariantCulture), out extraRaw))
                {
                    CurvePoint[] extraPts = ParsePointList(extraRaw);
                    if (extraPts.Length >= 2)
                        profile.SetPointsForFan(3 + ei, extraPts);
                }
            }
            return true;
        }

        public static string FormatPointList(CurvePoint[] pts)
        {
            List<string> list = new List<string>();
            if (pts != null)
            {
                foreach (CurvePoint pt in pts)
                    list.Add(string.Format(CultureInfo.InvariantCulture, "{0}:{1}", pt.Temp, pt.Pct));
            }
            return string.Join(";", list.ToArray());
        }

        public static bool TryParseHexOrDecByte(string s, out byte val)
        {
            val = 0;
            if (string.IsNullOrEmpty(s)) return false;
            s = s.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return byte.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out val);
            return byte.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out val);
        }

        private static bool ParseBool(string v)
        {
            return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        public void Load(SystemHardwareInfo sysInfo, HardwareBackend hw, List<FanCurveProfile> customProfiles)
        {
            LoadFromPath(GetSettingsPath(), sysInfo, hw, customProfiles, true);
        }

        public void Load(SystemHardwareInfo sysInfo, HardwareBackend hw, List<FanCurveProfile> customProfiles, bool applyGlobalSideEffects)
        {
            LoadFromPath(GetSettingsPath(), sysInfo, hw, customProfiles, applyGlobalSideEffects);
        }

        public void LoadFromPath(string path, SystemHardwareInfo sysInfo, HardwareBackend hw, List<FanCurveProfile> customProfiles)
        {
            LoadFromPath(path, sysInfo, hw, customProfiles, true);
        }

        private static bool IsCorruptConfigContent(string[] lines)
        {
            if (lines == null || lines.Length == 0) return true;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i] != null && lines[i].IndexOf('\0') >= 0)
                    return true;
            }
            return false;
        }

        public FanThermalSource GetFanThermalSource(int fanId)
        {
            int idx = fanId - 1;
            return (idx >= 0 && idx < FanThermalSources.Length) ? FanThermalSources[idx] : FanThermalSource.Auto;
        }

        public void SetFanThermalSource(int fanId, FanThermalSource src)
        {
            int idx = fanId - 1;
            if (idx >= 0 && idx < FanThermalSources.Length)
                FanThermalSources[idx] = src;
        }

        private void CopyParsedStateFrom(AppSettings src)
        {
            if (src == null) return;
            FieldInfo[] fields = typeof(AppSettings).GetFields(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo f = fields[i];
                if (f.IsInitOnly || f.IsLiteral) continue;
                f.SetValue(this, f.GetValue(src));
            }
            WorkloadRules.Clear();
            WorkloadRules.AddRange(src.WorkloadRules);
            for (int ei = 0; ei < ExtraSoftMaxPct.Length && ei < src.ExtraSoftMaxPct.Length; ei++)
                ExtraSoftMaxPct[ei] = src.ExtraSoftMaxPct[ei];
            for (int ei = 0; ei < ExtraAvoidBands.Length && ei < src.ExtraAvoidBands.Length; ei++)
                ExtraAvoidBands[ei] = src.ExtraAvoidBands[ei] ?? "";
            for (int ei = 0; ei < ExtraModeNames.Length && ei < src.ExtraModeNames.Length; ei++)
                ExtraModeNames[ei] = src.ExtraModeNames[ei];
            for (int fi = 0; fi < FanThermalSources.Length && fi < src.FanThermalSources.Length; fi++)
                FanThermalSources[fi] = src.FanThermalSources[fi];

            FieldInfo[] osdFields = typeof(OsdOverlayConfig).GetFields(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < osdFields.Length; i++)
            {
                FieldInfo f = osdFields[i];
                if (f.IsInitOnly || f.IsLiteral) continue;
                f.SetValue(Osd, f.GetValue(src.Osd));
            }
            Mqtt.CopyFrom(src.Mqtt);
        }

        public void LoadFromPath(string path, SystemHardwareInfo sysInfo, HardwareBackend hw, List<FanCurveProfile> customProfiles, bool applyGlobalSideEffects)
        {
            LoadedFromBackup = false;
            try
            {
                if (string.IsNullOrEmpty(path)) return;

                DeviceProfile origHwProfile = (hw != null) ? hw.Profile : null;
                HardwareBackend.EcAccessMethod origHwMethod = (hw != null) ? hw.AccessMethod : HardwareBackend.EcAccessMethod.PortIo62;
                DeviceProfile origSysProfile = (sysInfo != null) ? sysInfo.MatchedProfile : null;

                bool primaryUsable = false;
                if (File.Exists(path))
                {
                    string trustErr;
                    if (IsInSharedProgramData(path) && !AppPaths.IsFileTrustedForSharedProgramData(path, out trustErr))
                    {
                        WatchdogSupervisor.LogWatchdogEvent("[SECURITY] Refused to load untrusted shared ProgramData config '" + path + "': " + (trustErr ?? "untrusted owner/ACL"));
                    }
                    else
                    {
                        try
                        {
                            string[] lines = File.ReadAllLines(path);
                            AppSettings staged = new AppSettings();
                            List<FanCurveProfile> stagedCustoms = new List<FanCurveProfile>();
                            if (!IsCorruptConfigContent(lines) && staged.TryParseLines(lines, sysInfo, hw, stagedCustoms))
                            {
                                CopyParsedStateFrom(staged);
                                if (customProfiles != null && stagedCustoms.Count > 0)
                                {
                                    MergeStagedCustomProfiles(customProfiles, stagedCustoms);
                                }
                                primaryUsable = true;
                            }
                        }
                        catch (Exception ex)
                        {
                            WatchdogSupervisor.LogWatchdogEvent("Primary settings read failed: " + ex.Message);
                            primaryUsable = false;
                        }
                    }
                }

                if (!primaryUsable)
                {
                    // Restore pre-parse hardware/sysInfo profile references so partial primary parse never mixes with .bak
                    if (hw != null)
                    {
                        hw.Profile = origHwProfile;
                        hw.AccessMethod = origHwMethod;
                    }
                    if (sysInfo != null)
                    {
                        sysInfo.MatchedProfile = origSysProfile;
                    }

                    string bakPath = path + ".bak";
                    if (File.Exists(bakPath))
                    {
                        string bakTrustErr;
                        if (IsInSharedProgramData(bakPath) && !AppPaths.IsFileTrustedForSharedProgramData(bakPath, out bakTrustErr))
                        {
                            WatchdogSupervisor.LogWatchdogEvent("[SECURITY] Refused to load untrusted shared ProgramData backup config '" + bakPath + "': " + (bakTrustErr ?? "untrusted owner/ACL"));
                        }
                        else
                        {
                            try
                            {
                                string[] bakLines = File.ReadAllLines(bakPath);
                                AppSettings bakStaged = new AppSettings();
                                List<FanCurveProfile> bakCustoms = new List<FanCurveProfile>();
                                if (!IsCorruptConfigContent(bakLines) && bakStaged.TryParseLines(bakLines, sysInfo, hw, bakCustoms))
                                {
                                    CopyParsedStateFrom(bakStaged);
                                    if (customProfiles != null && bakCustoms.Count > 0)
                                    {
                                        MergeStagedCustomProfiles(customProfiles, bakCustoms);
                                    }
                                    LoadedFromBackup = true;
                                    WatchdogSupervisor.LogWatchdogEvent("Primary config missing or corrupt; recovered settings from backup: " + bakPath);
                                }
                                else
                                {
                                    if (hw != null) { hw.Profile = origHwProfile; hw.AccessMethod = origHwMethod; }
                                    if (sysInfo != null) { sysInfo.MatchedProfile = origSysProfile; }
                                }
                            }
                            catch (Exception bakEx)
                            {
                                if (hw != null) { hw.Profile = origHwProfile; hw.AccessMethod = origHwMethod; }
                                if (sysInfo != null) { sysInfo.MatchedProfile = origSysProfile; }
                                WatchdogSupervisor.LogWatchdogEvent("Backup settings read failed: " + bakEx.Message);
                            }
                        }
                    }
                }

                if (applyGlobalSideEffects)
                {
                    ApplyGlobalSideEffects();
                }
            }
            catch (Exception ex)
            {
                WatchdogSupervisor.LogWatchdogEvent("LoadSettings failed: " + ex.Message);
            }
        }

        private static void MergeStagedCustomProfiles(List<FanCurveProfile> dest, List<FanCurveProfile> staged)
        {
            for (int i = 0; i < staged.Count; i++)
            {
                FanCurveProfile cp = staged[i];
                int existingIdx = dest.FindIndex(p => p.Name.Equals(cp.Name, StringComparison.OrdinalIgnoreCase));
                if (existingIdx >= 0) dest[existingIdx] = cp;
                else dest.Add(cp);
            }
        }

        internal bool TryParseLines(string[] lines, SystemHardwareInfo sysInfo, HardwareBackend hw, List<FanCurveProfile> customProfiles)
        {
            if (lines == null || lines.Length == 0) return false;

            LegacyCustomName = null;
            ApuModeName = null;
            SysModeName = null;
            for (int ei = 0; ei < ExtraModeNames.Length; ei++) ExtraModeNames[ei] = null;
            for (int fi = 0; fi < FanThermalSources.Length; fi++) FanThermalSources[fi] = FanThermalSource.Auto;
            LoadedLanguage = null;
            LoadedApuMinSpinPct = null;
            LoadedSysMinSpinPct = null;
            LoadedApuMaxRpm = null;
            LoadedSysMaxRpm = null;
            LoadedLastCalibratedDate = null;

            DeviceProfile prof = sysInfo != null ? sysInfo.MatchedProfile : (hw != null && hw.Profile != null ? hw.Profile : DeviceProfile.KnownProfiles[0]);
            bool profCloned = false;
            Action ensureClonedProfile = delegate
            {
                if (!profCloned && prof != null)
                {
                    prof = prof.CloneForRegisterOverride();
                    profCloned = true;
                    if (sysInfo != null) sysInfo.MatchedProfile = prof;
                    if (hw != null) hw.Profile = prof;
                }
            };

            int validEntries = 0;

            foreach (string rawLine in lines)
            {
                if (rawLine == null) continue;
                string line = rawLine.Trim();
                if (string.IsNullOrEmpty(line)) continue;

                if (line.StartsWith("CustomProfileJson=", StringComparison.OrdinalIgnoreCase))
                {
                    string payload = line.Substring("CustomProfileJson=".Length).Trim();
                    FanCurveProfile jsonProf;
                    string jsonErr;
                    if (TryParseCustomProfileJson(payload, out jsonProf, out jsonErr))
                    {
                        validEntries++;
                        if (customProfiles != null)
                            CurveProfileCatalog.UpsertCustomProfile(customProfiles, jsonProf);
                    }
                    else if (!string.IsNullOrEmpty(jsonErr))
                    {
                        WatchdogSupervisor.LogWatchdogEvent("Ignored invalid CustomProfileJson entry: " + jsonErr);
                    }
                    continue;
                }

                if (line.StartsWith("CustomProfile=", StringComparison.OrdinalIgnoreCase))
                {
                    string payload = line.Substring("CustomProfile=".Length);
                    string[] segments = payload.Split('|');
                    if (segments.Length >= 2)
                    {
                        string name = segments[0].Trim();
                        CurvePoint[] apuPts = ParsePointList(segments[1]);
                        CurvePoint[] sysPts = segments.Length >= 3 ? ParsePointList(segments[2]) : FanCurveProfile.ClonePoints(apuPts);
                        if (!string.IsNullOrEmpty(name) && apuPts.Length >= 2)
                        {
                            validEntries++;
                            if (customProfiles != null)
                            {
                                if (sysPts.Length < 2) sysPts = FanCurveProfile.ClonePoints(apuPts);
                                FanCurveProfile loadedProf = new FanCurveProfile(name, false, -1, apuPts, sysPts);
                                CurveProfileCatalog.UpsertCustomProfile(customProfiles, loadedProf);
                            }
                        }
                    }
                    continue;
                }

                int eqIdx = line.IndexOf('=');
                if (eqIdx <= 0) continue;
                string k = line.Substring(0, eqIdx).Trim();
                string v = line.Substring(eqIdx + 1).Trim();
                if (string.IsNullOrEmpty(k)) continue;

                if (Osd.TryParseSetting(k, v)) { validEntries++; continue; }
                if (Mqtt.TryParseSetting(k, v)) { validEntries++; continue; }

                byte regByte;
                int intVal;
                if (k == "ConfigSchemaVersion" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out intVal)) { SchemaVersion = intVal; validEntries++; }
                else if (k == "ShowCpuTray") { ShowCpuTray = ParseBool(v); validEntries++; }
                else if (k == "ShowGpuTray") { ShowGpuTray = ParseBool(v); validEntries++; }
                else if (k == "ShowOverlay") { ShowOverlay = ParseBool(v); validEntries++; }
                else if (k == "LockOverlay") { LockOverlay = ParseBool(v); validEntries++; }
                else if (k == "Language")
                {
                    try
                    {
                        AppLanguage parsedLang = (AppLanguage)Enum.Parse(typeof(AppLanguage), v, true);
                        LoadedLanguage = parsedLang;
                        validEntries++;
                    }
                    catch (Exception ex)
                    {
                        WatchdogSupervisor.LogWatchdogEvent("Invalid Language setting '" + v + "': " + ex.Message);
                    }
                }
                else if (k == "RestoreAutoOnExit") { RestoreAutoOnExit = ParseBool(v); validEntries++; }
                else if (k == "CloseToTray") { CloseToTray = ParseBool(v); validEntries++; }
                else if (k == "UseFahrenheit") { UseFahrenheit = ParseBool(v); validEntries++; }
                else if (k == "SilentSleepStandby") { SilentSleepStandby = ParseBool(v); validEntries++; }
                else if (k == "AutoPauseForAntiCheat") { AutoPauseForAntiCheat = ParseBool(v); validEntries++; }
                else if (k == "AutoSwitchWorkloads") { AutoSwitchWorkloads = ParseBool(v); validEntries++; }
                else if (k == "EnableSlewRateLimiting") { EnableSlewRateLimiting = ParseBool(v); validEntries++; }
                else if (k == "SlewRateUpPctPerSec" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out intVal)) { SlewRateUpPctPerSec = Math.Max(3, Math.Min(50, intVal)); validEntries++; }
                else if (k == "SlewRateDownPctPerSec" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out intVal)) { SlewRateDownPctPerSec = Math.Max(2, Math.Min(50, intVal)); validEntries++; }
                else if (k == "SysIncludeDdrTemp") { SysIncludeDdrTemp = ParseBool(v); validEntries++; }
                else if (k == "ExcludeUsbStorage") { ExcludeUsbStorage = ParseBool(v); validEntries++; }
                else if (k == "ApuSoftMaxPct" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out intVal)) { ApuSoftMaxPct = Math.Max(30, Math.Min(100, intVal)); validEntries++; }
                else if (k == "SysSoftMaxPct" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out intVal)) { SysSoftMaxPct = Math.Max(30, Math.Min(100, intVal)); validEntries++; }
                else if (k == "ApuAvoidBands") { ApuAvoidBands = FanControllerService.FormatAvoidBands(FanControllerService.ParseAvoidBands(v)); validEntries++; }
                else if (k == "SysAvoidBands") { SysAvoidBands = FanControllerService.FormatAvoidBands(FanControllerService.ParseAvoidBands(v)); validEntries++; }
                else if (k.Length == 14 && k.StartsWith("Fan", StringComparison.Ordinal) && k.EndsWith("SoftMaxPct", StringComparison.Ordinal) && k[3] >= '3' && k[3] <= '6' && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out intVal))
                {
                    ExtraSoftMaxPct[k[3] - '3'] = Math.Max(30, Math.Min(100, intVal));
                    validEntries++;
                }
                else if (k.Length == 14 && k.StartsWith("Fan", StringComparison.Ordinal) && k.EndsWith("AvoidBands", StringComparison.Ordinal) && k[3] >= '3' && k[3] <= '6')
                {
                    ExtraAvoidBands[k[3] - '3'] = FanControllerService.FormatAvoidBands(FanControllerService.ParseAvoidBands(v));
                    validEntries++;
                }
                else if (k.Length == 17 && k.StartsWith("Fan", StringComparison.Ordinal) && k.EndsWith("ThermalSource", StringComparison.Ordinal) && k[3] >= '1' && k[3] <= '6')
                {
                    FanThermalSource parsedSrc;
                    if (Enum.TryParse<FanThermalSource>(v, true, out parsedSrc) && Enum.IsDefined(typeof(FanThermalSource), parsedSrc))
                    {
                        FanThermalSources[k[3] - '1'] = parsedSrc;
                        validEntries++;
                    }
                }
                else if (k == "EnableSafetyTrayNotifications") { EnableSafetyTrayNotifications = ParseBool(v); validEntries++; }
                else if (k == "BasicDashboardMode") { BasicDashboardMode = ParseBool(v); validEntries++; }
                else if (k == "WorkloadRule")
                {
                    WorkloadRule rule = WorkloadRule.Parse(v);
                    if (rule != null)
                    {
                        validEntries++;
                        int dupIdx = -1;
                        for (int ri = 0; ri < WorkloadRules.Count; ri++)
                        {
                            if (WorkloadRules[ri].ProcessPattern.Equals(rule.ProcessPattern, StringComparison.OrdinalIgnoreCase))
                            {
                                dupIdx = ri;
                                break;
                            }
                        }
                        if (dupIdx >= 0) WorkloadRules[dupIdx] = rule;
                        else WorkloadRules.Add(rule);
                    }
                }
                else if (k == "AlwaysOnTop") { AlwaysOnTop = ParseBool(v); validEntries++; }
                else if (k == "EnableHotkeys") { EnableGlobalHotkeys = ParseBool(v); validEntries++; }
                else if (k == "HasDualFans") { HasDualFans = ParseBool(v); validEntries++; }
                else if (k == "ShowSetupAssistant") { ShowSetupAssistant = ParseBool(v); validEntries++; }
                else if (k == "ShowDriverInstallPrompt") { ShowDriverInstallPrompt = ParseBool(v); validEntries++; }
                else if (k == "ShownReadOnlyUpgradeNotice") { ShownReadOnlyUpgradeNotice = ParseBool(v); validEntries++; }
                else if (k == "LastSeenWhatsNewVersion")
                {
                    string cleanVer = (v ?? "").Trim();
                    if (cleanVer.Length > 24) cleanVer = cleanVer.Substring(0, 24);
                    LastSeenWhatsNewVersion = cleanVer;
                    validEntries++;
                }
                else if (k == "SensorsTabDiscovered") { SensorsTabDiscovered = ParseBool(v); validEntries++; }
                else if (k == "AllowLegacyWinRing0")
                {
                    AllowLegacyWinRing0 = ParseBool(v);
                    validEntries++;
                }
                else if (k == "HardwareProfile" || k == "ProfileId")
                {
                    ProfileOverrideId = v;
                    validEntries++;
                    if (!v.Equals("auto", StringComparison.OrdinalIgnoreCase))
                    {
                        DeviceProfile explicitProf = DeviceProfile.FindProfile(v);
                        if (explicitProf != null)
                        {
                            if (profCloned && prof != null) prof.FreezeRegisterMap();
                            prof = explicitProf;
                            profCloned = false;
                            if (sysInfo != null) sysInfo.MatchedProfile = explicitProf;
                            if (hw != null) hw.Profile = explicitProf;
                        }
                    }
                }
                else if (k == "RefreshIntervalMs" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out intVal)) { RefreshIntervalMs = Math.Max(100, Math.Min(10000, intVal)); validEntries++; }
                else if (k == "ApuMinSpinPct" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out intVal)) { LoadedApuMinSpinPct = Math.Max(FanCurveProfile.MIN_CALIBRATED_FLOOR_PCT, Math.Min(45, intVal)); validEntries++; }
                else if (k == "SysMinSpinPct" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out intVal)) { LoadedSysMinSpinPct = Math.Max(FanCurveProfile.MIN_CALIBRATED_FLOOR_PCT, Math.Min(45, intVal)); validEntries++; }
                else if (k == "ApuMaxRpm" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out intVal)) { LoadedApuMaxRpm = Math.Max(500, Math.Min(6000, intVal)); validEntries++; }
                else if (k == "SysMaxRpm" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out intVal)) { LoadedSysMaxRpm = Math.Max(0, Math.Min(6000, intVal)); validEntries++; }
                else if (k == "ExtraFanMinSpinPct")
                {
                    string[] parts = v.Split(',');
                    int[] arr = new int[Math.Min(4, parts.Length)];
                    for (int pi = 0; pi < arr.Length; pi++)
                    {
                        int pv;
                        arr[pi] = (int.TryParse(parts[pi].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out pv))
                            ? Math.Max(FanCurveProfile.MIN_CALIBRATED_FLOOR_PCT, Math.Min(50, pv)) : 30;
                    }
                    if (arr.Length > 0) { LoadedExtraMinSpinPct = arr; validEntries++; }
                }
                else if (k == "ExtraFanMaxRpm")
                {
                    string[] parts = v.Split(',');
                    int[] arr = new int[Math.Min(4, parts.Length)];
                    for (int pi = 0; pi < arr.Length; pi++)
                    {
                        int pv;
                        arr[pi] = (int.TryParse(parts[pi].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out pv))
                            ? Math.Max(0, Math.Min(15000, pv)) : 2100;
                    }
                    if (arr.Length > 0) { LoadedExtraMaxRpm = arr; validEntries++; }
                }
                else if (k == "LastCalibratedDate") { LoadedLastCalibratedDate = v; validEntries++; }
                else if (k == "Theme" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out intVal) && intVal >= 0 && intVal <= 6)
                {
                    ThemePref = (ThemePreference)intVal;
                    validEntries++;
                }
                else if (k == "ActiveCustom") { LegacyCustomName = v; validEntries++; }
                else if (k == "ApuMode") { ApuModeName = v; validEntries++; }
                else if (k == "SysMode") { SysModeName = v; validEntries++; }
                else if (k.Length == 8 && k.StartsWith("Fan", StringComparison.Ordinal) && k.EndsWith("Mode", StringComparison.Ordinal) && k[3] >= '3' && k[3] <= '6')
                {
                    ExtraModeNames[k[3] - '3'] = v;
                    validEntries++;
                }
                else if (k == "BiosPowerMode" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out intVal) && intVal >= -1 && intVal <= 2) { BiosPowerMode = intVal; validEntries++; }
                else if (k == "RegModeStatus" && TryParseHexOrDecByte(v, out regByte)) { ensureClonedProfile(); prof.RegModeStatus = regByte; validEntries++; }
                else if (k == "RegModeCmd" && TryParseHexOrDecByte(v, out regByte)) { ensureClonedProfile(); prof.RegModeCmd = regByte; validEntries++; }
                else if (k == "RegFan1Ctrl" && TryParseHexOrDecByte(v, out regByte)) { ensureClonedProfile(); prof.RegFan1Ctrl = regByte; validEntries++; }
                else if (k == "RegFan2Ctrl" && TryParseHexOrDecByte(v, out regByte)) { ensureClonedProfile(); prof.RegFan2Ctrl = regByte; validEntries++; }
                else if (k == "RegFan1Hi" && TryParseHexOrDecByte(v, out regByte)) { ensureClonedProfile(); prof.RegFan1Hi = regByte; validEntries++; }
                else if (k == "RegFan1Lo" && TryParseHexOrDecByte(v, out regByte)) { ensureClonedProfile(); prof.RegFan1Lo = regByte; validEntries++; }
                else if (k == "RegFan2Hi" && TryParseHexOrDecByte(v, out regByte)) { ensureClonedProfile(); prof.RegFan2Hi = regByte; validEntries++; }
                else if (k == "RegFan2Lo" && TryParseHexOrDecByte(v, out regByte)) { ensureClonedProfile(); prof.RegFan2Lo = regByte; validEntries++; }
                else if (k == "RegCpuTemp" && TryParseHexOrDecByte(v, out regByte)) { ensureClonedProfile(); prof.RegCpuTemp = regByte; validEntries++; }
                else if (k == "RegGpuTemp" && TryParseHexOrDecByte(v, out regByte)) { ensureClonedProfile(); prof.RegGpuTemp = regByte; validEntries++; }
                else if ((k == "EcAccess" || k == "AccessMethod") && hw != null)
                {
                    if (v.Equals("PortIo", StringComparison.OrdinalIgnoreCase) || v.Equals("Port", StringComparison.OrdinalIgnoreCase) || v.Equals("0x62", StringComparison.OrdinalIgnoreCase))
                    { hw.AccessMethod = HardwareBackend.EcAccessMethod.PortIo62; validEntries++; }
                    else if (v.Equals("PortIo6C", StringComparison.OrdinalIgnoreCase) || v.Equals("0x6C", StringComparison.OrdinalIgnoreCase))
                    { hw.AccessMethod = HardwareBackend.EcAccessMethod.PortIo6C; validEntries++; }
                    else if (v.Equals("Mmio", StringComparison.OrdinalIgnoreCase))
                    { hw.AccessMethod = HardwareBackend.EcAccessMethod.Mmio; validEntries++; }
                }
            }
            if (profCloned && prof != null)
            {
                prof.FreezeRegisterMap();
            }
            return validEntries > 0;
        }

        private static bool ContainsProtectedSecret(string[] lines)
        {
            if (lines == null) return false;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i] != null && lines[i].StartsWith("MqttPasswordEnc=", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>Optional test-only seam to simulate paths inside %ProgramData%\MiniFanControl deterministically.</summary>
        internal static Func<string, bool> TestIsInSharedProgramDataOverride = null;

        internal static bool IsInSharedProgramData(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (TestIsInSharedProgramDataOverride != null) return TestIsInSharedProgramDataOverride(path);
            try
            {
                string progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
                if (string.IsNullOrEmpty(progData)) return false;
                string full = Path.GetFullPath(path);
                string pdFull = Path.GetFullPath(progData);
                return full.StartsWith(pdFull, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        /// <summary>Optional test-only seam to simulate NTFS ACL hardening failure deterministically.</summary>
        internal static Func<string, bool> TestAclHardenerOverride = null;

        /// <summary>
        /// Restricts NTFS file permissions on config files containing DPAPI secrets or stored in
        /// %ProgramData%\MiniFanControl so non-admin local users cannot read encrypted MQTT credentials.
        /// Grants access strictly to LocalSystem, Built-in Administrators, and the creating user.
        /// Note: under over-the-shoulder UAC (standard user elevating via separate admin credentials),
        /// the creating-user ACE belongs to the elevated admin SID; because MiniFanControl hardware
        /// control runs elevated, this remains readable by both the elevated GUI and LocalSystem service.
        /// </summary>
        internal static bool TryHardenConfigFileAcl(string filePath)
        {
            string err;
            return TryHardenConfigFileAcl(filePath, out err);
        }

        internal static bool TryHardenConfigFileAcl(string filePath, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                error = "File not found.";
                return false;
            }
            if (TestAclHardenerOverride != null)
            {
                bool simulatedOk = TestAclHardenerOverride(filePath);
                if (!simulatedOk) error = "Simulated NTFS ACL hardening failure.";
                return simulatedOk;
            }
            try
            {
                SecurityIdentifier sysSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
                SecurityIdentifier adminSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
                string sddl = "D:P(A;;FA;;;SY)(A;;FA;;;BA)";
                try
                {
                    WindowsIdentity cur = WindowsIdentity.GetCurrent();
                    if (cur != null && cur.User != null && !cur.User.Equals(sysSid) && !cur.User.Equals(adminSid))
                    {
                        sddl += "(A;;FA;;;" + cur.User.Value + ")";
                    }
                }
                catch { }

                FileSecurity sec = new FileSecurity();
                sec.SetSecurityDescriptorSddlForm(sddl, AccessControlSections.Access);

#if NET8_0_OR_GREATER
                FileSystemAclExtensions.SetAccessControl(new FileInfo(filePath), sec);
#else
                File.SetAccessControl(filePath, sec);
#endif
                // For shared %ProgramData% files, ensure owner is SYSTEM or Built-in Administrators so
                // ownership verification passes even on hosts where Admin default-owner GPO is Object Creator.
                if (IsInSharedProgramData(filePath))
                {
                    try
                    {
                        WindowsIdentity curId = WindowsIdentity.GetCurrent();
                        bool isSystem = (curId != null && curId.User != null && curId.User.Equals(sysSid));
                        if (!isSystem)
                        {
                            FileSecurity ownerSec = new FileSecurity();
                            ownerSec.SetOwner(adminSid);
#if NET8_0_OR_GREATER
                            FileSystemAclExtensions.SetAccessControl(new FileInfo(filePath), ownerSec);
#else
                            File.SetAccessControl(filePath, ownerSec);
#endif
                        }
                    }
                    catch { }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        public static void WriteAllLinesAtomic(string path, string[] lines)
        {
            string dir = Path.GetDirectoryName(path);
            bool inSharedProgramData = IsInSharedProgramData(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            if (inSharedProgramData && !string.IsNullOrEmpty(dir))
            {
                string dirErr;
                if (!AppPaths.TryHardenSharedDirectoryAcl(dir, out dirErr))
                {
                    string msg = "Failed to restrict NTFS ACL on shared ProgramData directory '" + dir + "': " + (dirErr ?? "unknown error");
                    WatchdogSupervisor.LogWatchdogEvent("[SECURITY] " + msg);
                    throw new UnauthorizedAccessException("Refused to write shared ProgramData file without restricted directory NTFS ACLs (" + (dirErr ?? "unknown error") + ").");
                }
            }
            bool hasSecret = ContainsProtectedSecret(lines);
            bool shouldHardenAcl = hasSecret || inSharedProgramData;
            string tmpPath = path + "." + Path.GetRandomFileName() + ".tmp";
            string bakPath = path + ".bak";
            File.WriteAllLines(tmpPath, lines);
            if (shouldHardenAcl)
            {
                string aclErr;
                if (!TryHardenConfigFileAcl(tmpPath, out aclErr))
                {
                    string msg = "Failed to restrict NTFS ACL on config file '" + path + "': " + (aclErr ?? "unknown error");
                    WatchdogSupervisor.LogWatchdogEvent("[SECURITY] " + msg);
                    try { File.Delete(tmpPath); } catch { }
                    throw new UnauthorizedAccessException("Refused to save protected config without restricted NTFS ACLs (" + (aclErr ?? "unknown error") + ").");
                }
            }
            if (File.Exists(path))
            {
                try
                {
                    File.Replace(tmpPath, path, bakPath, true);
                }
                catch
                {
                    File.Copy(tmpPath, path, true);
                    try { File.Delete(tmpPath); } catch { }
                }
            }
            else
            {
                File.Move(tmpPath, path);
            }
            if (shouldHardenAcl)
            {
                string finalErr;
                if (!TryHardenConfigFileAcl(path, out finalErr))
                {
                    string msg = "Failed to restrict NTFS ACL on saved config '" + path + "': " + (finalErr ?? "unknown error");
                    WatchdogSupervisor.LogWatchdogEvent("[SECURITY] " + msg);
                    throw new UnauthorizedAccessException("Saved config could not be secured with restricted NTFS ACLs (" + (finalErr ?? "unknown error") + ").");
                }
                if (File.Exists(bakPath))
                {
                    string bakErr;
                    if (!TryHardenConfigFileAcl(bakPath, out bakErr))
                    {
                        WatchdogSupervisor.LogWatchdogEvent("[SECURITY] Failed to restrict NTFS ACL on backup config '" + bakPath + "': " + (bakErr ?? "unknown error"));
                    }
                }
            }
        }

        public void Save(FanCurveProfile apuProfile, FanCurveProfile sysProfile, List<FanCurveProfile> customProfiles)
        {
            string err;
            TrySave(apuProfile, sysProfile, customProfiles, out err);
        }

        public bool TrySave(FanCurveProfile apuProfile, FanCurveProfile sysProfile, List<FanCurveProfile> customProfiles, out string error)
        {
            error = null;
            LastSaveError = null;
            try
            {
                List<string> lines = new List<string>();
                lines.Add("ConfigSchemaVersion=" + SafetyPolicy.ConfigSchemaVersion.ToString(CultureInfo.InvariantCulture));
                lines.Add("ShowCpuTray=" + (ShowCpuTray ? "1" : "0"));
                lines.Add("ShowGpuTray=" + (ShowGpuTray ? "1" : "0"));
                lines.Add("ShowOverlay=" + (ShowOverlay ? "1" : "0"));
                lines.Add("LockOverlay=" + (LockOverlay ? "1" : "0"));
                Osd.AppendSettings(lines);
                Mqtt.AppendSettings(lines);
                lines.Add("RestoreAutoOnExit=" + (RestoreAutoOnExit ? "1" : "0"));
                lines.Add("CloseToTray=" + (CloseToTray ? "1" : "0"));
                lines.Add("UseFahrenheit=" + (UseFahrenheit ? "1" : "0"));
                lines.Add("ShowSetupAssistant=" + (ShowSetupAssistant ? "1" : "0"));
                lines.Add("ShowDriverInstallPrompt=" + (ShowDriverInstallPrompt ? "1" : "0"));
                if (ShownReadOnlyUpgradeNotice) lines.Add("ShownReadOnlyUpgradeNotice=1");
                if (!string.IsNullOrEmpty(LastSeenWhatsNewVersion)) lines.Add("LastSeenWhatsNewVersion=" + LastSeenWhatsNewVersion);
                if (SensorsTabDiscovered) lines.Add("SensorsTabDiscovered=1");
                if (AllowLegacyWinRing0) lines.Add("AllowLegacyWinRing0=1");
                lines.Add("SilentSleepStandby=" + (SilentSleepStandby ? "1" : "0"));
                lines.Add("AutoPauseForAntiCheat=" + (AutoPauseForAntiCheat ? "1" : "0"));
                lines.Add("AutoSwitchWorkloads=" + (AutoSwitchWorkloads ? "1" : "0"));
                lines.Add("EnableSlewRateLimiting=" + (EnableSlewRateLimiting ? "1" : "0"));
                lines.Add("SlewRateUpPctPerSec=" + SlewRateUpPctPerSec.ToString(CultureInfo.InvariantCulture));
                lines.Add("SlewRateDownPctPerSec=" + SlewRateDownPctPerSec.ToString(CultureInfo.InvariantCulture));
                lines.Add("SysIncludeDdrTemp=" + (SysIncludeDdrTemp ? "1" : "0"));
                lines.Add("ExcludeUsbStorage=" + (ExcludeUsbStorage ? "1" : "0"));
                if (ApuSoftMaxPct < 100) lines.Add("ApuSoftMaxPct=" + ApuSoftMaxPct.ToString(CultureInfo.InvariantCulture));
                if (SysSoftMaxPct < 100) lines.Add("SysSoftMaxPct=" + SysSoftMaxPct.ToString(CultureInfo.InvariantCulture));
                if (!string.IsNullOrEmpty(ApuAvoidBands)) lines.Add("ApuAvoidBands=" + ApuAvoidBands);
                if (!string.IsNullOrEmpty(SysAvoidBands)) lines.Add("SysAvoidBands=" + SysAvoidBands);
                for (int ei = 0; ei < ExtraSoftMaxPct.Length; ei++)
                {
                    int fanId = 3 + ei;
                    if (ExtraSoftMaxPct[ei] >= 30 && ExtraSoftMaxPct[ei] < 100)
                        lines.Add(string.Format(CultureInfo.InvariantCulture, "Fan{0}SoftMaxPct={1}", fanId, ExtraSoftMaxPct[ei]));
                    if (!string.IsNullOrEmpty(ExtraAvoidBands[ei]))
                        lines.Add(string.Format(CultureInfo.InvariantCulture, "Fan{0}AvoidBands={1}", fanId, ExtraAvoidBands[ei]));
                }
                for (int fi = 0; fi < FanThermalSources.Length; fi++)
                {
                    if (FanThermalSources[fi] != FanThermalSource.Auto)
                        lines.Add(string.Format(CultureInfo.InvariantCulture, "Fan{0}ThermalSource={1}", fi + 1, FanThermalSources[fi].ToString()));
                }
                lines.Add("EnableSafetyTrayNotifications=" + (EnableSafetyTrayNotifications ? "1" : "0"));
                lines.Add("BasicDashboardMode=" + (BasicDashboardMode ? "1" : "0"));
                for (int ri = 0; ri < WorkloadRules.Count; ri++)
                {
                    if (WorkloadRules[ri] != null && !string.IsNullOrWhiteSpace(WorkloadRules[ri].ProcessPattern))
                        lines.Add("WorkloadRule=" + WorkloadRules[ri].Serialize());
                }
                lines.Add("AlwaysOnTop=" + (AlwaysOnTop ? "1" : "0"));
                lines.Add("EnableHotkeys=" + (EnableGlobalHotkeys ? "1" : "0"));
                lines.Add("HasDualFans=" + (HasDualFans ? "1" : "0"));
                lines.Add("HardwareProfile=" + (ProfileOverrideId ?? "auto"));
                lines.Add("Language=" + Loc.CurrentLanguage.ToString());
                lines.Add("RefreshIntervalMs=" + RefreshIntervalMs.ToString(CultureInfo.InvariantCulture));
                lines.Add("ApuMinSpinPct=" + FanCurveProfile.ApuMinSpinPct.ToString(CultureInfo.InvariantCulture));
                lines.Add("SysMinSpinPct=" + FanCurveProfile.SysMinSpinPct.ToString(CultureInfo.InvariantCulture));
                lines.Add("ApuMaxRpm=" + FanCurveProfile.ApuMaxRpm.ToString(CultureInfo.InvariantCulture));
                lines.Add("SysMaxRpm=" + FanCurveProfile.SysMaxRpm.ToString(CultureInfo.InvariantCulture));
                lines.Add("ExtraFanMinSpinPct=" + string.Join(",", Array.ConvertAll(FanCurveProfile.ExtraMinSpinPct, x => x.ToString(CultureInfo.InvariantCulture))));
                lines.Add("ExtraFanMaxRpm=" + string.Join(",", Array.ConvertAll(FanCurveProfile.ExtraMaxRpm, x => x.ToString(CultureInfo.InvariantCulture))));
                if (!string.IsNullOrEmpty(FanCurveProfile.LastCalibratedDate))
                    lines.Add("LastCalibratedDate=" + FanCurveProfile.LastCalibratedDate);
                lines.Add("Theme=" + ((int)ThemePref).ToString(CultureInfo.InvariantCulture));
                lines.Add("ApuMode=" + (apuProfile != null ? apuProfile.Name : "Balanced"));
                lines.Add("SysMode=" + (sysProfile != null ? sysProfile.Name : "Balanced"));
                for (int ei = 0; ei < ExtraModeNames.Length; ei++)
                {
                    if (!string.IsNullOrWhiteSpace(ExtraModeNames[ei]))
                        lines.Add(string.Format(CultureInfo.InvariantCulture, "Fan{0}Mode={1}", 3 + ei, ExtraModeNames[ei]));
                }
                if (BiosPowerMode >= 0 && BiosPowerMode <= 2)
                    lines.Add("BiosPowerMode=" + BiosPowerMode.ToString(CultureInfo.InvariantCulture));

                if (customProfiles != null)
                {
                    foreach (FanCurveProfile cp in customProfiles)
                    {
                        lines.Add("CustomProfileJson=" + SerializeCustomProfileJson(cp));
                    }
                }

                string path = GetSettingsPath();
                WriteAllLinesAtomic(path, lines.ToArray());
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                LastSaveError = ex.Message;
                WatchdogSupervisor.LogWatchdogEvent("SaveSettings failed: " + ex.Message);
                return false;
            }
        }
    }
}
