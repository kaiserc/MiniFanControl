<#
.SYNOPSIS
    Audits UI localization extraction completeness across MiniFanControl.
    1. Verifies every Loc.T(...) / Loc.F(...) key referenced in production C# files exists in lang/template.json.
    2. Scans Ui/*.cs and Telemetry/*.cs for user-facing .Text / ToolTipText / SetToolTip / ToolStripMenuItem /
       AddHeaderLabel / HeaderTargetChoice string literals outside Loc.T / Loc.F (excluding non-translatable technical/numeric tokens).
.PARAMETER CheckOrphanKeys
    Fail with non-zero exit code if any production Loc.T/Loc.F key is missing from lang/template.json.
.PARAMETER CheckRemainingLiterals
    Fail with non-zero exit code if any candidate unlocalized UI literal is found in Ui/*.cs or Telemetry/*.cs.
#>
param(
    [switch]$CheckOrphanKeys,
    [switch]$CheckRemainingLiterals
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$tplPath = Join-Path $root "lang\template.json"
if (-not (Test-Path $tplPath)) { throw "Template not found at $tplPath" }

$tpl = Get-Content $tplPath -Raw -Encoding UTF8 | ConvertFrom-Json
$existing = @{}
foreach ($p in $tpl.PSObject.Properties) { $existing[$p.Name] = $p.Value }

# 1. Check every Loc.T / Loc.F key referenced in production .cs files (excluding Tests/)
$prodFiles = Get-ChildItem -Path $root -Filter "*.cs" -Recurse | Where-Object {
    $_.FullName -notmatch '\\(Tests|obj|bin)\\'
}
$missingKeys = New-Object System.Collections.Generic.List[string]
foreach ($f in $prodFiles) {
    $txt = Get-Content $f.FullName -Raw -Encoding UTF8
    $ms = [regex]::Matches($txt, 'Loc\.(?:T|F)\(\s*"([^"]+)"')
    foreach ($m in $ms) {
        $k = $m.Groups[1].Value
        if (-not $existing.ContainsKey($k) -and -not $missingKeys.Contains($k)) {
            $missingKeys.Add($k)
        }
    }
    # Also validate HeaderTargetChoice third-arg LocKey references
    $hms = [regex]::Matches($txt, 'new\s+HeaderTargetChoice\([^,]+,\s*"[^"]+",\s*"([^"]+)"\)')
    foreach ($hm in $hms) {
        $hk = $hm.Groups[1].Value
        if (-not $existing.ContainsKey($hk) -and -not $missingKeys.Contains($hk)) {
            $missingKeys.Add($hk)
        }
    }
}

Write-Host ("Template keys: {0} | Production Loc keys missing from template: {1}" -f $existing.Count, $missingKeys.Count)
if ($missingKeys.Count -gt 0) {
    foreach ($mk in $missingKeys) { Write-Host ("  [MISSING KEY] {0}" -f $mk) }
    if ($CheckOrphanKeys) { exit 1 }
}

# 2. Scan Ui/*.cs and Telemetry/*.cs for remaining hardcoded UI literals
$uiFiles = @()
$uiFiles += Get-ChildItem -Path (Join-Path $root "Ui") -Filter "*.cs" -File | Where-Object { $_.Name -ne "MainForm.TestHooks.cs" }
$uiFiles += Get-ChildItem -Path (Join-Path $root "Telemetry") -Filter "*.cs" -File

$remaining = @()
foreach ($f in $uiFiles) {
    $rawText = Get-Content $f.FullName -Raw -Encoding UTF8
    $lines = Get-Content $f.FullName -Encoding UTF8
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        $t = $line.Trim()
        if ($t.StartsWith("//") -or $t.StartsWith("*") -or $t.StartsWith("///")) { continue }
        if ($line -match 'Loc\.(T|F)\(') { continue }
        # Catch HeaderTargetChoice without a 3rd LocKey argument
        if ($line -match 'new\s+HeaderTargetChoice\([^,]+,\s*"([^"]+)"\s*\)') {
            $remaining += [PSCustomObject]@{ File = $f.Name; Line = ($i + 1); Text = $Matches[1] }
            continue
        }
        if ($line -match '(\.Text\s*=\s*(?:string\.Format\()?|ToolTipText\s*=\s*|BalloonTip(?:Title|Text)\s*=\s*|SetToolTip\([^,]+,\s*|ShowBalloonTip\([^,]+,\s*(?:[^,]*\?\?\s*)?|new\s+ToolStripMenuItem\(|AddHeaderLabel\(\s*|Text\s*=\s*)"([^"]{3,})"') {
            $str = $Matches[2]
            if ($str -match '[A-Za-z]{3,}' -and $str -notmatch '^(Segoe UI|Consolas|Arial|Tahoma|Microsoft|http|https|UTF-8|v\d|0x[0-9A-Fa-f]+|N/A|RPM|MHz|MT/s|PWM|FPS|CPU|GPU|iGPU|RAM|DDR|NVMe|HDD|SATA|OSD|MQTT|BIOS|EC|SMU|RTSS|ETW|FSR|DLSS|XeSS|Auto|Standby|MiniFanControl|Digital Foundry|🌐 Language / 언어 / 语言 / Sprache|json|Avg:)$') {
                $remaining += [PSCustomObject]@{ File = $f.Name; Line = ($i + 1); Text = $str }
            }
        }
    }

    # Catch multi-line or single-line NotifySafetyTrayAlertIfMinimized(category, title, message, ...) calls
    # where title or message is a bare string literal (not routed through Loc.T / Loc.F).
    $notifyMatches = [regex]::Matches($rawText, 'NotifySafetyTrayAlertIfMinimized\s*\(([^;]*?)\);', [System.Text.RegularExpressions.RegexOptions]::Singleline)
    foreach ($nm in $notifyMatches) {
        $argsBlock = $nm.Groups[1].Value
        $lineNum = ($rawText.Substring(0, $nm.Index) -split "`n").Count
        # Skip the first argument (internal category key like "tripwire"); flag any later raw literal not inside Loc.T/Loc.F
        $firstComma = $argsBlock.IndexOf(',')
        if ($firstComma -lt 0) { continue }
        $rest = $argsBlock.Substring($firstComma + 1)
        # Strip Loc.T(...) and Loc.F(...) calls so only unlocalized bare string literals remain
        $stripped = [regex]::Replace($rest, 'Loc\.(?:T|F)\s*\(\s*"[^"]*"\s*,\s*"(?:\\.|[^"\\])*"', '')
        $litMatches = [regex]::Matches($stripped, '"([^"]{3,})"')
        foreach ($lm in $litMatches) {
            $s = $lm.Groups[1].Value
            if ($s -match '[A-Za-z]{3,}') {
                $remaining += [PSCustomObject]@{ File = $f.Name; Line = $lineNum; Text = "NotifySafetyTrayAlertIfMinimized: $s" }
            }
        }
    }
}

Write-Host ("Remaining candidate UI literals outside Loc.T/Loc.F: {0}" -f $remaining.Count)
foreach ($r in $remaining) {
    Write-Host ("  {0}:L{1} -> {2}" -f $r.File, $r.Line, $r.Text)
}
if ($CheckRemainingLiterals -and $remaining.Count -gt 0) {
    exit 1
}
exit 0
