using System;

namespace MiniFanControl
{
    /// <summary>
    /// Centralized, auditable thermal-protection, fan-regulation, and parser safety thresholds.
    /// Keeping every safety constant in a single static class makes audits, reviews, and tests deterministic.
    /// </summary>
    public static class SafetyPolicy
    {
        /// <summary>APU temperature (°C) that triggers mandatory 100% PWM emergency thermal override.</summary>
        public const int EmergencyTempTripC = 90;

        /// <summary>APU temperature (°C) required to release the emergency thermal override (15°C hysteresis).</summary>
        public const int EmergencyTempRecoverC = 75;

        /// <summary>Floating/uninitialized 7-bit thermistor sentinel (0x7F) rejected by the tripwire.</summary>
        public const int EmergencySensorRejectSentinel = 127;

        /// <summary>Minimum plausible sensor reading (°C); accepts cold rooms (~8-12°C) while rejecting 0/negative open-circuit noise.</summary>
        public const int MinValidSensorTempC = 5;

        /// <summary>Maximum plausible silicon/board sensor reading (°C).</summary>
        public const int MaxValidSensorTempC = 115;

        /// <summary>Maximum age (seconds) for reusing cached EC/Super I/O temperatures for display under mutex contention.</summary>
        public const double EcCacheDisplayMaxAgeSec = 5.0;

        /// <summary>Asymmetric cooldown hysteresis (°C down, 0°C up) preventing fan oscillation on noisy temps.</summary>
        public const int CooldownHysteresisC = 4;

        /// <summary>Minimum PWM percentage delta required to issue a new normal curve register write.</summary>
        public const int DutyChangeDeadbandPct = 2;

        /// <summary>Super I/O hardware duty drift threshold (%) triggering self-healing register correction (e.g. after S0ix dark wake).</summary>
        public const int SuperIoDutyDriftThresholdPct = 5;

        /// <summary>Maximum consecutive ACPI EC manual-bit drops re-asserted before backing off so firmware protection policies never enter a write tug-of-war.</summary>
        public const int EcManualDropMaxConsecutiveReasserts = 5;

        /// <summary>Cooldown duration after repeated consecutive ACPI EC manual-bit drops before resuming self-heal re-assertions.</summary>
        public static readonly TimeSpan EcManualDropBackoffCooldown = TimeSpan.FromSeconds(30);

        /// <summary>Consecutive hardware write verification failures before latching read-only failsafe and restoring BIOS Auto.</summary>
        public const int MaxConsecutiveWriteFailuresBeforeLatch = 10;

        /// <summary>Consecutive Fan 2 write failures at >= Fan2AdaptMinDutyPct and 0 RPM before auto-adapting to Single-Fan Mode.</summary>
        public const int Fan2AdaptConsecutiveFailures = 5;

        /// <summary>Minimum Fan 2 duty (%) required when counting unacknowledged writes toward Single-Fan auto-adaptation.</summary>
        public const int Fan2AdaptMinDutyPct = 30;

        /// <summary>AMD XDNA NPU activity (%) threshold that adds thermal pre-cooling boost to effective APU temp.</summary>
        public const int NpuBoostTriggerPct = 10;

        /// <summary>Effective temperature boost (°C per 1% NPU activity) when NPU activity >= NpuBoostTriggerPct.</summary>
        public const double NpuBoostTempMultiplier = 0.35;

        /// <summary>NVMe temperature (°C) that overrides native EC Auto on Sys Fan to enforce active curve cooling.</summary>
        public const int SysAutoOverrideNvmeTempC = 65;

        /// <summary>NPU activity (%) that overrides native EC Auto on Sys Fan to pre-cool RAM/VRM.</summary>
        public const int SysAutoOverrideNpuActivityPct = 15;

        /// <summary>Consecutive invalid/unavailable temperature samples before restoring safe BIOS Auto cooling.</summary>
        public const int SensorInvalidConsecutiveLimit = 5;

        /// <summary>Maximum wall-clock duration without a fresh valid CPU/GPU temperature before restoring safe BIOS Auto cooling.</summary>
        public static readonly TimeSpan SensorStaleTimeout = TimeSpan.FromSeconds(10);

        /// <summary>Consecutive 0 RPM samples on an active fan commanded above spin floor before declaring a runtime stall.</summary>
        public const int FanStallConsecutiveLimit = 5;

        /// <summary>Extra PWM margin (%) above calibrated spin floor required before runtime stall detection arms.</summary>
        public const int FanStallMarginAboveFloorPct = 5;

        /// <summary>Absolute minimum commanded PWM (%) before runtime stall detection arms.</summary>
        public const int FanStallMinCommandPct = 35;

        /// <summary>Lower bound (%) for a calibrated fan anti-stall spin floor (5% for desktop 4-pin PWM fans).</summary>
        public const int MinCalibratedSpinFloorPct = 5;

        /// <summary>Upper bound (%) for a calibrated fan anti-stall spin floor.</summary>
        public const int MaxCalibratedSpinFloorPct = 45;

        /// <summary>Interval between periodic SetAuto() retries while latched in failsafe read-only mode.</summary>
        public static readonly TimeSpan LatchedAutoRetryInterval = TimeSpan.FromSeconds(5);

        /// <summary>Minimum interval (seconds) between mid-session kernel driver recovery attempts.</summary>
        public const double DriverRecoveryRetrySeconds = 5.0;

        /// <summary>Maximum payload length (characters) accepted by SimpleJson strict flat-object parser.</summary>
        public const int SimpleJsonMaxInputLength = 65536;

        /// <summary>Current configuration file schema version emitted by AppSettings.Save().</summary>
        public const int ConfigSchemaVersion = 2;

        /// <summary>Default maximum PWM ramp-up rate (% per second) when optional acoustic slew-rate limiting is enabled (tripwire exempt).</summary>
        public const int DefaultSlewRateMaxUpPctPerSec = 15;

        /// <summary>Default maximum PWM ramp-down rate (% per second) when optional acoustic slew-rate limiting is enabled.</summary>
        public const int DefaultSlewRateMaxDownPctPerSec = 8;

        /// <summary>Measured DDR5 temperature (°C) that overrides native EC Auto on Sys Fan when SysIncludeDdrTemp is enabled.</summary>
        public const int SysAutoOverrideDdrTempC = 65;

        /// <summary>Maximum age (seconds) for cached NVMe SMART / DDR5 SPD5118 readings used in Sys Fan regulation before falling back to APU.</summary>
        public static readonly TimeSpan SysAuxSensorStaleTimeout = TimeSpan.FromSeconds(30);

        /// <summary>High APU temperature (°C) at which Sys Fan engages a secondary chassis-exhaust assist floor (APU - SysApuChassisAssistOffsetC) below the 90°C emergency tripwire.</summary>
        public const int SysApuChassisAssistThresholdC = 85;

        /// <summary>Offset (°C) subtracted from APU temperature for the Sys Fan high-APU chassis exhaust assist floor.</summary>
        public const int SysApuChassisAssistOffsetC = 15;

        /// <summary>Minimum PWM (%) commanded on the healthy paired fan while the other fan is in a sustained runtime stall.</summary>
        public const int PairedFanStallAssistMinPct = 80;

        /// <summary>Minimum interval (seconds) between repeated runtime stall alerts while a stall persists at 0 RPM.</summary>
        public const double FanStallRealertIntervalSeconds = 60.0;
    }
}
