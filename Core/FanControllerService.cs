using System;
using System.Diagnostics;
using System.Threading;

namespace MiniFanControl
{
    /// <summary>
    /// Inclusive fan-duty percentage band (e.g. 42..48%) where a fan exhibits cabinet/bearing
    /// acoustic resonance. The controller steps cleanly around the band with directional hysteresis.
    /// Always bypassed by the &gt;= 90 °C emergency thermal tripwire and stall kick-start recovery.
    /// </summary>
    public struct AcousticAvoidBand
    {
        public int MinPct;
        public int MaxPct;

        public AcousticAvoidBand(int minPct, int maxPct)
        {
            MinPct = minPct;
            MaxPct = maxPct;
        }
    }

    /// <summary>
    /// Thread-safe hardware polling, fan curve regulation, thermal tripwire, and failsafe state machine.
    /// Decouples hardware I/O and control state from WinForms UI threads.
    /// </summary>
    public class FanControllerService : IDisposable
    {
        private readonly HardwareBackend _hw;
        private readonly DemoBackend _demo;
        private readonly FanCurveProfile[] _builtInProfiles;
        private readonly object _stateLock = new object();

        private bool _demoMode;
        private FanCurveProfile _apuProfile;
        private FanCurveProfile _sysProfile;
        private bool _hasDualFans = true;
        private bool _apuManualOverride = false;
        private bool _sysManualOverride = false;
        private int _apuManualPct = 0;
        private int _sysManualPct = 0;
        private int _lastAppliedApuPct = -1;
        private int _lastAppliedSysPct = -1;
        private int _lastAppliedEcMode = -1;
        private int _biosPowerModeOverride = -1;
        private int _lastApuEvalTemp = -100;
        private int _lastSysEvalTemp = -100;
        private bool _emergencyThermalActive = false;

        private string _lastHardwareWriteError = null;
        private int _consecutiveWriteFailures = 0;
        private int _fan2ConsecutiveWriteFailures = 0;
        private bool _readOnlyFailsafeLatched = false;
        private bool _latchedAutoRestored = false;
        private DateTime _lastLatchedAutoRetryUtc = DateTime.MinValue;
        public static readonly TimeSpan LatchedAutoRetryInterval = SafetyPolicy.LatchedAutoRetryInterval;

        public const int SENSOR_INVALID_CONSECUTIVE_LIMIT = SafetyPolicy.SensorInvalidConsecutiveLimit;
        public const int FAN_STALL_CONSECUTIVE_LIMIT = SafetyPolicy.FanStallConsecutiveLimit;
        public static readonly TimeSpan SensorStaleTimeout = SafetyPolicy.SensorStaleTimeout;

        private DateTime _lastValidTempUtc = DateTime.MinValue;
        private int _consecutiveInvalidTempSamples = 0;
        private bool _sensorLossFailsafeActive = false;
        private bool _hadActiveHardwareWrites = false;
        private DateTime _lastDriverReinitAttemptUtc = DateTime.MinValue;

        private bool _apuEverHadRpm = false;
        private bool _sysEverHadRpm = false;
        private int _apuStallConsecutiveSamples = 0;
        private int _sysStallConsecutiveSamples = 0;
        private bool _apuFanStallDetected = false;
        private bool _sysFanStallDetected = false;
        private DateTime _lastApuStallAlertUtc = DateTime.MinValue;
        private DateTime _lastSysStallAlertUtc = DateTime.MinValue;
        private long _lastApuWriteStopwatchTicks = 0;
        private long _lastSysWriteStopwatchTicks = 0;
        private int _apuConsecutiveEcManualDrops = 0;
        private int _sysConsecutiveEcManualDrops = 0;
        private DateTime _apuEcDropBackoffUntilUtc = DateTime.MinValue;
        private DateTime _sysEcDropBackoffUntilUtc = DateTime.MinValue;

        internal bool IsApuEcDropBackoffActive { get { lock (_stateLock) return DateTime.UtcNow < _apuEcDropBackoffUntilUtc; } }
        internal bool IsSysEcDropBackoffActive { get { lock (_stateLock) return DateTime.UtcNow < _sysEcDropBackoffUntilUtc; } }

        // Generalized per-channel state for extra fan channels (FanId 3..6 on NAS Mini PCs)
        private readonly System.Collections.Generic.Dictionary<int, bool> _extraManualOverride = new System.Collections.Generic.Dictionary<int, bool>();
        private readonly System.Collections.Generic.Dictionary<int, int> _extraManualPct = new System.Collections.Generic.Dictionary<int, int>();
        private readonly System.Collections.Generic.Dictionary<int, int> _extraLastAppliedPct = new System.Collections.Generic.Dictionary<int, int>();
        private readonly System.Collections.Generic.Dictionary<int, int> _extraLastEvalTemp = new System.Collections.Generic.Dictionary<int, int>();
        private readonly System.Collections.Generic.Dictionary<int, long> _extraLastWriteTicks = new System.Collections.Generic.Dictionary<int, long>();
        private readonly System.Collections.Generic.Dictionary<int, bool> _extraEverHadRpm = new System.Collections.Generic.Dictionary<int, bool>();
        private readonly System.Collections.Generic.Dictionary<int, int> _extraStallSamples = new System.Collections.Generic.Dictionary<int, int>();
        private readonly System.Collections.Generic.Dictionary<int, bool> _extraStallDetected = new System.Collections.Generic.Dictionary<int, bool>();
        private readonly System.Collections.Generic.Dictionary<int, FanCurveProfile> _extraFanProfiles = new System.Collections.Generic.Dictionary<int, FanCurveProfile>();

        private FanStatus _lastStatus;
        private DateTime _rampUntil = DateTime.MinValue;
        private int _refreshIntervalMs = 1000;
        private long _lastWorkerSampleUtcTicks = DateTime.UtcNow.Ticks;

        private bool _biosAutoHandsOff = false;
        private bool _enableSlewRateLimiting = false;
        private int _slewRateUpPctPerSec = SafetyPolicy.DefaultSlewRateMaxUpPctPerSec;
        private int _slewRateDownPctPerSec = SafetyPolicy.DefaultSlewRateMaxDownPctPerSec;
        private bool _sysIncludeDdrTemp = true;
        private int _apuSoftMaxPct = 100;
        private int _sysSoftMaxPct = 100;
        private readonly System.Collections.Generic.Dictionary<int, int> _extraSoftMaxPct = new System.Collections.Generic.Dictionary<int, int>();
        private AcousticAvoidBand[] _apuAvoidBands = new AcousticAvoidBand[0];
        private AcousticAvoidBand[] _sysAvoidBands = new AcousticAvoidBand[0];
        private readonly System.Collections.Generic.Dictionary<int, AcousticAvoidBand[]> _extraAvoidBands = new System.Collections.Generic.Dictionary<int, AcousticAvoidBand[]>();
        private readonly FanThermalSource[] _fanThermalSources = new FanThermalSource[6];

        private Thread _hwThread;
        private volatile bool _hwThreadRunning;
        private volatile bool _hwWorkerPaused;
        private volatile bool _justResumedFromSuspend;
        private volatile bool _shutdownWriteInhibited;
        private readonly AutoResetEvent _hwWakeEvent = new AutoResetEvent(false);

        public event Action<FanStatus> SampleReceived;
        public event Action<Exception> WorkerError;
        public event Action DualFanAutoAdapted;
        public event Action<string, int> WriteErrorStateChanged;
        public event Action<int> EscalatedFailsafeTriggered;
        public event Action<string> SafetyAlertRaised;
        public event Action WorkerIterationCompleted;
        public event Action WriteErrorsCleared;
        public Func<bool> ExternalWatchdogFailsafeCheck;

        public FanControllerService(HardwareBackend hw, DemoBackend demo, FanCurveProfile[] builtInProfiles, bool demoMode)
        {
            _hw = hw;
            _demo = demo;
            _builtInProfiles = builtInProfiles;
            _demoMode = demoMode;
            if (_builtInProfiles != null && _builtInProfiles.Length > 0)
            {
                _apuProfile = _builtInProfiles[0];
                _sysProfile = _builtInProfiles[0];
                for (int fid = 3; fid <= 6; fid++)
                    _extraFanProfiles[fid] = _builtInProfiles[0];
            }
            if (_demoMode && _demo != null)
            {
                try { _lastStatus = _demo.GetStatus(); }
                catch (Exception ex) { WatchdogSupervisor.LogWatchdogEvent("Demo initial status read failed: " + ex.Message); }
            }
        }

        public bool IsBiosAutoControlActive
        {
            get { lock (_stateLock) return _biosAutoHandsOff; }
        }

        public bool DemoMode
        {
            get { lock (_stateLock) return _demoMode; }
            set { lock (_stateLock) _demoMode = value; }
        }

        public FanCurveProfile ApuProfile
        {
            get { lock (_stateLock) return _apuProfile; }
            set { lock (_stateLock) _apuProfile = value; }
        }

        public FanCurveProfile SysProfile
        {
            get { lock (_stateLock) return _sysProfile; }
            set { lock (_stateLock) _sysProfile = value; }
        }

        public bool HasDualFans
        {
            get { lock (_stateLock) return _hasDualFans; }
            set { lock (_stateLock) _hasDualFans = value; }
        }

        public bool ApuManualOverride { get { lock (_stateLock) return _apuManualOverride; } }
        public bool SysManualOverride { get { lock (_stateLock) return _sysManualOverride; } }
        public int ApuManualPct { get { lock (_stateLock) return _apuManualPct; } }
        public int SysManualPct { get { lock (_stateLock) return _sysManualPct; } }
        public int LastAppliedApuPct { get { lock (_stateLock) return _lastAppliedApuPct; } }
        public int LastAppliedSysPct { get { lock (_stateLock) return _lastAppliedSysPct; } }
        public int LastAppliedEcMode { get { lock (_stateLock) return _lastAppliedEcMode; } }
        public int BiosPowerModeOverride
        {
            get { lock (_stateLock) return _biosPowerModeOverride; }
            set { lock (_stateLock) { _biosPowerModeOverride = (value >= 0 && value <= 2) ? value : -1; _lastAppliedEcMode = -1; } }
        }
        public string LastHardwareWriteError { get { lock (_stateLock) return _lastHardwareWriteError; } }
        public int ConsecutiveWriteFailures { get { lock (_stateLock) return _consecutiveWriteFailures; } }
        public bool ReadOnlyFailsafeLatched { get { lock (_stateLock) return _readOnlyFailsafeLatched; } }
        public bool LatchedAutoRestored { get { lock (_stateLock) return _latchedAutoRestored; } }
        public bool EmergencyThermalActive { get { lock (_stateLock) return _emergencyThermalActive; } }
        public bool SensorLossFailsafeActive { get { lock (_stateLock) return _sensorLossFailsafeActive; } }
        public int ConsecutiveInvalidTempSamples { get { lock (_stateLock) return _consecutiveInvalidTempSamples; } }
        public bool ApuFanStallDetected { get { lock (_stateLock) return _apuFanStallDetected; } }
        public bool SysFanStallDetected { get { lock (_stateLock) return _sysFanStallDetected; } }

        public bool IsExtraFanStallDetected(int fanId)
        {
            lock (_stateLock)
            {
                bool v;
                return _extraStallDetected.TryGetValue(fanId, out v) && v;
            }
        }

        public int GetLastAppliedFanPct(int fanId)
        {
            lock (_stateLock)
            {
                if (fanId == 1) return _lastAppliedApuPct;
                if (fanId == 2) return _lastAppliedSysPct;
                int v;
                return _extraLastAppliedPct.TryGetValue(fanId, out v) ? v : -1;
            }
        }

        public bool IsExtraFanManual(int fanId)
        {
            lock (_stateLock)
            {
                bool v;
                return _extraManualOverride.TryGetValue(fanId, out v) && v;
            }
        }

        public int GetExtraFanManualPct(int fanId)
        {
            lock (_stateLock)
            {
                int v;
                return _extraManualPct.TryGetValue(fanId, out v) ? v : 0;
            }
        }

        public FanCurveProfile GetExtraFanProfile(int fanId)
        {
            lock (_stateLock)
            {
                FanCurveProfile p;
                if (_extraFanProfiles.TryGetValue(fanId, out p) && p != null)
                    return p;
                if (_builtInProfiles != null && _builtInProfiles.Length > 0)
                    return _builtInProfiles[0];
                return _sysProfile;
            }
        }

        public void SetExtraFanProfile(int fanId, FanCurveProfile profile)
        {
            if (fanId < 3 || fanId > 6 || profile == null) return;
            if (!profile.IsBuiltIn)
            {
                int idx = fanId - 3;
                if (profile.ExtraPoints == null || idx >= profile.ExtraPoints.Length || profile.ExtraPoints[idx] == null || profile.ExtraPoints[idx].Length < 2)
                {
                    profile.SetPointsForFan(fanId, FanCurveProfile.ClonePoints(profile.SysPoints ?? profile.ApuPoints));
                }
            }
            lock (_stateLock)
            {
                _extraFanProfiles[fanId] = profile;
                _extraManualOverride[fanId] = false;
                _extraManualPct[fanId] = 0;
                _extraLastAppliedPct[fanId] = -1;
                _extraLastEvalTemp[fanId] = -100;
                _biosAutoHandsOff = false;
            }
        }

        public FanThermalSource GetFanThermalSource(int fanId)
        {
            int idx = fanId - 1;
            if (idx < 0 || idx >= _fanThermalSources.Length) return FanThermalSource.Auto;
            lock (_stateLock) { return _fanThermalSources[idx]; }
        }

        public void SetFanThermalSource(int fanId, FanThermalSource src)
        {
            int idx = fanId - 1;
            if (idx < 0 || idx >= _fanThermalSources.Length) return;
            lock (_stateLock)
            {
                _fanThermalSources[idx] = src;
                if (fanId == 1) _lastApuEvalTemp = -100;
                else if (fanId == 2) _lastSysEvalTemp = -100;
                else _extraLastEvalTemp[fanId] = -100;
            }
        }

