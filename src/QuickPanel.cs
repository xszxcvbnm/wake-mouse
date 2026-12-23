using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace WakeMouse
{
    /// <summary>
    /// A compact adjustment window shown by F8 while a run is active. Opening it pauses the
    /// engine and suspends exit checks; changes take effect when the user continues.
    /// </summary>
    internal sealed class QuickPanel : Form
    {
        private const float DesignWidth = 520f;
        private const float DesignHeight = 392f;

        private readonly AppController _app;
        private float _scale = 1f;
        private bool _loading;
        private bool _positioned;
        private bool _allowClose;

        private Label _titleLabel;
        private Label _subtitleLabel;
        private Label _radiusLabel;
        private Label _radiusValue;
        private Label _periodLabel;
        private Label _periodValue;
        private Label _directionLabel;
        private Label _durationLabel;
        private Label _timedLabel;
        private Label _timedValue;
        private SliderBar _radiusSlider;
        private SliderBar _periodSlider;
        private BoxedTextBox _timedInput;
        private Label _timedUnitLabel;
        private SegmentedControl _directionSegment;
        private SegmentedControl _durationSegment;
        private PillButton _moreButton;
        private PillButton _stopButton;
        private PillButton _continueButton;

        public QuickPanel(AppController app)
        {
            _app = app;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            Text = "不眠鼠 · 调整面板";
            BackColor = ThemeManager.Current.Window;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (Exception) { }
            ClientSize = new Size((int)DesignWidth, (int)DesignHeight);
            RebuildUi(1f);
        }

        private AppSettings S { get { return _app.Settings; } }

        private Rectangle Rect(float x, float y, float width, float height)
        {
            return new Rectangle((int)Math.Round(x * _scale), (int)Math.Round(y * _scale),
                (int)Math.Round(width * _scale), (int)Math.Round(height * _scale));
        }

        private void RebuildUi(float scale)
        {
            if (scale < 0.65f) scale = 0.65f;
            if (scale > 4.5f) scale = 4.5f;
            _scale = scale;
            SuspendLayout();
            for (int i = Controls.Count - 1; i >= 0; i--)
            {
                Control oldControl = Controls[i];
                Controls.RemoveAt(i);
                oldControl.Dispose();
            }
            _loading = true;

            ThemePalette p = ThemeManager.Current;
            BackColor = p.Window;
            ClientSize = new Size((int)Math.Round(DesignWidth * scale), (int)Math.Round(DesignHeight * scale));
            if (_app != null) NativeMethods.SetDarkTitleBar(Handle, ThemeManager.IsDark);

            _titleLabel = MakeLabel("已暂停 · 调整中", 19.5f, FontStyle.Bold, p.Ink, Rect(24, 16, 470, 30));
            _subtitleLabel = MakeLabel("", 11.5f, FontStyle.Regular, p.Muted, Rect(24, 47, 472, 20));

            _radiusLabel = MakeLabel("轨迹半径", 13.2f, FontStyle.Regular, p.Ink, Rect(24, 80, 98, 36));
            _radiusSlider = MakeSlider(Rect(128, 80, 276, 36));
            _radiusValue = MakeValueLabel(Rect(414, 80, 82, 36));

            _periodLabel = MakeLabel("每圈用时", 13.2f, FontStyle.Regular, p.Ink, Rect(24, 122, 98, 36));
            _periodSlider = MakeSlider(Rect(128, 122, 276, 36));
            _periodValue = MakeValueLabel(Rect(414, 122, 82, 36));

            _directionLabel = MakeLabel("旋转方向", 13.2f, FontStyle.Regular, p.Ink, Rect(24, 166, 98, 30));
            _directionSegment = new SegmentedControl();
            _directionSegment.Items = new string[] { "顺时针", "逆时针" };
            _directionSegment.Bounds = Rect(128, 166, 184, 30);
            _directionSegment.LayoutScale = scale;
            _directionSegment.BackColor = p.Window;
            _directionSegment.AccessibleName = "旋转方向";
            _directionSegment.SelectedIndexChanged += OnDirectionChanged;

            _durationLabel = MakeLabel("运行时长", 13.2f, FontStyle.Regular, p.Ink, Rect(24, 206, 98, 30));
            _durationSegment = new SegmentedControl();
            _durationSegment.Items = new string[] { "不限时", "限时停止" };
            _durationSegment.Bounds = Rect(128, 206, 220, 30);
            _durationSegment.LayoutScale = scale;
            _durationSegment.BackColor = p.Window;
            _durationSegment.AccessibleName = "运行时长";
            _durationSegment.SelectedIndexChanged += OnDurationModeChanged;

            _timedLabel = MakeLabel("持续时长", 13.2f, FontStyle.Regular, p.Ink, Rect(24, 246, 98, 36));
            _timedInput = new BoxedTextBox();
            _timedInput.LayoutScale = scale;
            _timedInput.BackColor = p.Window;
            _timedInput.MaxLength = 10;
            _timedInput.Bounds = Rect(128, 246, 130, 36);
            _timedInput.AccessibleName = "持续时长（秒）";
            _timedInput.ValueChanged += OnTimedInputChanged;
            _timedUnitLabel = MakeLabel("秒", 12.4f, FontStyle.Regular, p.Muted, Rect(266, 246, 26, 36));
            _timedValue = MakeValueLabel(Rect(298, 246, 198, 36));

            _moreButton = MakeButton("打开主界面", PillStyle.Secondary, 13f, FontStyle.Regular, Rect(24, 326, 120, 44));
            _moreButton.BackColor = p.Window;
            _moreButton.Click += delegate { _app.ShowMainFromAdjustment(); };
            _stopButton = MakeButton("停止", PillStyle.Danger, 13f, FontStyle.Bold, Rect(262, 326, 84, 44));
            _stopButton.BackColor = p.Window;
            _stopButton.Click += delegate { _app.StopFromAdjustment(); };
            _continueButton = MakeButton("继续转圈", PillStyle.Primary, 13f, FontStyle.Bold, Rect(358, 326, 138, 44));
            _continueButton.BackColor = p.Window;
            _continueButton.Click += delegate { _app.ResumeFromAdjustment(); };

            Controls.AddRange(new Control[]
            {
                _titleLabel, _subtitleLabel, _radiusLabel, _radiusSlider, _radiusValue,
                _periodLabel, _periodSlider, _periodValue, _directionLabel, _directionSegment,
                _durationLabel, _durationSegment, _timedLabel, _timedInput, _timedUnitLabel, _timedValue,
                _moreButton, _stopButton, _continueButton
            });
            _loading = false;
            LoadFromSettings();
            ResumeLayout(true);
        }

        private Label MakeLabel(string text, float px, FontStyle style, Color color, Rectangle bounds)
        {
            Label label = new Label();
            label.AutoSize = false;
            label.BackColor = ThemeManager.Current.Window;
            label.ForeColor = color;
            label.Font = UiDrawing.Font(px * _scale, style);
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.UseMnemonic = false;
            label.Text = text;
            label.Bounds = bounds;
            return label;
        }

        private Label MakeValueLabel(Rectangle bounds)
        {
            Label label = MakeLabel("", 13.2f, FontStyle.Bold, ThemeManager.Current.AccentDeep, bounds);
            label.TextAlign = ContentAlignment.MiddleRight;
            return label;
        }

        private SliderBar MakeSlider(Rectangle bounds)
        {
            SliderBar slider = new SliderBar();
            slider.Bounds = bounds;
            slider.LayoutScale = _scale;
            slider.BackColor = ThemeManager.Current.Window;
            slider.ValueChanged += OnSliderChanged;
            return slider;
        }

        private PillButton MakeButton(string text, PillStyle style, float px, FontStyle fontStyle, Rectangle bounds)
        {
            PillButton button = new PillButton(style);
            button.Text = text;
            button.Bounds = bounds;
            button.LayoutScale = _scale;
            button.Font = UiDrawing.Font(px * _scale, fontStyle);
            return button;
        }

        private void LoadFromSettings()
        {
            _loading = true;
            bool guard = _app.AdjustSource == RunMode.Guard;
            _titleLabel.Text = guard ? "值守已暂停 · 调整中" : "已暂停 · 调整中";
            _subtitleLabel.Text = guard
                ? "调整后点击「继续值守」；空闲时会自动开始。"
                : "调整后点击「继续转圈」，倒计时结束后从当前指针重新开始。";
            _continueButton.Text = guard ? "继续值守" : "继续转圈";

            _directionSegment.SetSelectedSilently(S.Clockwise ? 0 : 1);
            _durationSegment.SetSelectedSilently(S.DurationKind == DurationMode.Timed ? 1 : 0);
            _timedInput.Value = S.DurationKind == DurationMode.Timed
                ? S.DurationSeconds.ToString(CultureInfo.InvariantCulture) : "0";
            ApplyMotionSliderValues();
            _loading = false;
            UpdateDynamicState();
            UpdateValueLabels();
        }

        private void ApplyMotionSliderValues()
        {
            if (S.Motion == MotionKind.Micro)
            {
                _radiusLabel.Text = "微动幅度";
                _periodLabel.Text = "微动周期";
                _radiusSlider.Minimum = AppSettings.MinMicroRadius;
                _radiusSlider.Maximum = AppSettings.MaxMicroRadius;
                _radiusSlider.Step = 1;
                _radiusSlider.SetValueSilently(S.MicroRadiusDips);
                _periodSlider.Minimum = AppSettings.MinMicroPeriod;
                _periodSlider.Maximum = AppSettings.MaxMicroPeriod;
                _periodSlider.Step = 0.1;
                _periodSlider.SetValueSilently(S.MicroPeriodSeconds);
            }
            else
            {
                _radiusLabel.Text = "轨迹半径";
                _periodLabel.Text = "每圈用时";
                _radiusSlider.Minimum = AppSettings.MinRadiusDips;
                _radiusSlider.Maximum = AppSettings.MaxRadiusDips;
                _radiusSlider.Step = 5;
                _radiusSlider.SetValueSilently(S.RadiusDips);
                _periodSlider.Minimum = AppSettings.MinPeriodSeconds;
                _periodSlider.Maximum = AppSettings.MaxPeriodSeconds;
                _periodSlider.Step = 0.1;
                _periodSlider.SetValueSilently(S.PeriodSeconds);
            }
        }

        private void UpdateDynamicState()
        {
            ThemePalette p = ThemeManager.Current;
            bool timed = S.DurationKind == DurationMode.Timed;
            _timedInput.Enabled = timed;
            _timedUnitLabel.ForeColor = timed ? p.Muted : p.Faint;
            _timedLabel.ForeColor = timed ? p.Ink : p.Faint;
            _timedValue.ForeColor = timed ? p.AccentDeep : p.Faint;
        }

        private void UpdateValueLabels()
        {
            if (S.Motion == MotionKind.Micro)
            {
                _radiusValue.Text = ((int)Math.Round(_radiusSlider.Value)).ToString(CultureInfo.InvariantCulture) + " px";
                _periodValue.Text = _periodSlider.Value.ToString("0.0", CultureInfo.InvariantCulture) + " 秒";
            }
            else
            {
                _radiusValue.Text = ((int)Math.Round(_radiusSlider.Value)).ToString(CultureInfo.InvariantCulture) + " px";
                _periodValue.Text = _periodSlider.Value.ToString("0.0", CultureInfo.InvariantCulture) + " 秒";
            }
            _timedValue.Text = S.DurationKind == DurationMode.Timed
                ? TimeText.Compact(S.DurationSeconds)
                : "不限时";
        }

        private void OnSliderChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            if (sender == _radiusSlider)
            {
                if (S.Motion == MotionKind.Micro) S.MicroRadiusDips = (int)Math.Round(_radiusSlider.Value);
                else S.RadiusDips = (int)Math.Round(_radiusSlider.Value);
            }
            else if (sender == _periodSlider)
            {
                if (S.Motion == MotionKind.Micro) S.MicroPeriodSeconds = Math.Round(_periodSlider.Value, 1);
                else S.PeriodSeconds = Math.Round(_periodSlider.Value, 1);
            }
            UpdateValueLabels();
            _app.MarkSettingsEdited();
        }

        private void OnTimedInputChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            int seconds;
            if (!int.TryParse(_timedInput.Value.Trim(), NumberStyles.None,
                CultureInfo.InvariantCulture, out seconds)) return;
            if (seconds == 0)
            {
                if (S.DurationKind != DurationMode.Unlimited)
                {
                    S.DurationKind = DurationMode.Unlimited;
                    _loading = true;
                    _durationSegment.SetSelectedSilently(0);
                    _loading = false;
                }
            }
            else
            {
                S.DurationSeconds = seconds;
                if (S.DurationKind != DurationMode.Timed)
                {
                    S.DurationKind = DurationMode.Timed;
                    _loading = true;
                    _durationSegment.SetSelectedSilently(1);
                    _loading = false;
                }
            }
            UpdateDynamicState();
            UpdateValueLabels();
            _app.MarkSettingsEdited();
        }

        private void OnDirectionChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.Clockwise = _directionSegment.SelectedIndex == 0;
            _app.MarkSettingsEdited();
        }

        private void OnDurationModeChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.DurationKind = _durationSegment.SelectedIndex == 1 ? DurationMode.Timed : DurationMode.Unlimited;
            _loading = true;
            if (S.DurationKind == DurationMode.Timed)
            {
                if (S.DurationSeconds < AppSettings.MinDurationSeconds) S.DurationSeconds = 600;
                _timedInput.Value = S.DurationSeconds.ToString(CultureInfo.InvariantCulture);
            }
            else
            {
                _timedInput.Value = "0";
            }
            _loading = false;
            UpdateDynamicState();
            UpdateValueLabels();
            _app.MarkSettingsEdited();
        }

        public void RefreshFromSettings()
        {
            LoadFromSettings();
            Invalidate(true);
        }

        public void ApplyThemeAndRefresh()
        {
            RebuildUi(_scale);
        }

        public void ShowForAdjust()
        {
            RefreshFromSettings();
            if (!Visible) Show();
            Activate();
            BringToFront();
            try { _radiusSlider.Focus(); }
            catch (Exception) { }
        }

        public void HideForContinue()
        {
            if (Visible) Hide();
        }

        public void ClosePermanently()
        {
            _allowClose = true;
            try { Close(); }
            catch (Exception) { }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            float scale = 1f;
            Rectangle workArea;
            try
            {
                MonitorContext monitor = NativeMethods.GetMonitorAtCursor();
                scale = (float)(monitor.Dpi / 96.0);
                workArea = monitor.WorkArea;
            }
            catch (Exception)
            {
                workArea = Screen.PrimaryScreen.WorkingArea;
            }
            int chromeW = Width - ClientSize.Width;
            int chromeH = Height - ClientSize.Height;
            float fitW = (workArea.Width - chromeW - 24f) / DesignWidth;
            float fitH = (workArea.Height - chromeH - 24f) / DesignHeight;
            float fit = Math.Min(fitW, fitH);
            if (fit < scale) scale = Math.Max(0.7f, fit);
            RebuildUi(scale);
            if (!_positioned)
            {
                _positioned = true;
                int x = workArea.Left + (workArea.Width - Width) / 2;
                int y = workArea.Top + (workArea.Height - Height) / 2;
                Location = new Point(x, y);
            }
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            RebuildUi(e.DeviceDpiNew / 96f);
            Location = e.SuggestedRectangle.Location;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                BeginInvoke(new MethodInvoker(delegate { _app.ResumeFromAdjustment(); }));
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_app != null) NativeMethods.SetDarkTitleBar(Handle, ThemeManager.IsDark);
        }
    }
}
