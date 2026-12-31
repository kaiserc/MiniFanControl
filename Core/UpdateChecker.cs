using System;
using System.Globalization;
using System.IO;
#if NET5_0_OR_GREATER
using System.Net.Http;
#else
using System.Net;
#endif
using System.Text;

namespace MiniFanControl
{
    public sealed class UpdateCheckResult
    {
        public bool Success;
        public bool UpdateAvailable;
        public string CurrentVersion;
        public string LatestVersion;
        public string ReleaseName;
        public string ReleaseUrl;
        public string PublishedAt;
        public string ReleaseNotesExcerpt;
        public string ErrorMessage;
    }

    /// <summary>
    /// Privacy-first, on-demand GitHub Releases update checker.
    /// Never phones home automatically; invoked only when the user clicks "Check for Updates".
    /// Strictly validates release URLs against the official GitHub repository prefix.
    /// </summary>
    public static class UpdateChecker
    {
        public const string OfficialRepoPrefix = "https://github.com/kaiserc/MiniFanControl/";
        public const string LatestReleasePageUrl = "https://github.com/kaiserc/MiniFanControl/releases/latest";
        public const string LatestReleaseApiUrl = "https://api.github.com/repos/kaiserc/MiniFanControl/releases/latest";
        private const int MaxResponseBytes = 256 * 1024;
#if NET5_0_OR_GREATER
        private static readonly HttpClient SharedHttpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8)
        };
