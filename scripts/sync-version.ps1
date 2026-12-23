<#
.SYNOPSIS
    Single-source version synchronizer for MiniFanControl.
    Reads the canonical version from VERSION and updates app.manifest,
    installer.iss, MiniFanControl.csproj, Properties/AssemblyInfo.cs, and Ui/MainForm.cs (APP_VERSION).
.PARAMETER Check
    Verify all files match VERSION without modifying anything (exits non-zero on drift).
#>
param(
    [switch]$Check,
    [int]$ExpectedTestCount = 0
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$verPath = Join-Path $root "VERSION"
if (-not (Test-Path $verPath)) { throw "VERSION file not found at $verPath" }

$ver = (Get-Content $verPath -Raw -Encoding UTF8).Trim()
if ($ver -notmatch '^\d+\.\d+\.\d+$') {
    throw "Invalid semver in VERSION: '$ver' (expected Major.Minor.Patch)"
}

# Derive canonical automated test count directly from Tests/SelfTestSuite.*.cs Check(...) calls
$testFiles = Get-ChildItem (Join-Path $root "Tests\SelfTestSuite.*.cs") -ErrorAction Stop
$testCount = ($testFiles | ForEach-Object {
    [regex]::Matches((Get-Content $_.FullName -Raw -Encoding UTF8), '(?m)^\s*Check\(').Count
} | Measure-Object -Sum).Sum
if ($testCount -lt 100) {
    throw "Unexpected derived test count: $testCount (expected >= 100)"
}
if ($ExpectedTestCount -gt 0 -and $testCount -ne $ExpectedTestCount) {
    throw "Derived regex test count ($testCount) does not match runtime test suite total ($ExpectedTestCount). Fix multi-line or commented Check(...) calls."
}

$targets = @(
    @{
        Path        = Join-Path $root "app.manifest"
        Pattern     = '(<assemblyIdentity\s+version=")\d+\.\d+\.\d+\.0("\s+name="MiniFanControl")'
        Replacement = ('${{1}}{0}.0${{2}}' -f $ver)
        Label       = "app.manifest"
    },
    @{
        Path        = Join-Path $root "installer.iss"
        Pattern     = '#define MyAppVersion "\d+\.\d+\.\d+"'
        Replacement = ('#define MyAppVersion "{0}"' -f $ver)
        Label       = "installer.iss"
    },
    @{
        Path        = Join-Path $root "MiniFanControl.csproj"
        Pattern     = '<Version>\d+\.\d+\.\d+</Version>'
        Replacement = ('<Version>{0}</Version>' -f $ver)
        Label       = "MiniFanControl.csproj (Version)"
    },
    @{
        Path        = Join-Path $root "MiniFanControl.csproj"
        Pattern     = '<AssemblyVersion>\d+\.\d+\.\d+\.0</AssemblyVersion>'
        Replacement = ('<AssemblyVersion>{0}.0</AssemblyVersion>' -f $ver)
        Label       = "MiniFanControl.csproj (AssemblyVersion)"
    },
    @{
        Path        = Join-Path $root "MiniFanControl.csproj"
        Pattern     = '<FileVersion>\d+\.\d+\.\d+\.0</FileVersion>'
        Replacement = ('<FileVersion>{0}.0</FileVersion>' -f $ver)
        Label       = "MiniFanControl.csproj (FileVersion)"
    },
    @{
        Path        = Join-Path $root "Properties\AssemblyInfo.cs"
        Pattern     = '(\[assembly:\s*AssemblyVersion\(")\d+\.\d+\.\d+\.0("\)\])'
        Replacement = ('${{1}}{0}.0${{2}}' -f $ver)
        Label       = "Properties/AssemblyInfo.cs (AssemblyVersion)"
    },
    @{
        Path        = Join-Path $root "Properties\AssemblyInfo.cs"
        Pattern     = '(\[assembly:\s*AssemblyFileVersion\(")\d+\.\d+\.\d+\.0("\)\])'
        Replacement = ('${{1}}{0}.0${{2}}' -f $ver)
        Label       = "Properties/AssemblyInfo.cs (AssemblyFileVersion)"
    },
    @{
        Path        = Join-Path $root "Properties\AssemblyInfo.cs"
        Pattern     = '(\[assembly:\s*AssemblyInformationalVersion\(")\d+\.\d+\.\d+("\)\])'
        Replacement = ('${{1}}{0}${{2}}' -f $ver)
        Label       = "Properties/AssemblyInfo.cs (AssemblyInformationalVersion)"
    },
    @{
        Path        = Join-Path $root "Ui\MainForm.cs"
        Pattern     = '(APP_VERSION\s*=\s*")\d+\.\d+\.\d+(")'
        Replacement = ('${{1}}{0}${{2}}' -f $ver)
        Label       = "Ui/MainForm.cs (APP_VERSION)"
    },
    @{
        Path        = Join-Path $root "assets\badges\release.svg"
        Pattern     = '(Release:\s*v)\d+\.\d+\.\d+'
        Replacement = ('${{1}}{0}' -f $ver)
        Label       = "assets/badges/release.svg (aria/title)"
        ReplaceAll  = $true
    },
    @{
        Path        = Join-Path $root "assets\badges\release.svg"
        Pattern     = '(>v)\d+\.\d+\.\d+(</text>)'
        Replacement = ('${{1}}{0}${{2}}' -f $ver)
        Label       = "assets/badges/release.svg (label text)"
        ReplaceAll  = $true
    },
    @{
        Path        = Join-Path $root "README.md"
        Pattern     = '(\[!\[Release:\s*v)\d+\.\d+\.\d+(\]\(assets/badges/release\.svg\))'
        Replacement = ('${{1}}{0}${{2}}' -f $ver)
        Label       = "README.md (Release badge alt)"
    },
    @{
        Path        = Join-Path $root "assets\badges\tests.svg"
        Pattern     = '\d+/\d+ passing'
        Replacement = ('{0}/{0} passing' -f $testCount)
        Label       = "assets/badges/tests.svg (test count)"
        ReplaceAll  = $true
    },
    @{
        Path        = Join-Path $root "README.md"
        Pattern     = '(\[!\[Tests:\s*)\d+/\d+( Passing\]\(assets/badges/tests\.svg\))'
        Replacement = ('${{1}}{0}/{0}${{2}}' -f $testCount)
        Label       = "README.md (Tests badge alt)"
    },
    @{
        Path        = Join-Path $root "README.md"
        Pattern     = '(runs \*\*)\d+( automated self-tests\*\*)'
        Replacement = ('${{1}}{0}${{2}}' -f $testCount)
        Label       = "README.md (supply-chain test count)"
    },
    @{
        Path        = Join-Path $root "README.md"
        Pattern     = '(# Diagnostics, hardware reports, )\d+(-point self-test suite)'
        Replacement = ('${{1}}{0}${{2}}' -f $testCount)
        Label       = "README.md (CLI test count)"
    },
    @{
        Path        = Join-Path $root "README.md"
        Pattern     = '(\[\*\*)\d+(-Point Automated Test Suite \(`Tests/README\.md`\)\*\*\]\(Tests/README\.md\) \| Full catalog of all )\d+( safety)'
        Replacement = ('${{1}}{0}${{2}}{0}${{3}}' -f $testCount)
        Label       = "README.md (docs index test count)"
    },
    @{
        Path        = Join-Path $root "ROADMAP.md"
        Pattern     = '(\*\*)\d+/\d+( automated self-tests\*\*)'
        Replacement = ('${{1}}{0}/{0}${{2}}' -f $testCount)
        Label       = "ROADMAP.md (test count)"
    },
    @{
        Path        = Join-Path $root "Tests\README.md"
        Pattern     = '(\()\d+/\d+( Passing\))'
        Replacement = ('${{1}}{0}/{0}${{2}}' -f $testCount)
        Label       = "Tests/README.md (heading count)"
    },
    @{
        Path        = Join-Path $root "Tests\README.md"
        Pattern     = '(# Run all )\d+( automated self-tests)'
        Replacement = ('${{1}}{0}${{2}}' -f $testCount)
        Label       = "Tests/README.md (CLI comment count)"
    },
    @{
        Path        = Join-Path $root "Tests\README.md"
        Pattern     = '(## Full )\d+(-Test Catalog)'
        Replacement = ('${{1}}{0}${{2}}' -f $testCount)
        Label       = "Tests/README.md (catalog heading count)"
    },
    @{
        Path        = Join-Path $root "GUIDE.md"
        Pattern     = '(# Execute the )\d+(-point automated hardware safety)'
        Replacement = ('${{1}}{0}${{2}}' -f $testCount)
        Label       = "GUIDE.md (CLI test count)"
    },
    @{
        Path        = Join-Path $root "HARDWARE_VALIDATION.md"
        Pattern     = '(# Execute the )\d+(-point automated hardware safety)'
        Replacement = ('${{1}}{0}${{2}}' -f $testCount)
        Label       = "HARDWARE_VALIDATION.md (CLI test count)"
    },
    @{
        Path        = Join-Path $root "README.md"
        Pattern     = '(MiniFanControl-Setup-v)\d+\.\d+\.\d+(\.exe)'
        Replacement = ('${{1}}{0}${{2}}' -f $ver)
        Label       = "README.md (attestation example version)"
    }
)

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$utf8WithBom = New-Object System.Text.UTF8Encoding($true)

$drifted = @()
foreach ($t in $targets) {
    $rawBytes = [System.IO.File]::ReadAllBytes($t.Path)
    $hasBom = ($rawBytes.Length -ge 3 -and $rawBytes[0] -eq 0xEF -and $rawBytes[1] -eq 0xBB -and $rawBytes[2] -eq 0xBF)
    $raw = [System.IO.File]::ReadAllText($t.Path, [System.Text.Encoding]::UTF8)
    $rx = New-Object System.Text.RegularExpressions.Regex($t.Pattern)
    if (-not $rx.IsMatch($raw)) {
        throw "Expected version/test-count pattern not found in $($t.Label)"
    }
    $updated = if ($t.ReplaceAll) { $rx.Replace($raw, $t.Replacement) } else { $rx.Replace($raw, $t.Replacement, 1) }
    if ($updated -ne $raw) {
        # Verify Tests/README.md numbered catalog entry count matches derived suite total (prevents catalog drift)
$testsReadmePath = Join-Path $root "Tests\README.md"
$testsReadmeRaw = [System.IO.File]::ReadAllText($testsReadmePath, [System.Text.Encoding]::UTF8)
$catalogEntryCount = [regex]::Matches($testsReadmeRaw, '(?m)^\d+\.\s+\*\*').Count
if ($catalogEntryCount -ne $testCount) {
    $msg = "Tests/README.md catalog entry count ($catalogEntryCount) does not match test suite total ($testCount)."
    if ($Check) {
        $drifted += "Tests/README.md (catalog entries: $catalogEntryCount != $testCount)"
    } else {
        Write-Warning $msg
    }
}

if ($Check) {
            $drifted += $t.Label
        } else {
            $outEncoding = if ($hasBom) { $utf8WithBom } else { $utf8NoBom }
            [System.IO.File]::WriteAllText($t.Path, $updated, $outEncoding)
            Write-Host "[SYNC] Updated $($t.Label) -> v$ver / $testCount tests"
        }
    }
}

# Verify Tests/README.md numbered catalog entry count matches derived suite total (prevents catalog drift)
$testsReadmePath = Join-Path $root "Tests\README.md"
$testsReadmeRaw = [System.IO.File]::ReadAllText($testsReadmePath, [System.Text.Encoding]::UTF8)
$catalogEntryCount = [regex]::Matches($testsReadmeRaw, '(?m)^\d+\.\s+\*\*').Count
if ($catalogEntryCount -ne $testCount) {
    $msg = "Tests/README.md catalog entry count ($catalogEntryCount) does not match test suite total ($testCount)."
    if ($Check) {
        $drifted += "Tests/README.md (catalog entries: $catalogEntryCount != $testCount)"
    } else {
        Write-Warning $msg
    }
}

if ($Check) {
    if ($drifted.Count -gt 0) {
        Write-Error ("Version/test-count drift detected against VERSION ($ver) & suite ($testCount tests): " + ($drifted -join ", "))
        exit 1
    }
    Write-Host "[OK] All versioned files match VERSION ($ver) and suite ($testCount/$testCount tests)."
} else {
    Write-Host "[OK] Single-source version ($ver) & test-count ($testCount/$testCount) sync complete."
}
