using System;
using System.Runtime.InteropServices;

namespace MiniFanControl
{
    public enum FrameGenTech
    {
        Unknown = 0,
        Dlss = 1,
        XeSS = 2,
        Fsr = 3
    }

    public enum FrameGenHostKind
    {
        None = 0,
        D3DHook = 1,
        VulkanLayer = 2
    }

    public enum FrameGenState
    {
        Unavailable = 0,
        Detected = 1,
        Active = 2
    }

    public struct FrameGenTelemetry
    {
        public bool IsAvailable;
        public bool IsActive;
        public FrameGenState State;
        public FrameGenTech Technology;
        public FrameGenHostKind Host;
        public int FgMultiplier;      // 0 = unknown, 2 = 2x, 3 = 3x, 4 = 4x (from CapFrameX 1.9.3 CFF1 FrameCounts)
        public string UpscalerLabel;  // e.g. "FSR 3.1.5", "DLSS 3.8", "DLSS 3.8 + RR", "XeSS 2.0"
        public string FgVersion;      // e.g. "3.1.5" (from CapFrameX 1.9.3 CFV1 FidelityFx)

        public FrameGenState EffectiveState
        {
            get
            {
                if (!IsAvailable) return FrameGenState.Unavailable;
                if (IsActive || State == FrameGenState.Active) return FrameGenState.Active;
                if (State == FrameGenState.Detected || !string.IsNullOrEmpty(UpscalerLabel)) return FrameGenState.Detected;
                return FrameGenState.Unavailable;
            }
        }

        public string FormatStateLabel()
        {
            switch (EffectiveState)
            {
                case FrameGenState.Active: return "Active";
                case FrameGenState.Detected: return "Detected";
                default: return "Telemetry Unavailable";
            }
        }

        public string FormatBadge()
        {
            if (!IsAvailable)
                return "";

            string techName = "";
            switch (Technology)
            {
                case FrameGenTech.Dlss: techName = "DLSS FG"; break;
                case FrameGenTech.XeSS: techName = "XeSS FG"; break;
                case FrameGenTech.Fsr:  techName = "FSR FG"; break;
            }

            string fgPart = "";
            if (IsActive || State == FrameGenState.Active)
            {
                fgPart = techName;
                if (!string.IsNullOrEmpty(fgPart) && FgMultiplier >= 2 && FgMultiplier <= 4)
                {
                    fgPart = string.Format("{0} {1}x", fgPart, FgMultiplier);
                }
            }
            else if (State == FrameGenState.Detected && !string.IsNullOrEmpty(techName))
            {
                fgPart = techName + " (Detected)";
            }

            if (!string.IsNullOrEmpty(UpscalerLabel) && !string.IsNullOrEmpty(fgPart))
                return UpscalerLabel + " • " + fgPart;
            if (!string.IsNullOrEmpty(fgPart))
                return fgPart;
            return UpscalerLabel ?? "";
        }
    }

    internal struct FrameCountsSample
    {
        public ulong LastUpdateTickMs;
        public ulong DisplayedFrames;
        public ulong ProxyPresents;
        public ulong StreamlineFrames;
        public ulong FsrPreparedFrames;
        public ulong FsrGeneratedFrames;
        public ulong XessFrames;
    }

    /// <summary>
    /// 100% passive, hook-free read-only reader for CapFrameX's optional shared-memory
    /// frame-generation &amp; upscaler telemetry channels (v1.9.0 – v1.9.3.3) when CapFrameX is running alongside a game:
    /// - Vulkan layer: Local\CfxOsdVkFrameGenerationV1_&lt;pid&gt; (48B CFG1), FrameCountsV1 (80B CFF1),
    ///   FidelityFxV1 (136B CFV1), UpscalerUseV1 (72B CUU1)
    /// - D3D11/12 hook V2: Local\CfxOsdHookStatusV1_&lt;pid&gt; (128B CHS1), plus FrameCountsV1 / FidelityFxV1 / UpscalerUseV1
    /// Performs zero DLL injection, zero hooking, and zero writes; returns empty silently
    /// when CapFrameX is not installed or not running.
    /// </summary>
    public static class CapFrameXFrameGenReader
    {
        internal const int VK_BLOCK_SIZE = 48;
        internal const int VK_MAGIC = 0x31474643; // 'C','F','G','1'
        internal const int VK_VERSION = 1;
        internal const int VK_PUBLICATION_OFFSET = 16;
        internal const int VK_HEARTBEAT_OFFSET = 24;
        internal const int VK_TECH_OFFSET = 32;
        internal const int VK_ACTIVITY_OFFSET = 36;