        public static FanThermalSource ResolveDefaultThermalSource(int fanId, FanChannelDescriptor desc, bool isDesktopPlatform)
        {
            if (desc != null && desc.ThermalSource != FanThermalSource.Auto)
                return desc.ThermalSource;

            if (isDesktopPlatform)
            {
                if (fanId == 1 || (desc != null && desc.Role == FanChannelRole.Apu))
                    return FanThermalSource.CpuOnly;
                return FanThermalSource.CpuGpu;
            }

            if (desc != null)
            {
                switch (desc.Role)
                {
                    case FanChannelRole.Apu: return FanThermalSource.CpuGpu;
                    case FanChannelRole.System: return FanThermalSource.RamAndNvme;
                    case FanChannelRole.Ssd: return FanThermalSource.NvmeMax;
                    case FanChannelRole.HddBay: return FanThermalSource.StorageMax;
                    case FanChannelRole.Pcie: return FanThermalSource.ChassisAmbient;
                    default: return FanThermalSource.StorageMax;
                }
            }

            if (fanId == 1) return FanThermalSource.CpuGpu;
            if (fanId == 2) return FanThermalSource.RamAndNvme;
            return FanThermalSource.StorageMax;
        }

        /// <summary>
        /// Resolves the live thermal source temperature for any generalized fan channel (1..6),
        /// supporting desktop CPU/GPU/Chassis/VRM/PCH targets as well as Mini PC &amp; NAS
        /// RAM/NVMe/SATA storage targets.
        /// </summary>
        public static int ResolveChannelThermalSource(FanChannelDescriptor desc, FanStatus snapshot, int effectiveApuTemp, bool includeDdr, DateTime nowUtc, out string sourceLabel)
        {
            return ResolveChannelThermalSource(desc, snapshot, effectiveApuTemp, includeDdr, nowUtc, out sourceLabel, FanThermalSource.Auto, false, desc != null ? desc.FanId : 0);
        }

        public static int ResolveChannelThermalSource(
            FanChannelDescriptor desc,
            FanStatus snapshot,
            int effectiveApuTemp,
            bool includeDdr,
            DateTime nowUtc,
            out string sourceLabel,
            FanThermalSource userOverride,
            bool isDesktopPlatform,
            int fanId = 0)
        {
            int effFanId = fanId > 0 ? fanId : (desc != null ? desc.FanId : 0);
            FanThermalSource src = (userOverride != FanThermalSource.Auto)
                ? userOverride
                : ResolveDefaultThermalSource(effFanId, desc, isDesktopPlatform);

            if (src == FanThermalSource.CpuOnly)
            {
                if (snapshot.CpuTemp >= SafetyPolicy.MinValidSensorTempC && snapshot.CpuTemp <= SafetyPolicy.MaxValidSensorTempC)
                {
                    sourceLabel = "CPU";
                    return snapshot.CpuTemp;
                }
                sourceLabel = "CPU";
                return effectiveApuTemp;
            }
            if (src == FanThermalSource.GpuOnly)
            {
                if (snapshot.GpuTemp >= SafetyPolicy.MinValidSensorTempC && snapshot.GpuTemp <= SafetyPolicy.MaxValidSensorTempC)
                {
                    sourceLabel = snapshot.GpuShortLabel;
                    return snapshot.GpuTemp;
                }
                sourceLabel = "CPU";
                return effectiveApuTemp;
            }
            if (src == FanThermalSource.CpuGpu)
            {
                sourceLabel = (snapshot.GpuTemp > snapshot.CpuTemp) ? snapshot.GpuShortLabel : "CPU";
                return effectiveApuTemp;
            }
            if (src == FanThermalSource.RamAndNvme)
            {
                return ResolveSysThermalSource(snapshot, effectiveApuTemp, includeDdr, nowUtc, out sourceLabel);
            }

            int maxNvme = 0;
            int maxHdd = 0;
            if (!snapshot.IsNvmeStale(nowUtc))
            {
                if (snapshot.NvmeTemp >= SafetyPolicy.MinValidSensorTempC && snapshot.NvmeTemp <= SafetyPolicy.MaxValidSensorTempC)
                    maxNvme = snapshot.NvmeTemp;
                if (snapshot.Nvme2Temp >= SafetyPolicy.MinValidSensorTempC && snapshot.Nvme2Temp <= SafetyPolicy.MaxValidSensorTempC && snapshot.Nvme2Temp > maxNvme)
                    maxNvme = snapshot.Nvme2Temp;
                if (snapshot.HddTemp >= SafetyPolicy.MinValidSensorTempC && snapshot.HddTemp <= SafetyPolicy.MaxValidSensorTempC)
                    maxHdd = snapshot.HddTemp;
            }

            int maxDdr = 0;
            if (!snapshot.IsDdrEstimated && !snapshot.IsDdrStale(nowUtc))
            {
                if (snapshot.DdrTemp1 >= SafetyPolicy.MinValidSensorTempC && snapshot.DdrTemp1 <= SafetyPolicy.MaxValidSensorTempC && snapshot.DdrTemp1 > maxDdr)
                    maxDdr = snapshot.DdrTemp1;
                if (snapshot.DdrTemp2 >= SafetyPolicy.MinValidSensorTempC && snapshot.DdrTemp2 <= SafetyPolicy.MaxValidSensorTempC && snapshot.DdrTemp2 > maxDdr)
                    maxDdr = snapshot.DdrTemp2;
                if (snapshot.DdrTemp >= SafetyPolicy.MinValidSensorTempC && snapshot.DdrTemp <= SafetyPolicy.MaxValidSensorTempC && snapshot.DdrTemp > maxDdr)
                    maxDdr = snapshot.DdrTemp;
            }

            int apuAssistFloor = (effectiveApuTemp >= SafetyPolicy.SysApuChassisAssistThresholdC)
                ? Math.Max(0, effectiveApuTemp - SafetyPolicy.SysApuChassisAssistOffsetC)
                : 0;

            if (src == FanThermalSource.RamOnly)
            {
                if (maxDdr > 0)
                {
                    if (apuAssistFloor > maxDdr) { sourceLabel = "APU Assist"; return apuAssistFloor; }
                    sourceLabel = "RAM";
                    return maxDdr;
                }
                sourceLabel = (snapshot.GpuTemp > snapshot.CpuTemp) ? snapshot.GpuShortLabel : "CPU";
                return effectiveApuTemp;
            }
            if (src == FanThermalSource.VrmOrPch)
            {
                int vrm = (snapshot.VrmTemp >= SafetyPolicy.MinValidSensorTempC && snapshot.VrmTemp <= SafetyPolicy.MaxValidSensorTempC) ? snapshot.VrmTemp : 0;
                int pch = (snapshot.PchTemp >= SafetyPolicy.MinValidSensorTempC && snapshot.PchTemp <= SafetyPolicy.MaxValidSensorTempC) ? snapshot.PchTemp : 0;
                int bestBoard = Math.Max(vrm, pch);
                if (bestBoard > 0)
                {
                    if (apuAssistFloor > bestBoard) { sourceLabel = "APU Assist"; return apuAssistFloor; }
                    sourceLabel = (pch > vrm) ? "PCH" : "VRM";
                    return bestBoard;
                }
                if (snapshot.AmbientTemp >= SafetyPolicy.MinValidSensorTempC && snapshot.AmbientTemp <= SafetyPolicy.MaxValidSensorTempC)
                {
                    sourceLabel = "Chassis";
                    return snapshot.AmbientTemp;
                }
                sourceLabel = (snapshot.GpuTemp > snapshot.CpuTemp) ? snapshot.GpuShortLabel : "CPU";
                return effectiveApuTemp;
            }
            if (src == FanThermalSource.NvmeMax && maxNvme > 0)
            {
                if (apuAssistFloor > maxNvme) { sourceLabel = "APU Assist"; return apuAssistFloor; }
                sourceLabel = "NVMe";
                return maxNvme;
            }
            if (src == FanThermalSource.HddMax && maxHdd > 0)
            {
                if (apuAssistFloor > maxHdd) { sourceLabel = "APU Assist"; return apuAssistFloor; }
                sourceLabel = "SATA HDD";
                return maxHdd;
            }
            if (src == FanThermalSource.StorageMax && (maxNvme > 0 || maxHdd > 0))
            {
                int bestStorage = Math.Max(maxNvme, maxHdd);
                if (apuAssistFloor > bestStorage) { sourceLabel = "APU Assist"; return apuAssistFloor; }
                sourceLabel = (maxHdd >= maxNvme && maxHdd > 0) ? "SATA HDD" : "NVMe";
                return bestStorage;
            }
            if (src == FanThermalSource.ChassisAmbient && (!snapshot.IsAmbientEstimated || userOverride == FanThermalSource.ChassisAmbient) &&
                snapshot.AmbientTemp >= SafetyPolicy.MinValidSensorTempC && snapshot.AmbientTemp <= SafetyPolicy.MaxValidSensorTempC)
            {
                if (apuAssistFloor > snapshot.AmbientTemp) { sourceLabel = "APU Assist"; return apuAssistFloor; }
                sourceLabel = "Chassis";
                return snapshot.AmbientTemp;
            }

            if (isDesktopPlatform)
            {
                sourceLabel = (snapshot.GpuTemp > snapshot.CpuTemp) ? snapshot.GpuShortLabel : "CPU";
                return effectiveApuTemp;
            }
            return ResolveSysThermalSource(snapshot, effectiveApuTemp, includeDdr, nowUtc, out sourceLabel);
        }
        public bool IsShutdownWriteInhibited { get { return _shutdownWriteInhibited; } }
        public bool IsWorkerAlive { get { return _hwThread != null && _hwThread.IsAlive; } }
        public FanStatus LastStatus { get { lock (_stateLock) return _lastStatus; } }
        public bool IsWorkerPaused { get { return _hwWorkerPaused; } }

        public int RefreshIntervalMs
        {
            get { lock (_stateLock) return _refreshIntervalMs; }
            set { lock (_stateLock) _refreshIntervalMs = Math.Max(100, Math.Min(10000, value)); }
        }

        public bool EnableSlewRateLimiting
        {
            get { lock (_stateLock) return _enableSlewRateLimiting; }
            set { lock (_stateLock) _enableSlewRateLimiting = value; }
        }

        public int SlewRateUpPctPerSec
        {
            get { lock (_stateLock) return _slewRateUpPctPerSec; }
            set { lock (_stateLock) _slewRateUpPctPerSec = Math.Max(3, Math.Min(50, value)); }
        }

        public int SlewRateDownPctPerSec
        {
            get { lock (_stateLock) return _slewRateDownPctPerSec; }
            set { lock (_stateLock) _slewRateDownPctPerSec = Math.Max(2, Math.Min(50, value)); }
        }

        public int ApuSoftMaxPct
        {
            get { lock (_stateLock) return _apuSoftMaxPct; }
            set { lock (_stateLock) _apuSoftMaxPct = Math.Max(30, Math.Min(100, value)); }
        }

        public int SysSoftMaxPct
        {
            get { lock (_stateLock) return _sysSoftMaxPct; }
            set { lock (_stateLock) _sysSoftMaxPct = Math.Max(30, Math.Min(100, value)); }
        }

        public AcousticAvoidBand[] ApuAvoidBands
        {
            get { lock (_stateLock) return _apuAvoidBands; }
            set { lock (_stateLock) _apuAvoidBands = value ?? new AcousticAvoidBand[0]; }
        }

        public AcousticAvoidBand[] SysAvoidBands
        {
            get { lock (_stateLock) return _sysAvoidBands; }
            set { lock (_stateLock) _sysAvoidBands = value ?? new AcousticAvoidBand[0]; }
        }

        public int GetExtraSoftMaxPct(int fanId)
        {
            lock (_stateLock)
            {
                int v;
                return _extraSoftMaxPct.TryGetValue(fanId, out v) ? v : 100;
            }
        }

        public void SetExtraSoftMaxPct(int fanId, int pct)
        {
            if (fanId < 3 || fanId > 6) return;
            lock (_stateLock) { _extraSoftMaxPct[fanId] = Math.Max(30, Math.Min(100, pct)); }
        }

        public AcousticAvoidBand[] GetExtraAvoidBands(int fanId)
        {
            if (fanId < 3 || fanId > 6) return new AcousticAvoidBand[0];
            lock (_stateLock)
            {
                AcousticAvoidBand[] bands;
                return (_extraAvoidBands.TryGetValue(fanId, out bands) && bands != null) ? bands : new AcousticAvoidBand[0];
            }
        }

        public void SetExtraAvoidBands(int fanId, AcousticAvoidBand[] bands)
        {
            if (fanId < 3 || fanId > 6) return;
            lock (_stateLock) { _extraAvoidBands[fanId] = bands ?? new AcousticAvoidBand[0]; }
        }

