using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Windows.Forms;

namespace WakeMouse
{
    /// <summary>
    /// The running status capsule. It is topmost, transparent to mouse input and never activates.
    /// Its pixels are pushed with UpdateLayeredWindow through an HBITMAP memory DC.
    /// </summary>
    internal sealed class FloatingBar : Form
    {
        private const float WindowWidthDip = 384f;
        private const float WindowHeightDip = 100f;
        private const float CardLeftDip = 14f;
        private const float CardTopDip = 12f;
        private const float CardWidthDip = 356f;
        private const float CardHeightDip = 68f;
        private const float EdgeMarginDip = 12f;
        private const int WsExTransparent = 0x00000020;
        private const int WsExToolWindow = 0x00000080;
        private const int WsExLayered = 0x00080000;
        private const int WsExNoActivate = 0x08000000;

        private enum BarMode { None, Countdown, Running, Guard }

        private float _scale = 1f;
        private Rectangle _workArea;
        private BarPosition _position = BarPosition.TopCenter;
        private int _opacityPercent = 94;
        private int _windowX;
        private int _windowY;
        private int _canvasWidth;
        private int _canvasHeight;
        private Bitmap _canvas;
        private bool _configured;
        private bool _allowClose;

        private BarMode _mode = BarMode.None;
        private bool _countdownWaiting;
        private double _countdownRemaining;
        private double _countdownTotal;
        private bool _runningTimed;
        private double _runningRemaining;
        private double _heading;
        private double _directionSign = 1.0;
        private string _hint = "";
        private string _adjustKeyLabel = "F8";