        internal const int HOOK_V2_SIZE = 128;
        internal const int HOOK_MAGIC = 0x31534843; // 'C','H','S','1'
        internal const int HOOK_VERSION_V2 = 2;
        internal const int HOOK_HEARTBEAT_OFFSET = 16;
        internal const int HOOK_FG_OFFSET = 100;

        // CapFrameX 1.9.3+ Extended Passive Shared-Memory Blocks (Seqlock at offset 16)
        internal const int FRAME_COUNTS_SIZE = 80;
        internal const int FRAME_COUNTS_MAGIC = 0x31464643; // 'C','F','F','1'
        internal const int FRAME_COUNTS_VERSION = 1;
        internal const int FRAME_COUNTS_PUB_OFFSET = 16;
        internal const int FRAME_COUNTS_TICK_OFFSET = 24;
        internal const int FRAME_COUNTS_VALUES_OFFSET = 32;

        internal const int FFX_SIZE = 136;
        internal const int FFX_MAGIC = 0x31564643; // 'C','F','V','1'
        internal const int FFX_VERSION = 1;
        internal const int FFX_PUB_OFFSET = 16;
        internal const int FFX_EFFECTS_OFFSET = 24;
        internal const int FFX_EFFECT_SIZE = 56;
        internal const int FFX_NAME_OFFSET = 24;
        internal const int FFX_NAME_BYTES = 32;

        internal const int UPSCALER_SIZE = 72;
        internal const int UPSCALER_MAGIC = 0x31555543; // 'C','U','U','1'
        internal const int UPSCALER_VERSION = 1;
        internal const int UPSCALER_PUB_OFFSET = 16;
        internal const int UPSCALER_RUNTIMES_OFFSET = 24;
        internal const int UPSCALER_RUNTIME_SIZE = 16;

