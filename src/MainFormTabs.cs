using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace WakeMouse
{
    internal sealed partial class MainForm
    {
        private static readonly MouseButtonFlags[] MouseChipFlags = new MouseButtonFlags[]
        {
            MouseButtonFlags.Left, MouseButtonFlags.Right, MouseButtonFlags.Middle,
            MouseButtonFlags.X1, MouseButtonFlags.X2, MouseButtonFlags.WheelUp, MouseButtonFlags.WheelDown
        };
        private static readonly string[] MouseChipNames = new string[]
        {
            "左键", "右键", "中键", "侧键1", "侧键2", "滚轮↑", "滚轮↓"
        };
        private static readonly int[] DurationChipSeconds = new int[] { 10, 30, 60, 300, 900, 3600 };
        private static readonly string[] DurationChipLabels = new string[] { "10 秒", "30 秒", "1 分", "5 分", "15 分", "1 小时" };

        private void BuildMotionTab(CardPanel card)
        {
            ThemePalette p = ThemeManager.Current;
            card.Controls.Add(MakeLabel(card, "运动方式", 13.3f, FontStyle.Regular, p.Ink, 24, 22, 108, 32));
            _motionSegment = MakeSegment(card, new string[] { "大圈转圈", "原地微动" }, 138, 22, 310, 32, "运动方式");
            _motionSegment.SelectedIndexChanged += OnMotionModeChanged;
            card.Controls.Add(_motionSegment);
            card.Controls.Add(MakeLabel(card, "大圈醒目；微动只在原地轻移几像素，更适合安静防闲置。",
                11.2f, FontStyle.Regular, p.Muted, 138, 58, 430, 20));

            _motionRadiusLabel = MakeLabel(card, "轨迹半径", 13.3f, FontStyle.Regular, p.Ink, 24, 96, 112, 40);
            card.Controls.Add(_motionRadiusLabel);
            _motionRadiusSlider = MakeSlider(card, 138, 96, 310, 40);
            _motionRadiusSlider.AccessibleName = "轨迹半径或微动幅度";
            _motionRadiusSlider.ValueChanged += OnMotionValueChanged;
            card.Controls.Add(_motionRadiusSlider);
            _motionRadiusValue = MakeLabel(card, "90 px", 13.2f, FontStyle.Bold, p.AccentDeep, 456, 96, 122, 40);
            _motionRadiusValue.TextAlign = ContentAlignment.MiddleRight;
            card.Controls.Add(_motionRadiusValue);

            _motionPeriodLabel = MakeLabel(card, "每圈用时", 13.3f, FontStyle.Regular, p.Ink, 24, 144, 112, 40);
            card.Controls.Add(_motionPeriodLabel);
            _motionPeriodSlider = MakeSlider(card, 138, 144, 310, 40);
            _motionPeriodSlider.AccessibleName = "每圈用时或微动周期";
            _motionPeriodSlider.ValueChanged += OnMotionValueChanged;
            card.Controls.Add(_motionPeriodSlider);
            _motionPeriodValue = MakeLabel(card, "2.8 秒", 13.2f, FontStyle.Bold, p.AccentDeep, 456, 144, 122, 40);
            _motionPeriodValue.TextAlign = ContentAlignment.MiddleRight;
            card.Controls.Add(_motionPeriodValue);

            card.Controls.Add(MakeLabel(card, "旋转方向", 13.3f, FontStyle.Regular, p.Ink, 24, 198, 112, 32));
            _directionSegment = MakeSegment(card, new string[] { "顺时针", "逆时针" }, 138, 198, 210, 32, "旋转方向");
            _directionSegment.SelectedIndexChanged += OnDirectionChanged;
            card.Controls.Add(_directionSegment);

            HintBox hint = MakeHint(card,
                "轨道从当前鼠标位置平滑入场，并自动收进屏幕工作区；半径过大时会按屏幕大小自动收紧。\n" +
                "倒计时结束后，按 F8 可临时暂停并调整；继续时会重新经过准备倒计时，从当前指针位置开始。",
                24, 272, 556, 86);
            card.Controls.Add(hint);
        }

        private void BuildDurationTab(CardPanel card)
        {
            ThemePalette p = ThemeManager.Current;
            card.Controls.Add(MakeLabel(card, "运行时长", 13.3f, FontStyle.Regular, p.Ink, 24, 22, 108, 32));
            _durationSegment = MakeSegment(card, new string[] { "不限时", "限时停止" }, 138, 22, 260, 32, "运行时长");
            _durationSegment.SelectedIndexChanged += OnDurationKindChanged;
            card.Controls.Add(_durationSegment);

            card.Controls.Add(MakeLabel(card, "持续时长", 13.3f, FontStyle.Regular, p.Ink, 24, 72, 108, 36));
            _durationInput = new BoxedTextBox();
            _durationInput.LayoutScale = _scale;
            _durationInput.BackColor = card.BackColor;
            _durationInput.MaxLength = 10;
            _durationInput.Bounds = R(138, 72, 130, 36);
            _durationInput.AccessibleName = "持续时长（秒）";
            _durationInput.ValueChanged += OnDurationInputChanged;
            card.Controls.Add(_durationInput);
            _durationUnitLabel = MakeLabel(card, "秒", 12.4f, FontStyle.Regular, p.Muted, 274, 72, 28, 36);
            card.Controls.Add(_durationUnitLabel);
            _durationValue = MakeLabel(card, "不限时", 13.0f, FontStyle.Bold, p.AccentDeep, 314, 72, 266, 36);
            _durationValue.TextAlign = ContentAlignment.MiddleRight;
            card.Controls.Add(_durationValue);

            _durationChips = new PillButton[DurationChipSeconds.Length];
            float cx = 138f;
            float[] widths = new float[] { 58f, 58f, 58f, 58f, 68f, 76f };
            for (int i = 0; i < DurationChipSeconds.Length; i++)
            {
                int seconds = DurationChipSeconds[i];
                PillButton chip = MakeButton(card, DurationChipLabels[i], PillStyle.Secondary, 11.3f, FontStyle.Regular,
                    cx, 122, widths[i], 28);
                chip.Click += delegate { ApplyDurationPreset(seconds); };
                card.Controls.Add(chip);
                _durationChips[i] = chip;
                cx += widths[i] + 6f;
            }

            card.Controls.Add(MakeLabel(card, "准备倒计时", 13.3f, FontStyle.Regular, p.Ink, 24, 166, 112, 36));
            _countdownInput = new BoxedTextBox();
            _countdownInput.LayoutScale = _scale;
            _countdownInput.BackColor = card.BackColor;
            _countdownInput.MaxLength = 10;
            _countdownInput.Bounds = R(138, 166, 130, 36);
            _countdownInput.AccessibleName = "准备倒计时（秒）";
            _countdownInput.ValueChanged += OnCountdownInputChanged;
            card.Controls.Add(_countdownInput);
            card.Controls.Add(MakeLabel(card, "秒", 12.4f, FontStyle.Regular, p.Muted, 274, 166, 28, 36));
            card.Controls.Add(MakeLabel(card, "0 = 松开输入后立即开始", 11.2f, FontStyle.Regular, p.Muted,
                318, 166, 262, 36));

            card.Controls.Add(MakeLabel(card, "停止后动作", 13.3f, FontStyle.Regular, p.Ink, 24, 220, 112, 32));
            _stopActionSegment = MakeSegment(card, new string[] { "返回主界面", "退出程序" }, 138, 220, 300, 32, "停止后动作");
            _stopActionSegment.SelectedIndexChanged += OnStopActionChanged;
            card.Controls.Add(_stopActionSegment);

            card.Controls.Add(MakeLabel(card, "结束提示音", 13.3f, FontStyle.Regular, p.Ink, 24, 266, 112, 32));
            _soundToggle = MakeToggle(card, 138, 270, "结束提示音");
            _soundToggle.CheckedChanged += OnSoundToggleChanged;
            card.Controls.Add(_soundToggle);
            card.Controls.Add(MakeLabel(card, "限时结束时播放系统提示音（默认关闭）", 11.4f, FontStyle.Regular, p.Muted,
                196, 266, 360, 32));

            HintBox hint = MakeHint(card,
                "持续时长输入 1 秒到约 68 年；输入 0 或选择不限时表示一直运行。\n" +
                "准备倒计时可输入 0 到任意秒数（0 = 立即开始），没有额外上限。\n" +
                "时长只累计真正转圈的时间；到达时限后按「停止后动作」执行；空闲值守不受此限时设置影响。",
                24, 312, 556, 86);
            card.Controls.Add(hint);
        }

        private void BuildExitTab(CardPanel card)
        {
            ThemePalette p = ThemeManager.Current;
            card.Controls.Add(MakeLabel(card, "鼠标移动退出", 13.0f, FontStyle.Regular, p.Ink, 24, 14, 124, 34));
            _mouseMoveToggle = MakeToggle(card, 148, 19, "鼠标移动退出");
            _mouseMoveToggle.CheckedChanged += OnMouseMoveToggleChanged;
            card.Controls.Add(_mouseMoveToggle);
            card.Controls.Add(MakeLabel(card, "超过", 11.6f, FontStyle.Regular, p.Muted, 212, 14, 44, 34));
            _mouseMoveThresholdSlider = MakeSlider(card, 252, 14, 206, 34);
            _mouseMoveThresholdSlider.Minimum = 1;
            _mouseMoveThresholdSlider.Maximum = 50;
            _mouseMoveThresholdSlider.Step = 1;
            _mouseMoveThresholdSlider.AccessibleName = "鼠标移动退出阈值（像素）";
            _mouseMoveThresholdSlider.ValueChanged += OnMouseMoveThresholdChanged;
            card.Controls.Add(_mouseMoveThresholdSlider);
            _mouseThresholdValue = MakeLabel(card, "4 px", 12.8f, FontStyle.Bold, p.AccentDeep, 464, 14, 114, 34);
            _mouseThresholdValue.TextAlign = ContentAlignment.MiddleRight;
            card.Controls.Add(_mouseThresholdValue);
            card.Controls.Add(MakeLabel(card, "超过该位移才判定为人工移动；关闭后碰到鼠标也不会停。",
                10.8f, FontStyle.Regular, p.Muted, 148, 48, 440, 18));

            card.Controls.Add(MakeLabel(card, "鼠标按键", 13.0f, FontStyle.Regular, p.Ink, 24, 78, 108, 32));
            _mouseButtonsSegment = MakeSegment(card, new string[] { "不响应", "任意键", "自定义" }, 138, 78, 300, 32, "鼠标按键退出规则");
            _mouseButtonsSegment.SelectedIndexChanged += OnMouseButtonsRuleChanged;
            card.Controls.Add(_mouseButtonsSegment);

            _mouseButtonChips = new ToggleChip[MouseChipFlags.Length];
            float cx = 138f;
            float[] widths = new float[] { 52f, 52f, 52f, 60f, 60f, 62f, 62f };
            for (int i = 0; i < _mouseButtonChips.Length; i++)
            {
                ToggleChip chip = new ToggleChip();
                chip.Text = MouseChipNames[i];
                chip.LayoutScale = _scale;
                chip.BackColor = p.Surface;
                chip.Bounds = R(cx, 116, widths[i], 27);
                chip.AccessibleName = "自定义鼠标按键：" + MouseChipNames[i];
                chip.CheckedChanged += OnMouseChipChanged;
                card.Controls.Add(chip);
                _mouseButtonChips[i] = chip;
                cx += widths[i] + 4f;
            }

            card.Controls.Add(MakeLabel(card, "键盘退出", 13.0f, FontStyle.Regular, p.Ink, 24, 156, 108, 32));
            _keyboardSegment = MakeSegment(card, new string[] { "不响应", "任意键", "指定按键" }, 138, 156, 300, 32, "键盘退出规则");
            _keyboardSegment.SelectedIndexChanged += OnKeyboardRuleChanged;
            card.Controls.Add(_keyboardSegment);

            _includeModifiersToggle = MakeToggle(card, 138, 198, "任意键包含修饰键");
            _includeModifiersToggle.CheckedChanged += OnIncludeModifiersChanged;
            card.Controls.Add(_includeModifiersToggle);
            _includeModifiersLabel = MakeLabel(card, "包含 Ctrl / Alt / Shift 等修饰键", 12.0f, FontStyle.Regular, p.Ink,
                192, 194, 360, 32);
            card.Controls.Add(_includeModifiersLabel);

            _keyChips = new KeyChipList();
            _keyChips.LayoutScale = _scale;
            _keyChips.BackColor = p.Surface;
            _keyChips.Bounds = R(138, 194, 326, 58);
            _keyChips.Changed += OnKeyChipsChanged;
            card.Controls.Add(_keyChips);
            _recordKeyButton = MakeButton(card, "录制按键", PillStyle.Secondary, 11.5f, FontStyle.Regular, 474, 198, 106, 32);
            _recordKeyButton.Click += delegate { CancelOrBeginKeyRecording(); };
            _toolTip.SetToolTip(_recordKeyButton, "点击后按下要作为退出条件的按键或组合键；再次点击取消录制。点击已添加的按键可以移除它。");
            card.Controls.Add(_recordKeyButton);

            card.Controls.Add(MakeLabel(card, "防误触确认", 13.0f, FontStyle.Regular, p.Ink, 24, 262, 110, 32));
            _confirmSegment = MakeSegment(card, new string[] { "立即生效", "按住 0.35 秒", "连按两次" }, 138, 262, 330, 32, "退出按键防误触确认方式");
            _confirmSegment.SelectedIndexChanged += OnConfirmModeChanged;
            card.Controls.Add(_confirmSegment);

            HintBox hint = MakeHint(card,
                "顶部设置的调整键与紧急停止键优先于退出规则，并会被程序接管；\n" +
                "“任意键”不会误触发它们；调整模式下所有退出检测自动暂停。\n" +
                "指定按键支持单键或 Ctrl / Alt / Shift 组合键，最多 8 个；点击已添加的按键可移除。",
                24, 312, 556, 88);
            card.Controls.Add(hint);
        }

        private void BuildGuardTab(CardPanel card)
        {
            ThemePalette p = ThemeManager.Current;
            card.Controls.Add(MakeLabel(card, "空闲值守", 13.2f, FontStyle.Regular, p.Ink, 24, 14, 110, 32));
            _guardToggle = MakeToggle(card, 138, 18, "空闲值守");
            _guardToggle.CheckedChanged += OnGuardToggleChanged;
            card.Controls.Add(_guardToggle);
            card.Controls.Add(MakeLabel(card, "主窗口收起后生效：空闲时自动开始，有输入自动暂停", 11.4f, FontStyle.Regular, p.Muted,
                194, 14, 390, 32));

            card.Controls.Add(MakeLabel(card, "空闲多久开始", 13.2f, FontStyle.Regular, p.Ink, 24, 54, 114, 36));
            _idleStartSlider = MakeSlider(card, 138, 54, 310, 36);
            _idleStartSlider.Minimum = 5;
            _idleStartSlider.Maximum = 600;
            _idleStartSlider.Step = 5;
            _idleStartSlider.AccessibleName = "空闲多久后自动开始（秒）";
            _idleStartSlider.ValueChanged += OnIdleStartChanged;
            card.Controls.Add(_idleStartSlider);
            _idleStartValue = MakeLabel(card, "30 秒", 13.2f, FontStyle.Bold, p.AccentDeep, 456, 54, 122, 36);
            _idleStartValue.TextAlign = ContentAlignment.MiddleRight;
            card.Controls.Add(_idleStartValue);

            card.Controls.Add(MakeLabel(card, "悬浮条", 13.2f, FontStyle.Regular, p.Ink, 24, 100, 66, 32));
            _barVisibleToggle = MakeToggle(card, 94, 104, "显示悬浮条");
            _barVisibleToggle.CheckedChanged += OnBarVisibleChanged;
            card.Controls.Add(_barVisibleToggle);
            card.Controls.Add(MakeLabel(card, "不透明度", 11.6f, FontStyle.Regular, p.Muted, 156, 100, 66, 32));
            _barOpacitySlider = MakeSlider(card, 226, 100, 198, 32);
            _barOpacitySlider.Minimum = 55;
            _barOpacitySlider.Maximum = 100;
            _barOpacitySlider.Step = 1;
            _barOpacitySlider.AccessibleName = "悬浮条不透明度";
            _barOpacitySlider.ValueChanged += OnBarOpacityChanged;
            card.Controls.Add(_barOpacitySlider);
            _barOpacityValue = MakeLabel(card, "94%", 12.8f, FontStyle.Bold, p.AccentDeep, 432, 100, 112, 32);
            _barOpacityValue.TextAlign = ContentAlignment.MiddleRight;
            card.Controls.Add(_barOpacityValue);

            card.Controls.Add(MakeLabel(card, "悬浮条位置", 13.2f, FontStyle.Regular, p.Ink, 24, 146, 110, 28));
            _barPositionGrid = new ChoiceGrid();
            _barPositionGrid.LayoutScale = _scale;
            _barPositionGrid.BackColor = p.Surface;
            _barPositionGrid.Bounds = R(138, 142, 420, 58);
            _barPositionGrid.Columns = 3;
            _barPositionGrid.Items = new string[] { "顶部居中", "底部居中", "左上角", "右上角", "左下角", "右下角" };
            _barPositionGrid.AccessibleName = "悬浮条位置";
            _barPositionGrid.SelectedIndexChanged += OnBarPositionChanged;
            card.Controls.Add(_barPositionGrid);

            card.Controls.Add(MakeLabel(card, "界面主题", 13.2f, FontStyle.Regular, p.Ink, 24, 214, 110, 32));
            _themeSegment = MakeSegment(card, new string[] { "跟随系统", "浅色", "深色" }, 138, 214, 300, 32, "界面主题");
            _themeSegment.SelectedIndexChanged += OnThemeChanged;
            card.Controls.Add(_themeSegment);

            card.Controls.Add(MakeLabel(card, "调整面板", 12.6f, FontStyle.Regular, p.Ink, 24, 262, 90, 34));
            _adjustHotkeyButton = MakeButton(card, "F8", PillStyle.Secondary, 12.5f, FontStyle.Bold, 138, 262, 160, 34);
            _adjustHotkeyButton.Click += delegate
            {
                if (_recordTarget == 2) EndKeyRecording(); else BeginKeyRecording(2);
            };
            card.Controls.Add(_adjustHotkeyButton);
            card.Controls.Add(MakeLabel(card, "紧急停止", 12.6f, FontStyle.Regular, p.Ink, 324, 262, 72, 34));
            _stopHotkeyButton = MakeButton(card, "Ctrl+Alt+Q", PillStyle.Secondary, 12.5f, FontStyle.Bold, 400, 262, 180, 34);
            _stopHotkeyButton.Click += delegate
            {
                if (_recordTarget == 3) EndKeyRecording(); else BeginKeyRecording(3);
            };
            card.Controls.Add(_stopHotkeyButton);
            card.Controls.Add(MakeLabel(card, "点击按键框后按下新按键；再次点击同一个按键框可取消录制。",
                10.8f, FontStyle.Regular, p.Muted, 138, 302, 420, 18));

            HintBox hint = MakeHint(card,
                "空闲值守与悬浮条设置会自动保存。即使关闭悬浮条，仍可用 " + AdjustKeyName + " 暂停/调整、用紧急停止键结束。\n" +
                "空闲值守会在主窗口收起后自动待命；关闭主窗口不会退出程序，可在托盘图标重新打开或选择退出。",
                24, 334, 556, 76);
            card.Controls.Add(hint);
        }

        private void BuildProfilesTab(CardPanel card)
        {
            ThemePalette p = ThemeManager.Current;
            card.Controls.Add(MakeLabel(card, "方案名称", 13.2f, FontStyle.Regular, p.Ink, 24, 18, 110, 36));
            _profileName = new BoxedTextBox();
            _profileName.LayoutScale = _scale;
            _profileName.BackColor = p.Surface;
            _profileName.Bounds = R(138, 18, 260, 36);
            _profileName.AccessibleName = "我的方案名称";
            card.Controls.Add(_profileName);
            _saveProfileButton = MakeButton(card, "保存为我的方案", PillStyle.Secondary, 12.2f, FontStyle.Bold, 408, 18, 166, 36);
            _saveProfileButton.Click += delegate { SaveProfileFromUi(); };
            card.Controls.Add(_saveProfileButton);

            card.Controls.Add(MakeLabel(card, "我的方案", 13.2f, FontStyle.Bold, p.Ink, 24, 68, 110, 24));
            _profilesList = new ListBox();
            _profilesList.BackColor = p.SurfaceAlt;
            _profilesList.ForeColor = p.Ink;
            _profilesList.BorderStyle = BorderStyle.FixedSingle;
            _profilesList.Font = UiDrawing.Font(12.5f * _scale, FontStyle.Regular);
            _profilesList.IntegralHeight = false;
            _profilesList.Bounds = R(138, 68, 436, 132);
            _profilesList.AccessibleName = "我的方案列表";
            _profilesList.DoubleClick += delegate { ApplySelectedProfile(); };
            card.Controls.Add(_profilesList);

            _applyProfileButton = MakeButton(card, "应用所选方案", PillStyle.Secondary, 12.2f, FontStyle.Regular, 138, 210, 142, 34);
            _applyProfileButton.Click += delegate { ApplySelectedProfile(); };
            card.Controls.Add(_applyProfileButton);
            _deleteProfileButton = MakeButton(card, "删除所选", PillStyle.Secondary, 12.2f, FontStyle.Regular, 290, 210, 142, 34);
            _deleteProfileButton.Click += delegate { DeleteSelectedProfile(); };
            card.Controls.Add(_deleteProfileButton);

            _importButton = MakeButton(card, "导入配置…", PillStyle.Secondary, 12.0f, FontStyle.Regular, 138, 268, 130, 34);
            _importButton.Click += delegate { ImportSettingsFromFile(); };
            card.Controls.Add(_importButton);
            _exportButton = MakeButton(card, "导出配置…", PillStyle.Secondary, 12.0f, FontStyle.Regular, 278, 268, 130, 34);
            _exportButton.Click += delegate { ExportSettingsToFile(); };
            card.Controls.Add(_exportButton);
            _resetButton = MakeButton(card, "恢复默认设置", PillStyle.Secondary, 12.0f, FontStyle.Regular, 418, 268, 156, 34);
            _resetButton.Click += delegate { ResetAllSettings(); };
            card.Controls.Add(_resetButton);

            HintBox hint = MakeHint(card,
                "「小胶囊模式」会把主界面收起为悬浮胶囊，一键按当前设置运行。\n" +
                "自定义方案与普通设置会自动保存；导入配置会替换当前设置，建议先导出备份。\n" +
                "所有数据只保存在本机，不会上传。",
                24, 320, 556, 86);
            card.Controls.Add(hint);
        }

        private void RefreshProfilesList(int selectIndex)
        {
            if (_profilesList == null) return;
            _profilesList.BeginUpdate();
            _profilesList.Items.Clear();
            if (_app.Config != null && _app.Config.Profiles != null)
            {
                foreach (ProfileEntry entry in _app.Config.Profiles) _profilesList.Items.Add(entry.Name);
            }
            _profilesList.EndUpdate();
            if (_profilesList.Items.Count > 0)
            {
                if (selectIndex < 0 || selectIndex >= _profilesList.Items.Count) selectIndex = 0;
                _profilesList.SelectedIndex = selectIndex;
            }
        }

        private void SaveProfileFromUi()
        {
            string name = _profileName.Value.Trim();
            if (name.Length == 0)
            {
                MessageBox.Show(this, "请先输入一个方案名称。", "不眠鼠", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (name.Length > 24) name = name.Substring(0, 24);
            WakeConfig config = _app.Config;
            int existing = -1;
            for (int i = 0; i < config.Profiles.Count; i++)
            {
                if (string.Equals(config.Profiles[i].Name, name, StringComparison.OrdinalIgnoreCase)) { existing = i; break; }
            }
            AppSettings copy = S.Clone();
            copy.Normalize();
            if (existing >= 0)
            {
                config.Profiles[existing].Settings = copy;
            }
            else
            {
                config.Profiles.Add(new ProfileEntry(name, copy));
                existing = config.Profiles.Count - 1;
            }
            _app.SaveConfigNow();
            _profileName.Value = "";
            RefreshProfilesList(existing);
        }

        private void ApplySelectedProfile()
        {
            int index = _profilesList == null ? -1 : _profilesList.SelectedIndex;
            if (index < 0) return;
            _app.ApplyProfileByIndex(index);
        }

        private void DeleteSelectedProfile()
        {
            int index = _profilesList == null ? -1 : _profilesList.SelectedIndex;
            if (index < 0) return;
            if (_app.Config.Profiles == null || index >= _app.Config.Profiles.Count) return;
            string name = _app.Config.Profiles[index].Name;
            if (MessageBox.Show(this, "删除方案“" + name + "”吗？", "不眠鼠", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }
            _app.Config.Profiles.RemoveAt(index);
            _app.SaveConfigNow();
            RefreshProfilesList(-1);
        }

        private void ImportSettingsFromFile()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "导入 WakeMouse 设置";
                dialog.Filter = "WakeMouse 设置 (*.json)|*.json|所有文件 (*.*)|*.*";
                dialog.CheckFileExists = true;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    AppSettings imported = ConfigStore.ImportSettings(dialog.FileName);
                    _app.ApplySettingsObject(imported);
                }
                catch (Exception exception)
                {
                    MessageBox.Show(this, "导入失败：\n" + exception.Message, "不眠鼠", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void ExportSettingsToFile()
        {
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "导出 WakeMouse 设置";
                dialog.Filter = "WakeMouse 设置 (*.json)|*.json";
                dialog.FileName = "WakeMouse-settings.json";
                dialog.OverwritePrompt = true;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    ConfigStore.ExportSettings(S, dialog.FileName);
                    MessageBox.Show(this, "设置已导出：\n" + dialog.FileName, "不眠鼠", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception exception)
                {
                    MessageBox.Show(this, "导出失败：\n" + exception.Message, "不眠鼠", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void ResetAllSettings()
        {
            if (MessageBox.Show(this, "恢复所有设置为默认值？\n自定义方案会保留，当前的界面主题、快捷键等会恢复默认。", "不眠鼠",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }
            _app.ApplySettingsObject(new AppSettings());
        }

        // -----------------------------------------------------------------------------
        // Tab 1 handlers
        // -----------------------------------------------------------------------------
        private void OnMotionModeChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.Motion = _motionSegment.SelectedIndex == 1 ? MotionKind.Micro : MotionKind.Circle;
            _loading = true;
            SetMotionSliderValues();
            _loading = false;
            UpdateValueLabels();
            OnSettingsChangedOnly();
        }

        private void OnMotionValueChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            if (sender == _motionRadiusSlider)
            {
                if (S.Motion == MotionKind.Micro) S.MicroRadiusDips = (int)Math.Round(_motionRadiusSlider.Value);
                else S.RadiusDips = (int)Math.Round(_motionRadiusSlider.Value);
            }
            else if (sender == _motionPeriodSlider)
            {
                if (S.Motion == MotionKind.Micro) S.MicroPeriodSeconds = Math.Round(_motionPeriodSlider.Value, 1);
                else S.PeriodSeconds = Math.Round(_motionPeriodSlider.Value, 1);
            }
            UpdateValueLabels();
            OnSettingsChangedOnly();
        }

        private void OnDirectionChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.Clockwise = _directionSegment.SelectedIndex == 0;
            OnSettingsChangedOnly();
        }

        // -----------------------------------------------------------------------------
        // Tab 2 handlers
        // -----------------------------------------------------------------------------
        private void OnDurationKindChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.DurationKind = _durationSegment.SelectedIndex == 1 ? DurationMode.Timed : DurationMode.Unlimited;
            if (S.DurationKind == DurationMode.Timed)
            {
                if (S.DurationSeconds < AppSettings.MinDurationSeconds) S.DurationSeconds = 600;
                _loading = true;
                _durationInput.Value = S.DurationSeconds.ToString(CultureInfo.InvariantCulture);
                _loading = false;
            }
            else
            {
                _loading = true;
                _durationInput.Value = "0";
                _loading = false;
            }
            UpdateDynamicStates();
            UpdateValueLabels();
            OnSettingsChangedOnly();
        }

        private void OnDurationInputChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            int seconds;
            if (!int.TryParse(_durationInput.Value.Trim(), NumberStyles.None,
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
            UpdateValueLabels();
            UpdateDynamicStates();
            OnSettingsChangedOnly();
        }

        private void OnCountdownInputChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            int seconds;
            if (!int.TryParse(_countdownInput.Value.Trim(), NumberStyles.None,
                CultureInfo.InvariantCulture, out seconds)) return;
            S.CountdownSeconds = seconds;
            UpdateValueLabels();
            OnSettingsChangedOnly();
        }

        private void ApplyDurationPreset(int seconds)
        {
            S.DurationKind = DurationMode.Timed;
            S.DurationSeconds = Math.Max(AppSettings.MinDurationSeconds, seconds);
            _loading = true;
            _durationSegment.SetSelectedSilently(1);
            _durationInput.Value = S.DurationSeconds.ToString(CultureInfo.InvariantCulture);
            _loading = false;
            UpdateDynamicStates();
            UpdateValueLabels();
            OnSettingsChangedOnly();
        }

        private void OnStopActionChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.StopAction = _stopActionSegment.SelectedIndex == 1 ? AfterStopAction.StopAndExit : AfterStopAction.StopToMain;
            OnSettingsChangedOnly();
        }

        private void OnSoundToggleChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.CompletionSound = _soundToggle.Checked;
            OnSettingsChangedOnly();
        }

        // -----------------------------------------------------------------------------
        // Tab 3 handlers
        // -----------------------------------------------------------------------------
        private void OnMouseMoveToggleChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.MouseMoveExitEnabled = _mouseMoveToggle.Checked;
            UpdateDynamicStates();
            OnSettingsChangedOnly();
        }

        private void OnMouseMoveThresholdChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.MouseMoveThresholdPx = (int)Math.Round(_mouseMoveThresholdSlider.Value);
            UpdateValueLabels();
            OnSettingsChangedOnly();
        }

        private void OnMouseButtonsRuleChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.MouseButtonsRule = (MouseButtonsMode)Math.Max(0, Math.Min(2, _mouseButtonsSegment.SelectedIndex));
            if (S.MouseButtonsRule == MouseButtonsMode.Any) S.MouseButtons = MouseButtonFlags.All;
            else if (S.MouseButtonsRule == MouseButtonsMode.Custom && S.MouseButtons == MouseButtonFlags.None)
            {
                S.MouseButtons = MouseButtonFlags.Left | MouseButtonFlags.Right;
            }
            UpdateDynamicStates();
            OnSettingsChangedOnly();
        }

        private void OnMouseChipChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            MouseButtonFlags flags = MouseButtonFlags.None;
            for (int i = 0; i < _mouseButtonChips.Length; i++)
            {
                if (_mouseButtonChips[i].Checked) flags |= MouseChipFlags[i];
            }
            S.MouseButtons = flags;
            if (flags == MouseButtonFlags.None)
            {
                S.MouseButtonsRule = MouseButtonsMode.Off;
                _loading = true;
                _mouseButtonsSegment.SetSelectedSilently(0);
                _loading = false;
            }
            else
            {
                S.MouseButtonsRule = MouseButtonsMode.Custom;
            }
            UpdateDynamicStates();
            OnSettingsChangedOnly();
        }

        private void OnKeyboardRuleChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.KeyboardRule = (KeyboardExitMode)Math.Max(0, Math.Min(2, _keyboardSegment.SelectedIndex));
            if (_recordTarget == 1) EndKeyRecording();
            UpdateDynamicStates();
            OnSettingsChangedOnly();
        }

        private void OnIncludeModifiersChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.AnyKeyIncludeModifiers = _includeModifiersToggle.Checked;
            OnSettingsChangedOnly();
        }

        private void OnConfirmModeChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.Confirm = (ConfirmMode)Math.Max(0, Math.Min(2, _confirmSegment.SelectedIndex));
            OnSettingsChangedOnly();
        }

        private void OnKeyChipsChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            _app.MarkSettingsEdited();
        }

        // -----------------------------------------------------------------------------
        // Tab 4 handlers
        // -----------------------------------------------------------------------------
        private void OnGuardToggleChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.IdleGuardEnabled = _guardToggle.Checked;
            UpdateDynamicStates();
            OnSettingsChangedOnly();
            _app.OnGuardSettingChangedFromUi();
        }

        private void OnIdleStartChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.IdleStartSeconds = (int)Math.Round(_idleStartSlider.Value);
            UpdateValueLabels();
            OnSettingsChangedOnly();
        }

        private void OnBarVisibleChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.FloatingBarVisible = _barVisibleToggle.Checked;
            UpdateDynamicStates();
            OnSettingsChangedOnly();
        }

        private void OnBarOpacityChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.FloatingBarOpacity = (int)Math.Round(_barOpacitySlider.Value);
            UpdateValueLabels();
            OnSettingsChangedOnly();
        }

        private void OnBarPositionChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.BarPlacement = (BarPosition)Math.Max(0, Math.Min(5, _barPositionGrid.SelectedIndex));
            OnSettingsChangedOnly();
        }

        private void OnThemeChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            S.Theme = (ThemeMode)Math.Max(0, Math.Min(2, _themeSegment.SelectedIndex));
            RequestUiRefresh();
        }
    }
}
