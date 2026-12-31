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

        public const string APP_VERSION         = "1.9.3";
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
                if (_hw.IsSuperIoControlled && MotherboardSuperIoCatalog.IsDesktopMotherboardVendor(_sysInfo)) return true;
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
        private Label _telemetryHeaderLabel;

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
                        _statusBarLabel.Text = Loc.T("Status_ServicePaused", "⚙ Background Service paused while GUI is open — close app to hand control back seamlessly");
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
                    else if (DashboardSessionPresenter.ShouldShowWhatsNewOnStartup(_isUnitTest, _startMinimized, _settings.LastSeenWhatsNewVersion, false))
                    {
                        BeginInvoke((Action)(() => ShowWhatsNewDialog(false)));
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
                            _errorBanner.Text = Loc.F("Banner_SafetyAlert", "⚠️ Safety Alert: {0}", alertMsg);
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
                            if (_statusBarLabel != null) _statusBarLabel.Text = Loc.T("Status_Ready", "Ready");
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
                            _statusBarLabel.Text = Loc.T("Status_CriticalReadOnly", "CRITICAL: Write failures escalated -> BIOS Auto restored (Read-Only Latched)");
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
            return DashboardTelemetryPresenter.ResolveThermalHeroColor(tempC, warmThresholdC, hotThresholdC, normalFg, pal);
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
                    _errorBanner.Text = Loc.F("Banner_SettingsSaveFailed", "⚠ Settings save failed: {0}", saveErr);
                    _errorBanner.Visible = true;
                }
                if (_statusBarLabel != null)
                {
                    _statusBarLabel.Text = Loc.T("Status_SettingsSaveFailed", "⚠ Settings could not be saved securely");
                }
            }
            if (!_isUnitTest && (_servicePausedByGui || _serviceResumeOnExit || WindowsServiceHost.IsServiceInstalled()))
            {
                AppSettings.SyncConfigToServicePath(AppSettings.GetSettingsPath());
            }
            RebuildTrayContextMenus();
        }


        private void ApplyMode(int code)
        {
            string[] names = { "Balanced", "Performance", "Silent", "AI Workload" };
            if (code < 0 || code >= _builtInProfiles.Length) return;
            if (_calibrationRunning)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = Loc.T("Status_CalibLockMode", "↻ Fan calibration running — mode changes are locked until the sweep finishes");
                return;
            }
            if (IsReadOnlyMonitoringMode)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = Loc.T("Status_ReadOnlyWritesDisabled", "👁️ Fan writes are disabled in Safe Read-Only Monitoring Mode (unverified hardware)");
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
                    _statusBarLabel.Text = Loc.T("Status_CalibLockManual", "↻ Fan calibration running — manual fan writes are locked until the sweep finishes");
                return;
            }
            if (IsReadOnlyMonitoringMode)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = Loc.T("Status_ReadOnlyWritesDisabled", "👁️ Fan writes are disabled in Safe Read-Only Monitoring Mode (unverified hardware)");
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
                    _statusBarLabel.Text = Loc.T("Status_CalibStopRestoreAuto", "↻ Fan calibration running — click 'Stop Calibration' in the calibration window to restore Auto");
                return;
            }
            if (IsReadOnlyMonitoringMode)
            {
                if (_statusBarLabel != null)
                    _statusBarLabel.Text = Loc.T("Status_ReadOnlyBiosControls", "👁️ Safe Read-Only Monitoring Mode — motherboard BIOS already controls fans");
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
                        _errorBanner.Text = Loc.F("Banner_AutostartAdminRemove", "⚠ Run MiniFanControl as Administrator to remove the elevated Scheduled Task ({0})", disableErr ?? "Access denied");
                        _errorBanner.Visible = true;
                    }
                    else
                    {
                        _statusBarLabel.Text = Loc.T("Status_AutostartDisabled", "✓ Autostart disabled");
                    }
                }
            }
            catch (Exception ex)
            {
                _errorBanner.Text = Loc.F("Banner_AutostartError", "⚠ Autostart error: {0}", ex.Message);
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