        internal const ulong HEARTBEAT_WINDOW_MS = 3000;
        private const uint FILE_MAP_READ = 0x0004;

        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr OpenFileMappingW(uint dwDesiredAccess, bool bInheritHandle, string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr MapViewOfFile(IntPtr hFileMappingObject, uint dwDesiredAccess, uint dwFileOffsetHigh, uint dwFileOffsetLow, UIntPtr dwNumberOfBytesToMap);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool UnmapViewOfFile(IntPtr lpBaseAddress);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        private static readonly object _cacheLock = new object();
        private static int _cachedPid = 0;
        private static DateTime _cachedAtUtc = DateTime.MinValue;
        private static FrameGenTelemetry _cached = default(FrameGenTelemetry);
        private static int _prevCountsPid = 0;
        private static FrameCountsSample _prevCounts = default(FrameCountsSample);
        private static bool _hasPrevCounts = false;

        internal static void ResetStateForTest()
        {
            lock (_cacheLock)
            {
                _cachedPid = 0;
                _cachedAtUtc = DateTime.MinValue;
                _cached = default(FrameGenTelemetry);
                _prevCountsPid = 0;
                _prevCounts = default(FrameCountsSample);
                _hasPrevCounts = false;
            }
        }

        public static FrameGenTelemetry SampleForProcess(int processId)
        {
            if (processId <= 0)
            {
                lock (_cacheLock)
                {
                    _cachedPid = 0;
                    _cached = default(FrameGenTelemetry);
                    _prevCountsPid = 0;
                    _prevCounts = default(FrameCountsSample);
                    _hasPrevCounts = false;
                }
                return default(FrameGenTelemetry);
            }

            DateTime nowUtc = DateTime.UtcNow;
            lock (_cacheLock)
            {
                if (processId == _cachedPid && (nowUtc - _cachedAtUtc).TotalMilliseconds < 1000)
                    return _cached;
            }

            FrameGenTelemetry result = default(FrameGenTelemetry);
            try
            {
                ulong nowTick = GetTickCount64();
                // Prefer Vulkan layer channel first (matches CapFrameX precedence for Vulkan titles)
                byte[] vkBlock = TryReadSharedMemory("Local\\CfxOsdVkFrameGenerationV1_" + processId, VK_BLOCK_SIZE, VK_PUBLICATION_OFFSET);
                if (vkBlock == null || !TryParseVulkanBlock(vkBlock, processId, nowTick, out result))
                {
                    byte[] hookBlock = TryReadSharedMemory("Local\\CfxOsdHookStatusV1_" + processId, HOOK_V2_SIZE, -1);
                    if (hookBlock != null)
                    {
                        TryParseHookStatusBlock(hookBlock, processId, nowTick, out result);
                    }
                }

                // CapFrameX 1.9.3+ passive enrichment: live FG multiplier + FSR / DLSS / XeSS versions
                string prefix = (result.Host == FrameGenHostKind.VulkanLayer) ? "Local\\CfxOsdVk" : "Local\\CfxOsdHook";
                TryEnrichWithExtendedBlocks(prefix, processId, nowTick, ref result);
                if (!result.IsAvailable && result.Host == FrameGenHostKind.None)
                {
                    TryEnrichWithExtendedBlocks("Local\\CfxOsdVk", processId, nowTick, ref result);
                }
            }
            catch
            {
                result = default(FrameGenTelemetry);
            }

            lock (_cacheLock)
            {
                _cachedPid = processId;
                _cachedAtUtc = nowUtc;
                _cached = result;
            }
            return result;
        }

        private static void TryEnrichWithExtendedBlocks(string channelPrefix, int processId, ulong nowTick, ref FrameGenTelemetry result)
        {
            byte[] countsBlock = TryReadSharedMemory(channelPrefix + "FrameCountsV1_" + processId, FRAME_COUNTS_SIZE, FRAME_COUNTS_PUB_OFFSET);
            FrameCountsSample curCounts;
            if (countsBlock != null && TryParseFrameCountsBlock(countsBlock, processId, nowTick, out curCounts))
            {
                int mult = 0;
                lock (_cacheLock)
                {
                    if (_hasPrevCounts && _prevCountsPid == processId && curCounts.LastUpdateTickMs > _prevCounts.LastUpdateTickMs)
                    {
                        mult = ComputeFgMultiplier(_prevCounts, curCounts, result.Technology);
                    }
                    _prevCountsPid = processId;
                    _prevCounts = curCounts;
                    _hasPrevCounts = true;
                }
                if (mult >= 2 && result.IsActive)
                    result.FgMultiplier = mult;
            }
            else
            {
                // Shared-memory channel disappeared (e.g. process terminated or CapFrameX closed):
                // clear stale previous-frame counts so a recycled PID never computes a bogus delta.
                lock (_cacheLock)
                {
                    if (_prevCountsPid == processId)
                    {
                        _prevCountsPid = 0;
                        _prevCounts = default(FrameCountsSample);
                        _hasPrevCounts = false;
                    }
                }
            }

            byte[] ffxBlock = TryReadSharedMemory(channelPrefix + "FidelityFxV1_" + processId, FFX_SIZE, FFX_PUB_OFFSET);
            string fsrUpVer, fsrFgVer;
            if (ffxBlock != null && TryParseFidelityFxBlock(ffxBlock, processId, nowTick, out fsrUpVer, out fsrFgVer))
            {
                if (!string.IsNullOrEmpty(fsrUpVer))
                {
                    result.IsAvailable = true;
                    result.UpscalerLabel = "FSR " + fsrUpVer;
                }
                if (!string.IsNullOrEmpty(fsrFgVer))
                {
                    result.FgVersion = fsrFgVer;
                }
            }

            if (string.IsNullOrEmpty(result.UpscalerLabel))
            {
                byte[] upBlock = TryReadSharedMemory(channelPrefix + "UpscalerUseV1_" + processId, UPSCALER_SIZE, UPSCALER_PUB_OFFSET);
                string upLabel;
                if (upBlock != null && TryParseUpscalerUseBlock(upBlock, processId, nowTick, out upLabel) && !string.IsNullOrEmpty(upLabel))
                {
                    result.IsAvailable = true;
                    result.UpscalerLabel = upLabel;
                }
            }
        }

        private static byte[] TryReadSharedMemory(string mappingName, int expectedSize, int seqlockOffset)
        {
            IntPtr mapping = IntPtr.Zero;
            IntPtr view = IntPtr.Zero;
            try
            {
                mapping = OpenFileMappingW(FILE_MAP_READ, false, mappingName);
                if (mapping == IntPtr.Zero)
                    return null;

                view = MapViewOfFile(mapping, FILE_MAP_READ, 0, 0, new UIntPtr((uint)expectedSize));
                if (view == IntPtr.Zero)
                    return null;

                byte[] buf = new byte[expectedSize];
                if (seqlockOffset >= 0 && seqlockOffset + 8 <= expectedSize)
                {
                    // Seqlock coherent snapshot (max 2 retries; odd publication counter = writer in progress)
                    for (int attempt = 0; attempt < 3; attempt++)
                    {
                        long seqBefore = Marshal.ReadInt64(view, seqlockOffset);
                        if ((seqBefore & 1L) != 0)
                            continue;
                        Marshal.Copy(view, buf, 0, expectedSize);
                        long seqAfter = Marshal.ReadInt64(view, seqlockOffset);
                        if (seqBefore == seqAfter && (seqAfter & 1L) == 0)
                            return buf;
                    }
                    return null;
                }

                Marshal.Copy(view, buf, 0, expectedSize);
                return buf;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (view != IntPtr.Zero) UnmapViewOfFile(view);
                if (mapping != IntPtr.Zero) CloseHandle(mapping);
            }
        }

        internal static bool IsHeartbeatFresh(ulong heartbeatTickMs, ulong nowTickMs)
        {
            if (heartbeatTickMs == 0) return false;
            if (nowTickMs < heartbeatTickMs) return true;
            return (nowTickMs - heartbeatTickMs) <= HEARTBEAT_WINDOW_MS;
        }

        internal static bool TryParseVulkanBlock(byte[] block, int expectedPid, ulong nowTickMs, out FrameGenTelemetry result)
        {
            result = default(FrameGenTelemetry);
            if (block == null || block.Length < VK_BLOCK_SIZE || expectedPid <= 0)
                return false;

            int magic = BitConverter.ToInt32(block, 0);
            int version = BitConverter.ToInt32(block, 4);
            int pid = BitConverter.ToInt32(block, 8);
            int size = BitConverter.ToInt32(block, 12);
            if (magic != VK_MAGIC || version != VK_VERSION || pid != expectedPid || size != VK_BLOCK_SIZE)
                return false;

            long publication = BitConverter.ToInt64(block, VK_PUBLICATION_OFFSET);
            if ((publication & 1L) != 0)
                return false;

            ulong hb = BitConverter.ToUInt64(block, VK_HEARTBEAT_OFFSET);
            if (!IsHeartbeatFresh(hb, nowTickMs))
                return false;

            uint tech = BitConverter.ToUInt32(block, VK_TECH_OFFSET);
            uint activity = BitConverter.ToUInt32(block, VK_ACTIVITY_OFFSET);
            if (tech > 3 || activity > 2)
                return false;

            FrameGenState fgState = (tech >= 1 && tech <= 3)
                ? (activity == 2 ? FrameGenState.Active : (activity == 1 ? FrameGenState.Detected : FrameGenState.Unavailable))
                : FrameGenState.Unavailable;

            result = new FrameGenTelemetry
            {
                IsAvailable = true,
                IsActive = (fgState == FrameGenState.Active),
                State = fgState,
                Technology = (FrameGenTech)(int)tech,
                Host = FrameGenHostKind.VulkanLayer
            };
            return true;
        }

        internal static bool TryParseHookStatusBlock(byte[] block, int expectedPid, ulong nowTickMs, out FrameGenTelemetry result)
        {
            result = default(FrameGenTelemetry);
            if (block == null || block.Length < HOOK_V2_SIZE || expectedPid <= 0)
                return false;

            int magic = BitConverter.ToInt32(block, 0);
            int version = BitConverter.ToInt32(block, 4);
            int pid = BitConverter.ToInt32(block, 8);
            if (magic != HOOK_MAGIC || version < HOOK_VERSION_V2 || pid != expectedPid)
                return false;

            long hbRaw = BitConverter.ToInt64(block, HOOK_HEARTBEAT_OFFSET);
            if (hbRaw <= 0 || !IsHeartbeatFresh(unchecked((ulong)hbRaw), nowTickMs))
                return false;

            int fg = BitConverter.ToInt32(block, HOOK_FG_OFFSET);
            int tech = fg & 0x3;
            int activity = (fg >> 2) & 0x3;
            if (tech > 3 || activity > 2)
                return false;

            FrameGenState fgState = (tech >= 1 && tech <= 3)
                ? (activity == 2 ? FrameGenState.Active : (activity == 1 ? FrameGenState.Detected : FrameGenState.Unavailable))
                : FrameGenState.Unavailable;

            result = new FrameGenTelemetry
            {
                IsAvailable = true,
                IsActive = (fgState == FrameGenState.Active),
                State = fgState,
                Technology = (FrameGenTech)tech,
                Host = FrameGenHostKind.D3DHook
            };
            return true;
        }

        internal static bool TryParseFrameCountsBlock(byte[] block, int expectedPid, ulong nowTickMs, out FrameCountsSample sample)
        {
            sample = default(FrameCountsSample);
            if (block == null || block.Length < FRAME_COUNTS_SIZE || expectedPid <= 0)
                return false;

            int magic = BitConverter.ToInt32(block, 0);
            int version = BitConverter.ToInt32(block, 4);
            int pid = BitConverter.ToInt32(block, 8);
            int size = BitConverter.ToInt32(block, 12);
            if (magic != FRAME_COUNTS_MAGIC || version != FRAME_COUNTS_VERSION || pid != expectedPid || size != FRAME_COUNTS_SIZE)
                return false;

            long pub = BitConverter.ToInt64(block, FRAME_COUNTS_PUB_OFFSET);
            if ((pub & 1L) != 0)
                return false;

            ulong tick = BitConverter.ToUInt64(block, FRAME_COUNTS_TICK_OFFSET);
            if (!IsHeartbeatFresh(tick, nowTickMs))
                return false;

            sample = new FrameCountsSample
            {
                LastUpdateTickMs = tick,
                DisplayedFrames = BitConverter.ToUInt64(block, FRAME_COUNTS_VALUES_OFFSET),
                ProxyPresents = BitConverter.ToUInt64(block, FRAME_COUNTS_VALUES_OFFSET + 8),
                StreamlineFrames = BitConverter.ToUInt64(block, FRAME_COUNTS_VALUES_OFFSET + 16),
                FsrPreparedFrames = BitConverter.ToUInt64(block, FRAME_COUNTS_VALUES_OFFSET + 24),
                FsrGeneratedFrames = BitConverter.ToUInt64(block, FRAME_COUNTS_VALUES_OFFSET + 32),
                XessFrames = BitConverter.ToUInt64(block, FRAME_COUNTS_VALUES_OFFSET + 40)
            };
            return true;
        }

        internal static int ComputeFgMultiplier(FrameCountsSample prev, FrameCountsSample cur, FrameGenTech tech)
        {
            if (cur.LastUpdateTickMs <= prev.LastUpdateTickMs)
                return 0;

            double ratio = 0.0;
            if (tech == FrameGenTech.Fsr)
            {
                ulong dGen = cur.FsrGeneratedFrames >= prev.FsrGeneratedFrames ? (cur.FsrGeneratedFrames - prev.FsrGeneratedFrames) : 0UL;
                ulong dBase = cur.FsrPreparedFrames >= prev.FsrPreparedFrames ? (cur.FsrPreparedFrames - prev.FsrPreparedFrames) : 0UL;
                if (dBase == 0 && cur.DisplayedFrames > prev.DisplayedFrames)
                    dBase = cur.DisplayedFrames - prev.DisplayedFrames;
                if (dGen > 0 && dBase > 0)
                    ratio = (double)(dBase + dGen) / (double)dBase;
            }
            else if (tech == FrameGenTech.Dlss)
            {
                ulong dDisp = cur.DisplayedFrames >= prev.DisplayedFrames ? (cur.DisplayedFrames - prev.DisplayedFrames) : 0UL;
                ulong dBase = cur.ProxyPresents >= prev.ProxyPresents ? (cur.ProxyPresents - prev.ProxyPresents) : 0UL;
                if (dBase == 0 && cur.StreamlineFrames > prev.StreamlineFrames)
                    dBase = cur.StreamlineFrames - prev.StreamlineFrames;
                if (dDisp > dBase && dBase > 0)
                    ratio = (double)dDisp / (double)dBase;
            }
            else if (tech == FrameGenTech.XeSS)
            {
                ulong dXess = cur.XessFrames >= prev.XessFrames ? (cur.XessFrames - prev.XessFrames) : 0UL;
                ulong dBase = cur.ProxyPresents >= prev.ProxyPresents ? (cur.ProxyPresents - prev.ProxyPresents) : 0UL;
                if (dXess > 0 && dBase > 0)
                    ratio = (double)(dBase + dXess) / (double)dBase;
            }

            if (ratio < 1.5 || ratio > 4.6)
                return 0;
            return Math.Max(2, Math.Min(4, (int)Math.Round(ratio)));
        }

        internal static bool TryParseFidelityFxBlock(byte[] block, int expectedPid, ulong nowTickMs, out string upscalerVersion, out string frameGenVersion)
        {
            upscalerVersion = "";
            frameGenVersion = "";
            if (block == null || block.Length < FFX_SIZE || expectedPid <= 0)
                return false;

            int magic = BitConverter.ToInt32(block, 0);
            int version = BitConverter.ToInt32(block, 4);
            int pid = BitConverter.ToInt32(block, 8);
            int size = BitConverter.ToInt32(block, 12);
            if (magic != FFX_MAGIC || version != FFX_VERSION || pid != expectedPid || size != FFX_SIZE)
                return false;

            long pub = BitConverter.ToInt64(block, FFX_PUB_OFFSET);
            if ((pub & 1L) != 0)
                return false;

            upscalerVersion = ReadFfxEffectVersion(block, FFX_EFFECTS_OFFSET, nowTickMs);
            frameGenVersion = ReadFfxEffectVersion(block, FFX_EFFECTS_OFFSET + FFX_EFFECT_SIZE, nowTickMs);
            return !string.IsNullOrEmpty(upscalerVersion) || !string.IsNullOrEmpty(frameGenVersion);
        }

        internal static string SanitizeFfxVersionString(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string trimmed = raw.Trim();
            if (trimmed.Length == 0) return "";
            char first = trimmed[0];
            bool startsAlnum = (first >= '0' && first <= '9')
                || (first >= 'A' && first <= 'Z')
                || (first >= 'a' && first <= 'z');
            if (!startsAlnum) return "";

            System.Text.StringBuilder sb = new System.Text.StringBuilder(24);
            for (int i = 0; i < trimmed.Length && sb.Length < 24; i++)
            {
                char c = trimmed[i];
                bool allowed = (c >= '0' && c <= '9')
                    || (c >= 'A' && c <= 'Z')
                    || (c >= 'a' && c <= 'z')
                    || c == '.' || c == '_' || c == '-' || c == '+' || c == ' ';
                if (!allowed)
                    break;
                if (c == ' ' && sb.Length > 0 && sb[sb.Length - 1] == ' ')
                    continue;
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        private static string ReadFfxEffectVersion(byte[] block, int effectOffset, ulong nowTickMs)
        {
            ulong tick = BitConverter.ToUInt64(block, effectOffset);
            if (!IsHeartbeatFresh(tick, nowTickMs))
                return "";
            uint source = BitConverter.ToUInt32(block, effectOffset + 16);
            if (source == 0)
                return "";

            int nameStart = effectOffset + FFX_NAME_OFFSET;
            int len = 0;
            while (len < FFX_NAME_BYTES && block[nameStart + len] != 0)
                len++;
            if (len == 0) return "";
            string raw = System.Text.Encoding.ASCII.GetString(block, nameStart, len).Trim();
            return SanitizeFfxVersionString(raw);
        }

        internal static bool TryParseUpscalerUseBlock(byte[] block, int expectedPid, ulong nowTickMs, out string label)
        {
            label = "";
            if (block == null || block.Length < UPSCALER_SIZE || expectedPid <= 0)
                return false;

            int magic = BitConverter.ToInt32(block, 0);
            int version = BitConverter.ToInt32(block, 4);
            int pid = BitConverter.ToInt32(block, 8);
            int size = BitConverter.ToInt32(block, 12);
            if (magic != UPSCALER_MAGIC || version != UPSCALER_VERSION || pid != expectedPid || size != UPSCALER_SIZE)
                return false;

            long pub = BitConverter.ToInt64(block, UPSCALER_PUB_OFFSET);
            if ((pub & 1L) != 0)
                return false;

            string dlssSr = ReadUpscalerRuntimeVersion(block, UPSCALER_RUNTIMES_OFFSET, nowTickMs);
            string dlssRr = ReadUpscalerRuntimeVersion(block, UPSCALER_RUNTIMES_OFFSET + UPSCALER_RUNTIME_SIZE, nowTickMs);
            string xess = ReadUpscalerRuntimeVersion(block, UPSCALER_RUNTIMES_OFFSET + 2 * UPSCALER_RUNTIME_SIZE, nowTickMs);

            if (!string.IsNullOrEmpty(dlssSr))
            {
                label = "DLSS " + dlssSr + (!string.IsNullOrEmpty(dlssRr) ? " + RR" : "");
                return true;
            }
            if (!string.IsNullOrEmpty(dlssRr))
            {
                label = "DLSS RR " + dlssRr;
                return true;
            }
            if (!string.IsNullOrEmpty(xess))
            {
                label = "XeSS " + xess;
                return true;
            }
            return false;
        }

        private static string ReadUpscalerRuntimeVersion(byte[] block, int rtOffset, ulong nowTickMs)
        {
            ulong tick = BitConverter.ToUInt64(block, rtOffset);
            if (!IsHeartbeatFresh(tick, nowTickMs))
                return "";
            ushort major = BitConverter.ToUInt16(block, rtOffset + 8);
            ushort minor = BitConverter.ToUInt16(block, rtOffset + 10);
            ushort patch = BitConverter.ToUInt16(block, rtOffset + 12);
            if (major == 0 && minor == 0)
                return "";
            return patch > 0
                ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}.{1}.{2}", major, minor, patch)
                : string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}.{1}", major, minor);
        }
    }
}
