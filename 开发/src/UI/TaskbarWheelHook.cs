using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace DeviceBattery
{
    /// <summary>
    /// 挂件上的鼠标滚轮切换。任务栏子窗口是 WS_EX_NOACTIVATE，普通 WM_MOUSEWHEEL
    /// 会发给焦点窗口而不是光标下的挂件，所以用 WH_MOUSE_LL 只拦截挂件矩形内的滚轮，
    /// 其它区域原样放行。
    ///
    /// 关键约束：低级鼠标钩子回调运行在系统强制的时间预算内（LowLevelHooksTimeout，默认 300ms），
    /// 超时会被系统静默摘掉钩子；在回调里做建窗/改窗口位置这类重入操作还可能直接把进程搞崩。
    /// 所以回调只做「判断光标是否在挂件内 + PostMessage」，真正的切换留给正常消息循环。
    /// </summary>
    internal sealed class TaskbarWheelHook : IDisposable
    {
        private const int WH_MOUSE_LL = 14;
        private const int WM_MOUSEWHEEL = 0x020A;

        /// <summary>挂件窗口收到的滚轮消息：wParam = -1 上一台 / +1 下一台。</summary>
        internal const int WmWidgetWheel = 0x0400 + 30; // WM_APP + 30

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

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private readonly HookProc _proc;
        private IntPtr _hook;
        private IntPtr _target;
        // 缓存挂件矩形：回调里不再回调进托管代码取矩形，避免任何额外开销。
        private int _left;
        private int _top;
        private int _right;
        private int _bottom;
        private bool _hasBounds;
        private bool _disposed;

        internal TaskbarWheelHook()
        {
            _proc = Callback;
        }

        internal bool Installed { get { return _hook != IntPtr.Zero; } }

        internal bool Start(IntPtr targetWindow)
        {
            if (_hook != IntPtr.Zero)
            {
                return true;
            }
            if (targetWindow == IntPtr.Zero)
            {
                return false;
            }
            _target = targetWindow;
            _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero)
            {
                Log.Warn("任务栏挂件滚轮钩子安装失败：" + Marshal.GetLastWin32Error());
                return false;
            }
            Log.Info("任务栏挂件滚轮钩子已安装");
            return true;
        }

        /// <summary>挂件移动/改宽后同步一次命中矩形；只在主线程调用。</summary>
        internal void SetBounds(Rectangle bounds)
        {
            _left = bounds.Left;
            _top = bounds.Top;
            _right = bounds.Right;
            _bottom = bounds.Bottom;
            _hasBounds = !bounds.IsEmpty;
        }

        private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            // 回调里只做纯数值判断 + PostMessage：不建窗口、不重绘、不写日志、不取托管锁。
            if (nCode < 0 || _disposed || !_hasBounds || wParam != (IntPtr)WM_MOUSEWHEEL)
            {
                return CallNextHookEx(_hook, nCode, wParam, lParam);
            }
            MSLLHOOKSTRUCT data = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(
                lParam, typeof(MSLLHOOKSTRUCT));
            int x = data.Point.X;
            int y = data.Point.Y;
            if (x < _left || x >= _right || y < _top || y >= _bottom)
            {
                return CallNextHookEx(_hook, nCode, wParam, lParam);
            }
            int delta = unchecked((short)((data.MouseData >> 16) & 0xFFFF));
            if (delta != 0 && _target != IntPtr.Zero)
            {
                PostMessage(_target, WmWidgetWheel, (IntPtr)(delta > 0 ? -1 : 1), IntPtr.Zero);
            }
            return (IntPtr)1;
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
            _target = IntPtr.Zero;
            _hasBounds = false;
        }
    }
}
