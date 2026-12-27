using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace MiniFanControl
{
    /// <summary>
    /// Explicit hardware-profile trust classification separating profile identity/DMI matching
    /// from hardware write authorization:
    /// - BuiltInVerified: bench-verified profiles shipped inside the application binary.
    /// - VerifiedStandardSuperIo: datasheet-standard ITE IT86xx/IT87xx Super I/O chips verified
    ///   via silicon Chip ID + Vendor ID 0x90 + live Safe Pairing Test on this machine.
    /// - UserAuthorizedExternal: community/scanned profile explicitly consented by the local user
    ///   and bound via SHA-256 + local DMI fingerprint in HardwareUnlockStore.
    /// External JSON files alone NEVER self-assert active write authority.
    /// </summary>
    public enum ProfileTrustLevel
    {
        Unknown = 0,
        UserCreated = 1,
        CommunityExternal = 2,
        BuiltInVerified = 3,
        VerifiedStandardSuperIo = 4,
        UserAuthorizedExternal = 5
    }

    public class DeviceProfile
    {
        public string Id;
        public string DisplayName;
        public string ChipsetNotes;
        private ulong _ecBaseAddress = 0xFE0B0400UL;
        private uint _ecSize = 0x100;
        private byte _regModeStatus = 0x31;
        private byte _regModeCmd    = 0x32;
        private byte _regFan1Ctrl   = 0x33;
        private byte _regFan2Ctrl   = 0x34;
        private byte _regFan1Hi     = 0x35;
        private byte _regFan1Lo     = 0x36;
        private byte _regFan2Hi     = 0x37;
        private byte _regFan2Lo     = 0x38;
        private byte _regFan3Ctrl   = 0x00;
        private byte _regFan3Hi     = 0x00;
        private byte _regFan3Lo     = 0x00;
        private byte _regFan4Ctrl   = 0x00;
        private byte _regFan4Hi     = 0x00;
        private byte _regFan4Lo     = 0x00;
        private byte _regCpuTemp    = 0x70;
        private byte _regGpuTemp    = 0x71;
        private byte _regVrmTemp    = 0x72; // Candidate VRM MOSFET power stage thermistor (0x00 if unmapped)
        private byte _regAmbientTemp = 0x74; // Candidate chassis/board ambient thermistor (0x00 if unmapped)
        private byte _regDdrTemp    = 0x75; // Candidate DDR5 thermistor (0x00 if unmapped)
        private byte _regDcVoltsAdc = 0xE0; // Candidate DC barrel jack voltage ADC rail (0x00 if unmapped)
        private bool _hasDualFans   = true;
        private bool _usesSuperIoControl = false;
        private FanChannelDescriptor[] _fanChannels = null;

        public string BoundManufacturer = "";
        public string BoundProductName  = "";
        public string BoundBaseBoard    = "";
        public string BoundBaseBoardContains = "";
        public string BoundBiosVersionPrefix = "";

        public int FanCount
        {
            get
            {
                if (_fanChannels != null && _fanChannels.Length > 0)
                    return _fanChannels.Length;
                return HasDualFans ? 2 : 1;
            }
        }

        public bool HasExplicitSuperIoChannelMap()
        {
            if (_fanChannels == null || _fanChannels.Length == 0) return false;
            for (int i = 0; i < _fanChannels.Length; i++)
            {
                if (_fanChannels[i] != null && _fanChannels[i].SuperIoChannel > 0)
                    return true;
            }
            return false;
        }

        public FanChannelDescriptor[] GetEffectiveFanChannels()
        {
            if (_fanChannels != null && _fanChannels.Length > 0)
            {
                return _fanChannels;
            }

            if (HasDualFans)
            {
                return new FanChannelDescriptor[]
                {
                    new FanChannelDescriptor
                    {
                        FanId = 1, Label = "APU FAN", Role = FanChannelRole.Apu,
                        ThermalSource = FanThermalSource.CpuGpu, HasTachometer = true,
                        IsWritable = !IsInherentlyReadOnly, EcCtrlReg = RegFan1Ctrl,
                        EcTachHi = RegFan1Hi, EcTachLo = RegFan1Lo
                    },
                    new FanChannelDescriptor
                    {
                        FanId = 2, Label = "SYS FAN", Role = FanChannelRole.System,
                        ThermalSource = FanThermalSource.RamAndNvme, HasTachometer = true,
                        IsWritable = !IsInherentlyReadOnly, EcCtrlReg = RegFan2Ctrl,
                        EcTachHi = RegFan2Hi, EcTachLo = RegFan2Lo
                    }
                };
            }

            return new FanChannelDescriptor[]
            {
                new FanChannelDescriptor
                {
                    FanId = 1, Label = "APU FAN", Role = FanChannelRole.Apu,
                    ThermalSource = FanThermalSource.CpuGpu, HasTachometer = true,
                    IsWritable = !IsInherentlyReadOnly, EcCtrlReg = RegFan1Ctrl,
                    EcTachHi = RegFan1Hi, EcTachLo = RegFan1Lo
                }
            };
        }

        public FanChannelDescriptor GetFanChannel(int fanId)
        {
            FanChannelDescriptor[] channels = GetEffectiveFanChannels();
            for (int i = 0; i < channels.Length; i++)
            {
                if (channels[i] != null && channels[i].FanId == fanId)
                    return channels[i];
            }
            return null;
        }

        // Fail-closed capability & register-map freeze flags: frozen after construction/validation so
        // neither external JSON nor runtime callers can mutate permissions or built-in register maps.
        private bool _isReadOnly = true;
        private bool _isVerified = false;
        private ProfileTrustLevel _trustLevel = ProfileTrustLevel.Unknown;
        private bool _capabilitiesFrozen = false;
        private bool _registerMapFrozen = false;

        private void EnsureRegisterMapMutable(string propertyName)
        {
            if (_registerMapFrozen)
                throw new InvalidOperationException("DeviceProfile." + propertyName + " is immutable after validation.");
        }

        public ulong EcBaseAddress { get { return _ecBaseAddress; } set { EnsureRegisterMapMutable("EcBaseAddress"); _ecBaseAddress = value; } }
        public uint EcSize { get { return _ecSize; } set { EnsureRegisterMapMutable("EcSize"); _ecSize = value; } }
        public byte RegModeStatus { get { return _regModeStatus; } set { EnsureRegisterMapMutable("RegModeStatus"); _regModeStatus = value; } }
        public byte RegModeCmd { get { return _regModeCmd; } set { EnsureRegisterMapMutable("RegModeCmd"); _regModeCmd = value; } }
        public byte RegFan1Ctrl { get { return _regFan1Ctrl; } set { EnsureRegisterMapMutable("RegFan1Ctrl"); _regFan1Ctrl = value; } }
        public byte RegFan2Ctrl { get { return _regFan2Ctrl; } set { EnsureRegisterMapMutable("RegFan2Ctrl"); _regFan2Ctrl = value; } }
        public byte RegFan1Hi { get { return _regFan1Hi; } set { EnsureRegisterMapMutable("RegFan1Hi"); _regFan1Hi = value; } }
        public byte RegFan1Lo { get { return _regFan1Lo; } set { EnsureRegisterMapMutable("RegFan1Lo"); _regFan1Lo = value; } }
        public byte RegFan2Hi { get { return _regFan2Hi; } set { EnsureRegisterMapMutable("RegFan2Hi"); _regFan2Hi = value; } }
        public byte RegFan2Lo { get { return _regFan2Lo; } set { EnsureRegisterMapMutable("RegFan2Lo"); _regFan2Lo = value; } }
        public byte RegFan3Ctrl { get { return _regFan3Ctrl; } set { EnsureRegisterMapMutable("RegFan3Ctrl"); _regFan3Ctrl = value; } }
        public byte RegFan3Hi { get { return _regFan3Hi; } set { EnsureRegisterMapMutable("RegFan3Hi"); _regFan3Hi = value; } }
        public byte RegFan3Lo { get { return _regFan3Lo; } set { EnsureRegisterMapMutable("RegFan3Lo"); _regFan3Lo = value; } }
        public byte RegFan4Ctrl { get { return _regFan4Ctrl; } set { EnsureRegisterMapMutable("RegFan4Ctrl"); _regFan4Ctrl = value; } }
        public byte RegFan4Hi { get { return _regFan4Hi; } set { EnsureRegisterMapMutable("RegFan4Hi"); _regFan4Hi = value; } }
        public byte RegFan4Lo { get { return _regFan4Lo; } set { EnsureRegisterMapMutable("RegFan4Lo"); _regFan4Lo = value; } }
        public byte RegCpuTemp { get { return _regCpuTemp; } set { EnsureRegisterMapMutable("RegCpuTemp"); _regCpuTemp = value; } }
        public byte RegGpuTemp { get { return _regGpuTemp; } set { EnsureRegisterMapMutable("RegGpuTemp"); _regGpuTemp = value; } }
        public byte RegVrmTemp { get { return _regVrmTemp; } set { EnsureRegisterMapMutable("RegVrmTemp"); _regVrmTemp = value; } }
        public byte RegAmbientTemp { get { return _regAmbientTemp; } set { EnsureRegisterMapMutable("RegAmbientTemp"); _regAmbientTemp = value; } }
        public byte RegDdrTemp { get { return _regDdrTemp; } set { EnsureRegisterMapMutable("RegDdrTemp"); _regDdrTemp = value; } }
        public byte RegDcVoltsAdc { get { return _regDcVoltsAdc; } set { EnsureRegisterMapMutable("RegDcVoltsAdc"); _regDcVoltsAdc = value; } }
        public bool HasDualFans { get { return _hasDualFans; } set { EnsureRegisterMapMutable("HasDualFans"); _hasDualFans = value; } }
        public bool UsesSuperIoControl { get { return _usesSuperIoControl; } set { EnsureRegisterMapMutable("UsesSuperIoControl"); _usesSuperIoControl = value; } }
        public FanChannelDescriptor[] FanChannels { get { return _fanChannels; } set { EnsureRegisterMapMutable("FanChannels"); _fanChannels = value; } }

        public bool IsReadOnly
        {
            get { return _isReadOnly; }
            internal set
            {
                if (_capabilitiesFrozen)
                    throw new InvalidOperationException("DeviceProfile.IsReadOnly is immutable after validation.");
                _isReadOnly = value;
            }
        }

        public bool IsVerified
        {
            get { return _isVerified; }
            internal set
            {
                if (_capabilitiesFrozen)
                    throw new InvalidOperationException("DeviceProfile.IsVerified is immutable after validation.");
                _isVerified = value;
            }
        }

        public ProfileTrustLevel TrustLevel
        {
            get { return _trustLevel; }
            internal set
            {
                if (_capabilitiesFrozen)
                    throw new InvalidOperationException("DeviceProfile.TrustLevel is immutable after validation.");
                _trustLevel = value;
            }
        }

        public bool AreCapabilitiesFrozen
        {
            get { return _capabilitiesFrozen; }
        }

        public bool IsRegisterMapFrozen
        {
            get { return _registerMapFrozen; }
        }

        internal void FreezeCapabilities()
        {
            _capabilitiesFrozen = true;
            _registerMapFrozen = true;
        }

        internal void FreezeRegisterMap()
        {
            _registerMapFrozen = true;
        }

        /// <summary>True when this profile is a known model temporarily held read-only pending physical hardware verification.</summary>
        public bool IsAwaitingVerificationReadOnly
        {
            get
            {
                if (!IsReadOnly || string.IsNullOrEmpty(Id)) return false;
                return string.Equals(Id, "gmktec-k8plus", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(Id, "gmktec-k11", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(Id, "gmktec-evox1", StringComparison.OrdinalIgnoreCase);
            }
        }

        /// <summary>True when this profile is the unverified fail-closed fallback ("unknown-safe").</summary>
        public bool IsUnknownSafeFallback
        {
            get { return string.Equals(Id, "unknown-safe", StringComparison.OrdinalIgnoreCase); }
        }

        /// <summary>True when hardware writes are permanently prohibited by this profile's capability/trust state.</summary>
        public bool IsInherentlyReadOnly
        {
            get { return !AllowsActiveWriteControl; }
        }

        /// <summary>True when this profile holds verified write authority (BuiltInVerified, live-paired VerifiedStandardSuperIo, or SHA-256/DMI-bound UserAuthorizedExternal).</summary>
        public bool AllowsActiveWriteControl
        {
            get
            {
                bool trustedTier = (_trustLevel == ProfileTrustLevel.BuiltInVerified
                    || _trustLevel == ProfileTrustLevel.VerifiedStandardSuperIo
                    || _trustLevel == ProfileTrustLevel.UserAuthorizedExternal);
                return trustedTier && !_isReadOnly && _isVerified && !IsUnknownSafeFallback;
            }
        }

        public DeviceProfile Clone()
        {
            DeviceProfile copy = (DeviceProfile)MemberwiseClone();
            if (_fanChannels != null)
            {
                copy._fanChannels = new FanChannelDescriptor[_fanChannels.Length];
                for (int i = 0; i < _fanChannels.Length; i++)
                {
                    copy._fanChannels[i] = _fanChannels[i] != null ? _fanChannels[i].Clone() : null;
                }
            }
            return copy;
        }

        /// <summary>
        /// Creates a frozen Tier 2 active profile for a datasheet-standard ITE IT86xx/IT87xx or
        /// Nuvoton NCT668x/NCT679x Super I/O chip after silicon verification and per-channel live pairing.
        /// Enforces chip-specific MaxTachChannels / MaxPwmChannels, AIO pump safety protection, and per-channel verified writability.
        /// </summary>
        public static DeviceProfile CreateVerifiedSuperIoProfile(ushort chipId, ushort hwBase, int[] activeChannels, SystemHardwareInfo sysInfo, int[] verifiedWritableChannels = null, int[] protectedPumpChannels = null)
        {
            SuperIoChipSpec chipSpec;
            if (!HardwareBackend.TryGetSuperIoChipSpec(chipId, sysInfo, out chipSpec) || hwBase == 0 || activeChannels == null || activeChannels.Length == 0)
                return null;

            List<int> cleanChannels = new List<int>();
            for (int i = 0; i < activeChannels.Length; i++)
            {
                int ch = activeChannels[i];
                if (ch >= 1 && ch <= chipSpec.MaxTachChannels && !cleanChannels.Contains(ch))
                    cleanChannels.Add(ch);
            }
            if (cleanChannels.Count == 0) return null;

            Func<int, bool> isProtectedPump = delegate(int ch)
            {
                if (HardwareBackend.IsNuvotonProtectedPumpChannel(chipSpec.Vendor, ch)) return true;
                return protectedPumpChannels != null && Array.IndexOf(protectedPumpChannels, ch) >= 0;
            };

            // On Nuvoton desktop boards or whenever user-confirmed pump headers are present,
            // order writable PWM channels ahead of read-only / pump-protected channels so Fan 1 & Fan 2
            // bind to controllable CPU/SYS headers while protected headers appear cleanly in the extra tiles.
            bool hasCustomProtected = protectedPumpChannels != null && protectedPumpChannels.Length > 0;
            if ((chipSpec.IsNuvoton || hasCustomProtected) && cleanChannels.Count > 1)
            {
                List<int> writableFirst = new List<int>(cleanChannels.Count);
                List<int> readOnlyLast = new List<int>(cleanChannels.Count);
                for (int i = 0; i < cleanChannels.Count; i++)
                {
                    int ch = cleanChannels[i];
                    bool canWrite = (ch >= 1 && ch <= chipSpec.MaxPwmChannels)
                        && !isProtectedPump(ch)
                        && (verifiedWritableChannels == null || Array.IndexOf(verifiedWritableChannels, ch) >= 0);
                    if (canWrite) writableFirst.Add(ch);
                    else readOnlyLast.Add(ch);
                }
                cleanChannels.Clear();
                cleanChannels.AddRange(writableFirst);
                cleanChannels.AddRange(readOnlyLast);
            }

            string modelLabel = (sysInfo != null && IsMeaningfulDmiToken(sysInfo.BaseBoard) && chipSpec.IsNuvoton)
                ? sysInfo.BaseBoard.Trim()
                : ((sysInfo != null && IsMeaningfulDmiToken(sysInfo.ProductName))
                    ? sysInfo.ProductName.Trim()
                    : ((sysInfo != null && IsMeaningfulDmiToken(sysInfo.BaseBoard)) ? sysInfo.BaseBoard.Trim() : "Standard Super I/O PC"));

            FanChannelDescriptor[] descriptors = new FanChannelDescriptor[cleanChannels.Count];
            for (int i = 0; i < cleanChannels.Count; i++)
            {
                int fanId = i + 1;
                int sioCh = cleanChannels[i];
                SuperIoBoardHeaderHint hint = MotherboardSuperIoCatalog.ResolveHeaderHint(chipSpec, sysInfo, sioCh, fanId);
                string label = hint.Label;
                FanChannelRole role = hint.Role;
                FanThermalSource src = hint.ThermalSource;

                bool pumpProtected = isProtectedPump(sioCh);
                if (pumpProtected && !string.IsNullOrEmpty(label)
                    && label.IndexOf("PUMP", StringComparison.OrdinalIgnoreCase) < 0
                    && label.IndexOf("AIO", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    label = label + " (Pump)";
                }

                bool writableByChip = (sioCh >= 1 && sioCh <= chipSpec.MaxPwmChannels) && !pumpProtected;
                bool writable = writableByChip && (verifiedWritableChannels == null || Array.IndexOf(verifiedWritableChannels, sioCh) >= 0);

                descriptors[i] = new FanChannelDescriptor
                {
                    FanId = fanId,
                    Label = label,
                    Role = role,
                    ThermalSource = src,
                    HasTachometer = true,
                    IsWritable = writable,
                    SuperIoChannel = sioCh
                };
            }

            StringBuilder chMapSb = new StringBuilder();
            for (int i = 0; i < cleanChannels.Count; i++)
            {
                if (i > 0) chMapSb.Append("/");
                chMapSb.AppendFormat(CultureInfo.InvariantCulture, "Ch{0}{1}", cleanChannels[i], descriptors[i].IsWritable ? "" : "(RO)");
            }

            string idPrefix = chipSpec.IsNuvoton ? "verified-sio-nct" : "verified-sio-it";
            DeviceProfile p = new DeviceProfile
            {
                Id = string.Format(CultureInfo.InvariantCulture, "{0}{1:x4}", idPrefix, chipId),
                DisplayName = string.Format(CultureInfo.InvariantCulture, "{0} (User-Paired {1} Super I/O • {2}-Fan)", modelLabel, chipSpec.FullDisplayName, cleanChannels.Count),
                ChipsetNotes = string.Format(CultureInfo.InvariantCulture, "Standard {0} Super I/O @ 0x{1:X4} • User-Paired (Board Not Bench-Verified) • {2} Channel(s) ({3})", chipSpec.FullDisplayName, hwBase, cleanChannels.Count, chMapSb.ToString()),
                HasDualFans = cleanChannels.Count >= 2,
                UsesSuperIoControl = true,
                FanChannels = descriptors,
                BoundManufacturer = (sysInfo != null && IsMeaningfulDmiToken(sysInfo.Manufacturer)) ? sysInfo.Manufacturer.Trim() : "",
                BoundProductName = (sysInfo != null && IsMeaningfulDmiToken(sysInfo.ProductName)) ? sysInfo.ProductName.Trim() : "",
                BoundBaseBoard = (sysInfo != null && IsMeaningfulDmiToken(sysInfo.BaseBoard)) ? sysInfo.BaseBoard.Trim() : ""
            };
            p.TrustLevel = ProfileTrustLevel.VerifiedStandardSuperIo;
            p.IsVerified = true;
            p.IsReadOnly = false;
            p.FreezeCapabilities();
            return p;
        }

        /// <summary>
        /// Creates a frozen Tier 3 active profile from a CommunityExternal or UserCreated profile
        /// ONLY when the local user has explicitly authorized its exact content SHA-256 on this machine's DMI
        /// via HardwareUnlockStore. Original profile instances remain untouched and read-only.
        /// </summary>
        public static DeviceProfile CreateUserAuthorizedProfile(DeviceProfile source, SystemHardwareInfo sysInfo)
        {
            if (source == null || sysInfo == null || source.IsUnknownSafeFallback) return null;
            if (source.TrustLevel != ProfileTrustLevel.CommunityExternal && source.TrustLevel != ProfileTrustLevel.UserCreated)
                return null;
            if (!source.UsesSuperIoControl && !source.HasValidRegisterMap())
                return null;
            if (!source.HasValidChannelMappings())
                return null;
            if (!HardwareUnlockStore.IsExternalProfileAuthorized(source, sysInfo))
                return null;

            DeviceProfile authorized = new DeviceProfile
            {
                Id = source.Id,
                DisplayName = source.DisplayName,
                ChipsetNotes = source.ChipsetNotes,
                EcBaseAddress = source.EcBaseAddress,
                EcSize = source.EcSize,
                RegModeStatus = source.RegModeStatus,
                RegModeCmd = source.RegModeCmd,
                RegFan1Ctrl = source.RegFan1Ctrl,
                RegFan2Ctrl = source.RegFan2Ctrl,
                RegFan1Hi = source.RegFan1Hi,
                RegFan1Lo = source.RegFan1Lo,
                RegFan2Hi = source.RegFan2Hi,
                RegFan2Lo = source.RegFan2Lo,
                RegFan3Ctrl = source.RegFan3Ctrl,
                RegFan3Hi = source.RegFan3Hi,
                RegFan3Lo = source.RegFan3Lo,
                RegFan4Ctrl = source.RegFan4Ctrl,
                RegFan4Hi = source.RegFan4Hi,
                RegFan4Lo = source.RegFan4Lo,
                RegCpuTemp = source.RegCpuTemp,
                RegGpuTemp = source.RegGpuTemp,
                RegVrmTemp = source.RegVrmTemp,
                RegAmbientTemp = source.RegAmbientTemp,
                RegDdrTemp = source.RegDdrTemp,
                RegDcVoltsAdc = source.RegDcVoltsAdc,
                HasDualFans = source.HasDualFans,
                UsesSuperIoControl = source.UsesSuperIoControl,
                BoundManufacturer = source.BoundManufacturer,
                BoundProductName = source.BoundProductName,
                BoundBaseBoard = source.BoundBaseBoard,
                BoundBaseBoardContains = source.BoundBaseBoardContains,
                BoundBiosVersionPrefix = source.BoundBiosVersionPrefix
            };
            if (source.FanChannels != null)
            {
                authorized.FanChannels = new FanChannelDescriptor[source.FanChannels.Length];
                for (int i = 0; i < source.FanChannels.Length; i++)
                {
                    authorized.FanChannels[i] = source.FanChannels[i] != null ? source.FanChannels[i].Clone() : null;
                }
            }
            authorized.TrustLevel = ProfileTrustLevel.UserAuthorizedExternal;
            authorized.IsVerified = true;
            authorized.IsReadOnly = false;
            authorized.FreezeCapabilities();
            return authorized;
        }

        /// <summary>
        /// Creates a shallow copy whose register-map offsets can be customized by explicit user config
        /// overrides while keeping trust/write-authorization capabilities permanently frozen.
        /// Call <see cref="FreezeRegisterMap"/> once overrides have been applied.
        /// </summary>
        internal DeviceProfile CloneForRegisterOverride()
        {
            DeviceProfile copy = (DeviceProfile)MemberwiseClone();
            copy._registerMapFrozen = false;
            return copy;
        }

        private static DeviceProfile CreateBuiltIn(DeviceProfile p, bool verifiedWritable)
        {
            p.TrustLevel = verifiedWritable ? ProfileTrustLevel.BuiltInVerified : ProfileTrustLevel.Unknown;
            p.IsVerified = verifiedWritable;
            p.IsReadOnly = !verifiedWritable;
            p.FreezeCapabilities();
            return p;
        }

        public static readonly DeviceProfile[] KnownProfiles = new DeviceProfile[]
        {
            CreateBuiltIn(new DeviceProfile
            {
                Id = "gmktec-k12",
                DisplayName = "GMKtec NucBox K12 (Ryzen 7 H 255 / Radeon 780M)",
                ChipsetNotes = "ITE IT5570E EC @ 0xFE0B0400 • Dual Fans (APU + RAM/NVMe) • Physically Verified"
            }, true),
            CreateBuiltIn(new DeviceProfile
            {
                Id = "topc-ts12c",
                DisplayName = "TOPC TS-12C (Ryzen AI 9 HX 370 / Radeon 890M)",
                ChipsetNotes = "ITE IT8613E Super I/O @ 0x2E/0x0A30 + EC • Dual Blower (Inverted PWM) • Physically Verified",
                HasDualFans = true,
                UsesSuperIoControl = true
            }, true),
            CreateBuiltIn(new DeviceProfile
            {
                Id = "recoreqich-k8",
                DisplayName = "KTHIN K8 / Recoreqich K8 (Ryzen AI 9 HX PRO 370 / Radeon 890M)",
                ChipsetNotes = "ITE IT5570E EC v1.09 @ ACPI 0x62/0x66 (LPC 0x4E) • Dual Fans (APU DCR7 + Sys DCR2) • Physically Verified",
                RegGpuTemp = 0x00,
                RegVrmTemp = 0x00,
                RegAmbientTemp = 0x00,
                RegDdrTemp = 0x00,
                RegDcVoltsAdc = 0x00,
                HasDualFans = true,
                UsesSuperIoControl = false
            }, true),
            CreateBuiltIn(new DeviceProfile
            {
                Id = "gmktec-k8plus",
                DisplayName = "GMKtec NucBox K8 Plus (Ryzen 7 8845HS — Awaiting Verification, Read-Only)",
                ChipsetNotes = "ITE IT8613E Super I/O @ 0x2E/0x0A30 (Ch2 = APU, Ch3 = Sys; Issue #12) • Read-Only pending live pairing confirmation",
                HasDualFans = true,
                UsesSuperIoControl = true
            }, false),
            CreateBuiltIn(new DeviceProfile
            {
                Id = "gmktec-k11",
                DisplayName = "GMKtec NucBox K11 (Ryzen 9 8945HS — Awaiting Verification, Read-Only)",
                ChipsetNotes = "ITE IT5570E EC @ 0xFE0B0400 • Read-Only pending physical hardware verification"
            }, false),
            CreateBuiltIn(new DeviceProfile
            {
                Id = "gmktec-evox1",
                DisplayName = "GMKtec EVO-X1 (Ryzen AI 9 HX 370 — Awaiting Verification, Read-Only)",
                ChipsetNotes = "ITE IT8613E Super I/O + EC • Read-Only pending physical hardware verification",
                HasDualFans = true,
                UsesSuperIoControl = true
            }, false),
            CreateBuiltIn(new DeviceProfile
            {
                Id = "adreamer-ariesbox10",
                DisplayName = "ADREAMER AriesBox 10 / PB07 (Ryzen 7 7840HS — Safe Read-Only)",
                ChipsetNotes = "ITE IT5570E EC @ LPC 0x4E (BIOS 104: ACPI 0x32..0x38 unmapped; Read-Only until I2EC fan registers verified)",
                HasDualFans = false
            }, false),
            CreateBuiltIn(new DeviceProfile
            {
                Id = "generic-it5570e",
                DisplayName = "Generic AMD Ryzen Mini PC (Ryzen 3000–AI 300 • ITE IT5570E — Safe Read-Only)",
                ChipsetNotes = "Standard AMD LPC/eSPI EC window @ 0xFE0B0400 (DDR4/DDR5 Ryzen 3000/4000/5000/6000/7000/8000/AI 300) • Read-Only pending exact-platform verification"
            }, false),
            CreateBuiltIn(new DeviceProfile
            {
                Id = "unknown-safe",
                DisplayName = "Unverified Hardware (Safe Read-Only Monitoring Mode)",
                ChipsetNotes = "Hardware registers unverified. Fan speed writes are disabled to prevent hardware damage.",
                HasDualFans = false
            }, false)
        };

        public static DeviceProfile CustomProfile = null;
        public static readonly string CUSTOM_PROFILE_FILENAME = "custom-profile.json";

        public static List<DeviceProfile> GetAllProfiles()
        {
            List<DeviceProfile> list = new List<DeviceProfile>();
            if (CustomProfile != null)
            {
                list.Add(CustomProfile);
            }
            List<DeviceProfile> externals = ExternalProfileRegistry.GetLoadedProfiles();
            for (int i = 0; i < externals.Count; i++)
            {
                list.Add(externals[i]);
            }
            list.AddRange(KnownProfiles);
            return list;
        }

        public static DeviceProfile FindProfile(string id)
        {
            if (!string.IsNullOrEmpty(id))
            {
                if (CustomProfile != null && (CustomProfile.Id.Equals(id, StringComparison.OrdinalIgnoreCase) || id.Equals("custom", StringComparison.OrdinalIgnoreCase)))
                {
                    return CustomProfile;
                }
                DeviceProfile ext = ExternalProfileRegistry.FindById(id);
                if (ext != null)
                {
                    return ext;
                }
                // Legacy config aliases for renamed/split profiles:
                // - "ryzen-hx370-ec" -> physically verified TOPC TS-12C
                // - "gmktec-k8-k11"  -> read-only GMKtec K8 Plus (never promotes unverified hardware)
                string lookupId = id;
                if (id.Equals("ryzen-hx370-ec", StringComparison.OrdinalIgnoreCase))
                    lookupId = "topc-ts12c";
                else if (id.Equals("gmktec-k8-k11", StringComparison.OrdinalIgnoreCase))
                    lookupId = "gmktec-k8plus";

                foreach (DeviceProfile p in KnownProfiles)
                {
                    if (p.Id.Equals(lookupId, StringComparison.OrdinalIgnoreCase))
                        return p;
                }
            }
            foreach (DeviceProfile p in KnownProfiles)
            {
                if (p.Id.Equals("unknown-safe", StringComparison.OrdinalIgnoreCase))
                    return p;
            }
            return KnownProfiles[KnownProfiles.Length - 1];
        }

        public string ToJson()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine(string.Format("  \"id\": \"{0}\",", EscapeJson(Id)));
            sb.AppendLine(string.Format("  \"displayName\": \"{0}\",", EscapeJson(DisplayName)));
            sb.AppendLine(string.Format("  \"chipsetNotes\": \"{0}\",", EscapeJson(ChipsetNotes)));
            sb.AppendLine(string.Format("  \"ecBaseAddress\": \"0x{0:X8}\",", EcBaseAddress));
            sb.AppendLine(string.Format("  \"ecSize\": \"0x{0:X}\",", EcSize));
            sb.AppendLine(string.Format("  \"regModeStatus\": \"0x{0:X2}\",", RegModeStatus));
            sb.AppendLine(string.Format("  \"regModeCmd\": \"0x{0:X2}\",", RegModeCmd));
            sb.AppendLine(string.Format("  \"regFan1Ctrl\": \"0x{0:X2}\",", RegFan1Ctrl));
            sb.AppendLine(string.Format("  \"regFan2Ctrl\": \"0x{0:X2}\",", RegFan2Ctrl));
            sb.AppendLine(string.Format("  \"regFan1Hi\": \"0x{0:X2}\",", RegFan1Hi));
            sb.AppendLine(string.Format("  \"regFan1Lo\": \"0x{0:X2}\",", RegFan1Lo));
            sb.AppendLine(string.Format("  \"regFan2Hi\": \"0x{0:X2}\",", RegFan2Hi));
            sb.AppendLine(string.Format("  \"regFan2Lo\": \"0x{0:X2}\",", RegFan2Lo));
            sb.AppendLine(string.Format("  \"regCpuTemp\": \"0x{0:X2}\",", RegCpuTemp));
            sb.AppendLine(string.Format("  \"regGpuTemp\": \"0x{0:X2}\",", RegGpuTemp));
            sb.AppendLine(string.Format("  \"regVrmTemp\": \"0x{0:X2}\",", RegVrmTemp));
            sb.AppendLine(string.Format("  \"regAmbientTemp\": \"0x{0:X2}\",", RegAmbientTemp));
            sb.AppendLine(string.Format("  \"regDdrTemp\": \"0x{0:X2}\",", RegDdrTemp));
            sb.AppendLine(string.Format("  \"regDcVoltsAdc\": \"0x{0:X2}\",", RegDcVoltsAdc));
            sb.AppendLine(string.Format("  \"hasDualFans\": {0},", HasDualFans ? "true" : "false"));
            if (UsesSuperIoControl)
                sb.AppendLine("  \"usesSuperIoControl\": true,");
            if (FanCount > 2)
                sb.AppendLine(string.Format("  \"fanCount\": {0},", FanCount));
            if (RegFan3Ctrl != 0) sb.AppendLine(string.Format("  \"regFan3Ctrl\": \"0x{0:X2}\",", RegFan3Ctrl));
            if (RegFan3Hi != 0) sb.AppendLine(string.Format("  \"regFan3Hi\": \"0x{0:X2}\",", RegFan3Hi));
            if (RegFan3Lo != 0) sb.AppendLine(string.Format("  \"regFan3Lo\": \"0x{0:X2}\",", RegFan3Lo));
            if (RegFan4Ctrl != 0) sb.AppendLine(string.Format("  \"regFan4Ctrl\": \"0x{0:X2}\",", RegFan4Ctrl));
            if (RegFan4Hi != 0) sb.AppendLine(string.Format("  \"regFan4Hi\": \"0x{0:X2}\",", RegFan4Hi));
            if (RegFan4Lo != 0) sb.AppendLine(string.Format("  \"regFan4Lo\": \"0x{0:X2}\",", RegFan4Lo));
            if (FanChannels != null)
            {
                for (int i = 0; i < FanChannels.Length; i++)
                {
                    FanChannelDescriptor ch = FanChannels[i];
                    if (ch == null) continue;
                    if (ch.SuperIoChannel > 0 && ch.FanId >= 1 && ch.FanId <= 4)
                        sb.AppendLine(string.Format("  \"sioFan{0}Channel\": {1},", ch.FanId, ch.SuperIoChannel));
                    if (ch.FanId == 3 && !string.IsNullOrEmpty(ch.Label))
                        sb.AppendLine(string.Format("  \"fan3Label\": \"{0}\",", EscapeJson(ch.Label)));
                    if (ch.FanId == 4 && !string.IsNullOrEmpty(ch.Label))
                        sb.AppendLine(string.Format("  \"fan4Label\": \"{0}\",", EscapeJson(ch.Label)));
                    if (ch.FanId == 3 && !ch.HasTachometer)
                        sb.AppendLine("  \"fan3HasTachometer\": false,");
                    if (ch.FanId == 4 && !ch.HasTachometer)
                        sb.AppendLine("  \"fan4HasTachometer\": false,");
                }
            }
            sb.AppendLine(string.Format("  \"isReadOnly\": {0},", IsReadOnly ? "true" : "false"));
            sb.AppendLine(string.Format("  \"isVerified\": {0},", IsVerified ? "true" : "false"));
            sb.AppendLine(string.Format("  \"boundManufacturer\": \"{0}\",", EscapeJson(BoundManufacturer)));
            sb.AppendLine(string.Format("  \"boundProductName\": \"{0}\",", EscapeJson(BoundProductName)));
            if (!string.IsNullOrEmpty(BoundBaseBoardContains) || !string.IsNullOrEmpty(BoundBiosVersionPrefix))
            {
                sb.AppendLine(string.Format("  \"boundBaseBoard\": \"{0}\",", EscapeJson(BoundBaseBoard)));
                if (!string.IsNullOrEmpty(BoundBaseBoardContains) && !string.IsNullOrEmpty(BoundBiosVersionPrefix))
                {
                    sb.AppendLine(string.Format("  \"boundBaseBoardContains\": \"{0}\",", EscapeJson(BoundBaseBoardContains)));
                    sb.AppendLine(string.Format("  \"boundBiosVersionPrefix\": \"{0}\"", EscapeJson(BoundBiosVersionPrefix)));
                }
                else if (!string.IsNullOrEmpty(BoundBaseBoardContains))
                {
                    sb.AppendLine(string.Format("  \"boundBaseBoardContains\": \"{0}\"", EscapeJson(BoundBaseBoardContains)));
                }
                else
                {
                    sb.AppendLine(string.Format("  \"boundBiosVersionPrefix\": \"{0}\"", EscapeJson(BoundBiosVersionPrefix)));
                }
            }
            else
            {
                sb.AppendLine(string.Format("  \"boundBaseBoard\": \"{0}\"", EscapeJson(BoundBaseBoard)));
            }
            sb.AppendLine("}");
            return sb.ToString();
        }

        public static string ExportKnownProfilesJson(string appVersion)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"source\": \"kaiserc/MiniFanControl\",");
            sb.AppendLine(string.Format("  \"appVersion\": \"{0}\",", EscapeJson(appVersion ?? "")));
            sb.AppendLine("  \"profiles\": [");

            List<DeviceProfile> profiles = GetAllProfiles();
            for (int i = 0; i < profiles.Count; i++)
            {
                DeviceProfile p = profiles[i];
                sb.AppendLine("    {");
                sb.AppendLine(string.Format("      \"id\": \"{0}\",", EscapeJson(p.Id)));
                sb.AppendLine(string.Format("      \"displayName\": \"{0}\",", EscapeJson(p.DisplayName)));
                sb.AppendLine(string.Format("      \"chipsetNotes\": \"{0}\",", EscapeJson(p.ChipsetNotes)));
                sb.AppendLine(string.Format("      \"ecBaseAddress\": \"0x{0:X8}\",", p.EcBaseAddress));
                sb.AppendLine(string.Format("      \"hasDualFans\": {0},", p.HasDualFans ? "true" : "false"));
                sb.AppendLine(string.Format("      \"isReadOnly\": {0},", p.IsReadOnly ? "true" : "false"));
                sb.AppendLine(string.Format("      \"isVerified\": {0},", p.IsVerified ? "true" : "false"));
                sb.AppendLine("      \"registers\": {");
                sb.AppendLine(string.Format("        \"modeStatus\": \"0x{0:X2}\",", p.RegModeStatus));
                sb.AppendLine(string.Format("        \"modeCmd\": \"0x{0:X2}\",", p.RegModeCmd));
                sb.AppendLine(string.Format("        \"fan1Ctrl\": \"0x{0:X2}\",", p.RegFan1Ctrl));
                sb.AppendLine(string.Format("        \"fan2Ctrl\": \"0x{0:X2}\",", p.RegFan2Ctrl));
                sb.AppendLine(string.Format("        \"fan1Hi\": \"0x{0:X2}\",", p.RegFan1Hi));
                sb.AppendLine(string.Format("        \"fan1Lo\": \"0x{0:X2}\",", p.RegFan1Lo));
                sb.AppendLine(string.Format("        \"fan2Hi\": \"0x{0:X2}\",", p.RegFan2Hi));
                sb.AppendLine(string.Format("        \"fan2Lo\": \"0x{0:X2}\",", p.RegFan2Lo));
                sb.AppendLine(string.Format("        \"cpuTemp\": \"0x{0:X2}\",", p.RegCpuTemp));
                sb.AppendLine(string.Format("        \"gpuTemp\": \"0x{0:X2}\"", p.RegGpuTemp));
                sb.AppendLine("      }");
                sb.AppendLine(i < profiles.Count - 1 ? "    }," : "    }");
            }

            sb.AppendLine("  ],");
            sb.AppendLine("  \"probedSuperIoFamilies\": {");
            sb.AppendLine("    \"iteIdPrefixes\": [\"0x86xx\", \"0x87xx\", \"0x55xx\"],");
            sb.AppendLine("    \"nuvotonIdPrefixes\": [\"0xC3xx\", \"0xC5xx\", \"0xC732\", \"0xC8xx\", \"0xC9xx\", \"0xD121\", \"0xD352\", \"0xD4xx\", \"0xD592\", \"0xD8xx\", \"0xB473\", \"0xB571\"]");
            sb.AppendLine("  }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        public static string ExportKnownProfilesTable()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("MiniFanControl Hardware Profile Registry:");
            sb.AppendLine("----------------------------------------------------------------------");
            foreach (DeviceProfile p in GetAllProfiles())
            {
                sb.AppendLine(string.Format("  {0,-22} | {1} | Dual={2} | {3}",
                    p.Id,
                    p.IsVerified ? "Verified" : "ReadOnly",
                    p.HasDualFans ? "Yes" : "No ",
                    p.DisplayName));
                if (!string.IsNullOrEmpty(p.ChipsetNotes))
                {
                    sb.AppendLine(string.Format("    Notes: {0}", p.ChipsetNotes));
                }
            }
            sb.AppendLine("----------------------------------------------------------------------");
            sb.AppendLine("Probed Super I/O Chip ID Prefixes (LPC 0x2E / 0x4E):");
            sb.AppendLine("  ITE     : 0x86xx, 0x87xx, 0x55xx");
            sb.AppendLine("  Nuvoton : 0xC3xx, 0xC5xx, 0xC732, 0xC8xx, 0xC9xx, 0xD121, 0xD352, 0xD4xx, 0xD592, 0xD8xx, 0xB473, 0xB571");
            return sb.ToString();
        }

        private static string EscapeJson(string s)
        {
            return SimpleJson.Escape(s);
        }

        private static bool IsMeaningfulDmiToken(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string t = value.Trim();
            return !t.Equals("Unknown", StringComparison.OrdinalIgnoreCase)
                && !t.Equals("Default string", StringComparison.OrdinalIgnoreCase)
                && !t.Equals("To be filled by O.E.M.", StringComparison.OrdinalIgnoreCase);
        }

        public bool HasValidRegisterMap()
        {
            return EcBaseAddress >= NativeInpOut.MIN_SAFE_PHYSICAL_ADDR
                && EcSize > 0
                && EcSize <= 0x10000
                && RegCpuTemp != 0
                && RegFan1Ctrl != 0
                && HasValidChannelMappings();
        }

        /// <summary>
        /// Validates that no two fan channels map to the same physical Super I/O channel,
        /// duplicate non-zero EC PWM control register, or invalid Super I/O channel number.
        /// Prevents conflicting dual-write hazards on community JSON profiles.
        /// </summary>
        public bool HasValidChannelMappings()
        {
            if (FanChannels == null || FanChannels.Length == 0)
            {
                // Legacy 2-fan EC register map: reject duplicate non-zero Fan1/Fan2 control registers
                if (!UsesSuperIoControl && HasDualFans && RegFan1Ctrl != 0 && RegFan2Ctrl != 0 && RegFan1Ctrl == RegFan2Ctrl)
                    return false;
                return true;
            }

            HashSet<int> usedSioChannels = new HashSet<int>();
            HashSet<byte> usedEcCtrlRegs = new HashSet<byte>();
            for (int i = 0; i < FanChannels.Length; i++)
            {
                FanChannelDescriptor ch = FanChannels[i];
                if (ch == null) continue;
                if (ch.SuperIoChannel < 0 || ch.SuperIoChannel > 16) return false;
                if (ch.SuperIoChannel > 0 && !usedSioChannels.Add(ch.SuperIoChannel))
                    return false;
                if (!UsesSuperIoControl && ch.SuperIoChannel == 0 && ch.EcCtrlReg != 0 && !usedEcCtrlRegs.Add(ch.EcCtrlReg))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Builds a human-readable register &amp; channel permission summary shown to the user
        /// before authorizing a Tier 3 community or scanned hardware profile.
        /// </summary>
        public string BuildPermissionSummary()
        {
            FanChannelDescriptor[] chs = GetEffectiveFanChannels();
            int writableCount = 0;
            int tachCount = 0;
            int pwmOnlyCount = 0;
            List<string> writeTargets = new List<string>();
            for (int i = 0; i < chs.Length; i++)
            {
                FanChannelDescriptor c = chs[i];
                if (c == null) continue;
                if (c.HasTachometer) tachCount++;
                else pwmOnlyCount++;
                if (c.IsWritable)
                {
                    writableCount++;
                    string target = c.SuperIoChannel > 0
                        ? string.Format(CultureInfo.InvariantCulture, "{0}=SIO Ch{1}", c.Label, c.SuperIoChannel)
                        : string.Format(CultureInfo.InvariantCulture, "{0}=EC 0x{1:X2}", c.Label, c.EcCtrlReg);
                    writeTargets.Add(target);
                }
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture, "• Controller Path: {0}\n",
                UsesSuperIoControl
                    ? "Standard Super I/O (ITE IT86xx/IT87xx / Nuvoton NCT668x/NCT679x PWM registers)"
                    : string.Format(CultureInfo.InvariantCulture, "Embedded Controller (EC @ 0x{0:X8}, Mode=0x{1:X2})", EcBaseAddress, RegModeCmd));
            sb.AppendFormat(CultureInfo.InvariantCulture, "• PWM Register Writes: {0} channel(s){1}\n",
                writableCount,
                writeTargets.Count > 0 ? " [" + string.Join(", ", writeTargets.ToArray()) + "]" : "");
            sb.AppendFormat(CultureInfo.InvariantCulture, "• Tachometer Monitoring: {0} channel(s){1}\n",
                tachCount,
                pwmOnlyCount > 0 ? string.Format(CultureInfo.InvariantCulture, " (+{0} PWM-only, no RPM feedback)", pwmOnlyCount) : "");
            sb.Append("• Safety Guards: 90°C emergency 100% override, watchdog failsafe & BIOS Auto restore on exit");
            return sb.ToString();
        }

        public static bool IsValidBoundPatternToken(string value, int minLength = 4)
        {
            if (!IsMeaningfulDmiToken(value)) return false;
            return value.Trim().Length >= minLength;
        }

        public bool MatchesDmi(string productName, string baseBoard, string manufacturer = null)
        {
            return MatchesDmi(productName, baseBoard, manufacturer, null);
        }

        public bool MatchesDmi(string productName, string baseBoard, string manufacturer, string biosVersion)
        {
            bool hasProd = IsMeaningfulDmiToken(BoundProductName);
            bool hasBoard = IsMeaningfulDmiToken(BoundBaseBoard);
            bool hasBoardContains = !string.IsNullOrWhiteSpace(BoundBaseBoardContains);
            bool hasBiosPrefix = !string.IsNullOrWhiteSpace(BoundBiosVersionPrefix);
            bool hasMfg = IsMeaningfulDmiToken(BoundManufacturer);

            // Fail-closed: reject overly short or placeholder substring/prefix matchers
            if (hasBoardContains && !IsValidBoundPatternToken(BoundBaseBoardContains, 4))
                return false;
            if (hasBiosPrefix && !IsValidBoundPatternToken(BoundBiosVersionPrefix, 4))
                return false;

            // Fail-closed: Unbound custom profiles must never auto-match arbitrary hardware
            if (!hasProd && !hasBoard && !hasBoardContains && !hasBiosPrefix && !hasMfg)
                return false;

            int matchedFields = 0;

            if (hasProd)
            {
                if (string.IsNullOrWhiteSpace(productName) ||
                    !BoundProductName.Trim().Equals(productName.Trim(), StringComparison.OrdinalIgnoreCase))
                    return false;
                matchedFields++;
            }

            if (hasBoard)
            {
                if (string.IsNullOrWhiteSpace(baseBoard) ||
                    !BoundBaseBoard.Trim().Equals(baseBoard.Trim(), StringComparison.OrdinalIgnoreCase))
                    return false;
                matchedFields++;
            }

            if (hasBoardContains)
            {
                if (string.IsNullOrWhiteSpace(baseBoard) ||
                    baseBoard.Trim().IndexOf(BoundBaseBoardContains.Trim(), StringComparison.OrdinalIgnoreCase) < 0)
                    return false;
                matchedFields++;
            }

            if (hasBiosPrefix)
            {
                if (string.IsNullOrWhiteSpace(biosVersion) ||
                    !biosVersion.Trim().StartsWith(BoundBiosVersionPrefix.Trim(), StringComparison.OrdinalIgnoreCase))
                    return false;
                matchedFields++;
            }

            if (hasMfg)
            {
                if (manufacturer != null)
                {
                    if (string.IsNullOrWhiteSpace(manufacturer) ||
                        !BoundManufacturer.Trim().Equals(manufacturer.Trim(), StringComparison.OrdinalIgnoreCase))
                        return false;
                    matchedFields++;
                }
                else if (!hasProd && !hasBoard && !hasBoardContains && !hasBiosPrefix)
                {
                    return false;
                }
            }

            return matchedFields > 0;
        }

        public const int PROFILE_JSON_SCHEMA_VERSION = 1;

        private static readonly HashSet<string> ProfileJsonAllowedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "schemaVersion", "id", "displayName", "chipsetNotes",
            "ecBaseAddress", "ecSize",
            "regModeStatus", "regModeCmd", "regFan1Ctrl", "regFan2Ctrl",
            "regFan1Hi", "regFan1Lo", "regFan2Hi", "regFan2Lo",
            "regFan3Ctrl", "regFan3Hi", "regFan3Lo",
            "regFan4Ctrl", "regFan4Hi", "regFan4Lo",
            "regCpuTemp", "regGpuTemp", "regVrmTemp", "regAmbientTemp", "regDdrTemp", "regDcVoltsAdc",
            "hasDualFans", "usesSuperIoControl", "fanCount",
            "sioFan1Channel", "sioFan2Channel", "sioFan3Channel", "sioFan4Channel",
            "fan3Label", "fan4Label", "fan3HasTachometer", "fan4HasTachometer",
            "isReadOnly", "isVerified",
            "boundManufacturer", "boundProductName", "boundBaseBoard",
            "boundBaseBoardContains", "boundBiosVersionPrefix"
        };

        /// <summary>
        /// Strict versioned JSON deserializer for custom/external hardware profiles.
        /// Rejects malformed JSON, nested objects/arrays, unknown keys, and unsupported schema versions loudly.
        /// </summary>
        public static DeviceProfile FromJsonStrict(string json, out string error)
        {
            error = null;
            Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!SimpleJson.ParseFlatObjectStrict(json, fields, ProfileJsonAllowedKeys, out error, stringsOnly: false))
                return null;
            if (fields.Count == 0)
            {
                error = "Profile JSON object has no properties.";
                return null;
            }
            string schemaVal;
            if (fields.TryGetValue("schemaVersion", out schemaVal))
            {
                int schemaNum;
                if (!int.TryParse(schemaVal, NumberStyles.Integer, CultureInfo.InvariantCulture, out schemaNum) ||
                    schemaNum < 1 || schemaNum > PROFILE_JSON_SCHEMA_VERSION)
                {
                    error = "Unsupported profile schemaVersion '" + schemaVal + "' (supported: 1).";
                    return null;
                }
            }
            return BuildProfileFromFields(fields);
        }

        public static DeviceProfile FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            if (json.IndexOf('{') < 0 || json.IndexOf('}') < 0) return null;

            Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string strictErr;
            if (SimpleJson.ParseFlatObjectStrict(json, fields, ProfileJsonAllowedKeys, out strictErr, stringsOnly: false))
            {
                string schemaVal;
                if (fields.TryGetValue("schemaVersion", out schemaVal))
                {
                    int schemaNum;
                    if (!int.TryParse(schemaVal, NumberStyles.Integer, CultureInfo.InvariantCulture, out schemaNum) ||
                        schemaNum < 1 || schemaNum > PROFILE_JSON_SCHEMA_VERSION)
                    {
                        WatchdogSupervisor.LogWatchdogEvent("Rejected profile JSON with unsupported schemaVersion: " + schemaVal);
                        return null;
                    }
                }
                return fields.Count > 0 ? BuildProfileFromFields(fields) : null;
            }

            // Fail-closed: reject nested objects/arrays or unknown keys loudly instead of silently skipping
            if (!string.IsNullOrEmpty(strictErr) &&
                (strictErr.IndexOf("nested", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 strictErr.IndexOf("Unknown JSON key", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                WatchdogSupervisor.LogWatchdogEvent("Rejected invalid profile JSON: " + strictErr);
                return null;
            }

            fields.Clear();
            int parsedFieldCount = SimpleJson.ParseFlatObject(json, fields, stringsOnly: false);
            if (parsedFieldCount == 0) return null;
            return BuildProfileFromFields(fields);
        }

        private static DeviceProfile BuildProfileFromFields(Dictionary<string, string> fields)
        {
            DeviceProfile p = new DeviceProfile();
            p.Id = "custom-profile";
            p.DisplayName = "Custom Hardware Profile";
            // Fail-closed security boundary: external/JSON profiles NEVER self-assert verified write authority.
            // Identity & DMI matching are separated from hardware write authorization.
            p.TrustLevel = ProfileTrustLevel.CommunityExternal;
            p.IsReadOnly = true;
            p.IsVerified = false;
            p.BoundManufacturer = "";
            p.BoundProductName = "";
            p.BoundBaseBoard = "";
            p.BoundBaseBoardContains = "";
            p.BoundBiosVersionPrefix = "";

            int parsedFanCount = 0;
            int sioCh1 = 0, sioCh2 = 0, sioCh3 = 0, sioCh4 = 0;
            string fan3Label = null, fan4Label = null;
            bool fan3HasTach = true, fan4HasTach = true;

            foreach (KeyValuePair<string, string> kv in fields)
            {
                string key = kv.Key;
                string val = kv.Value ?? "";

                if (key.Equals("id", StringComparison.OrdinalIgnoreCase)) p.Id = val;
                else if (key.Equals("displayName", StringComparison.OrdinalIgnoreCase)) p.DisplayName = val;
                else if (key.Equals("chipsetNotes", StringComparison.OrdinalIgnoreCase)) p.ChipsetNotes = val;
                else if (key.Equals("ecBaseAddress", StringComparison.OrdinalIgnoreCase)) p.EcBaseAddress = ParseUlong(val, 0xFE0B0400UL);
                else if (key.Equals("ecSize", StringComparison.OrdinalIgnoreCase)) p.EcSize = (uint)ParseUlong(val, 0x100);
                else if (key.Equals("regModeStatus", StringComparison.OrdinalIgnoreCase)) p.RegModeStatus = ParseByte(val, 0x31);
                else if (key.Equals("regModeCmd", StringComparison.OrdinalIgnoreCase)) p.RegModeCmd = ParseByte(val, 0x32);
                else if (key.Equals("regFan1Ctrl", StringComparison.OrdinalIgnoreCase)) p.RegFan1Ctrl = ParseByte(val, 0x33);
                else if (key.Equals("regFan2Ctrl", StringComparison.OrdinalIgnoreCase)) p.RegFan2Ctrl = ParseByte(val, 0x00);
                else if (key.Equals("regFan1Hi", StringComparison.OrdinalIgnoreCase)) p.RegFan1Hi = ParseByte(val, 0x35);
                else if (key.Equals("regFan1Lo", StringComparison.OrdinalIgnoreCase)) p.RegFan1Lo = ParseByte(val, 0x36);
                else if (key.Equals("regFan2Hi", StringComparison.OrdinalIgnoreCase)) p.RegFan2Hi = ParseByte(val, 0x37);
                else if (key.Equals("regFan2Lo", StringComparison.OrdinalIgnoreCase)) p.RegFan2Lo = ParseByte(val, 0x38);
                else if (key.Equals("regFan3Ctrl", StringComparison.OrdinalIgnoreCase)) p.RegFan3Ctrl = ParseByte(val, 0x00);
                else if (key.Equals("regFan3Hi", StringComparison.OrdinalIgnoreCase)) p.RegFan3Hi = ParseByte(val, 0x00);
                else if (key.Equals("regFan3Lo", StringComparison.OrdinalIgnoreCase)) p.RegFan3Lo = ParseByte(val, 0x00);
                else if (key.Equals("regFan4Ctrl", StringComparison.OrdinalIgnoreCase)) p.RegFan4Ctrl = ParseByte(val, 0x00);
                else if (key.Equals("regFan4Hi", StringComparison.OrdinalIgnoreCase)) p.RegFan4Hi = ParseByte(val, 0x00);
                else if (key.Equals("regFan4Lo", StringComparison.OrdinalIgnoreCase)) p.RegFan4Lo = ParseByte(val, 0x00);
                else if (key.Equals("regCpuTemp", StringComparison.OrdinalIgnoreCase)) p.RegCpuTemp = ParseByte(val, 0x70);
                else if (key.Equals("regGpuTemp", StringComparison.OrdinalIgnoreCase)) p.RegGpuTemp = ParseByte(val, 0x71);
                else if (key.Equals("regVrmTemp", StringComparison.OrdinalIgnoreCase)) p.RegVrmTemp = ParseByte(val, 0x00);
                else if (key.Equals("regAmbientTemp", StringComparison.OrdinalIgnoreCase)) p.RegAmbientTemp = ParseByte(val, 0x00);
                else if (key.Equals("regDdrTemp", StringComparison.OrdinalIgnoreCase)) p.RegDdrTemp = ParseByte(val, 0x00);
                else if (key.Equals("regDcVoltsAdc", StringComparison.OrdinalIgnoreCase)) p.RegDcVoltsAdc = ParseByte(val, 0x00);
                else if (key.Equals("hasDualFans", StringComparison.OrdinalIgnoreCase)) p.HasDualFans = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                else if (key.Equals("usesSuperIoControl", StringComparison.OrdinalIgnoreCase)) p.UsesSuperIoControl = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                else if (key.Equals("fanCount", StringComparison.OrdinalIgnoreCase)) int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedFanCount);
                else if (key.Equals("sioFan1Channel", StringComparison.OrdinalIgnoreCase)) int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out sioCh1);
                else if (key.Equals("sioFan2Channel", StringComparison.OrdinalIgnoreCase)) int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out sioCh2);
                else if (key.Equals("sioFan3Channel", StringComparison.OrdinalIgnoreCase)) int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out sioCh3);
                else if (key.Equals("sioFan4Channel", StringComparison.OrdinalIgnoreCase)) int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out sioCh4);
                else if (key.Equals("fan3Label", StringComparison.OrdinalIgnoreCase)) fan3Label = val;
                else if (key.Equals("fan4Label", StringComparison.OrdinalIgnoreCase)) fan4Label = val;
                else if (key.Equals("fan3HasTachometer", StringComparison.OrdinalIgnoreCase)) fan3HasTach = !val.Equals("false", StringComparison.OrdinalIgnoreCase);
                else if (key.Equals("fan4HasTachometer", StringComparison.OrdinalIgnoreCase)) fan4HasTach = !val.Equals("false", StringComparison.OrdinalIgnoreCase);
                else if (key.Equals("boundManufacturer", StringComparison.OrdinalIgnoreCase)) p.BoundManufacturer = val;
                else if (key.Equals("boundProductName", StringComparison.OrdinalIgnoreCase)) p.BoundProductName = val;
                else if (key.Equals("boundBaseBoard", StringComparison.OrdinalIgnoreCase)) p.BoundBaseBoard = val;
                else if (key.Equals("boundBaseBoardContains", StringComparison.OrdinalIgnoreCase)) p.BoundBaseBoardContains = val;
                else if (key.Equals("boundBiosVersionPrefix", StringComparison.OrdinalIgnoreCase)) p.BoundBiosVersionPrefix = val;
                // Intentionally ignore JSON "isReadOnly" and "isVerified": external JSON cannot grant itself write access.
            }

            if (parsedFanCount >= 3 || sioCh1 > 0 || sioCh2 > 0 || sioCh3 > 0 || sioCh4 > 0 || p.RegFan3Ctrl != 0 || p.RegFan4Ctrl != 0)
            {
                int total = Math.Max(parsedFanCount, p.RegFan4Ctrl != 0 || sioCh4 > 0 ? 4 : (p.RegFan3Ctrl != 0 || sioCh3 > 0 ? 3 : (p.HasDualFans ? 2 : 1)));
                total = Math.Max(1, Math.Min(4, total));
                p.HasDualFans = (total >= 2);
                List<FanChannelDescriptor> chs = new List<FanChannelDescriptor>(total);
                chs.Add(new FanChannelDescriptor
                {
                    FanId = 1, Label = "APU FAN", Role = FanChannelRole.Apu, ThermalSource = FanThermalSource.CpuGpu,
                    HasTachometer = true, IsWritable = true, SuperIoChannel = sioCh1,
                    EcCtrlReg = p.RegFan1Ctrl, EcTachHi = p.RegFan1Hi, EcTachLo = p.RegFan1Lo
                });
                if (total >= 2)
                {
                    chs.Add(new FanChannelDescriptor
                    {
                        FanId = 2, Label = "SYS FAN", Role = FanChannelRole.System, ThermalSource = FanThermalSource.RamAndNvme,
                        HasTachometer = true, IsWritable = true, SuperIoChannel = sioCh2,
                        EcCtrlReg = p.RegFan2Ctrl, EcTachHi = p.RegFan2Hi, EcTachLo = p.RegFan2Lo
                    });
                }
                if (total >= 3)
                {
                    chs.Add(new FanChannelDescriptor
                    {
                        FanId = 3, Label = !string.IsNullOrEmpty(fan3Label) ? fan3Label : "HDD BAY",
                        Role = FanChannelRole.HddBay, ThermalSource = FanThermalSource.StorageMax,
                        HasTachometer = fan3HasTach, IsWritable = true, SuperIoChannel = sioCh3,
                        EcCtrlReg = p.RegFan3Ctrl, EcTachHi = p.RegFan3Hi, EcTachLo = p.RegFan3Lo
                    });
                }
                if (total >= 4)
                {
                    chs.Add(new FanChannelDescriptor
                    {
                        FanId = 4, Label = !string.IsNullOrEmpty(fan4Label) ? fan4Label : "PCIe FAN",
                        Role = FanChannelRole.Pcie, ThermalSource = FanThermalSource.ChassisAmbient,
                        HasTachometer = fan4HasTach, IsWritable = true, SuperIoChannel = sioCh4,
                        EcCtrlReg = p.RegFan4Ctrl, EcTachHi = p.RegFan4Hi, EcTachLo = p.RegFan4Lo
                    });
                }
                p.FanChannels = chs.ToArray();
            }

            p.FreezeCapabilities();
            return p;
        }

        private static byte ParseByte(string s, byte def)
        {
            if (string.IsNullOrEmpty(s)) return def;
            s = s.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                byte b;
                if (byte.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b))
                    return b;
            }
            else
            {
                byte b;
                if (byte.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out b))
                    return b;
            }
            return def;
        }

        private static ulong ParseUlong(string s, ulong def)
        {
            if (string.IsNullOrEmpty(s)) return def;
            s = s.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                ulong u;
                if (ulong.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out u))
                    return u;
            }
            else
            {
                ulong u;
                if (ulong.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out u))
                    return u;
            }
            return def;
        }

        public static void SaveCustomProfile(DeviceProfile prof, string path = null)
        {
            if (prof == null) return;
            string targetPath = path ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, CUSTOM_PROFILE_FILENAME);
            File.WriteAllText(targetPath, prof.ToJson(), Encoding.UTF8);
            CustomProfile = prof;
        }

        public static DeviceProfile LoadCustomProfile(string path = null)
        {
            try
            {
                string targetPath = path ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, CUSTOM_PROFILE_FILENAME);
                if (File.Exists(targetPath))
                {
                    string json = File.ReadAllText(targetPath, Encoding.UTF8);
                    DeviceProfile p = FromJson(json);
                    if (p != null)
                    {
                        CustomProfile = p;
                        return p;
                    }
                }
            }
            catch { }
            return null;
        }

        public static DeviceProfile CreateFromDiffReport(EcDiffReport report, SystemHardwareInfo sysInfo)
        {
            DeviceProfile p = new DeviceProfile();
            string prodName = (sysInfo != null && !string.IsNullOrEmpty(sysInfo.ProductName) && !sysInfo.ProductName.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
                ? sysInfo.ProductName : "Custom Mini PC";
            string board = (sysInfo != null && !string.IsNullOrEmpty(sysInfo.BaseBoard) && !sysInfo.BaseBoard.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
                ? sysInfo.BaseBoard : "Discovered Board";

            p.Id = "custom-profile";
            p.DisplayName = string.Format("Custom: {0} ({1})", prodName, board);
            p.ChipsetNotes = "Auto-generated from EC Differential Telemetry Scanner on " + DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            p.BoundManufacturer = (sysInfo != null && IsMeaningfulDmiToken(sysInfo.Manufacturer)) ? sysInfo.Manufacturer.Trim() : "";
            p.BoundProductName = (sysInfo != null && IsMeaningfulDmiToken(sysInfo.ProductName)) ? sysInfo.ProductName.Trim() : "";
            p.BoundBaseBoard = (sysInfo != null && IsMeaningfulDmiToken(sysInfo.BaseBoard)) ? sysInfo.BaseBoard.Trim() : "";
            // User-created differential-scan profiles start strictly read-only until verified and promoted into BuiltInVerified.
            p.TrustLevel = ProfileTrustLevel.UserCreated;
            p.IsReadOnly = true;
            p.IsVerified = false;

            // Default fallback registers
            p.RegCpuTemp = 0x70;
            p.RegGpuTemp = 0x71;
            p.RegFan1Ctrl = 0x33;
            p.RegFan2Ctrl = 0x00;
            p.RegFan1Hi = 0x35;
            p.RegFan1Lo = 0x36;
            p.RegFan2Hi = 0x00;
            p.RegFan2Lo = 0x00;
            p.HasDualFans = false;

            if (report != null)
            {
                if (report.ThermalCandidates.Count > 0)
                {
                    p.RegCpuTemp = report.ThermalCandidates[0].Register;
                    if (report.ThermalCandidates.Count > 1)
                    {
                        p.RegGpuTemp = report.ThermalCandidates[1].Register;
                    }
                    foreach (var tc in report.ThermalCandidates)
                    {
                        if (tc.Register >= 0x72 && tc.Register <= 0x73 && p.RegVrmTemp == 0x00)
                            p.RegVrmTemp = tc.Register;
                        else if (tc.Register == 0x74 && p.RegAmbientTemp == 0x00)
                            p.RegAmbientTemp = tc.Register;
                        else if (tc.Register == 0x75 && p.RegDdrTemp == 0x00)
                            p.RegDdrTemp = tc.Register;
                    }
                }

                if (report.FanPwmCandidates.Count > 0)
                {
                    p.RegFan1Ctrl = report.FanPwmCandidates[0].Register;
                    if (report.FanPwmCandidates.Count > 1)
                    {
                        p.RegFan2Ctrl = report.FanPwmCandidates[1].Register;
                        p.HasDualFans = true;
                    }
                }

                if (report.TachometerCandidates.Count > 0)
                {
                    byte rHi = report.TachometerCandidates[0].Register;
                    p.RegFan1Hi = rHi;
                    p.RegFan1Lo = (byte)(rHi + 1);

                    for (int i = 1; i < report.TachometerCandidates.Count; i++)
                    {
                        byte cand = report.TachometerCandidates[i].Register;
                        if (cand != rHi && cand != rHi + 1)
                        {
                            p.RegFan2Hi = cand;
                            p.RegFan2Lo = (byte)(cand + 1);
                            p.HasDualFans = true;
                            break;
                        }
                    }
                }

                if (report.VoltageCandidates.Count > 0)
                {
                    p.RegDcVoltsAdc = report.VoltageCandidates[0].Register;
                }
            }

            p.FreezeCapabilities();
            return p;
        }
    }

    public class SystemHardwareInfo
    {
        public string Manufacturer = "Unknown";
        public string ProductName = "Unknown";
        public string BaseBoard = "Unknown";
        public string BiosVersion = "Unknown";
        public string CpuName = "AMD Ryzen APU";
        public DeviceProfile MatchedProfile = DeviceProfile.FindProfile("unknown-safe");

        public static SystemHardwareInfo Detect()
        {
            SystemHardwareInfo info = new SystemHardwareInfo();
            try
            {
                using (RegistryKey biosKey = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"))
                {
                    if (biosKey != null)
                    {
                        info.Manufacturer = ReadRegStr(biosKey, "SystemManufacturer", info.Manufacturer);
                        info.ProductName  = ReadRegStr(biosKey, "SystemProductName", info.ProductName);
                        info.BaseBoard    = ReadRegStr(biosKey, "BaseBoardProduct", info.BaseBoard);
                        info.BiosVersion  = ReadRegStr(biosKey, "BIOSVersion", info.BiosVersion);
                    }
                }
            }
            catch { }

            try
            {
                using (RegistryKey cpuKey = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    if (cpuKey != null)
                    {
                        info.CpuName = ReadRegStr(cpuKey, "ProcessorNameString", info.CpuName);
                    }
                }
            }
            catch { }

            info.MatchedProfile = MatchProfile(info.ProductName, info.BaseBoard, info.CpuName, info.Manufacturer, info.BiosVersion);

            return info;
        }

        public static DeviceProfile MatchProfile(string productName, string baseBoard, string cpuName)
        {
            return MatchProfile(productName, baseBoard, cpuName, null, null);
        }

        public static DeviceProfile MatchProfile(string productName, string baseBoard, string cpuName, string manufacturer)
        {
            return MatchProfile(productName, baseBoard, cpuName, manufacturer, null);
        }

        public static DeviceProfile MatchProfile(string productName, string baseBoard, string cpuName, string manufacturer, string biosVersion)
        {
            string combined = ((manufacturer ?? "") + " " + (productName ?? "") + " " + (baseBoard ?? "") + " " + (cpuName ?? "")).ToUpperInvariant();
            string prodUpper = (productName ?? "").Trim().ToUpperInvariant();
            string mfgUpper = (manufacturer ?? "").Trim().ToUpperInvariant();

            // Verified KTHIN K8 / Recoreqich K8 (ITE IT5570E EC v1.09 @ ACPI 0x62/0x66: 0x31..0x38, 0x70 verified).
            // Strict exact-SKU allowlist so hypothetical unverified variants ("K8 Pro", "K8 Plus", "KTHIN K8S")
            // fall through to the RECOREQICH/KTHIN fail-closed blocklist below.
            bool isExactK8Product = prodUpper == "K8" || prodUpper == "KTHIN K8" || prodUpper == "KTHIN_K8" || prodUpper == "RECOREQICH K8";
            bool isVerifiedRecoreqichK8 =
                (mfgUpper.Contains("RECOREQICH") && isExactK8Product)
                || (mfgUpper.Contains("KTHIN") && isExactK8Product)
                || prodUpper == "KTHIN K8"
                || prodUpper == "KTHIN_K8"
                || prodUpper == "RECOREQICH K8";
            if (isVerifiedRecoreqichK8)
                return DeviceProfile.FindProfile("recoreqich-k8");

            // Safety blocklist ALWAYS takes precedence before any custom profile lookup for unverified variants
            if (combined.Contains("RECOREQICH") || combined.Contains("KTHIN") || combined.Contains("HX PRO 370"))
                return DeviceProfile.FindProfile("unknown-safe");

            if (DeviceProfile.CustomProfile == null)
            {
                DeviceProfile.LoadCustomProfile();
            }
            if (DeviceProfile.CustomProfile != null
                && DeviceProfile.CustomProfile.HasValidRegisterMap()
                && DeviceProfile.CustomProfile.MatchesDmi(productName, baseBoard, manufacturer, biosVersion))
            {
                return DeviceProfile.CustomProfile;
            }
            DeviceProfile extMatch = ExternalProfileRegistry.MatchExternalProfile(productName, baseBoard, manufacturer, biosVersion);
            if (extMatch != null)
            {
                return extMatch;
            }
            if (combined.Contains("TS-12C"))
                return DeviceProfile.FindProfile("topc-ts12c");
            if (combined.Contains("EVO-X1") || combined.Contains("EVO_X1"))
                return DeviceProfile.FindProfile("gmktec-evox1");
            if (combined.Contains("ADREAMER") || combined.Contains("ARIESBOX") || combined.Contains("PB07"))
                return DeviceProfile.FindProfile("adreamer-ariesbox10");

            // Exact GMKtec product-name matchers MUST precede fuzzy CPU-number fallbacks:
            // GMKtec NucBox K12 ships with both Ryzen 7 H 255 and Ryzen 7 8845HS — matching "8845"
            // first would wrongly demote verified K12 8845HS units to read-only K8 Plus.
            if (combined.Contains("NUCBOX K12") || combined.Contains("NUCBOX_K12")
                || (combined.Contains("GMKTEC") && combined.Contains("K12")))
                return DeviceProfile.FindProfile("gmktec-k12");
            if (combined.Contains("NUCBOX K11") || combined.Contains("NUCBOX_K11")
                || (combined.Contains("GMKTEC") && combined.Contains("K11")))
                return DeviceProfile.FindProfile("gmktec-k11");
            if (combined.Contains("NUCBOX K8") || combined.Contains("NUCBOX_K8")
                || combined.Contains("K8 PLUS") || combined.Contains("K8_PLUS")
                || (combined.Contains("GMKTEC") && combined.Contains("K8")))
                return DeviceProfile.FindProfile("gmktec-k8plus");

            // Fuzzy GMKtec CPU-number fallbacks (only when SMBIOS product/board strings omit the model name)
            if (combined.Contains("GMKTEC"))
            {
                if (combined.Contains("H 255") || combined.Contains("H255"))
                    return DeviceProfile.FindProfile("gmktec-k12");
                if (combined.Contains("8945"))
                    return DeviceProfile.FindProfile("gmktec-k11");
                if (combined.Contains("8845"))
                    return DeviceProfile.FindProfile("gmktec-k8plus");
            }
            return DeviceProfile.FindProfile("unknown-safe");
        }

        private static string ReadRegStr(RegistryKey key, string valueName, string fallback)
        {
            object val = key.GetValue(valueName);
            if (val is string)
            {
                string s = ((string)val).Trim();
                if (!string.IsNullOrEmpty(s)) return s;
            }
            else if (val is string[])
            {
                string[] arr = (string[])val;
                if (arr.Length > 0 && !string.IsNullOrEmpty(arr[0])) return arr[0].Trim();
            }
            return fallback;
        }

        public string GetCompactSummary()
        {
            string prod = (ProductName ?? "").Replace("_", " ").Trim();
            if (string.IsNullOrEmpty(prod) || prod.Equals("Default string", StringComparison.OrdinalIgnoreCase) || prod.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
                prod = (BaseBoard ?? "").Replace("_", " ").Trim();

            string shortCpu = CpuName
                .Replace("AMD ", "")
                .Replace("Processor", "")
                .Replace("with Radeon Vega Mobile Gfx", "")
                .Replace("with Radeon Graphics", "")
                .Replace("w/ Radeon Vega 10 Graphics", "")
                .Replace("w/ Radeon Vega 8 Graphics", "")
                .Replace("w/ Radeon 780M Graphics", "")
                .Replace("w/ Radeon 890M Graphics", "")
                .Replace("with Radeon Graphics", "")
                .Trim();

            while (shortCpu.Contains("  "))
                shortCpu = shortCpu.Replace("  ", " ");

            if (!string.IsNullOrEmpty(prod) && !prod.Equals("Default string", StringComparison.OrdinalIgnoreCase))
                return string.Format("{0} • {1}", prod, shortCpu);
            return shortCpu;
        }

        /// <summary>
        /// Identifies the AMD Ryzen mobile APU generation (Ryzen 3000 through Ryzen AI 300)
        /// for diagnostics, DDR4 vs DDR5 memory telemetry hints, and hardware profile reports.
        /// </summary>
        public static string DetectAmdMobileApuGeneration(string cpuName)
        {
            if (string.IsNullOrWhiteSpace(cpuName)) return "Unknown";
            string u = cpuName.ToUpperInvariant();
            if (!u.Contains("RYZEN") && !u.Contains("AMD")) return "Non-AMD";

            if (u.Contains("AI 9") || u.Contains("AI 7") || u.Contains("AI 5") || u.Contains("HX 370") || u.Contains("HX 375") || u.Contains("AI 365") || u.Contains("AI 350") || u.Contains("AI 340"))
                return "Ryzen AI 300 (Zen 5 Strix / Krackan • DDR5/LPDDR5X)";
            if (u.Contains("H 255") || u.Contains("H 260") || u.Contains("H 270") || u.Contains("8845") || u.Contains("8945") || u.Contains("8745") || u.Contains("8645") || u.Contains("8840"))
                return "Ryzen 8000 / 200 Series (Zen 4 Hawk Point • DDR5)";
            if (u.Contains("7940") || u.Contains("7840") || u.Contains("7640") || u.Contains("7735") || u.Contains("7730") || u.Contains("7535") || u.Contains("7430"))
                return "Ryzen 7000 Mobile (Zen 3+/Zen 4 Phoenix/Rembrandt-R)";
            if (u.Contains("6900") || u.Contains("6800") || u.Contains("6600"))
                return "Ryzen 6000 Mobile (Zen 3+ Rembrandt • DDR5)";
            if (u.Contains("5900") || u.Contains("5800") || u.Contains("5825") || u.Contains("5700") || u.Contains("5600") || u.Contains("5625") || u.Contains("5560") || u.Contains("5500") || u.Contains("5400") || u.Contains("5300"))
                return "Ryzen 5000 Mobile (Zen 2 Lucienne / Zen 3 Cezanne-Barcelo • DDR4)";
            if (u.Contains("4900") || u.Contains("4800") || u.Contains("4700") || u.Contains("4600") || u.Contains("4500") || u.Contains("4300"))
                return "Ryzen 4000 Mobile (Zen 2 Renoir • DDR4)";
            if (u.Contains("3750") || u.Contains("3700") || u.Contains("3550") || u.Contains("3500") || u.Contains("3450") || u.Contains("3350") || u.Contains("3250") || u.Contains("3200"))
                return "Ryzen 3000 Mobile (Zen+ Picasso • DDR4)";
            return "AMD Ryzen (Generic)";
        }

        public static string DescribeSuperIoChip(ushort chipId)
        {
            if (chipId == 0 || chipId == 0xFFFF) return "";
            if (chipId == 0x5570) return "ITE IT5570E";
            if ((chipId & 0xFF00) == 0x5500) return "ITE IT55xx EC";
            if (chipId == 0x8613) return "ITE IT8613E";
            if ((chipId & 0xFF00) == 0x8600) return "ITE IT86xx";
            if ((chipId & 0xFF00) == 0x8700) return "ITE IT87xx";
            if (chipId == 0xD592) return "Nuvoton NCT6687D";
            if (chipId == 0xD440 || chipId == 0xD441) return "Nuvoton NCT6686D";
            if (chipId == 0xC732) return "Nuvoton NCT6683D";
            if (chipId == 0xD42B) return "Nuvoton NCT6798D";
            if (chipId == 0xD802) return "Nuvoton NCT6799D";
            if (chipId == 0xD806) return "Nuvoton NCT6701D";
            byte hi = (byte)(chipId >> 8);
            if (chipId == 0xB473 || chipId == 0xB571
                || hi == 0xC3 || hi == 0xC5 || hi == 0xC8 || hi == 0xC9 || hi == 0xD1 || hi == 0xD3 || hi == 0xD4 || hi == 0xD8)
                return "Nuvoton NCT67xx";
            return "";
        }

        private static string EscapeJsonStr(string s)
        {
            return SimpleJson.Escape(s);
        }

        public string BuildProbeReportJson(HardwareBackend hw, DemoBackend demo, bool demoMode)
        {
            bool allowWrites = (MatchedProfile != null && MatchedProfile.AllowsActiveWriteControl && MatchedProfile.UsesSuperIoControl);
            bool s2eOk = false, s4eOk = false;
            ushort s2eChip = 0, s2eBase = 0, s4eChip = 0, s4eBase = 0;

            if (!demoMode)
            {
                try
                {
                    s2eOk = HardwareBackend.ProbeSuperIo(0x2E, out s2eChip, out s2eBase, allowWrites);
                    s4eOk = HardwareBackend.ProbeSuperIo(0x4E, out s4eChip, out s4eBase, allowWrites);
                    // Preserve active PawnIO LpcIO slot 0 BAR table if 0x2E matched and 0x4E probe reset the slot
                    if (s2eOk && !s4eOk && NativeInpOut.ActiveDriver == HardwareDriverEngine.PawnIO && PawnIoDriver.HasLpcModule)
                    {
                        ushort rChip, rBase;
                        HardwareBackend.ProbeSuperIo(0x2E, out rChip, out rBase, allowWrites);
                    }
                }
                catch { }
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"source\": \"kaiserc/MiniFanControl\",");
            sb.AppendLine(string.Format("  \"demoMode\": {0},", demoMode ? "true" : "false"));
            sb.AppendLine(string.Format("  \"manufacturer\": \"{0}\",", EscapeJsonStr(Manufacturer)));
            sb.AppendLine(string.Format("  \"productName\": \"{0}\",", EscapeJsonStr(ProductName)));
            sb.AppendLine(string.Format("  \"baseBoard\": \"{0}\",", EscapeJsonStr(BaseBoard)));
            sb.AppendLine(string.Format("  \"biosVersion\": \"{0}\",", EscapeJsonStr(BiosVersion)));
            sb.AppendLine(string.Format("  \"cpuName\": \"{0}\",", EscapeJsonStr(CpuName)));
            sb.AppendLine("  \"matchedProfile\": {");
            sb.AppendLine(string.Format("    \"id\": \"{0}\",", EscapeJsonStr(MatchedProfile != null ? MatchedProfile.Id : "unknown-safe")));
            sb.AppendLine(string.Format("    \"displayName\": \"{0}\",", EscapeJsonStr(MatchedProfile != null ? MatchedProfile.DisplayName : "")));
            sb.AppendLine(string.Format("    \"isVerified\": {0},", (MatchedProfile != null && MatchedProfile.IsVerified) ? "true" : "false"));
            sb.AppendLine(string.Format("    \"isReadOnly\": {0},", (MatchedProfile == null || MatchedProfile.IsReadOnly) ? "true" : "false"));
            sb.AppendLine(string.Format("    \"hasDualFans\": {0}", (MatchedProfile != null && MatchedProfile.HasDualFans) ? "true" : "false"));
            sb.AppendLine("  },");
            sb.AppendLine("  \"superIo\": {");
            sb.AppendLine("    \"port0x2E\": {");
            sb.AppendLine(string.Format("      \"detected\": {0},", (s2eOk || s2eChip != 0) ? "true" : "false"));
            sb.AppendLine(string.Format("      \"hwMonVerified\": {0},", s2eOk ? "true" : "false"));
            sb.AppendLine(string.Format("      \"chipId\": \"0x{0:X4}\",", s2eChip));
            sb.AppendLine(string.Format("      \"chipName\": \"{0}\",", EscapeJsonStr(DescribeSuperIoChip(s2eChip))));
            sb.AppendLine(string.Format("      \"hwBase\": \"0x{0:X4}\"", s2eBase));
            sb.AppendLine("    },");
            sb.AppendLine("    \"port0x4E\": {");
            sb.AppendLine(string.Format("      \"detected\": {0},", (s4eOk || s4eChip != 0) ? "true" : "false"));
            sb.AppendLine(string.Format("      \"hwMonVerified\": {0},", s4eOk ? "true" : "false"));
            sb.AppendLine(string.Format("      \"chipId\": \"0x{0:X4}\",", s4eChip));
            sb.AppendLine(string.Format("      \"chipName\": \"{0}\",", EscapeJsonStr(DescribeSuperIoChip(s4eChip))));
            sb.AppendLine(string.Format("      \"hwBase\": \"0x{0:X4}\"", s4eBase));
            sb.AppendLine("    }");
            sb.AppendLine("  }");
            sb.AppendLine("}");
            return sb.ToString();
        }

        public static bool HasEcSmartFanEntry(byte[] regs, int offset)
        {
            if (regs == null || offset < 0 || offset + 6 > regs.Length)
                return false;
            byte mode = regs[offset];
            byte offTemp = regs[offset + 1];
            byte startTemp = regs[offset + 2];
            byte fullTemp = regs[offset + 3];
            byte startPwm = regs[offset + 4];
            byte slope = regs[offset + 5];
            return mode <= 2
                && offTemp >= 20 && offTemp <= 80
                && startTemp >= offTemp && startTemp <= 90
                && fullTemp > startTemp && fullTemp <= 115
                && startPwm >= 1 && startPwm <= 100
                && slope >= 1 && slope <= 20;
        }

        public static string FormatEcSmartFanEntry(byte[] regs, int offset)
        {
            if (!HasEcSmartFanEntry(regs, offset))
                return "";
            byte mode = regs[offset];
            string modeLabel = mode == 0 ? "Auto" : (mode == 1 ? "Manual" : "Full");
            return string.Format("Mode={0} ({1}) | Off={2}°C | Start={3}°C | Full={4}°C | StartPWM={5}% | Slope={6}",
                mode, modeLabel, regs[offset + 1], regs[offset + 2], regs[offset + 3], regs[offset + 4], regs[offset + 5]);
        }

        public string BuildProbeReport(HardwareBackend hw, DemoBackend demo, bool demoMode)
        {
            StringBuilder diagSb = new StringBuilder();
            if (!demoMode && (hw == null || !hw.IsSimulatedMode))
            {
                diagSb.AppendLine("----------------------------------------------------------------------");
                diagSb.AppendLine("LOW-LEVEL LPC & ACPI PORT I/O DIAGNOSTICS:");
                try
                {
                    byte sc66 = HardwareBackend.ReadPortByte(0x66);
                    byte dt62 = HardwareBackend.ReadPortByte(0x62);
                    byte sc6E = HardwareBackend.ReadPortByte(0x6E);
                    byte dt6C = HardwareBackend.ReadPortByte(0x6C);
                    diagSb.AppendFormat("  ACPI EC Primary   (0x62/0x66) : Status=0x{0:X2}, Data=0x{1:X2}\r\n", sc66, dt62);
                    diagSb.AppendFormat("  ACPI EC Secondary (0x6C/0x6E) : Status=0x{0:X2}, Data=0x{1:X2}\r\n", sc6E, dt6C);

                    ushort s2eChip, s2eBase;
                    bool allowWrites = (MatchedProfile != null && MatchedProfile.AllowsActiveWriteControl && MatchedProfile.UsesSuperIoControl);
                    bool s2eOk = HardwareBackend.ProbeSuperIo(0x2E, out s2eChip, out s2eBase, allowWrites);
                    string s2eName = DescribeSuperIoChip(s2eChip);
                    string s2eStatus = s2eOk ? "FOUND" : (s2eChip != 0 ? "CHIP DETECTED (NO LDN4)" : "Not Detected");
                    diagSb.AppendFormat("  Super I/O Port 0x2E Probe     : {0} (Chip ID: 0x{1:X4}{2}, Base: 0x{3:X4})\r\n",
                        s2eStatus, s2eChip, string.IsNullOrEmpty(s2eName) ? "" : " [" + s2eName + "]", s2eBase);

                    ushort s4eChip, s4eBase;
                    bool s4eOk = HardwareBackend.ProbeSuperIo(0x4E, out s4eChip, out s4eBase, allowWrites);
                    if (s2eOk && !s4eOk && NativeInpOut.ActiveDriver == HardwareDriverEngine.PawnIO && PawnIoDriver.HasLpcModule)
                    {
                        ushort rChip, rBase;
                        HardwareBackend.ProbeSuperIo(0x2E, out rChip, out rBase, allowWrites);
                    }
                    string s4eName = DescribeSuperIoChip(s4eChip);
                    string s4eStatus = s4eOk ? "FOUND" : (s4eChip != 0 ? "CHIP DETECTED (NO LDN4)" : "Not Detected");
                    diagSb.AppendFormat("  Super I/O Port 0x4E Probe     : {0} (Chip ID: 0x{1:X4}{2}, Base: 0x{3:X4})\r\n",
                        s4eStatus, s4eChip, string.IsNullOrEmpty(s4eName) ? "" : " [" + s4eName + "]", s4eBase);
                }
                catch (Exception pEx)
                {
                    diagSb.AppendLine("  Port Probe Exception: " + pEx.Message);
                }
            }

            // Query hardware BEFORE writing the header so AccessMethodName and EcBusMutex diagnostics reflect live initialization
            FanStatus st = default(FanStatus);
            bool hasStatus = false;
            byte[] regs = null;
            string hwError = null;
            try
            {
                st = demoMode ? demo.GetStatus() : hw.GetStatus();
                hasStatus = true;
                if (!demoMode)
                {
                    regs = hw.ReadAllRegisters();
                }
            }
            catch (Exception ex)
            {
                hwError = ex.Message;
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("======================================================================");
            sb.AppendLine("  MINIFANCONTROL • RYZEN MINI-PC HARDWARE & EC PROBE REPORT");
            sb.AppendLine("======================================================================");
            sb.AppendLine("Timestamp        : " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("Manufacturer     : " + Manufacturer);
            sb.AppendLine("Product Name     : " + ProductName);
            sb.AppendLine("BaseBoard        : " + BaseBoard);
            sb.AppendLine("BIOS Version     : " + BiosVersion);
            sb.AppendLine("CPU / APU        : " + CpuName);
            sb.AppendLine("APU Generation   : " + DetectAmdMobileApuGeneration(CpuName));
            sb.AppendLine("Active Profile   : " + MatchedProfile.DisplayName);
            sb.AppendLine("Kernel Driver    : " + NativeInpOut.ActiveDriverName);
            sb.AppendLine("EC Communication : " + (hw != null ? hw.AccessMethodName : (demoMode ? "Simulation/Demo" : "ACPI EC Port I/O (0x62/0x66)")));
            sb.AppendLine("EC Physical Base : 0x" + MatchedProfile.EcBaseAddress.ToString("X8") + " (Size: 0x" + MatchedProfile.EcSize.ToString("X2") + ")");
            sb.AppendLine("EC Mutex Sync    : " + EcBusMutex.MutexNamespaceDiagnostic);
            if (!string.IsNullOrEmpty(SessionExitDiagnostics.LastUnexpectedExitSummary))
                sb.AppendLine("Prev Crash Diag  : " + SessionExitDiagnostics.LastUnexpectedExitSummary);
            if (!demoMode)
            {
                sb.Append(diagSb.ToString());
            }
            sb.AppendLine("----------------------------------------------------------------------");

            if (hasStatus)
            {
                sb.AppendLine("LIVE SENSOR & FAN READINGS:");
                sb.AppendLine(string.Format("  CPU Temperature (0x70) : {0} °C", st.CpuTemp));
                sb.AppendLine(string.Format("  iGPU Temperature (ADL) : {0} °C", st.GpuTemp));
                if (!string.IsNullOrEmpty(st.RadeonSoftwareVer))
                {
                    sb.AppendLine(string.Format("  Radeon Software Ver    : {0}", st.RadeonSoftwareVer));
                }
                sb.AppendLine(string.Format("  APU Power Usage        : {0} W", st.ApuPowerWatts));
                sb.AppendLine(string.Format("  Performance Mode (0x31): {0} (code={1})", st.Mode, st.ModeCode));
                sb.AppendLine(string.Format("  APU Fan (Fan 1, 0x35)  : {0} RPM | Ctrl(0x33)={1}% ({2})",
                    st.Fan1Rpm, st.Fan1Pct, st.Fan1Manual != 0 ? "Manual" : "Auto"));
                sb.AppendLine(string.Format("  Sys Fan (Fan 2, 0x37)  : {0} RPM | Ctrl(0x34)={1}% ({2})",
                    st.Fan2Rpm, st.Fan2Pct, st.Fan2Manual != 0 ? "Manual" : "Auto"));
                sb.AppendLine("----------------------------------------------------------------------");
            }

            if (hwError != null)
            {
                sb.AppendLine("ERROR READING EC HARDWARE: " + hwError);
            }
            else if (!demoMode && regs != null)
            {
                sb.AppendLine(string.Format("EC REGISTER HEX DUMP (0x00 - 0xFE via {0}):", hw != null ? hw.AccessMethodName : "EC"));
                sb.AppendLine("      00 01 02 03 04 05 06 07 08 09 0A 0B 0C 0D 0E 0F");
                sb.AppendLine("      -----------------------------------------------");
                for (int row = 0; row < 16; row++)
                {
                    sb.AppendFormat("0x{0:X1}0: ", row);
                    for (int col = 0; col < 16; col++)
                    {
                        int idx = row * 16 + col;
                        if (idx < regs.Length)
                            sb.AppendFormat("{0:X2} ", regs[idx]);
                        else
                            sb.Append("-- ");
                    }
                    sb.AppendLine();
                }
                sb.AppendLine("----------------------------------------------------------------------");
                sb.AppendLine("KEY REGISTER ANNOTATIONS (Active Profile Layout):");
                if (regs.Length >= 2 && regs[0x00] > 0 && regs[0x00] < 0xFF && regs[0x01] < 0xFF)
                {
                    sb.AppendFormat("  [0x00..01] EC Firmware : v{0}.{1:D2} (raw 0x{2:X2} 0x{3:X2})\r\n", regs[0x00], regs[0x01], regs[0x00], regs[0x01]);
                }
                sb.AppendFormat("  [0x{0:X2}] Mode Status : 0x{1:X2} (0=Balanced, 1=Performance, 2=Silent)\r\n", MatchedProfile.RegModeStatus, regs[MatchedProfile.RegModeStatus]);
                sb.AppendFormat("  [0x{0:X2}] Mode Cmd    : 0x{1:X2} (0x80=Balanced, 0x81=Performance, 0x82=Silent)\r\n", MatchedProfile.RegModeCmd, regs[MatchedProfile.RegModeCmd]);
                sb.AppendFormat("  [0x{0:X2}] Fan 1 Ctrl  : 0x{1:X2} (0x00=Auto, 0x80|pct=Manual)\r\n", MatchedProfile.RegFan1Ctrl, regs[MatchedProfile.RegFan1Ctrl]);
                sb.AppendFormat("  [0x{0:X2}] Fan 2 Ctrl  : 0x{1:X2} (0x00=Auto, 0x80|pct=Manual)\r\n", MatchedProfile.RegFan2Ctrl, regs[MatchedProfile.RegFan2Ctrl]);
                sb.AppendFormat("  [0x{0:X2}..{1:X2}] Fan1 RPM: 0x{2:X2}{3:X2} ({4} raw)\r\n", MatchedProfile.RegFan1Hi, MatchedProfile.RegFan1Lo, regs[MatchedProfile.RegFan1Hi], regs[MatchedProfile.RegFan1Lo], (regs[MatchedProfile.RegFan1Hi] << 8) | regs[MatchedProfile.RegFan1Lo]);
                sb.AppendFormat("  [0x{0:X2}..{1:X2}] Fan2 RPM: 0x{2:X2}{3:X2} ({4} raw)\r\n", MatchedProfile.RegFan2Hi, MatchedProfile.RegFan2Lo, regs[MatchedProfile.RegFan2Hi], regs[MatchedProfile.RegFan2Lo], (regs[MatchedProfile.RegFan2Hi] << 8) | regs[MatchedProfile.RegFan2Lo]);
                sb.AppendFormat("  [0x{0:X2}] CPU Temp    : 0x{1:X2} ({1} °C)\r\n", MatchedProfile.RegCpuTemp, regs[MatchedProfile.RegCpuTemp]);
                if (MatchedProfile.RegGpuTemp > 0)
                    sb.AppendFormat("  [0x{0:X2}] dGPU Temp   : 0x{1:X2} ({1} °C)\r\n", MatchedProfile.RegGpuTemp, regs[MatchedProfile.RegGpuTemp]);
                if (HasEcSmartFanEntry(regs, 0xA0))
                {
                    sb.AppendFormat("  [0xA0..A5] BIOS Fan 1 Smart Curve: {0}\r\n", FormatEcSmartFanEntry(regs, 0xA0));
                }
                if (HasEcSmartFanEntry(regs, 0xA6))
                {
                    sb.AppendFormat("  [0xA6..AB] BIOS Fan 2 Smart Curve: {0}\r\n", FormatEcSmartFanEntry(regs, 0xA6));
                }
                sb.AppendLine("----------------------------------------------------------------------");
                sb.Append(AnalyzeEcCandidates(regs));
            }
            else if (demoMode)
            {
                sb.AppendLine("NOTE: Application is currently in Simulation/Demo Mode.");
                sb.AppendLine("Uncheck Demo Mode to capture live physical EC registers.");
            }

            sb.AppendLine("======================================================================");
            return sb.ToString();
        }

        public static string AnalyzeEcCandidates(byte[] regs)
        {
            if (regs == null || regs.Length < 0x80)
                return "";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("AUTO-DISCOVERY & CANDIDATE REGISTER SCAN (FOR NEW MINI PCs):");

            int stdTemp = regs[0x70];
            int stdF1 = (regs[0x35] << 8) | regs[0x36];
            int stdF2 = (regs[0x37] << 8) | regs[0x38];
            byte stdMode = regs[0x31];

            bool stdTempValid = (stdTemp >= 25 && stdTemp <= 105);
            bool stdModeValid = (stdMode <= 2);
            bool stdTachActive = (stdF1 >= 300 && stdF1 <= 5000) || stdF1 == 8000
                              || (stdF2 >= 300 && stdF2 <= 5000) || stdF2 == 8000;

            if (stdTempValid && stdModeValid && stdTachActive)
            {
                sb.AppendLine("  [OK] Standard GMKtec / ITE IT5570E layout (0x31..0x38, 0x70) is VALID on this PC!");
            }
            else if (stdTempValid && stdModeValid && stdF1 == 0 && stdF2 == 0)
            {
                sb.AppendLine("  [~] Partial ITE IT5570E layout: CPU temp (0x70) & mode (0x31) look valid, but fan tachometers (0x35..0x38) read 0 RPM.");
                sb.AppendLine("      Re-run probe or Tier 2 scan under sustained load (70°C+ with fans spinning) to verify fan registers.");
            }
            else
            {
                sb.AppendLine("  [!] Standard offsets (0x31..0x38, 0x70) look non-standard on this board.");
                sb.AppendLine("      Check the candidate registers below and add overrides to minifancontrol.cfg:");
            }

            bool hasSmartFan1 = HasEcSmartFanEntry(regs, 0xA0);
            bool hasSmartFan2 = HasEcSmartFanEntry(regs, 0xA6);
            if (hasSmartFan1 || hasSmartFan2)
            {
                List<string> sfSummary = new List<string>();
                if (hasSmartFan1) sfSummary.Add("Fan1 @ 0xA0..A5 (" + FormatEcSmartFanEntry(regs, 0xA0) + ")");
                if (hasSmartFan2) sfSummary.Add("Fan2 @ 0xA6..AB (" + FormatEcSmartFanEntry(regs, 0xA6) + ")");
                sb.AppendLine("  • BIOS Smart Fan Table (EC v2.02+)    : " + string.Join("; ", sfSummary.ToArray()));
            }

            List<string> tempCands = new List<string>();
            for (int r = 0x10; r < regs.Length; r++)
            {
                if (r >= 0x35 && r <= 0x38) continue;
                if (hasSmartFan1 && r >= 0xA0 && r <= 0xA5) continue;
                if (hasSmartFan2 && r >= 0xA6 && r <= 0xAB) continue;
                byte v = regs[r];
                if (v >= 28 && v <= 92)
                {
                    tempCands.Add(string.Format("0x{0:X2}={1}°C", r, v));
                }
            }
            sb.AppendLine("  • Candidate Temp Registers (28..92°C) : " + (tempCands.Count > 0 ? string.Join(", ", tempCands.ToArray()) : "None"));

            List<string> rpmCands = new List<string>();
            for (int r = 0x10; r < regs.Length - 1; r++)
            {
                // Skip isolated single-byte config/flag registers followed by 0x00 (e.g. 0x15=0x02, 0x16=0x00 -> false 512 RPM)
                if (regs[r] <= 0x03 && regs[r + 1] == 0x00) continue;
                int be = (regs[r] << 8) | regs[r + 1];
                if ((be >= 400 && be <= 4500) || be == 8000)
                {
                    rpmCands.Add(string.Format("0x{0:X2}..{1:X2}={2}{3}", r, r + 1, be, be == 8000 ? "(Idle)" : " RPM"));
                }
            }
            sb.AppendLine("  • Candidate 16-bit RPM Pairs (BE)     : " + (rpmCands.Count > 0 ? string.Join(", ", rpmCands.ToArray()) : "None"));
            sb.AppendLine("  • Custom Override Keys (minifancontrol.cfg):");
            sb.AppendLine("    RegModeStatus=0x31  RegModeCmd=0x32  RegFan1Ctrl=0x33  RegFan2Ctrl=0x34");
            sb.AppendLine("    RegFan1Hi=0x35      RegFan1Lo=0x36   RegFan2Hi=0x37    RegFan2Lo=0x38    RegCpuTemp=0x70");
            return sb.ToString();
        }
    }

}
