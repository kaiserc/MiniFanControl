using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace MiniFanControl
{
    public enum SessionExitEventKind
    {
        None = 0,
        ConfirmedAppCrash = 1,
        DetectedSystemEvent = 2,
        UnclassifiedDirtyExit = 3
    }

    /// <summary>
    /// Detects unexpected previous-session exits (app crash, GPU TDR reset, or abrupt power loss)
    /// using a lightweight session marker file and native Win32 Windows Event Log (wevtapi.dll)
    /// inspection — zero NuGet dependencies, compatible with both .NET 4.8 and .NET 10.
    /// Explicitly distinguishes confirmed MiniFanControl application crashes (Application EventID 1000/1026)
    /// from detected system-level events (Kernel-Power 41, dirty shutdown 6008, GPU TDR 4101).
    /// Logs a concise diagnostic line to watchdog.log and exposes LastUnexpectedExitSummary
    /// for inclusion in exported hardware diagnostic reports.
    /// </summary>
    public static class SessionExitDiagnostics
    {
        private const string MARKER_FILENAME = "session-active.marker";
        private const uint EVT_QUERY_CHANNEL_PATH = 0x1;
        private const uint EVT_QUERY_REVERSE_DIRECTION = 0x200;
        private const uint EVT_RENDER_EVENT_XML = 1;

        [DllImport("wevtapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr EvtQuery(IntPtr session, string path, string query, uint flags);

        [DllImport("wevtapi.dll", SetLastError = true)]
        private static extern bool EvtNext(IntPtr resultSet, int eventArraySize, IntPtr[] eventArray, uint timeout, uint flags, out int returned);

        [DllImport("wevtapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool EvtRender(IntPtr context, IntPtr fragment, uint flags, int bufferSize, StringBuilder buffer, out int bufferUsed, out int propertyCount);

        [DllImport("wevtapi.dll", SetLastError = true)]
        private static extern bool EvtClose(IntPtr handle);

        public static string LastUnexpectedExitSummary { get; private set; }
        public static SessionExitEventKind LastUnexpectedExitKind { get; private set; }

        public static string GetDefaultMarkerPath()
        {
            return AppPaths.GetWritablePath(MARKER_FILENAME);
        }

        public static void MarkSessionStarted(string appVersion, string markerPathOverride = null)
        {
            try
            {
                string path = string.IsNullOrEmpty(markerPathOverride) ? GetDefaultMarkerPath() : markerPathOverride;
                string payload = string.Format(CultureInfo.InvariantCulture, "{0}|{1}",
                    appVersion ?? "unknown",
                    DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                File.WriteAllText(path, payload, Encoding.UTF8);
            }
            catch { }
        }

        public static void ClearSessionCleanExit(string markerPathOverride = null)
        {
            try
            {
                string path = string.IsNullOrEmpty(markerPathOverride) ? GetDefaultMarkerPath() : markerPathOverride;
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch { }
        }

        public static bool CheckPreviousUnexpectedExit(out string summary, string markerPathOverride = null, bool queryEventLog = true)
        {
            summary = null;
            try
            {
                string path = string.IsNullOrEmpty(markerPathOverride) ? GetDefaultMarkerPath() : markerPathOverride;
                if (!File.Exists(path))
                    return false;

                FileInfo fi = new FileInfo(path);
                if (fi.Length > 4096)
                    return false;

                string raw = File.ReadAllText(path, Encoding.UTF8).Trim();
                string prevVersion = "unknown";
                DateTime prevStartUtc = DateTime.UtcNow.AddHours(-1);
                ParseMarkerPayload(raw, out prevVersion, out prevStartUtc);

                SessionExitEventKind evtKind = SessionExitEventKind.UnclassifiedDirtyExit;
                string evtDetail = queryEventLog ? TryQueryRecentCrashEvent(prevStartUtc, out evtKind) : null;
                if (!queryEventLog || string.IsNullOrEmpty(evtDetail))
                    evtKind = SessionExitEventKind.UnclassifiedDirtyExit;
                summary = FormatUnexpectedExitSummary(prevVersion, prevStartUtc, evtDetail, evtKind);
                LastUnexpectedExitSummary = summary;
                LastUnexpectedExitKind = evtKind;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string SanitizeMarkerVersion(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "unknown";
            StringBuilder sb = new StringBuilder(32);
            for (int i = 0; i < raw.Length && sb.Length < 32; i++)
            {
                char c = raw[i];
                if (c >= 0x20 && c < 0x7F && c != '\r' && c != '\n')
                    sb.Append(c);
            }
            string clean = sb.ToString().Trim();
            return clean.Length > 0 ? clean : "unknown";
        }

        internal static void ParseMarkerPayload(string raw, out string version, out DateTime startedUtc)
        {
            version = "unknown";
            startedUtc = DateTime.MinValue;
            if (string.IsNullOrWhiteSpace(raw)) return;
            int sep = raw.IndexOf('|');
            if (sep > 0)
            {
                version = SanitizeMarkerVersion(raw.Substring(0, sep));
                string ts = raw.Substring(sep + 1).Trim();
                DateTime parsed;
                if (DateTime.TryParse(ts, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsed))
                    startedUtc = parsed;
            }
            else
            {
                version = SanitizeMarkerVersion(raw);
            }
        }

        public static string FormatUnexpectedExitSummary(string prevVersion, DateTime prevStartUtc, string matchedEventDetail)
        {
            SessionExitEventKind inferred = string.IsNullOrEmpty(matchedEventDetail)
                ? SessionExitEventKind.UnclassifiedDirtyExit
                : (matchedEventDetail.IndexOf("[Confirmed App Crash]", StringComparison.OrdinalIgnoreCase) >= 0
                    ? SessionExitEventKind.ConfirmedAppCrash
                    : SessionExitEventKind.DetectedSystemEvent);
            return FormatUnexpectedExitSummary(prevVersion, prevStartUtc, matchedEventDetail, inferred);
        }

        public static string FormatUnexpectedExitSummary(string prevVersion, DateTime prevStartUtc, string matchedEventDetail, SessionExitEventKind kind)
        {
            string startStr = (prevStartUtc != DateTime.MinValue)
                ? prevStartUtc.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)
                : "unknown time";
            if (!string.IsNullOrEmpty(matchedEventDetail))
            {
                string heading = (kind == SessionExitEventKind.ConfirmedAppCrash)
                    ? "confirmed MiniFanControl crash"
                    : "detected Windows system event (not necessarily app-caused)";
                return string.Format(CultureInfo.InvariantCulture,
                    "Previous session (v{0}, started {1}) did not exit cleanly — {2}: {3}",
                    string.IsNullOrEmpty(prevVersion) ? "unknown" : prevVersion,
                    startStr,
                    heading,
                    matchedEventDetail);
            }
            return string.Format(CultureInfo.InvariantCulture,
                "Previous session (v{0}, started {1}) did not exit cleanly (unclassified termination, system reset, or power loss; no matching Application/System event recorded).",
                string.IsNullOrEmpty(prevVersion) ? "unknown" : prevVersion,
                startStr);
        }

        private static string TryQueryRecentCrashEvent(DateTime sinceUtc, out SessionExitEventKind kind)
        {
            kind = SessionExitEventKind.UnclassifiedDirtyExit;
            long lookbackMs = 86400000L; // max 24h window
            if (sinceUtc != DateTime.MinValue)
            {
                double elapsedMs = (DateTime.UtcNow - sinceUtc).TotalMilliseconds + 60000.0;
                if (elapsedMs > 60000.0 && elapsedMs < lookbackMs)
                    lookbackMs = (long)Math.Ceiling(elapsedMs);
            }

            // 1. Check Application log for .NET Runtime (1026) or Application Error (1000) mentioning MiniFanControl
            string appQuery = string.Format(CultureInfo.InvariantCulture,
                "*[System[(EventID=1000 or EventID=1026) and TimeCreated[timediff(@SystemTime) <= {0}]]]", lookbackMs);
            string appMatch = QueryFirstMatchingEvent("Application", appQuery, "MiniFanControl");
            if (!string.IsNullOrEmpty(appMatch))
            {
                kind = SessionExitEventKind.ConfirmedAppCrash;
                return appMatch;
            }

            // 2. Check System log for GPU TDR reset (4101), unexpected power loss (41), or dirty shutdown (6008)
            string sysQuery = string.Format(CultureInfo.InvariantCulture,
                "*[System[(EventID=4101 or EventID=41 or EventID=6008) and TimeCreated[timediff(@SystemTime) <= {0}]]]", lookbackMs);
            string sysMatch = QueryFirstMatchingEvent("System", sysQuery, null);
            if (!string.IsNullOrEmpty(sysMatch))
            {
                kind = SessionExitEventKind.DetectedSystemEvent;
                return sysMatch;
            }
            return null;
        }

        private static string QueryFirstMatchingEvent(string channel, string xpath, string requiredSubstring)
        {
            IntPtr hQuery = IntPtr.Zero;
            try
            {
                hQuery = EvtQuery(IntPtr.Zero, channel, xpath, EVT_QUERY_CHANNEL_PATH | EVT_QUERY_REVERSE_DIRECTION);
                if (hQuery == IntPtr.Zero) return null;

                IntPtr[] events = new IntPtr[8];
                int returned;
                if (!EvtNext(hQuery, events.Length, events, 500, 0, out returned) || returned <= 0)
                    return null;

                try
                {
                    for (int i = 0; i < returned; i++)
                    {
                        if (events[i] == IntPtr.Zero) continue;
                        string xml = RenderEventXml(events[i]);
                        if (string.IsNullOrEmpty(xml)) continue;
                        if (!string.IsNullOrEmpty(requiredSubstring) && xml.IndexOf(requiredSubstring, StringComparison.OrdinalIgnoreCase) < 0)
                            continue;
                        return SummarizeEventXml(channel, xml);
                    }
                }
                finally
                {
                    for (int i = 0; i < returned; i++)
                    {
                        if (events[i] != IntPtr.Zero)
                            EvtClose(events[i]);
                    }
                }
            }
            catch { }
            finally
            {
                if (hQuery != IntPtr.Zero)
                    EvtClose(hQuery);
            }
            return null;
        }

        private static string RenderEventXml(IntPtr hEvent)
        {
            try
            {
                const int ERROR_INSUFFICIENT_BUFFER = 122;
                const int MAX_XML_BYTES = 65536;
                int bufUsed, propCount;
                StringBuilder sb = new StringBuilder(4096);
                if (EvtRender(IntPtr.Zero, hEvent, EVT_RENDER_EVENT_XML, sb.Capacity * 2, sb, out bufUsed, out propCount))
                {
                    return sb.ToString();
                }
                if (Marshal.GetLastWin32Error() == ERROR_INSUFFICIENT_BUFFER && bufUsed > 0 && bufUsed <= MAX_XML_BYTES)
                {
                    StringBuilder grown = new StringBuilder((bufUsed / 2) + 2);
                    if (EvtRender(IntPtr.Zero, hEvent, EVT_RENDER_EVENT_XML, grown.Capacity * 2, grown, out bufUsed, out propCount))
                    {
                        return grown.ToString();
                    }
                }
            }
            catch { }
            return null;
        }

        public static SessionExitEventKind ClassifyEventXml(string channel, string xml)
        {
            if (string.IsNullOrEmpty(xml)) return SessionExitEventKind.UnclassifiedDirtyExit;
            string eventId = ExtractXmlTagValue(xml, "EventID");
            bool isAppChannel = string.Equals(channel, "Application", StringComparison.OrdinalIgnoreCase);
            if (isAppChannel && (eventId == "1000" || eventId == "1026"))
            {
                if (xml.IndexOf("MiniFanControl", StringComparison.OrdinalIgnoreCase) >= 0)
                    return SessionExitEventKind.ConfirmedAppCrash;
            }
            if (eventId == "41" || eventId == "6008" || eventId == "4101")
                return SessionExitEventKind.DetectedSystemEvent;
            return SessionExitEventKind.UnclassifiedDirtyExit;
        }

        internal static string SummarizeEventXml(string channel, string xml)
        {
            if (string.IsNullOrEmpty(xml)) return channel + " Event";
            string eventId = ExtractXmlTagValue(xml, "EventID");
            string provider = ExtractXmlAttribute(xml, "Provider", "Name");
            string timeCreated = ExtractXmlAttribute(xml, "TimeCreated", "SystemTime");
            if (timeCreated.Length > 19) timeCreated = timeCreated.Substring(0, 19) + "Z";

            SessionExitEventKind kind = ClassifyEventXml(channel, xml);
            string tag = (kind == SessionExitEventKind.ConfirmedAppCrash)
                ? "[Confirmed App Crash] "
                : (kind == SessionExitEventKind.DetectedSystemEvent ? "[Detected System Event — not necessarily app-caused] " : "");

            string meaning = "";
            if (eventId == "4101") meaning = " (GPU Driver TDR Reset)";
            else if (eventId == "41") meaning = " (Kernel-Power Unexpected Reboot/Power Loss)";
            else if (eventId == "6008") meaning = " (Unexpected System Shutdown)";
            else if (eventId == "1000") meaning = " (Application Fault)";
            else if (eventId == "1026") meaning = " (.NET Unhandled Exception)";

            return string.Format(CultureInfo.InvariantCulture,
                "{0}{1} EventID {2}{3} from '{4}' at {5}",
                tag,
                channel,
                string.IsNullOrEmpty(eventId) ? "?" : eventId,
                meaning,
                string.IsNullOrEmpty(provider) ? "Unknown" : provider,
                string.IsNullOrEmpty(timeCreated) ? "recent" : timeCreated);
        }

        private static string ExtractXmlTagValue(string xml, string tagName)
        {
            string open = "<" + tagName;
            int idx = xml.IndexOf(open, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return "";
            int gt = xml.IndexOf('>', idx);
            if (gt < 0) return "";
            int close = xml.IndexOf("</" + tagName + ">", gt + 1, StringComparison.OrdinalIgnoreCase);
            if (close < 0) return "";
            return xml.Substring(gt + 1, close - gt - 1).Trim();
        }

        private static string ExtractXmlAttribute(string xml, string tagName, string attrName)
        {
            string open = "<" + tagName;
            int idx = xml.IndexOf(open, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return "";
            int gt = xml.IndexOf('>', idx);
            if (gt < 0) return "";
            string tag = xml.Substring(idx, gt - idx);
            string needle = attrName + "='";
            int aIdx = tag.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            char quote = '\'';
            if (aIdx < 0)
            {
                needle = attrName + "=\"";
                aIdx = tag.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
                quote = '"';
            }
            if (aIdx < 0) return "";
            int valStart = aIdx + needle.Length;
            int valEnd = tag.IndexOf(quote, valStart);
            if (valEnd < 0) return "";
            return tag.Substring(valStart, valEnd - valStart).Trim();
        }
    }
}
