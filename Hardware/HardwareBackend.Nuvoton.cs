using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading;

namespace MiniFanControl
{
    public enum SuperIoVendor
    {
        Unknown = 0,
        Ite = 1,
        NuvotonNct679x = 2,    // Banked 0x4E indexed I/O (NCT6779D, NCT6791D..NCT6799D, NCT6701D — ASUS/ASRock/Gigabyte)
        NuvotonNct6687 = 3,    // eSIO Page/Index/Data (NCT6683D, NCT6686D, NCT6687D — MSI 600/700-series & older)
        NuvotonNct6687Dr = 4   // eSIO Page/Index/Data + BIOS fan-engine handshake (NCT6687D-R — MSI 800-series AM5/LGA1851)
    }

    public partial class HardwareBackend
    {
        // Nuvoton standard constants (aligned with LibreHardwareMonitor Nct677X.cs / LpcIO.cs / RawSuperIoRegister.cs)
        internal const byte NUVOTON_HWMON_LDN = 0x0B;
        internal const ushort NUVOTON_VENDOR_ID = 0x5CA3;
        internal const ushort NUVOTON_VENDOR_ID_HI_REG = 0x804F;
        internal const ushort NUVOTON_VENDOR_ID_LO_REG = 0x004F;
        internal const byte NUVOTON_ESIO_PAGE_RELEASED = 0xFF;

        // NCT6687D-R BIOS fan-configuration engine handshake registers & flags (MSI AM5/LGA1851 800-series)
        internal const ushort NCT6687DR_REG_FAN_ENGINE_STS = 0xCF8;
        internal const ushort NCT6687_REG_FAN_PWM_REQUEST = 0xA01;
        internal const byte NCT6687DR_FAN_CFG_PHASE = 0x08;      // 1 << 3
        internal const byte NCT6687DR_FAN_CFG_INVALID = 0x10;    // 1 << 4
        internal const byte NCT6687DR_FAN_CFG_CHECK_DONE = 0x20; // 1 << 5
        internal const byte NCT6687DR_FAN_CFG_LOCK = 0x40;       // 1 << 6
        internal const byte NCT6687DR_FAN_CFG_REQ = 0x80;
        internal const byte NCT6687DR_FAN_CFG_DONE = 0x40;
        internal const byte NCT6687DR_FAN_CFG_REQ_MASK = 0x7F;
        internal const byte NCT6687DR_FAN_CFG_DONE_MASK = 0xBF;
        internal const byte NCT668X_FAN_CFG_REQUEST = 0x80;
        internal const byte NCT668X_FAN_CFG_COMPLETE = 0x40;

        // NCT6687D-R (MSI AM5/LGA1851 800-series) 11 active header register map (1-based physical channels 1..11):
        // Ch1=CPU_FAN, Ch2=PUMP_FAN, Ch3=CHIPSET_FAN, Ch4=EZ-CONN, Ch5..11=SYS_FAN1..SYS_FAN7
        private static readonly ushort[] Nct6687DrRpmRegs = new ushort[]
        {
            0x140, 0x142, 0x144, 0x146, 0x15E, 0x15C, 0x15A, 0x158, 0x156, 0x154, 0x152
        };
        private static readonly ushort[] Nct6687DrPwmOutRegs = new ushort[]
        {
            0x160, 0x161, 0x162, 0x163, 0xE05, 0xE04, 0xE03, 0xE02, 0xE01, 0xE00, 0xC93
        };
        private static readonly ushort[] Nct6687DrPwmCmdRegs = new ushort[]
        {
            0xA28, 0xA29, 0xA2A, 0xA2B, 0x265, 0x264, 0x263, 0x262, 0x261, 0x260, 0x8E9
        };
        private static readonly ushort[] Nct6687DrModeRegs = new ushort[]
        {
            0xA00, 0xA00, 0xA00, 0xA00, 0x80F, 0x80F, 0x80F, 0x80F, 0x80F, 0x80F, 0x80F
        };
        private static readonly int[] Nct6687DrModeBits = new int[]
        {
            0, 1, 2, 3, 7, 6, 5, 4, 3, 2, 1
        };
        private static readonly string[] Nct6687DrLabels = new string[]
        {
            "CPU FAN", "PUMP FAN", "CHIPSET FAN", "EZ-CONN FAN",
            "SYS FAN 1", "SYS FAN 2", "SYS FAN 3", "SYS FAN 4", "SYS FAN 5", "SYS FAN 6", "SYS FAN 7"
        };

        // NCT6687D / NCT6686D / NCT6683D (non-DR, MSI 600/700-series & older) 8-channel register map (1-based 1..8)
        private static readonly ushort[] Nct6687RpmRegs = new ushort[]
        {
            0x140, 0x142, 0x144, 0x146, 0x148, 0x14A, 0x14C, 0x14E
        };
        private static readonly ushort[] Nct6687PwmOutRegs = new ushort[]
        {
            0x160, 0x161, 0x162, 0x163, 0x164, 0x165, 0x166, 0x167
        };
        private static readonly ushort[] Nct6687PwmCmdRegs = new ushort[]
        {
            0xA28, 0xA29, 0xA2A, 0xA2B, 0xA2C, 0xA2D, 0xA2E, 0xA2F
        };
        private static readonly string[] Nct6687Labels = new string[]
        {
            "CPU FAN", "PUMP FAN", "SYS FAN 1", "SYS FAN 2", "SYS FAN 3", "SYS FAN 4", "SYS FAN 5", "SYS FAN 6"
        };

        // NCT679xD / NCT6779D / NCT6701D (ASUS / ASRock / Gigabyte banked 0x4E) up to 7 channels (1-based 1..7)
        private static readonly ushort[] Nct679xFanCountRegs = new ushort[]
        {
            0x4B0, 0x4B2, 0x4B4, 0x4B6, 0x4B8, 0x4BA, 0x4CC
        };
        private static readonly ushort[] Nct6797PwmOutRegs = new ushort[]
        {
            0x001, 0x003, 0x011, 0x013, 0x015, 0xA09, 0xB09
        };
        private static readonly ushort[] Nct679xLegacyPwmOutRegs = new ushort[]
        {
            0x001, 0x003, 0x011, 0x013, 0x015, 0x017, 0x029
        };
        private static readonly ushort[] Nct679xPwmCmdRegs = new ushort[]
        {
            0x109, 0x209, 0x309, 0x809, 0x909, 0xA09, 0xB09
        };
        private static readonly ushort[] Nct679xModeRegs = new ushort[]
        {
            0x102, 0x202, 0x302, 0x802, 0x902, 0xA02, 0xB02
        };

        // Board DMI context cached on the backend instance so NCT6687D vs NCT6687D-R resolves accurately
        public string DetectedBoardManufacturer = "";
        public string DetectedBoardProductName = "";
        public string DetectedBoardName = "";

        public void SetDetectedBoardInfo(SystemHardwareInfo sysInfo)
        {
            if (sysInfo == null) return;
            DetectedBoardManufacturer = sysInfo.Manufacturer ?? "";
            DetectedBoardProductName = sysInfo.ProductName ?? "";
            DetectedBoardName = sysInfo.BaseBoard ?? "";
        }

        public void SetDetectedBoardInfo(string manufacturer, string productName, string baseBoard)
        {
            DetectedBoardManufacturer = manufacturer ?? "";
            DetectedBoardProductName = productName ?? "";
            DetectedBoardName = baseBoard ?? "";
        }

        // Simulation storage for 16-bit Nuvoton registers (page/bank << 8 | index)
        private readonly Dictionary<ushort, byte> _simulatedNuvotonRegs = new Dictionary<ushort, byte>();
        internal bool SimulateNuvotonEngineInvalid = false;

        // Per-channel Nuvoton BIOS SmartFan snapshot (1-based indices 1..16)
        private readonly bool[] _nuvotonCapturedValid = new bool[17];
        private readonly byte[] _nuvotonCapturedMode = new byte[17];
        private readonly byte[] _nuvotonCapturedPwm = new byte[17];
        private readonly bool[] _nuvotonChannelWritten = new bool[17];
        private readonly List<int> _latchedNuvotonActiveChannels = new List<int>();

        public bool HasCapturedNuvotonBiosState
        {
            get
            {
                for (int i = 1; i < _nuvotonCapturedValid.Length; i++)
                {
                    if (_nuvotonCapturedValid[i]) return true;
                }
                return false;
            }
        }

