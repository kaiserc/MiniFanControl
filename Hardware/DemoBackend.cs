using System;

namespace MiniFanControl
{
    public class DemoBackend : IHardwareBackend
    {
        private int _modeCode = 0;
        private int _fan1Pct = 0;
        private int _fan2Pct = 0;
        private int _fan1Manual = 0;
        private int _fan2Manual = 0;
        private readonly int[] _extraFanPct = new int[7];
        private readonly int[] _extraFanManual = new int[7];
        private int _simulatedFanCount = 2;
        private int _cpuTemp = 48;
        private int _gpuTemp = 42;
        private readonly Random _rng = new Random();

        public bool FailWrites { get; set; }

        public int SimulatedFanCount
        {
            get { return _simulatedFanCount; }
            set { _simulatedFanCount = Math.Max(2, Math.Min(6, value)); }
        }

        public string SimulatedLayoutName
        {
            get
            {
                if (_simulatedFanCount == 3) return "3-Fan NAS (AOOSTAR WTR MAX Sim)";
                if (_simulatedFanCount == 4) return "4-Fan NAS (Minisforum N5 Sim)";
                if (_simulatedFanCount == 5) return "5-Fan NAS Workstation (Sim)";
                if (_simulatedFanCount >= 6) return "6-Fan NAS Workstation (Sim)";
                return "2-Fan Mini PC (Standard)";
            }
        }

        public FanChannelDescriptor[] GetSimulatedFanChannels()
        {
            FanChannelDescriptor[] list = new FanChannelDescriptor[_simulatedFanCount];
            list[0] = new FanChannelDescriptor
            {
                FanId = 1,
                Label = "APU Fan",
                Role = FanChannelRole.Apu,
                ThermalSource = FanThermalSource.CpuGpu,
                HasTachometer = true,
                IsWritable = true,
                SuperIoChannel = 1
            };
            list[1] = new FanChannelDescriptor
            {
                FanId = 2,
                Label = "Sys Fan",
                Role = FanChannelRole.System,
                ThermalSource = FanThermalSource.RamAndNvme,
                HasTachometer = true,
                IsWritable = true,
                SuperIoChannel = 2
            };
            if (_simulatedFanCount >= 3)
            {
                list[2] = new FanChannelDescriptor
                {
                    FanId = 3,
                    Label = "HDD Bay",
                    Role = FanChannelRole.HddBay,
                    ThermalSource = FanThermalSource.StorageMax,
                    HasTachometer = true,
                    IsWritable = true,
                    SuperIoChannel = 3
                };
            }
            if (_simulatedFanCount >= 4)
            {
                list[3] = new FanChannelDescriptor
                {
                    FanId = 4,
                    Label = "PCIe Fan",
                    Role = FanChannelRole.Pcie,
                    ThermalSource = FanThermalSource.ChassisAmbient,
                    HasTachometer = false, // Minisforum N5-style PWM-only PCIe blower
                    IsWritable = true,
                    SuperIoChannel = 4
                };
            }
            if (_simulatedFanCount >= 5)
            {
                list[4] = new FanChannelDescriptor
                {
                    FanId = 5,
                    Label = "HDD Bay 2",
                    Role = FanChannelRole.HddBay,
                    ThermalSource = FanThermalSource.HddMax,
                    HasTachometer = true,
                    IsWritable = true,
                    SuperIoChannel = 5
                };
            }
            if (_simulatedFanCount >= 6)
            {
                list[5] = new FanChannelDescriptor
                {
                    FanId = 6,
                    Label = "Chassis Rear",
                    Role = FanChannelRole.System,
                    ThermalSource = FanThermalSource.ChassisAmbient,
                    HasTachometer = true,
                    IsWritable = true,
                    SuperIoChannel = 6
                };
            }
            return list;
        }

