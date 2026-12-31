using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MiniFanControl
{
    public struct CpuCoreTelemetry
    {
        public bool IsAvailable;
        public bool HasLiveClocks;        // True when clocks come from live hardware APERF/MPERF (PawnIO MSR or Windows PDH % Processor Performance)
        public int CoreCount;
        public int ThreadCount;
        public bool IsHybridCpu;          // True when cores span multiple Windows EfficiencyClass tiers (e.g. Zen5+Zen5c, Intel P+E)
        public string PerfCoreArchLabel;  // e.g. "Zen5", "Zen4", or "P"
        public string EffCoreArchLabel;   // e.g. "Zen5c", "Zen4c", or "E"
        public int[] CoreLoads;           // 0..100% per physical core
        public int[] CoreClocksMhz;       // Live active clock MHz per physical core
        public int[] CoreTemps;           // Per-physical-core temperature °C (0 when per-core diode unavailable)
        public bool[] CoreIsPerformance;  // True for Performance cores (Zen5 / P-core), false for Dense/Efficiency (Zen5c / E-core)
        public int[] ThreadLoads;         // 0..100% per logical thread
        public int[] ThreadClocksMhz;     // Live active clock MHz per logical thread
        public int[] ThreadCoreMap;       // Logical thread index -> physical core index
        public bool[] ThreadIsPerformance;// True for threads on Performance cores, false for threads on Dense/Efficiency cores
    }

    /// <summary>
    /// Native low-overhead per-core & per-thread CPU telemetry sensor.
    /// - Topology: kernel32!GetLogicalProcessorInformationEx(RelationProcessorCore)
    /// - Utilization: ntdll!NtQuerySystemInformation(SystemProcessorPerformanceInformation = 8)
    /// - Active Boost Clocks:
    ///   - Tier 0: HVCI-safe read-only PawnIO AMDFamily17.bin APERF/MPERF (0xC00000E8/0xC00000E7)
    ///   - Tier 1: Zero-driver native Win32 pdh.dll (\Processor Information(g,t)\% Processor Performance * MaxMhz),
    ///     kernel-computed from hardware APERF/MPERF on both AMD &amp; Intel (works in Read-Only mode without PawnIO)
    ///   - Tier 2: powrprof!CallNtPowerInformation fallback
    /// Zero WMI, zero NuGet dependencies, HVCI-safe.
    /// </summary>
    public static class CpuCoreSensor
    {
        private const int SystemProcessorPerformanceInformation = 8;
        private const int ProcessorInformation = 11;
        private const int RelationProcessorCore = 0;

        private const uint MSR_MPERF_RO = 0xC00000E7U;
        private const uint MSR_APERF_RO = 0xC00000E8U;

        private const uint PDH_FMT_DOUBLE = 0x00000200U;
        private const uint PDH_CSTATUS_VALID_DATA = 0x00000000U;
        private const uint PDH_CSTATUS_NEW_DATA = 0x00000001U;

        [StructLayout(LayoutKind.Explicit, Size = 16)]
        private struct PDH_FMT_COUNTERVALUE_DOUBLE
        {
            [FieldOffset(0)]
            public uint CStatus;
            [FieldOffset(8)]
            public double DoubleValue;
        }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhOpenQueryW(string szDataSource, IntPtr dwUserData, out IntPtr phQuery);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhAddEnglishCounterW(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

        [DllImport("pdh.dll")]
        private static extern uint PdhCollectQueryData(IntPtr hQuery);

        [DllImport("pdh.dll")]
        private static extern uint PdhGetFormattedCounterValue(IntPtr hCounter, uint dwFormat, out uint lpdwType, out PDH_FMT_COUNTERVALUE_DOUBLE pValue);

        [DllImport("pdh.dll")]
        private static extern uint PdhCloseQuery(IntPtr hQuery);

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION
        {
            public long IdleTime;
            public long KernelTime;
            public long UserTime;
            public long DpcTime;
            public long InterruptTime;
            public uint InterruptCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESSOR_POWER_INFORMATION
        {
            public uint Number;
            public uint MaxMhz;
            public uint CurrentMhz;
            public uint MhzLimit;
            public uint MaxIdleState;
            public uint CurrentIdleState;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GROUP_AFFINITY
        {
            public UIntPtr Mask;
            public ushort Group;
            public ushort Reserved0;
            public ushort Reserved1;
            public ushort Reserved2;
        }

        [DllImport("ntdll.dll")]
        private static extern int NtQuerySystemInformation(
            int systemInformationClass,
            IntPtr systemInformation,
            int systemInformationLength,
            out int returnLength);

        [DllImport("powrprof.dll")]
        private static extern uint CallNtPowerInformation(
            int informationLevel,
            IntPtr inputBuffer,
            int inputBufferLength,
            IntPtr outputBuffer,
            int outputBufferLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetLogicalProcessorInformationEx(
            int relationshipType,
            IntPtr buffer,
            ref uint returnedLength);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentThread();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetThreadGroupAffinity(
            IntPtr hThread,
            ref GROUP_AFFINITY groupAffinity,
            out GROUP_AFFINITY previousGroupAffinity);

        private sealed class CoreTopology
        {
            public int CoreCount;
            public int ThreadCount;
            public bool IsHybridCpu;
            public string PerfCoreArchLabel;
            public string EffCoreArchLabel;
            public int[][] CoreToThreads;
            public int[] ThreadToCore;
            public bool[] CoreIsPerformance;
            public bool[] ThreadIsPerformance;
            public ushort[] ThreadGroup;
            public int[] ThreadInGroupIndex;
            public ulong[] ThreadMask;
        }

        /// <summary>
        /// Resolves architecture-appropriate hybrid tier labels (e.g. Zen5 / Zen5c on Ryzen AI 300,
        /// Zen4 / Zen4c on Ryzen 7040/8040 Phoenix 2, or P / E on Intel hybrid processors).
        /// </summary>
        public static void ResolveHybridArchLabels(string processorName, bool isAmd, out string perfLabel, out string effLabel)
        {
            if (isAmd)
            {
                string name = processorName ?? "";
                if (name.IndexOf("AI 9", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("AI 7", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("AI 5", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("AI MAX", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("HX 3", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf(" 370", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf(" 365", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf(" 350", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf(" 340", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("9000", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    perfLabel = "Zen5";
                    effLabel = "Zen5c";
                    return;
                }
                if (name.IndexOf("7540", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("7440", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("8540", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("8440", StringComparison.OrdinalIgnoreCase) >= 0
                    || name.IndexOf("Z1", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    perfLabel = "Zen4";
                    effLabel = "Zen4c";
                    return;
                }
                perfLabel = "Perf";
                effLabel = "Dense";
                return;
            }
            perfLabel = "P";
            effLabel = "E";
        }

        private static string ReadProcessorNameString()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", false))
                {
                    if (key != null) return key.GetValue("ProcessorNameString") as string;
                }
            }
            catch { }
            return null;
        }

        private static readonly object _lock = new object();
        private static CoreTopology _topology;
        private static long[] _prevIdle;
        private static long[] _prevKernel;
        private static long[] _prevUser;
        private static bool _hasPrevTimes;

        private static ulong[] _prevMperf;
        private static ulong[] _prevAperf;
        private static ulong[] _prevMperfBracket;
        private static bool[] _hasPrevPerfMsr;
        private static int[] _lastThreadClocks;
        private static int[] _lastThreadLoads;
        private static int[] _lastCoreLoads;
        private static int[] _lastCoreClocks;
        private static IntPtr _pdhQuery = IntPtr.Zero;
        private static IntPtr[] _pdhPerfCounters = null;
        private static bool _pdhInitFailed = false;
        private static bool _pdhSeeded = false;

        /// <summary>
        /// Controls whether per-core/per-thread PawnIO APERF/MPERF MSR clock probing is active for the OSD overlay.
        /// Set automatically when ShowCpuCores or ShowCpuThreads is enabled on the overlay so there
        /// is zero MSR affinity-switching overhead when the per-core/thread grids are hidden.
        /// </summary>
        public static volatile bool EnablePerCoreClockProbing = false;

        /// <summary>
        /// Controls whether per-core PawnIO APERF/MPERF (or PDH) clock probing is active for the
        /// docked or popped-out Live Sensors Table. Kept separate from EnablePerCoreClockProbing
        /// so OSD settings updates never disable Live Sensors per-core clock sampling.
        /// </summary>
        public static volatile bool EnablePerCoreClockProbingForSensorsTable = false;

        /// <summary>
        /// When true, samples APERF/MPERF per logical thread; when false, samples once per physical core
        /// and shares the measured core frequency across its SMT sibling threads.
        /// </summary>
        public static volatile bool ProbePerThreadClocks = false;

        private static CoreTopology EnsureTopology()
        {
            if (_topology != null) return _topology;

            int logicalCount = Math.Max(1, Math.Min(64, Environment.ProcessorCount));
            List<int[]> cores = new List<int[]>(logicalCount);
            List<byte> coreEffClasses = new List<byte>(logicalCount);
            ushort[] grp = new ushort[logicalCount];
            int[] inGrpIdx = new int[logicalCount];
            ulong[] masks = new ulong[logicalCount];
            for (int t = 0; t < logicalCount; t++)
            {
                grp[t] = 0;
                inGrpIdx[t] = t;
                masks[t] = 1UL << (t % 64);
            }

            try
            {
                uint len = 0;
                GetLogicalProcessorInformationEx(RelationProcessorCore, IntPtr.Zero, ref len);
                if (len > 0 && len < 1024 * 1024)
                {
                    IntPtr buf = Marshal.AllocHGlobal((int)len);
                    try
                    {
                        if (GetLogicalProcessorInformationEx(RelationProcessorCore, buf, ref len))
                        {
                            int offset = 0;
                            while (offset + 48 <= len)
                            {
                                int rel = Marshal.ReadInt32(buf, offset);
                                int size = Marshal.ReadInt32(buf, offset + 4);
                                if (size <= 0 || offset + size > len) break;

                                if (rel == RelationProcessorCore)
                                {
                                    // PROCESSOR_RELATIONSHIP starts at offset + 8:
                                    // Flags(1) at +8, EfficiencyClass(1) at +9, Reserved[20], GroupCount(2) at +30, GroupMask[] at +32
                                    byte effClass = Marshal.ReadByte(buf, offset + 9);
                                    ushort groupCount = (ushort)Marshal.ReadInt16(buf, offset + 30);
                                    int maskOffset = offset + 32;
                                    List<int> coreThreads = new List<int>(2);
                                    for (int g = 0; g < groupCount && maskOffset + 16 <= offset + size; g++)
                                    {
                                        ulong mask = unchecked((ulong)Marshal.ReadInt64(buf, maskOffset));
                                        ushort groupIdx = (ushort)Marshal.ReadInt16(buf, maskOffset + 8);
                                        for (int bit = 0; bit < 64; bit++)
                                        {
                                            if ((mask & (1UL << bit)) != 0)
                                            {
                                                int logicalIdx = groupIdx * 64 + bit;
                                                if (logicalIdx >= 0 && logicalIdx < logicalCount)
                                                {
                                                    coreThreads.Add(logicalIdx);
                                                    grp[logicalIdx] = groupIdx;
                                                    inGrpIdx[logicalIdx] = bit;
                                                    masks[logicalIdx] = 1UL << bit;
                                                }
                                            }
                                        }
                                        maskOffset += 16;
                                    }
                                    if (coreThreads.Count > 0)
                                    {
                                        cores.Add(coreThreads.ToArray());
                                        coreEffClasses.Add(effClass);
                                    }
                                }

                                offset += size;
                            }
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buf);
                    }
                }
            }
            catch { }

            if (cores.Count == 0)
            {
                for (int i = 0; i < logicalCount; i++)
                {
                    cores.Add(new int[] { i });
                    coreEffClasses.Add(0);
                }
            }

            byte minEff = 255;
            byte maxEff = 0;
            for (int c = 0; c < coreEffClasses.Count; c++)
            {
                if (coreEffClasses[c] < minEff) minEff = coreEffClasses[c];
                if (coreEffClasses[c] > maxEff) maxEff = coreEffClasses[c];
            }
            bool isHybrid = (coreEffClasses.Count > 1 && maxEff > minEff);

            bool[] coreIsPerf = new bool[cores.Count];
            for (int c = 0; c < cores.Count; c++)
            {
                // Per Microsoft PROCESSOR_RELATIONSHIP docs: higher EfficiencyClass = higher performance (Zen5 / P-core)
                coreIsPerf[c] = !isHybrid || (coreEffClasses[c] == maxEff);
            }

            int[] threadToCore = new int[logicalCount];
            bool[] threadIsPerf = new bool[logicalCount];
            for (int c = 0; c < cores.Count; c++)
            {
                int[] ts = cores[c];
                for (int k = 0; k < ts.Length; k++)
                {
                    if (ts[k] >= 0 && ts[k] < logicalCount)
                    {
                        threadToCore[ts[k]] = c;
                        threadIsPerf[ts[k]] = coreIsPerf[c];
                    }
                }
            }

            string perfArchLbl, effArchLbl;
            ResolveHybridArchLabels(ReadProcessorNameString(), HardwareBackend.IsAmdCpuPlatform(), out perfArchLbl, out effArchLbl);

            _topology = new CoreTopology
            {
                CoreCount = cores.Count,
                ThreadCount = logicalCount,
                IsHybridCpu = isHybrid,
                PerfCoreArchLabel = perfArchLbl,
                EffCoreArchLabel = effArchLbl,
                CoreToThreads = cores.ToArray(),
                ThreadToCore = threadToCore,
                CoreIsPerformance = coreIsPerf,
                ThreadIsPerformance = threadIsPerf,
                ThreadGroup = grp,
                ThreadInGroupIndex = inGrpIdx,
                ThreadMask = masks
            };

            _prevIdle = new long[logicalCount];
            _prevKernel = new long[logicalCount];
            _prevUser = new long[logicalCount];
            _prevMperf = new ulong[logicalCount];
            _prevAperf = new ulong[logicalCount];
            _prevMperfBracket = new ulong[logicalCount];
            _hasPrevPerfMsr = new bool[logicalCount];
            _lastThreadClocks = new int[logicalCount];
            _lastThreadLoads = new int[logicalCount];
            _lastCoreLoads = new int[cores.Count];
            _lastCoreClocks = new int[cores.Count];
            return _topology;
        }

        private static void ClosePdhNoLock()
        {
            if (_pdhQuery != IntPtr.Zero)
            {
                try { PdhCloseQuery(_pdhQuery); } catch { }
                _pdhQuery = IntPtr.Zero;
            }
            _pdhPerfCounters = null;
            _pdhSeeded = false;
        }

        public static void Shutdown()
        {
            lock (_lock)
            {
                ClosePdhNoLock();
                _pdhInitFailed = false;
            }
        }

        public static void ResetState()
        {
            lock (_lock)
            {
                _hasPrevTimes = false;
                if (_hasPrevPerfMsr != null) Array.Clear(_hasPrevPerfMsr, 0, _hasPrevPerfMsr.Length);
                if (_prevMperfBracket != null) Array.Clear(_prevMperfBracket, 0, _prevMperfBracket.Length);
                if (_lastThreadClocks != null) Array.Clear(_lastThreadClocks, 0, _lastThreadClocks.Length);
                if (_lastThreadLoads != null) Array.Clear(_lastThreadLoads, 0, _lastThreadLoads.Length);
                if (_lastCoreLoads != null) Array.Clear(_lastCoreLoads, 0, _lastCoreLoads.Length);
                if (_lastCoreClocks != null) Array.Clear(_lastCoreClocks, 0, _lastCoreClocks.Length);
                ClosePdhNoLock();
                _pdhInitFailed = false;
            }
        }

        /// <summary>
        /// Computes active boost clock (MHz) from Windows' kernel-reported "% Processor Performance"
        /// counter (which is 100 * dAPERF / dMPERF) and nominal P0 base frequency (MaxMhz).
        /// </summary>
        public static int ComputeActiveClockFromPerfPercent(double perfPercent, int nominalP0Mhz)
        {
            if (nominalP0Mhz <= 0 || double.IsNaN(perfPercent) || double.IsInfinity(perfPercent) || perfPercent <= 0.0)
                return 0;
            double mhz = nominalP0Mhz * (perfPercent / 100.0);
            if (mhz >= 400.0 && mhz <= 7500.0)
                return (int)Math.Round(mhz);
            return 0;
        }

        private static bool TrySampleClocksViaPdhNoLock(CoreTopology topo, int[] osMaxMhz)
        {
            if (_pdhInitFailed || topo == null || osMaxMhz == null) return false;
            int nThreads = topo.ThreadCount;
            if (_pdhQuery == IntPtr.Zero)
            {
                IntPtr q;
                if (PdhOpenQueryW(null, IntPtr.Zero, out q) != 0 || q == IntPtr.Zero)
                {
                    _pdhInitFailed = true;
                    return false;
                }
                IntPtr[] counters = new IntPtr[nThreads];
                int added = 0;
                for (int t = 0; t < nThreads; t++)
                {
                    string path = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "\\Processor Information({0},{1})\\% Processor Performance",
                        topo.ThreadGroup[t], topo.ThreadInGroupIndex[t]);
                    IntPtr hC;
                    if (PdhAddEnglishCounterW(q, path, IntPtr.Zero, out hC) == 0 && hC != IntPtr.Zero)
                    {
                        counters[t] = hC;
                        added++;
                    }
                }
                if (added == 0)
                {
                    try { PdhCloseQuery(q); } catch { }
                    _pdhInitFailed = true;
                    return false;
                }
                _pdhQuery = q;
                _pdhPerfCounters = counters;
                _pdhSeeded = false;
            }

            if (PdhCollectQueryData(_pdhQuery) != 0)
                return false;

            if (!_pdhSeeded)
            {
                _pdhSeeded = true;
                return false;
            }

            bool anyValid = false;
            for (int t = 0; t < nThreads && t < _pdhPerfCounters.Length; t++)
            {
                IntPtr hC = _pdhPerfCounters[t];
                if (hC == IntPtr.Zero) continue;
                uint cType;
                PDH_FMT_COUNTERVALUE_DOUBLE val;
                if (PdhGetFormattedCounterValue(hC, PDH_FMT_DOUBLE, out cType, out val) == 0
                    && (val.CStatus == PDH_CSTATUS_VALID_DATA || val.CStatus == PDH_CSTATUS_NEW_DATA))
                {
                    int nom = osMaxMhz[t] > 0 ? osMaxMhz[t] : 2000;
                    int mhz = ComputeActiveClockFromPerfPercent(val.DoubleValue, nom);
                    if (mhz > 0)
                    {
                        _lastThreadClocks[t] = mhz;
                        anyValid = true;
                    }
                }
            }
            return anyValid;
        }

        private const ulong MinAperfMperfDeltaCycles = 50000UL;
        private const ulong MaxSaneCounterDelta = 0x000FFFFFFFFFFFFFUL;
        private const double MaxSaneCoreClockMhz = 6500.0;

        /// <summary>
        /// Computes active core clock (MHz) from an AMD/x86 APERF/MPERF delta pair and nominal P0 frequency.
        /// Both MPERF and APERF count only in C0, so P0 * (dAperf / dMperf) yields actual active boost clock.
        /// </summary>
        public static int ComputeActiveClockFromAperfMperf(ulong prevAperf, ulong curAperf, ulong prevMperf, ulong curMperf, int nominalP0Mhz)
        {
            return ComputeBracketedActiveClockFromAperfMperf(prevAperf, curAperf, prevMperf, curMperf, 0UL, 0UL, nominalP0Mhz);
        }

        /// <summary>
        /// Computes active core clock (MHz) from bracketed MPERF1 -> APERF -> MPERF2 reads, rejecting
        /// samples where OS preemption or short C6 wakeups make bracket skew significant relative to dMperf.
        /// </summary>
        public static int ComputeBracketedActiveClockFromAperfMperf(
            ulong prevAperf, ulong curAperf,
            ulong prevMperf, ulong curMperf,
            ulong prevBracketMperf, ulong curBracketMperf,
            int nominalP0Mhz)
        {
            if (nominalP0Mhz <= 0) return 0;
            ulong dMperf = unchecked(curMperf - prevMperf);
            ulong dAperf = unchecked(curAperf - prevAperf);
            if (dMperf < MinAperfMperfDeltaCycles || dAperf == 0UL) return 0;
            if (dMperf > MaxSaneCounterDelta || dAperf > MaxSaneCounterDelta) return 0;
            ulong totalBracket = unchecked(prevBracketMperf + curBracketMperf);
            if (totalBracket < prevBracketMperf) return 0; // overflow guard
            if (totalBracket > 0UL && (totalBracket > (ulong.MaxValue / 20UL) || dMperf <= totalBracket * 20UL))
                return 0;
            double mhz = nominalP0Mhz * ((double)dAperf / (double)dMperf);
            if (mhz >= 400.0 && mhz <= MaxSaneCoreClockMhz)
                return (int)Math.Round(mhz);
            return 0;
        }

        private static bool TryReadThreadAperfMperf(CoreTopology topo, int logicalIdx, int nominalP0Mhz, out ulong aperf, out ulong mperf, out ulong bracketMperf)
        {
            aperf = 0;
            mperf = 0;
            bracketMperf = 0;
            if (logicalIdx < 0 || logicalIdx >= topo.ThreadCount) return false;

            // Maximum unpreempted MPERF1 -> APERF -> MPERF2 bracket (~150 us scaled by nominal P0 clock).
            // Any wider gap indicates an OS interrupt/DPC/preemption between separate PawnIO IOCTLs
            // (which predominantly lands on Core 0 and otherwise produces spurious 5.7-7.5 GHz spikes).
            ulong maxBracketCycles = (ulong)Math.Max(2000, nominalP0Mhz) * 150UL;

            IntPtr hThread = GetCurrentThread();
            GROUP_AFFINITY target = new GROUP_AFFINITY
            {
                Mask = new UIntPtr(topo.ThreadMask[logicalIdx]),
                Group = topo.ThreadGroup[logicalIdx]
            };
            GROUP_AFFINITY prev = default(GROUP_AFFINITY);
            bool pinned = false;
            try
            {
                pinned = SetThreadGroupAffinity(hThread, ref target, out prev);
                if (!pinned) return false;

                for (int attempt = 0; attempt < 2; attempt++)
                {
                    ulong m1, a, m2;
                    if (!PawnIoDriver.TryReadAmdMsr(MSR_MPERF_RO, out m1)) return false;
                    if (!PawnIoDriver.TryReadAmdMsr(MSR_APERF_RO, out a)) return false;
                    if (!PawnIoDriver.TryReadAmdMsr(MSR_MPERF_RO, out m2)) return false;
                    if (m1 == 0UL && a == 0UL && m2 == 0UL) return false;

                    ulong span = unchecked(m2 - m1);
                    if (span <= maxBracketCycles)
                    {
                        aperf = a;
                        mperf = unchecked(m1 + (span >> 1));
                        bracketMperf = span;
                        return true;
                    }
                }
                return false;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (pinned && prev.Mask != UIntPtr.Zero)
                {
                    try
                    {
                        GROUP_AFFINITY dummy;
                        SetThreadGroupAffinity(hThread, ref prev, out dummy);
                    }
                    catch { }
                }
            }
        }

        public static CpuCoreTelemetry Sample(int packageClockMhz = 0, bool allowMsrClockProbe = false, bool allowPdhClockProbe = true)
        {
            lock (_lock)
            {
                CoreTopology topo = EnsureTopology();
                int nThreads = topo.ThreadCount;
                int nCores = topo.CoreCount;

                // 1. Sample per-logical-processor CPU times via ntdll!NtQuerySystemInformation(8)
                bool timesOk = false;
                int structSize = Marshal.SizeOf(typeof(SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION));
                int totalBytes = structSize * nThreads;
                IntPtr buf = Marshal.AllocHGlobal(totalBytes);
                try
                {
                    int retLen;
                    if (NtQuerySystemInformation(SystemProcessorPerformanceInformation, buf, totalBytes, out retLen) == 0 && retLen >= structSize)
                    {
                        int count = Math.Min(nThreads, retLen / structSize);
                        for (int i = 0; i < count; i++)
                        {
                            IntPtr itemPtr = new IntPtr(buf.ToInt64() + i * structSize);
                            var info = (SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION)Marshal.PtrToStructure(itemPtr, typeof(SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION));
                            if (_hasPrevTimes)
                            {
                                long dIdle = info.IdleTime - _prevIdle[i];
                                long dKernel = info.KernelTime - _prevKernel[i];
                                long dUser = info.UserTime - _prevUser[i];
                                long dTotal = dKernel + dUser;
                                if (dTotal > 0)
                                {
                                    long dBusy = dTotal - dIdle;
                                    if (dBusy < 0) dBusy = 0;
                                    int pct = (int)Math.Round((dBusy * 100.0) / dTotal);
                                    _lastThreadLoads[i] = Math.Max(0, Math.Min(100, pct));
                                }
                            }
                            _prevIdle[i] = info.IdleTime;
                            _prevKernel[i] = info.KernelTime;
                            _prevUser[i] = info.UserTime;
                        }
                        _hasPrevTimes = true;
                        timesOk = true;
                    }
                }
                catch { }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }

                // 2. Query nominal P0 & OS-reported frequency via powrprof!CallNtPowerInformation(11)
                int[] osMaxMhz = new int[nThreads];
                int[] osCurMhz = new int[nThreads];
                int ppiSize = Marshal.SizeOf(typeof(PROCESSOR_POWER_INFORMATION));
                int ppiBytes = ppiSize * nThreads;
                IntPtr ppiBuf = Marshal.AllocHGlobal(ppiBytes);
                try
                {
                    if (CallNtPowerInformation(ProcessorInformation, IntPtr.Zero, 0, ppiBuf, ppiBytes) == 0)
                    {
                        for (int i = 0; i < nThreads; i++)
                        {
                            IntPtr p = new IntPtr(ppiBuf.ToInt64() + i * ppiSize);
                            var ppi = (PROCESSOR_POWER_INFORMATION)Marshal.PtrToStructure(p, typeof(PROCESSOR_POWER_INFORMATION));
                            osMaxMhz[i] = (int)ppi.MaxMhz;
                            osCurMhz[i] = (int)ppi.CurrentMhz;
                        }
                    }
                }
                catch { }
                finally
                {
                    Marshal.FreeHGlobal(ppiBuf);
                }

                // 3. Tier-0 HVCI-safe read-only PawnIO AMDFamily17 APERF/MPERF active boost clock per core/thread
                bool probePerCore = EnablePerCoreClockProbing || EnablePerCoreClockProbingForSensorsTable;
                bool usePawnMsr = allowMsrClockProbe
                    && probePerCore
                    && NativeInpOut.ActiveDriver == HardwareDriverEngine.PawnIO
                    && PawnIoDriver.HasAmdSmnModule;

                bool msrAnyReadOk = false;
                bool liveClocksUpdated = false;
                if (usePawnMsr)
                {
                    if (ProbePerThreadClocks)
                    {
                        for (int t = 0; t < nThreads; t++)
                        {
                            int nom = osMaxMhz[t] > 0 ? osMaxMhz[t] : 2000;
                            ulong aperf, mperf, bracket;
                            if (TryReadThreadAperfMperf(topo, t, nom, out aperf, out mperf, out bracket))
                            {
                                msrAnyReadOk = true;
                                if (_hasPrevPerfMsr[t])
                                {
                                    ulong dMperf = unchecked(mperf - _prevMperf[t]);
                                    ulong totalBracket = unchecked(_prevMperfBracket[t] + bracket);
                                    bool enoughWindow = dMperf >= MinAperfMperfDeltaCycles
                                        && (totalBracket == 0UL || (totalBracket <= (ulong.MaxValue / 20UL) && dMperf > totalBracket * 20UL));
                                    if (enoughWindow)
                                    {
                                        int mhz = ComputeBracketedActiveClockFromAperfMperf(
                                            _prevAperf[t], aperf, _prevMperf[t], mperf, _prevMperfBracket[t], bracket, nom);
                                        if (mhz > 0)
                                        {
                                            _lastThreadClocks[t] = mhz;
                                            liveClocksUpdated = true;
                                        }
                                        _prevAperf[t] = aperf;
                                        _prevMperf[t] = mperf;
                                        _prevMperfBracket[t] = bracket;
                                    }
                                }
                                else
                                {
                                    _prevAperf[t] = aperf;
                                    _prevMperf[t] = mperf;
                                    _prevMperfBracket[t] = bracket;
                                    _hasPrevPerfMsr[t] = true;
                                }
                            }
                        }
                    }
                    else
                    {
                        for (int c = 0; c < nCores; c++)
                        {
                            int[] threads = topo.CoreToThreads[c];
                            if (threads == null || threads.Length == 0) continue;
                            int t0 = threads[0];
                            int nom = osMaxMhz[t0] > 0 ? osMaxMhz[t0] : 2000;
                            ulong aperf, mperf, bracket;
                            if (TryReadThreadAperfMperf(topo, t0, nom, out aperf, out mperf, out bracket))
                            {
                                msrAnyReadOk = true;
                                if (_hasPrevPerfMsr[t0])
                                {
                                    ulong dMperf = unchecked(mperf - _prevMperf[t0]);
                                    ulong totalBracket = unchecked(_prevMperfBracket[t0] + bracket);
                                    bool enoughWindow = dMperf >= MinAperfMperfDeltaCycles
                                        && (totalBracket == 0UL || (totalBracket <= (ulong.MaxValue / 20UL) && dMperf > totalBracket * 20UL));
                                    if (enoughWindow)
                                    {
                                        int mhz = ComputeBracketedActiveClockFromAperfMperf(
                                            _prevAperf[t0], aperf, _prevMperf[t0], mperf, _prevMperfBracket[t0], bracket, nom);
                                        if (mhz > 0)
                                        {
                                            for (int k = 0; k < threads.Length; k++)
                                                _lastThreadClocks[threads[k]] = mhz;
                                            liveClocksUpdated = true;
                                        }
                                        _prevAperf[t0] = aperf;
                                        _prevMperf[t0] = mperf;
                                        _prevMperfBracket[t0] = bracket;
                                    }
                                }
                                else
                                {
                                    _prevAperf[t0] = aperf;
                                    _prevMperf[t0] = mperf;
                                    _prevMperfBracket[t0] = bracket;
                                    _hasPrevPerfMsr[t0] = true;
                                }
                            }
                        }
                    }
                }

                // 3b. Tier-1 zero-driver native Windows PDH fallback (\Processor Information(g,t)\% Processor Performance)
                // Provides live kernel-measured APERF/MPERF boost clocks on AMD AM5 & Intel desktops even without PawnIO
                // or on read-only desktop motherboards where CallNtPowerInformation only reports static base clock.
                bool needPdh = allowPdhClockProbe && !msrAnyReadOk && (probePerCore || packageClockMhz <= 0);
                if (needPdh)
                {
                    if (TrySampleClocksViaPdhNoLock(topo, osMaxMhz))
                    {
                        liveClocksUpdated = true;
                    }
                }
                else if (!usePawnMsr)
                {
                    // Probing was turned off while packageClockMhz is available: clear stale per-thread clocks &
                    // MSR baselines so fallback mode never freezes on an old sample and re-enabling starts fresh.
                    Array.Clear(_hasPrevPerfMsr, 0, _hasPrevPerfMsr.Length);
                    Array.Clear(_prevMperfBracket, 0, _prevMperfBracket.Length);
                    Array.Clear(_lastThreadClocks, 0, _lastThreadClocks.Length);
                }

                // 4. Aggregate physical core loads & clocks from their SMT sibling threads
                int[] coreLoads = new int[nCores];
                int[] coreClocks = new int[nCores];
                int[] coreTemps = new int[nCores];
                int[] threadLoads = new int[nThreads];
                int[] threadClocks = new int[nThreads];
                int[] threadCoreMap = new int[nThreads];

                bool hasAnyMeasuredClock = liveClocksUpdated;
                for (int t = 0; t < nThreads; t++)
                {
                    threadLoads[t] = _lastThreadLoads[t];
                    threadCoreMap[t] = topo.ThreadToCore[t];
                    int clk = _lastThreadClocks[t];
                    if (clk > 0)
                    {
                        hasAnyMeasuredClock = true;
                    }
                    else
                    {
                        // If OS CurrentMhz is dynamically scaling (differs from MaxMhz), use it; else prefer live package clock
                        if (osCurMhz[t] > 0 && osCurMhz[t] != osMaxMhz[t])
                            clk = osCurMhz[t];
                        else if (packageClockMhz > 0)
                            clk = packageClockMhz;
                        else
                            clk = osCurMhz[t];
                    }
                    threadClocks[t] = clk;
                }

                for (int c = 0; c < nCores; c++)
                {
                    int[] threads = topo.CoreToThreads[c];
                    int sumLoad = 0;
                    int maxClk = 0;
                    int cnt = (threads != null && threads.Length > 0) ? threads.Length : 0;
                    for (int k = 0; k < cnt; k++)
                    {
                        int t = threads[k];
                        sumLoad += threadLoads[t];
                        if (threadClocks[t] > maxClk) maxClk = threadClocks[t];
                    }
                    coreLoads[c] = cnt > 0 ? (int)Math.Round((double)sumLoad / cnt) : 0;
                    coreClocks[c] = maxClk;
                    _lastCoreLoads[c] = coreLoads[c];
                    _lastCoreClocks[c] = coreClocks[c];
                }

                return new CpuCoreTelemetry
                {
                    IsAvailable = timesOk || nCores > 0,
                    HasLiveClocks = hasAnyMeasuredClock,
                    CoreCount = nCores,
                    ThreadCount = nThreads,
                    IsHybridCpu = topo.IsHybridCpu,
                    PerfCoreArchLabel = topo.PerfCoreArchLabel,
                    EffCoreArchLabel = topo.EffCoreArchLabel,
                    CoreLoads = coreLoads,
                    CoreClocksMhz = coreClocks,
                    CoreTemps = coreTemps,
                    CoreIsPerformance = topo.CoreIsPerformance,
                    ThreadLoads = threadLoads,
                    ThreadClocksMhz = threadClocks,
                    ThreadCoreMap = threadCoreMap,
                    ThreadIsPerformance = topo.ThreadIsPerformance
                };
            }
        }
    }
}