#endif

        public static bool TryParseSemVer(string raw, out int major, out int minor, out int patch)
        {
            string ignoredPre;
            return TryParseSemVer(raw, out major, out minor, out patch, out ignoredPre);
        }

        private static bool IsValidSemVerCoreNumber(string token, out int value)
        {
            value = 0;
            if (string.IsNullOrEmpty(token)) return false;
            // SemVer 2.0.0 §2: numeric core identifiers must not include leading zeroes (e.g. "01")
            if (token.Length > 1 && token[0] == '0') return false;
            for (int i = 0; i < token.Length; i++)
            {
                if (token[i] < '0' || token[i] > '9') return false;
            }
            return int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out value);
        }

        private static bool IsValidPrerelease(string pre)
        {
            if (string.IsNullOrEmpty(pre)) return false;
            string[] ids = pre.Split('.');
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                if (string.IsNullOrEmpty(id)) return false;
                bool allDigits = true;
                for (int j = 0; j < id.Length; j++)
                {
                    char c = id[j];
                    bool isDigit = (c >= '0' && c <= '9');
                    bool isAlpha = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
                    if (!isDigit && !isAlpha && c != '-') return false;
                    if (!isDigit) allDigits = false;
                }
                // SemVer 2.0.0 §9: numeric prerelease identifiers must not include leading zeroes
                if (allDigits && id.Length > 1 && id[0] == '0') return false;
            }
            return true;
        }

        private static bool IsValidBuildMetadata(string meta)
        {
            if (string.IsNullOrEmpty(meta)) return false;
            string[] ids = meta.Split('.');
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                if (string.IsNullOrEmpty(id)) return false;
                for (int j = 0; j < id.Length; j++)
                {
                    char c = id[j];
                    bool ok = (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || c == '-';
                    if (!ok) return false;
                }
            }
            return true;
        }

        public static bool TryParseSemVer(string raw, out int major, out int minor, out int patch, out string prerelease)
        {
            major = 0;
            minor = 0;
            patch = 0;
            prerelease = "";
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(1).Trim();

            int plusIdx = s.IndexOf('+');
            if (plusIdx >= 0)
            {
                string buildMeta = s.Substring(plusIdx + 1);
                if (!IsValidBuildMetadata(buildMeta)) return false;
                s = s.Substring(0, plusIdx);
            }

            int dashIdx = s.IndexOf('-');
            if (dashIdx >= 0)
            {
                string pre = s.Substring(dashIdx + 1);
                if (!IsValidPrerelease(pre)) return false;
                prerelease = pre;
                s = s.Substring(0, dashIdx);
            }

            // Strict SemVer 2.0.0 core: exactly MAJOR.MINOR.PATCH
            string[] parts = s.Split('.');
            if (parts.Length != 3) return false;

            if (!IsValidSemVerCoreNumber(parts[0], out major)) return false;
            if (!IsValidSemVerCoreNumber(parts[1], out minor)) return false;
            if (!IsValidSemVerCoreNumber(parts[2], out patch)) return false;
            return true;
        }

        private static int ComparePrerelease(string curPre, string newPre)
        {
            bool curEmpty = string.IsNullOrEmpty(curPre);
            bool newEmpty = string.IsNullOrEmpty(newPre);
            if (curEmpty && newEmpty) return 0;
            // SemVer 2.0.0 §11.3: a normal release has higher precedence than a prerelease (e.g. 1.7.0 > 1.7.0-rc.1)
            if (curEmpty && !newEmpty) return -1;
            if (!curEmpty && newEmpty) return 1;

            string[] curIds = curPre.Split('.');
            string[] newIds = newPre.Split('.');
            int minLen = Math.Min(curIds.Length, newIds.Length);
            for (int i = 0; i < minLen; i++)
            {
                string a = curIds[i];
                string b = newIds[i];
                if (string.Equals(a, b, StringComparison.Ordinal)) continue;

                int aNum, bNum;
                bool aIsNum = int.TryParse(a, NumberStyles.None, CultureInfo.InvariantCulture, out aNum);
                bool bIsNum = int.TryParse(b, NumberStyles.None, CultureInfo.InvariantCulture, out bNum);

                if (aIsNum && bIsNum)
                    return bNum.CompareTo(aNum);
                // SemVer 2.0.0 §11.4.3: numeric identifiers always have lower precedence than non-numeric
                if (aIsNum && !bIsNum) return 1;
                if (!aIsNum && bIsNum) return -1;
                return string.CompareOrdinal(b, a);
            }
            return newIds.Length.CompareTo(curIds.Length);
        }

        public static bool IsNewerVersion(string currentVersion, string candidateVersion)
        {
            int curMaj, curMin, curPat;
            int newMaj, newMin, newPat;
            string curPre, newPre;
            if (!TryParseSemVer(currentVersion, out curMaj, out curMin, out curPat, out curPre)) return false;
            if (!TryParseSemVer(candidateVersion, out newMaj, out newMin, out newPat, out newPre)) return false;

            if (newMaj != curMaj) return newMaj > curMaj;
            if (newMin != curMin) return newMin > curMin;
            if (newPat != curPat) return newPat > curPat;
            return ComparePrerelease(curPre, newPre) > 0;
        }

        public static string SanitizeReleaseUrl(string rawUrl)
        {
            if (string.IsNullOrWhiteSpace(rawUrl)) return LatestReleasePageUrl;
            string trimmed = rawUrl.Trim();
            if (trimmed.StartsWith(OfficialRepoPrefix, StringComparison.OrdinalIgnoreCase))
                return trimmed;
            return LatestReleasePageUrl;
        }

        /// <summary>
        /// Extracts a top-level (depth == 1) string field from a JSON object while safely skipping
        /// nested objects/arrays (such as GitHub's "author" and "assets" fields).
        /// </summary>
        public static string ExtractTopLevelJsonString(string json, string targetKey)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(targetKey)) return null;

            int len = json.Length;
            int i = 0;
            int braceDepth = 0;
            int bracketDepth = 0;

            while (i < len)
            {
                char c = json[i];
                if (c == '"')
                {
                    int strStart = i + 1;
                    i++;
                    while (i < len)
                    {
                        if (json[i] == '\\' && i + 1 < len) { i += 2; continue; }
                        if (json[i] == '"') break;
                        i++;
                    }
                    if (i >= len) break;
                    string token = SimpleJson.Unescape(json.Substring(strStart, i - strStart));
                    i++; // skip closing quote

                    // Check if this string is a top-level property name followed by ':'
                    if (braceDepth == 1 && bracketDepth == 0)
                    {
                        int j = i;
                        while (j < len && char.IsWhiteSpace(json[j])) j++;
                        if (j < len && json[j] == ':')
                        {
                            j++;
                            while (j < len && char.IsWhiteSpace(json[j])) j++;
                            if (string.Equals(token, targetKey, StringComparison.Ordinal))
                            {
                                if (j < len && json[j] == '"')
                                {
                                    int valStart = j + 1;
                                    j++;
                                    while (j < len)
                                    {
                                        if (json[j] == '\\' && j + 1 < len) { j += 2; continue; }
                                        if (json[j] == '"') break;
                                        j++;
                                    }
                                    if (j < len)
                                        return SimpleJson.Unescape(json.Substring(valStart, j - valStart));
                                }
                                return null;
                            }
                        }
                    }
                    continue;
                }

                if (c == '{') braceDepth++;
                else if (c == '}') braceDepth--;
                else if (c == '[') bracketDepth++;
                else if (c == ']') bracketDepth--;
                i++;
            }
            return null;
        }

        public static UpdateCheckResult ParseLatestReleaseJson(string json, string currentVersion)
        {
            UpdateCheckResult res = new UpdateCheckResult();
            res.CurrentVersion = currentVersion ?? "0.0.0";
            res.ReleaseUrl = LatestReleasePageUrl;

            if (string.IsNullOrWhiteSpace(json))
            {
                res.Success = false;
                res.ErrorMessage = "Empty response from GitHub Releases API.";
                return res;
            }

            string tag = ExtractTopLevelJsonString(json, "tag_name");
            int maj, min, pat;
            if (string.IsNullOrEmpty(tag) || !TryParseSemVer(tag, out maj, out min, out pat))
            {
                res.Success = false;
                res.ErrorMessage = "Could not parse a valid release version from GitHub response.";
                return res;
            }

            res.Success = true;
            res.LatestVersion = string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}", maj, min, pat);
            res.UpdateAvailable = IsNewerVersion(res.CurrentVersion, res.LatestVersion);
            res.ReleaseName = ExtractTopLevelJsonString(json, "name") ?? ("v" + res.LatestVersion);
            res.ReleaseUrl = SanitizeReleaseUrl(ExtractTopLevelJsonString(json, "html_url"));
            res.PublishedAt = ExtractTopLevelJsonString(json, "published_at") ?? "";

            string body = ExtractTopLevelJsonString(json, "body") ?? "";
            if (body.Length > 900)
                body = body.Substring(0, 900).TrimEnd() + "\n...";
            res.ReleaseNotesExcerpt = body.Trim();
            return res;
        }

        public static UpdateCheckResult CheckLatestRelease(string currentVersion)
        {
            UpdateCheckResult res = new UpdateCheckResult();
            res.CurrentVersion = currentVersion ?? "0.0.0";
            res.ReleaseUrl = LatestReleasePageUrl;

            try
            {
#if NET5_0_OR_GREATER
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl))
                {
                    req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
                    req.Headers.TryAddWithoutValidation("User-Agent", "MiniFanControl/" + res.CurrentVersion);

                    using (HttpResponseMessage resp = SharedHttpClient.Send(req, HttpCompletionOption.ResponseHeadersRead))
                    {
                        resp.EnsureSuccessStatusCode();
                        using (Stream stream = resp.Content.ReadAsStream())
                        {
                            return ReadBoundedReleaseStream(stream, res);
                        }
                    }
                }
