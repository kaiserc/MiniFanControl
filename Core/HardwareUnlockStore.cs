using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MiniFanControl
{
    public sealed class SuperIoUnlockRecord
    {
        public string DmiFingerprint;
        public ushort ChipId;
        public ushort BaseAddr;
        public int[] ActiveChannels;
        public int[] WritableChannels; // Per-channel verified writable subset (null for legacy v1.7.3/v1.7.4 records)
        public int[] ProtectedPumpChannels; // User-confirmed or built-in read-only AIO pump headers (optional 8th field)
        public string AuthorizedUtc;
    }

    public sealed class ExternalProfileUnlockRecord
    {
        public string ProfileId;
        public string ContentSha256;
        public string DmiFingerprint;
        public string AuthorizedUtc;
    }

    /// <summary>
    /// Tamper-evident local authorization store separating untrusted profile files from
    /// explicit user consent on a specific machine:
    /// - Tier 2 (VerifiedStandardSuperIo): binds a live-paired datasheet-standard Super I/O chip
    ///   (e.g. ITE IT8613E / IT8625E) to the local motherboard DMI fingerprint + chip ID + active channels.
    /// - Tier 3 (UserAuthorizedExternal): binds explicit user consent for a community/scanned profile
    ///   to (ProfileId + Content SHA-256 + Local DMI fingerprint). Editing the JSON file or moving it
    ///   to another PC automatically invalidates authorization and falls back to Safe Read-Only.
    /// </summary>
    public static class HardwareUnlockStore
    {
        public const string STORE_FILENAME = "hardware-unlocks.cfg";

        private static readonly object _sync = new object();
        private static string _testStorePathOverride = null;
        private static bool _loaded = false;
        private static readonly List<SuperIoUnlockRecord> _sioUnlocks = new List<SuperIoUnlockRecord>();
        private static readonly List<ExternalProfileUnlockRecord> _extUnlocks = new List<ExternalProfileUnlockRecord>();

        public static string ComputeDmiFingerprint(SystemHardwareInfo sysInfo)
        {
            if (sysInfo == null) return "";
            return ComputeDmiFingerprint(sysInfo.Manufacturer, sysInfo.ProductName, sysInfo.BaseBoard);
        }

        public static string ComputeDmiFingerprint(string manufacturer, string productName, string baseBoard)
        {
            string norm = string.Format("{0}|{1}|{2}",
                (manufacturer ?? "").Trim().ToUpperInvariant(),
                (productName ?? "").Trim().ToUpperInvariant(),
                (baseBoard ?? "").Trim().ToUpperInvariant());
            return ComputeSha256Hex(norm);
        }

        public static string ComputeSha256Hex(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text ?? "");
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                }
                return sb.ToString();
            }
        }

        public static string ComputeProfileContentSha256(DeviceProfile profile)
        {
            if (profile == null) return "";
            return ComputeSha256Hex(profile.ToJson());
        }

        internal static void SetStorePathForTest(string path)
        {
            lock (_sync)
            {
                _testStorePathOverride = path;
                _loaded = false;
                _sioUnlocks.Clear();
                _extUnlocks.Clear();
            }
        }

        internal static void ResetForTest()
        {
            lock (_sync)
            {
                _testStorePathOverride = null;
                _loaded = false;
                _sioUnlocks.Clear();
                _extUnlocks.Clear();
            }
        }

        public static string GetStorePath()
        {
            if (!string.IsNullOrEmpty(_testStorePathOverride))
                return _testStorePathOverride;

            try
            {
                string settingsPath = AppSettings.GetSettingsPath();
                string dir = Path.GetDirectoryName(settingsPath);
                if (!string.IsNullOrEmpty(dir))
                    return Path.Combine(dir, STORE_FILENAME);
            }
            catch { }

            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, STORE_FILENAME);
        }

        private static void EnsureLoadedNoLock()
        {
            if (_loaded) return;
            _loaded = true;
            _sioUnlocks.Clear();
            _extUnlocks.Clear();

            try
            {
                string path = GetStorePath();
                if (!File.Exists(path)) return;
                string trustErr;
                if (AppSettings.IsInSharedProgramData(path) && !AppPaths.IsFileTrustedForSharedProgramData(path, out trustErr))
                {
                    WatchdogSupervisor.LogWatchdogEvent("[SECURITY] Refused to load untrusted shared ProgramData unlock store '" + path + "': " + (trustErr ?? "untrusted owner/ACL"));
                    return;
                }
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = (lines[i] ?? "").Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;

                    if (line.StartsWith("SIO|", StringComparison.Ordinal))
                    {
                        string[] parts = line.Split('|');
                        if (parts.Length >= 5)
                        {
                            ushort chipId;
                            ushort baseAddr;
                            if (ushort.TryParse(parts[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out chipId) &&
                                ushort.TryParse(parts[3], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out baseAddr))
                            {
                                List<int> chans = new List<int>();
                                foreach (string tok in parts[4].Split(','))
                                {
                                    int ch;
                                    if (int.TryParse(tok.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ch) && ch >= 1 && ch <= 16)
                                    {
                                        if (!chans.Contains(ch)) chans.Add(ch);
                                    }
                                }
                                if (chans.Count > 0)
                                {
                                    int[] writableChans = null;
                                    if (parts.Length >= 7)
                                    {
                                        List<int> wList = new List<int>();
                                        if (!string.IsNullOrWhiteSpace(parts[6]))
                                        {
                                            foreach (string tok in parts[6].Split(','))
                                            {
                                                int wch;
                                                if (int.TryParse(tok.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out wch) && wch >= 1 && wch <= 16)
                                                {
                                                    if (!wList.Contains(wch)) wList.Add(wch);
                                                }
                                            }
                                        }
                                        // Fail closed: a v1.7.5+ 7-field record with empty or invalid WritableChannels
                                        // must never degrade to null (which implies all chip PWM channels writable).
                                        if (wList.Count == 0) continue;
                                        writableChans = wList.ToArray();
                                    }
                                    int[] protectedPumpChans = null;
                                    if (parts.Length >= 8 && !string.IsNullOrWhiteSpace(parts[7]))
                                    {
                                        List<int> pList = new List<int>();
                                        foreach (string tok in parts[7].Split(','))
                                        {
                                            int pch;
                                            if (int.TryParse(tok.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out pch) && pch >= 1 && pch <= 16)
                                            {
                                                if (!pList.Contains(pch)) pList.Add(pch);
                                            }
                                        }
                                        if (pList.Count > 0)
                                            protectedPumpChans = pList.ToArray();
                                    }
                                    _sioUnlocks.Add(new SuperIoUnlockRecord
                                    {
                                        DmiFingerprint = parts[1].Trim(),
                                        ChipId = chipId,
                                        BaseAddr = baseAddr,
                                        ActiveChannels = chans.ToArray(),
                                        WritableChannels = writableChans,
                                        ProtectedPumpChannels = protectedPumpChans,
                                        AuthorizedUtc = parts.Length >= 6 ? parts[5].Trim() : ""
                                    });
                                }
                            }
                        }
                    }
                    else if (line.StartsWith("EXT|", StringComparison.Ordinal))
                    {
                        string[] parts = line.Split('|');
                        if (parts.Length >= 4)
                        {
                            _extUnlocks.Add(new ExternalProfileUnlockRecord
                            {
                                ProfileId = parts[1].Trim(),
                                ContentSha256 = parts[2].Trim(),
                                DmiFingerprint = parts[3].Trim(),
                                AuthorizedUtc = parts.Length >= 5 ? parts[4].Trim() : ""
                            });
                        }
                    }
                }
            }
            catch { }
        }

        private static void SaveNoLock()
        {
            try
            {
                string path = GetStorePath();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                List<string> lines = new List<string>();
                lines.Add("# MiniFanControl Local Hardware Unlock Authorizations (DMI & SHA-256 bound)");
                for (int i = 0; i < _sioUnlocks.Count; i++)
                {
                    SuperIoUnlockRecord r = _sioUnlocks[i];
                    StringBuilder chSb = new StringBuilder();
                    if (r.ActiveChannels != null)
                    {
                        for (int c = 0; c < r.ActiveChannels.Length; c++)
                        {
                            if (c > 0) chSb.Append(',');
                            chSb.Append(r.ActiveChannels[c].ToString(CultureInfo.InvariantCulture));
                        }
                    }
                    StringBuilder wSb = new StringBuilder();
                    if (r.WritableChannels != null)
                    {
                        for (int c = 0; c < r.WritableChannels.Length; c++)
                        {
                            if (c > 0) wSb.Append(',');
                            wSb.Append(r.WritableChannels[c].ToString(CultureInfo.InvariantCulture));
                        }
                    }
                    StringBuilder pSb = new StringBuilder();
                    if (r.ProtectedPumpChannels != null)
                    {
                        for (int c = 0; c < r.ProtectedPumpChannels.Length; c++)
                        {
                            if (c > 0) pSb.Append(',');
                            pSb.Append(r.ProtectedPumpChannels[c].ToString(CultureInfo.InvariantCulture));
                        }
                    }
                    if (wSb.Length > 0 && pSb.Length > 0)
                    {
                        lines.Add(string.Format(CultureInfo.InvariantCulture, "SIO|{0}|{1:X4}|{2:X4}|{3}|{4}|{5}|{6}",
                            r.DmiFingerprint ?? "", r.ChipId, r.BaseAddr, chSb.ToString(), r.AuthorizedUtc ?? "", wSb.ToString(), pSb.ToString()));
                    }
                    else if (wSb.Length > 0)
                    {
                        lines.Add(string.Format(CultureInfo.InvariantCulture, "SIO|{0}|{1:X4}|{2:X4}|{3}|{4}|{5}",
                            r.DmiFingerprint ?? "", r.ChipId, r.BaseAddr, chSb.ToString(), r.AuthorizedUtc ?? "", wSb.ToString()));
                    }
                    else
                    {
                        lines.Add(string.Format(CultureInfo.InvariantCulture, "SIO|{0}|{1:X4}|{2:X4}|{3}|{4}",
                            r.DmiFingerprint ?? "", r.ChipId, r.BaseAddr, chSb.ToString(), r.AuthorizedUtc ?? ""));
                    }
                }
                for (int i = 0; i < _extUnlocks.Count; i++)
                {
                    ExternalProfileUnlockRecord r = _extUnlocks[i];
                    lines.Add(string.Format(CultureInfo.InvariantCulture, "EXT|{0}|{1}|{2}|{3}",
                        r.ProfileId ?? "", r.ContentSha256 ?? "", r.DmiFingerprint ?? "", r.AuthorizedUtc ?? ""));
                }

                AppSettings.WriteAllLinesAtomic(path, lines.ToArray());
            }
            catch { }
        }

        public static void AuthorizeSuperIo(SystemHardwareInfo sysInfo, ushort chipId, ushort baseAddr, int[] activeChannels, int[] writableChannels = null, int[] protectedPumpChannels = null)
        {
            if (sysInfo == null || chipId == 0 || baseAddr == 0 || activeChannels == null || activeChannels.Length == 0)
                return;

            string fp = ComputeDmiFingerprint(sysInfo);
            if (string.IsNullOrEmpty(fp)) return;

            lock (_sync)
            {
                EnsureLoadedNoLock();
                for (int i = _sioUnlocks.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(_sioUnlocks[i].DmiFingerprint, fp, StringComparison.OrdinalIgnoreCase) &&
                        _sioUnlocks[i].ChipId == chipId)
                    {
                        _sioUnlocks.RemoveAt(i);
                    }
                }
                int[] copy = new int[activeChannels.Length];
                Array.Copy(activeChannels, copy, activeChannels.Length);
                int[] wCopy = null;
                if (writableChannels != null && writableChannels.Length > 0)
                {
                    wCopy = new int[writableChannels.Length];
                    Array.Copy(writableChannels, wCopy, writableChannels.Length);
                }
                int[] pCopy = null;
                if (protectedPumpChannels != null && protectedPumpChannels.Length > 0)
                {
                    pCopy = new int[protectedPumpChannels.Length];
                    Array.Copy(protectedPumpChannels, pCopy, protectedPumpChannels.Length);
                }
                _sioUnlocks.Add(new SuperIoUnlockRecord
                {
                    DmiFingerprint = fp,
                    ChipId = chipId,
                    BaseAddr = baseAddr,
                    ActiveChannels = copy,
                    WritableChannels = wCopy,
                    ProtectedPumpChannels = pCopy,
                    AuthorizedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
                });
                SaveNoLock();
            }
        }

        public static SuperIoUnlockRecord FindAuthorizedSuperIo(SystemHardwareInfo sysInfo, ushort chipId, ushort baseAddr = 0)
        {
            if (sysInfo == null || chipId == 0) return null;
            string fp = ComputeDmiFingerprint(sysInfo);
            if (string.IsNullOrEmpty(fp)) return null;

            lock (_sync)
            {
                EnsureLoadedNoLock();
                for (int i = 0; i < _sioUnlocks.Count; i++)
                {
                    SuperIoUnlockRecord r = _sioUnlocks[i];
                    bool baseOk = (baseAddr == 0 || r.BaseAddr == baseAddr);
                    if (r.ChipId == chipId && baseOk && string.Equals(r.DmiFingerprint, fp, StringComparison.OrdinalIgnoreCase))
                    {
                        return r;
                    }
                }
            }
            return null;
        }

        public static void RevokeSuperIo(SystemHardwareInfo sysInfo, ushort chipId)
        {
            if (sysInfo == null) return;
            string fp = ComputeDmiFingerprint(sysInfo);
            lock (_sync)
            {
                EnsureLoadedNoLock();
                bool removed = false;
                for (int i = _sioUnlocks.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(_sioUnlocks[i].DmiFingerprint, fp, StringComparison.OrdinalIgnoreCase) &&
                        (chipId == 0 || _sioUnlocks[i].ChipId == chipId))
                    {
                        _sioUnlocks.RemoveAt(i);
                        removed = true;
                    }
                }
                if (removed) SaveNoLock();
            }
        }

        public static void AuthorizeExternalProfile(DeviceProfile profile, SystemHardwareInfo sysInfo)
        {
            if (profile == null || sysInfo == null || string.IsNullOrWhiteSpace(profile.Id)) return;
            string fp = ComputeDmiFingerprint(sysInfo);
            string hash = ComputeProfileContentSha256(profile);
            if (string.IsNullOrEmpty(fp) || string.IsNullOrEmpty(hash)) return;

            lock (_sync)
            {
                EnsureLoadedNoLock();
                for (int i = _extUnlocks.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(_extUnlocks[i].ProfileId, profile.Id, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(_extUnlocks[i].DmiFingerprint, fp, StringComparison.OrdinalIgnoreCase))
                    {
                        _extUnlocks.RemoveAt(i);
                    }
                }
                _extUnlocks.Add(new ExternalProfileUnlockRecord
                {
                    ProfileId = profile.Id,
                    ContentSha256 = hash,
                    DmiFingerprint = fp,
                    AuthorizedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
                });
                SaveNoLock();
            }
        }

        public static bool IsExternalProfileAuthorized(DeviceProfile profile, SystemHardwareInfo sysInfo)
        {
            if (profile == null || sysInfo == null || string.IsNullOrWhiteSpace(profile.Id)) return false;
            string fp = ComputeDmiFingerprint(sysInfo);
            string hash = ComputeProfileContentSha256(profile);
            if (string.IsNullOrEmpty(fp) || string.IsNullOrEmpty(hash)) return false;

            lock (_sync)
            {
                EnsureLoadedNoLock();
                for (int i = 0; i < _extUnlocks.Count; i++)
                {
                    ExternalProfileUnlockRecord r = _extUnlocks[i];
                    if (string.Equals(r.ProfileId, profile.Id, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(r.DmiFingerprint, fp, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(r.ContentSha256, hash, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public static void RevokeExternalProfile(string profileId, SystemHardwareInfo sysInfo)
        {
            if (string.IsNullOrWhiteSpace(profileId) || sysInfo == null) return;
            string fp = ComputeDmiFingerprint(sysInfo);
            lock (_sync)
            {
                EnsureLoadedNoLock();
                bool removed = false;
                for (int i = _extUnlocks.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(_extUnlocks[i].ProfileId, profileId, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(_extUnlocks[i].DmiFingerprint, fp, StringComparison.OrdinalIgnoreCase))
                    {
                        _extUnlocks.RemoveAt(i);
                        removed = true;
                    }
                }
                if (removed) SaveNoLock();
            }
        }
    }
}
