using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace DeviceBattery
{
    /// <summary>
    /// 挂件上的鼠标滚轮切换。任务栏子窗口是 WS_EX_NOACTIVATE，普通 WM_MOUSEWHEEL
    /// 会发给焦点窗口而不是光标下的挂件，所以用 WH_MOUSE_LL 只拦截挂件矩形内的滚轮，
    /// 其它区域原样放行。
    /// </summary>
    internal sealed class TaskbarWheelHook : IDisposable
    {
        private const int WH_MOUSE_LL = 14;
        private const int WM_MOUSEWHEEL = 0x020A;

        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT
        {
            public POINT Point;
            public uint MouseData;
            public uint Flags;
            public uint Time;
            public IntPtr ExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string moduleName);

        [DllImport("user32.dll")]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT point);

        private readonly HookProc _proc;
        private IntPtr _hook;
        private Func<Rectangle> _bounds;
        private Action<int> _wheel;
        private bool _disposed;

        internal TaskbarWheelHook()
        {
            _proc = Callback;
        }

        internal bool Installed { get { return _hook != IntPtr.Zero; } }

        internal bool Start(Func<Rectangle> bounds, Action<int> wheel)
        {
            if (_hook != IntPtr.Zero)
            {
                return true;
            }
            _bounds = bounds;
            _wheel = wheel;
            _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero)
            {
                Log.Warn("任务栏挂件滚轮钩子安装失败：" + Marshal.GetLastWin32Error());
                return false;
            }
            Log.Info("任务栏挂件滚轮钩子已安装");
            return true;
        }

        private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0 && !_disposed && wParam == (IntPtr)WM_MOUSEWHEEL)
                {
                    MSLLHOOKSTRUCT data = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(
                        lParam, typeof(MSLLHOOKSTRUCT));
                    Rectangle bounds = _bounds == null ? Rectangle.Empty : _bounds();
                    if (!bounds.IsEmpty && bounds.Contains(data.Point.X, data.Point.Y))
                    {
                        int delta = unchecked((short)((data.MouseData >> 16) & 0xFFFF));
                        if (delta != 0 && _wheel != null)
                        {
                            _wheel(delta > 0 ? -1 : 1);
                        }
                        return (IntPtr)1;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn("任务栏挂件滚轮处理失败：" + ex.Message);
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_hook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
            }
            _bounds = null;
            _wheel = null;
        }
    }
}
