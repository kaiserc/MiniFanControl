# Accessibility Statement

**MiniFanControl** aims to be usable by as many people as possible, including users who rely on keyboard navigation, high-contrast color schemes, or assistive technologies on Windows.

---

## Supported Environments

- **Operating System:** Windows 10 and Windows 11 (x64)
- **UI Framework:** Windows Forms (.NET Framework 4.8 and .NET 10.0-windows) with native **`PerMonitorV2` High-DPI Scaling** (100%–200%+ / 4K crispness and live `WM_DPICHANGED` monitor-switch rescaling)
- **Visual Themes:** 6 built-in themes (**System Auto**, **Dark**, **Light**, **AMD Radeon**, **MSI Afterburner**, and **Xmas Edition**) plus **Basic / Advanced Dashboard Mode** progressive disclosure to reduce visual density when desired

---

## Accessibility Features

- **Contrast & Theming:** Multiple high-contrast UI themes (`ThemePreference.cs`) to support readability in different lighting conditions and color preferences.
- **Native PerMonitorV2 High-DPI Scaling & Basic Mode:** Deterministic 96-DPI-baseline scaling (`DpiScaler.cs`) scales dialogs, `MainForm`, custom-painted tiles/sliders/canvases, and `GraphicsUnit.Pixel` In-Game OSD fonts cleanly across 100%–200%+ and mixed-DPI multi-monitor setups without bitmap blurriness. **Basic Mode** collapses the dashboard to 3 large hero tiles (`CPU`, `APU FAN`, `SYS FAN`) and simplified controls for reduced visual clutter.
- **Accessible Controls & Labels:** Standard Windows Forms controls and custom controls (`ModernSlider`, `FanCurveCanvas`, `LiveTelemetryCanvas`, `LivePerformanceCanvas`) with descriptive labels, tooltips, keyboard `TabStop` / UIA role metadata, and localization support (`Localization.cs` + 6 community packs in `lang/`).
- **CLI & Headless Support:** Core diagnostics, self-tests, profile exports, and fan/hardware queries can be run from the command line via `minifan-helper.exe` without requiring the graphical interface.

---

## Known Limitations

- **Custom-Drawn Canvases:** Interactive graphical controls such as the fan curve editor (`FanCurveCanvas`), live telemetry sparklines (`LiveTelemetryCanvas`), and performance graphs (`LivePerformanceCanvas`) are custom-drawn GDI+ surfaces and may have limited screen-reader or keyboard-only granularity compared to standard form controls.
- **In-Game OSD HUD:** The transparent CapFrameX-style overlay (`CapFrameXOverlayForm`) is designed as a click-through visual overlay and is not intended for screen-reader interaction.

---

## Reporting Accessibility Barriers

If you encounter an accessibility barrier—such as missing keyboard focus, unreadable contrast, missing accessible names/labels, or screen-reader issues—please open an issue using our [Bug Report template](https://github.com/kaiserc/MiniFanControl/issues/new?template=bug_report.md) and include:

- Your Windows version and display scaling (DPI) settings
- Any assistive technology used (e.g., Narrator, NVDA, Magnifier, Windows High Contrast)
- The screen or dialog where the issue occurred