        /// <summary>
        /// Parses comma-separated acoustic resonance avoid bands such as "42-48, 65-70".
        /// Clamps bands to [10..95%] so 0% (off) and 100% (max emergency cooling) are never blocked.
        /// </summary>
        public static AcousticAvoidBand[] ParseAvoidBands(string spec)
        {
            if (string.IsNullOrWhiteSpace(spec)) return new AcousticAvoidBand[0];
            string[] tokens = spec.Split(new char[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            System.Collections.Generic.List<AcousticAvoidBand> list = new System.Collections.Generic.List<AcousticAvoidBand>();
            for (int i = 0; i < tokens.Length && list.Count < 4; i++)
            {
                string t = tokens[i].Trim();
                int dash = t.IndexOf('-');
                if (dash <= 0 || dash >= t.Length - 1) continue;
                int lo, hi;
                if (!int.TryParse(t.Substring(0, dash).Trim(), out lo)) continue;
                if (!int.TryParse(t.Substring(dash + 1).Trim(), out hi)) continue;
                if (lo > hi) { int tmp = lo; lo = hi; hi = tmp; }
                lo = Math.Max(10, Math.Min(94, lo));
                hi = Math.Max(lo + 1, Math.Min(95, hi));
                if (hi - lo > 35) hi = lo + 35;
                list.Add(new AcousticAvoidBand(lo, hi));
            }
            return list.ToArray();
        }

        public static string FormatAvoidBands(AcousticAvoidBand[] bands)
        {
            if (bands == null || bands.Length == 0) return "";
            string[] parts = new string[bands.Length];
            for (int i = 0; i < bands.Length; i++)
            {
                parts[i] = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}-{1}", bands[i].MinPct, bands[i].MaxPct);
            }
            return string.Join(", ", parts);
        }

        /// <summary>
        /// Applies per-fan soft maximum ceiling and acoustic resonance avoid-band hysteresis to a
        /// normal curve target percentage while strictly preserving the calibrated anti-stall spin floor.
        /// Strictly bypassed whenever emergencyExempt is true (&gt;= 90 °C emergency tripwire or stall
        /// kick-start) or when targetPct is 0% (off) or 100% (max cooling).
        /// </summary>
        public static int ApplyAcousticConstraints(int targetPct, int previousPct, int softMaxPct, AcousticAvoidBand[] avoidBands, bool emergencyExempt)
        {
            return ApplyAcousticConstraints(targetPct, previousPct, softMaxPct, avoidBands, emergencyExempt, 0);
        }

        public static int ApplyAcousticConstraints(int targetPct, int previousPct, int softMaxPct, AcousticAvoidBand[] avoidBands, bool emergencyExempt, int minSpinFloor)
        {
            if (emergencyExempt || targetPct <= 0 || targetPct >= 100)
                return targetPct;

            int floor = (minSpinFloor >= FanCurveProfile.MIN_CALIBRATED_FLOOR_PCT && minSpinFloor <= 50) ? minSpinFloor : 0;
            int cap = (softMaxPct >= 30 && softMaxPct < 100) ? softMaxPct : 100;
            // Safety invariant: Soft Max can never pull a running fan below its calibrated anti-stall floor.
            if (floor > 0 && cap < floor)
                cap = floor;

            int result = Math.Min(targetPct, cap);
            if (floor > 0 && result < floor)
                result = floor;

            if (avoidBands != null && avoidBands.Length > 0)
            {
                for (int i = 0; i < avoidBands.Length; i++)
                {
                    AcousticAvoidBand b = avoidBands[i];
                    if (b.MinPct < 10 || b.MaxPct > 95 || b.MinPct >= b.MaxPct) continue;
                    if (result >= b.MinPct && result <= b.MaxPct)
                    {
                        int below = Math.Max(0, b.MinPct - 1);
                        int above = Math.Min(cap, b.MaxPct + 1);
                        // Below boundary is valid only when it stays at or above the anti-stall floor
                        // (never command the 1%..floor-1% stall dead-zone or slip to 0/1% manual).
                        bool canGoBelow = (floor > 0) ? (below >= floor) : (below >= 1);
                        bool canGoAbove = (above > b.MaxPct && above <= cap);
                        int mid = (b.MinPct + b.MaxPct) / 2;

                        if (!canGoBelow && canGoAbove)
                        {
                            result = above;
                        }
                        else if (canGoBelow && !canGoAbove)
                        {
                            result = below;
                        }
                        else if (!canGoBelow && !canGoAbove)
                        {
                            // Both boundaries blocked (e.g., floor sits inside band and cap <= band.MaxPct):
                            // never stall the fan; hold at the calibrated anti-stall floor.
                            result = (floor > 0) ? floor : Math.Max(1, result);
                        }
                        else if (previousPct >= 0 && previousPct < b.MinPct)
                        {
                            // Ramping up: hold below the resonant band until demand crosses midpoint, then jump over
                            result = (result > mid) ? above : below;
                        }
                        else if (previousPct > b.MaxPct)
                        {
                            // Ramping down: hold above the resonant band until demand drops below midpoint, then drop under
                            result = (result < mid) ? below : above;
                        }
                        else
                        {
                            // First sample or starting inside band: snap to the nearest clean boundary
                            result = (result >= mid) ? above : below;
                        }
                        break;
                    }
                }
            }

            if (floor > 0 && result < floor)
                result = floor;
            return Math.Max(0, Math.Min(cap, result));
        }

        /// <summary>
        /// Resolves the Sys Fan (Fan 2: RAM / NVMe compartment cooler) thermal source:
        /// selects the highest fresh measured temperature across both DDR5 RAM sticks (when includeDdr is enabled
        /// and readings are measured, not estimated) and both NVMe SSDs, expiring cached sources past
        /// SafetyPolicy.SysAuxSensorStaleTimeout. Below 85°C APU stays decoupled; at >= 85°C APU engages a
        /// secondary chassis-exhaust assist floor (APU - 15°C) before the 90°C emergency tripwire.
        /// Falls back to fallbackApuTemp when neither fresh RAM nor NVMe sensors are available.
        /// </summary>
        public static int ResolveSysThermalSource(FanStatus snapshot, int fallbackApuTemp, bool includeDdr, out string sourceLabel)
        {
            return ResolveSysThermalSource(snapshot, fallbackApuTemp, includeDdr,
                snapshot.SampledUtc != DateTime.MinValue ? snapshot.SampledUtc : DateTime.UtcNow,
                out sourceLabel);
        }

        public static int ResolveSysThermalSource(FanStatus snapshot, int fallbackApuTemp, bool includeDdr, DateTime nowUtc, out string sourceLabel)
        {
            int maxNvme = 0;
            int maxDdr = 0;

            if (!snapshot.IsNvmeStale(nowUtc))
            {
                if (snapshot.NvmeTemp >= SafetyPolicy.MinValidSensorTempC && snapshot.NvmeTemp <= SafetyPolicy.MaxValidSensorTempC)
                    maxNvme = snapshot.NvmeTemp;
                if (snapshot.Nvme2Temp >= SafetyPolicy.MinValidSensorTempC && snapshot.Nvme2Temp <= SafetyPolicy.MaxValidSensorTempC && snapshot.Nvme2Temp > maxNvme)
                    maxNvme = snapshot.Nvme2Temp;
            }

            if (includeDdr && !snapshot.IsDdrEstimated && !snapshot.IsDdrStale(nowUtc))
            {
                if (snapshot.DdrTemp1 >= SafetyPolicy.MinValidSensorTempC && snapshot.DdrTemp1 <= SafetyPolicy.MaxValidSensorTempC && snapshot.DdrTemp1 > maxDdr)
                    maxDdr = snapshot.DdrTemp1;
                if (snapshot.DdrTemp2 >= SafetyPolicy.MinValidSensorTempC && snapshot.DdrTemp2 <= SafetyPolicy.MaxValidSensorTempC && snapshot.DdrTemp2 > maxDdr)
                    maxDdr = snapshot.DdrTemp2;
                if (snapshot.DdrTemp >= SafetyPolicy.MinValidSensorTempC && snapshot.DdrTemp <= SafetyPolicy.MaxValidSensorTempC && snapshot.DdrTemp > maxDdr)
                    maxDdr = snapshot.DdrTemp;
            }

            int apuAssistFloor = (fallbackApuTemp >= SafetyPolicy.SysApuChassisAssistThresholdC)
                ? Math.Max(0, fallbackApuTemp - SafetyPolicy.SysApuChassisAssistOffsetC)
                : 0;

            if (maxDdr > 0 || maxNvme > 0)
            {
                int bestAux = Math.Max(maxDdr, maxNvme);
                if (apuAssistFloor > bestAux)
                {
                    sourceLabel = "APU Assist";
                    return apuAssistFloor;
                }
                if (maxDdr > maxNvme)
                {
                    sourceLabel = "RAM";
                    return maxDdr;
                }
                sourceLabel = "NVMe";
                return maxNvme;
            }

            sourceLabel = (snapshot.GpuTemp > snapshot.CpuTemp) ? "iGPU" : "CPU";
            return fallbackApuTemp;
        }

        internal static int ComputeSlewElapsedMs(long lastWriteStopwatchTicks, int fallbackPollMs)
        {
            int fallback = Math.Max(100, Math.Min(5000, fallbackPollMs));
            if (lastWriteStopwatchTicks <= 0) return fallback;
            long deltaTicks = Stopwatch.GetTimestamp() - lastWriteStopwatchTicks;
            if (deltaTicks <= 0) return fallback;
            double elapsedMs = (deltaTicks * 1000.0) / Stopwatch.Frequency;
            // Clamp burst sub-100ms writes to the minimum 100ms slew step instead of granting a full fallbackPollMs jump.
            return Math.Max(100, Math.Min(5000, (int)Math.Round(elapsedMs)));
        }

        public bool SysIncludeDdrTemp
        {
            get { lock (_stateLock) return _sysIncludeDdrTemp; }
            set { lock (_stateLock) _sysIncludeDdrTemp = value; }
        }

        /// <summary>
        /// Acoustic slew-rate limiter (tripwire-exempt): smooths abrupt PWM jumps on transient load spikes
        /// while respecting the calibrated motor stall dead-zone (never lingers between 1% and minSpinFloor-1%)
        /// and stepping cleanly across configured acoustic resonance avoid bands without dwelling inside them.
        /// </summary>
        public static int ApplySlewRateLimit(int currentPct, int targetPct, int maxUpPctPerSec, int maxDownPctPerSec, int intervalMs, int minSpinFloor, bool isSuperIo)
        {
            return ApplySlewRateLimit(currentPct, targetPct, maxUpPctPerSec, maxDownPctPerSec, intervalMs, minSpinFloor, isSuperIo, null);
        }

        public static int ApplySlewRateLimit(int currentPct, int targetPct, int maxUpPctPerSec, int maxDownPctPerSec, int intervalMs, int minSpinFloor, bool isSuperIo, AcousticAvoidBand[] avoidBands)
        {
            if (currentPct < 0) return targetPct;
            if (targetPct == currentPct) return targetPct;

            double dtSec = Math.Max(0.1, Math.Min(5.0, intervalMs / 1000.0));
            int stepUp = Math.Max(SafetyPolicy.DutyChangeDeadbandPct, (int)Math.Round(Math.Max(3, maxUpPctPerSec) * dtSec));
            int stepDown = Math.Max(SafetyPolicy.DutyChangeDeadbandPct, (int)Math.Round(Math.Max(2, maxDownPctPerSec) * dtSec));
            int floor = (minSpinFloor >= FanCurveProfile.MIN_CALIBRATED_FLOOR_PCT && minSpinFloor <= 50) ? minSpinFloor : FanCurveProfile.MIN_SPIN_PCT;
            int stopPct = isSuperIo ? 0 : 1;

            int next;
            if (targetPct > currentPct)
            {
                if (currentPct <= stopPct && targetPct >= floor)
                {
                    // Jump out of Zero-RPM cleanly to at least calibrated spin floor (avoid motor stall zone)
                    next = Math.Min(targetPct, Math.Max(floor, currentPct + stepUp));
                }
                else
                {
                    next = Math.Min(targetPct, currentPct + stepUp);
                }

                // Skip cleanly across any acoustic resonance avoid band that lies between currentPct and targetPct
                if (avoidBands != null && avoidBands.Length > 0)
                {
                    for (int pass = 0; pass < avoidBands.Length; pass++)
                    {
                        bool adjusted = false;
                        for (int i = 0; i < avoidBands.Length; i++)
                        {
                            AcousticAvoidBand b = avoidBands[i];
                            if (b.MinPct < 10 || b.MaxPct > 95 || b.MinPct >= b.MaxPct) continue;
                            if (next >= b.MinPct && next <= b.MaxPct && targetPct > b.MaxPct)
                            {
                                next = Math.Min(targetPct, b.MaxPct + 1);
                                adjusted = true;
                            }
                        }
                        if (!adjusted) break;
                    }
                }
                return next;
            }
            else
            {
                next = Math.Max(targetPct, currentPct - stepDown);

                // Skip cleanly across any acoustic resonance avoid band on ramp-down
                if (avoidBands != null && avoidBands.Length > 0)
                {
                    for (int pass = 0; pass < avoidBands.Length; pass++)
                    {
                        bool adjusted = false;
                        for (int i = 0; i < avoidBands.Length; i++)
                        {
                            AcousticAvoidBand b = avoidBands[i];
                            if (b.MinPct < 10 || b.MaxPct > 95 || b.MinPct >= b.MaxPct) continue;
                            if (next >= b.MinPct && next <= b.MaxPct && targetPct < b.MinPct)
                            {
                                next = Math.Max(targetPct, b.MinPct - 1);
                                adjusted = true;
                            }
                        }
                        if (!adjusted) break;
                    }
                }

                if (targetPct <= stopPct && next < floor)
                {
                    // Stepping down into Zero-RPM: drop cleanly to stopPct instead of stalling in dead-zone
                    return stopPct;
                }
                if (targetPct >= floor && next < floor)
                {
                    return floor;
                }
                return next;
            }
        }

        public bool IsPausedForSuspend
        {
            get { return _hwWorkerPaused; }
        }

        public DateTime LastWorkerSampleUtc
        {
            get { return new DateTime(Interlocked.Read(ref _lastWorkerSampleUtcTicks), DateTimeKind.Utc); }
        }

        public void SetInitialStatus(FanStatus status)
        {
            lock (_stateLock)
            {
                _lastStatus = status;
            }
        }

        public void SetRampUntil(DateTime utc)
        {
            lock (_stateLock)
            {
                _rampUntil = utc;
            }
        }

        /// <summary>
        /// Evaluates whether an ACPI EC fan channel whose manual bit 7 dropped to 0 should self-heal
        /// immediately, or back off temporarily after repeated consecutive drops so firmware thermal
        /// protection policies never trigger an endless write tug-of-war.
        /// </summary>
        internal static bool EvaluateEcManualDropReassert(
            bool fanManualActive,
            DateTime nowUtc,
            ref int consecutiveDrops,
            ref DateTime backoffUntilUtc,
            out bool enteredBackoff)
        {
            enteredBackoff = false;
            if (fanManualActive)
            {
                consecutiveDrops = 0;
                backoffUntilUtc = DateTime.MinValue;
                return false;
            }
            if (nowUtc < backoffUntilUtc)
            {
                return false;
            }
            consecutiveDrops++;
            if (consecutiveDrops > SafetyPolicy.EcManualDropMaxConsecutiveReasserts)
            {
                consecutiveDrops = 0;
                backoffUntilUtc = nowUtc + SafetyPolicy.EcManualDropBackoffCooldown;
                enteredBackoff = true;
                return false;
            }
            return true;
        }

        private bool ShouldReassertEcManualMode(int fanId, bool isSuperIo, bool demo, bool ecReadSucceeded, int lastAppliedPct, bool fanManualActive, DateTime nowUtc)
        {
            if (isSuperIo || demo || !ecReadSucceeded || lastAppliedPct <= 0)
                return false;
            bool enteredBackoff;
            bool shouldReassert;
            lock (_stateLock)
            {
                if (fanId == 1)
                {
                    shouldReassert = EvaluateEcManualDropReassert(fanManualActive, nowUtc, ref _apuConsecutiveEcManualDrops, ref _apuEcDropBackoffUntilUtc, out enteredBackoff);
                }
                else
                {
                    shouldReassert = EvaluateEcManualDropReassert(fanManualActive, nowUtc, ref _sysConsecutiveEcManualDrops, ref _sysEcDropBackoffUntilUtc, out enteredBackoff);
                }
            }
            if (enteredBackoff)
            {
                WatchdogSupervisor.LogWatchdogEvent(string.Format(
                    "EC Fan {0} firmware repeatedly cleared manual control ({1} consecutive drops); backing off self-heal re-assertions for {2:0}s to respect EC firmware control.",
                    fanId, SafetyPolicy.EcManualDropMaxConsecutiveReasserts, SafetyPolicy.EcManualDropBackoffCooldown.TotalSeconds));
            }
            return shouldReassert;
        }

        public void InvalidateAppliedCache()
        {
            lock (_stateLock)
            {
                _lastAppliedApuPct = -1;
                _lastAppliedSysPct = -1;
                _lastAppliedEcMode = -1;
                _apuConsecutiveEcManualDrops = 0;
                _sysConsecutiveEcManualDrops = 0;
                _apuEcDropBackoffUntilUtc = DateTime.MinValue;
                _sysEcDropBackoffUntilUtc = DateTime.MinValue;
                _extraLastAppliedPct.Clear();
            }
        }

        public void Start()
        {
            if (_hwThreadRunning) return;
            _hwThreadRunning = true;
            _hwThread = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Name = "MiniFanControl.HardwareWorker",
                Priority = ThreadPriority.AboveNormal
            };
            _hwThread.Start();
            _hwWakeEvent.Set();
        }

