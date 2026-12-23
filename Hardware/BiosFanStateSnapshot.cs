using System;

namespace MiniFanControl
{
    /// <summary>
    /// Captures untouched motherboard BIOS fan registers ONCE before MiniFanControl's first PWM/mode write
    /// so Reset Auto and safe exit can faithfully restore a user's BIOS custom SmartGuardian curve (IT8613E)
    /// or initial EC thermal mode (Silent / Balanced / Performance) without clobbering BIOS defaults.
    /// </summary>
    public sealed class BiosFanStateSnapshot
    {
        public bool HasCapturedSuperIo { get; private set; }
        public bool HasSmartGuardianCurve { get; private set; }
        public byte SioReg15 { get; private set; }
        public byte SioReg16 { get; private set; }
        public byte SioReg17 { get; private set; }
        public byte SioReg63 { get; private set; }
        public byte SioReg6B { get; private set; }
        public byte SioReg73 { get; private set; }

        // Extended ITE IT86xx/IT87xx PWM channels Ch4..Ch6 (0x7F/0x7B, 0xA7/0xA3, 0xAF/0xAB)
        public bool HasCapturedExtendedSuperIo { get; private set; }
        public byte SioReg7F { get; private set; }
        public byte SioReg7B { get; private set; }
        public byte SioRegA7 { get; private set; }
        public byte SioRegA3 { get; private set; }
        public byte SioRegAF { get; private set; }
        public byte SioRegAB { get; private set; }

        public bool HasCapturedEcMode { get; private set; }
        public int InitialEcMode { get; private set; }

        public BiosFanStateSnapshot()
        {
            InitialEcMode = -1;
            SioReg7F = 0xFF;
            SioReg7B = 0xFF;
            SioRegA7 = 0xFF;
            SioRegA3 = 0xFF;
            SioRegAF = 0xFF;
            SioRegAB = 0xFF;
        }

        public void TryCaptureSuperIo(byte r15, byte r16, byte r17, byte r63, byte r6B, byte r73)
        {
            TryCaptureSuperIo(r15, r16, r17, r63, r6B, r73, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF);
        }

        public void TryCaptureSuperIo(
            byte r15, byte r16, byte r17, byte r63, byte r6B, byte r73,
            byte r7F, byte r7B, byte rA7, byte rA3, byte rAF, byte rAB)
        {
            if (HasCapturedSuperIo) return;

            // Reject bus-float reads (all 0xFF) so disconnected hardware never looks like SmartGuardian
            if (r15 == 0xFF && r16 == 0xFF && r17 == 0xFF
                && r7F == 0xFF && rA7 == 0xFF && rAF == 0xFF) return;

            SioReg15 = r15;
            SioReg16 = r16;
            SioReg17 = r17;
            SioReg63 = r63;
            SioReg6B = r6B;
            SioReg73 = r73;
            // Ch1..Ch3 govern primary SmartGuardian curve detection (preserves 2-fan board behavior
            // when unused Ch4..Ch6 default to 0x80/0xFF); Ch4..Ch6 are restored per-channel on demand.
            HasSmartGuardianCurve =
                (r15 != 0xFF && (r15 & 0x80) != 0) ||
                (r16 != 0xFF && (r16 & 0x80) != 0) ||
                (r17 != 0xFF && (r17 & 0x80) != 0);

            SioReg7F = r7F;
            SioReg7B = r7B;
            SioRegA7 = rA7;
            SioRegA3 = rA3;
            SioRegAF = rAF;
            SioRegAB = rAB;
            HasCapturedExtendedSuperIo = (r7F != 0xFF || r7B != 0xFF || rA7 != 0xFF || rA3 != 0xFF || rAF != 0xFF || rAB != 0xFF);
            HasCapturedSuperIo = true;
        }

        public bool TryGetCapturedChannel(int physicalChannel, out byte ctlVal, out byte extVal)
        {
            ctlVal = 0xFF;
            extVal = 0xFF;
            if (!HasCapturedSuperIo) return false;
            switch (physicalChannel)
            {
                case 1: ctlVal = SioReg15; extVal = SioReg63; return true;
                case 2: ctlVal = SioReg16; extVal = SioReg6B; return true;
                case 3: ctlVal = SioReg17; extVal = SioReg73; return true;
                case 4: ctlVal = SioReg7F; extVal = SioReg7B; return HasCapturedExtendedSuperIo && (ctlVal != 0xFF || extVal != 0xFF);
                case 5: ctlVal = SioRegA7; extVal = SioRegA3; return HasCapturedExtendedSuperIo && (ctlVal != 0xFF || extVal != 0xFF);
                case 6: ctlVal = SioRegAF; extVal = SioRegAB; return HasCapturedExtendedSuperIo && (ctlVal != 0xFF || extVal != 0xFF);
                default: return false;
            }
        }

        public void TryCaptureEcMode(byte modeStatus)
        {
            if (HasCapturedEcMode) return;
            if (modeStatus <= 2)
            {
                InitialEcMode = (int)modeStatus;
                HasCapturedEcMode = true;
            }
        }

        public byte ResolveEcRestoreModeCommand()
        {
            if (HasCapturedEcMode && InitialEcMode >= 0 && InitialEcMode <= 2)
                return HardwareBackend.EncodeModeCommand(InitialEcMode);
            return 0x80;
        }
    }
}
