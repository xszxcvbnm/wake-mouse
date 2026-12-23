using System;
using System.Collections.Generic;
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
        private SliderBar _durationSlider;
        private Label _durationValue;
        private PillButton[] _durationChips;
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
            MaximizeBox = false;
            MinimizeBox = false;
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
            RebuildUi(scale);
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
            RebuildUi(e.DeviceDpiNew / 96f);
            Location = e.SuggestedRectangle.Location;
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
            RebuildUi(s);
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

        private void RebuildUi(float scale)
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
            ClientSize = new Size((int)Math.Round(DesignWidth * scale), (int)Math.Round(DesignHeight * scale));
            if (IsHandleCreated) NativeMethods.SetDarkTitleBar(Handle, ThemeManager.IsDark);
            _toolTip = new ToolTip();
            _toolTip.AutoPopDelay = 9000;
            _toolTip.InitialDelay = 350;
            _toolTip.ReshowDelay = 100;
            _toolTip.ShowAlways = true;

            _header = new BrandHeader();
            _header.Bounds = R(24, 10, 912, 64);
            _header.LayoutScale = scale;
            _header.BackColor = p.Window;
            Controls.Add(_header);

            _hero = new HeroPanel();
            _hero.Bounds = R(24, 86, 292, 514);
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

            // Scenario templates
            Label templateLabel = MakeLabel(this, "场景模板", 11.5f, FontStyle.Bold, p.Muted, RightX, TopY + 4f, 48, 26);
            Controls.Add(templateLabel);
            List<TemplateEntry> templates = Templates.All();
            float tx = RightX + 50f;
            float[] widths = new float[] { 82f, 96f, 82f, 82f };
            for (int i = 0; i < templates.Count; i++)
            {
                TemplateEntry entry = templates[i];
                PillButton button = MakeButton(this, entry.Name, PillStyle.Secondary, 11.8f, FontStyle.Regular,
                    tx, TopY + 1f, widths[i], 30f);
                button.BackColor = p.Window;
                button.Click += delegate { ApplyTemplate(entry.Id); };
                _toolTip.SetToolTip(button, entry.Tooltip);
                Controls.Add(button);
                tx += widths[i] + 6f;
            }

            _tabs = new SegmentedControl();
            _tabs.Items = new string[] { "轨迹", "时长", "退出规则", "值守与外观", "方案" };
            _tabs.Bounds = R(RightX, TopY + 40f, 604, 34);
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
                card.Bounds = R(RightX, TopY + 82f, 604, 432);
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
            label.Bounds = R(x, y, width, height);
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
            button.Bounds = R(x, y, width, height);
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

        private void ApplyTemplate(TemplateId id)
        {
            Templates.Apply(S, id);
            _app.MarkSettingsEdited();
            RequestUiRefresh();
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
            _durationSlider.SetValueSilently(Math.Round(s.DurationSeconds / 60.0));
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
                ? ((int)Math.Round(_durationSlider.Value)).ToString(CultureInfo.InvariantCulture) + " 分钟"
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
            _durationSlider.Enabled = timed;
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
