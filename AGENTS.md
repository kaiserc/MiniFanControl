---
description: MiniFanControl build, safety, hardware-evidence, and localization invariants
---

# MiniFanControl Workspace Rules

## 1. C# 5 Compatibility & Mandatory Verification
- Keep all `.cs` source files strictly **C# 5 compatible** (no `$"..."` interpolation, `nameof(...)`, `?.`, or C# 6+ syntax) because `build-windows.bat` compiles directly with Windows' inbox `.NET 4.8` `csc.exe`.
- Before committing code changes, verify **all three build paths with 0 warnings**:
  1. `build-windows.bat` (`.NET 4.8` standalone GUI + CLI)
  2. `dotnet build MiniFanControl.csproj -c Release`
  3. `dotnet build Tests\MiniFanControl.Tests.csproj -c Release`
- Run `.\minifan-helper.exe test`, `.\minifan-helper.exe validate-profiles`, and `.\minifan-helper.exe validate-lang` after code, profile, or localization edits.
- Never stage, edit, or delete the user-local untracked `minifancontrol.cfg`; always stage modified files explicitly by path rather than `git add -A`.

## 2. Fail-Closed Hardware Safety & Honest Evidence
- **External `profiles/*.json` must remain fail-closed:** Always ship with `"isReadOnly": true` and `"isVerified": false` (`CommunityExternal`). Never relax SHA-256 + DMI unlock checks or auto-promote unverified hardware.
- **Advisory vs. Bench-Verified:** Keep `MotherboardSuperIoCatalog` entries strictly advisory and user-confirmable in `SuperIoHeaderWizardDialog`; never treat advisory catalog hints as physical bench qualification.
- **Platform Classification:** Do not infer ATX desktop vs. compact Mini PC thermal thresholds solely from `IsDiscreteGpu` (APU-only ATX desktops have no dGPU). Always use explicit platform classification (`IsDesktopPlatform`) and keep display-only threshold changes isolated from control and ≥90 °C emergency tripwire logic.
- **Hardware Forensics Discipline:** Before inspecting a YouTube teardown or hardware submission, check `docs/INSPECTED_HARDWARE_LOG.md` to avoid duplicating already-inspected models, and append/update newly inspected units there alongside `HARDWARE_VALIDATION.md`. Report only PCB silkscreens, fan wire counts (2-wire power-only vs. 4-wire PWM+Tach), IC laser markings, and BIOS menus directly observed in teardowns or `minifan-helper.exe dump` logs. Never guess blurry chip part numbers or fabricate EC register maps.

## 3. Localization Parity Gate
- Route all user-facing UI strings (dashboard, menus, tooltips, tray, dialogs, OSD) through `Loc.T` / `Loc.F`.
- Maintain **100% key coverage AND format-placeholder parity** (`{0}`, `{1}`, etc.) across `lang/template.json` and all 6 shipped packs (`de`, `es`, `fr`, `ja`, `ko`, `zh`), verified via `.\minifan-helper.exe validate-lang`.