        public void BeginShutdownWriteInhibit()
        {
            _shutdownWriteInhibited = true;
            if (_hw != null)
            {
                _hw.InhibitNormalWritesForShutdown(true);
            }
        }

        public void Stop(int joinTimeoutMs = 500)
        {
            _hwThreadRunning = false;
            try { _hwWakeEvent.Set(); } catch { }
            if (_hwThread != null && _hwThread.IsAlive)
            {
                _hwThread.Join(joinTimeoutMs);
            }
        }

        /// <summary>
        /// Emergency crash-handler entry point: immediately blocks normal worker writes,
        /// latches failsafe read-only, stops the hardware worker thread, and restores BIOS Auto
        /// (without touching real hardware when running in demo mode).
        /// </summary>
        public bool EngageCrashFailsafeAndStop(int stopTimeoutMs = 1500)
        {
            BeginShutdownWriteInhibit();
            bool demo;
            lock (_stateLock)
            {
                _readOnlyFailsafeLatched = true;
                demo = _demoMode;
            }
            if (_hw != null)
            {
                _hw.SetRuntimeFailsafeLatched(true);
            }

            Stop(stopTimeoutMs);

            if (demo)
            {
                try { return _demo != null && _demo.SetAuto(); }
                catch { return false; }
            }
            if (IsInherentlyReadOnly || _hw == null) return false;

            try
            {
                return _hw.SetAuto(false, HardwareWriteAuthority.ShutdownRestore);
            }
            catch (Exception ex)
            {
                WatchdogSupervisor.LogWatchdogEvent("EngageCrashFailsafeAndStop SetAuto failed: " + ex.Message);
                return false;
            }
        }

        public void RequestImmediateRefresh()
        {
            try { _hwWakeEvent.Set(); } catch { }
        }

        public void PauseForSuspend()
        {
            _hwWorkerPaused = true;
            lock (_stateLock)
            {
                _emergencyThermalActive = false;
            }
        }

        public void ResumeFromSuspend(bool reinitHardware)
        {
            if (reinitHardware && _hw != null)
            {
                _hw.ReinitializeHardwareAfterResume();
            }
            lock (_stateLock)
            {
                _lastAppliedApuPct = -1;
                _lastAppliedSysPct = -1;
                _lastApuEvalTemp = 0;
                _lastSysEvalTemp = 0;
                _emergencyThermalActive = false;
                _apuStallConsecutiveSamples = 0;
                _sysStallConsecutiveSamples = 0;
                _apuFanStallDetected = false;
                _sysFanStallDetected = false;
            }
            Interlocked.Exchange(ref _lastWorkerSampleUtcTicks, DateTime.UtcNow.Ticks);
            _justResumedFromSuspend = true;
            _hwWorkerPaused = false;
            RequestImmediateRefresh();
        }

        public void SetProfileTarget(FanCurveProfile profile, bool editSys)
        {
            if (profile == null) return;
            lock (_stateLock)
            {
                _biosAutoHandsOff = false;
                if (editSys)
                {
                    _sysProfile = profile;
                    _sysManualOverride = false;
                    _lastAppliedSysPct = -1;
                }
                else
                {
                    _apuProfile = profile;
                    _apuManualOverride = false;
                    _lastAppliedApuPct = -1;
                }
                if (profile.IsBuiltIn)
                {
                    _biosPowerModeOverride = (profile.BuiltInCode == 3) ? 1 : profile.BuiltInCode;
                }
                _lastAppliedEcMode = -1;
            }
        }

        /// <summary>
        /// True when running on live hardware with an inherently unverified / read-only profile
        /// (such as desktop motherboards matched to unknown-safe). In this mode all hardware writes
        /// are intentionally skipped so safe monitoring never triggers bogus failsafe errors.
        /// </summary>
        public bool IsInherentlyReadOnly
        {
            get
            {
                bool demo;
                lock (_stateLock) { demo = _demoMode; }
                return !demo && _hw != null && _hw.Profile != null && _hw.Profile.IsInherentlyReadOnly;
            }
        }

        public void ClearStaleWriteErrors()
        {
            lock (_stateLock)
            {
                _latchedAutoRestored = false;
                _fan2ConsecutiveWriteFailures = 0;
                _lastAppliedApuPct = -1;
                _lastAppliedSysPct = -1;
                _lastAppliedEcMode = -1;
                _lastApuEvalTemp = 0;
                _lastSysEvalTemp = 0;
            }
            if (WriteErrorsCleared != null) WriteErrorsCleared();
            ClearHardwareWriteError();
            RequestImmediateRefresh();
        }

        /// <summary>
        /// Changes the live BIOS/EC TDP Power Mode (0=Balanced, 1=Performance, 2=Silent via EC 0x32)
        /// independently without replacing active Custom Fan Curves or manual fan overrides.
        /// </summary>
        public bool SetBiosPowerMode(int modeCode)
        {
            if (modeCode < 0 || modeCode > 2) return false;
            if (IsInherentlyReadOnly) return false;
            bool demo;
            lock (_stateLock)
            {
                if (_readOnlyFailsafeLatched) return false;
                demo = _demoMode;
            }

            // Validate platform capability BEFORE mutating controller state
            if (!demo && _hw != null && _hw.SuperIoBaseAddr != 0)
            {
                return false;
            }

            lock (_stateLock)
            {
                _biosPowerModeOverride = modeCode;
                _lastAppliedEcMode = -1;
            }

            bool ok = demo ? _demo.SetMode(modeCode) : _hw.SetMode(modeCode);
            if (ok)
            {
                lock (_stateLock) { _lastAppliedEcMode = modeCode; }
                ClearHardwareWriteError();
                RequestImmediateRefresh();
            }
            else
            {
                RecordHardwareWriteError(string.Format("BIOS Power Mode change ({0}) verification failed", modeCode));
            }
            return ok;
        }

        public void OnProfileRemoved(FanCurveProfile removed)
        {
            if (removed == null || _builtInProfiles == null || _builtInProfiles.Length == 0) return;
            lock (_stateLock)
            {
                if (_apuProfile == removed)
                {
                    _apuProfile = _builtInProfiles[0];
                    _lastAppliedApuPct = -1;
                }
                if (_sysProfile == removed)
                {
                    _sysProfile = _builtInProfiles[0];
                    _lastAppliedSysPct = -1;
                }
                for (int fid = 3; fid <= 6; fid++)
                {
                    FanCurveProfile exProf;
                    if (_extraFanProfiles.TryGetValue(fid, out exProf) && exProf == removed)
                    {
                        _extraFanProfiles[fid] = _builtInProfiles[0];
                        _extraLastAppliedPct[fid] = -1;
                    }
                }
            }
        }

        internal void ExpireLatchedAutoRetryTimerForTest()
        {
            lock (_stateLock) { _lastLatchedAutoRetryUtc = DateTime.MinValue; }
        }

        internal void ExpireValidTempTimestampForTest(TimeSpan age)
        {
            lock (_stateLock) { _lastValidTempUtc = DateTime.UtcNow - age; }
        }

        internal void BackdateLastSlewWriteTicksForTest(int elapsedMs)
        {
            long backdated = Stopwatch.GetTimestamp() - (long)(Stopwatch.Frequency * (Math.Max(0, elapsedMs) / 1000.0));
            lock (_stateLock)
            {
                _lastApuWriteStopwatchTicks = backdated;
                _lastSysWriteStopwatchTicks = backdated;
            }
        }

        internal void MarkActiveHardwareWritesForTest()
        {
            lock (_stateLock) { _hadActiveHardwareWrites = true; }
        }

        public static int ClampManualFanDuty(int fanId, int requestedPct, bool allowBelowFloor, out bool wasClamped, out int minFloor)
        {
            minFloor = FanCurveProfile.GetMinSpinPct(fanId);
            if (minFloor < FanCurveProfile.MIN_CALIBRATED_FLOOR_PCT || minFloor > 50)
                minFloor = FanCurveProfile.MIN_SPIN_PCT;

            wasClamped = false;
            if (requestedPct <= 0)
                return 0;

            int clamped = Math.Min(100, requestedPct);
            if (!allowBelowFloor && clamped < minFloor)
            {
                wasClamped = true;
                return minFloor;
            }
            return clamped;
        }

        public bool ApplyManualFan(int fanId, int pct, bool allowBelowFloor = false)
        {
            int appliedPct, minFloor;
            bool wasClamped;
            return ApplyManualFan(fanId, pct, allowBelowFloor, out appliedPct, out wasClamped, out minFloor);
        }

        public bool ApplyManualFan(int fanId, int pct, bool allowBelowFloor, out int appliedPct, out bool wasClamped, out int minFloor)
        {
            appliedPct = ClampManualFanDuty(fanId, pct, allowBelowFloor, out wasClamped, out minFloor);
            if (IsInherentlyReadOnly) return false;
            bool demo;
            int prevPct;
            bool prevOverride;
            lock (_stateLock)
            {
                if (_readOnlyFailsafeLatched) return false;
                demo = _demoMode;
                if (appliedPct > 0) _biosAutoHandsOff = false;
                if (fanId == 1)
                {
                    prevPct = _apuManualPct;
                    prevOverride = _apuManualOverride;
                    _apuManualPct = appliedPct;
                    _apuManualOverride = (_apuManualPct > 0);
                    _lastAppliedApuPct = -1;
                }
                else if (fanId == 2)
                {
                    prevPct = _sysManualPct;
                    prevOverride = _sysManualOverride;
                    _sysManualPct = appliedPct;
                    _sysManualOverride = (_sysManualPct > 0);
                    _lastAppliedSysPct = -1;
                }
                else
                {
                    _extraManualPct.TryGetValue(fanId, out prevPct);
                    _extraManualOverride.TryGetValue(fanId, out prevOverride);
                    _extraManualPct[fanId] = appliedPct;
                    _extraManualOverride[fanId] = (appliedPct > 0);
                    _extraLastAppliedPct[fanId] = -1;
                }
                _lastAppliedEcMode = -1;
            }

            bool ok = demo ? _demo.SetFan(fanId, appliedPct) : _hw.SetFan(fanId, appliedPct);
            if (ok)
            {
                lock (_stateLock)
                {
                    if (fanId == 1) _lastAppliedApuPct = appliedPct;
                    else if (fanId == 2) _lastAppliedSysPct = appliedPct;
                    else _extraLastAppliedPct[fanId] = appliedPct;
                    if (appliedPct > 0) _hadActiveHardwareWrites = true;
                }
                if (fanId == 1 || (_hw == null || _hw.Profile == null || _hw.Profile.HasDualFans))
                {
                    ClearHardwareWriteError();
                }
            }
            else
            {
                // Roll back so the controller doesn't believe a manual override is active when the write failed.
                lock (_stateLock)
                {
                    if (fanId == 1) { _apuManualPct = prevPct; _apuManualOverride = prevOverride; }
                    else if (fanId == 2) { _sysManualPct = prevPct; _sysManualOverride = prevOverride; }
                    else { _extraManualPct[fanId] = prevPct; _extraManualOverride[fanId] = prevOverride; }
                }
                string fanName = (fanId == 1) ? "APU Fan" : (fanId == 2 ? "Sys Fan" : string.Format("Aux Fan {0}", fanId));
                RecordHardwareWriteError(string.Format("Manual {0} write ({1}%) verification failed", fanName, appliedPct));
            }
            return ok;
        }

