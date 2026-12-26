using System;
using System.Globalization;

namespace MiniFanControl
{
    public enum MotherboardVendorKind
    {
        Unknown = 0,
        Msi = 1,
        Asus = 2,
        Asrock = 3,
        Gigabyte = 4
    }

    public struct SuperIoBoardHeaderHint
    {
        public MotherboardVendorKind Vendor;
        public string VendorLayoutSummary;
        public string Label;
        public FanChannelRole Role;
        public FanThermalSource ThermalSource;
        public bool IsBuiltInProtectedPump;
        public bool IsVendorAdvisoryPump;
    }

    /// <summary>
    /// SMBIOS motherboard vendor &amp; family metadata catalog for AM4, AM5, and Intel desktop boards
    /// using standard Super I/O chips (Nuvoton NCT6687D/-R, NCT679x &amp; Gigabyte/Desktop ITE IT86xx/IT87xx),
    /// while preserving Mini PC &amp; NAS ITE defaults unchanged.
    /// All non-MSI layouts remain advisory and user-confirmable inside SuperIoHeaderWizardDialog.
    /// </summary>
    public static class MotherboardSuperIoCatalog
    {
        // Standard ASUS NCT679x desktop header layout (AM4 B450/X470/B550/X570 & AM5 B650/X670/B850/X870)
        // Ch6 is commonly wired to AIO_PUMP / W_PUMP+ on 6-7 channel ASUS Nuvoton boards (advisory, user-confirmable).
        private static readonly string[] AsusNct679xLabels = new string[]
        {
            "CPU_FAN",
            "CPU_OPT",
            "CHA_FAN1",
            "CHA_FAN2",
            "CHA_FAN3",
            "AIO_PUMP",
            "CHA_FAN4"
        };

        // High-end ASUS ROG Crosshair / ROG STRIX X870E/X670E/X570 boards commonly label Ch6 as W_PUMP+ / AIO_PUMP
        private static readonly string[] AsusRogHighEndNct679xLabels = new string[]
        {
            "CPU_FAN",
            "CPU_OPT",
            "CHA_FAN1",
            "CHA_FAN2",
            "CHA_FAN3",
            "AIO_PUMP / W_PUMP+",
            "CHA_FAN4"
        };

        // MSI AM4 B450 / X470 banked Nuvoton NCT6795D / NCT6797D header layout (Ch2 = PUMP_FAN1 advisory)
        private static readonly string[] MsiNct679xLabels = new string[]
        {
            "CPU_FAN1",
            "PUMP_FAN1",
            "SYS_FAN1",
            "SYS_FAN2",
            "SYS_FAN3",
            "SYS_FAN4",
            "SYS_FAN5"
        };

        // Standard ASRock NCT679x desktop header layout (AM4 B450/B550/X570 & AM5 B650/X670E/B850/X870E)
        // Ch2 is commonly CPU_FAN2/WP (Water Pump) on ASRock boards (advisory, user-confirmable).
        private static readonly string[] AsrockNct679xLabels = new string[]
        {
            "CPU_FAN1",
            "CPU_FAN2/WP",
            "CHA_FAN1",
            "CHA_FAN2",
            "CHA_FAN3",
            "CHA_FAN4",
            "CHA_FAN5"
        };

        // Standard Gigabyte NCT679x desktop header layout (AORUS / Gaming X / UD)
        private static readonly string[] GigabyteNct679xLabels = new string[]
        {
            "CPU_FAN",
            "CPU_OPT",
            "SYS_FAN1",
            "SYS_FAN2",
            "SYS_FAN3_PUMP",
            "SYS_FAN4",
            "SYS_FAN5"
        };

