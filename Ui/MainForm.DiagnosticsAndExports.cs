using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;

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
                _statusBarLabel.Text = Loc.T("Status_ResetStats", "✓ Reset session Min/Avg/Peak telemetry stats");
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
                    sfd.Title = Loc.T("Dlg_ExportTelemetryTitle", "Export Session Telemetry (CSV / JSONL)");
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
                            sfd.Title = Loc.T("Dlg_SaveSessionSummaryTitle", "Save Gaming & Thermal Session Summary");
                            if (sfd.ShowDialog(this) == DialogResult.OK)
                            {
                                if (_sessionStats.ExportSessionSummary(sfd.FileName, sysSummary, _useFahrenheit))
                                {
                                    if (_statusBarLabel != null)
                                        _statusBarLabel.Text = Loc.F("Status_SavedSessionSummary", "✓ Saved session summary: {0}", Path.GetFileName(sfd.FileName));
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
                        _statusBarLabel.Text = Loc.T("Status_ResetRunHistory", "↺ Session stats & Run History reset — recording fresh session");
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
                _statusBarLabel.Text = Loc.F("Status_ClearedLogs", "✓ Cleared {0} saved session log file(s)", removed);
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
                    _statusBarLabel.Text = Loc.F("Status_StoppedDiskLog", "⏹ Stopped live disk log ({0} samples saved to {1})", count, Path.GetFileName(prevPath ?? ""));
                return;
            }

            string targetPath = SessionTelemetryLogger.GetDefaultLogPath(format);
            string err;
            if (_sessionLogger.Start(targetPath, format, out err))
            {
                RebuildDriversMenu();
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = Loc.F("Status_LiveDiskLogActive", "● Live {0} disk logging active → {1}",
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
                MessageBox.Show(Loc.F("Msg_OpenLinkFailed", "Could not open browser link:\n{0}\n\n{1}", url, ex.Message),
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
                _statusBarLabel.Text = Loc.T("Status_SavedProbeReport", "✓ Saved ec-probe-report.txt");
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
                    sfd.Title = Loc.T("Dlg_ExportCurveJsonTitle", "Export Fan Curve to Versioned JSON");
                    sfd.Filter = "MiniFanControl Curve JSON (*.json)|*.json|All Files (*.*)|*.*";
                    sfd.DefaultExt = "json";
                    sfd.FileName = CurvePresetSerializer.BuildSuggestedFileName(cur.Name);
                    string curvesDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "profiles", "curves");
                    if (Directory.Exists(curvesDir))
                        sfd.InitialDirectory = curvesDir;

                    if (sfd.ShowDialog(this) != DialogResult.OK)
                        return;

                    File.WriteAllText(sfd.FileName, json, Encoding.UTF8);
                    _statusBarLabel.Text = Loc.F("Status_ExportedCurveJson", "✓ Exported curve '{0}' -> {1}", cur.Name, Path.GetFileName(sfd.FileName));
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
                    ofd.Title = Loc.T("Dlg_ImportCurveJsonTitle", "Import Fan Curve from Versioned JSON");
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
                    _statusBarLabel.Text = Loc.F("Status_ImportedCurveJson", "✓ Imported curve '{0}' from JSON!", imported.Name);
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
                _statusBarLabel.Text = Loc.F("Status_CopiedCurveProfile", "✓ Copied curve profile '{0}' to clipboard!", cur.Name);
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
                _statusBarLabel.Text = Loc.F("Status_ImportedCustomCurve", "✓ Imported custom curve '{0}'!", imported.Name);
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
                    _statusBarLabel.Text = Loc.T("Status_CalibStopScanner", "↻ Stop fan calibration before opening the EC Differential Scanner");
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
            _statusBarLabel.Text = Loc.F("Status_ActiveProfileUnlocked", "✓ Active Profile: {0} (Unlocked)", customProf.DisplayName);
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
    }
}
