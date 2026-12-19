# External Hardware Profile Registry (`profiles/`)

Drop community or custom JSON hardware profiles into `profiles/` (next to `MiniFanControl.exe` or in `%LocalAppData%\MiniFanControl\profiles\`) to add support for new AMD Ryzen Mini PCs and multi-bay NAS enclosures without recompiling MiniFanControl.

## Safety & 4-Tier Trust Rules (Enforced Fail-Closed)

1. **DMI Binding Required:** Every external profile must specify `boundProductName` and/or `boundBaseBoard` (generic placeholders like `"Default string"` or `"To be filled by O.E.M."` are rejected).
2. **Valid Register Map (or Super I/O Mode) Required:** For EC profiles, `ecBaseAddress` must be in safe MMIO space (`>= 0x000E0000`) and both `regCpuTemp` and `regFan1Ctrl` must be non-zero. Super I/O profiles may set `"usesSuperIoControl": true` and map physical channels via `sioFan1Channel`..`sioFan4Channel`.
3. **Blocklist Precedence:** Known-unsafe / unverified hardware blocklists always override external profiles.
4. **Read-Only Default + Explicit SHA-256 & DMI-Bound User Unlock (Tier 3):** External JSON files **cannot** self-assert `"isReadOnly": false` or `"isVerified": true` — they always load as `CommunityExternal` (read-only) first. To enable active fan control locally, select your profile in **Tools & Drivers ▾ → Hardware Profile & EC Target** and click **🔓 Unlock Experimental Control...**. Approval is stored locally in `hardware-unlocks.cfg` bound to **`(ProfileId + File SHA-256 + Local Motherboard DMI)`** — editing even one byte of the JSON or copying it to a different PC automatically revokes write access back to Safe Read-Only.

## Multi-Fan NAS Profile Keys (Optional)

For 3–4 fan NAS Mini PCs (such as **AOOSTAR WTR MAX** or **Minisforum N5 / N5 Pro**), profiles support:

- `"fanCount"`: `1`..`4` (automatically activates extra NAS fan telemetry & control channels)
- `"usesSuperIoControl"`: `true` for standard ITE IT86xx/IT87xx Super I/O boards
- `"sioFan1Channel"` .. `"sioFan4Channel"`: explicit physical Super I/O channels (`1`..`6`, disables legacy Ch1+Ch2 mirroring so each header controls independently)
- `"regFan3Ctrl"` / `"regFan3Hi"` / `"regFan3Lo"`, `"regFan4Ctrl"` / `"regFan4Hi"` / `"regFan4Lo"`: optional EC register offsets for fans 3 and 4
- `"fan3Label"` / `"fan4Label"`: custom UI labels (e.g. `"HDD BAY"`, `"SSD FAN"`, `"PCIe FAN"`)
- `"fan3HasTachometer"` / `"fan4HasTachometer"`: set `false` for PWM-only headers with no RPM wire (e.g. Minisforum N5 PCIe fan) so runtime stall detection does not false-alarm on `0 RPM`

## Validating Profiles

Run:

```bat
minifan-helper.exe validate-profiles
```

Use one of the shipped reference templates as a starting point (files starting with `template` are automatically skipped at runtime):

- [template.profile.json](template.profile.json) — Standard 2-fan EC Mini PC blueprint
- [template.superio-3fan-nas.json](template.superio-3fan-nas.json) — 3-fan Super I/O NAS blueprint (`usesSuperIoControl: true`, independent `sioFan1..3Channel` mapping)
- [template.ec-4fan-nas.json](template.ec-4fan-nas.json) — 4-channel EC NAS blueprint (including `fan4HasTachometer: false` for PWM-only PCIe headers)
