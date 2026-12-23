using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace WakeMouse
{
    /// <summary>Offline UI renderer used only while developing documentation previews.</summary>
    internal static class UiPreview
    {
        [STAThread]
        private static int Main(string[] args)
        {
            string output = args.Length > 0 ? args[0] : AppDomain.CurrentDomain.BaseDirectory;
            Directory.CreateDirectory(output);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            AppController app = new AppController();
            app.Settings.CopyFrom(new AppSettings());
            app.Settings.Normalize();
            ThemeManager.SetMode(ThemeMode.Light);
            MainForm form = new MainForm(app);
            form.Show();
            Pump(180);
            form.Location = new Point(-30000, -30000);
            Pump(150);
            Capture(form, Path.Combine(output, "main-motion.png"));
            FieldInfo tabsField = typeof(MainForm).GetField("_tabs", BindingFlags.Instance | BindingFlags.NonPublic);
            SegmentedControl tabs = (SegmentedControl)tabsField.GetValue(form);
            string[] names = new string[] { "main-motion.png", "main-duration.png", "main-exit.png", "main-guard.png", "main-profiles.png" };
            for (int i = 1; i < 5; i++)
            {
                tabs.SelectedIndex = i;
                Pump(120);
                Capture(form, Path.Combine(output, names[i]));
            }
            // A richer exit-rules example (custom mouse buttons, specified keys, hold to confirm).
            app.Settings.KeyboardRule = KeyboardExitMode.Specific;
            app.Settings.KeyExits.Add(new KeyBinding((int)Keys.Space, KeyModifiers.None));
            app.Settings.KeyExits.Add(new KeyBinding((int)Keys.K, KeyModifiers.Control | KeyModifiers.Shift));
            app.Settings.KeyExits.Add(new KeyBinding((int)Keys.Escape, KeyModifiers.None));
            app.Settings.MouseButtonsRule = MouseButtonsMode.Custom;
            app.Settings.MouseButtons = MouseButtonFlags.Left | MouseButtonFlags.Right | MouseButtonFlags.X1;
            app.Settings.Confirm = ConfirmMode.Hold;
            form.RebuildForTheme();
            tabs = (SegmentedControl)tabsField.GetValue(form);
            tabs.SelectedIndex = 2;
            Pump(150);
            Capture(form, Path.Combine(output, "main-exit-custom.png"));
            app.Settings.CopyFrom(new AppSettings());
            // Dark theme on the exit rules tab.
            app.Settings.Theme = ThemeMode.Dark;
            ThemeManager.SetMode(ThemeMode.Dark);
            form.RebuildForTheme();
            tabs = (SegmentedControl)tabsField.GetValue(form);
            tabs.SelectedIndex = 2;
            Pump(150);
            Capture(form, Path.Combine(output, "main-dark.png"));

            // Check the maximized (full-screen) layout. This is a preview-only file.
            form.WindowState = FormWindowState.Maximized;
            Pump(450);
            Capture(form, Path.Combine(output, "_main-maximized.png"));
            form.WindowState = FormWindowState.Normal;
            Pump(350);

            // Quick adjust panel (manual adjustment state).
            app.Settings.Theme = ThemeMode.Light;
            ThemeManager.SetMode(ThemeMode.Light);
            FieldInfo stateField = typeof(AppController).GetField("_state", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo sourceField = typeof(AppController).GetField("_adjustSource", BindingFlags.Instance | BindingFlags.NonPublic);
            stateField.SetValue(app, AppState.Adjusting);
            sourceField.SetValue(app, RunMode.Manual);
            QuickPanel quick = new QuickPanel(app);
            quick.Show();
            Pump(150);
            quick.Location = new Point(-30000, -30000);
            Pump(100);
            Capture(quick, Path.Combine(output, "quick-panel.png"));
            quick.Hide();

            // Floating status bar states (rendered by the real layered-window drawing path).
            FloatingBar bar = new FloatingBar();
            MonitorContext monitor = NativeMethods.GetMonitorAtCursor();
            bar.Configure(monitor, BarPosition.TopCenter, 94);
            FieldInfo canvasField = typeof(FloatingBar).GetField("_canvas", BindingFlags.Instance | BindingFlags.NonPublic);
            bar.ShowRunning(true, 272, 0.8, 1.0, "按 F8 调整 · Ctrl+Alt+Q 停止");
            Pump(110);
            SaveCanvas((Bitmap)canvasField.GetValue(bar), Path.Combine(output, "floating-running.png"));
            bar.ShowGuard(0.6, 1.0, "鼠标或键盘一动就暂停 · 按 F8 调整");
            Pump(110);
            SaveCanvas((Bitmap)canvasField.GetValue(bar), Path.Combine(output, "floating-guard.png"));
            bar.ShowCountdown(2.2, 3.0, false);
            Pump(110);
            SaveCanvas((Bitmap)canvasField.GetValue(bar), Path.Combine(output, "floating-countdown.png"));
            bar.ClosePermanently();

            // The idle mini-capsule launcher.
            MiniCapsuleForm capsule = new MiniCapsuleForm(app);
            capsule.ShowLauncher(monitor, BarPosition.TopCenter, int.MinValue, int.MinValue,
                "大圈 90px · 2.8s/圈 · 不限时 · 准备 3 秒");
            Pump(180);
            FieldInfo capsuleCanvasField = typeof(MiniCapsuleForm).GetField("_canvas", BindingFlags.Instance | BindingFlags.NonPublic);
            SaveCanvas((Bitmap)capsuleCanvasField.GetValue(capsule), Path.Combine(output, "capsule-idle.png"));
            capsule.ClosePermanently();
            Console.WriteLine("UI previews written to " + output);
            Environment.Exit(0);
            return 0;
        }

        private static void Pump(int milliseconds)
        {
            int end = Environment.TickCount + milliseconds;
            while (Environment.TickCount < end)
            {
                Application.DoEvents();
                Thread.Sleep(15);
            }
            Application.DoEvents();
        }

        private static void Capture(Form form, string path)
        {
            using (Bitmap bitmap = new Bitmap(form.Width, form.Height, PixelFormat.Format32bppArgb))
            {
                form.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                bitmap.Save(path, ImageFormat.Png);
            }
        }

        private static void SaveCanvas(Bitmap canvas, string path)
        {
            using (Bitmap copy = new Bitmap(canvas))
            {
                copy.Save(path, ImageFormat.Png);
            }
        }
    }
}
