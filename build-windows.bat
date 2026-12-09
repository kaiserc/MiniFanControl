@echo off
setlocal
cd /d "%~dp0"

set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo ::error title=CSC Missing::Built-in .NET C# compiler not found at: %CSC%
    echo [ERROR] Built-in .NET C# compiler not found at: %CSC%
    if not defined CI if not defined ANTIGRAVITY if not defined NONINTERACTIVE if "%~1"=="--pause" pause
    exit /b 1
)

echo Compiling MiniFanControl.exe (GUI) and minifan-helper.exe (CLI)...

rem Attempt to delete any unlocked old temporary exes
for %%f in (*.old.exe) do (
    del /f /q "%%f" >nul 2>&1
)

rem Safely clean any intermediate obj folders that might have been created by dotnet/VS
if exist obj (
    del /f /s /q obj\*.cs >nul 2>&1
    rmdir /s /q obj >nul 2>&1
)

rem Safely free the filenames even if processes are currently running
if exist MiniFanControl.exe (
    ren MiniFanControl.exe "MiniFanControl.%RANDOM%%RANDOM%.old.exe" >nul 2>&1
)
if exist minifan-helper.exe (
    ren minifan-helper.exe "minifan-helper.%RANDOM%%RANDOM%.old.exe" >nul 2>&1
)

powershell -NoProfile -Command "Get-ChildItem -Path '%~dp0.' -Recurse -Filter '*.cs' | Where-Object { $_.FullName -notmatch '\\(obj|bin)\\' } | ForEach-Object { '\"' + $_.FullName + '\"' } | Set-Content -Path '%TEMP%\helper_sources.rsp' -Encoding UTF8"
"%CSC%" /nologo /optimize+ /debug- /warn:4 /define:INCLUDE_SELF_TESTS /codepage:65001 /platform:x64 /target:exe /out:minifan-helper.exe @"%TEMP%\helper_sources.rsp" > "%TEMP%\csc_helper.log" 2>&1
set CSC_ERR=%ERRORLEVEL%
type "%TEMP%\csc_helper.log"
if %CSC_ERR% neq 0 (
    echo [ERROR] Failed to compile minifan-helper.exe
    for /f "delims=" %%L in ('type "%TEMP%\csc_helper.log" ^| findstr /C:"error CS"') do (
        echo ::error file=minifan-helper.cs::%%L
    )
    if not defined CI if not defined ANTIGRAVITY if not defined NONINTERACTIVE if "%~1"=="--pause" pause
    exit /b 1
)

"%~dp0minifan-helper.exe" gen-icon
if errorlevel 1 (
    echo [WARNING] Icon generation step returned non-zero, continuing build...
)

set "MANIFEST_FLAG="
if exist app.manifest set "MANIFEST_FLAG=/win32manifest:app.manifest"

if exist obj (
    del /f /s /q obj\*.cs >nul 2>&1
    rmdir /s /q obj >nul 2>&1
)

rem Build source list for shipping GUI binary excluding Tests\ (kept exclusively in minifan-helper.exe)
powershell -NoProfile -Command "Get-ChildItem -Path '%~dp0.' -Recurse -Filter '*.cs' | Where-Object { $_.FullName -notmatch '\\(Tests|obj|bin)\\' } | ForEach-Object { '\"' + $_.FullName + '\"' } | Set-Content -Path '%TEMP%\gui_sources.rsp' -Encoding UTF8"

if exist app.ico (
    "%CSC%" /nologo /optimize+ /debug- /warn:4 /codepage:65001 /platform:x64 /target:winexe /win32icon:app.ico %MANIFEST_FLAG% /out:MiniFanControl.exe @"%TEMP%\gui_sources.rsp" > "%TEMP%\csc_gui.log" 2>&1
) else (
    "%CSC%" /nologo /optimize+ /debug- /warn:4 /codepage:65001 /platform:x64 /target:winexe %MANIFEST_FLAG% /out:MiniFanControl.exe @"%TEMP%\gui_sources.rsp" > "%TEMP%\csc_gui.log" 2>&1
)
set CSC_GUI_ERR=%ERRORLEVEL%
type "%TEMP%\csc_gui.log"
if %CSC_GUI_ERR% neq 0 (
    echo [ERROR] Failed to compile MiniFanControl.exe
    for /f "delims=" %%L in ('type "%TEMP%\csc_gui.log" ^| findstr /C:"error CS"') do (
        echo ::error file=MiniFanControl.cs::%%L
    )
    if not defined CI if not defined ANTIGRAVITY if not defined NONINTERACTIVE if "%~1"=="--pause" pause
    exit /b 1
)

rem Clean up any old exes that may have closed
for %%f in (*.old.exe) do (
    del /f /q "%%f" >nul 2>&1
)

echo [OK] Build succeeded: MiniFanControl.exe and minifan-helper.exe
echo.
"%~dp0minifan-helper.exe" test > "%TEMP%\tests.log" 2>&1
set TEST_ERR=%ERRORLEVEL%
type "%TEMP%\tests.log"
if %TEST_ERR% neq 0 (
    echo [ERROR] Automated self-tests failed ^(exit code %TEST_ERR%^)!
    for /f "delims=" %%L in ('type "%TEMP%\tests.log" ^| findstr /V /C:"[PASS]" ^| findstr /C:"[FAIL]" /C:"Result:" /C:"Unhandled" /C:"Exception:" /C:"[ERROR]"') do (
        echo ::error file=Tests/SelfTestSuite.cs::%%L
    )
    if not defined CI if not defined ANTIGRAVITY if not defined NONINTERACTIVE if "%~1"=="--pause" pause
    exit /b 1
)