        internal void SetSimulatedNuvotonRegForTest(ushort addr, byte val)
        {
            if (!_isSimulatedMode) return;
            _simulatedNuvotonRegs[addr] = val;
        }

        internal byte GetSimulatedNuvotonRegForTest(ushort addr)
        {
            byte val;
            return _simulatedNuvotonRegs.TryGetValue(addr, out val) ? val : (byte)0x00;
        }

        public void ResetNuvotonState()
        {
            for (int i = 0; i < _nuvotonCapturedValid.Length; i++)
            {
                _nuvotonCapturedValid[i] = false;
                _nuvotonCapturedMode[i] = 0;
                _nuvotonCapturedPwm[i] = 0;
                _nuvotonChannelWritten[i] = false;
            }
            _latchedNuvotonActiveChannels.Clear();
        }

        /// <summary>
        /// Returns true for MSI 800-series AM5 / LGA1851 desktop motherboards (B840, B850, B860, X870, X870E, Z890)
        /// which use the NCT6687D-R extended EC fan-engine register map and handshake.
        /// Checks both SMBIOS ProductName and BaseBoard (e.g. Product='MS-7E59', BaseBoard='MAG X870E TOMAHAWK WIFI (MS-7E59)').
        /// </summary>
        public static bool IsMsi800SeriesBoard(SystemHardwareInfo sysInfo)
        {
            if (sysInfo == null) return false;
            return IsMsi800SeriesBoard(sysInfo.Manufacturer, sysInfo.ProductName, sysInfo.BaseBoard);
        }

        public static bool IsMsi800SeriesBoard(string manufacturer, string productName, string baseBoard)
        {
            string mfg = (manufacturer ?? "").ToUpperInvariant();
            bool isMsi = mfg.Contains("MSI") || mfg.Contains("MICRO-STAR");
            if (!isMsi) return false;

            string combined = ((productName ?? "") + " " + (baseBoard ?? "")).ToUpperInvariant();
            return combined.Contains("B840")
                || combined.Contains("B850")
                || combined.Contains("B860")
                || combined.Contains("X870")
                || combined.Contains("Z890");
        }

        /// <summary>
        /// Resolves a Nuvoton Super I/O Chip ID (and optional board DMI for MSI 800-series NCT6687D-R)
        /// to a verified chip capability specification.
        /// </summary>
        public static bool TryGetNuvotonChipSpec(ushort chipId, string manufacturer, string productName, string baseBoard, out SuperIoChipSpec spec)
        {
            spec = default(SuperIoChipSpec);
            switch (chipId)
            {
                case 0xD592:
                    if (IsMsi800SeriesBoard(manufacturer, productName, baseBoard))
                    {
                        spec = new SuperIoChipSpec
                        {
                            ChipId = 0xD592,
                            ModelName = "NCT6687D-R",
                            Vendor = SuperIoVendor.NuvotonNct6687Dr,
                            MaxTachChannels = Nct6687DrRpmRegs.Length,
                            MaxPwmChannels = Nct6687DrPwmCmdRegs.Length
                        };
                    }
                    else
                    {
                        spec = new SuperIoChipSpec
                        {
                            ChipId = 0xD592,
                            ModelName = "NCT6687D",
                            Vendor = SuperIoVendor.NuvotonNct6687,
                            MaxTachChannels = Nct6687RpmRegs.Length,
                            MaxPwmChannels = Nct6687PwmCmdRegs.Length
                        };
                    }
                    return true;

                case 0xD440:
                case 0xD441:
                    spec = new SuperIoChipSpec
                    {
                        ChipId = chipId,
                        ModelName = "NCT6686D",
                        Vendor = SuperIoVendor.NuvotonNct6687,
                        MaxTachChannels = Nct6687RpmRegs.Length,
                        MaxPwmChannels = Nct6687PwmCmdRegs.Length
                    };
                    return true;

                case 0xC732:
                    spec = new SuperIoChipSpec
                    {
                        ChipId = 0xC732,
                        ModelName = "NCT6683D",
                        Vendor = SuperIoVendor.NuvotonNct6687,
                        MaxTachChannels = Nct6687RpmRegs.Length,
                        MaxPwmChannels = Nct6687PwmCmdRegs.Length
                    };
                    return true;

                case 0xD42B:
                    spec = new SuperIoChipSpec
                    {
                        ChipId = 0xD42B,
                        ModelName = "NCT6798D",
                        Vendor = SuperIoVendor.NuvotonNct679x,
                        MaxTachChannels = 7,
                        MaxPwmChannels = 7,
                        UseNct6797PwmOut = true
                    };
                    return true;

                case 0xD802:
                    spec = new SuperIoChipSpec
                    {
                        ChipId = 0xD802,
                        ModelName = "NCT6799D",
                        Vendor = SuperIoVendor.NuvotonNct679x,
                        MaxTachChannels = 7,
                        MaxPwmChannels = 7,
                        UseNct6797PwmOut = true
                    };
                    return true;

                case 0xD806:
                    spec = new SuperIoChipSpec
                    {
                        ChipId = 0xD806,
                        ModelName = "NCT6701D",
                        Vendor = SuperIoVendor.NuvotonNct679x,
                        MaxTachChannels = 7,
                        MaxPwmChannels = 7,
                        UseNct6797PwmOut = true
                    };
                    return true;

                case 0xD451:
                    spec = new SuperIoChipSpec
                    {
                        ChipId = 0xD451,
                        ModelName = "NCT6797D",
                        Vendor = SuperIoVendor.NuvotonNct679x,
                        MaxTachChannels = 7,
                        MaxPwmChannels = 7,
                        UseNct6797PwmOut = true
                    };
                    return true;

                case 0xD42A:
                    spec = new SuperIoChipSpec
                    {
                        ChipId = 0xD42A,
                        ModelName = "NCT6796D-R",
                        Vendor = SuperIoVendor.NuvotonNct679x,
                        MaxTachChannels = 7,
                        MaxPwmChannels = 7,
                        UseNct6797PwmOut = false
                    };
                    return true;

                case 0xD423:
                    spec = new SuperIoChipSpec
                    {
                        ChipId = 0xD423,
                        ModelName = "NCT6796D",
                        Vendor = SuperIoVendor.NuvotonNct679x,
                        MaxTachChannels = 6,
                        MaxPwmChannels = 6,
                        UseNct6797PwmOut = false
                    };
                    return true;

                case 0xD352:
                    spec = new SuperIoChipSpec
                    {
                        ChipId = 0xD352,
                        ModelName = "NCT6795D",
                        Vendor = SuperIoVendor.NuvotonNct679x,
                        MaxTachChannels = 6,
                        MaxPwmChannels = 6,
                        UseNct6797PwmOut = false
                    };
                    return true;

                case 0xD121:
                    spec = new SuperIoChipSpec
                    {
                        ChipId = 0xD121,
                        ModelName = "NCT6793D",
                        Vendor = SuperIoVendor.NuvotonNct679x,
                        MaxTachChannels = 6,
                        MaxPwmChannels = 6,
                        UseNct6797PwmOut = false
                    };
                    return true;

                case 0xC911:
                    spec = new SuperIoChipSpec
                    {
                        ChipId = 0xC911,
                        ModelName = "NCT6792D",
                        Vendor = SuperIoVendor.NuvotonNct679x,
                        MaxTachChannels = 6,
                        MaxPwmChannels = 6,
                        UseNct6797PwmOut = false
                    };
                    return true;

                case 0xC913:
                    spec = new SuperIoChipSpec
                    {
                        ChipId = 0xC913,
                        ModelName = "NCT6792D-A",
                        Vendor = SuperIoVendor.NuvotonNct679x,
                        MaxTachChannels = 6,
                        MaxPwmChannels = 6,
                        UseNct6797PwmOut = false
                    };
                    return true;

                case 0xC803:
                    spec = new SuperIoChipSpec
                    {
                        ChipId = 0xC803,
                        ModelName = "NCT6791D",
                        Vendor = SuperIoVendor.NuvotonNct679x,
                        MaxTachChannels = 6,
                        MaxPwmChannels = 6,
                        UseNct6797PwmOut = false
                    };
                    return true;

                default:
                    if ((chipId & 0xFFF0) == 0xC560)
                    {
                        spec = new SuperIoChipSpec
                        {
                            ChipId = chipId,
                            ModelName = "NCT6779D",
                            Vendor = SuperIoVendor.NuvotonNct679x,
                            MaxTachChannels = 5,
                            MaxPwmChannels = 5,
                            UseNct6797PwmOut = false
                        };
                        return true;
                    }
                    return false;
            }
        }

