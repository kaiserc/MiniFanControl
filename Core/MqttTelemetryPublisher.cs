using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Text;
using System.Threading;

namespace MiniFanControl
{
    /// <summary>
    /// Configuration for opt-in read-only MQTT telemetry publishing and Home Assistant MQTT Discovery.
    /// Passwords are encrypted at rest via Windows DPAPI (LocalMachine scope so GUI and
    /// MiniFanControlService can share %ProgramData%\MiniFanControl\minifancontrol.cfg safely).
    /// </summary>
    public sealed class MqttConfig
    {
        public bool Enabled = false;
        public string Host = "";
        public int Port = 1883;
        public bool UseTls = false;
        public string Username = "";
        public string Password = "";
        public string TopicPrefix = "minifancontrol";
        public string NodeId = "";
        public int PublishIntervalSeconds = 5;
        public bool HomeAssistantDiscovery = true;
        public string HomeAssistantPrefix = "homeassistant";
        public bool PublishActiveApp = false;

        public string ResolvedNodeId
        {
            get
            {
                string raw = string.IsNullOrWhiteSpace(NodeId) ? SafeMachineName() : NodeId;
                string clean = SanitizeSlug(raw);
                return string.IsNullOrEmpty(clean) ? "minipc" : clean;
            }
        }

        public string ResolvedTopicPrefix
        {
            get
            {
                string clean = SanitizeTopicPath(TopicPrefix);
                return string.IsNullOrEmpty(clean) ? "minifancontrol" : clean;
            }
        }

        public string ResolvedHomeAssistantPrefix
        {
            get
            {
                string clean = SanitizeTopicPath(HomeAssistantPrefix);
                return string.IsNullOrEmpty(clean) ? "homeassistant" : clean;
            }
        }

        public string AvailabilityTopic
        {
            get { return ResolvedTopicPrefix + "/" + ResolvedNodeId + "/availability"; }
        }

        public string StateTopic
        {
            get { return ResolvedTopicPrefix + "/" + ResolvedNodeId + "/state"; }
        }

        public string ConnectionTestTopic
        {
            get { return ResolvedTopicPrefix + "/" + ResolvedNodeId + "/connection_test"; }
        }

        public MqttConfig Clone()
        {
            return new MqttConfig
            {
                Enabled = Enabled,
                Host = Host ?? "",
                Port = Port,
                UseTls = UseTls,
                Username = Username ?? "",
                Password = Password ?? "",
                TopicPrefix = TopicPrefix ?? "minifancontrol",
                NodeId = NodeId ?? "",
                PublishIntervalSeconds = PublishIntervalSeconds,
                HomeAssistantDiscovery = HomeAssistantDiscovery,
                HomeAssistantPrefix = HomeAssistantPrefix ?? "homeassistant",
                PublishActiveApp = PublishActiveApp
            };
        }

        public void CopyFrom(MqttConfig src)
        {
            if (src == null) return;
            Enabled = src.Enabled;
            Host = src.Host ?? "";
            Port = ClampPort(src.Port);
            UseTls = src.UseTls;
            Username = src.Username ?? "";
            Password = src.Password ?? "";
            TopicPrefix = src.TopicPrefix ?? "minifancontrol";
            NodeId = src.NodeId ?? "";
            PublishIntervalSeconds = ClampInterval(src.PublishIntervalSeconds);
            HomeAssistantDiscovery = src.HomeAssistantDiscovery;
            HomeAssistantPrefix = src.HomeAssistantPrefix ?? "homeassistant";
            PublishActiveApp = src.PublishActiveApp;
        }

        public bool StructurallyEquals(MqttConfig other)
        {
            if (other == null) return false;
            return Enabled == other.Enabled
                && string.Equals(Host ?? "", other.Host ?? "", StringComparison.OrdinalIgnoreCase)
                && Port == other.Port
                && UseTls == other.UseTls
                && string.Equals(Username ?? "", other.Username ?? "", StringComparison.Ordinal)
                && string.Equals(Password ?? "", other.Password ?? "", StringComparison.Ordinal)
                && string.Equals(TopicPrefix ?? "", other.TopicPrefix ?? "", StringComparison.Ordinal)
                && string.Equals(NodeId ?? "", other.NodeId ?? "", StringComparison.Ordinal)
                && PublishIntervalSeconds == other.PublishIntervalSeconds
                && HomeAssistantDiscovery == other.HomeAssistantDiscovery
                && string.Equals(HomeAssistantPrefix ?? "", other.HomeAssistantPrefix ?? "", StringComparison.Ordinal)
                && PublishActiveApp == other.PublishActiveApp;
        }