        // Standard Gigabyte AM4 & AM5 ITE IT8686E / IT8688E / IT8689E / IT8696E desktop header layout
        // (B450/X470/B550/X570/B650/X670/X670E/B850/X870/X870E — Ch4 commonly SYS_FAN3_PUMP / CPU_OPT/PUMP).
        private static readonly string[] GigabyteIteDesktopLabels = new string[]
        {
            "CPU_FAN",
            "SYS_FAN1",
            "SYS_FAN2",
            "SYS_FAN3_PUMP",
            "CPU_OPT",
            "SYS_FAN4"
        };

        public static MotherboardVendorKind DetectVendor(SystemHardwareInfo sysInfo)
        {
            if (sysInfo == null) return MotherboardVendorKind.Unknown;
            return DetectVendor(sysInfo.Manufacturer, sysInfo.BaseBoard, sysInfo.ProductName);
        }

        public static MotherboardVendorKind DetectVendor(string manufacturer, string baseBoard, string productName)
        {
            string combined = ((manufacturer ?? "") + " " + (baseBoard ?? "") + " " + (productName ?? "")).ToUpperInvariant();
            if (combined.IndexOf("MICRO-STAR", StringComparison.Ordinal) >= 0
                || combined.IndexOf("MSI", StringComparison.Ordinal) >= 0
                || combined.IndexOf("MS-7", StringComparison.Ordinal) >= 0)
            {
                return MotherboardVendorKind.Msi;
            }
            if (combined.IndexOf("ASUSTEK", StringComparison.Ordinal) >= 0
                || combined.IndexOf("ASUS", StringComparison.Ordinal) >= 0
                || combined.IndexOf("ROG ", StringComparison.Ordinal) >= 0
                || combined.IndexOf("TUF GAMING", StringComparison.Ordinal) >= 0
                || combined.IndexOf("PROART", StringComparison.Ordinal) >= 0)
            {
                return MotherboardVendorKind.Asus;
            }
            if (combined.IndexOf("ASROCK", StringComparison.Ordinal) >= 0)
            {
                return MotherboardVendorKind.Asrock;
            }
            if (combined.IndexOf("GIGABYTE", StringComparison.Ordinal) >= 0
                || combined.IndexOf("AORUS", StringComparison.Ordinal) >= 0)
            {
                return MotherboardVendorKind.Gigabyte;
            }
            return MotherboardVendorKind.Unknown;
        }

        public static bool IsDesktopMotherboardVendor(SystemHardwareInfo sysInfo)
        {
            return DetectVendor(sysInfo) != MotherboardVendorKind.Unknown;
        }

        private static bool IsAsusCrosshairOrHighEndRog(SystemHardwareInfo sysInfo)
        {
            if (sysInfo == null) return false;
            string combined = ((sysInfo.BaseBoard ?? "") + " " + (sysInfo.ProductName ?? "")).ToUpperInvariant();
            return combined.IndexOf("CROSSHAIR", StringComparison.Ordinal) >= 0
                || combined.IndexOf("MAXIMUS", StringComparison.Ordinal) >= 0
                || combined.IndexOf("APEX", StringComparison.Ordinal) >= 0;
        }

        public static string DetectPlatformGenerationHint(SystemHardwareInfo sysInfo)
        {
            if (sysInfo == null) return "";
            string combined = ((sysInfo.BaseBoard ?? "") + " " + (sysInfo.ProductName ?? "")).ToUpperInvariant();
            if (combined.IndexOf("X870", StringComparison.Ordinal) >= 0
                || combined.IndexOf("B850", StringComparison.Ordinal) >= 0
                || combined.IndexOf("B840", StringComparison.Ordinal) >= 0
                || combined.IndexOf("X670", StringComparison.Ordinal) >= 0
                || combined.IndexOf("B650", StringComparison.Ordinal) >= 0
                || combined.IndexOf("A620", StringComparison.Ordinal) >= 0)
                return "AM5 ";
            if (combined.IndexOf("X570", StringComparison.Ordinal) >= 0
                || combined.IndexOf("B550", StringComparison.Ordinal) >= 0
                || combined.IndexOf("A520", StringComparison.Ordinal) >= 0
                || combined.IndexOf("X470", StringComparison.Ordinal) >= 0
                || combined.IndexOf("B450", StringComparison.Ordinal) >= 0
                || combined.IndexOf("X370", StringComparison.Ordinal) >= 0
                || combined.IndexOf("B350", StringComparison.Ordinal) >= 0)
                return "AM4 ";
            return "";
        }