        public static bool IsNuvotonSuperIoChip(ushort chipId)
        {
            SuperIoChipSpec spec;
            return TryGetNuvotonChipSpec(chipId, null, null, null, out spec);
        }

        public bool IsActiveSuperIoNuvoton
        {
            get { return SuperIoBaseAddr != 0 && IsNuvotonSuperIoChip(SuperIoChipId); }
        }

        public bool TryGetActiveSuperIoChipSpec(out SuperIoChipSpec spec)
        {
            return TryGetSuperIoChipSpec(SuperIoChipId, DetectedBoardManufacturer, DetectedBoardProductName, DetectedBoardName, out spec);
        }

        /// <summary>
        /// Returns a human-friendly Super I/O chip label (e.g. "Nuvoton NCT6687D-R", "Nuvoton NCT6798D", "ITE IT8613E").
        /// </summary>
        public static string GetSuperIoChipDisplayName(ushort chipId, SystemHardwareInfo sysInfo = null)
        {
            return GetSuperIoChipDisplayName(
                chipId,
                sysInfo != null ? sysInfo.Manufacturer : null,
                sysInfo != null ? sysInfo.ProductName : null,
                sysInfo != null ? sysInfo.BaseBoard : null);
        }

        public static string GetSuperIoChipDisplayName(ushort chipId, string manufacturer, string productName, string baseBoard)
        {
            SuperIoChipSpec spec;
            if (TryGetSuperIoChipSpec(chipId, manufacturer, productName, baseBoard, out spec))
            {
                return spec.FullDisplayName;
            }
            if (chipId == 0) return "Unknown Super I/O";
            return string.Format(CultureInfo.InvariantCulture, "Super I/O 0x{0:X4}", chipId);
        }

        /// <summary>
        /// Protects dedicated AIO water-cooling pump headers (Ch2 = PUMP FAN on MSI NCT6687D / NCT6687D-R layouts)
        /// from accidental 0-RPM fan curves during Tier 2 pairing and runtime writes.
        /// Note: Ch2 protection follows MSI's standard NCT6687D/-R board wiring; pump headers remain fully monitored
        /// with live RPM &amp; duty telemetry while staying fail-closed read-only for safety.
        /// </summary>
        public static bool IsNuvotonProtectedPumpChannel(SuperIoVendor vendor, int physicalChannel)
        {
            return (vendor == SuperIoVendor.NuvotonNct6687 || vendor == SuperIoVendor.NuvotonNct6687Dr)
                && physicalChannel == 2;
        }

        public static void GetSuperIoChannelMetadata(SuperIoChipSpec spec, int physicalChannel, int fanId, out string label, out FanChannelRole role, out FanThermalSource src)
        {
            if (spec.Vendor == SuperIoVendor.NuvotonNct6687Dr && physicalChannel >= 1 && physicalChannel <= Nct6687DrLabels.Length)
            {
                label = Nct6687DrLabels[physicalChannel - 1];
                if (physicalChannel == 1)
                {
                    role = FanChannelRole.Apu;
                    src = FanThermalSource.CpuOnly;
                }
                else if (physicalChannel == 2)
                {
                    role = FanChannelRole.Aux;
                    src = FanThermalSource.CpuOnly;
                }
                else
                {
                    role = (fanId == 2) ? FanChannelRole.System : FanChannelRole.Aux;
                    src = FanThermalSource.CpuGpu;
                }
                return;
            }

            if (spec.Vendor == SuperIoVendor.NuvotonNct6687 && physicalChannel >= 1 && physicalChannel <= Nct6687Labels.Length)
            {
                label = Nct6687Labels[physicalChannel - 1];
                if (physicalChannel == 1)
                {
                    role = FanChannelRole.Apu;
                    src = FanThermalSource.CpuOnly;
                }
                else if (physicalChannel == 2)
                {
                    role = FanChannelRole.Aux;
                    src = FanThermalSource.CpuOnly;
                }
                else
                {
                    role = (fanId == 2) ? FanChannelRole.System : FanChannelRole.Aux;
                    src = FanThermalSource.CpuGpu;
                }
                return;
            }

            if (spec.Vendor == SuperIoVendor.NuvotonNct679x)
            {
                label = string.Format(CultureInfo.InvariantCulture, "FAN {0}", physicalChannel);
                role = (fanId == 1) ? FanChannelRole.Apu : (fanId == 2 ? FanChannelRole.System : FanChannelRole.Aux);
                src = (fanId == 1) ? FanThermalSource.CpuOnly : FanThermalSource.CpuGpu;
                return;
            }

            // Standard ITE IT86xx / IT87xx Mini PC & NAS labels (preserved unchanged)
            role = (fanId == 1) ? FanChannelRole.Apu
                : (fanId == 2 ? FanChannelRole.System
                : (fanId == 3 ? FanChannelRole.HddBay : FanChannelRole.Aux));
            src = (fanId == 1) ? FanThermalSource.CpuGpu
                : (fanId == 2 ? FanThermalSource.RamAndNvme
                : (fanId == 3 ? FanThermalSource.StorageMax : FanThermalSource.ChassisAmbient));
            label = (fanId == 1) ? "APU FAN"
                : (fanId == 2 ? "SYS FAN"
                : (fanId == 3 ? "REAR / BAY FAN" : string.Format(CultureInfo.InvariantCulture, "AUX FAN {0}", fanId)));
        }

        private static bool IsNuvotonEsioVendor(SuperIoVendor vendor)
        {
            return vendor == SuperIoVendor.NuvotonNct6687 || vendor == SuperIoVendor.NuvotonNct6687Dr;
        }

        private static void WaitForNuvotonEsioPageRelease(ushort baseAddr)
        {
            ushort pagePort = (ushort)(baseAddr + 0x04);
            if (ReadPortByte(pagePort) == NUVOTON_ESIO_PAGE_RELEASED)
                return;

            long startTs = Stopwatch.GetTimestamp();
            long timeoutTicks = (Stopwatch.Frequency * 200L) / 1000L;
            while (true)
            {
                Thread.Sleep(1);
                if (ReadPortByte(pagePort) == NUVOTON_ESIO_PAGE_RELEASED)
                    return;
                if ((Stopwatch.GetTimestamp() - startTs) >= timeoutTicks)
                {
                    WritePortByte(pagePort, NUVOTON_ESIO_PAGE_RELEASED);
                    return;
                }
            }
        }

        private static void ReadNuvotonEsioPortWord(ushort baseAddr, ushort address, out byte hi, out byte lo)
        {
            // NCT6687D / NCT6687D-R eSIO latches the first page+index mailbox fetch until PagePort is released
            // back to 0xFF; writing idxPort a second time within the same page transaction returns the latched
            // high byte again (causing lo == hi, e.g. fan RPMs quantized to 0x0101=257 / 0x0202=514 multiples).
            // Always perform a full release-and-reselect cycle for each byte.
            hi = ReadNuvotonEsioPortReg(baseAddr, address);
            lo = ReadNuvotonEsioPortReg(baseAddr, (ushort)(address + 1));
        }

        private static byte ReadNuvotonEsioPortReg(ushort baseAddr, ushort address)
        {
            ushort pagePort = (ushort)(baseAddr + 0x04);
            ushort idxPort = (ushort)(baseAddr + 0x05);
            ushort datPort = (ushort)(baseAddr + 0x06);
            byte page = (byte)(address >> 8);
            byte index = (byte)(address & 0xFF);

            WaitForNuvotonEsioPageRelease(baseAddr);
            WritePortByte(pagePort, page);
            try
            {
                WritePortByte(idxPort, index);
                return ReadPortByte(datPort);
            }
            finally
            {
                WritePortByte(pagePort, NUVOTON_ESIO_PAGE_RELEASED);
            }
        }

        private static void WriteNuvotonEsioPortReg(ushort baseAddr, ushort address, byte value)
        {
            ushort pagePort = (ushort)(baseAddr + 0x04);
            ushort idxPort = (ushort)(baseAddr + 0x05);
            ushort datPort = (ushort)(baseAddr + 0x06);
            byte page = (byte)(address >> 8);
            byte index = (byte)(address & 0xFF);

            WaitForNuvotonEsioPageRelease(baseAddr);
            WritePortByte(pagePort, page);
            try
            {
                WritePortByte(idxPort, index);
                WritePortByte(datPort, value);
            }
            finally
            {
                WritePortByte(pagePort, NUVOTON_ESIO_PAGE_RELEASED);
            }
        }

