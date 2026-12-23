using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace WakeMouse
{
    internal sealed class BrandHeader : ScaledControl
    {
        private readonly Icon _icon;

        public BrandHeader()
        {
            BackColor = ThemeManager.Current.Window;
            TabStop = false;
            try { _icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (Exception) { _icon = null; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette p = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            UiDrawing.ConfigureQuality(g);
            float s = LayoutScale;
            if (_icon != null)
            {
                g.DrawIcon(_icon, new Rectangle((int)Math.Round(0f), (int)Math.Round(4f * s),
                    (int)Math.Round(48f * s), (int)Math.Round(48f * s)));
            }
            using (SolidBrush titleBrush = new SolidBrush(p.Ink))
            using (SolidBrush mutedBrush = new SolidBrush(p.Muted))
            using (StringFormat left = UiDrawing.TypographicFormat(StringAlignment.Near, StringAlignment.Center))
            using (StringFormat right = UiDrawing.TypographicFormat(StringAlignment.Far, StringAlignment.Center))
            {
                Font titleFont = UiDrawing.Font(24.5f * s, FontStyle.Bold);
                Font subtitleFont = UiDrawing.Font(11.5f * s, FontStyle.Regular);
                g.DrawString("不眠鼠", titleFont, titleBrush, new RectangleF(58f * s, 1f * s, 140f * s, 34f * s), left);
                using (SolidBrush accentBrush = new SolidBrush(p.AccentDeep))
                {
                    g.DrawString("WakeMouse", titleFont, accentBrush,
                        new RectangleF(170f * s, 1f * s, 220f * s, 34f * s), left);
                }
                g.DrawString("鼠标自动运动与空闲守护 · 只动指针，不乱点击，随时可停", subtitleFont, mutedBrush,
                    new RectangleF(59f * s, 34f * s, 620f * s, 24f * s), left);
                g.DrawString("v2.1.0", subtitleFont, mutedBrush,
                    new RectangleF(ClientSize.Width - 150f * s, 24f * s, 150f * s, 24f * s), right);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _icon != null) _icon.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class HeroPanel : ScaledControl
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private AppSettings _settings = AppSettings.CreateDefault();
        private string _stateText = "准备就绪";
        private string _hint = "";

        public HeroPanel()
        {
            BackColor = ThemeManager.Current.Window;
            TabStop = false;
        }

        public void SetView(AppSettings settings, string stateText, string hint)
        {
            _settings = settings ?? _settings;
            _stateText = stateText ?? "";
            _hint = hint ?? "";
            Invalidate();
        }

        private float OrbitRadius(float s)
        {
            if (_settings.Motion == MotionKind.Micro)
            {
                float t = (_settings.MicroRadiusDips - AppSettings.MinMicroRadius) /
                    (float)(AppSettings.MaxMicroRadius - AppSettings.MinMicroRadius);
                return (9f + Math.Max(0f, Math.Min(1f, t)) * 10f) * s;
            }
            float ct = (_settings.RadiusDips - AppSettings.MinRadiusDips) /
                (float)(AppSettings.MaxRadiusDips - AppSettings.MinRadiusDips);
            return (33f + Math.Max(0f, Math.Min(1f, ct)) * 29f) * s;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette theme = ThemeManager.Current;
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            UiDrawing.ConfigureQuality(g);
            float s = LayoutScale;
            float w = ClientSize.Width;
            float h = ClientSize.Height;
            RectangleF card = new RectangleF(0.5f * s, 0.5f * s, w - s, h - s);
            float radius = 26f * s;
            using (GraphicsPath cardPath = UiDrawing.RoundedRect(card, radius))
            {
                using (LinearGradientBrush bg = new LinearGradientBrush(card, HeroPalette.Top, HeroPalette.Bottom, 72f))
                {
                    g.FillPath(bg, cardPath);
                }
                using (Pen border = new Pen(Color.FromArgb(38, 181, 226, 237), Math.Max(1f, s)))
                {
                    g.DrawPath(border, cardPath);
                }

                GraphicsState state = g.Save();
                g.SetClip(cardPath, CombineMode.Intersect);

                float cx = w / 2f;
                float cy = 213f * s;
                // Quiet decorative guide rings.
                using (Pen dotted = new Pen(Color.FromArgb(32, 190, 230, 255), 1.0f * s))
                {
                    dotted.DashStyle = DashStyle.Dot;
                    dotted.DashCap = DashCap.Round;
                    float outerR = 78f * s;
                    g.DrawEllipse(dotted, cx - outerR, cy - outerR, outerR * 2f, outerR * 2f);
                }
                using (Pen guide = new Pen(Color.FromArgb(23, 255, 255, 255), 1.0f * s))
                {
                    float r2 = 59f * s;
                    g.DrawEllipse(guide, cx - r2, cy - r2, r2 * 2f, r2 * 2f);
                }
                using (SolidBrush softGlow = new SolidBrush(Color.FromArgb(11, HeroPalette.Accent)))
                {
                    for (int i = 5; i >= 1; i--)
                    {
                        float gr = i * 25f * s;
                        g.FillEllipse(softGlow, cx - gr, cy - gr, gr * 2f, gr * 2f);
                    }
                }

                double period = Math.Max(0.4, _settings.ActivePeriodSeconds);
                double omega = (_settings.Clockwise ? 1.0 : -1.0) * 2.0 * Math.PI / period;
                double heading = _clock.Elapsed.TotalSeconds * omega + 0.5;
                float orbitR = OrbitRadius(s);
                using (Pen track = new Pen(Color.FromArgb(42, 255, 255, 255), 1.7f * s))
                {
                    g.DrawEllipse(track, cx - orbitR, cy - orbitR, orbitR * 2f, orbitR * 2f);
                }
                float headingDegrees = (float)(heading * 180.0 / Math.PI);
                float sweep = 64f;
                float startDegrees = _settings.Clockwise ? headingDegrees - sweep : headingDegrees;
                using (Pen trailArc = new Pen(Color.FromArgb(126, HeroPalette.Accent), Math.Max(1.5f, 2.4f * s)))
                {
                    trailArc.StartCap = LineCap.Round;
                    trailArc.EndCap = LineCap.Round;
                    g.DrawArc(trailArc, cx - orbitR, cy - orbitR, orbitR * 2f, orbitR * 2f, startDegrees, sweep);
                }
                for (int i = 4; i >= 1; i--)
                {
                    double a = heading - (_settings.Clockwise ? 1.0 : -1.0) * i * 0.17;
                    float tx = cx + orbitR * (float)Math.Cos(a);
                    float ty = cy + orbitR * (float)Math.Sin(a);
                    float tr = (2.7f - i * 0.4f) * s;
                    using (SolidBrush tail = new SolidBrush(Color.FromArgb(122 - i * 23, HeroPalette.Accent)))
                    {
                        g.FillEllipse(tail, tx - tr, ty - tr, tr * 2f, tr * 2f);
                    }
                }
                float dotX = cx + orbitR * (float)Math.Cos(heading);
                float dotY = cy + orbitR * (float)Math.Sin(heading);
                using (SolidBrush wideGlow = new SolidBrush(Color.FromArgb(24, HeroPalette.Accent)))
                using (SolidBrush tightGlow = new SolidBrush(Color.FromArgb(55, HeroPalette.Accent)))
                {
                    float wideR = 12.0f * s;
                    float tightR = 7.5f * s;
                    g.FillEllipse(wideGlow, dotX - wideR, dotY - wideR, wideR * 2f, wideR * 2f);
                    g.FillEllipse(tightGlow, dotX - tightR, dotY - tightR, tightR * 2f, tightR * 2f);
                }
                using (SolidBrush dot = new SolidBrush(HeroPalette.AccentBright))
                {
                    float dotR = 4.2f * s;
                    g.FillEllipse(dot, dotX - dotR, dotY - dotR, dotR * 2f, dotR * 2f);
                }

                DrawCursorGlyph(g, cx, cy, s);
                g.Restore(state);
            }

            // State line and headline
            using (SolidBrush accent = new SolidBrush(HeroPalette.Accent))
            using (SolidBrush title = new SolidBrush(HeroPalette.Text))
            using (SolidBrush muted = new SolidBrush(HeroPalette.Muted))
            using (StringFormat leftCenter = UiDrawing.TypographicFormat(StringAlignment.Near, StringAlignment.Center))
            using (StringFormat centered = UiDrawing.TypographicFormat(StringAlignment.Center, StringAlignment.Center))
            {
                g.FillEllipse(accent, 24f * s, 27f * s, 7f * s, 7f * s);
                Font stateFont = UiDrawing.Font(12.0f * s, FontStyle.Bold);
                g.DrawString(_stateText, stateFont, accent, new RectangleF(38f * s, 17f * s, w - 60f * s, 27f * s), leftCenter);
                Font headlineFont = UiDrawing.Font(21.0f * s, FontStyle.Bold);
                g.DrawString("让鼠标优雅地动起来", headlineFont, title,
                    new RectangleF(24f * s, 44f * s, w - 48f * s, 38f * s), leftCenter);

                string mode = _settings.Motion == MotionKind.Micro ? "原地微动" : "大圈转圈";
                string dir = _settings.Clockwise ? "顺时针" : "逆时针";
                string line1 = mode + " · " + dir;
                string line2 = _settings.Motion == MotionKind.Micro
                    ? string.Format(CultureInfo.InvariantCulture, "幅度 {0} px · 周期 {1:0.0} 秒", _settings.MicroRadiusDips, _settings.MicroPeriodSeconds)
                    : string.Format(CultureInfo.InvariantCulture, "半径 {0} px · 每圈 {1:0.0} 秒", _settings.RadiusDips, _settings.PeriodSeconds);
                Font summaryFont = UiDrawing.Font(13.2f * s, FontStyle.Bold);
                Font detailFont = UiDrawing.Font(11.4f * s, FontStyle.Regular);
                g.DrawString(line1, summaryFont, title,
                    new RectangleF(20f * s, 304f * s, w - 40f * s, 24f * s), centered);
                g.DrawString(line2, detailFont, muted,
                    new RectangleF(20f * s, 329f * s, w - 40f * s, 22f * s), centered);
                using (Pen divider = new Pen(Color.FromArgb(28, 255, 255, 255), 1f * s))
                {
                    float dx = 68f * s;
                    g.DrawLine(divider, dx, 363f * s, w - dx, 363f * s);
                }
                if (!string.IsNullOrEmpty(_hint))
                {
                    using (StringFormat wrap = new StringFormat(StringFormat.GenericTypographic))
                    {
                        wrap.Alignment = StringAlignment.Center;
                        wrap.LineAlignment = StringAlignment.Near;
                        wrap.Trimming = StringTrimming.None;
                        Font hintFont = UiDrawing.Font(11.0f * s, FontStyle.Regular);
                        g.DrawString(_hint, hintFont, muted,
                            new RectangleF(24f * s, 372f * s, w - 48f * s, 62f * s), wrap);
                    }
                }
            }
        }

        private static void DrawCursorGlyph(Graphics g, float cx, float cy, float s)
        {
            float u = 1.55f * s;
            float x0 = cx - 10f * u;
            float y0 = cy - 14f * u;
            PointF[] points = new PointF[]
            {
                new PointF(x0, y0),
                new PointF(x0, y0 + 24f * u),
                new PointF(x0 + 6.4f * u, y0 + 18.1f * u),
                new PointF(x0 + 11.4f * u, y0 + 28f * u),
                new PointF(x0 + 16.4f * u, y0 + 25.7f * u),
                new PointF(x0 + 11.4f * u, y0 + 16f * u),
                new PointF(x0 + 20f * u, y0 + 16f * u)
            };
            using (GraphicsPath arrow = new GraphicsPath())
            {
                arrow.AddPolygon(points);
                using (GraphicsPath shadow = new GraphicsPath())
                {
                    PointF[] shifted = new PointF[points.Length];
                    for (int i = 0; i < points.Length; i++)
                    {
                        shifted[i] = new PointF(points[i].X + 1.5f * s, points[i].Y + 2.0f * s);
                    }
                    shadow.AddPolygon(shifted);
                    using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(100, 0, 0, 0)))
                    {
                        g.FillPath(shadowBrush, shadow);
                    }
                }
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(238, 247, 251, 255)))
                using (Pen outline = new Pen(Color.FromArgb(110, 8, 30, 46), Math.Max(1f, s)))
                {
                    outline.LineJoin = LineJoin.Round;
                    g.FillPath(fill, arrow);
                    g.DrawPath(outline, arrow);
                }
            }
        }
    }
}