        public FanStatus GetStatus()
        {
            _cpuTemp = Math.Max(36, Math.Min(85, _cpuTemp + _rng.Next(-1, 2)));
            _gpuTemp = Math.Max(32, Math.Min(78, _cpuTemp - 5 + _rng.Next(-1, 2)));

            string[] modes = { "Balanced", "Performance", "Silent" };
            int baseRpm = _modeCode == 1 ? 2600 : (_modeCode == 2 ? 1200 : 1800);
            int f1Rpm = _fan1Manual != 0
                ? (_fan1Pct < 23 ? 0 : (int)(3150 * (_fan1Pct / 100.0)))
                : baseRpm + _rng.Next(-40, 41);
            int f2Rpm = _fan2Manual != 0
                ? (_fan2Pct < 23 ? 0 : (int)(1940 * (_fan2Pct / 100.0)))
                : (int)(baseRpm * 0.65) + _rng.Next(-30, 31);

            int pwrWatts = Math.Max(6, HardwareBackend.EstimateApuPowerWatts(_cpuTemp, _gpuTemp, _modeCode) + _rng.Next(-1, 2));
            int socW = Math.Max(4, (int)Math.Round(pwrWatts * 0.18));
            int gfxW = Math.Max(3, (int)Math.Round((pwrWatts - socW) * 0.25));
            int cpuW = Math.Max(3, pwrWatts - socW - gfxW);

            int baseLoad = Math.Max(2, Math.Min(98, (_cpuTemp - 38) * 3));
            int baseClk = 3800 + (_cpuTemp - 40) * 28;
            const int demoCores = 12;
            const int demoThreads = 24;
            int[] coreLoads = new int[demoCores];
            int[] coreClks = new int[demoCores];
            int[] coreTemps = new int[demoCores];
            bool[] coreIsPerf = new bool[demoCores];
            int[] threadLoads = new int[demoThreads];
            int[] threadClks = new int[demoThreads];
            int[] threadCoreMap = new int[demoThreads];
            bool[] threadIsPerf = new bool[demoThreads];
            for (int c = 0; c < demoCores; c++)
            {
                bool isPerfCore = (c < 4);
                coreIsPerf[c] = isPerfCore;
                int cClk = isPerfCore
                    ? Math.Max(2200, Math.Min(5150, baseClk + 240 + _rng.Next(-120, 140)))
                    : Math.Max(1800, Math.Min(3300, (int)(baseClk * 0.78) + _rng.Next(-90, 110)));
                int cTemp = isPerfCore
                    ? Math.Max(34, Math.Min(92, _cpuTemp - (3 - c) + _rng.Next(-1, 2)))
                    : Math.Max(32, Math.Min(84, _cpuTemp - 9 + _rng.Next(-2, 2)));
                int t0 = c * 2;
                int t1 = t0 + 1;
                int l0 = Math.Max(1, Math.Min(100, baseLoad + (isPerfCore ? 14 : -8) + _rng.Next(-12, 16)));
                int l1 = Math.Max(1, Math.Min(100, baseLoad + (isPerfCore ? 6 : -12) + _rng.Next(-12, 14)));
                threadLoads[t0] = l0;
                threadLoads[t1] = l1;
                threadClks[t0] = cClk;
                threadClks[t1] = cClk;
                threadCoreMap[t0] = c;
                threadCoreMap[t1] = c;
                threadIsPerf[t0] = isPerfCore;
                threadIsPerf[t1] = isPerfCore;
                coreLoads[c] = (l0 + l1) / 2;
                coreClks[c] = cClk;
                coreTemps[c] = cTemp;
            }

            FanStatus st = new FanStatus
            {
                CpuTemp = _cpuTemp,
                CpuLoadPct = baseLoad,
                CpuCoreCount = demoCores,
                CpuThreadCount = demoThreads,
                CpuIsHybrid = true,
                CpuPerfCoreLabel = "Zen5",
                CpuEffCoreLabel = "Zen5c",
                CpuCoreLoads = coreLoads,
                CpuCoreClocksMhz = coreClks,
                CpuCoreTemps = coreTemps,
                CpuCoreIsPerformance = coreIsPerf,
                CpuThreadLoads = threadLoads,
                CpuThreadClocksMhz = threadClks,
                CpuThreadCoreMap = threadCoreMap,
                CpuThreadIsPerformance = threadIsPerf,
                GpuTemp = _gpuTemp,
                ApuPowerWatts = pwrWatts,
                CpuPowerWatts = cpuW,
                GfxPowerWatts = gfxW,
                SocPowerWatts = socW,
                ApuPowerLimitWatts = _modeCode == 1 ? 65 : (_modeCode == 2 ? 35 : 54),
                CpuClockMhz = baseClk,
                GfxClockMhz = 1100 + (_gpuTemp - 35) * 32,
                GfxActivityPct = Math.Max(2, Math.Min(98, (_gpuTemp - 32) * 2)),
                GfxVoltageMv = 780 + (_gpuTemp - 32) * 8,
                MemClockMhz = 2800,
                GpuHotspotTemp = _gpuTemp + 6,
                HasNpu = true,
                NpuName = "AMD XDNA 2 NPU",
                NpuClockMhz = 1600,
                NpuActivityPct = 14,
                RtssFps = _modeCode == 1 ? (144 + _rng.Next(-3, 4)) : (_modeCode == 2 ? 60 : (120 + _rng.Next(-2, 3))),
                RtssRunning = true,
                RtssFrametimeMs = _modeCode == 1 ? 6.9 : (_modeCode == 2 ? 16.6 : 8.3),
                RtssAvgFps = _modeCode == 1 ? 142 : (_modeCode == 2 ? 59 : 119),
                RtssMinFps = _modeCode == 1 ? 118 : (_modeCode == 2 ? 50 : 98),
                RtssMaxFps = _modeCode == 1 ? 154 : (_modeCode == 2 ? 63 : 128),
                RtssP1LowFps = _modeCode == 1 ? 114 : (_modeCode == 2 ? 46 : 94),
                RtssP01LowFps = _modeCode == 1 ? 102 : (_modeCode == 2 ? 39 : 84),
                RtssProcessName = "Cyberpunk2077.exe",
                PowerSource = "Simulated APU SVI2 Telemetry (Demo Mode)",
                Fan1Rpm = f1Rpm,
                Fan2Rpm = f2Rpm,
                Mode = modes[_modeCode],
                ModeCode = _modeCode,
                Fan1Pct = _fan1Pct,
                Fan2Pct = _fan2Pct,
                Fan1Manual = _fan1Manual,
                Fan2Manual = _fan2Manual,
                DetectedFanChannelCount = _simulatedFanCount,
                VrmTemp = Math.Max(28, Math.Min(105, _cpuTemp + 4)),
                IsVrmEstimated = false,
                AmbientTemp = Math.Max(25, Math.Min(60, 32 + (_cpuTemp - 40) / 4)),
                IsAmbientEstimated = false,
                DdrStickCount = 2,
                DdrTemp1 = Math.Max(25, Math.Min(75, 41 + (_cpuTemp - 40) / 4)),
                DdrTemp2 = Math.Max(28, Math.Min(85, 48 + (_cpuTemp - 40) / 3)),
                DdrTemp = Math.Max(28, Math.Min(85, 48 + (_cpuTemp - 40) / 3)),
                IsDdrEstimated = false,
                IsApuPowerEstimated = false,
                DcInputVolts = Math.Round(19.2 - (_cpuTemp > 60 ? 0.4 : 0.1), 1),
                VddTdcCurrentAmps = Math.Round(12.0 + (_cpuTemp - 36) * 0.48 + _rng.Next(-1, 2) * 0.2, 1),
                VddEdcCurrentAmps = Math.Round(24.0 + (_cpuTemp - 36) * 0.85 + _rng.Next(-1, 2) * 0.3, 1),
                SocTdcCurrentAmps = Math.Round(4.5 + (_gpuTemp - 32) * 0.08, 1),
                SocEdcCurrentAmps = Math.Round(8.2 + (_gpuTemp - 32) * 0.12, 1),
                VddTdcLimitAmps = _modeCode == 1 ? 80 : (_modeCode == 2 ? 45 : 65),
                VddEdcLimitAmps = _modeCode == 1 ? 140 : (_modeCode == 2 ? 80 : 110),
                FabricClockMhz = 2000,
                IsFabricSynced = true,
                SmuTelemetrySource = "Simulated AMD SMU / SMN Silicon Telemetry (Demo Mode)",
                NvmeTemp = Math.Max(32, Math.Min(65, _cpuTemp - 10 + _rng.Next(-1, 2))),
                NvmeHealthPct = 96,
                NvmeModel = "Samsung 990 PRO 2TB (Demo)",
                NvmeCritWarning = 0,
                NvmeAvailableSpare = 100,
                NvmeWearPct = 4,
                NvmeDriveCount = 1,
                NvmeReadMBs = 14.5,
                NvmeWriteMBs = 28.2,
                RamUsedGb = 18.4,
                RamTotalGb = 32.0,
                RamLoadPct = 58,
                RadeonFeaturesAvailable = true,
                RadeonAdrenalinInstalled = true,
                RadeonFeaturesSummary = "FreeSync • Anti-Lag • AFMF 2 • FSR • Boost",
                RadeonSoftwareVer = "26.10.1",
                RadeonFreeSync = true,
                RadeonAntiLag = true,
                RadeonAfmf = true,
                RadeonBoost = true,
                RadeonRsr = true,
                RadeonRis = true,
                RadeonFsr = true,
                DisplayLatencyMs = Math.Round(11.2 + _rng.Next(-8, 12) * 0.1, 1),
                RenderLatencyMs = Math.Round(6.8 + _rng.Next(-5, 8) * 0.1, 1),
                PresentFlipMode = "MPO Flip",
                EtwLatencyActive = true,
                SampledUtc = DateTime.UtcNow,
                HasValidCpuTemp = (_cpuTemp >= HardwareBackend.MIN_VALID_SENSOR_TEMP_C && _cpuTemp <= HardwareBackend.MAX_VALID_SENSOR_TEMP_C),
                HasValidGpuTemp = (_gpuTemp >= HardwareBackend.MIN_VALID_SENSOR_TEMP_C && _gpuTemp <= HardwareBackend.MAX_VALID_SENSOR_TEMP_C),
                EcReadSucceeded = true,
                LastEcReadUtc = DateTime.UtcNow
            };

            if (_simulatedFanCount > 2)
            {
                bool isFourFanN5 = (_simulatedFanCount == 4);
                st.NvmeDriveCount = isFourFanN5 ? 3 : (_simulatedFanCount >= 5 ? 4 : 2);
                st.Nvme2Temp = Math.Max(30, st.NvmeTemp - 2);
                st.Nvme2Model = "WD Black SN850X 2TB (Demo)";
                st.HddDriveCount = isFourFanN5 ? 5 : 6;
                st.HddTemp = Math.Max(31, Math.Min(54, 36 + (_cpuTemp - 40) / 4));
                st.HddHottestModel = isFourFanN5 ? "WD Red Pro 18TB (Bay 2)" : "Seagate IronWolf Pro 16TB (Bay 3)";
                st.ExtraDriveSummaries = isFourFanN5
                    ? new[]
                    {
                        string.Format("NVMe 3: {0}°C (Crucial T500 2TB)", Math.Max(30, st.NvmeTemp - 4)),
                        string.Format("SATA Bay 1: {0}°C (WD Red Pro 18TB)", st.HddTemp - 2),
                        string.Format("SATA Bay 2: {0}°C (WD Red Pro 18TB)", st.HddTemp),
                        string.Format("SATA Bay 3: {0}°C (WD Red Pro 18TB)", st.HddTemp - 1),
                        string.Format("SATA Bay 4: {0}°C (WD Red Pro 18TB)", st.HddTemp - 3),
                        string.Format("SATA Bay 5: {0}°C (WD Red Pro 18TB)", st.HddTemp - 2)
                    }
                    : new[]
                    {
                        string.Format("SATA Bay 1: {0}°C (IronWolf Pro 16TB)", st.HddTemp - 2),
                        string.Format("SATA Bay 2: {0}°C (IronWolf Pro 16TB)", st.HddTemp - 1),
                        string.Format("SATA Bay 3: {0}°C (IronWolf Pro 16TB)", st.HddTemp),
                        string.Format("SATA Bay 4: {0}°C (IronWolf Pro 16TB)", st.HddTemp - 1),
                        string.Format("SATA Bay 5: {0}°C (IronWolf Pro 16TB)", st.HddTemp - 3),
                        string.Format("SATA Bay 6: {0}°C (IronWolf Pro 16TB)", st.HddTemp - 2)
                    };

                int extraCount = _simulatedFanCount - 2;
                FanChannelReading[] extras = new FanChannelReading[extraCount];
                for (int i = 0; i < extraCount; i++)
                {
                    int fid = 3 + i;
                    string lbl = "Aux Fan";
                    FanChannelRole role = FanChannelRole.Aux;
                    bool hasTach = true;
                    int maxRpm = 2200;
                    int defaultAutoPct = 42;

                    if (fid == 3)
                    {
                        lbl = "HDD Bay";
                        role = FanChannelRole.HddBay;
                        hasTach = true;
                        maxRpm = 2100;
                        defaultAutoPct = _modeCode == 1 ? 65 : (_modeCode == 2 ? 32 : 45);
                    }
                    else if (fid == 4)
                    {
                        lbl = "PCIe Fan";
                        role = FanChannelRole.Pcie;
                        hasTach = false; // Minisforum N5-style PWM-only PCIe blower (no tach wire)
                        maxRpm = 0;
                        defaultAutoPct = _modeCode == 1 ? 75 : (_modeCode == 2 ? 35 : 50);
                    }
                    else if (fid == 5)
                    {
                        lbl = "HDD Bay 2";
                        role = FanChannelRole.HddBay;
                        hasTach = true;
                        maxRpm = 2100;
                        defaultAutoPct = _modeCode == 1 ? 62 : (_modeCode == 2 ? 30 : 44);
                    }
                    else if (fid == 6)
                    {
                        lbl = "Chassis Rear";
                        role = FanChannelRole.System;
                        hasTach = true;
                        maxRpm = 1900;
                        defaultAutoPct = _modeCode == 1 ? 60 : (_modeCode == 2 ? 28 : 40);
                    }

                    bool isManual = _extraFanManual[fid] != 0;
                    int duty = isManual ? _extraFanPct[fid] : defaultAutoPct;
                    int rpm = !hasTach
                        ? 0
                        : (duty < 20 ? 0 : (int)(maxRpm * (duty / 100.0)) + _rng.Next(-25, 26));

                    extras[i] = new FanChannelReading
                    {
                        FanId = fid,
                        Label = lbl,
                        Role = role,
                        Rpm = rpm,
                        DutyPct = duty,
                        IsManual = isManual,
                        HasTachometer = hasTach,
                        IsWritable = true,
                        SuperIoChannel = fid
                    };

                    if (fid == 3)
                    {
                        st.Fan3Rpm = rpm;
                        st.Fan3Pct = duty;
                        st.Fan3Manual = isManual ? 1 : 0;
                    }
                    else if (fid == 4)
                    {
                        st.Fan4Rpm = rpm;
                        st.Fan4Pct = duty;
                        st.Fan4Manual = isManual ? 1 : 0;
                    }
                }
                st.ExtraFans = extras;
            }

            return st;
        }

