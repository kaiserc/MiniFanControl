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

    public struct FrameGenTelemetry
    {
        public bool IsAvailable;
        public bool IsActive;
        public FrameGenTech Technology;
        public FrameGenHostKind Host;

        public string FormatBadge()
        {
            if (!IsAvailable || !IsActive)
                return "";
            switch (Technology)
            {
                case FrameGenTech.Dlss: return "DLSS FG";
                case FrameGenTech.XeSS: return "XeSS FG";
                case FrameGenTech.Fsr:  return "FSR FG";
                default:                return "";
            }
        }
    }

    /// <summary>
    /// 100% passive, hook-free read-only reader for CapFrameX's optional shared-memory
    /// frame-generation telemetry channels when CapFrameX is running alongside a game:
    /// - Vulkan layer: Local\CfxOsdVkFrameGenerationV1_&lt;pid&gt; (48-byte CFG1 block)
    /// - D3D11/12 hook V2: Local\CfxOsdHookStatusV1_&lt;pid&gt; (128-byte CHS1 block)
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

        public static FrameGenTelemetry SampleForProcess(int processId)
        {
            if (processId <= 0)
                return default(FrameGenTelemetry);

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

            result = new FrameGenTelemetry
            {
                IsAvailable = true,
                IsActive = (activity == 2 && tech >= 1 && tech <= 3),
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

            result = new FrameGenTelemetry
            {
                IsAvailable = true,
                IsActive = (activity == 2 && tech >= 1 && tech <= 3),
                Technology = (FrameGenTech)tech,
                Host = FrameGenHostKind.D3DHook
            };
            return true;
        }
    }
}
