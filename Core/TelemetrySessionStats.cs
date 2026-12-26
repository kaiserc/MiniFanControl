using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace MiniFanControl
{
    public class TelemetryRecord
    {
        public DateTime Timestamp;
        public int CpuTemp;
        public int CpuLoadPct;
        public int GpuTemp;
        public int ApuPowerWatts;
        public int Fan1Rpm;
        public int Fan2Rpm;
        public int Fan1Pct;
        public int Fan2Pct;
        public string Mode;
        public int GpuLoadPct;
        public int Fps;
        public double FrametimeMs;
        public int AvgFps;
        public int P01LowFps;
        public double DisplayLatencyMs;
        public int NvmeTemp;
        public double RamUsedGb;
        public int RamLoadPct;
        public double RamPowerWatts;
        public int AmbientTemp;
        public int DdrTemp;
        public int FabricClockMhz;
        public int NpuActivityPct;
        public int NpuClockMhz;
    }

    public class TelemetrySessionStats
    {
        public const int HISTORY_LEN = 120;
        private static readonly char[] SparkBlocks = new char[] { '▂', '▃', '▄', '▅', '▆', '▇', '█' };

        public int SampleCount { get; private set; }
        public int MinCpuTemp { get; private set; }
        public int MaxCpuTemp { get; private set; }
        public int MinCpuLoad { get; private set; }
        public int MaxCpuLoad { get; private set; }
        public int MinGpuTemp { get; private set; }
        public int MaxGpuTemp { get; private set; }
        public int MinNvmeTemp { get; private set; }
        public int MaxNvmeTemp { get; private set; }
        public int MinPowerWatts { get; private set; }
        public int MaxPowerWatts { get; private set; }
        public double MinRamPowerWatts { get; private set; }
        public double MaxRamPowerWatts { get; private set; }
        public double MinVrmCurrentAmps { get; private set; }
        public double MaxVrmCurrentAmps { get; private set; }
        public int MinVrmTemp { get; private set; }
        public int MaxVrmTemp { get; private set; }
        public int MinFabricClockMhz { get; private set; }
        public int MaxFabricClockMhz { get; private set; }
        public int MinAmbientTemp { get; private set; }
        public int MaxAmbientTemp { get; private set; }
        public int MinPchTemp { get; private set; }
        public int MaxPchTemp { get; private set; }
        public int MinCpuSocketTemp { get; private set; }
        public int MaxCpuSocketTemp { get; private set; }
        public int MinCpuClockMhz { get; private set; }
        public int MaxCpuClockMhz { get; private set; }
        public int MinCpuPkgPowerWatts { get; private set; }
        public int MaxCpuPkgPowerWatts { get; private set; }
        public int MinGpuPowerWatts { get; private set; }
        public int MaxGpuPowerWatts { get; private set; }
        public int MinGfxClockMhz { get; private set; }
        public int MaxGfxClockMhz { get; private set; }
        public int MinGfxVoltageMv { get; private set; }
        public int MaxGfxVoltageMv { get; private set; }
        public int MinGpuHotspotTemp { get; private set; }
        public int MaxGpuHotspotTemp { get; private set; }
        public int MinGpuMemTemp { get; private set; }
        public int MaxGpuMemTemp { get; private set; }
        public int MinGpuFanRpm { get; private set; }
        public int MaxGpuFanRpm { get; private set; }
        public double MinRail12V { get; private set; }
        public double MaxRail12V { get; private set; }
        public double MinRail5V { get; private set; }
        public double MaxRail5V { get; private set; }
        public double MinRail33V { get; private set; }
        public double MaxRail33V { get; private set; }
        public double MinVcoreVolts { get; private set; }
        public double MaxVcoreVolts { get; private set; }
        public double MinVsocVolts { get; private set; }
        public double MaxVsocVolts { get; private set; }
        public double MinDcInputVolts { get; private set; }
        public double MaxDcInputVolts { get; private set; }
        public double MinVddEdcAmps { get; private set; }
        public double MaxVddEdcAmps { get; private set; }
        public int MinNvme2Temp { get; private set; }
        public int MaxNvme2Temp { get; private set; }
        public int MinHddTemp { get; private set; }
        public int MaxHddTemp { get; private set; }
        public double MinRenderLatencyMs { get; private set; }
        public double MaxRenderLatencyMs { get; private set; }
        public int MinDdrTemp { get; private set; }
        public int MaxDdrTemp { get; private set; }
        public int MinDdrTemp1 { get; private set; }
        public int MaxDdrTemp1 { get; private set; }
        public int MinDdrTemp2 { get; private set; }
        public int MaxDdrTemp2 { get; private set; }
        public int MinRamLoad { get; private set; }
        public int MaxRamLoad { get; private set; }
        public int MinNpuActivityPct { get; private set; }
        public int MaxNpuActivityPct { get; private set; }
        public int NpuSampleCount { get { return _npuSampleCount; } }
        public int MinNpuClockMhz { get; private set; }
        public int MaxNpuClockMhz { get; private set; }
        public int MinFan1Rpm { get; private set; }
        public int MaxFan1Rpm { get; private set; }
        public int MinFan2Rpm { get; private set; }
        public int MaxFan2Rpm { get; private set; }
        public int MinGpuLoad { get; private set; }
        public int MaxGpuLoad { get; private set; }
        public int MinFps { get; private set; }
        public int MaxFps { get; private set; }
        public double AvgFps { get { return _fpsSampleCount > 0 ? (double)_sumFps / _fpsSampleCount : 0.0; } }
        public int P1LowFps { get; private set; }
        public int P01LowFps { get; private set; }
        public double MinFrametimeMs { get; private set; }
        public double MaxFrametimeMs { get; private set; }
        public double AvgFrametimeMs { get { return _frametimeSampleCount > 0 ? _sumFrametimeMs / _frametimeSampleCount : 0.0; } }
        public double MinLatencyMs { get; private set; }
        public double MaxLatencyMs { get; private set; }
        public double AvgLatencyMs { get { return _latencySampleCount > 0 ? _sumLatencyMs / _latencySampleCount : 0.0; } }

        private long _sumCpuTemp;
        private long _sumGpuTemp;
        private int _gpuSampleCount;
        private long _sumNvmeTemp;
        private int _nvmeSampleCount;
        private long _sumPowerWatts;
        private int _pwrSampleCount;
        private double _sumRamPowerWatts;
        private int _ramPowerSampleCount;
        private long _sumFan1Rpm;
        private int _fan1SampleCount;
        private long _sumFan2Rpm;
        private int _fan2SampleCount;
        private long _sumFps;
        private int _fpsSampleCount;
        private double _sumFrametimeMs;
        private int _frametimeSampleCount;
        private double _sumLatencyMs;
        private int _latencySampleCount;
        private long _sumCpuLoad;
        private int _cpuLoadSampleCount;
        private long _sumGpuLoad;
        private int _gpuLoadSampleCount;
        private long _sumDdrTemp;
        private int _ddrTempSampleCount;
        private long _sumRamLoad;
        private int _ramLoadSampleCount;
        private long _sumAmbientTemp;
        private int _ambientSampleCount;
        private long _sumPchTemp;
        private int _pchSampleCount;
        private readonly List<int> _gpuFanRpmHist = new List<int>(HISTORY_LEN);
        private long _sumVrmTemp;
        private int _vrmTempSampleCount;
        private long _sumNpuActivityPct;
        private int _npuSampleCount;
        private long _sumNpuClockMhz;
        private int _npuClockCount;
        private long _sumCpuSocketTemp;
        private int _cpuSocketCount;
        private long _sumCpuClockMhz;
        private int _cpuClockCount;
        private long _sumCpuPkgPower;
        private int _cpuPkgPowerCount;
        private long _sumGpuPower;
        private int _gpuPowerCount;
        private long _sumGfxClockMhz;
        private int _gfxClockCount;
        private long _sumGfxVoltageMv;
        private int _gfxVoltageCount;
        private long _sumGpuHotspotTemp;
        private int _gpuHotspotCount;
        private long _sumGpuMemTemp;
        private int _gpuMemCount;
        private long _sumGpuFanRpm;
        private int _gpuFanCount;
        private double _sumRail12V;
        private int _rail12VCount;
        private double _sumRail5V;
        private int _rail5VCount;
        private double _sumRail33V;
        private int _rail33VCount;
        private double _sumVcoreVolts;
        private int _vcoreCount;
        private double _sumVsocVolts;
        private int _vsocCount;
        private double _sumDcInputVolts;
        private int _dcInputCount;
        private double _sumVrmCurrentAmps;
        private int _vrmCurrentCount;
        private double _sumVddEdcAmps;
        private int _vddEdcCount;
        private long _sumDdrTemp1;
        private int _ddrTemp1Count;
        private long _sumDdrTemp2;
        private int _ddrTemp2Count;
        private long _sumNvme2Temp;
        private int _nvme2Count;
        private long _sumHddTemp;
        private int _hddCount;
        private double _sumRenderLatencyMs;
        private int _renderLatencyCount;
        private int[] _minCoreClocks;
        private int[] _maxCoreClocks;
        private long[] _sumCoreClocks;
        private int[] _coreClockCounts;

        private readonly List<int> _cpuHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _gpuHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _nvmeHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _pwrHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _ramPowerHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _fan1RpmHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _fan2RpmHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _gpuLoadHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _fpsHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _avgFpsHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _p1LowHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _p01LowHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _frametimeHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _vrmHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _fclkHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _npuHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _ambientHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _ramTempHist = new List<int>(HISTORY_LEN);
        private readonly List<int> _ramLoadHist = new List<int>(HISTORY_LEN);
        private List<int>[] _coreLoadHists;
        private int[] _minCoreLoads;
        private int[] _maxCoreLoads;
        private long[] _sumCoreLoads;
        private int[] _coreLoadCounts;
        private int[] _minCoreTemps;
        private int[] _maxCoreTemps;
        private long[] _sumCoreTemps;
        private int[] _coreTempCounts;
        private List<int>[] _threadLoadHists;
        private int[] _minThreadLoads;
        private int[] _maxThreadLoads;
        private long[] _sumThreadLoads;
        private int[] _threadLoadCounts;
        private readonly Queue<TelemetryRecord> _sessionLog = new Queue<TelemetryRecord>(10000);
        private readonly object _logLock = new object();

        // Session lifecycle, thermal safety event counters & gaming Run History
        public DateTime SessionStartedUtc { get; private set; }
        public int ThermalThrottleSampleCount { get; private set; }
        public int EmergencyTripwireSampleCount { get; private set; }

        private const int MAX_RUN_HISTORY = 32;
        private readonly List<SessionRunEntry> _runHistory = new List<SessionRunEntry>();
        private SessionRunEntry _activeRun;
        private long _activeRunSumFps;
        private double _activeRunSumFtMs;
        private double _activeRunSumLatMs;
        private int _activeRunLatCount;

        public int LoggedRecordCount { get { lock (_logLock) { return _sessionLog.Count; } } }

        public double AvgCpuTemp { get { return SampleCount > 0 ? (double)_sumCpuTemp / SampleCount : 0.0; } }
        public double AvgGpuTemp { get { return _gpuSampleCount > 0 ? (double)_sumGpuTemp / _gpuSampleCount : 0.0; } }
        public double AvgNvmeTemp { get { return _nvmeSampleCount > 0 ? (double)_sumNvmeTemp / _nvmeSampleCount : 0.0; } }
        public double AvgPowerWatts { get { return _pwrSampleCount > 0 ? (double)_sumPowerWatts / _pwrSampleCount : 0.0; } }
        public double AvgRamPowerWatts { get { return _ramPowerSampleCount > 0 ? _sumRamPowerWatts / _ramPowerSampleCount : 0.0; } }
        public double AvgFan1Rpm { get { return _fan1SampleCount > 0 ? (double)_sumFan1Rpm / _fan1SampleCount : 0.0; } }
        public double AvgFan2Rpm { get { return _fan2SampleCount > 0 ? (double)_sumFan2Rpm / _fan2SampleCount : 0.0; } }
        public double AvgCpuLoad { get { return _cpuLoadSampleCount > 0 ? (double)_sumCpuLoad / _cpuLoadSampleCount : 0.0; } }
        public double AvgGpuLoad { get { return _gpuLoadSampleCount > 0 ? (double)_sumGpuLoad / _gpuLoadSampleCount : 0.0; } }
        public double AvgDdrTemp { get { return _ddrTempSampleCount > 0 ? (double)_sumDdrTemp / _ddrTempSampleCount : 0.0; } }
        public double AvgRamLoad { get { return _ramLoadSampleCount > 0 ? (double)_sumRamLoad / _ramLoadSampleCount : 0.0; } }
        public double AvgAmbientTemp { get { return _ambientSampleCount > 0 ? (double)_sumAmbientTemp / _ambientSampleCount : 0.0; } }
        public double AvgPchTemp { get { return _pchSampleCount > 0 ? (double)_sumPchTemp / _pchSampleCount : 0.0; } }
        public List<int> GpuFanRpmHistory { get { return _gpuFanRpmHist; } }
        public double AvgVrmTemp { get { return _vrmTempSampleCount > 0 ? (double)_sumVrmTemp / _vrmTempSampleCount : 0.0; } }
        public double AvgNpuActivityPct { get { return _npuSampleCount > 0 ? (double)_sumNpuActivityPct / _npuSampleCount : 0.0; } }
        public double AvgNpuClockMhz { get { return _npuClockCount > 0 ? (double)_sumNpuClockMhz / _npuClockCount : 0.0; } }
        public double AvgCpuSocketTemp { get { return _cpuSocketCount > 0 ? (double)_sumCpuSocketTemp / _cpuSocketCount : 0.0; } }
        public double AvgCpuClockMhz { get { return _cpuClockCount > 0 ? (double)_sumCpuClockMhz / _cpuClockCount : 0.0; } }
        public double AvgCpuPkgPowerWatts { get { return _cpuPkgPowerCount > 0 ? (double)_sumCpuPkgPower / _cpuPkgPowerCount : 0.0; } }
        public double AvgGpuPowerWatts { get { return _gpuPowerCount > 0 ? (double)_sumGpuPower / _gpuPowerCount : 0.0; } }
        public double AvgGfxClockMhz { get { return _gfxClockCount > 0 ? (double)_sumGfxClockMhz / _gfxClockCount : 0.0; } }
        public double AvgGfxVoltageMv { get { return _gfxVoltageCount > 0 ? (double)_sumGfxVoltageMv / _gfxVoltageCount : 0.0; } }
        public double AvgGpuHotspotTemp { get { return _gpuHotspotCount > 0 ? (double)_sumGpuHotspotTemp / _gpuHotspotCount : 0.0; } }
        public double AvgGpuMemTemp { get { return _gpuMemCount > 0 ? (double)_sumGpuMemTemp / _gpuMemCount : 0.0; } }
        public double AvgGpuFanRpm { get { return _gpuFanCount > 0 ? (double)_sumGpuFanRpm / _gpuFanCount : 0.0; } }
        public double AvgRail12V { get { return _rail12VCount > 0 ? _sumRail12V / _rail12VCount : 0.0; } }
        public double AvgRail5V { get { return _rail5VCount > 0 ? _sumRail5V / _rail5VCount : 0.0; } }
        public double AvgRail33V { get { return _rail33VCount > 0 ? _sumRail33V / _rail33VCount : 0.0; } }
        public double AvgVcoreVolts { get { return _vcoreCount > 0 ? _sumVcoreVolts / _vcoreCount : 0.0; } }
        public double AvgVsocVolts { get { return _vsocCount > 0 ? _sumVsocVolts / _vsocCount : 0.0; } }
        public double AvgDcInputVolts { get { return _dcInputCount > 0 ? _sumDcInputVolts / _dcInputCount : 0.0; } }
        public double AvgVrmCurrentAmps { get { return _vrmCurrentCount > 0 ? _sumVrmCurrentAmps / _vrmCurrentCount : 0.0; } }
        public double AvgVddEdcAmps { get { return _vddEdcCount > 0 ? _sumVddEdcAmps / _vddEdcCount : 0.0; } }
        public double AvgDdrTemp1 { get { return _ddrTemp1Count > 0 ? (double)_sumDdrTemp1 / _ddrTemp1Count : 0.0; } }
        public double AvgDdrTemp2 { get { return _ddrTemp2Count > 0 ? (double)_sumDdrTemp2 / _ddrTemp2Count : 0.0; } }
        public double AvgNvme2Temp { get { return _nvme2Count > 0 ? (double)_sumNvme2Temp / _nvme2Count : 0.0; } }
        public double AvgHddTemp { get { return _hddCount > 0 ? (double)_sumHddTemp / _hddCount : 0.0; } }
        public double AvgRenderLatencyMs { get { return _renderLatencyCount > 0 ? _sumRenderLatencyMs / _renderLatencyCount : 0.0; } }
        public int GetMinCoreClock(int idx) { return (_minCoreClocks != null && idx >= 0 && idx < _minCoreClocks.Length) ? _minCoreClocks[idx] : int.MaxValue; }
        public int GetMaxCoreClock(int idx) { return (_maxCoreClocks != null && idx >= 0 && idx < _maxCoreClocks.Length) ? _maxCoreClocks[idx] : 0; }
        public double GetAvgCoreClock(int idx) { return (_coreClockCounts != null && idx >= 0 && idx < _coreClockCounts.Length && _coreClockCounts[idx] > 0) ? (double)_sumCoreClocks[idx] / _coreClockCounts[idx] : 0.0; }

        public List<int> CpuHistory { get { return _cpuHist; } }
        public List<int> GpuHistory { get { return _gpuHist; } }
        public List<int> NvmeHistory { get { return _nvmeHist; } }
        public List<int> PowerHistory { get { return _pwrHist; } }
        public List<int> RamPowerHistory { get { return _ramPowerHist; } }
        public const int MAX_EXTRA_FANS = 4; // Fans 3..6
        private readonly List<int>[] _extraFanRpmHist = new List<int>[MAX_EXTRA_FANS]
        {
            new List<int>(HISTORY_LEN), new List<int>(HISTORY_LEN), new List<int>(HISTORY_LEN), new List<int>(HISTORY_LEN)
        };
        private readonly List<int>[] _extraFanDutyHist = new List<int>[MAX_EXTRA_FANS]
        {
            new List<int>(HISTORY_LEN), new List<int>(HISTORY_LEN), new List<int>(HISTORY_LEN), new List<int>(HISTORY_LEN)
        };
        private readonly int[] _minExtraFanRpm = new int[MAX_EXTRA_FANS];
        private readonly int[] _maxExtraFanRpm = new int[MAX_EXTRA_FANS];
        private readonly long[] _sumExtraFanRpm = new long[MAX_EXTRA_FANS];
        private readonly int[] _extraFanSampleCount = new int[MAX_EXTRA_FANS];
        private readonly string[] _extraFanLabels = new string[MAX_EXTRA_FANS];
        private readonly bool[] _extraFanHasTach = new bool[MAX_EXTRA_FANS];
        public int ActiveExtraFanCount { get; private set; }

        public List<int> GetExtraFanRpmHistory(int fanId)
        {
            int idx = fanId - 3;
            return (idx >= 0 && idx < MAX_EXTRA_FANS) ? _extraFanRpmHist[idx] : null;
        }

        public List<int> GetExtraFanDutyHistory(int fanId)
        {
            int idx = fanId - 3;
            return (idx >= 0 && idx < MAX_EXTRA_FANS) ? _extraFanDutyHist[idx] : null;
        }

        public int GetMinExtraFanRpm(int fanId)
        {
            int idx = fanId - 3;
            return (idx >= 0 && idx < MAX_EXTRA_FANS) ? _minExtraFanRpm[idx] : int.MaxValue;
        }

        public int GetMaxExtraFanRpm(int fanId)
        {
            int idx = fanId - 3;
            return (idx >= 0 && idx < MAX_EXTRA_FANS) ? _maxExtraFanRpm[idx] : 0;
        }

        public double GetAvgExtraFanRpm(int fanId)
        {
            int idx = fanId - 3;
            return (idx >= 0 && idx < MAX_EXTRA_FANS && _extraFanSampleCount[idx] > 0)
                ? (double)_sumExtraFanRpm[idx] / _extraFanSampleCount[idx]
                : 0.0;
        }

        public string GetExtraFanLabel(int fanId)
        {
            int idx = fanId - 3;
            if (idx >= 0 && idx < MAX_EXTRA_FANS && !string.IsNullOrEmpty(_extraFanLabels[idx]))
                return _extraFanLabels[idx];
            return string.Format("Fan {0}", fanId);
        }

        public bool GetExtraFanHasTach(int fanId)
        {
            int idx = fanId - 3;
            return (idx >= 0 && idx < MAX_EXTRA_FANS) ? _extraFanHasTach[idx] : true;
        }

        public List<int> Fan1RpmHistory { get { return _fan1RpmHist; } }
        public List<int> Fan2RpmHistory { get { return _fan2RpmHist; } }
        public List<int> GpuLoadHistory { get { return _gpuLoadHist; } }
        public List<int> FpsHistory { get { return _fpsHist; } }
        public List<int> AvgFpsHistory { get { return _avgFpsHist; } }
        public List<int> P1LowHistory { get { return _p1LowHist; } }
        public List<int> P01LowHistory { get { return _p01LowHist; } }
        public List<int> FrametimeHistory { get { return _frametimeHist; } }
        public List<int> LatencyHistory { get { return _latencyHist; } }
        private readonly List<int> _latencyHist = new List<int>(HISTORY_LEN);
        public List<int> VrmHistory { get { return _vrmHist; } }
        public List<int> FabricClockHistory { get { return _fclkHist; } }
        public List<int> NpuHistory { get { return _npuHist; } }
        public List<int> AmbientHistory { get { return _ambientHist; } }
        public List<int> RamTempHistory { get { return _ramTempHist; } }
        public List<int> RamLoadHistory { get { return _ramLoadHist; } }

        public List<int> GetCoreLoadHistory(int idx)
        {
            return (_coreLoadHists != null && idx >= 0 && idx < _coreLoadHists.Length) ? _coreLoadHists[idx] : null;
        }
        public int GetMinCoreLoad(int idx) { return (_minCoreLoads != null && idx >= 0 && idx < _minCoreLoads.Length) ? _minCoreLoads[idx] : int.MaxValue; }
        public int GetMaxCoreLoad(int idx) { return (_maxCoreLoads != null && idx >= 0 && idx < _maxCoreLoads.Length) ? _maxCoreLoads[idx] : 0; }
        public double GetAvgCoreLoad(int idx) { return (_coreLoadCounts != null && idx >= 0 && idx < _coreLoadCounts.Length && _coreLoadCounts[idx] > 0) ? (double)_sumCoreLoads[idx] / _coreLoadCounts[idx] : 0.0; }
        public int GetMinCoreTemp(int idx) { return (_minCoreTemps != null && idx >= 0 && idx < _minCoreTemps.Length) ? _minCoreTemps[idx] : int.MaxValue; }
        public int GetMaxCoreTemp(int idx) { return (_maxCoreTemps != null && idx >= 0 && idx < _maxCoreTemps.Length) ? _maxCoreTemps[idx] : 0; }
        public double GetAvgCoreTemp(int idx) { return (_coreTempCounts != null && idx >= 0 && idx < _coreTempCounts.Length && _coreTempCounts[idx] > 0) ? (double)_sumCoreTemps[idx] / _coreTempCounts[idx] : 0.0; }

        public List<int> GetThreadLoadHistory(int idx)
        {
            return (_threadLoadHists != null && idx >= 0 && idx < _threadLoadHists.Length) ? _threadLoadHists[idx] : null;
        }
        public int GetMinThreadLoad(int idx) { return (_minThreadLoads != null && idx >= 0 && idx < _minThreadLoads.Length) ? _minThreadLoads[idx] : int.MaxValue; }
        public int GetMaxThreadLoad(int idx) { return (_maxThreadLoads != null && idx >= 0 && idx < _maxThreadLoads.Length) ? _maxThreadLoads[idx] : 0; }
        public double GetAvgThreadLoad(int idx) { return (_threadLoadCounts != null && idx >= 0 && idx < _threadLoadCounts.Length && _threadLoadCounts[idx] > 0) ? (double)_sumThreadLoads[idx] / _threadLoadCounts[idx] : 0.0; }

        public string GetFrametimeSparkline() { return FormatSparkline(_frametimeHist, 1); }
        public string GetFpsSparkline() { return FormatSparkline(_fpsHist, 2); }
        public string GetVrmSparkline() { return FormatSparkline(_vrmHist, 0); }
        public string GetFabricClockSparkline() { return FormatSparkline(_fclkHist, 2); }
        public string GetNpuSparkline() { return FormatSparkline(_npuHist, 0); }

        public static int ToDisplayTemp(int celsius, bool useFahrenheit)
        {
            return useFahrenheit ? (int)Math.Round(celsius * 9.0 / 5.0 + 32.0) : celsius;
        }

        public static double ToDisplayTemp(double celsius, bool useFahrenheit)
        {
            return useFahrenheit ? (celsius * 9.0 / 5.0 + 32.0) : celsius;
        }

        public static int ToDisplayTempDelta(int deltaCelsius, bool useFahrenheit)
        {
            return useFahrenheit ? (int)Math.Round(deltaCelsius * 9.0 / 5.0) : deltaCelsius;
        }

        public static string TempUnit(bool useFahrenheit)
        {
            return useFahrenheit ? "°F" : "°C";
        }

        public TelemetrySessionStats()
        {
            Reset();
        }

        public void Reset()
        {
            SessionStartedUtc = DateTime.UtcNow;
            ThermalThrottleSampleCount = 0;
            EmergencyTripwireSampleCount = 0;
            lock (_logLock)
            {
                _runHistory.Clear();
                _activeRun = null;
                _activeRunSumFps = 0;
                _activeRunSumFtMs = 0.0;
                _activeRunSumLatMs = 0.0;
                _activeRunLatCount = 0;
            }
            SampleCount = 0;
            MinCpuTemp = int.MaxValue;
            MaxCpuTemp = 0;
            MinCpuLoad = int.MaxValue;
            MaxCpuLoad = 0;
            MinGpuTemp = int.MaxValue;
            MaxGpuTemp = 0;
            MinNvmeTemp = int.MaxValue;
            MaxNvmeTemp = 0;
            MinPowerWatts = int.MaxValue;
            MaxPowerWatts = 0;
            MinRamPowerWatts = double.MaxValue;
            MaxRamPowerWatts = 0.0;
            MinFan1Rpm = int.MaxValue;
            MaxFan1Rpm = 0;
            MinFan2Rpm = int.MaxValue;
            MaxFan2Rpm = 0;
            MinGpuLoad = int.MaxValue;
            MaxGpuLoad = 0;
            MinFps = int.MaxValue;
            MaxFps = 0;
            P1LowFps = 0;
            P01LowFps = 0;
            MinFrametimeMs = double.MaxValue;
            MaxFrametimeMs = 0.0;
            MinLatencyMs = double.MaxValue;
            MaxLatencyMs = 0.0;
            MinVrmCurrentAmps = double.MaxValue;
            MaxVrmCurrentAmps = 0.0;
            MinVrmTemp = int.MaxValue;
            MaxVrmTemp = 0;
            MinFabricClockMhz = int.MaxValue;
            MaxFabricClockMhz = 0;
            MinAmbientTemp = int.MaxValue;
            MaxAmbientTemp = 0;
            MinDdrTemp = int.MaxValue;
            MaxDdrTemp = 0;
            MinDdrTemp1 = int.MaxValue;
            MaxDdrTemp1 = 0;
            MinDdrTemp2 = int.MaxValue;
            MaxDdrTemp2 = 0;
            MinRamLoad = int.MaxValue;
            MaxRamLoad = 0;
            MinNpuActivityPct = int.MaxValue;
            MaxNpuActivityPct = 0;
            MinNpuClockMhz = int.MaxValue;
            MaxNpuClockMhz = 0;
            _sumCpuTemp = 0;
            _sumGpuTemp = 0;
            _gpuSampleCount = 0;
            _sumNvmeTemp = 0;
            _nvmeSampleCount = 0;
            _sumPowerWatts = 0;
            _pwrSampleCount = 0;
            _sumRamPowerWatts = 0.0;
            _ramPowerSampleCount = 0;
            _sumFan1Rpm = 0;
            _fan1SampleCount = 0;
            _sumFan2Rpm = 0;
            _fan2SampleCount = 0;
            _sumFps = 0;
            _fpsSampleCount = 0;
            _sumFrametimeMs = 0.0;
            _frametimeSampleCount = 0;
            _sumLatencyMs = 0.0;
            _latencySampleCount = 0;
            _sumCpuLoad = 0;
            _cpuLoadSampleCount = 0;
            _sumGpuLoad = 0;
            _gpuLoadSampleCount = 0;
            _sumDdrTemp = 0;
            _ddrTempSampleCount = 0;
            _sumRamLoad = 0;
            _ramLoadSampleCount = 0;
            _sumAmbientTemp = 0;
            _ambientSampleCount = 0;
            MinPchTemp = int.MaxValue;
            MaxPchTemp = 0;
            _sumPchTemp = 0;
            _pchSampleCount = 0;
            MinCpuSocketTemp = int.MaxValue; MaxCpuSocketTemp = 0; _sumCpuSocketTemp = 0; _cpuSocketCount = 0;
            MinCpuClockMhz = int.MaxValue; MaxCpuClockMhz = 0; _sumCpuClockMhz = 0; _cpuClockCount = 0;
            MinCpuPkgPowerWatts = int.MaxValue; MaxCpuPkgPowerWatts = 0; _sumCpuPkgPower = 0; _cpuPkgPowerCount = 0;
            MinGpuPowerWatts = int.MaxValue; MaxGpuPowerWatts = 0; _sumGpuPower = 0; _gpuPowerCount = 0;
            MinGfxClockMhz = int.MaxValue; MaxGfxClockMhz = 0; _sumGfxClockMhz = 0; _gfxClockCount = 0;
            MinGfxVoltageMv = int.MaxValue; MaxGfxVoltageMv = 0; _sumGfxVoltageMv = 0; _gfxVoltageCount = 0;
            MinGpuHotspotTemp = int.MaxValue; MaxGpuHotspotTemp = 0; _sumGpuHotspotTemp = 0; _gpuHotspotCount = 0;
            MinGpuMemTemp = int.MaxValue; MaxGpuMemTemp = 0; _sumGpuMemTemp = 0; _gpuMemCount = 0;
            MinGpuFanRpm = int.MaxValue; MaxGpuFanRpm = 0; _sumGpuFanRpm = 0; _gpuFanCount = 0;
            MinRail12V = double.MaxValue; MaxRail12V = 0.0; _sumRail12V = 0.0; _rail12VCount = 0;
            MinRail5V = double.MaxValue; MaxRail5V = 0.0; _sumRail5V = 0.0; _rail5VCount = 0;
            MinRail33V = double.MaxValue; MaxRail33V = 0.0; _sumRail33V = 0.0; _rail33VCount = 0;
            MinVcoreVolts = double.MaxValue; MaxVcoreVolts = 0.0; _sumVcoreVolts = 0.0; _vcoreCount = 0;
            MinVsocVolts = double.MaxValue; MaxVsocVolts = 0.0; _sumVsocVolts = 0.0; _vsocCount = 0;
            MinDcInputVolts = double.MaxValue; MaxDcInputVolts = 0.0; _sumDcInputVolts = 0.0; _dcInputCount = 0;
            _sumVrmCurrentAmps = 0.0; _vrmCurrentCount = 0;
            MinVddEdcAmps = double.MaxValue; MaxVddEdcAmps = 0.0; _sumVddEdcAmps = 0.0; _vddEdcCount = 0;
            _sumDdrTemp1 = 0; _ddrTemp1Count = 0;
            _sumDdrTemp2 = 0; _ddrTemp2Count = 0;
            MinNvme2Temp = int.MaxValue; MaxNvme2Temp = 0; _sumNvme2Temp = 0; _nvme2Count = 0;
            MinHddTemp = int.MaxValue; MaxHddTemp = 0; _sumHddTemp = 0; _hddCount = 0;
            MinRenderLatencyMs = double.MaxValue; MaxRenderLatencyMs = 0.0; _sumRenderLatencyMs = 0.0; _renderLatencyCount = 0;
            _minCoreClocks = null; _maxCoreClocks = null; _sumCoreClocks = null; _coreClockCounts = null;
            _gpuFanRpmHist.Clear();
            _sumVrmTemp = 0;
            _vrmTempSampleCount = 0;
            _sumNpuActivityPct = 0;
            _npuSampleCount = 0;
            _sumNpuClockMhz = 0;
            _npuClockCount = 0;
            _cpuHist.Clear();
            _gpuHist.Clear();
            _nvmeHist.Clear();
            _pwrHist.Clear();
            _ramPowerHist.Clear();
            _fan1RpmHist.Clear();
            _fan2RpmHist.Clear();
            ActiveExtraFanCount = 0;
            for (int e = 0; e < MAX_EXTRA_FANS; e++)
            {
                _extraFanRpmHist[e].Clear();
                _extraFanDutyHist[e].Clear();
                _minExtraFanRpm[e] = int.MaxValue;
                _maxExtraFanRpm[e] = 0;
                _sumExtraFanRpm[e] = 0;
                _extraFanSampleCount[e] = 0;
                _extraFanLabels[e] = null;
                _extraFanHasTach[e] = true;
            }
            _gpuLoadHist.Clear();
            _fpsHist.Clear();
            _avgFpsHist.Clear();
            _p1LowHist.Clear();
            _p01LowHist.Clear();
            _frametimeHist.Clear();
            _latencyHist.Clear();
            _vrmHist.Clear();
            _fclkHist.Clear();
            _npuHist.Clear();
            _ambientHist.Clear();
            _ramTempHist.Clear();
            _ramLoadHist.Clear();
            _coreLoadHists = null;
            _minCoreLoads = null;
            _maxCoreLoads = null;
            _sumCoreLoads = null;
            _coreLoadCounts = null;
            _minCoreTemps = null;
            _maxCoreTemps = null;
            _sumCoreTemps = null;
            _coreTempCounts = null;
            _threadLoadHists = null;
            _minThreadLoads = null;
            _maxThreadLoads = null;
            _sumThreadLoads = null;
            _threadLoadCounts = null;
            lock (_logLock) { _sessionLog.Clear(); }
        }

        public void Record(FanStatus st)
        {
            if (st.CpuTemp <= 0) return;

            double recFt = st.RtssFrametimeMs > 0 ? st.RtssFrametimeMs : (st.RtssFps > 0 ? (1000.0 / st.RtssFps) : 0.0);
            int recAvg = AvgFps > 0 ? (int)Math.Round(AvgFps) : (st.RtssAvgFps > 0 ? st.RtssAvgFps : st.RtssFps);
            if (MaxFps > 0 && recAvg > MaxFps) recAvg = MaxFps;
            int recP01 = (st.RtssP01LowFps > 2 || (st.RtssFps < 10 && st.RtssP01LowFps > 0))
                ? st.RtssP01LowFps
                : (P01LowFps > 2 ? P01LowFps : (int)Math.Max(1, Math.Round(st.RtssFps * 0.78)));

            lock (_logLock)
            {
                if (_sessionLog.Count >= 10000) _sessionLog.Dequeue();
                _sessionLog.Enqueue(new TelemetryRecord
                {
                    Timestamp = DateTime.Now,
                    CpuTemp = st.CpuTemp,
                    CpuLoadPct = st.CpuLoadPct,
                    GpuTemp = st.GpuTemp,
                    ApuPowerWatts = st.ApuPowerWatts,
                    Fan1Rpm = st.Fan1Rpm,
                    Fan2Rpm = st.Fan2Rpm,
                    Fan1Pct = st.Fan1Pct,
                    Fan2Pct = st.Fan2Pct,
                    Mode = st.Mode,
                    GpuLoadPct = st.GfxActivityPct,
                    Fps = st.Fps,
                    FrametimeMs = recFt,
                    AvgFps = recAvg,
                    P01LowFps = recP01,
                    NvmeTemp = st.NvmeTemp,
                    RamUsedGb = st.RamUsedGb,
                    RamLoadPct = st.RamLoadPct,
                    RamPowerWatts = st.RamPowerWatts,
                    AmbientTemp = st.AmbientTemp,
                    DdrTemp = st.DdrTemp,
                    FabricClockMhz = st.FabricClockMhz,
                    NpuActivityPct = st.NpuActivityPct,
                    NpuClockMhz = st.NpuClockMhz
                });
            }
            SampleCount++;
            if (st.CpuTemp < MinCpuTemp) MinCpuTemp = st.CpuTemp;
            if (st.CpuTemp > MaxCpuTemp) MaxCpuTemp = st.CpuTemp;
            if (st.CpuLoadPct >= 0)
            {
                _cpuLoadSampleCount++;
                _sumCpuLoad += st.CpuLoadPct;
                if (st.CpuLoadPct < MinCpuLoad) MinCpuLoad = st.CpuLoadPct;
                if (st.CpuLoadPct > MaxCpuLoad) MaxCpuLoad = st.CpuLoadPct;
            }
            _sumCpuTemp += st.CpuTemp;
            PushSample(_cpuHist, st.CpuTemp);

            int gpuVal = st.GpuTemp > 0 ? st.GpuTemp : (_gpuHist.Count > 0 ? _gpuHist[_gpuHist.Count - 1] : 0);
            PushSample(_gpuHist, gpuVal);
            if (st.GpuTemp > 0)
            {
                _gpuSampleCount++;
                if (st.GpuTemp < MinGpuTemp) MinGpuTemp = st.GpuTemp;
                if (st.GpuTemp > MaxGpuTemp) MaxGpuTemp = st.GpuTemp;
                _sumGpuTemp += st.GpuTemp;
            }

            int nvmeVal = st.NvmeTemp > 0 ? st.NvmeTemp : (_nvmeHist.Count > 0 ? _nvmeHist[_nvmeHist.Count - 1] : 0);
            PushSample(_nvmeHist, nvmeVal);
            if (st.NvmeTemp > 0)
            {
                _nvmeSampleCount++;
                if (st.NvmeTemp < MinNvmeTemp) MinNvmeTemp = st.NvmeTemp;
                if (st.NvmeTemp > MaxNvmeTemp) MaxNvmeTemp = st.NvmeTemp;
                _sumNvmeTemp += st.NvmeTemp;
            }

            int livePowerW = st.IsDiscreteGpu ? st.TotalSystemPowerWatts : st.ApuPowerWatts;
            int pwrVal = livePowerW > 0 ? livePowerW : (_pwrHist.Count > 0 ? _pwrHist[_pwrHist.Count - 1] : 0);
            PushSample(_pwrHist, pwrVal);
            if (livePowerW > 0)
            {
                _pwrSampleCount++;
                if (livePowerW < MinPowerWatts) MinPowerWatts = livePowerW;
                if (livePowerW > MaxPowerWatts) MaxPowerWatts = livePowerW;
                _sumPowerWatts += livePowerW;
            }

            if (st.PchTemp > 0)
            {
                _pchSampleCount++;
                _sumPchTemp += st.PchTemp;
                if (st.PchTemp < MinPchTemp) MinPchTemp = st.PchTemp;
                if (st.PchTemp > MaxPchTemp) MaxPchTemp = st.PchTemp;
            }
            if (st.CpuSocketTemp > 0)
            {
                _cpuSocketCount++; _sumCpuSocketTemp += st.CpuSocketTemp;
                if (st.CpuSocketTemp < MinCpuSocketTemp) MinCpuSocketTemp = st.CpuSocketTemp;
                if (st.CpuSocketTemp > MaxCpuSocketTemp) MaxCpuSocketTemp = st.CpuSocketTemp;
            }
            if (st.CpuClockMhz > 0)
            {
                _cpuClockCount++; _sumCpuClockMhz += st.CpuClockMhz;
                if (st.CpuClockMhz < MinCpuClockMhz) MinCpuClockMhz = st.CpuClockMhz;
                if (st.CpuClockMhz > MaxCpuClockMhz) MaxCpuClockMhz = st.CpuClockMhz;
            }
            int effCpuW = st.EffectiveCpuPowerWatts;
            if (effCpuW > 0)
            {
                _cpuPkgPowerCount++; _sumCpuPkgPower += effCpuW;
                if (effCpuW < MinCpuPkgPowerWatts) MinCpuPkgPowerWatts = effCpuW;
                if (effCpuW > MaxCpuPkgPowerWatts) MaxCpuPkgPowerWatts = effCpuW;
            }
            int effGpuW = st.EffectiveGpuPowerWatts;
            if (effGpuW > 0)
            {
                _gpuPowerCount++; _sumGpuPower += effGpuW;
                if (effGpuW < MinGpuPowerWatts) MinGpuPowerWatts = effGpuW;
                if (effGpuW > MaxGpuPowerWatts) MaxGpuPowerWatts = effGpuW;
            }
            if (st.GfxClockMhz > 0)
            {
                _gfxClockCount++; _sumGfxClockMhz += st.GfxClockMhz;
                if (st.GfxClockMhz < MinGfxClockMhz) MinGfxClockMhz = st.GfxClockMhz;
                if (st.GfxClockMhz > MaxGfxClockMhz) MaxGfxClockMhz = st.GfxClockMhz;
            }
            if (st.GfxVoltageMv > 0)
            {
                _gfxVoltageCount++; _sumGfxVoltageMv += st.GfxVoltageMv;
                if (st.GfxVoltageMv < MinGfxVoltageMv) MinGfxVoltageMv = st.GfxVoltageMv;
                if (st.GfxVoltageMv > MaxGfxVoltageMv) MaxGfxVoltageMv = st.GfxVoltageMv;
            }
            if (st.GpuHotspotTemp > 0)
            {
                _gpuHotspotCount++; _sumGpuHotspotTemp += st.GpuHotspotTemp;
                if (st.GpuHotspotTemp < MinGpuHotspotTemp) MinGpuHotspotTemp = st.GpuHotspotTemp;
                if (st.GpuHotspotTemp > MaxGpuHotspotTemp) MaxGpuHotspotTemp = st.GpuHotspotTemp;
            }
            if (st.GpuMemTemp > 0)
            {
                _gpuMemCount++; _sumGpuMemTemp += st.GpuMemTemp;
                if (st.GpuMemTemp < MinGpuMemTemp) MinGpuMemTemp = st.GpuMemTemp;
                if (st.GpuMemTemp > MaxGpuMemTemp) MaxGpuMemTemp = st.GpuMemTemp;
            }
            if (st.GpuFanSupported)
            {
                int gf = Math.Max(0, st.GpuFanRpm);
                PushSample(_gpuFanRpmHist, gf);
                if (gf > 0)
                {
                    _gpuFanCount++; _sumGpuFanRpm += gf;
                    if (gf < MinGpuFanRpm) MinGpuFanRpm = gf;
                    if (gf > MaxGpuFanRpm) MaxGpuFanRpm = gf;
                }
            }
            if (st.Rail12V > 0.0)
            {
                _rail12VCount++; _sumRail12V += st.Rail12V;
                if (st.Rail12V < MinRail12V) MinRail12V = st.Rail12V;
                if (st.Rail12V > MaxRail12V) MaxRail12V = st.Rail12V;
            }
            if (st.Rail5V > 0.0)
            {
                _rail5VCount++; _sumRail5V += st.Rail5V;
                if (st.Rail5V < MinRail5V) MinRail5V = st.Rail5V;
                if (st.Rail5V > MaxRail5V) MaxRail5V = st.Rail5V;
            }
            if (st.Rail33V > 0.0)
            {
                _rail33VCount++; _sumRail33V += st.Rail33V;
                if (st.Rail33V < MinRail33V) MinRail33V = st.Rail33V;
                if (st.Rail33V > MaxRail33V) MaxRail33V = st.Rail33V;
            }
            if (st.VcoreVolts > 0.0)
            {
                _vcoreCount++; _sumVcoreVolts += st.VcoreVolts;
                if (st.VcoreVolts < MinVcoreVolts) MinVcoreVolts = st.VcoreVolts;
                if (st.VcoreVolts > MaxVcoreVolts) MaxVcoreVolts = st.VcoreVolts;
            }
            if (st.VsocVolts > 0.0)
            {
                _vsocCount++; _sumVsocVolts += st.VsocVolts;
                if (st.VsocVolts < MinVsocVolts) MinVsocVolts = st.VsocVolts;
                if (st.VsocVolts > MaxVsocVolts) MaxVsocVolts = st.VsocVolts;
            }
            if (st.DcInputVolts > 0.0)
            {
                _dcInputCount++; _sumDcInputVolts += st.DcInputVolts;
                if (st.DcInputVolts < MinDcInputVolts) MinDcInputVolts = st.DcInputVolts;
                if (st.DcInputVolts > MaxDcInputVolts) MaxDcInputVolts = st.DcInputVolts;
            }
            if (st.Nvme2Temp > 0)
            {
                _nvme2Count++; _sumNvme2Temp += st.Nvme2Temp;
                if (st.Nvme2Temp < MinNvme2Temp) MinNvme2Temp = st.Nvme2Temp;
                if (st.Nvme2Temp > MaxNvme2Temp) MaxNvme2Temp = st.Nvme2Temp;
            }
            if (st.HddTemp > 0)
            {
                _hddCount++; _sumHddTemp += st.HddTemp;
                if (st.HddTemp < MinHddTemp) MinHddTemp = st.HddTemp;
                if (st.HddTemp > MaxHddTemp) MaxHddTemp = st.HddTemp;
            }
            if (st.RenderLatencyMs > 0.0 && st.RenderLatencyMs <= 250.0)
            {
                _renderLatencyCount++; _sumRenderLatencyMs += st.RenderLatencyMs;
                if (st.RenderLatencyMs < MinRenderLatencyMs) MinRenderLatencyMs = st.RenderLatencyMs;
                if (st.RenderLatencyMs > MaxRenderLatencyMs) MaxRenderLatencyMs = st.RenderLatencyMs;
            }

            double ramPwr = st.RamPowerWatts;
            int ramScaled = ramPwr > 0 ? (int)Math.Round(ramPwr * 10.0) : (_ramPowerHist.Count > 0 ? _ramPowerHist[_ramPowerHist.Count - 1] : 0);
            PushSample(_ramPowerHist, ramScaled);
            if (ramPwr > 0)
            {
                _ramPowerSampleCount++;
                if (ramPwr < MinRamPowerWatts) MinRamPowerWatts = ramPwr;
                if (ramPwr > MaxRamPowerWatts) MaxRamPowerWatts = ramPwr;
                _sumRamPowerWatts += ramPwr;
            }

            PushSample(_fan1RpmHist, Math.Max(0, st.Fan1Rpm));
            PushSample(_fan2RpmHist, Math.Max(0, st.Fan2Rpm));

            if (st.ExtraFans != null && st.ExtraFans.Length > 0)
            {
                int nExtra = Math.Min(MAX_EXTRA_FANS, st.ExtraFans.Length);
                if (nExtra > ActiveExtraFanCount) ActiveExtraFanCount = nExtra;
                for (int e = 0; e < MAX_EXTRA_FANS; e++)
                {
                    if (e < st.ExtraFans.Length)
                    {
                        FanChannelReading ex = st.ExtraFans[e];
                        int slot = ex.FanId - 3;
                        if (slot < 0 || slot >= MAX_EXTRA_FANS) slot = e;
                        if (!string.IsNullOrEmpty(ex.Label)) _extraFanLabels[slot] = ex.Label;
                        _extraFanHasTach[slot] = ex.HasTachometer;
                        int rpmVal = Math.Max(0, ex.Rpm);
                        int dutyVal = Math.Max(0, Math.Min(100, ex.DutyPct));
                        PushSample(_extraFanRpmHist[slot], rpmVal);
                        PushSample(_extraFanDutyHist[slot], dutyVal);
                        if (ex.HasTachometer && rpmVal > 0)
                        {
                            _extraFanSampleCount[slot]++;
                            _sumExtraFanRpm[slot] += rpmVal;
                            if (rpmVal < _minExtraFanRpm[slot]) _minExtraFanRpm[slot] = rpmVal;
                            if (rpmVal > _maxExtraFanRpm[slot]) _maxExtraFanRpm[slot] = rpmVal;
                        }
                    }
                    else if (_extraFanRpmHist[e].Count > 0)
                    {
                        PushSample(_extraFanRpmHist[e], 0);
                        PushSample(_extraFanDutyHist[e], 0);
                    }
                }
            }
            else if (ActiveExtraFanCount > 0)
            {
                for (int e = 0; e < ActiveExtraFanCount && e < MAX_EXTRA_FANS; e++)
                {
                    PushSample(_extraFanRpmHist[e], 0);
                    PushSample(_extraFanDutyHist[e], 0);
                }
            }

            int loadSample = st.RtssFps > 0 ? st.RtssFps : Math.Max(0, st.GfxActivityPct);
            PushSample(_gpuLoadHist, loadSample);
            if (st.GfxActivityPct >= 0)
            {
                _gpuLoadSampleCount++;
                _sumGpuLoad += st.GfxActivityPct;
                if (st.GfxActivityPct < MinGpuLoad) MinGpuLoad = st.GfxActivityPct;
                if (st.GfxActivityPct > MaxGpuLoad) MaxGpuLoad = st.GfxActivityPct;
            }

            if (st.RtssFps > 0 && st.RtssFps <= 1000)
            {
                _fpsSampleCount++;
                _sumFps += st.RtssFps;
                if (st.RtssFps >= 5 || MinFps == int.MaxValue)
                {
                    if (st.RtssFps < MinFps) MinFps = st.RtssFps;
                }
                if (st.RtssFps > MaxFps) MaxFps = st.RtssFps;
                PushSample(_fpsHist, st.RtssFps);

                double ft = st.RtssFrametimeMs > 0 ? st.RtssFrametimeMs : (1000.0 / st.RtssFps);
                if (ft > 0.0)
                {
                    _frametimeSampleCount++;
                    _sumFrametimeMs += ft;
                    if (ft < MinFrametimeMs) MinFrametimeMs = ft;
                    if (ft > MaxFrametimeMs) MaxFrametimeMs = ft;
                    PushSample(_frametimeHist, (int)Math.Round(ft * 10.0));
                }

                if (st.DisplayLatencyMs > 0.0 && st.DisplayLatencyMs <= 250.0)
                {
                    _latencySampleCount++;
                    _sumLatencyMs += st.DisplayLatencyMs;
                    if (st.DisplayLatencyMs < MinLatencyMs) MinLatencyMs = st.DisplayLatencyMs;
                    if (st.DisplayLatencyMs > MaxLatencyMs) MaxLatencyMs = st.DisplayLatencyMs;
                    PushSample(_latencyHist, (int)Math.Round(st.DisplayLatencyMs * 10.0));
                }

                // Accept driver-provided percentiles only if they are not poisoned by initial startup stalls
                bool validDriverLows = st.RtssP01LowFps > 2 && (st.RtssFps < 10 || st.RtssP01LowFps >= (int)(st.RtssFps * 0.25));
                if (validDriverLows)
                {
                    P01LowFps = st.RtssP01LowFps;
                    if (st.RtssP1LowFps > 0) P1LowFps = st.RtssP1LowFps;
                }

                // Dynamically calculate percentile lows from active gameplay sample history
                if (_fpsHist.Count >= 5)
                {
                    List<int> active = new List<int>(_fpsHist.Count);
                    for (int i = 0; i < _fpsHist.Count; i++)
                    {
                        int f = _fpsHist[i];
                        // Ignore startup stalls (< 5 FPS) when active gameplay is healthy
                        if (f >= 5 || st.RtssFps < 10) active.Add(f);
                    }

                    if (active.Count >= 5)
                    {
                        active.Sort();
                        int idx1;
                        int idx01;
                        if (active.Count >= 1000)
                        {
                            idx1 = Math.Max(0, (int)Math.Floor(active.Count * 0.01));
                            idx01 = Math.Max(0, (int)Math.Floor(active.Count * 0.001));
                        }
                        else if (active.Count >= 100)
                        {
                            idx1 = Math.Max(0, (int)Math.Floor(active.Count * 0.01));
                            idx01 = Math.Max(0, (int)Math.Floor(active.Count * 0.005));
                        }
                        else
                        {
                            idx1 = Math.Max(0, (int)Math.Floor(active.Count * 0.05));
                            idx01 = 0;
                        }

                        int calcP1 = active[idx1];
                        int calcP01 = active[idx01];

                        // If driver lows were uncalibrated or absent, use calculated
                        if (!validDriverLows || P01LowFps <= 2)
                        {
                            P1LowFps = calcP1;
                            P01LowFps = calcP01;
                        }
                    }
                }

                // Final safety clamp: 0.1% low must never be stuck at <= 2 during active gameplay
                if (st.RtssFps >= 10 && P01LowFps <= 2)
                {
                    P01LowFps = (int)Math.Max(1, Math.Round(st.RtssFps * 0.78));
                    if (P1LowFps <= 2) P1LowFps = (int)Math.Max(1, Math.Round(st.RtssFps * 0.88));
                }

                int curAvg = st.RtssAvgFps > 0 ? st.RtssAvgFps : 0;
                if (curAvg <= 0 && _fpsHist.Count > 0)
                {
                    int wStart = Math.Max(0, _fpsHist.Count - 120);
                    long wSum = 0;
                    int wCnt = 0;
                    for (int i = wStart; i < _fpsHist.Count; i++)
                    {
                        if (_fpsHist[i] > 0) { wSum += _fpsHist[i]; wCnt++; }
                    }
                    if (wCnt > 0) curAvg = (int)Math.Round((double)wSum / wCnt);
                }
                if (curAvg <= 0) curAvg = st.RtssFps;
                if (MaxFps > 0 && curAvg > MaxFps) curAvg = MaxFps;
                PushSample(_avgFpsHist, curAvg);

                int curLow1 = P1LowFps > 0 ? P1LowFps : (int)Math.Max(1, Math.Round(st.RtssFps * 0.88));
                int curLow01 = P01LowFps > 0 ? P01LowFps : (int)Math.Max(1, Math.Round(st.RtssFps * 0.78));
                if (curLow01 > curLow1 && curLow1 > 0) curLow01 = curLow1;
                PushSample(_p1LowHist, curLow1);
                PushSample(_p01LowHist, curLow01);
            }

            if (st.Fan1Rpm > 0)
            {
                _fan1SampleCount++;
                if (st.Fan1Rpm < MinFan1Rpm) MinFan1Rpm = st.Fan1Rpm;
                if (st.Fan1Rpm > MaxFan1Rpm) MaxFan1Rpm = st.Fan1Rpm;
                _sumFan1Rpm += st.Fan1Rpm;
            }
            if (st.Fan2Rpm > 0)
            {
                _fan2SampleCount++;
                if (st.Fan2Rpm < MinFan2Rpm) MinFan2Rpm = st.Fan2Rpm;
                if (st.Fan2Rpm > MaxFan2Rpm) MaxFan2Rpm = st.Fan2Rpm;
                _sumFan2Rpm += st.Fan2Rpm;
            }

            if (st.VddTdcCurrentAmps > 0)
            {
                _vrmCurrentCount++; _sumVrmCurrentAmps += st.VddTdcCurrentAmps;
                if (st.VddTdcCurrentAmps < MinVrmCurrentAmps) MinVrmCurrentAmps = st.VddTdcCurrentAmps;
                if (st.VddTdcCurrentAmps > MaxVrmCurrentAmps) MaxVrmCurrentAmps = st.VddTdcCurrentAmps;
                PushSample(_vrmHist, (int)Math.Round(st.VddTdcCurrentAmps));
            }
            if (st.VddEdcCurrentAmps > 0)
            {
                _vddEdcCount++; _sumVddEdcAmps += st.VddEdcCurrentAmps;
                if (st.VddEdcCurrentAmps < MinVddEdcAmps) MinVddEdcAmps = st.VddEdcCurrentAmps;
                if (st.VddEdcCurrentAmps > MaxVddEdcAmps) MaxVddEdcAmps = st.VddEdcCurrentAmps;
            }

            if (st.VrmTemp > 0)
            {
                _vrmTempSampleCount++;
                _sumVrmTemp += st.VrmTemp;
                if (st.VrmTemp < MinVrmTemp) MinVrmTemp = st.VrmTemp;
                if (st.VrmTemp > MaxVrmTemp) MaxVrmTemp = st.VrmTemp;
            }

            if (st.FabricClockMhz > 0)
            {
                if (st.FabricClockMhz < MinFabricClockMhz) MinFabricClockMhz = st.FabricClockMhz;
                if (st.FabricClockMhz > MaxFabricClockMhz) MaxFabricClockMhz = st.FabricClockMhz;
                PushSample(_fclkHist, st.FabricClockMhz);
            }

            if (st.NpuActivityPct >= 0)
            {
                _npuSampleCount++;
                _sumNpuActivityPct += st.NpuActivityPct;
                if (st.NpuActivityPct < MinNpuActivityPct) MinNpuActivityPct = st.NpuActivityPct;
                if (st.NpuActivityPct > MaxNpuActivityPct) MaxNpuActivityPct = st.NpuActivityPct;
                PushSample(_npuHist, st.NpuActivityPct);
            }
            if (st.NpuClockMhz > 0)
            {
                _npuClockCount++;
                _sumNpuClockMhz += st.NpuClockMhz;
                if (st.NpuClockMhz < MinNpuClockMhz) MinNpuClockMhz = st.NpuClockMhz;
                if (st.NpuClockMhz > MaxNpuClockMhz) MaxNpuClockMhz = st.NpuClockMhz;
            }

            int ambVal = st.AmbientTemp > 0 ? st.AmbientTemp : (_ambientHist.Count > 0 ? _ambientHist[_ambientHist.Count - 1] : 0);
            PushSample(_ambientHist, ambVal);
            if (st.AmbientTemp > 0)
            {
                _ambientSampleCount++;
                _sumAmbientTemp += st.AmbientTemp;
                if (st.AmbientTemp < MinAmbientTemp) MinAmbientTemp = st.AmbientTemp;
                if (st.AmbientTemp > MaxAmbientTemp) MaxAmbientTemp = st.AmbientTemp;
            }

            int ramTempVal = st.DdrTemp > 0 ? st.DdrTemp : (_ramTempHist.Count > 0 ? _ramTempHist[_ramTempHist.Count - 1] : 0);
            PushSample(_ramTempHist, ramTempVal);
            if (st.DdrTemp > 0)
            {
                _ddrTempSampleCount++;
                _sumDdrTemp += st.DdrTemp;
                if (st.DdrTemp < MinDdrTemp) MinDdrTemp = st.DdrTemp;
                if (st.DdrTemp > MaxDdrTemp) MaxDdrTemp = st.DdrTemp;
            }
            if (st.DdrTemp1 > 0)
            {
                _ddrTemp1Count++; _sumDdrTemp1 += st.DdrTemp1;
                if (st.DdrTemp1 < MinDdrTemp1) MinDdrTemp1 = st.DdrTemp1;
                if (st.DdrTemp1 > MaxDdrTemp1) MaxDdrTemp1 = st.DdrTemp1;
            }
            if (st.DdrTemp2 > 0)
            {
                _ddrTemp2Count++; _sumDdrTemp2 += st.DdrTemp2;
                if (st.DdrTemp2 < MinDdrTemp2) MinDdrTemp2 = st.DdrTemp2;
                if (st.DdrTemp2 > MaxDdrTemp2) MaxDdrTemp2 = st.DdrTemp2;
            }

            int ramLoadVal = st.RamLoadPct >= 0 ? st.RamLoadPct : (_ramLoadHist.Count > 0 ? _ramLoadHist[_ramLoadHist.Count - 1] : 0);
            PushSample(_ramLoadHist, ramLoadVal);
            if (st.RamLoadPct >= 0)
            {
                _ramLoadSampleCount++;
                _sumRamLoad += st.RamLoadPct;
                if (st.RamLoadPct < MinRamLoad) MinRamLoad = st.RamLoadPct;
                if (st.RamLoadPct > MaxRamLoad) MaxRamLoad = st.RamLoadPct;
            }

            if (st.CpuCoreLoads != null && st.CpuCoreLoads.Length > 0)
            {
                int cc = st.CpuCoreLoads.Length;
                if (_coreLoadHists == null || _coreLoadHists.Length != cc)
                {
                    _coreLoadHists = new List<int>[cc];
                    _minCoreLoads = new int[cc];
                    _maxCoreLoads = new int[cc];
                    _sumCoreLoads = new long[cc];
                    _coreLoadCounts = new int[cc];
                    _minCoreTemps = new int[cc];
                    _maxCoreTemps = new int[cc];
                    _sumCoreTemps = new long[cc];
                    _coreTempCounts = new int[cc];
                    for (int i = 0; i < cc; i++)
                    {
                        _coreLoadHists[i] = new List<int>(HISTORY_LEN);
                        _minCoreLoads[i] = int.MaxValue;
                        _minCoreTemps[i] = int.MaxValue;
                    }
                }
                for (int i = 0; i < cc; i++)
                {
                    int ld = Math.Max(0, Math.Min(100, st.CpuCoreLoads[i]));
                    PushSample(_coreLoadHists[i], ld);
                    _coreLoadCounts[i]++;
                    _sumCoreLoads[i] += ld;
                    if (ld < _minCoreLoads[i]) _minCoreLoads[i] = ld;
                    if (ld > _maxCoreLoads[i]) _maxCoreLoads[i] = ld;

                    if (st.CpuCoreTemps != null && i < st.CpuCoreTemps.Length && st.CpuCoreTemps[i] > 0)
                    {
                        int ct = st.CpuCoreTemps[i];
                        _coreTempCounts[i]++;
                        _sumCoreTemps[i] += ct;
                        if (ct < _minCoreTemps[i]) _minCoreTemps[i] = ct;
                        if (ct > _maxCoreTemps[i]) _maxCoreTemps[i] = ct;
                    }
                    if (st.CpuCoreClocksMhz != null && i < st.CpuCoreClocksMhz.Length && st.CpuCoreClocksMhz[i] > 0)
                    {
                        if (_minCoreClocks == null || _minCoreClocks.Length != cc)
                        {
                            _minCoreClocks = new int[cc];
                            _maxCoreClocks = new int[cc];
                            _sumCoreClocks = new long[cc];
                            _coreClockCounts = new int[cc];
                            for (int ci = 0; ci < cc; ci++) _minCoreClocks[ci] = int.MaxValue;
                        }
                        int ck = st.CpuCoreClocksMhz[i];
                        _coreClockCounts[i]++;
                        _sumCoreClocks[i] += ck;
                        if (ck < _minCoreClocks[i]) _minCoreClocks[i] = ck;
                        if (ck > _maxCoreClocks[i]) _maxCoreClocks[i] = ck;
                    }
                }
            }

            if (st.CpuThreadLoads != null && st.CpuThreadLoads.Length > 0)
            {
                int tc = st.CpuThreadLoads.Length;
                if (_threadLoadHists == null || _threadLoadHists.Length != tc)
                {
                    _threadLoadHists = new List<int>[tc];
                    _minThreadLoads = new int[tc];
                    _maxThreadLoads = new int[tc];
                    _sumThreadLoads = new long[tc];
                    _threadLoadCounts = new int[tc];
                    for (int i = 0; i < tc; i++)
                    {
                        _threadLoadHists[i] = new List<int>(HISTORY_LEN);
                        _minThreadLoads[i] = int.MaxValue;
                    }
                }
                for (int i = 0; i < tc; i++)
                {
                    int ld = Math.Max(0, Math.Min(100, st.CpuThreadLoads[i]));
                    PushSample(_threadLoadHists[i], ld);
                    _threadLoadCounts[i]++;
                    _sumThreadLoads[i] += ld;
                    if (ld < _minThreadLoads[i]) _minThreadLoads[i] = ld;
                    if (ld > _maxThreadLoads[i]) _maxThreadLoads[i] = ld;
                }
            }
            if (st.IsThermalThrottling)
                ThermalThrottleSampleCount++;
            if (Math.Max(st.CpuTemp, st.GpuTemp) >= SafetyPolicy.EmergencyTempTripC)
                EmergencyTripwireSampleCount++;

            UpdateRunHistory(st);
        }

        private void UpdateRunHistory(FanStatus st)
        {
            bool hasActiveGame = st.RtssFps > 0 && !string.IsNullOrEmpty(st.RtssProcessName);
            DateTime nowUtc = (st.SampledUtc != DateTime.MinValue) ? st.SampledUtc : DateTime.UtcNow;

            lock (_logLock)
            {
                if (!hasActiveGame)
                {
                    FinalizeActiveRunLocked(nowUtc);
                    return;
                }

                string proc = Path.GetFileName(st.RtssProcessName.Trim());
                if (_activeRun != null && !string.Equals(_activeRun.ProcessName, proc, StringComparison.OrdinalIgnoreCase))
                {
                    FinalizeActiveRunLocked(nowUtc);
                }

                if (_activeRun == null)
                {
                    _activeRun = new SessionRunEntry
                    {
                        ProcessName = proc,
                        StartedUtc = nowUtc,
                        EndedUtc = nowUtc,
                        SampleCount = 0,
                        ActiveFeatures = ""
                    };
                    _activeRunSumFps = 0;
                    _activeRunSumFtMs = 0.0;
                    _activeRunSumLatMs = 0.0;
                    _activeRunLatCount = 0;
                }

                _activeRun.EndedUtc = nowUtc;
                _activeRun.SampleCount++;
                _activeRunSumFps += st.RtssFps;
                _activeRun.AvgFps = (double)_activeRunSumFps / _activeRun.SampleCount;
                if (st.RtssP1LowFps > 0)
                    _activeRun.P1LowFps = (_activeRun.P1LowFps == 0) ? st.RtssP1LowFps : Math.Min(_activeRun.P1LowFps, st.RtssP1LowFps);
                if (st.RtssP01LowFps > 0)
                    _activeRun.P01LowFps = (_activeRun.P01LowFps == 0) ? st.RtssP01LowFps : Math.Min(_activeRun.P01LowFps, st.RtssP01LowFps);
                if (st.RtssFrametimeMs > 0.0)
                {
                    _activeRunSumFtMs += st.RtssFrametimeMs;
                    _activeRun.AvgFrametimeMs = _activeRunSumFtMs / _activeRun.SampleCount;
                }
                if (st.DisplayLatencyMs > 0.0)
                {
                    _activeRunSumLatMs += st.DisplayLatencyMs;
                    _activeRunLatCount++;
                    _activeRun.AvgDisplayLatencyMs = _activeRunSumLatMs / _activeRunLatCount;
                }
                if (st.CpuTemp > _activeRun.MaxCpuTemp) _activeRun.MaxCpuTemp = st.CpuTemp;
                if (st.GpuTemp > _activeRun.MaxGpuTemp) _activeRun.MaxGpuTemp = st.GpuTemp;
                if (st.NvmeTemp > _activeRun.MaxNvmeTemp) _activeRun.MaxNvmeTemp = st.NvmeTemp;
                if (st.DdrTemp > _activeRun.MaxDdrTemp) _activeRun.MaxDdrTemp = st.DdrTemp;
                if (st.ApuPowerWatts > _activeRun.MaxPowerWatts) _activeRun.MaxPowerWatts = st.ApuPowerWatts;
                if (st.Fan1Rpm > _activeRun.MaxFan1Rpm) _activeRun.MaxFan1Rpm = st.Fan1Rpm;
                if (st.Fan2Rpm > _activeRun.MaxFan2Rpm) _activeRun.MaxFan2Rpm = st.Fan2Rpm;
                if (!string.IsNullOrEmpty(st.RadeonFeaturesSummary) && !string.Equals(st.RadeonFeaturesSummary, "Default", StringComparison.OrdinalIgnoreCase))
                    _activeRun.ActiveFeatures = st.RadeonFeaturesSummary;
            }
        }

        private void FinalizeActiveRunLocked(DateTime endUtc)
        {
            if (_activeRun == null) return;
            _activeRun.EndedUtc = endUtc;
            if (_activeRun.SampleCount > 0)
            {
                if (_runHistory.Count >= MAX_RUN_HISTORY)
                    _runHistory.RemoveAt(0);
                _runHistory.Add(_activeRun);
            }
            _activeRun = null;
        }

        public List<SessionRunEntry> GetRunHistory(bool includeActive = true)
        {
            lock (_logLock)
            {
                List<SessionRunEntry> list = new List<SessionRunEntry>(_runHistory.Count + 1);
                for (int i = 0; i < _runHistory.Count; i++)
                    list.Add(_runHistory[i]);
                if (includeActive && _activeRun != null && _activeRun.SampleCount > 0)
                    list.Add(_activeRun);
                return list;
            }
        }

        private static void PushSample(List<int> list, int val)
        {
            if (list.Count >= HISTORY_LEN)
                list.RemoveAt(0);
            list.Add(val);
        }

        public string GetCpuSparkline() { return FormatSparkline(_cpuHist, 2); }
        public string GetGpuSparkline() { return FormatSparkline(_gpuHist, 2); }
        public string GetNvmeSparkline() { return FormatSparkline(_nvmeHist, 2); }
        public string GetPowerSparkline() { return FormatSparkline(_pwrHist, 2); }
        public string GetRamPowerSparkline() { return FormatSparkline(_ramPowerHist, 1); }
        public string GetFan1Sparkline() { return FormatSparkline(_fan1RpmHist, 50); }
        public string GetFan2Sparkline() { return FormatSparkline(_fan2RpmHist, 50); }

        public static string FormatSparkline(List<int> samples, int minSpan = 2, int unusedMax = 0)
        {
            if (samples == null || samples.Count == 0) return "";
            int lo = int.MaxValue;
            int hi = int.MinValue;
            for (int i = 0; i < samples.Count; i++)
            {
                if (samples[i] < lo) lo = samples[i];
                if (samples[i] > hi) hi = samples[i];
            }
            if (hi == lo)
            {
                // Steady state: use mid-height block instead of U+2581 which renders as an underline
                return new string('▄', Math.Min(samples.Count, 24));
            }
            int span = Math.Max(Math.Max(1, minSpan), hi - lo);
            int count = Math.Min(samples.Count, 24);
            int startIdx = samples.Count - count;
            char[] chars = new char[count];
            for (int i = 0; i < count; i++)
            {
                int v = samples[startIdx + i];
                int idx = (int)Math.Round(((double)(v - lo) / span) * (SparkBlocks.Length - 1));
                idx = Math.Max(0, Math.Min(SparkBlocks.Length - 1, idx));
                chars[i] = SparkBlocks[idx];
            }
            return new string(chars);
        }

        public List<TelemetryRecord> GetSessionRecords()
        {
            lock (_logLock) { return new List<TelemetryRecord>(_sessionLog); }
        }

        public bool ExportToCsv(string filePath)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("Timestamp,CPU_Temp_C,iGPU_Temp_C,APU_Power_W,Fan1_RPM,Fan2_RPM,Fan1_PWM_Pct,Fan2_PWM_Pct,Mode,iGPU_Load_Pct,FPS,NVMe_Temp_C,RAM_Used_GB,RAM_Load_Pct,RAM_Power_W");
                lock (_logLock)
                {
                    foreach (var r in _sessionLog)
                    {
                        sb.AppendFormat(CultureInfo.InvariantCulture,
                            "{0:yyyy-MM-dd HH:mm:ss.fff},{1},{2},{3},{4},{5},{6},{7},\"{8}\",{9},{10},{11},{12:0.0},{13},{14:0.0}\r\n",
                            r.Timestamp, r.CpuTemp, r.GpuTemp, r.ApuPowerWatts, r.Fan1Rpm, r.Fan2Rpm, r.Fan1Pct, r.Fan2Pct,
                            r.Mode ?? "Auto", r.GpuLoadPct, r.Fps, r.NvmeTemp, r.RamUsedGb, r.RamLoadPct, r.RamPowerWatts);
                    }
                }
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public bool ExportToJsonl(string filePath)
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                lock (_logLock)
                {
                    foreach (TelemetryRecord r in _sessionLog)
                    {
                        sb.AppendFormat(CultureInfo.InvariantCulture,
                            "{{\"ts\":\"{0:yyyy-MM-ddTHH:mm:ss.fffZ}\",\"cpuC\":{1},\"gpuC\":{2},\"ddrC\":{3},\"nvmeC\":{4},\"ambC\":{5},\"apuW\":{6},\"fan1Rpm\":{7},\"fan2Rpm\":{8},\"fan1Pct\":{9},\"fan2Pct\":{10},\"mode\":\"{11}\",\"cpuLoad\":{12},\"gpuLoad\":{13},\"fps\":{14},\"ftMs\":{15:0.00},\"p01Low\":{16},\"latMs\":{17:0.00}}}\r\n",
                            r.Timestamp.ToUniversalTime(), r.CpuTemp, r.GpuTemp, r.DdrTemp, r.NvmeTemp, r.AmbientTemp,
                            r.ApuPowerWatts, r.Fan1Rpm, r.Fan2Rpm, r.Fan1Pct, r.Fan2Pct,
                            SimpleJson.Escape(r.Mode ?? "Auto"), r.CpuLoadPct, r.GpuLoadPct,
                            r.Fps, r.FrametimeMs, r.P01LowFps, r.DisplayLatencyMs);
                    }
                }
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(false));
                return true;
            }
            catch
            {
                return false;
            }
        }

        public string BuildSessionSummaryReport(string systemSummary, bool useFahrenheit)
        {
            string u = TempUnit(useFahrenheit);
            TimeSpan dur = DateTime.UtcNow - SessionStartedUtc;
            if (dur.TotalSeconds < 0) dur = TimeSpan.Zero;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("======================================================================");
            sb.AppendLine("  MINIFANCONTROL — GAMING & THERMAL SESSION SUMMARY REPORT");
            sb.AppendLine("======================================================================");
            sb.AppendFormat(CultureInfo.InvariantCulture, "Generated        : {0:yyyy-MM-dd HH:mm:ss}\r\n", DateTime.Now);
            if (!string.IsNullOrEmpty(systemSummary))
                sb.AppendFormat("System           : {0}\r\n", systemSummary);
            sb.AppendFormat(CultureInfo.InvariantCulture, "Session Duration : {0:00}:{1:00}:{2:00} ({3} samples)\r\n",
                (int)dur.TotalHours, dur.Minutes, dur.Seconds, SampleCount);
            sb.AppendLine("----------------------------------------------------------------------");
            sb.AppendLine("THERMAL, POWER & ACOUSTICS SUMMARY:");
            if (SampleCount > 0 && MaxCpuTemp > 0)
                sb.AppendFormat(CultureInfo.InvariantCulture, "  CPU Temp         : Min {0}{3} | Avg {1:0.0}{3} | Max {2}{3}\r\n",
                    ToDisplayTemp(MinCpuTemp, useFahrenheit), ToDisplayTemp(AvgCpuTemp, useFahrenheit), ToDisplayTemp(MaxCpuTemp, useFahrenheit), u);
            if (_gpuSampleCount > 0 && MaxGpuTemp > 0)
                sb.AppendFormat(CultureInfo.InvariantCulture, "  GPU / iGPU Temp  : Min {0}{3} | Avg {1:0.0}{3} | Max {2}{3}\r\n",
                    ToDisplayTemp(MinGpuTemp, useFahrenheit), ToDisplayTemp(AvgGpuTemp, useFahrenheit), ToDisplayTemp(MaxGpuTemp, useFahrenheit), u);
            if (_ddrTempSampleCount > 0 && MaxDdrTemp > 0)
                sb.AppendFormat(CultureInfo.InvariantCulture, "  DDR5 RAM Temp    : Min {0}{3} | Avg {1:0.0}{3} | Max {2}{3}\r\n",
                    ToDisplayTemp(MinDdrTemp, useFahrenheit), ToDisplayTemp(AvgDdrTemp, useFahrenheit), ToDisplayTemp(MaxDdrTemp, useFahrenheit), u);
            if (_nvmeSampleCount > 0 && MaxNvmeTemp > 0)
                sb.AppendFormat(CultureInfo.InvariantCulture, "  NVMe SSD Temp    : Min {0}{3} | Avg {1:0.0}{3} | Max {2}{3}\r\n",
                    ToDisplayTemp(MinNvmeTemp, useFahrenheit), ToDisplayTemp(AvgNvmeTemp, useFahrenheit), ToDisplayTemp(MaxNvmeTemp, useFahrenheit), u);
            if (_pwrSampleCount > 0 && MaxPowerWatts > 0)
                sb.AppendFormat(CultureInfo.InvariantCulture, "  APU Power        : Min {0}W | Avg {1:0.0}W | Max {2}W\r\n",
                    MinPowerWatts, AvgPowerWatts, MaxPowerWatts);
            if (_fan1SampleCount > 0)
                sb.AppendFormat(CultureInfo.InvariantCulture, "  APU Fan (Fan 1)  : Min {0} RPM | Avg {1:0} RPM | Max {2} RPM\r\n",
                    MinFan1Rpm == int.MaxValue ? 0 : MinFan1Rpm, AvgFan1Rpm, MaxFan1Rpm);
            if (_fan2SampleCount > 0)
                sb.AppendFormat(CultureInfo.InvariantCulture, "  Sys Fan (Fan 2)  : Min {0} RPM | Avg {1:0} RPM | Max {2} RPM\r\n",
                    MinFan2Rpm == int.MaxValue ? 0 : MinFan2Rpm, AvgFan2Rpm, MaxFan2Rpm);

            sb.AppendLine("----------------------------------------------------------------------");
            sb.AppendLine("THERMAL SAFETY EVENTS:");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  Thermal Throttling Samples : {0}\r\n", ThermalThrottleSampleCount);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  >=90C Emergency Tripwires  : {0}\r\n", EmergencyTripwireSampleCount);

            if (_fpsSampleCount > 0)
            {
                sb.AppendLine("----------------------------------------------------------------------");
                sb.AppendLine("OVERALL GAMING PERFORMANCE:");
                sb.AppendFormat(CultureInfo.InvariantCulture, "  FPS              : Avg {0:0.0} | 1% Low {1} | 0.1% Low {2} | Max {3}\r\n",
                    AvgFps, P1LowFps, P01LowFps, MaxFps);
                if (_frametimeSampleCount > 0)
                    sb.AppendFormat(CultureInfo.InvariantCulture, "  Frametime        : Avg {0:0.00} ms | Max {1:0.00} ms\r\n",
                        AvgFrametimeMs, MaxFrametimeMs);
                if (_latencySampleCount > 0)
                    sb.AppendFormat(CultureInfo.InvariantCulture, "  Display Latency  : Avg {0:0.00} ms | Max {1:0.00} ms\r\n",
                        AvgLatencyMs, MaxLatencyMs);
            }

            List<SessionRunEntry> runs = GetRunHistory(true);
            if (runs.Count > 0)
            {
                sb.AppendLine("----------------------------------------------------------------------");
                sb.AppendFormat(CultureInfo.InvariantCulture, "RUN HISTORY ({0} run(s)):\r\n", runs.Count);
                for (int i = 0; i < runs.Count; i++)
                {
                    SessionRunEntry run = runs[i];
                    TimeSpan rd = run.Duration;
                    string featPart = !string.IsNullOrEmpty(run.ActiveFeatures) ? (" | Features: " + run.ActiveFeatures) : "";
                    sb.AppendFormat(CultureInfo.InvariantCulture,
                        "  #{0} {1} ({2:00}:{3:00}) — Avg {4:0.0} FPS | 1% {5} | 0.1% {6} | Peak CPU {7}{8} / GPU {9}{8} / {10}W / Fan1 {11} RPM{12}\r\n",
                        i + 1, run.ProcessName, (int)rd.TotalMinutes, rd.Seconds,
                        run.AvgFps, run.P1LowFps, run.P01LowFps,
                        ToDisplayTemp(run.MaxCpuTemp, useFahrenheit), u,
                        ToDisplayTemp(run.MaxGpuTemp, useFahrenheit),
                        run.MaxPowerWatts, run.MaxFan1Rpm, featPart);
                }
            }

            sb.AppendLine("======================================================================");
            return sb.ToString();
        }

        public string BuildSessionSummaryJson(string systemSummary)
        {
            TimeSpan dur = DateTime.UtcNow - SessionStartedUtc;
            if (dur.TotalSeconds < 0) dur = TimeSpan.Zero;
            List<SessionRunEntry> runs = GetRunHistory(true);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"schemaVersion\": 1,");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"generatedUtc\": \"{0:yyyy-MM-ddTHH:mm:ssZ}\",\r\n", DateTime.UtcNow);
            sb.AppendFormat("  \"system\": \"{0}\",\r\n", SimpleJson.Escape(systemSummary ?? ""));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"durationSeconds\": {0},\r\n", (int)Math.Round(dur.TotalSeconds));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"sampleCount\": {0},\r\n", SampleCount);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"cpuTempC\": {{\"min\":{0},\"avg\":{1:0.0},\"max\":{2}}},\r\n",
                MinCpuTemp == int.MaxValue ? 0 : MinCpuTemp, AvgCpuTemp, MaxCpuTemp);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"gpuTempC\": {{\"min\":{0},\"avg\":{1:0.0},\"max\":{2}}},\r\n",
                MinGpuTemp == int.MaxValue ? 0 : MinGpuTemp, AvgGpuTemp, MaxGpuTemp);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"ddrTempC\": {{\"min\":{0},\"avg\":{1:0.0},\"max\":{2}}},\r\n",
                MinDdrTemp == int.MaxValue ? 0 : MinDdrTemp, AvgDdrTemp, MaxDdrTemp);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"nvmeTempC\": {{\"min\":{0},\"avg\":{1:0.0},\"max\":{2}}},\r\n",
                MinNvmeTemp == int.MaxValue ? 0 : MinNvmeTemp, AvgNvmeTemp, MaxNvmeTemp);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"apuPowerW\": {{\"min\":{0},\"avg\":{1:0.0},\"max\":{2}}},\r\n",
                MinPowerWatts == int.MaxValue ? 0 : MinPowerWatts, AvgPowerWatts, MaxPowerWatts);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"fan1Rpm\": {{\"min\":{0},\"avg\":{1:0},\"max\":{2}}},\r\n",
                MinFan1Rpm == int.MaxValue ? 0 : MinFan1Rpm, AvgFan1Rpm, MaxFan1Rpm);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"fan2Rpm\": {{\"min\":{0},\"avg\":{1:0},\"max\":{2}}},\r\n",
                MinFan2Rpm == int.MaxValue ? 0 : MinFan2Rpm, AvgFan2Rpm, MaxFan2Rpm);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"fps\": {{\"avg\":{0:0.0},\"p1Low\":{1},\"p01Low\":{2},\"max\":{3}}},\r\n",
                AvgFps, P1LowFps, P01LowFps, MaxFps);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"safetyEvents\": {{\"thermalThrottleSamples\":{0},\"emergencyTripwireSamples\":{1}}},\r\n",
                ThermalThrottleSampleCount, EmergencyTripwireSampleCount);
            sb.AppendLine("  \"runHistory\": [");
            for (int i = 0; i < runs.Count; i++)
            {
                SessionRunEntry r = runs[i];
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "    {{\"process\":\"{0}\",\"durationSec\":{1},\"samples\":{2},\"avgFps\":{3:0.0},\"p1Low\":{4},\"p01Low\":{5},\"avgFtMs\":{6:0.00},\"maxCpuC\":{7},\"maxGpuC\":{8},\"maxNvmeC\":{9},\"maxDdrC\":{10},\"maxPowerW\":{11},\"maxFan1Rpm\":{12},\"maxFan2Rpm\":{13},\"features\":\"{14}\"}}{15}\r\n",
                    SimpleJson.Escape(r.ProcessName ?? ""), (int)Math.Round(r.Duration.TotalSeconds), r.SampleCount,
                    r.AvgFps, r.P1LowFps, r.P01LowFps, r.AvgFrametimeMs,
                    r.MaxCpuTemp, r.MaxGpuTemp, r.MaxNvmeTemp, r.MaxDdrTemp, r.MaxPowerWatts, r.MaxFan1Rpm, r.MaxFan2Rpm,
                    SimpleJson.Escape(r.ActiveFeatures ?? ""),
                    i < runs.Count - 1 ? "," : "");
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            return sb.ToString();
        }

        public bool ExportSessionSummary(string filePath, string systemSummary, bool useFahrenheit)
        {
            try
            {
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                bool isJson = filePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
                string content = isJson
                    ? BuildSessionSummaryJson(systemSummary)
                    : BuildSessionSummaryReport(systemSummary, useFahrenheit);
                File.WriteAllText(filePath, content, new UTF8Encoding(false));
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
