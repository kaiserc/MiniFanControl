using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace MiniFanControl

{

    public enum HardwareWriteAuthority
    {
        Normal = 0,          // Standard curve/manual write: blocked by Profile.IsReadOnly, runtime failsafe latch, or shutdown write-inhibit
        SafetyFailsafe = 1,  // Emergency >=90°C 100% override or failsafe SetAuto() retry: bypasses runtime latch, never bypasses Profile.IsReadOnly or shutdown inhibit
        ShutdownRestore = 2  // Final SetAuto()/restore during clean shutdown or crash exit: allowed while shutdown write-inhibit is active, never bypasses Profile.IsReadOnly
    }

    public interface IHardwareBackend : IDisposable
    {
        FanStatus GetStatus();
        byte[] ReadAllRegisters();
        bool SetFan(int fanId, int pct);
        bool SetMode(int code);
        bool SetAuto();
    }

    public partial class HardwareBackend : IHardwareBackend, IDisposable

    {

        public const ulong EC_BASE = 0xFE0B0400UL;

        public const uint EC_SIZE = 0x100;

        public const int MIN_VALID_SENSOR_TEMP_C = SafetyPolicy.MinValidSensorTempC;
        public const int MAX_VALID_SENSOR_TEMP_C = SafetyPolicy.MaxValidSensorTempC;
        public const double EC_CACHE_DISPLAY_MAX_AGE_SEC = SafetyPolicy.EcCacheDisplayMaxAgeSec;

        private volatile bool _runtimeFailsafeLatched = false;
        private volatile bool _shutdownWriteInhibited = false;

        public bool IsRuntimeFailsafeLatched { get { return _runtimeFailsafeLatched; } }
        public bool IsShutdownWriteInhibited { get { return _shutdownWriteInhibited; } }

        public void SetRuntimeFailsafeLatched(bool latched)
        {
            _runtimeFailsafeLatched = latched;
        }

        public void InhibitNormalWritesForShutdown(bool inhibit)
        {
            _shutdownWriteInhibited = inhibit;
        }

        /// <summary>
        /// Single centralized hardware-write authorization choke point.
        /// Keeps Profile.IsReadOnly immutable (representing hardware-profile capability only),
        /// while enforcing runtime failsafe latching and shutdown write-inhibition without TOCTOU races.
        /// </summary>
        public bool CanPerformHardwareWrite(HardwareWriteAuthority authority)
        {
            if (Profile != null && Profile.IsReadOnly) return false;
            if (authority != HardwareWriteAuthority.Normal)
            {
                if (Profile != null && !Profile.AllowsActiveWriteControl)
                    return false;
            }
            if (_shutdownWriteInhibited && authority != HardwareWriteAuthority.ShutdownRestore)
                return false;
            if (_runtimeFailsafeLatched && authority == HardwareWriteAuthority.Normal)
                return false;
            return true;
        }

        internal bool SimulateEcMutexContention { get; set; }
        internal Func<int> TestSiliconTempProvider { get; set; }


        public enum AutoRestoreMode
        {
            None = 0,
            NativeBiosAuto,
            SafeSuperIoThermalFallbackAndEcAuto
        }

        public AutoRestoreMode LastAutoRestoreMode { get; set; }

        public string GetAutoRestoreDescription()
        {
            switch (LastAutoRestoreMode)
            {
                case AutoRestoreMode.NativeBiosAuto:
                    return "Native BIOS Auto";
                case AutoRestoreMode.SafeSuperIoThermalFallbackAndEcAuto:
                    return "Safe Super I/O Thermal Fallback & Native EC Auto";
                default:
                    return "None / Unverified";
            }
        }

        private bool _isSimulatedMode = false;
        private int _lastValidCpuClockMhz = 0;
        private DateTime _lastValidCpuClockUtc = DateTime.MinValue;

        /// <summary>
        /// Resolves the reported package Peak Core Boost Clock (MHz).
        /// When live per-core hardware clocks (PawnIO APERF/MPERF or Windows PDH) are available,
        /// promotes the peak active core clock over AMD ADL's SMU package-average PMLOG_CLK_CPUCLK
        /// so Peak Core Boost Clock matches the highest boosting core (e.g. 5150 MHz on Zen5)
        /// and remains consistent with the per-core rows.
        /// </summary>
        public static int ResolveEffectivePackageCpuClockMhz(int packageClockMhz, CpuCoreTelemetry cpuCores)
        {
            if (cpuCores.IsAvailable && cpuCores.CoreClocksMhz != null
                && (packageClockMhz <= 0 || cpuCores.HasLiveClocks))
            {
                int peakCoreClk = 0;
                for (int ci = 0; ci < cpuCores.CoreClocksMhz.Length; ci++)
                {
                    if (cpuCores.CoreClocksMhz[ci] > peakCoreClk)
                        peakCoreClk = cpuCores.CoreClocksMhz[ci];
                }
                if (peakCoreClk > 0) return peakCoreClk;
            }
            return packageClockMhz;
        }
        public bool IsSimulatedMode { get { return _isSimulatedMode; } }
        private readonly byte[] _simulatedEcRegs = new byte[EC_SIZE];
        private readonly byte[] _simulatedSioRegs = new byte[256];
        public bool SimulateSuperIoWriteFailure { get; set; }

        public void EnableSimulationMode()
        {
            _isSimulatedMode = true;
            _isInitialized = true;
        }

        internal void SetSimulatedSuperIoRegForTest(byte reg, byte val)
        {
            if (!_isSimulatedMode) return;
            _simulatedSioRegs[reg] = val;
            if (reg == 0x14) _simulatedReg14Configured = true;
        }
        public const byte REG_MODE_STATUS = 0x31;

        public const byte REG_MODE_CMD    = 0x32;

        public const byte REG_FAN1_CTRL   = 0x33;

        public const byte REG_FAN2_CTRL   = 0x34;

        public const byte REG_FAN1_HI     = 0x35;

        public const byte REG_FAN1_LO     = 0x36;

        public const byte REG_FAN2_HI     = 0x37;

        public const byte REG_FAN2_LO     = 0x38;

        public const byte REG_CPU_TEMP    = 0x70;

        public const byte REG_GPU_TEMP    = 0x71;

        public enum EcAccessMethod

        {

            Unknown = 0, // Hardware not detected or unverified

            PortIo62,    // Standard ACPI EC ports 0x62 (Data) / 0x66 (Command/Status)

            PortIo6C,    // Secondary ACPI EC ports 0x6C (Data) / 0x6E (Command/Status)

            SuperIo2E,   // Super I/O (IT87xx / IT86xx) via LPC Port 0x2E

            SuperIo4E,   // Super I/O (IT87xx / IT86xx) via LPC Port 0x4E

            Mmio         // Memory-Mapped I/O (e.g. 0xFE0B0400)

        }

        public DeviceProfile Profile = DeviceProfile.FindProfile("unknown-safe");

        public static HardwareBackend CreateAutoDetected()
        {
            HardwareBackend hw = new HardwareBackend();
            try
            {
                SystemHardwareInfo info = SystemHardwareInfo.Detect();
                hw.Profile = info.MatchedProfile ?? DeviceProfile.FindProfile("unknown-safe");
                hw.SetDetectedBoardInfo(info);
            }
            catch
            {
                hw.Profile = DeviceProfile.FindProfile("unknown-safe");
            }
            try
            {
                bool profileWritable = (hw.Profile != null && !hw.Profile.IsReadOnly);
                // Allow strictly non-destructive read-only Super I/O discovery (allowConfigWrites = false)
                // on unlisted hardware so standard ITE IT86xx/IT87xx and Nuvoton NCT668x/NCT679x boards
                // immediately report live multi-fan RPMs and offer Tier 2 Safe Pairing Unlock.
                if (NativeInpOut.IsDriverOpen())
                {
                    ushort cId, hBase;
                    bool allowWrites = (profileWritable && hw.Profile.UsesSuperIoControl);
                    if (ProbeSuperIo(0x2E, out cId, out hBase, allowWrites) && VerifySuperIoHwBase(cId, hBase, allowWrites))
                    {
                        if (profileWritable || IsSupportedStandardSuperIoChip(cId))
                        {
                            hw.SuperIoChipId = cId;
                            hw.SuperIoBaseAddr = hBase;
                            hw.AccessMethod = EcAccessMethod.SuperIo2E;
                        }
                    }
                    else if (ProbeSuperIo(0x4E, out cId, out hBase, allowWrites) && VerifySuperIoHwBase(cId, hBase, allowWrites))
                    {
                        if (profileWritable || IsSupportedStandardSuperIoChip(cId))
                        {
                            hw.SuperIoChipId = cId;
                            hw.SuperIoBaseAddr = hBase;
                            hw.AccessMethod = EcAccessMethod.SuperIo4E;
                        }
                    }
                }
            }
            catch { }
            return hw;
        }

        /// <summary>
        /// Checks HardwareUnlockStore for an explicit local user authorization matching this machine's DMI:
        /// - Tier 3 (UserAuthorizedExternal): upgrades a matching CommunityExternal / UserCreated profile
        ///   if its exact SHA-256 content hash was authorized on this board.
        /// - Tier 2 (VerifiedStandardSuperIo): upgrades unknown-safe to a VerifiedStandardSuperIo profile
        ///   if a supported standard ITE Super I/O chip was previously live-paired on this board.
        /// Returns true if Profile was upgraded to an active authorized profile.
        /// </summary>
        public bool TryApplyStoredHardwareUnlock(SystemHardwareInfo sysInfo)
        {
            if (sysInfo == null || Profile == null) return false;

            if (Profile.TrustLevel == ProfileTrustLevel.CommunityExternal || Profile.TrustLevel == ProfileTrustLevel.UserCreated)
            {
                DeviceProfile authed = DeviceProfile.CreateUserAuthorizedProfile(Profile, sysInfo);
                if (authed != null)
                {
                    Profile = authed;
                    sysInfo.MatchedProfile = authed;
                    return true;
                }
            }

            if ((Profile.IsUnknownSafeFallback || Profile.IsAwaitingVerificationReadOnly) && SuperIoBaseAddr != 0 && IsSupportedStandardSuperIoChip(SuperIoChipId))
            {
                SuperIoUnlockRecord rec = HardwareUnlockStore.FindAuthorizedSuperIo(sysInfo, SuperIoChipId, SuperIoBaseAddr);
                if (rec != null && rec.ActiveChannels != null && rec.ActiveChannels.Length > 0)
                {
                    SetUserProtectedPumpChannels(rec.ProtectedPumpChannels);
                    DeviceProfile sioProf = DeviceProfile.CreateVerifiedSuperIoProfile(SuperIoChipId, SuperIoBaseAddr, rec.ActiveChannels, sysInfo, rec.WritableChannels, rec.ProtectedPumpChannels);
                    if (sioProf != null)
                    {
                        Profile = sioProf;
                        sysInfo.MatchedProfile = sioProf;
                        return true;
                    }
                }
            }

            return false;
        }

        private readonly object _protectedPumpLock = new object();
        private readonly HashSet<int> _userProtectedPumpChannels = new HashSet<int>();

        public void SetUserProtectedPumpChannels(int[] channels)
        {
            lock (_protectedPumpLock)
            {
                _userProtectedPumpChannels.Clear();
                if (channels != null)
                {
                    for (int i = 0; i < channels.Length; i++)
                    {
                        if (channels[i] >= 1 && channels[i] <= 16)
                            _userProtectedPumpChannels.Add(channels[i]);
                    }
                }
            }
        }

        public int[] GetUserProtectedPumpChannels()
        {
            lock (_protectedPumpLock)
            {
                if (_userProtectedPumpChannels.Count == 0) return new int[0];
                int[] arr = new int[_userProtectedPumpChannels.Count];
                _userProtectedPumpChannels.CopyTo(arr);
                Array.Sort(arr);
                return arr;
            }
        }

        public bool IsUserProtectedPumpChannel(int physicalChannel)
        {
            if (physicalChannel < 1 || physicalChannel > 16) return false;
            lock (_protectedPumpLock)
            {
                return _userProtectedPumpChannels.Contains(physicalChannel);
            }
        }

        public bool IsEffectiveProtectedPumpChannel(SuperIoVendor vendor, int physicalChannel)
        {
            return IsNuvotonProtectedPumpChannel(vendor, physicalChannel)
                || IsUserProtectedPumpChannel(physicalChannel);
        }

        public EcAccessMethod AccessMethod = EcAccessMethod.Unknown;

        public ushort SuperIoChipId = 0;

        public ushort SuperIoBaseAddr = 0;

        public string AccessMethodName

        {

            get

            {

                switch (AccessMethod)

                {

                    case EcAccessMethod.PortIo62: return "ACPI EC Port I/O (0x62 / 0x66)";

                    case EcAccessMethod.PortIo6C: return "ACPI EC Port I/O (0x6C / 0x6E)";

                    case EcAccessMethod.SuperIo2E: return string.Format("Super I/O {0} @ LPC 0x2E (HW Monitor Base: 0x{1:X4})", GetSuperIoChipDisplayName(SuperIoChipId, DetectedBoardManufacturer, DetectedBoardProductName, DetectedBoardName), SuperIoBaseAddr);

                    case EcAccessMethod.SuperIo4E: return string.Format("Super I/O {0} @ LPC 0x4E (HW Monitor Base: 0x{1:X4})", GetSuperIoChipDisplayName(SuperIoChipId, DetectedBoardManufacturer, DetectedBoardProductName, DetectedBoardName), SuperIoBaseAddr);

                    case EcAccessMethod.Mmio: return string.Format("Physical MMIO (0x{0:X8})", Profile != null ? Profile.EcBaseAddress : EC_BASE);

                    default: return "Unverified Hardware / Safe Read-Only";

                }

            }

        }

        private const byte EC_CMD_READ  = 0x80;

        private const byte EC_CMD_WRITE = 0x81;

        private const byte EC_FLAG_OBF  = 0x01;

        private const byte EC_FLAG_IBF  = 0x02;

        private IntPtr _linAddr = IntPtr.Zero;

        private IntPtr _physHandle = IntPtr.Zero;

        private bool _isInitialized = false;

        private readonly AmdAdlGpuSensor _adlSensor = new AmdAdlGpuSensor();
        private readonly NvmlGpuSensor _nvmlSensor = new NvmlGpuSensor();

        public HardwareBackend()

        {

        }

        public HardwareBackend(DeviceProfile profile)

        {

            if (profile != null) Profile = profile;

        }


        public bool IsSuperIoControlled
        {
            get
            {
                return SuperIoBaseAddr != 0 || AccessMethod == EcAccessMethod.SuperIo2E || AccessMethod == EcAccessMethod.SuperIo4E;
            }
        }

        /// <summary>
        /// Returns the lowest manual PWM percentage supported without reverting to BIOS Auto.
        /// Super I/O (IT8613E/IT87xx) supports true 0% manual PWM (duty=0x00, Bit 7=0);
        /// ACPI EC (IT5570E) uses 1% (0x81) because 0x00 restores BIOS Auto.
        /// </summary>
        public int GetManualStopPct()
        {
            try { EnsureOpen(); } catch { }
            return IsSuperIoControlled ? 0 : 1;
        }

        public void ResetDriverInitialization()
        {
            if (_isSimulatedMode) return;
            if (_linAddr != IntPtr.Zero)
            {
                try { NativeInpOut.UnmapPhysicalMemory(_physHandle, _linAddr); } catch { }
                _linAddr = IntPtr.Zero;
                _physHandle = IntPtr.Zero;
            }
            SuperIoBaseAddr = 0;
            SuperIoChipId = 0;
            AccessMethod = EcAccessMethod.Unknown;
            _isInitialized = false;
            InvalidateAcpiEcPollCache();
            ResetTachometerFilterState();
            ResetSuperIoChannelLatch();
            ResetNuvotonState();
            ResetSpdBackoffState();
            SetSuperIoPolarityOverride(null);
            ResetSuperIoPolarityCache();
        }

        private readonly object _reinitLock = new object();

        public void ReinitializeHardwareAfterResume()
        {
            if (_isSimulatedMode) return;
            lock (_reinitLock)
            {
                if (_linAddr != IntPtr.Zero)
                {
                    try { NativeInpOut.UnmapPhysicalMemory(_physHandle, _linAddr); } catch { }
                    _linAddr = IntPtr.Zero;
                    _physHandle = IntPtr.Zero;
                }
                SuperIoBaseAddr = 0;
                SuperIoChipId = 0;
                AccessMethod = EcAccessMethod.Unknown;
                _isInitialized = false;
                InvalidateAcpiEcPollCache();
                ResetTachometerFilterState();
                ResetSuperIoChannelLatch();
                ResetSpdBackoffState();
                SetSuperIoPolarityOverride(null);
                Exception lastEx = null;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        EnsureOpen();
                        return;
                    }
                    catch (Exception ex)
                    {
                        lastEx = ex;
                        if (attempt == 0) Thread.Sleep(50);
                    }
                }
                if (lastEx != null)
                {
                    WatchdogSupervisor.LogWatchdogEvent("Hardware reinitialization after resume failed: " + lastEx.Message);
                }
            }
        }

        private void EnsureOpen()

        {

            if (_isInitialized || _isSimulatedMode)

                return;

            try

            {

                if (!NativeInpOut.IsDriverOpen())

                {

                    string integrityNote = !string.IsNullOrEmpty(NativeInpOut.LastDriverIntegrityError)
                        ? ("\nIntegrity check: " + NativeInpOut.LastDriverIntegrityError)
                        : "";
                    throw new InvalidOperationException(
                        string.Format("No supported hardware access driver could be opened ({0}). " +
                        "Install HVCI-safe PawnIO (https://pawnio.eu) or place inpoutx64.dll / WinRing0x64.dll in the application folder and run as Administrator " +
                        "(or enable Demo Mode).{1}",
                        NativeInpOut.ActiveDriverName, integrityNote));

                }

                // 1. Probe LPC Super I/O on Port 0x2E / 0x4E.
                //    Verified writable Super I/O profiles may configure LDN4 if needed (allowSioConfigWrites = true).
                //    Unverified / read-only profiles perform strictly read-only detection (allowSioConfigWrites = false)
                //    and ONLY attach to silicon-standard IT86xx/IT87xx chips (Reg 0x58 == 0x90) so unlisted NAS & Mini PCs
                //    immediately display live multi-fan RPMs without emitting any hardware config writes.

                bool allowSioProbe = true;
                bool allowSioConfigWrites = (Profile != null && !Profile.IsReadOnly && Profile.UsesSuperIoControl);
                bool profileIsWritable = (Profile != null && !Profile.IsReadOnly);

                if (allowSioProbe)

                {

                    ushort cId, hBase;

                    if (ProbeSuperIo(0x2E, out cId, out hBase, allowSioConfigWrites) && VerifySuperIoHwBase(cId, hBase, allowSioConfigWrites) && (profileIsWritable || IsSupportedStandardSuperIoChip(cId)))

                    {

                        SuperIoChipId = cId;

                        SuperIoBaseAddr = hBase;

                        AccessMethod = EcAccessMethod.SuperIo2E;

                        _isInitialized = true;

                        DumpSuperIoDiagnostic(GetWritableDiagnosticPath("sio-diag.txt"));

                        return;

                    }

                    // 2. Probe LPC Super I/O on Port 0x4E

                    if (ProbeSuperIo(0x4E, out cId, out hBase, allowSioConfigWrites) && VerifySuperIoHwBase(cId, hBase, allowSioConfigWrites) && (profileIsWritable || IsSupportedStandardSuperIoChip(cId)))

                    {

                        SuperIoChipId = cId;

                        SuperIoBaseAddr = hBase;

                        AccessMethod = EcAccessMethod.SuperIo4E;

                        _isInitialized = true;

                        DumpSuperIoDiagnostic(GetWritableDiagnosticPath("sio-diag.txt"));

                        return;

                    }

                    // 3. Fallback candidate IT87 Hardware Monitor base addresses (0x58=0x90):

                    if (allowSioConfigWrites)
                    {
                        ushort[] candidateBases = new ushort[] { 0x0A30, 0x0A00, 0x0A10, 0x0A20, 0x0290, 0x02A0 };

                        foreach (ushort cand in candidateBases)

                        {

                            if (VerifyIt87HwBase(cand, allowSioConfigWrites))

                            {

                                SuperIoChipId = 0x8613;

                                SuperIoBaseAddr = cand;

                                AccessMethod = EcAccessMethod.SuperIo2E;

                                _isInitialized = true;

                                DumpSuperIoDiagnostic(GetWritableDiagnosticPath("sio-diag.txt"));

                                return;

                            }

                        }
                    }

                }

                // 3. Probe standard ACPI EC Port I/O (0x62 / 0x66) or PawnIO LpcACPIEC module directly

                bool pawnAcpiEcReady = (NativeInpOut.ActiveDriver == HardwareDriverEngine.PawnIO && PawnIoDriver.HasAcpiEcModule);

                byte sc66 = pawnAcpiEcReady ? (byte)0x00 : ReadPortByte(0x66);

                if (sc66 != 0xFF)

                {

                    byte probeVal;

                    byte probeReg = Profile != null ? Profile.RegCpuTemp : REG_CPU_TEMP;

                    if (TryPortIoRead(0x62, 0x66, probeReg, out probeVal) && probeVal > 0 && probeVal < 115)

                    {

                        AccessMethod = EcAccessMethod.PortIo62;

                        _isInitialized = true;

                        return;

                    }

                    byte probeMode = Profile != null ? Profile.RegModeStatus : REG_MODE_STATUS;

                    if (TryPortIoRead(0x62, 0x66, probeMode, out probeVal) && probeVal <= 2)

                    {

                        AccessMethod = EcAccessMethod.PortIo62;

                        _isInitialized = true;

                        return;

                    }

                }

                // 4. Probe secondary ACPI EC Port I/O (0x6C / 0x6E)

                byte sc6E = ReadPortByte(0x6E);

                if (sc6E != 0xFF)

                {

                    byte probeVal;

                    byte probeReg = Profile != null ? Profile.RegCpuTemp : REG_CPU_TEMP;

                    if (TryPortIoRead(0x6C, 0x6E, probeReg, out probeVal) && probeVal > 0 && probeVal < 115)

                    {

                        AccessMethod = EcAccessMethod.PortIo6C;

                        _isInitialized = true;

                        return;

                    }

                }

                // 5. Try MMIO mapping (e.g. 0xFE0B0400) — only built-in verified profiles may register an approved MMIO window
                ulong baseAddr = Profile != null ? Profile.EcBaseAddress : EC_BASE;
                uint ecSize = Profile != null && Profile.EcSize > 0 ? Profile.EcSize : EC_SIZE;
                if (Profile != null && Profile.AllowsActiveWriteControl)
                {
                    NativeInpOut.RegisterAllowedEcMmioWindow(baseAddr, ecSize);
                }
                IntPtr handle;
                IntPtr mapped = NativeInpOut.MapPhysToLinSafe(new IntPtr(unchecked((long)baseAddr)), EC_SIZE, out handle);
                if (mapped != IntPtr.Zero)
                {
                    byte m0 = Marshal.ReadByte(mapped, 0);
                    byte m1 = Marshal.ReadByte(mapped, 1);
                    byte mCpu = Marshal.ReadByte(mapped, Profile != null ? Profile.RegCpuTemp : REG_CPU_TEMP);
                    if (!(m0 == 0xFF && m1 == 0xFF && mCpu == 0xFF))
                    {
                        _physHandle = handle;
                        _linAddr = mapped;
                        AccessMethod = EcAccessMethod.Mmio;
                        _isInitialized = true;
                        return;
                    }
                    NativeInpOut.UnmapPhysicalMemory(handle, mapped);
                }
                else if (NativeInpOut.ActiveDriver == HardwareDriverEngine.WinRing0)
                {
                    // WinRing0 does not support process linear mapping, but provides direct physical memory IOCTLs.
                    // Probe directly through the driver without creating disconnected heap buffers.
                    byte m0, m1, mCpu;
                    bool r0 = NativeInpOut.TryReadPhysicalByte(baseAddr, out m0);
                    bool r1 = NativeInpOut.TryReadPhysicalByte(baseAddr + 1, out m1);
                    bool rCpu = NativeInpOut.TryReadPhysicalByte(baseAddr + (Profile != null ? Profile.RegCpuTemp : REG_CPU_TEMP), out mCpu);
                    if (r0 && r1 && rCpu && !(m0 == 0xFF && m1 == 0xFF && mCpu == 0xFF))
                    {
                        _physHandle = IntPtr.Zero;
                        _linAddr = IntPtr.Zero;
                        AccessMethod = EcAccessMethod.Mmio;
                        _isInitialized = true;
                        return;
                    }
                }

                // Fail-Closed Safety Check:

                // If probing methods 0..5 all failed to verify known EC/Super I/O signatures,

                // do NOT perform active port writes. Flag unverified to protect user hardware.

                AccessMethod = EcAccessMethod.Unknown;

                _isInitialized = false;

                throw new NotSupportedException(

                    "No verified Embedded Controller or Super I/O was detected on this PC.\n" +

                    "Active fan writes are disabled to protect hardware.\n" +

                    "Probes on IT87 Super I/O (0x2E/0x4E), ACPI EC (0x62/0x66 & 0x6C/0x6E), and MMIO all failed or returned 0xFF.");

            }

            catch (DllNotFoundException ex)
            {
                throw new InvalidOperationException(
                    "Hardware access driver DLL could not be loaded: " + ex.Message);
            }
            catch (BadImageFormatException ex)
            {
                throw new InvalidOperationException(
                    "Hardware access driver DLL has the wrong architecture (64-bit DLL required): " + ex.Message);
            }

        }


        private FanStatus _lastStatusCache;
        private bool _hasCachedEcFields = false;
        private DateTime _lastEcReadUtc = DateTime.MinValue;
        private byte _cachedF1h, _cachedF1l, _cachedF2h, _cachedF2l, _cachedModeVal = 0xFF, _cachedF1Ctrl, _cachedF2Ctrl;
        private byte _cachedEcVrmTemp, _cachedEcAmbientTemp, _cachedEcDdrTemp, _cachedEcDcAdc;
        private int _cachedEcPchTemp, _cachedEcSocketTemp;
        private double _cachedRail12V, _cachedRail5V, _cachedRail33V, _cachedVcoreVolts, _cachedVsocVolts;
        private double _raplEnergyUnitJoules = 0.0;
        private bool _hasPrevRaplPkg = false;
        private uint _prevRaplPkgRaw = 0;
        private long _prevRaplTicks = 0;
        private int _lastRaplCpuWatts = 0;

        /// <summary>
        /// Computes AMD RAPL CPU package power in Watts from two 32-bit MSR_PKG_ENERGY_STAT snapshots.
        /// Handles 32-bit unsigned counter wrap-around and rejects implausible spikes fail-closed.
        /// </summary>
        internal static int ComputeRaplPackageWatts(uint prevRaw, uint curRaw, double energyUnitJoules, double elapsedSec)
        {
            if (energyUnitJoules <= 0.0 || elapsedSec < 0.05 || elapsedSec > 30.0)
                return 0;
            uint delta = unchecked(curRaw - prevRaw);
            double watts = (delta * energyUnitJoules) / elapsedSec;
            if (watts < 1.0 || watts > 400.0)
                return 0;
            return (int)Math.Round(watts);
        }

        private int SampleAmdCpuPackagePowerWatts()
        {
            if (_isSimulatedMode || !IsAmdCpuPlatform()) return 0;
            if (NativeInpOut.ActiveDriver != HardwareDriverEngine.PawnIO || !PawnIoDriver.HasAmdSmnModule) return 0;

            try
            {
                if (_raplEnergyUnitJoules <= 0.0)
                {
                    ulong unitReg;
                    if (!PawnIoDriver.TryReadAmdMsr(0xC0010299U, out unitReg))
                        return _lastRaplCpuWatts;
                    int esu = (int)((unitReg >> 8) & 0x1F);
                    if (esu <= 0 || esu > 31) return 0;
                    _raplEnergyUnitJoules = Math.Pow(0.5, esu);
                }

                ulong energyReg;
                if (!PawnIoDriver.TryReadAmdMsr(0xC001029BU, out energyReg))
                    return _lastRaplCpuWatts;

                uint curRaw = (uint)(energyReg & 0xFFFFFFFFUL);
                long nowTicks = Stopwatch.GetTimestamp();
                if (!_hasPrevRaplPkg)
                {
                    _prevRaplPkgRaw = curRaw;
                    _prevRaplTicks = nowTicks;
                    _hasPrevRaplPkg = true;
                    return _lastRaplCpuWatts;
                }

                double elapsedSec = (double)(nowTicks - _prevRaplTicks) / Stopwatch.Frequency;
                if (elapsedSec >= 0.08)
                {
                    int w = ComputeRaplPackageWatts(_prevRaplPkgRaw, curRaw, _raplEnergyUnitJoules, elapsedSec);
                    _prevRaplPkgRaw = curRaw;
                    _prevRaplTicks = nowTicks;
                    if (w > 0) _lastRaplCpuWatts = w;
                }
                return _lastRaplCpuWatts;
            }
            catch
            {
                return _lastRaplCpuWatts;
            }
        }
        private int _cachedEcCpuTemp, _cachedEcGpuTemp, _cachedSioFan1, _cachedSioFan2;
        private int _cachedFan3Rpm, _cachedFan3Pct, _cachedFan3Manual;
        private int _cachedFan4Rpm, _cachedFan4Pct, _cachedFan4Manual;
        private FanChannelReading[] _cachedExtraFans;
        private int _cachedDetectedFanCount;
        private readonly RefreshThrottle _acpiEcPollThrottle = new RefreshThrottle(TimeSpan.FromMilliseconds(500));
        private readonly RefreshThrottle _acpiEcAuxRegsThrottle = new RefreshThrottle(TimeSpan.FromMilliseconds(2500));
        internal bool EnableAcpiEcPollThrottleInSimulation { get; set; }
        internal int AcpiEcHardwareReadCount { get; private set; }

        internal void InvalidateAcpiEcPollCache()
        {
            _acpiEcPollThrottle.Reset();
            _acpiEcAuxRegsThrottle.Reset();
        }

        public bool AllowEtwAutoStart = true;

        /// <summary>
        /// When enabled (used by HeadlessDaemon / Windows Service), skips heavy GUI-only telemetry
        /// (ETW PresentMon, RTSS FPS, Radeon Settings, SMU PM tables, DDR5 SMBus polling, and
        /// unnecessary ADL/NVML native DLL loads when EC/SMN temperatures are already available)
        /// to keep background memory usage minimal.
        /// </summary>
        public bool LeanServiceMode = false;

        /// <summary>
        /// Selects the authoritative CPU temperature (°C) and freshness state across AMD SMN Tctl/Tdie,
        /// WHQL AMD ADL2, and EC/Super I/O thermistors while keeping legacy raw PCI config space untouched
        /// on unverified read-only platforms without PawnIO AMDFamily17.
        /// </summary>
        internal static int ResolveCpuTemperatureSource(
            bool allowActiveSilicon,
            bool allowReadOnlyPawnSmn,
            int adlCpuTemp,
            int ecCpuTemp,
            bool ecReadSucceeded,
            Func<bool, int> readSmnTctl,
            out bool hasFreshCpuTemp)
        {
            bool adlValid = (adlCpuTemp >= MIN_VALID_SENSOR_TEMP_C && adlCpuTemp <= MAX_VALID_SENSOR_TEMP_C);
            bool ecValid = (ecCpuTemp >= MIN_VALID_SENSOR_TEMP_C && ecCpuTemp <= MAX_VALID_SENSOR_TEMP_C);
            bool preferSmn = allowActiveSilicon || allowReadOnlyPawnSmn;

            if (!preferSmn && adlValid)
            {
                hasFreshCpuTemp = true;
                return adlCpuTemp;
            }

            bool pawnIoOnly = !allowActiveSilicon && allowReadOnlyPawnSmn;
            int smnTctl = (readSmnTctl != null) ? readSmnTctl(pawnIoOnly) : 0;
            if (smnTctl >= MIN_VALID_SENSOR_TEMP_C && smnTctl <= MAX_VALID_SENSOR_TEMP_C)
            {
                hasFreshCpuTemp = true;
                return smnTctl;
            }
            if (adlValid)
            {
                hasFreshCpuTemp = true;
                return adlCpuTemp;
            }
            if (ecValid)
            {
                hasFreshCpuTemp = ecReadSucceeded;
                return ecCpuTemp;
            }

            hasFreshCpuTemp = false;
            return 0;
        }

        /// <summary>
        /// Isolates AMD SMU silicon model inputs on discrete-GPU desktops so dGPU board power,
        /// GDDR6 clock, dGPU GFX/SoC currents (ADL_PMLOG_GFX_CURRENT / SOC_CURRENT), and dGPU
        /// voltage never contaminate CPU TDC/EDC current or CPU FCLK telemetry.
        /// Preserves full APU ADL2 inputs on integrated-GPU Mini PCs.
        /// </summary>
        internal static void ResolveSmuInputsForPlatform(
            bool isDiscreteGpu,
            int cpuPwr,
            int cpuPkgRaplWatts,
            int apuPower,
            int gfxVoltMv,
            double vcoreVolts,
            int memClk,
            int configuredSmbiosMclk,
            int adlFclk,
            int adlGfxCurr,
            int adlSocCurr,
            out int smuPowerWatts,
            out int smuMemClk,
            out int smuVoltMv,
            out int smuFclk,
            out int smuGfxCurr,
            out int smuSocCurr)
        {
            if (isDiscreteGpu)
            {
                smuPowerWatts = cpuPkgRaplWatts > 0 ? cpuPkgRaplWatts : (cpuPwr > 0 ? cpuPwr : 15);
                smuMemClk = configuredSmbiosMclk;
                smuVoltMv = (vcoreVolts >= 0.6 && vcoreVolts <= 1.6) ? (int)Math.Round(vcoreVolts * 1000.0) : 1150;
                smuFclk = 0;
                smuGfxCurr = 0;
                smuSocCurr = 0;
            }
            else
            {
                // On Strix Point / Ryzen AI 300 APUs, ADL_PMLOG_CPU_POWER can report a bogusly low 2-5W
                // while RAPL package power (75W) and SmartShift/board power (74W) track load accurately.
                // Prefer RAPL when available, and ignore implausibly tiny cpuPwr (< 1/3 of apuPower)
                // so the SVI3 TDC/EDC current model never collapses to ~3A under full load.
                if (cpuPkgRaplWatts > 0)
                    smuPowerWatts = Math.Max(cpuPkgRaplWatts, cpuPwr);
                else if (cpuPwr > 0 && (apuPower <= 0 || cpuPwr * 3 >= apuPower))
                    smuPowerWatts = cpuPwr;
                else if (apuPower > 0)
                    smuPowerWatts = apuPower;
                else
                    smuPowerWatts = 15;
                smuMemClk = memClk > 0 ? memClk : configuredSmbiosMclk;
                smuVoltMv = gfxVoltMv;
                smuFclk = adlFclk;
                smuGfxCurr = adlGfxCurr;
                smuSocCurr = adlSocCurr;
            }
        }

        /// <summary>
        /// Filters transient ACPI EC Port I/O read failures (0xFF timeout or duty &gt; 100%) so a single
        /// bus collision under heavy CPU load never overwrites the cached EC fan control register with
        /// 0xFF and causes spurious "BIOS Auto" flickers in the dashboard.
        /// </summary>
        internal static byte ResolveValidEcControlByte(byte freshVal, bool hasCached, byte cachedVal)
        {
            bool freshValid = (freshVal != 0xFF) && ((freshVal & 0x7F) <= 100);
            if (freshValid) return freshVal;
            if (hasCached && cachedVal != 0xFF && ((cachedVal & 0x7F) <= 100)) return cachedVal;
            return freshVal;
        }

        /// <summary>
        /// Preserves the last valid EC power mode (0..2) when a transient Port I/O read returns 0xFF.
        /// </summary>
        internal static byte ResolveValidEcModeByte(byte freshVal, bool hasCached, byte cachedVal)
        {
            if (freshVal <= 2) return freshVal;
            if (hasCached && cachedVal <= 2) return cachedVal;
            return freshVal;
        }

        public bool IsDriverAvailable { get { return NativeInpOut.ActiveDriver != HardwareDriverEngine.None; } }

        public bool IsEcActive { get { return _isInitialized && AccessMethod != EcAccessMethod.Unknown; } }

        public FanStatus GetStatus()
        {
            DateTime sampleUtc = DateTime.UtcNow;
            DeviceProfile p = Profile ?? DeviceProfile.KnownProfiles[0];
            bool ecAvailable = true;
            try
            {
                EnsureOpen();
            }
            catch
            {
                ecAvailable = false;
            }

            byte f1h = 0, f1l = 0, f2h = 0, f2l = 0, modeVal = 0xFF, f1Ctrl = 0, f2Ctrl = 0;
            byte ecVrmTemp = 0, ecAmbientTemp = 0, ecDdrTemp = 0, ecDcAdc = 0;
            int ecCpuTemp = 0, ecGpuTemp = 0, ecPchTemp = 0, ecSocketTemp = 0;
            double rail12V = 0.0, rail5V = 0.0, rail33V = 0.0, vcoreVolts = 0.0, vsocVolts = 0.0;
            int sioFan1 = 0, sioFan2 = 0;
            int fan3Rpm = 0, fan3Pct = 0, fan3Manual = 0;
            int fan4Rpm = 0, fan4Pct = 0, fan4Manual = 0;
            FanChannelReading[] extraFans = null;
            int detectedFanCount = p.FanCount;
            bool ecReadSucceeded = false;
            bool ecFreshPortIoSample = false;

            bool isAcpiPortIo = (AccessMethod == EcAccessMethod.PortIo62 || AccessMethod == EcAccessMethod.PortIo6C);
            bool allowPortIoThrottle = (!_isSimulatedMode || EnableAcpiEcPollThrottleInSimulation);

            if (ecAvailable)
            {
                // Decouple slow ACPI EC Port I/O (0x62/0x66, ~1.5ms/byte spin-wait) from high-frequency
                // 100ms/250ms telemetry loops: EC tachometer firmware updates at ~2 Hz, so polling 0x62/0x66
                // at 10 Hz only causes ACPI.sys contention, micro-stutters, and tach byte-collision spikes.
                bool skipAcpiEcRead = false;
                if (isAcpiPortIo && allowPortIoThrottle)
                {
                    bool ecPollDue = _acpiEcPollThrottle.TryBegin();
                    skipAcpiEcRead = _hasCachedEcFields && !ecPollDue;
                }
                if (skipAcpiEcRead)
                {
                    ecReadSucceeded = true;
                    f1h = _cachedF1h;
                    f1l = _cachedF1l;
                    f2h = _cachedF2h;
                    f2l = _cachedF2l;
                    modeVal = _cachedModeVal;
                    f1Ctrl = _cachedF1Ctrl;
                    f2Ctrl = _cachedF2Ctrl;
                    ecVrmTemp = _cachedEcVrmTemp;
                    ecAmbientTemp = _cachedEcAmbientTemp;
                    ecPchTemp = _cachedEcPchTemp;
                    ecSocketTemp = _cachedEcSocketTemp;
                    rail12V = _cachedRail12V;
                    rail5V = _cachedRail5V;
                    rail33V = _cachedRail33V;
                    vcoreVolts = _cachedVcoreVolts;
                    vsocVolts = _cachedVsocVolts;
                    ecDdrTemp = _cachedEcDdrTemp;
                    ecDcAdc = _cachedEcDcAdc;
                    sioFan1 = _cachedSioFan1;
                    sioFan2 = _cachedSioFan2;
                    fan3Rpm = _cachedFan3Rpm;
                    fan3Pct = _cachedFan3Pct;
                    fan3Manual = _cachedFan3Manual;
                    fan4Rpm = _cachedFan4Rpm;
                    fan4Pct = _cachedFan4Pct;
                    fan4Manual = _cachedFan4Manual;
                    extraFans = _cachedExtraFans;
                    detectedFanCount = _cachedDetectedFanCount > 0 ? _cachedDetectedFanCount : p.FanCount;
                    ecCpuTemp = _cachedEcCpuTemp;
                    ecGpuTemp = _cachedEcGpuTemp;
                }
                else
                using (var lockScope = SimulateEcMutexContention ? default(EcLockScope) : EcBusMutex.AcquireEc(35))
                {
                    if (!lockScope.Acquired)
                    {
                        // Contention on Global\Access_EC (e.g. HWiNFO64 polling):
                        // Reuse ONLY cached EC/Super I/O registers and FALL THROUGH so SMN/ADL/NVML/NVMe
                        // silicon temperatures still refresh independently without holding stale CPU temps.
                        if (_hasCachedEcFields)
                        {
                            f1h = _cachedF1h;
                            f1l = _cachedF1l;
                            f2h = _cachedF2h;
                            f2l = _cachedF2l;
                            modeVal = _cachedModeVal;
                            f1Ctrl = _cachedF1Ctrl;
                            f2Ctrl = _cachedF2Ctrl;
                            ecVrmTemp = _cachedEcVrmTemp;
                            ecAmbientTemp = _cachedEcAmbientTemp;
                            ecPchTemp = _cachedEcPchTemp;
                            ecSocketTemp = _cachedEcSocketTemp;
                            rail12V = _cachedRail12V;
                            rail5V = _cachedRail5V;
                            rail33V = _cachedRail33V;
                            vcoreVolts = _cachedVcoreVolts;
                            vsocVolts = _cachedVsocVolts;
                            ecDdrTemp = _cachedEcDdrTemp;
                            ecDcAdc = _cachedEcDcAdc;
                            sioFan1 = _cachedSioFan1;
                            sioFan2 = _cachedSioFan2;
                            fan3Rpm = _cachedFan3Rpm;
                            fan3Pct = _cachedFan3Pct;
                            fan3Manual = _cachedFan3Manual;
                            fan4Rpm = _cachedFan4Rpm;
                            fan4Pct = _cachedFan4Pct;
                            fan4Manual = _cachedFan4Manual;
                            extraFans = _cachedExtraFans;
                            detectedFanCount = _cachedDetectedFanCount > 0 ? _cachedDetectedFanCount : p.FanCount;
                            // Reuse cached EC temps for display ONLY briefly; HasValidCpuTemp will stay false unless SMN/ADL refreshes fresh silicon temp.
                            if (_lastEcReadUtc != DateTime.MinValue && (sampleUtc - _lastEcReadUtc).TotalSeconds <= EC_CACHE_DISPLAY_MAX_AGE_SEC)
                            {
                                ecCpuTemp = _cachedEcCpuTemp;
                                ecGpuTemp = _cachedEcGpuTemp;
                            }
                        }
                    }
                    else
                    {
                        ecReadSucceeded = true;
                        if (AccessMethod == EcAccessMethod.SuperIo2E || AccessMethod == EcAccessMethod.SuperIo4E)
                        {
                            bool hasExplicitSioMap = p.HasExplicitSuperIoChannelMap();
                            List<FanChannelReading> sioExtras = new List<FanChannelReading>(4);
                            int winPowerMode = _isSimulatedMode ? -1 : WindowsPowerMode.GetActiveModeCode();
                            modeVal = (winPowerMode >= 0 && winPowerMode <= 2) ? (byte)winPowerMode : (byte)0;
                            f1h = 0; f1l = 0; f2h = 0; f2l = 0;

                            if (hasExplicitSioMap)
                            {
                                FanChannelDescriptor[] mapped = p.GetEffectiveFanChannels();
                                detectedFanCount = mapped.Length;
                                for (int i = 0; i < mapped.Length; i++)
                                {
                                    FanChannelDescriptor desc = mapped[i];
                                    if (desc == null || desc.SuperIoChannel <= 0) continue;
                                    int chRpm = desc.HasTachometer ? ReadSuperIoDirectChannelRpm(desc.SuperIoChannel) : 0;
                                    int chPct;
                                    bool chMan;
                                    ReadSuperIoChannelDuty(desc.SuperIoChannel, out chPct, out chMan);
                                    byte encodedCtrl = (byte)(chMan ? (0x80 | (chPct & 0x7F)) : 0x00);

                                    if (desc.FanId == 1)
                                    {
                                        sioFan1 = chRpm;
                                        f1Ctrl = encodedCtrl;
                                    }
                                    else if (desc.FanId == 2)
                                    {
                                        sioFan2 = chRpm;
                                        f2Ctrl = encodedCtrl;
                                    }
                                    else
                                    {
                                        if (desc.FanId == 3)
                                        {
                                            fan3Rpm = chRpm;
                                            fan3Pct = chPct;
                                            fan3Manual = chMan ? 1 : 0;
                                        }
                                        else if (desc.FanId == 4)
                                        {
                                            fan4Rpm = chRpm;
                                            fan4Pct = chPct;
                                            fan4Manual = chMan ? 1 : 0;
                                        }
                                        sioExtras.Add(new FanChannelReading
                                        {
                                            FanId = desc.FanId,
                                            Label = !string.IsNullOrEmpty(desc.Label) ? desc.Label : FanChannelDescriptor.GetDefaultLabel(desc.FanId, desc.Role),
                                            Role = desc.Role,
                                            Rpm = chRpm,
                                            DutyPct = chPct,
                                            IsManual = chMan,
                                            HasTachometer = desc.HasTachometer,
                                            IsWritable = desc.IsWritable && !p.IsInherentlyReadOnly,
                                            SuperIoChannel = desc.SuperIoChannel
                                        });
                                    }
                                }
                            }
                            else if (IsActiveSuperIoNuvoton)
                            {
                                // Unpaired Nuvoton desktop motherboard (Safe Read-Only live telemetry):
                                // Discover all active tachometer headers non-destructively and latch observed channels
                                // so fans spinning down to 0 RPM remain anchored to their assigned tiles.
                                SuperIoChipSpec nctSpec;
                                if (TryGetActiveSuperIoChipSpec(out nctSpec))
                                {
                                    for (int physCh = 1; physCh <= nctSpec.MaxTachChannels; physCh++)
                                    {
                                        int chRpm = ReadNuvotonDirectChannelRpm(physCh);
                                        if (chRpm > 0 && !_latchedNuvotonActiveChannels.Contains(physCh))
                                        {
                                            _latchedNuvotonActiveChannels.Add(physCh);
                                        }
                                    }

                                    for (int i = 0; i < _latchedNuvotonActiveChannels.Count; i++)
                                    {
                                        int fanId = i + 1;
                                        int physCh = _latchedNuvotonActiveChannels[i];
                                        int chRpm = ReadNuvotonDirectChannelRpm(physCh);
                                        int chPct;
                                        bool chMan;
                                        ReadNuvotonChannelDuty(physCh, out chPct, out chMan);
                                        byte encodedCtrl = (byte)(chMan ? (0x80 | (chPct & 0x7F)) : (chPct & 0x7F));

                                        if (fanId == 1)
                                        {
                                            sioFan1 = chRpm;
                                            f1Ctrl = encodedCtrl;
                                        }
                                        else if (fanId == 2)
                                        {
                                            sioFan2 = chRpm;
                                            f2Ctrl = encodedCtrl;
                                        }
                                        else
                                        {
                                            string chLabel;
                                            FanChannelRole chRole;
                                            FanThermalSource chSrc;
                                            GetSuperIoChannelMetadata(nctSpec, physCh, fanId, out chLabel, out chRole, out chSrc);
                                            if (fanId == 3)
                                            {
                                                fan3Rpm = chRpm;
                                                fan3Pct = chPct;
                                                fan3Manual = chMan ? 1 : 0;
                                            }
                                            else if (fanId == 4)
                                            {
                                                fan4Rpm = chRpm;
                                                fan4Pct = chPct;
                                                fan4Manual = chMan ? 1 : 0;
                                            }
                                            sioExtras.Add(new FanChannelReading
                                            {
                                                FanId = fanId,
                                                Label = chLabel,
                                                Role = chRole,
                                                Rpm = chRpm,
                                                DutyPct = chPct,
                                                IsManual = chMan,
                                                HasTachometer = true,
                                                IsWritable = false, // Read-only until paired via VerifiedStandardSuperIo
                                                SuperIoChannel = physCh
                                            });
                                        }
                                    }
                                    detectedFanCount = Math.Max(p.FanCount, _latchedNuvotonActiveChannels.Count);
                                }
                            }
                            else
                            {
                                sioFan1 = ReadSuperIoFanRpm(1);
                                sioFan2 = ReadSuperIoFanRpm(2);

                                byte ext1 = ReadSuperIoHwReg(0x6B); // APU Fan extended duty (0x6B)
                                byte ext2 = ReadSuperIoHwReg(0x73); // Sys Fan extended duty (0x73)

                                byte reg16 = ReadSuperIoHwReg(0x16); // APU Fan manual mode register (0x16)
                                byte reg17 = ReadSuperIoHwReg(0x17); // Sys Fan manual mode register (0x17)
                                bool f1Auto = (reg16 & 0x80) != 0;
                                bool f2Auto = (reg17 & 0x80) != 0;

                                // Dynamically match IT8613E Reg 0x14 Bit 7 PWM polarity (Direct Active-High vs Inverted Active-Low)
                                bool sioInverted = IsSuperIoPwmInverted();
                                int f1Duty = DecodeSuperIoDutyPct(ext1, sioInverted);
                                int f2Duty = DecodeSuperIoDutyPct(ext2, sioInverted);
                                f1Ctrl = (byte)(f1Auto ? 0x00 : (0x80 | (f1Duty & 0x7F)));
                                f2Ctrl = (byte)(f2Auto ? 0x00 : (0x80 | (f2Duty & 0x7F)));

                                // Non-destructive discovery of additional active Super I/O channels (e.g. Ch2 or Ch4/Ch5
                                // on 3-fan NAS boards like AOOSTAR WTR MAX where Fan1 latched Ch1 and Fan2 latched Ch3).
                                int nextExtraId = 3;
                                for (int physCh = 1; physCh <= 6; physCh++)
                                {
                                    if (physCh == _latchedSioFan1Channel || physCh == _latchedSioFan2Channel)
                                        continue;
                                    int extraRpm = ReadSuperIoDirectChannelRpm(physCh);
                                    if (extraRpm > 0)
                                    {
                                        int exPct;
                                        bool exMan;
                                        ReadSuperIoChannelDuty(physCh, out exPct, out exMan);
                                        if (nextExtraId == 3)
                                        {
                                            fan3Rpm = extraRpm;
                                            fan3Pct = exPct;
                                            fan3Manual = exMan ? 1 : 0;
                                        }
                                        else if (nextExtraId == 4)
                                        {
                                            fan4Rpm = extraRpm;
                                            fan4Pct = exPct;
                                            fan4Manual = exMan ? 1 : 0;
                                        }
                                        sioExtras.Add(new FanChannelReading
                                        {
                                            FanId = nextExtraId,
                                            Label = (nextExtraId == 3) ? "REAR / BAY FAN" : string.Format("AUX FAN {0}", nextExtraId),
                                            Role = (nextExtraId == 3) ? FanChannelRole.HddBay : FanChannelRole.Aux,
                                            Rpm = extraRpm,
                                            DutyPct = exPct,
                                            IsManual = exMan,
                                            HasTachometer = true,
                                            IsWritable = false, // Read-only until paired/mapped via VerifiedStandardSuperIo
                                            SuperIoChannel = physCh
                                        });
                                        nextExtraId++;
                                    }
                                }
                                detectedFanCount = Math.Max(p.FanCount, 2 + sioExtras.Count);
                            }

                            if (sioExtras.Count > 0)
                            {
                                extraFans = sioExtras.ToArray();
                            }

                            if (IsActiveSuperIoNuvoton)
                            {
                                int nctCpu, nctVrm, nctAmb, nctPch, nctSock;
                                ReadNuvotonTemperatures(out nctCpu, out nctVrm, out nctAmb, out nctPch, out nctSock);
                                ecCpuTemp = nctCpu;
                                if (nctVrm >= MIN_VALID_SENSOR_TEMP_C && nctVrm <= MAX_VALID_SENSOR_TEMP_C) ecVrmTemp = (byte)nctVrm;
                                if (nctAmb >= MIN_VALID_SENSOR_TEMP_C && nctAmb <= 95) ecAmbientTemp = (byte)nctAmb;
                                ecPchTemp = nctPch;
                                ecSocketTemp = nctSock;
                                if (!LeanServiceMode)
                                {
                                    ReadNuvotonVoltages(out rail12V, out rail5V, out rail33V, out vcoreVolts, out vsocVolts);
                                }
                                ecGpuTemp = 0;
                            }
                            else
                            {
                                // IT87 hardware monitor temperature channels:
                                // Channel 1: 0x29
                                // Channel 2: 0x2A
                                // Channel 3: 0x2B (HWiNFO64 Temperature 3 - CPU diode on TOPC TS-12C / IT8613, matches Tctl)
                                // Channel 4: 0x2C (HWiNFO64 Temperature 4)
                                // Channel 5: 0x2D (HWiNFO64 Temperature 5 - VRM MOSFET thermistor)
                                // Channel 6: 0x2E (HWiNFO64 Temperature 6 - Motherboard / Chassis Ambient thermistor)
                                // Channel 7: 0x2F (Extended thermistor channel)
                                byte t1 = ReadSuperIoHwReg(0x29);
                                byte t2 = ReadSuperIoHwReg(0x2A);
                                byte t3 = ReadSuperIoHwReg(0x2B);
                                byte t4 = ReadSuperIoHwReg(0x2C);
                                byte t5 = ReadSuperIoHwReg(0x2D);
                                byte t6 = ReadSuperIoHwReg(0x2E);
                                byte t7 = ReadSuperIoHwReg(0x2F);

                                int temp1 = (sbyte)t1;
                                int temp2 = (sbyte)t2;
                                int temp3 = (sbyte)t3;
                                int temp4 = (sbyte)t4;
                                int temp5 = (sbyte)t5;
                                int temp6 = (sbyte)t6;
                                int temp7 = (sbyte)t7;

                                // Prioritize connected channel 3 (0x2B) if valid (5..115°C), else channel 1 (0x29)
                                if (temp3 >= MIN_VALID_SENSOR_TEMP_C && temp3 <= MAX_VALID_SENSOR_TEMP_C) ecCpuTemp = temp3;
                                else if (temp1 >= MIN_VALID_SENSOR_TEMP_C && temp1 <= MAX_VALID_SENSOR_TEMP_C) ecCpuTemp = temp1;
                                else if (temp2 >= MIN_VALID_SENSOR_TEMP_C && temp2 <= MAX_VALID_SENSOR_TEMP_C) ecCpuTemp = temp2;
                                else ecCpuTemp = 0;

                                // Motherboard / Chassis Ambient thermistor:
                                // Channel 6 (0x2E) on TOPC TS-12C / IT8613 = HWiNFO64 Temperature 6 (41..49°C)
                                if (temp6 >= MIN_VALID_SENSOR_TEMP_C && temp6 <= MAX_VALID_SENSOR_TEMP_C) ecAmbientTemp = (byte)temp6;
                                else if (temp7 >= MIN_VALID_SENSOR_TEMP_C && temp7 <= MAX_VALID_SENSOR_TEMP_C) ecAmbientTemp = (byte)temp7;
                                else if (temp4 >= MIN_VALID_SENSOR_TEMP_C && temp4 <= MAX_VALID_SENSOR_TEMP_C) ecAmbientTemp = (byte)temp4;
                                else if (temp2 >= MIN_VALID_SENSOR_TEMP_C && temp2 <= MAX_VALID_SENSOR_TEMP_C) ecAmbientTemp = (byte)temp2;
                                else if (temp1 >= MIN_VALID_SENSOR_TEMP_C && temp1 <= MAX_VALID_SENSOR_TEMP_C) ecAmbientTemp = (byte)temp1;
                                else if (temp5 >= MIN_VALID_SENSOR_TEMP_C && temp5 <= MAX_VALID_SENSOR_TEMP_C) ecAmbientTemp = (byte)Math.Max(25, temp5 - 12);

                                // VRM MOSFET thermistor:
                                // Channel 5 (0x2D) on TOPC TS-12C / IT8613 = HWiNFO64 Temperature 5 (43..65°C)
                                if (temp5 >= MIN_VALID_SENSOR_TEMP_C && temp5 <= MAX_VALID_SENSOR_TEMP_C) ecVrmTemp = (byte)temp5;
                                else if (temp6 >= MIN_VALID_SENSOR_TEMP_C && temp6 <= MAX_VALID_SENSOR_TEMP_C) ecVrmTemp = (byte)temp6;

                                ecGpuTemp = (temp2 >= MIN_VALID_SENSOR_TEMP_C && temp2 <= MAX_VALID_SENSOR_TEMP_C) ? temp2 : 0;
                            }
                        }
                        else
                        {
                            if (isAcpiPortIo)
                            {
                                AcpiEcHardwareReadCount++;
                                ecFreshPortIoSample = true;
                            }
                            // Atomic double-read latching on 16-bit EC tachometer registers to prevent MSB/LSB rollover tearing
                            byte f1h1 = ReadRegInternal(p.RegFan1Hi);
                            byte f1l1 = ReadRegInternal(p.RegFan1Lo);
                            byte f1h2 = ReadRegInternal(p.RegFan1Hi);
                            f1h = f1h2;
                            f1l = (f1h1 == f1h2) ? f1l1 : ReadRegInternal(p.RegFan1Lo);

                            byte f2h1 = ReadRegInternal(p.RegFan2Hi);
                            byte f2l1 = ReadRegInternal(p.RegFan2Lo);
                            byte f2h2 = ReadRegInternal(p.RegFan2Hi);
                            f2h = f2h2;
                            f2l = (f2h1 == f2h2) ? f2l1 : ReadRegInternal(p.RegFan2Lo);

                            ecCpuTemp = ReadRegInternal(p.RegCpuTemp);
                            modeVal = ResolveValidEcModeByte(ReadRegInternal(p.RegModeStatus), _hasCachedEcFields, _cachedModeVal);
                            f1Ctrl  = ResolveValidEcControlByte(ReadRegInternal(p.RegFan1Ctrl), _hasCachedEcFields, _cachedF1Ctrl);
                            f2Ctrl  = ResolveValidEcControlByte(ReadRegInternal(p.RegFan2Ctrl), _hasCachedEcFields, _cachedF2Ctrl);

                            // Multi-fan EC channels (e.g. 3-4 channel NAS EC such as Minisforum N5 IT5571)
                            if (p.FanChannels != null && p.FanChannels.Length > 2)
                            {
                                List<FanChannelReading> ecExtras = new List<FanChannelReading>(p.FanChannels.Length - 2);
                                for (int i = 0; i < p.FanChannels.Length; i++)
                                {
                                    FanChannelDescriptor desc = p.FanChannels[i];
                                    if (desc == null || desc.FanId <= 2) continue;
                                    int chRpm = 0;
                                    if (desc.HasTachometer && desc.EcTachHi != 0 && desc.EcTachLo != 0)
                                    {
                                        byte eh1 = ReadRegInternal(desc.EcTachHi);
                                        byte el1 = ReadRegInternal(desc.EcTachLo);
                                        byte eh2 = ReadRegInternal(desc.EcTachHi);
                                        byte el = (eh1 == eh2) ? el1 : ReadRegInternal(desc.EcTachLo);
                                        chRpm = DecodeTachometerRpm(eh2, el);
                                    }
                                    byte ctrlVal = (desc.EcCtrlReg != 0) ? ReadRegInternal(desc.EcCtrlReg) : (byte)0x00;
                                    int chPct = (ctrlVal != 0xFF) ? (ctrlVal & 0x7F) : 0;
                                    bool chMan = (ctrlVal != 0xFF && (ctrlVal & 0x80) != 0);
                                    if (desc.FanId == 3) { fan3Rpm = chRpm; fan3Pct = chPct; fan3Manual = chMan ? 1 : 0; }
                                    else if (desc.FanId == 4) { fan4Rpm = chRpm; fan4Pct = chPct; fan4Manual = chMan ? 1 : 0; }
                                    ecExtras.Add(new FanChannelReading
                                    {
                                        FanId = desc.FanId,
                                        Label = !string.IsNullOrEmpty(desc.Label) ? desc.Label : FanChannelDescriptor.GetDefaultLabel(desc.FanId, desc.Role),
                                        Role = desc.Role,
                                        Rpm = chRpm,
                                        DutyPct = chPct,
                                        IsManual = chMan,
                                        HasTachometer = desc.HasTachometer,
                                        IsWritable = desc.IsWritable && !p.IsInherentlyReadOnly,
                                        SuperIoChannel = 0
                                    });
                                }
                                if (ecExtras.Count > 0) extraFans = ecExtras.ToArray();
                                detectedFanCount = p.FanChannels.Length;
                            }

                            // On slow ACPI Port I/O, sample optional/auxiliary EC sensor registers at a relaxed
                            // 2.5s cadence (cutting each EC burst from 15 reads to 10 reads) while keeping MMIO full-rate.
                            bool readAuxRegs = !isAcpiPortIo || !allowPortIoThrottle || !_hasCachedEcFields || _acpiEcAuxRegsThrottle.TryBegin();
                            if (readAuxRegs)
                            {
                                if (p.RegGpuTemp > 0) ecGpuTemp = ReadRegInternal(p.RegGpuTemp);
                                if (p.RegVrmTemp > 0) ecVrmTemp = ReadRegInternal(p.RegVrmTemp);
                                if (p.RegAmbientTemp > 0) ecAmbientTemp = ReadRegInternal(p.RegAmbientTemp);
                                if (p.RegDdrTemp > 0) ecDdrTemp = ReadRegInternal(p.RegDdrTemp);
                                if (p.RegDcVoltsAdc > 0) ecDcAdc = ReadRegInternal(p.RegDcVoltsAdc);
                            }
                            else
                            {
                                ecGpuTemp = _cachedEcGpuTemp;
                                ecVrmTemp = _cachedEcVrmTemp;
                                ecAmbientTemp = _cachedEcAmbientTemp;
                                ecDdrTemp = _cachedEcDdrTemp;
                                ecDcAdc = _cachedEcDcAdc;
                            }
                        }

                        _hasCachedEcFields = true;
                        _lastEcReadUtc = sampleUtc;
                        _cachedF1h = f1h;
                        _cachedF1l = f1l;
                        _cachedF2h = f2h;
                        _cachedF2l = f2l;
                        _cachedModeVal = modeVal;
                        _cachedF1Ctrl = f1Ctrl;
                        _cachedF2Ctrl = f2Ctrl;
                        _cachedEcVrmTemp = ecVrmTemp;
                        _cachedEcAmbientTemp = ecAmbientTemp;
                        _cachedEcPchTemp = ecPchTemp;
                        _cachedEcSocketTemp = ecSocketTemp;
                        _cachedRail12V = rail12V;
                        _cachedRail5V = rail5V;
                        _cachedRail33V = rail33V;
                        _cachedVcoreVolts = vcoreVolts;
                        _cachedVsocVolts = vsocVolts;
                        _cachedEcDdrTemp = ecDdrTemp;
                        _cachedEcDcAdc = ecDcAdc;
                        _cachedEcCpuTemp = ecCpuTemp;
                        _cachedEcGpuTemp = ecGpuTemp;
                        _cachedSioFan1 = sioFan1;
                        _cachedSioFan2 = sioFan2;
                        _cachedFan3Rpm = fan3Rpm;
                        _cachedFan3Pct = fan3Pct;
                        _cachedFan3Manual = fan3Manual;
                        _cachedFan4Rpm = fan4Rpm;
                        _cachedFan4Pct = fan4Pct;
                        _cachedFan4Manual = fan4Manual;
                        _cachedExtraFans = extraFans;
                        _cachedDetectedFanCount = detectedFanCount;
                    }
                }
            }

            int adlTemp = 0, adlCpuTemp = 0, adlPowerWatts = 0, cpuPwr = 0, gfxPwr = 0, socPwr = 0, pwrLim = 0, cpuClk = 0, gfxClk = 0, gfxAct = 0, gfxVolt = 0, memClk = 0, hotspot = 0, npuClk = 0, npuAct = -1;
            int adlFclk = 0, adlGfxCurr = 0, adlSocCurr = 0;
            int gpuMemTemp = 0, gpuFanRpm = 0, gpuFanPct = -1;
            bool gpuFanSupported = false;
            string pwrSrc = "";
            NvmlTelemetry nvml = default(NvmlTelemetry);

            bool allowActiveSilicon = CanRunActiveSiliconProbes(Profile, _isSimulatedMode);
            bool allowReadOnlyPawnSmn = CanUseReadOnlyPawnIoSmn(_isSimulatedMode);
            int preSmnTctl = (TestSiliconTempProvider != null)
                ? TestSiliconTempProvider()
                : ((!_isSimulatedMode && LeanServiceMode && IsAmdCpuPlatform() && NativeInpOut.ActiveDriver != HardwareDriverEngine.None)
                    ? ReadAmdCpuTempTctl(!allowActiveSilicon && allowReadOnlyPawnSmn)
                    : 0);
            bool skipHeavyGpuDlls = _isSimulatedMode || (LeanServiceMode && ((preSmnTctl >= MIN_VALID_SENSOR_TEMP_C && preSmnTctl <= MAX_VALID_SENSOR_TEMP_C) || (ecReadSucceeded && ecCpuTemp >= MIN_VALID_SENSOR_TEMP_C && ecCpuTemp <= MAX_VALID_SENSOR_TEMP_C)));

            if (!skipHeavyGpuDlls)
            {
                _adlSensor.ReadTelemetryDetailed(out adlTemp, out adlCpuTemp, out adlPowerWatts, out cpuPwr, out gfxPwr, out socPwr,
                    out pwrLim, out cpuClk, out gfxClk, out gfxAct, out gfxVolt, out pwrSrc,
                    out memClk, out hotspot, out npuClk, out npuAct, out adlFclk, out adlGfxCurr, out adlSocCurr,
                    out gpuMemTemp, out gpuFanRpm, out gpuFanPct, out gpuFanSupported);

                // Multi-vendor desktop fallback: read WHQL NVIDIA NVML (nvml.dll) when AMD ADL2 reports no GPU
                if (adlTemp <= 0 && adlPowerWatts <= 0 && gfxClk <= 0)
                {
                    nvml = _nvmlSensor.ReadTelemetry();
                    if (nvml.IsAvailable)
                    {
                        if (nvml.GpuTempC > 0) adlTemp = nvml.GpuTempC;
                        if (nvml.PowerWatts > 0)
                        {
                            adlPowerWatts = nvml.PowerWatts;
                            gfxPwr = nvml.PowerWatts;
                            pwrSrc = "NVIDIA NVML (nvml.dll)";
                        }
                        if (nvml.PowerLimitWatts > 0) pwrLim = nvml.PowerLimitWatts;
                        if (nvml.GraphicsClockMhz > 0) gfxClk = nvml.GraphicsClockMhz;
                        if (nvml.MemoryClockMhz > 0) memClk = nvml.MemoryClockMhz;
                        if (nvml.GpuLoadPct >= 0) gfxAct = nvml.GpuLoadPct;
                    }
                }
            }

            // High-precision silicon junction resolution (matches HWiNFO64 / LibreHardwareMonitor / Core Temp):
            // Tier 1: AMD SMN silicon register 0x00059800 (Tctl/Tdie) - exact silicon die junction temperature
            //         Prioritized on verified writable profiles AND on read-only/unverified AMD profiles whenever
            //         the signed HVCI-safe PawnIO AMDFamily17 module is loaded (strictly read-only, zero raw PCI writes),
            //         avoiding ADL2 PMLOG_TEMPERATURE_CPU under-reads (~6-10°C below Tdie on Ryzen 4000/5000 mobile APUs).
            // Tier 2: AMD ADL2 PMLOG (via atiadlxx.dll) - preferred first only on read-only systems without PawnIO AMDFamily17
            // Tier 3: Super I/O / EC CPU Thermistor
            bool hasFreshCpuTemp;
            int cpuTemp = ResolveCpuTemperatureSource(
                allowActiveSilicon,
                allowReadOnlyPawnSmn,
                adlCpuTemp,
                ecCpuTemp,
                ecReadSucceeded,
                delegate(bool pawnIoOnly)
                {
                    if (preSmnTctl >= MIN_VALID_SENSOR_TEMP_C && preSmnTctl <= MAX_VALID_SENSOR_TEMP_C)
                        return preSmnTctl;
                    if (!_isSimulatedMode && IsAmdCpuPlatform() && NativeInpOut.ActiveDriver != HardwareDriverEngine.None)
                        return ReadAmdCpuTempTctl(pawnIoOnly);
                    return 0;
                },
                out hasFreshCpuTemp);

            bool hasFreshGpuTemp = false;
            int gpuTemp = 0;
            if (adlTemp >= MIN_VALID_SENSOR_TEMP_C && adlTemp <= MAX_VALID_SENSOR_TEMP_C)
            {
                gpuTemp = adlTemp;
                hasFreshGpuTemp = true;
            }
            else if (ecGpuTemp >= MIN_VALID_SENSOR_TEMP_C && ecGpuTemp <= MAX_VALID_SENSOR_TEMP_C)
            {
                gpuTemp = ecGpuTemp;
                hasFreshGpuTemp = ecReadSucceeded;
            }

            string modeStr = "Unknown";
            int modeCode = (modeVal <= 2) ? (int)modeVal : -1;
            if (!ecAvailable)
            {
                modeStr = "[Safe Telemetry]";
            }
            else
            {
                switch (modeVal)
                {
                    case 0: modeStr = "Balanced"; break;
                    case 1: modeStr = "Performance"; break;
                    case 2: modeStr = "Silent"; break;
                    default: modeCode = -1; break;
                }
            }

            int f1Ec = DecodeTachometerRpm(f1h, f1l);

            int f2Ec = DecodeTachometerRpm(f2h, f2l);

            if (isAcpiPortIo && !_isSimulatedMode)
            {
                if (ecFreshPortIoSample)
                {
                    f1Ec = FilterEcTachometerRpm(1, f1Ec);
                    f2Ec = FilterEcTachometerRpm(2, f2Ec);
                }
                else
                {
                    f1Ec = GetLastFilteredEcTachometerRpm(1, f1Ec);
                    f2Ec = GetLastFilteredEcTachometerRpm(2, f2Ec);
                }
            }

            int resolvedSio1 = 0;

            int resolvedSio2 = 0;

            if (SuperIoBaseAddr != 0)

            {

                resolvedSio1 = sioFan1;

                resolvedSio2 = sioFan2;

            }

            int rawFan1Rpm = (resolvedSio1 > 0) ? resolvedSio1 : f1Ec;
            int rawFan2Rpm = (resolvedSio2 > 0) ? resolvedSio2 : f2Ec;
            bool f1ManualActive = (f1Ctrl != 0xFF && (f1Ctrl & 0x80) != 0);
            bool f2ManualActive = (f2Ctrl != 0xFF && (f2Ctrl & 0x80) != 0);
            int f1CmdPct = f1ManualActive ? (f1Ctrl & 0x7F) : -1;
            int f2CmdPct = f2ManualActive ? (f2Ctrl & 0x7F) : -1;
            bool f1ZeroCmd = f1ManualActive && (f1CmdPct == 0);
            bool f2ZeroCmd = f2ManualActive && (f2CmdPct == 0);
            int fan1Rpm = DebounceTachometerZero(1, rawFan1Rpm, f1ZeroCmd, f1CmdPct);
            int fan2Rpm = DebounceTachometerZero(2, rawFan2Rpm, f2ZeroCmd, f2CmdPct);

            int apuPower = adlPowerWatts > 0

                ? adlPowerWatts

                : EstimateApuPowerWatts(cpuTemp, gpuTemp, modeCode);

            if (adlPowerWatts <= 0)

            {
                pwrSrc = "EC Thermal-TDP Model (CPU/iGPU Temp + Active BIOS Mode)";
            }

            NvmeTelemetry nvme = default(NvmeTelemetry);
            MemoryTelemetry mem = default(MemoryTelemetry);
            AmdSmuTelemetry smu = default(AmdSmuTelemetry);
            RtssTelemetry rtss = default(RtssTelemetry);
            EtwLatencyTelemetry etw = default(EtwLatencyTelemetry);
            RadeonSettingsTelemetry rad = default(RadeonSettingsTelemetry);
            FrameGenTelemetry cfxFg = default(FrameGenTelemetry);
            CpuCoreTelemetry cpuCores = default(CpuCoreTelemetry);
            string activeGameProc = null;
            int activeGamePid = 0;

            int smbiosRamSpeedMt = 0;
            bool smbiosRamSpeedIsRatedOnly = false;
            bool preResolvedDiscreteGpu = false;
            int cpuPkgRaplWatts = (!_isSimulatedMode && !LeanServiceMode) ? SampleAmdCpuPackagePowerWatts() : 0;
            if (!_isSimulatedMode)
            {
                if (!LeanServiceMode)
                {
                    SystemStorageMemorySensor.Sample(out nvme, out mem);
                    smbiosRamSpeedMt = Ddr5SpdSensor.GetConfiguredRamSpeedMt(out smbiosRamSpeedIsRatedOnly);
                    // Read-only architectural APERF/MPERF MSRs (0xC00000E7/0xC00000E8) are safe on all AMD CPUs
                    // including read-only/unverified desktop motherboards (e.g. AM5 X870E + 9800X3D);
                    // zero-driver native Windows PDH % Processor Performance provides automatic fallback.
                    bool allowReadOnlyMsrClocks = IsAmdCpuPlatform()
                        && NativeInpOut.ActiveDriver == HardwareDriverEngine.PawnIO
                        && PawnIoDriver.HasAmdSmnModule;
                    cpuCores = CpuCoreSensor.Sample(cpuClk, allowReadOnlyMsrClocks, true);
                    cpuClk = ResolveEffectivePackageCpuClockMhz(cpuClk, cpuCores);
                    if (cpuClk > 0)
                    {
                        _lastValidCpuClockMhz = cpuClk;
                        _lastValidCpuClockUtc = DateTime.UtcNow;
                    }
                    else if (_lastValidCpuClockMhz > 0 && (DateTime.UtcNow - _lastValidCpuClockUtc).TotalSeconds <= 5.0)
                    {
                        cpuClk = _lastValidCpuClockMhz;
                    }
                    rtss = FpsMonitor.GetTelemetry();
                    etw = EtwLatencyMonitor.GetTelemetry(AllowEtwAutoStart);
                    activeGameProc = !string.IsNullOrEmpty(rtss.ProcessName) ? rtss.ProcessName : etw.ProcessName;
                    activeGamePid = rtss.ProcessId > 0 ? rtss.ProcessId : (int)etw.ProcessId;
                    rad = RadeonSettingsSensor.Sample(activeGameProc);
                    if (activeGamePid > 0)
                        cfxFg = CapFrameXFrameGenReader.SampleForProcess(activeGamePid);

                    string earlyGpuName = !string.IsNullOrEmpty(nvml.GpuName) ? nvml.GpuName : rad.GpuDesc;
                    preResolvedDiscreteGpu = nvml.IsAvailable || RadeonSettingsSensor.IsDiscreteGpuDescription(earlyGpuName) ||
                        (Profile != null && Profile.IsReadOnly && (rad.SmartAccessMemory || adlPowerWatts > 95 || gfxClk > 2950));

                    // On discrete-GPU desktops, ADL memClk, adlFclk, adlGfxCurr, adlSocCurr, gfxVolt & apuPower belong to
                    // the discrete GPU (e.g. RX 9070), not the CPU — isolate SMU inputs to RAPL CPU power, Vcore & SMBIOS MCLK.
                    int configuredSmbiosMclk = (smbiosRamSpeedMt > 0 && !smbiosRamSpeedIsRatedOnly) ? (smbiosRamSpeedMt / 2) : 0;
                    int smuPowerW, smuMemClk, smuVoltMv, smuAdlFclk, smuAdlGfxCurr, smuAdlSocCurr;
                    ResolveSmuInputsForPlatform(
                        preResolvedDiscreteGpu, cpuPwr, cpuPkgRaplWatts, apuPower, gfxVolt, vcoreVolts,
                        memClk, configuredSmbiosMclk, adlFclk, adlGfxCurr, adlSocCurr,
                        out smuPowerW, out smuMemClk, out smuVoltMv, out smuAdlFclk, out smuAdlGfxCurr, out smuAdlSocCurr);
                    smu = AmdSmuSiliconSensor.Sample(
                        smuPowerW,
                        cpuClk, smuMemClk, smuVoltMv, smuAdlFclk, smuAdlGfxCurr, smuAdlSocCurr,
                        false, allowActiveSilicon);
                }
                else if (Profile == null || Profile.HasDualFans)
                {
                    // Keep lightweight NVMe temp sampling on dual-fan boards so Sys Fan reacts to NVMe >= 65C
                    SystemStorageMemorySensor.Sample(out nvme, out mem);
                }
            }

            // DDR5 Dual Stacked SO-DIMM Thermal Resolution (skipped in LeanServiceMode / simulation mode)
            int ddrCount = (LeanServiceMode || _isSimulatedMode) ? 0 : GetDdrStickCount(mem.TotalGb, allowActiveSilicon);
            int ddrTemp1 = 0;
            int ddrTemp2 = 0;
            int ddrComposite = 0;

            int spd1, spd2;
            bool spd1Ok, spd2Ok;
            Ddr5SpdSensor.SampleDualSticks(!LeanServiceMode && allowActiveSilicon, out spd1, out spd1Ok, out spd2, out spd2Ok);

            if (spd1Ok && spd2Ok)
            {
                ddrCount = 2;
                ddrTemp1 = spd1;
                ddrTemp2 = spd2;
                ddrComposite = Math.Max(ddrTemp1, ddrTemp2);
            }
            else if (spd1Ok && !spd2Ok)
            {
                if (ddrCount == 2)
                {
                    // 2 physical sticks verified: Slot 0 measured, Slot 1 (stacked top SODIMM) modelled +4°C warmer
                    ddrTemp1 = spd1;
                    ddrTemp2 = Math.Min(95, spd1 + 4);
                    ddrComposite = Math.Max(ddrTemp1, ddrTemp2);
                }
                else
                {
                    ddrCount = 1;
                    ddrTemp1 = spd1;
                    ddrTemp2 = 0;
                    ddrComposite = spd1;
                }
            }
            else if (!spd1Ok && spd2Ok)
            {
                if (ddrCount == 2)
                {
                    ddrTemp2 = spd2;
                    ddrTemp1 = Math.Max(25, spd2 - 4);
                    ddrComposite = Math.Max(ddrTemp1, ddrTemp2);
                }
                else
                {
                    ddrCount = 1;
                    ddrTemp1 = spd2;
                    ddrTemp2 = 0;
                    ddrComposite = spd2;
                }
            }
            else
            {
                // Super I/O / EC thermistor fallback & stacked SODIMM gradient model
                int baseDdr = (ecDdrTemp >= MIN_VALID_SENSOR_TEMP_C && ecDdrTemp <= 95)
                    ? (int)ecDdrTemp
                    : ((ecAmbientTemp >= MIN_VALID_SENSOR_TEMP_C && ecAmbientTemp <= 95)
                        ? (int)Math.Min(95, Math.Max(MIN_VALID_SENSOR_TEMP_C, Math.Round(ecAmbientTemp + 6.0 + (mem.IsAvailable ? mem.LoadPct : 35) * 0.04)))
                        : (cpuTemp > 0 ? (int)Math.Max(25, Math.Min(80, Math.Round(35.0 + (cpuTemp - 35.0) * 0.28))) : 0));

                if (baseDdr > 0)
                {
                    if (ddrCount == 2)
                    {
                        // In mini PCs, SODIMMs are physically stacked:
                        // Slot 1 (Top stick) runs hotter due to restricted dissipation & radiant heat
                        // Slot 0 (Bottom stick) runs ~6°C cooler (as verified in HWiNFO64: 41.5°C vs 47.8°C)
                        ddrTemp2 = baseDdr;
                        ddrTemp1 = Math.Max(25, baseDdr - 6);
                        ddrComposite = baseDdr;
                    }
                    else
                    {
                        ddrTemp1 = baseDdr;
                        ddrTemp2 = 0;
                        ddrComposite = baseDdr;
                    }
                }
            }

            string resolvedGpuName = !string.IsNullOrEmpty(nvml.GpuName) ? nvml.GpuName : rad.GpuDesc;
            bool isDiscreteGpu = preResolvedDiscreteGpu || nvml.IsAvailable || RadeonSettingsSensor.IsDiscreteGpuDescription(resolvedGpuName) ||
                (Profile != null && Profile.IsReadOnly && (rad.SmartAccessMemory || adlPowerWatts > 95 || gfxClk > 2950));

            FanStatus st = new FanStatus
            {
                CpuTemp = cpuTemp,
                CpuLoadPct = (LeanServiceMode || _isSimulatedMode) ? 0 : SystemStorageMemorySensor.GetCpuUsage(),
                CpuCoreCount = cpuCores.CoreCount,
                CpuThreadCount = cpuCores.ThreadCount,
                CpuIsHybrid = cpuCores.IsHybridCpu,
                CpuPerfCoreLabel = cpuCores.PerfCoreArchLabel,
                CpuEffCoreLabel = cpuCores.EffCoreArchLabel,
                CpuCoreLoads = cpuCores.CoreLoads,
                CpuCoreClocksMhz = cpuCores.CoreClocksMhz,
                CpuCoreTemps = cpuCores.CoreTemps,
                CpuCoreIsPerformance = cpuCores.CoreIsPerformance,
                CpuThreadLoads = cpuCores.ThreadLoads,
                CpuThreadClocksMhz = cpuCores.ThreadClocksMhz,
                CpuThreadCoreMap = cpuCores.ThreadCoreMap,
                CpuThreadIsPerformance = cpuCores.ThreadIsPerformance,
                GpuTemp = gpuTemp,
                GpuName = resolvedGpuName,
                IsDiscreteGpu = isDiscreteGpu,
                ApuPowerWatts = apuPower,
                CpuPowerWatts = cpuPwr,
                CpuPackagePowerWatts = cpuPkgRaplWatts,
                GfxPowerWatts = (isDiscreteGpu && gfxPwr <= 0 && adlPowerWatts > 0) ? adlPowerWatts : gfxPwr,
                SocPowerWatts = socPwr,
                ApuPowerLimitWatts = pwrLim,
                CpuClockMhz = cpuClk,
                GfxClockMhz = gfxClk,
                GfxActivityPct = gfxAct,
                GfxVoltageMv = gfxVolt,
                MemClockMhz = memClk,
                SystemRamSpeedMt = smbiosRamSpeedMt,
                IsSystemRamSpeedRatedOnly = smbiosRamSpeedIsRatedOnly,
                GpuHotspotTemp = hotspot,
                GpuMemTemp = gpuMemTemp,
                GpuFanRpm = gpuFanRpm,
                GpuFanPct = gpuFanPct,
                GpuFanSupported = gpuFanSupported,
                HasNpu = !_isSimulatedMode && (AmdAdlGpuSensor.HasNpuHardware || npuClk > 0 || npuAct > 0),
                NpuName = _isSimulatedMode ? "" : AmdAdlGpuSensor.NpuHardwareName,
                NpuClockMhz = _isSimulatedMode ? 0 : npuClk,
                NpuActivityPct = _isSimulatedMode ? 0 : ((AmdAdlGpuSensor.HasNpuHardware || npuClk > 0) ? Math.Max(0, npuAct) : npuAct),
                RtssFps = rtss.IsAvailable ? rtss.Fps : (etw.HasLiveFrames && etw.Fps > 0 ? etw.Fps : -1),
                RtssRunning = rtss.IsRtssRunning,
                RtssFrametimeMs = rtss.IsAvailable ? rtss.FrametimeMs : (etw.HasLiveFrames ? etw.FrametimeMs : 0.0),
                RtssAvgFps = rtss.IsAvailable ? rtss.AvgFps : (etw.HasLiveFrames ? etw.AvgFps : 0),
                RtssMinFps = rtss.IsAvailable ? rtss.MinFps : 0,
                RtssMaxFps = rtss.IsAvailable ? rtss.MaxFps : 0,
                RtssP1LowFps = rtss.IsAvailable ? rtss.P1LowFps : (etw.HasLiveFrames ? etw.P1LowFps : 0),
                RtssP01LowFps = rtss.IsAvailable ? rtss.P01LowFps : (etw.HasLiveFrames ? etw.P01LowFps : 0),
                RtssProcessName = !string.IsNullOrEmpty(activeGameProc) ? activeGameProc : null,
                ActiveGamePid = activeGamePid,
                FrameGenSummary = cfxFg.FormatBadge(),
                DisplayLatencyMs = etw.HasLiveFrames ? etw.DisplayLatencyMs : 0.0,
                RenderLatencyMs = etw.HasLiveFrames ? etw.RenderLatencyMs : 0.0,
                PresentFlipMode = etw.HasLiveFrames ? (etw.FlipMode ?? "") : "",
                EtwLatencyActive = etw.IsEtwActive,
                PowerSource = pwrSrc,
                Fan1Rpm = fan1Rpm,
                Fan2Rpm = fan2Rpm,
                Fan3Rpm = fan3Rpm,
                Fan4Rpm = fan4Rpm,
                Mode = modeStr,
                ModeCode = modeCode,
                Fan1Pct = (f1Ctrl != 0xFF) ? (f1Ctrl & 0x7F) : 0,
                Fan2Pct = (f2Ctrl != 0xFF) ? (f2Ctrl & 0x7F) : 0,
                Fan3Pct = fan3Pct,
                Fan4Pct = fan4Pct,
                Fan1Manual = (f1Ctrl != 0xFF && (f1Ctrl & 0x80) != 0) ? 1 : 0,
                Fan2Manual = (f2Ctrl != 0xFF && (f2Ctrl & 0x80) != 0) ? 1 : 0,
                Fan3Manual = fan3Manual,
                Fan4Manual = fan4Manual,
                ExtraFans = extraFans,
                DetectedFanChannelCount = detectedFanCount,
                VrmTemp = (ecVrmTemp >= MIN_VALID_SENSOR_TEMP_C && ecVrmTemp <= MAX_VALID_SENSOR_TEMP_C) ? (int)ecVrmTemp : (cpuTemp > 0 ? (int)Math.Round(cpuTemp * 0.98) : 0),
                IsVrmEstimated = !(ecVrmTemp >= MIN_VALID_SENSOR_TEMP_C && ecVrmTemp <= MAX_VALID_SENSOR_TEMP_C),
                AmbientTemp = (ecAmbientTemp >= MIN_VALID_SENSOR_TEMP_C && ecAmbientTemp <= 95)
                    ? (int)ecAmbientTemp
                    : (cpuTemp > 0 ? (int)Math.Max(25, Math.Min(65, Math.Round(32.0 + (cpuTemp - 35.0) * 0.22))) : 0),
                IsAmbientEstimated = !(ecAmbientTemp >= MIN_VALID_SENSOR_TEMP_C && ecAmbientTemp <= 95),
                PchTemp = ecPchTemp,
                CpuSocketTemp = ecSocketTemp,
                Rail12V = rail12V,
                Rail5V = rail5V,
                Rail33V = rail33V,
                VcoreVolts = vcoreVolts,
                VsocVolts = vsocVolts,
                DdrStickCount = ddrCount,
                DdrTemp1 = ddrTemp1,
                DdrTemp2 = ddrTemp2,
                DdrTemp = ddrComposite,
                IsDdrEstimated = !(spd1Ok || spd2Ok || (ecDdrTemp >= MIN_VALID_SENSOR_TEMP_C && ecDdrTemp <= 95)),
                IsApuPowerEstimated = (pwrSrc != null && pwrSrc.IndexOf("Estimated", StringComparison.OrdinalIgnoreCase) >= 0),
                DcInputVolts = (ecDcAdc > 0) ? Math.Round(ecDcAdc * 0.1, 1) : 0.0,
                IsThermalThrottling = (cpuTemp >= 95),
                IsProchotAsserted = (cpuTemp >= 100),
                VddTdcCurrentAmps = smu.VddTdcCurrentAmps,
                VddEdcCurrentAmps = smu.VddEdcCurrentAmps,
                SocTdcCurrentAmps = smu.SocTdcCurrentAmps,
                SocEdcCurrentAmps = smu.SocEdcCurrentAmps,
                VddTdcLimitAmps = smu.VddTdcLimitAmps,
                VddEdcLimitAmps = smu.VddEdcLimitAmps,
                FabricClockMhz = smu.FabricClockMhz,
                IsFabricSynced = smu.IsFabricSynced,
                IsVrmCurrentEstimated = smu.IsCurrentEstimated,
                SmuTelemetrySource = smu.TelemetrySource,
                NvmeTemp = nvme.IsAvailable ? nvme.CompositeTemp : 0,
                NvmeHealthPct = nvme.IsAvailable ? nvme.HealthPct : 0,
                NvmeModel = nvme.IsAvailable ? nvme.Model : null,
                NvmeCritWarning = nvme.IsAvailable ? nvme.CriticalWarning : (byte)0,
                NvmeAvailableSpare = nvme.IsAvailable ? nvme.AvailableSpare : (byte)0,
                NvmeWearPct = nvme.IsAvailable ? nvme.PercentageUsed : (byte)0,
                NvmeDriveCount = nvme.IsAvailable ? nvme.DriveCount : 0,
                NvmeReadMBs = nvme.IsAvailable ? nvme.TotalReadRateMBs : 0.0,
                NvmeWriteMBs = nvme.IsAvailable ? nvme.TotalWriteRateMBs : 0.0,
                NvmeQueueDepth = nvme.IsAvailable ? nvme.QueueDepth : 0,
                Nvme2Temp = nvme.IsAvailable ? nvme.Drive2Temp : 0,
                Nvme2HealthPct = nvme.IsAvailable ? nvme.Drive2HealthPct : 0,
                Nvme2Model = nvme.IsAvailable ? nvme.Drive2Model : null,
                Nvme2ReadMBs = nvme.IsAvailable ? nvme.Drive2ReadRateMBs : 0.0,
                Nvme2WriteMBs = nvme.IsAvailable ? nvme.Drive2WriteRateMBs : 0.0,
                HddTemp = nvme.IsAvailable ? nvme.HddMaxTemp : 0,
                HddDriveCount = nvme.IsAvailable ? nvme.HddDriveCount : 0,
                HddHottestModel = nvme.IsAvailable ? nvme.HddHottestModel : null,
                ExtraDriveSummaries = nvme.IsAvailable ? nvme.ExtraDriveSummaries : null,
                NvmeSampledUtc = nvme.IsAvailable ? nvme.SampledUtc : DateTime.MinValue,
                DdrSampledUtc = (spd1Ok || spd2Ok)
                    ? Ddr5SpdSensor.GetLastFreshSampleUtc()
                    : ((ecDdrTemp >= MIN_VALID_SENSOR_TEMP_C && ecDdrTemp <= 95 && ecReadSucceeded) ? sampleUtc : DateTime.MinValue),
                RamUsedGb = mem.IsAvailable ? mem.UsedGb : 0.0,
                RamTotalGb = mem.IsAvailable ? mem.TotalGb : 0.0,
                RamLoadPct = mem.IsAvailable ? mem.LoadPct : 0,
                RadeonFeaturesAvailable = rad.IsAvailable || cfxFg.IsActive || cfxFg.EffectiveState == FrameGenState.Detected || !string.IsNullOrEmpty(cfxFg.UpscalerLabel),
                RadeonAdrenalinInstalled = rad.AdrenalinInstalled,
                RadeonFeaturesSummary = MergeFeatureAndFrameGenSummary(rad.Summary, cfxFg.FormatBadge()),
                RadeonSoftwareVer = rad.SoftwareVersion,
                RadeonFreeSync = rad.FreeSync,
                RadeonAntiLag = rad.AntiLag,
                RadeonAfmf = rad.Afmf,
                RadeonBoost = rad.RadeonBoost,
                RadeonChill = rad.Chill,
                RadeonRsr = rad.Rsr,
                RadeonRis = rad.Ris,
                RadeonEnhancedSync = rad.EnhancedSync,
                RadeonSam = rad.SmartAccessMemory,
                RadeonFsr = rad.Fsr,
                RadeonFrtc = rad.Frtc,
                RadeonFrtcFps = rad.FrtcFps,
                SampledUtc = sampleUtc,
                HasValidCpuTemp = hasFreshCpuTemp,
                HasValidGpuTemp = hasFreshGpuTemp,
                EcReadSucceeded = ecReadSucceeded,
                LastEcReadUtc = _lastEcReadUtc
            };

            _lastStatusCache = st;

            return st;

        }

        internal static string MergeFeatureAndFrameGenSummary(string radeonSummary, string fgBadge)
        {
            if (string.IsNullOrEmpty(fgBadge))
                return radeonSummary;
            if (string.IsNullOrEmpty(radeonSummary) || string.Equals(radeonSummary, "Default", StringComparison.OrdinalIgnoreCase))
                return fgBadge;
            if (fgBadge.Equals("FSR FG", StringComparison.OrdinalIgnoreCase) &&
                (radeonSummary.IndexOf("FSR4 FG", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 radeonSummary.IndexOf("FSR4 MFG", StringComparison.OrdinalIgnoreCase) >= 0))
                return radeonSummary;
            if (radeonSummary.IndexOf(fgBadge, StringComparison.OrdinalIgnoreCase) >= 0)
                return radeonSummary;
            return radeonSummary + " • " + fgBadge;
        }


        /// <summary>
        /// Fail-closed check ensuring live hardware writes only run when cross-session
        /// Global\Access_EC synchronization is active (or in unit-test simulation mode).
        /// Prevents silent uncoordinated EC writes when Local\ mutex fallback is active.
        /// </summary>
        internal bool IsMutexSafeForLiveWrite()
        {
            if (_isSimulatedMode) return true;
            EcBusMutex.EnsureCreated();
            return !EcBusMutex.UsesLocalNamespaceFallback;
        }

        public bool SetMode(int code)
        {
            return SetMode(code, HardwareWriteAuthority.Normal);
        }

        public bool SetMode(int code, HardwareWriteAuthority authority)
        {
            if (code < 0 || code > 2) return false;
            if (!CanPerformHardwareWrite(authority)) return false; // Fail-closed write authorization gate
            if (!IsMutexSafeForLiveWrite()) return false; // Fail-closed: refuse live EC writes on Local\ fallback
            try { EnsureOpen(); } catch { return false; }
            if (SuperIoBaseAddr != 0 || AccessMethod == EcAccessMethod.SuperIo2E || AccessMethod == EcAccessMethod.SuperIo4E)
            {
                // Super I/O chips control PWM outputs directly; ACPI EC mode registers do not apply.
                // Fail-closed: return false to prevent pretending a hardware mode switch took place.
                return false;
            }
            DeviceProfile p = Profile ?? DeviceProfile.KnownProfiles[0];
            byte cmdByte = EncodeModeCommand(code);
            using (var lockScope = EcBusMutex.AcquireEc(IsActiveSuperIoNuvoton ? 200 : 35))
            {
                if (!lockScope.Acquired) return false;
                CaptureInitialEcBiosStateIfNeeded();
                WriteRegInternal(p.RegModeCmd, cmdByte);
                InvalidateAcpiEcPollCache();
                byte readBack = ReadRegInternal(p.RegModeCmd);
                byte statusBack = ReadRegInternal(p.RegModeStatus);
                return (readBack == cmdByte || statusBack == code);
            }
        }

        public bool SetFan(int fanId, int pct)
        {
            return SetFan(fanId, pct, HardwareWriteAuthority.Normal);
        }

        public bool SetFan(int fanId, int pct, HardwareWriteAuthority authority)
        {
            DeviceProfile activeProfile = Profile ?? DeviceProfile.KnownProfiles[0];
            int maxFanId = Math.Max(2, activeProfile.FanCount);
            if (fanId < 1 || fanId > maxFanId) return false;
            if (pct < 0 || pct > 100) return false;
            if (!CanPerformHardwareWrite(authority)) return false; // Fail-closed write authorization gate
            if (!IsMutexSafeForLiveWrite()) return false; // Fail-closed: refuse live EC/Super I/O writes on Local\ fallback
            if (fanId == 2 && Profile != null && !Profile.HasDualFans) return true; // Single-fan device: secondary fan write is a no-op success
            try { EnsureOpen(); } catch { return false; }
            DeviceProfile p = Profile ?? DeviceProfile.KnownProfiles[0];
            FanChannelDescriptor channelDesc = p.GetFanChannel(fanId);
            byte val = EncodeFanCommand(pct);
            byte reg = (fanId == 1) ? p.RegFan1Ctrl
                : (fanId == 2 ? p.RegFan2Ctrl
                : (fanId == 3 ? p.RegFan3Ctrl
                : (fanId == 4 ? p.RegFan4Ctrl : (byte)0x00)));
            if (channelDesc != null && channelDesc.EcCtrlReg != 0)
            {
                reg = channelDesc.EcCtrlReg;
            }
            using (var lockScope = EcBusMutex.AcquireEc(IsActiveSuperIoNuvoton ? 200 : 35))
            {
                if (!lockScope.Acquired)
                {
                    return false; // Fail-closed: do not write to fan control registers on contention
                }

                // If hardware is controlled via Super I/O (ITE IT86xx/IT87xx or Nuvoton NCT668x/NCT679x)
                if (SuperIoBaseAddr != 0 || AccessMethod == EcAccessMethod.SuperIo2E || AccessMethod == EcAccessMethod.SuperIo4E)
                {
                    if (IsActiveSuperIoNuvoton)
                    {
                        if (!p.HasExplicitSuperIoChannelMap() || channelDesc == null || channelDesc.SuperIoChannel <= 0 || !channelDesc.IsWritable)
                            return false;
                        return WriteNuvotonChannelDuty(channelDesc.SuperIoChannel, pct, authority);
                    }

                    CaptureInitialSuperIoBiosStateIfNeeded();

                    // Independent per-channel Super I/O control (Tier 2 VerifiedStandardSuperIo or explicit channel map):
                    // writes ONLY the target channel's registers (Ch1=0x15/0x63, Ch2=0x16/0x6B, Ch3=0x17/0x73)
                    // without mirroring Ch1+Ch2 so 3+ fan NAS boards control every header independently.
                    if (p.HasExplicitSuperIoChannelMap())
                    {
                        if (channelDesc == null || channelDesc.SuperIoChannel <= 0 || !channelDesc.IsWritable)
                            return false;
                        return WriteSuperIoChannelDuty(channelDesc.SuperIoChannel, pct, authority);
                    }

                    bool sioOk = true;
                    ushort addrPort = (ushort)(SuperIoBaseAddr + 5);
                    ushort dataPort = (ushort)(SuperIoBaseAddr + 6);

                    // Ensure PWM output enabled in MainCtrl (0x13)
                    byte mainCtrl = ReadSuperIoHwReg(0x13);
                    if ((mainCtrl & 0x07) != 0x07)
                    {
                        WritePortByte(addrPort, 0x13);
                        WritePortByte(dataPort, (byte)(mainCtrl | 0x07));
                    }

                    // Ensure 16-bit TachMode (0x0C)
                    byte modeReg = ReadSuperIoHwReg(0x0C);
                    if ((modeReg & 0x3F) != 0x3F)
                    {
                        WritePortByte(addrPort, 0x0C);
                        WritePortByte(dataPort, (byte)(modeReg | 0x3F));
                    }

                    // Dynamic Super I/O IT8613E blower duty cycle matching hardware Reg 0x14 Bit 7 (PWM_POL):
                    // - Active-High (Bit 7 = 1, e.g. 0xC7): 0x00 = 0% stop, 0xFF = 100% full speed
                    // - Active-Low  (Bit 7 = 0, sleep/reset default): 0xFF = 0% stop, 0x00 = 100% full speed
                    byte duty = EncodeSuperIoDuty(pct, IsSuperIoPwmInverted());
                    byte duty7 = (byte)((duty * 127) / 255); // 7-bit synced duty (Bit 7 = 0 manual mode)
                    if (fanId == 1)
                    {
                        // Set manual mode (Bit 7 = 0) and 7-bit duty (Bits 6:0) on Channel 1 (0x15) and Channel 2 (0x16)
                        WritePortByte(addrPort, 0x15);
                        WritePortByte(dataPort, duty7);
                        WritePortByte(addrPort, 0x16);
                        WritePortByte(dataPort, duty7);
                        if (_isSimulatedMode && !SimulateSuperIoWriteFailure)
                        {
                            _simulatedSioRegs[0x15] = duty7;
                            _simulatedSioRegs[0x16] = duty7;
                        }

                        // Primary 8-bit extended PWM duty registers (0x63 = Fan 1, sync 0x6B)
                        bool w63 = WriteSuperIoHwReg(0x63, duty, authority);
                        bool w6b = WriteSuperIoHwReg(0x6B, duty, authority);
                        if (!w63 && !w6b) sioOk = false;
                    }
                    else
                    {
                        // Set manual mode (Bit 7 = 0) and 7-bit duty (Bits 6:0) on Channel 3 (0x17)
                        WritePortByte(addrPort, 0x17);
                        WritePortByte(dataPort, duty7);
                        if (_isSimulatedMode && !SimulateSuperIoWriteFailure)
                        {
                            _simulatedSioRegs[0x17] = duty7;
                        }

                        // Primary 8-bit extended PWM duty register (0x73 = Fan 3 / Power)
                        if (!WriteSuperIoHwReg(0x73, duty, authority))
                        {
                            // Some BIOS revisions use 7-bit duty directly in 0x17
                            WritePortByte(addrPort, 0x17);
                            WritePortByte(dataPort, duty7);
                            byte rb17 = ReadSuperIoHwReg(0x17);
                            if (rb17 != duty7 && rb17 != (byte)(duty7 | 0x80))
                            {
                                sioOk = false;
                            }
                        }
                    }
                    return sioOk;
                }
                else
                {
                    // EC-based fan control (MMIO 0xFE0B0400 or ACPI Port I/O 0x62/0x66)
                    if (reg == 0x00) return false;
                    CaptureInitialEcBiosStateIfNeeded();
                    WriteRegInternal(reg, val);
                    InvalidateAcpiEcPollCache();
                    byte readBack = ReadRegInternal(reg);
                    if (readBack != val)
                    {
                        Thread.Sleep(2);
                        readBack = ReadRegInternal(reg);
                    }
                    if (readBack == val && _hasCachedEcFields)
                    {
                        if (fanId == 1) _cachedF1Ctrl = val;
                        else if (fanId == 2) _cachedF2Ctrl = val;
                    }
                    return (readBack == val);
                }
            }
        }


        public bool SetAuto()
        {
            return SetAuto(false, HardwareWriteAuthority.SafetyFailsafe);
        }

        public bool SetAuto(bool thermalLoadContext)
        {
            return SetAuto(thermalLoadContext, HardwareWriteAuthority.SafetyFailsafe);
        }

        public bool SetAuto(bool thermalLoadContext, HardwareWriteAuthority authority)
        {
            if (!CanPerformHardwareWrite(authority)) return false; // Fail-closed write authorization gate
            try { EnsureOpen(); } catch { return false; }
            // Escalating backoff retry loop (5 attempts: 50ms, 100ms, 170ms, 260ms, 370ms)
            // to ensure supervisor failsafe can acquire mutex even under temporary contention
            for (int attempt = 0; attempt < 5; attempt++)
            {
                int waitTimeout = 50 + (attempt * 70);
                using (var lockScope = EcBusMutex.AcquireEc(waitTimeout))
                {
                    if (!lockScope.Acquired)
                    {
                        Thread.Sleep(15);
                        continue;
                    }

                    if (SuperIoBaseAddr != 0 || AccessMethod == EcAccessMethod.SuperIo2E || AccessMethod == EcAccessMethod.SuperIo4E)
                    {
                        bool sioOk = ApplySafeSuperIoFallback(thermalLoadContext, null, authority);
                        if (sioOk)
                        {
                            LastAutoRestoreMode = AutoRestoreMode.SafeSuperIoThermalFallbackAndEcAuto;
                            return true;
                        }
                    }
                    else
                    {
                        bool ecOk = RestoreNativeEcAuto(authority);
                        InvalidateAcpiEcPollCache();
                        if (ecOk)
                        {
                            LastAutoRestoreMode = AutoRestoreMode.NativeBiosAuto;
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        


        public void Dispose()

        {

            _adlSensor.Dispose();
            _nvmlSensor.Dispose();

            if (_linAddr != IntPtr.Zero)

            {

                try

                {

                    NativeInpOut.UnmapPhysicalMemory(_physHandle, _linAddr);

                }

                catch { }

                _linAddr = IntPtr.Zero;

            }

        }

    }

}

