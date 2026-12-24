# Security Policy

## Supported Versions

Security updates and hardware-safety fixes are provided for the current release line of **MiniFanControl**:

| Version | Supported |
| :--- | :---: |
| `1.8.x` (Latest) | :white_check_mark: |
| `< 1.8.0` | :x: |

---

## Reporting a Vulnerability

**Please do not report security vulnerabilities through public GitHub issues.**

If you discover a security issue—especially one involving kernel port I/O (`inpoutx64.dll`), privilege boundaries, EC/Super I/O register write safety, IPC/watchdog handling, or installer/binary integrity—please report it privately:

1. Use **GitHub Private Vulnerability Reporting** via the **Security** tab of this repository:  
   `https://github.com/kaiserc/MiniFanControl/security/advisories/new`
2. Include as much detail as possible:
   - MiniFanControl version (`VERSION` / release tag) and Windows version
   - Hardware model / DMI platform (if hardware-specific)
   - Steps to reproduce or proof-of-concept
   - Potential impact (e.g., unintended register write, privilege escalation, thermal/fan stall bypass, or driver/service abuse)

You should receive an acknowledgment within **72 hours**, and we will work with you to validate and address confirmed issues before public disclosure.

---

## Security & Hardware-Safety Architecture

MiniFanControl operates close to hardware and follows a **fail-closed, least-privilege** design:

- **Fail-Closed Hardware Writes:** If hardware detection, `EcBusMutex` acquisition (`Global\Access_EC`, `Global\Access_ISABUS.HTP.Method`, `Global\Access_SMBUS.HTP.Method`), port validation, or register read-back fails, writes are aborted and the system falls back to safe read-only monitoring or BIOS Auto. DDR4 EE1004 SPD Page-0 SMBus recovery (`0x36` SPA0) only executes after read-only `0x18..0x1F` JC42.4 discovery finds nothing, requires SMBIOS Type-17 confirmation of DDR4 memory (`0x1A`), and is latched one-shot per process so non-DDR4 platforms (e.g., LPDDR5/LPDDR5X) never receive unsolicited SMBus writes.
- **Tiered Profile Trust Levels, Silicon-Verified Super I/O & Port Whitelists:** Writes to unverified platforms, unknown/blocklisted motherboard DMI strings, or unwhitelisted I/O ports are rejected directly inside `NativeInpOut.IsPortWhitelisted()`. Hardware profiles enforce immutable `ProfileTrustLevel` capabilities (`BuiltInVerified`, `VerifiedStandardSuperIo`, `UserAuthorizedExternal`, `CommunityExternal`, `UserCreated`, `Unknown`):
  - External JSON profiles in `profiles/` and user-created scan profiles (`custom-profile.json`) **cannot** self-assert `isVerified: true` / `isReadOnly: false` or expand the EC MMIO physical-memory allowlist (`0xFE0B0400`, 256 B) — they start strictly read-only until either promoted into `BuiltInVerified` or explicitly unlocked by the local user via interactive confirmation bound to `(ProfileId + Content SHA-256 + Local DMI)` in `HardwareUnlockStore` (any edit to the JSON file or transfer to another machine automatically revokes write access).
  - Silicon-standardized ITE IT86xx/IT87xx Super I/O chips (e.g., IT8613E on 3–6 fan NAS Mini PCs) support non-destructive read-only multi-channel discovery and an interactive Per-Channel Safe Pairing Test (BIOS SmartGuardian/manual snapshot + independent per-channel PWM probe & verified BIOS restore, bound to `DMI + ChipID + BaseAddr`) to unlock only verified writable channels (`VerifiedStandardSuperIo`), while unverified/tach-only headers and unknown proprietary ECs remain strictly fail-closed read-only. Corrupted or empty `WritableChannels` fields in v1.7.5+ `hardware-unlocks.cfg` records are rejected fail-closed rather than degrading to all-channel access.
- **Shared `%ProgramData%` Privilege Boundary & Telemetry Input Sanitization:** Shared machine configuration (`%ProgramData%\MiniFanControl\minifancontrol.cfg` and `hardware-unlocks.cfg`) is protected at the directory level (`D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)`, disabling inherited `BUILTIN\Users` `CreateFiles` rights), written via randomized atomic temp files with fail-closed ACL enforcement, and checked on load to ensure `LocalSystem` or `Administrators` ownership with no unprivileged write ACEs. Untrusted same-session shared-memory strings (`Local\CfxOsd*FidelityFxV1_*`), CSV log fields, and session crash markers are allowlist-sanitized and size-bounded before logging or reporting.
- **EV-Signed PawnIO Priority-0 & SHA256-Pinned Fallbacks:** Priority 0 uses official HVCI-compatible **PawnIO** (`PawnIOLib.dll`, preferring `%ProgramFiles%\PawnIO` and enforcing Windows Authenticode verification via `WinVerifyTrust` under a `FileShare.Read` lock) with signed `LpcIO` / `LpcACPIEC` modules. When PawnIO is unavailable, `NativeInpOut.PreloadDriverDll()` verifies the SHA256 digest of `inpoutx64.dll` (or optional `WinRing0x64.dll`) while holding a `FileShare.Read` handle to prevent DLL planting / TOCTOU swaps. On Windows 11 systems with Memory Integrity (HVCI) enabled and no PawnIO installed, MiniFanControl automatically operates in safe read-only telemetry mode via standard Windows APIs, native DXGI/DxgKrnl ETW, and WHQL AMD ADL (`atiadlxx.dll`) with all hardware writes locked. Release checksums are published in `SHA256SUMS.txt`.
- **Out-of-Process Watchdog:** `WatchdogSupervisor` monitors heartbeat health and restores BIOS fan control if the main UI/controller exits unexpectedly.

