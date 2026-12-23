using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Microsoft.Win32;

namespace WakeMouse
{
    internal sealed class ThemePalette
    {
        public Color Window;
        public Color Surface;
        public Color SurfaceAlt;
        public Color Border;
        public Color Ink;
        public Color Muted;
        public Color Faint;
        public Color Accent;
        public Color AccentDeep;
        public Color AccentBright;
        public Color AccentSoft;
        public Color SoftFill;
        public Color Danger;
        public Color DangerSoft;
        public Color SelectedFill;
        public Color SelectedBorder;
        public Color Shadow;
    }

    internal static class ThemeManager
    {
        private static readonly ThemePalette LightPalette = CreateLight();
        private static readonly ThemePalette DarkPalette = CreateDark();
        private static ThemeMode _mode = ThemeMode.System;
        private static ThemePalette _current = LightPalette;

        public static ThemePalette Current { get { return _current; } }
        public static ThemeMode Mode { get { return _mode; } }
        public static bool IsDark { get; private set; }

        static ThemeManager()
        {
            SetMode(ThemeMode.System);
        }

        public static void SetMode(ThemeMode mode)
        {
            _mode = mode;
            bool dark = mode == ThemeMode.Dark || (mode == ThemeMode.System && !IsSystemLight());
            IsDark = dark;
            _current = dark ? DarkPalette : LightPalette;
        }

        private static bool IsSystemLight()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object value = key.GetValue("AppsUseLightTheme");
                        if (value is int) return (int)value != 0;
                    }
                }
            }
            catch (Exception) { }
            return true;
        }

        private static ThemePalette CreateLight()
        {
            ThemePalette p = new ThemePalette();
            p.Window = Color.FromArgb(244, 248, 245);
            p.Surface = Color.FromArgb(255, 255, 255);
            p.SurfaceAlt = Color.FromArgb(239, 245, 241);
            p.Border = Color.FromArgb(216, 227, 222);
            p.Ink = Color.FromArgb(18, 32, 45);
            p.Muted = Color.FromArgb(96, 113, 124);
            p.Faint = Color.FromArgb(137, 151, 160);
            p.Accent = Color.FromArgb(70, 219, 190);
            p.AccentDeep = Color.FromArgb(13, 127, 109);
            p.AccentBright = Color.FromArgb(177, 238, 123);
            p.AccentSoft = Color.FromArgb(225, 247, 239);
            p.SoftFill = Color.FromArgb(233, 241, 236);
            p.Danger = Color.FromArgb(193, 67, 80);
            p.DangerSoft = Color.FromArgb(252, 235, 237);
            p.SelectedFill = Color.FromArgb(255, 255, 255);
            p.SelectedBorder = Color.FromArgb(208, 222, 215);
            p.Shadow = Color.FromArgb(34, 63, 78);
            return p;
        }

        private static ThemePalette CreateDark()
        {
            ThemePalette p = new ThemePalette();
            p.Window = Color.FromArgb(10, 17, 29);
            p.Surface = Color.FromArgb(17, 27, 43);
            p.SurfaceAlt = Color.FromArgb(24, 38, 57);
            p.Border = Color.FromArgb(39, 56, 78);
            p.Ink = Color.FromArgb(241, 247, 252);
            p.Muted = Color.FromArgb(153, 173, 196);
            p.Faint = Color.FromArgb(104, 125, 150);
            p.Accent = Color.FromArgb(92, 229, 203);
            p.AccentDeep = Color.FromArgb(121, 238, 218);
            p.AccentBright = Color.FromArgb(194, 243, 129);
            p.AccentSoft = Color.FromArgb(22, 59, 56);
            p.SoftFill = Color.FromArgb(26, 42, 62);
            p.Danger = Color.FromArgb(255, 132, 140);
            p.DangerSoft = Color.FromArgb(66, 31, 40);
            p.SelectedFill = Color.FromArgb(34, 52, 76);
            p.SelectedBorder = Color.FromArgb(53, 77, 105);
            p.Shadow = Color.FromArgb(0, 0, 0);
            return p;
        }
    }

    internal static class HeroPalette
    {
        public static readonly Color Top = Color.FromArgb(27, 49, 77);
        public static readonly Color Bottom = Color.FromArgb(9, 20, 35);
        public static readonly Color Text = Color.FromArgb(247, 251, 255);
        public static readonly Color Muted = Color.FromArgb(166, 184, 205);
        public static readonly Color Faint = Color.FromArgb(108, 135, 165);
        public static readonly Color Accent = Color.FromArgb(126, 240, 212);
        public static readonly Color AccentBright = Color.FromArgb(203, 246, 142);
    }

    internal static class UiDrawing
    {
        private static string _familyName;
        private static readonly Dictionary<string, Font> FontCache = new Dictionary<string, Font>();
        private static readonly object FontLock = new object();

        public static string UiFontFamily
        {
            get
            {
                if (_familyName == null)
                {
                    using (InstalledFontCollection collection = new InstalledFontCollection())
                    {
                        string[] preferred = new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI", "Arial" };
                        foreach (string candidate in preferred)
                        {
                            bool found = false;
                            foreach (FontFamily family in collection.Families)
                            {
                                if (string.Equals(family.Name, candidate, StringComparison.OrdinalIgnoreCase))
                                {
                                    found = true;
                                    break;
                                }
                            }
                            if (found) { _familyName = candidate; break; }
                        }
                        if (_familyName == null) _familyName = SystemFonts.DefaultFont.FontFamily.Name;
                    }
                }
                return _familyName;
            }
        }

        /// <summary>Returns a cached UI font whose size is in logical pixels.</summary>
        public static Font Font(float pixelSize, FontStyle style)
        {
            if (pixelSize < 1f) pixelSize = 1f;
            string key = ((int)Math.Round(pixelSize * 100f)).ToString() + "|" + (int)style + "|" + UiFontFamily;
            lock (FontLock)
            {
                Font font;
                if (!FontCache.TryGetValue(key, out font))
                {
                    font = new Font(UiFontFamily, pixelSize, style, GraphicsUnit.Pixel);
                    FontCache[key] = font;
                }
                return font;
            }
        }

        public static Color WithAlpha(Color color, int alpha)
        {
            if (alpha < 0) alpha = 0;
            if (alpha > 255) alpha = 255;
            return Color.FromArgb(alpha, color.R, color.G, color.B);
        }

        public static Color Mix(Color a, Color b, float amount)
        {
            if (amount < 0f) amount = 0f;
            if (amount > 1f) amount = 1f;
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * amount),
                (int)Math.Round(a.R + (b.R - a.R) * amount),
                (int)Math.Round(a.G + (b.G - a.G) * amount),
                (int)Math.Round(a.B + (b.B - a.B) * amount));
        }

        public static GraphicsPath RoundedRect(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float diameter = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
            if (diameter <= 0.5f)
            {
                path.AddRectangle(bounds);
                return path;
            }
            RectangleF arc = new RectangleF(bounds.X, bounds.Y, diameter, diameter);
            path.AddArc(arc, 180f, 90f);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270f, 90f);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0f, 90f);
            arc.X = bounds.X;
            path.AddArc(arc, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        public static StringFormat TypographicFormat(StringAlignment alignment, StringAlignment lineAlignment)
        {
            StringFormat format = new StringFormat(StringFormat.GenericTypographic);
            format.Alignment = alignment;
            format.LineAlignment = lineAlignment;
            format.FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            format.Trimming = StringTrimming.None;
            return format;
        }

        public static void ConfigureQuality(Graphics graphics)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
        }
    }
}
