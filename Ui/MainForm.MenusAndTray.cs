using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MiniFanControl
{
    public partial class MainForm
    {
        private void ResetSessionPeaks()
        {
            _sessionStats.Reset();
            _activePopupTooltipText = null;
            if (_telemetryTiles != null)
            {
                for (int i = 0; i < _telemetryTiles.Length; i++)
                {
                    if (_telemetryTiles[i] != null) _telemetryTiles[i].ClearDetails();
                }
            }
            if (_cpuTile != null) _cpuTile.Title = "CPU";
            if (_gpuTile != null) _gpuTile.Title = "iGPU";
            if (_nvmeTile != null) _nvmeTile.Title = "NVMe";
            if (_pwrTile != null) _pwrTile.Title = "POWER";
            if (_ramTile != null) _ramTile.Title = "RAM (DDR5)";
            if (_ambientTile != null) _ambientTile.Title = "CHASSIS";
            if (_fpsTile != null) _fpsTile.Title = "FPS";
            if (_fan1Tile != null) _fan1Tile.Title = "APU FAN";
            if (_fan2Tile != null) _fan2Tile.Title = "SYS FAN";
            if (_statusBarLabel != null)
                _statusBarLabel.Text = "✓ Reset session Min/Avg/Peak telemetry stats";
            RefreshStatus();
        }

        private void ExportSessionTelemetryToCsv()
        {
            try
            {
                using (SaveFileDialog sfd = new SaveFileDialog())
                {
                    sfd.Filter = "CSV Files (*.csv)|*.csv|JSON Lines (*.jsonl)|*.jsonl|All Files (*.*)|*.*";
                    sfd.FileName = string.Format("MiniFanControl-Telemetry-{0:yyyyMMdd-HHmmss}.csv", DateTime.Now);
                    sfd.Title = "Export Session Telemetry (CSV / JSONL)";
                    if (sfd.ShowDialog(this) == DialogResult.OK)
                    {
                        bool isJsonl = sfd.FileName.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase);
                        bool ok = isJsonl ? _sessionStats.ExportToJsonl(sfd.FileName) : _sessionStats.ExportToCsv(sfd.FileName);
                        if (ok)
                        {
                            MessageBox.Show(this,
                                string.Format("Successfully exported {0} telemetry records to:\n\n{1}", _sessionStats.LoggedRecordCount, sfd.FileName),
                                "Telemetry Export", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        else
                        {
                            MessageBox.Show(this, "Failed to write telemetry file. Check folder write permissions.", "Export Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Error exporting telemetry: " + ex.Message, "Export Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ShowAndExportSessionSummaryReport()
        {
            if (_isUnitTest) return;
            string sysSummary = _sysInfo != null ? _sysInfo.GetCompactSummary() : "";
            Func<string> buildSubtitle = delegate
            {
                int rc = _sessionStats.GetRunHistory(true).Count;
                string logState = _sessionLogger.IsLogging
                    ? string.Format("Disk Log: Recording {0} ({1} rows)",
                        _sessionLogger.ActiveFormat == SessionLogFormat.Jsonl ? "JSONL" : "CSV",
                        _sessionLogger.WrittenSampleCount)
                    : "Disk Log: Off";
                return string.Format("{0} samples • {1} game run(s) • {2}", _sessionStats.SampleCount, rc, logState);
            };
            Func<string> buildReport = delegate
            {
                return _sessionStats.BuildSessionSummaryReport(sysSummary, _useFahrenheit);
            };

            string diskBtnLabel = _sessionLogger.IsLogging ? "⏹ Stop Disk Log" : "⏺ Start Disk Log";

            using (ThemedInfoDialog dlg = new ThemedInfoDialog(
                "Gaming & Thermal Session Summary",
                "Gaming & Thermal Session Summary Report",
                buildSubtitle(),
                buildReport(),
                _themePref,
                _isDarkMode,
                740,
                510,
                "Save Summary (.txt / .json)...",
                delegate
                {
                    try
                    {
                        using (SaveFileDialog sfd = new SaveFileDialog())
                        {
                            sfd.Filter = "Text Report (*.txt)|*.txt|JSON Summary (*.json)|*.json|Markdown (*.md)|*.md|All Files (*.*)|*.*";
                            sfd.FileName = string.Format("MiniFanControl-SessionSummary-{0:yyyyMMdd-HHmmss}.txt", DateTime.Now);
                            sfd.Title = "Save Gaming & Thermal Session Summary";
                            if (sfd.ShowDialog(this) == DialogResult.OK)
                            {
                                if (_sessionStats.ExportSessionSummary(sfd.FileName, sysSummary, _useFahrenheit))
                                {
                                    if (_statusBarLabel != null)
                                        _statusBarLabel.Text = "✓ Saved session summary: " + Path.GetFileName(sfd.FileName);
                                }
                                else
                                {
                                    MessageBox.Show(this, "Could not save session summary file.", "Export Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "Could not save session summary:\n" + ex.Message, "Export Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                },
                diskBtnLabel,
                delegate(ThemedInfoDialog d)
                {
                    ToggleContinuousSessionLogging(_sessionLogger.IsLogging ? _sessionLogger.ActiveFormat : SessionLogFormat.Csv);
                    d.SetLeftAction1Text(_sessionLogger.IsLogging ? "⏹ Stop Disk Log" : "⏺ Start Disk Log", _sessionLogger.IsLogging);
                    d.UpdateSummaryContent(buildSubtitle(), buildReport());
                },
                _sessionLogger.IsLogging,
                "↺ Reset Session",
                delegate(ThemedInfoDialog d)
                {
                    _sessionStats.Reset();
                    d.UpdateSummaryContent(buildSubtitle(), buildReport());
                    if (_statusBarLabel != null)
                        _statusBarLabel.Text = "↺ Session stats & Run History reset — recording fresh session";
                }))
            {
                dlg.ShowDialog(this);
            }
        }

        private void OpenSessionLogsFolder()
        {
            try
            {
                string dir = SessionTelemetryLogger.GetDefaultLogDirectory();
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                if (!_isUnitTest)
                    MessageBox.Show(this, "Could not open session logs folder:\n" + ex.Message, "Session Logs", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ClearSavedSessionLogs()
        {
            if (_isUnitTest) return;
            string dir = SessionTelemetryLogger.GetDefaultLogDirectory();
            DialogResult res = MessageBox.Show(
                this,
                "Delete saved continuous telemetry session logs (.csv / .jsonl) in:\n" + dir + "\n\n(Any currently active log file will be preserved.)",
                "Clear Saved Session Logs",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            if (res != DialogResult.Yes) return;
            int removed = SessionTelemetryLogger.ClearLogDirectory(dir, _sessionLogger.IsLogging ? _sessionLogger.ActiveFilePath : null);
            if (_statusBarLabel != null)
                _statusBarLabel.Text = string.Format("✓ Cleared {0} saved session log file(s)", removed);
        }

        private void ToggleContinuousSessionLogging(SessionLogFormat format)
        {
            if (_sessionLogger.IsLogging)
            {
                string prevPath = _sessionLogger.ActiveFilePath;
                int count = _sessionLogger.WrittenSampleCount;
                _sessionLogger.Stop();
                RebuildDriversMenu();
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = string.Format("⏹ Stopped live disk log ({0} samples saved to {1})", count, Path.GetFileName(prevPath ?? ""));
                return;
            }

            string targetPath = SessionTelemetryLogger.GetDefaultLogPath(format);
            string err;
            if (_sessionLogger.Start(targetPath, format, out err))
            {
                RebuildDriversMenu();
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = string.Format("● Live {0} disk logging active → {1}",
                        format == SessionLogFormat.Jsonl ? "JSONL" : "CSV", Path.GetFileName(targetPath));
            }
            else if (!_isUnitTest)
            {
                MessageBox.Show(this, "Failed to start live session disk log:\n" + (err ?? "Unknown I/O error"),
                    "Session Logging", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ShowMqttSettingsDialog()
        {
            if (_isUnitTest) return;
            string hwProfName = _demoMode
                ? "Demo Mode"
                : (_hw != null && _hw.Profile != null ? _hw.Profile.DisplayName : (_sysInfo != null ? _sysInfo.GetCompactSummary() : "AMD Ryzen Mini PC"));
            using (MqttSettingsDialog dlg = new MqttSettingsDialog(
                _settings.Mqtt,
                _mqttPublisher.GetStatusSummary(),
                _lastStatus,
                hwProfName,
                _hasDualFans,
                _themePref,
                _isDarkMode))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _settings.Mqtt.CopyFrom(dlg.UpdatedConfig);
                    _mqttPublisher.Configure(_settings.Mqtt);
                    SaveSettings();
                    RebuildDriversMenu();
                    if (!string.IsNullOrEmpty(_settings.LastSaveError))
                    {
                        MessageBox.Show(this,
                            "MQTT settings could not be saved securely:\n\n" + _settings.LastSaveError,
                            "MQTT Credential Protection Error",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                    }
                    else if (_statusBarLabel != null)
                    {
                        _statusBarLabel.Text = _settings.Mqtt.Enabled
                            ? string.Format("📡 MQTT telemetry enabled -> {0}:{1} ({2})", _settings.Mqtt.Host, _settings.Mqtt.Port, _settings.Mqtt.StateTopic)
                            : "📡 MQTT telemetry publisher disabled";
                    }
                }
            }
        }

        private string GetRyzenTierBadge()
        {
            return CurveProfileCatalog.ResolveRyzenTierBadge(_sysInfo);
        }


        private static void OpenUrlSafe(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not open browser link:\n" + url + "\n\n" + ex.Message,
                    "MiniFanControl", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ExportHardwareProbeReport()
        {
            try
            {
                string report = _sysInfo.BuildProbeReport(_hw, _demo, _demoMode);
                string outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ec-probe-report.txt");
                File.WriteAllText(outPath, report, Encoding.UTF8);
                _statusBarLabel.Text = "✓ Saved ec-probe-report.txt";
                try
                {
                    Process.Start("notepad.exe", outPath);
                }
                catch
                {
                    MessageBox.Show(this, "Saved Hardware & EC Probe Report to:\n" + outPath,
                        "EC Probe Report Saved", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Failed to generate EC Probe Report:\n" + ex.Message,
                    "MiniFanControl", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SubmitHardwareProfileOnline()
        {
            try
            {
                string report = _sysInfo.BuildProbeReport(_hw, _demo, _demoMode);
                string json = HardwareProfileSubmission.BuildSanitizedJson(_sysInfo, _hw, APP_VERSION);
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string outPath = Path.Combine(baseDir, "ec-probe-report.txt");
                string jsonPath = Path.Combine(baseDir, "hardware-profile-submission.json");
                File.WriteAllText(outPath, report, Encoding.UTF8);
                File.WriteAllText(jsonPath, json, Encoding.UTF8);

                string combinedClipboard = "```json\n" + json + "\n```\n\n" + report;
                try
                {
                    Clipboard.SetText(combinedClipboard);
                }
                catch { }

                string url = HardwareProfileSubmission.BuildGitHubIssueUrl(_sysInfo, _hw, APP_VERSION);
                OpenUrlSafe(url);

                MessageBox.Show(this,
                    "Your sanitized hardware profile JSON & probe report have been copied to your clipboard and saved to:\n" +
                    "• " + jsonPath + "\n• " + outPath +
                    "\n\nOpening a pre-filled GitHub Issue in your browser — review it and paste (Ctrl+V) the full EC report if needed!",
                    "Submit Hardware Compatibility Profile", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not prepare hardware profile submission:\n" + ex.Message,
                    "MiniFanControl", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ExportCurveToJsonFile()
        {
            try
            {
                FanCurveProfile cur = GetSelectedTabProfile();
                if (cur == null) return;

                string biosPwrName = (_lastActiveBiosModeCode == 1)
                    ? "Performance"
                    : (_lastActiveBiosModeCode == 2 ? "Silent" : "Balanced");

                string json = CurvePresetSerializer.ExportToJson(
                    cur,
                    _sysInfo != null ? _sysInfo.MatchedProfile : null,
                    APP_VERSION,
                    biosPwrName,
                    "Exported from MiniFanControl");

                using (SaveFileDialog sfd = new SaveFileDialog())
                {
                    sfd.Title = "Export Fan Curve to Versioned JSON";
                    sfd.Filter = "MiniFanControl Curve JSON (*.json)|*.json|All Files (*.*)|*.*";
                    sfd.DefaultExt = "json";
                    sfd.FileName = CurvePresetSerializer.BuildSuggestedFileName(cur.Name);
                    string curvesDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "profiles", "curves");
                    if (Directory.Exists(curvesDir))
                        sfd.InitialDirectory = curvesDir;

                    if (sfd.ShowDialog(this) != DialogResult.OK)
                        return;

                    File.WriteAllText(sfd.FileName, json, Encoding.UTF8);
                    _statusBarLabel.Text = "✓ Exported curve '" + cur.Name + "' -> " + Path.GetFileName(sfd.FileName);
                    MessageBox.Show(this,
                        "Exported versioned fan curve JSON (schemaVersion 1):\n\n" + sfd.FileName +
                        "\n\nYou can share this file in profiles/curves/ or GitHub Discussions — importing on another Mini PC automatically clamps points to that machine's calibrated anti-stall floor.",
                        "Fan Curve Exported", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not export fan curve:\n" + ex.Message, "MiniFanControl", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ImportCurveFromJsonFile()
        {
            try
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Title = "Import Fan Curve from Versioned JSON";
                    ofd.Filter = "MiniFanControl Curve JSON (*.json)|*.json|All Files (*.*)|*.*";
                    string curvesDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "profiles", "curves");
                    if (Directory.Exists(curvesDir))
                        ofd.InitialDirectory = curvesDir;

                    if (ofd.ShowDialog(this) != DialogResult.OK)
                        return;

                    string json = File.ReadAllText(ofd.FileName, Encoding.UTF8);
                    CurveImportPackage pkg;
                    string err;
                    if (!CurvePresetSerializer.TryImportFromJson(json, FanCurveProfile.ApuMinSpinPct, FanCurveProfile.SysMinSpinPct, out pkg, out err))
                    {
                        MessageBox.Show(this, "Invalid curve JSON file:\n\n" + err, "Curve Import Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    StringBuilder preview = new StringBuilder();
                    preview.AppendLine("Curve Name : " + pkg.Name);
                    if (!string.IsNullOrEmpty(pkg.DeviceName))
                        preview.AppendLine("Source PC  : " + pkg.DeviceName);
                    if (!string.IsNullOrEmpty(pkg.BiosPowerMode))
                        preview.AppendLine("BIOS Mode  : " + pkg.BiosPowerMode);
                    preview.AppendLine("APU Points : " + AppSettings.FormatPointList(pkg.ApuPoints));
                    preview.AppendLine("Sys Points : " + AppSettings.FormatPointList(pkg.SysPoints));
                    if (!string.IsNullOrEmpty(pkg.Notes))
                        preview.AppendLine("Notes      : " + pkg.Notes);

                    if (pkg.ClampedApuPointCount > 0 || pkg.ClampedSysPointCount > 0)
                    {
                        preview.AppendLine();
                        preview.AppendFormat(
                            "Safety Floor Clamping Applied:\n• {0} APU point(s) raised to your local {1}% anti-stall floor\n• {2} Sys point(s) raised to your local {3}% anti-stall floor\n",
                            pkg.ClampedApuPointCount, pkg.LocalApuMinSpinPct,
                            pkg.ClampedSysPointCount, pkg.LocalSysMinSpinPct);
                    }

                    preview.AppendLine();
                    preview.Append("Import and activate this fan curve now?");

                    if (MessageBox.Show(this, preview.ToString(), "Confirm Fan Curve Import", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                        return;

                    FanCurveProfile imported = pkg.ToProfile();
                    CurveProfileCatalog.UpsertCustomProfile(_customProfiles, imported);
                    ActivateCustomProfile(imported);
                    if (_customModeCombo != null)
                        PopulateCustomCombo();
                    SaveSettings();
                    RebuildDriversMenu();
                    _statusBarLabel.Text = "✓ Imported curve '" + imported.Name + "' from JSON!";
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not import fan curve JSON:\n" + ex.Message, "MiniFanControl", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void CopyCurveToClipboard()
        {
            try
            {
                FanCurveProfile cur = GetSelectedTabProfile();
                string curveStr = cur.Name + "|" + FormatPointList(cur.ApuPoints) + "|" + FormatPointList(cur.SysPoints);
                Clipboard.SetText(curveStr);
                _statusBarLabel.Text = "✓ Copied curve profile '" + cur.Name + "' to clipboard!";
                MessageBox.Show(this,
                    "Active curve snippet copied to clipboard:\n\n" + curveStr +
                    "\n\nYou can share this snippet in GitHub Discussions or Discord with other Mini PC owners!",
                    "Curve Profile Exported", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not copy curve to clipboard:\n" + ex.Message, "MiniFanControl", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ImportCurveFromClipboard()
        {
            try
            {
                if (!Clipboard.ContainsText())
                {
                    MessageBox.Show(this, "Clipboard is empty or does not contain text.", "MiniFanControl", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                string text = Clipboard.GetText().Trim();
                FanCurveProfile imported = null;
                if (text.StartsWith("{", StringComparison.Ordinal))
                {
                    CurveImportPackage pkg;
                    string jsonErr;
                    if (!CurvePresetSerializer.TryImportFromJson(text, FanCurveProfile.ApuMinSpinPct, FanCurveProfile.SysMinSpinPct, out pkg, out jsonErr))
                    {
                        MessageBox.Show(this, "Invalid curve JSON in clipboard:\n" + jsonErr, "MiniFanControl", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    imported = pkg.ToProfile();
                }
                else
                {
                    string[] parts = text.Split('|');
                    if (parts.Length < 2)
                    {
                        MessageBox.Show(this, "Invalid curve snippet format. Expected JSON or: Name|Temp:Pwm,...[|Temp:Pwm,...]", "MiniFanControl", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    string name = CurvePresetSerializer.SanitizeImportedName(parts[0]);
                    CurvePoint[] apuPts = ParsePointList(parts[1]);
                    CurvePoint[] sysPts = parts.Length >= 3 ? ParsePointList(parts[2]) : FanCurveProfile.ClonePoints(apuPts);
                    if (apuPts.Length < 2)
                    {
                        MessageBox.Show(this, "Snippet contains insufficient curve points (minimum 2 required).", "MiniFanControl", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    int ignoredApu, ignoredSys;
                    apuPts = CurvePresetSerializer.SanitizeAndClampPoints(apuPts, FanCurveProfile.ApuMinSpinPct, out ignoredApu);
                    sysPts = CurvePresetSerializer.SanitizeAndClampPoints(sysPts, FanCurveProfile.SysMinSpinPct, out ignoredSys);
                    imported = new FanCurveProfile(name, false, -1, apuPts, sysPts);
                }

                CurveProfileCatalog.UpsertCustomProfile(_customProfiles, imported);
                ActivateCustomProfile(imported);
                if (_customModeCombo != null)
                {
                    PopulateCustomCombo();
                }
                SaveSettings();
                RebuildDriversMenu();
                _statusBarLabel.Text = "✓ Imported custom curve '" + imported.Name + "'!";
                MessageBox.Show(this, "Successfully imported and applied custom curve:\n" + imported.Name, "Curve Imported", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not import curve snippet:\n" + ex.Message, "MiniFanControl", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ShowEcDifferentialScannerDialog()
        {
            if (_calibrationRunning)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = "↻ Stop fan calibration before opening the EC Differential Scanner";
                return;
            }
            IHardwareBackend backend = _demoMode ? (IHardwareBackend)_demo : (IHardwareBackend)_hw;
            using (var dlg = new EcDifferentialScannerForm(backend, _sysInfo))
            {
                dlg.OnCustomProfileApplied = customProf =>
                {
                    ApplyCustomProfile(customProf);
                };
                dlg.ShowDialog(this);
            }
        }

        private void ApplyCustomProfile(DeviceProfile customProf)
        {
            if (customProf == null) return;
            DeviceProfile.CustomProfile = customProf;
            _profileOverrideId = customProf.Id;
            _sysInfo.MatchedProfile = customProf;
            if (_hw != null) _hw.Profile = customProf;
            _hasDualFans = customProf.HasDualFans;
            if (_hwSubLabel != null)
            {
                string drvInfo = NativeInpOut.ActiveDriverName;
                _hwSubLabel.Text = string.Format("EC: {0} • {1}", customProf.DisplayName, drvInfo);
            }
            SaveSettings();
            RebuildDriversMenu();
            _statusBarLabel.Text = string.Format("✓ Active Profile: {0} (Unlocked)", customProf.DisplayName);
            RefreshStatus();
        }

        private void ShowHardwareCompatibilityDialog()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Detected System:");
            sb.AppendLine("  • Product / Board : " + _sysInfo.ProductName + " (" + _sysInfo.BaseBoard + ")");
            sb.AppendLine("  • Manufacturer    : " + _sysInfo.Manufacturer);
            sb.AppendLine("  • BIOS Version    : " + _sysInfo.BiosVersion);
            sb.AppendLine("  • APU / Processor : " + _sysInfo.CpuName);
            sb.AppendLine("  • Active EC Map   : " + _sysInfo.MatchedProfile.DisplayName);
            sb.AppendLine("  • EC Memory Base  : 0x" + _sysInfo.MatchedProfile.EcBaseAddress.ToString("X8") + " (ITE IT5570E)");
            sb.AppendLine();
            sb.AppendLine("Compatible / Target Ryzen Mini-PC Families:");
            foreach (DeviceProfile dp in DeviceProfile.KnownProfiles)
            {
                sb.AppendLine("  • " + dp.DisplayName);
                sb.AppendLine("    " + dp.ChipsetNotes);
            }
            sb.AppendLine();
            sb.AppendLine("Testing a new Mini PC (e.g., Ryzen AI 9 HX 370)?");
            sb.AppendLine("  Use 'Tools & Drivers ▾ → Export EC Probe Report' or run:");
            sb.AppendLine("  .\\minifan-helper.exe dump   (prints 256-byte EC hex map)");
            sb.AppendLine("  .\\minifan-helper.exe watch  (monitors live EC changes)");

            using (ThemedInfoDialog dlg = new ThemedInfoDialog(
                "MiniFanControl — Hardware & Multi-Model Compatibility",
                "Hardware & Multi-Model Compatibility",
                string.Format("{0} ({1}) • Active Map: {2}", _sysInfo.ProductName, _sysInfo.CpuName, _sysInfo.MatchedProfile.DisplayName),
                sb.ToString(),
                _themePref,
                _isDarkMode,
                640,
                470))
            {
                dlg.ShowDialog(this);
            }
        }

        private void ShowAboutDialog()
        {
            bool isCalibrated, isStale;
            string calibSummary = FanCurveProfile.FormatCalibrationStatusBadge(_hasDualFans, out isCalibrated, out isStale);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("MiniFanControl v" + APP_VERSION + " (64-bit Native EC Edition)");
            sb.AppendLine("Standalone Embedded Controller Fan Curve & Thermal Utility for AMD Ryzen Mini PCs");
            sb.AppendLine("────────────────────────────────────────────────────────────");
            sb.AppendLine();
            sb.AppendLine("Hardware & Bus Safety:");
            sb.AppendLine("  • Detected System : " + _sysInfo.ProductName + " (" + _sysInfo.CpuName + ")");
            sb.AppendLine("  • Active EC Map   : " + _sysInfo.MatchedProfile.DisplayName +
                " (ITE IT5570E @ 0x" + _sysInfo.MatchedProfile.EcBaseAddress.ToString("X8") + ")");
            sb.AppendLine("  • EC Bus Mutex    : Global\\Access_EC (Safe alongside CapFrameX, HWiNFO64, AIDA64)");
            sb.AppendLine("  • Power Telemetry : AMD ADL64 PMPM SVI2 / Thermal TDP Estimation");
            sb.AppendLine();
            sb.AppendLine("Fan Calibration & Anti-Stall Protection:");
            sb.AppendLine("  • Status          : " + calibSummary);
            sb.AppendLine(string.Format("  • Active Floor    : APU Min {0}% ({1} RPM Max){2}",
                FanCurveProfile.ApuMinSpinPct,
                FanCurveProfile.ApuMaxRpm,
                _hasDualFans
                    ? string.Format("  |  Sys Min {0}% ({1} RPM Max)", FanCurveProfile.SysMinSpinPct, FanCurveProfile.SysMaxRpm)
                    : "  |  1-Fan Mode"));
            sb.AppendLine("  • Exit Safety     : " + (_restoreAutoOnExit ? "✓ Restores BIOS EC Auto on Exit/Crash" : "Leaves last manual PWM active"));
            sb.AppendLine("  • Maintenance Tip : Re-calibrate every ~6 months or after dusting heatsink fins.");
            sb.AppendLine();
            sb.AppendLine("Global In-Game Hotkeys (" + (_enableGlobalHotkeys ? "✓ Enabled" : "Disabled") + "):");
            sb.AppendLine("  • Ctrl + Alt + F9  : Show / Hide In-Game OSD Overlay");
            sb.AppendLine("  • Ctrl + Alt + F10 : Cycle Mode (Balanced → Performance → Silent)");
            sb.AppendLine("  • Ctrl + Alt + F11 : Lock / Unlock OSD Overlay (Click-Through)");
            sb.AppendLine("  • Ctrl + Alt + F12 : Reset Both Fans to BIOS Auto (Balanced)");
            sb.AppendLine();
            sb.AppendLine("Configuration & CLI Companion:");
            sb.AppendLine("  • Settings File   : " + GetSettingsPath());
            sb.AppendLine("  • CLI Commands    : .\\minifan-helper.exe status | calibrate | scan | dump | test");

            using (ThemedInfoDialog dlg = new ThemedInfoDialog(
                "About MiniFanControl v" + APP_VERSION,
                "MiniFanControl v" + APP_VERSION + " (64-bit Native EC Edition)",
                "Standalone Embedded Controller Fan Curve & Thermal Utility for AMD Ryzen Mini PCs",
                sb.ToString(),
                _themePref,
                _isDarkMode,
                650,
                500))
            {
                dlg.ShowDialog(this);
            }
        }

        public void RunGuiFanCalibration()
        {
            RunGuiFanCalibration(null);
        }

        public void RunGuiFanCalibration(Action onApplied)
        {
            if (IsReadOnlyMonitoringMode)
            {
                MessageBox.Show(this,
                    "Fan calibration is disabled in Safe Read-Only Monitoring Mode because this hardware is unverified.\n\n" +
                    "MiniFanControl safely monitors your sensors without writing to unknown EC or Super I/O registers.\n" +
                    "To test calibration safely on this PC, enable 'Offline Demo / Simulation Mode' in Tools & Drivers.",
                    "MiniFanControl — Safe Read-Only Mode",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (onApplied != null)
            {
                _pendingCalibrationAppliedCallback += onApplied;
            }

            // Single-instance modeless dialog: if already open, focus/restore it instead of opening duplicates.
            if (_activeCalibrationDialog != null && !_activeCalibrationDialog.IsDisposed)
            {
                if (_activeCalibrationDialog.WindowState == FormWindowState.Minimized)
                    _activeCalibrationDialog.WindowState = FormWindowState.Normal;
                _activeCalibrationDialog.BringToFront();
                _activeCalibrationDialog.Activate();
                return;
            }

            try
            {
                FanCalibrationDialog dlg = new FanCalibrationDialog(
                    _isDarkMode,
                    _hw,
                    _demo,
                    _demoMode,
                    OnCalibrationProgressUpdate,
                    _themePref,
                    () => _lastStatus,
                    SetCalibrationRunningState);

                PositionModelessDialogForGraphAccess(dlg);

                dlg.CalibrationApplied += res => ApplyCalibrationResult(res);
                dlg.FormClosed += (s, ev) =>
                {
                    SetCalibrationRunningState(false);
                    _pendingCalibrationAppliedCallback = null;
                    if (ReferenceEquals(_activeCalibrationDialog, dlg))
                        _activeCalibrationDialog = null;
                    try { dlg.Dispose(); } catch { }
                };

                _activeCalibrationDialog = dlg;
                if (!_isUnitTest)
                {
                    dlg.Show(this);
                }
            }
            catch (Exception ex)
            {
                SetCalibrationRunningState(false);
                _pendingCalibrationAppliedCallback = null;
                MessageBox.Show(this, "Fan Calibration failed:\n" + ex.Message,
                    "MiniFanControl", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void PositionModelessDialogForGraphAccess(Form dlg)
        {
            if (dlg == null) return;
            try
            {
                Rectangle workArea = Screen.FromControl(this).WorkingArea;
                int clientW = _testClientWidthOverride > 0 ? _testClientWidthOverride : ClientSize.Width;
                int targetX;
                if (clientW >= S(1450))
                {
                    // In maximised/wide 2-column mode (Basic or Advanced), center over the left column
                    // so the right-hand Live Trend / Live Perf graph stays completely unobstructed & interactive.
                    targetX = Left + Math.Max(S(12), (S(1096) - dlg.Width) / 2);
                }
                else
                {
                    targetX = Left + (Width - dlg.Width) / 2;
                }
                int targetY = Top + (Height - dlg.Height) / 2;
                targetX = Math.Max(workArea.Left + 8, Math.Min(workArea.Right - dlg.Width - 8, targetX));
                targetY = Math.Max(workArea.Top + 8, Math.Min(workArea.Bottom - dlg.Height - 8, targetY));
                dlg.StartPosition = FormStartPosition.Manual;
                dlg.Location = new Point(targetX, targetY);
            }
            catch
            {
                dlg.StartPosition = FormStartPosition.CenterParent;
            }
        }

        internal void OnCalibrationProgressUpdate(FanCalibrationProgress prog)
        {
            if (IsDisposed) return;
            PulseWatchdogHeartbeat();

            string phaseText = !string.IsNullOrEmpty(prog.PhaseTitle) ? prog.PhaseTitle : "Calibrating fans...";
            if (_statusBarLabel != null)
            {
                SetLabelIfChanged(_statusBarLabel, "↻ " + phaseText + "  •  Graphs interactive (fan writes locked)");
            }

            FanStatus st = prog.LiveStatus;
            if (st.CpuTemp <= 0 && st.Fan1Rpm <= 0 && st.Fan2Rpm <= 0)
                return;

            _lastStatus = st;

            // Pace session history recording to _refreshIntervalMs so Live Trend's X-axis timeline stays accurate
            // while still redrawing live tiles, curve dot, and canvases responsively during the sweep.
            DateTime nowUtc = DateTime.UtcNow;
            int minSampleGapMs = Math.Max(200, _refreshIntervalMs - 40);
            if (_lastCalibrationGraphSampleUtc == DateTime.MinValue ||
                (nowUtc - _lastCalibrationGraphSampleUtc).TotalMilliseconds >= minSampleGapMs)
            {
                _sessionStats.Record(st);
                _lastCalibrationGraphSampleUtc = nowUtc;
            }

            if (_trayUpdateThrottle.TryBegin())
            {
                UpdateTrayIcons(st.CpuTemp, st.GpuTemp);
            }
            if (_overlayForm != null && _showOverlay)
            {
                _overlayForm.UpdateMetrics(st, "Calib", _hasDualFans, GetCurrentOsdPowerModeSummary(st));
            }

            if (!_isUnitTest && (!Visible || WindowState == FormWindowState.Minimized))
                return;

            ThemePalette pal = CurrentPalette;
            bool isXmas = (_themePref == ThemePreference.Xmas);
            Color tempFg = isXmas ? XmasText : (_isDarkMode ? DarkText : LightText);
            Color dimText = isXmas ? XmasTextDim : (_isDarkMode ? Color.FromArgb(0x93, 0x99, 0xB2) : Color.FromArgb(0x6C, 0x70, 0x86));
            Color warnRose = isXmas ? XmasRedDeep : Color.FromArgb(0xFB, 0x71, 0x85);
            string tUnit = TelemetrySessionStats.TempUnit(_useFahrenheit);
            string gpuLbl = st.GpuShortLabel;

            UpdateTelemetryTiles(st, tUnit, gpuLbl, false, false, "Calib", "Calib", pal, tempFg, dimText, warnRose);
            InvalidateAllMetricBoxes();

            int apuTemp = Math.Max(st.CpuTemp, st.GpuTemp);
            string apuSrc = (st.GpuTemp > st.CpuTemp) ? "iGPU" : "CPU";
            _lastHeaderFanRpm = st.Fan1Rpm;
            string sysSrc;
            int sysThermalSource = FanControllerService.ResolveSysThermalSource(st, apuTemp, _settings.SysIncludeDdrTemp, out sysSrc);

            if (_curveCanvas != null)
            {
                _curveCanvas.ApuProfile = _apuProfile;
                _curveCanvas.SysProfile = _sysProfile;
                _curveCanvas.CurrentApuTemp = apuTemp;
                _curveCanvas.CurrentSysTemp = sysThermalSource;
                _curveCanvas.CurrentApuSource = apuSrc;
                _curveCanvas.CurrentSysSource = sysSrc;
                _curveCanvas.CurrentFan1Rpm = st.Fan1Rpm;
                _curveCanvas.CurrentFan2Rpm = st.Fan2Rpm;
                _curveCanvas.UseFahrenheit = _useFahrenheit;
                if (_curveCanvas.Visible)
                    _curveCanvas.Invalidate();
            }
            if (_liveCanvas != null)
            {
                _liveCanvas.SampleIntervalMs = _refreshIntervalMs;
                _liveCanvas.UseFahrenheit = _useFahrenheit;
                _liveCanvas.Status = st;
                if (_liveCanvas.Visible)
                    _liveCanvas.Invalidate();
            }
            if (_perfCanvas != null)
            {
                _perfCanvas.SampleIntervalMs = _refreshIntervalMs;
                _perfCanvas.UpdateStatus(st);
                if (_perfCanvas.Visible)
                    _perfCanvas.Invalidate();
            }
        }

        internal void SetCalibrationRunningState(bool active)
        {
            if (IsDisposed) return;

            if (active)
            {
                if (_calibrationRunning) return;
                _calibrationRunning = true;
                _calibrationSavedTimerEnabled = _refreshTimer != null && _refreshTimer.Enabled;
                _lastCalibrationGraphSampleUtc = DateTime.MinValue;

                if (_controller != null) _controller.PauseForSuspend();
                if (_refreshTimer != null) _refreshTimer.Stop();
                PulseWatchdogHeartbeat();

                if (!_isUnitTest)
                {
                    if (_calibrationWatchdogKeepAlive == null)
                    {
                        _calibrationWatchdogKeepAlive = new System.Windows.Forms.Timer { Interval = 750 };
                        _calibrationWatchdogKeepAlive.Tick += (s, ev) => PulseWatchdogHeartbeat();
                    }
                    if (!_calibrationWatchdogKeepAlive.Enabled)
                        _calibrationWatchdogKeepAlive.Start();
                }

                UpdateWriteControlEnabledStates();
                RebuildDriversMenu();
                RebuildTrayContextMenus();
            }
            else
            {
                if (_calibrationWatchdogKeepAlive != null)
                {
                    _calibrationWatchdogKeepAlive.Stop();
                    _calibrationWatchdogKeepAlive.Dispose();
                    _calibrationWatchdogKeepAlive = null;
                }
                PulseWatchdogHeartbeat();

                if (_calibrationRunning)
                {
                    _calibrationRunning = false;
                    if (!_isSystemSuspended)
                    {
                        if (_controller != null) _controller.ResumeFromSuspend(false);
                        if (_refreshTimer != null && _calibrationSavedTimerEnabled)
                            _refreshTimer.Start();
                    }
                    UpdateWriteControlEnabledStates();
                    RebuildDriversMenu();
                    RebuildTrayContextMenus();
                }
            }
        }

        internal void ApplyCalibrationResult(FanCalibrationResult res)
        {
            if (IsDisposed || res == null || res.WasCanceled || res.WasThermalAborted)
                return;

            if (res.TargetFanId == 0)
            {
                _hasDualFans = res.HasDualFans;
                FanCurveProfile.ApuMinSpinPct = res.ApuMinSpinPct;
                FanCurveProfile.SysMinSpinPct = res.SysMinSpinPct;
                FanCurveProfile.ApuMaxRpm = res.ApuMaxRpm;
                FanCurveProfile.SysMaxRpm = res.SysMaxRpm;
            }
            else if (res.TargetFanId == 1)
            {
                FanCurveProfile.ApuMinSpinPct = res.ApuMinSpinPct;
                FanCurveProfile.ApuMaxRpm = res.ApuMaxRpm;
            }
            else if (res.TargetFanId == 2)
            {
                FanCurveProfile.SysMinSpinPct = res.SysMinSpinPct;
                FanCurveProfile.SysMaxRpm = res.SysMaxRpm;
            }

            if (res.ExtraChannels != null)
            {
                for (int e = 0; e < res.ExtraChannels.Length; e++)
                {
                    ExtraChannelCalibrationResult ec = res.ExtraChannels[e];
                    if (ec == null || ec.FanId < 3 || ec.FanId > 6) continue;
                    if (res.TargetFanId != 0 && res.TargetFanId != ec.FanId) continue;
                    FanCurveProfile.SetMinSpinPct(ec.FanId, ec.MinSpinPct);
                    if (!ec.SkippedNoTach && ec.MaxRpm > 0)
                        FanCurveProfile.SetMaxRpm(ec.FanId, ec.MaxRpm);
                }
            }
            FanCurveProfile.LastCalibratedDate = !string.IsNullOrEmpty(res.CalibratedAt)
                ? res.CalibratedAt
                : DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

            if (_controller != null) _controller.InvalidateAppliedCache();
            ApplyFanLayoutMode();
            UpdateCalibrationBadge();
            RefreshAutoTunedCurveAfterCalibration();
            SaveSettings();
            RebuildDriversMenu();
            NotifySafetyTrayAlertIfMinimized(
                "calibration",
                "MiniFanControl — Calibration Complete",
                string.Format("Calibrated spin floors: APU {0}%{1}.",
                    FanCurveProfile.ApuMinSpinPct,
                    _hasDualFans ? string.Format(", Sys {0}%", FanCurveProfile.SysMinSpinPct) : ""),
                ToolTipIcon.Info,
                5);

            if (_activeSetupAssistantDialog != null && !_activeSetupAssistantDialog.IsDisposed)
            {
                _activeSetupAssistantDialog.RefreshCalibBadge();
                _activeSetupAssistantDialog.RefreshLiveReadiness();
            }

            Action pending = _pendingCalibrationAppliedCallback;
            _pendingCalibrationAppliedCallback = null;
            if (pending != null)
            {
                try { pending(); }
                catch (Exception ex) { WatchdogSupervisor.LogWatchdogEvent("Calibration applied callback error: " + ex.Message); }
            }
        }

        private bool _showSetupAssistant
        {
            get { return _settings.ShowSetupAssistant; }
            set { _settings.ShowSetupAssistant = value; }
        }

        internal void ShowSetupAssistantDialog(bool manual)
        {
            if (_isUnitTest) return;
            if (_activeSetupAssistantDialog != null && !_activeSetupAssistantDialog.IsDisposed)
            {
                if (_activeSetupAssistantDialog.WindowState == FormWindowState.Minimized)
                    _activeSetupAssistantDialog.WindowState = FormWindowState.Normal;
                _activeSetupAssistantDialog.BringToFront();
                _activeSetupAssistantDialog.Activate();
                return;
            }

            SetupAssistantDialog dlg = new SetupAssistantDialog(this, _isDarkMode, _themePref, _showSetupAssistant, IsReadOnlyMonitoringMode, () => _lastStatus);
            dlg.FormClosed += (s, ev) =>
            {
                _showSetupAssistant = dlg.ShowOnStartupIfUncalibrated;
                SaveSettings();
                if (ReferenceEquals(_activeSetupAssistantDialog, dlg))
                    _activeSetupAssistantDialog = null;
                try { dlg.Dispose(); } catch { }
            };
            _activeSetupAssistantDialog = dlg;
            dlg.Show(this);
        }

        private void ToggleDualFanMode()
        {
            if (_calibrationRunning)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = "↻ Stop fan calibration before changing 1-Fan / 2-Fan layout";
                return;
            }
            _hasDualFans = !_hasDualFans;
            if (_controller != null) _controller.InvalidateAppliedCache();
            ApplyFanLayoutMode();
            SaveSettings();
            RebuildDriversMenu();
            RefreshStatus();
        }

        private void ApplyFanLayoutMode()
        {
            if (_curveCanvas != null)
            {
                if (!_hasDualFans && _curveCanvas.EditSysFan)
                {
                    _curveCanvas.EditSysFan = false;
                }
                _curveCanvas.ShowSecondaryCurve = _hasDualFans;
                _curveCanvas.Invalidate();
            }
            if (_liveCanvas != null)
            {
                _liveCanvas.HasDualFans = _hasDualFans;
                _liveCanvas.Invalidate();
            }

            if (_tabApuCurveBtn != null && _tabSysCurveBtn != null && _tabLiveGraphBtn != null && _tabPerfGraphBtn != null && _tabOsdConfigBtn != null)
            {
                int exCount = _visibleExtraFanCount;
                if (_basicDashboardMode)
                {
                    _tabLiveGraphBtn.Visible = false;
                    _tabPerfGraphBtn.Visible = false;
                    _tabOsdConfigBtn.Visible = false;
                    if (_basicCalibrateBtn != null)
                    {
                        _basicCalibrateBtn.Location = new Point(S(748), S(8));
                        _basicCalibrateBtn.Size = new Size(S(316), S(28));
                        _basicCalibrateBtn.Visible = true;
                    }
                    const int gap = 4;
                    int totalW = 734;
                    int fanTabs = _hasDualFans ? (2 + exCount) : 1;
                    int totalTabs = fanTabs + (_tabSensorsBtn != null ? 1 : 0);
                    int eachW = (totalW - gap * (totalTabs - 1)) / totalTabs;
                    int curX = 8;
                    _tabApuCurveBtn.Location = new Point(S(curX), S(8));
                    _tabApuCurveBtn.Size = new Size(S(eachW), S(28));
                    _tabApuCurveBtn.Visible = true;
                    curX += eachW + gap;
                    if (_hasDualFans)
                    {
                        _tabSysCurveBtn.Location = new Point(S(curX), S(8));
                        _tabSysCurveBtn.Size = new Size(S(eachW), S(28));
                        _tabSysCurveBtn.Visible = true;
                        curX += eachW + gap;
                        for (int e = 0; e < _tabExtraCurveBtns.Length; e++)
                        {
                            Button eb = _tabExtraCurveBtns[e];
                            if (eb == null) continue;
                            if (e < exCount)
                            {
                                eb.Location = new Point(S(curX), S(8));
                                eb.Size = new Size(S(eachW), S(28));
                                eb.Visible = true;
                                curX += eachW + gap;
                            }
                            else
                            {
                                eb.Visible = false;
                            }
                        }
                    }
                    else
                    {
                        _tabSysCurveBtn.Visible = false;
                        for (int e = 0; e < _tabExtraCurveBtns.Length; e++)
                        {
                            if (_tabExtraCurveBtns[e] != null) _tabExtraCurveBtns[e].Visible = false;
                        }
                    }
                    if (_tabSensorsBtn != null)
                    {
                        int sensW = Math.Max(eachW, (8 + totalW) - curX);
                        _tabSensorsBtn.Location = new Point(S(curX), S(8));
                        _tabSensorsBtn.Size = new Size(S(sensW), S(28));
                        _tabSensorsBtn.Visible = true;
                    }
                }
                else
                {
                    _tabLiveGraphBtn.Visible = true;
                    _tabOsdConfigBtn.Visible = true;
                    if (_basicCalibrateBtn != null) _basicCalibrateBtn.Visible = false;
                    const int gap = 4;
                    int totalW = 1056;
                    int fanTabs = _hasDualFans ? (2 + exCount) : 1;
                    int totalTabs = 3 + (_tabSensorsBtn != null ? 1 : 0) + fanTabs;
                    int eachW = (totalW - gap * (totalTabs - 1)) / totalTabs;
                    int curX = 8;

                    _tabLiveGraphBtn.Location = new Point(S(curX), S(8));
                    _tabLiveGraphBtn.Size = new Size(S(eachW), S(28));
                    curX += eachW + gap;

                    _tabPerfGraphBtn.Location = new Point(S(curX), S(8));
                    _tabPerfGraphBtn.Size = new Size(S(eachW), S(28));
                    _tabPerfGraphBtn.Visible = true;
                    curX += eachW + gap;

                    if (_tabSensorsBtn != null)
                    {
                        _tabSensorsBtn.Location = new Point(S(curX), S(8));
                        _tabSensorsBtn.Size = new Size(S(eachW), S(28));
                        _tabSensorsBtn.Visible = true;
                        curX += eachW + gap;
                    }

                    _tabApuCurveBtn.Location = new Point(S(curX), S(8));
                    _tabApuCurveBtn.Size = new Size(S(eachW), S(28));
                    _tabApuCurveBtn.Visible = true;
                    curX += eachW + gap;

                    if (_hasDualFans)
                    {
                        _tabSysCurveBtn.Location = new Point(S(curX), S(8));
                        _tabSysCurveBtn.Size = new Size(S(eachW), S(28));
                        _tabSysCurveBtn.Visible = true;
                        curX += eachW + gap;
                        for (int e = 0; e < _tabExtraCurveBtns.Length; e++)
                        {
                            Button eb = _tabExtraCurveBtns[e];
                            if (eb == null) continue;
                            if (e < exCount)
                            {
                                eb.Location = new Point(S(curX), S(8));
                                eb.Size = new Size(S(eachW), S(28));
                                eb.Visible = true;
                                curX += eachW + gap;
                            }
                            else
                            {
                                eb.Visible = false;
                            }
                        }
                    }
                    else
                    {
                        _tabSysCurveBtn.Visible = false;
                        for (int e = 0; e < _tabExtraCurveBtns.Length; e++)
                        {
                            if (_tabExtraCurveBtns[e] != null) _tabExtraCurveBtns[e].Visible = false;
                        }
                    }

                    int osdW = Math.Max(eachW, (8 + totalW) - curX);
                    _tabOsdConfigBtn.Location = new Point(S(curX), S(8));
                    _tabOsdConfigBtn.Size = new Size(S(osdW), S(28));
                }
            }

            if (_cpuTile != null && _fan1Tile != null && _fan2Tile != null)
            {
                const int boxW = 257;
                const int boxH = 108;
                const int boxGapX = 6;
                const int row1Y = 7;
                const int row2Y = 119;

                if (_basicDashboardMode)
                {
                    if (_gpuTile != null) _gpuTile.Visible = false;
                    if (_ramTile != null) _ramTile.Visible = false;
                    if (_nvmeTile != null) _nvmeTile.Visible = false;
                    if (_pwrTile != null) _pwrTile.Visible = false;
                    if (_ambientTile != null) _ambientTile.Visible = false;
                    if (_fpsTile != null) _fpsTile.Visible = false;

                    int basicExtraCount = _hasDualFans ? Math.Min(_visibleExtraFanCount, _extraFanTiles.Length) : 0;
                    if (_hasDualFans && basicExtraCount >= 1)
                    {
                        // 3 fans (4 tiles): single crisp 4-column row (CPU + Fan 1 + Fan 2 + Fan 3)
                        // 4-6 fans (5-7 tiles): 2 clean rows (Row 1: CPU + Fans 1..3; Row 2: Fans 4..6)
                        _cpuTile.Location = new Point(S(12), S(row1Y));
                        _cpuTile.Size = new Size(S(boxW), S(boxH));
                        _cpuTile.Visible = true;
                        _fan1Tile.Location = new Point(S(12 + (boxW + boxGapX) * 1), S(row1Y));
                        _fan1Tile.Size = new Size(S(boxW), S(boxH));
                        _fan1Tile.Visible = true;
                        _fan2Tile.Location = new Point(S(12 + (boxW + boxGapX) * 2), S(row1Y));
                        _fan2Tile.Size = new Size(S(boxW), S(boxH));
                        _fan2Tile.Visible = true;

                        for (int e = 0; e < _extraFanTiles.Length; e++)
                        {
                            TelemetryTileControl et = _extraFanTiles[e];
                            if (et == null) continue;
                            if (e < basicExtraCount)
                            {
                                if (e == 0)
                                {
                                    et.Location = new Point(S(12 + (boxW + boxGapX) * 3), S(row1Y));
                                }
                                else
                                {
                                    et.Location = new Point(S(12 + (boxW + boxGapX) * (e - 1)), S(row2Y));
                                }
                                et.Size = new Size(S(boxW), S(boxH));
                                et.Visible = true;
                            }
                            else
                            {
                                et.Visible = false;
                            }
                        }

                        if (basicExtraCount >= 2)
                        {
                            if (_statusCardPanel != null) _statusCardPanel.Height = S(254);
                            SetStatusSummaryRowY(231);
                        }
                        else
                        {
                            if (_statusCardPanel != null) _statusCardPanel.Height = S(144);
                            SetStatusSummaryRowY(121);
                        }
                    }
                    else
                    {
                        if (_hasDualFans)
                        {
                            const int basicW = 344;
                            const int basicGap = 7;
                            _cpuTile.Location = new Point(S(12), S(row1Y));
                            _cpuTile.Size = new Size(S(basicW), S(boxH));
                            _cpuTile.Visible = true;
                            _fan1Tile.Location = new Point(S(12 + basicW + basicGap), S(row1Y));
                            _fan1Tile.Size = new Size(S(basicW), S(boxH));
                            _fan1Tile.Visible = true;
                            _fan2Tile.Location = new Point(S(12 + (basicW + basicGap) * 2), S(row1Y));
                            _fan2Tile.Size = new Size(S(basicW), S(boxH));
                            _fan2Tile.Visible = true;
                        }
                        else
                        {
                            const int basicSingleW = 519;
                            const int basicSingleGap = 8;
                            _cpuTile.Location = new Point(S(12), S(row1Y));
                            _cpuTile.Size = new Size(S(basicSingleW), S(boxH));
                            _cpuTile.Visible = true;
                            _fan1Tile.Location = new Point(S(12 + basicSingleW + basicSingleGap), S(row1Y));
                            _fan1Tile.Size = new Size(S(basicSingleW), S(boxH));
                            _fan1Tile.Visible = true;
                            _fan2Tile.Visible = false;
                        }

                        for (int e = 0; e < _extraFanTiles.Length; e++)
                        {
                            if (_extraFanTiles[e] != null) _extraFanTiles[e].Visible = false;
                        }
                        if (_statusCardPanel != null) _statusCardPanel.Height = S(144);
                        SetStatusSummaryRowY(121);
                    }
                }
                else
                {
                    // Row 1 (Core Silicon & Memory/Storage): 4 equal tiles across x=12..1058
                    _cpuTile.Location = new Point(S(12), S(row1Y));
                    _cpuTile.Size = new Size(S(boxW), S(boxH));
                    _cpuTile.Visible = true;
                    if (_gpuTile != null) { _gpuTile.Location = new Point(S(12 + (boxW + boxGapX) * 1), S(row1Y)); _gpuTile.Size = new Size(S(boxW), S(boxH)); _gpuTile.Visible = true; }
                    if (_ramTile != null) { _ramTile.Location = new Point(S(12 + (boxW + boxGapX) * 2), S(row1Y)); _ramTile.Size = new Size(S(boxW), S(boxH)); _ramTile.Visible = true; }
                    if (_nvmeTile != null) { _nvmeTile.Location = new Point(S(12 + (boxW + boxGapX) * 3), S(row1Y)); _nvmeTile.Size = new Size(S(boxW), S(boxH)); _nvmeTile.Visible = true; }

                    const int row3Y = 232;
                    const int row4Y = 345;
                    const int w3 = 344;
                    const int g3 = 7;
                    const int w2 = 519;
                    const int g2 = 8;

                    if (!_hasDualFans)
                    {
                        // 1-fan system: 2 full 4-column rows (Row 2: Power | Chassis | FPS | APU Fan)
                        if (_pwrTile != null) { _pwrTile.Location = new Point(S(12), S(row2Y)); _pwrTile.Size = new Size(S(boxW), S(boxH)); _pwrTile.Visible = true; }
                        if (_ambientTile != null) { _ambientTile.Location = new Point(S(12 + (boxW + boxGapX) * 1), S(row2Y)); _ambientTile.Size = new Size(S(boxW), S(boxH)); _ambientTile.Visible = true; }
                        if (_fpsTile != null) { _fpsTile.Location = new Point(S(12 + (boxW + boxGapX) * 2), S(row2Y)); _fpsTile.Size = new Size(S(boxW), S(boxH)); _fpsTile.Visible = true; }
                        _fan1Tile.Location = new Point(S(12 + (boxW + boxGapX) * 3), S(row2Y));
                        _fan1Tile.Size = new Size(S(boxW), S(boxH));
                        _fan1Tile.Visible = true;
                        _fan2Tile.Visible = false;
                        for (int e = 0; e < _extraFanTiles.Length; e++)
                        {
                            if (_extraFanTiles[e] != null) _extraFanTiles[e].Visible = false;
                        }
                        if (_statusCardPanel != null) _statusCardPanel.Height = S(254);
                        SetStatusSummaryRowY(231);
                    }
                    else if (_visibleExtraFanCount == 3)
                    {
                        // 5-fan system: 3 exact 4-column rows (12 tiles: Row 2 ends with CPU Fan, Row 3 has Sys Fan + Fans 3..5)
                        if (_pwrTile != null) { _pwrTile.Location = new Point(S(12), S(row2Y)); _pwrTile.Size = new Size(S(boxW), S(boxH)); _pwrTile.Visible = true; }
                        if (_ambientTile != null) { _ambientTile.Location = new Point(S(12 + (boxW + boxGapX) * 1), S(row2Y)); _ambientTile.Size = new Size(S(boxW), S(boxH)); _ambientTile.Visible = true; }
                        if (_fpsTile != null) { _fpsTile.Location = new Point(S(12 + (boxW + boxGapX) * 2), S(row2Y)); _fpsTile.Size = new Size(S(boxW), S(boxH)); _fpsTile.Visible = true; }
                        _fan1Tile.Location = new Point(S(12 + (boxW + boxGapX) * 3), S(row2Y));
                        _fan1Tile.Size = new Size(S(boxW), S(boxH));
                        _fan1Tile.Visible = true;

                        _fan2Tile.Location = new Point(S(12), S(row3Y));
                        _fan2Tile.Size = new Size(S(boxW), S(boxH));
                        _fan2Tile.Visible = true;
                        for (int e = 0; e < _extraFanTiles.Length; e++)
                        {
                            TelemetryTileControl exTile = _extraFanTiles[e];
                            if (exTile == null) continue;
                            if (e < 3)
                            {
                                exTile.Location = new Point(S(12 + (boxW + boxGapX) * (e + 1)), S(row3Y));
                                exTile.Size = new Size(S(boxW), S(boxH));
                                exTile.Visible = true;
                            }
                            else
                            {
                                exTile.Visible = false;
                            }
                        }
                        if (_statusCardPanel != null) _statusCardPanel.Height = S(368);
                        SetStatusSummaryRowY(345);
                    }
                    else
                    {
                        // 2-fan, 3-fan, 4-fan, and 6-fan systems:
                        // Row 2: 3 full-width tiles (Power | Chassis | FPS @ 344px each)
                        if (_pwrTile != null) { _pwrTile.Location = new Point(S(12), S(row2Y)); _pwrTile.Size = new Size(S(w3), S(boxH)); _pwrTile.Visible = true; }
                        if (_ambientTile != null) { _ambientTile.Location = new Point(S(12 + (w3 + g3) * 1), S(row2Y)); _ambientTile.Size = new Size(S(w3), S(boxH)); _ambientTile.Visible = true; }
                        if (_fpsTile != null) { _fpsTile.Location = new Point(S(12 + (w3 + g3) * 2), S(row2Y)); _fpsTile.Size = new Size(S(w3), S(boxH)); _fpsTile.Visible = true; }

                        if (_visibleExtraFanCount == 0)
                        {
                            // 2 fans: Row 3 has 2 roomy tiles (CPU/APU Fan | Sys Fan @ 519px each)
                            _fan1Tile.Location = new Point(S(12), S(row3Y));
                            _fan1Tile.Size = new Size(S(w2), S(boxH));
                            _fan1Tile.Visible = true;
                            _fan2Tile.Location = new Point(S(12 + w2 + g2), S(row3Y));
                            _fan2Tile.Size = new Size(S(w2), S(boxH));
                            _fan2Tile.Visible = true;
                            for (int e = 0; e < _extraFanTiles.Length; e++)
                            {
                                if (_extraFanTiles[e] != null) _extraFanTiles[e].Visible = false;
                            }
                            if (_statusCardPanel != null) _statusCardPanel.Height = S(368);
                            SetStatusSummaryRowY(345);
                        }
                        else if (_visibleExtraFanCount == 1)
                        {
                            // 3 fans: Row 3 has 3 equal tiles (CPU/APU Fan | Sys Fan | Fan 3 @ 344px each)
                            _fan1Tile.Location = new Point(S(12), S(row3Y));
                            _fan1Tile.Size = new Size(S(w3), S(boxH));
                            _fan1Tile.Visible = true;
                            _fan2Tile.Location = new Point(S(12 + (w3 + g3) * 1), S(row3Y));
                            _fan2Tile.Size = new Size(S(w3), S(boxH));
                            _fan2Tile.Visible = true;
                            for (int e = 0; e < _extraFanTiles.Length; e++)
                            {
                                TelemetryTileControl exTile = _extraFanTiles[e];
                                if (exTile == null) continue;
                                if (e == 0)
                                {
                                    exTile.Location = new Point(S(12 + (w3 + g3) * 2), S(row3Y));
                                    exTile.Size = new Size(S(w3), S(boxH));
                                    exTile.Visible = true;
                                }
                                else
                                {
                                    exTile.Visible = false;
                                }
                            }
                            if (_statusCardPanel != null) _statusCardPanel.Height = S(368);
                            SetStatusSummaryRowY(345);
                        }
                        else if (_visibleExtraFanCount == 2)
                        {
                            // 4 fans: Row 3 has 4 equal tiles (CPU/APU Fan | Sys Fan | Fan 3 | Fan 4 @ 257px each)
                            _fan1Tile.Location = new Point(S(12), S(row3Y));
                            _fan1Tile.Size = new Size(S(boxW), S(boxH));
                            _fan1Tile.Visible = true;
                            _fan2Tile.Location = new Point(S(12 + (boxW + boxGapX) * 1), S(row3Y));
                            _fan2Tile.Size = new Size(S(boxW), S(boxH));
                            _fan2Tile.Visible = true;
                            for (int e = 0; e < _extraFanTiles.Length; e++)
                            {
                                TelemetryTileControl exTile = _extraFanTiles[e];
                                if (exTile == null) continue;
                                if (e < 2)
                                {
                                    exTile.Location = new Point(S(12 + (boxW + boxGapX) * (e + 2)), S(row3Y));
                                    exTile.Size = new Size(S(boxW), S(boxH));
                                    exTile.Visible = true;
                                }
                                else
                                {
                                    exTile.Visible = false;
                                }
                            }
                            if (_statusCardPanel != null) _statusCardPanel.Height = S(368);
                            SetStatusSummaryRowY(345);
                        }
                        else
                        {
                            // 6 fans: Row 3 has 3 fans (Fan 1..3 @ 344px) and Row 4 has 3 fans (Fan 4..6 @ 344px)
                            _fan1Tile.Location = new Point(S(12), S(row3Y));
                            _fan1Tile.Size = new Size(S(w3), S(boxH));
                            _fan1Tile.Visible = true;
                            _fan2Tile.Location = new Point(S(12 + (w3 + g3) * 1), S(row3Y));
                            _fan2Tile.Size = new Size(S(w3), S(boxH));
                            _fan2Tile.Visible = true;
                            for (int e = 0; e < _extraFanTiles.Length; e++)
                            {
                                TelemetryTileControl exTile = _extraFanTiles[e];
                                if (exTile == null) continue;
                                if (e == 0)
                                {
                                    exTile.Location = new Point(S(12 + (w3 + g3) * 2), S(row3Y));
                                    exTile.Size = new Size(S(w3), S(boxH));
                                    exTile.Visible = true;
                                }
                                else
                                {
                                    exTile.Location = new Point(S(12 + (w3 + g3) * (e - 1)), S(row4Y));
                                    exTile.Size = new Size(S(w3), S(boxH));
                                    exTile.Visible = true;
                                }
                            }
                            if (_statusCardPanel != null) _statusCardPanel.Height = S(481);
                            SetStatusSummaryRowY(458);
                        }
                    }
                }

                // Layout & visibility of adaptive extra manual fan sliders
                // Single extra fan (3-fan desktop/NAS): full-width row matching CPU Fan & Sys Fan alignment.
                // 2..4 extra fans (4..6-fan NAS): compact 2-column rows below Sys Fan slider.
                bool singleFullWidthExtra = (_visibleExtraFanCount == 1);
                for (int e = 0; e < _extraFanSliders.Length; e++)
                {
                    bool showEx = (!_basicDashboardMode && e < _visibleExtraFanCount);
                    if (singleFullWidthExtra && e == 0)
                    {
                        int baseY = 82;
                        if (_extraFanSliderLabels[e] != null)
                        {
                            _extraFanSliderLabels[e].Location = new Point(S(12), S(baseY + 4));
                            _extraFanSliderLabels[e].Size = new Size(S(118), S(24));
                            _extraFanSliderLabels[e].Visible = showEx;
                        }
                        if (_extraFanSliders[e] != null)
                        {
                            _extraFanSliders[e].Location = new Point(S(134), S(baseY));
                            _extraFanSliders[e].Size = new Size(S(758), S(32));
                            _extraFanSliders[e].Visible = showEx;
                        }
                        if (_extraFanSliderPcts[e] != null)
                        {
                            _extraFanSliderPcts[e].Location = new Point(S(898), S(baseY + 4));
                            _extraFanSliderPcts[e].Size = new Size(S(72), S(24));
                            _extraFanSliderPcts[e].Visible = showEx;
                        }
                        if (_extraFanAutoBtns[e] != null)
                        {
                            _extraFanAutoBtns[e].Location = new Point(S(978), S(baseY + 2));
                            _extraFanAutoBtns[e].Size = new Size(S(86), S(28));
                            _extraFanAutoBtns[e].Visible = showEx;
                        }
                        continue;
                    }
                    int row = e / 2;
                    int col = e % 2;
                    int baseX = col == 0 ? 12 : 548;
                    int rowY = 82 + row * 34;
                    if (_extraFanSliderLabels[e] != null)
                    {
                        _extraFanSliderLabels[e].Location = new Point(S(baseX), S(rowY + 4));
                        _extraFanSliderLabels[e].Size = new Size(S(96), S(22));
                        _extraFanSliderLabels[e].Visible = showEx;
                    }
                    if (_extraFanSliders[e] != null)
                    {
                        _extraFanSliders[e].Location = new Point(S(baseX + 100), S(rowY));
                        _extraFanSliders[e].Size = new Size(S(280), S(30));
                        _extraFanSliders[e].Visible = showEx;
                    }
                    if (_extraFanSliderPcts[e] != null)
                    {
                        _extraFanSliderPcts[e].Location = new Point(S(baseX + 384), S(rowY + 4));
                        _extraFanSliderPcts[e].Size = new Size(S(56), S(22));
                        _extraFanSliderPcts[e].Visible = showEx;
                    }
                    if (_extraFanAutoBtns[e] != null)
                    {
                        _extraFanAutoBtns[e].Location = new Point(S(baseX + 444), S(rowY + 2));
                        _extraFanAutoBtns[e].Size = new Size(S(72), S(26));
                        _extraFanAutoBtns[e].Visible = showEx;
                    }
                }
            }

            UpdateWriteControlEnabledStates();

            UpdateCurveTabStyles();
            UpdateCurveHint();
            UpdateCalibrationBadge();
        }

        private void SetStatusSummaryRowY(int logicalY)
        {
            int sy = S(logicalY);
            if (_statusModeStaticLbl != null) _statusModeStaticLbl.Location = new Point(S(12), sy);
            if (_modeLabel != null) _modeLabel.Location = new Point(S(62), sy);
            if (_statusApuStaticLbl != null) _statusApuStaticLbl.Location = new Point(S(332), sy);
            if (_pct1Label != null) _pct1Label.Location = new Point(S(400), sy);
            if (_statusSysStaticLbl != null) _statusSysStaticLbl.Location = new Point(S(630), sy);
            if (_pct2Label != null) _pct2Label.Location = new Point(S(716), sy);
            if (_extraFansLabel != null) _extraFansLabel.Location = new Point(S(840), sy);
        }

        private static ToolStripMenuItem AddToolMenuItem(ContextMenuStrip menu, string text, string tooltip, EventHandler onClick)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(text, null, onClick);
            if (!string.IsNullOrEmpty(tooltip))
            {
                item.ToolTipText = tooltip;
                item.AutoToolTip = false;
            }
            menu.Items.Add(item);
            return item;
        }

        private ContextMenuStrip CreateDriversAndToolsMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ShowItemToolTips = true;
            bool svcInstalled = !_isUnitTest && WindowsServiceHost.IsServiceInstalled();

            AddToolMenuItem(menu,
                "✨ First-Time Setup Assistant & Auto-Tune Guide...",
                "Opens the 2-step guided setup to calibrate your fan spin-up floor and generate an Auto-Tuned curve.\r\n⚠ Fans drop to 0 RPM briefly during calibration — best run when your PC is idle.",
                (s, e) => ShowSetupAssistantDialog(true));
            AddToolMenuItem(menu,
                (_sensorsTable != null && _sensorsTable.IsPoppedOut)
                    ? "↙ Dock Live Sensors Table Back Into Main Window"
                    : "⧉ Pop Out Live Sensors Table (HWiNFO64 Style)...",
                "Detaches the live Current / Min / Max / Avg hardware sensors table into its own resizable window (ideal for a 2nd monitor).",
                (s, e) => ToggleSensorsPopOut());
            AddToolMenuItem(menu,
                (_liveCanvas != null && _liveCanvas.IsPoppedOut)
                    ? "↙ Dock Live Trend Graph Back Into Main Window"
                    : "⧉ Pop Out Live Trend Graph...",
                "Detaches the multi-sensor historical Live Trend chart into its own resizable floating window.",
                (s, e) => ToggleLiveTrendPopOut());
            AddToolMenuItem(menu,
                (_perfCanvas != null && _perfCanvas.IsPoppedOut)
                    ? "↙ Dock Live Performance Graph Back Into Main Window"
                    : "⧉ Pop Out Live Performance Graph...",
                "Detaches the real-time FPS & frametime Live Performance chart into its own resizable floating window.",
                (s, e) => ToggleLivePerfPopOut());
            menu.Items.Add(new ToolStripSeparator());

            string calMenuLabel = string.IsNullOrEmpty(FanCurveProfile.LastCalibratedDate)
                ? "Calibrate Fans (Not Yet Calibrated — Default 30% Min)..."
                : string.Format("Calibrate Fans (✓ Last: {0} • Min {1}%)...",
                    FanCurveProfile.LastCalibratedDate, FanCurveProfile.ApuMinSpinPct);
            AddToolMenuItem(menu,
                calMenuLabel,
                "Measures each fan's real minimum spin-up PWM floor (+2% safety margin) and max RPM.\r\n⚠ Fans drop to 0 RPM briefly per pass — run when idle with no games or heavy tasks running.",
                (s, e) => RunGuiFanCalibration());

            string layoutLabel = _hasDualFans
                ? "Fan Layout: 2 Fans (APU + Sys) — Click for 1-Fan Mode"
                : "Fan Layout: 1 Fan (APU Only) — Click for 2-Fan Mode";
            AddToolMenuItem(menu,
                layoutLabel,
                "Switch between dual-fan layout (APU cooler + RAM/NVMe Sys fan) and single-fan Mini PC layout.",
                (s, e) => ToggleDualFanMode());
            if (_demoMode && _demo != null)
            {
                ToolStripMenuItem demoLayoutSub = new ToolStripMenuItem(string.Format("🧪 Demo Fan Layout ({0})", _demo.SimulatedLayoutName));
                demoLayoutSub.ToolTipText = "Preview how MiniFanControl renders 2-fan Mini PCs vs 3-fan, 4-fan (PWM-only PCIe), and 6-fan NAS chassis in Demo Mode.";
                demoLayoutSub.AutoToolTip = false;
                int[] demoCounts = new int[] { 2, 3, 4, 6 };
                string[] demoLabels = new string[]
                {
                    "2-Fan Mini PC (Standard APU + Sys)",
                    "3-Fan NAS (AOOSTAR WTR MAX — APU + SSD + HDD Bay)",
                    "4-Fan NAS (Minisforum N5 — + PWM-Only PCIe Fan)",
                    "6-Fan NAS Workstation (APU + Sys + 2x HDD + PCIe + Rear)"
                };
                for (int d = 0; d < demoCounts.Length; d++)
                {
                    int targetCount = demoCounts[d];
                    ToolStripMenuItem dItem = new ToolStripMenuItem(demoLabels[d], null, (s, e) =>
                    {
                        _demo.SimulatedFanCount = targetCount;
                        if (targetCount >= 2 && !_hasDualFans)
                        {
                            _hasDualFans = true;
                            if (_controller != null) _controller.HasDualFans = true;
                            ApplyFanLayoutMode();
                        }
                        RebuildDriversMenu();
                        RefreshStatus();
                    });
                    dItem.Checked = (_demo.SimulatedFanCount == targetCount);
                    demoLayoutSub.DropDownItems.Add(dItem);
                }
                menu.Items.Add(demoLayoutSub);
            }
            menu.Items.Add(new ToolStripSeparator());

            string osdToggleLabel = _showOverlay ? "Hide In-Game OSD Overlay" : "Show In-Game OSD Overlay";
            AddToolMenuItem(menu,
                osdToggleLabel,
                "Show or hide the hook-free floating In-Game OSD overlay (hotkey: Ctrl+Alt+F9).",
                (s, e) =>
                {
                    if (_showOverlayCb != null) _showOverlayCb.Checked = !_showOverlayCb.Checked;
                    else SetOverlayVisible(!_showOverlay);
                });

            string osdStyleLabel = _osd.VerticalLayout
                ? "OSD Layout: Vertical Stack — Click for Horizontal Bar"
                : "OSD Layout: Horizontal Bar — Click for Vertical Stack";
            AddToolMenuItem(menu,
                osdStyleLabel,
                "Toggle the In-Game OSD between a compact Vertical Stack and a wide top/bottom Horizontal Bar.",
                (s, e) => ToggleOverlayLayoutStyle());

            string osdLockLabel = _lockOverlay
                ? "Unlock OSD Overlay (Allow Mouse Drag)"
                : "Lock OSD Overlay (Click-Through Mode)";
            AddToolMenuItem(menu,
                osdLockLabel,
                "When locked, mouse clicks pass straight through the OSD to your game. Unlock to reposition it by dragging.",
                (s, e) =>
                {
                    if (_lockOverlayCb != null) _lockOverlayCb.Checked = !_lockOverlayCb.Checked;
                    else SetOverlayLocked(!_lockOverlay);
                });

            AddToolMenuItem(menu,
                "Configure OSD Overlay Studio...",
                "Jump to the OSD Studio tab to choose visible sensors, graph modes, scale tier (100%–185%), opacity, and quick snaps.",
                (s, e) => OpenOsdConfigTab());
            menu.Items.Add(new ToolStripSeparator());

            string resetPeaksLabel = _sessionStats.SampleCount > 0
                ? string.Format("Reset Session Peaks (Max CPU {0}°C • iGPU {1}°C • NVMe {2}°C • {3}W)",
                    _sessionStats.MaxCpuTemp, _sessionStats.MaxGpuTemp, _sessionStats.MaxNvmeTemp, _sessionStats.MaxPowerWatts)
                : "Reset Session Peak (Max °C / W) Stats";
            AddToolMenuItem(menu,
                resetPeaksLabel,
                "Clears recorded session Min / Avg / Peak temperatures, power, FPS lows, and RPM stats.",
                (s, e) => ResetSessionPeaks());

            string exportCsvLabel = string.Format("📊 Export Session Telemetry (CSV / JSONL — {0} samples)...", _sessionStats.LoggedRecordCount);
            AddToolMenuItem(menu,
                exportCsvLabel,
                "Saves all recorded live telemetry samples from this session to a CSV or JSONL file for Excel or benchmark analysis.",
                (s, e) => ExportSessionTelemetryToCsv());

            int trackedRuns = _sessionStats.GetRunHistory(true).Count;
            string summaryLabel = trackedRuns > 0
                ? string.Format("📋 Gaming & Thermal Session Summary ({0} run{1})...", trackedRuns, trackedRuns == 1 ? "" : "s")
                : "📋 Gaming & Thermal Session Summary Report...";
            AddToolMenuItem(menu,
                summaryLabel,
                "Views or exports a structured summary of session peaks/averages, thermal safety events, and per-game Run History (.txt / .json).",
                (s, e) => ShowAndExportSessionSummaryReport());

            if (_sessionLogger.IsLogging)
            {
                string stopLogLabel = string.Format("⏹ Stop Live Disk Log ({0} • {1} rows)",
                    _sessionLogger.ActiveFormat == SessionLogFormat.Jsonl ? "JSONL" : "CSV",
                    _sessionLogger.WrittenSampleCount);
                AddToolMenuItem(menu,
                    stopLogLabel,
                    "Flushes and closes the active continuous telemetry log file:\r\n" + (_sessionLogger.ActiveFilePath ?? ""),
                    (s, e) => ToggleContinuousSessionLogging(_sessionLogger.ActiveFormat));
            }
            else
            {
                ToolStripMenuItem diskLogSub = new ToolStripMenuItem("⏺ Start Continuous Disk Session Log");
                diskLogSub.ToolTipText = "Streams live telemetry samples to disk in CSV or JSONL with automatic 10 MB / daily rotation & 10-file retention under %LocalAppData%\\MiniFanControl\\logs\\.";
                diskLogSub.AutoToolTip = false;
                diskLogSub.DropDownItems.Add("CSV Log (.csv — Excel / CapFrameX compatible)", null, (s, e) => ToggleContinuousSessionLogging(SessionLogFormat.Csv));
                diskLogSub.DropDownItems.Add("JSONL Log (.jsonl — Grafana / scripts)", null, (s, e) => ToggleContinuousSessionLogging(SessionLogFormat.Jsonl));
                diskLogSub.DropDownItems.Add(new ToolStripSeparator());
                diskLogSub.DropDownItems.Add("📂 Open Session Logs Folder...", null, (s, e) => OpenSessionLogsFolder());
                diskLogSub.DropDownItems.Add("🗑 Clear Saved Session Logs...", null, (s, e) => ClearSavedSessionLogs());
                menu.Items.Add(diskLogSub);
            }

            string mqttLabel = _settings.Mqtt.Enabled
                ? string.Format("📡 MQTT & Home Assistant ({0})...", _mqttPublisher.GetStatusSummary())
                : "📡 MQTT & Home Assistant Telemetry (Disabled)...";
            AddToolMenuItem(menu,
                mqttLabel,
                "Configure opt-in read-only MQTT 3.1.1 telemetry publishing & Home Assistant Auto-Discovery (shared by GUI and MiniFanControlService).",
                (s, e) => ShowMqttSettingsDialog());

            AddToolMenuItem(menu,
                "✨ Auto-Tune Optimal Fan Curve (from Telemetry & Calibration)...",
                "Synthesizes a quiet 5-point fan curve around your calibrated spin floor and current BIOS TDP envelope.\r\n⚠ Best run when your PC is idle so your idle thermal baseline is accurate.",
                (s, e) => RunAutoTuneCurveInteractive(this, false));

            AddToolMenuItem(menu,
                _basicDashboardMode ? "✦ Switch to Advanced Dashboard (Full 8 Sensors & OSD Studio)" : "◉ Switch to Basic Dashboard (3-Tile Essentials)",
                "Toggles between Basic Mode (CPU + Fan tiles, simplified curve, Calibrate & Auto-Tune) and Advanced Mode (all 8 sensors, Live Trend, Perf, OSD Studio & manual sliders).",
                (s, e) => SetBasicDashboardMode(!_basicDashboardMode, true));

            AddToolMenuItem(menu,
                "💾 Export Active Fan Curve to JSON File...",
                "Saves the active APU + Sys curve to a shareable versioned .json file (schemaVersion 1) with hardware & calibration metadata.",
                (s, e) => ExportCurveToJsonFile());

            AddToolMenuItem(menu,
                "📂 Import Fan Curve from JSON File...",
                "Loads a shared MiniFanControl curve (.json) file and automatically clamps non-zero points to your local calibrated anti-stall floor.",
                (s, e) => ImportCurveFromJsonFile());

            AddToolMenuItem(menu,
                "📋 Copy Active Fan Curve to Clipboard (Share Curve)...",
                "Copies your active APU & Sys fan curve points to the clipboard so you can back them up or share them.",
                (s, e) => CopyCurveToClipboard());

            AddToolMenuItem(menu,
                "📥 Import Fan Curve from Clipboard...",
                "Loads a shared MiniFanControl fan curve from your clipboard.",
                (s, e) => ImportCurveFromClipboard());

            string safeExitLabel = string.Format("Exit Safety: Restore BIOS Auto on Close ({0})",
                _restoreAutoOnExit ? "✓ Enabled" : "Disabled (Keep Custom PWM)");
            string safeExitTip = svcInstalled
                ? "Applies when fully closing MiniFanControl WITHOUT Background Service Mode.\r\n" +
                  "• Background Service Mode is INSTALLED, so closing the GUI hands\r\n  control back to the low-RAM service instead of resetting to BIOS Auto.\r\n" +
                  "• If Service Mode is removed: Enabled restores safe BIOS Auto on exit."
                : "Controls what happens when MiniFanControl completely exits (not minimized).\r\n" +
                  "• Enabled (Recommended): Restores safe BIOS Auto fan control on exit/crash.\r\n" +
                  "• Disabled: Leaves your last manual/curve PWM active after exit.";
            AddToolMenuItem(menu, safeExitLabel, safeExitTip, (s, e) =>
            {
                _restoreAutoOnExit = !_restoreAutoOnExit;
                SaveSettings();
                RebuildDriversMenu();
                _statusBarLabel.Text = _restoreAutoOnExit
                    ? "✓ Exit Safety enabled: fans restore to BIOS Auto on close"
                    : "ℹ Exit Safety disabled: custom/manual PWM persists after close";
            });

            string closeToTrayLabel = string.Format("Window Close: Minimize to System Tray ({0})",
                _closeToTray ? "✓ Enabled (Keep Curves)" : "Disabled (Close Exits)");
            string closeToTrayTip = "Controls what clicking the window 'X' button does (same setting as the Options checkbox).\r\n• Enabled: Hides the full GUI into the system tray so tray temps, OSD, and curves stay live.\r\n• Disabled: Fully exits the GUI (hands off to Background Service Mode if installed, otherwise follows Exit Safety).";
            AddToolMenuItem(menu, closeToTrayLabel, closeToTrayTip, (s, e) =>
            {
                _closeToTray = !_closeToTray;
                if (_trayCb != null) _trayCb.Checked = _closeToTray;
                SaveSettings();
                RebuildDriversMenu();
                _statusBarLabel.Text = _closeToTray
                    ? "✓ Close to Tray enabled: 'X' keeps curves running in background"
                    : "ℹ Close to Tray disabled: 'X' exits app and restores BIOS Auto";
            });

            string silentSleepLabel = string.Format("Sleep Behavior: Silent Standby Coast-Down ({0})",
                _silentSleepStandby ? "✓ Silent Zero-RPM (No Kickstart)" : "BIOS Auto (2-4s Kickstart)");
            AddToolMenuItem(menu,
                silentSleepLabel,
                "Controls fan behavior when Windows enters Sleep / Modern Standby.\r\n• Silent Zero-RPM: Gently coasts fans down without a noisy 2–4s BIOS fan burst.\r\n• BIOS Auto: Hands fans straight back to motherboard firmware during sleep.",
                (s, e) =>
                {
                    _silentSleepStandby = !_silentSleepStandby;
                    SaveSettings();
                    RebuildDriversMenu();
                    _statusBarLabel.Text = _silentSleepStandby
                        ? "✓ Silent Standby active: fans gently coast to 0% with no 2-4s kickstart burst"
                        : "ℹ BIOS Auto Standby active: motherboard firmware manages sleep with 2-4s burst";
                });

            string hotkeysLabel = string.Format("Global Hotkeys Ctrl+Alt+F9..F12 ({0})",
                _enableGlobalHotkeys ? "✓ Enabled" : "Disabled");
            AddToolMenuItem(menu,
                hotkeysLabel,
                "Enables system-wide shortcuts while gaming: Ctrl+Alt+F9 (OSD), F10 (Balanced), F11 (Performance), F12 (Silent / Reset Auto).",
                (s, e) =>
                {
                    _enableGlobalHotkeys = !_enableGlobalHotkeys;
                    UpdateGlobalHotkeysRegistration();
                    SaveSettings();
                    RebuildDriversMenu();
                    _statusBarLabel.Text = _enableGlobalHotkeys
                        ? "✓ Global hotkeys enabled (Ctrl+Alt+F9..F12)"
                        : "ℹ Global hotkeys disabled";
                });

            string demoLabel = string.Format("Offline Demo / Simulation Mode ({0})", _demoMode ? "✓ Active" : "Disabled");
            AddToolMenuItem(menu,
                demoLabel,
                "Runs synthetic sensors and simulated fans without touching real hardware — useful for testing curves, OSD, and themes safely.",
                (s, e) =>
                {
                    if (_calibrationRunning)
                    {
                        if (_statusBarLabel != null)
                            _statusBarLabel.Text = "↻ Stop fan calibration before toggling Offline Demo Mode";
                        return;
                    }
                    _demoMode = !_demoMode;
                    if (_controller != null) _controller.ClearStaleWriteErrors();
                    UpdateReadOnlyUiState();
                    SaveSettings();
                    RebuildDriversMenu();
                    _statusBarLabel.Text = _demoMode
                        ? "ℹ Offline Demo Mode active (synthetic telemetry)"
                        : (IsReadOnlyMonitoringMode
                            ? "👁️ Safe Read-Only Monitoring Mode active (unverified hardware)"
                            : "✓ Hardware Mode active (direct EC registers)");
                    RefreshStatus();
                });

            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem profileSubMenu = new ToolStripMenuItem("Hardware Profile && EC Target");
            profileSubMenu.ToolTipText = "View or override the detected Mini PC hardware profile and EC/Super I/O register map (Auto-Detect is recommended).";
            profileSubMenu.AutoToolTip = false;
            bool isAuto = string.IsNullOrEmpty(_profileOverrideId) || _profileOverrideId.Equals("auto", StringComparison.OrdinalIgnoreCase);
            string autoTitle = string.Format("Auto-Detect: {0} (Active)", _sysInfo.MatchedProfile.DisplayName);
            ToolStripMenuItem autoItem = new ToolStripMenuItem(autoTitle, null, (s, e) => SetHardwareProfile("auto"));
            if (isAuto) autoItem.Checked = true;
            profileSubMenu.DropDownItems.Add(autoItem);
            profileSubMenu.DropDownItems.Add(new ToolStripSeparator());
            if (DeviceProfile.CustomProfile != null)
            {
                string custId = DeviceProfile.CustomProfile.Id;
                string custTitle = "★ " + DeviceProfile.CustomProfile.DisplayName;
                ToolStripMenuItem custItem = new ToolStripMenuItem(custTitle, null, (s, e) => SetHardwareProfile(custId));
                if (!isAuto && _sysInfo.MatchedProfile.Id == custId) custItem.Checked = true;
                profileSubMenu.DropDownItems.Add(custItem);
                profileSubMenu.DropDownItems.Add(new ToolStripSeparator());
            }
            List<DeviceProfile> extProfiles = ExternalProfileRegistry.GetLoadedProfiles();
            if (extProfiles != null && extProfiles.Count > 0)
            {
                for (int ei = 0; ei < extProfiles.Count; ei++)
                {
                    DeviceProfile ep = extProfiles[ei];
                    string epid = ep.Id;
                    ToolStripMenuItem epItem = new ToolStripMenuItem("📦 " + ep.DisplayName, null, (s, e) => SetHardwareProfile(epid));
                    if (!isAuto && _sysInfo.MatchedProfile.Id == epid) epItem.Checked = true;
                    profileSubMenu.DropDownItems.Add(epItem);
                }
                profileSubMenu.DropDownItems.Add(new ToolStripSeparator());
            }
            foreach (DeviceProfile dp in DeviceProfile.KnownProfiles)
            {
                string pid = dp.Id;
                ToolStripMenuItem dpItem = new ToolStripMenuItem(dp.DisplayName, null, (s, e) => SetHardwareProfile(pid));
                if (!isAuto && _sysInfo.MatchedProfile.Id == pid) dpItem.Checked = true;
                profileSubMenu.DropDownItems.Add(dpItem);
            }
            menu.Items.Add(profileSubMenu);

            if (IsReadOnlyMonitoringMode && _hw != null && _hw.SuperIoBaseAddr != 0 && HardwareBackend.IsSupportedStandardSuperIoChip(_hw.SuperIoChipId))
            {
                string chipLabel = HardwareBackend.GetSuperIoChipDisplayName(_hw.SuperIoChipId, _sysInfo);
                AddToolMenuItem(menu,
                    string.Format("🔓 Verify && Enable Standard Super I/O Control ({0} — Safe Pairing Test)...", chipLabel),
                    "Runs a non-destructive per-channel pairing test on your standard Super I/O chip (captures BIOS state, verifies PWM response, restores BIOS) to unlock independent multi-fan control.",
                    (s, e) => RunInteractiveSuperIoPairingUnlock());
            }
            else if (IsReadOnlyMonitoringMode && _hw != null && _hw.Profile != null &&
                (_hw.Profile.TrustLevel == ProfileTrustLevel.CommunityExternal || _hw.Profile.TrustLevel == ProfileTrustLevel.UserCreated))
            {
                AddToolMenuItem(menu,
                    string.Format("🔓 Unlock Experimental Control for '{0}' (SHA-256 + DMI Bound)...", _hw.Profile.Id),
                    "Explicitly authorizes active fan writes for this community or scanned profile on this motherboard only (auto-revokes if the JSON changes).",
                    (s, e) => RunInteractiveExternalProfileUnlock());
            }
            else if (!IsReadOnlyMonitoringMode && _hw != null && _hw.Profile != null &&
                (_hw.Profile.TrustLevel == ProfileTrustLevel.VerifiedStandardSuperIo || _hw.Profile.TrustLevel == ProfileTrustLevel.UserAuthorizedExternal))
            {
                AddToolMenuItem(menu,
                    "🔒 Revoke Local Control Unlock (Return to Safe Read-Only)",
                    "Restores BIOS Auto and revokes local Tier 2 / Tier 3 write authorization on this motherboard.",
                    (s, e) => RevokeLocalHardwareUnlock());
            }

            menu.Items.Add(new ToolStripSeparator());

            AddToolMenuItem(menu,
                "Export Hardware && EC Probe Report (for HX 370 / New PCs)...",
                "Saves a full 256-byte EC/Super I/O diagnostic dump (ec-probe-report.txt) for troubleshooting or verifying new Mini PCs.",
                (s, e) => ExportHardwareProbeReport());

            AddToolMenuItem(menu,
                "🔬 EC Motherboard Telemetry && Differential Scanner (Tier 2 Discovery)...",
                "Interactive scanner that watches EC registers change under load to discover fan/sensor offsets on new Mini PC models.",
                (s, e) => ShowEcDifferentialScannerDialog());

            AddToolMenuItem(menu,
                "🚀 Submit Hardware Profile to GitHub (1-Click)...",
                "Generates a PII-redacted hardware JSON report and opens a pre-filled GitHub Issue to request native support for your Mini PC.",
                (s, e) => SubmitHardwareProfileOnline());

            AddToolMenuItem(menu,
                "Detected Hardware && Multi-Model Info...",
                "Displays your detected motherboard DMI info, active EC/Super I/O controller, and supported Ryzen Mini PC models.",
                (s, e) => ShowHardwareCompatibilityDialog());

            menu.Items.Add(new ToolStripSeparator());
            AddToolMenuItem(menu,
                "GMKtec Official Drivers && Manuals (K12 / Mini PCs)...",
                "Opens GMKtec's official driver and BIOS downloads page in your web browser.",
                (s, e) => OpenUrlSafe(URL_GMKTEC_DRIVERS));

            AddToolMenuItem(menu,
                "AMD Software: Adrenalin && Chipset Drivers...",
                "Opens AMD's official Adrenalin & Ryzen chipset driver downloads page in your web browser.",
                (s, e) => OpenUrlSafe(URL_AMD_DRIVERS));

            menu.Items.Add(new ToolStripSeparator());
            AddToolMenuItem(menu,
                "🛡️ Kernel Driver && HVCI Security Status...",
                "Inspect active driver (PawnIO HVCI-safe / InpOut64 / Read-Only), SHA256 pin verification, and EC mutex status.",
                (s, e) => ShowKernelDriverSecurityDialog());

            string svcMenuText = svcInstalled
                ? (_servicePausedByGui || _serviceResumeOnExit
                    ? "⚙ Background Service Mode (Active — Resumes on Close)..."
                    : "⚙ Background Service Mode (Installed)...")
                : "⚙ Enable Background Service Mode (Zero-UI / Boot Autostart)...";
            ToolStripMenuItem svcModeItem = AddToolMenuItem(menu,
                svcMenuText,
                "Runs your saved curves headlessly as a Windows Service (~3–5 MB RAM,\r\n" +
                "0% CPU) starting at Windows boot.\r\n" +
                "• Unlike 'Minimize to Tray', you can fully close the GUI and curves keep running.\r\n" +
                "• Opening the GUI pauses the service; closing it hands control right back.",
                (s, e) => ToggleBackgroundServiceMode());
            svcModeItem.Checked = svcInstalled;

            ToolStripMenuItem acPauseItem = AddToolMenuItem(menu,
                "🎮 Auto-Pause for Anti-Cheat (EAC / BattlEye)",
                "Automatically restores BIOS Auto (and unloads legacy non-PawnIO drivers) whenever Easy Anti-Cheat or BattlEye is running, then resumes curves on exit.",
                (s, e) =>
                {
                    _settings.AutoPauseForAntiCheat = !_settings.AutoPauseForAntiCheat;
                    _antiCheatMonitor.Enabled = _settings.AutoPauseForAntiCheat;
                    SaveSettings();
                    RebuildDriversMenu();
                    if (_statusBarLabel != null)
                    {
                        _statusBarLabel.Text = _settings.AutoPauseForAntiCheat
                            ? "✓ Anti-Cheat Safe Auto-Pause enabled (restores BIOS Auto & unloads legacy driver during EAC/BattlEye)"
                            : "✓ Anti-Cheat Safe Auto-Pause disabled";
                    }
                });
            acPauseItem.Checked = _settings.AutoPauseForAntiCheat;

            ToolStripMenuItem autoWorkloadItem = AddToolMenuItem(menu,
                "🤖 Auto-Switch Profiles for Games && AI Workloads",
                "Automatically switches to Performance mode when games launch and AI Workload mode during local LLM / NPU activity, then returns cleanly after cooldown.",
                (s, e) =>
                {
                    _settings.AutoSwitchWorkloads = !_settings.AutoSwitchWorkloads;
                    _workloadSwitcher.Enabled = _settings.AutoSwitchWorkloads;
                    SaveSettings();
                    RebuildDriversMenu();
                    if (_statusBarLabel != null)
                    {
                        _statusBarLabel.Text = _settings.AutoSwitchWorkloads
                            ? "✓ Auto-Switch Profiles enabled (switches to Performance for games & AI Workload for LLMs/NPU)"
                            : "✓ Auto-Switch Profiles disabled";
                    }
                });
            autoWorkloadItem.Checked = _settings.AutoSwitchWorkloads;

            ToolStripMenuItem slewRateItem = AddToolMenuItem(menu,
                "🔇 Smooth Acoustic Slew-Rate Limiting (Tripwire Exempt)",
                "Limits abrupt PWM jumps (+15%/s up, -8%/s down) for quieter fan acoustics on transient load spikes. Emergency >=90°C tripwire always bypasses instantly.",
                (s, e) =>
                {
                    _settings.EnableSlewRateLimiting = !_settings.EnableSlewRateLimiting;
                    if (_controller != null) _controller.EnableSlewRateLimiting = _settings.EnableSlewRateLimiting;
                    SaveSettings();
                    RebuildDriversMenu();
                    if (_statusBarLabel != null)
                    {
                        _statusBarLabel.Text = _settings.EnableSlewRateLimiting
                            ? "✓ Smooth Acoustic Slew-Rate Limiting enabled (Emergency >=90°C tripwire stays instant)"
                            : "✓ Smooth Acoustic Slew-Rate Limiting disabled";
                    }
                });
            slewRateItem.Checked = _settings.EnableSlewRateLimiting;

            bool hasAcousticLimits = _settings.ApuSoftMaxPct < 100 || _settings.SysSoftMaxPct < 100
                || !string.IsNullOrEmpty(_settings.ApuAvoidBands) || !string.IsNullOrEmpty(_settings.SysAvoidBands);
            if (!hasAcousticLimits)
            {
                for (int ei = 0; ei < _settings.ExtraSoftMaxPct.Length; ei++)
                {
                    if (_settings.ExtraSoftMaxPct[ei] < 100 || !string.IsNullOrEmpty(_settings.ExtraAvoidBands[ei]))
                    {
                        hasAcousticLimits = true;
                        break;
                    }
                }
            }
            ToolStripMenuItem acousticLimitsItem = AddToolMenuItem(menu,
                hasAcousticLimits
                    ? "🎛 Acoustic Limits (Max % && Avoid Bands — Active)..."
                    : "🎛 Acoustic Limits (Max % && Resonance Avoid Bands)...",
                "Configure per-fan soft max % ceilings and acoustic resonance avoid bands (e.g. skip noisy 42–48% cabinet hum). Emergency >=90°C tripwire always overrides.",
                (s, e) => ShowAcousticLimitsDialog());
            acousticLimitsItem.Checked = hasAcousticLimits;

            ToolStripMenuItem sysDdrMixItem = AddToolMenuItem(menu,
                "🧬 Couple DDR4/DDR5 SPD Temp into Sys Fan Curve",
                "Tracks the highest temperature across RAM SO-DIMM sticks (DDR5 SPD5118 or DDR4 JC42.4) and NVMe SSDs for Sys Fan control (falls back to APU only if neither sensor is available).",
                (s, e) =>
                {
                    _settings.SysIncludeDdrTemp = !_settings.SysIncludeDdrTemp;
                    if (_controller != null) _controller.SysIncludeDdrTemp = _settings.SysIncludeDdrTemp;
                    SaveSettings();
                    RebuildDriversMenu();
                    if (_statusBarLabel != null)
                    {
                        _statusBarLabel.Text = _settings.SysIncludeDdrTemp
                            ? "✓ Sys Fan now tracks max(RAM sticks, NVMe drives)"
                            : "✓ Sys Fan thermal source set to max(NVMe drives) only";
                    }
                });
            sysDdrMixItem.Checked = _settings.SysIncludeDdrTemp;

            ToolStripMenuItem excludeUsbItem = AddToolMenuItem(menu,
                "🔌 Exclude USB Drives from Storage SMART Polling",
                "Skips external USB HDD/SSD enclosures during NVMe/SATA temperature polling to prevent drive spin-up wakeups and USB bridge latency.",
                (s, e) =>
                {
                    _settings.ExcludeUsbStorage = !_settings.ExcludeUsbStorage;
                    SystemStorageMemorySensor.ExcludeUsbStorage = _settings.ExcludeUsbStorage;
                    SaveSettings();
                    RebuildDriversMenu();
                    if (_statusBarLabel != null)
                    {
                        _statusBarLabel.Text = _settings.ExcludeUsbStorage
                            ? "✓ External USB drives excluded from storage SMART polling"
                            : "ℹ External USB drives included in storage SMART polling";
                    }
                });
            excludeUsbItem.Checked = _settings.ExcludeUsbStorage;

            ToolStripMenuItem trayAlertItem = AddToolMenuItem(menu,
                "🔔 Safety Alerts in System Tray When Minimized",
                "Shows Windows tray notifications for thermal tripwire, failsafe latch, sensor loss, fan stall, or calibration completion while minimized.",
                (s, e) =>
                {
                    _settings.EnableSafetyTrayNotifications = !_settings.EnableSafetyTrayNotifications;
                    SaveSettings();
                    RebuildDriversMenu();
                });
            trayAlertItem.Checked = _settings.EnableSafetyTrayNotifications;

            ToolStripMenuItem langMenu = new ToolStripMenuItem("🌐 Language / 语言 / Sprache");
            langMenu.ToolTipText = "Choose the UI language (supports Auto, English, Chinese, German, Spanish, French, Japanese, and custom lang/*.json files).";
            langMenu.AutoToolTip = false;
            AddLanguageMenuItem(langMenu, "Auto (System Default)", AppLanguage.Auto);
            AddLanguageMenuItem(langMenu, "English", AppLanguage.English);
            AddLanguageMenuItem(langMenu, "简体中文 (Chinese Simplified)", AppLanguage.Chinese);
            AddLanguageMenuItem(langMenu, "Deutsch (German)", AppLanguage.German);
            AddLanguageMenuItem(langMenu, "Español (Spanish)", AppLanguage.Spanish);
            AddLanguageMenuItem(langMenu, "Français (French)", AppLanguage.French);
            AddLanguageMenuItem(langMenu, "日本語 (Japanese)", AppLanguage.Japanese);
            menu.Items.Add(langMenu);
            menu.Items.Add(new ToolStripSeparator());
            AddToolMenuItem(menu,
                "↻ Check for Updates (GitHub Releases)...",
                "Manually checks GitHub Releases for a newer version of MiniFanControl (never phones home automatically).",
                (s, e) => CheckForUpdatesAsync());
            AddToolMenuItem(menu,
                "About MiniFanControl v" + APP_VERSION + "...",
                "Version info, active hardware profile, driver status, and project links.",
                (s, e) => ShowAboutDialog());
            menu.Items.Add(new ToolStripSeparator());
            AddToolMenuItem(menu,
                "☕ Support MiniFanControl (Ko-fi)...",
                "Optional donation to support open-source development & code signing (MiniFanControl is always 100% free & open source).",
                (s, e) => OpenUrlSafe(URL_KOFI_DONATE));
            Win11VisualStyle.ApplyThemeToMenu(menu, CurrentPalette);
            return menu;
        }

        private void AddLanguageMenuItem(ToolStripMenuItem parent, string title, AppLanguage lang)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(title, null, (s, e) =>
            {
                Loc.SetLanguage(lang);
                ApplyLocalization();
                SaveSettings();
                RebuildDriversMenu();
                if (_statusBarLabel != null)
                {
                    _statusBarLabel.Text = string.Format("✓ Language: {0}", lang.ToString());
                }
            });
            if (Loc.CurrentLanguage == lang) item.Checked = true;
            parent.DropDownItems.Add(item);
        }

        private void ApplyLocalization()
        {
            if (_modeButtons != null && _modeButtons.Length >= 4)
            {
                if (_modeButtons[0] != null) _modeButtons[0].Text = Loc.T("Btn_Balanced", "⚖ Balanced");
                if (_modeButtons[1] != null) _modeButtons[1].Text = Loc.T("Btn_Performance", "⚡ Performance");
                if (_modeButtons[2] != null) _modeButtons[2].Text = Loc.T("Btn_Silent", "🌙 Silent");
                if (_modeButtons[3] != null) _modeButtons[3].Text = Loc.T("Btn_AiWorkload", "🤖 AI Workload");
            }
            if (_customLabel != null) _customLabel.Text = Loc.T("Label_Custom", "Custom:");
            if (_activateCustomBtn != null) _activateCustomBtn.Text = Loc.T("Btn_UseCurve", "Use Curve");
            if (_autoTuneCustomBtn != null) _autoTuneCustomBtn.Text = Loc.T("Btn_AutoTune", "✨ Auto-Tune");
            if (_addCustomBtn != null) _addCustomBtn.Text = Loc.T("Btn_New", "+ New");
            UpdateCustomRowButtons();
        }

        private void CheckForUpdatesAsync()
        {
            if (_isUnitTest) return;
            if (_statusBarLabel != null)
                _statusBarLabel.Text = "Checking GitHub Releases for updates...";

            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateCheckResult result = UpdateChecker.CheckLatestRelease(APP_VERSION);
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((Action)delegate
                    {
                        if (IsDisposed) return;
                        if (!result.Success)
                        {
                            if (_statusBarLabel != null)
                                _statusBarLabel.Text = "Update check unavailable (offline or GitHub API limit).";
                            string errBody = string.Format(
                                "Installed Version: v{0}\n" +
                                "Status:            Unable to query GitHub Releases\n\n" +
                                "Details:\n{1}\n\n" +
                                "You can always check manually at:\n{2}",
                                APP_VERSION, result.ErrorMessage, UpdateChecker.LatestReleasePageUrl);
                            using (ThemedInfoDialog dlg = new ThemedInfoDialog(
                                "Check for Updates",
                                "Update Check Unavailable",
                                "On-demand GitHub Releases check (no background telemetry)",
                                errBody,
                                _themePref,
                                _isDarkMode,
                                560,
                                320,
                                "Open Releases Page",
                                delegate { OpenUrlSafe(UpdateChecker.LatestReleasePageUrl); }))
                            {
                                dlg.ShowDialog(this);
                            }
                            return;
                        }

                        if (result.UpdateAvailable)
                        {
                            if (_statusBarLabel != null)
                                _statusBarLabel.Text = string.Format("✓ Update available: v{0} (installed: v{1})", result.LatestVersion, APP_VERSION);
                            string body = string.Format(
                                "Installed Version: v{0}\n" +
                                "Latest Release:    v{1} ({2})\n" +
                                "Published:         {3}\n" +
                                "Download URL:      {4}\n\n" +
                                "Release Highlights:\n{5}",
                                APP_VERSION,
                                result.LatestVersion,
                                result.ReleaseName,
                                string.IsNullOrEmpty(result.PublishedAt) ? "—" : result.PublishedAt,
                                result.ReleaseUrl,
                                string.IsNullOrEmpty(result.ReleaseNotesExcerpt) ? "(See GitHub Releases for full changelog.)" : result.ReleaseNotesExcerpt);
                            using (ThemedInfoDialog dlg = new ThemedInfoDialog(
                                "Update Available — MiniFanControl",
                                "MiniFanControl v" + result.LatestVersion + " Is Available",
                                "You are running v" + APP_VERSION + " • Signed SLSA provenance available on GitHub",
                                body,
                                _themePref,
                                _isDarkMode,
                                620,
                                430,
                                "Open Release Page",
                                delegate { OpenUrlSafe(result.ReleaseUrl); }))
                            {
                                dlg.ShowDialog(this);
                            }
                        }
                        else
                        {
                            if (_statusBarLabel != null)
                                _statusBarLabel.Text = string.Format("✓ MiniFanControl v{0} is up to date", APP_VERSION);
                            string body = string.Format(
                                "Installed Version: v{0}\n" +
                                "Latest Release:    v{1}\n" +
                                "Status:            You are running the latest release!\n\n" +
                                "Releases Page:     {2}",
                                APP_VERSION,
                                result.LatestVersion,
                                result.ReleaseUrl);
                            using (ThemedInfoDialog dlg = new ThemedInfoDialog(
                                "Check for Updates",
                                "You're Up to Date",
                                "MiniFanControl v" + APP_VERSION + " matches or exceeds latest release v" + result.LatestVersion,
                                body,
                                _themePref,
                                _isDarkMode,
                                560,
                                290,
                                "View Releases",
                                delegate { OpenUrlSafe(result.ReleaseUrl); }))
                            {
                                dlg.ShowDialog(this);
                            }
                        }
                    });
                }
                catch { }
            });
        }

        private void ShowAcousticLimitsDialog()
        {
            if (_isUnitTest) return;
            List<FanChannelDescriptor> extraFans = new List<FanChannelDescriptor>();
            FanChannelDescriptor[] channels = (_demoMode && _demo != null && _demo.SimulatedFanCount > 2)
                ? _demo.GetSimulatedFanChannels()
                : (_hw != null && _hw.Profile != null && _hw.Profile.FanCount > 2 ? _hw.Profile.GetEffectiveFanChannels() : null);
            if (channels != null)
            {
                for (int ci = 0; ci < channels.Length; ci++)
                {
                    if (channels[ci] != null && channels[ci].FanId >= 3 && channels[ci].FanId <= 6 && channels[ci].IsWritable)
                        extraFans.Add(channels[ci]);
                }
            }

            using (Form dlg = new Form())
            {
                ThemePalette pal = CurrentPalette;
                int extraBlockH = extraFans.Count * 74;
                dlg.Text = "Acoustic Limits — Soft Max % & Resonance Avoid Bands";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.ClientSize = new Size(470, 294 + extraBlockH);
                dlg.BackColor = pal.Bg;
                dlg.ForeColor = pal.Text;
                dlg.Font = new Font("Segoe UI", 9.0f, FontStyle.Regular);
                dlg.HandleCreated += (s, ev) => Win11VisualStyle.ApplyWindowFrame(dlg, pal.IsDark, pal.Bg, pal.Text, pal.WindowBorder);

                Label note = new Label
                {
                    Text = "Limit peak noise or skip resonant fan-duty bands (e.g. '42-48, 65-70').\r\nSafety guarantee: Soft Max never drops below calibrated anti-stall floor; >=90°C tripwire & stall kick-start always bypass.",
                    Location = new Point(16, 12),
                    Size = new Size(438, 46),
                    ForeColor = pal.TextDim,
                    UseMnemonic = false
                };
                dlg.Controls.Add(note);

                int apuFloor = Math.Max(30, Math.Min(100, FanCurveProfile.ApuMinSpinPct));
                int sysFloor = Math.Max(30, Math.Min(100, FanCurveProfile.SysMinSpinPct));

                Label lApuMax = new Label { Text = string.Format("APU Soft Max % (min {0}%):", apuFloor), Location = new Point(16, 68), Size = new Size(194, 22), ForeColor = pal.Text };
                NumericUpDown nudApuMax = new NumericUpDown
                {
                    Minimum = apuFloor, Maximum = 100, Value = Math.Max(apuFloor, Math.Min(100, _settings.ApuSoftMaxPct)),
                    Location = new Point(216, 66), Size = new Size(80, 24), BackColor = pal.Surface, ForeColor = pal.Text
                };

                Label lApuBands = new Label { Text = "APU Avoid Bands (e.g. 42-48):", Location = new Point(16, 102), Size = new Size(194, 22), ForeColor = pal.Text };
                TextBox txtApuBands = new TextBox
                {
                    Text = _settings.ApuAvoidBands ?? "",
                    Location = new Point(216, 100), Size = new Size(236, 24), BackColor = pal.Surface, ForeColor = pal.Text
                };

                Label lSysMax = new Label { Text = string.Format("Sys Soft Max % (min {0}%):", sysFloor), Location = new Point(16, 142), Size = new Size(194, 22), ForeColor = pal.Text };
                NumericUpDown nudSysMax = new NumericUpDown
                {
                    Minimum = sysFloor, Maximum = 100, Value = Math.Max(sysFloor, Math.Min(100, _settings.SysSoftMaxPct)),
                    Location = new Point(216, 140), Size = new Size(80, 24), BackColor = pal.Surface, ForeColor = pal.Text
                };

                Label lSysBands = new Label { Text = "Sys Avoid Bands (e.g. 38-44):", Location = new Point(16, 176), Size = new Size(194, 22), ForeColor = pal.Text };
                TextBox txtSysBands = new TextBox
                {
                    Text = _settings.SysAvoidBands ?? "",
                    Location = new Point(216, 174), Size = new Size(236, 24), BackColor = pal.Surface, ForeColor = pal.Text
                };

                dlg.Controls.AddRange(new Control[] { lApuMax, nudApuMax, lApuBands, txtApuBands, lSysMax, nudSysMax, lSysBands, txtSysBands });

                List<int> extraFanIds = new List<int>();
                List<NumericUpDown> extraMaxNuds = new List<NumericUpDown>();
                List<TextBox> extraBandBoxes = new List<TextBox>();
                int curY = 216;
                for (int ei = 0; ei < extraFans.Count; ei++)
                {
                    FanChannelDescriptor ch = extraFans[ei];
                    int idx = ch.FanId - 3;
                    int exFloor = Math.Max(30, Math.Min(100, FanCurveProfile.GetMinSpinPct(ch.FanId)));
                    string shortName = !string.IsNullOrEmpty(ch.Label) ? ch.Label : ("Fan " + ch.FanId);
                    if (shortName.Length > 14) shortName = shortName.Substring(0, 14);

                    Label lExMax = new Label { Text = string.Format("{0} Max % (min {1}%):", shortName, exFloor), Location = new Point(16, curY), Size = new Size(194, 22), ForeColor = pal.Text };
                    NumericUpDown nudExMax = new NumericUpDown
                    {
                        Minimum = exFloor, Maximum = 100, Value = Math.Max(exFloor, Math.Min(100, _settings.ExtraSoftMaxPct[idx])),
                        Location = new Point(216, curY - 2), Size = new Size(80, 24), BackColor = pal.Surface, ForeColor = pal.Text
                    };
                    Label lExBands = new Label { Text = string.Format("{0} Avoid Bands:", shortName), Location = new Point(16, curY + 34), Size = new Size(194, 22), ForeColor = pal.Text };
                    TextBox txtExBands = new TextBox
                    {
                        Text = _settings.ExtraAvoidBands[idx] ?? "",
                        Location = new Point(216, curY + 32), Size = new Size(236, 24), BackColor = pal.Surface, ForeColor = pal.Text
                    };
                    dlg.Controls.AddRange(new Control[] { lExMax, nudExMax, lExBands, txtExBands });
                    extraFanIds.Add(ch.FanId);
                    extraMaxNuds.Add(nudExMax);
                    extraBandBoxes.Add(txtExBands);
                    curY += 74;
                }

                int btnY = 236 + extraBlockH;
                Button btnClear = new Button { Text = "Reset All", Location = new Point(16, btnY), Size = new Size(92, 32), Cursor = Cursors.Hand };
                Win11VisualStyle.StyleModernButton(btnClear, pal.Surface2, pal.Text, pal.Border, pal.IsDark);
                btnClear.Click += (s, ev) =>
                {
                    nudApuMax.Value = 100;
                    nudSysMax.Value = 100;
                    txtApuBands.Text = "";
                    txtSysBands.Text = "";
                    for (int k = 0; k < extraMaxNuds.Count; k++)
                    {
                        extraMaxNuds[k].Value = 100;
                        extraBandBoxes[k].Text = "";
                    }
                };

                Button btnCancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(270, btnY), Size = new Size(86, 32), Cursor = Cursors.Hand };
                Win11VisualStyle.StyleModernButton(btnCancel, pal.Surface2, pal.Text, pal.Border, pal.IsDark);

                Button btnOk = new Button { Text = "Save", DialogResult = DialogResult.OK, Location = new Point(364, btnY), Size = new Size(86, 32), Cursor = Cursors.Hand };
                Win11VisualStyle.StylePillButton(btnOk, pal, true);

                dlg.Controls.AddRange(new Control[] { btnClear, btnCancel, btnOk });
                dlg.AcceptButton = btnOk;
                dlg.CancelButton = btnCancel;

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _settings.ApuSoftMaxPct = (int)nudApuMax.Value;
                    _settings.SysSoftMaxPct = (int)nudSysMax.Value;
                    AcousticAvoidBand[] apuParsed = FanControllerService.ParseAvoidBands(txtApuBands.Text);
                    AcousticAvoidBand[] sysParsed = FanControllerService.ParseAvoidBands(txtSysBands.Text);
                    _settings.ApuAvoidBands = FanControllerService.FormatAvoidBands(apuParsed);
                    _settings.SysAvoidBands = FanControllerService.FormatAvoidBands(sysParsed);
                    for (int k = 0; k < extraFanIds.Count; k++)
                    {
                        int fanId = extraFanIds[k];
                        int idx = fanId - 3;
                        _settings.ExtraSoftMaxPct[idx] = (int)extraMaxNuds[k].Value;
                        AcousticAvoidBand[] exParsed = FanControllerService.ParseAvoidBands(extraBandBoxes[k].Text);
                        _settings.ExtraAvoidBands[idx] = FanControllerService.FormatAvoidBands(exParsed);
                        if (_controller != null)
                        {
                            _controller.SetExtraSoftMaxPct(fanId, _settings.ExtraSoftMaxPct[idx]);
                            _controller.SetExtraAvoidBands(fanId, exParsed);
                        }
                    }
                    if (_controller != null)
                    {
                        _controller.ApuSoftMaxPct = _settings.ApuSoftMaxPct;
                        _controller.SysSoftMaxPct = _settings.SysSoftMaxPct;
                        _controller.ApuAvoidBands = apuParsed;
                        _controller.SysAvoidBands = sysParsed;
                        _controller.InvalidateAppliedCache();
                    }
                    SaveSettings();
                    RebuildDriversMenu();
                    if (_curveCanvas != null) _curveCanvas.Invalidate();
                    if (_statusBarLabel != null)
                    {
                        _statusBarLabel.Text = string.Format("✓ Acoustic limits updated (APU max {0}%, Sys max {1}%)", _settings.ApuSoftMaxPct, _settings.SysSoftMaxPct);
                    }
                }
            }
        }

        private void ShowKernelDriverSecurityDialog(bool isStartupPrompt = false)
        {
            if (_isUnitTest) return;
            if (_calibrationRunning)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = "↻ Stop fan calibration before modifying kernel drivers";
                return;
            }
            using (KernelDriverDialog dlg = new KernelDriverDialog(
                _isDarkMode,
                _themePref,
                isStartupPrompt,
                _settings.AutoPauseForAntiCheat,
                _settings.ShowDriverInstallPrompt,
                delegate
                {
                    bool ok = NativeInpOut.TryReloadDriver(true);
                    if (ok && NativeInpOut.IsDriverOpen())
                    {
                        if (_hw != null) _hw.ResetDriverInitialization();
                        _uiWriteErrorBannerDetail = null;
                        _uiWriteErrorFailCount = 0;
                        if (_controller != null) _controller.ClearStaleWriteErrors();
                        if (_errorBanner != null)
                        {
                            _errorBanner.Visible = false;
                            _errorBanner.Cursor = Cursors.Default;
                        }
                        UpdateReadOnlyUiState();
                        RefreshStatus();
                    }
                    return ok;
                }))
            {
                dlg.ShowDialog(this);
                if (isStartupPrompt)
                {
                    _settings.ShowDriverInstallPrompt = dlg.ShowPromptOnStartup;
                    SaveSettings();
                }
                if (dlg.DriverActivatedDuringSession)
                {
                    UpdateReadOnlyUiState();
                    RefreshStatus();
                }
            }
        }

        private void ToggleBackgroundServiceMode()
        {
            if (_isUnitTest) return;
            bool installed = WindowsServiceHost.IsServiceInstalled();
            string helperPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "minifan-helper.exe");

            if (!installed)
            {
                if (!File.Exists(helperPath))
                {
                    MessageBox.Show(this,
                        "Could not locate minifan-helper.exe next to MiniFanControl.exe.\n\nKeep minifan-helper.exe in the same folder to enable Background Service Mode.",
                        "Background Service Mode",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                string cfgPath = AppSettings.ResolveServiceConfigPath(true);
                DialogResult dr = MessageBox.Show(this,
                    "Enable Zero-UI Background Service Mode?\n\n" +
                    "• Starts automatically at Windows boot (before login — ideal for headless Mini PCs, servers & HTPCs)\n" +
                    "• Runs with minimal background RAM (~5-10 MB) and zero tray icon clutter\n" +
                    "• Shares your fan curves & profiles via:\n  " + cfgPath + "\n" +
                    "• Whenever you open MiniFanControl to adjust curves, the service pauses automatically and resumes seamlessly when you close the app.\n\n" +
                    "Install MiniFanControlService now?",
                    "Background Service Mode (Zero-UI Autostart)",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (dr != DialogResult.Yes) return;

                SaveSettings();
                AppSettings.SyncConfigToServicePath(AppSettings.GetSettingsPath());

                string msg;
                bool ok = WindowsServiceHost.InstallService(helperPath, cfgPath, out msg);
                if (!ok)
                {
                    MessageBox.Show(this,
                        "Failed to install Background Service:\n\n" + msg + "\n\nEnsure MiniFanControl is running as Administrator.",
                        "Background Service Mode",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return;
                }

                _serviceResumeOnExit = true;
                RebuildDriversMenu();
                if (_statusBarLabel != null)
                {
                    _statusBarLabel.Text = "✓ Background Service installed — close GUI whenever you're ready to hand control to the service";
                }

                DialogResult closeNow = MessageBox.Show(this,
                    "Background Service Mode is now installed!\n\n" +
                    "Would you like to close the GUI right now and hand fan control over to the low-RAM background service immediately?\n\n" +
                    "(Click 'No' to keep tweaking curves — the service will start automatically as soon as you close MiniFanControl.)",
                    "Background Service Ready",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);
                if (closeNow == DialogResult.Yes)
                {
                    _forceFullExit = true;
                    Close();
                }
            }
            else
            {
                string stateDesc = WindowsServiceHost.IsServiceRunning()
                    ? "Running"
                    : (_servicePausedByGui || _serviceResumeOnExit ? "Paused while GUI is open (resumes on close)" : "Installed (Stopped)");
                DialogResult dr = MessageBox.Show(this,
                    "MiniFanControlService is currently installed.\n" +
                    "Status: " + stateDesc + "\n" +
                    "Shared Config: " + AppSettings.ResolveServiceConfigPath(false) + "\n\n" +
                    "Do you want to STOP and UNINSTALL Background Service Mode?",
                    "Background Service Mode",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (dr != DialogResult.Yes) return;

                string msg;
                bool ok = WindowsServiceHost.UninstallService(out msg);
                if (ok)
                {
                    _servicePausedByGui = false;
                    _serviceResumeOnExit = false;
                    RebuildDriversMenu();
                    if (_statusBarLabel != null)
                    {
                        _statusBarLabel.Text = "✓ Background Service uninstalled (interactive GUI mode active)";
                    }
                    MessageBox.Show(this, msg, "Background Service Mode", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    MessageBox.Show(this,
                        "Failed to uninstall Background Service:\n\n" + msg + "\n\nEnsure MiniFanControl is running as Administrator.",
                        "Background Service Mode",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
        }

        private static bool IsMouseOverControl(Control c)
        {
            if (c == null || !c.IsHandleCreated || !c.Visible) return false;
            Point pt = c.PointToClient(Cursor.Position);
            return c.ClientRectangle.Contains(pt);
        }

        private static bool IsBoxHovered(Control box, Control title, Control label)
        {
            return IsMouseOverControl(box) || IsMouseOverControl(title) || IsMouseOverControl(label);
        }


        private void StartRampIndication(string actionDescription, int targetFan)
        {
            _pendingActionText = actionDescription;
            _rampTargetFan = targetFan;
            _rampUntil = DateTime.UtcNow.AddSeconds(4.5);
            if (_controller != null) _controller.SetRampUntil(_rampUntil);
            if (_refreshTimer != null)
            {
                _refreshTimer.Interval = FAST_REFRESH_MS;
            }
            RefreshStatus();
        }

        private int GetLiveActivePowerModeCode()
        {
            if (!IsReadOnlyMonitoringMode && IsUsingWindowsPowerMode())
            {
                int winCode = WindowsPowerMode.GetActiveModeCode();
                if (winCode >= 0 && winCode <= 2)
                {
                    _lastActiveBiosModeCode = winCode;
                    return winCode;
                }
            }
            if (_lastActiveBiosModeCode >= 0 && _lastActiveBiosModeCode <= 2)
                return _lastActiveBiosModeCode;
            if (_controller != null && _controller.BiosPowerModeOverride >= 0 && _controller.BiosPowerModeOverride <= 2)
                return _controller.BiosPowerModeOverride;
            return 0;
        }

        private ContextMenuStrip CreateTrayContextMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ShowItemToolTips = true;
            menu.Items.Add("Show Window", null, (s, e) => RestoreFromTray());
            ToolStripMenuItem osdShowItem = new ToolStripMenuItem(
                _showOverlay ? "Hide In-Game OSD Overlay" : "Show In-Game OSD Overlay",
                null,
                (s, e) =>
                {
                    if (_showOverlayCb != null) _showOverlayCb.Checked = !_showOverlayCb.Checked;
                    else SetOverlayVisible(!_showOverlay);
                });
            menu.Items.Add(osdShowItem);
            ToolStripMenuItem osdLockItem = new ToolStripMenuItem(
                _lockOverlay ? "Unlock OSD Overlay (Allow Drag)" : "Lock OSD Overlay (Click-Through)",
                null,
                (s, e) =>
                {
                    if (_lockOverlayCb != null) _lockOverlayCb.Checked = !_lockOverlayCb.Checked;
                    else SetOverlayLocked(!_lockOverlay);
                });
            menu.Items.Add(osdLockItem);

            bool readOnlyMonitor = IsReadOnlyMonitoringMode;
            bool usesWinPower = !readOnlyMonitor && IsUsingWindowsPowerMode();
            bool showPowerMenu = !readOnlyMonitor && (_demoMode || _hw == null || !_hw.IsSuperIoControlled || usesWinPower);
            ToolStripMenuItem powerSub = null;
            ToolStripMenuItem pSilent = null;
            ToolStripMenuItem pBal = null;
            ToolStripMenuItem pPerf = null;
            if (showPowerMenu)
            {
                menu.Items.Add(new ToolStripSeparator());
                int activePower = GetLiveActivePowerModeCode();
                string powerRootTitle = usesWinPower ? "Power Mode (Windows)" : "BIOS Power Mode (TDP)";
                powerSub = new ToolStripMenuItem(powerRootTitle);
                powerSub.ToolTipText = GetPowerBarTooltip(usesWinPower);
                powerSub.AutoToolTip = false;

                pSilent = new ToolStripMenuItem(
                    usesWinPower ? "🌙 Silent (Best Power Efficiency)" : "🌙 Silent (~35W TDP)",
                    null, (s, e) => ApplyBiosPowerMode(2));
                pSilent.Checked = (activePower == 2);
                powerSub.DropDownItems.Add(pSilent);

                pBal = new ToolStripMenuItem(
                    usesWinPower ? "⚖ Balanced" : "⚖ Balanced (~48W TDP)",
                    null, (s, e) => ApplyBiosPowerMode(0));
                pBal.Checked = (activePower == 0);
                powerSub.DropDownItems.Add(pBal);

                pPerf = new ToolStripMenuItem(
                    usesWinPower ? "⚡ Performance (Best Performance)" : "⚡ Performance (~60W+ TDP)",
                    null, (s, e) => ApplyBiosPowerMode(1));
                pPerf.Checked = (activePower == 1);
                powerSub.DropDownItems.Add(pPerf);

                menu.Items.Add(powerSub);
            }

            menu.Items.Add(new ToolStripSeparator());
            string curApuMode = (_apuProfile != null) ? _apuProfile.Name : "";
            ToolStripMenuItem mBal = new ToolStripMenuItem("Fan Curve: Balanced", null, (s, e) => ApplyMode(0));
            mBal.Checked = curApuMode.Equals("Balanced", StringComparison.OrdinalIgnoreCase);
            menu.Items.Add(mBal);
            ToolStripMenuItem mPerf = new ToolStripMenuItem("Fan Curve: Performance", null, (s, e) => ApplyMode(1));
            mPerf.Checked = curApuMode.Equals("Performance", StringComparison.OrdinalIgnoreCase);
            menu.Items.Add(mPerf);
            ToolStripMenuItem mSilent = new ToolStripMenuItem("Fan Curve: Silent", null, (s, e) => ApplyMode(2));
            mSilent.Checked = curApuMode.Equals("Silent", StringComparison.OrdinalIgnoreCase);
            menu.Items.Add(mSilent);
            ToolStripMenuItem mAi = new ToolStripMenuItem("Fan Curve: AI Workload", null, (s, e) => ApplyMode(3));
            mAi.Checked = curApuMode.Equals("AI Workload", StringComparison.OrdinalIgnoreCase);
            menu.Items.Add(mAi);
            List<KeyValuePair<ToolStripMenuItem, string>> customItems = new List<KeyValuePair<ToolStripMenuItem, string>>();
            if (_customProfiles.Count > 0)
            {
                menu.Items.Add(new ToolStripSeparator());
                foreach (FanCurveProfile cp in _customProfiles)
                {
                    FanCurveProfile captured = cp;
                    ToolStripMenuItem cItem = new ToolStripMenuItem("Custom: " + captured.Name, null, (s, e) => ActivateCustomProfile(captured));
                    cItem.Checked = curApuMode.Equals(captured.Name, StringComparison.OrdinalIgnoreCase);
                    menu.Items.Add(cItem);
                    customItems.Add(new KeyValuePair<ToolStripMenuItem, string>(cItem, captured.Name));
                }
            }

            Action syncTrayChecks = () =>
            {
                osdShowItem.Text = _showOverlay ? "Hide In-Game OSD Overlay" : "Show In-Game OSD Overlay";
                osdLockItem.Text = _lockOverlay ? "Unlock OSD Overlay (Allow Drag)" : "Lock OSD Overlay (Click-Through)";
                if (pSilent != null && pBal != null && pPerf != null)
                {
                    int livePower = GetLiveActivePowerModeCode();
                    pSilent.Checked = (livePower == 2);
                    pBal.Checked = (livePower == 0);
                    pPerf.Checked = (livePower == 1);
                    UpdateBiosPowerModeStyles(livePower);
                }
                string activeCurve = (_apuProfile != null) ? _apuProfile.Name : "";
                mBal.Checked = activeCurve.Equals("Balanced", StringComparison.OrdinalIgnoreCase);
                mPerf.Checked = activeCurve.Equals("Performance", StringComparison.OrdinalIgnoreCase);
                mSilent.Checked = activeCurve.Equals("Silent", StringComparison.OrdinalIgnoreCase);
                mAi.Checked = activeCurve.Equals("AI Workload", StringComparison.OrdinalIgnoreCase);
                for (int ci = 0; ci < customItems.Count; ci++)
                {
                    customItems[ci].Key.Checked = activeCurve.Equals(customItems[ci].Value, StringComparison.OrdinalIgnoreCase);
                }
            };
            menu.Opening += (s, e) => syncTrayChecks();
            if (powerSub != null) powerSub.DropDownOpening += (s, e) => syncTrayChecks();
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem linksItem = new ToolStripMenuItem("Tools && Drivers");
            linksItem.DropDownItems.Add("✨ Setup Assistant & Auto-Tune Guide...", null, (s, e) => ShowSetupAssistantDialog(true));
            linksItem.DropDownItems.Add("Calibrate Fans (Run When Idle)...", null, (s, e) => RunGuiFanCalibration());
            linksItem.DropDownItems.Add("Export Hardware && EC Probe Report...", null, (s, e) => ExportHardwareProbeReport());
            linksItem.DropDownItems.Add("Detected Hardware && Multi-Model Info...", null, (s, e) => ShowHardwareCompatibilityDialog());
            linksItem.DropDownItems.Add(new ToolStripSeparator());
            linksItem.DropDownItems.Add("GMKtec Official Drivers && Manuals...", null, (s, e) => OpenUrlSafe(URL_GMKTEC_DRIVERS));
            linksItem.DropDownItems.Add("AMD Software: Adrenalin && Chipset Drivers...", null, (s, e) => OpenUrlSafe(URL_AMD_DRIVERS));
            linksItem.DropDownItems.Add(new ToolStripSeparator());
            linksItem.DropDownItems.Add("About MiniFanControl v" + APP_VERSION + "...", null, (s, e) => ShowAboutDialog());
            linksItem.DropDownItems.Add("☕ Support MiniFanControl (Ko-fi)...", null, (s, e) => OpenUrlSafe(URL_KOFI_DONATE));
            menu.Items.Add(linksItem);
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem resetAutoItem = new ToolStripMenuItem("Reset to Auto", null, (s, e) => ApplyAutoAll());
            resetAutoItem.Enabled = !_calibrationRunning;
            menu.Items.Add(resetAutoItem);
            menu.Items.Add("Exit (Restore BIOS Auto)", null, (s, e) =>
            {
                _forceFullExit = true;
                if (_cpuTrayIcon != null) _cpuTrayIcon.Visible = false;
                if (_gpuTrayIcon != null) _gpuTrayIcon.Visible = false;
                Close();
            });
            Win11VisualStyle.ApplyThemeToMenu(menu, CurrentPalette);
            return menu;
        }

        private void RebuildTrayContextMenus()
        {
            if (_cpuTrayIcon != null)
            {
                ContextMenuStrip oldCpu = _cpuTrayIcon.ContextMenuStrip;
                _cpuTrayIcon.ContextMenuStrip = CreateTrayContextMenu();
                SafeDisposeContextMenuDeferred(oldCpu);
            }
            if (_gpuTrayIcon != null)
            {
                ContextMenuStrip oldGpu = _gpuTrayIcon.ContextMenuStrip;
                _gpuTrayIcon.ContextMenuStrip = CreateTrayContextMenu();
                SafeDisposeContextMenuDeferred(oldGpu);
            }
        }

        private void InitTrayIcons()
        {
            Icon baseCpu = (Icon != null) ? (Icon)Icon.Clone() : SystemIcons.Application;
            Icon baseGpu = (Icon != null) ? (Icon)Icon.Clone() : SystemIcons.Application;
            _cpuTrayIcon = new NotifyIcon
            {
                Text = "CPU Temperature - MiniFanControl",
                Icon = baseCpu,
                ContextMenuStrip = CreateTrayContextMenu(),
                Visible = _showCpuTray
            };
            _cpuTrayIcon.DoubleClick += (s, e) => RestoreFromTray();

            _gpuTrayIcon = new NotifyIcon
            {
                Text = "iGPU Temperature - MiniFanControl",
                Icon = baseGpu,
                ContextMenuStrip = CreateTrayContextMenu(),
                Visible = _showGpuTray
            };
            _gpuTrayIcon.DoubleClick += (s, e) => RestoreFromTray();
        }

        private void UpdateTrayIcons(int cpuTemp, int gpuTemp)
        {
            TrayIconRenderer.UpdateIconSlot(_cpuTrayIcon, Icon, cpuTemp, _isTaskbarDark, false, ref _lastCpuIconKey, ref _cpuIconHandle);
            TrayIconRenderer.UpdateIconSlot(_gpuTrayIcon, Icon, gpuTemp, _isTaskbarDark, true, ref _lastGpuIconKey, ref _gpuIconHandle);

            if (_cpuTrayIcon != null && _cpuTrayIcon.Visible != _showCpuTray)
                _cpuTrayIcon.Visible = _showCpuTray;
            if (_gpuTrayIcon != null && _gpuTrayIcon.Visible != _showGpuTray)
                _gpuTrayIcon.Visible = _showGpuTray;
        }

    }
}
