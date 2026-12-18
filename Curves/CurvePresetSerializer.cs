using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace MiniFanControl
{
    /// <summary>
    /// Parsed & safety-sanitized result of importing a versioned MiniFanControl curve JSON file.
    /// Non-zero duty points below the local machine's calibrated anti-stall floor are automatically
    /// raised so shared curves from another mini PC can never stall local blowers.
    /// </summary>
    public sealed class CurveImportPackage
    {
        public int SchemaVersion;
        public string Name;
        public string AppVersion;
        public string DeviceId;
        public string DeviceName;
        public string BiosPowerMode;
        public string Notes;
        public int SourceApuMinSpinPct;
        public int SourceSysMinSpinPct;
        public int LocalApuMinSpinPct;
        public int LocalSysMinSpinPct;
        public CurvePoint[] ApuPoints;
        public CurvePoint[] SysPoints;
        public int ClampedApuPointCount;
        public int ClampedSysPointCount;

        public FanCurveProfile ToProfile()
        {
            return new FanCurveProfile(
                Name,
                false,
                -1,
                FanCurveProfile.ClonePoints(ApuPoints),
                FanCurveProfile.ClonePoints(SysPoints));
        }
    }

    /// <summary>
    /// Versioned JSON import/export & community library validator for shareable MiniFanControl fan curves.
    /// Uses SimpleJson.ParseFlatObjectStrict (64 KB cap, strict key allowlist, duplicate-key & NaN rejection).
    /// </summary>
    public static class CurvePresetSerializer
    {
        public const int CURVE_FILE_SCHEMA_VERSION = 1;
        public const int MAX_CURVE_NAME_LENGTH = 64;
        public const int MAX_NOTES_LENGTH = 280;

        private static readonly HashSet<string> AllowedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "schemaVersion",
            "name",
            "appVersion",
            "deviceId",
            "deviceName",
            "biosPowerMode",
            "apuMinSpinPct",
            "sysMinSpinPct",
            "apu",
            "sys",
            "notes"
        };

        /// <summary>
        /// Serializes a fan curve profile with local hardware & calibration metadata into pretty-printed
        /// versioned JSON (schemaVersion 1) suitable for sharing or archiving in profiles/curves/.
        /// </summary>
        public static string ExportToJson(
            FanCurveProfile profile,
            DeviceProfile deviceProfile,
            string appVersion,
            string biosPowerMode,
            string notes)
        {
            if (profile == null)
                throw new ArgumentNullException("profile");

            string cleanName = SanitizeImportedName(profile.Name);
            string devId = (deviceProfile != null && !string.IsNullOrWhiteSpace(deviceProfile.Id))
                ? deviceProfile.Id.Trim()
                : "generic";
            string devName = (deviceProfile != null && !string.IsNullOrWhiteSpace(deviceProfile.DisplayName))
                ? deviceProfile.DisplayName.Trim()
                : "AMD Ryzen Mini PC";
            string ver = !string.IsNullOrWhiteSpace(appVersion) ? appVersion.Trim() : "1.7.0";
            string pwr = !string.IsNullOrWhiteSpace(biosPowerMode) ? biosPowerMode.Trim() : "Balanced";
            string noteText = (notes ?? "").Trim();
            if (noteText.Length > MAX_NOTES_LENGTH)
                noteText = noteText.Substring(0, MAX_NOTES_LENGTH).TrimEnd();

            string apuStr = AppSettings.FormatPointList(profile.ApuPoints);
            string sysStr = AppSettings.FormatPointList(profile.SysPoints ?? profile.ApuPoints);

            StringBuilder sb = new StringBuilder(384);
            sb.AppendLine("{");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"schemaVersion\": {0},\r\n", CURVE_FILE_SCHEMA_VERSION);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"name\": \"{0}\",\r\n", SimpleJson.Escape(cleanName));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"appVersion\": \"{0}\",\r\n", SimpleJson.Escape(ver));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"deviceId\": \"{0}\",\r\n", SimpleJson.Escape(devId));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"deviceName\": \"{0}\",\r\n", SimpleJson.Escape(devName));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"biosPowerMode\": \"{0}\",\r\n", SimpleJson.Escape(pwr));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"apuMinSpinPct\": {0},\r\n", FanCurveProfile.ApuMinSpinPct);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"sysMinSpinPct\": {0},\r\n", FanCurveProfile.SysMinSpinPct);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"apu\": \"{0}\",\r\n", SimpleJson.Escape(apuStr));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"sys\": \"{0}\",\r\n", SimpleJson.Escape(sysStr));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"notes\": \"{0}\"\r\n", SimpleJson.Escape(noteText));
            sb.AppendLine("}");
            return sb.ToString();
        }

        /// <summary>
        /// Parses, validates, monotonically sorts, and anti-stall clamps a versioned curve JSON payload.
        /// Any non-zero point below the local machine's calibrated floor is raised to the local floor.
        /// </summary>
        public static bool TryImportFromJson(
            string json,
            int localApuMinSpinPct,
            int localSysMinSpinPct,
            out CurveImportPackage package,
            out string error)
        {
            package = null;
            error = null;

            Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!SimpleJson.ParseFlatObjectStrict(json, fields, AllowedKeys, out error))
            {
                return false;
            }

            string schemaStr;
            int schemaVer;
            if (!fields.TryGetValue("schemaVersion", out schemaStr) ||
                !int.TryParse(schemaStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out schemaVer) ||
                schemaVer != CURVE_FILE_SCHEMA_VERSION)
            {
                error = "Unsupported or missing curve schemaVersion (expected " + CURVE_FILE_SCHEMA_VERSION.ToString(CultureInfo.InvariantCulture) + ").";
                return false;
            }

            string rawName;
            if (!fields.TryGetValue("name", out rawName) || string.IsNullOrWhiteSpace(rawName))
            {
                error = "Curve JSON is missing required 'name' field.";
                return false;
            }

            string apuRaw;
            if (!fields.TryGetValue("apu", out apuRaw) || string.IsNullOrWhiteSpace(apuRaw))
            {
                error = "Curve JSON is missing required 'apu' curve points.";
                return false;
            }

            CurvePoint[] parsedApu = AppSettings.ParsePointList(apuRaw);
            if (parsedApu == null || parsedApu.Length < 2)
            {
                error = "APU curve must contain at least 2 valid temp:pct points (e.g. \"45:0;55:32;75:65;88:100\").";
                return false;
            }

            string sysRaw;
            CurvePoint[] parsedSys = null;
            if (fields.TryGetValue("sys", out sysRaw) && !string.IsNullOrWhiteSpace(sysRaw))
            {
                parsedSys = AppSettings.ParsePointList(sysRaw);
                if (parsedSys == null || parsedSys.Length < 2)
                {
                    error = "Sys curve field 'sys' is present but contains fewer than 2 valid temp:pct points.";
                    return false;
                }
            }
            else
            {
                parsedSys = FanCurveProfile.ClonePoints(parsedApu);
            }

            int safeApuFloor = Math.Max(SafetyPolicy.MinCalibratedSpinFloorPct, Math.Min(SafetyPolicy.MaxCalibratedSpinFloorPct, localApuMinSpinPct));
            int safeSysFloor = Math.Max(SafetyPolicy.MinCalibratedSpinFloorPct, Math.Min(SafetyPolicy.MaxCalibratedSpinFloorPct, localSysMinSpinPct));

            int clampedApu;
            int clampedSys;
            CurvePoint[] safeApu = SanitizeAndClampPoints(parsedApu, safeApuFloor, out clampedApu);
            CurvePoint[] safeSys = SanitizeAndClampPoints(parsedSys, safeSysFloor, out clampedSys);

            int srcApuMin = ParseOptionalInt(fields, "apuMinSpinPct", FanCurveProfile.MIN_SPIN_PCT);
            int srcSysMin = ParseOptionalInt(fields, "sysMinSpinPct", FanCurveProfile.MIN_SPIN_PCT);

            package = new CurveImportPackage
            {
                SchemaVersion = schemaVer,
                Name = SanitizeImportedName(rawName),
                AppVersion = GetOptionalString(fields, "appVersion", ""),
                DeviceId = GetOptionalString(fields, "deviceId", ""),
                DeviceName = GetOptionalString(fields, "deviceName", ""),
                BiosPowerMode = GetOptionalString(fields, "biosPowerMode", ""),
                Notes = GetOptionalString(fields, "notes", ""),
                SourceApuMinSpinPct = srcApuMin,
                SourceSysMinSpinPct = srcSysMin,
                LocalApuMinSpinPct = safeApuFloor,
                LocalSysMinSpinPct = safeSysFloor,
                ApuPoints = safeApu,
                SysPoints = safeSys,
                ClampedApuPointCount = clampedApu,
                ClampedSysPointCount = clampedSys
            };
            return true;
        }

        /// <summary>
        /// Sorts points by temperature, deduplicates identical temperatures (keeping highest duty),
        /// clamps every non-zero duty below localMinSpinPct up to localMinSpinPct, and enforces
        /// monotonically non-decreasing duty with rising temperature.
        /// </summary>
        public static CurvePoint[] SanitizeAndClampPoints(CurvePoint[] rawPoints, int localMinSpinPct, out int clampedCount)
        {
            clampedCount = 0;
            if (rawPoints == null || rawPoints.Length == 0)
                return new CurvePoint[0];

            List<CurvePoint> sorted = new List<CurvePoint>(rawPoints.Length);
            for (int i = 0; i < rawPoints.Length; i++)
            {
                int t = Math.Max(FanCurveCanvas.MIN_TEMP, Math.Min(FanCurveCanvas.MAX_TEMP, rawPoints[i].Temp));
                int p = Math.Max(0, Math.Min(100, rawPoints[i].Pct));
                if (p > 0 && p < localMinSpinPct)
                {
                    p = localMinSpinPct;
                    clampedCount++;
                }
                sorted.Add(new CurvePoint(t, p));
            }

            sorted.Sort((a, b) =>
            {
                int cmp = a.Temp.CompareTo(b.Temp);
                return cmp != 0 ? cmp : a.Pct.CompareTo(b.Pct);
            });

            // Deduplicate identical temps (keep the higher duty for thermal safety)
            List<CurvePoint> deduped = new List<CurvePoint>(sorted.Count);
            for (int i = 0; i < sorted.Count; i++)
            {
                CurvePoint pt = sorted[i];
                if (deduped.Count > 0 && deduped[deduped.Count - 1].Temp == pt.Temp)
                {
                    if (pt.Pct > deduped[deduped.Count - 1].Pct)
                        deduped[deduped.Count - 1] = pt;
                }
                else
                {
                    deduped.Add(pt);
                }
            }

            // Enforce monotonic non-decreasing duty across rising temperatures
            int runningMaxPct = 0;
            for (int i = 0; i < deduped.Count; i++)
            {
                CurvePoint pt = deduped[i];
                if (pt.Pct < runningMaxPct)
                {
                    pt = new CurvePoint(pt.Temp, runningMaxPct);
                    deduped[i] = pt;
                }
                else
                {
                    runningMaxPct = pt.Pct;
                }
            }

            return deduped.ToArray();
        }

        public static string SanitizeImportedName(string rawName)
        {
            string s = (rawName ?? "Imported Curve").Trim();
            s = s.Replace("🔒", "").Replace("\r", " ").Replace("\n", " ").Replace("|", "-").Trim();
            if (string.IsNullOrEmpty(s)) s = "Imported Curve";
            if (s.Length > MAX_CURVE_NAME_LENGTH)
                s = s.Substring(0, MAX_CURVE_NAME_LENGTH).TrimEnd();
            return s;
        }

        public static string BuildSuggestedFileName(string profileName)
        {
            string s = SanitizeImportedName(profileName).ToLowerInvariant();
            StringBuilder sb = new StringBuilder(s.Length + 8);
            bool lastDash = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                {
                    sb.Append(c);
                    lastDash = false;
                }
                else if (!lastDash && sb.Length > 0)
                {
                    sb.Append('-');
                    lastDash = true;
                }
            }
            string stem = sb.ToString().Trim('-');
            if (string.IsNullOrEmpty(stem)) stem = "custom-curve";
            return stem + ".json";
        }

        /// <summary>
        /// Validates all community JSON curve files under profiles/curves/ (used by CLI validate-curves & CI).
        /// </summary>
        public static List<string> ValidateCurveDirectory(string directoryPath, out int validatedCount)
        {
            validatedCount = 0;
            List<string> errors = new List<string>();
            if (string.IsNullOrEmpty(directoryPath) || !Directory.Exists(directoryPath))
                return errors;

            string[] files = Directory.GetFiles(directoryPath, "*.json");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Length; i++)
            {
                string file = files[i];
                string fileName = Path.GetFileName(file);
                try
                {
                    string json = File.ReadAllText(file, Encoding.UTF8);
                    CurveImportPackage pkg;
                    string err;
                    if (!TryImportFromJson(json, FanCurveProfile.MIN_SPIN_PCT, FanCurveProfile.MIN_SPIN_PCT, out pkg, out err))
                    {
                        errors.Add(string.Format("{0}: {1}", fileName, err));
                    }
                    else
                    {
                        validatedCount++;
                    }
                }
                catch (Exception ex)
                {
                    errors.Add(string.Format("{0}: {1}", fileName, ex.Message));
                }
            }
            return errors;
        }

        private static string GetOptionalString(Dictionary<string, string> fields, string key, string fallback)
        {
            string val;
            if (fields.TryGetValue(key, out val) && val != null)
                return val.Trim();
            return fallback;
        }

        private static int ParseOptionalInt(Dictionary<string, string> fields, string key, int fallback)
        {
            string val;
            int parsed;
            if (fields.TryGetValue(key, out val) &&
                int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                return parsed;
            return fallback;
        }
    }
}