---

## Code Signing Policy

> **Current Status:** Official GitHub Releases are currently published **unsigned** with `SHA256SUMS.txt` and verifiable **GitHub SLSA Build Provenance Attestations** (`actions/attest-build-provenance`). CI Authenticode signing hooks for [SignPath.io](https://signpath.io/) / [SignPath Foundation](https://signpath.org/) are already wired into [`.github/workflows/ci.yml`](.github/workflows/ci.yml) and ready to activate once the project meets SignPath Foundation's community-visibility threshold for reapplication (or when an Open Source Authenticode certificate is provisioned).

### Team Roles & Governance

| Role | Members | Responsibilities |
| :--- | :--- | :--- |
| **Committers & Maintainers** | Christian Kaiser (`@kaiserc`) | Authoring code, triaging issues, managing release tags |
| **Reviewers** | Christian Kaiser (`@kaiserc`) | Reviewing all pull requests and security/hardware-safety changes prior to merge |
| **Release Approvers** | Christian Kaiser (`@kaiserc`) | Verifying CI self-tests and approving official SignPath release signing requests |

### Trusted Build & Signing Process

- **CI-Only Signing:** Officially signed release binaries (`MiniFanControl.exe`, `minifan-helper.exe`, and `MiniFanControl-Setup-v<version>.exe`) are built exclusively from this public GitHub repository on GitHub-hosted runners (`windows-latest`) via [`.github/workflows/ci.yml`](.github/workflows/ci.yml).
- **Automated Verification Before Signing:** Every release build must pass multi-target `.NET 4.8` & `.NET 10.0-windows` compilation, version/release-notes consistency checks, localization & profile JSON validation, and the full automated self-test suite before signing is requested.
- **No Local Binary Signing:** Binaries compiled on developer workstations are never submitted for official signing.
- **Post-Signing Verification & Provenance:** CI verifies valid Authenticode signatures (`Get-AuthenticodeSignature`), regenerates `SHA256SUMS.txt` over the final signed artifacts, and attaches GitHub SLSA Build Provenance Attestations (`actions/attest-build-provenance`).

### SignPath CI Configuration Reference (Maintainers)

To activate SignPath signing in `.github/workflows/ci.yml`, configure these repository **Secrets** under `Settings → Secrets and variables → Actions`:

- `SIGNPATH_API_TOKEN` — SignPath CI API token
- `SIGNPATH_ORGANIZATION_ID` — SignPath organization GUID

Optional repository **Variables** (defaults shown):

- `SIGNPATH_PROJECT_SLUG` (default: `MiniFanControl`)
- `SIGNPATH_SIGNING_POLICY_SLUG` (default: `release-signing`)
- `SIGNPATH_BINARIES_ARTIFACT_CONFIG` (optional; defaults to project default artifact configuration)
- `SIGNPATH_INSTALLER_ARTIFACT_CONFIG` (optional; defaults to project default artifact configuration)

Recommended SignPath `<zip-file>` artifact configuration (works for both the core binaries artifact and the Inno Setup installer artifact):

```xml
<artifact-configuration xmlns="http://signpath.io/artifact-configuration/v1">
  <zip-file>
    <pe-file path="*.exe">
      <authenticode-sign />
    </pe-file>
  </zip-file>
</artifact-configuration>
```

---

## Privacy Policy

**MiniFanControl** does **not** collect, store, transmit, or share any personal data, usage analytics, or hardware telemetry with the author or any third party:

- All sensor telemetry, fan curves, and configuration files (`minifancontrol.cfg`) remain strictly local on the user's machine.
- Hardware profile reports (`minifan-helper.exe submit-report`) are generated locally with PII/serial-number redaction and are only shared if the user explicitly chooses to paste/attach them in a public GitHub issue.
- The only optional outbound network requests made by the application are:
  1. A read-only check against the public GitHub Releases API (`api.github.com/repos/kaiserc/MiniFanControl/releases/latest`) to notify users of new versions.
  2. An **opt-in, disabled-by-default** read-only **MQTT 3.1.1 telemetry publisher** (`MqttEnabled=0`) that connects strictly to the user's own configured MQTT broker (optional TLS 1.2/1.3 with server certificate validation, plaintext-credentials-without-TLS UI warning, `active_app` process name suppressed by default via `MqttPublishActiveApp=0`, strictly outbound telemetry with zero inbound command execution). Passwords are encrypted at rest via Windows DPAPI (`MqttPasswordEnc=dpapi:...`, `LocalMachine` scope so the interactive GUI and `LocalSystem` `MiniFanControlService` can share the config file); the `%ProgramData%\MiniFanControl\` directory itself and any config file containing `MqttPasswordEnc=` or stored under `%ProgramData%\MiniFanControl\` have NTFS ACL inheritance removed and restricted strictly to `SYSTEM` and `Administrators` (plus the creating user for non-`%ProgramData%` configs), written via randomized atomic temp files with fail-closed ACL checks and `SYSTEM`/`Administrators` owner verification on load (note that any local administrator or `SYSTEM` process can still decrypt `LocalMachine`-scoped DPAPI blobs).