        public bool ApplyAutoAll()
        {
            bool demo;
            lock (_stateLock)
            {
                demo = _demoMode;
                _readOnlyFailsafeLatched = false;
                _latchedAutoRestored = false;
                _lastLatchedAutoRetryUtc = DateTime.MinValue;
                _consecutiveWriteFailures = 0;
                _apuManualPct = 0;
                _sysManualPct = 0;
                _apuManualOverride = false;
                _sysManualOverride = false;
                _lastAppliedApuPct = -1;
                _lastAppliedSysPct = -1;
                _lastAppliedEcMode = -1;
                _extraManualOverride.Clear();
                _extraManualPct.Clear();
                _extraLastAppliedPct.Clear();
                _extraStallSamples.Clear();
                _extraStallDetected.Clear();
                _biosPowerModeOverride = -1;
                _biosAutoHandsOff = true;
            }

            if (IsInherentlyReadOnly)
            {
                ClearHardwareWriteError();
                return false;
            }

            if (_hw != null)
            {
                _hw.SetRuntimeFailsafeLatched(false);
            }

            if (_hw != null && _hw.Profile != null && _hw.Profile.AllowsActiveWriteControl)
            {
                try { _hw.ReinitializeHardwareAfterResume(); }
                catch (Exception ex)
                {
                    // Still attempt SetAuto below: restoring BIOS auto is the safe outcome.
                    WatchdogSupervisor.LogWatchdogEvent("ApplyAutoAll re-init failed: " + ex.Message);
                }
            }

            bool ok = demo ? _demo.SetAuto() : _hw.SetAuto(false, HardwareWriteAuthority.SafetyFailsafe);
            if (ok)
            {
                lock (_stateLock)
                {
                    _sensorLossFailsafeActive = false;
                    _consecutiveInvalidTempSamples = 0;
                    _apuStallConsecutiveSamples = 0;
                    _sysStallConsecutiveSamples = 0;
                    _apuFanStallDetected = false;
                    _sysFanStallDetected = false;
                }
                ClearHardwareWriteError();
            }
            else
            {
                RecordHardwareWriteError("Reset both fans to Auto verification failed");
            }
            return ok;
        }

        public bool RestoreSafeAutoOnExit(bool restoreAutoOnExit)
        {
            BeginShutdownWriteInhibit();
            if (!restoreAutoOnExit) return true;
            if (IsInherentlyReadOnly) return true;

            bool demo;
            bool apuWasSoftwareOrManual;
            bool sysWasSoftwareOrManual;
            bool hasDual;
            lock (_stateLock)
            {
                demo = _demoMode;
                if (demo) return true;
                apuWasSoftwareOrManual = _apuManualOverride || (_apuProfile != null && !_apuProfile.IsBuiltIn) || _lastAppliedApuPct > 0;
                sysWasSoftwareOrManual = _sysManualOverride || (_sysProfile != null && !_sysProfile.IsBuiltIn) || _lastAppliedSysPct > 0;
                hasDual = _hasDualFans;
            }

            try
            {
                if (_hw == null) return false;
                bool isSuperIo = (_hw.SuperIoBaseAddr != 0 || _hw.AccessMethod == HardwareBackend.EcAccessMethod.SuperIo2E || _hw.AccessMethod == HardwareBackend.EcAccessMethod.SuperIo4E);
                if (isSuperIo)
                {
                    return _hw.SetAuto(false, HardwareWriteAuthority.ShutdownRestore);
                }
                else
                {
                    if (apuWasSoftwareOrManual)
                        _hw.SetFan(1, 0, HardwareWriteAuthority.ShutdownRestore);
                    if (hasDual && sysWasSoftwareOrManual)
                        _hw.SetFan(2, 0, HardwareWriteAuthority.ShutdownRestore);
                    return _hw.SetAuto(false, HardwareWriteAuthority.ShutdownRestore);
                }
            }
            catch (Exception ex)
            {
                WatchdogSupervisor.LogWatchdogEvent("RestoreSafeAutoOnExit failed: " + ex.Message);
                return false;
            }
        }

        private bool ExecuteSafetyWrite(bool demo, Func<bool> hwSafetyAction, Func<bool> demoAction)
        {
            if (demo)
            {
                return _demo != null && demoAction();
            }
            if (_hw == null || _hw.Profile == null) return false;
            if (!_hw.CanPerformHardwareWrite(HardwareWriteAuthority.SafetyFailsafe))
                return false;
            return hwSafetyAction();
        }

        public bool EvaluateAndApplyFanProfiles(int apuTemp)
        {
            bool hasValid = (apuTemp >= HardwareBackend.MIN_VALID_SENSOR_TEMP_C && apuTemp <= HardwareBackend.MAX_VALID_SENSOR_TEMP_C);
            return EvaluateAndApplyFanProfiles(apuTemp, hasValid);
        }