        public FloatingBar()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ControlBox = false;
            MinimizeBox = false;
            MaximizeBox = false;
            Text = "不眠鼠 WakeMouse";
            BackColor = Color.Black;
            Cursor = Cursors.Default;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WsExLayered | WsExTransparent | WsExNoActivate | WsExToolWindow;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.SetTopMost(Handle);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowClose) { e.Cancel = true; return; }
            base.OnFormClosing(e);
        }

        public void Configure(MonitorContext monitor, BarPosition position, int opacityPercent)
        {
            _workArea = monitor.WorkArea;
            _position = position;
            _opacityPercent = Math.Max(55, Math.Min(100, opacityPercent));
            float scale = (float)(monitor.Dpi / 96.0);
            if (!float.IsNaN(scale) && scale > 0.5f)
            {
                float maxByWidth = _workArea.Width / (WindowWidthDip + 24f);
                float maxByHeight = _workArea.Height / (WindowHeightDip + 24f);
                scale = Math.Min(scale, Math.Min(maxByWidth, maxByHeight));
            }
            else
            {
                scale = 1f;
            }
            if (scale < 0.4f) scale = 0.4f;
            _scale = scale;
            _canvasWidth = Math.Max(1, (int)Math.Round(WindowWidthDip * scale));
            _canvasHeight = Math.Max(1, (int)Math.Round(WindowHeightDip * scale));
            int margin = (int)Math.Round(EdgeMarginDip * scale);
            int left = _workArea.Left;
            int top = _workArea.Top;
            int right = _workArea.Right;
            int bottom = _workArea.Bottom;
            switch (_position)
            {
                case BarPosition.BottomCenter:
                    _windowX = left + (_workArea.Width - _canvasWidth) / 2;
                    _windowY = bottom - _canvasHeight - margin;
                    break;
                case BarPosition.TopLeft:
                    _windowX = left + margin;
                    _windowY = top + margin;
                    break;
                case BarPosition.TopRight:
                    _windowX = right - _canvasWidth - margin;
                    _windowY = top + margin;
                    break;
                case BarPosition.BottomLeft:
                    _windowX = left + margin;
                    _windowY = bottom - _canvasHeight - margin;
                    break;
                case BarPosition.BottomRight:
                    _windowX = right - _canvasWidth - margin;
                    _windowY = bottom - _canvasHeight - margin;
                    break;
                default:
                    _windowX = left + (_workArea.Width - _canvasWidth) / 2;
                    _windowY = top + margin;
                    break;
            }
            if (_windowX < left) _windowX = left;
            if (_windowY < top) _windowY = top;
            if (_windowX + _canvasWidth > right) _windowX = Math.Max(left, right - _canvasWidth);
            if (_windowY + _canvasHeight > bottom) _windowY = Math.Max(top, bottom - _canvasHeight);
            _configured = true;
            if (IsHandleCreated) PositionWindow();
        }

        public void SetAdjustKeyLabel(string label)
        {
            if (!string.IsNullOrEmpty(label)) _adjustKeyLabel = label;
        }

        public void ShowCountdown(double remainingSeconds, double totalSeconds, bool waiting)
        {
            _mode = BarMode.Countdown;
            _countdownRemaining = remainingSeconds;
            _countdownTotal = totalSeconds;
            _countdownWaiting = waiting;
            PresentBar();
        }

        public void ShowRunning(bool timed, double remainingSeconds, double heading, double directionSign, string hint)
        {
            _mode = BarMode.Running;
            _runningTimed = timed;
            _runningRemaining = remainingSeconds;
            _heading = heading;
            _directionSign = directionSign;
            _hint = hint ?? "";
            PresentBar();
        }

        public void ShowGuard(double heading, double directionSign, string hint)
        {
            _mode = BarMode.Guard;
            _heading = heading;
            _directionSign = directionSign;
            _hint = hint ?? "";
            PresentBar();
        }

        public void HideBar()
        {
            _mode = BarMode.None;
            if (Visible) Hide();
        }

        private void PresentBar()
        {
            if (!_configured) return;
            if (!IsHandleCreated)
            {
                Location = new Point(_windowX, _windowY);
                Size = new Size(_canvasWidth, _canvasHeight);
            }
            if (!Visible)
            {
                Show();
                NativeMethods.SetTopMost(Handle);
            }
            PositionWindow();
            Render();
        }

        private void PositionWindow()
        {
            // UpdateLayeredWindow moves and sizes the window atomically; this is only
            // needed if the handle was created before a new configuration.
            if (!IsHandleCreated) return;
        }

        private void EnsureCanvas()
        {
            if (_canvas == null || _canvas.Width != _canvasWidth || _canvas.Height != _canvasHeight)
            {
                if (_canvas != null) _canvas.Dispose();
                _canvas = new Bitmap(Math.Max(1, _canvasWidth), Math.Max(1, _canvasHeight), PixelFormat.Format32bppPArgb);
            }
        }

        private void Render()
        {
            if (!_configured || !IsHandleCreated || _canvasWidth <= 0 || _canvasHeight <= 0) return;
            EnsureCanvas();
            using (Graphics g = Graphics.FromImage(_canvas))
            {
                g.Clear(Color.Transparent);
                UiDrawing.ConfigureQuality(g);
                DrawBar(g);
                g.Flush(FlushIntention.Sync);
            }
            int errorCode;
            int alpha = (int)Math.Round(255.0 * _opacityPercent / 100.0);
            NativeMethods.UpdateLayeredBitmap(Handle, _canvas, _windowX, _windowY, alpha, out errorCode);
        }

        private static string FormatRemaining(double seconds)
        {
            int total = Math.Max(0, (int)Math.Ceiling(seconds - 0.0001));
            int hours = total / 3600;
            int minutes = (total % 3600) / 60;
            int secs = total % 60;
            if (hours > 0) return string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", hours, minutes, secs);
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", minutes, secs);
        }

        private void DrawBar(Graphics g)
        {
            float s = _scale;
            float cardX = CardLeftDip * s;
            float cardY = CardTopDip * s;
            float cardW = CardWidthDip * s;
            float cardH = CardHeightDip * s;
            RectangleF card = new RectangleF(cardX, cardY, cardW, cardH);
            float cardRadius = cardH / 2f;
            for (int layer = 4; layer >= 1; layer--)
            {
                float spread = layer * 1.7f * s;
                RectangleF shadowRect = RectangleF.Inflate(card, spread, spread);
                shadowRect.Y += 3.0f * s;
                using (GraphicsPath shadowPath = UiDrawing.RoundedRect(shadowRect, shadowRect.Height / 2f))
                using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(12, 0, 0, 0)))
                {
                    g.FillPath(shadowBrush, shadowPath);
                }
            }
            using (GraphicsPath cardPath = UiDrawing.RoundedRect(card, cardRadius))
            {
                using (LinearGradientBrush background = new LinearGradientBrush(
                    new RectangleF(card.X, card.Y - 1f, card.Width, card.Height + 2f),
                    HeroPalette.Top, HeroPalette.Bottom, 90f))
                {
                    g.FillPath(background, cardPath);
                }
                using (Pen border = new Pen(Color.FromArgb(36, 255, 255, 255), Math.Max(1f, 1f * s)))
                {
                    g.DrawPath(border, cardPath);
                }
            }

            float ringCx = cardX + 36f * s;
            float ringCy = cardY + cardH / 2f;
            float ringR = 13.0f * s;
            float textX = cardX + 66f * s;
            float textW = cardW - 66f * s - 16f * s;
            string title;
            string subtitle;
            if (_mode == BarMode.Countdown)
            {
                if (_countdownWaiting)
                {
                    title = "请松开鼠标和键盘";
                    subtitle = "松开后自动开始 · 按 " + _adjustKeyLabel + " 调整";
                    DrawWaitingRing(g, ringCx, ringCy, ringR);
                }
                else
                {
                    int secondsLeft = Math.Max(1, (int)Math.Ceiling(_countdownRemaining - 0.0001));
                    title = "即将开始转圈";
                    subtitle = TimeText.Compact(secondsLeft) + " 后开始 · 按 " + _adjustKeyLabel + " 可调整";
                    DrawCountdownRing(g, ringCx, ringCy, ringR, secondsLeft);
                }
            }
            else if (_mode == BarMode.Guard)
            {
                title = "空闲值守中";
                subtitle = string.IsNullOrEmpty(_hint) ? "有输入会自动暂停 · 按 " + _adjustKeyLabel + " 调整" : _hint;
                DrawActiveRing(g, ringCx, ringCy, ringR, _heading, _directionSign, true);
            }
            else
            {
                title = _runningTimed ? "正在转圈 · 还剩 " + FormatRemaining(_runningRemaining) : "正在转圈 · 不限时";
                subtitle = string.IsNullOrEmpty(_hint) ? "按 " + _adjustKeyLabel + " 调整" : _hint;
                DrawActiveRing(g, ringCx, ringCy, ringR, _heading, _directionSign, true);
            }

            Font titleFont = UiDrawing.Font(15.5f * s, FontStyle.Bold);
            Font bodyFont = UiDrawing.Font(11.2f * s, FontStyle.Regular);
            using (SolidBrush titleBrush = new SolidBrush(HeroPalette.Text))
            using (SolidBrush subtitleBrush = new SolidBrush(HeroPalette.Muted))
            using (StringFormat format = UiDrawing.TypographicFormat(StringAlignment.Near, StringAlignment.Center))
            {
                g.DrawString(title, titleFont, titleBrush, new RectangleF(textX, cardY + 10f * s, textW, 25f * s), format);
                g.DrawString(subtitle, bodyFont, subtitleBrush, new RectangleF(textX, cardY + 35f * s, textW, 20f * s), format);
            }
        }

        private void DrawRingTrack(Graphics g, float cx, float cy, float radius, int alpha, float width)
        {
            using (Pen track = new Pen(Color.FromArgb(alpha, 255, 255, 255), width))
            {
                g.DrawEllipse(track, cx - radius, cy - radius, radius * 2f, radius * 2f);
            }
        }

        private void DrawCountdownRing(Graphics g, float cx, float cy, float radius, int secondsLeft)
        {
            float s = _scale;
            DrawRingTrack(g, cx, cy, radius, 34, 3.0f * s);
            double progress = _countdownTotal > 0 ? 1.0 - _countdownRemaining / _countdownTotal : 0.0;
            if (progress < 0.0) progress = 0.0;
            if (progress > 1.0) progress = 1.0;
            if (progress > 0.005)
            {
                using (LinearGradientBrush accent = new LinearGradientBrush(
                    new RectangleF(cx - radius, cy - radius, radius * 2f, radius * 2f),
                    HeroPalette.Accent, HeroPalette.AccentBright, 45f))
                using (Pen arcPen = new Pen(accent, 3.2f * s))
                {
                    arcPen.StartCap = LineCap.Round;
                    arcPen.EndCap = LineCap.Round;
                    g.DrawArc(arcPen, cx - radius, cy - radius, radius * 2f, radius * 2f, -90f, (float)(360.0 * progress));
                }
            }
            using (SolidBrush numberBrush = new SolidBrush(HeroPalette.Text))
            using (StringFormat centered = UiDrawing.TypographicFormat(StringAlignment.Center, StringAlignment.Center))
            {
                Font numberFont = UiDrawing.Font(14.5f * s, FontStyle.Bold);
                RectangleF numberRect = new RectangleF(cx - radius, cy - radius - 0.5f * s, radius * 2f, radius * 2f);
                string number = secondsLeft <= 99 ? secondsLeft.ToString(CultureInfo.InvariantCulture) : "…";
                g.DrawString(number, numberFont, numberBrush, numberRect, centered);
            }
        }

        private void DrawWaitingRing(Graphics g, float cx, float cy, float radius)
        {
            float s = _scale;
            using (Pen track = new Pen(Color.FromArgb(150, HeroPalette.Accent), 3.2f * s))
            {
                g.DrawEllipse(track, cx - radius, cy - radius, radius * 2f, radius * 2f);
            }
            using (SolidBrush brush = new SolidBrush(HeroPalette.Accent))
            {
                float barW = 2.8f * s;
                float barH = 9.0f * s;
                float gap = 2.8f * s;
                using (GraphicsPath left = UiDrawing.RoundedRect(
                    new RectangleF(cx - gap / 2f - barW, cy - barH / 2f, barW, barH), barW / 2f))
                using (GraphicsPath right = UiDrawing.RoundedRect(
                    new RectangleF(cx + gap / 2f, cy - barH / 2f, barW, barH), barW / 2f))
                {
                    g.FillPath(brush, left);
                    g.FillPath(brush, right);
                }
            }
        }

        private void DrawActiveRing(Graphics g, float cx, float cy, float radius, double heading, double directionSign, bool showDot)
        {
            float s = _scale;
            DrawRingTrack(g, cx, cy, radius, 32, 2.8f * s);
            if (!showDot) return;
            float trailAngle = (float)(heading - directionSign * 0.55);
            float trailX = cx + radius * (float)Math.Cos(trailAngle);
            float trailY = cy + radius * (float)Math.Sin(trailAngle);
            using (SolidBrush trail = new SolidBrush(Color.FromArgb(110, HeroPalette.Accent)))
            {
                float trailRadius = 1.7f * s;
                g.FillEllipse(trail, trailX - trailRadius, trailY - trailRadius, trailRadius * 2f, trailRadius * 2f);
            }
            float dotX = cx + radius * (float)Math.Cos(heading);
            float dotY = cy + radius * (float)Math.Sin(heading);
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(48, HeroPalette.Accent)))
            {
                float glowRadius = 7.0f * s;
                g.FillEllipse(glow, dotX - glowRadius, dotY - glowRadius, glowRadius * 2f, glowRadius * 2f);
            }
            using (SolidBrush dot = new SolidBrush(HeroPalette.AccentBright))
            {
                float dotRadius = 3.2f * s;
                g.FillEllipse(dot, dotX - dotRadius, dotY - dotRadius, dotRadius * 2f, dotRadius * 2f);
            }
            using (SolidBrush center = new SolidBrush(Color.FromArgb(135, HeroPalette.Accent)))
            {
                float centerRadius = 1.7f * s;
                g.FillEllipse(center, cx - centerRadius, cy - centerRadius, centerRadius * 2f, centerRadius * 2f);
            }
        }

        public void ClosePermanently()
        {
            _allowClose = true;
            try { Close(); }
            catch (Exception) { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _canvas != null)
            {
                _canvas.Dispose();
                _canvas = null;
            }
            base.Dispose(disposing);
        }
    }
}