        public bool SetMode(int code)
        {
            if (FailWrites) return false;
            if (code < 0 || code > 2) return false;
            _modeCode = code;
            return true;
        }

        public bool SetFan(int fanId, int pct)
        {
            if (FailWrites) return false;
            if (fanId < 1 || fanId > _simulatedFanCount) return false;
            if (pct < 0 || pct > 100) return false;
            if (fanId == 1)
            {
                _fan1Manual = pct > 0 ? 1 : 0;
                _fan1Pct = pct;
            }
            else if (fanId == 2)
            {
                _fan2Manual = pct > 0 ? 1 : 0;
                _fan2Pct = pct;
            }
            else
            {
                _extraFanManual[fanId] = pct > 0 ? 1 : 0;
                _extraFanPct[fanId] = pct;
            }
            return true;
        }

        public bool SetAuto()
        {
            if (FailWrites) return false;
            _modeCode = 0;
            _fan1Manual = 0;
            _fan2Manual = 0;
            _fan1Pct = 0;
            _fan2Pct = 0;
            for (int i = 0; i < _extraFanManual.Length; i++)
            {
                _extraFanManual[i] = 0;
                _extraFanPct[i] = 0;
            }
            return true;
        }

        public byte[] ReadAllRegisters()
        {
            byte[] regs = new byte[256];
            // Initialize with baseline values
            for (int i = 0; i < 256; i++)
            {
                regs[i] = 0x00;
            }

            // Standard IT5570E / GMKtec K12 mapped registers
            regs[0x31] = (byte)_modeCode;
            regs[0x32] = (byte)_modeCode;
            regs[0x33] = (byte)(_fan1Manual != 0 ? (0x80 | (_fan1Pct & 0x7F)) : 0x24);
            regs[0x34] = (byte)(_fan2Manual != 0 ? (0x80 | (_fan2Pct & 0x7F)) : 0x24);

            int f1Rpm = _fan1Manual != 0
                ? (_fan1Pct < 23 ? 0 : (int)(3150 * (_fan1Pct / 100.0)))
                : (_modeCode == 1 ? 2600 : (_modeCode == 2 ? 1200 : 1800));
            regs[0x35] = (byte)((f1Rpm >> 8) & 0xFF);
            regs[0x36] = (byte)(f1Rpm & 0xFF);

            int f2Rpm = _fan2Manual != 0
                ? (_fan2Pct < 23 ? 0 : (int)(1940 * (_fan2Pct / 100.0)))
                : (_modeCode == 1 ? 1690 : (_modeCode == 2 ? 850 : 1170));
            regs[0x37] = (byte)((f2Rpm >> 8) & 0xFF);
            regs[0x38] = (byte)(f2Rpm & 0xFF);

            // CPU & GPU thermistors
            regs[0x70] = (byte)Math.Max(25, Math.Min(105, _cpuTemp));
            regs[0x71] = (byte)Math.Max(25, Math.Min(105, _gpuTemp));

            // Tier 2 Motherboard Telemetry:
            // 0x72: VRM power stage thermistor (tracks CPU with realistic thermal mass)
            regs[0x72] = (byte)Math.Max(28, Math.Min(105, _cpuTemp + 4));
            // 0x74: Chassis ambient intake thermistor
            regs[0x74] = (byte)Math.Max(25, Math.Min(60, 32 + (_cpuTemp - 40) / 4));
            // 0x75: DDR5 SODIMM thermistor
            regs[0x75] = (byte)Math.Max(25, Math.Min(85, 38 + (_cpuTemp - 40) / 3));
            // 0xE0: 19V DC input barrel jack voltage ADC (192 = 19.2V, sags to 186 under load)
            regs[0xE0] = (byte)Math.Max(160, Math.Min(210, 192 - (_cpuTemp > 60 ? 5 : 1)));
            // 0x24: Status flags (single-bit changes)
            regs[0x24] = (byte)(_cpuTemp > 65 ? 0x81 : 0x01);

            return regs;
        }

        public void Dispose()
        {
        }
    }

}
