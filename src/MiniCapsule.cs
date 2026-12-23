using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace WakeMouse
{
    /// <summary>
    /// A small interactive topmost capsule shown while in capsule mode. It displays the
    /// current configuration and offers a single click to run it. During a run the ordinary
    /// click-through status bar is used, and this capsule stays hidden.
    /// </summary>
    internal sealed class MiniCapsuleForm : Form
    {
        private const float WindowWidthDip = 456f;
        private const float WindowHeightDip = 100f;
        private const float CardLeftDip = 14f;
        private const float CardTopDip = 12f;
        private const float CardWidthDip = 428f;
        private const float CardHeightDip = 72f;
        private const float EdgeMarginDip = 12f;

        private const float ButtonWidthDip = 88f;
        private const float ExpandWidthDip = 48f;
        private const float ButtonGapDip = 8f;
        private const float ButtonHeightDip = 40f;
        private const float ButtonRightMarginDip = 12f;

        private const int WsExToolWindow = 0x00000080;
        private const int WsExLayered = 0x00080000;
        private const int WsExNoActivate = 0x08000000;

        private readonly AppController _app;
        private float _scale = 1f;
        private int _canvasWidth;
        private int _canvasHeight;
        private int _windowX;
        private int _windowY;
        private Bitmap _canvas;
        private bool _configured;
        private bool _allowClose;
        private string _summary = "";

        private int _hoverTarget;   // 0 none, 1 run, 2 expand, 3 capsule body
        private int _pressedTarget;
        private bool _dragging;
        private Point _dragStartCursor;
        private int _dragStartX;
        private int _dragStartY;

        public MiniCapsuleForm(AppController app)
        {
            _app = app;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ControlBox = false;
            MinimizeBox = false;
            MaximizeBox = false;
            KeyPreview = false;
            TabStop = false;
            Text = "不眠鼠快捷胶囊";
            BackColor = Color.Black;
            Cursor = Cursors.Default;
            AccessibleName = "不眠鼠快捷胶囊";
            AccessibleDescription = "点击“一键运行”按当前设置开始；可拖动胶囊改变位置。";
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WsExLayered | WsExNoActivate | WsExToolWindow;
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

        /// <summary>Shows the idle launcher. Must only be called from the UI thread.</summary>
        public void ShowLauncher(MonitorContext monitor, BarPosition placement, int savedX, int savedY, string summary)
        {
            _summary = summary ?? "";
            ConfigureLayout(monitor, placement, savedX, savedY);
            if (!IsHandleCreated)
            {
                Location = new Point(_windowX, _windowY);
                Size = new Size(_canvasWidth, _canvasHeight);
            }
            else
            {
                Location = new Point(_windowX, _windowY);
                Size = new Size(_canvasWidth, _canvasHeight);
            }
            if (!Visible)
            {
                Show();
                NativeMethods.SetTopMost(Handle);
            }
            Render();
        }

        /// <summary>Updates the one-line settings summary without moving an already visible capsule.</summary>
        public void SetSummary(string summary)
        {
            summary = summary ?? "";
            if (string.Equals(_summary, summary, StringComparison.Ordinal)) return;
            _summary = summary;
            if (Visible) Render();
        }

        public void HideCapsule()
        {
            if (Visible) Hide();
            _hoverTarget = 0;
            _pressedTarget = 0;
            _dragging = false;
        }

        private void ConfigureLayout(MonitorContext monitor, BarPosition placement, int savedX, int savedY)
        {
            Rectangle work = monitor.WorkArea;
            float scale = (float)(monitor.Dpi / 96.0);
            if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0.5f) scale = 1f;
            float maxByWidth = work.Width / (WindowWidthDip + 24f);
            float maxByHeight = work.Height / (WindowHeightDip + 24f);
            scale = Math.Min(scale, Math.Min(maxByWidth, maxByHeight));
            if (scale < 0.4f) scale = 0.4f;
            _scale = scale;
            _canvasWidth = Math.Max(1, (int)Math.Round(WindowWidthDip * scale));
            _canvasHeight = Math.Max(1, (int)Math.Round(WindowHeightDip * scale));

            Rectangle virtualScreen = SystemInformation.VirtualScreen;
            bool restored = false;
            if (savedX != int.MinValue && savedY != int.MinValue)
            {
                Rectangle candidate = new Rectangle(savedX, savedY, _canvasWidth, _canvasHeight);
                Rectangle overlap = Rectangle.Intersect(candidate, virtualScreen);
                if (overlap.Width >= Math.Min(_canvasWidth, (int)Math.Round(80 * scale)) &&
                    overlap.Height >= Math.Min(_canvasHeight, (int)Math.Round(32 * scale)))
                {
                    _windowX = savedX;
                    _windowY = savedY;
                    restored = true;
                }
            }
            if (!restored) placedBySettings(work, placement);

            if (_windowX < virtualScreen.Left) _windowX = virtualScreen.Left;
            if (_windowY < virtualScreen.Top) _windowY = virtualScreen.Top;
            if (_windowX + _canvasWidth > virtualScreen.Right) _windowX = virtualScreen.Right - _canvasWidth;
            if (_windowY + _canvasHeight > virtualScreen.Bottom) _windowY = virtualScreen.Bottom - _canvasHeight;
            _configured = true;
        }

        private void placedBySettings(Rectangle work, BarPosition placement)
        {
            int margin = (int)Math.Round(EdgeMarginDip * _scale);
            int left = work.Left;
            int top = work.Top;
            int right = work.Right;
            int bottom = work.Bottom;
            switch (placement)
            {
                case BarPosition.BottomCenter:
                    _windowX = left + (work.Width - _canvasWidth) / 2;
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
                    _windowX = left + (work.Width - _canvasWidth) / 2;
                    _windowY = top + margin;
                    break;
            }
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
            if (!_configured || !IsHandleCreated || _canvasWidth <= 0 || _canvasHeight <= 0 || !Visible) return;
            EnsureCanvas();
            using (Graphics g = Graphics.FromImage(_canvas))
            {
                g.Clear(Color.Transparent);
                UiDrawing.ConfigureQuality(g);
                DrawCapsule(g);
                g.Flush(FlushIntention.Sync);
            }
            int errorCode;
            NativeMethods.UpdateLayeredBitmap(Handle, _canvas, _windowX, _windowY, 255, out errorCode);
        }

        private RectangleF ScaledRect(float x, float y, float width, float height)
        {
            float s = _scale;
            return new RectangleF(x * s, y * s, width * s, height * s);
        }

        private RectangleF StartButtonRect()
        {
            return ScaledRect(CardLeftDip + CardWidthDip - ButtonRightMarginDip - ExpandWidthDip -
                ButtonGapDip - ButtonWidthDip,
                CardTopDip + (CardHeightDip - ButtonHeightDip) / 2f, ButtonWidthDip, ButtonHeightDip);
        }

        private RectangleF ExpandButtonRect()
        {
            return ScaledRect(CardLeftDip + CardWidthDip - ButtonRightMarginDip - ExpandWidthDip,
                CardTopDip + (CardHeightDip - ButtonHeightDip) / 2f, ExpandWidthDip, ButtonHeightDip);
        }

        private void DrawCapsule(Graphics g)
        {
            float s = _scale;
            float cardX = CardLeftDip * s;
            float cardY = CardTopDip * s;
            float cardW = CardWidthDip * s;
            float cardH = CardHeightDip * s;
            RectangleF card = new RectangleF(cardX, cardY, cardW, cardH);
            float radius = cardH / 2f;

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
            using (GraphicsPath cardPath = UiDrawing.RoundedRect(card, radius))
            {
                using (LinearGradientBrush background = new LinearGradientBrush(
                    new RectangleF(card.X, card.Y - 1f, card.Width, card.Height + 2f),
                    HeroPalette.Top, HeroPalette.Bottom, 90f))
                {
                    g.FillPath(background, cardPath);
                }
                using (Pen border = new Pen(Color.FromArgb(42, 255, 255, 255), Math.Max(1f, 1f * s)))
                {
                    g.DrawPath(border, cardPath);
                }
            }

            float ringCx = cardX + 34f * s;
            float ringCy = cardY + cardH / 2f;
            float ringR = 12.0f * s;
            using (Pen track = new Pen(Color.FromArgb(58, 255, 255, 255), Math.Max(1.2f, 2.3f * s)))
            {
                g.DrawEllipse(track, ringCx - ringR, ringCy - ringR, ringR * 2f, ringR * 2f);
            }
            using (Pen accentArc = new Pen(Color.FromArgb(185, HeroPalette.Accent), Math.Max(1.2f, 2.3f * s)))
            {
                accentArc.StartCap = LineCap.Round;
                accentArc.EndCap = LineCap.Round;
                g.DrawArc(accentArc, ringCx - ringR, ringCy - ringR, ringR * 2f, ringR * 2f, -66f, 82f);
            }
            using (SolidBrush dotGlow = new SolidBrush(Color.FromArgb(64, HeroPalette.AccentBright)))
            using (SolidBrush dot = new SolidBrush(HeroPalette.AccentBright))
            {
                float dotX = ringCx + ringR * 0.62f;
                float dotY = ringCy - ringR * 0.78f;
                g.FillEllipse(dotGlow, dotX - 5.2f * s, dotY - 5.2f * s, 10.4f * s, 10.4f * s);
                g.FillEllipse(dot, dotX - 2.6f * s, dotY - 2.6f * s, 5.2f * s, 5.2f * s);
            }

            float textX = cardX + 64f * s;
            float textW = StartButtonRect().X - textX - 8f * s;
            Font titleFont = UiDrawing.Font(15.4f * s, FontStyle.Bold);
            Font summaryFont = UiDrawing.Font(10.3f * s, FontStyle.Regular);
            using (SolidBrush titleBrush = new SolidBrush(HeroPalette.Text))
            using (SolidBrush summaryBrush = new SolidBrush(HeroPalette.Muted))
            using (StringFormat titleFormat = UiDrawing.TypographicFormat(StringAlignment.Near, StringAlignment.Center))
            using (StringFormat summaryFormat = new StringFormat(StringFormat.GenericTypographic))
            {
                summaryFormat.Alignment = StringAlignment.Near;
                summaryFormat.LineAlignment = StringAlignment.Center;
                summaryFormat.FormatFlags = StringFormatFlags.NoWrap;
                summaryFormat.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString("不眠鼠", titleFont, titleBrush,
                    new RectangleF(textX, cardY + 10f * s, textW, 25f * s), titleFormat);
                g.DrawString(_summary, summaryFont, summaryBrush,
                    new RectangleF(textX, cardY + 37f * s, textW, 20f * s), summaryFormat);
            }

            DrawRunButton(g, StartButtonRect());
            DrawExpandButton(g, ExpandButtonRect());
        }

        private void DrawRunButton(Graphics g, RectangleF rect)
        {
            float s = _scale;
            Color a = HeroPalette.Accent;
            Color b = HeroPalette.AccentBright;
            if (_hoverTarget == 1) { a = UiDrawing.Mix(a, Color.White, 0.15f); b = UiDrawing.Mix(b, Color.White, 0.18f); }
            if (_pressedTarget == 1) { a = UiDrawing.Mix(a, Color.Black, 0.15f); b = UiDrawing.Mix(b, Color.Black, 0.10f); }
            using (GraphicsPath path = UiDrawing.RoundedRect(rect, rect.Height / 2f))
            using (LinearGradientBrush fill = new LinearGradientBrush(rect, a, b, 0f))
            {
                g.FillPath(fill, path);
                using (Pen sheen = new Pen(Color.FromArgb(70, 255, 255, 255), Math.Max(1f, s)))
                {
                    g.DrawPath(sheen, path);
                }
            }
            using (SolidBrush textBrush = new SolidBrush(Color.FromArgb(12, 42, 43)))
            using (StringFormat centered = UiDrawing.TypographicFormat(StringAlignment.Center, StringAlignment.Center))
            {
                Font buttonFont = UiDrawing.Font(11.8f * s, FontStyle.Bold);
                g.DrawString("一键运行", buttonFont, textBrush,
                    new RectangleF(rect.X, rect.Y - 0.5f * s, rect.Width, rect.Height), centered);
            }
        }

        private void DrawExpandButton(Graphics g, RectangleF rect)
        {
            float s = _scale;
            int alpha = _pressedTarget == 2 ? 64 : (_hoverTarget == 2 ? 48 : 24);
            using (GraphicsPath path = UiDrawing.RoundedRect(rect, rect.Height / 2f))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
            using (Pen border = new Pen(Color.FromArgb(46, 255, 255, 255), Math.Max(1f, s)))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }
            using (SolidBrush textBrush = new SolidBrush(_hoverTarget == 2 ? HeroPalette.Text : HeroPalette.Muted))
            using (StringFormat centered = UiDrawing.TypographicFormat(StringAlignment.Center, StringAlignment.Center))
            {
                Font buttonFont = UiDrawing.Font(10.1f * s, FontStyle.Regular);
                g.DrawString("主界面", buttonFont, textBrush,
                    new RectangleF(rect.X, rect.Y - 0.4f * s, rect.Width, rect.Height), centered);
            }
        }

        // 0 = outside, 1 = run button, 2 = expand button, 3 = capsule body (draggable)
        private int HitTest(Point point)
        {
            float x = point.X;
            float y = point.Y;
            RectangleF start = StartButtonRect();
            if (x >= start.Left && x <= start.Right && y >= start.Top && y <= start.Bottom) return 1;
            RectangleF expand = ExpandButtonRect();
            if (x >= expand.Left && x <= expand.Right && y >= expand.Top && y <= expand.Bottom) return 2;
            RectangleF card = ScaledRect(CardLeftDip, CardTopDip, CardWidthDip, CardHeightDip);
            if (x >= card.Left && x <= card.Right && y >= card.Top && y <= card.Bottom) return 3;
            return 0;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                if ((Control.MouseButtons & MouseButtons.Left) == 0)
                {
                    FinishDrag(true);
                    return;
                }
                Point cursor = Cursor.Position;
                MoveTo(_dragStartX + (cursor.X - _dragStartCursor.X),
                    _dragStartY + (cursor.Y - _dragStartCursor.Y));
                return;
            }
            int hit = HitTest(e.Location);
            int hover = hit == 1 ? 1 : (hit == 2 ? 2 : (hit == 3 ? 3 : 0));
            if (hover != _hoverTarget)
            {
                _hoverTarget = hover;
                Cursor = hover == 1 || hover == 2 ? Cursors.Hand : (hover == 3 ? Cursors.SizeAll : Cursors.Default);
                Render();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int hit = HitTest(e.Location);
            if (hit == 1 || hit == 2)
            {
                _pressedTarget = hit;
                Capture = true;
                Render();
            }
            else if (hit == 3)
            {
                _dragging = true;
                _dragStartCursor = Cursor.Position;
                _dragStartX = _windowX;
                _dragStartY = _windowY;
                Capture = true;
                Cursor = Cursors.SizeAll;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (_dragging)
            {
                FinishDrag(true);
                return;
            }
            if (_pressedTarget != 0)
            {
                int pressed = _pressedTarget;
                int hit = HitTest(e.Location);
                _pressedTarget = 0;
                Capture = false;
                Render();
                if (hit == pressed)
                {
                    if (pressed == 1) _app.StartManual();
                    else if (pressed == 2) _app.OpenMainFromCapsule();
                }
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && (_dragging || _pressedTarget != 0))
            {
                bool wasDragging = _dragging;
                _dragging = false;
                _pressedTarget = 0;
                _hoverTarget = 0;
                Cursor = Cursors.Default;
                if (wasDragging)
                {
                    _app.CapsuleMoved(_windowX, _windowY);
                }
                if (Visible) Render();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!_dragging && _pressedTarget == 0 && _hoverTarget != 0)
            {
                _hoverTarget = 0;
                Cursor = Cursors.Default;
                if (Visible) Render();
            }
        }

        private void MoveTo(int x, int y)
        {
            Rectangle virtualScreen = SystemInformation.VirtualScreen;
            if (x < virtualScreen.Left) x = virtualScreen.Left;
            if (y < virtualScreen.Top) y = virtualScreen.Top;
            if (x + _canvasWidth > virtualScreen.Right) x = virtualScreen.Right - _canvasWidth;
            if (y + _canvasHeight > virtualScreen.Bottom) y = virtualScreen.Bottom - _canvasHeight;
            if (x == _windowX && y == _windowY) return;
            _windowX = x;
            _windowY = y;
            Render();
        }

        private void FinishDrag(bool commit)
        {
            if (!_dragging) return;
            _dragging = false;
            Capture = false;
            int hit = HitTest(PointToClient(Cursor.Position));
            _hoverTarget = hit == 1 ? 1 : (hit == 2 ? 2 : (hit == 3 ? 3 : 0));
            Cursor = _hoverTarget == 1 || _hoverTarget == 2 ? Cursors.Hand :
                (_hoverTarget == 3 ? Cursors.SizeAll : Cursors.Default);
            if (commit) _app.CapsuleMoved(_windowX, _windowY);
            if (Visible) Render();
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