        public bool EvaluateAndApplyFanProfiles(int apuTemp, bool hasValidTempSample)
        {
            // Never attempt fan/EC register writes or escalate failsafe errors on inherently
            // read-only unverified hardware (e.g. desktop motherboards matched to unknown-safe).
            if (IsInherentlyReadOnly)
            {
                return false;
            }
            if (_shutdownWriteInhibited)
            {
                return false;
            }

            if (ExternalWatchdogFailsafeCheck != null)
            {
                bool watchdogTriggered = false;
                try { watchdogTriggered = ExternalWatchdogFailsafeCheck(); } catch { }
                if (watchdogTriggered)
                {
                    bool firstLatch = false;
                    int latchFails = 0;
                    lock (_stateLock)
                    {
                        if (!_readOnlyFailsafeLatched)
                        {
                            _readOnlyFailsafeLatched = true;
                            _latchedAutoRestored = true;
                            _lastLatchedAutoRetryUtc = DateTime.UtcNow;
                            _lastHardwareWriteError = "External watchdog restored BIOS Auto (failsafe latch engaged)";
                            _consecutiveWriteFailures = Math.Max(_consecutiveWriteFailures, SafetyPolicy.MaxConsecutiveWriteFailuresBeforeLatch);
                            latchFails = _consecutiveWriteFailures;
                            firstLatch = true;
                        }
                    }
                    if (firstLatch)
                    {
                        if (_hw != null) _hw.SetRuntimeFailsafeLatched(true);
                        WatchdogSupervisor.LogWatchdogEvent("EXTERNAL WATCHDOG FAILSAFE DETECTED: Latching controller read-only so BIOS Auto is preserved without EC write collision.");
                        if (EscalatedFailsafeTriggered != null) EscalatedFailsafeTriggered(latchFails);
                    }
                    return false;
                }
            }

            // Fresh-user / no-driver safety vs. mid-session driver loss:
            // - If no kernel driver was ever opened (fresh-user onboarding before PawnIO install),
            //   stay cleanly in Safe Read-Only telemetry without tripping a false failsafe banner.
            // - If we previously wrote active fan speeds and the driver drops mid-session, attempt
            //   throttled recovery and alert the user so fans aren't silently frozen at manual duty.
            bool isDemoLiveCheck;
            bool hadActiveWrites;
            DateTime lastDriverReinitUtc;
            lock (_stateLock)
            {
                isDemoLiveCheck = _demoMode;
                hadActiveWrites = _hadActiveHardwareWrites || _apuManualOverride || _sysManualOverride || _lastAppliedApuPct > 0 || _lastAppliedSysPct > 0;
                lastDriverReinitUtc = _lastDriverReinitAttemptUtc;
            }
            if (!isDemoLiveCheck && _hw != null && !_hw.IsSimulatedMode && !NativeInpOut.IsDriverOpen())
            {
                if (!hadActiveWrites)
                {
                    return false;
                }
                if ((DateTime.UtcNow - lastDriverReinitUtc).TotalSeconds >= SafetyPolicy.DriverRecoveryRetrySeconds)
                {
                    lock (_stateLock) { _lastDriverReinitAttemptUtc = DateTime.UtcNow; }
                    WatchdogSupervisor.LogWatchdogEvent("Hardware driver disconnected mid-session after active fan writes — attempting recovery...");
                    try
                    {
                        NativeInpOut.PreloadDriverDll();
                        _hw.ReinitializeHardwareAfterResume();
                    }
                    catch (Exception ex)
                    {
                        WatchdogSupervisor.LogWatchdogEvent("Mid-session driver recovery failed: " + ex.Message);
                    }
                }
                if (!NativeInpOut.IsDriverOpen())
                {
                    RecordHardwareWriteError("Hardware driver lost mid-session — fans may remain at last duty until driver recovers");
                    if (SafetyAlertRaised != null)
                        SafetyAlertRaised("Hardware driver disconnected mid-session — attempting recovery (fans may hold last speed).");
                    return false;
                }
            }

            FanCurveProfile apuProf;
            FanCurveProfile sysProf;
            FanStatus snapshot;
            bool demo;
            bool hasDual;
            bool apuManual;
            bool sysManual;
            bool emergState;
            bool latched;
            bool latchedAutoRestored;
            bool biosAutoHandsOff;
            DateTime lastLatchedRetryUtc;
            int lastApuPct;
            int lastSysPct;
            int lastEcMode;
            int biosOverride;
            int lastApuEvalTemp;
            int lastSysEvalTemp;
            bool slewEnabled;
            int slewUp;
            int slewDown;
            int pollMs;
            bool sysIncludeDdr;
            int apuSoftMax;
            int sysSoftMax;
            AcousticAvoidBand[] apuAvoidBands;
            AcousticAvoidBand[] sysAvoidBands;

            bool apuStalled;
            bool sysStalled;
            long lastApuWriteTicks;
            long lastSysWriteTicks;

            lock (_stateLock)
            {
                if (_apuProfile == null && _builtInProfiles != null && _builtInProfiles.Length > 0) _apuProfile = _builtInProfiles[0];
                if (_sysProfile == null && _builtInProfiles != null && _builtInProfiles.Length > 0) _sysProfile = _builtInProfiles[0];
                apuProf = _apuProfile;
                sysProf = _sysProfile;
                snapshot = _lastStatus;
                demo = _demoMode;
                hasDual = _hasDualFans;
                apuManual = _apuManualOverride;
                sysManual = _sysManualOverride;
                emergState = _emergencyThermalActive;
                latched = _readOnlyFailsafeLatched;
                latchedAutoRestored = _latchedAutoRestored;
                biosAutoHandsOff = _biosAutoHandsOff;
                lastLatchedRetryUtc = _lastLatchedAutoRetryUtc;
                lastApuPct = _lastAppliedApuPct;
                lastSysPct = _lastAppliedSysPct;
                lastEcMode = _lastAppliedEcMode;
                biosOverride = _biosPowerModeOverride;
                lastApuEvalTemp = _lastApuEvalTemp;
                lastSysEvalTemp = _lastSysEvalTemp;
                slewEnabled = _enableSlewRateLimiting;
                slewUp = _slewRateUpPctPerSec;
                slewDown = _slewRateDownPctPerSec;
                pollMs = _refreshIntervalMs;
                sysIncludeDdr = _sysIncludeDdrTemp;
                apuSoftMax = _apuSoftMaxPct;
                sysSoftMax = _sysSoftMaxPct;
                apuAvoidBands = _apuAvoidBands;
                sysAvoidBands = _sysAvoidBands;
                apuStalled = _apuFanStallDetected;
                sysStalled = _sysFanStallDetected;
                lastApuWriteTicks = _lastApuWriteStopwatchTicks;
                lastSysWriteTicks = _lastSysWriteStopwatchTicks;
            }

            // Sensor Validity & Staleness Protection:
            // An unavailable or stale temperature MUST NEVER be treated as "0°C / cold" (which would
            // drop curves to their floor and disable the >=90°C tripwire).
            DateTime nowUtc = DateTime.UtcNow;
            bool tempValid = hasValidTempSample && apuTemp >= HardwareBackend.MIN_VALID_SENSOR_TEMP_C && apuTemp <= HardwareBackend.MAX_VALID_SENSOR_TEMP_C;
            if (!tempValid)
            {
                bool triggerSensorLossFailsafe = false;
                int invalidCount;
                bool alreadyActive;
                lock (_stateLock)
                {
                    _consecutiveInvalidTempSamples++;
                    invalidCount = _consecutiveInvalidTempSamples;
                    alreadyActive = _sensorLossFailsafeActive;
                    bool staleElapsed = (_lastValidTempUtc != DateTime.MinValue && (nowUtc - _lastValidTempUtc) >= SensorStaleTimeout);
                    if (invalidCount >= SENSOR_INVALID_CONSECUTIVE_LIMIT || staleElapsed)
                    {
                        _sensorLossFailsafeActive = true;
                        triggerSensorLossFailsafe = !alreadyActive;
                    }
                }

                if (triggerSensorLossFailsafe)
                {
                    WatchdogSupervisor.LogWatchdogEvent(string.Format(
                        "Temperature sensor unavailable/stale ({0} invalid samples) — restoring safe BIOS Auto / conservative cooling.",
                        invalidCount));
                    bool restored = ExecuteSafetyWrite(
                        demo,
                        () => _hw.SetAuto(true, HardwareWriteAuthority.SafetyFailsafe),
                        () => _demo.SetAuto());
                    if (restored)
                    {
                        lock (_stateLock)
                        {
                            _lastAppliedApuPct = 0;
                            _lastAppliedSysPct = 0;
                        }
                    }
                    if (SafetyAlertRaised != null)
                        SafetyAlertRaised("Temperature sensor unavailable/stale — restored safe BIOS cooling until readings resume.");
                    return restored;
                }
                // Brief hiccup below threshold: hold current fan speed (never ramp down to 0°C floor)
                return false;
            }
            else
            {
                bool recoveredFromSensorLoss = false;
                lock (_stateLock)
                {
                    _consecutiveInvalidTempSamples = 0;
                    _lastValidTempUtc = nowUtc;
                    if (_sensorLossFailsafeActive)
                    {
                        _sensorLossFailsafeActive = false;
                        _lastAppliedApuPct = -1;
                        _lastAppliedSysPct = -1;
                        lastApuPct = -1;
                        lastSysPct = -1;
                        recoveredFromSensorLoss = true;
                    }
                }
                if (recoveredFromSensorLoss)
                {
                    WatchdogSupervisor.LogWatchdogEvent("Temperature sensor readings recovered — resuming normal fan curve regulation.");
                }
            }

            bool wroteHardware = false;

            // Emergency Thermal Safety Guard (TJMax Tripwire):
            // ALWAYS evaluated BEFORE the read-only failsafe latch return so a latched system
            // never loses thermal protection if the prior SetAuto() also failed.
            // If APU temperature hits >= 90°C, bypass manual overrides and curves, forcing 100% PWM.
            // Hysteresis holds until temperature recovers below 75°C.
            bool tripped = HardwareBackend.CheckEmergencyThermalTripwire(apuTemp, ref emergState);
            lock (_stateLock) { _emergencyThermalActive = emergState; }

            bool fan1Writable = (demo || _hw == null || _hw.Profile == null
                || _hw.Profile.GetFanChannel(1) == null || _hw.Profile.GetFanChannel(1).IsWritable);
            bool fan2Writable = (demo || _hw == null || _hw.Profile == null
                || _hw.Profile.GetFanChannel(2) == null || _hw.Profile.GetFanChannel(2).IsWritable);

            if (tripped)
            {
                if (fan1Writable && lastApuPct != 100)
                {
                    bool ok = latched
                        ? ExecuteSafetyWrite(demo, () => _hw.SetFan(1, 100, HardwareWriteAuthority.SafetyFailsafe), () => _demo.SetFan(1, 100))
                        : (demo ? _demo.SetFan(1, 100) : _hw.SetFan(1, 100, HardwareWriteAuthority.SafetyFailsafe));
                    if (ok)
                    {
                        lock (_stateLock) { _lastAppliedApuPct = 100; _hadActiveHardwareWrites = true; }
                        wroteHardware = true;
                        if (!latched) ClearHardwareWriteError();
                    }
                    else
                    {
                        RecordHardwareWriteError("Emergency APU Fan 100% write rejected / read-back verification failed");
                    }
                }
                if (hasDual && fan2Writable && lastSysPct != 100)
                {
                    bool ok = latched
                        ? ExecuteSafetyWrite(demo, () => _hw.SetFan(2, 100, HardwareWriteAuthority.SafetyFailsafe), () => _demo.SetFan(2, 100))
                        : (demo ? _demo.SetFan(2, 100) : _hw.SetFan(2, 100, HardwareWriteAuthority.SafetyFailsafe));
                    if (ok)
                    {
                        lock (_stateLock) { _lastAppliedSysPct = 100; _hadActiveHardwareWrites = true; }
                        wroteHardware = true;
                        if (!latched) ClearHardwareWriteError();
                    }
                    else
                    {
                        RecordHardwareWriteError("Emergency Sys Fan 100% write rejected / read-back verification failed");
                    }
                }
                if (!demo && _hw != null && _hw.Profile != null && _hw.Profile.FanCount > 2)
                {
                    FanChannelDescriptor[] channels = _hw.Profile.GetEffectiveFanChannels();
                    for (int i = 0; i < channels.Length; i++)
                    {
                        FanChannelDescriptor ch = channels[i];
                        if (ch == null || ch.FanId <= 2 || !ch.IsWritable) continue;
                        int lastExPct = GetLastAppliedFanPct(ch.FanId);
                        if (lastExPct != 100)
                        {
                            bool ok = _hw.SetFan(ch.FanId, 100, HardwareWriteAuthority.SafetyFailsafe);
                            if (ok)
                            {
                                lock (_stateLock) { _extraLastAppliedPct[ch.FanId] = 100; _hadActiveHardwareWrites = true; }
                                wroteHardware = true;
                                if (!latched) ClearHardwareWriteError();
                            }
                        }
                    }
                }
                return wroteHardware;
            }

            // If latched in failsafe read-only mode, block normal curve/manual writes,
            // but periodically retry SetAuto() until BIOS automatic fan control is confirmed restored.
            if (latched)
            {
                if (!latchedAutoRestored && (DateTime.UtcNow - lastLatchedRetryUtc) >= LatchedAutoRetryInterval)
                {
                    lock (_stateLock) { _lastLatchedAutoRetryUtc = DateTime.UtcNow; }
                    bool retryAutoOk = ExecuteSafetyWrite(demo, () => _hw.SetAuto(false, HardwareWriteAuthority.SafetyFailsafe), () => _demo.SetAuto());
                    if (retryAutoOk)
                    {
                        lock (_stateLock)
                        {
                            _latchedAutoRestored = true;
                            _lastAppliedApuPct = 0;
                            _lastAppliedSysPct = 0;
                        }
                        WatchdogSupervisor.LogWatchdogEvent("Latched failsafe periodic SetAuto() retry succeeded; BIOS Auto restored.");
                        return true;
                    }
                }
                return false;
            }

            if (biosAutoHandsOff)
            {
                // User explicitly restored BIOS Auto control — remain hands-off so we never overwrite
                // the motherboard's own BIOS fan curve or custom SmartGuardian settings until the user
                // chooses a curve or manual slider. (Emergency >= 90°C tripwire above still protects silicon.)
                return false;
            }

            int desiredEcMode = -1;
            bool isSuperIo = (_hw != null && _hw.SuperIoBaseAddr != 0);
            bool apuUsesNativeEcAuto = false;
            bool sysUsesNativeEcAuto = false;

            if (!isSuperIo)
            {
                if (!apuManual && apuProf != null && apuProf.IsBuiltIn)
                {
                    desiredEcMode = apuProf.BuiltInCode == 3 ? 1 : apuProf.BuiltInCode;
                    apuUsesNativeEcAuto = (apuProf.BuiltInCode != 3);
                    if (hasDual && !sysManual && sysProf != null && sysProf.IsBuiltIn && sysProf.BuiltInCode == apuProf.BuiltInCode)
                    {
                        sysUsesNativeEcAuto = (sysProf.BuiltInCode != 3);
                    }
                }
                else if (hasDual && !sysManual && sysProf != null && sysProf.IsBuiltIn)
                {
                    desiredEcMode = sysProf.BuiltInCode == 3 ? 1 : sysProf.BuiltInCode;
                    sysUsesNativeEcAuto = (sysProf.BuiltInCode != 3);
                }

                int maxNvmeForAuto = 0;
                if (!snapshot.IsNvmeStale(nowUtc))
                {
                    maxNvmeForAuto = Math.Max(
                        (snapshot.NvmeTemp >= SafetyPolicy.MinValidSensorTempC && snapshot.NvmeTemp <= SafetyPolicy.MaxValidSensorTempC) ? snapshot.NvmeTemp : 0,
                        (snapshot.Nvme2Temp >= SafetyPolicy.MinValidSensorTempC && snapshot.Nvme2Temp <= SafetyPolicy.MaxValidSensorTempC) ? snapshot.Nvme2Temp : 0);
                }
                int maxDdrForAuto = 0;
                if (sysIncludeDdr && !snapshot.IsDdrEstimated && !snapshot.IsDdrStale(nowUtc))
                {
                    if (snapshot.DdrTemp1 >= SafetyPolicy.MinValidSensorTempC && snapshot.DdrTemp1 <= SafetyPolicy.MaxValidSensorTempC && snapshot.DdrTemp1 > maxDdrForAuto)
                        maxDdrForAuto = snapshot.DdrTemp1;
                    if (snapshot.DdrTemp2 >= SafetyPolicy.MinValidSensorTempC && snapshot.DdrTemp2 <= SafetyPolicy.MaxValidSensorTempC && snapshot.DdrTemp2 > maxDdrForAuto)
                        maxDdrForAuto = snapshot.DdrTemp2;
                    if (snapshot.DdrTemp >= SafetyPolicy.MinValidSensorTempC && snapshot.DdrTemp <= SafetyPolicy.MaxValidSensorTempC && snapshot.DdrTemp > maxDdrForAuto)
                        maxDdrForAuto = snapshot.DdrTemp;
                }
                bool measuredDdrHot = maxDdrForAuto >= SafetyPolicy.SysAutoOverrideDdrTempC;
                if (sysUsesNativeEcAuto && (maxNvmeForAuto >= SafetyPolicy.SysAutoOverrideNvmeTempC || snapshot.NpuActivityPct >= SafetyPolicy.SysAutoOverrideNpuActivityPct || measuredDdrHot || apuStalled || sysStalled))
                {
                    sysUsesNativeEcAuto = false;
                }
                if (apuUsesNativeEcAuto && (apuStalled || sysStalled))
                {
                    apuUsesNativeEcAuto = false;
                }

                // Explicit BIOS Power Mode override (0=Balanced, 1=Performance, 2=Silent) applies independently
                // even when driving fans via a Custom Curve or Auto-Tuned profile.
                if (biosOverride >= 0 && biosOverride <= 2)
                {
                    desiredEcMode = biosOverride;
                }
            }

            int npuBoost = 0;
            if (snapshot.NpuActivityPct >= SafetyPolicy.NpuBoostTriggerPct)
            {
                npuBoost = (int)Math.Round(snapshot.NpuActivityPct * SafetyPolicy.NpuBoostTempMultiplier);
            }
            int effectiveApuTemp = apuTemp + npuBoost;

            // Asymmetric cooldown hysteresis (4°C down, 0°C up) tracked independently for each fan's resolved thermal source.
            bool isDesktopPlatform = (!demo && _hw != null && _hw.IsActiveSuperIoNuvoton) || (!demo && snapshot.IsDiscreteGpu);
            FanChannelDescriptor ch1Desc = (!demo && _hw != null && _hw.Profile != null && _hw.Profile.HasExplicitSuperIoChannelMap()) ? _hw.Profile.GetFanChannel(1) : null;
            FanChannelDescriptor ch2Desc = (!demo && _hw != null && _hw.Profile != null && _hw.Profile.HasExplicitSuperIoChannelMap()) ? _hw.Profile.GetFanChannel(2) : null;
            FanThermalSource fan1Override = GetFanThermalSource(1);
            FanThermalSource fan2Override = GetFanThermalSource(2);

            string fan1ThermalSourceLabel;
            int fan1EvalTemp = (fan1Override == FanThermalSource.Auto && !isDesktopPlatform)
                ? effectiveApuTemp
                : ResolveChannelThermalSource(ch1Desc, snapshot, effectiveApuTemp, sysIncludeDdr, nowUtc, out fan1ThermalSourceLabel, fan1Override, isDesktopPlatform, 1);
            if (npuBoost > 0 && (fan1Override == FanThermalSource.CpuOnly || (fan1Override == FanThermalSource.Auto && isDesktopPlatform)))
                fan1EvalTemp += npuBoost;

            bool withinApuCooldownHysteresis = (lastApuEvalTemp > 0 && fan1EvalTemp < lastApuEvalTemp && (lastApuEvalTemp - fan1EvalTemp) < SafetyPolicy.CooldownHysteresisC);
            string sysThermalSourceLabel;
            int sysThermalSource = ResolveChannelThermalSource(ch2Desc, snapshot, effectiveApuTemp, sysIncludeDdr, nowUtc, out sysThermalSourceLabel, fan2Override, isDesktopPlatform, 2);
            bool withinSysCooldownHysteresis = (lastSysEvalTemp > 0 && sysThermalSource < lastSysEvalTemp && (lastSysEvalTemp - sysThermalSource) < SafetyPolicy.CooldownHysteresisC);

            try
            {
                if (desiredEcMode >= 0 && lastEcMode != desiredEcMode)
                {
                    bool ok = demo ? _demo.SetMode(desiredEcMode) : _hw.SetMode(desiredEcMode);
                    if (ok)
                    {
                        lock (_stateLock) { _lastAppliedEcMode = desiredEcMode; }
                        wroteHardware = true;
                        ClearHardwareWriteError();
                    }
                    else
                    {
                        RecordHardwareWriteError(string.Format("EC Mode change (0x{0:X2}) verification failed", desiredEcMode));
                    }
                }

                if (fan1Writable && !apuManual && apuProf != null)
                {
                    if (apuUsesNativeEcAuto)
                    {
                        if (lastApuPct != 0)
                        {
                            bool ok = demo ? _demo.SetFan(1, 0) : _hw.SetFan(1, 0);
                            if (ok)
                            {
                                lock (_stateLock) { _lastAppliedApuPct = 0; }
                                wroteHardware = true;
                                ClearHardwareWriteError();
                            }
                            else
                            {
                                RecordHardwareWriteError("APU Fan reset to Auto (0%) write verification failed");
                            }
                        }
                    }
                    else
                    {
                        int targetApu = apuProf.EvaluateApu(fan1EvalTemp);
                        bool apuEmergencyOrStall = apuStalled || (hasDual && sysStalled);
                        if (apuStalled)
                        {
                            // Hold stalled APU fan at 100% kick-start until tachometer reports RPM > 0
                            targetApu = 100;
                        }
                        else if (hasDual && sysStalled && targetApu < SafetyPolicy.PairedFanStallAssistMinPct)
                        {
                            // Compensate with healthy APU fan while paired Sys fan is stalled
                            targetApu = SafetyPolicy.PairedFanStallAssistMinPct;
                        }
                        else
                        {
                            targetApu = ApplyAcousticConstraints(targetApu, lastApuPct, apuSoftMax, apuAvoidBands, apuEmergencyOrStall, FanCurveProfile.ApuMinSpinPct);
                        }
                        int regPct = targetApu <= 0 ? (isSuperIo ? 0 : 1) : targetApu;
                        if (slewEnabled && !apuStalled && !sysStalled && lastApuPct >= 0)
                        {
                            int apuSlewElapsedMs = ComputeSlewElapsedMs(lastApuWriteTicks, pollMs);
                            regPct = ApplySlewRateLimit(lastApuPct, regPct, slewUp, slewDown, apuSlewElapsedMs, FanCurveProfile.ApuMinSpinPct, isSuperIo, apuAvoidBands);
                        }
                        // Self-heal BIOS/EC register overwrites:
                        // - Super I/O: BIOS writes duty after S0ix dark wake (e.g. 0x6B=0x3C / 76% vs cached 26%)
                        // - ACPI EC: EC firmware clears manual bit 7 (Fan1Manual == 0) mid-load while target stays within deadband
                        //   (with tug-of-war backoff if firmware repeatedly force-drops manual control every tick)
                        bool apuEcManualDropped = ShouldReassertEcManualMode(1, isSuperIo, demo, snapshot.EcReadSucceeded, lastApuPct, snapshot.Fan1Manual != 0, nowUtc);
                        bool apuHwDrifted = apuEcManualDropped || (isSuperIo && !demo && lastApuPct >= 0 && Math.Abs(snapshot.Fan1Pct - regPct) >= SafetyPolicy.SuperIoDutyDriftThresholdPct);
                        bool apuStallOverride = (apuStalled || (hasDual && sysStalled)) && lastApuPct != regPct;
                        if (lastApuPct < 0 || apuHwDrifted || apuStallOverride || (!withinApuCooldownHysteresis && Math.Abs(regPct - lastApuPct) >= SafetyPolicy.DutyChangeDeadbandPct) || (regPct == 100 && lastApuPct != 100))
                        {
                            bool ok = demo ? _demo.SetFan(1, regPct) : _hw.SetFan(1, regPct);
                            if (ok)
                            {
                                lock (_stateLock)
                                {
                                    _lastAppliedApuPct = regPct;
                                    _lastApuEvalTemp = fan1EvalTemp;
                                    _lastApuWriteStopwatchTicks = Stopwatch.GetTimestamp();
                                    if (regPct > 0) _hadActiveHardwareWrites = true;
                                }
                                wroteHardware = true;
                                ClearHardwareWriteError();
                            }
                            else
                            {
                                RecordHardwareWriteError(string.Format("APU Fan speed write ({0}%) verification failed", regPct));
                            }
                        }
                    }
                }

                if (hasDual && fan2Writable && !sysManual && sysProf != null)
                {
                    if (sysUsesNativeEcAuto)
                    {
                        if (lastSysPct != 0)
                        {
                            bool ok = demo ? _demo.SetFan(2, 0) : _hw.SetFan(2, 0);
                            if (ok)
                            {
                                lock (_stateLock)
                                {
                                    _lastAppliedSysPct = 0;
                                    _fan2ConsecutiveWriteFailures = 0;
                                }
                                wroteHardware = true;
                                if (_hw == null || _hw.Profile == null || _hw.Profile.HasDualFans)
                                {
                                    ClearHardwareWriteError();
                                }
                            }
                            else
                            {
                                RecordHardwareWriteError("Sys Fan reset to Auto (0%) write verification failed");
                            }
                        }
                    }
                    else
                    {
                        int targetSys = sysProf.EvaluateSys(sysThermalSource);
                        bool sysEmergencyOrStall = sysStalled || apuStalled;
                        if (sysStalled)
                        {
                            // Hold stalled Sys fan at 100% kick-start until tachometer reports RPM > 0
                            targetSys = 100;
                        }
                        else if (apuStalled && targetSys < SafetyPolicy.PairedFanStallAssistMinPct)
                        {
                            // Compensate with healthy Sys fan while paired APU fan is stalled
                            targetSys = SafetyPolicy.PairedFanStallAssistMinPct;
                        }
                        else
                        {
                            targetSys = ApplyAcousticConstraints(targetSys, lastSysPct, sysSoftMax, sysAvoidBands, sysEmergencyOrStall, FanCurveProfile.SysMinSpinPct);
                        }
                        int regPct = targetSys <= 0 ? (isSuperIo ? 0 : 1) : targetSys;
                        if (slewEnabled && !sysStalled && !apuStalled && lastSysPct >= 0)
                        {
                            int sysSlewElapsedMs = ComputeSlewElapsedMs(lastSysWriteTicks, pollMs);
                            regPct = ApplySlewRateLimit(lastSysPct, regPct, slewUp, slewDown, sysSlewElapsedMs, FanCurveProfile.SysMinSpinPct, isSuperIo, sysAvoidBands);
                        }
                        // Self-heal BIOS/EC register overwrites on Sys Fan (Super I/O 0x73 or EC manual bit 7 drop w/ tug-of-war backoff)
                        bool sysEcManualDropped = ShouldReassertEcManualMode(2, isSuperIo, demo, snapshot.EcReadSucceeded, lastSysPct, snapshot.Fan2Manual != 0, nowUtc);
                        bool sysHwDrifted = sysEcManualDropped || (isSuperIo && !demo && lastSysPct >= 0 && Math.Abs(snapshot.Fan2Pct - regPct) >= SafetyPolicy.SuperIoDutyDriftThresholdPct);
                        bool sysStallOverride = (sysStalled || apuStalled) && lastSysPct != regPct;
                        if (lastSysPct < 0 || sysHwDrifted || sysStallOverride || (!withinSysCooldownHysteresis && Math.Abs(regPct - lastSysPct) >= SafetyPolicy.DutyChangeDeadbandPct) || (regPct == 100 && lastSysPct != 100))
                        {
                            bool ok = demo ? _demo.SetFan(2, regPct) : _hw.SetFan(2, regPct);
                            if (ok)
                            {
                                lock (_stateLock)
                                {
                                    _lastAppliedSysPct = regPct;
                                    _lastSysEvalTemp = sysThermalSource;
                                    _lastSysWriteStopwatchTicks = Stopwatch.GetTimestamp();
                                    _fan2ConsecutiveWriteFailures = 0;
                                    if (regPct > 0) _hadActiveHardwareWrites = true;
                                }
                                wroteHardware = true;
                                if (_hw == null || _hw.Profile == null || _hw.Profile.HasDualFans)
                                {
                                    ClearHardwareWriteError();
                                }
                            }
                            else
                            {
                                bool adaptToSingle = false;
                                int f2Fails;
                                lock (_stateLock)
                                {
                                    _fan2ConsecutiveWriteFailures++;
                                    f2Fails = _fan2ConsecutiveWriteFailures;
                                    if (f2Fails >= SafetyPolicy.Fan2AdaptConsecutiveFailures && regPct >= SafetyPolicy.Fan2AdaptMinDutyPct && snapshot.Fan2Rpm == 0)
                                    {
                                        _hasDualFans = false;
                                        adaptToSingle = true;
                                    }
                                }
                                if (adaptToSingle)
                                {
                                    WatchdogSupervisor.LogWatchdogEvent(string.Format("Sys Fan (Fan 2) repeatedly unacknowledged ({0} failures) at {1}% duty and 0 RPM detected -> Auto-adapting to Single-Fan Mode.", f2Fails, regPct));
                                    if (DualFanAutoAdapted != null) DualFanAutoAdapted();
                                }
                                else
                                {
                                    RecordHardwareWriteError(string.Format("Sys Fan write ({0}%) verification failed", regPct));
                                }
                            }
                        }
                    }
                }
                // Extra fan channels (FanId 3..6 on 3+ fan NAS Mini PCs such as AOOSTAR WTR MAX & Minisforum N5):
                // Driven independently with each channel's assigned curve profile, resolved thermal source
                // (StorageMax / NvmeMax / HddMax / ChassisAmbient), cooldown hysteresis, and optional slew-rate limiting.
                FanChannelDescriptor[] extraChannels = null;
                if (!demo && _hw != null && _hw.Profile != null && _hw.Profile.FanCount > 2)
                {
                    extraChannels = _hw.Profile.GetEffectiveFanChannels();
                }
                else if (demo && _demo != null && _demo.SimulatedFanCount > 2)
                {
                    extraChannels = _demo.GetSimulatedFanChannels();
                }

                if (extraChannels != null && sysProf != null)
                {
                    for (int i = 0; i < extraChannels.Length; i++)
                    {
                        FanChannelDescriptor ch = extraChannels[i];
                        if (ch == null || ch.FanId <= 2 || !ch.IsWritable) continue;
                        if (IsExtraFanManual(ch.FanId)) continue;

                        FanCurveProfile chProf = GetExtraFanProfile(ch.FanId) ?? sysProf;
                        string chSrcLbl;
                        int chTemp = ResolveChannelThermalSource(ch, snapshot, effectiveApuTemp, sysIncludeDdr, nowUtc, out chSrcLbl, GetFanThermalSource(ch.FanId), isDesktopPlatform, ch.FanId);
                        int lastChPct;
                        int lastChTemp;
                        long lastChTicks;
                        bool chStalled;
                        lock (_stateLock)
                        {
                            if (!_extraLastAppliedPct.TryGetValue(ch.FanId, out lastChPct)) lastChPct = -1;
                            if (!_extraLastEvalTemp.TryGetValue(ch.FanId, out lastChTemp)) lastChTemp = -100;
                            if (!_extraLastWriteTicks.TryGetValue(ch.FanId, out lastChTicks)) lastChTicks = 0;
                            if (!_extraStallDetected.TryGetValue(ch.FanId, out chStalled)) chStalled = false;
                        }

                        bool withinChHyst = (lastChTemp > 0 && chTemp < lastChTemp && (lastChTemp - chTemp) < SafetyPolicy.CooldownHysteresisC);
                        int targetCh = chStalled ? 100 : chProf.EvaluateFan(ch.FanId, chTemp);
                        int chFloor = FanCurveProfile.GetMinSpinPct(ch.FanId);
                        AcousticAvoidBand[] chAvoidBands = GetExtraAvoidBands(ch.FanId);
                        if (!chStalled)
                        {
                            targetCh = ApplyAcousticConstraints(targetCh, lastChPct, GetExtraSoftMaxPct(ch.FanId), chAvoidBands, false, chFloor);
                        }
                        int regChPct = targetCh <= 0 ? (isSuperIo ? 0 : 1) : targetCh;
                        if (slewEnabled && !chStalled && lastChPct >= 0)
                        {
                            int chElapsedMs = ComputeSlewElapsedMs(lastChTicks, pollMs);
                            regChPct = ApplySlewRateLimit(lastChPct, regChPct, slewUp, slewDown, chElapsedMs, chFloor, isSuperIo, chAvoidBands);
                        }

                        if (lastChPct < 0 || (chStalled && lastChPct != 100) || (!withinChHyst && Math.Abs(regChPct - lastChPct) >= SafetyPolicy.DutyChangeDeadbandPct) || (regChPct == 100 && lastChPct != 100))
                        {
                            bool ok = demo ? _demo.SetFan(ch.FanId, regChPct) : _hw.SetFan(ch.FanId, regChPct);
                            if (ok)
                            {
                                lock (_stateLock)
                                {
                                    _extraLastAppliedPct[ch.FanId] = regChPct;
                                    _extraLastEvalTemp[ch.FanId] = chTemp;
                                    _extraLastWriteTicks[ch.FanId] = Stopwatch.GetTimestamp();
                                    if (!demo && regChPct > 0) _hadActiveHardwareWrites = true;
                                }
                                wroteHardware = true;
                                if (!demo) ClearHardwareWriteError();
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                RecordHardwareWriteError("Fan profile evaluation exception: " + ex.Message);
                WatchdogSupervisor.LogWatchdogEvent("EvaluateAndApplyFanProfiles exception: " + ex.ToString());
            }
            return wroteHardware;
        }

        /// <summary>
        /// Runtime fan-stall detection (distinct from calibration):
        /// Monitors active fans commanded well above their calibrated spin floor that unexpectedly
        /// drop to 0 RPM for FAN_STALL_CONSECUTIVE_LIMIT consecutive samples.
        /// Distinguishes a disconnected tachometer / single-fan header by requiring prior non-zero RPM
        /// (or calibrated MaxRpm > 0 for Fan 1) before declaring a runtime stall, then escalates safely.
        /// </summary>
        public bool CheckRuntimeFanStall(FanStatus st)
        {
            if (IsInherentlyReadOnly || _shutdownWriteInhibited) return false;
            if (st.SampledUtc != DateTime.MinValue && !st.EcReadSucceeded) return false;

            bool demo;
            bool hasDual;
            bool latched;
            bool biosAutoHandsOff;
            int lastApuPct;
            int lastSysPct;
            bool apuStallTrigger = false;
            bool sysStallTrigger = false;
            bool apuStallRealert = false;
            bool sysStallRealert = false;
            DateTime nowUtc = DateTime.UtcNow;

            int apuStallFloor = Math.Max(FanCurveProfile.ApuMinSpinPct + SafetyPolicy.FanStallMarginAboveFloorPct, SafetyPolicy.FanStallMinCommandPct);
            int sysStallFloor = Math.Max(FanCurveProfile.SysMinSpinPct + SafetyPolicy.FanStallMarginAboveFloorPct, SafetyPolicy.FanStallMinCommandPct);

            lock (_stateLock)
            {
                demo = _demoMode;
                hasDual = _hasDualFans;
                latched = _readOnlyFailsafeLatched;
                biosAutoHandsOff = _biosAutoHandsOff;
                lastApuPct = _lastAppliedApuPct;
                lastSysPct = _lastAppliedSysPct;

                if (st.Fan1Rpm > 0)
                {
                    _apuEverHadRpm = true;
                    _apuStallConsecutiveSamples = 0;
                    _apuFanStallDetected = false;
                    _lastApuStallAlertUtc = DateTime.MinValue;
                }
                else if (!latched && !biosAutoHandsOff && lastApuPct >= apuStallFloor && (_apuEverHadRpm || FanCurveProfile.ApuMaxRpm > 0))
                {
                    _apuStallConsecutiveSamples++;
                    if (_apuStallConsecutiveSamples >= FAN_STALL_CONSECUTIVE_LIMIT)
                    {
                        if (!_apuFanStallDetected)
                        {
                            _apuFanStallDetected = true;
                            _lastApuStallAlertUtc = nowUtc;
                            apuStallTrigger = true;
                        }
                        else if ((nowUtc - _lastApuStallAlertUtc).TotalSeconds >= SafetyPolicy.FanStallRealertIntervalSeconds)
                        {
                            _lastApuStallAlertUtc = nowUtc;
                            apuStallRealert = true;
                        }
                    }
                }
                else
                {
                    _apuStallConsecutiveSamples = 0;
                }

                if (st.Fan2Rpm > 0)
                {
                    _sysEverHadRpm = true;
                    _sysStallConsecutiveSamples = 0;
                    _sysFanStallDetected = false;
                    _lastSysStallAlertUtc = DateTime.MinValue;
                }
                else if (hasDual && !latched && !biosAutoHandsOff && lastSysPct >= sysStallFloor && _sysEverHadRpm)
                {
                    _sysStallConsecutiveSamples++;
                    if (_sysStallConsecutiveSamples >= FAN_STALL_CONSECUTIVE_LIMIT)
                    {
                        if (!_sysFanStallDetected)
                        {
                            _sysFanStallDetected = true;
                            _lastSysStallAlertUtc = nowUtc;
                            sysStallTrigger = true;
                        }
                        else if ((nowUtc - _lastSysStallAlertUtc).TotalSeconds >= SafetyPolicy.FanStallRealertIntervalSeconds)
                        {
                            _lastSysStallAlertUtc = nowUtc;
                            sysStallRealert = true;
                        }
                    }
                }
                else
                {
                    _sysStallConsecutiveSamples = 0;
                }
            }

            bool escalated = false;
            if (apuStallTrigger)
            {
                WatchdogSupervisor.LogWatchdogEvent(string.Format(
                    "RUNTIME FAN STALL: APU Fan reported 0 RPM for {0} consecutive samples while commanded at {1}% PWM — holding at 100% until RPM recovers.",
                    FAN_STALL_CONSECUTIVE_LIMIT, lastApuPct));
                bool ok = ExecuteSafetyWrite(demo, () => _hw.SetFan(1, 100, HardwareWriteAuthority.SafetyFailsafe), () => _demo.SetFan(1, 100));
                if (ok)
                {
                    lock (_stateLock) { _lastAppliedApuPct = 100; _lastApuWriteStopwatchTicks = Stopwatch.GetTimestamp(); }
                }
                if (hasDual && lastSysPct < SafetyPolicy.PairedFanStallAssistMinPct)
                {
                    bool assistOk = ExecuteSafetyWrite(demo,
                        () => _hw.SetFan(2, SafetyPolicy.PairedFanStallAssistMinPct, HardwareWriteAuthority.SafetyFailsafe),
                        () => _demo.SetFan(2, SafetyPolicy.PairedFanStallAssistMinPct));
                    if (assistOk)
                    {
                        lock (_stateLock) { _lastAppliedSysPct = SafetyPolicy.PairedFanStallAssistMinPct; _lastSysWriteStopwatchTicks = Stopwatch.GetTimestamp(); }
                    }
                }
                if (SafetyAlertRaised != null)
                    SafetyAlertRaised(string.Format("APU Fan stall detected (0 RPM at {0}% PWM) — holding at 100% until RPM recovers.", lastApuPct));
                escalated = true;
            }
            else if (apuStallRealert)
            {
                WatchdogSupervisor.LogWatchdogEvent("RUNTIME FAN STALL PERSISTS: APU Fan remains at 0 RPM (held at 100% PWM).");
                if (SafetyAlertRaised != null)
                    SafetyAlertRaised("APU Fan stall persists (still 0 RPM — held at 100% PWM). Check blower obstruction.");
            }

            if (sysStallTrigger)
            {
                WatchdogSupervisor.LogWatchdogEvent(string.Format(
                    "RUNTIME FAN STALL: Sys Fan reported 0 RPM for {0} consecutive samples while commanded at {1}% PWM — holding at 100% until RPM recovers.",
                    FAN_STALL_CONSECUTIVE_LIMIT, lastSysPct));
                bool ok = ExecuteSafetyWrite(demo, () => _hw.SetFan(2, 100, HardwareWriteAuthority.SafetyFailsafe), () => _demo.SetFan(2, 100));
                if (ok)
                {
                    lock (_stateLock) { _lastAppliedSysPct = 100; _lastSysWriteStopwatchTicks = Stopwatch.GetTimestamp(); }
                }
                if (lastApuPct < SafetyPolicy.PairedFanStallAssistMinPct)
                {
                    bool assistOk = ExecuteSafetyWrite(demo,
                        () => _hw.SetFan(1, SafetyPolicy.PairedFanStallAssistMinPct, HardwareWriteAuthority.SafetyFailsafe),
                        () => _demo.SetFan(1, SafetyPolicy.PairedFanStallAssistMinPct));
                    if (assistOk)
                    {
                        lock (_stateLock) { _lastAppliedApuPct = SafetyPolicy.PairedFanStallAssistMinPct; _lastApuWriteStopwatchTicks = Stopwatch.GetTimestamp(); }
                    }
                }
                if (SafetyAlertRaised != null)
                    SafetyAlertRaised(string.Format("Sys Fan stall detected (0 RPM at {0}% PWM) — holding at 100% until RPM recovers.", lastSysPct));
                escalated = true;
            }
            else if (sysStallRealert)
            {
                WatchdogSupervisor.LogWatchdogEvent("RUNTIME FAN STALL PERSISTS: Sys Fan remains at 0 RPM (held at 100% PWM).");
                if (SafetyAlertRaised != null)
                    SafetyAlertRaised("Sys Fan stall persists (still 0 RPM — held at 100% PWM). Check blower obstruction.");
            }

            // Extra fan channels (FanId 3..6): explicitly exempt PWM-only channels (HasTachometer == false,
            // such as Minisforum N5 PCIe fan) so 0 RPM never causes false stall alarms.
            if (!demo && _hw != null && _hw.Profile != null && _hw.Profile.FanCount > 2 && st.ExtraFans != null)
            {
                for (int i = 0; i < st.ExtraFans.Length; i++)
                {
                    FanChannelReading ex = st.ExtraFans[i];
                    if (ex.FanId <= 2 || !ex.HasTachometer || !ex.IsWritable) continue;

                    int lastExPct = GetLastAppliedFanPct(ex.FanId);
                    bool exStallTrigger = false;
                    lock (_stateLock)
                    {
                        if (ex.Rpm > 0)
                        {
                            _extraEverHadRpm[ex.FanId] = true;
                            _extraStallSamples[ex.FanId] = 0;
                            _extraStallDetected[ex.FanId] = false;
                        }
                        else
                        {
                            bool everHad;
                            _extraEverHadRpm.TryGetValue(ex.FanId, out everHad);
                            if (!latched && !biosAutoHandsOff && lastExPct >= sysStallFloor && everHad)
                            {
                                int cnt;
                                _extraStallSamples.TryGetValue(ex.FanId, out cnt);
                                cnt++;
                                _extraStallSamples[ex.FanId] = cnt;
                                bool already;
                                _extraStallDetected.TryGetValue(ex.FanId, out already);
                                if (cnt >= FAN_STALL_CONSECUTIVE_LIMIT && !already)
                                {
                                    _extraStallDetected[ex.FanId] = true;
                                    exStallTrigger = true;
                                }
                            }
                            else
                            {
                                _extraStallSamples[ex.FanId] = 0;
                            }
                        }
                    }

                    if (exStallTrigger)
                    {
                        string lbl = !string.IsNullOrEmpty(ex.Label) ? ex.Label : string.Format("Aux Fan {0}", ex.FanId);
                        WatchdogSupervisor.LogWatchdogEvent(string.Format(
                            "RUNTIME FAN STALL: {0} reported 0 RPM for {1} consecutive samples while commanded at {2}% PWM — holding at 100%.",
                            lbl, FAN_STALL_CONSECUTIVE_LIMIT, lastExPct));
                        if (ExecuteSafetyWrite(false, () => _hw.SetFan(ex.FanId, 100, HardwareWriteAuthority.SafetyFailsafe), () => false))
                        {
                            lock (_stateLock) { _extraLastAppliedPct[ex.FanId] = 100; _extraLastWriteTicks[ex.FanId] = Stopwatch.GetTimestamp(); }
                        }
                        if (SafetyAlertRaised != null)
                            SafetyAlertRaised(string.Format("{0} stall detected (0 RPM at {1}% PWM) — holding at 100% until RPM recovers.", lbl, lastExPct));
                        escalated = true;
                    }
                }
            }

            return escalated;
        }

        private void RecordHardwareWriteError(string errorDetail)
        {
            int fails;
            bool escalate = false;
            lock (_stateLock)
            {
                _consecutiveWriteFailures++;
                fails = _consecutiveWriteFailures;
                _lastHardwareWriteError = errorDetail;
                if (fails >= SafetyPolicy.MaxConsecutiveWriteFailuresBeforeLatch && !_readOnlyFailsafeLatched)
                {
                    _readOnlyFailsafeLatched = true;
                    escalate = true;
                }
            }

            if (escalate)
            {
                WatchdogSupervisor.LogWatchdogEvent(string.Format("PERSISTENT WRITE FAILURES ({0} consecutive): Escalating to emergency failsafe. Restoring BIOS Auto and latching read-only mode.", fails));
                bool autoRestored = false;
                try
                {
                    if (_demoMode && _demo != null)
                    {
                        autoRestored = _demo.SetAuto();
                    }
                    else if (_hw != null)
                    {
                        autoRestored = _hw.SetAuto(false, HardwareWriteAuthority.SafetyFailsafe);
                        _hw.SetRuntimeFailsafeLatched(true);
                    }
                }
                catch (Exception ex)
                {
                    WatchdogSupervisor.LogWatchdogEvent("Escalation SetAuto failed: " + ex.Message);
                }

                lock (_stateLock)
                {
                    _latchedAutoRestored = autoRestored;
                    _lastLatchedAutoRetryUtc = DateTime.UtcNow;
                }

                if (EscalatedFailsafeTriggered != null) EscalatedFailsafeTriggered(fails);
                return;
            }

            if (WriteErrorStateChanged != null) WriteErrorStateChanged(errorDetail, fails);
        }

        private void ClearHardwareWriteError()
        {
            bool hadError;
            lock (_stateLock)
            {
                _readOnlyFailsafeLatched = false;
                hadError = (_consecutiveWriteFailures > 0 || _lastHardwareWriteError != null);
                _consecutiveWriteFailures = 0;
                _lastHardwareWriteError = null;
            }
            if (_hw != null)
            {
                _hw.SetRuntimeFailsafeLatched(false);
            }
            if (hadError && WriteErrorStateChanged != null)
            {
                WriteErrorStateChanged(null, 0);
            }
        }

        /// <summary>
        /// Detects a Modern Standby (S0ix) wake where the CPU froze for an extended period
        /// without Windows firing legacy S3 Suspend/Resume power broadcasts.
        /// </summary>
        internal static bool IsModernStandbyTimeJump(DateTime prevLoopUtc, DateTime nowUtc, int refreshIntervalMs)
        {
            if (prevLoopUtc == DateTime.MinValue || nowUtc <= prevLoopUtc) return false;
            double thresholdSec = Math.Max(12.0, (Math.Max(250, refreshIntervalMs) / 1000.0) * 6.0);
            return (nowUtc - prevLoopUtc).TotalSeconds >= thresholdSec;
        }

        private void WorkerLoop()
        {
            DateTime lastLoopUtc = DateTime.UtcNow;
            while (_hwThreadRunning)
            {
                DateTime nowLoopUtc = DateTime.UtcNow;
                long iterStartTicks = Stopwatch.GetTimestamp();
                if (!_hwWorkerPaused)
                {
                    try
                    {
                        bool demo;
                        int pollIntervalMs;
                        lock (_stateLock)
                        {
                            demo = _demoMode;
                            pollIntervalMs = _refreshIntervalMs;
                        }

                        // Modern Standby (S0ix) self-healing: if wall-clock jumped across a sleep gap
                        // (and ResumeFromSuspend did not already reinitialize hardware), reinitialize
                        // Super I/O LDN4 + PawnIO BARs and reset cached fan targets BEFORE polling or writing.
                        bool justResumed = _justResumedFromSuspend;
                        if (justResumed)
                        {
                            _justResumedFromSuspend = false;
                            lastLoopUtc = nowLoopUtc;
                        }
                        if (!justResumed && !demo && _hw != null && !_hw.IsSimulatedMode &&
                            IsModernStandbyTimeJump(lastLoopUtc, nowLoopUtc, pollIntervalMs))
                        {
                            WatchdogSupervisor.LogWatchdogEvent(string.Format(
                                "Modern Standby (S0ix) wake detected (worker gap {0:F0}s) — reinitializing hardware & resetting fan targets.",
                                (nowLoopUtc - lastLoopUtc).TotalSeconds));
                            _hw.ReinitializeHardwareAfterResume();
                            lock (_stateLock)
                            {
                                _lastAppliedApuPct = -1;
                                _lastAppliedSysPct = -1;
                                _lastApuEvalTemp = 0;
                                _lastSysEvalTemp = 0;
                            }
                        }

                        FanStatus st = demo ? _demo.GetStatus() : _hw.GetStatus();
                        lock (_stateLock) { _lastStatus = st; }

                        bool hasValidTemp;
                        int apuTemp;
                        if (st.SampledUtc != DateTime.MinValue)
                        {
                            hasValidTemp = st.HasValidCpuTemp || st.HasValidGpuTemp;
                            int validCpu = st.HasValidCpuTemp ? st.CpuTemp : 0;
                            int validGpu = st.HasValidGpuTemp ? st.GpuTemp : 0;
                            apuTemp = Math.Max(validCpu, validGpu);
                        }
                        else
                        {
                            apuTemp = Math.Max(st.CpuTemp, st.GpuTemp);
                            hasValidTemp = (apuTemp >= HardwareBackend.MIN_VALID_SENSOR_TEMP_C && apuTemp <= HardwareBackend.MAX_VALID_SENSOR_TEMP_C);
                        }

                        bool hwChanged = EvaluateAndApplyFanProfiles(apuTemp, hasValidTemp);
                        if (CheckRuntimeFanStall(st))
                        {
                            hwChanged = true;
                        }
                        if (hwChanged && !_shutdownWriteInhibited && (demo || _hw == null || _hw.IsSimulatedMode || pollIntervalMs > 250))
                        {
                            st = demo ? _demo.GetStatus() : _hw.GetStatus();
                            lock (_stateLock) { _lastStatus = st; }
                        }

                        if (SampleReceived != null) SampleReceived(st);
                    }
                    catch (Exception ex)
                    {
                        WatchdogSupervisor.LogWatchdogEvent("Hardware worker loop exception: " + ex.ToString());
                        RecordHardwareWriteError("Hardware loop exception: " + ex.Message);
                        if (WorkerError != null) WorkerError(ex);
                    }
                }

                lastLoopUtc = DateTime.UtcNow;
                Interlocked.Exchange(ref _lastWorkerSampleUtcTicks, lastLoopUtc.Ticks);

                if (WorkerIterationCompleted != null) WorkerIterationCompleted();

                int waitMs;
                DateTime rampUntil;
                lock (_stateLock)
                {
                    waitMs = _refreshIntervalMs;
                    rampUntil = _rampUntil;
                }
                if (DateTime.UtcNow < rampUntil) waitMs = Math.Min(waitMs, 250);
                // Deadline-aware pacing: subtract iteration execution time so slow EC/ADL reads
                // do not stretch the configured cadence (e.g. 100ms stays ~100ms instead of 100+24ms).
                int elapsedMs = (int)Math.Max(0.0, (Stopwatch.GetTimestamp() - iterStartTicks) * 1000.0 / Stopwatch.Frequency);
                int sleepMs = Math.Max(15, waitMs - elapsedMs);
                _hwWakeEvent.WaitOne(sleepMs);
            }
        }

        public void Dispose()
        {
            Stop(500);
            try { _hwWakeEvent.Close(); } catch { }
        }
    }
}
