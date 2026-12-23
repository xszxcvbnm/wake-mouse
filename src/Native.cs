using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;

namespace WakeMouse
{
    internal struct NativePoint
    {
        public int X;
        public int Y;
    }

    internal struct NativeSize
    {
        public int CX;
        public int CY;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BlendFunction
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Input
    {
        public uint Type;
        public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct LowLevelMouseHookData
    {
        public NativePoint Point;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct LowLevelKeyboardHookData
    {
        public uint VirtualKey;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    internal sealed class MonitorContext
    {
        public Rectangle Bounds;
        public Rectangle WorkArea;
        public double Dpi;
    }

    internal static class NativeMethods
    {
        public const int WhKeyboardLl = 13;
        public const int WhMouseLl = 14;

        public const int WmKeyDown = 0x0100;
        public const int WmKeyUp = 0x0101;
        public const int WmSysKeyDown = 0x0104;
        public const int WmSysKeyUp = 0x0105;
        public const int WmMouseMove = 0x0200;
        public const int WmLeftButtonDown = 0x0201;
        public const int WmLeftButtonUp = 0x0202;
        public const int WmRightButtonDown = 0x0204;
        public const int WmRightButtonUp = 0x0205;
        public const int WmMiddleButtonDown = 0x0207;
        public const int WmMiddleButtonUp = 0x0208;
        public const int WmMouseWheel = 0x020A;
        public const int WmXButtonDown = 0x020B;
        public const int WmXButtonUp = 0x020C;
        public const int WmMouseHorizontalWheel = 0x020E;

        public const int VkLButton = 0x01;
        public const int VkRButton = 0x02;
        public const int VkMButton = 0x04;
        public const int VkXButton1 = 0x05;
        public const int VkXButton2 = 0x06;
        public const int VkShift = 0x10;
        public const int VkControl = 0x11;
        public const int VkMenu = 0x12;
        public const int VkEscape = 0x1B;
        public const int VkLWin = 0x5B;
        public const int VkRWin = 0x5C;

        public const uint InputMouse = 0;
        public const uint MouseEventMove = 0x0001;
        public const uint MouseEventAbsolute = 0x8000;
        public const uint MouseEventVirtualDesk = 0x4000;

        // A private cookie on every mouse packet we inject. Low-level hooks can then
        // distinguish our own motion from physical or third-party injected input.
        public static readonly IntPtr InjectionCookie = new IntPtr(unchecked((int)0x57414B45)); // "WAKE"

        public const int SmXVirtualScreen = 76;
        public const int SmYVirtualScreen = 77;
        public const int SmCxVirtualScreen = 78;
        public const int SmCyVirtualScreen = 79;

        public const uint MonitorDefaultToNearest = 2;
        public const int MdtEffectiveDpi = 0;

        public const uint SwpNoSize = 0x0001;
        public const uint SwpNoMove = 0x0002;
        public const uint SwpNoActivate = 0x0010;
        public const uint SwpShowWindow = 0x0040;

        public const int UlwAlpha = 2;
        public const byte AcSrcOver = 0x00;
        public const byte AcSrcAlpha = 0x01;

        public const int AttachParentProcess = -1;
        public const uint EventSystemForeground = 0x0003;
        public const uint WinEventOutOfContext = 0x0000;
        public const uint WinEventSkipOwnProcess = 0x0002;

        public delegate IntPtr LowLevelHookProc(int nCode, IntPtr wParam, IntPtr lParam);
        public delegate void WinEventDelegate(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild,
            uint eventThread, uint eventTime);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool GetCursorPos(out NativePoint point);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int hookId, LowLevelHookProc procedure, IntPtr module, uint threadId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnhookWindowsHookEx(IntPtr hook);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hook, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr GetModuleHandle(string moduleName);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int virtualKey);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint inputCount, Input[] inputs, int inputSize);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y,
            int width, int height, uint flags);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr window);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr module,
            WinEventDelegate callback, uint processId, uint threadId, uint flags);