        public static string DescribeBoardLayoutConfidence(SuperIoChipSpec spec, SystemHardwareInfo sysInfo)
        {
            MotherboardVendorKind vendor = DetectVendor(sysInfo);
            string gen = DetectPlatformGenerationHint(sysInfo);
            if (spec.Vendor == SuperIoVendor.NuvotonNct6687Dr)
                return string.Format("MSI {0}800-Series Layout (Ch2 PUMP Guard Built-In • Confirm Headers)", gen);
            if (spec.Vendor == SuperIoVendor.NuvotonNct6687)
                return string.Format("MSI {0}NCT668x Layout (Ch2 PUMP Guard Built-In • Confirm Headers)", gen);
            if (spec.Vendor == SuperIoVendor.NuvotonNct679x)
            {
                switch (vendor)
                {
                    case MotherboardVendorKind.Msi:
                        return string.Format("MSI {0}NCT679x Advisory Layout (Ch2 PUMP_FAN1 Hint • Please Confirm)", gen);
                    case MotherboardVendorKind.Asus:
                        return string.Format("ASUS {0}Vendor Advisory Layout (Ch6 AIO_PUMP Hint • Please Confirm)", gen);
                    case MotherboardVendorKind.Asrock:
                        return string.Format("ASRock {0}Vendor Advisory Layout (Ch2 CPU_FAN2/WP Hint • Please Confirm)", gen);
                    case MotherboardVendorKind.Gigabyte:
                        return string.Format("Gigabyte {0}Vendor Advisory Layout (Ch5 PUMP Hint • Please Confirm)", gen);
                    default:
                        return string.Format("Generic {0}Nuvoton NCT679x Layout (Verify Pump & Fan Headers)", gen);
                }
            }
            if (spec.Vendor == SuperIoVendor.Ite && vendor == MotherboardVendorKind.Gigabyte)
            {
                return string.Format("Gigabyte {0}ITE Desktop Advisory Layout (Ch4 SYS_FAN3_PUMP Hint • Please Confirm)", gen);
            }
            return "Standard ITE Super I/O Layout (Verify Fan Headers & Targets)";
        }