        private static byte ReadNuvotonBankedPortReg(ushort baseAddr, ushort address)
        {
            ushort idxPort = (ushort)(baseAddr + 0x05);
            ushort datPort = (ushort)(baseAddr + 0x06);
            byte bank = (byte)(address >> 8);
            byte reg = (byte)(address & 0xFF);

            WritePortByte(idxPort, 0x4E);
            WritePortByte(datPort, bank);
            WritePortByte(idxPort, reg);
            return ReadPortByte(datPort);
        }

        private static void WriteNuvotonBankedPortReg(ushort baseAddr, ushort address, byte value)
        {
            ushort idxPort = (ushort)(baseAddr + 0x05);
            ushort datPort = (ushort)(baseAddr + 0x06);
            byte bank = (byte)(address >> 8);
            byte reg = (byte)(address & 0xFF);

            WritePortByte(idxPort, 0x4E);
            WritePortByte(datPort, bank);
            WritePortByte(idxPort, reg);
            WritePortByte(datPort, value);
        }

        /// <summary>
        /// Strictly non-destructive read-only verification of a Nuvoton LDN 0x0B runtime base address.
        /// For NCT679xD/NCT6779D verifies Nuvoton Vendor ID 0x5CA3 at banked 0x804F/0x004F.
        /// For NCT6687D/NCT6687D-R verifies whitelisted eSIO page/index/data ports and non-floating eSIO response.
        /// </summary>
        public static bool VerifyNuvotonHwBase(ushort chipId, ushort baseAddr)
        {
            if (baseAddr < 0x0100 || baseAddr == 0xFFFF || (baseAddr & 0xF007) != 0)
                return false;

            SuperIoChipSpec spec;
            if (!TryGetNuvotonChipSpec(chipId, null, null, null, out spec))
                return false;

            ushort idxPort = (ushort)(baseAddr + 0x05);
            ushort datPort = (ushort)(baseAddr + 0x06);
            if (!NativeInpOut.IsPortWhitelisted(idxPort, true) || !NativeInpOut.IsPortWhitelisted(datPort, false))
                return false;

            try
            {
                if (IsNuvotonEsioVendor(spec.Vendor))
                {
                    ushort pagePort = (ushort)(baseAddr + 0x04);
                    if (!NativeInpOut.IsPortWhitelisted(pagePort, true))
                        return false;

                    byte initReg = ReadNuvotonEsioPortReg(baseAddr, 0x0180);
                    byte tCpu = ReadNuvotonEsioPortReg(baseAddr, 0x0100);
                    byte f0Hi = ReadNuvotonEsioPortReg(baseAddr, 0x0140);
                    byte f0Lo = ReadNuvotonEsioPortReg(baseAddr, 0x0141);
                    // Reject dead/floating 0xFF bus where every eSIO register reads 0xFF
                    if (initReg == 0xFF && tCpu == 0xFF && f0Hi == 0xFF && f0Lo == 0xFF)
                        return false;
                    return true;
                }

                // Banked Nuvoton NCT679xD / NCT6779D / NCT6701D
                if (chipId == 0xD806)
                {
                    // NCT6701D does not expose legacy 0x5CA3 at 0x804F/0x004F; verify non-floating HWM bank read
                    byte sysTemp = ReadNuvotonBankedPortReg(baseAddr, 0x0490);
                    byte cpuTemp = ReadNuvotonBankedPortReg(baseAddr, 0x0491);
                    return !(sysTemp == 0xFF && cpuTemp == 0xFF);
                }

                byte hi = ReadNuvotonBankedPortReg(baseAddr, NUVOTON_VENDOR_ID_HI_REG);
                byte lo = ReadNuvotonBankedPortReg(baseAddr, NUVOTON_VENDOR_ID_LO_REG);
                return (((hi << 8) | lo) == NUVOTON_VENDOR_ID);
            }
            catch
            {
                return false;
            }
        }

        public byte ReadNuvotonReg(ushort address)
        {
            if (_isSimulatedMode)
            {
                byte val;
                return _simulatedNuvotonRegs.TryGetValue(address, out val) ? val : (byte)0x00;
            }
            if (SuperIoBaseAddr == 0) return 0xFF;

            SuperIoChipSpec spec;
            if (!TryGetActiveSuperIoChipSpec(out spec) || !spec.IsNuvoton)
                return 0xFF;

            try
            {
                if (IsNuvotonEsioVendor(spec.Vendor))
                    return ReadNuvotonEsioPortReg(SuperIoBaseAddr, address);
                return ReadNuvotonBankedPortReg(SuperIoBaseAddr, address);
            }
            catch
            {
                return 0xFF;
            }
        }

        public void ReadNuvotonRegWord(ushort address, out byte hi, out byte lo)
        {
            if (_isSimulatedMode || SuperIoBaseAddr == 0)
            {
                hi = ReadNuvotonReg(address);
                lo = ReadNuvotonReg((ushort)(address + 1));
                return;
            }

            SuperIoChipSpec spec;
            if (TryGetActiveSuperIoChipSpec(out spec) && IsNuvotonEsioVendor(spec.Vendor))
            {
                try
                {
                    ReadNuvotonEsioPortWord(SuperIoBaseAddr, address, out hi, out lo);
                    return;
                }
                catch
                {
                    hi = 0xFF;
                    lo = 0xFF;
                    return;
                }
            }

            hi = ReadNuvotonReg(address);
            lo = ReadNuvotonReg((ushort)(address + 1));
        }

