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
    /// SMBIOS motherboard vendor &amp; family metadata catalog for standard Super I/O chips
    /// (Nuvoton NCT6687D/-R, NCT679x &amp; ITE IT86xx/IT87xx).
    /// Maps detected Manufacturer + BaseBoard + ProductName into accurate silkscreen header names,
    /// platform-appropriate thermal targets, and vendor advisory AIO pump channel hints while
    /// keeping unverified boards explicitly marked as advisory for user confirmation in the Header Wizard.
    /// </summary>
    public static class MotherboardSuperIoCatalog
    {
        // Standard ASUS NCT679x desktop header layout (AM5/AM4/LGA1700/1851 — e.g. ROG STRIX / TUF / PRIME)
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

        // Standard ASRock NCT679x desktop header layout (AM5/AM4 — e.g. Steel Legend / Taichi / Pro RS / Phantom Gaming)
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
        // Ch5 is commonly SYS_FAN3_PUMP / FAN4_PUMP on multi-header Gigabyte boards (advisory, user-confirmable).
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

        public static string DescribeBoardLayoutConfidence(SuperIoChipSpec spec, SystemHardwareInfo sysInfo)
        {
            MotherboardVendorKind vendor = DetectVendor(sysInfo);
            if (spec.Vendor == SuperIoVendor.NuvotonNct6687Dr)
                return "MSI 800-Series Layout (Ch2 PUMP Guard Built-In • Confirm Headers)";
            if (spec.Vendor == SuperIoVendor.NuvotonNct6687)
                return "MSI 600/700-Series Layout (Ch2 PUMP Guard Built-In • Confirm Headers)";
            if (spec.Vendor == SuperIoVendor.NuvotonNct679x)
            {
                switch (vendor)
                {
                    case MotherboardVendorKind.Asus:
                        return "ASUS Vendor Advisory Layout (Ch6 AIO_PUMP Hint • Please Confirm)";
                    case MotherboardVendorKind.Asrock:
                        return "ASRock Vendor Advisory Layout (Ch2 CPU_FAN2/WP Hint • Please Confirm)";
                    case MotherboardVendorKind.Gigabyte:
                        return "Gigabyte Vendor Advisory Layout (Ch5 PUMP Hint • Please Confirm)";
                    default:
                        return "Generic Nuvoton NCT679x Layout (Verify Pump & Fan Headers)";
                }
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

            // MSI NCT6687D-R & NCT6687D use HardwareBackend's verified MSI header maps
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

            // Banked Nuvoton NCT679x (ASUS / ASRock / Gigabyte / Generic Desktop)
            if (spec.Vendor == SuperIoVendor.NuvotonNct679x)
            {
                int idx = physicalChannel - 1;
                if (vendor == MotherboardVendorKind.Asus && idx >= 0 && idx < AsusNct679xLabels.Length)
                {
                    hint.Label = AsusNct679xLabels[idx];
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

            // Standard ITE Mini PC / NAS layout (unchanged defaults)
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
