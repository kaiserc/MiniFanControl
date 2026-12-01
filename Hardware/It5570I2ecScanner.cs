using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MiniFanControl
{
    public sealed class It5570I2ecSnapshot
    {
        public DateTime Timestamp = DateTime.Now;
        public string Label = "Snapshot";
        public ushort ConfigPort;
        public ushort ChipId;
        public bool Detected;
        public bool I2ecReadable;
        public byte[] PwmBlock = new byte[0x50];  // 0x1800..0x184F (DCR0..DCR7, CTR0..3, F1/F2 Tach counters)
        public byte[] Sram0400 = new byte[0x100]; // 0x0400..0x04FF (EC internal XDATA bank 0x0400)
        public byte[] Sram0500 = new byte[0x100]; // 0x0500..0x05FF (EC internal XDATA bank 0x0500)
        public int CpuTemp;
        public int GpuTemp;
        public int ApuPowerWatts;
    }

    public sealed class It5570I2ecDiffEntry
    {
        public ushort Address;
        public byte IdleValue;
        public byte LoadValue;
        public string Region;
        public string Role;
    }

    /// <summary>
    /// Strictly read-only ITE IT5570E / IT55xx Embedded Controller indirect SRAM & PWM/Tachometer
    /// diagnostic scanner using LPC Super I/O Depth-2 addressing (D2ADR = 0x2E, D2DAT = 0x2F,
    /// I2EC_ADDR_H = 0x11, I2EC_ADDR_L = 0x10, I2EC_DATA = 0x12) over ports 0x4E/0x4F or 0x2E/0x2F.
    /// Never writes to EC RAM or hardware PWM registers — safe for discovering fan offsets on
    /// white-label IT5570E boards (such as the ADREAMER AriesBox 10 / PB07) whose ACPI EC 0x62/0x66
    /// window does not expose tachometer or fan PWM bytes.
    /// </summary>
    public static class It5570I2ecScanner
    {
        public const ushort PWM_BLOCK_BASE = 0x1800;
        public const int PWM_BLOCK_LENGTH = 0x50;
        public const ushort SRAM_0400_BASE = 0x0400;
        public const ushort SRAM_0500_BASE = 0x0500;
        public const int SRAM_PAGE_LENGTH = 0x100;

        private const byte SIO_REG_CHIP_ID_HI = 0x20;
        private const byte SIO_REG_CHIP_ID_LO = 0x21;
        private const byte SIO_REG_D2ADR      = 0x2E;
        private const byte SIO_REG_D2DAT      = 0x2F;
        private const byte I2EC_ADDR_L        = 0x10;
        private const byte I2EC_ADDR_H        = 0x11;
        private const byte I2EC_DATA          = 0x12;

        public static bool IsIt55xxChipId(ushort chipId)
        {
            return chipId != 0 && chipId != 0xFFFF && ((chipId & 0xFF00) == 0x5500);
        }

        private static ushort ReadChipId(ushort cfgPort)
        {
            ushort valPort = (ushort)(cfgPort + 1);
            HardwareBackend.WritePortByte(cfgPort, SIO_REG_CHIP_ID_HI);
            byte hi = HardwareBackend.ReadPortByte(valPort);
            HardwareBackend.WritePortByte(cfgPort, SIO_REG_CHIP_ID_LO);
            byte lo = HardwareBackend.ReadPortByte(valPort);
            return (ushort)((hi << 8) | lo);
        }

        private static bool TryDetectIt55xxPort(ushort cfgPort, out ushort chipId, out bool enteredConfigMode)
        {
            chipId = 0;
            enteredConfigMode = false;
            bool usePawnLpc = (NativeInpOut.ActiveDriver == HardwareDriverEngine.PawnIO && PawnIoDriver.HasLpcModule);
            if (usePawnLpc)
            {
                PawnIoDriver.TrySelectSuperIoSlot(cfgPort == 0x4E ? 1 : 0);
            }

            // Many IT5570E boards expose Chip ID & D2ADR/D2DAT directly without a config-enter key
            ushort directId = ReadChipId(cfgPort);
            if (IsIt55xxChipId(directId))
            {
                chipId = directId;
                return true;
            }

            // Fallback: standard ITE enter sequence
            HardwareBackend.WritePortByte(cfgPort, 0x87);
            HardwareBackend.WritePortByte(cfgPort, 0x01);
            HardwareBackend.WritePortByte(cfgPort, 0x55);
            HardwareBackend.WritePortByte(cfgPort, (byte)(cfgPort == 0x4E ? 0xAA : 0x55));

            ushort enteredId = ReadChipId(cfgPort);
            if (IsIt55xxChipId(enteredId))
            {
                chipId = enteredId;
                enteredConfigMode = true;
                return true;
            }

            // Clean exit on miss
            HardwareBackend.WritePortByte(cfgPort, 0x02);
            HardwareBackend.WritePortByte((ushort)(cfgPort + 1), 0x02);
            return false;
        }

        private static byte ReadI2ecByteUnsafe(ushort cfgPort, ushort ecAddr)
        {
            ushort valPort = (ushort)(cfgPort + 1);
            // Depth-2 indirect read ONLY: writes address pointers (0x11 / 0x10), then reads data (0x12)
            HardwareBackend.WritePortByte(cfgPort, SIO_REG_D2ADR);
            HardwareBackend.WritePortByte(valPort, I2EC_ADDR_H);
            HardwareBackend.WritePortByte(cfgPort, SIO_REG_D2DAT);
            HardwareBackend.WritePortByte(valPort, (byte)(ecAddr >> 8));

            HardwareBackend.WritePortByte(cfgPort, SIO_REG_D2ADR);
            HardwareBackend.WritePortByte(valPort, I2EC_ADDR_L);
            HardwareBackend.WritePortByte(cfgPort, SIO_REG_D2DAT);
            HardwareBackend.WritePortByte(valPort, (byte)(ecAddr & 0xFF));

            HardwareBackend.WritePortByte(cfgPort, SIO_REG_D2ADR);
            HardwareBackend.WritePortByte(valPort, I2EC_DATA);
            HardwareBackend.WritePortByte(cfgPort, SIO_REG_D2DAT);
            return HardwareBackend.ReadPortByte(valPort);
        }

        private static void ReadI2ecRangeUnsafe(ushort cfgPort, ushort startAddr, byte[] dest)
        {
            for (int i = 0; i < dest.Length; i++)
            {
                dest[i] = ReadI2ecByteUnsafe(cfgPort, (ushort)(startAddr + i));
            }
        }

        private static bool HasReadableData(byte[] buf)
        {
            if (buf == null || buf.Length == 0) return false;
            bool allZero = true;
            bool allFF = true;
            for (int i = 0; i < buf.Length; i++)
            {
                if (buf[i] != 0x00) allZero = false;
                if (buf[i] != 0xFF) allFF = false;
                if (!allZero && !allFF) return true;
            }
            return false;
        }

        public static It5570I2ecSnapshot CaptureSimulatedSnapshot(string label, bool underLoad)
        {
            It5570I2ecSnapshot snap = new It5570I2ecSnapshot
            {
                Timestamp = DateTime.Now,
                Label = label ?? (underLoad ? "Simulated Load" : "Simulated Idle"),
                ConfigPort = 0x4E,
                ChipId = 0x5570,
                Detected = true,
                I2ecReadable = true,
                CpuTemp = underLoad ? 82 : 41,
                GpuTemp = underLoad ? 64 : 36,
                ApuPowerWatts = underLoad ? 52 : 7
            };

            // Hardware PWM block (0x1800..0x184F)
            snap.PwmBlock[0x01] = 0xFF; // CTR0 = 255
            snap.PwmBlock[0x03] = (byte)(underLoad ? 0xC8 : 0x50); // DCR1 (Fan 2 / Aux PWM)
            snap.PwmBlock[0x09] = (byte)(underLoad ? 0xE6 : 0x60); // DCR7 (CPU Fan PWM)
            // F1TLRR/F1TMRR (0x181E..0x181F) counter drops as fan spins faster
            ushort f1Raw = (ushort)(underLoad ? 0x01A0 : 0x0360);
            snap.PwmBlock[0x1E] = (byte)(f1Raw & 0xFF);
            snap.PwmBlock[0x1F] = (byte)(f1Raw >> 8);
            snap.PwmBlock[0x23] = 0x02; // ZTIER enabled

            // EC internal XDATA SRAM bank 0x0400
            snap.Sram0400[0x2C] = (byte)(underLoad ? 0xE6 : 0x60); // Firmware PWM source byte
            snap.Sram0400[0x70] = (byte)snap.CpuTemp;
            return snap;
        }

        public static It5570I2ecSnapshot CaptureSnapshot(IHardwareBackend hw, string label = "Snapshot", bool demoMode = false, bool demoLoad = false)
        {
            if (demoMode)
                return CaptureSimulatedSnapshot(label, demoLoad);

            It5570I2ecSnapshot snap = new It5570I2ecSnapshot
            {
                Timestamp = DateTime.Now,
                Label = label ?? "Snapshot"
            };

            if (hw != null)
            {
                try
                {
                    FanStatus st = hw.GetStatus();
                    snap.CpuTemp = st.CpuTemp;
                    snap.GpuTemp = st.GpuTemp;
                    snap.ApuPowerWatts = st.ApuPowerWatts;
                }
                catch { }
            }

            if (!NativeInpOut.IsDriverOpen())
                return snap;

            using (var lockScope = EcBusMutex.AcquireEc(120))
            {
                if (!lockScope.Acquired)
                    return snap;

                ushort[] probePorts = new ushort[] { 0x4E, 0x2E };
                ushort activePort = 0;
                ushort chipId = 0;
                bool enteredCfg = false;

                for (int i = 0; i < probePorts.Length; i++)
                {
                    if (TryDetectIt55xxPort(probePorts[i], out chipId, out enteredCfg))
                    {
                        activePort = probePorts[i];
                        break;
                    }
                }

                if (activePort == 0)
                    return snap;

                snap.ConfigPort = activePort;
                snap.ChipId = chipId;
                snap.Detected = true;

                try
                {
                    ReadI2ecRangeUnsafe(activePort, PWM_BLOCK_BASE, snap.PwmBlock);
                    ReadI2ecRangeUnsafe(activePort, SRAM_0400_BASE, snap.Sram0400);
                    ReadI2ecRangeUnsafe(activePort, SRAM_0500_BASE, snap.Sram0500);
                    snap.I2ecReadable = HasReadableData(snap.PwmBlock)
                        || HasReadableData(snap.Sram0400)
                        || HasReadableData(snap.Sram0500);
                }
                finally
                {
                    if (enteredCfg)
                    {
                        HardwareBackend.WritePortByte(activePort, 0x02);
                        HardwareBackend.WritePortByte((ushort)(activePort + 1), 0x02);
                    }
                }
            }

            return snap;
        }

        public static string DescribePwmBlockOffset(int offset)
        {
            if (offset == 0x01) return "CTR0 (Cycle Time Reg 0)";
            if (offset >= 0x02 && offset <= 0x09) return string.Format("DCR{0} (PWM Channel {0} Duty)", offset - 2);
            if (offset == 0x1E) return "F1TLRR (Fan 1 Tach Counter LSB)";
            if (offset == 0x1F) return "F1TMRR (Fan 1 Tach Counter MSB)";
            if (offset == 0x20) return "F2TLRR (Fan 2 Tach Counter LSB)";
            if (offset == 0x21) return "F2TMRR (Fan 2 Tach Counter MSB)";
            if (offset == 0x23) return "ZTIER (PWM Prescaler/Enable)";
            if (offset >= 0x41 && offset <= 0x43) return string.Format("CTR{0} (Cycle Time Reg {0})", offset - 0x40);
            return "PWM/Tach Register";
        }

        public static List<It5570I2ecDiffEntry> ComputeDiff(It5570I2ecSnapshot idle, It5570I2ecSnapshot load)
        {
            List<It5570I2ecDiffEntry> diffs = new List<It5570I2ecDiffEntry>();
            if (idle == null || load == null) return diffs;

            AppendRegionDiffs(diffs, PWM_BLOCK_BASE, idle.PwmBlock, load.PwmBlock, "PWM/Tach", true);
            AppendRegionDiffs(diffs, SRAM_0400_BASE, idle.Sram0400, load.Sram0400, "SRAM 0x0400", false);
            AppendRegionDiffs(diffs, SRAM_0500_BASE, idle.Sram0500, load.Sram0500, "SRAM 0x0500", false);
            return diffs;
        }

        private static void AppendRegionDiffs(List<It5570I2ecDiffEntry> diffs, ushort baseAddr, byte[] idleBuf, byte[] loadBuf, string region, bool isPwmBlock)
        {
            if (idleBuf == null || loadBuf == null) return;
            int len = Math.Min(idleBuf.Length, loadBuf.Length);
            for (int i = 0; i < len; i++)
            {
                if (idleBuf[i] != loadBuf[i])
                {
                    diffs.Add(new It5570I2ecDiffEntry
                    {
                        Address = (ushort)(baseAddr + i),
                        IdleValue = idleBuf[i],
                        LoadValue = loadBuf[i],
                        Region = region,
                        Role = isPwmBlock ? DescribePwmBlockOffset(i) : "EC XDATA Byte"
                    });
                }
            }
        }

        private static void AppendHexGrid(StringBuilder sb, ushort baseAddr, byte[] data)
        {
            sb.AppendLine("        00 01 02 03 04 05 06 07 08 09 0A 0B 0C 0D 0E 0F");
            sb.AppendLine("        -----------------------------------------------");
            int rows = (data.Length + 15) / 16;
            for (int r = 0; r < rows; r++)
            {
                sb.AppendFormat("0x{0:X4}: ", baseAddr + r * 16);
                for (int c = 0; c < 16; c++)
                {
                    int idx = r * 16 + c;
                    if (idx < data.Length)
                        sb.AppendFormat("{0:X2} ", data[idx]);
                    else
                        sb.Append("   ");
                }
                sb.AppendLine();
            }
        }

        public static string FormatSingleReport(It5570I2ecSnapshot snap)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("======================================================================");
            sb.AppendLine("  MINIFANCONTROL • ITE IT5570E I2EC INTERNAL SRAM & PWM SCAN (READ-ONLY)");
            sb.AppendLine("======================================================================");
            if (snap == null || !snap.Detected)
            {
                sb.AppendLine("Status           : No ITE IT55xx EC detected on LPC 0x4E/0x2E.");
                sb.AppendLine("Kernel Driver    : " + NativeInpOut.ActiveDriverName);
                sb.AppendLine("======================================================================");
                return sb.ToString();
            }

            sb.AppendLine("Timestamp        : " + snap.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            sb.AppendLine("Label            : " + snap.Label);
            sb.AppendLine(string.Format("IT55xx Chip      : 0x{0:X4} [{1}] @ LPC Port 0x{2:X2}/0x{3:X2}",
                snap.ChipId, SystemHardwareInfo.DescribeSuperIoChip(snap.ChipId), snap.ConfigPort, snap.ConfigPort + 1));
            sb.AppendLine(string.Format("I2EC Access      : {0}", snap.I2ecReadable ? "READABLE (D2ADR/D2DAT active)" : "LOCKED / ALL-ZERO OR 0xFF"));
            sb.AppendLine(string.Format("Telemetry Context: CPU {0}°C • GPU {1}°C • Power ~{2}W", snap.CpuTemp, snap.GpuTemp, snap.ApuPowerWatts));
            sb.AppendLine("----------------------------------------------------------------------");
            sb.AppendLine("HARDWARE PWM DUTY REGISTERS (0x1802..0x1809, CTR0=0x1801):");
            byte ctr0 = snap.PwmBlock[0x01];
            int denom = (ctr0 > 0 && ctr0 < 0xFF) ? ctr0 : 255;
            sb.AppendFormat("  CTR0 (0x1801) = 0x{0:X2} ({0}) | ZTIER (0x1823) = 0x{1:X2}\r\n", ctr0, snap.PwmBlock[0x23]);
            for (int ch = 0; ch < 8; ch++)
            {
                byte dcr = snap.PwmBlock[0x02 + ch];
                int pct = (dcr * 100) / denom;
                sb.AppendFormat("  DCR{0} (0x{1:X4}) = 0x{2:X2} ({3,3}%)\r\n", ch, 0x1802 + ch, dcr, pct);
            }
            ushort f1Raw = (ushort)((snap.PwmBlock[0x1F] << 8) | snap.PwmBlock[0x1E]);
            ushort f2Raw = (ushort)((snap.PwmBlock[0x21] << 8) | snap.PwmBlock[0x20]);
            sb.AppendFormat("  Fan 1 Tach (0x181E..181F) = 0x{0:X4} ({1} raw)\r\n", f1Raw, f1Raw);
            sb.AppendFormat("  Fan 2 Tach (0x1820..1821) = 0x{0:X4} ({1} raw)\r\n", f2Raw, f2Raw);
            sb.AppendLine("----------------------------------------------------------------------");
            sb.AppendLine("IT5570E PWM/TACH BLOCK (0x1800..0x184F):");
            AppendHexGrid(sb, PWM_BLOCK_BASE, snap.PwmBlock);
            sb.AppendLine("----------------------------------------------------------------------");
            sb.AppendLine("IT5570E INTERNAL XDATA SRAM (0x0400..0x04FF):");
            AppendHexGrid(sb, SRAM_0400_BASE, snap.Sram0400);
            sb.AppendLine("----------------------------------------------------------------------");
            sb.AppendLine("IT5570E INTERNAL XDATA SRAM (0x0500..0x05FF):");
            AppendHexGrid(sb, SRAM_0500_BASE, snap.Sram0500);
            sb.AppendLine("======================================================================");
            return sb.ToString();
        }

        public static string FormatDiffReport(It5570I2ecSnapshot idle, It5570I2ecSnapshot load)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("======================================================================");
            sb.AppendLine("  MINIFANCONTROL • ITE IT5570E I2EC IDLE-VS-LOAD DIFFERENTIAL REPORT");
            sb.AppendLine("======================================================================");
            if (idle == null || !idle.Detected)
            {
                sb.AppendLine("Status : No ITE IT55xx EC detected on LPC 0x4E/0x2E.");
                sb.AppendLine("======================================================================");
                return sb.ToString();
            }

            sb.AppendLine(string.Format("IT55xx Chip : 0x{0:X4} [{1}] @ LPC Port 0x{2:X2}/0x{3:X2}",
                idle.ChipId, SystemHardwareInfo.DescribeSuperIoChip(idle.ChipId), idle.ConfigPort, idle.ConfigPort + 1));
            sb.AppendLine(string.Format("Idle        : CPU {0}°C • GPU {1}°C • Power ~{2}W", idle.CpuTemp, idle.GpuTemp, idle.ApuPowerWatts));
            sb.AppendLine(string.Format("Load        : CPU {0}°C • GPU {1}°C • Power ~{2}W (Δ{3}{4}°C)",
                load.CpuTemp, load.GpuTemp, load.ApuPowerWatts,
                (load.CpuTemp - idle.CpuTemp) >= 0 ? "+" : "", load.CpuTemp - idle.CpuTemp));
            sb.AppendLine("----------------------------------------------------------------------");

            List<It5570I2ecDiffEntry> diffs = ComputeDiff(idle, load);
            if (diffs.Count == 0)
            {
                sb.AppendLine("  [!] Zero bytes changed across 0x1800..0x184F and 0x0400..0x05FF.");
                if (!idle.I2ecReadable && !load.I2ecReadable)
                {
                    sb.AppendLine("      I2EC indirect SRAM access appears locked by BIOS/EC firmware on this board.");
                }
            }
            else
            {
                sb.AppendLine(string.Format("CHANGED IT5570E REGISTERS ({0} total):", diffs.Count));
                for (int i = 0; i < diffs.Count; i++)
                {
                    It5570I2ecDiffEntry d = diffs[i];
                    int delta = (int)d.LoadValue - (int)d.IdleValue;
                    sb.AppendFormat("  • [0x{0:X4}] {1,-11} | 0x{2:X2} ({2,3}) -> 0x{3:X2} ({3,3}) (Δ{4}{5}) | {6}\r\n",
                        d.Address, d.Region, d.IdleValue, d.LoadValue, delta >= 0 ? "+" : "", delta, d.Role);
                }
            }
            sb.AppendLine("======================================================================");
            return sb.ToString();
        }
    }
}
