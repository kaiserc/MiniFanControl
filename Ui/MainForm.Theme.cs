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
        private void DetectSystemTheme(out bool appDark, out bool taskbarDark)
        {
            if (_themePref == ThemePreference.Dark || _themePref == ThemePreference.Radeon || _themePref == ThemePreference.Afterburner || _themePref == ThemePreference.StandbyOled)
            {
                appDark = true;
                taskbarDark = true;
                return;
            }
            if (_themePref == ThemePreference.Light || _themePref == ThemePreference.Xmas)
            {
                appDark = false;
                taskbarDark = false;
                return;
            }

            bool sysAppsDark = true;
            bool sysTaskbarDark = true;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object appsVal = key.GetValue("AppsUseLightTheme");
                        if (appsVal != null)
                            sysAppsDark = Convert.ToInt32(appsVal) == 0;

                        object sysVal = key.GetValue("SystemUsesLightTheme");
                        if (sysVal != null)
                            sysTaskbarDark = Convert.ToInt32(sysVal) == 0;
                        else
                            sysTaskbarDark = sysAppsDark;
                    }
                }
            }
            catch { }

            appDark = sysAppsDark;
            taskbarDark = sysTaskbarDark;
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            CheckAndApplyThemeChanges();
        }

        private void CheckAndApplyThemeChanges()
        {
            bool newAppDark, newTaskbarDark;
            DetectSystemTheme(out newAppDark, out newTaskbarDark);
            if (newAppDark != _isDarkMode || newTaskbarDark != _isTaskbarDark)
            {
                _isDarkMode = newAppDark;
                _isTaskbarDark = newTaskbarDark;
                _lastCpuIconKey = int.MinValue;
                _lastGpuIconKey = int.MinValue;
                _trayUpdateThrottle.Reset();
                ApplyThemeToControls();
                RefreshStatus();
            }
        }


        private string GetThemeButtonLabel()
        {
            switch (_themePref)
            {
                case ThemePreference.Dark: return "Theme: Dark ▾";
                case ThemePreference.Radeon: return "Theme: AMD Radeon ▾";
                case ThemePreference.Afterburner: return "Theme: Afterburner ▾";
                case ThemePreference.Light: return "Theme: Light ▾";
                case ThemePreference.Xmas: return "❄ Theme: Xmas ▾";
                case ThemePreference.StandbyOled: return "● Theme: Standby OLED ▾";
                default: return string.Format("Theme: System ({0}) ▾", _isDarkMode ? "Dark" : "Light");
            }
        }

        private void SelectThemePreference(ThemePreference pref)
        {
            if (_themePref == pref) return;
            _themePref = pref;
            SaveSettings();
            DetectSystemTheme(out _isDarkMode, out _isTaskbarDark);
            _lastCpuIconKey = int.MinValue;
            _lastGpuIconKey = int.MinValue;
            _trayUpdateThrottle.Reset();
            ApplyThemeToControls();
            RefreshStatus();
        }

        private void ShowThemePickerMenu()
        {
            if (_themeToggleBtn == null) return;
            if (_themeMenu != null)
            {
                ContextMenuStrip prevThemeMenu = _themeMenu;
                _themeMenu = null;
                SafeDisposeContextMenuDeferred(prevThemeMenu);
            }

            ContextMenuStrip menu = new ContextMenuStrip();
            AddThemeMenuItem(menu, "● Standby OLED (Obsidian & Orange)", ThemePreference.StandbyOled,
                Color.FromArgb(0x09, 0x09, 0x0B), Color.FromArgb(0xFF, 0x55, 0x22), Color.FromArgb(0x2E, 0x2E, 0x35));
            AddThemeMenuItem(menu, "System (Auto Dark/Light)", ThemePreference.System,
                _isDarkMode ? DarkBg : LightBg, _isDarkMode ? DarkAccent : LightAccent, _isDarkMode ? Color.FromArgb(0x45, 0x47, 0x5A) : Color.FromArgb(0x94, 0xA3, 0xB8));
            AddThemeMenuItem(menu, "Dark (Midnight Slate)", ThemePreference.Dark,
                DarkBg, DarkAccent, Color.FromArgb(0x45, 0x47, 0x5A));
            AddThemeMenuItem(menu, "AMD Radeon (Adrenalin Crimson)", ThemePreference.Radeon,
                RadeonBg, RadeonAccent, Color.FromArgb(0x9F, 0x12, 0x39));
            AddThemeMenuItem(menu, "Afterburner (Carbon Neon)", ThemePreference.Afterburner,
                AbBg, AbGreen, Color.FromArgb(0x16, 0x65, 0x34));
            AddThemeMenuItem(menu, "Light (Clean Daylight)", ThemePreference.Light,
                LightBg, LightAccent, Color.FromArgb(0x94, 0xA3, 0xB8));
            AddThemeMenuItem(menu, "❄ Xmas Edition (Snow & Crimson)", ThemePreference.Xmas,
                XmasBg, XmasRed, XmasBlack);

            Win11VisualStyle.ApplyThemeToMenu(menu, CurrentPalette);
            _themeMenu = menu;
            menu.Show(_themeToggleBtn, new Point(0, _themeToggleBtn.Height));
        }

        private void AddThemeMenuItem(ContextMenuStrip menu, string title, ThemePreference pref, Color fill, Color accent, Color border)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(title);
            item.Image = Win11VisualStyle.CreateColorSwatch(fill, accent, border);
            item.Checked = (_themePref == pref);
            item.Click += (s, e) => SelectThemePreference(pref);
            menu.Items.Add(item);
        }

        private void CycleThemePreference()
        {
            ThemePreference next;
            if (_themePref == ThemePreference.System) next = ThemePreference.Dark;
            else if (_themePref == ThemePreference.Dark) next = ThemePreference.Radeon;
            else if (_themePref == ThemePreference.Radeon) next = ThemePreference.Afterburner;
            else if (_themePref == ThemePreference.Afterburner) next = ThemePreference.Light;
            else if (_themePref == ThemePreference.Light) next = ThemePreference.Xmas;
            else if (_themePref == ThemePreference.Xmas) next = ThemePreference.StandbyOled;
            else next = ThemePreference.System;

            SelectThemePreference(next);
        }

        private void ApplyThemeToControls()
        {
            if (SystemInformation.HighContrast)
            {
                BackColor = SystemColors.Window;
                ForeColor = SystemColors.WindowText;
                foreach (Label h in _sectionHeaders)
                    h.ForeColor = SystemColors.HotTrack;
                foreach (Panel c in _sectionCards)
                    c.BackColor = SystemColors.Control;
                foreach (Label l in _staticLabels)
                {
                    l.BackColor = SystemColors.Control;
                    l.ForeColor = SystemColors.ControlText;
                }
                if (_telemetryTiles != null)
                {
                    ThemePalette hcPal = CurrentPalette;
                    for (int i = 0; i < _telemetryTiles.Length; i++)
                    {
                        if (_telemetryTiles[i] != null) _telemetryTiles[i].ApplyTheme(hcPal);
                    }
                }
                if (_curveCanvas != null) _curveCanvas.Invalidate();
                if (_liveCanvas != null) _liveCanvas.Invalidate();
                if (_perfCanvas != null) _perfCanvas.Invalidate();
                if (_sensorsTable != null) _sensorsTable.ApplyTheme(CurrentPalette);
                if (_sensorsPopOutForm != null && !_sensorsPopOutForm.IsDisposed) _sensorsPopOutForm.ApplyTheme();
                if (_trendPopOutForm != null && !_trendPopOutForm.IsDisposed) _trendPopOutForm.ApplyTheme();
                if (_perfPopOutForm != null && !_perfPopOutForm.IsDisposed) _perfPopOutForm.ApplyTheme();
                if (_wideAllPoppedOutLabel != null) { ThemePalette curHcPal = CurrentPalette; _wideAllPoppedOutLabel.BackColor = curHcPal.Surface; _wideAllPoppedOutLabel.ForeColor = curHcPal.TextDim; }
                return;
            }

            bool isRadeon = (_themePref == ThemePreference.Radeon);
            bool isXmas = IsXmas;
            bool isStandby = IsStandbyOled;
            ThemePalette pal = CurrentPalette;
            Color bg = pal.Bg;
            Color surface = pal.Surface;
            Color surface2 = pal.Surface2;
            Color text = pal.Text;
            Color textDim = pal.TextDim;
            Color accent = isStandby ? pal.Accent : (isXmas ? XmasRed : (isRadeon ? Color.FromArgb(0xFB, 0x71, 0x85) : (IsAb ? AbGreen : (_isDarkMode ? DarkAccent : LightAccent))));

            BackColor = bg;
            ForeColor = text;

            if (_headerLogoBox != null)
            {
                _headerLogoBox.BackColor = bg;
                _headerLogoConceptId = isStandby ? 7 : (isXmas ? 6 : (isRadeon ? 4 : (IsAb ? 5 : 1)));
                Image oldImg = _headerLogoBox.Image;
                _headerLogoBox.Image = AppLogoRenderer.RenderConceptWithoutImpeller(_headerLogoConceptId, Math.Max(84, _headerLogoBox.Width));
                if (oldImg != null) oldImg.Dispose();
                _headerLogoBox.Invalidate();
            }

            if (_hwBadgeLabel != null)
            {
                _hwBadgeLabel.BackColor = bg;
                _hwBadgeLabel.ForeColor = text;
            }

            if (_hwSubLabel != null)
            {
                _hwSubLabel.BackColor = bg;
                _hwSubLabel.ForeColor = textDim;
            }

            if (_biosPowerLabel != null)
            {
                _biosPowerLabel.BackColor = bg;
                _biosPowerLabel.ForeColor = textDim;
            }
            UpdateBiosPowerModeStyles(_lastActiveBiosModeCode);

            Color cardBorder = pal.Border;

            UpdateViewModeButtonStyle();

            if (_driversMenuBtn != null)
            {
                Win11VisualStyle.StyleModernButton(_driversMenuBtn, surface2, text, cardBorder, _isDarkMode);
            }

            if (_themeToggleBtn != null)
            {
                _themeToggleBtn.Text = GetThemeButtonLabel();
                Color themeBtnBg = isStandby ? surface2 : (isXmas ? XmasRed : (isRadeon ? RadeonAccent : (IsAb ? AbGreen : surface2)));
                Color themeBtnFg = isStandby ? pal.Text : ((isXmas || isRadeon) ? Color.White : (IsAb ? Color.Black : text));
                Color themeBtnBorder = isStandby ? pal.Accent : (isXmas ? XmasBlack : (isRadeon ? Color.FromArgb(0xFB, 0x71, 0x85) : (IsAb ? AbGreen : cardBorder)));
                Win11VisualStyle.StyleModernButton(_themeToggleBtn, themeBtnBg, themeBtnFg, themeBtnBorder, _isDarkMode || isRadeon || isXmas);
            }

            foreach (Label h in _sectionHeaders)
                h.ForeColor = accent;

            UpdateCalibrationBadge();

            foreach (Panel c in _sectionCards)
            {
                c.BackColor = surface;
                c.Invalidate();
            }

            if (_wideRightPanel != null)
                _wideRightPanel.BackColor = surface;
            if (_wideRightHeaderLabel != null)
            {
                _wideRightHeaderLabel.BackColor = surface;
                _wideRightHeaderLabel.ForeColor = accent;
            }
            UpdateWideRightButtonStyles();

            foreach (Label l in _staticLabels)
            {
                l.BackColor = surface;
                l.ForeColor = textDim;
            }

            if (_telemetryTiles != null)
            {
                for (int i = 0; i < _telemetryTiles.Length; i++)
                {
                    if (_telemetryTiles[i] != null) _telemetryTiles[i].ApplyTheme(pal);
                }
            }

            _modeLabel.BackColor = surface;
            _modeLabel.ForeColor = accent;

            _pct1Label.BackColor = surface;
            _pct2Label.BackColor = surface;

            if (_fanTargetCombo != null)
            {
                Win11VisualStyle.ApplyDarkComboTheme(_fanTargetCombo, pal);
            }

            if (_customModeCombo != null)
            {
                Win11VisualStyle.ApplyDarkComboTheme(_customModeCombo, pal);
            }

            if (_samplingCombo != null)
            {
                Win11VisualStyle.ApplyDarkComboTheme(_samplingCombo, pal);
            }
            if (_samplingLabel != null)
            {
                _samplingLabel.ForeColor = textDim;
            }

            if (_curveCanvas != null)
            {
                _curveCanvas.IsDarkMode = _isDarkMode;
                _curveCanvas.IsRadeonTheme = isRadeon; _curveCanvas.IsAfterburnerTheme = IsAb; _curveCanvas.IsXmasTheme = isXmas; _curveCanvas.IsStandbyOledTheme = isStandby;
                _curveCanvas.Invalidate();
            }
            if (_liveCanvas != null)
            {
                _liveCanvas.IsDarkMode = _isDarkMode;
                _liveCanvas.IsRadeonTheme = isRadeon; _liveCanvas.IsAfterburnerTheme = IsAb; _liveCanvas.IsXmasTheme = isXmas; _liveCanvas.IsStandbyOledTheme = isStandby;
                _liveCanvas.Invalidate();
            }
            if (_perfCanvas != null)
            {
                _perfCanvas.IsDarkMode = _isDarkMode;
                _perfCanvas.IsRadeonTheme = isRadeon; _perfCanvas.IsAfterburnerTheme = IsAb; _perfCanvas.IsXmasTheme = isXmas; _perfCanvas.IsStandbyOledTheme = isStandby;
                _perfCanvas.Invalidate();
            }
            if (_sensorsTable != null)
            {
                _sensorsTable.ApplyTheme(pal);
            }
            if (_sensorsPopOutForm != null && !_sensorsPopOutForm.IsDisposed)
            {
                _sensorsPopOutForm.ApplyTheme();
            }
            if (_trendPopOutForm != null && !_trendPopOutForm.IsDisposed)
            {
                _trendPopOutForm.ApplyTheme();
            }
            if (_perfPopOutForm != null && !_perfPopOutForm.IsDisposed)
            {
                _perfPopOutForm.ApplyTheme();
            }
            if (_wideAllPoppedOutLabel != null)
            {
                _wideAllPoppedOutLabel.BackColor = surface;
                _wideAllPoppedOutLabel.ForeColor = textDim;
            }

            UpdateCurveTabStyles();

            if (_curveHintLabel != null)
            {
                _curveHintLabel.BackColor = surface;
                _curveHintLabel.ForeColor = textDim;
                UpdateCurveHint();
            }

            _fan1Slider.BackColor = surface;
            _fan1Slider.AccentOverride = pal.Accent;
            _fan1Slider.FloorThreshold = FanCurveProfile.ApuMinSpinPct;
            _fan1Slider.Invalidate();
            _fan2Slider.BackColor = surface;
            _fan2Slider.AccentOverride = pal.SecondaryAccent;
            _fan2Slider.FloorThreshold = FanCurveProfile.SysMinSpinPct;
            _fan2Slider.Invalidate();
            Win11VisualStyle.ApplyDarkExplorerTheme(this, pal.IsDark);
            _fan1SliderPct.BackColor = surface;
            _fan1SliderPct.ForeColor = text;
            _fan2SliderPct.BackColor = surface;
            _fan2SliderPct.ForeColor = text;
            for (int e = 0; e < _extraFanSliders.Length; e++)
            {
                if (_extraFanSliders[e] != null)
                {
                    _extraFanSliders[e].BackColor = surface;
                    _extraFanSliders[e].AccentOverride = TelemetryTileControl.ResolveSeriesColor(10 + e, pal);
                    _extraFanSliders[e].FloorThreshold = FanCurveProfile.GetMinSpinPct(3 + e);
                    _extraFanSliders[e].Invalidate();
                }
                if (_extraFanSliderLabels[e] != null)
                {
                    _extraFanSliderLabels[e].BackColor = surface;
                    _extraFanSliderLabels[e].ForeColor = textDim;
                }
                if (_extraFanSliderPcts[e] != null)
                {
                    _extraFanSliderPcts[e].BackColor = surface;
                    _extraFanSliderPcts[e].ForeColor = text;
                }
                if (_extraFanAutoBtns[e] != null)
                {
                    Win11VisualStyle.StyleModernButton(_extraFanAutoBtns[e], surface2, text, cardBorder, _isDarkMode);
                }
            }

            foreach (Button b in new[] { _autoTuneCustomBtn, _basicCalibrateBtn, _addCustomBtn, _importCurveBtn, _exportCurveBtn, _deleteCustomBtn, _fan1AutoBtn, _fan2AutoBtn, _allAutoBtn, _closeBtn })
            {
                if (b != null)
                {
                    bool highlight = (b == _autoTuneCustomBtn || b == _basicCalibrateBtn);
                    Color btnFg = highlight ? accent : text;
                    Color btnBorder = highlight ? Win11VisualStyle.Blend(cardBorder, accent, 0.55f) : cardBorder;
                    Win11VisualStyle.StyleModernButton(b, surface2, btnFg, btnBorder, _isDarkMode);
                }
            }

            foreach (CheckBox cb in new[] { _showCpuTrayCb, _showGpuTrayCb, _showOverlayCb, _lockOverlayCb, _autostartCb, _alwaysOnTopCb, _useFahrenheitCb, _trayCb })
            {
                if (cb != null)
                {
                    cb.BackColor = surface;
                    cb.ForeColor = text;
                    cb.Invalidate();
                }
            }

            if (_errorBanner != null)
            {
                _errorBanner.BackColor = _isDarkMode ? ErrorBgDark : ErrorBgLight;
                _errorBanner.ForeColor = _isDarkMode ? ErrorFgDark : ErrorFgLight;
            }

            if (_customLabel != null)
            {
                _customLabel.BackColor = surface;
                _customLabel.ForeColor = textDim;
            }
            if (_optCardOsdConfigBtn != null)
            {
                Win11VisualStyle.StyleModernButton(_optCardOsdConfigBtn, surface2, text, cardBorder, _isDarkMode);
            }
            if (_overlayForm != null)
            {
                _overlayForm.IsRadeonTheme = isRadeon; _overlayForm.IsAfterburnerTheme = IsAb; _overlayForm.IsXmasTheme = isXmas; _overlayForm.IsStandbyOledTheme = isStandby;
                _overlayForm.Invalidate();
            }
            UpdateOsdStudioStyles();

            if (_driversMenu != null && !_driversMenu.IsDisposed)
            {
                Win11VisualStyle.ApplyThemeToMenu(_driversMenu, CurrentPalette);
            }
            RebuildTrayContextMenus();

            UpdateModeButtonStyles(_lastSelectedModeCode);
            ApplyWin11WindowFrame();
        }

        private void ApplyWin11WindowFrame()
        {
            if (!IsHandleCreated || IsDisposed) return;
            ThemePalette pal = CurrentPalette;
            Win11VisualStyle.ApplyWindowFrame(this, pal.IsDark, pal.Bg, pal.Text, pal.WindowBorder);
        }

    }
}
