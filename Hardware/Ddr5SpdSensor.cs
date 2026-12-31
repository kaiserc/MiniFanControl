using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace MiniFanControl
{
    /// <summary>
    /// Encapsulates AMD FCH SMBus DDR5 SPD5118 dual-SODIMM thermal sensing,
    /// SMBIOS Type-17 physical stick-count detection, and 3-miss 30-second backoff throttling.
    /// Uses HVCI-safe PawnIO SmbusPIIX4.bin (Tier 0) with legacy PIIX4 I/O port fallback (Tier 1),
    /// synchronized via Global\Access_SMBUS.HTP.Method / Global\Access_PCI with HWiNFO64.
    /// </summary>
    public static class Ddr5SpdSensor
    {
        private const byte SPD5118_REG_DEV_TYPE_MSB = 0x00; // MR0 = 0x51 (SPD5 Hub)
        private const byte SPD5118_REG_DEV_TYPE_LSB = 0x01; // MR1 = 0x18 (Integrated Thermal Sensor)
        private const byte SPD5118_REG_TEMP_LSB     = 0x31; // MR49 = Current Sensed Temp Low Byte
        private const byte SPD5118_REG_TEMP_MSB     = 0x32; // MR50 = Current Sensed Temp High Byte

        // JEDEC JC42.4 DDR4 TSOD (Thermal Sensor On DIMM) at SMBus 0x18..0x1F (Ryzen 3000/4000/5000 Mini PCs)
        private const byte JC424_REG_CAP            = 0x00; // Capabilities (bits 15:8 reserved 0 per JC42.4 / Linux jc42.c)
        private const byte JC424_REG_CONFIG         = 0x01; // Configuration (bits 15:11 reserved 0 per JC42.4 / Linux jc42.c)
        private const byte JC424_REG_TEMP           = 0x05; // 16-bit big-endian signed 0.0625°C/LSB
        private const byte JC424_REG_MFG_ID         = 0x06; // JEDEC Manufacturer ID (non-zero, non-0xFFFF)
        private const byte JC424_REG_DEV_ID         = 0x07; // Device ID & Revision

        private static ushort _amdSmbusBase = 0;
        private static bool _smbusBaseProbed = false;
        private static int _cachedDdrStickCount = 0;
        private static bool? _cachedSmbiosHasDdr4 = null;
        private static int? _cachedSmbiosRamSpeedMt = null;
        private static bool? _cachedSmbiosRamSpeedIsRatedOnly = null;
        private static bool _ddr4Page0RecoveryAttempted = false;
        internal static bool? SimulatedSmbiosHasDdr4ForTest = null;
        internal static int? SimulatedSmbiosRamSpeedMtForTest = null;
        internal static bool? SimulatedSmbiosRamSpeedIsRatedOnlyForTest = null;

        private static readonly RefreshThrottle _spdDiscoveryThrottle = new RefreshThrottle(TimeSpan.FromSeconds(30), TimeSpan.Zero);
        private static readonly RefreshThrottle _spdThrottleStick0 = new RefreshThrottle(TimeSpan.FromMilliseconds(1500), TimeSpan.Zero);
        private static readonly RefreshThrottle _spdThrottleStick1 = new RefreshThrottle(TimeSpan.FromMilliseconds(1500), TimeSpan.FromMilliseconds(250));

        private static byte[] _discoveredAddrs = null;
        private static int _cachedSpd1 = 0;
        private static int _cachedSpd2 = 0;
        private static bool _cachedSpd1Ok = false;
        private static bool _cachedSpd2Ok = false;
        private static DateTime _cachedSpd1Utc = DateTime.MinValue;
        private static DateTime _cachedSpd2Utc = DateTime.MinValue;
        private static int _spd1ConsecutiveMisses = 0;
        private static int _spd2ConsecutiveMisses = 0;
        private static readonly object _spdStateLock = new object();
        private static int _spdRefreshInFlight = 0;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetSystemFirmwareTable(uint ProviderSignature, uint TableId, IntPtr pBuffer, uint BufferSize);

        public static void ResetBackoffState()
        {
            lock (_spdStateLock)
            {
                _smbusBaseProbed = false;
                _amdSmbusBase = 0;
                _discoveredAddrs = null;
                _cachedSmbiosHasDdr4 = null;
                _cachedSmbiosRamSpeedMt = null;
                _cachedSmbiosRamSpeedIsRatedOnly = null;
                _ddr4Page0RecoveryAttempted = false;
                SimulatedSmbiosHasDdr4ForTest = null;
                SimulatedSmbiosRamSpeedMtForTest = null;
                SimulatedSmbiosRamSpeedIsRatedOnlyForTest = null;
                _cachedSpd1 = 0;
                _cachedSpd2 = 0;
                _cachedSpd1Ok = false;
                _cachedSpd2Ok = false;
                _cachedSpd1Utc = DateTime.MinValue;
                _cachedSpd2Utc = DateTime.MinValue;
                _spd1ConsecutiveMisses = 0;
                _spd2ConsecutiveMisses = 0;
                _spdDiscoveryThrottle.Interval = TimeSpan.FromSeconds(30);
                _spdDiscoveryThrottle.Reset();
                _spdThrottleStick0.Interval = TimeSpan.FromMilliseconds(1500);
                _spdThrottleStick1.Interval = TimeSpan.FromMilliseconds(1500);
                _spdThrottleStick0.Reset();
                _spdThrottleStick1.Reset();
            }
        }

        /// <summary>
        /// Decodes a JEDEC JESD300-5 SPD5118 MR49 (0x31, LSB) + MR50 (0x32, MSB)
        /// 11-bit signed two's-complement temperature register (0.25°C/LSB).
        /// MR49[7:2] = 8, 4, 2, 1, 0.5, 0.25 °C; MR49[1:0] = RSVD (0).
        /// MR50[4] = Sign (±); MR50[3:0] = 128, 64, 32, 16 °C; MR50[7:5] = RSVD (0).
        /// </summary>
        public static bool DecodeSpd5118TemperatureExact(byte lsb, byte msb, out double tempC)
        {
            tempC = 0.0;
            // MR50 bits [7:5] are reserved 0 in JESD300-5; non-zero indicates floating bus / 0xFF / non-SPD5118 data
            if ((msb & 0xE0) != 0) return false;

            int raw = (((msb & 0x1F) << 8) | lsb) >> 2;
            if ((raw & 0x400) != 0) raw -= 0x800; // 11-bit signed two's complement
            double dec = raw * 0.25;
            if (dec >= 10.0 && dec <= 115.0)
            {
                tempC = dec;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Decodes a JEDEC JC42.4 DDR4 TSOD register 0x05 (big-endian on wire: msb = first byte, lsb = second byte)
        /// into exact °C (13-bit signed two's-complement, 0.0625 °C/LSB).
        /// Supports DDR4 Ryzen 3000/4000/5000 mobile APU Mini PCs.
        /// </summary>
        public static bool DecodeJc424TemperatureExact(byte msb, byte lsb, out double tempC)
        {
            tempC = 0.0;
            if ((msb == 0xFF && lsb == 0xFF) || (msb == 0x00 && lsb == 0x00)) return false;

            int raw13 = ((msb & 0x1F) << 8) | lsb;
            if ((raw13 & 0x1000) != 0) raw13 -= 0x2000; // 13-bit signed two's complement
            double dec = raw13 * 0.0625;
            if (dec >= 5.0 && dec <= 115.0)
            {
                tempC = dec;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Validates JEDEC JC42.4 TSOD Capability (0x00), Configuration (0x01), Manufacturer ID (0x06),
        /// and Device ID (0x07) registers (already decoded to big-endian host order) against upstream
        /// Linux drivers/hwmon/jc42.c invariants so unrelated SMBus devices at 0x18..0x1F are rejected.
        /// </summary>
        public static bool IsValidJc424Identity(ushort cap, ushort config, ushort mfgId, ushort devId)
        {
            // Upstream Linux jc42_detect(): reserved bits in CAP[15:8] and CONFIG[15:11] must be 0
            if ((cap & 0xFF00) != 0 || (config & 0xF800) != 0)
                return false;
            if (mfgId == 0x0000 || mfgId == 0xFFFF || devId == 0xFFFF)
                return false;

            ushort devHi = (ushort)(devId & 0xFF00);
            switch (mfgId)
            {
                case 0x11D4: return devHi == 0x0800;                                                          // Analog Devices ADT7408
                case 0x001F: return devId == 0x8201 || devHi == 0x2200;                                       // Atmel AT30TS00 / AT30TSE004
                case 0x00B3: return devHi == 0x2900 || devHi == 0x2200 || devHi == 0x3000;                    // IDT / Renesas TS3000 / TSE2002 / TSE2004
                case 0x004D: return devHi == 0x3E00;                                                          // Maxim MAX6604
                case 0x0054: return devHi == 0x0000 || devHi == 0x0200 || devHi == 0x0400                     // Microchip MCP9804/9805/9808/98242/98243/98244/9843
                                 || devHi == 0x2000 || devHi == 0x2100 || devHi == 0x2200;
                case 0x100B: return devHi == 0x0000 || devHi == 0x1000;                                       // National Semiconductor
                case 0x1131: return devHi == 0xA100 || devHi == 0xA200;                                       // NXP SE97 / SE98
                case 0x1B09: return devHi == 0x0800 || devHi == 0x2200;                                       // ON Semi CAT34TS02 / CAT34TS04 / CAT6095
                case 0x104A: return devHi == 0x0000 || devHi == 0x0100 || devHi == 0x0200                     // STMicro STTS424 / STTS2002 / STTS2004 / STTS3000
                                 || devHi == 0x0300 || devHi == 0x2200;
                case 0x1C68: return devHi == 0x2200 || devHi == 0x3300;                                       // Giantec GT30TS00 / GT34TS02
                case 0x1B32: return devHi == 0x2200 || devHi == 0x2900;                                       // Montage M88TS3000 / TSE2004
                case 0x0053: return devHi == 0x2200;                                                          // Seiko / ABLIC S-34TS04A
                default:
                    // Forward-compatible JEDEC TSE2004 DDR4 TSOD family (device ID upper byte 0x22 + CAP bit 0 set)
                    return devHi == 0x2200 && (cap & 0x0001) != 0;
            }
        }

        public static bool DecodeJc424Temperature(byte msb, byte lsb, out int tempC)
        {
            double exact;
            if (DecodeJc424TemperatureExact(msb, lsb, out exact))
            {
                tempC = (int)Math.Round(exact);
                return true;
            }
            tempC = 0;
            return false;
        }

        /// <summary>
        /// Selects DDR4 EE1004 SPD Page 0 via PawnIO SmbusPIIX4 (0x36 SPA0/RPA recovery) under
        /// Global\Access_SMBUS.HTP.Method so DDR4 modules left on Page 1 remain discoverable across restarts.
        /// </summary>
        public static bool TryRecoverDdr4SpdPage0()
        {
            if (!IsPawnIoSmbusAvailable()) return false;
            if (!AcquireSmbusMutex()) return false;
            try
            {
                return PawnIoDriver.TrySelectDdr4SpdPage0Piix4();
            }
            catch
            {
                return false;
            }
            finally
            {
                EcBusMutex.ReleaseSmbus();
            }
        }

        /// <summary>
        /// Decodes a JEDEC JESD300-5 SPD5118 temperature register rounded to the nearest integer °C.
        /// </summary>
        public static bool DecodeSpd5118Temperature(byte lsb, byte msb, out int tempC)
        {
            double exact;
            if (DecodeSpd5118TemperatureExact(lsb, msb, out exact))
            {
                tempC = (int)Math.Round(exact);
                return true;
            }
            tempC = 0;
            return false;
        }

        private static bool IsPawnIoSmbusAvailable()
        {
            return NativeInpOut.ActiveDriver == HardwareDriverEngine.PawnIO && PawnIoDriver.HasSmbusPiix4Module;
        }

        private static bool AcquireSmbusMutex()
        {
            if (EcBusMutex.WaitSmbus(50)) return true;
            // Brief yield and single retry to cleanly interleave with HWiNFO64 SMBus polling
            Thread.Sleep(5);
            return EcBusMutex.WaitSmbus(50);
        }

        public static ushort GetAmdSmbusBase()
        {
            if (_smbusBaseProbed) return _amdSmbusBase;
            _smbusBaseProbed = true;
            if (IsPawnIoSmbusAvailable())
            {
                _amdSmbusBase = 0x0B00;
                return _amdSmbusBase;
            }

            try
            {
                // AMD FCH SMBus Controller is PCI device 0:20:0 (0x8000A000); offset 0x90 holds base address (bits 15:5)
                if (EcBusMutex.WaitPci(25))
                {
                    try
                    {
                        uint orig = NativeInpOut.DlPortReadPortUlong(0xCF8);
                        NativeInpOut.DlPortWritePortUlong(0xCF8, 0x8000A090);
                        uint val = NativeInpOut.DlPortReadPortUlong(0xCFC);
                        NativeInpOut.DlPortWritePortUlong(0xCF8, orig);
                        if (val != 0 && val != 0xFFFFFFFF)
                        {
                            ushort p = (ushort)(val & 0xFFE0);
                            if (p >= 0x0B00 && p <= 0x0B3F)
                            {
                                _amdSmbusBase = p;
                                return _amdSmbusBase;
                            }
                        }
                    }
                    finally
                    {
                        EcBusMutex.ReleasePci();
                    }
                }
            }
            catch { }

            foreach (ushort testPort in new ushort[] { 0x0B00, 0x0B20 })
            {
                byte sts = NativeInpOut.DlPortReadPortUchar(testPort);
                if (sts != 0xFF && (sts & 0x01) == 0)
                {
                    _amdSmbusBase = testPort;
                    return _amdSmbusBase;
                }
            }
            return 0;
        }

        private static bool TryLegacyPiix4ReadByteNoLock(ushort smbusBase, byte slaveAddr, byte reg, out byte value)
        {
            value = 0;
            if (smbusBase == 0) return false;
            try
            {
                ushort stsPort = smbusBase;
                ushort cntPort = (ushort)(smbusBase + 0x02);
                ushort cmdPort = (ushort)(smbusBase + 0x03);
                ushort addPort = (ushort)(smbusBase + 0x04);
                ushort dat0Port = (ushort)(smbusBase + 0x05);

                byte sts = NativeInpOut.DlPortReadPortUchar(stsPort);
                if (sts == 0xFF) return false;

                NativeInpOut.DlPortWritePortUchar(stsPort, (byte)(sts & 0x1E));

                int timeout = 50;
                while ((NativeInpOut.DlPortReadPortUchar(stsPort) & 0x01) != 0 && --timeout > 0)
                {
                    Thread.Sleep(1);
                }
                if (timeout == 0) return false;

                // Byte Data + Start (0x48)
                NativeInpOut.DlPortWritePortUchar(addPort, (byte)((slaveAddr << 1) | 0x01));
                NativeInpOut.DlPortWritePortUchar(cmdPort, reg);
                NativeInpOut.DlPortWritePortUchar(cntPort, 0x48);

                timeout = 100;
                byte finalSts = 0;
                while (--timeout > 0)
                {
                    finalSts = NativeInpOut.DlPortReadPortUchar(stsPort);
                    if ((finalSts & 0x1E) != 0) break;
                    Thread.Sleep(1);
                }

                if ((finalSts & 0x1C) != 0 || (finalSts & 0x02) == 0)
                {
                    NativeInpOut.DlPortWritePortUchar(stsPort, finalSts);
                    return false;
                }

                value = NativeInpOut.DlPortReadPortUchar(dat0Port);
                NativeInpOut.DlPortWritePortUchar(stsPort, finalSts);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Reads two raw SMBus Word Data bytes in wire arrival order:
        /// data0 = SMBHSTDAT0 (first byte transmitted on I2C wire), data1 = SMBHSTDAT1 (second byte on wire).
        /// </summary>
        private static bool TryLegacyPiix4ReadWordNoLock(ushort smbusBase, byte slaveAddr, byte reg, out byte data0, out byte data1)
        {
            data0 = 0;
            data1 = 0;
            if (smbusBase == 0) return false;
            try
            {
                ushort stsPort = smbusBase;
                ushort cntPort = (ushort)(smbusBase + 0x02);
                ushort cmdPort = (ushort)(smbusBase + 0x03);
                ushort addPort = (ushort)(smbusBase + 0x04);
                ushort dat0Port = (ushort)(smbusBase + 0x05);
                ushort dat1Port = (ushort)(smbusBase + 0x06);

                byte sts = NativeInpOut.DlPortReadPortUchar(stsPort);
                if (sts == 0xFF) return false;

                // Clear previous interrupt/error status (W1C bits)
                NativeInpOut.DlPortWritePortUchar(stsPort, (byte)(sts & 0x1E));

                // Wait for host idle (bit 0 == 0)
                int timeout = 50;
                while ((NativeInpOut.DlPortReadPortUchar(stsPort) & 0x01) != 0 && --timeout > 0)
                {
                    Thread.Sleep(1);
                }
                if (timeout == 0) return false;

                // Slave address: (slaveAddr << 1) | 0x01 (Read), Word Data + Start (0x4C)
                NativeInpOut.DlPortWritePortUchar(addPort, (byte)((slaveAddr << 1) | 0x01));
                NativeInpOut.DlPortWritePortUchar(cmdPort, reg);
                NativeInpOut.DlPortWritePortUchar(cntPort, 0x4C);

                timeout = 100;
                byte finalSts = 0;
                while (--timeout > 0)
                {
                    finalSts = NativeInpOut.DlPortReadPortUchar(stsPort);
                    if ((finalSts & 0x1E) != 0) break;
                    Thread.Sleep(1);
                }

                if ((finalSts & 0x1C) != 0 || (finalSts & 0x02) == 0)
                {
                    NativeInpOut.DlPortWritePortUchar(stsPort, finalSts);
                    return false;
                }

                data0 = NativeInpOut.DlPortReadPortUchar(dat0Port);
                data1 = NativeInpOut.DlPortReadPortUchar(dat1Port);
                NativeInpOut.DlPortWritePortUchar(stsPort, finalSts);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Reads two raw SMBus Word Data bytes in wire arrival order:
        /// data0 = SMBHSTDAT0 (first byte on wire = word &amp; 0xFF), data1 = SMBHSTDAT1 (second byte on wire = (word &gt;&gt; 8) &amp; 0xFF).
        /// Note: Little-endian chips (DDR5 SPD5118 MR49/MR50) transmit LSB in data0 and MSB in data1.
        /// Big-endian chips (DDR4 JC42.4) transmit MSB in data0 and LSB in data1 (equivalent to Linux i2c_smbus_read_word_swapped).
        /// </summary>
        private static bool TryReadSmbusWordNoLock(ushort smbusBase, bool usePawnIo, byte slaveAddr, byte reg, out byte data0, out byte data1)
        {
            data0 = 0;
            data1 = 0;
            if (usePawnIo)
            {
                ushort word;
                if (PawnIoDriver.TryReadSmbusPiix4Word(slaveAddr, reg, out word))
                {
                    data0 = (byte)(word & 0xFF);
                    data1 = (byte)((word >> 8) & 0xFF);
                    return true;
                }
                return false;
            }
            return TryLegacyPiix4ReadWordNoLock(smbusBase, slaveAddr, reg, out data0, out data1);
        }

        private static bool TryReadSmbusBytePairNoLock(ushort smbusBase, bool usePawnIo, byte slaveAddr, byte regLow, byte regHigh, out byte lsb, out byte msb)
        {
            lsb = 0;
            msb = 0;
            if (usePawnIo)
            {
                return PawnIoDriver.TryReadSmbusPiix4Byte(slaveAddr, regLow, out lsb)
                    && PawnIoDriver.TryReadSmbusPiix4Byte(slaveAddr, regHigh, out msb);
            }
            return TryLegacyPiix4ReadByteNoLock(smbusBase, slaveAddr, regLow, out lsb)
                && TryLegacyPiix4ReadByteNoLock(smbusBase, slaveAddr, regHigh, out msb);
        }

        private static bool IsSpd5118Device(ushort smbusBase, bool usePawnIo, byte slaveAddr)
        {
            if (!usePawnIo && smbusBase == 0) return false;
            if (!AcquireSmbusMutex()) return false;
            try
            {
                byte mr0, mr1;
                if (TryReadSmbusWordNoLock(smbusBase, usePawnIo, slaveAddr, SPD5118_REG_DEV_TYPE_MSB, out mr0, out mr1)
                    && mr0 == 0x51 && mr1 == 0x18)
                {
                    return true;
                }
                if (TryReadSmbusBytePairNoLock(smbusBase, usePawnIo, slaveAddr, SPD5118_REG_DEV_TYPE_MSB, SPD5118_REG_DEV_TYPE_LSB, out mr0, out mr1)
                    && mr0 == 0x51 && mr1 == 0x18)
                {
                    return true;
                }
                return false;
            }
            catch
            {
                return false;
            }
            finally
            {
                EcBusMutex.ReleaseSmbus();
            }
        }

        private static bool IsJc424Device(ushort smbusBase, bool usePawnIo, byte slaveAddr)
        {
            if (slaveAddr < 0x18 || slaveAddr > 0x1F) return false;
            if (!usePawnIo && smbusBase == 0) return false;
            if (!AcquireSmbusMutex()) return false;
            try
            {
                // JC42.4 registers are big-endian on wire: data0 (SMBHSTDAT0) = MSB, data1 (SMBHSTDAT1) = LSB
                byte capHi, capLo, cfgHi, cfgLo, mfgHi, mfgLo, devHi, devLo;
                if (!TryReadSmbusWordNoLock(smbusBase, usePawnIo, slaveAddr, JC424_REG_CAP, out capHi, out capLo))
                    return false;
                if (!TryReadSmbusWordNoLock(smbusBase, usePawnIo, slaveAddr, JC424_REG_CONFIG, out cfgHi, out cfgLo))
                    return false;
                if (!TryReadSmbusWordNoLock(smbusBase, usePawnIo, slaveAddr, JC424_REG_MFG_ID, out mfgHi, out mfgLo))
                    return false;
                if (!TryReadSmbusWordNoLock(smbusBase, usePawnIo, slaveAddr, JC424_REG_DEV_ID, out devHi, out devLo))
                    return false;

                ushort cap = (ushort)((capHi << 8) | capLo);
                ushort cfg = (ushort)((cfgHi << 8) | cfgLo);
                ushort mfg = (ushort)((mfgHi << 8) | mfgLo);
                ushort dev = (ushort)((devHi << 8) | devLo);
                if (!IsValidJc424Identity(cap, cfg, mfg, dev))
                    return false;

                byte tMsb, tLsb;
                int t;
                return TryReadSmbusWordNoLock(smbusBase, usePawnIo, slaveAddr, JC424_REG_TEMP, out tMsb, out tLsb)
                    && DecodeJc424Temperature(tMsb, tLsb, out t);
            }
            catch
            {
                return false;
            }
            finally
            {
                EcBusMutex.ReleaseSmbus();
            }
        }

        public static bool ReadSpdHubTemp(ushort smbusBase, byte slaveAddr, out int tempC)
        {
            return ReadSpdHubTemp(smbusBase, IsPawnIoSmbusAvailable(), slaveAddr, out tempC);
        }

        private static bool ReadSpdHubTemp(ushort smbusBase, bool usePawnIo, byte slaveAddr, out int tempC)
        {
            tempC = 0;
            if (!usePawnIo && smbusBase == 0) return false;
            if (!AcquireSmbusMutex()) return false;
            try
            {
                if (slaveAddr >= 0x18 && slaveAddr <= 0x1F)
                {
                    // DDR4 JC42.4 TSOD register 0x05 (big-endian word: first byte = MSB, second byte = LSB)
                    byte tMsb, tLsb;
                    return TryReadSmbusWordNoLock(smbusBase, usePawnIo, slaveAddr, JC424_REG_TEMP, out tMsb, out tLsb)
                        && DecodeJc424Temperature(tMsb, tLsb, out tempC);
                }

                byte lsb, msb;
                // Prefer atomic Word Data read on MR49 (0x31) -> LSB=MR49, MSB=MR50 to prevent conversion tearing
                if (TryReadSmbusWordNoLock(smbusBase, usePawnIo, slaveAddr, SPD5118_REG_TEMP_LSB, out lsb, out msb)
                    && DecodeSpd5118Temperature(lsb, msb, out tempC))
                {
                    return true;
                }

                // Fallback to sequential Byte Data reads on MR49 (0x31) and MR50 (0x32) for hubs/controllers with word-read quirks
                if (TryReadSmbusBytePairNoLock(smbusBase, usePawnIo, slaveAddr, SPD5118_REG_TEMP_LSB, SPD5118_REG_TEMP_MSB, out lsb, out msb)
                    && DecodeSpd5118Temperature(lsb, msb, out tempC))
                {
                    return true;
                }

                return false;
            }
            catch
            {
                return false;
            }
            finally
            {
                EcBusMutex.ReleaseSmbus();
            }
        }

        internal static byte[] DiscoverSpd5118Addresses(ushort smbusBase, bool usePawnIo)
        {
            List<byte> found = new List<byte>(4);
            // 1. Scan full JEDEC DDR5 SPD5118 7-bit address range (0x50..0x57) verifying MR0=0x51, MR1=0x18
            for (byte addr = 0x50; addr <= 0x57; addr++)
            {
                if (IsSpd5118Device(smbusBase, usePawnIo, addr))
                {
                    found.Add(addr);
                }
            }
            if (found.Count > 0) return found.ToArray();

            // 2. DDR4 fallback (Ryzen 3000/4000/5000 Mini PCs): scan JEDEC JC42.4 TSOD addresses (0x18..0x1F)
            // strictly read-only FIRST so boards with responsive TSODs (or LPDDR5/LPDDR5X without DIMM sensors)
            // never receive unsolicited SMBus write transactions.
            for (byte addr = 0x18; addr <= 0x1F; addr++)
            {
                if (IsJc424Device(smbusBase, usePawnIo, addr))
                {
                    found.Add(addr);
                }
            }
            if (found.Count > 0) return found.ToArray();

            // 3. One-shot EE1004 SPD Page 0 recovery (0x36 write) ONLY when SMBIOS Type 17 confirms DDR4
            // memory is installed AND initial read-only discovery found nothing. Never repeats every 30s.
            bool shouldAttemptRecovery = false;
            if (usePawnIo && DetectSmbiosHasDdr4())
            {
                lock (_spdStateLock)
                {
                    if (!_ddr4Page0RecoveryAttempted)
                    {
                        _ddr4Page0RecoveryAttempted = true;
                        shouldAttemptRecovery = true;
                    }
                }
            }
            if (shouldAttemptRecovery && TryRecoverDdr4SpdPage0())
            {
                for (byte addr = 0x18; addr <= 0x1F; addr++)
                {
                    if (IsJc424Device(smbusBase, usePawnIo, addr))
                    {
                        found.Add(addr);
                    }
                }
            }
            return found.ToArray();
        }

        public static void SampleDualSticks(bool allowSmbusProbe, out int spd1, out bool spd1Ok, out int spd2, out bool spd2Ok)
        {
            // Non-blocking snapshot return (<0.01ms): SMBus PIIX4 word reads use 1ms polling sleeps and
            // can stall HardwareWorker for 10-50ms under bus contention. Dispatch refreshes asynchronously.
            if (allowSmbusProbe)
            {
                bool needsDiscovery;
                int addrCount;
                lock (_spdStateLock)
                {
                    addrCount = (_discoveredAddrs != null) ? _discoveredAddrs.Length : 0;
                    needsDiscovery = (addrCount == 0);
                }

                bool shouldRun = false;
                if (needsDiscovery)
                {
                    shouldRun = _spdDiscoveryThrottle.TryBegin();
                }
                else if (addrCount == 1)
                {
                    shouldRun = _spdThrottleStick0.TryBegin();
                }
                else if (addrCount == 2)
                {
                    bool due0 = _spdThrottleStick0.TryBegin();
                    bool due1 = _spdThrottleStick1.TryBegin();
                    if (due0 || due1)
                    {
                        bool capDue0 = due0;
                        bool capDue1 = due1;
                        if (PawnIoDriver.SimulatedAvailable)
                        {
                            RefreshDualSticksBackground(capDue0, capDue1);
                        }
                        else if (Interlocked.CompareExchange(ref _spdRefreshInFlight, 1, 0) == 0)
                        {
                            ThreadPool.QueueUserWorkItem(_ =>
                            {
                                try { RefreshDualSticksBackground(capDue0, capDue1); }
                                catch { }
                                finally { Interlocked.Exchange(ref _spdRefreshInFlight, 0); }
                            });
                        }
                    }
                    shouldRun = false;
                }
                else
                {
                    shouldRun = _spdThrottleStick0.TryBegin();
                }

                if (shouldRun)
                {
                    if (PawnIoDriver.SimulatedAvailable)
                    {
                        RefreshDualSticksBackground(true, true);
                    }
                    else if (Interlocked.CompareExchange(ref _spdRefreshInFlight, 1, 0) == 0)
                    {
                        ThreadPool.QueueUserWorkItem(_ =>
                        {
                            try { RefreshDualSticksBackground(true, true); }
                            catch { }
                            finally { Interlocked.Exchange(ref _spdRefreshInFlight, 0); }
                        });
                    }
                }
            }

            lock (_spdStateLock)
            {
                spd1 = _cachedSpd1;
                spd2 = _cachedSpd2;
                spd1Ok = _cachedSpd1Ok;
                spd2Ok = _cachedSpd2Ok;
            }
        }

        public static DateTime GetLastFreshSampleUtc()
        {
            lock (_spdStateLock)
            {
                DateTime latest = DateTime.MinValue;
                if (_cachedSpd1Ok && _cachedSpd1Utc > latest) latest = _cachedSpd1Utc;
                if (_cachedSpd2Ok && _cachedSpd2Utc > latest) latest = _cachedSpd2Utc;
                return latest;
            }
        }

        private static void RefreshDualSticksBackground(bool pollStick0, bool pollStick1)
        {
            bool usePawnIo = IsPawnIoSmbusAvailable();
            ushort smbusBase = usePawnIo ? (ushort)0x0B00 : GetAmdSmbusBase();
            if (!usePawnIo && smbusBase == 0) return;

            byte[] addrs;
            lock (_spdStateLock) { addrs = _discoveredAddrs; }

            if (addrs == null || addrs.Length == 0)
            {
                byte[] probed = DiscoverSpd5118Addresses(smbusBase, usePawnIo);
                if (probed != null && probed.Length > 0)
                {
                    lock (_spdStateLock) { _discoveredAddrs = probed; }
                    addrs = probed;
                }
                else
                {
                    return;
                }
            }

            if (addrs.Length == 1)
            {
                int s1;
                bool ok1 = ReadSpdHubTemp(smbusBase, usePawnIo, addrs[0], out s1);
                lock (_spdStateLock)
                {
                    if (ok1)
                    {
                        _cachedSpd1 = s1;
                        _cachedSpd1Ok = true;
                        _cachedSpd1Utc = DateTime.UtcNow;
                        _spd1ConsecutiveMisses = 0;
                        _spdThrottleStick0.Interval = TimeSpan.FromMilliseconds(1500);
                    }
                    else
                    {
                        HandleStickMiss(ref _cachedSpd1Ok, _cachedSpd1Utc, ref _spd1ConsecutiveMisses, _spdThrottleStick0);
                    }
                    _cachedSpd2Ok = false;
                    _cachedSpd2 = 0;
                }
            }
            else if (addrs.Length == 2)
            {
                if (pollStick0)
                {
                    int s1;
                    bool ok1 = ReadSpdHubTemp(smbusBase, usePawnIo, addrs[0], out s1);
                    lock (_spdStateLock)
                    {
                        if (ok1)
                        {
                            _cachedSpd1 = s1;
                            _cachedSpd1Ok = true;
                            _cachedSpd1Utc = DateTime.UtcNow;
                            _spd1ConsecutiveMisses = 0;
                            _spdThrottleStick0.Interval = TimeSpan.FromMilliseconds(1500);
                        }
                        else
                        {
                            HandleStickMiss(ref _cachedSpd1Ok, _cachedSpd1Utc, ref _spd1ConsecutiveMisses, _spdThrottleStick0);
                        }
                    }
                }
                if (pollStick1)
                {
                    int s2;
                    bool ok2 = ReadSpdHubTemp(smbusBase, usePawnIo, addrs[1], out s2);
                    lock (_spdStateLock)
                    {
                        if (ok2)
                        {
                            _cachedSpd2 = s2;
                            _cachedSpd2Ok = true;
                            _cachedSpd2Utc = DateTime.UtcNow;
                            _spd2ConsecutiveMisses = 0;
                            _spdThrottleStick1.Interval = TimeSpan.FromMilliseconds(1500);
                        }
                        else
                        {
                            HandleStickMiss(ref _cachedSpd2Ok, _cachedSpd2Utc, ref _spd2ConsecutiveMisses, _spdThrottleStick1);
                        }
                    }
                }
            }
            else
            {
                int minT = int.MaxValue;
                int maxT = 0;
                int okCount = 0;
                for (int i = 0; i < addrs.Length; i++)
                {
                    int t;
                    if (ReadSpdHubTemp(smbusBase, usePawnIo, addrs[i], out t))
                    {
                        okCount++;
                        if (t < minT) minT = t;
                        if (t > maxT) maxT = t;
                    }
                }
                lock (_spdStateLock)
                {
                    if (okCount >= 2)
                    {
                        _cachedSpd1 = minT;
                        _cachedSpd2 = maxT;
                        _cachedSpd1Ok = true;
                        _cachedSpd2Ok = true;
                        _cachedSpd1Utc = DateTime.UtcNow;
                        _cachedSpd2Utc = _cachedSpd1Utc;
                        _spd1ConsecutiveMisses = 0;
                        _spd2ConsecutiveMisses = 0;
                        _spdThrottleStick0.Interval = TimeSpan.FromMilliseconds(1500);
                    }
                    else if (okCount == 1)
                    {
                        _cachedSpd1 = maxT;
                        _cachedSpd1Ok = true;
                        _cachedSpd1Utc = DateTime.UtcNow;
                        _spd1ConsecutiveMisses = 0;
                        HandleStickMiss(ref _cachedSpd2Ok, _cachedSpd2Utc, ref _spd2ConsecutiveMisses, _spdThrottleStick1);
                    }
                    else
                    {
                        HandleStickMiss(ref _cachedSpd1Ok, _cachedSpd1Utc, ref _spd1ConsecutiveMisses, _spdThrottleStick0);
                        HandleStickMiss(ref _cachedSpd2Ok, _cachedSpd2Utc, ref _spd2ConsecutiveMisses, _spdThrottleStick1);
                    }
                }
            }
        }

        private static void HandleStickMiss(ref bool cachedOk, DateTime lastOkUtc, ref int consecutiveMisses, RefreshThrottle throttle)
        {
            consecutiveMisses++;
            // Hold last valid reading across 1-2 transient HWiNFO64 SMBus mutex contentions (up to 10s)
            // to prevent fallback flicker; only invalidate and back off after 3 consecutive misses.
            if (consecutiveMisses >= 3 || lastOkUtc == DateTime.MinValue || (DateTime.UtcNow - lastOkUtc).TotalSeconds > 10.0)
            {
                cachedOk = false;
                if (consecutiveMisses >= 3)
                    throttle.Interval = TimeSpan.FromSeconds(30);
            }
        }

        internal static void ParseSmbiosType17Info(byte[] buf, int read, out int populatedStickCount, out bool hasDdr4)
        {
            int unusedSpeed;
            bool unusedRated;
            ParseSmbiosType17Info(buf, read, out populatedStickCount, out hasDdr4, out unusedSpeed, out unusedRated);
        }

        internal static void ParseSmbiosType17Info(byte[] buf, int read, out int populatedStickCount, out bool hasDdr4, out int configuredSpeedMt)
        {
            bool unusedRated;
            ParseSmbiosType17Info(buf, read, out populatedStickCount, out hasDdr4, out configuredSpeedMt, out unusedRated);
        }

        internal static void ParseSmbiosType17Info(byte[] buf, int read, out int populatedStickCount, out bool hasDdr4, out int speedMt, out bool isRatedFallback)
        {
            populatedStickCount = 0;
            hasDdr4 = false;
            speedMt = 0;
            isRatedFallback = false;
            if (buf == null || read < 8 || buf.Length < read) return;

            int ratedFallbackMt = 0;
            int offset = 8;
            while (offset + 4 < read)
            {
                byte type = buf[offset];
                byte len = buf[offset + 1];
                if (len < 4) break;

                if (type == 17 && offset + len <= read && offset + 0x0E <= read)
                {
                    ushort memSize = (ushort)(buf[offset + 0x0C] | (buf[offset + 0x0D] << 8));
                    if (memSize > 0 && memSize != 0xFFFF)
                    {
                        populatedStickCount++;
                        // SMBIOS Type 17 Memory Type at offset 0x12: 0x1A = DDR4 (0x22=DDR5, 0x23/0x24=LPDDR5/5X, 0x1E=LPDDR4)
                        if (len > 0x12 && offset + 0x13 <= read && buf[offset + 0x12] == 0x1A)
                        {
                            hasDdr4 = true;
                        }
                        // SMBIOS 2.7+ Configured Memory Speed at offset 0x20 (actual configured operating MT/s, e.g. 6000 for DDR5-6000 EXPO)
                        if (len >= 0x22 && offset + 0x22 <= read)
                        {
                            ushort cfgSpd = (ushort)(buf[offset + 0x20] | (buf[offset + 0x21] << 8));
                            if (cfgSpd >= 1600 && cfgSpd <= 12800 && cfgSpd > speedMt)
                                speedMt = cfgSpd;
                        }
                        // SMBIOS 2.3+ Speed at offset 0x15 (module rated max capability — NOT current operating speed)
                        if (len >= 0x17 && offset + 0x17 <= read)
                        {
                            ushort ratedSpd = (ushort)(buf[offset + 0x15] | (buf[offset + 0x16] << 8));
                            if (ratedSpd >= 1600 && ratedSpd <= 12800 && ratedSpd > ratedFallbackMt)
                                ratedFallbackMt = ratedSpd;
                        }
                    }
                }

                offset += len;
                while (offset + 1 < read && !(buf[offset] == 0 && buf[offset + 1] == 0))
                    offset++;
                offset += 2;
            }

            if (speedMt <= 0 && ratedFallbackMt > 0)
            {
                speedMt = ratedFallbackMt;
                isRatedFallback = true;
            }
        }

        internal static bool DetectSmbiosHasDdr4()
        {
            if (SimulatedSmbiosHasDdr4ForTest.HasValue)
                return SimulatedSmbiosHasDdr4ForTest.Value;
            if (_cachedSmbiosHasDdr4.HasValue)
                return _cachedSmbiosHasDdr4.Value;

            DetectPhysicalMemoryStickCountFromSmbios();
            return _cachedSmbiosHasDdr4 ?? false;
        }

        /// <summary>
        /// Returns the system DRAM transfer rate in MT/s from SMBIOS Type 17 (Configured Memory Speed at offset 0x20,
        /// or rated capability at offset 0x15 when Configured Memory Speed is unavailable). Cached after first probe; returns 0 if unavailable.
        /// </summary>
        public static int GetConfiguredRamSpeedMt()
        {
            bool unusedRated;
            return GetConfiguredRamSpeedMt(out unusedRated);
        }

        /// <summary>
        /// Returns the system DRAM transfer rate in MT/s from SMBIOS Type 17 and sets <paramref name="isRatedFallback"/>
        /// to true when firmware omitted Configured Memory Speed (0x20) and only rated module capability (0x15) was available.
        /// </summary>
        public static int GetConfiguredRamSpeedMt(out bool isRatedFallback)
        {
            if (SimulatedSmbiosRamSpeedMtForTest.HasValue)
            {
                isRatedFallback = SimulatedSmbiosRamSpeedIsRatedOnlyForTest ?? false;
                return SimulatedSmbiosRamSpeedMtForTest.Value;
            }
            if (_cachedSmbiosRamSpeedMt.HasValue)
            {
                isRatedFallback = _cachedSmbiosRamSpeedIsRatedOnly ?? false;
                return _cachedSmbiosRamSpeedMt.Value;
            }

            DetectPhysicalMemoryStickCountFromSmbios();
            isRatedFallback = _cachedSmbiosRamSpeedIsRatedOnly ?? false;
            return _cachedSmbiosRamSpeedMt ?? 0;
        }

        private static int DetectPhysicalMemoryStickCountFromSmbios()
        {
            try
            {
                uint sig = 0x52534D42; // 'RSMB'
                uint size = GetSystemFirmwareTable(sig, 0, IntPtr.Zero, 0);
                if (size == 0 || size > 65536)
                {
                    _cachedSmbiosHasDdr4 = false;
                    _cachedSmbiosRamSpeedMt = 0;
                    _cachedSmbiosRamSpeedIsRatedOnly = false;
                    return 0;
                }

                byte[] buf = new byte[size];
                GCHandle h = GCHandle.Alloc(buf, GCHandleType.Pinned);
                try
                {
                    uint read = GetSystemFirmwareTable(sig, 0, h.AddrOfPinnedObject(), size);
                    int count;
                    bool hasDdr4;
                    int speedMt;
                    bool isRated;
                    ParseSmbiosType17Info(buf, (int)read, out count, out hasDdr4, out speedMt, out isRated);
                    _cachedSmbiosHasDdr4 = hasDdr4;
                    _cachedSmbiosRamSpeedMt = speedMt;
                    _cachedSmbiosRamSpeedIsRatedOnly = isRated;
                    return count;
                }
                finally
                {
                    h.Free();
                }
            }
            catch
            {
                _cachedSmbiosHasDdr4 = false;
                _cachedSmbiosRamSpeedMt = 0;
                _cachedSmbiosRamSpeedIsRatedOnly = false;
                return 0;
            }
        }

        public static int GetPhysicalStickCount(double totalGb, bool allowSmbusProbe = false)
        {
            if (_cachedDdrStickCount > 0) return _cachedDdrStickCount;

            int smbiosCount = DetectPhysicalMemoryStickCountFromSmbios();
            if (smbiosCount > 0)
            {
                _cachedDdrStickCount = smbiosCount;
                return _cachedDdrStickCount;
            }

            bool usePawnIo = allowSmbusProbe && IsPawnIoSmbusAvailable();
            ushort smbus = allowSmbusProbe ? (usePawnIo ? (ushort)0x0B00 : GetAmdSmbusBase()) : (ushort)0;
            if (usePawnIo || smbus != 0)
            {
                byte[] found = DiscoverSpd5118Addresses(smbus, usePawnIo);
                if (found != null && found.Length > 0)
                {
                    _discoveredAddrs = found;
                    _cachedDdrStickCount = found.Length;
                    return _cachedDdrStickCount;
                }
            }

            _cachedDdrStickCount = (totalGb >= 45.0 || (totalGb >= 20.0 && totalGb <= 30.0)) ? 2 : 1;
            return _cachedDdrStickCount;
        }
    }
}