        public static SuperIoBoardHeaderHint ResolveHeaderHint(
            SuperIoChipSpec spec,
            SystemHardwareInfo sysInfo,
            int physicalChannel,
            int fanId)
        {
            MotherboardVendorKind vendor = DetectVendor(sysInfo);
            SuperIoBoardHeaderHint hint = new SuperIoBoardHeaderHint();
            hint.Vendor = vendor;
            hint.VendorLayoutSummary = DescribeBoardLayoutConfidence(spec, sysInfo);

            // MSI NCT6687D-R & NCT6687D use HardwareBackend's verified MSI header maps (AM4 B550/X570 & AM5 600/800)
            if (spec.Vendor == SuperIoVendor.NuvotonNct6687Dr || spec.Vendor == SuperIoVendor.NuvotonNct6687)
            {
                string lbl;
                FanChannelRole role;
                FanThermalSource src;
                HardwareBackend.GetSuperIoChannelMetadata(spec, physicalChannel, fanId, out lbl, out role, out src);
                hint.Label = lbl;
                hint.Role = role;
                hint.ThermalSource = src;
                hint.IsBuiltInProtectedPump = HardwareBackend.IsNuvotonProtectedPumpChannel(spec.Vendor, physicalChannel);
                hint.IsVendorAdvisoryPump = false;
                return hint;
            }

            // Banked Nuvoton NCT679x (AM4 & AM5 ASUS / MSI B450-X470 / ASRock / Gigabyte / Generic Desktop)
            if (spec.Vendor == SuperIoVendor.NuvotonNct679x)
            {
                int idx = physicalChannel - 1;
                if (vendor == MotherboardVendorKind.Msi && idx >= 0 && idx < MsiNct679xLabels.Length)
                {
                    hint.Label = MsiNct679xLabels[idx];
                    hint.IsVendorAdvisoryPump = (physicalChannel == 2);
                }
                else if (vendor == MotherboardVendorKind.Asus && idx >= 0 && idx < AsusNct679xLabels.Length)
                {
                    string[] labels = IsAsusCrosshairOrHighEndRog(sysInfo) ? AsusRogHighEndNct679xLabels : AsusNct679xLabels;
                    hint.Label = labels[idx];
                    hint.IsVendorAdvisoryPump = (physicalChannel == 6);
                }
                else if (vendor == MotherboardVendorKind.Asrock && idx >= 0 && idx < AsrockNct679xLabels.Length)
                {
                    hint.Label = AsrockNct679xLabels[idx];
                    hint.IsVendorAdvisoryPump = (physicalChannel == 2);
                }
                else if (vendor == MotherboardVendorKind.Gigabyte && idx >= 0 && idx < GigabyteNct679xLabels.Length)
                {
                    hint.Label = GigabyteNct679xLabels[idx];
                    hint.IsVendorAdvisoryPump = (physicalChannel == 5);
                }
                else
                {
                    hint.Label = string.Format(CultureInfo.InvariantCulture, "FAN {0}", physicalChannel);
                    hint.IsVendorAdvisoryPump = false;
                }

                hint.Role = (fanId == 1) ? FanChannelRole.Apu : (fanId == 2 ? FanChannelRole.System : FanChannelRole.Aux);
                hint.ThermalSource = (physicalChannel == 1 || fanId == 1) ? FanThermalSource.CpuOnly : FanThermalSource.CpuGpu;
                hint.IsBuiltInProtectedPump = false;
                return hint;
            }

            // Gigabyte AM4 & AM5 Desktop ITE boards (IT8686E / IT8688E / IT8689E / IT8696E / IT87xx)
            if (spec.Vendor == SuperIoVendor.Ite && vendor == MotherboardVendorKind.Gigabyte)
            {
                int idx = physicalChannel - 1;
                hint.Label = (idx >= 0 && idx < GigabyteIteDesktopLabels.Length)
                    ? GigabyteIteDesktopLabels[idx]
                    : string.Format(CultureInfo.InvariantCulture, "SYS_FAN{0}", physicalChannel);
                hint.Role = (fanId == 1) ? FanChannelRole.Apu : (fanId == 2 ? FanChannelRole.System : FanChannelRole.Aux);
                hint.ThermalSource = (physicalChannel == 1 || fanId == 1) ? FanThermalSource.CpuOnly : FanThermalSource.CpuGpu;
                hint.IsBuiltInProtectedPump = false;
                hint.IsVendorAdvisoryPump = (physicalChannel == 4); // SYS_FAN3_PUMP advisory hint
                return hint;
            }

            // Standard ITE Mini PC / NAS layout (GMKtec, AOOSTAR, Minisforum, TOPC, KTHIN, etc. — unchanged)
            string iteLbl;
            FanChannelRole iteRole;
            FanThermalSource iteSrc;
            HardwareBackend.GetSuperIoChannelMetadata(spec, physicalChannel, fanId, out iteLbl, out iteRole, out iteSrc);
            hint.Label = iteLbl;
            hint.Role = iteRole;
            hint.ThermalSource = iteSrc;
            hint.IsBuiltInProtectedPump = false;
            hint.IsVendorAdvisoryPump = false;
            return hint;
        }
    }
}