        public bool TryParseSetting(string k, string v)
        {
            if (string.IsNullOrEmpty(k)) return false;
            int iv;
            if (k == "MqttEnabled") { Enabled = ParseBool(v); return true; }
            if (k == "MqttHost") { Host = (v ?? "").Trim(); return true; }
            if (k == "MqttPort" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv)) { Port = ClampPort(iv); return true; }
            if (k == "MqttUseTls") { UseTls = ParseBool(v); return true; }
            if (k == "MqttUsername") { Username = (v ?? "").Trim(); return true; }
            if (k == "MqttPasswordEnc") { Password = UnprotectSecret(v); return true; }
            if (k == "MqttTopicPrefix") { TopicPrefix = SanitizeTopicPath(v); if (string.IsNullOrEmpty(TopicPrefix)) TopicPrefix = "minifancontrol"; return true; }
            if (k == "MqttNodeId") { NodeId = SanitizeSlug(v); return true; }
            if (k == "MqttIntervalSec" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out iv)) { PublishIntervalSeconds = ClampInterval(iv); return true; }
            if (k == "MqttHaDiscovery") { HomeAssistantDiscovery = ParseBool(v); return true; }
            if (k == "MqttHaPrefix") { HomeAssistantPrefix = SanitizeTopicPath(v); if (string.IsNullOrEmpty(HomeAssistantPrefix)) HomeAssistantPrefix = "homeassistant"; return true; }
            if (k == "MqttPublishActiveApp") { PublishActiveApp = ParseBool(v); return true; }
            return false;
        }

        public void AppendSettings(List<string> lines)
        {
            if (lines == null) return;
            lines.Add("MqttEnabled=" + (Enabled ? "1" : "0"));
            if (!string.IsNullOrWhiteSpace(Host))
                lines.Add("MqttHost=" + Host.Trim());
            lines.Add("MqttPort=" + ClampPort(Port).ToString(CultureInfo.InvariantCulture));
            lines.Add("MqttUseTls=" + (UseTls ? "1" : "0"));
            if (!string.IsNullOrWhiteSpace(Username))
                lines.Add("MqttUsername=" + Username.Trim());
            if (!string.IsNullOrEmpty(Password))
            {
                string enc = ProtectSecret(Password);
                if (!string.IsNullOrEmpty(enc))
                    lines.Add("MqttPasswordEnc=" + enc);
            }
            lines.Add("MqttTopicPrefix=" + ResolvedTopicPrefix);
            if (!string.IsNullOrWhiteSpace(NodeId))
                lines.Add("MqttNodeId=" + SanitizeSlug(NodeId));
            lines.Add("MqttIntervalSec=" + ClampInterval(PublishIntervalSeconds).ToString(CultureInfo.InvariantCulture));
            lines.Add("MqttHaDiscovery=" + (HomeAssistantDiscovery ? "1" : "0"));
            lines.Add("MqttHaPrefix=" + ResolvedHomeAssistantPrefix);
            lines.Add("MqttPublishActiveApp=" + (PublishActiveApp ? "1" : "0"));
        }

        public static int ClampPort(int p)
        {
            return (p < 1 || p > 65535) ? 1883 : p;
        }

        public static int ClampInterval(int s)
        {
            return Math.Max(1, Math.Min(300, s));
        }

        private static bool ParseBool(string v)
        {
            return v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
        }

        private static string SafeMachineName()
        {
            try { return Environment.MachineName ?? "minipc"; }
            catch { return "minipc"; }
        }

        public static string SanitizeSlug(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "";
            StringBuilder sb = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                char c = char.ToLowerInvariant(input[i]);
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_')
                {
                    sb.Append(c);
                }
                else if (c == ' ' || c == '.')
                {
                    if (sb.Length > 0 && sb[sb.Length - 1] != '_') sb.Append('_');
                }
            }
            return sb.ToString().Trim('_', '-');
        }

        public static string SanitizeTopicPath(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "";
            StringBuilder sb = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_' || c == '/')
                {
                    if (c == '/' && sb.Length > 0 && sb[sb.Length - 1] == '/') continue;
                    sb.Append(c);
                }
            }
            return sb.ToString().Trim('/');
        }

        // Zero-dependency Win32 DPAPI secret protection (works identically on .NET 4.8 and .NET 10 without NuGet)
        private const int CRYPTPROTECT_UI_FORBIDDEN = 0x01;
        private const int CRYPTPROTECT_LOCAL_MACHINE = 0x04;
        private static readonly byte[] DpapiEntropy = Encoding.UTF8.GetBytes("MiniFanControl.MqttSecret.v1");

        [StructLayout(LayoutKind.Sequential)]
        private struct DATA_BLOB
        {
            public int cbData;
            public IntPtr pbData;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(
            ref DATA_BLOB pDataIn,
            string szDataDescr,
            ref DATA_BLOB pOptionalEntropy,
            IntPtr pvReserved,
            IntPtr pPromptStruct,
            int dwFlags,
            out DATA_BLOB pDataOut);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptUnprotectData(
            ref DATA_BLOB pDataIn,
            IntPtr ppszDataDescr,
            ref DATA_BLOB pOptionalEntropy,
            IntPtr pvReserved,
            IntPtr pPromptStruct,
            int dwFlags,
            out DATA_BLOB pDataOut);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr LocalFree(IntPtr hMem);

        public static string ProtectSecret(string plaintext)
        {
            if (string.IsNullOrEmpty(plaintext)) return "";
            byte[] plainBytes = Encoding.UTF8.GetBytes(plaintext);
            DATA_BLOB inBlob = new DATA_BLOB();
            DATA_BLOB entBlob = new DATA_BLOB();
            DATA_BLOB outBlob = new DATA_BLOB();
            try
            {
                inBlob.cbData = plainBytes.Length;
                inBlob.pbData = Marshal.AllocHGlobal(plainBytes.Length);
                Marshal.Copy(plainBytes, 0, inBlob.pbData, plainBytes.Length);

                entBlob.cbData = DpapiEntropy.Length;
                entBlob.pbData = Marshal.AllocHGlobal(DpapiEntropy.Length);
                Marshal.Copy(DpapiEntropy, 0, entBlob.pbData, DpapiEntropy.Length);

                bool ok = CryptProtectData(ref inBlob, "MiniFanControl MQTT", ref entBlob, IntPtr.Zero, IntPtr.Zero,
                    CRYPTPROTECT_UI_FORBIDDEN | CRYPTPROTECT_LOCAL_MACHINE, out outBlob);
                if (!ok)
                {
                    // Avoid silently falling back to user-scope DPAPI when Background Service Mode is installed
                    // (LocalSystem cannot decrypt user-scope blobs). Log loudly otherwise.
                    bool svcInstalled = false;
                    try { svcInstalled = WindowsServiceHost.IsServiceInstalled(); } catch { }
                    if (svcInstalled)
                    {
                        WatchdogSupervisor.LogWatchdogEvent("MQTT ProtectSecret: LocalMachine DPAPI failed while MiniFanControlService is installed; refusing user-scope fallback.");
                        return "";
                    }
                    WatchdogSupervisor.LogWatchdogEvent("MQTT ProtectSecret: LocalMachine DPAPI unavailable; falling back to CurrentUser DPAPI.");
                    ok = CryptProtectData(ref inBlob, "MiniFanControl MQTT", ref entBlob, IntPtr.Zero, IntPtr.Zero,
                        CRYPTPROTECT_UI_FORBIDDEN, out outBlob);
                }
                if (!ok || outBlob.pbData == IntPtr.Zero || outBlob.cbData <= 0)
                    return "";

                byte[] cipher = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, cipher, 0, outBlob.cbData);
                return "dpapi:" + Convert.ToBase64String(cipher);
            }
            catch
            {
                return "";
            }
            finally
            {
                Array.Clear(plainBytes, 0, plainBytes.Length);
                if (inBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(inBlob.pbData);
                if (entBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(entBlob.pbData);
                if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
            }
        }

        public static string UnprotectSecret(string encoded)
        {
            if (string.IsNullOrWhiteSpace(encoded)) return "";
            string trimmed = encoded.Trim();
            if (!trimmed.StartsWith("dpapi:", StringComparison.OrdinalIgnoreCase))
                return "";

            byte[] cipher;
            try { cipher = Convert.FromBase64String(trimmed.Substring(6)); }
            catch { return ""; }
            if (cipher.Length == 0) return "";

            DATA_BLOB inBlob = new DATA_BLOB();
            DATA_BLOB entBlob = new DATA_BLOB();
            DATA_BLOB outBlob = new DATA_BLOB();
            try
            {
                inBlob.cbData = cipher.Length;
                inBlob.pbData = Marshal.AllocHGlobal(cipher.Length);
                Marshal.Copy(cipher, 0, inBlob.pbData, cipher.Length);

                entBlob.cbData = DpapiEntropy.Length;
                entBlob.pbData = Marshal.AllocHGlobal(DpapiEntropy.Length);
                Marshal.Copy(DpapiEntropy, 0, entBlob.pbData, DpapiEntropy.Length);

                if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, ref entBlob, IntPtr.Zero, IntPtr.Zero,
                    CRYPTPROTECT_UI_FORBIDDEN, out outBlob))
                {
                    return "";
                }
                if (outBlob.pbData == IntPtr.Zero || outBlob.cbData <= 0)
                    return "";

                byte[] plain = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, plain, 0, outBlob.cbData);
                string res = Encoding.UTF8.GetString(plain);
                Array.Clear(plain, 0, plain.Length);
                return res;
            }
            catch
            {
                return "";
            }
            finally
            {
                if (inBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(inBlob.pbData);
                if (entBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(entBlob.pbData);
                if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
            }
        }
    }

    /// <summary>
    /// Minimal zero-dependency OASIS MQTT 3.1.1 packet encoder/decoder (CONNECT, CONNACK, QoS-0 PUBLISH, PINGREQ, DISCONNECT).
    /// Strictly outbound read-only telemetry — no inbound command execution surface.
    /// </summary>
    public static class MqttPacketCodec
    {
        public static byte[] BuildConnectPacket(
            string clientId,
            string username,
            string password,
            string willTopic,
            string willMessage,
            bool willRetain,
            int keepAliveSeconds)
        {
            string cid = string.IsNullOrEmpty(clientId) ? "minifancontrol" : clientId;
            if (cid.Length > 64) cid = cid.Substring(0, 64);
            ushort keepAlive = (ushort)Math.Max(10, Math.Min(65535, keepAliveSeconds));

            bool hasWill = !string.IsNullOrEmpty(willTopic);
            bool hasUser = !string.IsNullOrEmpty(username);
            bool hasPass = hasUser && !string.IsNullOrEmpty(password);

            byte connectFlags = 0x02; // Clean Session
            if (hasWill)
            {
                connectFlags |= 0x04; // Will Flag (QoS 0)
                if (willRetain) connectFlags |= 0x20;
            }
            if (hasUser) connectFlags |= 0x80;
            if (hasPass) connectFlags |= 0x40;

            using (MemoryStream body = new MemoryStream())
            {
                WriteMqttString(body, "MQTT");
                body.WriteByte(0x04); // Protocol Level 4 = MQTT 3.1.1
                body.WriteByte(connectFlags);
                body.WriteByte((byte)((keepAlive >> 8) & 0xFF));
                body.WriteByte((byte)(keepAlive & 0xFF));

                WriteMqttString(body, cid);
                if (hasWill)
                {
                    WriteMqttString(body, willTopic);
                    WriteMqttString(body, willMessage ?? "");
                }
                if (hasUser) WriteMqttString(body, username);
                if (hasPass) WriteMqttString(body, password);

                return WrapPacket(0x10, body.ToArray());
            }
        }

        public static byte[] BuildPublishPacket(string topic, string payloadUtf8, bool retain)
        {
            byte[] payloadBytes = Encoding.UTF8.GetBytes(payloadUtf8 ?? "");
            using (MemoryStream body = new MemoryStream())
            {
                WriteMqttString(body, topic ?? "");
                body.Write(payloadBytes, 0, payloadBytes.Length);
                byte header = (byte)(0x30 | (retain ? 0x01 : 0x00)); // QoS 0
                return WrapPacket(header, body.ToArray());
            }
        }

        public static byte[] BuildPublishPacketQos1(string topic, string payloadUtf8, ushort packetId, bool retain)
        {
            ushort pid = (packetId == 0) ? (ushort)1 : packetId;
            byte[] payloadBytes = Encoding.UTF8.GetBytes(payloadUtf8 ?? "");
            using (MemoryStream body = new MemoryStream())
            {
                WriteMqttString(body, topic ?? "");
                body.WriteByte((byte)((pid >> 8) & 0xFF));
                body.WriteByte((byte)(pid & 0xFF));
                body.Write(payloadBytes, 0, payloadBytes.Length);
                byte header = (byte)(0x32 | (retain ? 0x01 : 0x00)); // QoS 1
                return WrapPacket(header, body.ToArray());
            }
        }

        public static bool TryReadPubAck(Stream stream, ushort expectedPacketId, out string error)
        {
            error = null;
            byte[] buf = new byte[4];
            int total = 0;
            while (total < 4)
            {
                int r = stream.Read(buf, total, 4 - total);
                if (r <= 0)
                {
                    error = "Broker closed connection before PUBACK (publish may be denied by broker ACL).";
                    return false;
                }
                total += r;
            }
            if (buf[0] != 0x40 || buf[1] != 0x02)
            {
                error = string.Format(CultureInfo.InvariantCulture, "Unexpected MQTT PUBACK header 0x{0:X2} 0x{1:X2}.", buf[0], buf[1]);
                return false;
            }
            ushort ackId = (ushort)((buf[2] << 8) | buf[3]);
            if (ackId != expectedPacketId)
            {
                error = string.Format(CultureInfo.InvariantCulture, "Mismatched MQTT PUBACK packet ID {0} (expected {1}).", ackId, expectedPacketId);
                return false;
            }
            return true;
        }

        public static byte[] BuildPingReqPacket()
        {
            return new byte[] { 0xC0, 0x00 };
        }

        public static byte[] BuildDisconnectPacket()
        {
            return new byte[] { 0xE0, 0x00 };
        }

        public static bool TryReadConnAck(Stream stream, out byte returnCode, out string error)
        {
            returnCode = 0xFF;
            error = null;
            byte[] buf = new byte[4];
            int total = 0;
            while (total < 4)
            {
                int r = stream.Read(buf, total, 4 - total);
                if (r <= 0)
                {
                    error = "Broker closed connection before CONNACK.";
                    return false;
                }
                total += r;
            }
            if (buf[0] != 0x20 || buf[1] != 0x02)
            {
                error = string.Format(CultureInfo.InvariantCulture, "Unexpected MQTT response header 0x{0:X2} 0x{1:X2}.", buf[0], buf[1]);
                return false;
            }
            returnCode = buf[3];
            if (returnCode != 0)
            {
                error = DescribeConnAckError(returnCode);
                return false;
            }
            return true;
        }

        public static string DescribeConnAckError(byte code)
        {
            switch (code)
            {
                case 1: return "MQTT broker rejected protocol level (requires MQTT 3.1.1).";
                case 2: return "MQTT broker rejected client identifier.";
                case 3: return "MQTT broker service unavailable.";
                case 4: return "MQTT broker rejected username or password.";
                case 5: return "MQTT client not authorized by broker.";
                default: return string.Format(CultureInfo.InvariantCulture, "MQTT CONNACK error code {0}.", code);
            }
        }

        private static byte[] WrapPacket(byte fixedHeader, byte[] body)
        {
            using (MemoryStream ms = new MemoryStream(body.Length + 5))
            {
                ms.WriteByte(fixedHeader);
                int len = body.Length;
                do
                {
                    byte encoded = (byte)(len % 128);
                    len /= 128;
                    if (len > 0) encoded |= 0x80;
                    ms.WriteByte(encoded);
                } while (len > 0);
                ms.Write(body, 0, body.Length);
                return ms.ToArray();
            }
        }

        private static void WriteMqttString(Stream s, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value ?? "");
            if (bytes.Length > 65535)
                throw new InvalidOperationException("MQTT UTF-8 string exceeds 65535 bytes.");
            s.WriteByte((byte)((bytes.Length >> 8) & 0xFF));
            s.WriteByte((byte)(bytes.Length & 0xFF));
            s.Write(bytes, 0, bytes.Length);
        }
    }

    /// <summary>
    /// Formats MiniFanControl telemetry snapshots into Home Assistant MQTT Discovery payloads
    /// and compact state JSON documents.
    /// </summary>
    public static class HomeAssistantMqttFormatter
    {
        public struct DiscoveryEntry
        {
            public string Topic;
            public string Payload;
        }

        public static string BuildStateJson(
            FanStatus st,
            string apuMode,
            string sysMode,
            string hardwareProfile,
            bool isReadOnly,
            bool failsafeActive,
            bool hasDualFans,
            bool publishActiveApp = false,
            DateTime? nowUtc = null)
        {
            DateTime refNow = nowUtc ?? DateTime.UtcNow;
            bool hasSampledTs = (st.SampledUtc != DateTime.MinValue);
            DateTime sampleTs = hasSampledTs ? st.SampledUtc : refNow;
            string ts = sampleTs.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

            string biosPwr = (st.ModeCode == 1) ? "Performance"
                : (st.ModeCode == 2 ? "Silent"
                : (st.ModeCode == 0 ? "Balanced" : "Unknown"));

            bool cpuValid = st.HasValidCpuTemp
                && st.CpuTemp >= HardwareBackend.MIN_VALID_SENSOR_TEMP_C
                && st.CpuTemp <= HardwareBackend.MAX_VALID_SENSOR_TEMP_C;
            bool gpuValid = st.HasValidGpuTemp
                && st.GpuTemp >= HardwareBackend.MIN_VALID_SENSOR_TEMP_C
                && st.GpuTemp <= HardwareBackend.MAX_VALID_SENSOR_TEMP_C;
            bool powerValid = st.ApuPowerWatts > 0 || (!st.IsApuPowerEstimated && st.ApuPowerWatts >= 0 && (cpuValid || gpuValid));
            bool powerEstimated = powerValid && st.IsApuPowerEstimated;
            string powerQuality = !powerValid ? "unavailable" : (st.IsApuPowerEstimated ? "estimated" : "measured");

            double ageSec = hasSampledTs ? Math.Max(0.0, (refNow - st.SampledUtc).TotalSeconds) : -1.0;
            bool telemetryStale = !hasSampledTs
                || ageSec > SafetyPolicy.SensorStaleTimeout.TotalSeconds
                || (!cpuValid && !gpuValid);

            StringBuilder sb = new StringBuilder(720);
            sb.Append("{\"ts_utc\":\"").Append(SimpleJson.Escape(ts)).Append("\"");
            sb.Append(",\"telemetry_stale\":").Append(telemetryStale ? "true" : "false");
            sb.Append(",\"sample_age_s\":").Append(hasSampledTs ? ((int)Math.Round(ageSec)).ToString(CultureInfo.InvariantCulture) : "null");
            sb.Append(",\"cpu_temp_c\":").Append(cpuValid ? st.CpuTemp.ToString(CultureInfo.InvariantCulture) : "null");
            sb.Append(",\"gpu_temp_c\":").Append(gpuValid ? st.GpuTemp.ToString(CultureInfo.InvariantCulture) : "null");
            sb.Append(",\"cpu_temp_valid\":").Append(cpuValid ? "true" : "false");
            sb.Append(",\"gpu_temp_valid\":").Append(gpuValid ? "true" : "false");
            sb.Append(",\"ec_read_ok\":").Append(st.EcReadSucceeded ? "true" : "false");
            if (st.GpuHotspotTemp > 0)
                sb.Append(",\"gpu_hotspot_c\":").Append(st.GpuHotspotTemp.ToString(CultureInfo.InvariantCulture));
            if (st.NvmeTemp > 0)
                sb.Append(",\"nvme_temp_c\":").Append(st.NvmeTemp.ToString(CultureInfo.InvariantCulture));
            if (st.DdrTemp > 0 && !st.IsDdrEstimated)
                sb.Append(",\"ddr_temp_c\":").Append(st.DdrTemp.ToString(CultureInfo.InvariantCulture));
            if (st.AmbientTemp > 0)
                sb.Append(",\"ambient_temp_c\":").Append(st.AmbientTemp.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"apu_power_w\":").Append(powerValid ? st.ApuPowerWatts.ToString(CultureInfo.InvariantCulture) : "null");
            sb.Append(",\"apu_power_valid\":").Append(powerValid ? "true" : "false");
            sb.Append(",\"apu_power_estimated\":").Append(powerEstimated ? "true" : "false");
            sb.Append(",\"apu_power_quality\":\"").Append(powerQuality).Append("\"");
            sb.Append(",\"cpu_load_pct\":").Append(Math.Max(0, st.CpuLoadPct).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"gpu_load_pct\":").Append(Math.Max(0, st.GfxActivityPct).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"ram_load_pct\":").Append(Math.Max(0, st.RamLoadPct).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"apu_fan_rpm\":").Append(Math.Max(0, st.Fan1Rpm).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"apu_fan_pct\":").Append(Math.Max(0, st.Fan1Pct).ToString(CultureInfo.InvariantCulture));
            if (hasDualFans)
            {
                sb.Append(",\"sys_fan_rpm\":").Append(Math.Max(0, st.Fan2Rpm).ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"sys_fan_pct\":").Append(Math.Max(0, st.Fan2Pct).ToString(CultureInfo.InvariantCulture));
            }
            sb.Append(",\"apu_mode\":\"").Append(SimpleJson.Escape(string.IsNullOrEmpty(apuMode) ? (st.Mode ?? "Auto") : apuMode)).Append("\"");
            if (hasDualFans)
                sb.Append(",\"sys_mode\":\"").Append(SimpleJson.Escape(string.IsNullOrEmpty(sysMode) ? (st.Mode ?? "Auto") : sysMode)).Append("\"");
            sb.Append(",\"bios_power_mode\":\"").Append(SimpleJson.Escape(biosPwr)).Append("\"");
            sb.Append(",\"hardware_profile\":\"").Append(SimpleJson.Escape(hardwareProfile ?? "Unknown")).Append("\"");
            sb.Append(",\"read_only\":").Append(isReadOnly ? "true" : "false");
            sb.Append(",\"failsafe_active\":").Append(failsafeActive ? "true" : "false");
            sb.Append(",\"thermal_throttling\":").Append(st.IsThermalThrottling ? "true" : "false");
            if (publishActiveApp)
                sb.Append(",\"active_app\":\"").Append(SimpleJson.Escape(st.RtssProcessName ?? "")).Append("\"");
            if (st.Fps > 0)
                sb.Append(",\"fps\":").Append(st.Fps.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"version\":\"").Append(SimpleJson.Escape(MainForm.APP_VERSION)).Append("\"}");
            return sb.ToString();
        }

        public static List<string> BuildObsoleteDiscoveryTopics(MqttConfig cfg, bool hasDualFans)
        {
            List<string> topics = new List<string>();
            if (cfg == null) return topics;
            if (!hasDualFans)
            {
                string haPrefix = cfg.ResolvedHomeAssistantPrefix;
                string nodeId = cfg.ResolvedNodeId;
                topics.Add(haPrefix + "/sensor/" + nodeId + "/sys_fan_rpm/config");
                topics.Add(haPrefix + "/sensor/" + nodeId + "/sys_fan_pct/config");
            }
            return topics;
        }

        public static List<DiscoveryEntry> BuildDiscoveryEntries(MqttConfig cfg, string hardwareProfile, bool hasDualFans)
        {
            List<DiscoveryEntry> entries = new List<DiscoveryEntry>();
            if (cfg == null) return entries;

            string haPrefix = cfg.ResolvedHomeAssistantPrefix;
            string nodeId = cfg.ResolvedNodeId;
            string stateTopic = cfg.StateTopic;
            string availTopic = cfg.AvailabilityTopic;
            string devName = "MiniFanControl (" + nodeId + ")";
            string model = string.IsNullOrWhiteSpace(hardwareProfile) ? "AMD Ryzen Mini PC" : hardwareProfile;

            string deviceJson = string.Format(CultureInfo.InvariantCulture,
                "{{\"identifiers\":[\"minifancontrol_{0}\"],\"name\":\"{1}\",\"manufacturer\":\"MiniFanControl\",\"model\":\"{2}\",\"sw_version\":\"{3}\"}}",
                SimpleJson.Escape(nodeId),
                SimpleJson.Escape(devName),
                SimpleJson.Escape(model),
                SimpleJson.Escape(MainForm.APP_VERSION));

            AddSensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "cpu_temp", "CPU Temperature", "{{ value_json.cpu_temp_c | default(none) }}", "temperature", "measurement", "°C", "mdi:thermometer");
            AddSensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "gpu_temp", "iGPU Temperature", "{{ value_json.gpu_temp_c | default(none) }}", "temperature", "measurement", "°C", "mdi:expansion-card");
            AddSensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "nvme_temp", "NVMe Temperature", "{{ value_json.nvme_temp_c | default(none) }}", "temperature", "measurement", "°C", "mdi:harddisk");
            AddSensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "ddr_temp", "DDR5 RAM Temperature", "{{ value_json.ddr_temp_c | default(none) }}", "temperature", "measurement", "°C", "mdi:memory");
            AddSensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "apu_power", "APU Package Power", "{{ value_json.apu_power_w | default(none) }}", "power", "measurement", "W", "mdi:flash",
                "{{ {'valid': value_json.apu_power_valid, 'estimated': value_json.apu_power_estimated, 'quality': value_json.apu_power_quality} | tojson }}");
            AddSensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "cpu_load", "CPU Load", "{{ value_json.cpu_load_pct }}", null, "measurement", "%", "mdi:cpu-64-bit");
            AddSensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "gpu_load", "iGPU Load", "{{ value_json.gpu_load_pct }}", null, "measurement", "%", "mdi:expansion-card");
            AddSensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "ram_load", "RAM Load", "{{ value_json.ram_load_pct }}", null, "measurement", "%", "mdi:memory");
            AddSensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "apu_fan_rpm", "APU Fan Speed", "{{ value_json.apu_fan_rpm }}", null, "measurement", "RPM", "mdi:fan");
            AddSensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "apu_fan_pct", "APU Fan Duty", "{{ value_json.apu_fan_pct }}", null, "measurement", "%", "mdi:fan");
            if (hasDualFans)
            {
                AddSensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "sys_fan_rpm", "System Fan Speed", "{{ value_json.sys_fan_rpm }}", null, "measurement", "RPM", "mdi:fan");
                AddSensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "sys_fan_pct", "System Fan Duty", "{{ value_json.sys_fan_pct }}", null, "measurement", "%", "mdi:fan");
            }
            AddSensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "apu_mode", "APU Fan Mode", "{{ value_json.apu_mode }}", null, null, null, "mdi:tune");
            AddSensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "bios_power_mode", "BIOS Power Mode", "{{ value_json.bios_power_mode }}", null, null, null, "mdi:speedometer");

            AddBinarySensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "thermal_throttling", "Thermal Throttling", "{{ 'ON' if value_json.thermal_throttling else 'OFF' }}", "heat");
            AddBinarySensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "failsafe_active", "Safety Failsafe Active", "{{ 'ON' if value_json.failsafe_active else 'OFF' }}", "problem");
            AddBinarySensor(entries, haPrefix, nodeId, stateTopic, availTopic, deviceJson, "telemetry_stale", "Telemetry Stale", "{{ 'ON' if value_json.telemetry_stale else 'OFF' }}", "problem");

            return entries;
        }

        private static void AddSensor(
            List<DiscoveryEntry> list,
            string haPrefix,
            string nodeId,
            string stateTopic,
            string availTopic,
            string deviceJson,
            string objId,
            string name,
            string valueTemplate,
            string deviceClass,
            string stateClass,
            string unit,
            string icon,
            string jsonAttributesTemplate = null)
        {
            StringBuilder sb = new StringBuilder(360);
            sb.Append("{\"name\":\"").Append(SimpleJson.Escape(name)).Append("\"");
            sb.Append(",\"unique_id\":\"mfc_").Append(SimpleJson.Escape(nodeId)).Append("_").Append(SimpleJson.Escape(objId)).Append("\"");
            sb.Append(",\"state_topic\":\"").Append(SimpleJson.Escape(stateTopic)).Append("\"");
            sb.Append(",\"availability_topic\":\"").Append(SimpleJson.Escape(availTopic)).Append("\"");
            sb.Append(",\"payload_available\":\"online\",\"payload_not_available\":\"offline\"");
            sb.Append(",\"value_template\":\"").Append(SimpleJson.Escape(valueTemplate)).Append("\"");
            if (!string.IsNullOrEmpty(jsonAttributesTemplate))
            {
                sb.Append(",\"json_attributes_topic\":\"").Append(SimpleJson.Escape(stateTopic)).Append("\"");
                sb.Append(",\"json_attributes_template\":\"").Append(SimpleJson.Escape(jsonAttributesTemplate)).Append("\"");
            }
            if (!string.IsNullOrEmpty(deviceClass))
                sb.Append(",\"device_class\":\"").Append(SimpleJson.Escape(deviceClass)).Append("\"");
            if (!string.IsNullOrEmpty(stateClass))
                sb.Append(",\"state_class\":\"").Append(SimpleJson.Escape(stateClass)).Append("\"");
            if (!string.IsNullOrEmpty(unit))
                sb.Append(",\"unit_of_measurement\":\"").Append(SimpleJson.Escape(unit)).Append("\"");
            if (!string.IsNullOrEmpty(icon))
                sb.Append(",\"icon\":\"").Append(SimpleJson.Escape(icon)).Append("\"");
            sb.Append(",\"device\":").Append(deviceJson).Append("}");

            list.Add(new DiscoveryEntry
            {
                Topic = haPrefix + "/sensor/" + nodeId + "/" + objId + "/config",
                Payload = sb.ToString()
            });
        }

        private static void AddBinarySensor(
            List<DiscoveryEntry> list,
            string haPrefix,
            string nodeId,
            string stateTopic,
            string availTopic,
            string deviceJson,
            string objId,
            string name,
            string valueTemplate,
            string deviceClass)
        {
            StringBuilder sb = new StringBuilder(280);
            sb.Append("{\"name\":\"").Append(SimpleJson.Escape(name)).Append("\"");
            sb.Append(",\"unique_id\":\"mfc_").Append(SimpleJson.Escape(nodeId)).Append("_").Append(SimpleJson.Escape(objId)).Append("\"");
            sb.Append(",\"state_topic\":\"").Append(SimpleJson.Escape(stateTopic)).Append("\"");
            sb.Append(",\"availability_topic\":\"").Append(SimpleJson.Escape(availTopic)).Append("\"");
            sb.Append(",\"payload_available\":\"online\",\"payload_not_available\":\"offline\"");
            sb.Append(",\"payload_on\":\"ON\",\"payload_off\":\"OFF\"");
            sb.Append(",\"value_template\":\"").Append(SimpleJson.Escape(valueTemplate)).Append("\"");
            if (!string.IsNullOrEmpty(deviceClass))
                sb.Append(",\"device_class\":\"").Append(SimpleJson.Escape(deviceClass)).Append("\"");
            sb.Append(",\"device\":").Append(deviceJson).Append("}");

            list.Add(new DiscoveryEntry
            {
                Topic = haPrefix + "/binary_sensor/" + nodeId + "/" + objId + "/config",
                Payload = sb.ToString()
            });
        }
    }

    /// <summary>
    /// Non-blocking background MQTT 3.1.1 telemetry publisher for MiniFanControl GUI and
    /// MiniFanControlService. Never blocks the UI thread or HardwareWorker loop.
    /// </summary>
    public sealed class MqttTelemetryPublisher : IDisposable
    {
        private sealed class TelemetrySnapshot
        {
            public FanStatus Status;
            public string ApuMode;
            public string SysMode;
            public string HardwareProfile;
            public bool IsReadOnly;
            public bool FailsafeActive;
            public bool HasDualFans;
        }

        private readonly object _lock = new object();
        private MqttConfig _config = new MqttConfig();
        private TelemetrySnapshot _latestSnapshot;
        private Thread _worker;
        private readonly ManualResetEvent _wakeEvent = new ManualResetEvent(false);
        private volatile bool _stopRequested = false;
        private volatile bool _reconnectRequested = false;
        private volatile bool _disposed = false;

        private volatile bool _isConnected = false;
        private int _publishedCount = 0;
        private string _lastError = null;
        private DateTime _lastPublishedUtc = DateTime.MinValue;

        public bool IsEnabled
        {
            get { lock (_lock) { return _config.Enabled && !string.IsNullOrWhiteSpace(_config.Host); } }
        }

        public bool IsConnected { get { return _isConnected; } }
        public int PublishedCount { get { return Volatile.Read(ref _publishedCount); } }
        public string LastError { get { lock (_lock) { return _lastError; } } }
        public DateTime LastPublishedUtc { get { lock (_lock) { return _lastPublishedUtc; } } }

        public string GetStatusSummary()
        {
            lock (_lock)
            {
                if (!_config.Enabled) return "Disabled";
                if (string.IsNullOrWhiteSpace(_config.Host)) return "Enabled (No broker host set)";
                if (_isConnected)
                {
                    return string.Format(CultureInfo.InvariantCulture, "Connected ({0}:{1} • {2} msgs)",
                        _config.Host, _config.Port, Volatile.Read(ref _publishedCount));
                }
                if (!string.IsNullOrEmpty(_lastError))
                    return "Reconnecting (" + _lastError + ")";
                return string.Format(CultureInfo.InvariantCulture, "Connecting to {0}:{1}...", _config.Host, _config.Port);
            }
        }

        public void Configure(MqttConfig cfg)
        {
            if (_disposed) return;
            MqttConfig next = (cfg != null) ? cfg.Clone() : new MqttConfig();
            bool shouldStart = false;
            lock (_lock)
            {
                if (_config.StructurallyEquals(next))
                    return;
                _config = next;
                _lastError = null;
                _reconnectRequested = true;
                shouldStart = next.Enabled && !string.IsNullOrWhiteSpace(next.Host);
                if (shouldStart && _worker == null)
                {
                    _stopRequested = false;
                    _worker = new Thread(WorkerLoop)
                    {
                        IsBackground = true,
                        Name = "MiniFanControl.MqttPublisher"
                    };
                    _worker.Start();
                }
            }
            try { _wakeEvent.Set(); } catch { }
        }

        public void EnqueueSample(
            FanStatus st,
            string apuMode,
            string sysMode,
            string hardwareProfile,
            bool isReadOnly,
            bool failsafeActive,
            bool hasDualFans)
        {
            if (_disposed) return;
            lock (_lock)
            {
                if (!_config.Enabled || string.IsNullOrWhiteSpace(_config.Host))
                    return;
                _latestSnapshot = new TelemetrySnapshot
                {
                    Status = st,
                    ApuMode = apuMode,
                    SysMode = sysMode,
                    HardwareProfile = hardwareProfile,
                    IsReadOnly = isReadOnly,
                    FailsafeActive = failsafeActive,
                    HasDualFans = hasDualFans
                };
            }
        }

        /// <summary>
        /// Performs a synchronous one-shot broker connection test using an ephemeral non-retained
        /// test topic so production availability and retained Home Assistant discovery state are
        /// never left stale after the test disconnects.
        /// </summary>
        public static bool TestConnection(MqttConfig cfg, FanStatus sampleStatus, string hardwareProfile, bool hasDualFans, out string message)
        {
            message = "";
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.Host))
            {
                message = "Broker host is required.";
                return false;
            }

            TcpClient tcp = null;
            Stream stream = null;
            try
            {
                string connErr;
                if (!OpenAndHandshake(cfg, 4000, false, out tcp, out stream, out connErr))
                {
                    message = connErr;
                    return false;
                }

                int discoveryCount = cfg.HomeAssistantDiscovery
                    ? HomeAssistantMqttFormatter.BuildDiscoveryEntries(cfg, hardwareProfile, hasDualFans).Count
                    : 0;

                string ts = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
                string probePayload = string.Format(CultureInfo.InvariantCulture,
                    "{{\"test\":true,\"ts_utc\":\"{0}\",\"node_id\":\"{1}\",\"hardware_profile\":\"{2}\",\"ha_discovery_entities\":{3},\"version\":\"{4}\"}}",
                    SimpleJson.Escape(ts),
                    SimpleJson.Escape(cfg.ResolvedNodeId),
                    SimpleJson.Escape(hardwareProfile ?? "Unknown"),
                    discoveryCount,
                    SimpleJson.Escape(MainForm.APP_VERSION));

                const ushort testPacketId = 1;
                WritePacket(stream, MqttPacketCodec.BuildPublishPacketQos1(cfg.ConnectionTestTopic, probePayload, testPacketId, false));
                string pubAckErr;
                if (!MqttPacketCodec.TryReadPubAck(stream, testPacketId, out pubAckErr))
                {
                    message = "Broker connected and authenticated, but publish verification failed: " + pubAckErr;
                    return false;
                }
                WritePacket(stream, MqttPacketCodec.BuildDisconnectPacket());

                message = string.Format(CultureInfo.InvariantCulture,
                    "Connected, authenticated, and verified publish (QoS 1 PUBACK) on '{3}' ({0}:{1}{2}){4} — production availability untouched.",
                    cfg.Host.Trim(),
                    MqttConfig.ClampPort(cfg.Port),
                    cfg.UseTls ? " TLS" : "",
                    cfg.ConnectionTestTopic,
                    discoveryCount > 0 ? string.Format(CultureInfo.InvariantCulture, "; {0} HA discovery entities ready when enabled", discoveryCount) : "");
                return true;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return false;
            }
            finally
            {
                CloseTransport(ref tcp, ref stream, null, false);
            }
        }

        private static void PurgeDiscoveryTopics(Stream stream, HashSet<string> publishedTopics, HashSet<string> keepTopics)
        {
            if (stream == null || publishedTopics == null || publishedTopics.Count == 0) return;
            List<string> toPurge = new List<string>();
            foreach (string topic in publishedTopics)
            {
                if (keepTopics == null || !keepTopics.Contains(topic))
                    toPurge.Add(topic);
            }
            for (int i = 0; i < toPurge.Count; i++)
            {
                WritePacket(stream, MqttPacketCodec.BuildPublishPacket(toPurge[i], "", true));
                publishedTopics.Remove(toPurge[i]);
            }
        }

        private void WorkerLoop()
        {
            TcpClient tcp = null;
            Stream stream = null;
            MqttConfig activeCfg = null;
            bool discoverySent = false;
            bool? lastDiscoveryDualFans = null;
            HashSet<string> publishedDiscoveryTopics = new HashSet<string>(StringComparer.Ordinal);
            DateTime lastPublishUtc = DateTime.MinValue;
            DateTime lastPingUtc = DateTime.MinValue;
            int backoffSeconds = 5;

            try
            {
                while (!_stopRequested)
                {
                    MqttConfig desiredCfg;
                    TelemetrySnapshot snap;
                    bool forceReconnect;
                    lock (_lock)
                    {
                        desiredCfg = _config.Clone();
                        snap = _latestSnapshot;
                        forceReconnect = _reconnectRequested;
                        _reconnectRequested = false;
                    }

                    if (!desiredCfg.Enabled || string.IsNullOrWhiteSpace(desiredCfg.Host))
                    {
                        if (stream != null && !desiredCfg.HomeAssistantDiscovery && publishedDiscoveryTopics.Count > 0)
                        {
                            try { PurgeDiscoveryTopics(stream, publishedDiscoveryTopics, null); } catch { }
                        }
                        CloseTransport(ref tcp, ref stream, activeCfg, true);
                        _isConnected = false;
                        activeCfg = null;
                        discoverySent = false;
                        lastDiscoveryDualFans = null;
                        backoffSeconds = 5;
                        _wakeEvent.WaitOne(1000);
                        _wakeEvent.Reset();
                        continue;
                    }

                    if (forceReconnect && tcp != null)
                    {
                        // If HA discovery was disabled or identity (NodeId / HaPrefix) changed on the same broker,
                        // purge obsolete retained discovery entities before reconnecting.
                        if (stream != null && activeCfg != null && publishedDiscoveryTopics.Count > 0)
                        {
                            bool sameBroker = string.Equals(activeCfg.Host ?? "", desiredCfg.Host ?? "", StringComparison.OrdinalIgnoreCase)
                                && MqttConfig.ClampPort(activeCfg.Port) == MqttConfig.ClampPort(desiredCfg.Port);
                            bool identityChanged = !string.Equals(activeCfg.ResolvedNodeId, desiredCfg.ResolvedNodeId, StringComparison.Ordinal)
                                || !string.Equals(activeCfg.ResolvedHomeAssistantPrefix, desiredCfg.ResolvedHomeAssistantPrefix, StringComparison.Ordinal);
                            if (sameBroker && (!desiredCfg.HomeAssistantDiscovery || identityChanged))
                            {
                                try { PurgeDiscoveryTopics(stream, publishedDiscoveryTopics, null); } catch { }
                            }
                        }
                        CloseTransport(ref tcp, ref stream, activeCfg, true);
                        _isConnected = false;
                        discoverySent = false;
                        lastDiscoveryDualFans = null;
                        backoffSeconds = 5;
                    }

                    if (tcp == null || stream == null || !tcp.Connected)
                    {
                        CloseTransport(ref tcp, ref stream, activeCfg, false);
                        _isConnected = false;
                        string err;
                        if (!OpenAndHandshake(desiredCfg, 4000, true, out tcp, out stream, out err))
                        {
                            lock (_lock) { _lastError = err; }
                            int waitMs = backoffSeconds * 1000;
                            backoffSeconds = Math.Min(60, backoffSeconds * 2);
                            _wakeEvent.WaitOne(waitMs);
                            _wakeEvent.Reset();
                            continue;
                        }

                        activeCfg = desiredCfg;
                        _isConnected = true;
                        discoverySent = false;
                        lastDiscoveryDualFans = null;
                        backoffSeconds = 5;
                        lastPingUtc = DateTime.UtcNow;
                        lock (_lock) { _lastError = null; }

                        try
                        {
                            WritePacket(stream, MqttPacketCodec.BuildPublishPacket(activeCfg.AvailabilityTopic, "online", true));
                        }
                        catch (Exception ex)
                        {
                            lock (_lock) { _lastError = ex.Message; }
                            CloseTransport(ref tcp, ref stream, activeCfg, false);
                            _isConnected = false;
                            continue;
                        }
                    }

                    DateTime nowUtc = DateTime.UtcNow;
                    int intervalSec = MqttConfig.ClampInterval(activeCfg.PublishIntervalSeconds);

                    if (snap != null && lastDiscoveryDualFans.HasValue && lastDiscoveryDualFans.Value != snap.HasDualFans)
                    {
                        discoverySent = false;
                    }

                    if (snap != null && ((nowUtc - lastPublishUtc).TotalSeconds >= intervalSec || !discoverySent))
                    {
                        try
                        {
                            if (activeCfg.HomeAssistantDiscovery && !discoverySent)
                            {
                                List<HomeAssistantMqttFormatter.DiscoveryEntry> disc = HomeAssistantMqttFormatter.BuildDiscoveryEntries(
                                    activeCfg, snap.HardwareProfile, snap.HasDualFans);
                                HashSet<string> nextTopics = new HashSet<string>(StringComparer.Ordinal);
                                for (int i = 0; i < disc.Count; i++)
                                {
                                    WritePacket(stream, MqttPacketCodec.BuildPublishPacket(disc[i].Topic, disc[i].Payload, true));
                                    nextTopics.Add(disc[i].Topic);
                                    publishedDiscoveryTopics.Add(disc[i].Topic);
                                }
                                PurgeDiscoveryTopics(stream, publishedDiscoveryTopics, nextTopics);
                                List<string> obsoleteTopics = HomeAssistantMqttFormatter.BuildObsoleteDiscoveryTopics(activeCfg, snap.HasDualFans);
                                for (int i = 0; i < obsoleteTopics.Count; i++)
                                {
                                    WritePacket(stream, MqttPacketCodec.BuildPublishPacket(obsoleteTopics[i], "", true));
                                }
                                discoverySent = true;
                                lastDiscoveryDualFans = snap.HasDualFans;
                            }
                            else if (!activeCfg.HomeAssistantDiscovery)
                            {
                                if (publishedDiscoveryTopics.Count > 0)
                                {
                                    PurgeDiscoveryTopics(stream, publishedDiscoveryTopics, null);
                                }
                                discoverySent = true;
                                lastDiscoveryDualFans = snap.HasDualFans;
                            }

                            string stateJson = HomeAssistantMqttFormatter.BuildStateJson(
                                snap.Status, snap.ApuMode, snap.SysMode,
                                snap.HardwareProfile, snap.IsReadOnly, snap.FailsafeActive, snap.HasDualFans,
                                activeCfg.PublishActiveApp, nowUtc);
                            WritePacket(stream, MqttPacketCodec.BuildPublishPacket(activeCfg.StateTopic, stateJson, false));
                            lastPublishUtc = nowUtc;
                            lastPingUtc = nowUtc;
                            Interlocked.Increment(ref _publishedCount);
                            lock (_lock)
                            {
                                _lastPublishedUtc = nowUtc;
                                _lastError = null;
                            }
                        }
                        catch (Exception ex)
                        {
                            lock (_lock) { _lastError = ex.Message; }
                            CloseTransport(ref tcp, ref stream, activeCfg, false);
                            _isConnected = false;
                            continue;
                        }
                    }
                    else if ((nowUtc - lastPingUtc).TotalSeconds >= 30)
                    {
                        try
                        {
                            WritePacket(stream, MqttPacketCodec.BuildPingReqPacket());
                            lastPingUtc = nowUtc;
                            DrainIncomingBytes(tcp, stream);
                        }
                        catch (Exception ex)
                        {
                            lock (_lock) { _lastError = ex.Message; }
                            CloseTransport(ref tcp, ref stream, activeCfg, false);
                            _isConnected = false;
                            continue;
                        }
                    }

                    _wakeEvent.WaitOne(500);
                    _wakeEvent.Reset();
                }
            }
            finally
            {
                CloseTransport(ref tcp, ref stream, activeCfg, true);
                _isConnected = false;
            }
        }

        private static void DrainIncomingBytes(TcpClient tcp, Stream stream)
        {
            if (tcp == null || stream == null) return;
            try
            {
                if (tcp.Available > 0)
                {
                    byte[] sink = new byte[Math.Min(512, tcp.Available)];
                    int drained = stream.Read(sink, 0, sink.Length);
                    if (drained <= 0) return;
                }
            }
            catch { }
        }

        private static bool OpenAndHandshake(MqttConfig cfg, int timeoutMs, bool registerAvailabilityLwt, out TcpClient tcp, out Stream stream, out string error)
        {
            tcp = null;
            stream = null;
            error = null;
            TcpClient client = null;
            Stream activeStream = null;
            try
            {
                string host = cfg.Host.Trim();
                int port = MqttConfig.ClampPort(cfg.Port);

                client = new TcpClient();
                IAsyncResult ar = client.BeginConnect(host, port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs))
                {
                    try { client.Close(); } catch { }
                    client = null;
                    error = string.Format(CultureInfo.InvariantCulture, "Connection timed out ({0}:{1}).", host, port);
                    return false;
                }
                client.EndConnect(ar);
                client.ReceiveTimeout = timeoutMs;
                client.SendTimeout = timeoutMs;
                client.NoDelay = true;

                activeStream = client.GetStream();
                if (cfg.UseTls)
                {
                    SslStream ssl = new SslStream(activeStream, false);
                    activeStream = ssl;
#if NET8_0_OR_GREATER
                    ssl.AuthenticateAsClient(host, null, SslProtocols.Tls12 | SslProtocols.Tls13, false);
#else
                    ssl.AuthenticateAsClient(host, null, SslProtocols.Tls12, false);
#endif
                }

                string clientId = "mfc_" + cfg.ResolvedNodeId + "_" + (Environment.TickCount & 0xFFFF).ToString("X4", CultureInfo.InvariantCulture);
                int keepAlive = Math.Max(60, MqttConfig.ClampInterval(cfg.PublishIntervalSeconds) * 3);
                byte[] connectPkt = MqttPacketCodec.BuildConnectPacket(
                    clientId,
                    cfg.Username,
                    cfg.Password,
                    registerAvailabilityLwt ? cfg.AvailabilityTopic : null,
                    registerAvailabilityLwt ? "offline" : null,
                    registerAvailabilityLwt,
                    keepAlive);

                WritePacket(activeStream, connectPkt);

                byte rc;
                string ackErr;
                if (!MqttPacketCodec.TryReadConnAck(activeStream, out rc, out ackErr))
                {
                    try { activeStream.Dispose(); } catch { }
                    try { client.Close(); } catch { }
                    error = ackErr;
                    return false;
                }

                tcp = client;
                stream = activeStream;
                client = null;
                activeStream = null;
                return true;
            }
            catch (Exception ex)
            {
                if (activeStream != null) { try { activeStream.Dispose(); } catch { } }
                if (client != null) { try { client.Close(); } catch { } }
                error = ex.Message;
                return false;
            }
        }

        private static void WritePacket(Stream stream, byte[] packet)
        {
            stream.Write(packet, 0, packet.Length);
            stream.Flush();
        }

        private static void CloseTransport(ref TcpClient tcp, ref Stream stream, MqttConfig cfg, bool sendGracefulOffline)
        {
            if (stream != null)
            {
                if (sendGracefulOffline && cfg != null)
                {
                    try
                    {
                        WritePacket(stream, MqttPacketCodec.BuildPublishPacket(cfg.AvailabilityTopic, "offline", true));
                        WritePacket(stream, MqttPacketCodec.BuildDisconnectPacket());
                    }
                    catch { }
                }
                try { stream.Dispose(); } catch { }
                stream = null;
            }
            if (tcp != null)
            {
                try { tcp.Close(); } catch { }
                tcp = null;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _stopRequested = true;
            try { _wakeEvent.Set(); } catch { }
            Thread w;
            lock (_lock) { w = _worker; _worker = null; }
            if (w != null && w.IsAlive)
            {
                try { w.Join(1500); } catch { }
            }
            try { _wakeEvent.Close(); } catch { }
        }
    }
}
