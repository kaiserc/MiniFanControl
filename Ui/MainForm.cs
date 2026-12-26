using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MiniFanControl
{
    public partial class MainForm : Form
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid PowerSettingGuid, uint Flags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterPowerSettingNotification(IntPtr Handle);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate uint DeviceNotifyCallbackRoutine(IntPtr context, uint type, IntPtr setting);

        [StructLayout(LayoutKind.Sequential)]
        private struct DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS
        {
            public IntPtr Callback;
            public IntPtr Context;
        }

        [DllImport("powrprof.dll", SetLastError = true)]
        private static extern uint PowerRegisterSuspendResumeNotification(
            uint flags,
            ref DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS recipient,
            out IntPtr registrationHandle);

        [DllImport("powrprof.dll", SetLastError = true)]
        private static extern uint PowerUnregisterSuspendResumeNotification(IntPtr registrationHandle);

        private const uint DEVICE_NOTIFY_CALLBACK = 2u;

        private const int WM_HOTKEY              = 0x0312;
        private const int WM_POWERBROADCAST      = 0x0218;
        private const int PBT_APMSUSPEND         = 0x0004;
        private const int PBT_APMRESUMEAUTOMATIC = 0x0012;
        private const int PBT_APMRESUMESUSPEND   = 0x0007;
        private const int PBT_POWERSETTINGCHANGE = 0x8013;

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct POWERBROADCAST_SETTING
        {
            public Guid PowerSetting;
            public int DataLength;
            public byte Data;
        }

        // Official Windows SDK GUID_CONSOLE_DISPLAY_STATE (0 = Off, 1 = On, 2 = Dimmed)
        private static readonly Guid GUID_CONSOLE_DISPLAY_STATE = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
        private static readonly Guid GUID_MONITOR_POWER_ON     = new Guid("02731015-4510-4526-99e6-e5a17ebd1aea");
        private static readonly Guid GUID_LOW_POWER_EPOCH      = new Guid("fc8b2612-a7f4-42f1-82bb-23d948fe4457");

        private IntPtr _hDisplayStateNotify = IntPtr.Zero;
        private IntPtr _hMonitorPowerNotify = IntPtr.Zero;
        private IntPtr _hLowPowerEpochNotify = IntPtr.Zero;
        private IntPtr _hSuspendResumeNotify = IntPtr.Zero;
        private DeviceNotifyCallbackRoutine _suspendResumeCallback;
        private readonly object _powerStateLock = new object();
        private int _powerEventEpoch = 0;

        private const uint MOD_ALT       = 0x0001;
        private const uint MOD_CONTROL   = 0x0002;
        private const uint MOD_NOREPEAT  = 0x4000;
        private const uint VK_F9         = 0x78;
        private const uint VK_F10        = 0x79;
        private const uint VK_F11        = 0x7A;
        private const uint VK_F12        = 0x7B;

        private const int HOTKEY_TOGGLE_OSD = 9001;
        private const int HOTKEY_CYCLE_MODE = 9002;
        private const int HOTKEY_LOCK_OSD   = 9003;
        private const int HOTKEY_RESET_AUTO = 9004;

        public const string APP_VERSION         = "1.9.0";
        public const string SCHTASK_NAME        = "MiniFanControl_Autostart";
        public const string URL_GMKTEC_DRIVERS  = "https://www.gmktec.com/pages/drivers-and-software";
        public const string URL_AMD_DRIVERS     = "https://www.amd.com/en/support/download/drivers.html";
        public const string URL_KOFI_DONATE     = "https://ko-fi.com/kaiser76";

        private const int DEFAULT_REFRESH_MS = 1000;
        private const int FAST_REFRESH_MS   = 400;

        // Dark Palette
        private static readonly Color DarkBg       = Color.FromArgb(0x14, 0x14, 0x1E);
        private static readonly Color DarkSurface  = Color.FromArgb(0x22, 0x22, 0x32);
        private static readonly Color DarkSurface2 = Color.FromArgb(0x2E, 0x30, 0x44);
        private static readonly Color DarkText     = Color.FromArgb(0xFF, 0xFF, 0xFF);
        private static readonly Color DarkTextDim  = Color.FromArgb(0x94, 0x99, 0xB0);
        private static readonly Color DarkAccent   = Color.FromArgb(0x89, 0xB4, 0xFA);
        private static readonly Color DarkTeal     = Color.FromArgb(0x2D, 0xD4, 0xBF);

        // Light Palette
        private static readonly Color LightBg       = Color.FromArgb(0xF3, 0xF4, 0xF6);
        private static readonly Color LightSurface  = Color.FromArgb(0xFF, 0xFF, 0xFF);
        private static readonly Color LightSurface2 = Color.FromArgb(0xE5, 0xE7, 0xEB);
        private static readonly Color LightText     = Color.FromArgb(0x00, 0x00, 0x00);
        private static readonly Color LightTextDim  = Color.FromArgb(0x4B, 0x55, 0x63);
        private static readonly Color LightAccent   = Color.FromArgb(0x1D, 0x4E, 0xD8);
        private static readonly Color LightTeal     = Color.FromArgb(0x0D, 0x94, 0x88);

        // AMD Radeon (Adrenalin Crimson / Ruby) Palette
        private static readonly Color RadeonBg       = Color.FromArgb(0x14, 0x0A, 0x0D);
        private static readonly Color RadeonSurface  = Color.FromArgb(0x21, 0x11, 0x16);
        private static readonly Color RadeonSurface2 = Color.FromArgb(0x34, 0x19, 0x21);
        private static readonly Color RadeonText     = Color.FromArgb(0xFF, 0xF1, 0xF2);
        private static readonly Color RadeonTextDim  = Color.FromArgb(0xCB, 0x9E, 0xA8);
        private static readonly Color RadeonAccent   = Color.FromArgb(0xE1, 0x1D, 0x48);
        private static readonly Color RadeonOrange   = Color.FromArgb(0xF9, 0x73, 0x16);

        // MSI Afterburner Homage Palette (gunmetal carbon, brushed steel, toxic neon green, cyan, amber)
        private static readonly Color AbBg       = Color.FromArgb(0x13, 0x15, 0x19);
        private static readonly Color AbSurface  = Color.FromArgb(0x1C, 0x20, 0x26);
        private static readonly Color AbSurface2 = Color.FromArgb(0x25, 0x2B, 0x35);
        private static readonly Color AbText     = Color.FromArgb(0xEE, 0xF2, 0xF6);
        private static readonly Color AbTextDim  = Color.FromArgb(0x8A, 0x96, 0xA8);
        private static readonly Color AbGreen    = Color.FromArgb(0x00, 0xE6, 0x76);
        private static readonly Color AbCyan     = Color.FromArgb(0x00, 0xE5, 0xFF);
        private static readonly Color AbOrange   = Color.FromArgb(0xFF, 0x91, 0x00);

        // Xmas Edition Palette (Crisp Snow-White background, Jet Obsidian Black ink & borders, Festive Crimson Red accents)
        private static readonly Color XmasBg        = Color.FromArgb(0xFF, 0xFF, 0xFF);
        private static readonly Color XmasSurface   = Color.FromArgb(0xFF, 0xFF, 0xFF);
        private static readonly Color XmasSurface2  = Color.FromArgb(0xF4, 0xF4, 0xF5);
        private static readonly Color XmasText      = Color.FromArgb(0x09, 0x09, 0x0B);
        private static readonly Color XmasTextDim   = Color.FromArgb(0x3F, 0x3F, 0x46);
        private static readonly Color XmasRed       = Color.FromArgb(0xDC, 0x26, 0x26);
        private static readonly Color XmasRedDeep   = Color.FromArgb(0x99, 0x1B, 0x1B);
        private static readonly Color XmasBlack     = Color.FromArgb(0x18, 0x18, 0x1B);

        private static readonly Color ErrorBgDark   = Color.FromArgb(0x3A, 0x1A, 0x1A);
        private static readonly Color ErrorFgDark   = Color.FromArgb(0xF3, 0x8B, 0xA8);
        private static readonly Color ErrorBgLight  = Color.FromArgb(0xFE, 0xE2, 0xE2);
        private static readonly Color ErrorFgLight  = Color.FromArgb(0x99, 0x1B, 0x1B);

        // Cached shared button fonts (prevents GDI HFONT allocations on every 1.5s refresh tick)
        private static readonly Font TabFontBold     = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        private static readonly Font TabFontRegular  = new Font("Segoe UI", 8.5f, FontStyle.Regular);
        private static readonly Font ModeFontBold    = new Font("Segoe UI", 9.25f, FontStyle.Bold);
        private static readonly Font ModeFontRegular = new Font("Segoe UI", 9.25f, FontStyle.Regular);

        private readonly HardwareBackend _hw = new HardwareBackend();
        private readonly DemoBackend _demo = new DemoBackend();
        private readonly SystemHardwareInfo _sysInfo;
        private readonly AppSettings _settings = new AppSettings();
        private OsdOverlayConfig _osd { get { return _settings.Osd; } }
        private FanControllerService _controller;
        private bool _demoMode
        {
            get { return _controller != null ? _controller.DemoMode : _initialDemoMode; }
            set
            {
                _initialDemoMode = value;
                if (_controller != null) _controller.DemoMode = value;
            }
        }
        private bool _initialDemoMode;

        private bool IsAb { get { return _themePref == ThemePreference.Afterburner; } }
        private bool IsXmas { get { return _themePref == ThemePreference.Xmas; } }
        private bool IsStandbyOled { get { return _themePref == ThemePreference.StandbyOled; } }
        private ThemePalette CurrentPalette { get { return ThemePalette.Resolve(_themePref, _isDarkMode); } }
        private ContextMenuStrip _themeMenu;
        private ThemePreference _themePref
        {
            get { return _settings.ThemePref; }
            set { _settings.ThemePref = value; }
        }
        private bool _isDarkMode = true;
        private bool _isTaskbarDark = true;

        private bool _showCpuTray { get { return _settings.ShowCpuTray; } set { _settings.ShowCpuTray = value; } }
        private bool _showGpuTray { get { return _settings.ShowGpuTray; } set { _settings.ShowGpuTray = value; } }
        private bool _showOverlay { get { return _settings.ShowOverlay; } set { _settings.ShowOverlay = value; } }
        private bool _lockOverlay { get { return _settings.LockOverlay; } set { _settings.LockOverlay = value; } }
        private bool _restoreAutoOnExit { get { return _settings.RestoreAutoOnExit; } set { _settings.RestoreAutoOnExit = value; } }
        private bool _closeToTray { get { return _settings.CloseToTray; } set { _settings.CloseToTray = value; } }
        private bool _useFahrenheit { get { return _settings.UseFahrenheit; } set { _settings.UseFahrenheit = value; } }
        private bool _silentSleepStandby { get { return _settings.SilentSleepStandby; } set { _settings.SilentSleepStandby = value; } }
        private bool _forceFullExit = false;
        private bool _isUnitTest = false;
        private bool _alwaysOnTop { get { return _settings.AlwaysOnTop; } set { _settings.AlwaysOnTop = value; } }
        private bool _enableGlobalHotkeys { get { return _settings.EnableGlobalHotkeys; } set { _settings.EnableGlobalHotkeys = value; } }
        private bool _hotkeysRegistered = false;
        private bool _startMinimized = false;
        private bool _safeExitRestored = false;
        private readonly TelemetrySessionStats _sessionStats = new TelemetrySessionStats();
        private CapFrameXOverlayForm _overlayForm;

        private IntPtr _cpuIconHandle = IntPtr.Zero;
        private IntPtr _gpuIconHandle = IntPtr.Zero;
        private int _lastCpuIconKey = int.MinValue;
        private int _lastGpuIconKey = int.MinValue;
        private readonly RefreshThrottle _trayUpdateThrottle = new RefreshThrottle(TimeSpan.FromMilliseconds(1000));
        private readonly RefreshThrottle _trayTooltipThrottle = new RefreshThrottle(TimeSpan.FromMilliseconds(3000));

        private DateTime _rampUntil = DateTime.MinValue;

        private readonly WatchdogHost _watchdogHost = new WatchdogHost();
        private volatile string _uiWriteErrorBannerDetail = null;
        private volatile int _uiWriteErrorFailCount = 0;
        private readonly Dictionary<string, DateTime> _trayAlertLastShownUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private bool _wasEmergencyThermalActiveForAlert = false;

        internal static bool ShouldEmitTraySafetyAlert(
            bool enabled,
            bool windowHiddenOrMinimized,
            bool isUnitTest,
            string category,
            Dictionary<string, DateTime> lastShownByCategory,
            DateTime nowUtc,
            TimeSpan cooldown)
        {
            if (!enabled || !windowHiddenOrMinimized || isUnitTest) return false;
            string key = string.IsNullOrEmpty(category) ? "general" : category;
            if (lastShownByCategory != null)
            {
                DateTime prev;
                if (lastShownByCategory.TryGetValue(key, out prev) && (nowUtc - prev) < cooldown)
                {
                    return false;
                }
                lastShownByCategory[key] = nowUtc;
            }
            return true;
        }

        private void NotifySafetyTrayAlertIfMinimized(string category, string title, string message, ToolTipIcon icon, int cooldownSeconds = 60)
        {
            bool hiddenOrMin = !Visible || WindowState == FormWindowState.Minimized;
            if (!ShouldEmitTraySafetyAlert(
                _settings.EnableSafetyTrayNotifications,
                hiddenOrMin,
                _isUnitTest,
                category,
                _trayAlertLastShownUtc,
                DateTime.UtcNow,
                TimeSpan.FromSeconds(Math.Max(0, cooldownSeconds))))
            {
                return;
            }
            try
            {
                NotifyIcon targetIcon = (_cpuTrayIcon != null && _cpuTrayIcon.Visible)
                    ? _cpuTrayIcon
                    : ((_gpuTrayIcon != null && _gpuTrayIcon.Visible) ? _gpuTrayIcon : null);
                if (targetIcon != null)
                {
                    targetIcon.ShowBalloonTip(5000, title ?? "MiniFanControl Safety Alert", message ?? "", icon);
                }
            }
            catch { }
        }

        internal DemoBackend DemoBackend { get { return _demo; } }
        internal int LastAppliedApuPct { get { return _controller != null ? _controller.LastAppliedApuPct : -1; } }
        internal int LastAppliedSysPct { get { return _controller != null ? _controller.LastAppliedSysPct : -1; } }
        internal int LastAppliedEcMode { get { return _controller != null ? _controller.LastAppliedEcMode : -1; } }
        internal string LastHardwareWriteError { get { return _controller != null ? _controller.LastHardwareWriteError : null; } }
        internal int ConsecutiveWriteFailures { get { return _controller != null ? _controller.ConsecutiveWriteFailures : 0; } }
        internal bool ReadOnlyFailsafeLatched { get { return _controller != null && _controller.ReadOnlyFailsafeLatched; } }
        private bool IsReadOnlyMonitoringMode
        {
            get
            {
                return !_demoMode && _hw != null && _hw.Profile != null && _hw.Profile.IsInherentlyReadOnly;
            }
        }
        private bool UseDesktopCpuFanLabel
        {
            get
            {
                if (_demoMode || _hw == null) return false;
                if (_hw.IsActiveSuperIoNuvoton) return true;
                if (_hw.Profile != null && _hw.Profile.HasExplicitSuperIoChannelMap())
                {
                    FanChannelDescriptor ch1 = _hw.Profile.GetFanChannel(1);
                    if (ch1 != null && !string.IsNullOrEmpty(ch1.Label)
                        && ch1.Label.IndexOf("CPU", StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
                return false;
            }
        }
        private string PrimaryFanDisplayName { get { return UseDesktopCpuFanLabel ? "CPU Fan" : "APU Fan"; } }
        private string PrimaryFanShortTag { get { return UseDesktopCpuFanLabel ? "CPU" : "APU"; } }
        private string SecondaryFanDisplayName
        {
            get
            {
                if (!_demoMode && _hw != null && _hw.Profile != null && _hw.Profile.HasExplicitSuperIoChannelMap())
                {
                    FanChannelDescriptor ch2 = _hw.Profile.GetFanChannel(2);
                    if (ch2 != null && !string.IsNullOrEmpty(ch2.Label)
                        && !ch2.Label.Equals("SYS FAN", StringComparison.OrdinalIgnoreCase))
                        return ch2.Label;
                }
                return "Sys Fan";
            }
        }
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int RegisterWindowMessage(string lpString);

        private static readonly int WM_TASKBARCREATED = RegisterWindowMessage("TaskbarCreated");
        private volatile bool _isWindowsShuttingDown = false;

        private SessionEndingEventHandler _sessionEndingHandler;
        private PowerModeChangedEventHandler _powerModeChangedHandler;
        private string _pendingActionText = null;
        private int _rampTargetFan = 0;

        // 4 Built-in EC profiles with separate APU (Fan 1) & System RAM/NVMe (Fan 2) curves
        // Single source of truth shared with HeadlessDaemon via FanCurveProfile.CreateBuiltInProfiles()
        private readonly FanCurveProfile[] _builtInProfiles = FanCurveProfile.CreateBuiltInProfiles();

        private readonly List<FanCurveProfile> _customProfiles = new List<FanCurveProfile>();
        private FanCurveProfile _apuProfile
        {
            get { return _controller != null ? _controller.ApuProfile : _builtInProfiles[0]; }
            set { if (_controller != null) _controller.ApuProfile = value; }
        }
        private FanCurveProfile _sysProfile
        {
            get { return _controller != null ? _controller.SysProfile : _builtInProfiles[0]; }
            set { if (_controller != null) _controller.SysProfile = value; }
        }
        private bool _hasDualFans
        {
            get { return _settings.HasDualFans; }
            set
            {
                _settings.HasDualFans = value;
                if (_controller != null) _controller.HasDualFans = value;
            }
        }
        private bool _emergencyThermalActive
        {
            get { return _controller != null && _controller.EmergencyThermalActive; }
        }

        private readonly List<Label> _sectionHeaders = new List<Label>();
        private readonly List<Panel> _sectionCards = new List<Panel>();
        private readonly List<Label> _staticLabels = new List<Label>();
        private Panel _modeCardPanel;
        private Label _manualFanHeaderLabel;
        private Panel _fanCardPanel;
        private Label _optHeaderLabel;
        private Panel _optCardPanel;
        private bool _manualFanControlVisible = true;
        private Panel _wideRightPanel;
        private Label _wideRightHeaderLabel;
        private Button _wideTrendBtn;
        private Button _widePerfBtn;
        private Button _wideSensorsBtn;
        private int _wideRightMode = 0; // 0 = Live Trend, 1 = Live Perf, 2 = Sensors
        private bool _wideRightShowPerf
        {
            get { return _wideRightMode == 1; }
            set { _wideRightMode = value ? 1 : 0; }
        }

        private Label _hwBadgeLabel;
        private Label _hwSubLabel;
        private Label _biosPowerLabel;
        private readonly Button[] _biosModeButtons = new Button[3]; // 0=Balanced, 1=Performance, 2=Silent
        private int _lastActiveBiosModeCode = -1;
        private Button _viewModeToggleBtn;
        private Button _driversMenuBtn;
        private ContextMenuStrip _driversMenu;
        private Button _themeToggleBtn;
        private Panel _statusCardPanel;
        private Label _modeHeaderLabel;
        private Label _statusModeStaticLbl;
        private Label _statusApuStaticLbl;
        private Label _statusSysStaticLbl;
        private bool _basicDashboardMode
        {
            get { return _settings.BasicDashboardMode; }
            set { _settings.BasicDashboardMode = value; }
        }
        private Label _errorBanner;
        private TelemetryTileControl _cpuTile;
        private TelemetryTileControl _gpuTile;
        private TelemetryTileControl _nvmeTile;
        private TelemetryTileControl _pwrTile;
        private TelemetryTileControl _ramTile;
        private TelemetryTileControl _ambientTile;
        private TelemetryTileControl _fpsTile;
        private TelemetryTileControl _fan1Tile;
        private TelemetryTileControl _fan2Tile;
        private readonly TelemetryTileControl[] _extraFanTiles = new TelemetryTileControl[4];
        private TelemetryTileControl[] _telemetryTiles;
        private int _visibleExtraFanCount = 0;
        private Label _samplingLabel;
        private ComboBox _samplingCombo;
        private FanStatus _lastStatus;
        private int _refreshIntervalMs
        {
            get { return _settings.RefreshIntervalMs; }
            set
            {
                _settings.RefreshIntervalMs = value;
                if (_controller != null) _controller.RefreshIntervalMs = value;
            }
        }
        private string _profileOverrideId
        {
            get { return _settings.ProfileOverrideId; }
            set { _settings.ProfileOverrideId = value; }
        }
        private Label _modeLabel;
        private Label _pct1Label;
        private Label _pct2Label;
        private Label _extraFansLabel;
        private ContextMenuStrip _extraFansMenu;

        private Button[] _modeButtons = new Button[4];
        private Label _fanTargetLabel;
        private ComboBox _fanTargetCombo;
        private bool _suppressTargetComboEvent = false;
        private bool _lastDesktopTargetPlatform = false;
        private ComboBox _customModeCombo;
        private Button _activateCustomBtn;
        private Button _autoTuneCustomBtn;
        private Button _addCustomBtn;
        private Button _importCurveBtn;
        private Button _exportCurveBtn;
        private Button _deleteCustomBtn;
        private Button _basicCalibrateBtn;
        private Button _tabApuCurveBtn;
        private Button _tabSysCurveBtn;
        private readonly Button[] _tabExtraCurveBtns = new Button[4];
        private Button _tabLiveGraphBtn;
        private Button _tabPerfGraphBtn;
        private Button _tabSensorsBtn;
        private Button _tabOsdConfigBtn;
        private OsdStudioControl _osdConfigPanel;
        private bool _showingOsdConfig = false;
        private Label _customLabel;
        private FanCurveCanvas _curveCanvas;
        private LiveTelemetryCanvas _liveCanvas;
        private LivePerformanceCanvas _perfCanvas;
        private LiveSensorsTableControl _sensorsTable;
        private SensorsPopOutForm _sensorsPopOutForm;
        private PanelPopOutForm _trendPopOutForm;
        private PanelPopOutForm _perfPopOutForm;
        private Label _wideAllPoppedOutLabel;
        private bool _showingLiveTelemetry = false;
        private bool _showingPerfGraph = false;
        private bool _showingSensorsTable = false;
        private int _highlightedMetric = 0;
        private Label _curveHintLabel;
        private Label _calibBadgeLabel;

        private Button _optCardOsdConfigBtn;

        private Button _fan1AutoBtn;
        private Button _fan2AutoBtn;
        private readonly Button[] _extraFanAutoBtns = new Button[4];
        private Button _allAutoBtn;
        private Button _closeBtn;

        private ModernSlider _fan1Slider;
        private ModernSlider _fan2Slider;
        private readonly ModernSlider[] _extraFanSliders = new ModernSlider[4];
        private Label _fan1SliderStaticLbl;
        private Label _fan2SliderStaticLbl;
        private Label _fan1SliderPct;
        private Label _fan2SliderPct;
        private readonly Label[] _extraFanSliderLabels = new Label[4];
        private readonly Label[] _extraFanSliderPcts = new Label[4];
        private bool _apuManualOverride { get { return _controller != null && _controller.ApuManualOverride; } }
        private bool _sysManualOverride { get { return _controller != null && _controller.SysManualOverride; } }
        private bool _biosAutoControlActive { get { return _controller != null && _controller.IsBiosAutoControlActive; } }
        private int _apuManualPct { get { return _controller != null ? _controller.ApuManualPct : 0; } }
        private int _sysManualPct { get { return _controller != null ? _controller.SysManualPct : 0; } }
        private bool _hwWorkerPaused { get { return _controller != null && _controller.IsWorkerPaused; } }
        private string _lastHardwareWriteError { get { return _uiWriteErrorBannerDetail; } }
        private int _consecutiveWriteFailures { get { return _uiWriteErrorFailCount; } }
        private DateTime _lastWorkerSampleUtc { get { return _controller != null ? _controller.LastWorkerSampleUtc : DateTime.UtcNow; } }
        private bool _suppressComboEvent;

        private CheckBox _showCpuTrayCb;
        private CheckBox _showGpuTrayCb;
        private CheckBox _showOverlayCb;
        private CheckBox _lockOverlayCb;
        private CheckBox _autostartCb;
        private CheckBox _alwaysOnTopCb;
        private CheckBox _trayCb;
        private CheckBox _useFahrenheitCb;
        private Label _statusBarLabel;

        private System.Windows.Forms.Timer _refreshTimer;
        private System.Windows.Forms.Timer _logoSpinTimer;
        private float _logoFanAngleDeg = 0f;
        private int _lastHeaderFanRpm = 0;
        private int _headerLogoConceptId = 1;
        private NotifyIcon _cpuTrayIcon;
        private NotifyIcon _gpuTrayIcon;
        private ToolTip _uiToolTip;
        private PictureBox _headerLogoBox;
        private int _lastSelectedModeCode = 0;
        private readonly AntiCheatMonitor _antiCheatMonitor = new AntiCheatMonitor();
        private readonly WorkloadProfileSwitcher _workloadSwitcher = new WorkloadProfileSwitcher();
        private readonly SessionTelemetryLogger _sessionLogger = new SessionTelemetryLogger();
        private readonly MqttTelemetryPublisher _mqttPublisher = new MqttTelemetryPublisher();
        private bool _osdHiddenForAntiCheat = false;
        private bool _servicePausedByGui = false;
        private bool _serviceResumeOnExit = false;

        // Modeless fan calibration & setup assistant tracking (keeps MainForm & live graphs interactive)
        private FanCalibrationDialog _activeCalibrationDialog;
        private SetupAssistantDialog _activeSetupAssistantDialog;
        private bool _calibrationRunning = false;
        private bool _calibrationSavedTimerEnabled = false;
        private System.Windows.Forms.Timer _calibrationWatchdogKeepAlive;
        private DateTime _lastCalibrationGraphSampleUtc = DateTime.MinValue;
        private Action _pendingCalibrationAppliedCallback;

        private int S(int logicalPx)
        {
            return DpiScaler.Scale(logicalPx, DpiScaler.GetControlScale(this));
        }

        internal bool IsCalibrationRunning { get { return _calibrationRunning; } }
        internal bool IsCalibrationDialogOpen { get { return _activeCalibrationDialog != null && !_activeCalibrationDialog.IsDisposed; } }

        public MainForm(bool startInDemo, bool startMinimized = false, bool isUnitTest = false, int demoFanCount = 2)
        {
            _initialDemoMode = startInDemo;
            _startMinimized = startMinimized;
            _isUnitTest = isUnitTest;
            if (startInDemo && _demo != null)
            {
                _demo.SimulatedFanCount = Math.Max(2, Math.Min(6, demoFanCount));
            }
            // Seamless GUI <-> Background Service Mode handoff: pause MiniFanControlService
            // while the interactive GUI is open so curves, Auto-Tune & calibration never contend
            // over EC registers, and resume it automatically when the GUI closes.
            if (!isUnitTest && !startInDemo && WindowsServiceHost.IsServiceRunning())
            {
                string svcStopMsg;
                if (WindowsServiceHost.StopService(out svcStopMsg, 4000))
                {
                    _servicePausedByGui = true;
                    _serviceResumeOnExit = true;
                }
            }
            _sysInfo = SystemHardwareInfo.Detect();
            _hw.Profile = _sysInfo.MatchedProfile;
            _hw.SetDetectedBoardInfo(_sysInfo);
            if (!startInDemo && !isUnitTest)
            {
                try
                {
                    if (_hw.Profile != null && (_hw.Profile.IsUnknownSafeFallback || _hw.Profile.IsAwaitingVerificationReadOnly) && NativeInpOut.IsDriverOpen())
                    {
                        ushort probeChip, probeBase;
                        if (HardwareBackend.ProbeSuperIo(0x2E, out probeChip, out probeBase, false)
                            && HardwareBackend.VerifySuperIoHwBase(probeChip, probeBase, false)
                            && HardwareBackend.IsSupportedStandardSuperIoChip(probeChip))
                        {
                            _hw.SuperIoChipId = probeChip;
                            _hw.SuperIoBaseAddr = probeBase;
                            _hw.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo2E;
                        }
                        else if (HardwareBackend.ProbeSuperIo(0x4E, out probeChip, out probeBase, false)
                            && HardwareBackend.VerifySuperIoHwBase(probeChip, probeBase, false)
                            && HardwareBackend.IsSupportedStandardSuperIoChip(probeChip))
                        {
                            _hw.SuperIoChipId = probeChip;
                            _hw.SuperIoBaseAddr = probeBase;
                            _hw.AccessMethod = HardwareBackend.EcAccessMethod.SuperIo4E;
                        }
                    }
                    _hw.TryApplyStoredHardwareUnlock(_sysInfo);
                }
                catch { }
            }
            _controller = new FanControllerService(_hw, _demo, _builtInProfiles, startInDemo);
            _controller.ExternalWatchdogFailsafeCheck = () => _watchdogHost.IsExternalFailsafeTriggered();
            _controller.WriteErrorsCleared += () => _watchdogHost.ClearExternalFailsafe();
            if (_demoMode && _demo != null)
            {
                try
                {
                    _lastStatus = _demo.GetStatus();
                    _controller.SetInitialStatus(_lastStatus);
                }
                catch { }
            }
            LoadSettings();
            _antiCheatMonitor.Enabled = _settings.AutoPauseForAntiCheat;
            _workloadSwitcher.Enabled = _settings.AutoSwitchWorkloads;
            _workloadSwitcher.Rules.Clear();
            _workloadSwitcher.Rules.AddRange(_settings.WorkloadRules);
            _controller.HasDualFans = _settings.HasDualFans;
            _controller.RefreshIntervalMs = _settings.RefreshIntervalMs;
            _controller.EnableSlewRateLimiting = _settings.EnableSlewRateLimiting;
            _controller.SlewRateUpPctPerSec = _settings.SlewRateUpPctPerSec;
            _controller.SlewRateDownPctPerSec = _settings.SlewRateDownPctPerSec;
            _controller.SysIncludeDdrTemp = _settings.SysIncludeDdrTemp;
            _controller.ApuSoftMaxPct = _settings.ApuSoftMaxPct;
            _controller.SysSoftMaxPct = _settings.SysSoftMaxPct;
            _controller.ApuAvoidBands = FanControllerService.ParseAvoidBands(_settings.ApuAvoidBands);
            _controller.SysAvoidBands = FanControllerService.ParseAvoidBands(_settings.SysAvoidBands);
            for (int ei = 0; ei < _settings.ExtraSoftMaxPct.Length; ei++)
            {
                _controller.SetExtraSoftMaxPct(3 + ei, _settings.ExtraSoftMaxPct[ei]);
                _controller.SetExtraAvoidBands(3 + ei, FanControllerService.ParseAvoidBands(_settings.ExtraAvoidBands[ei]));
            }
            for (int fi = 1; fi <= 6; fi++)
            {
                _controller.SetFanThermalSource(fi, _settings.GetFanThermalSource(fi));
            }
            SystemStorageMemorySensor.ExcludeUsbStorage = _settings.ExcludeUsbStorage;
            EnsureProtectedExamplesPresent();
            if (_customProfiles.Count == 0)
            {
                _customProfiles.Add(new FanCurveProfile("My Quiet Curve", false, -1,
                    new CurvePoint[]
                    {
                        new CurvePoint(42, 0),
                        new CurvePoint(55, 32),
                        new CurvePoint(68, 52),
                        new CurvePoint(80, 75),
                        new CurvePoint(90, 100)
                    },
                    new CurvePoint[]
                    {
                        new CurvePoint(42, 30),
                        new CurvePoint(58, 35),
                        new CurvePoint(70, 42),
                        new CurvePoint(82, 52),
                        new CurvePoint(90, 65)
                    }));
            }

            DetectSystemTheme(out _isDarkMode, out _isTaskbarDark);

            Text = "MiniFanControl";
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimumSize = new Size(860, 640);
            AutoScroll = true;
            MaximizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle wa = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.WorkingArea : new Rectangle(0, 0, 1280, 1024);
            const int idealClientH = 1242; // Fits 84px header logo, all OSD Studio metrics without inner scroll & full 648px Live/Perf graphs
            const int minNoScrollH = 760;  // Dynamic vertical layout adapts down to 760px with zero outer scrollbar
            int desiredH = Math.Min(idealClientH, Math.Max(640, wa.Height - 40));
            int extraScrollW = (desiredH < minNoScrollH) ? (SystemInformation.VerticalScrollBarWidth + 4) : 0;
            int desiredW = Math.Min(1100 + extraScrollW, Math.Max(860, wa.Width - 24));
            ClientSize = new Size(desiredW, desiredH);
            try
            {
                Icon assoc = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (assoc != null) Icon = assoc;
            }
            catch { }

            InitOverlayForm();
            InitTrayIcons();
            BuildUi();
            ApplyFanLayoutMode();
            PopulateCustomCombo();
            ApplyLocalization();
            ApplyThemeToControls();
            UpdateReadOnlyUiState();
            UpdateTrayIcons(0, 0);
            SetGraphViewMode(true, false, 1);

            DpiScaler.Attach(this, delegate(float scale)
            {
                ApplyFanLayoutMode();
                UpdateWideLayout();
                if (_osdConfigPanel != null)
                {
                    _osdConfigPanel.ApplyCategoryFilter(_osdConfigPanel.ActiveCategory);
                }
            });

            WireControllerEvents();

            if (!isUnitTest)
            {
                SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
                _sessionEndingHandler = (s, e) =>
                {
                    _isWindowsShuttingDown = true;
                    RestoreHardwareSafeAutoIfNeeded();
                };
                _powerModeChangedHandler = (s, e) =>
                {
                    if (e.Mode == PowerModes.Suspend)
                    {
                        OnPowerSuspend();
                    }
                    else if (e.Mode == PowerModes.Resume)
                    {
                        OnPowerResume();
                    }
                };
                SystemEvents.SessionEnding += _sessionEndingHandler;
                SystemEvents.PowerModeChanged += _powerModeChangedHandler;
                AppDomain.CurrentDomain.ProcessExit += OnProcessOrCrashExit;
                AppDomain.CurrentDomain.UnhandledException += OnProcessOrCrashExit;

                _refreshTimer = new System.Windows.Forms.Timer { Interval = Math.Max(500, _refreshIntervalMs) };
                _refreshTimer.Tick += (s, e) =>
                {
                    if (_isSystemSuspended) return;

                    if ((DateTime.UtcNow - _lastWorkerSampleUtc).TotalMilliseconds < 4500)
                    {
                        PulseWatchdogHeartbeat();
                    }

                    // Also monitor watchdog supervisor health from the UI timer so a simultaneous
                    // worker stall + watchdog exit still triggers an automatic supervisor restart.
                    CheckWatchdogHealth();

                    if (_themePref == ThemePreference.System)
                    {
                        CheckAndApplyThemeChanges();
                    }
                    if (!_demoMode && !_isSystemSuspended && _antiCheatMonitor.Enabled)
                    {
                        AntiCheatAction acAction = _antiCheatMonitor.Poll();
                        if (acAction == AntiCheatAction.PauseForAntiCheat)
                        {
                            OnAntiCheatPause(_antiCheatMonitor.ActiveAntiCheatName);
                        }
                        else if (acAction == AntiCheatAction.ResumeAfterAntiCheat)
                        {
                            OnAntiCheatResume();
                        }
                    }
                    if (_emergencyThermalActive)
                    {
                        _statusBarLabel.ForeColor = CurrentPalette.Warning;
                        _statusBarLabel.Text = string.Format("⚠ Thermal Throttling (CPU {0}{1}) — Fans at 100%",
                            TelemetrySessionStats.ToDisplayTemp(_lastStatus.CpuTemp, _useFahrenheit),
                            TelemetrySessionStats.TempUnit(_useFahrenheit));
                    }
                };
                _refreshTimer.Start();

                _logoSpinTimer = new System.Windows.Forms.Timer { Interval = 40 };
                bool isWindowActive = true;
                Activated += (s, e) => { isWindowActive = true; };
                Deactivate += (s, e) => { isWindowActive = false; };
                _logoSpinTimer.Tick += (s, e) =>
                {
                    // Pause 25 Hz logo animation while minimized, hidden, suspended, or unfocused
                    // so background gaming / desktop sessions incur zero idle UI repaints.
                    if (_isSystemSuspended || IsDisposed || !Visible || !isWindowActive || WindowState == FormWindowState.Minimized) return;
                    if (_headerLogoBox == null || !_headerLogoBox.Visible) return;

                    float stepDeg;
                    if (_lastHeaderFanRpm > 0)
                    {
                        stepDeg = 2.2f + Math.Min(12.0f, (_lastHeaderFanRpm / 3000f) * 10.0f);
                    }
                    else if (_sessionStats.SampleCount == 0 || IsReadOnlyMonitoringMode)
                    {
                        stepDeg = 3.0f;
                    }
                    else
                    {
                        return; // Fan physically at 0 RPM
                    }

                    _logoFanAngleDeg = (_logoFanAngleDeg + stepDeg) % 360f;
                    _headerLogoBox.Invalidate();
                };
                _logoSpinTimer.Start();

                _controller.Start();
                Program.RegisterActiveCrashRestoreHandler(() => _controller != null && _controller.EngageCrashFailsafeAndStop(1500));
                string prevCrashSummary;
                if (SessionExitDiagnostics.CheckPreviousUnexpectedExit(out prevCrashSummary))
                {
                    WatchdogSupervisor.LogWatchdogEvent("[DIAG] " + prevCrashSummary);
                }
                SessionExitDiagnostics.MarkSessionStarted(APP_VERSION);
                StartWatchdogSupervisor();
                StartSingleInstanceWakeListener();

                Shown += (s, e) =>
                {
                    UpdateGlobalHotkeysRegistration();
                    if (_servicePausedByGui && _statusBarLabel != null)
                    {
                        _statusBarLabel.Text = "⚙ Background Service paused while GUI is open — close app to hand control back seamlessly";
                    }
                    if (_startMinimized)
                    {
                        MinimizeToTray();
                    }
                    else if (!_isUnitTest && !_demoMode && _settings.ShowDriverInstallPrompt && !NativeInpOut.IsDriverOpen())
                    {
                        BeginInvoke((Action)(() => ShowKernelDriverSecurityDialog(true)));
                    }
                    else if (!_isUnitTest && !_demoMode && _hw != null && _hw.Profile != null
                        && (_hw.Profile.IsAwaitingVerificationReadOnly
                            || CanOfferQuickSuperIoPairingPrompt(IsReadOnlyMonitoringMode, _hw.SuperIoBaseAddr, _hw.SuperIoChipId))
                        && !_settings.ShownReadOnlyUpgradeNotice)
                    {
                        BeginInvoke((Action)(() => ShowReadOnlyQualificationUpgradeNotice()));
                    }
                    else if (!_isUnitTest && !IsReadOnlyMonitoringMode && _showSetupAssistant && string.IsNullOrEmpty(FanCurveProfile.LastCalibratedDate))
                    {
                        BeginInvoke((Action)(() => ShowSetupAssistantDialog(false)));
                    }
                };
                FormClosing += OnFormClosing;
            }
        }

        private void WireControllerEvents()
        {
            if (_controller == null) return;

            _controller.SampleReceived += st =>
            {
                if (!IsHandleCreated || IsDisposed) return;
                if (Interlocked.CompareExchange(ref _uiSamplePending, 1, 0) == 0)
                {
                    FanStatus sample = st;
                    try
                    {
                        BeginInvoke((Action)(() => OnHardwareWorkerSample(sample)));
                    }
                    catch
                    {
                        Interlocked.Exchange(ref _uiSamplePending, 0);
                    }
                }
            };

            _controller.WorkerError += ex =>
            {
                if (!IsHandleCreated || IsDisposed) return;
                try { BeginInvoke((Action)(() => OnHardwareWorkerError(ex))); } catch { }
            };

            _controller.DualFanAutoAdapted += () =>
            {
                if (!IsHandleCreated || IsDisposed)
                {
                    _settings.HasDualFans = false;
                    return;
                }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        _settings.HasDualFans = false;
                        ApplyFanLayoutMode();
                        RefreshStatus();
                    }));
                }
                catch { }
            };

            _controller.SafetyAlertRaised += alertMsg =>
            {
                _uiWriteErrorBannerDetail = alertMsg;
                if (!IsHandleCreated || IsDisposed) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (_errorBanner != null && !string.IsNullOrEmpty(alertMsg))
                        {
                            _errorBanner.Text = "⚠️ Safety Alert: " + alertMsg;
                            _errorBanner.Visible = true;
                        }
                        if (_statusBarLabel != null && !string.IsNullOrEmpty(alertMsg))
                        {
                            _statusBarLabel.ForeColor = _isDarkMode ? ErrorFgDark : ErrorFgLight;
                            _statusBarLabel.Text = "⚠️ " + alertMsg;
                        }
                        NotifySafetyTrayAlertIfMinimized("safety_alert", "MiniFanControl — Safety Alert", alertMsg, ToolTipIcon.Warning, 60);
                    }));
                }
                catch { }
            };

            _controller.WriteErrorStateChanged += (detail, fails) =>
            {
                _uiWriteErrorBannerDetail = detail;
                _uiWriteErrorFailCount = fails;
                if (!IsHandleCreated || IsDisposed) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (string.IsNullOrEmpty(detail))
                        {
                            if (_errorBanner != null) _errorBanner.Visible = false;
                            if (_statusBarLabel != null) _statusBarLabel.Text = "Ready";
                        }
                        else
                        {
                            if (_errorBanner != null)
                            {
                                _errorBanner.Text = string.Format("⚠️ Hardware Write Failure: {0} (Attempt {1})", detail, fails);
                                _errorBanner.Visible = true;
                            }
                            if (_statusBarLabel != null)
                            {
                                _statusBarLabel.ForeColor = _isDarkMode ? ErrorFgDark : ErrorFgLight;
                                _statusBarLabel.Text = string.Format("⚠️ Hardware write rejected ({0} retries)", fails);
                            }
                        }
                    }));
                }
                catch { }
            };

            _controller.EscalatedFailsafeTriggered += fails =>
            {
                _uiWriteErrorBannerDetail = "Escalated failsafe";
                _uiWriteErrorFailCount = fails;
                if (!IsHandleCreated || IsDisposed) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (_errorBanner != null)
                        {
                            _errorBanner.Text = string.Format("CRITICAL: {0} consecutive hardware write failures. Safety failsafe engaged: BIOS Auto restored and manual writes latched read-only.", fails);
                            _errorBanner.Visible = true;
                        }
                        if (_statusBarLabel != null)
                        {
                            _statusBarLabel.ForeColor = _isDarkMode ? ErrorFgDark : ErrorFgLight;
                            _statusBarLabel.Text = "CRITICAL: Write failures escalated -> BIOS Auto restored (Read-Only Latched)";
                        }
                        NotifySafetyTrayAlertIfMinimized(
                            "failsafe",
                            "MiniFanControl — Failsafe Engaged",
                            string.Format("{0} consecutive hardware write failures. BIOS Auto restored and fan control latched read-only.", fails),
                            ToolTipIcon.Error,
                            120);
                    }));
                }
                catch { }
            };

            _controller.WorkerIterationCompleted += () =>
            {
                // Keep the watchdog heartbeat alive directly from a healthy, unpaused HardwareWorker
                // loop so temporary UI-thread stalls (modal/file dialogs, Task Scheduler COM, window moves,
                // or DAM screen-off throttling) never false-trigger an EC-colliding failsafe restore.
                // If HardwareWorker itself hangs or exits, heartbeat stops and watchdog restores BIOS Auto.
                if (!_isSystemSuspended && _controller != null && !_controller.IsPausedForSuspend)
                {
                    PulseWatchdogHeartbeat();
                }

                CheckWatchdogHealth();
            };
        }

        private void CheckWatchdogHealth()
        {
            if (_resourcesCleanedUp) return;
            int exitedPid;
            int exitCode;
            if (!_watchdogHost.CheckUnexpectedExit(out exitedPid, out exitCode))
                return;

            WatchdogSupervisor.LogWatchdogEvent(string.Format("ALERT: Safety watchdog supervisor process PID {0} exited unexpectedly (code {1}). Attempting automatic restart...",
                exitedPid, exitCode));
            if (IsHandleCreated && !IsDisposed)
            {
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (_resourcesCleanedUp || IsDisposed) return;
                        if (_errorBanner != null)
                        {
                            _errorBanner.Text = string.Format("⚠️ Safety Watchdog process stopped (ExitCode: {0}). Restarting supervisor...", exitCode);
                            _errorBanner.Visible = true;
                        }
                        StartWatchdogSupervisor();
                    }));
                }
                catch { }
            }
        }

        private void OnProcessOrCrashExit(object sender, EventArgs e)
        {
            bool restored = RestoreHardwareSafeAutoIfNeeded();
            if (restored)
            {
                StopWatchdogSupervisorGracefully();
            }
            try { _sessionLogger.Dispose(); } catch { }
            try { _mqttPublisher.Dispose(); } catch { }
            try { EtwLatencyMonitor.Shutdown(); } catch { }
            try { CpuCoreSensor.Shutdown(); } catch { }
        }

        private volatile bool _isSystemSuspended = false;
        private volatile bool _isDisplayOff = false;
        internal void TestHandleModernStandbySettingChange(Guid settingGuid, byte data)
        {
            if (settingGuid == GUID_CONSOLE_DISPLAY_STATE || settingGuid == GUID_MONITOR_POWER_ON)
            {
                // Display state notification (0 = Off, 1 = On, 2 = Dimmed).
                // Note: Monitor screen timeout is NOT system sleep! Keep worker and fan curves running.
                if (data == 0)
                {
                    _isDisplayOff = true;
                    if (_overlayForm != null && _overlayForm.Visible) _overlayForm.Visible = false;
                }
                else if (data == 1)
                {
                    _isDisplayOff = false;
                    if (_overlayForm != null && _showOverlay) _overlayForm.Visible = true;
                }
            }
            else if (settingGuid == GUID_LOW_POWER_EPOCH)
            {
                // GUID_LOW_POWER_EPOCH: 1 = Entering Low Power Epoch (Connected Standby / Sleep)
                //                        0 = Exiting Low Power Epoch (Resume / Wake)
                if (data == 1) OnPowerSuspend();
                else if (data == 0) OnPowerResume();
            }
        }

        private void OnPowerResumeIfEpochCurrent(int expectedEpoch)
        {
            if (Volatile.Read(ref _powerEventEpoch) != expectedEpoch)
            {
                WatchdogSupervisor.LogWatchdogEvent("Skipping stale queued OnPowerResume (superseded by newer suspend/resume event).");
                return;
            }
            OnPowerResume();
        }

        private uint OnNativeSuspendResumeNotification(IntPtr context, uint type, IntPtr setting)
        {
            try
            {
                if (type == PBT_APMSUSPEND)
                {
                    // Advance epoch immediately so any already-queued BeginInvoke(OnPowerResume)
                    // from a brief dark wake cannot run AFTER PBT_APMSUSPEND and un-suspend the app.
                    Interlocked.Increment(ref _powerEventEpoch);
                    WatchdogSupervisor.LogWatchdogEvent("PowerRegisterSuspendResumeNotification: PBT_APMSUSPEND (Modern Standby S0ix / Sleep entry).");
                    // Execute synchronously BEFORE returning so watchdog shutdown and SilentSleepStandby
                    // complete before Windows freezes threads for S0ix DRIPS.
                    OnPowerSuspend();
                }
                else if (type == PBT_APMRESUMEAUTOMATIC || type == PBT_APMRESUMESUSPEND)
                {
                    int resumeEpoch = Interlocked.Increment(ref _powerEventEpoch);
                    WatchdogSupervisor.LogWatchdogEvent(string.Format("PowerRegisterSuspendResumeNotification: Resume (0x{0:X4}).", type));
                    if (IsHandleCreated && !IsDisposed && InvokeRequired)
                    {
                        try { BeginInvoke((Action)(() => OnPowerResumeIfEpochCurrent(resumeEpoch))); }
                        catch { OnPowerResumeIfEpochCurrent(resumeEpoch); }
                    }
                    else
                    {
                        OnPowerResumeIfEpochCurrent(resumeEpoch);
                    }
                }
            }
            catch (Exception ex)
            {
                WatchdogSupervisor.LogWatchdogEvent("Native suspend/resume callback error: " + ex.Message);
            }
            return 0u;
        }

        private void OnPowerSuspend()
        {
            lock (_powerStateLock)
            {
                if (_isSystemSuspended) return;
                _isSystemSuspended = true;

                WatchdogSupervisor.LogWatchdogEvent("Power state: System suspending / entering sleep. Pausing hardware worker and putting fans into safe standby auto.");

                FanCalibrationDialog activeCalDlg = _activeCalibrationDialog;
                if (activeCalDlg != null && !activeCalDlg.IsDisposed && activeCalDlg.IsCalibrationRunning)
                {
                    activeCalDlg.RequestStopAndWait(1000);
                }
                if (_controller != null) _controller.PauseForSuspend();
                if (_refreshTimer != null)
                {
                    if (IsHandleCreated && !IsDisposed && InvokeRequired)
                    {
                        try { BeginInvoke((Action)(() => { if (_refreshTimer != null) _refreshTimer.Stop(); })); } catch { }
                    }
                    else
                    {
                        _refreshTimer.Stop();
                    }
                }

                StopWatchdogSupervisorGracefully();
                StopSingleInstanceWakeListener();

                if (!_demoMode && _hw != null)
                {
                    try
                    {
                        bool isSuperIo = (_hw.SuperIoBaseAddr != 0 || _hw.AccessMethod == HardwareBackend.EcAccessMethod.SuperIo2E || _hw.AccessMethod == HardwareBackend.EcAccessMethod.SuperIo4E);
                        if (_silentSleepStandby)
                        {
                            _hw.SetFan(1, 0);
                            if (_hasDualFans) _hw.SetFan(2, 0);
                        }
                        else
                        {
                            if (isSuperIo)
                            {
                                _hw.SetAuto();
                            }
                            else
                            {
                                _hw.SetFan(1, 0);
                                if (_hasDualFans)
                                {
                                    _hw.SetFan(2, 0);
                                }
                                _hw.SetAuto();
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        WatchdogSupervisor.LogWatchdogEvent("Error putting fans to safe auto on suspend: " + ex.Message);
                    }
                }
            }
        }

        private void OnPowerResume()
        {
            lock (_powerStateLock)
            {
                if (!_isSystemSuspended) return;
                _isSystemSuspended = false;

                WatchdogSupervisor.LogWatchdogEvent("Power state: System resumed from sleep / standby. Reinitializing hardware state and resuming worker.");

                _safeExitRestored = false;

                if (_controller != null) _controller.ResumeFromSuspend(true);
                else if (_hw != null) _hw.ReinitializeHardwareAfterResume();

                if (!_isUnitTest)
                {
                    StartWatchdogSupervisor();
                    StartSingleInstanceWakeListener();
                }

                if (_refreshTimer != null)
                {
                    if (IsHandleCreated && !IsDisposed && InvokeRequired)
                    {
                        try { BeginInvoke((Action)(() => { if (_refreshTimer != null && !_isSystemSuspended) _refreshTimer.Start(); })); } catch { }
                    }
                    else
                    {
                        _refreshTimer.Start();
                    }
                }
            }
        }

        private bool RestoreHardwareSafeAutoIfNeeded()
        {
            if (_safeExitRestored) return true;
            _safeExitRestored = true;
            StopSingleInstanceWakeListener();
            bool restored = true;
            if (_controller != null)
            {
                _controller.BeginShutdownWriteInhibit();
                _controller.Stop(1000);
                restored = _controller.RestoreSafeAutoOnExit(_restoreAutoOnExit);
            }
            return restored;
        }

        private void StartWatchdogSupervisor()
        {
            _watchdogHost.Start(_demoMode);
        }

        private void PulseWatchdogHeartbeat()
        {
            _watchdogHost.PulseHeartbeat();
        }

        private void StopWatchdogSupervisorGracefully()
        {
            _watchdogHost.StopGracefully();
        }

        private EventWaitHandle _showAppEvent = null;
        private Thread _showAppThread = null;
        private volatile bool _wakeListenerRunning = false;

        private void StartSingleInstanceWakeListener()
        {
            if (_showAppThread != null && _showAppThread.IsAlive) return;
            try
            {
                bool createdNew;
                _showAppEvent = WatchdogSupervisor.CreateOrOpenEvent("MiniFanControl_ShowMainWindow", EventResetMode.AutoReset, out createdNew, WatchdogIpcRole.Signaler);
                if (_showAppEvent != null)
                {
                    _wakeListenerRunning = true;
                    _showAppThread = new Thread(() =>
                    {
                        while (_wakeListenerRunning)
                        {
                            try
                            {
                                if (_showAppEvent.WaitOne(1000))
                                {
                                    if (IsHandleCreated && !IsDisposed)
                                    {
                                        BeginInvoke((Action)(() =>
                                        {
                                            RestoreFromTray();
                                            Show();
                                            WindowState = FormWindowState.Normal;
                                            BringToFront();
                                            Activate();
                                        }));
                                    }
                                }
                            }
                            catch { break; }
                        }
                    })
                    {
                        IsBackground = true,
                        Name = "MiniFanControl.ShowAppListener"
                    };
                    _showAppThread.Start();
                }
            }
            catch { }
        }

        private void StopSingleInstanceWakeListener()
        {
            _wakeListenerRunning = false;
            try
            {
                if (_showAppEvent != null)
                {
                    _showAppEvent.Close();
                    _showAppEvent = null;
                }
            }
            catch { }
        }

        private void UpdateGlobalHotkeysRegistration()
        {
            if (!IsHandleCreated) return;
            UnregisterGlobalHotkeys();
            if (!_enableGlobalHotkeys) return;

            try
            {
                uint mods = MOD_CONTROL | MOD_ALT | MOD_NOREPEAT;
                bool ok1 = RegisterHotKey(Handle, HOTKEY_TOGGLE_OSD, mods, VK_F9);
                bool ok2 = RegisterHotKey(Handle, HOTKEY_CYCLE_MODE, mods, VK_F10);
                bool ok3 = RegisterHotKey(Handle, HOTKEY_LOCK_OSD,   mods, VK_F11);
                bool ok4 = RegisterHotKey(Handle, HOTKEY_RESET_AUTO, mods, VK_F12);
                _hotkeysRegistered = (ok1 || ok2 || ok3 || ok4);
            }
            catch
            {
                _hotkeysRegistered = false;
            }
        }

        private void UnregisterGlobalHotkeys()
        {
            if (!IsHandleCreated) return;
            try
            {
                UnregisterHotKey(Handle, HOTKEY_TOGGLE_OSD);
                UnregisterHotKey(Handle, HOTKEY_CYCLE_MODE);
                UnregisterHotKey(Handle, HOTKEY_LOCK_OSD);
                UnregisterHotKey(Handle, HOTKEY_RESET_AUTO);
            }
            catch { }
            _hotkeysRegistered = false;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyWin11WindowFrame();
            UpdateGlobalHotkeysRegistration();
            RegisterModernStandbyNotifications();
        }

        private void OnAntiCheatPause(string antiCheatName)
        {
            if (_controller != null) _controller.PauseForSuspend();
            StopWatchdogSupervisorGracefully();
            AntiCheatMonitor.ExecuteSafePauseHandoff(
                delegate { return _hw != null && _hw.SetAuto(true); },
                delegate { NativeInpOut.Shutdown(); },
                delegate(string svc) { return DriverServiceManager.StopDriverService(svc); },
                NativeInpOut.ActiveDriver);

            if (_overlayForm != null && _overlayForm.Visible)
            {
                _overlayForm.Visible = false;
                _osdHiddenForAntiCheat = true;
            }
            if (_errorBanner != null)
            {
                _errorBanner.Text = string.Format("🛡️ Anti-Cheat Safe Pause ({0}) — BIOS Auto restored & legacy kernel driver unloaded until game exits.", antiCheatName);
                _errorBanner.Visible = true;
            }
            if (_statusBarLabel != null)
            {
                _statusBarLabel.Text = string.Format("🛡️ Paused for {0} (BIOS Auto active)", antiCheatName);
            }
        }

        private void OnAntiCheatResume()
        {
            if (_errorBanner != null && _errorBanner.Text != null && _errorBanner.Text.Contains("Anti-Cheat Safe Pause"))
            {
                _errorBanner.Visible = false;
            }
            if (_controller != null) _controller.ResumeFromSuspend(true);
            StartWatchdogSupervisor();
            if (_osdHiddenForAntiCheat && _overlayForm != null && _showOverlay)
            {
                _overlayForm.Visible = true;
            }
            _osdHiddenForAntiCheat = false;
            if (_statusBarLabel != null)
            {
                _statusBarLabel.Text = "✓ Anti-cheat exited — hardware fan control resumed";
            }
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            UnregisterModernStandbyNotifications();
            UnregisterGlobalHotkeys();
            base.OnHandleDestroyed(e);
        }

        private void RegisterModernStandbyNotifications()
        {
            if (_isUnitTest || !IsHandleCreated || Handle == IntPtr.Zero) return;
            UnregisterModernStandbyNotifications();
            try
            {
                Guid gDisplay = GUID_CONSOLE_DISPLAY_STATE;
                _hDisplayStateNotify = RegisterPowerSettingNotification(Handle, ref gDisplay, 0);
                Guid gMonitor = GUID_MONITOR_POWER_ON;
                _hMonitorPowerNotify = RegisterPowerSettingNotification(Handle, ref gMonitor, 0);
                Guid gEpoch = GUID_LOW_POWER_EPOCH;
                _hLowPowerEpochNotify = RegisterPowerSettingNotification(Handle, ref gEpoch, 0);

                // Register powrprof.dll Modern Standby (S0ix) suspend/resume callback so Windows 11
                // delivers PBT_APMSUSPEND / PBT_APMRESUMEAUTOMATIC even when legacy S3 WM_POWERBROADCAST does not fire.
                _suspendResumeCallback = new DeviceNotifyCallbackRoutine(OnNativeSuspendResumeNotification);
                DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS sub = new DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS
                {
                    Callback = Marshal.GetFunctionPointerForDelegate(_suspendResumeCallback),
                    Context = IntPtr.Zero
                };
                IntPtr hReg;
                if (PowerRegisterSuspendResumeNotification(DEVICE_NOTIFY_CALLBACK, ref sub, out hReg) == 0u)
                {
                    _hSuspendResumeNotify = hReg;
                }
            }
            catch { }
        }

        private void UnregisterModernStandbyNotifications()
        {
            try
            {
                if (_hSuspendResumeNotify != IntPtr.Zero)
                {
                    PowerUnregisterSuspendResumeNotification(_hSuspendResumeNotify);
                    _hSuspendResumeNotify = IntPtr.Zero;
                }
                _suspendResumeCallback = null;
                if (_hDisplayStateNotify != IntPtr.Zero)
                {
                    UnregisterPowerSettingNotification(_hDisplayStateNotify);
                    _hDisplayStateNotify = IntPtr.Zero;
                }
                if (_hMonitorPowerNotify != IntPtr.Zero)
                {
                    UnregisterPowerSettingNotification(_hMonitorPowerNotify);
                    _hMonitorPowerNotify = IntPtr.Zero;
                }
                if (_hLowPowerEpochNotify != IntPtr.Zero)
                {
                    UnregisterPowerSettingNotification(_hLowPowerEpochNotify);
                    _hLowPowerEpochNotify = IntPtr.Zero;
                }
            }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (WM_TASKBARCREATED != 0 && m.Msg == WM_TASKBARCREATED)
            {
                RestoreTrayIconsAfterExplorerRestart();
            }
            if (m.Msg == WM_POWERBROADCAST)
            {
                int pbt = m.WParam.ToInt32();
                if (pbt == PBT_APMSUSPEND)
                {
                    OnPowerSuspend();
                }
                else if (pbt == PBT_APMRESUMEAUTOMATIC || pbt == PBT_APMRESUMESUSPEND)
                {
                    OnPowerResume();
                }
                else if (pbt == PBT_POWERSETTINGCHANGE && m.LParam != IntPtr.Zero)
                {
                    try
                    {
                        POWERBROADCAST_SETTING pbs = (POWERBROADCAST_SETTING)Marshal.PtrToStructure(m.LParam, typeof(POWERBROADCAST_SETTING));
                        if (pbs.PowerSetting == GUID_CONSOLE_DISPLAY_STATE || pbs.PowerSetting == GUID_MONITOR_POWER_ON)
                        {
                            if (pbs.Data == 0) // Display Off (Screen timeout) -> Keep fans & worker running!
                            {
                                WatchdogSupervisor.LogWatchdogEvent(string.Format("Power notification: Display off (Setting: {0}). Keeping fan curves and hardware worker active.", pbs.PowerSetting));
                                _isDisplayOff = true;
                                if (_overlayForm != null && _overlayForm.Visible) _overlayForm.Visible = false;
                            }
                            else if (pbs.Data == 1) // Display On (Screen awake)
                            {
                                WatchdogSupervisor.LogWatchdogEvent(string.Format("Power notification: Display on (Setting: {0}). Restoring OSD visibility.", pbs.PowerSetting));
                                _isDisplayOff = false;
                                if (_overlayForm != null && _showOverlay) _overlayForm.Visible = true;
                            }
                        }
                        else if (pbs.PowerSetting == GUID_LOW_POWER_EPOCH)
                        {
                            if (pbs.Data == 1) // 1 = Entering Low Power Epoch (Connected Standby / Sleep)
                            {
                                WatchdogSupervisor.LogWatchdogEvent("Power notification: Entering Low Power Epoch (Modern Standby sleep). Suspending worker.");
                                OnPowerSuspend();
                            }
                            else if (pbs.Data == 0) // 0 = Exiting Low Power Epoch (Resume / Wake)
                            {
                                WatchdogSupervisor.LogWatchdogEvent("Power notification: Exiting Low Power Epoch (Resume). Resuming worker.");
                                OnPowerResume();
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        WatchdogSupervisor.LogWatchdogEvent("Power setting change notification parse error: " + ex.Message);
                    }
                }
            }
            else if (m.Msg == WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HOTKEY_TOGGLE_OSD)
                {
                    if (_showOverlayCb != null) _showOverlayCb.Checked = !_showOverlayCb.Checked;
                    else SetOverlayVisible(!_showOverlay);
                    return;
                }
                else if (id == HOTKEY_CYCLE_MODE)
                {
                    int nextCode = (_lastSelectedModeCode + 1) % 3;
                    ApplyMode(nextCode);
                    return;
                }
                else if (id == HOTKEY_LOCK_OSD)
                {
                    if (_lockOverlayCb != null) _lockOverlayCb.Checked = !_lockOverlayCb.Checked;
                    else SetOverlayLocked(!_lockOverlay);
                    return;
                }
                else if (id == HOTKEY_RESET_AUTO)
                {
                    if (!_calibrationRunning)
                        ApplyAutoAll();
                    return;
                }
            }
            base.WndProc(ref m);
        }

        private void SetHardwareProfile(string profileId)
        {
            if (_calibrationRunning)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = "↻ Calibration in progress — stop calibration before switching hardware profile";
                return;
            }
            _profileOverrideId = string.IsNullOrEmpty(profileId) ? "auto" : profileId;
            if (_profileOverrideId.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                _sysInfo.MatchedProfile = SystemHardwareInfo.MatchProfile(_sysInfo.ProductName, _sysInfo.BaseBoard, _sysInfo.CpuName, _sysInfo.Manufacturer);
            }
            else
            {
                DeviceProfile explicitProf = DeviceProfile.FindProfile(_profileOverrideId);
                if (explicitProf != null)
                {
                    _sysInfo.MatchedProfile = explicitProf;
                }
            }
            if (_hw != null)
            {
                _hw.Profile = _sysInfo.MatchedProfile;
                _hw.TryApplyStoredHardwareUnlock(_sysInfo);
            }
            _hasDualFans = _sysInfo.MatchedProfile.HasDualFans;
            if (_controller != null) _controller.ClearStaleWriteErrors();
            UpdateReadOnlyUiState();
            SaveSettings();
            RebuildDriversMenu();
            _statusBarLabel.Text = string.Format("✓ Profile: {0}", _sysInfo.MatchedProfile.DisplayName);
            RefreshStatus();
        }

        private void RunInteractiveSuperIoPairingUnlock(bool skipConfirmation = false)
        {
            if (_hw == null || _hw.SuperIoBaseAddr == 0 || !HardwareBackend.IsSupportedStandardSuperIoChip(_hw.SuperIoChipId))
            {
                MessageBox.Show(this,
                    "No datasheet-standard ITE (IT86xx/IT87xx) or Nuvoton (NCT668x/NCT679x) Super I/O chip is currently detected on this PC.\n\n" +
                    "If your PC uses a proprietary Embedded Controller (e.g. IT5570E/IT5571), use the EC Differential Scanner or drop a community JSON profile into the profiles\\ folder.",
                    "MiniFanControl — Standard Super I/O Pairing", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string chipLabel = HardwareBackend.GetSuperIoChipDisplayName(_hw.SuperIoChipId, _sysInfo);
            if (!skipConfirmation)
            {
                DialogResult confirm = MessageBox.Show(this,
                    string.Format(
                        "Detected standard silicon-documented Super I/O chip: {0} @ 0x{1:X4}\n\n" +
                        "The Per-Channel Safe Pairing Test (~2–8 seconds depending on fan count) will:\n" +
                        "1. Scan all active tachometer channels non-destructively.\n" +
                        "2. Snapshot your untouched BIOS SmartFan / SmartGuardian PWM registers.\n" +
                        "3. Independently probe and immediately restore each eligible PWM fan header (AIO pump headers stay read-only).\n" +
                        "4. Authorize only verified channels while keeping unverified or tach-only channels read-only.\n\n" +
                        "Safety guards (90°C emergency 100% tripwire, Global\\Access_EC mutex, and BIOS Auto restore on exit) remain active.\n\n" +
                        "Run Per-Channel Safe Pairing Test now?",
                        chipLabel, _hw.SuperIoBaseAddr),
                    "MiniFanControl — Verify & Enable Standard Super I/O Control",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button1);
                if (confirm != DialogResult.Yes) return;
            }

            DeviceProfile verifiedProf = null;
            string summary = null;
            bool ok = false;
            bool pausedForPairing = false;
            try
            {
                if (_controller != null)
                {
                    _controller.PauseForSuspend();
                    pausedForPairing = true;
                }
                PulseWatchdogHeartbeat();

                if (_isUnitTest)
                {
                    ok = _hw.RunSafeSuperIoPairingTest(_sysInfo, out verifiedProf, out summary, () => PulseWatchdogHeartbeat());
                }
                else
                {
                    ThemePalette pal = CurrentPalette;
                    using (Form progDlg = new Form())
                    {
                        progDlg.Text = "Safe Super I/O Pairing";
                        progDlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                        progDlg.ControlBox = false;
                        progDlg.MaximizeBox = false;
                        progDlg.MinimizeBox = false;
                        progDlg.StartPosition = FormStartPosition.CenterParent;
                        progDlg.ClientSize = new Size(410, 124);
                        progDlg.BackColor = pal.Bg;
                        progDlg.ForeColor = pal.Text;
                        progDlg.Font = new Font("Segoe UI", 9.0f, FontStyle.Regular);
                        progDlg.HandleCreated += (s, ev) => Win11VisualStyle.ApplyWindowFrame(progDlg, pal.IsDark, pal.Bg, pal.Text, pal.WindowBorder);

                        Label lbl = new Label
                        {
                            Text = string.Format("Probing & restoring {0} PWM channels safely…\r\nPlease wait (~2–8 seconds; BIOS settings are restored automatically).", chipLabel),
                            Location = new Point(18, 18),
                            Size = new Size(374, 42),
                            ForeColor = pal.Text,
                            UseMnemonic = false
                        };
                        ProgressBar bar = new ProgressBar
                        {
                            Style = ProgressBarStyle.Marquee,
                            MarqueeAnimationSpeed = 28,
                            Location = new Point(18, 72),
                            Size = new Size(374, 22)
                        };
                        progDlg.Controls.Add(lbl);
                        progDlg.Controls.Add(bar);

                        Exception workerEx = null;
                        progDlg.Shown += (s, ev) =>
                        {
                            ThreadPool.QueueUserWorkItem(_ =>
                            {
                                DeviceProfile p = null;
                                string sum = null;
                                bool res = false;
                                try
                                {
                                    res = _hw.RunSafeSuperIoPairingTest(_sysInfo, out p, out sum, () => PulseWatchdogHeartbeat());
                                }
                                catch (Exception ex)
                                {
                                    workerEx = ex;
                                }
                                finally
                                {
                                    verifiedProf = p;
                                    summary = sum;
                                    ok = res;
                                    try
                                    {
                                        if (!progDlg.IsDisposed)
                                            progDlg.BeginInvoke((Action)(() => { if (!progDlg.IsDisposed) progDlg.Close(); }));
                                    }
                                    catch { }
                                }
                            });
                        };

                        progDlg.ShowDialog(this);
                        if (workerEx != null)
                        {
                            ok = false;
                            summary = "Pairing error: " + workerEx.Message;
                        }
                    }
                }
            }
            finally
            {
                PulseWatchdogHeartbeat();
                if (pausedForPairing && _controller != null)
                {
                    _controller.ResumeFromSuspend(false);
                }
            }

            if (ok && verifiedProf != null)
            {
                _sysInfo.MatchedProfile = verifiedProf;
                _hw.Profile = verifiedProf;
                _hasDualFans = verifiedProf.HasDualFans;
                if (_controller != null) _controller.ClearStaleWriteErrors();
                UpdateReadOnlyUiState();
                ApplyFanLayoutMode();
                RebuildDriversMenu();
                _statusBarLabel.Text = "✓ " + summary;
                RefreshStatus();
                MessageBox.Show(this,
                    summary + "\n\nNote: This board is locally User-Paired (standard ITE silicon recognized; motherboard not individually bench-verified).\nActive multi-fan control is now enabled and saved for this motherboard!",
                    "Standard Super I/O Paired & Enabled", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                MessageBox.Show(this,
                    summary + "\n\nMiniFanControl remains in Safe Read-Only Monitoring Mode.",
                    "Safe Pairing Test Unsuccessful", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void RunInteractiveExternalProfileUnlock()
        {
            if (_hw == null || _hw.Profile == null) return;
            DeviceProfile src = _hw.Profile;
            if (src.TrustLevel != ProfileTrustLevel.CommunityExternal && src.TrustLevel != ProfileTrustLevel.UserCreated)
                return;

            if (!src.HasValidChannelMappings())
            {
                MessageBox.Show(this,
                    "This external profile contains conflicting or duplicate fan channel/register mappings and cannot be authorized.\n\n" +
                    "Please inspect the JSON file in profiles\\ and ensure every fan channel maps to a unique Super I/O channel or EC control register.",
                    "MiniFanControl — Invalid Profile Channel Mapping",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            string sha = HardwareUnlockStore.ComputeProfileContentSha256(src);
            string shortSha = sha.Length >= 16 ? sha.Substring(0, 16) : sha;
            string permSummary = src.BuildPermissionSummary();
            DialogResult confirm = MessageBox.Show(this,
                string.Format(
                    "Enable experimental fan control for community / scanned profile?\n\n" +
                    "• Profile: {0} ({1})\n" +
                    "• Trust Status: Locally Authorized Community Profile (Not Bench-Verified)\n" +
                    "• Motherboard: {2} / {3}\n" +
                    "• Content SHA-256: {4}...\n\n" +
                    "Hardware Permissions Requested:\n{5}\n\n" +
                    "Your approval is cryptographically bound to this exact file hash and motherboard DMI.\n" +
                    "If the JSON file is edited or copied to another PC, control automatically reverts to Safe Read-Only.\n\n" +
                    "Unlock active control for this profile?",
                    src.DisplayName, src.Id, _sysInfo.ProductName, _sysInfo.BaseBoard, shortSha, permSummary),
                "MiniFanControl — Authorize Community / Scanned Hardware Profile",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (confirm != DialogResult.Yes) return;

            HardwareUnlockStore.AuthorizeExternalProfile(src, _sysInfo);
            DeviceProfile authed = DeviceProfile.CreateUserAuthorizedProfile(src, _sysInfo);
            if (authed != null)
            {
                _sysInfo.MatchedProfile = authed;
                _hw.Profile = authed;
                _hasDualFans = authed.HasDualFans;
                if (_controller != null) _controller.ClearStaleWriteErrors();
                UpdateReadOnlyUiState();
                ApplyFanLayoutMode();
                RebuildDriversMenu();
                _statusBarLabel.Text = string.Format("✓ Authorized Profile: {0} (SHA-256 + DMI bound)", authed.DisplayName);
                RefreshStatus();
            }
        }

        private void RevokeLocalHardwareUnlock()
        {
            if (_hw == null || _hw.Profile == null) return;
            try { _controller.ApplyAutoAll(); } catch { }

            if (_hw.Profile.TrustLevel == ProfileTrustLevel.VerifiedStandardSuperIo)
            {
                HardwareUnlockStore.RevokeSuperIo(_sysInfo, _hw.SuperIoChipId);
            }
            else if (_hw.Profile.TrustLevel == ProfileTrustLevel.UserAuthorizedExternal)
            {
                HardwareUnlockStore.RevokeExternalProfile(_hw.Profile.Id, _sysInfo);
            }

            SetHardwareProfile("auto");
            _statusBarLabel.Text = "🔒 Local unlock revoked — restored BIOS Auto & Safe Read-Only Mode";
        }

        private void UpdateReadOnlyUiState()
        {
            bool readOnly = IsReadOnlyMonitoringMode;
            if (readOnly && _controller != null)
            {
                _controller.ClearStaleWriteErrors();
            }
            if (readOnly && _errorBanner != null && _errorBanner.Visible)
            {
                _errorBanner.Visible = false;
            }
            if (_hwSubLabel != null && _sysInfo != null && _sysInfo.MatchedProfile != null)
            {
                string drvInfo = NativeInpOut.ActiveDriverName;
                if (readOnly)
                {
                    if (_hw != null && _hw.SuperIoBaseAddr != 0 && HardwareBackend.IsSupportedStandardSuperIoChip(_hw.SuperIoChipId))
                    {
                        _hwSubLabel.Text = string.Format("Read-Only • Standard {0} Detected (Tools & Drivers → Verify & Enable Control) • {1}",
                            HardwareBackend.GetSuperIoChipDisplayName(_hw.SuperIoChipId, _sysInfo), drvInfo);
                    }
                    else if (_hw != null && _hw.Profile != null && (_hw.Profile.TrustLevel == ProfileTrustLevel.CommunityExternal || _hw.Profile.TrustLevel == ProfileTrustLevel.UserCreated))
                    {
                        _hwSubLabel.Text = string.Format("Read-Only • Profile '{0}' Ready (Tools & Drivers → Unlock Experimental Control) • {1}", _hw.Profile.Id, drvInfo);
                    }
                    else
                    {
                        _hwSubLabel.Text = string.Format("Safe Read-Only Monitoring (Fan writes disabled) • Driver: {0}", drvInfo);
                    }
                }
                else
                {
                    _hwSubLabel.Text = string.Format("EC: {0} • {1}", _sysInfo.MatchedProfile.DisplayName, drvInfo);
                }
            }

            RefreshPowerBarCapabilityUi();
            UpdateCalibrationBadge();
            UpdateWriteControlEnabledStates();
        }

        internal static bool CanOfferQuickSuperIoPairingPrompt(bool isReadOnlyMode, ushort superIoBaseAddr, ushort superIoChipId)
        {
            return isReadOnlyMode
                && superIoBaseAddr != 0
                && HardwareBackend.IsSupportedStandardSuperIoChip(superIoChipId);
        }

        private void ShowReadOnlyQualificationUpgradeNotice()
        {
            if (_isUnitTest || IsDisposed || _hw == null || _hw.Profile == null) return;
            _settings.ShownReadOnlyUpgradeNotice = true;
            SaveSettings();
            string profName = _hw.Profile.DisplayName ?? _hw.Profile.Id;

            if (CanOfferQuickSuperIoPairingPrompt(IsReadOnlyMonitoringMode, _hw.SuperIoBaseAddr, _hw.SuperIoChipId))
            {
                string chipLabel = HardwareBackend.GetSuperIoChipDisplayName(_hw.SuperIoChipId, _sysInfo);
                string pumpNote = _hw.IsActiveSuperIoNuvoton
                    ? "\n\nDesktop AIO Safety: Dedicated MSI PUMP FAN headers (Ch2) stay strictly read-only for pump protection. If your AIO pump is wired to another header, keep that header in Auto."
                    : "";
                DialogResult pairRes = MessageBox.Show(
                    this,
                    string.Format(
                        "Standard Super I/O Detected — Safe Pairing Unlock Available!\n\n" +
                        "Your system ({0}) is starting in Safe Read-Only Monitoring Mode, " +
                        "and MiniFanControl detected a datasheet-standard {1} Super I/O @ 0x{2:X4}.\n\n" +
                        "You can unlock active multi-fan control right now with a non-destructive Per-Channel Safe Pairing Test " +
                        "(snapshots BIOS SmartFan registers, verifies PWM response on eligible fan headers, restores BIOS, and binds your active fans).{3}\n\n" +
                        "• Click YES to run the Safe Pairing Test and enable fan control now.\n" +
                        "• Click NO to submit a PII-redacted Hardware Profile Report to GitHub instead.\n" +
                        "• Click CANCEL to stay in Safe Read-Only Mode (you can pair anytime from Tools & Drivers).",
                        profName, chipLabel, _hw.SuperIoBaseAddr, pumpNote),
                    "MiniFanControl — Standard Super I/O Unlock Available",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Information,
                    MessageBoxDefaultButton.Button1);
                if (pairRes == DialogResult.Yes)
                {
                    RunInteractiveSuperIoPairingUnlock(true);
                }
                else if (pairRes == DialogResult.No)
                {
                    SubmitHardwareProfileOnline();
                }
                return;
            }

            DialogResult res = MessageBox.Show(
                this,
                "Hardware Safety Qualification Notice:\n\n" +
                "Your detected system (" + profName + ") is currently running in Safe Read-Only Monitoring Mode pending physical EC/Super I/O verification.\n\n" +
                "All live telemetry, OSD overlays, session reports, and MQTT/Home Assistant publishing remain fully active, while active fan speed writes stay fail-closed until verified on real hardware.\n\n" +
                "Tip: Community JSON profiles (profiles\\) and the EC Differential Scanner are also available under Tools & Drivers.\n\n" +
                "Would you like to generate a PII-redacted Hardware Profile Report right now to help unlock verified native fan control for this model?",
                "MiniFanControl — Safe Read-Only Hardware Mode",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information,
                MessageBoxDefaultButton.Button2);
            if (res == DialogResult.Yes)
            {
                SubmitHardwareProfileOnline();
            }
        }

        private void UpdateWriteControlEnabledStates()
        {
            bool writesBlocked = IsReadOnlyMonitoringMode || _calibrationRunning;
            if (_fan1Slider != null) _fan1Slider.Enabled = !writesBlocked;
            if (_fan1AutoBtn != null) _fan1AutoBtn.Enabled = !writesBlocked;
            if (_fan2Slider != null) _fan2Slider.Enabled = !writesBlocked && _hasDualFans;
            if (_fan2AutoBtn != null) _fan2AutoBtn.Enabled = !writesBlocked && _hasDualFans;
            for (int e = 0; e < _extraFanSliders.Length; e++)
            {
                bool exVisible = (e < _visibleExtraFanCount);
                if (_extraFanSliders[e] != null) _extraFanSliders[e].Enabled = !writesBlocked && exVisible;
                if (_extraFanAutoBtns[e] != null) _extraFanAutoBtns[e].Enabled = !writesBlocked && exVisible;
            }
            if (_allAutoBtn != null) _allAutoBtn.Enabled = !writesBlocked;
            if (_autoTuneCustomBtn != null) _autoTuneCustomBtn.Enabled = !_calibrationRunning;
            if (_activateCustomBtn != null) _activateCustomBtn.Enabled = !_calibrationRunning;
            if (_customModeCombo != null) _customModeCombo.Enabled = !_calibrationRunning;
            if (_fanTargetCombo != null) _fanTargetCombo.Enabled = !_calibrationRunning;
            for (int i = 0; i < _modeButtons.Length; i++)
            {
                if (_modeButtons[i] != null)
                    _modeButtons[i].Enabled = !writesBlocked;
            }
            for (int i = 0; i < _biosModeButtons.Length; i++)
            {
                if (_biosModeButtons[i] != null)
                    _biosModeButtons[i].Enabled = !_calibrationRunning;
            }
        }

        private static Color ResolveThermalHeroColor(int tempC, int warmThresholdC, int hotThresholdC, Color normalFg, ThemePalette pal)
        {
            if (tempC <= 0 || pal == null || pal.IsHighContrast) return normalFg;
            if (tempC >= hotThresholdC) return pal.Danger;
            if (tempC >= warmThresholdC) return pal.IsXmas ? normalFg : pal.Warning;
            return normalFg;
        }

        private void SetRefreshInterval(int ms)
        {
            if (ms < 100) ms = 100;
            if (ms > 10000) ms = 10000;
            _refreshIntervalMs = ms;
            if (_refreshTimer != null)
            {
                _refreshTimer.Interval = Math.Max(500, _refreshIntervalMs);
            }
            if (_samplingCombo != null)
            {
                int[] intervals = new int[] { 100, 250, 500, 1000, 1500, 2000, 3000 };
                for (int i = 0; i < intervals.Length; i++)
                {
                    if (intervals[i] == _refreshIntervalMs)
                    {
                        if (_samplingCombo.SelectedIndex != i) _samplingCombo.SelectedIndex = i;
                        break;
                    }
                }
            }
            RebuildDriversMenu();
            SaveSettings();
            if (_statusBarLabel != null)
            {
                double hz = 1000.0 / ms;
                _statusBarLabel.Text = string.Format("✓ Data sampling rate set to {0} ms ({1:0.0} Hz / {2:0.00}s)", ms, hz, ms / 1000.0);
            }
        }

        private string GetSettingsPath()
        {
            return AppSettings.GetSettingsPath();
        }

        public static CurvePoint[] ParsePointList(string str)
        {
            return AppSettings.ParsePointList(str);
        }

        public static string FormatPointList(CurvePoint[] pts)
        {
            return AppSettings.FormatPointList(pts);
        }

        private FanCurveProfile FindProfileByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (FanCurveProfile bp in _builtInProfiles)
            {
                if (bp.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    return bp;
            }
            foreach (FanCurveProfile cp in _customProfiles)
            {
                if (cp.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    return cp;
            }
            return null;
        }

        public static bool TryParseHexOrDecByte(string s, out byte val)
        {
            return AppSettings.TryParseHexOrDecByte(s, out val);
        }

        private void LoadSettings()
        {
            if (_isUnitTest) return;
            _settings.Load(_sysInfo, _hw, _customProfiles);
            FanCurveProfile apuProf = FindProfileByName(_settings.ApuModeName) ?? FindProfileByName(_settings.LegacyCustomName);
            FanCurveProfile sysProf = FindProfileByName(_settings.SysModeName) ?? FindProfileByName(_settings.LegacyCustomName);
            if (apuProf != null) _apuProfile = apuProf;
            if (sysProf != null) _sysProfile = sysProf;
            if (_controller != null)
            {
                for (int ei = 0; ei < _settings.ExtraModeNames.Length; ei++)
                {
                    if (!string.IsNullOrWhiteSpace(_settings.ExtraModeNames[ei]))
                    {
                        FanCurveProfile exProf = FindProfileByName(_settings.ExtraModeNames[ei]);
                        if (exProf != null) _controller.SetExtraFanProfile(3 + ei, exProf);
                    }
                }
            }
            if (_controller != null && _settings.BiosPowerMode >= 0 && _settings.BiosPowerMode <= 2)
            {
                _controller.BiosPowerModeOverride = _settings.BiosPowerMode;
                _lastActiveBiosModeCode = _settings.BiosPowerMode;
            }
            if (!_isUnitTest)
            {
                _mqttPublisher.Configure(_settings.Mqtt);
            }
        }

        private void SaveSettings()
        {
            if (_controller != null)
            {
                _settings.BiosPowerMode = _controller.BiosPowerModeOverride;
                for (int ei = 0; ei < _settings.ExtraModeNames.Length; ei++)
                {
                    FanCurveProfile exProf = _controller.GetExtraFanProfile(3 + ei);
                    _settings.ExtraModeNames[ei] = exProf != null ? exProf.Name : "Balanced";
                }
            }
            if (_isUnitTest) return;
            string saveErr;
            if (!_settings.TrySave(_apuProfile, _sysProfile, _customProfiles, out saveErr) && !string.IsNullOrEmpty(saveErr))
            {
                if (_errorBanner != null)
                {
                    _errorBanner.Text = "⚠ Settings save failed: " + saveErr;
                    _errorBanner.Visible = true;
                }
                if (_statusBarLabel != null)
                {
                    _statusBarLabel.Text = "⚠ Settings could not be saved securely";
                }
            }
            if (!_isUnitTest && (_servicePausedByGui || _serviceResumeOnExit || WindowsServiceHost.IsServiceInstalled()))
            {
                AppSettings.SyncConfigToServicePath(AppSettings.GetSettingsPath());
            }
            RebuildTrayContextMenus();
        }


        internal static string FormatRpmText(int rpm, bool manualSliderOverride, int manualPct, bool isRamping, int minSpinPct = -1)
        {
            if (isRamping)
            {
                return string.Format("{0} RPM ↻", rpm);
            }
            if (rpm == 0)
            {
                int calibratedFloor = (minSpinPct >= FanCurveProfile.MIN_CALIBRATED_FLOOR_PCT && minSpinPct <= 50) ? minSpinPct : FanCurveProfile.ApuMinSpinPct;
                if (manualSliderOverride && manualPct > 0 && manualPct < calibratedFloor)
                    return "0 RPM (Stall)";
                return "0 RPM (Idle)";
            }
            return string.Format("{0} RPM", rpm);
        }

        private int _uiSamplePending = 0;

        private void OnHardwareWorkerSample(FanStatus st)
        {
            Interlocked.Exchange(ref _uiSamplePending, 0);
            try
            {
                _lastStatus = st;
                if ((DateTime.UtcNow - _lastWorkerSampleUtc).TotalMilliseconds < 4500)
                {
                    PulseWatchdogHeartbeat();
                }
                ApplyStatusToUi(st);
                FanCurveProfile curApu = _apuProfile;
                FanCurveProfile curSys = _sysProfile;
                string wsMsg;
                WorkloadSwitchAction wsAction = AutomationCoordinator.EvaluateAndApplyWorkloadSwitch(
                    _workloadSwitcher,
                    _controller,
                    st,
                    IsReadOnlyMonitoringMode || _isSystemSuspended,
                    _antiCheatMonitor.IsPaused,
                    FindProfileByName,
                    ref curApu,
                    ref curSys,
                    out wsMsg);
                if (wsAction != WorkloadSwitchAction.None)
                {
                    _apuProfile = curApu;
                    _sysProfile = curSys;
                    bool osdChanged = ApplyWorkloadOsdTransition(wsAction, _workloadSwitcher.TargetOsdPresetName);
                    if (osdChanged && wsAction == WorkloadSwitchAction.ApplyWorkloadProfile && !string.IsNullOrEmpty(wsMsg))
                    {
                        wsMsg = wsMsg + " • OSD: " + _workloadSwitcher.TargetOsdPresetName;
                    }
                    if (!string.IsNullOrEmpty(wsMsg) && _statusBarLabel != null)
                        _statusBarLabel.Text = wsMsg;
                }
            }
            catch (Exception ex)
            {
                WatchdogSupervisor.LogWatchdogEvent("OnHardwareWorkerSample UI update error: " + ex.Message);
            }
        }

        private void OnHardwareWorkerError(Exception ex)
        {
            _errorBanner.Text = "⚠️ " + ex.Message;
            _errorBanner.Visible = true;
            _statusBarLabel.ForeColor = _isDarkMode ? ErrorFgDark : ErrorFgLight;
            _statusBarLabel.Text = "⚠️ Driver/Hardware probe notice (see banner)";
        }

        private static void SetLabelIfChanged(Label lbl, string text)
        {
            if (lbl != null && lbl.Text != text) lbl.Text = text;
        }

        private static void SetLabelIfChanged(Label lbl, string text, Color foreColor)
        {
            if (lbl == null) return;
            if (lbl.ForeColor.ToArgb() != foreColor.ToArgb()) lbl.ForeColor = foreColor;
            if (lbl.Text != text) lbl.Text = text;
        }

        private void ApplyStatusToUi(FanStatus st)
        {
            if (!string.IsNullOrEmpty(_lastHardwareWriteError))
            {
                string errText = string.Format("⚠️ Hardware Write Verification Failed: {0} (Failures: {1}, Retrying...)", _lastHardwareWriteError, _consecutiveWriteFailures);
                SetLabelIfChanged(_errorBanner, errText);
                if (!_errorBanner.Visible) _errorBanner.Visible = true;
                SetLabelIfChanged(_statusBarLabel, string.Format("⚠️ Hardware write rejected ({0} retries)", _consecutiveWriteFailures), _isDarkMode ? ErrorFgDark : ErrorFgLight);
            }
            else
            {
                if (_errorBanner.Visible) _errorBanner.Visible = false;
            }
            _sessionStats.Record(st);
            if (_sessionLogger.IsLogging)
                _sessionLogger.WriteSample(st);
            if (!_isUnitTest && _mqttPublisher.IsEnabled)
            {
                string hwProfName = _demoMode
                    ? "Demo Mode"
                    : (_hw != null && _hw.Profile != null ? _hw.Profile.DisplayName : (_sysInfo != null ? _sysInfo.GetCompactSummary() : "Unknown"));
                bool isRo = !_demoMode && (_hw == null || _hw.Profile == null || !_hw.Profile.AllowsActiveWriteControl);
                bool failsafe = _controller != null && _controller.ReadOnlyFailsafeLatched;
                _mqttPublisher.EnqueueSample(
                    st,
                    _apuProfile != null ? _apuProfile.Name : "Balanced",
                    _sysProfile != null ? _sysProfile.Name : "Balanced",
                    hwProfName,
                    isRo,
                    failsafe,
                    _hasDualFans);
            }

            bool isRamping = DateTime.UtcNow < _rampUntil;

            string gpuLbl = st.GpuShortLabel;
            // Throttle synchronous Shell_NotifyIconW IPC (tray icons <= 1 Hz, tooltip text <= 0.33 Hz) so
            // high-frequency 100ms polling never blocks the UI thread waiting on explorer.exe under GPU/AI load.
            if (_trayUpdateThrottle.TryBegin())
            {
                UpdateTrayIcons(st.CpuTemp, st.GpuTemp);
            }
            if (_trayTooltipThrottle.TryBegin())
            {
                if (_cpuTrayIcon != null && _cpuTrayIcon.Visible)
                {
                    string tipUnit = TelemetrySessionStats.TempUnit(_useFahrenheit);
                    string f1TipTag = UseDesktopCpuFanLabel ? "CPU Fan" : "APU";
                    string tip = string.Format("CPU: {0}{4} ({5}: {1}{4})\n{6}: {2} RPM | Sys: {3} RPM",
                        TelemetrySessionStats.ToDisplayTemp(st.CpuTemp, _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp(st.GpuTemp, _useFahrenheit),
                        st.Fan1Rpm, st.Fan2Rpm, tipUnit, gpuLbl, f1TipTag);
                    if (tip.Length > 63) tip = tip.Substring(0, 63);
                    if (_cpuTrayIcon.Text != tip) _cpuTrayIcon.Text = tip;
                }

                if (_gpuTrayIcon != null && _gpuTrayIcon.Visible)
                {
                    string tipUnit = TelemetrySessionStats.TempUnit(_useFahrenheit);
                    string f1TipTag = UseDesktopCpuFanLabel ? "CPU Fan" : "APU";
                    string tip = string.Format("{5}: {0}{4} (CPU: {1}{4})\n{6}: {2} RPM | Sys: {3} RPM",
                        TelemetrySessionStats.ToDisplayTemp(st.GpuTemp, _useFahrenheit),
                        TelemetrySessionStats.ToDisplayTemp(st.CpuTemp, _useFahrenheit),
                        st.Fan1Rpm, st.Fan2Rpm, tipUnit, gpuLbl, f1TipTag);
                    if (tip.Length > 63) tip = tip.Substring(0, 63);
                    if (_gpuTrayIcon.Text != tip) _gpuTrayIcon.Text = tip;
                }
            }

            bool biosAutoActive = _biosAutoControlActive;
            string apuModeName = biosAutoActive ? "BIOS Auto" : (_apuManualOverride ? "Man" : (_apuProfile != null ? _apuProfile.Name : st.Mode));
            string sysModeName = biosAutoActive ? "BIOS Auto" : (_sysManualOverride ? "Man" : (_sysProfile != null ? _sysProfile.Name : st.Mode));

            if (_overlayForm != null)
            {
                _overlayForm.SampleIntervalMs = _refreshIntervalMs;
                if (_showOverlay)
                {
                    _overlayForm.IsReadOnlyMode = IsReadOnlyMonitoringMode;
                    _overlayForm.UpdateMetrics(st, GetCurrentOsdModeSummary(st), _hasDualFans, GetCurrentOsdPowerModeSummary(st));
                }
                else if (_overlayForm.Visible || _overlayForm.IsNativeWindowVisible())
                {
                    _overlayForm.Hide();
                }
            }

            if (!Visible || WindowState == FormWindowState.Minimized)
            {
                return;
            }

            string tUnit = TelemetrySessionStats.TempUnit(_useFahrenheit);
            string winTitle = string.Format("CPU {0}{2} | {3} {1}{2} - MiniFanControl",
                TelemetrySessionStats.ToDisplayTemp(st.CpuTemp, _useFahrenheit),
                TelemetrySessionStats.ToDisplayTemp(st.GpuTemp, _useFahrenheit),
                tUnit, gpuLbl);
            if (Text != winTitle) Text = winTitle;

            if (_hwSubLabel != null && !string.IsNullOrEmpty(st.RadeonSoftwareVer))
            {
                string drvTag = st.RadeonAdrenalinInstalled
                    ? ("Radeon Software " + st.RadeonSoftwareVer)
                    : ("Radeon Driver-Only " + st.RadeonSoftwareVer);
                if (_hwSubLabel.Text.IndexOf("Radeon Software", StringComparison.Ordinal) < 0 &&
                    _hwSubLabel.Text.IndexOf("Radeon Driver-Only", StringComparison.Ordinal) < 0)
                    _hwSubLabel.Text = _hwSubLabel.Text + " • " + drvTag;
            }
            if (!_demoMode && !NativeInpOut.IsDriverOpen() &&
                _errorBanner != null && string.IsNullOrEmpty(_uiWriteErrorBannerDetail))
            {
                _errorBanner.Text = "⚠ No active kernel driver (Windows 11 HVCI may have blocked InpOut64) — click here to install HVCI-safe PawnIO (pawnio.eu) or inspect Kernel Driver Status.";
                _errorBanner.Cursor = Cursors.Hand;
                if (!_errorBanner.Visible) _errorBanner.Visible = true;
            }
            else if (!_demoMode && NativeInpOut.IsDriverOpen() && EcBusMutex.UsesLocalNamespaceFallback &&
                _errorBanner != null && string.IsNullOrEmpty(_uiWriteErrorBannerDetail))
            {
                _errorBanner.Text = "⚠ Cross-session Global\\Access_EC mutex unavailable (Local\\ fallback active) — HWiNFO64/CapFrameX bus coordination is degraded. Run as Administrator for full synchronization.";
                _errorBanner.Cursor = Cursors.Default;
                if (!_errorBanner.Visible) _errorBanner.Visible = true;
            }
            else if (!_demoMode && NativeInpOut.IsDriverOpen() && !EcBusMutex.UsesLocalNamespaceFallback &&
                _errorBanner != null && _errorBanner.Visible &&
                _errorBanner.Text != null && (_errorBanner.Text.Contains("pawnio.eu") || _errorBanner.Text.Contains("Local\\ fallback")))
            {
                _errorBanner.Visible = false;
                _errorBanner.Cursor = Cursors.Default;
            }

            int apuMaxTemp = Math.Max(st.CpuTemp, st.GpuTemp);
            _lastHeaderFanRpm = st.Fan1Rpm;
            bool curDesktopTarget = IsDesktopThermalPlatform(st);
            if (curDesktopTarget != _lastDesktopTargetPlatform)
            {
                _lastDesktopTargetPlatform = curDesktopTarget;
                PopulateFanTargetCombo();
            }
            string apuSrc;
            int apuTemp = ResolveFanThermalTarget(1, st, apuMaxTemp, out apuSrc);
            string sysSrc;
            int sysThermalSource = ResolveFanThermalTarget(2, st, apuMaxTemp, out sysSrc);
            if (_curveCanvas != null)
            {
                FanCurveProfile activeExProf = _curveCanvas.EditFanId >= 3 && _controller != null
                    ? _controller.GetExtraFanProfile(_curveCanvas.EditFanId)
                    : _sysProfile;
                int extraTemp = sysThermalSource;
                string extraSrc = sysSrc;
                int extraRpm = 0;
                bool extraHasTach = true;
                string extraLabel = string.Format("Fan {0}", _curveCanvas.EditFanId);
                if (_curveCanvas.EditFanId >= 3)
                {
                    extraTemp = ResolveFanThermalTarget(_curveCanvas.EditFanId, st, apuMaxTemp, out extraSrc);
                    int exIdx = _curveCanvas.EditFanId - 3;
                    if (st.ExtraFans != null && exIdx >= 0 && exIdx < st.ExtraFans.Length)
                    {
                        FanChannelReading exR = st.ExtraFans[exIdx];
                        if (!string.IsNullOrEmpty(exR.Label)) extraLabel = exR.Label;
                        extraRpm = exR.Rpm;
                        extraHasTach = exR.HasTachometer;
                    }
                    else
                    {
                        extraLabel = _sessionStats.GetExtraFanLabel(_curveCanvas.EditFanId);
                    }
                }
                Color extraCol = TelemetryTileControl.ResolveSeriesColor(10 + Math.Max(0, _curveCanvas.EditFanId - 3), CurrentPalette);

                int activeSoftMax = _curveCanvas.EditFanId == 1
                    ? _settings.ApuSoftMaxPct
                    : (_curveCanvas.EditFanId == 2 ? _settings.SysSoftMaxPct : (_controller != null ? _controller.GetExtraSoftMaxPct(_curveCanvas.EditFanId) : 100));
                AcousticAvoidBand[] activeAvoid = _curveCanvas.EditFanId == 1
                    ? (_controller != null ? _controller.ApuAvoidBands : null)
                    : (_curveCanvas.EditFanId == 2
                        ? (_controller != null ? _controller.SysAvoidBands : null)
                        : (_controller != null ? _controller.GetExtraAvoidBands(_curveCanvas.EditFanId) : null));

                bool curveChanged =
                    !ReferenceEquals(_curveCanvas.ApuProfile, _apuProfile) ||
                    !ReferenceEquals(_curveCanvas.SysProfile, _sysProfile) ||
                    !ReferenceEquals(_curveCanvas.ActiveExtraProfile, activeExProf) ||
                    _curveCanvas.CurrentApuTemp != apuTemp ||
                    _curveCanvas.CurrentSysTemp != sysThermalSource ||
                    _curveCanvas.CurrentExtraTemp != extraTemp ||
                    _curveCanvas.CurrentApuSource != apuSrc ||
                    _curveCanvas.CurrentSysSource != sysSrc ||
                    _curveCanvas.CurrentExtraSource != extraSrc ||
                    _curveCanvas.ActiveExtraFanLabel != extraLabel ||
                    _curveCanvas.ActiveExtraHasTach != extraHasTach ||
                    _curveCanvas.CurrentFan1Rpm != st.Fan1Rpm ||
                    _curveCanvas.CurrentFan2Rpm != st.Fan2Rpm ||
                    _curveCanvas.CurrentExtraRpm != extraRpm ||
                    _curveCanvas.ActiveSoftMaxPct != activeSoftMax ||
                    !ReferenceEquals(_curveCanvas.ActiveAvoidBands, activeAvoid) ||
                    _curveCanvas.UseFahrenheit != _useFahrenheit;
                _curveCanvas.ApuProfile = _apuProfile;
                _curveCanvas.SysProfile = _sysProfile;
                _curveCanvas.ActiveExtraProfile = activeExProf;
                _curveCanvas.CurrentApuTemp = apuTemp;
                _curveCanvas.CurrentSysTemp = sysThermalSource;
                _curveCanvas.CurrentExtraTemp = extraTemp;
                _curveCanvas.CurrentApuSource = apuSrc;
                _curveCanvas.CurrentSysSource = sysSrc;
                _curveCanvas.CurrentExtraSource = extraSrc;
                _curveCanvas.ActiveExtraFanLabel = extraLabel;
                _curveCanvas.ActiveExtraHasTach = extraHasTach;
                _curveCanvas.ActiveExtraColor = extraCol;
                _curveCanvas.CurrentFan1Rpm = st.Fan1Rpm;
                _curveCanvas.CurrentFan2Rpm = st.Fan2Rpm;
                _curveCanvas.CurrentExtraRpm = extraRpm;
                _curveCanvas.ActiveSoftMaxPct = activeSoftMax;
                _curveCanvas.ActiveAvoidBands = activeAvoid;
                _curveCanvas.UseFahrenheit = _useFahrenheit;
                if (curveChanged && !_showingLiveTelemetry && !_showingPerfGraph && !_showingOsdConfig)
                    _curveCanvas.Invalidate();
            }
            if (_liveCanvas != null)
            {
                _liveCanvas.SampleIntervalMs = _refreshIntervalMs;
                _liveCanvas.UseFahrenheit = _useFahrenheit;
                _liveCanvas.Status = st;
                if (_liveCanvas.Visible || (_trendPopOutForm != null && !_trendPopOutForm.IsDisposed && _trendPopOutForm.Visible))
                    _liveCanvas.Invalidate();
            }
            if (_perfCanvas != null)
            {
                _perfCanvas.SampleIntervalMs = _refreshIntervalMs;
                _perfCanvas.UpdateStatus(st);
                if (_perfCanvas.Visible || (_perfPopOutForm != null && !_perfPopOutForm.IsDisposed && _perfPopOutForm.Visible))
                {
                    _perfCanvas.Invalidate();
                    if (_showingPerfGraph) UpdateCurveHint();
                }
            }
            UpdatePerCoreClockProbingDemand();
            if (_sensorsTable != null && (_sensorsTable.Visible || (_sensorsPopOutForm != null && !_sensorsPopOutForm.IsDisposed && _sensorsPopOutForm.Visible)))
            {
                string[] fanTargets = new string[6];
                for (int fi = 1; fi <= 6; fi++)
                    fanTargets[fi - 1] = FormatFanThermalTargetCompact(fi, st);
                string sysTitle = _sysInfo != null ? _sysInfo.GetCompactSummary() : "System";
                string cpuTitle = _sysInfo != null && !string.IsNullOrEmpty(_sysInfo.CpuName) ? _sysInfo.CpuName : "CPU";
                string boardTitle = _sysInfo != null && !string.IsNullOrEmpty(_sysInfo.BaseBoard) ? _sysInfo.BaseBoard : "Motherboard";
                _sensorsTable.SetHardwareContext(sysTitle, cpuTitle, boardTitle, PrimaryFanDisplayName, SecondaryFanDisplayName, _hasDualFans);
                _sensorsTable.UpdateData(st, _sessionStats, _useFahrenheit, fanTargets);
            }

            ThemePalette pal = CurrentPalette;
            Color tempFg = pal.Text;
            Color dimText = pal.TextDim;
            Color rampColor = pal.Warning;

            Color autoColor = pal.IsStandbyOled ? pal.SecondaryAccent : (pal.IsXmas ? XmasRed : pal.Success);
            Color manColor = pal.IsXmas ? XmasBlack : (pal.IsRadeon ? Color.FromArgb(0xFB, 0x71, 0x85) : pal.Accent);
            Color warnRose = pal.Danger;

            bool readOnlyMonitor = IsReadOnlyMonitoringMode;

            if (readOnlyMonitor)
                SetLabelIfChanged(_modeLabel, "Read-Only Monitoring (Motherboard Auto)");
            else if (biosAutoActive)
                SetLabelIfChanged(_modeLabel, "BIOS Auto (Motherboard Fan Control)");
            else if (!_hasDualFans || apuModeName == sysModeName)
                SetLabelIfChanged(_modeLabel, apuModeName);
            else
                SetLabelIfChanged(_modeLabel, string.Format("{0} / {1}", apuModeName, sysModeName));

            UpdateCurveTabStyles();
            UpdateModeButtonStyles(biosAutoActive ? -1 : st.ModeCode);
            int liveBiosCode = (st.ModeCode >= 0 && st.ModeCode <= 2)
                ? st.ModeCode
                : (_controller != null ? _controller.BiosPowerModeOverride : -1);
            UpdateBiosPowerModeStyles(liveBiosCode);

            if (readOnlyMonitor)
            {
                SetLabelIfChanged(_pct1Label, "Read-Only", dimText);
            }
            else if (_emergencyThermalActive)
            {
                SetLabelIfChanged(_pct1Label, "100% (Throttling)", pal.Warning);
            }
            else if (biosAutoActive)
            {
                SetLabelIfChanged(_pct1Label, "BIOS Auto", autoColor);
            }
            else if (_apuManualOverride)
            {
                SetLabelIfChanged(_pct1Label, string.Format("{0}% (Man)", st.Fan1Pct), manColor);
            }
            else
            {
                int apuEval = _apuProfile != null ? _apuProfile.EvaluateApu(apuTemp) : st.Fan1Pct;
                string apuTag = ShortModeTag(_apuProfile, apuModeName);
                FanThermalSource fan1Sel = _settings.GetFanThermalSource(1);
                string apuSrcTag = (fan1Sel != FanThermalSource.Auto && fan1Sel != FanThermalSource.CpuOnly && !string.IsNullOrEmpty(apuSrc) && apuTemp > 0)
                    ? string.Format(" • {0} {1}{2}", apuSrc, TelemetrySessionStats.ToDisplayTemp(apuTemp, _useFahrenheit), tUnit)
                    : "";
                string pct1Txt = (st.Fan1Manual == 0) ? string.Format("Auto ({0}{1})", apuTag, apuSrcTag) : string.Format("{0}% ({1}{2})", apuEval, apuTag, apuSrcTag);
                SetLabelIfChanged(_pct1Label, pct1Txt, autoColor);
            }

            if (!_hasDualFans)
            {
                SetLabelIfChanged(_pct2Label, "Disabled", dimText);
            }
            else if (readOnlyMonitor)
            {
                SetLabelIfChanged(_pct2Label, "Read-Only", dimText);
            }
            else if (_emergencyThermalActive)
            {
                SetLabelIfChanged(_pct2Label, "100% (Throttling)", pal.Warning);
            }
            else if (biosAutoActive)
            {
                SetLabelIfChanged(_pct2Label, "BIOS Auto", autoColor);
            }
            else if (_sysManualOverride)
            {
                SetLabelIfChanged(_pct2Label, string.Format("{0}% (Man)", st.Fan2Pct), manColor);
            }
            else
            {
                int sysEval = _sysProfile != null ? _sysProfile.EvaluateSys(sysThermalSource) : st.Fan2Pct;
                string srcTag = (!string.IsNullOrEmpty(sysSrc) && sysThermalSource > 0)
                    ? string.Format(" • {0} {1}{2}", sysSrc, TelemetrySessionStats.ToDisplayTemp(sysThermalSource, _useFahrenheit), tUnit)
                    : "";
                string sysTag = ShortModeTag(_sysProfile, sysModeName);
                string pct2Txt = (st.Fan2Manual == 0) ? string.Format("Auto ({0}{1})", sysTag, srcTag) : string.Format("{0}% ({1}{2})", sysEval, sysTag, srcTag);
                SetLabelIfChanged(_pct2Label, pct2Txt, autoColor);
            }

            UpdateTelemetryTiles(st, tUnit, gpuLbl, readOnlyMonitor, biosAutoActive, apuModeName, sysModeName, pal, tempFg, dimText, warnRose);

            if (!_emergencyThermalActive)
            {
                _wasEmergencyThermalActiveForAlert = false;
            }
            if (_emergencyThermalActive)
            {
                SetLabelIfChanged(_statusBarLabel,
                    string.Format("⚠ Thermal Throttling (CPU {0}{1}) — Fans at 100%", TelemetrySessionStats.ToDisplayTemp(apuTemp, _useFahrenheit), tUnit),
                    pal.Warning);
                if (!_wasEmergencyThermalActiveForAlert)
                {
                    _wasEmergencyThermalActiveForAlert = true;
                    NotifySafetyTrayAlertIfMinimized(
                        "tripwire",
                        "MiniFanControl — Thermal Tripwire Active",
                        string.Format("APU reached {0}{1} (>=90°C). Fans forced to 100% until cooled below 75°C.",
                            TelemetrySessionStats.ToDisplayTemp(apuTemp, _useFahrenheit), tUnit),
                        ToolTipIcon.Warning,
                        60);
                }
            }
            else if (ReadOnlyFailsafeLatched)
            {
                SetLabelIfChanged(_statusBarLabel,
                    string.Format("🛡️ FAILSAFE READ-ONLY (BIOS Auto restored)  |  {0:HH:mm:ss}", DateTime.Now),
                    _isDarkMode ? ErrorFgDark : ErrorFgLight);
            }
            else if (!string.IsNullOrEmpty(_lastHardwareWriteError))
            {
                SetLabelIfChanged(_statusBarLabel,
                    string.Format("⚠️ Hardware write rejected ({0} retries)  |  {1:HH:mm:ss}", _consecutiveWriteFailures, DateTime.Now),
                    _isDarkMode ? ErrorFgDark : ErrorFgLight);
            }
            else if (readOnlyMonitor)
            {
                SetLabelIfChanged(_statusBarLabel,
                    string.Format("👁️ SAFE READ-ONLY MONITORING (Unverified Hardware — Fan writes disabled)  |  {0:HH:mm:ss}", DateTime.Now),
                    dimText);
            }
            else if (DateTime.UtcNow < _rampUntil)
            {
                double rem = Math.Max(0.1, (_rampUntil - DateTime.UtcNow).TotalSeconds);
                SetLabelIfChanged(_statusBarLabel,
                    string.Format("⏳ {0} (ramping {1:0}s…)", _pendingActionText ?? "Adjusting", Math.Ceiling(rem)),
                    rampColor);
            }
            else if (biosAutoActive)
            {
                SetLabelIfChanged(_statusBarLabel,
                    string.Format("✓ BIOS AUTO ACTIVE (Motherboard controlling fans)  |  {0:HH:mm:ss}", DateTime.Now),
                    autoColor);
            }
            else
            {
                string prefix = _demoMode ? "⚡ DEMO MODE" : "✓ HARDWARE OK";
                SetLabelIfChanged(_statusBarLabel,
                    string.Format("{0}  |  {1:HH:mm:ss}", prefix, DateTime.Now),
                    dimText);
            }
        }

        private void RefreshStatus()
        {
            if (_controller != null) _controller.RequestImmediateRefresh();
        }

        internal static string ShortModeTag(FanCurveProfile profile, string fallbackModeName = "Auto")
        {
            if (profile != null)
            {
                return profile.GetShortTag();
            }
            return ShortModeTag(fallbackModeName);
        }

        internal static string ShortModeTag(string modeName)
        {
            if (string.IsNullOrEmpty(modeName)) return "Auto";
            if (modeName.StartsWith("Balanced", StringComparison.OrdinalIgnoreCase)) return "Bal";
            if (modeName.StartsWith("Performance", StringComparison.OrdinalIgnoreCase)) return "Perf";
            if (modeName.StartsWith("Silent", StringComparison.OrdinalIgnoreCase)) return "Sil";
            if (modeName.StartsWith("AI", StringComparison.OrdinalIgnoreCase)) return "AI";
            if (modeName.StartsWith("✨ Auto-Tuned", StringComparison.OrdinalIgnoreCase) || modeName.IndexOf("Auto-Tuned", StringComparison.OrdinalIgnoreCase) >= 0) return "AutoTune";
            if (modeName.IndexOf("Zero-RPM", StringComparison.OrdinalIgnoreCase) >= 0) return "0-RPM";
            if (modeName.IndexOf("Gaming Sweet", StringComparison.OrdinalIgnoreCase) >= 0) return "Gaming";
            if (modeName.IndexOf("24/7 Server", StringComparison.OrdinalIgnoreCase) >= 0) return "24/7 LLM";
            if (modeName.IndexOf("Max Cooling", StringComparison.OrdinalIgnoreCase) >= 0) return "MaxCool";
            string clean = modeName.Replace("🔒 ", "").Replace("✨ ", "").Trim();
            return clean.Length > 10 ? clean.Substring(0, 10).TrimEnd() : clean;
        }

        private void ApplyMode(int code)
        {
            string[] names = { "Balanced", "Performance", "Silent", "AI Workload" };
            if (code < 0 || code >= _builtInProfiles.Length) return;
            if (_calibrationRunning)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = "↻ Fan calibration running — mode changes are locked until the sweep finishes";
                return;
            }
            if (IsReadOnlyMonitoringMode)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = "👁️ Fan writes are disabled in Safe Read-Only Monitoring Mode (unverified hardware)";
                return;
            }

            try
            {
                int editFanId = _curveCanvas != null ? _curveCanvas.EditFanId : 1;
                if (editFanId >= 3)
                {
                    if (_controller != null) _controller.SetExtraFanProfile(editFanId, _builtInProfiles[code]);
                    if (_curveCanvas != null)
                    {
                        _curveCanvas.ActiveExtraProfile = _builtInProfiles[code];
                        _curveCanvas.Invalidate();
                    }
                    SyncExtraFanSliderVisual(editFanId, 0);
                }
                else
                {
                    bool editSys = (editFanId == 2);
                    if (_controller != null) _controller.SetProfileTarget(_builtInProfiles[code], editSys);
                    if (_curveCanvas != null)
                    {
                        _curveCanvas.ApuProfile = _apuProfile;
                        _curveCanvas.SysProfile = _sysProfile;
                        _curveCanvas.Invalidate();
                    }
                }
                UpdateCurveTabStyles();
                UpdateModeButtonStyles(code);
                UpdateCurveHint();
                SaveSettings();

                string fanLabel = editFanId >= 3 ? GetExtraFanShortLabel(editFanId) : (editFanId == 2 ? SecondaryFanDisplayName : PrimaryFanDisplayName);
                RebuildTrayContextMenus();
                StartRampIndication(fanLabel + " → " + names[code], editFanId);
            }
            catch (Exception ex)
            {
                _errorBanner.Text = "⚠ " + ex.Message;
                _errorBanner.Visible = true;
            }
        }

        private void ApplyFan(int fanId, int pct, bool allowBelowFloor = false)
        {
            if (_calibrationRunning)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = "↻ Fan calibration running — manual fan writes are locked until the sweep finishes";
                return;
            }
            if (IsReadOnlyMonitoringMode)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = "👁️ Fan writes are disabled in Safe Read-Only Monitoring Mode (unverified hardware)";
                return;
            }
            try
            {
                int appliedPct = pct;
                bool wasClamped = false;
                int minFloor = FanCurveProfile.MIN_SPIN_PCT;
                bool ok = _controller != null && _controller.ApplyManualFan(fanId, pct, allowBelowFloor, out appliedPct, out wasClamped, out minFloor);

                // Keep manual slider UI synchronized when anti-stall clamping elevates sub-floor requests
                if (wasClamped)
                {
                    if (fanId == 1 && _fan1Slider != null)
                    {
                        _fan1Slider.Value = Math.Max(_fan1Slider.Minimum, Math.Min(_fan1Slider.Maximum, appliedPct));
                        if (_fan1SliderPct != null) _fan1SliderPct.Text = string.Format("{0}%", appliedPct);
                    }
                    else if (fanId == 2 && _fan2Slider != null)
                    {
                        _fan2Slider.Value = Math.Max(_fan2Slider.Minimum, Math.Min(_fan2Slider.Maximum, appliedPct));
                        if (_fan2SliderPct != null) _fan2SliderPct.Text = string.Format("{0}%", appliedPct);
                    }
                    else if (fanId >= 3)
                    {
                        SyncExtraFanSliderVisual(fanId, appliedPct);
                    }
                }
                else if (fanId >= 3 && appliedPct == 0)
                {
                    SyncExtraFanSliderVisual(fanId, 0);
                }

                UpdateCurveTabStyles();
                UpdateModeButtonStyles(_lastSelectedModeCode);
                UpdateCurveHint();
                SaveSettings();

                if (ok)
                {
                    string fanLabel = fanId == 1 ? PrimaryFanDisplayName : (fanId == 2 ? SecondaryFanDisplayName : GetExtraFanShortLabel(fanId));
                    string desc;
                    if (appliedPct == 0)
                    {
                        FanCurveProfile targetP = fanId == 1 ? _apuProfile : (fanId == 2 ? _sysProfile : (_controller != null ? _controller.GetExtraFanProfile(fanId) : _sysProfile));
                        desc = string.Format("{0} → {1}", fanLabel, targetP != null ? targetP.Name : "Auto");
                    }
                    else if (wasClamped)
                        desc = string.Format("{0} → {1}% (clamped from {2}% to min spin floor)", fanLabel, appliedPct, pct);
                    else
                        desc = string.Format("{0} → {1}%", fanLabel, appliedPct);
                    StartRampIndication(desc, fanId);
                }
            }
            catch (Exception ex)
            {
                _errorBanner.Text = "⚠ " + ex.Message;
                _errorBanner.Visible = true;
            }
        }

        private void ApplyAutoAll()
        {
            if (_calibrationRunning)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = "↻ Fan calibration running — click 'Stop Calibration' in the calibration window to restore Auto";
                return;
            }
            if (IsReadOnlyMonitoringMode)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = "👁️ Safe Read-Only Monitoring Mode — motherboard BIOS already controls fans";
                return;
            }
            try
            {
                bool ok = _controller != null && _controller.ApplyAutoAll();
                if (ok) _watchdogHost.ClearExternalFailsafe();

                if (_curveCanvas != null)
                {
                    _curveCanvas.ApuProfile = _apuProfile;
                    _curveCanvas.SysProfile = _sysProfile;
                    _curveCanvas.Invalidate();
                }
                UpdateCurveTabStyles();
                UpdateModeButtonStyles(-1);
                UpdateCurveHint();
                SaveSettings();

                if (ok)
                {
                    bool restoredBiosCurve = (!_demoMode && _hw != null && _hw.HasCapturedBiosSmartGuardianCurve);
                    StartRampIndication(restoredBiosCurve
                        ? "Restored original BIOS fan curve (BIOS Auto)"
                        : "Restored BIOS Auto fan control (hands-off)", 0);
                }
            }
            catch (Exception ex)
            {
                _errorBanner.Text = "⚠ " + ex.Message;
                _errorBanner.Visible = true;
            }
        }

        private string GetAutostartPath()
        {
            string startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            return Path.Combine(startup, "MiniFanControl.bat");
        }

        private string GetLegacyAutostartPath()
        {
            string startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            return Path.Combine(startup, "K12FanControl.bat");
        }

        private bool IsScheduledTaskAutostartEnabled()
        {
            return AutostartTaskManager.IsTaskRegistered(SCHTASK_NAME);
        }

        private bool IsAutostartEnabled()
        {
            return AutostartTaskManager.IsAnyAutostartEnabled(SCHTASK_NAME, GetAutostartPath(), GetLegacyAutostartPath());
        }

        private void ToggleAutostart()
        {
            string path = GetAutostartPath();
            string legacyPath = GetLegacyAutostartPath();
            try
            {
                if (_autostartCb.Checked)
                {
                    string exePath = Application.ExecutablePath;
                    // Register logon task via in-process Windows Task Scheduler 2.0 COM API
                    bool isElevatedTask;
                    string taskErr;
                    bool taskCreated = AutostartTaskManager.TryRegisterLogonTask(SCHTASK_NAME, exePath, "--minimized", out isElevatedTask, out taskErr);
                    if (taskCreated)
                    {
                        AutostartTaskManager.CleanupLegacyStartupFiles(path, legacyPath);
                        _statusBarLabel.Text = isElevatedTask
                            ? "✓ Elevated Autostart enabled (UAC-free Scheduled Task)"
                            : "✓ Autostart enabled (Windows Scheduled Task)";
                    }
                    else
                    {
                        throw new InvalidOperationException(taskErr ?? "Unable to register Scheduled Task.");
                    }
                }
                else
                {
                    string disableErr;
                    bool removed = AutostartTaskManager.DisableAllAutostart(SCHTASK_NAME, path, legacyPath, out disableErr);
                    if (!removed && AutostartTaskManager.IsTaskRegistered(SCHTASK_NAME))
                    {
                        _errorBanner.Text = "⚠ Run MiniFanControl as Administrator to remove the elevated Scheduled Task (" + (disableErr ?? "Access denied") + ")";
                        _errorBanner.Visible = true;
                    }
                    else
                    {
                        _statusBarLabel.Text = "✓ Autostart disabled";
                    }
                }
            }
            catch (Exception ex)
            {
                _errorBanner.Text = "⚠ Autostart error: " + ex.Message;
                _errorBanner.Visible = true;
            }
        }

        private void MinimizeToTray()
        {
            if (!_showCpuTray && !_showGpuTray && _cpuTrayIcon != null)
            {
                _cpuTrayIcon.Visible = true;
            }
            Hide();
            HeadlessDaemon.TrimProcessWorkingSet();
        }

        private void RestoreFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            if (_trayCb != null) _trayCb.Checked = _closeToTray;
            if (_cpuTrayIcon != null) _cpuTrayIcon.Visible = _showCpuTray;
            if (_gpuTrayIcon != null) _gpuTrayIcon.Visible = _showGpuTray;
            RefreshStatus();
        }

        private bool _resourcesCleanedUp = false;

        internal static bool ShouldHandoffToServiceOnExit(bool isUnitTest, bool demoMode, bool isWindowsShuttingDown, bool servicePausedOrResume, bool isServiceInstalled)
        {
            return !isUnitTest && !demoMode && !isWindowsShuttingDown && servicePausedOrResume && isServiceInstalled;
        }

        private void RestoreTrayIconsAfterExplorerRestart()
        {
            try
            {
                if (_cpuTrayIcon != null && _showCpuTray)
                {
                    _cpuTrayIcon.Visible = false;
                    _cpuTrayIcon.Visible = true;
                }
                if (_gpuTrayIcon != null && _showGpuTray)
                {
                    _gpuTrayIcon.Visible = false;
                    _gpuTrayIcon.Visible = true;
                }
            }
            catch { }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.WindowsShutDown)
            {
                _isWindowsShuttingDown = true;
            }
            if (!_isUnitTest && !_forceFullExit && _closeToTray && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                MinimizeToTray();
                return;
            }
            CleanupManagedResources();
        }

        private void CleanupManagedResources()
        {
            if (_resourcesCleanedUp) return;
            _resourcesCleanedUp = true;
            if (!_isUnitTest)
                SessionExitDiagnostics.ClearSessionCleanExit();

            Program.RegisterActiveCrashRestoreHandler(null);
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            if (_sessionEndingHandler != null) { SystemEvents.SessionEnding -= _sessionEndingHandler; _sessionEndingHandler = null; }
            if (_powerModeChangedHandler != null) { SystemEvents.PowerModeChanged -= _powerModeChangedHandler; _powerModeChangedHandler = null; }
            AppDomain.CurrentDomain.ProcessExit -= OnProcessOrCrashExit;
            AppDomain.CurrentDomain.UnhandledException -= OnProcessOrCrashExit;
            UnregisterModernStandbyNotifications();
            UnregisterGlobalHotkeys();
            if (_calibrationWatchdogKeepAlive != null)
            {
                try { _calibrationWatchdogKeepAlive.Stop(); _calibrationWatchdogKeepAlive.Dispose(); } catch { }
                _calibrationWatchdogKeepAlive = null;
            }
            if (_activeCalibrationDialog != null)
            {
                try
                {
                    if (!_activeCalibrationDialog.IsDisposed)
                    {
                        _activeCalibrationDialog.RequestStopAndWait(1500);
                        _activeCalibrationDialog.Close();
                    }
                    _activeCalibrationDialog.Dispose();
                }
                catch { }
                _activeCalibrationDialog = null;
            }
            _calibrationRunning = false;
            if (_activeSetupAssistantDialog != null)
            {
                try
                {
                    if (!_activeSetupAssistantDialog.IsDisposed)
                        _activeSetupAssistantDialog.Close();
                    _activeSetupAssistantDialog.Dispose();
                }
                catch { }
                _activeSetupAssistantDialog = null;
            }
            CpuCoreSensor.EnablePerCoreClockProbingForSensorsTable = false;
            if (_sensorsPopOutForm != null)
            {
                try
                {
                    _sensorsPopOutForm.CloseForAppExit();
                    if (!_sensorsPopOutForm.IsDisposed) _sensorsPopOutForm.Dispose();
                }
                catch { }
                _sensorsPopOutForm = null;
            }
            if (_trendPopOutForm != null)
            {
                try
                {
                    _trendPopOutForm.CloseForAppExit();
                    if (!_trendPopOutForm.IsDisposed) _trendPopOutForm.Dispose();
                }
                catch { }
                _trendPopOutForm = null;
            }
            if (_perfPopOutForm != null)
            {
                try
                {
                    _perfPopOutForm.CloseForAppExit();
                    if (!_perfPopOutForm.IsDisposed) _perfPopOutForm.Dispose();
                }
                catch { }
                _perfPopOutForm = null;
            }
            if (_refreshTimer != null)
            {
                _refreshTimer.Stop();
                _refreshTimer.Dispose();
                _refreshTimer = null;
            }
            if (_logoSpinTimer != null)
            {
                _logoSpinTimer.Stop();
                _logoSpinTimer.Dispose();
                _logoSpinTimer = null;
            }
            StopSingleInstanceWakeListener();

            // Safe shutdown ordering:
            // 1. Inhibit normal hardware writes immediately so no in-flight worker write can land after restore.
            // 2. Stop and join the hardware worker thread while the external watchdog is still active.
            // 3. Restore BIOS Auto (or hand off to background service) and verify read-back.
            // 4. Dismiss the external watchdog LAST — if restore failed on live hardware, let the watchdog finish failsafe recovery.
            if (_controller != null)
            {
                _controller.BeginShutdownWriteInhibit();
                _controller.Stop(1500);
            }
            bool handoffToService = ShouldHandoffToServiceOnExit(
                _isUnitTest, _demoMode, _isWindowsShuttingDown,
                (_servicePausedByGui || _serviceResumeOnExit),
                WindowsServiceHost.IsServiceInstalled());
            bool dismissWatchdogCleanly = true;
            if (handoffToService)
            {
                try { SaveSettings(); } catch { }
            }
            else
            {
                dismissWatchdogCleanly = RestoreHardwareSafeAutoIfNeeded();
            }
            if (dismissWatchdogCleanly)
            {
                StopWatchdogSupervisorGracefully();
            }
            else
            {
                WatchdogSupervisor.LogWatchdogEvent("Shutdown BIOS Auto restore did not verify — leaving external watchdog armed for exit failsafe.");
            }
            try { _sessionLogger.Dispose(); } catch { }
            try { _mqttPublisher.Dispose(); } catch { }
            try { EtwLatencyMonitor.Shutdown(); } catch { }
            try { CpuCoreSensor.Shutdown(); } catch { }
            if (_headerLogoBox != null && _headerLogoBox.Image != null)
            {
                _headerLogoBox.Image.Dispose();
                _headerLogoBox.Image = null;
            }
            if (_cpuTrayIcon != null)
            {
                _cpuTrayIcon.Visible = false;
                if (_cpuTrayIcon.Icon != null)
                {
                    if (_cpuTrayIcon.Icon != Icon && _cpuTrayIcon.Icon != SystemIcons.Application)
                    {
                        try { _cpuTrayIcon.Icon.Dispose(); } catch { }
                    }
                    _cpuTrayIcon.Icon = null;
                }
                _cpuTrayIcon.Dispose();
                _cpuTrayIcon = null;
            }
            if (_gpuTrayIcon != null)
            {
                _gpuTrayIcon.Visible = false;
                if (_gpuTrayIcon.Icon != null)
                {
                    if (_gpuTrayIcon.Icon != Icon && _gpuTrayIcon.Icon != SystemIcons.Application)
                    {
                        try { _gpuTrayIcon.Icon.Dispose(); } catch { }
                    }
                    _gpuTrayIcon.Icon = null;
                }
                _gpuTrayIcon.Dispose();
                _gpuTrayIcon = null;
            }
            if (_cpuIconHandle != IntPtr.Zero)
            {
                DestroyIcon(_cpuIconHandle);
                _cpuIconHandle = IntPtr.Zero;
            }
            if (_gpuIconHandle != IntPtr.Zero)
            {
                DestroyIcon(_gpuIconHandle);
                _gpuIconHandle = IntPtr.Zero;
            }
            if (_overlayForm != null)
            {
                _overlayForm.Close();
                _overlayForm.Dispose();
                _overlayForm = null;
            }
            if (_driversMenu != null)
            {
                try
                {
                    if (!_driversMenu.IsDisposed && _driversMenu.Visible) _driversMenu.Close();
                    _driversMenu.Dispose();
                }
                catch { }
                _driversMenu = null;
            }
            if (_themeMenu != null)
            {
                try
                {
                    if (!_themeMenu.IsDisposed && _themeMenu.Visible) _themeMenu.Close();
                    _themeMenu.Dispose();
                }
                catch { }
                _themeMenu = null;
            }
            if (_uiToolTip != null)
            {
                try { _uiToolTip.Dispose(); } catch { }
                _uiToolTip = null;
            }
            if (_controller != null)
            {
                _controller.Dispose();
                _controller = null;
            }
            _hw.Dispose();
            if (handoffToService)
            {
                try
                {
                    string svcStartMsg;
                    WindowsServiceHost.StartService(out svcStartMsg, 4000);
                }
                catch { }
            }
        }

        private void OnHeaderLogoPaint(object sender, PaintEventArgs e)
        {
            PictureBox pb = sender as PictureBox;
            if (pb == null) return;
            float w = pb.ClientSize.Width;
            float h = pb.ClientSize.Height;
            float drawSize = Math.Min(w, h);
            if (drawSize <= 4f) return;
            float ox = (w - drawSize) * 0.5f;
            float oy = (h - drawSize) * 0.5f;
            AppLogoRenderer.DrawLogoImpellerOverlay(e.Graphics, ox, oy, drawSize, _headerLogoConceptId, _logoFanAngleDeg);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _forceFullExit = true;
                CleanupManagedResources();
            }
            base.Dispose(disposing);
        }
    }

}
