using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DeviceBattery
{
    /// <summary>
    /// 任务栏时钟左侧挂件：设备类型图标 + 百分比，默认一次只显示一个设备，
    /// 悬停滚轮切换；布局/颜色/品牌规则按参考项目 widget.cpp / brands.cpp 移植。
    /// 作为 Shell_TrayWnd 的子窗口，放在通知区左侧；失败 3 秒后回退托盘。
    /// </summary>
    internal sealed class TaskbarWidget : Form
    {
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private static readonly IntPtr HwndTopMost = new IntPtr(-1);
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const int CheckMs = 1000;
        // 全屏切换要快速响应：250ms 内挂件就该从游戏画面上消失。
        private const int FullscreenCheckMs = 250;

        private readonly Timer _check = new Timer();
        private readonly Timer _fullscreenCheck = new Timer();
        private BatterySnapshot _snapshot;
        private IntPtr _lastTrayHandle = IntPtr.Zero;
        private DateTime _firstFailure = DateTime.MinValue;
        private bool _failed;
        private int _width;
        private int _height;
        private bool _light;
        private TaskbarStripLayout _layout;
        private TaskbarCard _card;
        private int _hoverIndex = -1;
        private int _screenX;
        private int _screenY;
        private string _renderKey;
        private int _lastX = int.MinValue;
        private int _lastY = int.MinValue;

        private List<TaskbarStripItem> _items = new List<TaskbarStripItem>();
        private int _currentIndex;
        private string _currentKey = "";
        private bool _single = true;
        private bool _brandColors;
        private bool _showIcon = true;
        private TaskbarFonts _fonts = new TaskbarFonts();
        private int _fontPx = -1;
        private int _textPx = -1;
        private string _fontKey = "auto";
        private TaskbarWheelHook _wheel;
        // 分层窗口（逐像素 alpha）用于抗锯齿文字；提交失败时退回色键路径。
        // 挂件当前是否有真实内容（不是那个空占位符）。托盘可见性跟着它走。
        private bool _hasContent;
        // 从任务栏实际采样的底色，让挂件和任务栏视觉上连成一片。
        // 初值不能是 Color.Empty：OnPaint 里若在采样完成前就被调用，
        // FillRectangle 用透明黑填充，窗口 BackColor（系统灰）会透出来，
        // 挂件就成了任务栏上一块颜色不同的矩形。这里先用主题色兜底。
        private Color _backdrop = Color.Empty;
        private Color _backdropRight = Color.Empty;
        // 是否已经成功提交过一次画面。用于判断「窗口还在但内容丢了」的情况。
        private bool _painted;
        // 任务栏垂直中线（屏幕坐标），遮挡探测点用它，避免挂件高度变化时落到边缘外。
        private int _trayMidY;
        // 是否因任务栏被遮挡而临时隐藏。任务栏重新露出来后靠它判断需不需要恢复。
        private bool _hiddenByOcclusion;

        public TaskbarWidget()
        {
            Text = "";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            _width = UiScale.Px(this, 96);
            _height = UiScale.Px(this, 32);
            ClientSize = new Size(_width, _height);
            _check.Interval = CheckMs;
            _check.Tick += delegate { Reposition(); };
            // 全屏检测单独用一个更快的定时器：主轮询 1 秒一次（定位/布局够用），
            // 但全屏切换必须尽快响应，否则切进游戏后挂件会多浮在画面上最多 1 秒。
            _fullscreenCheck.Interval = FullscreenCheckMs;
            _fullscreenCheck.Tick += delegate { Reposition(); };
            _light = Theme.IsSystemTaskbarDark() == false;
            // 不透明底色：命中测试正常，文字还能吃到 GDI 的 ClearType。
            BackColor = Theme.TaskbarPlate(_light);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // 不用 WS_EX_LAYERED：分层窗口按 alpha 做命中测试，
                // 透明像素会把鼠标事件透传给任务栏，挂件点不到。
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        public bool Failed { get { return _failed; } }
        internal TaskbarStripLayout CurrentLayout { get { return _layout; } }
        internal bool IsLight { get { return _light; } }
        internal int CurrentIndex { get { return _currentIndex; } }

        public void Start()
        {
            if (!IsHandleCreated) { CreateHandle(); }
            _renderKey = null;
            _lastX = int.MinValue;
            _lastY = int.MinValue;
            ReadSettings();
            RefreshItems();
            // 分层窗口必须是顶层窗口：SetParent 到 Shell_TrayWnd 后
            // UpdateLayeredWindow 的屏幕坐标会被父窗口再偏移一次，像素也合成不出来。
            Show();
            Reposition();
            _check.Start();
            _fullscreenCheck.Start();
            InstallWheel();
        }

        public void Stop()
        {
            _check.Stop();
            _fullscreenCheck.Stop();
            DisposeWheel();
            HideCard();
            Hide();
        }

        /// <summary>挂件现在是否画得出真实电量（含变淡的上次读数）。</summary>
        public bool HasContent
        {
            get { return _hasContent; }
        }

        /// <summary>挂件是否正被全屏应用临时隐藏（此时需要把托盘图标放回来兜底）。</summary>
        public bool HiddenByOcclusion
        {
            get { return _hiddenByOcclusion; }
        }

        public void SetSnapshot(BatterySnapshot snapshot)
        {
            _snapshot = snapshot;
            // 每秒都会进来一次；先比渲染指纹，没变就整段跳过，
            // 避免每秒重建 items、重装钩子、重算布局。
            float factor = UiScale.RawFactor(this);
            string key = BuildInstanceKey(factor, TaskbarReferenceRenderer.HeightFor(factor));
            if (_check.Enabled && string.Equals(key, _renderKey, StringComparison.Ordinal) &&
                _layout != null && _width > 0)
            {
                return;
            }
            RefreshItems();
            if (_check.Enabled)
            {
                Render();
                InstallWheel();
            }
        }

        /// <summary>设置页应用后刷新开关/单设备/品牌色。</summary>
        internal void RefreshSettings()
        {
            ReadSettings();
            RefreshItems();
            _renderKey = null;
            if (_check.Enabled && !_failed)
            {
                Render();
                InstallWheel();
            }
        }

        private void ReadSettings()
        {
            _single = AppSettings.Current.TaskbarSingleDevice;
            _brandColors = AppSettings.Current.TaskbarBrandColors;
            // 和托盘共用同一个「显示样式」设置，不再单独维护一个开关。
            _showIcon = !string.Equals(
                AppSettings.NormalizeIconLayout(AppSettings.Current.TrayIconLayout),
                "digits", StringComparison.Ordinal);
        }

        /// <summary>Explorer 重启会广播 TaskbarCreated，收到后立刻重定位。</summary>
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == Native.TaskbarCreatedMessage && m.Result == IntPtr.Zero &&
                _check.Enabled && !_failed)
            {
                Reposition();
                return;
            }
            // 滚轮钩子只负责投递这条消息，真正的切换在这里做：
            // 此时已在正常消息循环里，可以安全建窗、改位置、重绘。
            if (m.Msg == TaskbarWheelHook.WmWidgetWheel)
            {
                Cycle(m.WParam.ToInt32() < 0 ? -1 : 1);
            }
        }

        private void Reposition()
        {
            Native.RECT trayRect;
            IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
            if (tray == IntPtr.Zero || !Native.IsWindow(tray) ||
                !Native.TryGetTrayRect(out trayRect) ||
                trayRect.Right <= trayRect.Left || trayRect.Bottom <= trayRect.Top)
            {
                NoteFailure();
                return;
            }
            if (_lastTrayHandle != tray || trayRect.Bottom - trayRect.Top != _height)
            {
                _light = Theme.IsSystemTaskbarDark() == false;
            }
            _lastTrayHandle = tray;
            _firstFailure = DateTime.MinValue;
            _failed = false;
            Render();
        }

        /// <summary>
        /// 任务栏被遮挡时是否应该把挂件藏起来。
        /// <para>
        /// 这个软件的定位就是「只在状态栏上显示」，所以判据只有一条：
        /// 任务栏露着就显示挂件，被盖住就不显示。不需要猜"是不是全屏游戏"——
        /// 全屏游戏、全屏视频、别的窗口拖过来压住，行为都一致。
        /// </para>
        /// 独立成纯函数便于断言，真实的任务栏可见性由调用方传入。
        /// </summary>
        internal static bool ShouldHideForOcclusion(bool enabled, bool taskbarVisible)
        {
            return enabled && !taskbarVisible;
        }

        /// <summary>
        /// 遮挡探测点的横坐标：挂件左边界再往左 5px。
        /// <para>
        /// 必须落在挂件矩形之外，否则 WindowFromPoint 会探到挂件自己
        /// （实测：挂件占 2260..2305 时，探 2300/2310 返回的是挂件窗口）。
        /// 左侧那点空隙实测是干净的 Shell_TrayWnd。
        /// </para>
        /// </summary>
        internal static int ProbeXFor(int widgetLeft)
        {
            return widgetLeft - 5;
        }

        /// <summary>
        /// 遮挡判定需要连续命中几次才切换状态（迟滞）。
        /// <para>
        /// 250ms 轮询下，拖动窗口划过任务栏、菜单弹开、Alt+Tab 都可能让
        /// 单次判定在 true/false 之间抖一下。不做迟滞的话挂件会一闪一闪。
        /// 连续 3 次（约 750ms）同向才认，抖动就被滤掉了。
        /// 实测 2 次仍有 1~5 秒的不规律切换，加到 3 次后稳定。
        /// </para>
        /// </summary>
        private const int OcclusionHysteresis = 3;

        // 连续判定为「被遮挡」/「露着」的次数。
        private int _occludedStreak;
        private int _visibleStreak;

        /// <summary>
        /// 遮挡判定 + 状态切换。返回 true 表示本轮应完全跳过绘制。
        /// </summary>
        private bool ApplyOcclusionSuppression()
        {
            bool enabled = AppSettings.Current.HideWidgetWhenTaskbarHidden;
            // 探测点：挂件左侧 5px、任务栏垂直中线。
            // 垂直方向必须取任务栏中线而不是挂件中线——挂件高度随布局变化
            // （纯数字 40px、带图标也 40px 但基线不同），算出来可能落到任务栏下边缘
            // 之外，那里 WindowFromPoint 返回 null，会被误判成"被遮挡"而闪一下。
            int probeY = _trayMidY > 0 ? _trayMidY : _screenY + _height / 2;
            bool taskbarVisible = !enabled ||
                Native.IsTaskbarVisibleAt(ProbeXFor(_screenX), probeY);
            bool hide = ShouldHideForOcclusion(enabled, taskbarVisible);

            // 统计同向连续次数，凑够迟滞阈值才真正切换。
            if (hide)
            {
                _occludedStreak++;
                _visibleStreak = 0;
            }
            else
            {
                _visibleStreak++;
                _occludedStreak = 0;
            }

            if (hide && !_hiddenByOcclusion && _occludedStreak >= OcclusionHysteresis)
            {
                _hiddenByOcclusion = true;
                // 钩子、悬停卡片、窗口本体一起收掉，避免残留任何可见元素。
                DisposeWheel();
                HideCard();
                if (Visible) { Hide(); }
                Log.Info("任务栏被遮挡，挂件已隐藏");
            }
            else if (!hide && _hiddenByOcclusion && _visibleStreak >= OcclusionHysteresis)
            {
                _hiddenByOcclusion = false;
                // 遮挡期间可能换过壁纸/主题，恢复时丢掉旧底色重新采样。
                TaskbarBackdrop.Invalidate();
                if (!Visible) { Show(); }
                Log.Info("任务栏恢复可见，挂件恢复显示");
            }

            return _hiddenByOcclusion;
        }

        private void Render()
        {
            // 遮挡判定必须在任何 SetWindowPos(HwndTopMost) 之前：
            // 否则挂件会被重新提到置顶层，又盖回游戏画面上。
            if (ApplyOcclusionSuppression())
            {
                return;
            }

            float factor = UiScale.RawFactor(this);
            int barHeight = TaskbarReferenceRenderer.HeightFor(factor);
            string key = BuildInstanceKey(factor, barHeight);
            bool needCompose = !string.Equals(key, _renderKey, StringComparison.Ordinal) ||
                               _layout == null || _width <= 0 || _height <= 0;
            if (needCompose)
            {
                EnsureFonts(factor);
                _layout = TaskbarReferenceRenderer.Build(_items, _currentIndex, _single,
                    _light, _brandColors, _showIcon, factor, barHeight, _fonts);
                _width = _layout.Width;
                _height = _layout.Height;
                _renderKey = key;
            }

            Native.RECT trayRect;
            if (!Native.TryGetTrayRect(out trayRect))
            {
                NoteFailure();
                return;
            }
            _trayMidY = trayRect.Top + (trayRect.Bottom - trayRect.Top) / 2;
            int screenX = trayRect.Left - _width - 10 + AppSettings.Current.TaskbarOffsetX;
            int screenY = trayRect.Top + (trayRect.Bottom - trayRect.Top - _height) / 2;
            // 任务栏设为「自动隐藏」时 TrayNotifyWnd 会被挪到屏幕外（top 变负），
            // 跟着算出来的坐标会把挂件放到看不见的地方，看起来就是"挂件消失了"。
            // 这种情况直接不显示，等任务栏滑回来再画。
            if (!IsOnScreen(screenX, screenY))
            {
                // 已经画过一次才允许隐藏：启动瞬间任务栏可能还没就位，
                // 那时 Hide 会造成一帧闪烁，看起来像闪一下就不见了。
                if (_painted && Visible) { Hide(); }
                return;
            }
            if (!Visible) { Show(); }
            _screenX = screenX;
            _screenY = screenY;
            // 挂件是顶层窗口（分层窗口不能 SetParent 到任务栏），
            // SetWindowPos 和 UpdateLayeredWindow 都吃屏幕坐标，不需要再减父窗口原点。
            int x = screenX;
            int y = screenY;

            if (!needCompose && x == _lastX && y == _lastY)
            {
                // 位置和内容都没变，但仍然要重新提升一次 z-order：
                // 面板和菜单都是 TopMost，它们开合会把挂件挤到下面，
                // 之后挂件窗口虽然 IsWindowVisible 为真，屏幕上却什么都看不到。
                // 用 SWP_NOMOVE | SWP_NOSIZE 只动层级，不触发重排。
                Native.SetWindowPos(Handle, HwndTopMost, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
                // 位置不变也要定期重采样：任务栏是毛玻璃，换壁纸、切主题、
                // 甚至拖动窗口经过它都会让底色变。之前这里只在首次绘制时采样，
                // 之后永远用老颜色，挂件就成了一块和任务栏对不上的色块。
                if (!_painted || BackdropStale())
                {
                    RefreshBackdrop();
                    Invalidate();
                }
                return;
            }
            _lastX = x;
            _lastY = y;
            Native.SetWindowPos(Handle, HwndTopMost, x, y, _width, _height,
                SWP_NOACTIVATE | SWP_SHOWWINDOW);
            RefreshBackdrop();
            if (_wheel != null && _wheel.Installed)
            {
                _wheel.SetBounds(WidgetBounds());
            }
            if (needCompose)
            {
                Invalidate();
            }
        }


        /// <summary>底色重采样的最小间隔：截屏有成本，2 秒一次足够跟上任务栏变化。</summary>
        private const int BackdropRefreshMs = 2000;

        private DateTime _backdropAt = DateTime.MinValue;

        /// <summary>底色是不是该重新采样了（按时间节流）。</summary>
        private bool BackdropStale()
        {
            return (DateTime.Now - _backdropAt).TotalMilliseconds >= BackdropRefreshMs;
        }

        /// <summary>
        /// 采样挂件正下方那块任务栏的底色。采样点在挂件左边一点（避开通知区图标），
        /// 得到的中位色就是任务栏当前的背景色。
        /// </summary>
        private void RefreshBackdrop()
        {
            Color left;
            Color right;
            _backdropAt = DateTime.Now;
            TaskbarBackdrop.SampleSpan(_screenX, _screenY, _width, _height, _light, out left, out right);
            // 任务栏是水平渐变，左右各采一个，中间画渐变，挂件才真正融进任务栏。
            if (_backdrop == Color.Empty ||
                !TaskbarBackdrop.IsClose(_backdrop, left, 1) ||
                !TaskbarBackdrop.IsClose(_backdropRight, right, 1))
            {
                _backdrop = left;
                _backdropRight = right;
                try { BackColor = left; } catch (Exception) { }
                Invalidate();
            }
        }

        private string BuildInstanceKey(float factor, int barHeight)
        {
            return BuildRenderKey(_snapshot, _light, factor, barHeight) +
                "|" + (_single ? "1" : "0") + (_brandColors ? "1" : "0") +
                (_showIcon ? "1" : "0") +
                "|" + (AppSettings.Current.IconFont ?? "auto") +
                "|" + AppSettings.Current.DigitPercent +
                "|" + (AppSettings.Current.IconStyle ?? "soft") +
                "|" + _currentKey + "|" + _currentIndex;
        }

        /// <summary>
        /// 渲染指纹：设备顺序、电量、状态、充电、类别、名称、明暗/缩放/条高。
        /// 数据没变时每秒轮询不重新合成位图。
        /// </summary>
        internal static string BuildRenderKey(BatterySnapshot snapshot, bool light, float scale, int barHeight)
        {
            List<DeviceState> devices = DeviceVisibility.ConnectedDevices(snapshot);
            StringBuilder key = new StringBuilder(160);
            key.Append(light ? 'L' : 'D').Append('|')
                .Append(barHeight).Append('|')
                .Append((int)Math.Round(scale * 100)).Append('|');
            for (int i = 0; i < devices.Count; i++)
            {
                DeviceState device = devices[i];
                if (device == null)
                {
                    key.Append("-;");
                    continue;
                }
                key.Append(device.Id).Append('=')
                    .Append(device.HasValue ? device.PercentOrZero : -1).Append(',')
                    .Append((int)device.Status).Append(',')
                    .Append(device.LastReading != null && device.LastReading.Charging.HasValue
                        ? (device.LastReading.Charging.Value ? 1 : 0) : -1)
                    .Append(',')
                    .Append((int)device.Category).Append(',')
                    .Append((int)device.Transport).Append(',')
                    .Append(device.DisplayName ?? "").Append(';');
            }
            return key.ToString();
        }

        /// <summary>系统任务栏明暗/主题变化时强制重算一次；每秒轮询本身不读注册表。</summary>
        internal void RefreshTheme()
        {
            _light = Theme.IsSystemTaskbarDark() == false;
            _renderKey = null;
            if (_check.Enabled && !_failed)
            {
                Render();
            }
        }

        private void NoteFailure()
        {
            if (_firstFailure == DateTime.MinValue) _firstFailure = DateTime.Now;
            if ((DateTime.Now - _firstFailure).TotalSeconds >= 3)
            {
                _failed = true;
                _check.Stop();
                _fullscreenCheck.Stop();
                DisposeWheel();
                HideCard();
                Hide();
                Log.Warn("任务栏挂件无法定位，已自动回退到托盘图标");
            }
        }

        private void RefreshItems()
        {
            // 设备休眠/暂时不响应时 ConnectedDevices 会返回空，挂件就只剩占位符，
            // 看起来就是「电量只闪一下就不见了」。这里退一步：只要最近还读到过电量，
            // 就把上次的值继续画出来（变淡），超过陈旧窗口才真的放弃。
            List<DeviceState> devices = TaskbarItemFallback.Select(
                _snapshot == null ? null : _snapshot.Devices,
                DateTime.Now, TaskbarItemFallback.DefaultStaleWindowMinutes);
            List<TaskbarStripItem> items = new List<TaskbarStripItem>();
            for (int i = 0; i < devices.Count; i++)
            {
                DeviceState device = devices[i];
                TaskbarStripItem item = new TaskbarStripItem();
                item.Device = device;
                item.Key = device.Id ?? "";
                item.Glyph = GlyphFor(device);
                item.HasValue = device.HasValue;
                item.Percent = device.HasValue ? device.PercentOrZero : -1;
                // 只显示数字，不带百分号：任务栏空间紧，% 在这里是冗余信息。
                item.PercentText = device.HasValue ? device.PercentOrZero.ToString() : "?";
                item.Charging = device.Status == DeviceStatus.Charging;
                item.Low = TaskbarStripStyle.IsLow(device);
                item.Dim = device.Status == DeviceStatus.Sleeping ||
                           device.Status == DeviceStatus.Stale ||
                           device.Status == DeviceStatus.Offline ||
                           TaskbarItemFallback.IsStale(device);
                item.Bluetooth = device.Transport == TransportKind.BluetoothLe ||
                                 device.Transport == TransportKind.BluetoothClassic;
                item.Accent = TaskbarBrand.For(device);
                items.Add(item);
            }
            _hasContent = items.Count > 0;
            if (items.Count == 0)
            {
                // 一台都读不到时，别只画一个带 × 的空电池：至少把设备类别画出来，
                // 让用户知道「程序认到了这台鼠标，只是这次没读到电量」。
                TaskbarStripItem empty = new TaskbarStripItem();
                empty.Key = "";
                empty.Glyph = PlaceholderGlyph();
                empty.PercentText = "\u2014";
                empty.Placeholder = true;
                items.Add(empty);
            }

            _items = items;
            int found = -1;
            if (!string.IsNullOrEmpty(_currentKey))
            {
                for (int i = 0; i < items.Count; i++)
                {
                    if (string.Equals(items[i].Key, _currentKey, StringComparison.Ordinal))
                    {
                        found = i;
                        break;
                    }
                }
            }
            if (found < 0)
            {
                string preferred = AppSettings.Current.TrayDeviceId;
                if (!string.IsNullOrEmpty(preferred))
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (string.Equals(items[i].Key, preferred, StringComparison.Ordinal))
                        {
                            found = i;
                            break;
                        }
                    }
                }
            }
            if (found < 0) found = 0;
            _currentIndex = found;
            _currentKey = items[found].Key;
        }

        /// <summary>占位符图标：优先用快照里第一台设备的类别，实在没有才用通用电池。</summary>
        private string PlaceholderGlyph()
        {
            if (_snapshot != null)
            {
                for (int i = 0; i < _snapshot.Devices.Count; i++)
                {
                    DeviceState device = _snapshot.Devices[i];
                    if (device != null && device.BatterySupported)
                    {
                        return GlyphFor(device);
                    }
                }
            }
            return "\uE996";
        }

        private static string GlyphFor(DeviceState device)
        {
            if (device == null) return "\uE772";
            switch (device.Category)
            {
                case DeviceCategory.Mouse: return "\uE962";
                case DeviceCategory.Headset: return "\uE7F6";
                case DeviceCategory.Keyboard: return "\uE765";
                case DeviceCategory.Gamepad: return "\uE7FC";
                default:
                    return device.Transport == TransportKind.BluetoothLe ||
                           device.Transport == TransportKind.BluetoothClassic
                        ? "\uE702" : "\uE772";
            }
        }

        private void Cycle(int direction)
        {
            if (!_single || _items.Count <= 1 || direction == 0)
            {
                return;
            }
            int next = TaskbarCycle.Next(_currentIndex, _items.Count, direction);
            _currentIndex = next;
            _currentKey = _items[next].Key;
            _renderKey = null;
            Render();
            if (_hoverIndex >= 0)
            {
                ShowCard(next);
            }
        }

        private void InstallWheel()
        {
            if (!_single || _items.Count <= 1 || _failed || !Visible)
            {
                DisposeWheel();
                return;
            }
            if (_wheel != null && _wheel.Installed)
            {
                // 已经装好：只同步命中矩形，避免每次快照都重装钩子。
                _wheel.SetBounds(WidgetBounds());
                return;
            }
            DisposeWheel();
            _wheel = new TaskbarWheelHook();
            if (!_wheel.Start(Handle))
            {
                _wheel.Dispose();
                _wheel = null;
                return;
            }
            _wheel.SetBounds(WidgetBounds());
        }

        private void DisposeWheel()
        {
            if (_wheel != null)
            {
                _wheel.Dispose();
                _wheel = null;
            }
        }

        /// <summary>算出来的位置是否真的落在某块屏幕里（留一点容差）。</summary>
        private bool IsOnScreen(int x, int y)
        {
            Rectangle probe = new Rectangle(x, y, Math.Max(1, _width), Math.Max(1, _height));
            for (int i = 0; i < Screen.AllScreens.Length; i++)
            {
                Rectangle bounds = Screen.AllScreens[i].Bounds;
                if (bounds.IntersectsWith(probe))
                {
                    return true;
                }
            }
            return false;
        }

        private Rectangle WidgetBounds()
        {
            return new Rectangle(_screenX, _screenY, Math.Max(1, _width), Math.Max(1, _height));
        }

        private void EnsureFonts(float factor)
        {
            int iconPx, textPx, boltPx;
            int digitPercent = AppSettings.Current.DigitPercent;
            TaskbarReferenceRenderer.FontSizes(factor, digitPercent, out iconPx, out textPx, out boltPx);
            // 字体和数字大小也参与指纹：用户改了必须重建，否则挂件永远是同一个字。
            string fontKey = (AppSettings.Current.IconFont ?? "auto") + "|" + digitPercent +
                "|" + (AppSettings.Current.IconStyle ?? "soft");
            if (_fonts.Icon != null && _fontPx == iconPx && _textPx == textPx &&
                string.Equals(_fontKey, fontKey, StringComparison.Ordinal))
            {
                return;
            }
            DisposeFonts();
            _fonts.Icon = MakeFont(iconPx, "Segoe Fluent Icons", "Segoe MDL2 Assets");
            _fonts.Text = MakeTextFont(textPx, fontKey, AppSettings.Current.IconStyle ?? "soft");
            _fonts.Bolt = MakeFont(boltPx, "Segoe Fluent Icons", "Segoe MDL2 Assets");
            _fontPx = iconPx;
            _textPx = textPx;
            _fontKey = fontKey;
        }

        /// <summary>
        /// 按设置里的「数字字体」建字体。复用 IconFactory.DigitFont 的选字逻辑，
        /// 托盘和挂件才不会一个换字体一个不换。
        /// </summary>
        private static Font MakeTextFont(int size, string fontKey, string style)
        {
            string family;
            FontStyle weight;
            IconFactory.DigitFont(fontKey, out family, out weight);
            // 字体选「自动」时跟随图标样式：柔和=Segoe UI、经典=粗黑体、圆润=Arial。
            // 和托盘 PlainDigitFont 的取向保持一致，两边看起来才是同一套设计。
            if (string.IsNullOrEmpty(fontKey) || string.Equals(fontKey, "auto", StringComparison.OrdinalIgnoreCase))
            {
                IconFactory.StyleDigitFont(style, size, out family, out weight);
            }
            try { return new Font(family, size, weight, GraphicsUnit.Pixel); }
            catch (Exception)
            {
                try { return new Font("Segoe UI", size, FontStyle.Regular, GraphicsUnit.Pixel); }
                catch (Exception) { return new Font(FontFamily.GenericSansSerif, size); }
            }
        }

        private void DisposeFonts()
        {
            _fonts.Dispose();
            _fontPx = -1;
        }

        private static Font MakeFont(int size, string preferred, string fallback)
        {
            try { return new Font(preferred, size, FontStyle.Regular, GraphicsUnit.Pixel); }
            catch (Exception)
            {
                try { return new Font(fallback, size, FontStyle.Regular, GraphicsUnit.Pixel); }
                catch (Exception) { return new Font(FontFamily.GenericSansSerif, size); }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = _layout == null ? -1 : _layout.HitTest(e.X);
            if (index != _hoverIndex)
            {
                _hoverIndex = index;
                if (index >= 0) ShowCard(index); else HideCard();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverIndex = -1;
            HideCard();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Right)
            {
                ShowSharedMenu();
                return;
            }
            int index = _layout == null ? -1 : _layout.HitTest(e.X);
            if (index < 0 || index >= _items.Count) return;
            DeviceState device = _items[index].Device;
            if (device == null)
            {
                // 占位符状态（一台都读不到）点上去什么反应都没有，用户会以为程序卡死。
                // 这时也把面板打开：面板里能看到具体原因，还有刷新和设置入口。
                if (TrayApp.ShowPanelOnly != null)
                {
                    TrayApp.ShowPanelOnly();
                }
                return;
            }
            if (TrayApp.SelectDeviceAndShowPanel != null)
            {
                TrayApp.SelectDeviceAndShowPanel(device.Id);
            }
        }

        /// <summary>
        /// 托盘图标在挂件显示时是隐藏的，所以右键菜单必须能从挂件打开，
        /// 否则用户没法进设置或退出程序。直接复用托盘那份菜单。
        /// </summary>
        private void ShowSharedMenu()
        {
            ContextMenuStrip menu = TrayApp.SharedMenu;
            if (menu == null || menu.IsDisposed)
            {
                return;
            }
            try
            {
                // 挂件是不透明的普通窗口，菜单直接弹就行，
                // 不再需要临时改窗口样式（那个补丁会把 WS_EX_LAYERED 一起抹掉）。
                menu.Show(Cursor.Position);
            }
            catch (Exception ex)
            {
                Log.Warn("挂件右键菜单打开失败：" + ex.Message);
            }
        }

        private void ShowCard(int index)
        {
            if (index < 0 || index >= _items.Count) return;
            DeviceState device = _items[index].Device;
            if (device == null) return;
            if (_card == null || _card.IsDisposed) _card = new TaskbarCard();
            _card.ShowFor(device, _screenX, _screenY - 8, _light);
        }

        private void HideCard()
        {
            if (_card != null && !_card.IsDisposed) _card.HideCard();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_layout == null) return;
            // 底色用采样到的任务栏真实颜色，视觉上和任务栏连成一片；
            // 不透明背景让 TextRenderer 走 GDI ClearType，文字边缘平滑。
            // 采样还没完成时退回 BackColor，绝不能用 Color.Empty 填（那是透明黑）。
            Color fillLeft = _backdrop == Color.Empty ? BackColor : _backdrop;
            if (fillLeft == Color.Empty || fillLeft.A == 0)
            {
                fillLeft = Theme.TaskbarPlate(_light);
            }
            Color fillRight = _backdropRight == Color.Empty ? fillLeft : _backdropRight;
            Rectangle area = ClientRectangle;
            if (area.Width > 0 && area.Height > 0)
            {
                if (TaskbarBackdrop.IsClose(fillLeft, fillRight, 0))
                {
                    using (SolidBrush backdrop = new SolidBrush(fillLeft))
                    {
                        e.Graphics.FillRectangle(backdrop, area);
                    }
                }
                else
                {
                    using (LinearGradientBrush backdrop = new LinearGradientBrush(
                        new Rectangle(area.X, area.Y, Math.Max(1, area.Width), Math.Max(1, area.Height)),
                        fillLeft, fillRight, LinearGradientMode.Horizontal))
                    {
                        e.Graphics.FillRectangle(backdrop, area);
                    }
                }
            }
            TaskbarReferenceRenderer.Draw(e.Graphics, _layout, _fonts);
            _painted = true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _fullscreenCheck.Stop();
                _fullscreenCheck.Dispose();
            }
            DisposeCore(disposing);
        }

        private void DisposeCore(bool disposing)
        {
            if (disposing)
            {
                _check.Dispose();
                DisposeWheel();
                DisposeFonts();
                if (_card != null && !_card.IsDisposed) _card.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