#else
                // Ensure TLS 1.2 is enabled on .NET 4.8 (3072 == SecurityProtocolType.Tls12)
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(LatestReleaseApiUrl);
                req.Method = "GET";
                req.Accept = "application/vnd.github+json";
                req.UserAgent = "MiniFanControl/" + res.CurrentVersion;
                req.Timeout = 8000;
                req.ReadWriteTimeout = 8000;
                req.AllowAutoRedirect = true;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream stream = resp.GetResponseStream())
                {
                    return ReadBoundedReleaseStream(stream, res);
                }
#endif
            }
#if NET5_0_OR_GREATER
            catch (HttpRequestException hex)
            {
                res.Success = false;
                res.ErrorMessage = "Could not reach GitHub Releases: " + hex.Message;
                return res;
            }
#else
            catch (WebException wex)
            {
                res.Success = false;
                res.ErrorMessage = "Could not reach GitHub Releases: " + wex.Message;
                return res;
            }
#endif
            catch (Exception ex)
            {
                res.Success = false;
                res.ErrorMessage = "Update check failed: " + ex.Message;
                return res;
            }
        }

        private static UpdateCheckResult ReadBoundedReleaseStream(Stream stream, UpdateCheckResult res)
        {
            if (stream == null)
            {
                res.ErrorMessage = "No response body returned by GitHub.";
                return res;
            }

            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[4096];
                int total = 0;
                int read;
                while ((read = stream.Read(buf, 0, buf.Length)) > 0)
                {
                    total += read;
                    if (total > MaxResponseBytes) break;
                    ms.Write(buf, 0, read);
                }
                string json = Encoding.UTF8.GetString(ms.ToArray());
                return ParseLatestReleaseJson(json, res.CurrentVersion);
            }
        }
    }
}
