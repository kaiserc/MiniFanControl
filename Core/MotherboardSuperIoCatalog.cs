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

    public enum MiniPcSuperIoFamily
    {
        Unknown = 0,
        BeelinkSerGtr = 1,
        GmktecNucBoxIte = 2,
        MinisforumModt = 3,
        ToptonCwwkNas = 4,
        MinisforumAiX1 = 5,
        GmktecNeoX1Aio = 6,
        AoostarTianbeiNas = 7,
        BeelinkMeProNas = 8,
        MinisforumWorkstationNasIte = 9,
        HcTechAoostarMiniIte = 10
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
    /// SMBIOS motherboard vendor &amp; family metadata catalog for AMD AM4 and AM5 desktop boards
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

        // Advisory IT8613E header labels for Beelink SER6/7/8/9/10 & GTR7/GTR9 Pro Mini PCs
        private static readonly string[] BeelinkIteMiniLabels = new string[]
        {
            "CPU FAN",
            "SYS / SSD FAN",
            "AUX FAN 3",
            "AUX FAN 4",
            "AUX FAN 5"
        };

        // Advisory IT8613E header labels for GMKtec NucBox K6 / K8 Plus / M6 / M7 / M7 Pro Mini PCs
        private static readonly string[] GmktecIteMiniLabels = new string[]
        {
            "APU FAN",
            "SYS FAN (RAM/NVMe)",
            "AUX FAN 3",
            "AUX FAN 4",
            "AUX FAN 5"
        };

        // Advisory IT8613E header labels for Minisforum MoDT Mini-ITX boards (BD770i / BD790i / BD795i SE)
        private static readonly string[] MinisforumModtIteLabels = new string[]
        {
            "CPU_FAN",
            "SYS_FAN1",
            "SSD_FAN",
            "SYS_FAN2",
            "SYS_FAN3"
        };

        // Advisory IT8613E header labels for Minisforum BD795M mATX (PCB F1FXM_MB_V1.1 — verified 5x 4-pin PWM incl. AIO_PUMP, no SSD_FAN)
        private static readonly string[] MinisforumBd795mIteLabels = new string[]
        {
            "CPU_FAN",
            "AIO_PUMP",
            "SYS_FAN1",
            "SYS_FAN2",
            "SYS_FAN3"
        };

        // Advisory ITE SmartGuardian header labels for Minisforum AI X1 Lite / AI X1 Pro-370 / AI X1 Pro-470
        private static readonly string[] MinisforumAiX1IteLabels = new string[]
        {
            "CPU FAN",
            "SYS / SSD FAN",
            "AUX FAN 3",
            "AUX FAN 4",
            "AUX FAN 5"
        };

        // Advisory IT8613E header labels for Topton / CWWK / KingNovy AMD Ryzen NAS Mini-ITX boards (e.g. N17 7840HS/8845HS)
        private static readonly string[] ToptonCwwkNasIteLabels = new string[]
        {
            "CPU_FAN",
            "HDD_FAN1",
            "HDD_FAN2",
            "SYS_FAN1",
            "SYS_FAN2"
        };

        // Advisory ITE SmartGuardian header labels for GMKtec NEO-X1 Pro (9955HX3D + desktop RTX 5070 + 240mm AIO)
        // BIOS V1.09 Pc Health Status flags Fan 2 (Fan off: 5 C / Start PWM: 90) as likely AIO pump header (user-confirmable).
        private static readonly string[] GmktecNeoX1IteLabels = new string[]
        {
            "FAN 1 (CPU / RAD)",
            "FAN 2 (AIO PUMP)",
            "FAN 3 (SYS)",
            "AUX FAN 4",
            "AUX FAN 5"
        };

        // Advisory IT8613E header labels for AOOSTAR / TianBei NAS (WTR MAX HCAR7000-NR V0.2 live IT8613E: CPU/Fan4/Fan5; WTR Pro AR5000-MI2)
        // Preserves Ch2 = SYS FAN (RamAndNvme) & Ch3 = REAR / BAY FAN (StorageMax) while labeling Ch4/Ch5 HDD bay headers explicitly.
        private static readonly string[] AoostarTianbeiNasIteLabels = new string[]
        {
            "APU FAN",
            "SYS FAN",
            "REAR / BAY FAN",
            "HDD BAY FAN 1",
            "HDD BAY FAN 2"
        };

        // Advisory IT8613E header labels for Beelink ME Pro AI 470 4-bay modular NAS (BIOS Pc Health Status: CPU/SYS/SYS1/SYS2)
        private static readonly string[] BeelinkMeProNasIteLabels = new string[]
        {
            "CPU FAN",
            "SYS FAN",
            "HDD / SYS FAN 1",
            "HDD / SYS FAN 2",
            "AUX FAN 5"
        };

        // Advisory ITE Hardware Monitor labels for Minisforum MS-S1 Max & AtomMan G1 Pro (BIOS: CPU / SYS / SSD Fan Setting)
        private static readonly string[] MinisforumWorkstationIteLabels = new string[]
        {
            "CPU FAN",
            "SYS FAN",
            "SSD FAN",
            "AUX FAN 4",
            "AUX FAN 5"
        };

        // Advisory ITE Hardware Monitor labels for Minisforum N5 Max 5-bay Strix Halo NAS
        private static readonly string[] MinisforumN5MaxIteLabels = new string[]
        {
            "CPU FAN",
            "SYS FAN",
            "HDD BAY FAN 1",
            "HDD BAY FAN 2",
            "SSD / AUX FAN"
        };

        // Advisory ITE Pc Health Status labels for Minisforum AtomMan G7 PT (BIOS: CPU FAN, SSD FAN, DDR FAN, SYS FAN)
        private static readonly string[] MinisforumAtomManG7PtIteLabels = new string[]
        {
            "CPU FAN",
            "SSD FAN",
            "DDR FAN",
            "SYS FAN",
            "AUX FAN 5"
        };

        // Advisory IT8613E labels for BIOS-confirmed HC Technology / ODM Mini PCs (ACEMAGIC F5A HCAR300_MI3, AOOSTAR GODZ/MACO, SOAYAN EXR1, ALLIWAVA U58)
        private static readonly string[] HcTechMiniIteLabels = new string[]
        {
            "CPU FAN",
            "SYS FAN",
            "AUX FAN 3",
            "AUX FAN 4",
            "AUX FAN 5"
        };

        public static MiniPcSuperIoFamily DetectMiniPcFamily(SystemHardwareInfo sysInfo)
        {
            if (sysInfo == null) return MiniPcSuperIoFamily.Unknown;
            return DetectMiniPcFamily(sysInfo.Manufacturer, sysInfo.BaseBoard, sysInfo.ProductName);
        }

        public static MiniPcSuperIoFamily DetectMiniPcFamily(string manufacturer, string baseBoard, string productName)
        {
            string combined = ((manufacturer ?? "") + " " + (baseBoard ?? "") + " " + (productName ?? "")).ToUpperInvariant();
            if (combined.IndexOf("BD770I", StringComparison.Ordinal) >= 0
                || combined.IndexOf("BD790I", StringComparison.Ordinal) >= 0
                || combined.IndexOf("BD795I", StringComparison.Ordinal) >= 0
                || combined.IndexOf("BD795M", StringComparison.Ordinal) >= 0
                || combined.IndexOf("BD895I", StringComparison.Ordinal) >= 0
                || combined.IndexOf("895D7", StringComparison.Ordinal) >= 0
                || combined.IndexOf("F1FXM", StringComparison.Ordinal) >= 0
                || combined.IndexOf("AR900I", StringComparison.Ordinal) >= 0)
            {
                return MiniPcSuperIoFamily.MinisforumModt;
            }
            if (combined.IndexOf("NEO-X1", StringComparison.Ordinal) >= 0
                || combined.IndexOf("GMK_NEO-X1", StringComparison.Ordinal) >= 0)
            {
                return MiniPcSuperIoFamily.GmktecNeoX1Aio;
            }
            if (combined.IndexOf("MS-S1", StringComparison.Ordinal) >= 0
                || combined.IndexOf("N5 MAX", StringComparison.Ordinal) >= 0
                || combined.IndexOf("G7 PT", StringComparison.Ordinal) >= 0
                || combined.IndexOf("DR3AA001", StringComparison.Ordinal) >= 0
                || combined.IndexOf("G1 PRO", StringComparison.Ordinal) >= 0)
            {
                return MiniPcSuperIoFamily.MinisforumWorkstationNasIte;
            }
            if (combined.IndexOf("F8BSV", StringComparison.Ordinal) >= 0
                || combined.IndexOf("F8BSW", StringComparison.Ordinal) >= 0
                || combined.IndexOf("F8BAC", StringComparison.Ordinal) >= 0
                || combined.IndexOf("GPBAC", StringComparison.Ordinal) >= 0
                || ((combined.IndexOf("GMKTEC", StringComparison.Ordinal) < 0
                        && combined.IndexOf("EVO-X1", StringComparison.Ordinal) < 0
                        && combined.IndexOf("NEO-X1", StringComparison.Ordinal) < 0)
                    && (combined.IndexOf("X1 PRO", StringComparison.Ordinal) >= 0
                        || combined.IndexOf("X1 LITE", StringComparison.Ordinal) >= 0)))
            {
                return MiniPcSuperIoFamily.MinisforumAiX1;
            }
            if (combined.IndexOf("WTR MAX", StringComparison.Ordinal) >= 0
                || combined.IndexOf("WTR PRO", StringComparison.Ordinal) >= 0
                || combined.IndexOf("HCAR7000-NR", StringComparison.Ordinal) >= 0
                || combined.IndexOf("AR5000-MI2", StringComparison.Ordinal) >= 0)
            {
                return MiniPcSuperIoFamily.AoostarTianbeiNas;
            }
            if ((combined.IndexOf("BEELINK", StringComparison.Ordinal) >= 0 || combined.IndexOf("AZW", StringComparison.Ordinal) >= 0)
                && combined.IndexOf("ME PRO", StringComparison.Ordinal) >= 0)
            {
                return MiniPcSuperIoFamily.BeelinkMeProNas;
            }
            if (combined.IndexOf("SER8-V13", StringComparison.Ordinal) >= 0
                || combined.IndexOf("SER8-FP8", StringComparison.Ordinal) >= 0
                || combined.IndexOf("SER9-FP8", StringComparison.Ordinal) >= 0
                || ((combined.IndexOf("BEELINK", StringComparison.Ordinal) >= 0 || combined.IndexOf("AZW", StringComparison.Ordinal) >= 0)
                    && (combined.IndexOf("SER5", StringComparison.Ordinal) >= 0
                        || combined.IndexOf("SER6", StringComparison.Ordinal) >= 0
                        || combined.IndexOf("SER7", StringComparison.Ordinal) >= 0
                        || combined.IndexOf("SER8", StringComparison.Ordinal) >= 0
                        || combined.IndexOf("SER9", StringComparison.Ordinal) >= 0
                        || combined.IndexOf("SER10", StringComparison.Ordinal) >= 0
                        || combined.IndexOf("EQR6", StringComparison.Ordinal) >= 0
                        || combined.IndexOf("GTR7", StringComparison.Ordinal) >= 0
                        || combined.IndexOf("GTR9", StringComparison.Ordinal) >= 0)))
            {
                return MiniPcSuperIoFamily.BeelinkSerGtr;
            }
            if (combined.IndexOf("GMKTEC", StringComparison.Ordinal) >= 0
                || combined.IndexOf("NUCBOX", StringComparison.Ordinal) >= 0)
            {
                return MiniPcSuperIoFamily.GmktecNucBoxIte;
            }
            if (combined.IndexOf("CWWK", StringComparison.Ordinal) >= 0
                || combined.IndexOf("TOPTON", StringComparison.Ordinal) >= 0
                || combined.IndexOf("KINGNOVY", StringComparison.Ordinal) >= 0
                || combined.IndexOf("NAS BOARD-AMD", StringComparison.Ordinal) >= 0)
            {
                return MiniPcSuperIoFamily.ToptonCwwkNas;
            }
            if (combined.IndexOf("HCAR300", StringComparison.Ordinal) >= 0
                || combined.IndexOf("HCAR6000-G", StringComparison.Ordinal) >= 0
                || combined.IndexOf("HCA6500", StringComparison.Ordinal) >= 0
                || combined.IndexOf("HCAR5000-MI", StringComparison.Ordinal) >= 0
                || (combined.IndexOf("SOAYAN", StringComparison.Ordinal) >= 0 && combined.IndexOf("EXR1", StringComparison.Ordinal) >= 0)
                || ((combined.IndexOf("ALLIWAVA", StringComparison.Ordinal) >= 0 || combined.IndexOf("GRT", StringComparison.Ordinal) >= 0)
                    && combined.IndexOf("U58", StringComparison.Ordinal) >= 0))
            {
                return MiniPcSuperIoFamily.HcTechAoostarMiniIte;
            }
            return MiniPcSuperIoFamily.Unknown;
        }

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
            if (combined.IndexOf("ASROCK", StringComparison.Ordinal) >= 0
                || combined.IndexOf("B850I LIGHTNING", StringComparison.Ordinal) >= 0)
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

        private static bool IsMinisforumBd795m(SystemHardwareInfo sysInfo)
        {
            if (sysInfo == null) return false;
            string combined = ((sysInfo.BaseBoard ?? "") + " " + (sysInfo.ProductName ?? "")).ToUpperInvariant();
            return combined.IndexOf("BD795M", StringComparison.Ordinal) >= 0
                || combined.IndexOf("F1FXM", StringComparison.Ordinal) >= 0;
        }

        private static bool IsMinisforumN5Max(SystemHardwareInfo sysInfo)
        {
            if (sysInfo == null) return false;
            string combined = ((sysInfo.BaseBoard ?? "") + " " + (sysInfo.ProductName ?? "")).ToUpperInvariant();
            return combined.IndexOf("N5 MAX", StringComparison.Ordinal) >= 0;
        }

        private static bool IsMinisforumAtomManG7Pt(SystemHardwareInfo sysInfo)
        {
            if (sysInfo == null) return false;
            string combined = ((sysInfo.BaseBoard ?? "") + " " + (sysInfo.ProductName ?? "")).ToUpperInvariant();
            return combined.IndexOf("G7 PT", StringComparison.Ordinal) >= 0
                || combined.IndexOf("DR3AA001", StringComparison.Ordinal) >= 0;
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
            if (spec.Vendor == SuperIoVendor.Ite)
            {
                switch (DetectMiniPcFamily(sysInfo))
                {
                    case MiniPcSuperIoFamily.MinisforumModt:
                        if (IsMinisforumBd795m(sysInfo))
                            return "Minisforum BD795M (F1FXM) IT8613E Advisory Layout (Ch2 AIO_PUMP Hint • Confirm Headers)";
                        return "Minisforum MoDT IT8613E Advisory Layout (CPU_FAN + SYS_FAN1 + SSD_FAN • Confirm Headers)";
                    case MiniPcSuperIoFamily.MinisforumWorkstationNasIte:
                        if (IsMinisforumN5Max(sysInfo))
                            return "Minisforum N5 Max ITE Advisory Layout (CPU + Sys + NAS Bay Fans • Confirm Headers)";
                        if (IsMinisforumAtomManG7Pt(sysInfo))
                            return "Minisforum AtomMan G7 PT ITE Advisory Layout (CPU + SSD + DDR Fans • Confirm Headers)";
                        return "Minisforum Workstation ITE Advisory Layout (CPU + SYS + SSD Fan • Confirm Headers)";
                    case MiniPcSuperIoFamily.MinisforumAiX1:
                        return "Minisforum AI X1 ITE Advisory Layout (CPU + SYS/SSD Fan • Confirm Headers)";
                    case MiniPcSuperIoFamily.GmktecNeoX1Aio:
                        return "GMKtec NEO-X1 Pro ITE Advisory Layout (Ch2 AIO Pump Hint • Please Confirm)";
                    case MiniPcSuperIoFamily.AoostarTianbeiNas:
                        return "AOOSTAR / TianBei NAS IT8613E Advisory Layout (APU + Sys + HDD Bay Fans • Confirm Headers)";
                    case MiniPcSuperIoFamily.BeelinkMeProNas:
                        return "Beelink ME Pro NAS IT8613E Advisory Layout (CPU + Sys + HDD Bay Fans • Confirm Headers)";
                    case MiniPcSuperIoFamily.BeelinkSerGtr:
                        return "Beelink SER/GTR IT8613E Advisory Layout (Verify Fan Channels & Polarity)";
                    case MiniPcSuperIoFamily.GmktecNucBoxIte:
                        return "GMKtec NucBox IT8613E Advisory Layout (APU + RAM/NVMe Sys Fan • Confirm Headers)";
                    case MiniPcSuperIoFamily.ToptonCwwkNas:
                        return "Topton / CWWK Ryzen NAS IT8613E Advisory Layout (CPU_FAN + HDD/Storage Fans • Confirm Headers)";
                    case MiniPcSuperIoFamily.HcTechAoostarMiniIte:
                        return "HC Tech / ODM Mini PC IT8613E Advisory Layout (CPU + SYS Fan • Confirm Headers)";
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

            // Advisory Mini PC / MoDT ITE Super I/O boards (Beelink SER/GTR, GMKtec NucBox IT8613E, Minisforum BD770i/790i/795i/795M)
            if (spec.Vendor == SuperIoVendor.Ite)
            {
                MiniPcSuperIoFamily miniFam = DetectMiniPcFamily(sysInfo);
                int idx = physicalChannel - 1;
                if (miniFam == MiniPcSuperIoFamily.MinisforumModt)
                {
                    bool isBd795m = IsMinisforumBd795m(sysInfo);
                    string[] mfLabels = isBd795m ? MinisforumBd795mIteLabels : MinisforumModtIteLabels;
                    hint.Label = (idx >= 0 && idx < mfLabels.Length)
                        ? mfLabels[idx]
                        : string.Format(CultureInfo.InvariantCulture, "SYS_FAN{0}", physicalChannel);
                    hint.Role = (fanId == 1) ? FanChannelRole.Apu : (fanId == 2 ? FanChannelRole.System : FanChannelRole.Aux);
                    hint.ThermalSource = (physicalChannel == 1 || fanId == 1)
                        ? FanThermalSource.CpuOnly
                        : (!isBd795m && physicalChannel == 3 ? FanThermalSource.NvmeMax : FanThermalSource.CpuGpu);
                    hint.IsBuiltInProtectedPump = false;
                    hint.IsVendorAdvisoryPump = (isBd795m && physicalChannel == 2);
                    return hint;
                }
                if (miniFam == MiniPcSuperIoFamily.MinisforumWorkstationNasIte)
                {
                    if (IsMinisforumN5Max(sysInfo))
                    {
                        hint.Label = (idx >= 0 && idx < MinisforumN5MaxIteLabels.Length)
                            ? MinisforumN5MaxIteLabels[idx]
                            : string.Format(CultureInfo.InvariantCulture, "AUX FAN {0}", physicalChannel);
                        hint.Role = (fanId == 1)
                            ? FanChannelRole.Apu
                            : (physicalChannel == 3 || physicalChannel == 4 ? FanChannelRole.HddBay : (physicalChannel == 5 ? FanChannelRole.Ssd : FanChannelRole.System));
                        hint.ThermalSource = (physicalChannel == 1 || fanId == 1)
                            ? FanThermalSource.CpuOnly
                            : (physicalChannel == 3 || physicalChannel == 4 ? FanThermalSource.StorageMax : (physicalChannel == 5 ? FanThermalSource.NvmeMax : FanThermalSource.RamAndNvme));
                    }
                    else if (IsMinisforumAtomManG7Pt(sysInfo))
                    {
                        hint.Label = (idx >= 0 && idx < MinisforumAtomManG7PtIteLabels.Length)
                            ? MinisforumAtomManG7PtIteLabels[idx]
                            : string.Format(CultureInfo.InvariantCulture, "AUX FAN {0}", physicalChannel);
                        hint.Role = (fanId == 1)
                            ? FanChannelRole.Apu
                            : (physicalChannel == 2 ? FanChannelRole.Ssd : FanChannelRole.System);
                        hint.ThermalSource = (physicalChannel == 1 || fanId == 1)
                            ? FanThermalSource.CpuOnly
                            : (physicalChannel == 2 ? FanThermalSource.NvmeMax : (physicalChannel == 3 ? FanThermalSource.RamAndNvme : FanThermalSource.CpuGpu));
                    }
                    else
                    {
                        hint.Label = (idx >= 0 && idx < MinisforumWorkstationIteLabels.Length)
                            ? MinisforumWorkstationIteLabels[idx]
                            : string.Format(CultureInfo.InvariantCulture, "AUX FAN {0}", physicalChannel);
                        hint.Role = (fanId == 1)
                            ? FanChannelRole.Apu
                            : (physicalChannel == 3 ? FanChannelRole.Ssd : FanChannelRole.System);
                        hint.ThermalSource = (physicalChannel == 1 || fanId == 1)
                            ? FanThermalSource.CpuOnly
                            : (physicalChannel == 3 ? FanThermalSource.NvmeMax : FanThermalSource.CpuGpu);
                    }
                    hint.IsBuiltInProtectedPump = false;
                    hint.IsVendorAdvisoryPump = false;
                    return hint;
                }
                if (miniFam == MiniPcSuperIoFamily.MinisforumAiX1)
                {
                    hint.Label = (idx >= 0 && idx < MinisforumAiX1IteLabels.Length)
                        ? MinisforumAiX1IteLabels[idx]
                        : string.Format(CultureInfo.InvariantCulture, "AUX FAN {0}", physicalChannel);
                    hint.Role = (fanId == 1) ? FanChannelRole.Apu : (fanId == 2 ? FanChannelRole.System : FanChannelRole.Aux);
                    hint.ThermalSource = (physicalChannel == 1 || fanId == 1) ? FanThermalSource.CpuOnly : FanThermalSource.RamAndNvme;
                    hint.IsBuiltInProtectedPump = false;
                    hint.IsVendorAdvisoryPump = false;
                    return hint;
                }
                if (miniFam == MiniPcSuperIoFamily.GmktecNeoX1Aio)
                {
                    hint.Label = (idx >= 0 && idx < GmktecNeoX1IteLabels.Length)
                        ? GmktecNeoX1IteLabels[idx]
                        : string.Format(CultureInfo.InvariantCulture, "AUX FAN {0}", physicalChannel);
                    hint.Role = (fanId == 1) ? FanChannelRole.Apu : (fanId == 2 ? FanChannelRole.System : FanChannelRole.Aux);
                    hint.ThermalSource = (physicalChannel == 1 || physicalChannel == 2 || fanId == 1)
                        ? FanThermalSource.CpuOnly
                        : FanThermalSource.CpuGpu;
                    hint.IsBuiltInProtectedPump = false;
                    hint.IsVendorAdvisoryPump = (physicalChannel == 2); // BIOS V1.09 Fan 2 (Fan off: 5C / Start PWM: 90) AIO pump hint
                    return hint;
                }
                if (miniFam == MiniPcSuperIoFamily.AoostarTianbeiNas)
                {
                    hint.Label = (idx >= 0 && idx < AoostarTianbeiNasIteLabels.Length)
                        ? AoostarTianbeiNasIteLabels[idx]
                        : string.Format(CultureInfo.InvariantCulture, "HDD BAY FAN {0}", physicalChannel);
                    hint.Role = (fanId == 1)
                        ? FanChannelRole.Apu
                        : (physicalChannel == 2 ? FanChannelRole.System : FanChannelRole.HddBay);
                    hint.ThermalSource = (physicalChannel == 1 || fanId == 1)
                        ? FanThermalSource.CpuOnly
                        : (physicalChannel == 2 ? FanThermalSource.RamAndNvme : FanThermalSource.StorageMax);
                    hint.IsBuiltInProtectedPump = false;
                    hint.IsVendorAdvisoryPump = false;
                    return hint;
                }
                if (miniFam == MiniPcSuperIoFamily.BeelinkMeProNas)
                {
                    hint.Label = (idx >= 0 && idx < BeelinkMeProNasIteLabels.Length)
                        ? BeelinkMeProNasIteLabels[idx]
                        : string.Format(CultureInfo.InvariantCulture, "AUX FAN {0}", physicalChannel);
                    hint.Role = (fanId == 1)
                        ? FanChannelRole.Apu
                        : (physicalChannel == 3 || physicalChannel == 4 ? FanChannelRole.HddBay : FanChannelRole.System);
                    hint.ThermalSource = (physicalChannel == 1 || fanId == 1)
                        ? FanThermalSource.CpuOnly
                        : (physicalChannel == 3 || physicalChannel == 4 ? FanThermalSource.StorageMax : FanThermalSource.RamAndNvme);
                    hint.IsBuiltInProtectedPump = false;
                    hint.IsVendorAdvisoryPump = false;
                    return hint;
                }
                if (miniFam == MiniPcSuperIoFamily.BeelinkSerGtr)
                {
                    hint.Label = (idx >= 0 && idx < BeelinkIteMiniLabels.Length)
                        ? BeelinkIteMiniLabels[idx]
                        : string.Format(CultureInfo.InvariantCulture, "AUX FAN {0}", physicalChannel);
                    hint.Role = (fanId == 1) ? FanChannelRole.Apu : (fanId == 2 ? FanChannelRole.System : FanChannelRole.Aux);
                    hint.ThermalSource = (physicalChannel == 1 || fanId == 1) ? FanThermalSource.CpuOnly : FanThermalSource.RamAndNvme;
                    hint.IsBuiltInProtectedPump = false;
                    hint.IsVendorAdvisoryPump = false;
                    return hint;
                }
                if (miniFam == MiniPcSuperIoFamily.GmktecNucBoxIte)
                {
                    hint.Label = (idx >= 0 && idx < GmktecIteMiniLabels.Length)
                        ? GmktecIteMiniLabels[idx]
                        : string.Format(CultureInfo.InvariantCulture, "AUX FAN {0}", physicalChannel);
                    hint.Role = (fanId == 1) ? FanChannelRole.Apu : (fanId == 2 ? FanChannelRole.System : FanChannelRole.Aux);
                    hint.ThermalSource = (physicalChannel == 1 || fanId == 1) ? FanThermalSource.CpuOnly : FanThermalSource.RamAndNvme;
                    hint.IsBuiltInProtectedPump = false;
                    hint.IsVendorAdvisoryPump = false;
                    return hint;
                }
                if (miniFam == MiniPcSuperIoFamily.ToptonCwwkNas)
                {
                    hint.Label = (idx >= 0 && idx < ToptonCwwkNasIteLabels.Length)
                        ? ToptonCwwkNasIteLabels[idx]
                        : string.Format(CultureInfo.InvariantCulture, "SYS_FAN{0}", physicalChannel);
                    hint.Role = (fanId == 1)
                        ? FanChannelRole.Apu
                        : (physicalChannel == 2 || physicalChannel == 3 ? FanChannelRole.HddBay : FanChannelRole.System);
                    hint.ThermalSource = (physicalChannel == 1 || fanId == 1)
                        ? FanThermalSource.CpuOnly
                        : (physicalChannel == 2 || physicalChannel == 3 ? FanThermalSource.StorageMax : FanThermalSource.RamAndNvme);
                    hint.IsBuiltInProtectedPump = false;
                    hint.IsVendorAdvisoryPump = false;
                    return hint;
                }
                if (miniFam == MiniPcSuperIoFamily.HcTechAoostarMiniIte)
                {
                    hint.Label = (idx >= 0 && idx < HcTechMiniIteLabels.Length)
                        ? HcTechMiniIteLabels[idx]
                        : string.Format(CultureInfo.InvariantCulture, "AUX FAN {0}", physicalChannel);
                    hint.Role = (fanId == 1) ? FanChannelRole.Apu : (fanId == 2 ? FanChannelRole.System : FanChannelRole.Aux);
                    hint.ThermalSource = (physicalChannel == 1 || fanId == 1) ? FanThermalSource.CpuOnly : FanThermalSource.RamAndNvme;
                    hint.IsBuiltInProtectedPump = false;
                    hint.IsVendorAdvisoryPump = false;
                    return hint;
                }
            }

            // Standard ITE Mini PC / NAS layout (AOOSTAR, TOPC, KTHIN, generic ITE — unchanged)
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
