using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WakeMouse
{
    internal enum AppState
    {
        Idle,
        Countdown,
        Running,
        Adjusting
    }

    internal enum RunMode
    {
        None,
        Manual,
        Guard
    }

    /// <summary>
    /// Owns the whole application: one main console, a compact quick-adjust window, a click-through
    /// status bar, tray integration, global hooks, the cursor engine and the idle guard.
    /// </summary>
    internal sealed class AppController : ApplicationContext
    {
        private const int WmKeyDown = 0x0100;
        private const int WmKeyUp = 0x0101;
        private const int WmSysKeyDown = 0x0104;
        private const int WmSysKeyUp = 0x0105;
        private const int EngineFailureInputBlocked = 1;
        private const int EngineFailureCursorMismatch = 2;
        private const int EngineFailureException = 3;
        private const int HoldThresholdMs = 350;
        private const int DoublePressWindowMs = 600;
        private const double CursorDeviationThreshold = 6.0;
        private const int CursorDeviationFrames = 12;
        private const int EngineFrameRate = 120;

        private readonly WakeConfig _config;
        private readonly uint _ownPid;
        private readonly HashSet<int> _keysDown = new HashSet<int>();
        private readonly HashSet<int> _swallowedKeys = new HashSet<int>();
        private readonly HashSet<int> _swallowedModifierKeys = new HashSet<int>();

        private MainForm _mainForm;
        private QuickPanel _quickPanel;
        private FloatingBar _floatingBar;
        private MiniCapsuleForm _miniCapsule;
        private NotifyIcon _tray;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _trayOpenItem;
        private ToolStripMenuItem _trayCapsuleItem;
        private ToolStripMenuItem _trayStartItem;
        private ToolStripMenuItem _trayStopItem;
        private Icon _trayIcon;
        private System.Windows.Forms.Timer _uiTimer;

        private IntPtr _keyboardHook = IntPtr.Zero;
        private IntPtr _mouseHook = IntPtr.Zero;
        private NativeMethods.LowLevelHookProc _keyboardProc;
        private NativeMethods.LowLevelHookProc _mouseProc;
        private IntPtr _foregroundHook = IntPtr.Zero;
        private NativeMethods.WinEventDelegate _foregroundProc;
        private IntPtr _lastExternalForeground = IntPtr.Zero;
        private bool _systemEventsSubscribed;
        private bool _sessionLocked;

        private AppState _state = AppState.Idle;
        private RunMode _runMode = RunMode.None;
        private RunMode _adjustSource = RunMode.None;
        private bool _shuttingDown;
        private bool _started;
        private int _exitCode;

        private readonly object _uiGate = new object();
        private bool _uiActionPending;

        // Engine & timing
        private OrbitPlan _plan;
        private Thread _engineThread;
        private Stopwatch _engineClock;
        private volatile bool _engineRunning;
        private volatile bool _engineAllowUserInterference;
        private int _engineFailureReason;
        private int _lastTargetX;
        private int _lastTargetY;
        private double _accumulatedActiveSeconds;
        private long _lastActiveTick;
        private Stopwatch _countdownClock;
        private int _countdownTotal;
        private long _lastUserInputTimestamp;
        private bool _exitLatched;
        private int _guardInterruptScheduled;

        // Trigger confirmation state
        private string _pendingHoldId;
        private string _pendingHoldDisplay;
        private int _pendingHoldVk;
        private bool _pendingHoldIsMouse;
        private long _pendingHoldStart;
        private string _lastPressId;
        private long _lastPressTime;

        // Mouse-move exit accumulation
        private double _manualMoveAccum;
        private NativePoint _moveAnchor;
        private bool _moveAnchorValid;
        private long _lastManualMoveTime;

        // Config persistence
        private bool _configDirty;
        private long _configDirtySince;
        private bool _saveErrorShown;
        private bool _keyCaptureSuspended;

        private string _idleStatusText = "";
        private string _idleDetailText = "";
        private bool _capsuleMode;

        private string AdjustKeyName
        {
            get { return _config.Settings.AdjustHotkey == null ? "F8" : _config.Settings.AdjustHotkey.ToString(); }
        }

        public AppController()
        {
            _ownPid = (uint)Process.GetCurrentProcess().Id;
            _config = ConfigStore.Load();
            _config.Settings.Normalize();
            ThemeManager.SetMode(_config.Settings.Theme);
        }

        public WakeConfig Config { get { return _config; } }
        public AppSettings Settings { get { return _config.Settings; } }
        public AppState State { get { return _state; } }
        public RunMode AdjustSource { get { return _adjustSource; } }
        public string IdleStatusText { get { return _idleStatusText; } }
        public string IdleDetailText { get { return _idleDetailText; } }
        public bool IsShuttingDown { get { return _shuttingDown; } }
        public int ExitCode { get { return _exitCode; } }

        public void SetKeyCapture(bool capturing)
        {
            _keyCaptureSuspended = capturing;
        }

        public void Run()
        {
            if (_started) return;
            _started = true;
            try
            {
                _mainForm = new MainForm(this);
                _quickPanel = new QuickPanel(this);
                _floatingBar = new FloatingBar();
                _miniCapsule = new MiniCapsuleForm(this);
                CreateTray();
                CreateUiTimer();

                _foregroundProc = OnForegroundChanged;
                _foregroundHook = NativeMethods.SetWinEventHook(
                    NativeMethods.EventSystemForeground, NativeMethods.EventSystemForeground,
                    IntPtr.Zero, _foregroundProc, 0, 0,
                    NativeMethods.WinEventOutOfContext | NativeMethods.WinEventSkipOwnProcess);
                IntPtr foreground = NativeMethods.GetForegroundWindow();
                if (foreground != IntPtr.Zero && GetWindowProcessId(foreground) != _ownPid)
                {
                    _lastExternalForeground = foreground;
                }

                Volatile.Write(ref _lastUserInputTimestamp, Stopwatch.GetTimestamp());
                _mainForm.Show();
                _mainForm.Activate();
                InstallHooks();
                SubscribeSystemEvents();
                _uiTimer.Start();
                UpdateTrayState();
                Application.Run(this);
            }
            catch (Exception exception)
            {
                _exitCode = 1;
                try { UninstallHooks(); } catch (Exception) { }
                try { UnsubscribeSystemEvents(); } catch (Exception) { }
                if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
                MessageBox.Show("不眠鼠无法启动。\n\n" + exception.Message, "不眠鼠", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---------------------------------------------------------------------------------
        // Threading helper
        // ---------------------------------------------------------------------------------
        private void Schedule(Action action)
        {
            if (_shuttingDown || action == null) return;
            MainForm form = _mainForm;
            if (form == null || form.IsDisposed || !form.IsHandleCreated) return;
            try { form.BeginInvoke(action); }
            catch (Exception) { }
        }

        private void ScheduleOnceUi(Action action)
        {
            lock (_uiGate)
            {
                if (_uiActionPending) return;
                _uiActionPending = true;
            }
            Schedule(delegate
            {
                lock (_uiGate) { _uiActionPending = false; }
                action();
            });
        }

        // ---------------------------------------------------------------------------------
        // Startup / tray / hooks
        // ---------------------------------------------------------------------------------
        private void CreateTray()
        {
            _trayMenu = new ContextMenuStrip();
            _trayOpenItem = new ToolStripMenuItem("打开主界面 / 调整");
            _trayOpenItem.Click += delegate { OpenMainFromTray(); };
            _trayCapsuleItem = new ToolStripMenuItem("切换到快捷胶囊");
            _trayCapsuleItem.Click += delegate { EnterCapsuleMode(); };
            _trayStartItem = new ToolStripMenuItem("开始转圈");
            _trayStartItem.Click += delegate { StartManual(); };
            _trayStopItem = new ToolStripMenuItem("紧急停止");
            _trayStopItem.Click += delegate { EmergencyStop(); };
            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出不眠鼠");
            exitItem.Click += delegate { Shutdown(); };
            _trayMenu.Items.Add(_trayOpenItem);
            _trayMenu.Items.Add(_trayCapsuleItem);
            _trayMenu.Items.Add(_trayStartItem);
            _trayMenu.Items.Add(_trayStopItem);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(exitItem);
            _trayMenu.Opening += delegate { UpdateTrayMenuState(); };

            try { _trayIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (Exception) { _trayIcon = null; }
            _tray = new NotifyIcon();
            _tray.Icon = _trayIcon;
            _tray.Text = "不眠鼠 WakeMouse";
            _tray.ContextMenuStrip = _trayMenu;
            _tray.Visible = true;
            _tray.DoubleClick += delegate { OpenMainFromTray(); };
        }

        private void CreateUiTimer()
        {
            _uiTimer = new System.Windows.Forms.Timer();
            _uiTimer.Interval = 33;
            _uiTimer.Tick += OnUiTick;
        }

        private void InstallHooks()
        {
            IntPtr module = NativeMethods.GetModuleHandle(null);
            _keyboardProc = KeyboardHookProc;
            _mouseProc = MouseHookProc;
            _keyboardHook = NativeMethods.SetWindowsHookEx(NativeMethods.WhKeyboardLl, _keyboardProc, module, 0);
            if (_keyboardHook == IntPtr.Zero)
            {
                int error = Marshal.GetLastWin32Error();
                throw new InvalidOperationException("无法安装键盘监听（错误 " + error + "）。");
            }
            _mouseHook = NativeMethods.SetWindowsHookEx(NativeMethods.WhMouseLl, _mouseProc, module, 0);
            if (_mouseHook == IntPtr.Zero)
            {
                int error = Marshal.GetLastWin32Error();
                NativeMethods.UnhookWindowsHookEx(_keyboardHook);
                _keyboardHook = IntPtr.Zero;
                throw new InvalidOperationException("无法安装鼠标监听（错误 " + error + "）。");
            }
        }

        private void UninstallHooks()
        {
            if (_keyboardHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_keyboardHook);
                _keyboardHook = IntPtr.Zero;
            }
            if (_mouseHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(_mouseHook);
                _mouseHook = IntPtr.Zero;
            }
            if (_foregroundHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWinEvent(_foregroundHook);
                _foregroundHook = IntPtr.Zero;
            }
        }

        private void SubscribeSystemEvents()
        {
            _systemEventsSubscribed = true;
            SystemEvents.SessionSwitch += OnSystemSessionSwitch;
            SystemEvents.DisplaySettingsChanged += OnSystemDisplayChanged;
            SystemEvents.PowerModeChanged += OnSystemPowerModeChanged;
            SystemEvents.UserPreferenceChanged += OnSystemUserPreferenceChanged;
        }

        private void UnsubscribeSystemEvents()
        {
            if (!_systemEventsSubscribed) return;
            _systemEventsSubscribed = false;
            try { SystemEvents.SessionSwitch -= OnSystemSessionSwitch; } catch (Exception) { }
            try { SystemEvents.DisplaySettingsChanged -= OnSystemDisplayChanged; } catch (Exception) { }
            try { SystemEvents.PowerModeChanged -= OnSystemPowerModeChanged; } catch (Exception) { }
            try { SystemEvents.UserPreferenceChanged -= OnSystemUserPreferenceChanged; } catch (Exception) { }
        }

        private void OnSystemSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            SessionSwitchReason reason = e.Reason;
            Schedule(delegate
            {
                if (_shuttingDown) return;
                if (reason == SessionSwitchReason.SessionLock || reason == SessionSwitchReason.ConsoleDisconnect ||
                    reason == SessionSwitchReason.RemoteDisconnect || reason == SessionSwitchReason.SessionLogoff)
                {
                    _sessionLocked = true;
                    SystemInterrupt("会话已锁定或断开", false);
                }
                else if (reason == SessionSwitchReason.SessionUnlock)
                {
                    _sessionLocked = false;
                    Volatile.Write(ref _lastUserInputTimestamp, Stopwatch.GetTimestamp());
                }
            });
        }

        private void OnSystemDisplayChanged(object sender, EventArgs e)
        {
            Schedule(delegate { SystemInterrupt("显示设置已变化", true); });
        }

        private void OnSystemPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode != PowerModes.Suspend) return;
            Schedule(delegate { SystemInterrupt("系统即将休眠", true); });
        }

        private void OnSystemUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color) return;
            Schedule(delegate
            {
                if (_shuttingDown || Settings.Theme != ThemeMode.System) return;
                ThemeManager.SetMode(ThemeMode.System);
                ApplyThemeToUi();
            });
        }

        private uint GetWindowProcessId(IntPtr window)
        {
            uint pid;
            NativeMethods.GetWindowThreadProcessId(window, out pid);
            return pid;
        }

        private void OnForegroundChanged(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild,
            uint eventThread, uint eventTime)
        {
            if (hwnd == IntPtr.Zero) return;
            if (GetWindowProcessId(hwnd) == _ownPid) return;
            if (NativeMethods.IsWindowVisible(hwnd)) _lastExternalForeground = hwnd;
        }

        private MonitorContext GetPreferredMonitor()
        {
            try
            {
                if (_lastExternalForeground != IntPtr.Zero &&
                    NativeMethods.IsWindow(_lastExternalForeground) &&
                    NativeMethods.IsWindowVisible(_lastExternalForeground))
                {
                    return NativeMethods.GetMonitorFromWindow(_lastExternalForeground);
                }
            }
            catch (Exception) { }
            return NativeMethods.GetMonitorAtCursor();
        }

        private void RestoreExternalForeground()
        {
            try
            {
                if (_lastExternalForeground != IntPtr.Zero &&
                    NativeMethods.IsWindow(_lastExternalForeground) &&
                    NativeMethods.IsWindowVisible(_lastExternalForeground))
                {
                    NativeMethods.SetForegroundWindow(_lastExternalForeground);
                }
            }
            catch (Exception) { }
        }

        // ---------------------------------------------------------------------------------
        // Settings and theme
        // ---------------------------------------------------------------------------------
        public void MarkSettingsEdited()
        {
            _configDirty = true;
            _configDirtySince = Stopwatch.GetTimestamp();
            if (_mainForm != null && _mainForm.Visible) _mainForm.RefreshStateFromApp();
        }

        public void SaveConfigNow()
        {
            try
            {
                _config.Settings.Normalize();
                ConfigStore.Save(_config);
                _configDirty = false;
            }
            catch (Exception exception)
            {
                if (!_saveErrorShown)
                {
                    _saveErrorShown = true;
                    Schedule(delegate
                    {
                        MessageBox.Show(_mainForm, "无法保存设置：\n" + exception.Message +
                            "\n\n本次运行仍会继续使用当前设置。", "不眠鼠", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
            }
        }

        public void SettingsEdited(bool refreshAll)
        {
            _config.Settings.Normalize();
            if (!refreshAll)
            {
                MarkSettingsEdited();
                return;
            }
            ThemeManager.SetMode(_config.Settings.Theme);
            SaveConfigNow();
            ApplyThemeToUi();
            UpdateTrayState();
        }

        private void ApplyThemeToUi()
        {
            if (_mainForm != null && !_mainForm.IsDisposed)
            {
                _mainForm.RebuildForTheme();
                _mainForm.RefreshStateFromApp();
            }
            if (_quickPanel != null && !_quickPanel.IsDisposed) _quickPanel.ApplyThemeAndRefresh();
            if (_floatingBar != null && _floatingBar.Visible) _floatingBar.Invalidate();
        }

        public void OnGuardSettingChangedFromUi()
        {
            // Idle guard only becomes active while the main window is hidden, so toggling it here
            // only affects future behavior. Persist promptly.
            MarkSettingsEdited();
            UpdateTrayState();
        }

        public void ApplyProfileByIndex(int index)
        {
            if (index < 0 || index >= _config.Profiles.Count) return;
            AppSettings src = _config.Profiles[index].Settings;
            if (src == null) return;
            ApplySettingsObject(src);
        }

        public void ApplySettingsObject(AppSettings source)
        {
            if (source == null) return;
            _config.Settings.CopyFrom(source);
            _config.Settings.Normalize();
            ThemeManager.SetMode(_config.Settings.Theme);
            SaveConfigNow();
            Schedule(ApplyThemeToUi);
            UpdateTrayState();
        }

        // ---------------------------------------------------------------------------------
        // Mini capsule mode
        // ---------------------------------------------------------------------------------
        public void EnterCapsuleMode()
        {
            if (_shuttingDown || _state != AppState.Idle) return;
            _capsuleMode = true;
            if (_mainForm != null && _mainForm.Visible) _mainForm.Hide();
            RestoreExternalForeground();
            UpdateCapsuleVisibility();
            UpdateTrayState();
        }

        public void OpenMainFromCapsule()
        {
            if (_shuttingDown) return;
            if (_state != AppState.Idle) return;
            ShowMainIdle();
        }

        public void CapsuleMoved(int x, int y)
        {
            _config.Settings.CapsuleX = x;
            _config.Settings.CapsuleY = y;
            MarkSettingsEdited();
        }

        private string BuildCapsuleSummary()
        {
            AppSettings s = _config.Settings;
            string motion;
            if (s.Motion == MotionKind.Micro)
                motion = "微动 " + s.MicroRadiusDips + "px · " + s.MicroPeriodSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "s/圈";
            else
                motion = "大圈 " + s.RadiusDips + "px · " + s.PeriodSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "s/圈";
            string duration = s.DurationKind == DurationMode.Timed ? TimeText.Compact(s.DurationSeconds) : "不限时";
            string summary = motion + " · " + duration;
            if (s.CountdownSeconds > 0) summary += " · 准备 " + TimeText.Compact(s.CountdownSeconds);
            return summary;
        }

        private void UpdateCapsuleVisibility()
        {
            if (_miniCapsule == null || _miniCapsule.IsDisposed) return;
            bool show = _capsuleMode && !_shuttingDown && !_sessionLocked &&
                _state == AppState.Idle &&
                _mainForm != null && !_mainForm.Visible &&
                _quickPanel != null && !_quickPanel.Visible;
            if (!show)
            {
                _miniCapsule.HideCapsule();
                return;
            }
            string summary = BuildCapsuleSummary();
            if (_miniCapsule.Visible)
            {
                _miniCapsule.SetSummary(summary);
                return;
            }
            MonitorContext monitor;
            try { monitor = GetPreferredMonitor(); }
            catch (Exception) { monitor = NativeMethods.GetMonitorAtCursor(); }
            _miniCapsule.ShowLauncher(monitor, _config.Settings.BarPlacement,
                _config.Settings.CapsuleX, _config.Settings.CapsuleY, summary);
        }

        private void ShowCapsuleIdle()
        {
            if (_quickPanel != null) _quickPanel.HideForContinue();
            if (_floatingBar != null) _floatingBar.HideBar();
            if (_mainForm != null && _mainForm.Visible) _mainForm.Hide();
            UpdateCapsuleVisibility();
            UpdateTrayState();
        }

        // ---------------------------------------------------------------------------------
        // State changes and user actions
        // ---------------------------------------------------------------------------------
        public void StartManual()
        {
            if (_shuttingDown || _state != AppState.Idle) return;
            _idleStatusText = "";
            _idleDetailText = "";
            _runMode = RunMode.Manual;
            _adjustSource = RunMode.None;
            _accumulatedActiveSeconds = 0.0;
            _countdownTotal = _config.Settings.CountdownSeconds;
            _countdownClock = Stopwatch.StartNew();
            ResetTriggerRuntime();
            _state = AppState.Countdown;
            Volatile.Write(ref _lastUserInputTimestamp, Stopwatch.GetTimestamp());
            HideOurWindowsForRun();
            if (_config.Settings.FloatingBarVisible)
            {
                PrepareBarForRun();
                _floatingBar.ShowCountdown(_countdownTotal, _countdownTotal, _countdownTotal <= 0);
            }
            else _floatingBar.HideBar();
            UpdateTrayState();
        }

        private void HideOurWindowsForRun()
        {
            _keyCaptureSuspended = false;
            if (_quickPanel != null && _quickPanel.Visible) _quickPanel.HideForContinue();
            if (_mainForm != null && _mainForm.Visible) _mainForm.Hide();
            if (_miniCapsule != null) _miniCapsule.HideCapsule();
            RestoreExternalForeground();
        }

        private void PrepareBarForRun()
        {
            MonitorContext monitor;
            try { monitor = GetPreferredMonitor(); }
            catch (Exception) { monitor = NativeMethods.GetMonitorAtCursor(); }
            _floatingBar.Configure(monitor, _config.Settings.BarPlacement, _config.Settings.FloatingBarOpacity);
            _floatingBar.SetAdjustKeyLabel(AdjustKeyName);
        }

        private void OnUiTick(object sender, EventArgs e)
        {
            if (_shuttingDown) return;
            long now = Stopwatch.GetTimestamp();

            int failure = Interlocked.Exchange(ref _engineFailureReason, 0);
            if (failure != 0 && _state == AppState.Running)
            {
                if (_runMode == RunMode.Manual && _exitLatched)
                {
                    // A mouse-move trigger already scheduled the graceful exit; ignore
                    // the engine's deviation report caused by the same movement.
                }
                else if (_runMode == RunMode.Guard && failure == EngineFailureCursorMismatch)
                {
                    StopGuardActivityFromUser();
                }
                else
                {
                    HandleEngineFailure(failure);
                    return;
                }
            }

            if (_state == AppState.Countdown)
            {
                double remaining = _countdownTotal - _countdownClock.Elapsed.TotalSeconds;
                bool waiting = false;
                if (remaining <= 0.0)
                {
                    bool recentMouse = (now - Volatile.Read(ref _lastUserInputTimestamp)) <
                        (Stopwatch.Frequency * 300L / 1000L);
                    bool inputDown = NativeMethods.IsAnyKeyOrMouseButtonDown();
                    if (recentMouse || inputDown)
                    {
                        waiting = true;
                        remaining = 0.0;
                    }
                    else
                    {
                        ActivateManualEngine();
                        if (_state == AppState.Running) return;
                    }
                }
                UpdateCountdownBar(Math.Max(0.0, remaining), waiting);
            }
            else if (_state == AppState.Running)
            {
                if (_runMode == RunMode.Manual) TickManualRunning(now);
                else if (_runMode == RunMode.Guard) TickGuardRunning();
            }

            if (_state == AppState.Idle) CheckIdleGuard(now);

            if (_configDirty && now - _configDirtySince > Stopwatch.Frequency * 350L / 1000L)
            {
                SaveConfigNow();
            }
            UpdateCapsuleVisibility();
        }

        private void UpdateCountdownBar(double remaining, bool waiting)
        {
            if (_config.Settings.FloatingBarVisible && _floatingBar != null)
            {
                _floatingBar.ShowCountdown(remaining, _countdownTotal, waiting);
            }
        }

        private void TickManualRunning(long now)
        {
            double delta = (now - _lastActiveTick) / (double)Stopwatch.Frequency;
            if (delta > 0) _accumulatedActiveSeconds += delta;
            _lastActiveTick = now;

            if (_config.Settings.FloatingBarVisible && _floatingBar != null)
            {
                double remaining = _config.Settings.DurationKind == DurationMode.Timed
                    ? Math.Max(0.0, _config.Settings.DurationSeconds - _accumulatedActiveSeconds)
                    : 0.0;
                double heading = _plan == null ? 0.0 : _plan.AngleAt(_engineClock.Elapsed.TotalSeconds);
                _floatingBar.ShowRunning(_config.Settings.IsTimed, remaining, heading,
                    _plan == null ? 1 : _plan.DirectionSign, BuildBarHint());
            }
            CheckPendingHold(now);
            if (_state == AppState.Running && _runMode == RunMode.Manual &&
                _config.Settings.DurationKind == DurationMode.Timed &&
                _accumulatedActiveSeconds >= _config.Settings.DurationSeconds)
            {
                CompleteManualRun("设定的时长已经完成", true);
            }
        }

        private string BuildBarHint()
        {
            string stop = _config.Settings.StopHotkey == null ? "Ctrl+Alt+Q" : _config.Settings.StopHotkey.ToString();
            return "按 " + AdjustKeyName + " 调整 · " + stop + " 停止";
        }

        private void TickGuardRunning()
        {
            if (_floatingBar == null || _plan == null) return;
            if (_config.Settings.FloatingBarVisible)
            {
                double heading = _plan.AngleAt(_engineClock.Elapsed.TotalSeconds);
                _floatingBar.ShowGuard(heading, _plan.DirectionSign, "鼠标或键盘一动就暂停 · 按 " + AdjustKeyName + " 调整");
            }
        }

        private void ActivateManualEngine()
        {
            OrbitPlan plan;
            MonitorContext monitor;
            if (!TryCreatePlan(out plan, out monitor))
            {
                _state = AppState.Idle;
                _runMode = RunMode.None;
                _floatingBar.HideBar();
                _idleStatusText = "无法开始：读取不到鼠标或显示器状态";
                _idleDetailText = "";
                ShowMainIdle();
                return;
            }
            _plan = plan;
            _state = AppState.Running;
            _runMode = RunMode.Manual;
            ResetTriggerRuntime();
            _lastActiveTick = Stopwatch.GetTimestamp();
            StartEngine(plan);
            UpdateTrayState();
        }

        private bool TryCreatePlan(out OrbitPlan plan, out MonitorContext monitor)
        {
            plan = null;
            monitor = null;
            try
            {
                NativePoint cursor;
                if (!NativeMethods.GetCursorPos(out cursor)) return false;
                monitor = NativeMethods.GetMonitorAtPoint(new Point(cursor.X, cursor.Y));
                AppSettings s = _config.Settings;
                plan = OrbitPlan.Create(new Point(cursor.X, cursor.Y), monitor.WorkArea,
                    s.ActiveRadiusDips, s.ActivePeriodSeconds, s.Clockwise, monitor.Dpi);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void EnterAdjustment(bool showMain)
        {
            if (_state != AppState.Running && _state != AppState.Countdown) return;
            RunMode source = _runMode == RunMode.Guard ? RunMode.Guard : RunMode.Manual;
            if (showMain) _capsuleMode = false;
            if (_state == AppState.Running && _runMode == RunMode.Manual)
            {
                double delta = (Stopwatch.GetTimestamp() - _lastActiveTick) / (double)Stopwatch.Frequency;
                if (delta > 0) _accumulatedActiveSeconds += delta;
            }
            StopEngine();
            _adjustSource = source;
            _runMode = source;
            _state = AppState.Adjusting;
            ResetTriggerRuntime();
            if (_floatingBar != null) _floatingBar.HideBar();
            if (showMain)
            {
                if (_quickPanel != null) _quickPanel.HideForContinue();
                _mainForm.ReloadFromSettings();
                PresentMainForm();
            }
            else
            {
                _quickPanel.RefreshFromSettings();
                _quickPanel.ShowForAdjust();
            }
            UpdateTrayState();
        }

        public void ResumeFromAdjustment()
        {
            if (_shuttingDown || _state != AppState.Adjusting) return;
            RunMode source = _adjustSource;
            if (source == RunMode.Guard)
            {
                if (!_config.Settings.IdleGuardEnabled)
                {
                    _state = AppState.Idle;
                    _runMode = RunMode.None;
                    _adjustSource = RunMode.None;
                    ShowMainIdle();
                    return;
                }
                _state = AppState.Idle;
                _runMode = RunMode.None;
                _adjustSource = RunMode.None;
                if (_quickPanel != null) _quickPanel.HideForContinue();
                if (_mainForm != null && _mainForm.Visible) _mainForm.Hide();
                HideOurWindowsForRun();
                _floatingBar.HideBar();
                Volatile.Write(ref _lastUserInputTimestamp, Stopwatch.GetTimestamp());
                UpdateTrayState();
                return;
            }

            _runMode = RunMode.Manual;
            _adjustSource = RunMode.None;
            _countdownTotal = _config.Settings.CountdownSeconds;
            _countdownClock = Stopwatch.StartNew();
            ResetTriggerRuntime();
            _state = AppState.Countdown;
            Volatile.Write(ref _lastUserInputTimestamp, Stopwatch.GetTimestamp());
            HideOurWindowsForRun();
            if (_config.Settings.FloatingBarVisible)
            {
                PrepareBarForRun();
                _floatingBar.ShowCountdown(_countdownTotal, _countdownTotal, _countdownTotal <= 0);
            }
            else _floatingBar.HideBar();
            UpdateTrayState();
        }

        public void StopFromAdjustment()
        {
            if (_shuttingDown || _state != AppState.Adjusting) return;
            RunMode source = _adjustSource;
            StopEngine();
            _state = AppState.Idle;
            _runMode = RunMode.None;
            _adjustSource = RunMode.None;
            if (_quickPanel != null) _quickPanel.HideForContinue();
            _floatingBar.HideBar();
            if (source == RunMode.Guard)
            {
                _config.Settings.IdleGuardEnabled = false;
                _configDirty = true;
                _configDirtySince = Stopwatch.GetTimestamp();
                _idleStatusText = "已停止值守";
                _idleDetailText = "";
            }
            else
            {
                _idleStatusText = "已停止：手动停止";
                _idleDetailText = "";
            }
            ResetTriggerRuntime();
            if (source == RunMode.Manual && _capsuleMode) ShowCapsuleIdle();
            else ShowMainIdle();
            SaveConfigNow();
        }

        public void ShowMainFromAdjustment()
        {
            if (_shuttingDown || _state != AppState.Adjusting) return;
            _capsuleMode = false;
            if (_quickPanel != null) _quickPanel.HideForContinue();
            _mainForm.ReloadFromSettings();
            PresentMainForm();
            UpdateTrayState();
        }

        private void PresentMainForm()
        {
            if (_mainForm == null || _mainForm.IsDisposed) return;
            if (_mainForm.WindowState == FormWindowState.Minimized)
                _mainForm.WindowState = FormWindowState.Normal;
            if (!_mainForm.Visible) _mainForm.Show();
            _mainForm.Activate();
            _mainForm.BringToFront();
        }

        public void HideMainToTrayAndArmGuard()
        {
            if (_shuttingDown) return;
            _keyCaptureSuspended = false;
            if (_mainForm != null && _mainForm.Visible) _mainForm.Hide();
            RestoreExternalForeground();
            UpdateTrayState();
        }

        private void ShowMainIdle()
        {
            if (_shuttingDown) return;
            _capsuleMode = false;
            if (_miniCapsule != null) _miniCapsule.HideCapsule();
            if (_quickPanel != null) _quickPanel.HideForContinue();
            if (_floatingBar != null) _floatingBar.HideBar();
            _mainForm.ReloadFromSettings();
            PresentMainForm();
            UpdateTrayState();
        }

        public void EmergencyStop()
        {
            if (_shuttingDown) return;
            bool changed = false;
            if (_state != AppState.Idle) { changed = true; }
            StopEngine();
            _state = AppState.Idle;
            _runMode = RunMode.None;
            _adjustSource = RunMode.None;
            _floatingBar.HideBar();
            if (_quickPanel != null) _quickPanel.HideForContinue();
            ResetTriggerRuntime();
            if (_config.Settings.IdleGuardEnabled)
            {
                _config.Settings.IdleGuardEnabled = false;
                _configDirty = true;
                _configDirtySince = Stopwatch.GetTimestamp();
                changed = true;
            }
            if (changed)
            {
                _idleStatusText = "已停止（紧急停止）";
                _idleDetailText = "";
                SaveConfigNow();
            }
            ShowMainIdle();
        }

        private void CompleteManualRun(string reason, bool timed)
        {
            if (_state != AppState.Running || _runMode != RunMode.Manual) return;
            if (timed && _config.Settings.CompletionSound)
            {
                try { System.Media.SystemSounds.Asterisk.Play(); }
                catch (Exception) { }
            }
            StopEngine();
            _state = AppState.Idle;
            _runMode = RunMode.None;
            _adjustSource = RunMode.None;
            _floatingBar.HideBar();
            ResetTriggerRuntime();
            if (_config.Settings.StopAction == AfterStopAction.StopAndExit)
            {
                SaveConfigNow();
                Shutdown();
                return;
            }
            _idleStatusText = timed ? "已停止：设定的时长已完成" : "已停止：" + reason;
            _idleDetailText = "";
            if (_capsuleMode) ShowCapsuleIdle();
            else ShowMainIdle();
        }

        private void HandleEngineFailure(int failure)
        {
            string message;
            if (failure == EngineFailureInputBlocked)
                message = "系统阻止了自动移动鼠标（可能前台窗口以管理员身份运行，或系统已锁定）。";
            else if (failure == EngineFailureCursorMismatch)
                message = "鼠标指针没有按计划移动，可能被其他窗口限制或意外改动。";
            else
                message = "转圈引擎遇到异常。";
            StopEngine();
            _state = AppState.Idle;
            _runMode = RunMode.None;
            _adjustSource = RunMode.None;
            _floatingBar.HideBar();
            ResetTriggerRuntime();
            if (_config.Settings.IdleGuardEnabled)
            {
                _config.Settings.IdleGuardEnabled = false;
                _configDirty = true;
                _configDirtySince = Stopwatch.GetTimestamp();
                SaveConfigNow();
            }
            _idleStatusText = "已安全停止";
            _idleDetailText = message;
            ShowMainIdle();
        }

        private void SystemInterrupt(string reason, bool showMain)
        {
            if (_shuttingDown) return;
            bool active = _state != AppState.Idle;
            StopEngine();
            _state = AppState.Idle;
            _runMode = RunMode.None;
            _adjustSource = RunMode.None;
            _floatingBar.HideBar();
            if (_quickPanel != null) _quickPanel.HideForContinue();
            ResetTriggerRuntime();
            Volatile.Write(ref _lastUserInputTimestamp, Stopwatch.GetTimestamp());
            if (active)
            {
                _idleStatusText = "已停止";
                _idleDetailText = reason;
                if (showMain && !_sessionLocked) ShowMainIdle();
            }
            UpdateTrayState();
        }

        // ---------------------------------------------------------------------------------
        // Idle guard
        // ---------------------------------------------------------------------------------
        private void CheckIdleGuard(long now)
        {
            if (_shuttingDown || _sessionLocked) return;
            if (!_config.Settings.IdleGuardEnabled) return;
            if (_state != AppState.Idle) return;
            if (_mainForm.Visible || _quickPanel.Visible) return;
            if (_config.Settings.Motion == MotionKind.Micro) { /* allowed */ }
            long elapsed = now - Volatile.Read(ref _lastUserInputTimestamp);
            if (elapsed < Stopwatch.Frequency * (long)_config.Settings.IdleStartSeconds) return;
            StartGuardActivity();
        }

        private void StartGuardActivity()
        {
            OrbitPlan plan;
            MonitorContext monitor;
            if (!TryCreatePlan(out plan, out monitor))
            {
                return;
            }
            _plan = plan;
            _state = AppState.Running;
            _runMode = RunMode.Guard;
            _adjustSource = RunMode.None;
            ResetTriggerRuntime();
            StartEngine(plan);
            if (_config.Settings.FloatingBarVisible)
            {
                PrepareBarForRun();
                _floatingBar.ShowGuard(plan.AngleAt(0.0), plan.DirectionSign, "鼠标或键盘一动就暂停 · 按 " + AdjustKeyName + " 调整");
            }
            else _floatingBar.HideBar();
            UpdateTrayState();
        }

        private void ScheduleGuardPause()
        {
            if (Interlocked.Exchange(ref _guardInterruptScheduled, 1) != 0) return;
            Schedule(delegate
            {
                Interlocked.Exchange(ref _guardInterruptScheduled, 0);
                if (_state == AppState.Running && _runMode == RunMode.Guard) StopGuardActivityFromUser();
            });
        }

        private void StopGuardActivityFromUser()
        {
            if (_state != AppState.Running || _runMode != RunMode.Guard) return;
            StopEngine();
            _state = AppState.Idle;
            _runMode = RunMode.None;
            _adjustSource = RunMode.None;
            _floatingBar.HideBar();
            ResetTriggerRuntime();
            UpdateTrayState();
        }

        // ---------------------------------------------------------------------------------
        // Engine
        // ---------------------------------------------------------------------------------
        private void StartEngine(OrbitPlan plan)
        {
            _engineRunning = true;
            _engineAllowUserInterference = _runMode == RunMode.Manual;
            _engineClock = Stopwatch.StartNew();
            OrbitPoint initial = plan.PositionAt(0.0);
            _lastTargetX = (int)Math.Round(initial.X);
            _lastTargetY = (int)Math.Round(initial.Y);
            _moveAnchor.X = _lastTargetX;
            _moveAnchor.Y = _lastTargetY;
            _moveAnchorValid = true;
            _manualMoveAccum = 0.0;
            _lastManualMoveTime = 0;
            Interlocked.Exchange(ref _engineFailureReason, 0);
            _engineThread = new Thread(EngineThreadProc);
            _engineThread.IsBackground = true;
            _engineThread.Name = "WakeMouse.Engine";
            _engineThread.Priority = ThreadPriority.AboveNormal;
            _engineThread.Start(plan);
        }

        private void StopEngine()
        {
            _engineRunning = false;
            Thread thread = _engineThread;
            if (thread != null && thread.IsAlive && thread != Thread.CurrentThread)
            {
                try { thread.Join(900); }
                catch (Exception) { }
            }
            _engineThread = null;
        }

        private void EngineThreadProc(object state)
        {
            OrbitPlan plan = (OrbitPlan)state;
            Stopwatch clock = _engineClock;
            int vLeft, vTop, vWidth, vHeight;
            if (!NativeMethods.GetVirtualDesktop(out vLeft, out vTop, out vWidth, out vHeight))
            {
                SetEngineFailure(EngineFailureInputBlocked);
                return;
            }
            NativeMethods.BeginMillisecondTimer();
            try
            {
                long frequency = Stopwatch.Frequency;
                long frameTicks = Math.Max(1L, (long)Math.Round(frequency / (double)EngineFrameRate));
                long engineStart = Stopwatch.GetTimestamp();
                long nextFrame = engineStart;
                int deviationFrames = 0;
                while (_engineRunning)
                {
                    NativePoint actual;
                    if (!NativeMethods.GetCursorPos(out actual))
                    {
                        SetEngineFailure(EngineFailureException);
                        break;
                    }
                    int expectX = Volatile.Read(ref _lastTargetX);
                    int expectY = Volatile.Read(ref _lastTargetY);
                    double errorX = actual.X - expectX;
                    double errorY = actual.Y - expectY;
                    if (errorX * errorX + errorY * errorY > CursorDeviationThreshold * CursorDeviationThreshold)
                    {
                        deviationFrames++;
                        if (deviationFrames >= CursorDeviationFrames)
                        {
                            if (_engineAllowUserInterference && IsRecentUserInput())
                            {
                                // The user moved the pointer while a manual run is active.
                                // Whether this ends the run is decided only by the configured
                                // exit rules; when "mouse movement exit" is disabled it must
                                // keep running. Adopt the real pointer as the next reference
                                // and try to rejoin the planned orbit instead of stopping.
                                Volatile.Write(ref _lastTargetX, actual.X);
                                Volatile.Write(ref _lastTargetY, actual.Y);
                                deviationFrames = 0;
                            }
                            else
                            {
                                SetEngineFailure(EngineFailureCursorMismatch);
                                break;
                            }
                        }
                    }
                    else deviationFrames = 0;

                    double elapsed = (Stopwatch.GetTimestamp() - engineStart) / (double)frequency;
                    OrbitPoint target = plan.PositionAt(elapsed);
                    int targetX = (int)Math.Round(target.X);
                    int targetY = (int)Math.Round(target.Y);
                    if (targetX < vLeft) targetX = vLeft;
                    if (targetY < vTop) targetY = vTop;
                    if (targetX > vLeft + vWidth - 1) targetX = vLeft + vWidth - 1;
                    if (targetY > vTop + vHeight - 1) targetY = vTop + vHeight - 1;
                    int errorCode;
                    if (!NativeMethods.SendAbsoluteMouseMove(targetX, targetY, vLeft, vTop, vWidth, vHeight, out errorCode))
                    {
                        SetEngineFailure(EngineFailureInputBlocked);
                        break;
                    }
                    Volatile.Write(ref _lastTargetX, targetX);
                    Volatile.Write(ref _lastTargetY, targetY);

                    nextFrame += frameTicks;
                    long now = Stopwatch.GetTimestamp();
                    if (nextFrame <= now)
                    {
                        long behind = now - nextFrame;
                        long skip = behind / frameTicks + 1;
                        nextFrame += skip * frameTicks;
                    }
                    else
                    {
                        while (_engineRunning)
                        {
                            long remaining = nextFrame - Stopwatch.GetTimestamp();
                            if (remaining <= 0) break;
                            double remainingMs = remaining * 1000.0 / Stopwatch.Frequency;
                            if (remainingMs > 1.25) Thread.Sleep(1);
                            else Thread.SpinWait(24);
                        }
                    }
                }
            }
            catch (Exception)
            {
                SetEngineFailure(EngineFailureException);
            }
            finally
            {
                NativeMethods.EndMillisecondTimer();
            }
        }

        private void SetEngineFailure(int reason)
        {
            Interlocked.CompareExchange(ref _engineFailureReason, reason, 0);
        }

        private bool IsRecentUserInput()
        {
            long lastInput = Volatile.Read(ref _lastUserInputTimestamp);
            return (Stopwatch.GetTimestamp() - lastInput) <= Stopwatch.Frequency * 600L / 1000L;
        }

        // ---------------------------------------------------------------------------------
        // Low-level hooks
        // ---------------------------------------------------------------------------------
        private IntPtr MouseHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    LowLevelMouseHookData data = (LowLevelMouseHookData)Marshal.PtrToStructure(
                        lParam, typeof(LowLevelMouseHookData));
                    int message = wParam.ToInt32();
                    bool isOwnMove = message == NativeMethods.WmMouseMove &&
                        data.ExtraInfo == NativeMethods.InjectionCookie;
                    if (message == NativeMethods.WmMouseMove)
                    {
                        if (isOwnMove)
                        {
                            // Advance the motion anchor with our own cursor jumps. This lets the
                            // following manual-move accumulator measure only the user's own delta.
                            _moveAnchor = data.Point;
                            _moveAnchorValid = true;
                        }
                        else
                        {
                            Volatile.Write(ref _lastUserInputTimestamp, Stopwatch.GetTimestamp());
                            if (_state == AppState.Running && _runMode == RunMode.Manual)
                            {
                                HandleManualMouseMove(data.Point);
                            }
                            else
                            {
                                _moveAnchor = data.Point;
                                _moveAnchorValid = true;
                                if (_state == AppState.Running && _runMode == RunMode.Guard)
                                    ScheduleGuardPause();
                            }
                        }
                    }
                    else if (!isOwnMove && message >= NativeMethods.WmLeftButtonDown &&
                             message <= NativeMethods.WmMouseHorizontalWheel)
                    {
                        Volatile.Write(ref _lastUserInputTimestamp, Stopwatch.GetTimestamp());
                        if (_state == AppState.Running && _runMode == RunMode.Guard)
                        {
                            ScheduleGuardPause();
                        }
                        else if (_state == AppState.Running && _runMode == RunMode.Manual)
                        {
                            HandleManualMouseButton(message, data.MouseData);
                        }
                    }
                }
                catch (Exception)
                {
                    SetEngineFailure(EngineFailureException);
                }
            }
            return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        private IntPtr KeyboardHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    LowLevelKeyboardHookData data = (LowLevelKeyboardHookData)Marshal.PtrToStructure(
                        lParam, typeof(LowLevelKeyboardHookData));
                    int message = wParam.ToInt32();
                    int vk = (int)data.VirtualKey;
                    bool down = message == WmKeyDown || message == WmSysKeyDown;
                    bool up = message == WmKeyUp || message == WmSysKeyUp;
                    if (!down && !up) return NativeMethods.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
                    Volatile.Write(ref _lastUserInputTimestamp, Stopwatch.GetTimestamp());
                    if (_keyCaptureSuspended)
                    {
                        // The main console is recording a new exit key or hotkey. Let the
                        // key through so Windows Forms can read it in OnKeyDown.
                        return NativeMethods.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
                    }
                    if (down)
                    {
                        if (_swallowedKeys.Contains(vk)) return (IntPtr)1;
                        bool isNew = _keysDown.Add(vk);
                        if (isNew && TryHandleHotkey(vk))
                        {
                            _swallowedKeys.Add(vk);
                            return (IntPtr)1;
                        }
                        if (_swallowedKeys.Contains(vk)) return (IntPtr)1;
                        if (_state == AppState.Running && _runMode == RunMode.Guard)
                        {
                            ScheduleGuardPause();
                        }
                        else if (isNew && _state == AppState.Running && _runMode == RunMode.Manual)
                        {
                            HandleManualKeyboardDown(vk);
                        }
                    }
                    else
                    {
                        _keysDown.Remove(vk);
                        if (_swallowedKeys.Remove(vk)) return (IntPtr)1;
                        if (_state == AppState.Running && _runMode == RunMode.Manual)
                            HandleManualKeyUp(vk);
                    }
                }
                catch (Exception)
                {
                    SetEngineFailure(EngineFailureException);
                }
            }
            return NativeMethods.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
        }

        private bool TryHandleHotkey(int vk)
        {
            AppSettings s = _config.Settings;
            KeyModifiers modifiers = CurrentModifiers();
            if (s.StopHotkey != null && s.StopHotkey.KeyCode == vk && s.StopHotkey.Modifiers == modifiers)
            {
                Schedule(EmergencyStop);
                return true;
            }
            if (s.AdjustHotkey != null && s.AdjustHotkey.KeyCode == vk && s.AdjustHotkey.Modifiers == modifiers)
            {
                Schedule(HandleAdjustHotkey);
                return true;
            }
            return false;
        }

        private void HandleAdjustHotkey()
        {
            if (_shuttingDown) return;
            if (_state == AppState.Running || _state == AppState.Countdown)
            {
                EnterAdjustment(false);
            }
            else if (_state == AppState.Adjusting)
            {
                ResumeFromAdjustment();
            }
            else
            {
                ShowMainIdle();
            }
        }

        private KeyModifiers CurrentModifiers()
        {
            KeyModifiers result = KeyModifiers.None;
            if (NativeMethods.IsKeyDown(NativeMethods.VkControl) || NativeMethods.IsKeyDown(0xA2) || NativeMethods.IsKeyDown(0xA3))
                result |= KeyModifiers.Control;
            if (NativeMethods.IsKeyDown(NativeMethods.VkMenu) || NativeMethods.IsKeyDown(0xA4) || NativeMethods.IsKeyDown(0xA5))
                result |= KeyModifiers.Alt;
            if (NativeMethods.IsKeyDown(NativeMethods.VkShift) || NativeMethods.IsKeyDown(0xA0) || NativeMethods.IsKeyDown(0xA1))
                result |= KeyModifiers.Shift;
            return result;
        }

        private KeyModifiers ModifierFlagForVirtualKey(int vk)
        {
            switch (vk)
            {
                case 0xA0:
                case 0xA1:
                case 0x10: return KeyModifiers.Shift;
                case 0xA2:
                case 0xA3:
                case 0x11: return KeyModifiers.Control;
                case 0xA4:
                case 0xA5:
                case 0x12: return KeyModifiers.Alt;
                default: return KeyModifiers.None;
            }
        }

        private bool IsReservedModifierKey(int vk)
        {
            KeyModifiers flag = ModifierFlagForVirtualKey(vk);
            if (flag == KeyModifiers.None) return false;
            AppSettings s = _config.Settings;
            if (s.AdjustHotkey != null && (s.AdjustHotkey.Modifiers & flag) != 0) return true;
            if (s.StopHotkey != null && (s.StopHotkey.Modifiers & flag) != 0) return true;
            return false;
        }

        private void ResetTriggerRuntime()
        {
            _exitLatched = false;
            _pendingHoldId = null;
            _lastPressId = null;
            _manualMoveAccum = 0.0;
            _lastManualMoveTime = 0;
            Interlocked.Exchange(ref _guardInterruptScheduled, 0);
        }

        private static double Distance(NativePoint a, NativePoint b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        private void HandleManualMouseMove(NativePoint point)
        {
            if (_exitLatched || !_config.Settings.MouseMoveExitEnabled) return;
            long now = Stopwatch.GetTimestamp();
            if (_lastManualMoveTime == 0 || now - _lastManualMoveTime > Stopwatch.Frequency * 300L / 1000L)
                _manualMoveAccum = 0.0;
            if (_moveAnchorValid) _manualMoveAccum += Distance(point, _moveAnchor);
            _moveAnchor = point;
            _moveAnchorValid = true;
            _lastManualMoveTime = now;
            if (_manualMoveAccum >= _config.Settings.MouseMoveThresholdPx)
            {
                _exitLatched = true;
                Schedule(delegate { CompleteManualRun("检测到人工移动鼠标", false); });
            }
        }

        private void HandleManualMouseButton(int message, uint mouseData)
        {
            if (_exitLatched) return;
            bool isDown = message == NativeMethods.WmLeftButtonDown ||
                message == NativeMethods.WmRightButtonDown ||
                message == NativeMethods.WmMiddleButtonDown ||
                message == NativeMethods.WmXButtonDown;
            bool isUp = message == NativeMethods.WmLeftButtonUp ||
                message == NativeMethods.WmRightButtonUp ||
                message == NativeMethods.WmMiddleButtonUp ||
                message == NativeMethods.WmXButtonUp;
            MouseButtonFlags flag = MouseButtonFlags.None;
            int vk = 0;
            bool isWheel = false;
            string display = "";
            switch (message)
            {
                case NativeMethods.WmLeftButtonDown:
                case NativeMethods.WmLeftButtonUp:
                    flag = MouseButtonFlags.Left; vk = NativeMethods.VkLButton; display = "鼠标左键"; break;
                case NativeMethods.WmRightButtonDown:
                case NativeMethods.WmRightButtonUp:
                    flag = MouseButtonFlags.Right; vk = NativeMethods.VkRButton; display = "鼠标右键"; break;
                case NativeMethods.WmMiddleButtonDown:
                case NativeMethods.WmMiddleButtonUp:
                    flag = MouseButtonFlags.Middle; vk = NativeMethods.VkMButton; display = "鼠标中键"; break;
                case NativeMethods.WmXButtonDown:
                case NativeMethods.WmXButtonUp:
                    {
                        int high = (int)((mouseData >> 16) & 0xFFFF);
                        if (high == 1) { flag = MouseButtonFlags.X1; vk = NativeMethods.VkXButton1; display = "鼠标侧键1"; }
                        else { flag = MouseButtonFlags.X2; vk = NativeMethods.VkXButton2; display = "鼠标侧键2"; }
                        break;
                    }
                case NativeMethods.WmMouseWheel:
                    {
                        short delta = unchecked((short)((mouseData >> 16) & 0xFFFF));
                        if (delta == 0) return;
                        flag = delta > 0 ? MouseButtonFlags.WheelUp : MouseButtonFlags.WheelDown;
                        display = delta > 0 ? "滚轮向上" : "滚轮向下";
                        isWheel = true;
                        isDown = true; isUp = false;
                        break;
                    }
                default:
                    return;
            }
            if (isUp)
            {
                ClearPendingHold(vk, true);
                return;
            }
            if (!isDown) return;
            if (!IsMouseExitEnabled(flag)) return;
            string id = "M:" + (int)flag + (isWheel ? ":W" : "");
            QueueOrFireTrigger(id, vk, true, isWheel, display);
        }

        private bool IsMouseExitEnabled(MouseButtonFlags flag)
        {
            AppSettings s = _config.Settings;
            if (s.MouseButtonsRule == MouseButtonsMode.Off) return false;
            if (s.MouseButtonsRule == MouseButtonsMode.Any) return true;
            return (s.MouseButtons & flag) != 0;
        }

        private void HandleManualKeyboardDown(int vk)
        {
            if (_exitLatched) return;
            AppSettings s = _config.Settings;
            if (s.KeyboardRule == KeyboardExitMode.Off) return;
            KeyModifiers modifiers = CurrentModifiers();
            if (s.KeyboardRule == KeyboardExitMode.Any)
            {
                if (!s.AnyKeyIncludeModifiers && KeyText.IsModifierVirtualKey(vk)) return;
                if (IsReservedModifierKey(vk)) return;
                QueueOrFireTrigger("K:" + vk, vk, false, false, "按下 " + KeyText.Describe(vk));
                return;
            }
            if (s.KeyboardRule == KeyboardExitMode.Specific)
            {
                for (int i = 0; i < s.KeyExits.Count; i++)
                {
                    KeyBinding binding = s.KeyExits[i];
                    if (binding.KeyCode == vk && binding.Modifiers == modifiers)
                    {
                        if (IsReservedModifierKey(vk)) return;
                        QueueOrFireTrigger("K:" + vk + ":" + (int)modifiers, vk, false, false,
                            "按下 " + binding.ToString());
                        return;
                    }
                }
            }
        }

        private void HandleManualKeyUp(int vk)
        {
            ClearPendingHold(vk, false);
        }

        private void ClearPendingHold(int vk, bool isMouse)
        {
            if (string.IsNullOrEmpty(_pendingHoldId)) return;
            if (_pendingHoldIsMouse == isMouse && _pendingHoldVk == vk) _pendingHoldId = null;
        }

        private bool IsTriggerStillHeld()
        {
            return NativeMethods.IsKeyDown(_pendingHoldVk);
        }

        private void QueueOrFireTrigger(string id, int vk, bool isMouse, bool isWheel, string display)
        {
            if (_exitLatched) return;
            ConfirmMode mode = _config.Settings.Confirm;
            if (isWheel || mode == ConfirmMode.Immediate)
            {
                FireExitTrigger(display);
                return;
            }
            long now = Stopwatch.GetTimestamp();
            if (mode == ConfirmMode.Hold)
            {
                _pendingHoldId = id;
                _pendingHoldDisplay = display;
                _pendingHoldVk = vk;
                _pendingHoldIsMouse = isMouse;
                _pendingHoldStart = now;
                return;
            }
            // Double press
            if (_lastPressId == id && now - _lastPressTime <= Stopwatch.Frequency * DoublePressWindowMs / 1000)
            {
                _lastPressId = null;
                FireExitTrigger(display);
            }
            else
            {
                _lastPressId = id;
                _lastPressTime = now;
            }
        }

        private void CheckPendingHold(long now)
        {
            if (string.IsNullOrEmpty(_pendingHoldId)) return;
            if (!IsTriggerStillHeld())
            {
                _pendingHoldId = null;
                return;
            }
            if (now - _pendingHoldStart >= Stopwatch.Frequency * HoldThresholdMs / 1000)
            {
                string display = _pendingHoldDisplay;
                _pendingHoldId = null;
                FireExitTrigger(display);
            }
        }

        private void FireExitTrigger(string display)
        {
            if (_exitLatched || _state != AppState.Running || _runMode != RunMode.Manual) return;
            _exitLatched = true;
            CompleteManualRun(display, false);
        }

        // ---------------------------------------------------------------------------------
        // Main window lifecycle & tray actions
        // ---------------------------------------------------------------------------------
        public bool HandleMainClosing(FormClosingEventArgs e, bool allowCloseForShutdown)
        {
            if (allowCloseForShutdown || _shuttingDown) return false;
            if (_state == AppState.Adjusting)
            {
                e.Cancel = true;
                Schedule(ResumeFromAdjustment);
                return true;
            }
            if (_state == AppState.Idle && _config.Settings.IdleGuardEnabled)
            {
                e.Cancel = true;
                Schedule(delegate { HideMainToTrayAndArmGuard(); });
                return true;
            }
            if (_state != AppState.Idle)
            {
                e.Cancel = true;
                Schedule(delegate { EnterAdjustment(true); });
                return true;
            }
            return false;
        }

        public void OnMainFormClosed()
        {
            if (!_shuttingDown) Shutdown();
        }

        private void OpenMainFromTray()
        {
            if (_shuttingDown) return;
            if (_state == AppState.Running || _state == AppState.Countdown) EnterAdjustment(true);
            else if (_state == AppState.Adjusting)
            {
                ShowMainFromAdjustment();
            }
            else ShowMainIdle();
        }

        public void UpdateTrayState()
        {
            if (_tray == null) return;
            string text;
            if (_state == AppState.Countdown) text = "不眠鼠 · 准备中";
            else if (_state == AppState.Adjusting) text = "不眠鼠 · 已暂停（调整中）";
            else if (_state == AppState.Running && _runMode == RunMode.Guard) text = "不眠鼠 · 空闲值守中";
            else if (_state == AppState.Running) text = "不眠鼠 · 正在转圈";
            else if (_config.Settings.IdleGuardEnabled && !_mainForm.Visible) text = "不眠鼠 · 值守待命";
            else if (_capsuleMode) text = "不眠鼠 · 快捷胶囊";
            else text = "不眠鼠 · 待机";
            if (text.Length > 63) text = text.Substring(0, 63);
            _tray.Text = text;
            UpdateTrayMenuState();
        }

        private void UpdateTrayMenuState()
        {
            if (_trayOpenItem == null) return;
            bool active = _state != AppState.Idle;
            _trayOpenItem.Text = active ? "打开主界面 / 调整" : "打开主界面";
            _trayCapsuleItem.Enabled = _state == AppState.Idle && !_capsuleMode;
            _trayStartItem.Enabled = _state == AppState.Idle;
            _trayStopItem.Enabled = active || _config.Settings.IdleGuardEnabled;
        }

        // ---------------------------------------------------------------------------------
        // Shutdown & disposal
        // ---------------------------------------------------------------------------------
        public void Shutdown()
        {
            if (_shuttingDown) return;
            _shuttingDown = true;
            try { SaveConfigNow(); } catch (Exception) { }
            StopEngine();
            UninstallHooks();
            UnsubscribeSystemEvents();
            if (_uiTimer != null)
            {
                try { _uiTimer.Stop(); _uiTimer.Dispose(); } catch (Exception) { }
                _uiTimer = null;
            }
            if (_tray != null) _tray.Visible = false;
            if (_quickPanel != null && !_quickPanel.IsDisposed) _quickPanel.ClosePermanently();
            if (_floatingBar != null && !_floatingBar.IsDisposed) _floatingBar.ClosePermanently();
            if (_miniCapsule != null && !_miniCapsule.IsDisposed) _miniCapsule.ClosePermanently();
            if (_mainForm != null && !_mainForm.IsDisposed)
            {
                if (_mainForm.Visible)
                {
                    _mainForm.PrepareForShutdown();
                    _mainForm.Close();
                }
                else
                {
                    _mainForm.PrepareForShutdown();
                    _mainForm.Dispose();
                }
            }
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _shuttingDown = true;
                _engineRunning = false;
                if (_engineThread != null)
                {
                    try { _engineThread.Join(300); } catch (Exception) { }
                    _engineThread = null;
                }
                UninstallHooks();
                UnsubscribeSystemEvents();
                if (_uiTimer != null) { try { _uiTimer.Dispose(); } catch (Exception) { } _uiTimer = null; }
                if (_tray != null)
                {
                    try { _tray.Visible = false; _tray.Dispose(); } catch (Exception) { }
                    _tray = null;
                }
                if (_trayMenu != null) { try { _trayMenu.Dispose(); } catch (Exception) { } _trayMenu = null; }
                if (_trayIcon != null) { try { _trayIcon.Dispose(); } catch (Exception) { } _trayIcon = null; }
                if (_quickPanel != null) { try { if (!_quickPanel.IsDisposed) _quickPanel.Dispose(); } catch (Exception) { } _quickPanel = null; }
                if (_floatingBar != null) { try { if (!_floatingBar.IsDisposed) _floatingBar.Dispose(); } catch (Exception) { } _floatingBar = null; }
                if (_miniCapsule != null) { try { if (!_miniCapsule.IsDisposed) _miniCapsule.Dispose(); } catch (Exception) { } _miniCapsule = null; }
                if (_mainForm != null) { try { if (!_mainForm.IsDisposed) _mainForm.Dispose(); } catch (Exception) { } _mainForm = null; }
            }
            base.Dispose(disposing);
        }
    }
}