        [DllImport("user32.dll")]
        public static extern bool UnhookWinEvent(IntPtr hook);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screenDc, ref NativePoint destination,
            ref NativeSize size, IntPtr sourceDc, ref NativePoint source, int colorKey,
            ref BlendFunction blend, int flags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr window);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr window, IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr dc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr dc, IntPtr gdiObject);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr gdiObject);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr dc);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("winmm.dll")]
        private static extern uint timeBeginPeriod(uint period);

        [DllImport("winmm.dll")]
        private static extern uint timeEndPeriod(uint period);

        [DllImport("kernel32.dll")]
        public static extern bool AttachConsole(int processId);

        public static bool IsKeyDown(int virtualKey)
        {
            return (GetAsyncKeyState(virtualKey) & 0x8000) != 0;
        }

        public static MonitorContext GetMonitorAtCursor()
        {
            NativePoint point;
            if (!GetCursorPos(out point))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法读取鼠标指针位置。");
            }
            return GetMonitorAtPoint(new Point(point.X, point.Y));
        }

        public static MonitorContext GetMonitorAtPoint(Point point)
        {
            NativePoint nativePoint = new NativePoint();
            nativePoint.X = point.X;
            nativePoint.Y = point.Y;
            IntPtr monitor = MonitorFromPoint(nativePoint, MonitorDefaultToNearest);
            return ReadMonitor(monitor);
        }

        public static MonitorContext GetMonitorFromWindow(IntPtr window)
        {
            if (window == IntPtr.Zero) return GetMonitorAtCursor();
            IntPtr monitor = MonitorFromWindow(window, MonitorDefaultToNearest);
            if (monitor == IntPtr.Zero) return GetMonitorAtCursor();
            return ReadMonitor(monitor);
        }

        private static MonitorContext ReadMonitor(IntPtr monitor)
        {
            if (monitor == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法确定当前显示器。");
            }
            MonitorInfo info = new MonitorInfo();
            info.Size = Marshal.SizeOf(typeof(MonitorInfo));
            if (!GetMonitorInfo(monitor, ref info))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法读取当前显示器的工作区域。");
            }
            MonitorContext context = new MonitorContext();
            context.Bounds = Rectangle.FromLTRB(info.Monitor.Left, info.Monitor.Top, info.Monitor.Right, info.Monitor.Bottom);
            context.WorkArea = Rectangle.FromLTRB(info.Work.Left, info.Work.Top, info.Work.Right, info.Work.Bottom);
            context.Dpi = GetMonitorDpi(monitor);
            return context;
        }

        private static double GetMonitorDpi(IntPtr monitor)
        {
            try
            {
                uint dpiX;
                uint dpiY;
                if (GetDpiForMonitor(monitor, MdtEffectiveDpi, out dpiX, out dpiY) == 0 && dpiX >= 48 && dpiX <= 960)
                {
                    return dpiX;
                }
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            try
            {
                uint systemDpi = GetDpiForSystem();
                if (systemDpi >= 48 && systemDpi <= 960) return systemDpi;
            }
            catch (EntryPointNotFoundException) { }
            return 96.0;
        }

        public static bool SendAbsoluteMouseMove(int x, int y, int virtualLeft, int virtualTop,
            int virtualWidth, int virtualHeight, out int errorCode)
        {
            errorCode = 0;
            if (virtualWidth < 2 || virtualHeight < 2)
            {
                errorCode = 87;
                return false;
            }
            int normalizedX = (int)Math.Round((x - virtualLeft) * 65535.0 / (virtualWidth - 1));
            int normalizedY = (int)Math.Round((y - virtualTop) * 65535.0 / (virtualHeight - 1));
            if (normalizedX < 0) normalizedX = 0;
            if (normalizedX > 65535) normalizedX = 65535;
            if (normalizedY < 0) normalizedY = 0;
            if (normalizedY > 65535) normalizedY = 65535;

            Input input = new Input();
            input.Type = InputMouse;
            input.Mouse.Dx = normalizedX;
            input.Mouse.Dy = normalizedY;
            input.Mouse.Flags = MouseEventMove | MouseEventAbsolute | MouseEventVirtualDesk;
            input.Mouse.ExtraInfo = InjectionCookie;
            Input[] inputs = new Input[] { input };
            uint sent = SendInput(1, inputs, Marshal.SizeOf(typeof(Input)));
            if (sent != 1)
            {
                errorCode = Marshal.GetLastWin32Error();
                return false;
            }
            return true;
        }

        public static bool GetVirtualDesktop(out int left, out int top, out int width, out int height)
        {
            left = GetSystemMetrics(SmXVirtualScreen);
            top = GetSystemMetrics(SmYVirtualScreen);
            width = GetSystemMetrics(SmCxVirtualScreen);
            height = GetSystemMetrics(SmCyVirtualScreen);
            return width >= 2 && height >= 2;
        }

        public static bool IsAnyKeyOrMouseButtonDown()
        {
            // VK_PROCESSKEY / VK_PACKET are IME queue markers, and VK_NONAME is reserved.
            for (int vk = 1; vk <= 0xFE; vk++)
            {
                if (vk == 0xE5 || vk == 0xE7 || vk == 0xFC) continue;
                if (IsKeyDown(vk)) return true;
            }
            return false;
        }

        public static bool SetTopMost(IntPtr window)
        {
            return SetWindowPos(window, new IntPtr(-1), 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
        }

        public static void SetDarkTitleBar(IntPtr window, bool dark)
        {
            try
            {
                int value = dark ? 1 : 0;
                int result = DwmSetWindowAttribute(window, 20, ref value, 4);
                if (result != 0) DwmSetWindowAttribute(window, 19, ref value, 4);
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        /// <summary>
        /// Pushes a GDI+ bitmap to a layered window via a compatible memory DC and an HBITMAP.
        /// sourceAlpha is 0-255 and applies to the whole layered surface.
        /// </summary>
        public static bool UpdateLayeredBitmap(IntPtr window, Bitmap bitmap, int x, int y,
            int sourceAlpha, out int errorCode)
        {
            errorCode = 0;
            if (bitmap == null)
            {
                errorCode = 87;
                return false;
            }
            IntPtr screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero)
            {
                errorCode = Marshal.GetLastWin32Error();
                return false;
            }
            IntPtr memoryDc = IntPtr.Zero;
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                memoryDc = CreateCompatibleDC(screenDc);
                if (memoryDc == IntPtr.Zero)
                {
                    errorCode = Marshal.GetLastWin32Error();
                    return false;
                }
                hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
                if (hBitmap == IntPtr.Zero)
                {
                    errorCode = Marshal.GetLastWin32Error();
                    return false;
                }
                oldBitmap = SelectObject(memoryDc, hBitmap);

                NativePoint destination = new NativePoint();
                destination.X = x;
                destination.Y = y;
                NativeSize size = new NativeSize();
                size.CX = bitmap.Width;
                size.CY = bitmap.Height;
                NativePoint source = new NativePoint();
                BlendFunction blend = new BlendFunction();
                blend.BlendOp = AcSrcOver;
                blend.BlendFlags = 0;
                if (sourceAlpha < 0) sourceAlpha = 0;
                if (sourceAlpha > 255) sourceAlpha = 255;
                blend.SourceConstantAlpha = (byte)sourceAlpha;
                blend.AlphaFormat = AcSrcAlpha;
                bool result = UpdateLayeredWindow(window, screenDc, ref destination, ref size, memoryDc, ref source,
                    0, ref blend, UlwAlpha);
                if (!result) errorCode = Marshal.GetLastWin32Error();
                return result;
            }
            finally
            {
                if (oldBitmap != IntPtr.Zero && memoryDc != IntPtr.Zero) SelectObject(memoryDc, oldBitmap);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                if (memoryDc != IntPtr.Zero) DeleteDC(memoryDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        public static void BeginMillisecondTimer()
        {
            try { timeBeginPeriod(1); }
            catch (DllNotFoundException) { }
        }

        public static void EndMillisecondTimer()
        {
            try { timeEndPeriod(1); }
            catch (DllNotFoundException) { }
        }
    }
}