        public bool WriteNuvotonReg(ushort address, byte value, HardwareWriteAuthority authority)
        {
            if (SuperIoBaseAddr == 0) return false;
            if (!CanPerformHardwareWrite(authority)) return false;

            SuperIoChipSpec spec;
            if (!TryGetActiveSuperIoChipSpec(out spec) || !spec.IsNuvoton)
                return false;

            if (_isSimulatedMode)
            {
                if (SimulateSuperIoWriteFailure) return false;
                _simulatedNuvotonRegs[address] = value;

                // Simulate NCT6687D-R EC fan-engine state machine on 0xA01 -> 0xCF8 so tests exercise the real handshake
                if (spec.Vendor == SuperIoVendor.NuvotonNct6687Dr && address == NCT6687_REG_FAN_PWM_REQUEST)
                {
                    if ((value & NCT6687DR_FAN_CFG_DONE) != 0)
                    {
                        byte sts = NCT6687DR_FAN_CFG_CHECK_DONE;
                        if (SimulateNuvotonEngineInvalid) sts = (byte)(sts | NCT6687DR_FAN_CFG_INVALID);
                        _simulatedNuvotonRegs[NCT6687DR_REG_FAN_ENGINE_STS] = sts;
                        _simulatedNuvotonRegs[NCT6687_REG_FAN_PWM_REQUEST] = 0x00;
                    }
                    else if ((value & NCT6687DR_FAN_CFG_REQ) != 0)
                    {
                        _simulatedNuvotonRegs[NCT6687DR_REG_FAN_ENGINE_STS] = NCT6687DR_FAN_CFG_PHASE;
                    }
                }
                return true;
            }

            try
            {
                if (IsNuvotonEsioVendor(spec.Vendor))
                    WriteNuvotonEsioPortReg(SuperIoBaseAddr, address, value);
                else
                    WriteNuvotonBankedPortReg(SuperIoBaseAddr, address, value);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private bool UpdateNuvotonRegBits(ushort address, byte andMask, byte orMask, HardwareWriteAuthority authority)
        {
            byte cur = ReadNuvotonReg(address);
            byte next = (byte)((cur & andMask) | orMask);
            return WriteNuvotonReg(address, next, authority);
        }

        /// <summary>
        /// Reads tachometer RPM for a 1-based physical Nuvoton Super I/O channel.
        /// - NCT6687D-R (1..11) / NCT6687D (1..8): direct 16-bit big-endian RPM pair.
        /// - NCT679xD / NCT6779D / NCT6701D (1..7): 13-bit fan counter (1.35e6 / count).
        /// </summary>
        public int ReadNuvotonDirectChannelRpm(int physicalChannel)
        {
            if (SuperIoBaseAddr == 0 || physicalChannel < 1) return 0;

            SuperIoChipSpec spec;
            if (!TryGetActiveSuperIoChipSpec(out spec) || !spec.IsNuvoton)
                return 0;
            if (physicalChannel > spec.MaxTachChannels)
                return 0;

            int idx = physicalChannel - 1;
            try
            {
                if (spec.Vendor == SuperIoVendor.NuvotonNct6687Dr)
                {
                    ushort reg = Nct6687DrRpmRegs[idx];
                    byte hi, lo;
                    ReadNuvotonRegWord(reg, out hi, out lo);
                    int rpm = (hi << 8) | lo;
                    if (rpm <= 0 || rpm >= MAX_VALID_TACH_RPM || (hi == 0xFF && lo == 0xFF))
                        return 0;
                    return rpm;
                }

                if (spec.Vendor == SuperIoVendor.NuvotonNct6687)
                {
                    ushort reg = Nct6687RpmRegs[idx];
                    byte hi, lo;
                    ReadNuvotonRegWord(reg, out hi, out lo);
                    int rpm = (hi << 8) | lo;
                    if (rpm <= 0 || rpm >= MAX_VALID_TACH_RPM || (hi == 0xFF && lo == 0xFF))
                        return 0;
                    return rpm;
                }

                if (spec.Vendor == SuperIoVendor.NuvotonNct679x)
                {
                    ushort reg = Nct679xFanCountRegs[idx];
                    byte hi = ReadNuvotonReg(reg);
                    byte lo = ReadNuvotonReg((ushort)(reg + 1));
                    int count = (hi << 5) | (lo & 0x1F);
                    if (count < 0x15 || count >= 0x1FFF)
                        return 0;
                    int rpm = (int)(1.35e6f / count);
                    if (rpm < 100 || rpm >= MAX_VALID_TACH_RPM)
                        return 0;
                    return rpm;
                }
            }
            catch
            {
                return 0;
            }
            return 0;
        }

        public bool ReadNuvotonChannelDuty(int physicalChannel, out int dutyPct, out bool isManual)
        {
            dutyPct = 0;
            isManual = false;
            if (SuperIoBaseAddr == 0 || physicalChannel < 1) return false;

            SuperIoChipSpec spec;
            if (!TryGetActiveSuperIoChipSpec(out spec) || !spec.IsNuvoton)
                return false;
            if (physicalChannel > spec.MaxPwmChannels)
                return false;

            int idx = physicalChannel - 1;
            try
            {
                if (spec.Vendor == SuperIoVendor.NuvotonNct6687Dr)
                {
                    byte rawOut = ReadNuvotonReg(Nct6687DrPwmOutRegs[idx]);
                    byte modeByte = ReadNuvotonReg(Nct6687DrModeRegs[idx]);
                    byte bitMask = (byte)(1 << Nct6687DrModeBits[idx]);
                    isManual = (modeByte & bitMask) != 0;
                    dutyPct = Math.Max(0, Math.Min(100, (int)Math.Round(rawOut * 100.0 / 255.0)));
                    return true;
                }

                if (spec.Vendor == SuperIoVendor.NuvotonNct6687)
                {
                    byte rawOut = ReadNuvotonReg(Nct6687PwmOutRegs[idx]);
                    byte modeByte = ReadNuvotonReg(0xA00);
                    byte bitMask = (byte)(1 << idx);
                    isManual = (modeByte & bitMask) != 0;
                    dutyPct = Math.Max(0, Math.Min(100, (int)Math.Round(rawOut * 100.0 / 255.0)));
                    return true;
                }

                if (spec.Vendor == SuperIoVendor.NuvotonNct679x)
                {
                    ushort[] outRegs = spec.UseNct6797PwmOut ? Nct6797PwmOutRegs : Nct679xLegacyPwmOutRegs;
                    byte rawOut = ReadNuvotonReg(outRegs[idx]);
                    byte modeByte = ReadNuvotonReg(Nct679xModeRegs[idx]);
                    isManual = (modeByte == 0);
                    dutyPct = Math.Max(0, Math.Min(100, (int)Math.Round(rawOut * 100.0 / 255.0)));
                    return true;
                }
            }
            catch
            {
                return false;
            }
            return false;
        }

        /// <summary>
        /// Reads motherboard temperature sensors exposed by Nuvoton Super I/O (CPU socket, VRM MOS, System/Ambient, PCH/Chipset).
        /// </summary>
        public void ReadNuvotonTemperatures(out int cpuTemp, out int vrmTemp, out int ambientTemp)
        {
            int pchTemp, cpuSocketTemp;
            ReadNuvotonTemperatures(out cpuTemp, out vrmTemp, out ambientTemp, out pchTemp, out cpuSocketTemp);
        }

        public void ReadNuvotonTemperatures(out int cpuTemp, out int vrmTemp, out int ambientTemp, out int pchTemp, out int cpuSocketTemp)
        {
            cpuTemp = 0;
            vrmTemp = 0;
            ambientTemp = 0;
            pchTemp = 0;
            cpuSocketTemp = 0;
            if (SuperIoBaseAddr == 0) return;

            SuperIoChipSpec spec;
            if (!TryGetActiveSuperIoChipSpec(out spec) || !spec.IsNuvoton)
                return;

            try
            {
                if (IsNuvotonEsioVendor(spec.Vendor))
                {
                    // NCT6687D / NCT6687D-R: 0x100=CPU, 0x102=System, 0x104=MOS(VRM), 0x106=PCH, 0x108=CPU Socket (Page 0x01).
                    // Each eSIO register MUST be read via its own PagePort release/select cycle (ReadNuvotonReg);
                    // holding PagePort=0x01 open across multiple idxPort writes returns the latched 0x100 byte on NCT6687D-R.
                    int tCpu = (sbyte)ReadNuvotonReg(0x100);
                    int tSys = (sbyte)ReadNuvotonReg(0x102);
                    int tMos = (sbyte)ReadNuvotonReg(0x104);
                    int tPch = LeanServiceMode ? 0 : (sbyte)ReadNuvotonReg(0x106);
                    int tSock = LeanServiceMode ? 0 : (sbyte)ReadNuvotonReg(0x108);

                    if (tSock >= MIN_VALID_SENSOR_TEMP_C && tSock <= MAX_VALID_SENSOR_TEMP_C) cpuSocketTemp = tSock;
                    if (tPch >= MIN_VALID_SENSOR_TEMP_C && tPch <= 110) pchTemp = tPch;

                    if (tCpu >= MIN_VALID_SENSOR_TEMP_C && tCpu <= MAX_VALID_SENSOR_TEMP_C) cpuTemp = tCpu;
                    else if (cpuSocketTemp > 0) cpuTemp = cpuSocketTemp;

                    if (tMos >= MIN_VALID_SENSOR_TEMP_C && tMos <= MAX_VALID_SENSOR_TEMP_C) vrmTemp = tMos;
                    if (tSys >= MIN_VALID_SENSOR_TEMP_C && tSys <= 95) ambientTemp = tSys;
                    else if (pchTemp >= MIN_VALID_SENSOR_TEMP_C && pchTemp <= 95) ambientTemp = pchTemp;
                }
                else
                {
                    // NCT679xD / NCT6779D / NCT6701D: 0x490=SYSTIN, 0x491=CPUTIN, 0x492=AUXTIN0
                    int tSys = (sbyte)ReadNuvotonReg(0x490);
                    int tCpu = (sbyte)ReadNuvotonReg(0x491);
                    int tAux0 = (sbyte)ReadNuvotonReg(0x492);

                    if (tCpu >= MIN_VALID_SENSOR_TEMP_C && tCpu <= MAX_VALID_SENSOR_TEMP_C)
                    {
                        cpuTemp = tCpu;
                        cpuSocketTemp = tCpu;
                    }
                    if (tAux0 >= MIN_VALID_SENSOR_TEMP_C && tAux0 <= MAX_VALID_SENSOR_TEMP_C) vrmTemp = tAux0;
                    if (tSys >= MIN_VALID_SENSOR_TEMP_C && tSys <= 95) ambientTemp = tSys;
                }
            }
            catch { }
        }

        private double ReadNuvotonEsioVoltageRaw(ushort regAddr)
        {
            byte hi, lo;
            ReadNuvotonRegWord(regAddr, out hi, out lo);
            if (hi == 0xFF && lo == 0xFF) return 0.0;
            int rawMv = (hi << 4) | (lo >> 4);
            return rawMv * 0.001;
        }

        /// <summary>
        /// Reads ATX &amp; CPU voltage rails from Nuvoton NCT6687D / NCT6687D-R eSIO ADC channels (0x120..0x132).
        /// Applies strict per-rail physical plausibility bounds so boards with different ADC wiring fail closed to 0.0.
        /// </summary>
        public void ReadNuvotonVoltages(out double v12, out double v5, out double v33, out double vCore, out double vSoc)
        {
            v12 = 0.0;
            v5 = 0.0;
            v33 = 0.0;
            vCore = 0.0;
            vSoc = 0.0;
            if (SuperIoBaseAddr == 0) return;

            SuperIoChipSpec spec;
            if (!TryGetActiveSuperIoChipSpec(out spec) || !IsNuvotonEsioVendor(spec.Vendor))
                return;

            try
            {
                // Standard MSI NCT6687D / NCT6687D-R ADC mapping (LibreHardwareMonitor / nct6687d):
                // 0x120 (in0)=+12V (*12), 0x122 (in1)=+5V (*5), 0x124 (in2)=VCore (*1),
                // 0x12C (in6)=VSOC/CPU SA (*1), 0x130 (in8) / 0x132 (in9)=+3.3V (3VCC *2 or *1)
                double r12 = ReadNuvotonEsioVoltageRaw(0x120) * 12.0;
                if (r12 >= 10.5 && r12 <= 13.5) v12 = Math.Round(r12, 2);

                double r5 = ReadNuvotonEsioVoltageRaw(0x122) * 5.0;
                if (r5 >= 4.2 && r5 <= 5.8) v5 = Math.Round(r5, 2);

                double rCore = ReadNuvotonEsioVoltageRaw(0x124);
                if (rCore >= 0.35 && rCore <= 1.75) vCore = Math.Round(rCore, 3);

                double rSoc = ReadNuvotonEsioVoltageRaw(0x12C);
                if (rSoc >= 0.75 && rSoc <= 1.45) vSoc = Math.Round(rSoc, 3);

                double raw33 = ReadNuvotonEsioVoltageRaw(0x130);
                double cand33 = (raw33 >= 1.45 && raw33 <= 1.85) ? (raw33 * 2.0) : raw33;
                if (cand33 < 2.9 || cand33 > 3.7)
                {
                    double alt33 = ReadNuvotonEsioVoltageRaw(0x132);
                    cand33 = (alt33 >= 1.45 && alt33 <= 1.85) ? (alt33 * 2.0) : alt33;
                }
                if (cand33 >= 2.9 && cand33 <= 3.7) v33 = Math.Round(cand33, 2);
            }
            catch { }
        }

        private void CaptureNuvotonBiosChannelStateIfNeeded(int physicalChannel)
        {
            if (SuperIoBaseAddr == 0 || physicalChannel < 1 || physicalChannel >= _nuvotonCapturedValid.Length)
                return;
            if (_nuvotonCapturedValid[physicalChannel])
                return;

            SuperIoChipSpec spec;
            if (!TryGetActiveSuperIoChipSpec(out spec) || !spec.IsNuvoton)
                return;
            if (physicalChannel > spec.MaxPwmChannels)
                return;

            int idx = physicalChannel - 1;
            if (spec.Vendor == SuperIoVendor.NuvotonNct6687Dr)
            {
                byte modeByte = ReadNuvotonReg(Nct6687DrModeRegs[idx]);
                byte bitMask = (byte)(1 << Nct6687DrModeBits[idx]);
                _nuvotonCapturedMode[physicalChannel] = (byte)(modeByte & bitMask);
                _nuvotonCapturedPwm[physicalChannel] = ReadNuvotonReg(Nct6687DrPwmCmdRegs[idx]);
                _nuvotonCapturedValid[physicalChannel] = true;
            }
            else if (spec.Vendor == SuperIoVendor.NuvotonNct6687)
            {
                byte modeByte = ReadNuvotonReg(0xA00);
                byte bitMask = (byte)(1 << idx);
                _nuvotonCapturedMode[physicalChannel] = (byte)(modeByte & bitMask);
                _nuvotonCapturedPwm[physicalChannel] = ReadNuvotonReg(Nct6687PwmCmdRegs[idx]);
                _nuvotonCapturedValid[physicalChannel] = true;
            }
            else if (spec.Vendor == SuperIoVendor.NuvotonNct679x)
            {
                _nuvotonCapturedMode[physicalChannel] = ReadNuvotonReg(Nct679xModeRegs[idx]);
                _nuvotonCapturedPwm[physicalChannel] = ReadNuvotonReg(Nct679xPwmCmdRegs[idx]);
                _nuvotonCapturedValid[physicalChannel] = true;
            }
        }

        /// <summary>
        /// True only when the NCT6687D-R EC fan-configuration engine is actively unlocked in an open
        /// configuration phase (CFG_LOCK == 0, CFG_PHASE == 1) and is NOT still finalizing a previous
        /// commit (CFG_CHECK_DONE == 0 and 0xA01 CFG_DONE == 0). Prevents back-to-back multi-fan writes
        /// from jumping into a closing transaction right before the EC re-locks CFG_LOCK.
        /// </summary>
        internal static bool IsNct6687DrConfigPhaseOpenAndActive(byte engineSts, byte pwmReq)
        {
            return (engineSts & NCT6687DR_FAN_CFG_LOCK) == 0
                && (engineSts & NCT6687DR_FAN_CFG_PHASE) != 0
                && (engineSts & NCT6687DR_FAN_CFG_CHECK_DONE) == 0
                && (pwmReq & NCT6687DR_FAN_CFG_DONE) == 0;
        }

        private bool StartNct6687DrFanCfgUpdate(HardwareWriteAuthority authority)
        {
            byte engineSts = ReadNuvotonReg(NCT6687DR_REG_FAN_ENGINE_STS);
            byte initReq = ReadNuvotonReg(NCT6687_REG_FAN_PWM_REQUEST);
            if (IsNct6687DrConfigPhaseOpenAndActive(engineSts, initReq))
                return true;

            Stopwatch sw = Stopwatch.StartNew();
            bool ready = false;
            int waitBudgetMs = _isSimulatedMode ? 50 : 1000;
            while (sw.ElapsedMilliseconds < waitBudgetMs)
            {
                engineSts = ReadNuvotonReg(NCT6687DR_REG_FAN_ENGINE_STS);
                if ((engineSts & NCT6687DR_FAN_CFG_PHASE) == 0)
                {
                    byte req = ReadNuvotonReg(NCT6687_REG_FAN_PWM_REQUEST);
                    if ((req & (NCT6687DR_FAN_CFG_REQ | NCT6687DR_FAN_CFG_DONE)) == 0)
                    {
                        ready = true;
                        break;
                    }
                }
                if (!_isSimulatedMode) Thread.Sleep(1);
                else break;
            }
            if (!ready) return false;

            if (!UpdateNuvotonRegBits(NCT6687_REG_FAN_PWM_REQUEST, NCT6687DR_FAN_CFG_REQ_MASK, NCT6687DR_FAN_CFG_REQ, authority))
                return false;
            if (!_isSimulatedMode) Thread.Sleep(10);

            sw.Restart();
            while (sw.ElapsedMilliseconds < waitBudgetMs)
            {
                engineSts = ReadNuvotonReg(NCT6687DR_REG_FAN_ENGINE_STS);
                byte reqNow = ReadNuvotonReg(NCT6687_REG_FAN_PWM_REQUEST);
                if (IsNct6687DrConfigPhaseOpenAndActive(engineSts, reqNow))
                    return true;
                if (!_isSimulatedMode) Thread.Sleep(1);
                else break;
            }
            return false;
        }

        private bool CompleteNct6687DrFanCfgUpdate(HardwareWriteAuthority authority)
        {
            byte engineSts = ReadNuvotonReg(NCT6687DR_REG_FAN_ENGINE_STS);
            if ((engineSts & NCT6687DR_FAN_CFG_LOCK) != 0 || (engineSts & NCT6687DR_FAN_CFG_PHASE) == 0)
                return false;

            if (!UpdateNuvotonRegBits(NCT6687_REG_FAN_PWM_REQUEST, NCT6687DR_FAN_CFG_DONE_MASK, NCT6687DR_FAN_CFG_DONE, authority))
                return false;
            if (!_isSimulatedMode) Thread.Sleep(10);

            Stopwatch sw = Stopwatch.StartNew();
            int waitBudgetMs = _isSimulatedMode ? 50 : 1000;
            while (sw.ElapsedMilliseconds < waitBudgetMs)
            {
                engineSts = ReadNuvotonReg(NCT6687DR_REG_FAN_ENGINE_STS);
                if ((engineSts & NCT6687DR_FAN_CFG_CHECK_DONE) != 0)
                {
                    bool valid = (engineSts & NCT6687DR_FAN_CFG_INVALID) == 0;
                    if (!_isSimulatedMode)
                    {
                        // Wait briefly for the EC to finish closing CFG_PHASE / CFG_DONE so back-to-back
                        // multi-fan channel writes start cleanly on an idle fan-configuration engine.
                        Stopwatch settleSw = Stopwatch.StartNew();
                        while (settleSw.ElapsedMilliseconds < 60)
                        {
                            byte stAfter = ReadNuvotonReg(NCT6687DR_REG_FAN_ENGINE_STS);
                            byte rqAfter = ReadNuvotonReg(NCT6687_REG_FAN_PWM_REQUEST);
                            if ((stAfter & NCT6687DR_FAN_CFG_PHASE) == 0
                                && (rqAfter & (NCT6687DR_FAN_CFG_REQ | NCT6687DR_FAN_CFG_DONE)) == 0)
                                break;
                            Thread.Sleep(2);
                        }
                    }
                    return valid;
                }
                if (!_isSimulatedMode) Thread.Sleep(1);
                else break;
            }
            return false;
        }

        private bool TryApplyNct6687DrChannel(int physicalChannel, byte targetModeBits, byte targetPwmCmd, HardwareWriteAuthority authority)
        {
            int idx = physicalChannel - 1;
            ushort modeReg = Nct6687DrModeRegs[idx];
            ushort cmdReg = Nct6687DrPwmCmdRegs[idx];
            byte bitMask = (byte)(1 << Nct6687DrModeBits[idx]);
            byte clearMask = unchecked((byte)(~bitMask));

            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (attempt > 0 && !_isSimulatedMode) Thread.Sleep(10);

                if (!StartNct6687DrFanCfgUpdate(authority))
                    continue;

                if (!UpdateNuvotonRegBits(modeReg, clearMask, (byte)(targetModeBits & bitMask), authority))
                    continue;
                if (!WriteNuvotonReg(cmdReg, targetPwmCmd, authority))
                    continue;

                // Verify register write while EC fan-configuration phase is still unlocked (CFG_LOCK == 0)
                byte rbMode = ReadNuvotonReg(modeReg);
                byte rbCmd = ReadNuvotonReg(cmdReg);
                bool writeMatched = ((rbMode & bitMask) == (targetModeBits & bitMask) && rbCmd == targetPwmCmd);

                if (CompleteNct6687DrFanCfgUpdate(authority) && writeMatched)
                    return true;
            }
            return false;
        }

        public bool WriteNuvotonChannelDuty(int physicalChannel, int pct, HardwareWriteAuthority authority)
        {
            if (SuperIoBaseAddr == 0 || physicalChannel < 1) return false;
            if (!CanPerformHardwareWrite(authority)) return false;

            SuperIoChipSpec spec;
            if (!TryGetActiveSuperIoChipSpec(out spec) || !spec.IsNuvoton)
                return false;
            if (physicalChannel > spec.MaxPwmChannels)
                return false;
            // Defense-in-depth write choke-point guard: never allow manual PWM writes to built-in or user-protected AIO pump headers
            // regardless of profile descriptor state (Qwen4Max v1.9.0 review hardening).
            if (IsEffectiveProtectedPumpChannel(spec.Vendor, physicalChannel))
                return false;

            CaptureNuvotonBiosChannelStateIfNeeded(physicalChannel);

            int clamped = Math.Max(0, Math.Min(100, pct));
            byte duty = (clamped <= 0) ? (byte)0 : (byte)Math.Max(1, Math.Min(255, (int)Math.Round(clamped * 255.0 / 100.0)));
            int idx = physicalChannel - 1;

            if (spec.Vendor == SuperIoVendor.NuvotonNct6687Dr)
            {
                byte bitMask = (byte)(1 << Nct6687DrModeBits[idx]);
                if (TryApplyNct6687DrChannel(physicalChannel, bitMask, duty, authority))
                {
                    _nuvotonChannelWritten[physicalChannel] = true;
                    return true;
                }
                return false;
            }

            if (spec.Vendor == SuperIoVendor.NuvotonNct6687)
            {
                byte bitMask = (byte)(1 << idx);
                ushort cmdReg = Nct6687PwmCmdRegs[idx];
                if (!WriteNuvotonReg(NCT6687_REG_FAN_PWM_REQUEST, NCT668X_FAN_CFG_REQUEST, authority))
                    return false;
                if (!_isSimulatedMode) Thread.Sleep(50);

                byte curMode = ReadNuvotonReg(0xA00);
                byte nextMode = (byte)(curMode | bitMask);
                if (!WriteNuvotonReg(0xA00, nextMode, authority)) return false;
                if (!WriteNuvotonReg(cmdReg, duty, authority)) return false;
                if (!WriteNuvotonReg(NCT6687_REG_FAN_PWM_REQUEST, NCT668X_FAN_CFG_COMPLETE, authority)) return false;
                if (!_isSimulatedMode) Thread.Sleep(50);

                byte rbMode = ReadNuvotonReg(0xA00);
                byte rbCmd = ReadNuvotonReg(cmdReg);
                if ((rbMode & bitMask) != 0 && rbCmd == duty)
                {
                    _nuvotonChannelWritten[physicalChannel] = true;
                    return true;
                }
                return false;
            }

            if (spec.Vendor == SuperIoVendor.NuvotonNct679x)
            {
                ushort modeReg = Nct679xModeRegs[idx];
                ushort cmdReg = Nct679xPwmCmdRegs[idx];
                if (!WriteNuvotonReg(modeReg, 0x00, authority)) return false;
                if (!WriteNuvotonReg(cmdReg, duty, authority)) return false;

                byte rbMode = ReadNuvotonReg(modeReg);
                byte rbCmd = ReadNuvotonReg(cmdReg);
                if (rbMode == 0x00 && rbCmd == duty)
                {
                    _nuvotonChannelWritten[physicalChannel] = true;
                    return true;
                }
                return false;
            }

            return false;
        }

        /// <summary>
        /// Restores a single physical Nuvoton channel back to its exact captured untouched BIOS SmartFan
        /// mode bit/byte and original PWM command register, verifying hardware read-back.
        /// </summary>
        public bool RestoreSingleNuvotonChannelFromBiosSnapshot(int physicalChannel, HardwareWriteAuthority authority)
        {
            if (SuperIoBaseAddr == 0 || physicalChannel < 1 || physicalChannel >= _nuvotonCapturedValid.Length)
                return false;
            if (!CanPerformHardwareWrite(authority))
                return false;

            SuperIoChipSpec spec;
            if (!TryGetActiveSuperIoChipSpec(out spec) || !spec.IsNuvoton)
                return false;
            if (physicalChannel > spec.MaxPwmChannels)
                return false;
            // Defense-in-depth write choke-point guard: never allow manual PWM writes to built-in or user-protected AIO pump headers
            // regardless of profile descriptor state (Qwen4Max v1.9.0 review hardening).
            if (IsEffectiveProtectedPumpChannel(spec.Vendor, physicalChannel))
                return false;

            int idx = physicalChannel - 1;
            bool hasCap = _nuvotonCapturedValid[physicalChannel];
            byte restoreMode = hasCap ? _nuvotonCapturedMode[physicalChannel] : (byte)0x00;
            byte restorePwm = hasCap ? _nuvotonCapturedPwm[physicalChannel] : (byte)128;

            if (spec.Vendor == SuperIoVendor.NuvotonNct6687Dr)
            {
                byte bitMask = (byte)(1 << Nct6687DrModeBits[idx]);
                byte targetBit = (byte)(restoreMode & bitMask);
                if (TryApplyNct6687DrChannel(physicalChannel, targetBit, restorePwm, authority))
                {
                    _nuvotonChannelWritten[physicalChannel] = false;
                    return true;
                }
                return false;
            }

            if (spec.Vendor == SuperIoVendor.NuvotonNct6687)
            {
                byte bitMask = (byte)(1 << idx);
                ushort cmdReg = Nct6687PwmCmdRegs[idx];
                byte curMode = ReadNuvotonReg(0xA00);
                byte nextMode = (byte)((curMode & unchecked((byte)(~bitMask))) | (restoreMode & bitMask));

                if (!WriteNuvotonReg(0xA00, nextMode, authority)) return false;
                if (!WriteNuvotonReg(NCT6687_REG_FAN_PWM_REQUEST, NCT668X_FAN_CFG_REQUEST, authority)) return false;
                if (!_isSimulatedMode) Thread.Sleep(50);
                if (!WriteNuvotonReg(cmdReg, restorePwm, authority)) return false;
                if (!WriteNuvotonReg(NCT6687_REG_FAN_PWM_REQUEST, NCT668X_FAN_CFG_COMPLETE, authority)) return false;
                if (!_isSimulatedMode) Thread.Sleep(50);

                byte rbMode = ReadNuvotonReg(0xA00);
                byte rbCmd = ReadNuvotonReg(cmdReg);
                if ((rbMode & bitMask) == (restoreMode & bitMask) && rbCmd == restorePwm)
                {
                    _nuvotonChannelWritten[physicalChannel] = false;
                    return true;
                }
                return false;
            }

            if (spec.Vendor == SuperIoVendor.NuvotonNct679x)
            {
                ushort modeReg = Nct679xModeRegs[idx];
                ushort cmdReg = Nct679xPwmCmdRegs[idx];
                // If BIOS snapshot wasn't captured, fall back to SmartFan IV mode (0x05) rather than leaving manual 0%
                byte targetMode = hasCap ? restoreMode : (byte)0x05;
                if (!WriteNuvotonReg(modeReg, targetMode, authority)) return false;
                if (!WriteNuvotonReg(cmdReg, restorePwm, authority)) return false;

                byte rbMode = ReadNuvotonReg(modeReg);
                byte rbCmd = ReadNuvotonReg(cmdReg);
                if (rbMode == targetMode && rbCmd == restorePwm)
                {
                    _nuvotonChannelWritten[physicalChannel] = false;
                    return true;
                }
                return false;
            }

            return false;
        }

        /// <summary>
        /// Restores every touched or writable mapped Nuvoton Super I/O channel back to its exact
        /// captured BIOS SmartFan state (called on Reset Auto, exit, watchdog failsafe, suspend, and anti-cheat pause).
        /// </summary>
        public bool RestoreAllNuvotonChannelsToBios(HardwareWriteAuthority authority)
        {
            if (SuperIoBaseAddr == 0) return true;
            if (!CanPerformHardwareWrite(authority)) return false;

            SuperIoChipSpec spec;
            if (!TryGetActiveSuperIoChipSpec(out spec) || !spec.IsNuvoton)
                return false;

            bool allOk = true;
            for (int ch = 1; ch <= spec.MaxPwmChannels; ch++)
            {
                bool mappedWritable = false;
                if (Profile != null && Profile.FanChannels != null)
                {
                    for (int i = 0; i < Profile.FanChannels.Length; i++)
                    {
                        FanChannelDescriptor d = Profile.FanChannels[i];
                        if (d != null && d.SuperIoChannel == ch && d.IsWritable)
                        {
                            mappedWritable = true;
                            break;
                        }
                    }
                }
                if (!_nuvotonChannelWritten[ch] && !(mappedWritable && _nuvotonCapturedValid[ch]))
                    continue;

                if (!RestoreSingleNuvotonChannelFromBiosSnapshot(ch, authority))
                {
                    allOk = false;
                }
            }
            return allOk;
        }

        private void DumpNuvotonDiagnostic(StringBuilder sb)
        {
            SuperIoChipSpec spec;
            if (!TryGetActiveSuperIoChipSpec(out spec) || !spec.IsNuvoton)
                return;

            sb.AppendFormat("ChipSpec: {0} (0x{1:X4}), Vendor={2}, MaxTach={3}, MaxPwm={4}\r\n",
                spec.FullDisplayName, spec.ChipId, spec.Vendor, spec.MaxTachChannels, spec.MaxPwmChannels);

            if (spec.Vendor == SuperIoVendor.NuvotonNct6687Dr)
            {
                sb.AppendFormat("eSIO Reg 0x180=0x{0:X2}, 0xCF8(EngineSts)=0x{1:X2}, 0xA00=0x{2:X2}, 0x80F=0x{3:X2}, 0xA01=0x{4:X2}\r\n",
                    ReadNuvotonReg(0x180), ReadNuvotonReg(NCT6687DR_REG_FAN_ENGINE_STS),
                    ReadNuvotonReg(0xA00), ReadNuvotonReg(0x80F), ReadNuvotonReg(NCT6687_REG_FAN_PWM_REQUEST));
            }
            else if (spec.Vendor == SuperIoVendor.NuvotonNct6687)
            {
                sb.AppendFormat("eSIO Reg 0x180=0x{0:X2}, 0xA00=0x{1:X2}, 0xA01=0x{2:X2}\r\n",
                    ReadNuvotonReg(0x180), ReadNuvotonReg(0xA00), ReadNuvotonReg(NCT6687_REG_FAN_PWM_REQUEST));
            }

            for (int ch = 1; ch <= spec.MaxTachChannels; ch++)
            {
                string lbl;
                FanChannelRole role;
                FanThermalSource src;
                GetSuperIoChannelMetadata(spec, ch, ch, out lbl, out role, out src);
                int rpm = ReadNuvotonDirectChannelRpm(ch);
                int pct;
                bool man;
                if (ReadNuvotonChannelDuty(ch, out pct, out man))
                {
                    sb.AppendFormat("Ch{0} ({1}): RPM={2}, Duty={3}%, Mode={4}{5}\r\n",
                        ch, lbl, rpm, pct, man ? "Manual" : "BIOS Auto",
                        IsEffectiveProtectedPumpChannel(spec.Vendor, ch) ? " [Pump-Protected]" : "");
                }
                else
                {
                    sb.AppendFormat("Ch{0} ({1}): RPM={2}\r\n", ch, lbl, rpm);
                }
            }

            int cpuT, vrmT, ambT, pchT, sockT;
            ReadNuvotonTemperatures(out cpuT, out vrmT, out ambT, out pchT, out sockT);
            sb.AppendFormat("Temps: CPU={0}C, VRM/MOS={1}C, System/Amb={2}C, PCH={3}C, Socket={4}C\r\n", cpuT, vrmT, ambT, pchT, sockT);

            if (IsNuvotonEsioVendor(spec.Vendor))
            {
                sb.Append("eSIO Page 0x01 Temps (0x100..0x11E):");
                for (ushort r = 0x100; r <= 0x11E; r += 2)
                {
                    sbyte v = (sbyte)ReadNuvotonReg(r);
                    byte cfg = ReadNuvotonReg((ushort)(0x1A0 + ((r - 0x100) / 2)));
                    sb.AppendFormat(" 0x{0:X3}={1}C(cfg=0x{2:X2})", r, v, cfg);
                }
                sb.AppendLine();
            }
        }

        private string BuildNuvotonChannelSummary()
        {
            SuperIoChipSpec spec;
            if (!TryGetActiveSuperIoChipSpec(out spec) || !spec.IsNuvoton)
                return "none";

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture, "{0}@0x{1:X4} [", spec.ModelName, SuperIoBaseAddr);
            bool first = true;
            for (int ch = 1; ch <= spec.MaxTachChannels; ch++)
            {
                int rpm = ReadNuvotonDirectChannelRpm(ch);
                int pct;
                bool manual;
                bool hasDuty = ReadNuvotonChannelDuty(ch, out pct, out manual);
                if (rpm <= 0 && spec.MaxTachChannels > 8) continue; // Keep concise on 11-header boards
                if (!first) sb.Append(", ");
                first = false;
                if (hasDuty)
                    sb.AppendFormat(CultureInfo.InvariantCulture, "Ch{0}:{1}RPM/{2}%({3})", ch, rpm, pct, manual ? "Man" : "Auto");
                else
                    sb.AppendFormat(CultureInfo.InvariantCulture, "Ch{0}:{1}RPM", ch, rpm);
            }
            sb.Append("]");
            return sb.ToString();
        }
    }
}
