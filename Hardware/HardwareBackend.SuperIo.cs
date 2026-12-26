using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MiniFanControl
{
    public struct SuperIoChipSpec
    {
        public ushort ChipId;
        public string ModelName;
        public SuperIoVendor Vendor;
        public int MaxTachChannels;
        public int MaxPwmChannels;
        public bool Use8665PwmMap;    // ITE: true: {0x15,0x16,0x17,0x1E,0x1F,0x92}; false: {0x15,0x16,0x17,0x7F,0xA7,0xAF}
        public bool Use8665Fan6Tach;  // ITE: true: Ch6 tach 0x93/0x94 (IT8625E/IT8665E); false: 0x4C/0x4D
        public bool UseNct6797PwmOut; // Nuvoton NCT6797D/6798D/6799D/6701D: Ch6/7 PWM out at 0xA09/0xB09

        public bool IsNuvoton
        {
            get
            {
                return Vendor == SuperIoVendor.NuvotonNct679x
                    || Vendor == SuperIoVendor.NuvotonNct6687
                    || Vendor == SuperIoVendor.NuvotonNct6687Dr;
            }
        }

        public string FullDisplayName
        {
            get
            {
                if (string.IsNullOrEmpty(ModelName))
                    return string.Format(CultureInfo.InvariantCulture, "Super I/O 0x{0:X4}", ChipId);
                return IsNuvoton ? ("Nuvoton " + ModelName) : ("ITE " + ModelName);
            }
        }
    }

    public partial class HardwareBackend
    {
        /// <summary>
        /// Resolves the chip-specific ITE IT86xx/IT87xx or Nuvoton NCT668x/NCT679x Super I/O capability
        /// and register-map specification aligned with upstream Linux hwmon it87.c and LibreHardwareMonitor Nct677X.
        /// Explicitly excludes programmable 8051 Embedded Controllers (0x55xx such as IT5570E / IT5571).
        /// </summary>
        public static bool TryGetSuperIoChipSpec(ushort chipId, out SuperIoChipSpec spec)
        {
            return TryGetSuperIoChipSpec(chipId, null, null, null, out spec);
        }

        public static bool TryGetSuperIoChipSpec(ushort chipId, SystemHardwareInfo sysInfo, out SuperIoChipSpec spec)
        {
            return TryGetSuperIoChipSpec(
                chipId,
                sysInfo != null ? sysInfo.Manufacturer : null,
                sysInfo != null ? sysInfo.ProductName : null,
                sysInfo != null ? sysInfo.BaseBoard : null,
                out spec);
        }

        public static bool TryGetSuperIoChipSpec(ushort chipId, string manufacturer, string productName, string baseBoard, out SuperIoChipSpec spec)
        {
            spec = default(SuperIoChipSpec);
            switch (chipId)
            {
                // 5-tach / 5-PWM chips using IT87_REG_PWM_8665 ({0x15,0x16,0x17,0x1E,0x1F})
                case 0x8613:
                    spec = new SuperIoChipSpec { ChipId = 0x8613, ModelName = "IT8613E", Vendor = SuperIoVendor.Ite, MaxTachChannels = 5, MaxPwmChannels = 5, Use8665PwmMap = true, Use8665Fan6Tach = false };
                    return true;
                case 0x8622:
                    spec = new SuperIoChipSpec { ChipId = 0x8622, ModelName = "IT8622E", Vendor = SuperIoVendor.Ite, MaxTachChannels = 5, MaxPwmChannels = 5, Use8665PwmMap = true, Use8665Fan6Tach = false };
                    return true;

                // 6-tach / 6-PWM chips using IT87_REG_PWM_8665 ({0x15,0x16,0x17,0x1E,0x1F,0x92}) & IT87_REG_FAN_8665 (Ch6=0x93/0x94)
                case 0x8625:
                    spec = new SuperIoChipSpec { ChipId = 0x8625, ModelName = "IT8625E", Vendor = SuperIoVendor.Ite, MaxTachChannels = 6, MaxPwmChannels = 6, Use8665PwmMap = true, Use8665Fan6Tach = true };
                    return true;
                case 0x8665:
                    spec = new SuperIoChipSpec { ChipId = 0x8665, ModelName = "IT8665E", Vendor = SuperIoVendor.Ite, MaxTachChannels = 6, MaxPwmChannels = 6, Use8665PwmMap = true, Use8665Fan6Tach = true };
                    return true;

                // 3-tach / 3-PWM chip in the IT8665 family
                case 0x8655:
                    spec = new SuperIoChipSpec { ChipId = 0x8655, ModelName = "IT8655E", Vendor = SuperIoVendor.Ite, MaxTachChannels = 3, MaxPwmChannels = 3, Use8665PwmMap = true, Use8665Fan6Tach = true };
                    return true;

                // 6-tach / 6-PWM chips using conventional IT87_REG_PWM ({0x15,0x16,0x17,0x7F,0xA7,0xAF}) & Ch6 tach 0x4C/0x4D
                case 0x8620:
                    spec = new SuperIoChipSpec { ChipId = 0x8620, ModelName = "IT8620E", Vendor = SuperIoVendor.Ite, MaxTachChannels = 6, MaxPwmChannels = 6, Use8665PwmMap = false, Use8665Fan6Tach = false };
                    return true;
                case 0x8628:
                    spec = new SuperIoChipSpec { ChipId = 0x8628, ModelName = "IT8628E", Vendor = SuperIoVendor.Ite, MaxTachChannels = 6, MaxPwmChannels = 6, Use8665PwmMap = false, Use8665Fan6Tach = false };
                    return true;
                case 0x8686:
                    spec = new SuperIoChipSpec { ChipId = 0x8686, ModelName = "IT8686E", Vendor = SuperIoVendor.Ite, MaxTachChannels = 6, MaxPwmChannels = 6, Use8665PwmMap = false, Use8665Fan6Tach = false };
                    return true;
                case 0x8688:
                    spec = new SuperIoChipSpec { ChipId = 0x8688, ModelName = "IT8688E", Vendor = SuperIoVendor.Ite, MaxTachChannels = 6, MaxPwmChannels = 6, Use8665PwmMap = false, Use8665Fan6Tach = false };
                    return true;
                case 0x8689:
                    spec = new SuperIoChipSpec { ChipId = 0x8689, ModelName = "IT8689E", Vendor = SuperIoVendor.Ite, MaxTachChannels = 6, MaxPwmChannels = 6, Use8665PwmMap = false, Use8665Fan6Tach = false };
                    return true;
                case 0x8696:
                    spec = new SuperIoChipSpec { ChipId = 0x8696, ModelName = "IT8696E", Vendor = SuperIoVendor.Ite, MaxTachChannels = 6, MaxPwmChannels = 6, Use8665PwmMap = false, Use8665Fan6Tach = false };
                    return true;

                // 5-tach / 3-PWM legacy IT87xx chips (Ch4 & Ch5 are tachometer-only)
                case 0x8720:
                    spec = new SuperIoChipSpec { ChipId = 0x8720, ModelName = "IT8720F", Vendor = SuperIoVendor.Ite, MaxTachChannels = 5, MaxPwmChannels = 3, Use8665PwmMap = false, Use8665Fan6Tach = false };
                    return true;
                case 0x8721:
                    spec = new SuperIoChipSpec { ChipId = 0x8721, ModelName = "IT8721F", Vendor = SuperIoVendor.Ite, MaxTachChannels = 5, MaxPwmChannels = 3, Use8665PwmMap = false, Use8665Fan6Tach = false };
                    return true;
                case 0x8728:
                    spec = new SuperIoChipSpec { ChipId = 0x8728, ModelName = "IT8728F", Vendor = SuperIoVendor.Ite, MaxTachChannels = 5, MaxPwmChannels = 3, Use8665PwmMap = false, Use8665Fan6Tach = false };
                    return true;

                // 3-tach / 3-PWM legacy IT87xx chips
                case 0x8733:
                    spec = new SuperIoChipSpec { ChipId = 0x8733, ModelName = "IT8733E", Vendor = SuperIoVendor.Ite, MaxTachChannels = 3, MaxPwmChannels = 3, Use8665PwmMap = false, Use8665Fan6Tach = false };
                    return true;
                case 0x8771:
                    spec = new SuperIoChipSpec { ChipId = 0x8771, ModelName = "IT8771E", Vendor = SuperIoVendor.Ite, MaxTachChannels = 3, MaxPwmChannels = 3, Use8665PwmMap = false, Use8665Fan6Tach = false };
                    return true;
                case 0x8772:
                    spec = new SuperIoChipSpec { ChipId = 0x8772, ModelName = "IT8772E", Vendor = SuperIoVendor.Ite, MaxTachChannels = 3, MaxPwmChannels = 3, Use8665PwmMap = false, Use8665Fan6Tach = false };
                    return true;

                default:
                    return TryGetNuvotonChipSpec(chipId, manufacturer, productName, baseBoard, out spec);
            }
        }

        public static int GetSuperIoMaxPwmChannels(ushort chipId)
        {
            SuperIoChipSpec spec;
            return TryGetSuperIoChipSpec(chipId, out spec) ? spec.MaxPwmChannels : 3;
        }

        public static int GetSuperIoMaxTachChannels(ushort chipId)
        {
            SuperIoChipSpec spec;
            return TryGetSuperIoChipSpec(chipId, out spec) ? spec.MaxTachChannels : 5;
        }

        /// <summary>
        /// Returns true when the detected LPC Super I/O Chip ID belongs to a datasheet-standardized
        /// ITE IT86xx / IT87xx hardware monitor family with a verified chip-specific capability entry.
        /// Explicitly excludes programmable 8051 Embedded Controllers (0x55xx such as IT5570E / IT5571).
        /// </summary>
        public static bool IsSupportedStandardSuperIoChip(ushort chipId)
        {
            SuperIoChipSpec spec;
            return TryGetSuperIoChipSpec(chipId, out spec);
        }

        public static bool ProbeSuperIo(ushort cfgPort, out ushort chipId, out ushort hwBase, bool allowConfigWrites = false)
        {
            chipId = 0;
            hwBase = 0;
            using (var lockScope = EcBusMutex.AcquireEc(40))
            {
                if (!lockScope.Acquired) return false; // Fail-closed: synchronize discovery with HWiNFO / LibreHardwareMonitor
                ushort valPort = (ushort)(cfgPort + 1);
                bool usePawnLpc = (NativeInpOut.ActiveDriver == HardwareDriverEngine.PawnIO && PawnIoDriver.HasLpcModule);
                try
                {
                    if (usePawnLpc)
                    {
                        PawnIoDriver.TrySelectSuperIoSlot(cfgPort == 0x4E ? 1 : 0);
                    }

                    // IT87 enter sequence: 0x87, 0x01, 0x55, (0xAA on 0x4E, 0x55 on 0x2E)
                    WritePortByte(cfgPort, 0x87);
                    WritePortByte(cfgPort, 0x01);
                    WritePortByte(cfgPort, 0x55);
                    WritePortByte(cfgPort, (byte)(cfgPort == 0x4E ? 0xAA : 0x55));

                    // Read Chip ID (Register 0x20, 0x21)
                    WritePortByte(cfgPort, 0x20);
                    byte idHi = ReadPortByte(valPort);
                    WritePortByte(cfgPort, 0x21);
                    byte idLo = ReadPortByte(valPort);
                    ushort id = (ushort)((idHi << 8) | idLo);

                    if (id != 0 && id != 0xFFFF && (idHi == 0x86 || idHi == 0x87 || idHi == 0x55 || id == 0x8733))
                    {
                        chipId = id;
                        // Select Logical Device 4 (Hardware Monitor)
                        WritePortByte(cfgPort, 0x07);
                        WritePortByte(valPort, 0x04);

                        // Read Base Address (Register 0x60, 0x61) configured by BIOS
                        WritePortByte(cfgPort, 0x60);
                        byte baseHi = ReadPortByte(valPort);
                        WritePortByte(cfgPort, 0x61);
                        byte baseLo = ReadPortByte(valPort);
                        ushort candidateBase = (ushort)((baseHi << 8) | baseLo);

                        // PawnIO LpcIO.bin only permits ioctl_pio_inb/outb on BARs discovered via ioctl_find_bars
                        // while the Super I/O chip is in config mode. Re-select LDN 4 afterwards since find_bars scans LDNs.
                        if (usePawnLpc)
                        {
                            PawnIoDriver.TryFindSuperIoBars();
                            WritePortByte(cfgPort, 0x07);
                            WritePortByte(valPort, 0x04);
                        }

                        bool verified = (candidateBase != 0 && candidateBase != 0xFFFF && VerifyIt87HwBase(candidateBase, allowConfigWrites));

                        // Only reprogram base address or activate LDN4 if explicitly allowed for an active verified profile
                        if (!verified && allowConfigWrites)
                        {
                            WritePortByte(cfgPort, 0x07);
                            WritePortByte(valPort, 0x04);
                            WritePortByte(cfgPort, 0x30);
                            byte actVal = ReadPortByte(valPort);
                            if ((actVal & 0x01) == 0)
                            {
                                WritePortByte(valPort, 0x01);
                            }

                            // Some motherboards (e.g. TOPC TS-12C, Ryzen AI 9 HX 370) do not decode default 0x0290,
                            // but forward specific LPC port ranges (0x0A30 / 0x0A00 / 0x0A10 / 0x0A20) via FCH.
                            ushort[] candidates = new ushort[] { 0x0A30, 0x0A00, 0x0A10, 0x0A20, 0x0290, 0x02A0 };
                            foreach (ushort cand in candidates)
                            {
                                WritePortByte(cfgPort, 0x07);
                                WritePortByte(valPort, 0x04);
                                WritePortByte(cfgPort, 0x60);
                                WritePortByte(valPort, (byte)(cand >> 8));
                                WritePortByte(cfgPort, 0x61);
                                WritePortByte(valPort, (byte)(cand & 0xFF));
                                if (usePawnLpc)
                                {
                                    PawnIoDriver.TryFindSuperIoBars();
                                    WritePortByte(cfgPort, 0x07);
                                    WritePortByte(valPort, 0x04);
                                }
                                if (VerifyIt87HwBase(cand, true))
                                {
                                    candidateBase = cand;
                                    verified = true;
                                    break;
                                }
                            }
                        }

                        if (verified)
                        {
                            hwBase = candidateBase;
                            if (allowConfigWrites)
                            {
                                // Ensure monitor operations are started (Bit 0 of Reg 0x00)
                                ushort ap = (ushort)(hwBase + 5);
                                ushort dp = (ushort)(hwBase + 6);
                                WritePortByte(ap, 0x00);
                                byte cfg0 = ReadPortByte(dp);
                                if (cfg0 != 0xFF && (cfg0 & 0x01) == 0)
                                {
                                    WritePortByte(dp, (byte)(cfg0 | 0x01));
                                }

                                // Ensure 16-bit TachMode is enabled on the hardware monitor
                                WritePortByte(ap, 0x0C);
                                byte tMode = ReadPortByte(dp);
                                if (tMode != 0xFF && (tMode & 0x07) != 0x07)
                                {
                                    WritePortByte(dp, (byte)(tMode | 0x07));
                                }

                                // Ensure temperature sensor channels 1, 2, 3 are enabled in Reg 0x51
                                WritePortByte(ap, 0x51);
                                byte tEn = ReadPortByte(dp);
                                if (tEn != 0xFF && (tEn & 0x07) != 0x07)
                                {
                                    WritePortByte(dp, (byte)(tEn | 0x07));
                                }
                            }

                            // Exit config mode
                            WritePortByte(cfgPort, 0x02);
                            WritePortByte(valPort, 0x02);
                            return true;
                        }

                        // Exit config mode on failed verification
                        WritePortByte(cfgPort, 0x02);
                        WritePortByte(valPort, 0x02);
                        return false;
                    }

                    // Try Nuvoton enter sequence: 0x87, 0x87
                    WritePortByte(cfgPort, 0x87);
                    WritePortByte(cfgPort, 0x87);
                    WritePortByte(cfgPort, 0x20);
                    idHi = ReadPortByte(valPort);
                    WritePortByte(cfgPort, 0x21);
                    idLo = ReadPortByte(valPort);
                    id = (ushort)((idHi << 8) | idLo);

                    // Supported Nuvoton NCT668x (eSIO: 0xD592/0xD440/0xC732) & NCT679x/6779/6701 (Banked: 0xD42B/0xD802/0xD806/etc.)
                    if (id != 0 && id != 0xFFFF && IsNuvotonSuperIoChip(id))
                    {
                        chipId = id;
                        // Discover PawnIO LpcIO BARs while chip is in config mode before selecting LDN 0x0B
                        if (usePawnLpc)
                        {
                            PawnIoDriver.TryFindSuperIoBars();
                        }

                        // Select LDN 0x0B (Winbond / Nuvoton Hardware Monitor & EC Space)
                        WritePortByte(cfgPort, 0x07);
                        WritePortByte(valPort, NUVOTON_HWMON_LDN);
                        WritePortByte(cfgPort, 0x60);
                        byte nBaseHi = ReadPortByte(valPort);
                        WritePortByte(cfgPort, 0x61);
                        byte nBaseLo = ReadPortByte(valPort);
                        ushort nBase = (ushort)((nBaseHi << 8) | nBaseLo);

                        Thread.Sleep(1);
                        WritePortByte(cfgPort, 0x60);
                        byte vBaseHi = ReadPortByte(valPort);
                        WritePortByte(cfgPort, 0x61);
                        byte vBaseLo = ReadPortByte(valPort);
                        ushort nBaseVerify = (ushort)((vBaseHi << 8) | vBaseLo);

                        // NCT6701D (0xD806) may expose runtime base on alternate 0x64/0x65 register pair
                        if (id == 0xD806 && nBase == nBaseVerify && (nBase < 0x0100 || (nBase & 0xF007) != 0))
                        {
                            WritePortByte(cfgPort, 0x64);
                            nBaseHi = ReadPortByte(valPort);
                            WritePortByte(cfgPort, 0x65);
                            nBaseLo = ReadPortByte(valPort);
                            nBase = (ushort)((nBaseHi << 8) | nBaseLo);
                            nBaseVerify = nBase;
                        }

                        // Exit Nuvoton config mode BEFORE probing runtime HWM / eSIO ports
                        WritePortByte(cfgPort, 0xAA);

                        if (nBase == nBaseVerify && VerifyNuvotonHwBase(id, nBase))
                        {
                            hwBase = nBase;
                            return true;
                        }
                        return false;
                    }

                    WritePortByte(cfgPort, 0xAA);
                }
                catch (Exception)
                {
                    // Super I/O discovery safely aborted on port access contention
                }
                return false;
            }
        }

        public static bool VerifyIt87HwBase(ushort baseAddr, bool allowConfigWrites = false)

        {

            if (baseAddr == 0 || baseAddr == 0xFFFF) return false;

            try

            {

                ushort addrPort = (ushort)(baseAddr + 5);

                ushort dataPort = (ushort)(baseAddr + 6);

                WritePortByte(addrPort, 0x58); // VENDOR_ID_REGISTER

                byte vendorId = ReadPortByte(dataPort);

                if (vendorId == 0x90 || vendorId == 0x7F)

                {

                    WritePortByte(addrPort, 0x00); // CONFIGURATION_REGISTER

                    byte cfg = ReadPortByte(dataPort);

                    if (cfg != 0xFF)

                    {

                        if (allowConfigWrites && (cfg & 0x01) == 0)

                        {

                            WritePortByte(dataPort, (byte)(cfg | 0x01));

                        }

                        return true;

                    }

                }

            }

            catch (Exception)
            {
                // Non-existent or unresponsive hardware monitor base address candidate
            }

            return false;

        }

        public static bool VerifySuperIoHwBase(ushort chipId, ushort baseAddr, bool allowConfigWrites = false)
        {
            if (IsNuvotonSuperIoChip(chipId))
                return VerifyNuvotonHwBase(chipId, baseAddr);
            return VerifyIt87HwBase(baseAddr, allowConfigWrites);
        }

        private static string GetWritableDiagnosticPath(string fileName)
        {
            return AppPaths.GetWritablePath(fileName);
        }

        public void DumpSuperIoDiagnostic(string logFile)

        {

            try

            {

                StringBuilder sb = new StringBuilder();

                sb.AppendLine("=== SUPER I/O & FAN CONTROL DIAGNOSTIC ===");

                sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

                sb.AppendLine("AccessMethod: " + AccessMethodName);

                sb.AppendLine(string.Format("SuperIoChipId: 0x{0:X4}, SuperIoBaseAddr: 0x{1:X4}", SuperIoChipId, SuperIoBaseAddr));

                using (var lockScope = EcBusMutex.AcquireEc(40))
                {
                    if (!lockScope.Acquired) return;

                    // Only probe fallback candidate bases if an active Super I/O base hasn't already been verified
                    if (SuperIoBaseAddr == 0)
                    {
                        ushort[] cands = new ushort[] { 0x0A00, 0x0290, 0x0A10, 0x0A20, 0x0A30, 0x02A0 };
                        foreach (ushort c in cands)
                        {
                            ushort ap = (ushort)(c + 5);
                            ushort dp = (ushort)(c + 6);
                            WritePortByte(ap, 0x58);
                            byte v58 = ReadPortByte(dp);
                            WritePortByte(ap, 0x00);
                            byte v00 = ReadPortByte(dp);
                            sb.AppendFormat("Candidate Base 0x{0:X4}: Reg 0x58=0x{1:X2}, Reg 0x00=0x{2:X2} (Verified: {3})\r\n", c, v58, v00, (v58 == 0x90 || v58 == 0x7F));
                        }
                    }

                    if (SuperIoBaseAddr != 0)
                    {
                        sb.AppendLine("--- Active HW Monitor Registers ---");
                        if (IsActiveSuperIoNuvoton)
                        {
                            DumpNuvotonDiagnostic(sb);
                        }
                        else
                        {
                            byte reg0C = ReadSuperIoHwReg(0x0C);
                            byte reg0B = ReadSuperIoHwReg(0x0B);
                            byte reg13 = ReadSuperIoHwReg(0x13);
                            byte reg14 = ReadSuperIoHwReg(0x14);
                            byte reg15 = ReadSuperIoHwReg(0x15);
                            byte reg16 = ReadSuperIoHwReg(0x16);
                            byte reg17 = ReadSuperIoHwReg(0x17);
                            byte reg63 = ReadSuperIoHwReg(0x63);
                            byte reg6B = ReadSuperIoHwReg(0x6B);
                            byte reg73 = ReadSuperIoHwReg(0x73);
                            byte t29 = ReadSuperIoHwReg(0x29);
                            byte t2A = ReadSuperIoHwReg(0x2A);
                            byte t2B = ReadSuperIoHwReg(0x2B);
                            byte t2C = ReadSuperIoHwReg(0x2C);

                            SuperIoChipSpec dumpSpec;
                            bool hasDumpSpec = TryGetSuperIoChipSpec(SuperIoChipId, out dumpSpec);
                            if (hasDumpSpec)
                            {
                                sb.AppendFormat("ChipSpec: {0}, MaxTach={1}, MaxPwm={2}, PwmCtrlMap={3}, Fan6Tach={4}\r\n",
                                    dumpSpec.ModelName, dumpSpec.MaxTachChannels, dumpSpec.MaxPwmChannels,
                                    dumpSpec.Use8665PwmMap ? "IT8665(0x1E/0x1F/0x92)" : "Standard(0x7F/0xA7/0xAF)",
                                    dumpSpec.Use8665Fan6Tach ? "0x93/0x94" : "0x4C/0x4D");
                            }
                            sb.AppendFormat("Reg 0x0C (TachMode)=0x{0:X2}, 0x0B (Divisor)=0x{1:X2}, 0x13 (MainCtrl)=0x{2:X2}, 0x14 (FanCtl)=0x{3:X2} (Polarity={4})\r\n",
                                reg0C, reg0B, reg13, reg14, ((reg14 & 0x80) == 0 && reg14 != 0xFF) ? "Active-Low/Inverted" : "Active-High/Direct");
                            int maxDumpCh = hasDumpSpec ? dumpSpec.MaxTachChannels : 6;
                            for (int ch = 1; ch <= maxDumpCh; ch++)
                            {
                                byte tLsb, tMsb;
                                TryGetSuperIoTachRegisters(SuperIoChipId, ch, out tLsb, out tMsb);
                                byte pCtl, pExt;
                                if (TryGetSuperIoPwmRegisters(SuperIoChipId, ch, out pCtl, out pExt))
                                {
                                    sb.AppendFormat("Fan {0}: PWM(0x{1:X2})=0x{2:X2}, ExtPWM(0x{3:X2})=0x{4:X2}, Tach(0x{5:X2}/0x{6:X2})=0x{7:X2}/0x{8:X2} -> RPM={9}\r\n",
                                        ch, pCtl, ReadSuperIoHwReg(pCtl), pExt, ReadSuperIoHwReg(pExt),
                                        tLsb, tMsb, ReadSuperIoHwReg(tLsb), ReadSuperIoHwReg(tMsb), ReadSuperIoDirectChannelRpm(ch));
                                }
                                else
                                {
                                    sb.AppendFormat("Fan {0}: [Tach-Only] Tach(0x{1:X2}/0x{2:X2})=0x{3:X2}/0x{4:X2} -> RPM={5}\r\n",
                                        ch, tLsb, tMsb, ReadSuperIoHwReg(tLsb), ReadSuperIoHwReg(tMsb), ReadSuperIoDirectChannelRpm(ch));
                                }
                            }
                            sb.AppendFormat("Temps: 0x29={0}C (Temp1), 0x2A={1}C (Temp2), 0x2B={2}C (Temp3/CPU), 0x2C={3}C (Temp4/Amb)\r\n", t29, t2A, t2B, t2C);
                        }
                    }
                }

                File.WriteAllText(logFile, sb.ToString());

            }

            catch { }

        }

        public byte ReadSuperIoHwReg(byte reg)

        {

            if (_isSimulatedMode) return _simulatedSioRegs[reg];

            if (SuperIoBaseAddr == 0) return 0xFF;

            try

            {

                ushort addrPort = (ushort)(SuperIoBaseAddr + 5);

                ushort dataPort = (ushort)(SuperIoBaseAddr + 6);

                WritePortByte(addrPort, reg);

                return ReadPortByte(dataPort);

            }

            catch (Exception)
            {
                // InpOut driver access blocked or port unmapped; return safe 0xFF
                return 0xFF;
            }

        }

        private bool _simulatedReg14Configured = false;
        private bool? _sioPolarityOverride = null;
        private bool? _lastKnownSioInverted = null;

        public void SetSuperIoPolarityOverride(bool? inverted)
        {
            _sioPolarityOverride = inverted;
        }

        public void ResetSuperIoPolarityCache()
        {
            _lastKnownSioInverted = null;
        }

        /// <summary>
        /// Reads ITE IT8613E / IT87xx Register 0x14 (IT87_REG_FAN_CTL) Bit 7 (PWM_POL):
        /// - Bit 7 = 1 (Active High, e.g. 0xC7): Direct polarity (0x00 = 0% stop, 0xFF = 100% full speed)
        /// - Bit 7 = 0 (Active Low / chip reset default after sleep/resume): Inverted polarity (0x00 = 100% full, 0xFF = 0% stop)
        /// Dynamically tracking Reg 0x14 prevents fans running backwards if BIOS or Modern Standby resets Bit 7.
        /// If Reg 0x14 transiently reads 0xFF (bus contention or S0ix reset), falls back to the last valid polarity.
        /// </summary>
        public bool IsSuperIoPwmInverted()
        {
            if (SuperIoBaseAddr == 0) return false;
            if (_sioPolarityOverride.HasValue) return _sioPolarityOverride.Value;
            byte reg14 = ReadSuperIoHwReg(0x14);
            if (reg14 == 0xFF) return _lastKnownSioInverted.HasValue ? _lastKnownSioInverted.Value : false;
            if (_isSimulatedMode && !_simulatedReg14Configured) return false;
            bool inverted = (reg14 & 0x80) == 0;
            _lastKnownSioInverted = inverted;
            return inverted;
        }

        public static byte EncodeSuperIoDuty(int pct, bool inverted)
        {
            byte direct = (pct <= 0) ? (byte)0 : (byte)Math.Max(1, Math.Min(255, (pct * 255) / 100));
            return inverted ? (byte)(255 - direct) : direct;
        }

        public static int DecodeSuperIoDutyPct(byte extReg, bool inverted)
        {
            int effective = inverted ? (255 - extReg) : extReg;
            return Math.Max(0, Math.Min(100, (int)Math.Round(effective * 100.0 / 255.0)));
        }

        private DateTime _lastSioAutoRecoverUtc = DateTime.MinValue;

        public bool WriteSuperIoHwReg(byte reg, byte val)
        {
            return WriteSuperIoHwReg(reg, val, HardwareWriteAuthority.Normal);
        }

        public bool WriteSuperIoHwReg(byte reg, byte val, HardwareWriteAuthority authority)
        {
            if (SuperIoBaseAddr == 0) return false;
            if (!CanPerformHardwareWrite(authority)) return false; // Fail-closed write authorization gate
            if (_isSimulatedMode)
            {
                if (SimulateSuperIoWriteFailure) return false;
                _simulatedSioRegs[reg] = val;
                if (reg == 0x14) _simulatedReg14Configured = true;
                return true;
            }
            try
            {
                ushort addrPort = (ushort)(SuperIoBaseAddr + 5);
                ushort dataPort = (ushort)(SuperIoBaseAddr + 6);
                WritePortByte(addrPort, reg);
                WritePortByte(dataPort, val);
                byte readBack = ReadSuperIoHwReg(reg);
                if (readBack != val)
                {
                    System.Threading.Thread.Sleep(1);
                    readBack = ReadSuperIoHwReg(reg);
                }
                if (readBack == val) return true;

                // Self-healing Modern Standby (S0ix) recovery:
                // When Windows 11 enters/exits S0ix sleep without a legacy S3 Resume broadcast,
                // ITE IT8613E resets LDN4 (0x0A30) so reads return 0xFF. Re-probe Super I/O +
                // PawnIO LpcIO BARs (throttled to once per 5s) and retry the write once.
                if (readBack == 0xFF && val != 0xFF && (DateTime.UtcNow - _lastSioAutoRecoverUtc).TotalSeconds >= 5.0)
                {
                    _lastSioAutoRecoverUtc = DateTime.UtcNow;
                    WatchdogSupervisor.LogWatchdogEvent(string.Format(
                        "Super I/O write read-back returned 0xFF on reg 0x{0:X2} (possible S0ix reset) — reinitializing Super I/O & PawnIO BARs.", reg));
                    ReinitializeHardwareAfterResume();
                    if (SuperIoBaseAddr != 0)
                    {
                        addrPort = (ushort)(SuperIoBaseAddr + 5);
                        dataPort = (ushort)(SuperIoBaseAddr + 6);
                        WritePortByte(addrPort, reg);
                        WritePortByte(dataPort, val);
                        readBack = ReadSuperIoHwReg(reg);
                        if (readBack != val)
                        {
                            System.Threading.Thread.Sleep(1);
                            readBack = ReadSuperIoHwReg(reg);
                        }
                        return (readBack == val);
                    }
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        private int _latchedSioFan1Channel = 0; // 0=auto, 1=Ch1 (0x0D/0x18), 2=Ch2 (0x0E/0x19)
        private int _latchedSioFan2Channel = 0; // 0=auto, 3=Ch3 (0x0F/0x1A), 2=Ch2 (0x0E/0x19)

        public void ResetSuperIoChannelLatch()
        {
            _latchedSioFan1Channel = 0;
            _latchedSioFan2Channel = 0;
        }

        public int ReadSuperIoFanRpm(int fanIndex)

        {

            if (SuperIoBaseAddr == 0 || fanIndex < 1 || fanIndex > 6) return 0;

            try

            {

                // Ensure 16-bit tachometer mode (0x0C) and tachometer input enables (0x13) ONLY when hardware writes are authorized:
                if (CanPerformHardwareWrite(HardwareWriteAuthority.Normal))
                {
                    byte modeReg = ReadSuperIoHwReg(0x0C);
                    if (modeReg != 0xFF && (modeReg & 0x3F) != 0x3F)
                    {
                        WriteSuperIoHwReg(0x0C, (byte)(modeReg | 0x3F));
                    }

                    byte mainCtrl = ReadSuperIoHwReg(0x13);
                    if (mainCtrl != 0xFF && (mainCtrl & 0x77) != 0x77)
                    {
                        WriteSuperIoHwReg(0x13, (byte)(mainCtrl | 0x77));
                    }
                }

                // Atomic double-read latching to prevent high/low byte counter rollover tearing
                Func<byte, byte, int> evalTach16 = (lsbReg, msbReg) =>
                {
                    byte hi1 = ReadSuperIoHwReg(msbReg);
                    byte lo1 = ReadSuperIoHwReg(lsbReg);
                    byte hi2 = ReadSuperIoHwReg(msbReg);
                    byte lo = (hi1 == hi2) ? lo1 : ReadSuperIoHwReg(lsbReg);
                    byte hi = hi2;
                    int raw = (hi << 8) | lo;
                    if (raw <= 0 || raw >= 0xFFFF) return 0;
                    // Valid raw 16-bit counter window for blowers (72 .. 6750 -> ~100 .. 9375 RPM)
                    if (raw < 72 || raw > 6750) return 0;
                    int rpm = (int)(1.35e6f / (raw * 2));
                    if (rpm < 100 || rpm >= MAX_VALID_TACH_RPM) return 0;
                    return rpm;
                };

                int rawRpm = 0;
                if (fanIndex == 1)
                {
                    // Primary APU blower: Channel 1 (0x0D / 0x18) = HWiNFO64 "CPU".
                    // Latch observed wiring so a stopped fan reports genuine 0 RPM instead of mirroring Channel 2.
                    int ch1 = evalTach16(0x0D, 0x18);
                    if (ch1 > 0)
                    {
                        _latchedSioFan1Channel = 1;
                        rawRpm = ch1;
                    }
                    else if (_latchedSioFan1Channel == 1)
                    {
                        rawRpm = 0;
                    }
                    else if (_latchedSioFan2Channel != 2)
                    {
                        int ch2 = evalTach16(0x0E, 0x19);
                        if (ch2 > 0)
                        {
                            _latchedSioFan1Channel = 2;
                            rawRpm = ch2;
                        }
                    }

                    if (rawRpm > 0)
                    {
                        lock (_filterLock)
                        {
                            _fan1FilterWindow.Add(rawRpm);
                            if (_fan1FilterWindow.Count > 3) _fan1FilterWindow.RemoveAt(0);
                            var sorted = new List<int>(_fan1FilterWindow); sorted.Sort();
                            return sorted[sorted.Count / 2]; // 3-sample median filter
                        }
                    }
                    lock (_filterLock)
                    {
                        _fan1FilterWindow.Clear();
                    }
                    return 0;
                }
                else if (fanIndex == 2)
                {
                    // Secondary Sys blower: Channel 3 (0x0F / 0x1A) = HWiNFO64 "Power".
                    // Never fall back to Channel 2 if Channel 3 has been observed active or Channel 2 is owned by Fan 1
                    // (e.g. TS-12C / KTHIN K8 where APU=Ch2 and Sys=Ch3).
                    int ch3 = evalTach16(0x0F, 0x1A);
                    if (ch3 > 0)
                    {
                        _latchedSioFan2Channel = 3;
                        rawRpm = ch3;
                    }
                    else if (_latchedSioFan2Channel == 3)
                    {
                        rawRpm = 0;
                    }
                    else if (_latchedSioFan1Channel != 2)
                    {
                        int ch2 = evalTach16(0x0E, 0x19);
                        if (ch2 > 0)
                        {
                            _latchedSioFan2Channel = 2;
                            rawRpm = ch2;
                        }
                    }

                    if (rawRpm > 0)
                    {
                        lock (_filterLock)
                        {
                            _fan2FilterWindow.Add(rawRpm);
                            if (_fan2FilterWindow.Count > 3) _fan2FilterWindow.RemoveAt(0);
                            var sorted = new List<int>(_fan2FilterWindow); sorted.Sort();
                            return sorted[sorted.Count / 2]; // 3-sample median filter
                        }
                    }
                    lock (_filterLock)
                    {
                        _fan2FilterWindow.Clear();
                    }
                    return 0;
                }

                else if (fanIndex == 3)

                {

                    return evalTach16(0x0F, 0x1A);

                }

                else if (fanIndex == 4)

                {

                    return evalTach16(0x80, 0x81);

                }

                else if (fanIndex == 5)

                {

                    return evalTach16(0x82, 0x83);

                }

                else if (fanIndex == 6)

                {

                    return evalTach16(0x4C, 0x4D);

                }

                return 0;

            }

            catch

            {

                return 0;

            }

        }


        private readonly BiosFanStateSnapshot _biosSnapshot = new BiosFanStateSnapshot();
        private readonly bool[] _sioChannelWritten = new bool[7]; // tracks Ch1..Ch6 touched by manual/curve writes

        public bool HasCapturedBiosSmartGuardianCurve { get { return _biosSnapshot.HasCapturedSuperIo && _biosSnapshot.HasSmartGuardianCurve; } }
        public int CapturedBiosEcMode { get { return _biosSnapshot.HasCapturedEcMode ? _biosSnapshot.InitialEcMode : -1; } }

        private void CaptureInitialSuperIoBiosStateIfNeeded()
        {
            if (_biosSnapshot.HasCapturedSuperIo || SuperIoBaseAddr == 0) return;
            byte c4, e4, c5, e5, c6, e6;
            byte rCh4Ctl = TryGetSuperIoPwmRegisters(SuperIoChipId, 4, out c4, out e4) ? ReadSuperIoHwReg(c4) : (byte)0xFF;
            byte rCh4Ext = TryGetSuperIoPwmRegisters(SuperIoChipId, 4, out c4, out e4) ? ReadSuperIoHwReg(e4) : (byte)0xFF;
            byte rCh5Ctl = TryGetSuperIoPwmRegisters(SuperIoChipId, 5, out c5, out e5) ? ReadSuperIoHwReg(c5) : (byte)0xFF;
            byte rCh5Ext = TryGetSuperIoPwmRegisters(SuperIoChipId, 5, out c5, out e5) ? ReadSuperIoHwReg(e5) : (byte)0xFF;
            byte rCh6Ctl = TryGetSuperIoPwmRegisters(SuperIoChipId, 6, out c6, out e6) ? ReadSuperIoHwReg(c6) : (byte)0xFF;
            byte rCh6Ext = TryGetSuperIoPwmRegisters(SuperIoChipId, 6, out c6, out e6) ? ReadSuperIoHwReg(e6) : (byte)0xFF;
            _biosSnapshot.TryCaptureSuperIo(
                ReadSuperIoHwReg(0x15),
                ReadSuperIoHwReg(0x16),
                ReadSuperIoHwReg(0x17),
                ReadSuperIoHwReg(0x63),
                ReadSuperIoHwReg(0x6B),
                ReadSuperIoHwReg(0x73),
                rCh4Ctl,
                rCh4Ext,
                rCh5Ctl,
                rCh5Ext,
                rCh6Ctl,
                rCh6Ext);
        }

        private void CaptureInitialEcBiosStateIfNeeded()
        {
            if (_biosSnapshot.HasCapturedEcMode) return;
            if (SuperIoBaseAddr != 0 || AccessMethod == EcAccessMethod.SuperIo2E || AccessMethod == EcAccessMethod.SuperIo4E) return;
            DeviceProfile p = Profile ?? DeviceProfile.FindProfile("unknown-safe");
            if (p == null || p.IsReadOnly) return;
            _biosSnapshot.TryCaptureEcMode(ReadRegInternal(p.RegModeStatus));
        }

        public bool RestoreNativeEcAuto()
        {
            return RestoreNativeEcAuto(HardwareWriteAuthority.SafetyFailsafe);
        }

        public bool RestoreNativeEcAuto(HardwareWriteAuthority authority)
        {
            if (!CanPerformHardwareWrite(authority)) return false;
            DeviceProfile p = Profile ?? DeviceProfile.FindProfile("unknown-safe");
            if (p.IsReadOnly) return false;
            if (SuperIoBaseAddr != 0 || AccessMethod == EcAccessMethod.SuperIo2E || AccessMethod == EcAccessMethod.SuperIo4E)
            {
                return true;
            }

            WriteRegInternal(p.RegModeCmd, _biosSnapshot.ResolveEcRestoreModeCommand());
            WriteRegInternal(p.RegFan1Ctrl, 0x00);
            WriteRegInternal(p.RegFan2Ctrl, 0x00);
            if (p.RegFan3Ctrl != 0) WriteRegInternal(p.RegFan3Ctrl, 0x00);
            if (p.RegFan4Ctrl != 0) WriteRegInternal(p.RegFan4Ctrl, 0x00);

            byte f1 = ReadRegInternal(p.RegFan1Ctrl);
            byte f2 = ReadRegInternal(p.RegFan2Ctrl);
            bool f3Ok = (p.RegFan3Ctrl == 0) || (ReadRegInternal(p.RegFan3Ctrl) == 0x00);
            bool f4Ok = (p.RegFan4Ctrl == 0) || (ReadRegInternal(p.RegFan4Ctrl) == 0x00);
            return (f1 == 0x00 && f2 == 0x00 && f3Ok && f4Ok);
        }

        /// <summary>
        /// Computes the safe Super I/O manual fallback PWM percentage when handing off control
        /// (exit, crash watchdog, suspend, or anti-cheat pause).
        /// Preserves quiet 35% baseline at cool/idle temperatures while escalating to 60–75%
        /// under thermal load or anti-cheat gaming handoff so blowers never stall below cooling demand.
        /// </summary>
        public static int ComputeSafeSuperIoFallbackPct(int cpuTempC, bool thermalLoadContext)
        {
            if (cpuTempC >= 80 && cpuTempC <= 115) return 75;
            if (thermalLoadContext || (cpuTempC >= 65 && cpuTempC <= 115)) return 60;
            return 35;
        }

        public bool ApplySafeSuperIoFallback(bool thermalLoadContext = false, int? hintCpuTempC = null)
        {
            return ApplySafeSuperIoFallback(thermalLoadContext, hintCpuTempC, HardwareWriteAuthority.SafetyFailsafe);
        }

        public bool ApplySafeSuperIoFallback(bool thermalLoadContext, int? hintCpuTempC, HardwareWriteAuthority authority)
        {
            if (!CanPerformHardwareWrite(authority)) return false;
            if (SuperIoBaseAddr == 0) return true;
            if (IsActiveSuperIoNuvoton)
                return RestoreAllNuvotonChannelsToBios(authority);

            bool allOk = true;
            byte mainCtrl = ReadSuperIoHwReg(0x13);
            if ((mainCtrl & 0x77) != 0x77)
            {
                if (!WriteSuperIoHwReg(0x13, (byte)(mainCtrl | 0x77), authority)) allOk = false;
            }
            byte modeReg = ReadSuperIoHwReg(0x0C);
            if ((modeReg & 0x3F) != 0x3F)
            {
                if (!WriteSuperIoHwReg(0x0C, (byte)(modeReg | 0x3F), authority)) allOk = false;
            }
            ushort addrPort = (ushort)(SuperIoBaseAddr + 5);
            ushort dataPort = (ushort)(SuperIoBaseAddr + 6);

            // If the motherboard BIOS originally booted with SmartGuardian / Custom BIOS Fan Curve
            // active (Bit 7 = 1 on Reg 0x15..0x17), faithfully restore the exact captured BIOS registers
            // so the user's BIOS fan curve resumes immediately.
            // Otherwise (factory BIOS booted with Reg 0x15..0x17 == 0x00 Extended PWM mode, e.g. TS-12C / EVO-X1),
            // keep Bit 7 = 0 (setting Bit 7 = 1 on unconfigured thermal diodes blasts 100%) and write a safe
            // temperature-aware fallback duty into 0x63 / 0x6B / 0x73.
            if (_biosSnapshot.HasCapturedSuperIo && _biosSnapshot.HasSmartGuardianCurve)
            {
                byte r15 = (_biosSnapshot.SioReg15 != 0xFF) ? _biosSnapshot.SioReg15 : (byte)0x00;
                byte r16 = (_biosSnapshot.SioReg16 != 0xFF) ? _biosSnapshot.SioReg16 : (byte)0x00;
                byte r17 = (_biosSnapshot.SioReg17 != 0xFF) ? _biosSnapshot.SioReg17 : (byte)0x00;
                WritePortByte(addrPort, 0x15);
                WritePortByte(dataPort, r15);
                WritePortByte(addrPort, 0x16);
                WritePortByte(dataPort, r16);
                WritePortByte(addrPort, 0x17);
                WritePortByte(dataPort, r17);
                if (_isSimulatedMode)
                {
                    _simulatedSioRegs[0x15] = r15;
                    _simulatedSioRegs[0x16] = r16;
                    _simulatedSioRegs[0x17] = r17;
                }

                // Restore original extended duty for any channel that was not in SmartGuardian mode
                if ((r15 & 0x80) == 0 && _biosSnapshot.SioReg63 != 0xFF)
                {
                    if (!WriteSuperIoHwReg(0x63, _biosSnapshot.SioReg63, authority)) allOk = false;
                }
                if ((r16 & 0x80) == 0 && _biosSnapshot.SioReg6B != 0xFF)
                {
                    if (!WriteSuperIoHwReg(0x6B, _biosSnapshot.SioReg6B, authority)) allOk = false;
                }
                if ((Profile == null || Profile.HasDualFans) && (r17 & 0x80) == 0 && _biosSnapshot.SioReg73 != 0xFF)
                {
                    if (!WriteSuperIoHwReg(0x73, _biosSnapshot.SioReg73, authority)) allOk = false;
                }
                if (!RestoreExtendedSuperIoChannels(ComputeSafeSuperIoFallbackPct(0, thermalLoadContext), authority, false)) allOk = false;
                return allOk;
            }

            // Determine current CPU temperature so hot workloads / anti-cheat pauses never drop to 35%
            int effectiveCpuTemp = 0;
            if (hintCpuTempC.HasValue)
            {
                effectiveCpuTemp = hintCpuTempC.Value;
            }
            else
            {
                int t3 = (sbyte)ReadSuperIoHwReg(0x2B);
                int t1 = (sbyte)ReadSuperIoHwReg(0x29);
                if (t3 >= MIN_VALID_SENSOR_TEMP_C && t3 <= MAX_VALID_SENSOR_TEMP_C) effectiveCpuTemp = t3;
                else if (t1 >= MIN_VALID_SENSOR_TEMP_C && t1 <= MAX_VALID_SENSOR_TEMP_C) effectiveCpuTemp = t1;
                else if (_lastStatusCache.HasValidCpuTemp && _lastStatusCache.CpuTemp >= MIN_VALID_SENSOR_TEMP_C && _lastStatusCache.CpuTemp <= MAX_VALID_SENSOR_TEMP_C) effectiveCpuTemp = _lastStatusCache.CpuTemp;
            }

            // Safe baseline PWM duty: 35% quiet floor when cool/idle, 60% under active load / anti-cheat pause, 75% at >= 80°C.
            // Sync 7-bit manual mode registers (0x15..0x17, Bit 7 = 0) with polarity-encoded duty7 BEFORE writing 8-bit extended
            // registers (0x63/0x6B/0x73). Writing raw 0x00 to 0x15..0x17 on Active-Low/Inverted IT8613E (Reg 0x14 Bit 7 = 0)
            // commands 100% full-blast PWM!
            int safePct = ComputeSafeSuperIoFallbackPct(effectiveCpuTemp, thermalLoadContext);
            byte safeDuty = EncodeSuperIoDuty(safePct, IsSuperIoPwmInverted());
            byte safeDuty7 = (byte)((safeDuty * 127) / 255); // Bit 7 = 0 (manual mode), Bits 6:0 synced to safeDuty polarity

            WritePortByte(addrPort, 0x15);
            WritePortByte(dataPort, safeDuty7);
            WritePortByte(addrPort, 0x16);
            WritePortByte(dataPort, safeDuty7);
            WritePortByte(addrPort, 0x17);
            WritePortByte(dataPort, safeDuty7);
            if (_isSimulatedMode)
            {
                _simulatedSioRegs[0x15] = safeDuty7;
                _simulatedSioRegs[0x16] = safeDuty7;
                _simulatedSioRegs[0x17] = safeDuty7;
            }

            if (!WriteSuperIoHwReg(0x63, safeDuty, authority)) allOk = false;
            if (!WriteSuperIoHwReg(0x6B, safeDuty, authority)) allOk = false;
            if (Profile == null || Profile.HasDualFans)
            {
                if (!WriteSuperIoHwReg(0x73, safeDuty, authority)) allOk = false;
            }
            if (!RestoreExtendedSuperIoChannels(safePct, authority, false)) allOk = false;

            return allOk;
        }

        /// <summary>
        /// Restores a single physical Super I/O channel (1..6) back to its exact captured untouched BIOS state
        /// (SmartGuardian Auto Bit 7 = 1 OR original BIOS manual duty). Used during per-channel Tier 2 pairing
        /// so every probed channel returns cleanly to its pre-test BIOS registers without disturbing other channels.
        /// </summary>
        private bool RestoreSingleSuperIoChannelFromBiosSnapshot(int physicalChannel, HardwareWriteAuthority authority)
        {
            if (SuperIoBaseAddr == 0) return true;
            if (!CanPerformHardwareWrite(authority)) return false;
            if (IsActiveSuperIoNuvoton)
                return RestoreSingleNuvotonChannelFromBiosSnapshot(physicalChannel, authority);
            byte ctlReg, extReg;
            if (!TryGetSuperIoPwmRegisters(SuperIoChipId, physicalChannel, out ctlReg, out extReg)) return false;

            ushort addrPort = (ushort)(SuperIoBaseAddr + 5);
            ushort dataPort = (ushort)(SuperIoBaseAddr + 6);

            byte capCtl, capExt;
            bool hasCap = _biosSnapshot.TryGetCapturedChannel(physicalChannel, out capCtl, out capExt);
            if (hasCap && capCtl != 0xFF && (capCtl & 0x80) != 0)
            {
                // Restore original BIOS SmartGuardian Auto mode
                WritePortByte(addrPort, ctlReg);
                WritePortByte(dataPort, capCtl);
                if (_isSimulatedMode && !SimulateSuperIoWriteFailure) _simulatedSioRegs[ctlReg] = capCtl;
                byte rb = ReadSuperIoHwReg(ctlReg);
                return (rb == capCtl) || ((rb & 0x80) != 0 && rb != 0xFF);
            }

            // BIOS booted this channel in Manual mode: restore exact captured duty (or safe 35% fallback if unavailable)
            byte restoreDuty = (hasCap && capExt != 0xFF)
                ? capExt
                : EncodeSuperIoDuty(ComputeSafeSuperIoFallbackPct(0, false), IsSuperIoPwmInverted());
            byte restoreCtl = (hasCap && capCtl != 0xFF)
                ? (byte)(capCtl & 0x7F)
                : (physicalChannel <= 3 ? (byte)((restoreDuty * 127) / 255) : (byte)0x00);

            WritePortByte(addrPort, ctlReg);
            WritePortByte(dataPort, restoreCtl);
            if (_isSimulatedMode && !SimulateSuperIoWriteFailure) _simulatedSioRegs[ctlReg] = restoreCtl;
            return WriteSuperIoHwReg(extReg, restoreDuty, authority);
        }

        /// <summary>
        /// Restores or applies safe thermal fallback duty to touched/mapped extended Super I/O
        /// channels Ch4..Ch6 using the chip-specific register table (IT8665 0x1E/0x1F/0x92 vs
        /// standard 0x7F/0xA7/0xAF) without ever disturbing unused extended registers on 2-fan boards.
        /// </summary>
        private bool RestoreExtendedSuperIoChannels(int safePct, HardwareWriteAuthority authority, bool restoreExactCapturedManual)
        {
            if (SuperIoBaseAddr == 0) return true;
            bool allOk = true;
            ushort addrPort = (ushort)(SuperIoBaseAddr + 5);
            ushort dataPort = (ushort)(SuperIoBaseAddr + 6);
            byte safeDuty = EncodeSuperIoDuty(safePct, IsSuperIoPwmInverted());

            for (int ch = 4; ch <= 6; ch++)
            {
                bool mapped = false;
                if (Profile != null && Profile.FanChannels != null)
                {
                    for (int i = 0; i < Profile.FanChannels.Length; i++)
                    {
                        FanChannelDescriptor d = Profile.FanChannels[i];
                        if (d != null && d.SuperIoChannel == ch && d.IsWritable)
                        {
                            mapped = true;
                            break;
                        }
                    }
                }
                if (!_sioChannelWritten[ch] && !mapped) continue;

                byte ctlReg, extReg;
                if (!TryGetSuperIoPwmRegisters(SuperIoChipId, ch, out ctlReg, out extReg)) continue;

                byte capCtl, capExt;
                bool hasCap = _biosSnapshot.TryGetCapturedChannel(ch, out capCtl, out capExt);
                if (hasCap && capCtl != 0xFF && (capCtl & 0x80) != 0)
                {
                    // Restore original BIOS SmartGuardian Auto mode for this extended channel
                    WritePortByte(addrPort, ctlReg);
                    WritePortByte(dataPort, capCtl);
                    if (_isSimulatedMode && !SimulateSuperIoWriteFailure) _simulatedSioRegs[ctlReg] = capCtl;
                    continue;
                }

                // Manual-mode BIOS baseline: restore exact captured duty if requested (pairing) or safe thermal fallback
                byte curCtl = hasCap && capCtl != 0xFF ? capCtl : ReadSuperIoHwReg(ctlReg);
                if (curCtl == 0xFF && ReadSuperIoHwReg(extReg) == 0xFF) continue;
                byte manualCtl = (curCtl != 0xFF) ? (byte)(curCtl & 0x7F) : (byte)0x00;
                byte targetDuty = (restoreExactCapturedManual && hasCap && capExt != 0xFF) ? capExt : safeDuty;
                WritePortByte(addrPort, ctlReg);
                WritePortByte(dataPort, manualCtl);
                if (_isSimulatedMode && !SimulateSuperIoWriteFailure) _simulatedSioRegs[ctlReg] = manualCtl;
                if (!WriteSuperIoHwReg(extReg, targetDuty, authority)) allOk = false;
            }
            return allOk;
        }

        /// <summary>
        /// Resolves chip-specific 16-bit tachometer (LSB, MSB) registers for physical channels 1..6.
        /// IT8625E/IT8665E use 0x93/0x94 for Ch6 (IT87_REG_FAN_8665); other 6-fan chips use 0x4C/0x4D.
        /// Enforces per-chip MaxTachChannels when chipId is known.
        /// </summary>
        public static bool TryGetSuperIoTachRegisters(ushort chipId, int physicalChannel, out byte lsbReg, out byte msbReg)
        {
            lsbReg = 0x00;
            msbReg = 0x00;
            if (physicalChannel < 1 || physicalChannel > 6) return false;

            bool use8665Fan6 = false;
            if (chipId != 0)
            {
                SuperIoChipSpec spec;
                if (TryGetSuperIoChipSpec(chipId, out spec))
                {
                    if (physicalChannel > spec.MaxTachChannels) return false;
                    use8665Fan6 = spec.Use8665Fan6Tach;
                }
            }

            switch (physicalChannel)
            {
                case 1: lsbReg = 0x0D; msbReg = 0x18; return true;
                case 2: lsbReg = 0x0E; msbReg = 0x19; return true;
                case 3: lsbReg = 0x0F; msbReg = 0x1A; return true;
                case 4: lsbReg = 0x80; msbReg = 0x81; return true;
                case 5: lsbReg = 0x82; msbReg = 0x83; return true;
                case 6:
                    lsbReg = use8665Fan6 ? (byte)0x93 : (byte)0x4C;
                    msbReg = use8665Fan6 ? (byte)0x94 : (byte)0x4D;
                    return true;
                default: return false;
            }
        }

        /// <summary>
        /// Reads raw 16-bit tachometer RPM directly from physical IT86xx/IT87xx Super I/O channel (1..6)
        /// using the chip-specific tachometer register table without legacy 2-fan Ch1/Ch2/Ch3 fallback aliasing.
        /// </summary>
        public int ReadSuperIoDirectChannelRpm(int physicalChannel)
        {
            if (SuperIoBaseAddr == 0) return 0;
            if (IsActiveSuperIoNuvoton)
                return ReadNuvotonDirectChannelRpm(physicalChannel);
            byte lsbReg, msbReg;
            if (!TryGetSuperIoTachRegisters(SuperIoChipId, physicalChannel, out lsbReg, out msbReg)) return 0;
            try
            {
                byte hi1 = ReadSuperIoHwReg(msbReg);
                byte lo1 = ReadSuperIoHwReg(lsbReg);
                byte hi2 = ReadSuperIoHwReg(msbReg);
                byte lo = (hi1 == hi2) ? lo1 : ReadSuperIoHwReg(lsbReg);
                byte hi = hi2;
                int raw = (hi << 8) | lo;
                if (raw <= 0 || raw >= 0xFFFF) return 0;
                if (raw < 72 || raw > 6750) return 0;
                int rpm = (int)(1.35e6f / (raw * 2));
                if (rpm < 100 || rpm >= MAX_VALID_TACH_RPM) return 0;
                return rpm;
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// Scans all chip-supported physical IT86xx/IT87xx Super I/O tachometer channels non-destructively
        /// and returns every channel currently reporting valid RPM > 0 (e.g. [2, 3, 4] on 3-fan NAS boards).
        /// </summary>
        public int[] DiscoverActiveSuperIoChannels()
        {
            List<int> active = new List<int>(11);
            if (SuperIoBaseAddr == 0) return active.ToArray();
            SuperIoChipSpec activeSpec;
            int maxCh = TryGetActiveSuperIoChipSpec(out activeSpec)
                ? activeSpec.MaxTachChannels
                : ((SuperIoChipId != 0) ? GetSuperIoMaxTachChannels(SuperIoChipId) : 6);
            for (int ch = 1; ch <= maxCh; ch++)
            {
                if (ReadSuperIoDirectChannelRpm(ch) > 0)
                {
                    active.Add(ch);
                }
            }
            return active.ToArray();
        }

        /// <summary>
        /// Resolves standard (non-IT8665) ITE Super I/O PWM Control &amp; Duty registers for channels 1..6.
        /// Prefer the chip-specific overload <see cref="TryGetSuperIoPwmRegisters(ushort, int, out byte, out byte)"/>.
        /// </summary>
        public static bool TryGetSuperIoPwmRegisters(int physicalChannel, out byte ctlReg, out byte extReg)
        {
            return TryGetSuperIoPwmRegisters(0, physicalChannel, out ctlReg, out extReg);
        }

        /// <summary>
        /// Resolves chip-specific ITE IT86xx/IT87xx Super I/O PWM Control (IT87_REG_PWM vs IT87_REG_PWM_8665)
        /// and 8-bit Extended Duty (IT87_REG_PWM_DUTY) registers, enforcing each chip's exact MaxPwmChannels:
        /// - IT8613E / IT8622E (5 PWM): Ch1..Ch5 control = {0x15, 0x16, 0x17, 0x1E, 0x1F}; Ch6 disabled.
        /// - IT8625E / IT8665E (6 PWM): Ch1..Ch6 control = {0x15, 0x16, 0x17, 0x1E, 0x1F, 0x92}.
        /// - IT8620E / IT8628E / IT8686E / IT8688E / IT8689E / IT8696E (6 PWM): {0x15, 0x16, 0x17, 0x7F, 0xA7, 0xAF}.
        /// - IT8720F / IT8721F / IT8728F / IT8655E / IT8733E / IT8771E / IT8772E (3 PWM): Ch1..Ch3 only.
        /// </summary>
        public static bool TryGetSuperIoPwmRegisters(ushort chipId, int physicalChannel, out byte ctlReg, out byte extReg)
        {
            ctlReg = 0x00;
            extReg = 0x00;
            if (physicalChannel < 1 || physicalChannel > 6) return false;

            bool use8665Map = false;
            if (chipId != 0)
            {
                SuperIoChipSpec spec;
                if (TryGetSuperIoChipSpec(chipId, out spec))
                {
                    if (physicalChannel > spec.MaxPwmChannels) return false;
                    use8665Map = spec.Use8665PwmMap;
                }
                else
                {
                    // Unknown/unlisted chip ID: restrict to legacy 3-channel PWM registers fail-closed
                    if (physicalChannel > 3) return false;
                }
            }

            switch (physicalChannel)
            {
                case 1: ctlReg = 0x15; extReg = 0x63; return true;
                case 2: ctlReg = 0x16; extReg = 0x6B; return true;
                case 3: ctlReg = 0x17; extReg = 0x73; return true;
                case 4: ctlReg = use8665Map ? (byte)0x1E : (byte)0x7F; extReg = 0x7B; return true;
                case 5: ctlReg = use8665Map ? (byte)0x1F : (byte)0xA7; extReg = 0xA3; return true;
                case 6: ctlReg = use8665Map ? (byte)0x92 : (byte)0xAF; extReg = 0xAB; return true;
                default: return false;
            }
        }

        /// <summary>
        /// Reads PWM duty percentage and manual/SmartGuardian state for a specific physical IT86xx/IT87xx
        /// channel using the chip-specific control &amp; duty register map.
        /// </summary>
        public bool ReadSuperIoChannelDuty(int physicalChannel, out int dutyPct, out bool isManual)
        {
            dutyPct = 0;
            isManual = false;
            if (SuperIoBaseAddr == 0) return false;
            if (IsActiveSuperIoNuvoton)
                return ReadNuvotonChannelDuty(physicalChannel, out dutyPct, out isManual);
            byte ctlReg, extReg;
            if (!TryGetSuperIoPwmRegisters(SuperIoChipId, physicalChannel, out ctlReg, out extReg)) return false;

            byte ctlVal = ReadSuperIoHwReg(ctlReg);
            byte extVal = ReadSuperIoHwReg(extReg);
            if (ctlVal == 0xFF && extVal == 0xFF) return false;

            bool inverted = IsSuperIoPwmInverted();
            isManual = (ctlVal != 0xFF) && ((ctlVal & 0x80) == 0);
            dutyPct = DecodeSuperIoDutyPct(extVal, inverted);
            return true;
        }

        /// <summary>
        /// Writes manual PWM duty to a single physical IT86xx/IT87xx channel independently using the
        /// chip-specific register map (e.g. IT8613E Ch4=0x1E/0x7B, Ch5=0x1F/0xA3; IT8620E Ch4=0x7F/0x7B)
        /// without mirroring or clobbering adjacent channels.
        /// </summary>
        public bool WriteSuperIoChannelDuty(int physicalChannel, int pct, HardwareWriteAuthority authority)
        {
            if (SuperIoBaseAddr == 0) return false;
            if (!CanPerformHardwareWrite(authority)) return false;
            if (IsActiveSuperIoNuvoton)
                return WriteNuvotonChannelDuty(physicalChannel, pct, authority);
            // Defense-in-depth write choke-point guard for user-marked AIO pump headers on ITE boards too
            if (IsUserProtectedPumpChannel(physicalChannel))
                return false;
            byte ctlReg, extReg;
            if (!TryGetSuperIoPwmRegisters(SuperIoChipId, physicalChannel, out ctlReg, out extReg)) return false;

            ushort addrPort = (ushort)(SuperIoBaseAddr + 5);
            ushort dataPort = (ushort)(SuperIoBaseAddr + 6);

            // Fail-closed guard for extended channels (Ch4..Ch6): refuse writes if registers read back 0xFF/0xFF (unimplemented on board/chip)
            byte prevCtl = ReadSuperIoHwReg(ctlReg);
            byte prevExt = ReadSuperIoHwReg(extReg);
            if (physicalChannel >= 4 && prevCtl == 0xFF && prevExt == 0xFF) return false;

            // Ensure PWM output and 16-bit tach mode enabled
            byte mainCtrl = ReadSuperIoHwReg(0x13);
            if (mainCtrl != 0xFF && (mainCtrl & 0x07) != 0x07)
            {
                WritePortByte(addrPort, 0x13);
                WritePortByte(dataPort, (byte)(mainCtrl | 0x07));
                if (_isSimulatedMode && !SimulateSuperIoWriteFailure) _simulatedSioRegs[0x13] = (byte)(mainCtrl | 0x07);
            }
            byte modeReg = ReadSuperIoHwReg(0x0C);
            if (modeReg != 0xFF && (modeReg & 0x3F) != 0x3F)
            {
                WritePortByte(addrPort, 0x0C);
                WritePortByte(dataPort, (byte)(modeReg | 0x3F));
                if (_isSimulatedMode && !SimulateSuperIoWriteFailure) _simulatedSioRegs[0x0C] = (byte)(modeReg | 0x3F);
            }

            byte duty = EncodeSuperIoDuty(pct, IsSuperIoPwmInverted());
            // For Ch1..Ch3 keep synced 7-bit duty in Bits 6:0 (proven on IT8613E TS-12C / WTR MAX APU & SYS).
            // For Ch4..Ch6 (FEAT_NEWER_AUTOPWM: IT8613E/8622E/8625E/8665E 0x1E/0x1F/0x92 or IT8620E/8628E/8686E+ 0x7F/0xA7/0xAF),
            // clear Bit 7 to enter Software Manual mode while preserving Bits 6:0 temperature-source mux bits,
            // then write 8-bit duty to 0x7B/0xA3/0xAB.
            byte targetCtl = (physicalChannel <= 3)
                ? (byte)((duty * 127) / 255)
                : (byte)(prevCtl != 0xFF ? (prevCtl & 0x7F) : 0x00);

            WritePortByte(addrPort, ctlReg);
            WritePortByte(dataPort, targetCtl);
            if (_isSimulatedMode && !SimulateSuperIoWriteFailure)
            {
                _simulatedSioRegs[ctlReg] = targetCtl;
            }

            if (WriteSuperIoHwReg(extReg, duty, authority))
            {
                _sioChannelWritten[physicalChannel] = true;
                return true;
            }

            // Fallback for legacy Ch1..Ch3 BIOS revisions using 7-bit control register directly
            if (physicalChannel <= 3)
            {
                byte rbCtl = ReadSuperIoHwReg(ctlReg);
                if (rbCtl == targetCtl || rbCtl == (byte)(targetCtl | 0x80))
                {
                    _sioChannelWritten[physicalChannel] = true;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Builds a concise single-line summary of all chip-supported Super I/O tachometer &amp; PWM channels
        /// for inclusion in community GitHub hardware reports (helps verify 3-6 fan NAS channel mappings).
        /// </summary>
        public string BuildSuperIoChannelSummary()
        {
            if (SuperIoBaseAddr == 0) return "none";
            if (IsActiveSuperIoNuvoton)
                return BuildNuvotonChannelSummary();
            StringBuilder sb = new StringBuilder();
            int maxCh = (SuperIoChipId != 0) ? GetSuperIoMaxTachChannels(SuperIoChipId) : 6;
            sb.AppendFormat(CultureInfo.InvariantCulture, "IT{0:X4}@0x{1:X4} [", SuperIoChipId, SuperIoBaseAddr);
            for (int ch = 1; ch <= maxCh; ch++)
            {
                if (ch > 1) sb.Append(", ");
                int rpm = ReadSuperIoDirectChannelRpm(ch);
                int pct;
                bool manual;
                if (ReadSuperIoChannelDuty(ch, out pct, out manual))
                {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "Ch{0}:{1}RPM/{2}%({3})", ch, rpm, pct, manual ? "Man" : "Auto");
                }
                else
                {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "Ch{0}:{1}RPM", ch, rpm);
                }
            }
            sb.Append("]");
            return sb.ToString();
        }

        internal bool SimulatePairingRestoreFailure = false;

        /// <summary>
        /// Tier 2 Per-Channel Safe Super I/O Live Pairing Test:
        /// Verifies datasheet-standard ITE IT86xx/IT87xx Super I/O control on an unlisted board by:
        /// 1) Discovering all active tachometer channels within the chip's MaxTachChannels non-destructively.
        /// 2) Capturing the untouched BIOS SmartGuardian / PWM registers across all chip-supported channels.
        /// 3) Independently probing every discovered PWM-capable channel (within MaxPwmChannels) with a
        ///    single bounded duty write (50–85%), verifying register read-back, and restoring that channel's
        ///    exact captured BIOS state with bounded retry verification.
        /// 4) Authorizing ONLY the specific channels that passed both probe read-back AND verified BIOS
        ///    restore (keeping failed or tach-only channels strictly read-only). Withholds ALL authorization
        ///    if any touched channel's BIOS restore cannot be verified.
        /// </summary>
        public sealed class SuperIoHeaderCandidate
        {
            public int PhysicalChannel;
            public string Label;
            public int LiveRpm;
            public int LiveDutyPct;
            public bool LiveIsManual;
            public bool HasDutyReadout;
            public bool SupportsPwmWrite;
            public bool IsBuiltInProtectedPump;
            public bool IsVendorAdvisoryPump;
            public bool IsUserProtectedPump;
            public bool IsLikelyAioPumpHeuristic;
            public string BoardLayoutSummary;
            public FanChannelRole DefaultRole;
            public FanThermalSource DefaultThermalSource;
        }

        /// <summary>
        /// Heuristic to flag non-CPU fan headers behaving like an AIO liquid cooler pump
        /// (pump-named header, or steady high RPM >= 2400 RPM at high/fixed duty) so users on
        /// non-MSI boards (where the pump may be wired to Ch3/Ch4) get an explicit protection warning.
        /// </summary>
        public static bool IsLikelyAioPumpBehavior(int physicalChannel, string label, int rpm, int dutyPct, bool isManual)
        {
            if (!string.IsNullOrEmpty(label)
                && (label.IndexOf("PUMP", StringComparison.OrdinalIgnoreCase) >= 0
                    || label.IndexOf("AIO", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return true;
            }
            if (physicalChannel >= 2 && rpm >= 2400 && (dutyPct >= 75 || dutyPct == 0))
            {
                return true;
            }
            return false;
        }

        /// <summary>
        /// Non-destructively scans all active Super I/O fan headers (zero hardware writes) for the
        /// interactive pre-pairing / post-pairing Header &amp; AIO Pump Protection Wizard.
        /// Uses SMBIOS motherboard metadata (Manufacturer + BaseBoard + ProductName) to resolve
        /// vendor-familiar silkscreen names and advisory pump channel hints.
        /// </summary>
        public List<SuperIoHeaderCandidate> ScanSuperIoHeaderCandidates(SystemHardwareInfo sysInfo)
        {
            List<SuperIoHeaderCandidate> list = new List<SuperIoHeaderCandidate>();
            if (sysInfo != null) SetDetectedBoardInfo(sysInfo);

            SuperIoChipSpec chipSpec;
            if (SuperIoBaseAddr == 0 || !TryGetSuperIoChipSpec(SuperIoChipId, sysInfo, out chipSpec))
                return list;

            int[] activeChannels;
            using (var lockScope = EcBusMutex.AcquireEc(100))
            {
                if (!lockScope.Acquired) return list;
                activeChannels = DiscoverActiveSuperIoChannels();
                if (activeChannels == null || activeChannels.Length == 0)
                    return list;

                for (int i = 0; i < activeChannels.Length; i++)
                {
                    int ch = activeChannels[i];
                    int rpm = ReadSuperIoDirectChannelRpm(ch);
                    int dutyPct = 0;
                    bool isMan = false;
                    bool hasDuty = ReadSuperIoChannelDuty(ch, out dutyPct, out isMan);
                    SuperIoBoardHeaderHint hint = MotherboardSuperIoCatalog.ResolveHeaderHint(chipSpec, sysInfo, ch, i + 1);

                    bool builtInPump = hint.IsBuiltInProtectedPump || IsNuvotonProtectedPumpChannel(chipSpec.Vendor, ch);
                    bool advisoryPump = !builtInPump && hint.IsVendorAdvisoryPump;
                    bool userPump = IsUserProtectedPumpChannel(ch);
                    bool heuristicPump = !builtInPump && !advisoryPump && IsLikelyAioPumpBehavior(ch, hint.Label, rpm, dutyPct, isMan);
                    list.Add(new SuperIoHeaderCandidate
                    {
                        PhysicalChannel = ch,
                        Label = hint.Label,
                        LiveRpm = rpm,
                        LiveDutyPct = dutyPct,
                        LiveIsManual = isMan,
                        HasDutyReadout = hasDuty,
                        SupportsPwmWrite = (ch >= 1 && ch <= chipSpec.MaxPwmChannels),
                        IsBuiltInProtectedPump = builtInPump,
                        IsVendorAdvisoryPump = advisoryPump,
                        IsUserProtectedPump = userPump,
                        IsLikelyAioPumpHeuristic = heuristicPump,
                        BoardLayoutSummary = hint.VendorLayoutSummary,
                        DefaultRole = hint.Role,
                        DefaultThermalSource = hint.ThermalSource
                    });
                }
            }
            return list;
        }

        public bool RunSafeSuperIoPairingTest(SystemHardwareInfo sysInfo, out DeviceProfile verifiedProfile, out string summary, Action heartbeatCallback = null, int[] userProtectedPumpChannels = null)
        {
            verifiedProfile = null;
            summary = "";

            if (sysInfo != null) SetDetectedBoardInfo(sysInfo);

            SuperIoChipSpec chipSpec;
            if (SuperIoBaseAddr == 0 || !TryGetSuperIoChipSpec(SuperIoChipId, sysInfo, out chipSpec))
            {
                summary = string.Format("No supported standard ITE or Nuvoton Super I/O chip detected (ChipId=0x{0:X4}, Base=0x{1:X4}).", SuperIoChipId, SuperIoBaseAddr);
                return false;
            }
            if (!IsMutexSafeForLiveWrite())
            {
                summary = "Cannot run safe pairing test while cross-session Global\\Access_EC synchronization is unavailable.";
                return false;
            }

            if (heartbeatCallback != null) { try { heartbeatCallback(); } catch { } }

            int[] activeChannels;
            using (var lockScope = EcBusMutex.AcquireEc(60))
            {
                if (!lockScope.Acquired)
                {
                    summary = "Could not acquire Global\\Access_EC mutex (bus contention). Try again.";
                    return false;
                }
                activeChannels = DiscoverActiveSuperIoChannels();
            }

            if (activeChannels.Length == 0)
            {
                summary = string.Format("{0} (0x{1:X4}) detected at 0x{2:X4}, but no active fan tachometer channels (>0 RPM) were observed.",
                    chipSpec.FullDisplayName, SuperIoChipId, SuperIoBaseAddr);
                return false;
            }

            List<int> pwmCandidates = new List<int>(activeChannels.Length);
            List<int> tachOnlyChannels = new List<int>();
            List<int> protectedPumpChannels = new List<int>();
            for (int i = 0; i < activeChannels.Length; i++)
            {
                int ch = activeChannels[i];
                bool userMarkedPump = userProtectedPumpChannels != null && Array.IndexOf(userProtectedPumpChannels, ch) >= 0;
                if (IsNuvotonProtectedPumpChannel(chipSpec.Vendor, ch) || userMarkedPump)
                    protectedPumpChannels.Add(ch);
                else if (ch >= 1 && ch <= chipSpec.MaxPwmChannels)
                    pwmCandidates.Add(ch);
                else
                    tachOnlyChannels.Add(ch);
            }
            if (pwmCandidates.Count == 0)
            {
                summary = string.Format("Detected {0} tachometer channel(s) on {1}, but none are eligible writable PWM fan headers (all channels are pump-protected or tach-only).",
                    activeChannels.Length, chipSpec.FullDisplayName);
                return false;
            }

            int[] protectedPumpArr = protectedPumpChannels.ToArray();
            int[] prevProtectedPumps = GetUserProtectedPumpChannels();
            SetUserProtectedPumpChannels(protectedPumpArr);

            // Build temporary full-candidate profile strictly for scoped per-channel write probing
            DeviceProfile probeProfile = DeviceProfile.CreateVerifiedSuperIoProfile(SuperIoChipId, SuperIoBaseAddr, activeChannels, sysInfo, pwmCandidates.ToArray(), protectedPumpArr);
            if (probeProfile == null)
            {
                SetUserProtectedPumpChannels(prevProtectedPumps);
                summary = "Failed to construct Super I/O pairing probe profile descriptor.";
                return false;
            }

            DeviceProfile originalProfile = Profile;
            List<int> verifiedWritable = new List<int>(pwmCandidates.Count);
            List<int> rejectedChannels = new List<int>();
            List<string> channelNotes = new List<string>(pwmCandidates.Count);
            int failedRestoreChannel = 0;

            try
            {
                // Capture untouched BIOS state once before touching any channel
                using (var snapScope = EcBusMutex.AcquireEc(100))
                {
                    if (!snapScope.Acquired)
                    {
                        summary = "Could not acquire Global\\Access_EC mutex to snapshot BIOS fan registers.";
                        return false;
                    }
                    if (chipSpec.IsNuvoton)
                    {
                        for (int ci = 0; ci < pwmCandidates.Count; ci++)
                        {
                            CaptureNuvotonBiosChannelStateIfNeeded(pwmCandidates[ci]);
                        }
                    }
                    else
                    {
                        CaptureInitialSuperIoBiosStateIfNeeded();
                    }
                }

                // Probe and restore EVERY discovered PWM-capable channel independently
                for (int ci = 0; ci < pwmCandidates.Count; ci++)
                {
                    int testCh = pwmCandidates[ci];
                    if (heartbeatCallback != null) { try { heartbeatCallback(); } catch { } }

                    int baselineRpm = 0;
                    int probeRpm = 0;
                    bool probeRpmCaptured = false;
                    int baselinePct = 0;
                    bool baselineManual = false;
                    bool writeOk = false;
                    bool restoredOk = false;

                    using (var lockScope = EcBusMutex.AcquireEc(100))
                    {
                        if (!lockScope.Acquired)
                        {
                            rejectedChannels.Add(testCh);
                            channelNotes.Add(string.Format("Ch{0} skipped (bus busy)", testCh));
                            continue;
                        }

                        baselineRpm = ReadSuperIoDirectChannelRpm(testCh);
                        ReadSuperIoChannelDuty(testCh, out baselinePct, out baselineManual);

                        // Pick a safe bounded probe duty (+15% above baseline, clamped 50..85%, never 0% or 100%)
                        int probePct = (baselinePct >= 75) ? 55 : Math.Max(50, Math.Min(85, baselinePct + 15));

                        Profile = probeProfile;
                        writeOk = WriteSuperIoChannelDuty(testCh, probePct, HardwareWriteAuthority.Normal);
                    }

                    if (writeOk && !_isSimulatedMode)
                    {
                        // Slice settle wait into 250 ms chunks with watchdog keep-alive pulses
                        int waitMs = (pwmCandidates.Count == 1) ? 1250 : 1000;
                        for (int elapsed = 0; elapsed < waitMs; elapsed += 250)
                        {
                            if (heartbeatCallback != null) { try { heartbeatCallback(); } catch { } }
                            Thread.Sleep(250);
                        }
                    }

                    if (writeOk)
                    {
                        const int maxRestoreAttempts = 3;
                        for (int attempt = 0; attempt < maxRestoreAttempts && !restoredOk; attempt++)
                        {
                            if (attempt > 0 && !_isSimulatedMode)
                            {
                                Thread.Sleep(attempt * 50);
                            }
                            if (heartbeatCallback != null) { try { heartbeatCallback(); } catch { } }
                            using (var lockScope = EcBusMutex.AcquireEc(150))
                            {
                                if (lockScope.Acquired)
                                {
                                    if (!probeRpmCaptured)
                                    {
                                        probeRpm = ReadSuperIoDirectChannelRpm(testCh);
                                        probeRpmCaptured = true;
                                    }
                                    if (!SimulatePairingRestoreFailure)
                                    {
                                        restoredOk = RestoreSingleSuperIoChannelFromBiosSnapshot(testCh, HardwareWriteAuthority.SafetyFailsafe);
                                    }
                                }
                            }
                        }

                        if (!restoredOk)
                        {
                            failedRestoreChannel = testCh;
                            break;
                        }

                        verifiedWritable.Add(testCh);
                        int deltaRpm = (probeRpmCaptured && probeRpm > 0 && baselineRpm > 0) ? Math.Abs(probeRpm - baselineRpm) : 0;
                        channelNotes.Add(deltaRpm >= 50
                            ? string.Format("Ch{0} OK ({1}->{2} RPM)", testCh, baselineRpm, probeRpm)
                            : string.Format("Ch{0} OK (reg verified)", testCh));
                    }
                    else
                    {
                        rejectedChannels.Add(testCh);
                        channelNotes.Add(string.Format("Ch{0} read-only (rejected)", testCh));
                    }
                }
            }
            finally
            {
                Profile = originalProfile;
                if (heartbeatCallback != null) { try { heartbeatCallback(); } catch { } }
            }

            if (failedRestoreChannel != 0)
            {
                SetUserProtectedPumpChannels(prevProtectedPumps);
                summary = string.Format("Pairing test did not unlock control: {0} Ch{1} probe succeeded, but BIOS state restoration could not be verified after 3 attempts (bus contention or write failure). Remaining in Safe Read-Only Mode.",
                    chipSpec.FullDisplayName, failedRestoreChannel);
                return false;
            }

            if (verifiedWritable.Count == 0)
            {
                SetUserProtectedPumpChannels(prevProtectedPumps);
                summary = string.Format("Pairing test aborted: no writable PWM channels on {0} accepted register read-back ({1}). Remaining in Safe Read-Only Mode.",
                    chipSpec.FullDisplayName, string.Join(", ", channelNotes.ToArray()));
                return false;
            }

            int[] verifiedWritableArr = verifiedWritable.ToArray();
            DeviceProfile finalProfile = DeviceProfile.CreateVerifiedSuperIoProfile(SuperIoChipId, SuperIoBaseAddr, activeChannels, sysInfo, verifiedWritableArr, protectedPumpArr);
            if (finalProfile == null)
            {
                SetUserProtectedPumpChannels(prevProtectedPumps);
                summary = "Failed to construct final per-channel Super I/O profile.";
                return false;
            }

            SetUserProtectedPumpChannels(protectedPumpArr);
            HardwareUnlockStore.AuthorizeSuperIo(sysInfo, SuperIoChipId, SuperIoBaseAddr, activeChannels, verifiedWritableArr, protectedPumpArr);
            verifiedProfile = finalProfile;

            string roNote = "";
            if (protectedPumpChannels.Count > 0)
            {
                StringBuilder pListSb = new StringBuilder();
                for (int pi = 0; pi < protectedPumpChannels.Count; pi++)
                {
                    if (pi > 0) pListSb.Append(", ");
                    pListSb.Append("Ch").Append(protectedPumpChannels[pi]);
                }
                roNote += string.Format(" (AIO Pump header(s) {0} kept read-only for safety)", pListSb.ToString());
            }
            if (rejectedChannels.Count > 0 || tachOnlyChannels.Count > 0)
            {
                roNote += string.Format(" ({0} channel(s) kept read-only)", rejectedChannels.Count + tachOnlyChannels.Count);
            }

            summary = string.Format("Paired standard {0} Super I/O @ 0x{1:X4} (User-Paired — board not bench-verified): {2}{3}; BIOS state restored cleanly.",
                chipSpec.FullDisplayName, SuperIoBaseAddr, string.Join(", ", channelNotes.ToArray()), roNote);
            return true;
        }

    }
}
