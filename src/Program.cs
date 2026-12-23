using System;
using System.Threading;
using System.Windows.Forms;

namespace WakeMouse
{
    internal static class Program
    {
        private const string MutexName = "Local\\WakeMouse.SingleInstance.v2";

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                ShowFatal("不眠鼠遇到未预期的问题，已停止。\n\n" + e.Exception.Message);
                Environment.Exit(1);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                try
                {
                    System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "WakeMouse-crash.log"),
                        DateTime.Now.ToString("s") + " " + e.ExceptionObject + Environment.NewLine);
                }
                catch (Exception) { }
            };

            bool showHelp = false;
            bool showVersion = false;
            if (args != null)
            {
                foreach (string arg in args)
                {
                    if (string.Equals(arg, "--help", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(arg, "-h", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(arg, "/?", StringComparison.OrdinalIgnoreCase)) showHelp = true;
                    else if (string.Equals(arg, "--version", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(arg, "-v", StringComparison.OrdinalIgnoreCase)) showVersion = true;
                }
            }
            if (showHelp) { ShowHelp(); return 0; }
            if (showVersion) { ShowVersion(); return 0; }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("不眠鼠已经在运行。\n\n请查看屏幕右下角的托盘图标，或按 F8 打开主界面 / 调整面板。",
                        "不眠鼠 WakeMouse", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                try
                {
                    using (AppController controller = new AppController())
                    {
                        controller.Run();
                        return controller.ExitCode;
                    }
                }
                catch (Exception exception)
                {
                    ShowFatal("不眠鼠无法启动。\n\n" + exception.Message);
                    return 1;
                }
                finally
                {
                    try { mutex.ReleaseMutex(); }
                    catch (Exception) { }
                }
            }
        }

        private static string HelpText()
        {
            return string.Join(Environment.NewLine, new string[]
            {
                "不眠鼠 WakeMouse 2.1.0",
                "鼠标自动运动与空闲守护 · 只动指针，不乱点击，随时可停",
                "",
                "启动后显示主控制台：",
                "  · 在「轨迹」「时长」「退出规则」「值守与外观」「方案」中设置参数。",
                "  · 点击「开始转圈」后主窗口收起，把屏幕留给你的页面。",
                "  · 运行中按 F8 暂停并打开调整面板；再按 F8 或点「继续」经过倒计时重新开始。",
                "  · 按 Ctrl+Alt+Q 可随时紧急停止（两个快捷键都可在主界面重新录制）。",
                "  · 开启「空闲值守」后，收起主窗口即进入待命：空闲时自动开始，有输入自动暂停。",
                "  · 点「小胶囊模式」可收起主界面，显示可拖动的悬浮胶囊，一键按当前设置运行。",
                "  · 关闭悬浮条后仍可用快捷键和托盘图标；托盘菜单可重新打开主界面或退出。",
                "",
                "设置保存在 %APPDATA%\\WakeMouse\\settings.json；旧版 OrbitMouse 配置会自动迁移。",
                "不再需要管理员权限，也不联网。"
            });
        }

        private static void ShowHelp()
        {
            string text = HelpText();
            if (!TryWriteToConsole(text))
            {
                MessageBox.Show(text, "不眠鼠 WakeMouse · 帮助", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private static void ShowVersion()
        {
            string text = "不眠鼠 WakeMouse 2.1.0";
            if (!TryWriteToConsole(text))
            {
                MessageBox.Show(text, "不眠鼠 WakeMouse", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private static void ShowFatal(string message)
        {
            MessageBox.Show(message, "不眠鼠 WakeMouse", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private static bool TryWriteToConsole(string text)
        {
            try
            {
                if (Console.IsOutputRedirected)
                {
                    Console.Out.WriteLine(text);
                    return true;
                }
            }
            catch (Exception) { }
            try
            {
                if (NativeMethods.AttachConsole(NativeMethods.AttachParentProcess))
                {
                    Console.Out.WriteLine(text);
                    Console.Out.Flush();
                    return true;
                }
            }
            catch (Exception) { }
            return false;
        }
    }
}
