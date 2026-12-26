using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MiniFanControl
{
    public class AmdAdlGpuSensor : IDisposable
    {
        // Official AMD ADL_PMLOG_SENSORS IDs (verified from RadeonTuner / adl_defines.h)
        private const int ADL_PMLOG_CLK_GFXCLK           = 1;
        private const int ADL_PMLOG_CLK_MEMCLK           = 2;
        private const int ADL_PMLOG_CLK_SOCCLK          = 3;
        private const int ADL_PMLOG_TEMPERATURE_EDGE     = 8;
        private const int ADL_PMLOG_TEMPERATURE_MEM      = 9;
        private const int ADL_PMLOG_FAN_RPM              = 14;
        private const int ADL_PMLOG_FAN_PERCENTAGE       = 15;
        private const int ADL_PMLOG_SOC_VOLTAGE          = 16;
        private const int ADL_PMLOG_SOC_POWER            = 17;
        private const int ADL_PMLOG_SOC_CURRENT          = 18;
        private const int ADL_PMLOG_INFO_ACTIVITY_GFX    = 19;
        private const int ADL_PMLOG_GFX_VOLTAGE          = 21;
        private const int ADL_PMLOG_ASIC_POWER           = 23;
        private const int ADL_PMLOG_TEMPERATURE_HOTSPOT  = 27;
        private const int ADL_PMLOG_TEMPERATURE_GFX      = 28;
        private const int ADL_PMLOG_TEMPERATURE_SOC      = 29;
        private const int ADL_PMLOG_GFX_POWER            = 30;
        private const int ADL_PMLOG_GFX_CURRENT          = 31;
        private const int ADL_PMLOG_TEMPERATURE_CPU      = 32;
        private const int ADL_PMLOG_CPU_POWER            = 33;
        private const int ADL_PMLOG_CLK_CPUCLK           = 34;
        private const int ADL_PMLOG_SMART_POWERSHIFT_CPU = 38;
        private const int ADL_PMLOG_CLK_FCLK             = 44;
        private const int ADL_PMLOG_SSPAIRED_ASICPOWER   = 46;
        private const int ADL_PMLOG_SSTOTAL_POWERLIMIT   = 47;
        private const int ADL_PMLOG_SSAPU_POWERLIMIT     = 48;
        private const int ADL_PMLOG_CLK_NPUCLK           = 71;
        private const int ADL_PMLOG_NPU_BUSY_AVG         = 72;
        private const int ADL_PMLOG_BOARD_POWER          = 73;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr ADL_Main_Memory_Alloc_Delegate(int size);

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLPMLogDataOutput
        {
            public int size;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256 * 2)]
            public int[] sensors;
        }

        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL2_Main_Control_Create(ADL_Main_Memory_Alloc_Delegate callback, int iEnumConnectedAdapters, out IntPtr context);

        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL2_Main_Control_Destroy(IntPtr context);

        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context, out int numAdapters);

        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ADL2_New_QueryPMLogData_Get(IntPtr context, int iAdapterIndex, out ADLPMLogDataOutput output);

        private readonly ADL_Main_Memory_Alloc_Delegate _allocDelegate;
        private IntPtr _context = IntPtr.Zero;
        private int _numAdapters = 0;
        private int _preferredAdapterIndex = -1;
        private bool _initAttempted = false;
        private static bool? _cachedNpuHardwarePresent = null;
        private static string _cachedNpuHardwareName = null;

        private static void EnsureNpuHardwareDetected()
        {
            if (_cachedNpuHardwarePresent.HasValue) return;
            bool found = false;
            string name = "";
            try
            {
                using (RegistryKey pci = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\PCI", false))
                {
                    if (pci != null)
                    {
                        foreach (string sub in pci.GetSubKeyNames())
                        {
                            // AMD XDNA 2 (Strix Point / Strix Halo / Krackan Point: 17F0/17F8)
                            if (sub.StartsWith("VEN_1022&DEV_17F0", StringComparison.OrdinalIgnoreCase) ||
                                sub.StartsWith("VEN_1022&DEV_17F8", StringComparison.OrdinalIgnoreCase))
                            {
                                found = true;
                                name = "AMD XDNA 2 NPU";
                                break;
                            }
                            // AMD XDNA 1 (Phoenix / Hawk Point: 1502/1508)
                            if (sub.StartsWith("VEN_1022&DEV_1502", StringComparison.OrdinalIgnoreCase) ||
                                sub.StartsWith("VEN_1022&DEV_1508", StringComparison.OrdinalIgnoreCase))
                            {
                                found = true;
                                name = "AMD XDNA NPU";
                                break;
                            }
                        }
                    }
                }
            }
            catch { }
            _cachedNpuHardwarePresent = found;
            _cachedNpuHardwareName = name;
        }

        public static bool HasNpuHardware
        {
            get
            {
                EnsureNpuHardwareDetected();
                return _cachedNpuHardwarePresent.Value;
            }
        }

        public static string NpuHardwareName
        {
            get
            {
                EnsureNpuHardwareDetected();
                return _cachedNpuHardwareName ?? "";
            }
        }

        public AmdAdlGpuSensor()
        {
            _allocDelegate = new ADL_Main_Memory_Alloc_Delegate(AllocCallback);
        }

        private static IntPtr AllocCallback(int size)
        {
            return Marshal.AllocHGlobal(size);
        }

        private void EnsureInitialized()
        {
            if (_initAttempted)
                return;
            _initAttempted = true;

            try
            {
                if (ADL2_Main_Control_Create(_allocDelegate, 1, out _context) == 0 && _context != IntPtr.Zero)
                {
                    ADL2_Adapter_NumberOfAdapters_Get(_context, out _numAdapters);
                }
            }
            catch
            {
                _context = IntPtr.Zero;
                _numAdapters = 0;
            }
        }

        private static int ReadSensorVal(int[] sensors, int id, int minVal, int maxVal)
        {
            int val;
            return TryReadSensorVal(sensors, id, minVal, maxVal, out val) ? val : 0;
        }

        private static bool TryReadSensorVal(int[] sensors, int id, int minVal, int maxVal, out int value)
        {
            value = 0;
            if (sensors == null || id < 0 || (id * 2 + 1) >= sensors.Length)
                return false;
            int supported = sensors[id * 2];
            int val = sensors[id * 2 + 1];
            if (supported != 0 && val >= minVal && val <= maxVal)
            {
                value = val;
                return true;
            }
            return false;
        }

        public void ReadTelemetry(out int igpuTemp, out int apuPowerWatts)
        {
            int cpuT, cpuP, gfxP, socP, pwrLim, cpuClk, gfxClk, gfxAct, gfxVolt, memClk, hotspot, npuClk, npuAct;
            string src;
            ReadTelemetryDetailed(out igpuTemp, out cpuT, out apuPowerWatts, out cpuP, out gfxP, out socP,
                out pwrLim, out cpuClk, out gfxClk, out gfxAct, out gfxVolt, out src,
                out memClk, out hotspot, out npuClk, out npuAct);
        }

        public void ReadTelemetryDetailed(
            out int igpuTemp,
            out int adlCpuTemp,
            out int apuPowerWatts,
            out int cpuPowerWatts,
            out int gfxPowerWatts,
            out int socPowerWatts,
            out int apuPowerLimitWatts,
            out int cpuClockMhz,
            out int gfxClockMhz,
            out int gfxActivityPct,
            out int gfxVoltageMv,
            out string powerSource)
        {
            int memClk, hotspot, npuClk, npuAct;
            ReadTelemetryDetailed(out igpuTemp, out adlCpuTemp, out apuPowerWatts, out cpuPowerWatts, out gfxPowerWatts, out socPowerWatts,
                out apuPowerLimitWatts, out cpuClockMhz, out gfxClockMhz, out gfxActivityPct, out gfxVoltageMv, out powerSource,
                out memClk, out hotspot, out npuClk, out npuAct);
        }

        public void ReadTelemetryDetailed(
            out int igpuTemp,
            out int adlCpuTemp,
            out int apuPowerWatts,
            out int cpuPowerWatts,
            out int gfxPowerWatts,
            out int socPowerWatts,
            out int apuPowerLimitWatts,
            out int cpuClockMhz,
            out int gfxClockMhz,
            out int gfxActivityPct,
            out int gfxVoltageMv,
            out string powerSource,
            out int memClockMhz,
            out int gpuHotspotTemp,
            out int npuClockMhz,
            out int npuActivityPct)
        {
            int fclk, gfxCurr, socCurr;
            ReadTelemetryDetailed(out igpuTemp, out adlCpuTemp, out apuPowerWatts, out cpuPowerWatts, out gfxPowerWatts, out socPowerWatts,
                out apuPowerLimitWatts, out cpuClockMhz, out gfxClockMhz, out gfxActivityPct, out gfxVoltageMv, out powerSource,
                out memClockMhz, out gpuHotspotTemp, out npuClockMhz, out npuActivityPct, out fclk, out gfxCurr, out socCurr);
        }

        public void ReadTelemetryDetailed(
            out int igpuTemp,
            out int adlCpuTemp,
            out int apuPowerWatts,
            out int cpuPowerWatts,
            out int gfxPowerWatts,
            out int socPowerWatts,
            out int apuPowerLimitWatts,
            out int cpuClockMhz,
            out int gfxClockMhz,
            out int gfxActivityPct,
            out int gfxVoltageMv,
            out string powerSource,
            out int memClockMhz,
            out int gpuHotspotTemp,
            out int npuClockMhz,
            out int npuActivityPct,
            out int fclkMhz,
            out int gfxCurrentAmps,
            out int socCurrentAmps)
        {
            int gpuMemTemp, gpuFanRpm, gpuFanPct;
            bool gpuFanSupported;
            ReadTelemetryDetailed(out igpuTemp, out adlCpuTemp, out apuPowerWatts, out cpuPowerWatts, out gfxPowerWatts, out socPowerWatts,
                out apuPowerLimitWatts, out cpuClockMhz, out gfxClockMhz, out gfxActivityPct, out gfxVoltageMv, out powerSource,
                out memClockMhz, out gpuHotspotTemp, out npuClockMhz, out npuActivityPct, out fclkMhz, out gfxCurrentAmps, out socCurrentAmps,
                out gpuMemTemp, out gpuFanRpm, out gpuFanPct, out gpuFanSupported);
        }

        public void ReadTelemetryDetailed(
            out int igpuTemp,
            out int adlCpuTemp,
            out int apuPowerWatts,
            out int cpuPowerWatts,
            out int gfxPowerWatts,
            out int socPowerWatts,
            out int apuPowerLimitWatts,
            out int cpuClockMhz,
            out int gfxClockMhz,
            out int gfxActivityPct,
            out int gfxVoltageMv,
            out string powerSource,
            out int memClockMhz,
            out int gpuHotspotTemp,
            out int npuClockMhz,
            out int npuActivityPct,
            out int fclkMhz,
            out int gfxCurrentAmps,
            out int socCurrentAmps,
            out int gpuMemTemp,
            out int gpuFanRpm,
            out int gpuFanPct,
            out bool gpuFanSupported)
        {
            igpuTemp = 0;
            adlCpuTemp = 0;
            apuPowerWatts = 0;
            cpuPowerWatts = 0;
            gfxPowerWatts = 0;
            socPowerWatts = 0;
            apuPowerLimitWatts = 0;
            cpuClockMhz = 0;
            gfxClockMhz = 0;
            gfxActivityPct = -1;
            gfxVoltageMv = 0;
            memClockMhz = 0;
            gpuHotspotTemp = 0;
            npuClockMhz = 0;
            npuActivityPct = -1;
            fclkMhz = 0;
            gfxCurrentAmps = 0;
            socCurrentAmps = 0;
            gpuMemTemp = 0;
            gpuFanRpm = 0;
            gpuFanPct = -1;
            gpuFanSupported = false;
            powerSource = "";
            EnsureInitialized();
            if (_context == IntPtr.Zero || _numAdapters <= 0)
                return;

            try
            {
                for (int pass = 0; pass < _numAdapters; pass++)
                {
                    int i = (_preferredAdapterIndex >= 0 && _preferredAdapterIndex < _numAdapters)
                        ? ((pass == 0) ? _preferredAdapterIndex : (pass <= _preferredAdapterIndex ? pass - 1 : pass))
                        : pass;
                    ADLPMLogDataOutput pm;
                    if (ADL2_New_QueryPMLogData_Get(_context, i, out pm) == 0 && pm.sensors != null)
                    {
                        foreach (int sensorId in new[] { ADL_PMLOG_TEMPERATURE_GFX, ADL_PMLOG_TEMPERATURE_SOC, ADL_PMLOG_TEMPERATURE_EDGE })
                        {
                            int t = ReadSensorVal(pm.sensors, sensorId, 1, 140);
                            if (t > 0)
                            {
                                igpuTemp = t;
                                break;
                            }
                        }

                        gpuHotspotTemp = ReadSensorVal(pm.sensors, ADL_PMLOG_TEMPERATURE_HOTSPOT, 1, 140);
                        gpuMemTemp = ReadSensorVal(pm.sensors, ADL_PMLOG_TEMPERATURE_MEM, 1, 130);
                        int fanRpmVal;
                        if (TryReadSensorVal(pm.sensors, ADL_PMLOG_FAN_RPM, 0, 7000, out fanRpmVal))
                        {
                            gpuFanRpm = fanRpmVal;
                            gpuFanSupported = true;
                        }
                        int fanPctVal;
                        if (TryReadSensorVal(pm.sensors, ADL_PMLOG_FAN_PERCENTAGE, 0, 100, out fanPctVal))
                        {
                            gpuFanPct = fanPctVal;
                            gpuFanSupported = true;
                        }
                        adlCpuTemp = ReadSensorVal(pm.sensors, ADL_PMLOG_TEMPERATURE_CPU, 1, 140);
                        cpuPowerWatts = ReadSensorVal(pm.sensors, ADL_PMLOG_CPU_POWER, 1, 350);
                        gfxPowerWatts = ReadSensorVal(pm.sensors, ADL_PMLOG_GFX_POWER, 1, 650);
                        socPowerWatts = ReadSensorVal(pm.sensors, ADL_PMLOG_SOC_POWER, 1, 120);
                        apuPowerLimitWatts = ReadSensorVal(pm.sensors, ADL_PMLOG_SSAPU_POWERLIMIT, 10, 650);
                        if (apuPowerLimitWatts == 0)
                            apuPowerLimitWatts = ReadSensorVal(pm.sensors, ADL_PMLOG_SSTOTAL_POWERLIMIT, 10, 650);

                        cpuClockMhz = ReadSensorVal(pm.sensors, ADL_PMLOG_CLK_CPUCLK, 100, 7000);
                        gfxClockMhz = ReadSensorVal(pm.sensors, ADL_PMLOG_CLK_GFXCLK, 50, 4500);
                        gfxActivityPct = ReadSensorVal(pm.sensors, ADL_PMLOG_INFO_ACTIVITY_GFX, 0, 100);
                        gfxVoltageMv = ReadSensorVal(pm.sensors, ADL_PMLOG_GFX_VOLTAGE, 200, 2000);
                        memClockMhz = ReadSensorVal(pm.sensors, ADL_PMLOG_CLK_MEMCLK, 100, 6000);
                        npuClockMhz = ReadSensorVal(pm.sensors, ADL_PMLOG_CLK_NPUCLK, 50, 4500);
                        npuActivityPct = (HasNpuHardware || npuClockMhz > 0)
                            ? ReadSensorVal(pm.sensors, ADL_PMLOG_NPU_BUSY_AVG, 0, 100)
                            : -1;

                        // Tier 3: Silicon Currents and Fabric Clock
                        fclkMhz = ReadSensorVal(pm.sensors, ADL_PMLOG_CLK_FCLK, 100, 3600);
                        gfxCurrentAmps = ReadSensorVal(pm.sensors, ADL_PMLOG_GFX_CURRENT, 0, 400);
                        socCurrentAmps = ReadSensorVal(pm.sensors, ADL_PMLOG_SOC_CURRENT, 0, 150);

                        // 1. Check SmartShift Paired APU Power / Board Power / ASIC Power first
                        foreach (int pwrId in new[] { ADL_PMLOG_SSPAIRED_ASICPOWER, ADL_PMLOG_BOARD_POWER, ADL_PMLOG_ASIC_POWER })
                        {
                            int p = ReadSensorVal(pm.sensors, pwrId, 1, 650);
                            if (p > 0)
                            {
                                apuPowerWatts = p;
                                powerSource = "AMD ADL2 SmartShift / Board Power Sensor (atiadlxx.dll)";
                                break;
                            }
                        }

                        // 2. Otherwise sum live SVI2 rails (CPU + GFX + SoC)
                        int railSum = cpuPowerWatts + gfxPowerWatts + socPowerWatts;
                        if (apuPowerWatts == 0 && railSum > 0 && railSum <= 650)
                        {
                            apuPowerWatts = railSum;
                            powerSource = "AMD ADL2 SVI2 Rail Sum (PMLOG_CPU + GFX + SOC)";
                        }

                        if (igpuTemp > 0 || apuPowerWatts > 0 || gfxPowerWatts > 0)
                        {
                            _preferredAdapterIndex = i;
                            return;
                        }
                    }
                }
            }
            catch
            {
            }
        }

        public int ReadIgpuTemperature()
        {
            int t, p;
            ReadTelemetry(out t, out p);
            return t;
        }

        public void Dispose()
        {
            if (_context != IntPtr.Zero)
            {
                try
                {
                    ADL2_Main_Control_Destroy(_context);
                }
                catch { }
                _context = IntPtr.Zero;
            }
        }
    }

}
