using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace DeviceBattery
{
    internal static class Native
    {
        public const int DIGCF_PRESENT = 0x00000002;
        public const int DIGCF_DEVICEINTERFACE = 0x00000010;

        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_SHARE_READ = 0x00000001;
        public const uint FILE_SHARE_WRITE = 0x00000002;
        public const uint OPEN_EXISTING = 3;

        public const uint SPDRP_DEVICEDESC = 0x00000000;
        public const uint SPDRP_FRIENDLYNAME = 0x0000000C;
        public const uint SPDRP_MFG = 0x0000000B;

        public static readonly IntPtr InvalidHandle = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVINFO_DATA
        {
            public int cbSize;
            public Guid ClassGuid;
            public int DevInst;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        // hidpi.h 的 _HIDP_VALUE_CAPS，字段顺序与 MSDN 一致（72 字节）：
        // USAGE UsagePage(0); UCHAR ReportID(2); BOOLEAN IsAlias(3); USHORT BitField(4);
        // USHORT LinkCollection(6); USAGE LinkUsage(8); USAGE LinkUsagePage(10);
        // BOOLEAN IsRange(12) / IsStringRange(13) / IsDesignatorRange(14) / IsAbsolute(15) / HasNull(16);
        // UCHAR Reserved(17); USHORT BitSize(18); USHORT ReportCount(20); USHORT Reserved2[5](22..31);
        // ULONG UnitsExp(32) / Units(36); LONG LogicalMin(40) / LogicalMax(44) / PhysicalMin(48) / PhysicalMax(52);
        // union(56)：Range{UsageMin,UsageMax,StringMin,StringMax,DesignatorMin,DesignatorMax,DataIndexMin,DataIndexMax}
        //            或 NotRange{Usage,Reserved1,StringIndex,...}，两者都是 8 个 USHORT。
        // 之前这里写的是 HIDP_BUTTON_CAPS 的形状（byte Padding + uint[10] Reserved，88 字节），
        // UsageMin 落在 80 而不是 56，读出来的永远是垃圾值，电量页 0x06 永远匹配不上。
        // 修正后结构体全是值类型，无 ByValArray，是 blittable 的，Marshal.SizeOf 与原生一致。
        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_VALUE_CAPS
        {
            public ushort UsagePage;
            public byte ReportID;
            public byte IsAlias;
            public ushort BitField;
            public ushort LinkCollection;
            public ushort LinkUsage;
            public ushort LinkUsagePage;
            public byte IsRange;
            public byte IsStringRange;
            public byte IsDesignatorRange;
            public byte IsAbsolute;
            public byte HasNull;
            public byte Reserved;
            public ushort BitSize;
            public ushort ReportCount;
            public ushort Reserved2a;
            public ushort Reserved2b;
            public ushort Reserved2c;
            public ushort Reserved2d;
            public ushort Reserved2e;
            public uint UnitsExp;
            public uint Units;
            public int LogicalMin;
            public int LogicalMax;
            public int PhysicalMin;
            public int PhysicalMax;
            public ushort UsageMin;
            public ushort UsageMax;
            public ushort StringMin;
            public ushort StringMax;
            public ushort DesignatorMin;
            public ushort DesignatorMax;
            public ushort DataIndexMin;
            public ushort DataIndexMax;
        }

        /// <summary>HIDP_VALUE_CAPS 的原生大小，用于按步长解析 HidP_GetValueCaps 填的数组。</summary>
        public static readonly int HidpValueCapsSize = Marshal.SizeOf(typeof(HIDP_VALUE_CAPS));

        public const int HIDP_STATUS_SUCCESS = 0x00110000;

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevs(ref Guid ClassGuid, IntPtr Enumerator, IntPtr hwndParent, int Flags);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInterfaces(IntPtr DeviceInfoSet, IntPtr DeviceInfoData, ref Guid InterfaceClassGuid, int MemberIndex, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr DeviceInfoSet, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData, IntPtr DeviceInterfaceDetailData, int DeviceInterfaceDetailDataSize, ref int RequiredSize, ref SP_DEVINFO_DATA DeviceInfoData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiGetDeviceInstanceId(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, StringBuilder DeviceInstanceId, int DeviceInstanceIdSize, out int RequiredSize);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiGetDeviceRegistryProperty(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, uint Property, out uint PropertyRegDataType, byte[] PropertyBuffer, int PropertyBufferSize, out int RequiredSize);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetAttributes(IntPtr HidDeviceObject, ref HIDD_ATTRIBUTES Attributes);

        [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool HidD_GetProductString(IntPtr HidDeviceObject, StringBuilder Buffer, int BufferLength);

        [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool HidD_GetManufacturerString(IntPtr HidDeviceObject, StringBuilder Buffer, int BufferLength);

        [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool HidD_GetSerialNumberString(IntPtr HidDeviceObject, StringBuilder Buffer, int BufferLength);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetPreparsedData(IntPtr HidDeviceObject, out IntPtr PreparsedData);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_FreePreparsedData(IntPtr PreparsedData);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern int HidP_GetCaps(IntPtr PreparsedData, ref HIDP_CAPS Capabilities);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetFeature(IntPtr HidDeviceObject, byte[] ReportBuffer, int ReportBufferLength);

        // 厂商协议（雷蛇、赛睿、WLmouse 这一类）都是“写一条 feature 报文、再读回一条”
        // 的问答式交换：hidapi 的 send_feature_report 对应的就是 HidD_SetFeature。
        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_SetFeature(IntPtr HidDeviceObject, byte[] ReportBuffer, int ReportBufferLength);

        // 发请求前清空驱动里的陈旧输入报告。接收器会把上一轮的迟到回包排队，
        // 不清掉的话下一次查询读到的可能是上一轮的答案（问 A 拿到 B 的电量）。
        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_FlushQueue(IntPtr HidDeviceObject);

        // 按报告 ID 主动取一条输入报告：有的集合只在收到请求后把答案放在输入报告里
        // （ZOWIE、Areson 就是请求走 feature、回包走 input）。
        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetInputReport(IntPtr HidDeviceObject, byte[] ReportBuffer, int ReportBufferLength);

        // 输出报告通道：部分接收器（参考项目的 Evision 键盘）只认 output report。
        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_SetOutputReport(IntPtr HidDeviceObject, byte[] ReportBuffer, int ReportBufferLength);

        // 用 IntPtr（原生缓冲区）而不是 HIDP_VALUE_CAPS[]：数组长度由 HidP_GetValueCaps 回填，
        // 显式按 HidpValueCapsSize 步长解析，步长只有一处来源，也便于单测直接喂字节。
        [DllImport("hid.dll", SetLastError = true)]
        public static extern int HidP_GetValueCaps(int ReportType,
            IntPtr ValueCaps, ref ushort ValueCapsLength, IntPtr PreparsedData);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern int HidP_GetUsageValue(int ReportType, ushort UsagePage,
            ushort LinkCollection, ushort Usage, out uint UsageValue, IntPtr PreparsedData,
            [In] byte[] Report, uint ReportLength);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateFile(string FileName, uint DesiredAccess, uint ShareMode, IntPtr SecurityAttributes, uint CreationDisposition, uint FlagsAndAttributes, IntPtr TemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(IntPtr hFile, byte[] lpBuffer, int nNumberOfBytesToRead, out int lpNumberOfBytesRead, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteFile(IntPtr hFile, byte[] lpBuffer, int nNumberOfBytesToWrite, out int lpNumberOfBytesWritten, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CancelIoEx(IntPtr hFile, IntPtr lpOverlapped);

        /// <summary>取消指定线程上挂起的同步 I/O（CancelIoEx 对同步句柄通常无效）。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CancelSynchronousIo(IntPtr hThread);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        /// <summary>THREAD_TERMINATE = 0x0001，CancelSynchronousIo 需要该权限。</summary>
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenThread(uint dwDesiredAccess, bool bInheritHandle, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDPIAware();

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(IntPtr token, int infoClass, IntPtr buffer, int bufferSize, out int returnLength);

        [DllImport("advapi32.dll")]
        private static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);

        [DllImport("advapi32.dll")]
        private static extern IntPtr GetSidSubAuthority(IntPtr sid, int index);

        public static bool IsLowIntegrity()
        {
            try
            {
                IntPtr token;
                if (!OpenProcessToken(GetCurrentProcess(), 0x0008, out token))
                {
                    return false;
                }
                try
                {
                    int size;
                    GetTokenInformation(token, 25, IntPtr.Zero, 0, out size);
                    if (size <= 0)
                    {
                        return false;
                    }
                    IntPtr buffer = Marshal.AllocHGlobal(size);
                    try
                    {
                        if (!GetTokenInformation(token, 25, buffer, size, out size))
                        {
                            return false;
                        }
                        IntPtr sid = Marshal.ReadIntPtr(buffer);
                        if (sid == IntPtr.Zero)
                        {
                            return false;
                        }
                        int count = Marshal.ReadByte(GetSidSubAuthorityCount(sid));
                        if (count < 1)
                        {
                            // SID 里一个子权威都没有时，count - 1 会变成 -1，GetSidSubAuthority 直接越界。
                            return false;
                        }
                        int rid = Marshal.ReadInt32(GetSidSubAuthority(sid, count - 1));
                        return rid <= 0x1000;
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buffer);
                    }
                }
                finally
                {
                    CloseHandle(token);
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr RegisterWindowMessage(string message);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr obj);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteDC(IntPtr hdc);

        /// <summary>分层窗口扩展样式：逐像素 alpha 由 UpdateLayeredWindow 提交。</summary>
        public const int WS_EX_LAYERED = 0x00080000;

        /// <summary>整块位图搬运（行拷贝），比 Marshal.Copy 循环快且不产生中间数组。</summary>
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
        public static extern void CopyMemory(IntPtr destination, IntPtr source, UIntPtr length);

        /// <summary>Explorer 重启后广播 "TaskbarCreated"，任务栏条据此重新定位。</summary>
        private static int _taskbarCreatedMessage;
        public static int TaskbarCreatedMessage
        {
            get
            {
                if (_taskbarCreatedMessage == 0)
                {
                    _taskbarCreatedMessage = (int)RegisterWindowMessage("TaskbarCreated");
                }
                return _taskbarCreatedMessage;
            }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        /// <summary>UpdateLayeredWindow 用 AC_SRC_ALPHA：位图自带逐像素 alpha。</summary>
        public const byte AC_SRC_ALPHA = 0x01;
        public const uint ULW_ALPHA = 0x00000002;
        public const int SM_CXSCREEN = 0;
        public const int SM_CYSCREEN = 1;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hWnd, IntPtr hdcDst,
            ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc,
            uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
            public POINT(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE
        {
            public int CX;
            public int CY;
            public SIZE(int cx, int cy) { CX = cx; CY = cy; }
        }

        public static readonly IntPtr HwndTop = new IntPtr(0);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string className, string windowName);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        public static bool TryGetTrayRect(out RECT rect)
        {
            IntPtr taskbar;
            RECT taskbarRect;
            return TryGetTaskbarGeometry(out taskbar, out taskbarRect, out rect);
        }

        /// <summary>
        /// 同时返回任务栏窗口和两块矩形：整条任务栏用于遮挡判定，右侧通知区用于挂件锚点。
        /// 任务栏被全屏程序隐藏或尚未创建时会失败，调用方把它当作可恢复的暂不可用。
        /// </summary>
        public static bool TryGetTaskbarGeometry(out IntPtr taskbar, out RECT taskbarRect, out RECT notifyRect)
        {
            taskbar = IntPtr.Zero;
            taskbarRect = new RECT();
            notifyRect = new RECT();
            try
            {
                taskbar = FindWindow("Shell_TrayWnd", null);
                if (taskbar == IntPtr.Zero || !IsWindow(taskbar) || !IsWindowVisible(taskbar))
                {
                    taskbar = IntPtr.Zero;
                    return false;
                }
                IntPtr notify = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
                if (notify == IntPtr.Zero || !GetWindowRect(taskbar, out taskbarRect) ||
                    !GetWindowRect(notify, out notifyRect))
                {
                    taskbar = IntPtr.Zero;
                    return false;
                }
                return taskbarRect.Right > taskbarRect.Left && taskbarRect.Bottom > taskbarRect.Top &&
                       notifyRect.Right > notifyRect.Left && notifyRect.Bottom > notifyRect.Top;
            }
            catch (Exception)
            {
                taskbar = IntPtr.Zero;
                return false;
            }
        }

        public static void EnableDpiAwareness()
        {
            // SetProcessDpiAwarenessContext 是 1703+ 的 API，且返回 false 表示没设成功
            // （进程感知级别可能已被外部锁定）。只看异常不看返回值会让界面按系统缩放被拉伸，
            // 全站 UiScale.Px/Scale 的计算随之整体失真，所以失败必须回退到旧 API。
            bool ok;
            try { ok = SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch (Exception) { ok = false; }
            if (ok)
            {
                return;
            }
            try { SetProcessDPIAware(); }
            catch (Exception) { }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public uint BatteryLifeTime;
            public uint BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

        public static bool IsDisplayOn()
        {
            try
            {
                SYSTEM_POWER_STATUS status;
                if (!GetSystemPowerStatus(out status))
                {
                    return true;
                }
                return (status.SystemStatusFlag & 0x02) == 0;
            }
            catch (Exception)
            {
                return true;
            }
        }

        public static int GetIdleSeconds()
        {
            try
            {
                LASTINPUTINFO info = new LASTINPUTINFO();
                info.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
                if (!GetLastInputInfo(ref info))
                {
                    return 0;
                }
                uint now = unchecked((uint)Environment.TickCount);
                uint elapsed = unchecked(now - info.dwTime);
                if (elapsed > 0x7FFFFFFF)
                {
                    return 0;
                }
                return (int)(elapsed / 1000);
            }
            catch (Exception)
            {
                return 0;
            }
        }

        /// <summary>
        /// 全屏窗口判定允许的像素容差。
        /// 部分全屏游戏（DX12 独占全屏、无边框全屏）报出来的窗口矩形会比显示器
        /// 小 1~2px，严格用 &lt;= / &gt;= 比较会漏判，挂件就仍然浮在游戏画面上。
        /// </summary>
        private const int FullscreenTolerance = 2;


        private const uint GW_HWNDNEXT = 2;
        private const int DwmwaCloaked = 14;

        [DllImport("user32.dll")]
        private static extern IntPtr GetTopWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentProcessId();

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        /// <summary>
        /// 遮挡覆盖门槛：窗口矩形至少要压住挂件一半面积才算遮挡。
        /// 实测一个只压住挂件顶部 4px 的置顶 WPF 浮窗（覆盖 10%）就足以让旧判据
        /// 「矩形相交即遮挡」把整个挂件藏掉约 15 秒，电量于是跳回通知区托盘图标。
        /// 全屏游戏、全屏视频、整块盖过来的窗口都远超这个门槛。
        /// </summary>
        private const double OcclusionMinCoverage = 0.5;

        /// <summary>
        /// 窗口矩形覆盖挂件矩形的面积比例，取值 [0,1]。
        /// 任一矩形为空、不相交或挂件面积为 0 时返回 0。纯函数，便于断言。
        /// </summary>
        internal static double WidgetCoverage(RECT windowRect, RECT widgetRect)
        {
            int widgetWidth = widgetRect.Right - widgetRect.Left;
            int widgetHeight = widgetRect.Bottom - widgetRect.Top;
            if (widgetWidth <= 0 || widgetHeight <= 0)
            {
                return 0;
            }
            int left = Math.Max(windowRect.Left, widgetRect.Left);
            int top = Math.Max(windowRect.Top, widgetRect.Top);
            int right = Math.Min(windowRect.Right, widgetRect.Right);
            int bottom = Math.Min(windowRect.Bottom, widgetRect.Bottom);
            if (right <= left || bottom <= top)
            {
                return 0;
            }
            double ratio = (double)(right - left) * (bottom - top) / ((double)widgetWidth * widgetHeight);
            return Math.Min(1.0, ratio);
        }

        /// <summary>
        /// 判断一个顶层窗口是否会把自己的像素压在挂件上。纯函数，便于断言过滤规则。
        /// 本进程的窗口（挂件、卡片、面板、菜单）必须忽略，否则挂件会被自己挡住。
        /// 仅矩形相交还不够：覆盖面积必须达到挂件的一半（见 OcclusionMinCoverage）。
        /// </summary>
        internal static bool WindowBlocksWidget(bool visible, bool iconic, bool cloaked,
            uint windowPid, uint ownPid, RECT windowRect, RECT widgetRect)
        {
            if (!visible || iconic || cloaked || windowPid == ownPid)
            {
                return false;
            }
            if (windowRect.Right <= windowRect.Left || windowRect.Bottom <= windowRect.Top ||
                widgetRect.Right <= widgetRect.Left || widgetRect.Bottom <= widgetRect.Top)
            {
                return false;
            }
            return WidgetCoverage(windowRect, widgetRect) >= OcclusionMinCoverage;
        }

        /// <summary>
        /// 返回「类名 PID 矩形」的一行摘要，供隐藏挂件时把遮挡者写进日志。
        /// 任何一步失败都返回「未知」，诊断本身绝不抛异常。
        /// </summary>
        internal static string DescribeWindow(IntPtr hwnd)
        {
            try
            {
                if (hwnd == IntPtr.Zero)
                {
                    return "未知";
                }
                StringBuilder className = new StringBuilder(256);
                GetClassName(hwnd, className, className.Capacity);
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                RECT rect;
                if (!GetWindowRect(hwnd, out rect))
                {
                    return string.Format("类名={0} PID={1} 矩形=未知", className, pid);
                }
                return string.Format("类名={0} PID={1} 矩形={2},{3}-{4},{5}",
                    className, pid, rect.Left, rect.Top, rect.Right, rect.Bottom);
            }
            catch (Exception)
            {
                return "未知";
            }
        }

        private static bool IsCloaked(IntPtr hwnd)
        {
            try
            {
                int cloaked;
                if (DwmGetWindowAttribute(hwnd, DwmwaCloaked, out cloaked, sizeof(int)) == 0)
                {
                    return cloaked != 0;
                }
            }
            catch (Exception)
            {
            }
            return false;
        }

        /// <summary>
        /// 从顶层开始沿 z-order 向下找到任务栏；途中与本进程挂件矩形相交、覆盖面积达到挂件
        /// 一半的可见顶层窗口就是遮挡者，同时通过 blockerHwnd 返回它以便写日志。
        /// 返回 false 表示任务栏不在 z-order 链上（暂时无法判断），不是「被遮挡」。
        /// <para>
        /// 不要在遇到挂件自身句柄时提前返回：挂件是置顶窗口，每次渲染都会
        /// SetWindowPos(HwndTopMost) 把自己提回最上层，真正盖住任务栏的全屏窗口反而排在它下面。
        /// 提前停下会让全屏时挂件一直浮在游戏画面上。挂件自身由 WindowBlocksWidget 的
        /// ownPid 分支忽略。
        /// </para>
        /// </summary>
        public static bool TryIsWidgetOccluded(IntPtr taskbar, RECT widgetRect, out bool occluded,
            out IntPtr blockerHwnd)
        {
            occluded = false;
            blockerHwnd = IntPtr.Zero;
            try
            {
                if (taskbar == IntPtr.Zero || !IsWindow(taskbar))
                {
                    return false;
                }
                uint ownPid = GetCurrentProcessId();
                IntPtr current = GetTopWindow(IntPtr.Zero);
                for (int guard = 0; current != IntPtr.Zero && guard < 8192; guard++)
                {
                    if (current == taskbar)
                    {
                        return true;
                    }
                    RECT windowRect;
                    if (GetWindowRect(current, out windowRect) &&
                        WidgetCoverage(windowRect, widgetRect) >= OcclusionMinCoverage)
                    {
                        // 先做纯几何预筛：覆盖不到一半的窗口连状态查询都不必做，
                        // 省掉绝大多数窗口上的 IsWindowVisible/IsIconic/DwmGetWindowAttribute 调用。
                        // 是否算遮挡仍由 WindowBlocksWidget 这一个判据决定，行为不变。
                        uint windowPid;
                        GetWindowThreadProcessId(current, out windowPid);
                        if (WindowBlocksWidget(IsWindowVisible(current), IsIconic(current),
                            IsCloaked(current), windowPid, ownPid, windowRect, widgetRect))
                        {
                            occluded = true;
                            blockerHwnd = current;
                            return true;
                        }
                    }
                    current = GetWindow(current, GW_HWNDNEXT);
                }
                return false;
            }
            catch (Exception)
            {
                occluded = false;
                blockerHwnd = IntPtr.Zero;
                return false;
            }
        }

        /// <summary>
        /// 前台窗口是否是一个占满整个显示器的应用（全屏游戏、全屏视频等）。
        /// <para>
        /// 判定要点：
        /// 1. 排除桌面本身（Progman / WorkerW）——那不是"应用"；
        /// 2. 排除主/副任务栏（Shell_TrayWnd / Shell_SecondaryTrayWnd）——任务栏
        ///    点击时也会成为前台窗口，不排除会误判成全屏；
        /// 3. 用容差比较，兼容报矩形略小的全屏游戏。
        /// </para>
        /// 异常时返回 false（当作"不是全屏"），宁可挂件多显示一次，也不要误隐藏。
        /// </summary>
        public static bool IsFullscreenAppActive()
        {
            try
            {
                IntPtr foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero)
                {
                    return false;
                }

                StringBuilder className = new StringBuilder(128);
                GetClassName(foreground, className, className.Capacity);
                string cls = className.ToString();
                if (string.Equals(cls, "Progman", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cls, "WorkerW", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cls, "Shell_TrayWnd", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cls, "Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                RECT window;
                if (!GetWindowRect(foreground, out window))
                {
                    return false;
                }

                IntPtr monitor = MonitorFromWindow(foreground, 2);
                MONITORINFO info = new MONITORINFO();
                info.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (!GetMonitorInfo(monitor, ref info))
                {
                    return false;
                }

                RECT screen = info.rcMonitor;
                return window.Left <= screen.Left + FullscreenTolerance &&
                       window.Top <= screen.Top + FullscreenTolerance &&
                       window.Right >= screen.Right - FullscreenTolerance &&
                       window.Bottom >= screen.Bottom - FullscreenTolerance;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
