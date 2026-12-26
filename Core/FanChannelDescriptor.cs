using System;

namespace MiniFanControl
{
    public enum FanChannelRole
    {
        Apu = 0,
        System = 1,
        Ssd = 2,
        HddBay = 3,
        Pcie = 4,
        Aux = 5
    }

    public enum FanThermalSource
    {
        Auto = 0,
        CpuGpu = 1,
        RamAndNvme = 2,
        NvmeMax = 3,
        HddMax = 4,
        StorageMax = 5,
        ChassisAmbient = 6,
        CpuOnly = 7,
        GpuOnly = 8,
        RamOnly = 9,
        VrmOrPch = 10
    }

    /// <summary>
    /// Describes a logical fan channel on a Mini PC or multi-bay NAS chassis (1..6 channels).
    /// Supports both tachometer-monitored fans and PWM-only headers (e.g. Minisforum N5 PCIe fan
    /// with HasTachometer = false, which is automatically exempted from RPM stall alarms).
    /// </summary>
    public sealed class FanChannelDescriptor
    {
        public int FanId; // 1-based channel ID (1..6)
        public string Label;
        public FanChannelRole Role;
        public FanThermalSource ThermalSource;
        public bool HasTachometer;
        public bool IsWritable;

        /// <summary>
        /// Physical ITE Super I/O channel (1..6). 0 means legacy auto-latch behavior for 1-2 fan profiles.
        /// </summary>
        public int SuperIoChannel;

        /// <summary>
        /// Optional EC register offsets for EC-managed channels (0x00 if unused or Super I/O controlled).
        /// </summary>
        public byte EcCtrlReg;
        public byte EcTachHi;
        public byte EcTachLo;

        public FanChannelDescriptor()
        {
            FanId = 1;
            Label = "FAN";
            Role = FanChannelRole.Aux;
            ThermalSource = FanThermalSource.Auto;
            HasTachometer = true;
            IsWritable = true;
            SuperIoChannel = 0;
        }

        public FanChannelDescriptor Clone()
        {
            return (FanChannelDescriptor)MemberwiseClone();
        }

        public static string GetDefaultLabel(int fanId, FanChannelRole role)
        {
            switch (role)
            {
                case FanChannelRole.Apu: return "APU FAN";
                case FanChannelRole.System: return "SYS FAN";
                case FanChannelRole.Ssd: return "SSD FAN";
                case FanChannelRole.HddBay: return "HDD BAY";
                case FanChannelRole.Pcie: return "PCIe FAN";
                default: return string.Format("AUX FAN {0}", fanId);
            }
        }

        public static string GetThermalSourceLabel(FanThermalSource src)
        {
            switch (src)
            {
                case FanThermalSource.CpuOnly: return "CPU";
                case FanThermalSource.GpuOnly: return "GPU";
                case FanThermalSource.CpuGpu: return "CPU / GPU (Max)";
                case FanThermalSource.ChassisAmbient: return "Chassis Ambient";
                case FanThermalSource.VrmOrPch: return "VRM / Chipset";
                case FanThermalSource.RamOnly: return "RAM (DDR5)";
                case FanThermalSource.RamAndNvme: return "RAM & NVMe";
                case FanThermalSource.NvmeMax: return "NVMe SSD";
                case FanThermalSource.HddMax: return "SATA HDD";
                case FanThermalSource.StorageMax: return "Storage (Max)";
                default: return "Auto";
            }
        }
    }

    /// <summary>
    /// Live telemetry snapshot for an individual fan channel (especially channels 3..6 on NAS Mini PCs).
    /// </summary>
    public struct FanChannelReading
    {
        public int FanId;
        public string Label;
        public FanChannelRole Role;
        public int Rpm;
        public int DutyPct;
        public bool IsManual;
        public bool HasTachometer;
        public bool IsWritable;
        public int SuperIoChannel;
    }
}
