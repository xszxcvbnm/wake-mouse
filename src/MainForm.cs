using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace WakeMouse
{
    internal sealed partial class MainForm : Form
    {
        private const float DesignWidth = 960f;
        private const float DesignHeight = 624f;
        private const float RightX = 332f;
        private const float TopY = 86f;

        private readonly AppController _app;
        private float _scale = 1f;
        private float _offsetX;
        private float _offsetY;
        private bool _uiReady;
        private bool _loading;
        private bool _allowCloseForShutdown;
        private int _selectedTab;
        private int _recordTarget;
        private ToolTip _toolTip;
        private Timer _previewTimer;

        private BrandHeader _header;
        private HeroPanel _hero;
        private PillButton _primaryButton;
        private PillButton _stopButton;
        private SegmentedControl _tabs;
        private CardPanel[] _tabPanels;

        // Tab 1: motion
        private SegmentedControl _motionSegment;
        private Label _motionRadiusLabel;
        private Label _motionPeriodLabel;
        private Label _motionRadiusValue;
        private Label _motionPeriodValue;
        private SliderBar _motionRadiusSlider;
        private SliderBar _motionPeriodSlider;
        private SegmentedControl _directionSegment;

        // Tab 2: duration
        private SegmentedControl _durationSegment;
        private BoxedTextBox _durationInput;
        private Label _durationUnitLabel;
        private Label _durationValue;
        private PillButton[] _durationChips;
        private BoxedTextBox _countdownInput;
        private SegmentedControl _stopActionSegment;
        private ToggleSwitch _soundToggle;

        // Tab 3: exit rules
        private ToggleSwitch _mouseMoveToggle;
        private SliderBar _mouseMoveThresholdSlider;
        private Label _mouseThresholdValue;
        private SegmentedControl _mouseButtonsSegment;
        private ToggleChip[] _mouseButtonChips;
        private SegmentedControl _keyboardSegment;
        private ToggleSwitch _includeModifiersToggle;
        private Label _includeModifiersLabel;
        private KeyChipList _keyChips;
        private PillButton _recordKeyButton;
        private SegmentedControl _confirmSegment;

        // Tab 4: guard & appearance
        private ToggleSwitch _guardToggle;
        private SliderBar _idleStartSlider;
        private Label _idleStartValue;
        private ToggleSwitch _barVisibleToggle;
        private SliderBar _barOpacitySlider;
        private Label _barOpacityValue;
        private ChoiceGrid _barPositionGrid;
        private SegmentedControl _themeSegment;
        private PillButton _adjustHotkeyButton;
        private PillButton _stopHotkeyButton;

        // Tab 5: profiles
        private BoxedTextBox _profileName;
        private ListBox _profilesList;
        private PillButton _saveProfileButton;
        private PillButton _applyProfileButton;
        private PillButton _deleteProfileButton;
        private PillButton _importButton;
        private PillButton _exportButton;
        private PillButton _resetButton;

        public MainForm(AppController app)
        {
            _app = app;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = true;
            MinimizeBox = true;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            BackColor = ThemeManager.Current.Window;
            Text = "不眠鼠 WakeMouse";
            ClientSize = new Size((int)DesignWidth, (int)DesignHeight);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (Exception) { }
        }

        private AppSettings S { get { return _app.Settings; } }

        private string AdjustKeyName
        {
            get { return S.AdjustHotkey == null ? "F8" : S.AdjustHotkey.ToString(); }
        }

        private Rectangle R(float x, float y, float width, float height)
        {
            return new Rectangle((int)Math.Round(x * _scale), (int)Math.Round(y * _scale),
                (int)Math.Round(width * _scale), (int)Math.Round(height * _scale));
        }

        private Rectangle RootR(float x, float y, float width, float height)
        {
            return new Rectangle((int)Math.Round(_offsetX + x * _scale), (int)Math.Round(_offsetY + y * _scale),
                (int)Math.Round(width * _scale), (int)Math.Round(height * _scale));
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            float requested = 1f;
            Rectangle work;
            try
            {
                MonitorContext monitor = NativeMethods.GetMonitorAtCursor();
                requested = (float)(monitor.Dpi / 96.0);
                work = monitor.WorkArea;
            }
            catch (Exception)
            {
                work = Screen.PrimaryScreen.WorkingArea;
            }
            int chromeW = Width - ClientSize.Width;
            int chromeH = Height - ClientSize.Height;
            float fitW = (work.Width - chromeW - 32f) / DesignWidth;
            float fitH = (work.Height - chromeH - 32f) / DesignHeight;
            float fit = Math.Min(fitW, fitH);
            float scale = requested;
            if (fit < scale) scale = Math.Max(0.65f, fit);
            RebuildUi(scale, true);
            int x = work.Left + (work.Width - Width) / 2;
            int y = work.Top + (work.Height - Height) / 2;
            if (x < work.Left) x = work.Left;
            if (y < work.Top) y = work.Top;
            Location = new Point(x, y);

            _previewTimer = new Timer();
            _previewTimer.Interval = 33;
            _previewTimer.Tick += delegate
            {
                if (Visible)
                {
                    RefreshStateFromApp();
                    if (_hero != null) _hero.Invalidate();
                }
            };
            _previewTimer.Start();
            RefreshStateFromApp();
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            if (!_uiReady) return;
            if (WindowState == FormWindowState.Maximized) RefitToClient();
            else RebuildUi(e.DeviceDpiNew / 96f, true);
            if (WindowState == FormWindowState.Normal) Location = e.SuggestedRectangle.Location;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (!_uiReady || IsDisposed) return;
            if (WindowState == FormWindowState.Minimized) return;
            if (ClientSize.Width < 200 || ClientSize.Height < 200) return;
            RefitToClient();
        }

        private void RefitToClient()
        {
            float scale = Math.Min(ClientSize.Width / DesignWidth, ClientSize.Height / DesignHeight);
            if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f) return;
            if (scale < 0.65f) scale = 0.65f;
            if (scale > 4.5f) scale = 4.5f;
            float contentWidth = DesignWidth * scale;
            float contentHeight = DesignHeight * scale;
            float offsetX = Math.Max(0f, (ClientSize.Width - contentWidth) / 2f);
            float offsetY = Math.Max(0f, (ClientSize.Height - contentHeight) / 2f);
            if (Math.Abs(scale - _scale) > 0.0005f ||
                Math.Abs(offsetX - _offsetX) > 0.75f ||
                Math.Abs(offsetY - _offsetY) > 0.75f)
            {
                RebuildUi(scale, false);
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            RefreshStateFromApp();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.SetDarkTitleBar(Handle, ThemeManager.IsDark);
        }

        public void RebuildForTheme()
        {
            float s = _scale;
            RebuildUi(s, false);
        }

        public void ReloadFromSettings()
        {
            if (!_uiReady) return;
            LoadSettingsIntoControls();
            RefreshStateFromApp();
        }

        public void RefreshStateFromApp()
        {
            if (!_uiReady || _hero == null) return;
            bool adjusting = _app.State == AppState.Adjusting;
            if (adjusting)
            {
                bool guard = _app.AdjustSource == RunMode.Guard;
                string stateText = guard ? "值守已暂停" : "已暂停 · 调整中";
                string hint = guard
                    ? "调整完成后点击「继续值守」，\n空闲时会自动开始；\n鼠标或键盘一动就自动暂停。"
                    : "调整完成后点击「继续转圈」，\n倒计时结束后从当前指针位置重新开始。";
                _hero.SetView(S, stateText, hint);
                _primaryButton.Text = guard ? "继续值守" : "继续转圈";
                _primaryButton.Bounds = R(24, 444, 142, 44);
                _stopButton.Visible = true;
                _stopButton.Text = "停止";
                _stopButton.Bounds = R(174, 444, 92, 44);
            }
            else
            {
                string stateText = !string.IsNullOrEmpty(_app.IdleStatusText)
                    ? _app.IdleStatusText
                    : (S.IdleGuardEnabled ? "空闲值守已开启" : "准备就绪");
                string hint;
                if (!string.IsNullOrEmpty(_app.IdleDetailText))
                {
                    hint = _app.IdleDetailText;
                }
                else if (S.IdleGuardEnabled)
                {
                    hint = string.Format(CultureInfo.InvariantCulture,
                        "空闲 {0} 秒后自动开始；\n回来动一下鼠标或键盘就暂停，\n再次空闲后自动继续。",
                        S.IdleStartSeconds);
                }
                else
                {
                    hint = "点击「开始转圈」后主窗口收起，\n把屏幕留给你的页面。\n按 " + AdjustKeyName + " 可暂停调整，继续时会重新倒计时。";
                }
                _hero.SetView(S, stateText, hint);
                _primaryButton.Text = "开始转圈";
                if (S.IdleGuardEnabled)
                {
                    _primaryButton.Bounds = R(24, 444, 156, 44);
                    _stopButton.Text = "收起值守";
                    _stopButton.Bounds = R(188, 444, 80, 44);
                    _stopButton.Visible = true;
                }
                else
                {
                    _primaryButton.Bounds = R(24, 444, 244, 44);
                    _stopButton.Visible = false;
                }
            }
            _primaryButton.BackColor = HeroPalette.Bottom;
            _stopButton.BackColor = HeroPalette.Bottom;
        }

        private void RebuildUi(float scale, bool resizeWindow)
        {
            if (scale < 0.65f) scale = 0.65f;
            if (scale > 4.5f) scale = 4.5f;
            _scale = scale;
            _uiReady = false;
            _loading = true;
            SuspendLayout();
            if (_toolTip != null) { _toolTip.Dispose(); _toolTip = null; }
            for (int i = Controls.Count - 1; i >= 0; i--)
            {
                Control oldControl = Controls[i];
                Controls.RemoveAt(i);
                oldControl.Dispose();
            }

            ThemePalette p = ThemeManager.Current;
            BackColor = p.Window;
            if (resizeWindow)
            {
                ClientSize = new Size((int)Math.Round(DesignWidth * scale), (int)Math.Round(DesignHeight * scale));
                _offsetX = 0f;
                _offsetY = 0f;
            }
            else
            {
                _offsetX = Math.Max(0f, (ClientSize.Width - DesignWidth * scale) / 2f);
                _offsetY = Math.Max(0f, (ClientSize.Height - DesignHeight * scale) / 2f);
            }
            if (IsHandleCreated) NativeMethods.SetDarkTitleBar(Handle, ThemeManager.IsDark);
            _toolTip = new ToolTip();
            _toolTip.AutoPopDelay = 9000;
            _toolTip.InitialDelay = 350;
            _toolTip.ReshowDelay = 100;
            _toolTip.ShowAlways = true;

            _header = new BrandHeader();
            _header.Bounds = RootR(24, 10, 912, 64);
            _header.LayoutScale = scale;
            _header.BackColor = p.Window;
            Controls.Add(_header);

            _hero = new HeroPanel();
            _hero.Bounds = RootR(24, 86, 292, 514);
            _hero.LayoutScale = scale;
            _hero.BackColor = p.Window;
            Controls.Add(_hero);

            _primaryButton = MakeButton(_hero, "开始转圈", PillStyle.Primary, 14.5f, FontStyle.Bold, 24, 444, 244, 44);
            _primaryButton.BackColor = HeroPalette.Bottom;
            _primaryButton.Click += delegate { OnPrimaryClicked(); };
            _hero.Controls.Add(_primaryButton);
            _stopButton = MakeButton(_hero, "停止", PillStyle.Secondary, 13.0f, FontStyle.Bold, 174, 444, 92, 44);
            _stopButton.BackColor = HeroPalette.Bottom;
            _stopButton.Visible = false;
            _stopButton.Click += delegate { OnSecondaryClicked(); };
            _hero.Controls.Add(_stopButton);

            Label capsuleLabel = MakeLabel(this, "快捷胶囊：收起主界面，悬浮一键运行当前设置",
                11.0f, FontStyle.Regular, p.Muted, RightX, TopY + 4f, 444, 28);
            Controls.Add(capsuleLabel);
            PillButton capsuleButton = MakeButton(this, "小胶囊模式", PillStyle.Secondary, 11.4f, FontStyle.Bold,
                RightX + 604 - 102, TopY + 1f, 102, 30);
            capsuleButton.BackColor = p.Window;
            capsuleButton.Click += delegate { OnCapsuleModeClicked(); };
            _toolTip.SetToolTip(capsuleButton,
                "收起主界面，显示可拖动的悬浮胶囊；点击胶囊上的“一键运行”即可按当前设置开始。");
            Controls.Add(capsuleButton);

            _tabs = new SegmentedControl();
            _tabs.Items = new string[] { "轨迹", "时长", "退出规则", "值守与外观", "方案" };
            _tabs.Bounds = RootR(RightX, TopY + 40f, 604, 34);
            _tabs.LayoutScale = scale;
            _tabs.BackColor = p.Window;
            _tabs.AccessibleName = "设置分类";
            _tabs.SelectedIndexChanged += OnTabChanged;
            Controls.Add(_tabs);

            _tabPanels = new CardPanel[5];
            for (int i = 0; i < 5; i++)
            {
                CardPanel card = new CardPanel();
                card.LayoutScale = scale;
                card.BackColor = p.Surface;
                card.Bounds = RootR(RightX, TopY + 82f, 604, 432);
                card.Visible = false;
                _tabPanels[i] = card;
                Controls.Add(card);
            }
            BuildMotionTab(_tabPanels[0]);
            BuildDurationTab(_tabPanels[1]);
            BuildExitTab(_tabPanels[2]);
            BuildGuardTab(_tabPanels[3]);
            BuildProfilesTab(_tabPanels[4]);

            _loading = false;
            _uiReady = true;
            LoadSettingsIntoControls();
            RefreshStateFromApp();
            ResumeLayout(true);
            Invalidate(true);
        }

        private Label MakeLabel(Control parent, string text, float px, FontStyle style, Color color,
            float x, float y, float width, float height)
        {
            Label label = new Label();
            label.AutoSize = false;
            label.BackColor = parent.BackColor;
            label.ForeColor = color;
            label.Font = UiDrawing.Font(px * _scale, style);
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.UseMnemonic = false;
            label.Text = text;
            label.Bounds = parent == this ? RootR(x, y, width, height) : R(x, y, width, height);
            return label;
        }

        private PillButton MakeButton(Control parent, string text, PillStyle style, float px, FontStyle fontStyle,
            float x, float y, float width, float height)
        {
            PillButton button = new PillButton(style);
            button.Text = text;
            button.Font = UiDrawing.Font(px * _scale, fontStyle);
            button.LayoutScale = _scale;
            button.BackColor = parent.BackColor;
            button.Bounds = parent == this ? RootR(x, y, width, height) : R(x, y, width, height);
            return button;
        }

        private SliderBar MakeSlider(Control parent, float x, float y, float width, float height)
        {
            SliderBar slider = new SliderBar();
            slider.LayoutScale = _scale;
            slider.BackColor = parent.BackColor;
            slider.Bounds = R(x, y, width, height);
            return slider;
        }

        private SegmentedControl MakeSegment(Control parent, string[] items, float x, float y, float width, float height,
            string accessibleName)
        {
            SegmentedControl control = new SegmentedControl();
            control.Items = items;
            control.LayoutScale = _scale;
            control.BackColor = parent.BackColor;
            control.Bounds = R(x, y, width, height);
            control.AccessibleName = accessibleName;
            return control;
        }

        private ToggleSwitch MakeToggle(Control parent, float x, float y, string accessibleName)
        {
            ToggleSwitch toggle = new ToggleSwitch();
            toggle.LayoutScale = _scale;
            toggle.BackColor = parent.BackColor;
            toggle.Bounds = R(x, y, 46, 24);
            toggle.AccessibleName = accessibleName;
            return toggle;
        }

        private HintBox MakeHint(Control parent, string text, float x, float y, float width, float height)
        {
            HintBox box = new HintBox();
            box.LayoutScale = _scale;
            box.BackColor = parent.BackColor;
            box.Bounds = R(x, y, width, height);
            box.Text = text;
            return box;
        }

        private static string FormatSeconds(int seconds)
        {
            if (seconds >= 60 && seconds % 60 == 0) return (seconds / 60).ToString(CultureInfo.InvariantCulture) + " 分钟";
            return seconds.ToString(CultureInfo.InvariantCulture) + " 秒";
        }

        private void OnTabChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            if (_recordTarget != 0) EndKeyRecording();
            _selectedTab = _tabs.SelectedIndex;
            UpdateVisibleTab();
        }

        private void UpdateVisibleTab()
        {
            if (_tabPanels == null) return;
            if (_selectedTab < 0 || _selectedTab >= _tabPanels.Length) _selectedTab = 0;
            for (int i = 0; i < _tabPanels.Length; i++) _tabPanels[i].Visible = i == _selectedTab;
        }

        private void OnPrimaryClicked()
        {
            if (_recordTarget != 0) EndKeyRecording();
            if (_app.State == AppState.Adjusting) _app.ResumeFromAdjustment();
            else _app.StartManual();
        }

        private void OnSecondaryClicked()
        {
            if (_recordTarget != 0) EndKeyRecording();
            if (_app.State == AppState.Adjusting)
            {
                _app.StopFromAdjustment();
            }
            else if (_app.State == AppState.Idle && S.IdleGuardEnabled)
            {
                _app.HideMainToTrayAndArmGuard();
            }
        }

        private void OnCapsuleModeClicked()
        {
            if (_recordTarget != 0) EndKeyRecording();
            _app.EnterCapsuleMode();
        }

        private void RequestUiRefresh()
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke(new MethodInvoker(delegate
            {
                if (!IsDisposed) _app.SettingsEdited(true);
            }));
        }

        private void LoadSettingsIntoControls()
        {
            if (!_uiReady) return;
            if (_recordTarget != 0)
            {
                _recordTarget = 0;
                _app.SetKeyCapture(false);
            }
            _loading = true;
            _recordTarget = 0;
            AppSettings s = S;
            _tabs.SetSelectedSilently(Math.Max(0, Math.Min(4, _selectedTab)));
            _motionSegment.SetSelectedSilently((int)s.Motion);
            SetMotionSliderValues();
            _directionSegment.SetSelectedSilently(s.Clockwise ? 0 : 1);
            _durationSegment.SetSelectedSilently(s.DurationKind == DurationMode.Timed ? 1 : 0);
            _durationInput.Value = s.DurationKind == DurationMode.Timed
                ? s.DurationSeconds.ToString(CultureInfo.InvariantCulture) : "0";
            _countdownInput.Value = s.CountdownSeconds.ToString(CultureInfo.InvariantCulture);
            _stopActionSegment.SetSelectedSilently((int)s.StopAction);
            _soundToggle.SetCheckedSilently(s.CompletionSound);
            _mouseMoveToggle.SetCheckedSilently(s.MouseMoveExitEnabled);
            _mouseMoveThresholdSlider.SetValueSilently(s.MouseMoveThresholdPx);
            _mouseButtonsSegment.SetSelectedSilently((int)s.MouseButtonsRule);
            for (int i = 0; i < _mouseButtonChips.Length; i++)
            {
                _mouseButtonChips[i].SetCheckedSilently((s.MouseButtons & MouseChipFlags[i]) != 0);
            }
            _keyboardSegment.SetSelectedSilently((int)s.KeyboardRule);
            _includeModifiersToggle.SetCheckedSilently(s.AnyKeyIncludeModifiers);
            _keyChips.SetBindings(s.KeyExits);
            _confirmSegment.SetSelectedSilently((int)s.Confirm);
            _guardToggle.SetCheckedSilently(s.IdleGuardEnabled);
            _idleStartSlider.SetValueSilently(s.IdleStartSeconds);
            _barVisibleToggle.SetCheckedSilently(s.FloatingBarVisible);
            _barOpacitySlider.SetValueSilently(s.FloatingBarOpacity);
            _barPositionGrid.SetSelectedSilently((int)s.BarPlacement);
            _themeSegment.SetSelectedSilently((int)s.Theme);
            RefreshHotkeyButtonTexts();
            RefreshProfilesList(-1);
            _loading = false;
            UpdateDynamicStates();
            UpdateValueLabels();
            UpdateVisibleTab();
        }

        private void SetMotionSliderValues()
        {
            AppSettings s = S;
            bool micro = s.Motion == MotionKind.Micro;
            _motionRadiusLabel.Text = micro ? "微动幅度" : "轨迹半径";
            _motionPeriodLabel.Text = micro ? "微动周期" : "每圈用时";
            if (micro)
            {
                _motionRadiusSlider.Minimum = AppSettings.MinMicroRadius;
                _motionRadiusSlider.Maximum = AppSettings.MaxMicroRadius;
                _motionRadiusSlider.Step = 1;
                _motionRadiusSlider.SetValueSilently(s.MicroRadiusDips);
                _motionPeriodSlider.Minimum = AppSettings.MinMicroPeriod;
                _motionPeriodSlider.Maximum = AppSettings.MaxMicroPeriod;
                _motionPeriodSlider.Step = 0.1;
                _motionPeriodSlider.SetValueSilently(s.MicroPeriodSeconds);
            }
            else
            {
                _motionRadiusSlider.Minimum = AppSettings.MinRadiusDips;
                _motionRadiusSlider.Maximum = AppSettings.MaxRadiusDips;
                _motionRadiusSlider.Step = 5;
                _motionRadiusSlider.SetValueSilently(s.RadiusDips);
                _motionPeriodSlider.Minimum = AppSettings.MinPeriodSeconds;
                _motionPeriodSlider.Maximum = AppSettings.MaxPeriodSeconds;
                _motionPeriodSlider.Step = 0.1;
                _motionPeriodSlider.SetValueSilently(s.PeriodSeconds);
            }
        }

        private void RefreshHotkeyButtonTexts()
        {
            if (_adjustHotkeyButton == null || _stopHotkeyButton == null) return;
            if (_recordTarget == 2) _adjustHotkeyButton.Text = "请按下新按键…";
            else _adjustHotkeyButton.Text = S.AdjustHotkey == null ? "F8" : S.AdjustHotkey.ToString();
            if (_recordTarget == 3) _stopHotkeyButton.Text = "请按下新按键…";
            else _stopHotkeyButton.Text = S.StopHotkey == null ? "Ctrl+Alt+Q" : S.StopHotkey.ToString();
        }

        private void UpdateValueLabels()
        {
            if (!_uiReady) return;
            AppSettings s = S;
            _motionRadiusValue.Text = ((int)Math.Round(_motionRadiusSlider.Value)).ToString(CultureInfo.InvariantCulture) + " px";
            _motionPeriodValue.Text = _motionPeriodSlider.Value.ToString("0.0", CultureInfo.InvariantCulture) + " 秒";
            _durationValue.Text = s.DurationKind == DurationMode.Timed
                ? TimeText.Compact(s.DurationSeconds)
                : "不限时";
            _mouseThresholdValue.Text = ((int)Math.Round(_mouseMoveThresholdSlider.Value)).ToString(CultureInfo.InvariantCulture) + " px";
            _idleStartValue.Text = FormatSeconds((int)Math.Round(_idleStartSlider.Value));
            _barOpacityValue.Text = ((int)Math.Round(_barOpacitySlider.Value)).ToString(CultureInfo.InvariantCulture) + "%";
        }

        private void UpdateDynamicStates()
        {
            if (!_uiReady) return;
            ThemePalette p = ThemeManager.Current;
            AppSettings s = S;
            bool timed = s.DurationKind == DurationMode.Timed;
            _durationInput.Enabled = timed;
            _durationUnitLabel.ForeColor = timed ? p.Muted : p.Faint;
            _durationValue.ForeColor = timed ? p.AccentDeep : p.Faint;

            _mouseMoveThresholdSlider.Enabled = s.MouseMoveExitEnabled;
            _mouseThresholdValue.ForeColor = s.MouseMoveExitEnabled ? p.AccentDeep : p.Faint;

            bool customButtons = s.MouseButtonsRule == MouseButtonsMode.Custom;
            for (int i = 0; i < _mouseButtonChips.Length; i++)
            {
                _mouseButtonChips[i].Visible = customButtons;
                _mouseButtonChips[i].SetCheckedSilently((s.MouseButtons & MouseChipFlags[i]) != 0);
            }

            bool anyKey = s.KeyboardRule == KeyboardExitMode.Any;
            bool specificKey = s.KeyboardRule == KeyboardExitMode.Specific;
            _includeModifiersToggle.Visible = anyKey;
            _includeModifiersLabel.Visible = anyKey;
            _keyChips.Visible = specificKey;
            _recordKeyButton.Visible = specificKey;
            _recordKeyButton.Text = _recordTarget == 1 ? "请按下按键…（点此取消）" : "录制按键";

            _idleStartSlider.Enabled = s.IdleGuardEnabled;
            _idleStartValue.ForeColor = s.IdleGuardEnabled ? p.AccentDeep : p.Faint;

            _barOpacitySlider.Enabled = s.FloatingBarVisible;
            _barPositionGrid.Enabled = s.FloatingBarVisible;
            _barOpacityValue.ForeColor = s.FloatingBarVisible ? p.AccentDeep : p.Faint;
        }

        private void OnSettingsChangedOnly()
        {
            _app.MarkSettingsEdited();
            if (_hero != null) _hero.Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_recordTarget != 0)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                if (KeyText.IsModifierKey(e.KeyCode)) return;
                KeyBinding binding = new KeyBinding((int)e.KeyCode, KeyBinding.ModifiersFromKeys(e.Modifiers));
                int target = _recordTarget;
                if (target == 1)
                {
                    if (S.KeyExits.Count >= AppSettings.MaxKeyExits)
                    {
                        EndKeyRecording();
                        MessageBox.Show(this, "最多只能指定 8 个退出按键。", "不眠鼠", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    bool duplicate = false;
                    foreach (KeyBinding existing in S.KeyExits)
                    {
                        if (existing.Equals(binding)) { duplicate = true; break; }
                    }
                    if (!duplicate) S.KeyExits.Add(binding);
                    EndKeyRecording();
                    _keyChips.SetBindings(S.KeyExits);
                    _keyChips.Invalidate();
                    _app.MarkSettingsEdited();
                    return;
                }
                KeyBinding other = target == 2 ? S.StopHotkey : S.AdjustHotkey;
                if (binding.Equals(other))
                {
                    EndKeyRecording();
                    MessageBox.Show(this, "两个功能快捷键不能相同，请重新设置。", "不眠鼠", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (target == 2) S.AdjustHotkey = binding;
                else S.StopHotkey = binding;
                EndKeyRecording();
                _app.MarkSettingsEdited();
                RequestUiRefresh();
                return;
            }
            base.OnKeyDown(e);
        }

        private void BeginKeyRecording(int target)
        {
            _recordTarget = target;
            _app.SetKeyCapture(true);
            UpdateDynamicStates();
            RefreshHotkeyButtonTexts();
            if (target == 1 && _recordKeyButton != null) _recordKeyButton.Text = "请按下按键…（点此取消）";
        }

        private void EndKeyRecording()
        {
            _recordTarget = 0;
            _app.SetKeyCapture(false);
            RefreshHotkeyButtonTexts();
            UpdateDynamicStates();
        }

        private void CancelOrBeginKeyRecording()
        {
            if (_recordTarget == 1) EndKeyRecording();
            else BeginKeyRecording(1);
        }

        public bool PrepareForShutdown()
        {
            _app.SetKeyCapture(false);
            _allowCloseForShutdown = true;
            if (_previewTimer != null) { _previewTimer.Stop(); _previewTimer.Dispose(); _previewTimer = null; }
            return true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_app != null && _app.HandleMainClosing(e, _allowCloseForShutdown))
            {
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (_app != null) _app.OnMainFormClosed();
        }
    }
}
