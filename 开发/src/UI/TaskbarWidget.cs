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
        private const int VisibilityCheckMs = 250;

        private readonly Timer _check = new Timer();
        private readonly Timer _visibilityCheck = new Timer();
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
        // 是否因任务栏被遮挡而临时隐藏。任务栏重新露出来后靠它判断需不需要恢复。
        private bool _hiddenByOcclusion;
        // 任务栏这次不可用不是永久失败：保留计时器，退避后重试定位。
        private int _retryDelaySeconds = 1;
        private DateTime _nextRetryAt = DateTime.MinValue;
        // 只记录真正显示「有内容的挂件」这一条状态，供托盘显示策略使用。
        private bool _reportedShowing;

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
            // 可见性用更快的定时器，遮挡/恢复不必等主轮询的 1 秒。
            _visibilityCheck.Interval = VisibilityCheckMs;
            _visibilityCheck.Tick += delegate { Reposition(); };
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

        /// <summary>定位暂时不可用、正以托盘图标兜底。它不再意味着计时器停止或对象应被销毁。</summary>
        public bool Failed { get { return _failed; } }
        internal TaskbarStripLayout CurrentLayout { get { return _layout; } }
        internal bool IsLight { get { return _light; } }
        internal int CurrentIndex { get { return _currentIndex; } }

        /// <summary>唯一权威的托盘判据：有真实读数、没失败、没被遮挡/移出屏幕、窗口确实可见。</summary>
        public bool IsActuallyShowing
        {
            get { return _hasContent && !_failed && !_hiddenByOcclusion && Visible; }
        }

        /// <summary>显示状态翻转时通知 TrayApp 立即重算托盘，不依赖 15 秒 UI 轮询。</summary>
        public event EventHandler DisplayStateChanged;

        public void Start()
        {
            if (!IsHandleCreated) { CreateHandle(); }
            _renderKey = null;
            _lastX = int.MinValue;
            _lastY = int.MinValue;
            _failed = false;
            _firstFailure = DateTime.MinValue;
            _retryDelaySeconds = 1;
            _nextRetryAt = DateTime.MinValue;
            ReadSettings();
            RefreshItems();
            // 必须先拿到有效任务栏几何、可见性和遮挡结果再 Show；
            // 否则会在 (0,0) 或屏幕顶部闪一个窗口，自动隐藏任务栏时还会残留。
            _check.Start();
            _visibilityCheck.Start();
            Reposition();
        }

        public void Stop()
        {
            _check.Stop();
            _visibilityCheck.Stop();
            DisposeWheel();
            HideCard();
            if (Visible) { Hide(); }
            NotifyDisplayStateIfChanged();
        }

        /// <summary>挂件现在是否画得出真实电量（含变淡的上次读数）。</summary>
        public bool HasContent
        {
            get { return _hasContent; }
        }

        /// <summary>挂件是否因任务栏被遮挡而临时隐藏（仍由托盘图标兜底）。</summary>
        public bool HiddenByOcclusion
        {
            get { return _hiddenByOcclusion; }
        }

        private void NotifyDisplayStateIfChanged()
        {
            bool showing = IsActuallyShowing;
            if (showing == _reportedShowing) { return; }
            _reportedShowing = showing;
            EventHandler handler = DisplayStateChanged;
            if (handler == null) { return; }
            try { handler(this, EventArgs.Empty); }
            catch (Exception ex) { Log.Warn("同步挂件显示状态失败：" + ex.Message); }
        }

        public void SetSnapshot(BatterySnapshot snapshot)
        {
            _snapshot = snapshot;
            // 必须每次重建选择：没有连接设备时挂件画的是 TaskbarItemFallback 的旧读数，
            // 旧指纹只看 ConnectedDevices 会永远不变化，30 分钟过期和名称/电量更新都追不上。
            RefreshItems();
            if (_check.Enabled)
            {
                Render();
            }
            NotifyDisplayStateIfChanged();
        }

        /// <summary>设置页应用后刷新开关/单设备/品牌色；若正处于重试间隔，这次立即重试。</summary>
        internal void RefreshSettings()
        {
            ReadSettings();
            RefreshItems();
            _renderKey = null;
            _lastX = int.MinValue;
            _lastY = int.MinValue;
            if (_check.Enabled)
            {
                _nextRetryAt = DateTime.MinValue;
                Reposition();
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
                _check.Enabled)
            {
                _nextRetryAt = DateTime.MinValue;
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
            if (_failed && DateTime.Now < _nextRetryAt) { return; }
            Native.RECT taskbarRect;
            Native.RECT notifyRect;
            IntPtr taskbar;
            if (!Native.TryGetTaskbarGeometry(out taskbar, out taskbarRect, out notifyRect))
            {
                NoteFailure();
                return;
            }
            if (_lastTrayHandle != taskbar || taskbarRect.Bottom - taskbarRect.Top != _height)
            {
                _light = Theme.IsSystemTaskbarDark() == false;
            }
            bool wasFailed = _failed;
            _lastTrayHandle = taskbar;
            _firstFailure = DateTime.MinValue;
            _failed = false;
            _retryDelaySeconds = 1;
            _nextRetryAt = DateTime.MinValue;
            if (wasFailed)
            {
                Log.Info("任务栏已恢复，挂件重新定位");
                TaskbarBackdrop.Invalidate();
            }
            // 几何在上一步已枚举过，直接复用，避免 Render 再跑一轮同样的 FindWindow/FindWindowEx。
            RenderWithGeometry(taskbar, taskbarRect, notifyRect);
        }


        /// <summary>
        /// 任务栏被遮挡时是否应藏起挂件。纯函数便于断言，遮挡结果由调用方做矩形命中枚举得到。
        /// 注意这里不再做单点探测：遮挡是整块矩形覆盖问题，不是某个坐标点的问题。
        /// </summary>
        internal static bool ShouldHideForOcclusion(bool enabled, bool occluded)
        {
            return enabled && occluded;
        }

        /// <summary>
        /// 遮挡判定需要连续几次「露着」才恢复（迟滞）。隐藏立即生效，避免全屏窗口刚盖住就闪一下。
        /// <para>
        /// 250ms 轮询下，拖动窗口划过任务栏、菜单弹开、Alt+Tab 都可能让单次判定抖动。
        /// 连续 3 次（约 750ms）同向才认，抖动就被滤掉。隐藏则不等迟滞，一次命中就收掉。
        /// </para>
        /// <para>
        /// 隐藏的门槛在 Native.WindowBlocksWidget：窗口要盖住挂件至少一半面积才算遮挡。
        /// 以前「矩形相交即遮挡」让一个只压住顶部 4px 的置顶 WPF 浮窗把挂件藏了约 15 秒。
        /// </para>
        /// </summary>
        private const int OcclusionHysteresis = 3;

        // 连续判定为「被遮挡」/「露着」的次数。
        private int _occludedStreak;
        private int _visibleStreak;

        /// <summary>
        /// 用矩形负责的方式判定挂件是否被任务栏上方的顶层窗口遮挡。返回 true 表示本轮应跳过绘制。
        /// 任务栏本身无效（不在 z-order 里）算暂时不可用，交由调用方触发重试，而不是遮挡。
        /// </summary>
        private bool ApplyOcclusionSuppression(IntPtr taskbar, int x, int y, int width, int height)
        {
            if (!AppSettings.Current.HideWidgetWhenTaskbarHidden)
            {
                _occludedStreak = 0;
                _visibleStreak++;
                if (_hiddenByOcclusion && _visibleStreak >= OcclusionHysteresis)
                {
                    _hiddenByOcclusion = false;
                    TaskbarBackdrop.Invalidate();
                    if (!Visible) { Show(); }
                    Log.Info("任务栏恢复可见，挂件恢复显示");
                    NotifyDisplayStateIfChanged();
                }
                return _hiddenByOcclusion;
            }
            Native.RECT widgetRect = new Native.RECT
            {
                Left = x, Top = y, Right = x + width, Bottom = y + height
            };
            bool occluded = false;
            IntPtr blockerHwnd = IntPtr.Zero;
            // 任务栏在 z-order 里找不到时返回 false（未知），按未遮挡继续显示；
            // 真正的定位失败由 Reposition 的 TryGetTaskbarGeometry 负责触发重试。
            // 遮挡判据含面积门槛：窗口必须盖住挂件至少一半面积才算，
            // 只压住顶部几像素的置顶浮窗不再让挂件隐藏（实测 4px 重叠曾导致误隐藏约 15 秒）。
            if (Native.TryIsWidgetOccluded(taskbar, widgetRect, out occluded, out blockerHwnd) && occluded)
            {
                _occludedStreak++;
                _visibleStreak = 0;
                if (!_hiddenByOcclusion && _occludedStreak >= 1)
                {
                    // 钩子、悬停卡片、窗口本体一起收掉，避免残留任何可见元素。
                    _hiddenByOcclusion = true;
                    DisposeWheel();
                    HideCard();
                    if (Visible) { Hide(); }
                    Log.Info("任务栏被遮挡，挂件已隐藏");
                    Log.Info("遮挡窗口：" + Native.DescribeWindow(blockerHwnd));
                    NotifyDisplayStateIfChanged();
                }
                return true;
            }
            _occludedStreak = 0;
            _visibleStreak++;
            if (_hiddenByOcclusion && _visibleStreak >= OcclusionHysteresis)
            {
                _hiddenByOcclusion = false;
                // 遮挡期间可能换过壁纸/主题，恢复时丢掉旧底色重新采样。
                TaskbarBackdrop.Invalidate();
                if (!Visible) { Show(); }
                Log.Info("任务栏恢复可见，挂件恢复显示");
                NotifyDisplayStateIfChanged();
            }
            return _hiddenByOcclusion;
        }

        private void Render()
        {
            if (_failed && DateTime.Now < _nextRetryAt) { return; }
            Native.RECT taskbarRect;
            Native.RECT notifyRect;
            IntPtr taskbar;
            if (!Native.TryGetTaskbarGeometry(out taskbar, out taskbarRect, out notifyRect))
            {
                NoteFailure();
                return;
            }
            RenderWithGeometry(taskbar, taskbarRect, notifyRect);
        }

        /// <summary>
        /// 用已经取到的任务栏几何完成一次渲染。Reposition 刚枚举过任务栏，
        /// 直接复用结果，省掉每 250ms 轮询里重复的一轮 FindWindow/FindWindowEx/GetWindowRect。
        /// </summary>
        private void RenderWithGeometry(IntPtr taskbar, Native.RECT taskbarRect, Native.RECT notifyRect)
        {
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
            if (_lastTrayHandle != taskbar || taskbarRect.Bottom - taskbarRect.Top != _height)
            {
                _light = Theme.IsSystemTaskbarDark() == false;
            }
            _lastTrayHandle = taskbar;
            int screenX = notifyRect.Left - _width - 10 + AppSettings.Current.TaskbarOffsetX;
            int screenY = notifyRect.Top + (notifyRect.Bottom - notifyRect.Top - _height) / 2;
            // 任务栏设为「自动隐藏」时 TrayNotifyWnd 会被挪到屏幕外（top 变负），
            // 跟着算出来的坐标会把挂件放到看不见的地方，看起来就是"挂件消失了"。
            // 这种情况直接不显示，托盘图标会兜底，等任务栏滑回来再画。
            if (!IsOnScreen(screenX, screenY))
            {
                // 已经画过一次才允许隐藏：启动瞬间任务栏可能还没就位，
                // 那时 Hide 会造成一帧闪烁，看起来像闪一下就不见了。
                DisposeWheel();
                HideCard();
                if (_painted && Visible) { Hide(); }
                NotifyDisplayStateIfChanged();
                return;
            }
            // 遮挡判定必须在任何 SetWindowPos(HwndTopMost) 之前：
            // 否则挂件会被重新提到置顶层，又盖回游戏画面上。
            if (ApplyOcclusionSuppression(taskbar, screenX, screenY, _width, _height))
            {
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
                InstallWheel();
                RefreshHoverCard();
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
            InstallWheel();
            RefreshHoverCard();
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
            // 指纹必须基于实际画出来的 items，而不是 snapshot.ConnectedDevices：
            // 无连接设备时画的是 TaskbarItemFallback 的陈旧项，只看快照的指纹永远不变，
            // 电量更新和 30 分钟过期都追不上，旧读数会一直停在挂件上。
            return BuildItemsRenderKey(_items, _light, factor, barHeight) +
                "|" + (_single ? "1" : "0") + (_brandColors ? "1" : "0") +
                (_showIcon ? "1" : "0") +
                "|" + (AppSettings.Current.IconFont ?? "auto") +
                "|" + AppSettings.Current.DigitPercent +
                "|" + (AppSettings.Current.IconStyle ?? "soft") +
                "|" + _currentKey + "|" + _currentIndex;
        }

        /// <summary>
        /// 渲染指纹：以实际画在挂件上的 TaskbarStripItem 为准，覆盖键、电量、状态、
        /// 充电、低电、变淡、类别/名称、强调色，以及明暗/缩放/条高。
        /// 任何一项变化都必须让指纹变化，否则渲染会被跳过、画面停留在旧数据。
        /// </summary>
        internal static string BuildItemsRenderKey(IList<TaskbarStripItem> items, bool light, float scale, int barHeight)
        {
            StringBuilder key = new StringBuilder(160);
            key.Append(light ? 'L' : 'D').Append('|')
                .Append(barHeight).Append('|')
                .Append((int)Math.Round(scale * 100)).Append('|');
            if (items == null)
            {
                return key.ToString();
            }
            for (int i = 0; i < items.Count; i++)
            {
                TaskbarStripItem item = items[i];
                if (item == null)
                {
                    key.Append("-;");
                    continue;
                }
                DeviceState device = item.Device;
                key.Append(item.Key ?? "").Append('=')
                    .Append(item.HasValue ? item.Percent : -1).Append(',')
                    .Append((int)(device == null ? DeviceStatus.Offline : device.Status)).Append(',')
                    .Append(item.Charging ? 1 : 0).Append(',')
                    .Append(item.Low ? 1 : 0).Append(',')
                    .Append(item.Dim ? 1 : 0).Append(',')
                    .Append(item.Placeholder ? 1 : 0).Append(',')
                    .Append((int)(device == null ? DeviceCategory.Mouse : device.Category)).Append(',')
                    .Append(device == null ? "" : (device.DisplayName ?? "")).Append(',')
                    .Append((int)item.Accent).Append(';');
            }
            return key.ToString();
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
            if (_check.Enabled)
            {
                _nextRetryAt = DateTime.MinValue;
                Render();
            }
        }

        /// <summary>
        /// 任务栏暂时不可用：记录退避并回退托盘，但不停掉轮询。
        /// 退避倍率 1s→2s→4s→…→30s 封顶，任务栏恢复（TaskbarCreated、DPI/会话恢复、设置变更）
        /// 会把下一次重试提前到立即。只有用户关闭或退出才真正 Stop/Dispose。
        /// </summary>
        private void NoteFailure()
        {
            if (_firstFailure == DateTime.MinValue) _firstFailure = DateTime.Now;
            if (!_failed)
            {
                _failed = true;
                DisposeWheel();
                HideCard();
                if (Visible) { Hide(); }
                Log.Warn("任务栏挂件暂时无法定位，已回退到托盘图标，将自动重试");
                NotifyDisplayStateIfChanged();
            }
            _retryDelaySeconds = Math.Min(_retryDelaySeconds * 2, 30);
            _nextRetryAt = DateTime.Now.AddSeconds(_retryDelaySeconds);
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
            // 数据变成占位符后，原先的悬停卡片必须收掉，否则用户看到的是上一台设备的旧卡片。
            if (_hoverIndex >= 0 && _hoverIndex < items.Count &&
                items[_hoverIndex] != null && items[_hoverIndex].Placeholder)
            {
                _hoverIndex = -1;
                HideCard();
            }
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
            if (IsPlaceholderDevice(device))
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

        /// <summary>占位符槽位没有真实设备（一台都读不到），点它时要让面板给出原因。</summary>
        internal static bool IsPlaceholderDevice(DeviceState device)
        {
            return device == null;
        }

        /// <summary>
        /// 按当前指针重新命中测试刷新悬停卡片：布局、设备列表或选中设备变了，
        /// 即使鼠标没移动也要跟上，离开挂件或变成占位符就隐藏。
        /// </summary>
        private void RefreshHoverCard()
        {
            if (_layout == null) { return; }
            int clientX = Cursor.Position.X - Left;
            int index = _layout.HitTest(clientX);
            if (index != _hoverIndex)
            {
                _hoverIndex = index;
                if (index >= 0) { ShowCard(index); } else { HideCard(); }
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
                _visibilityCheck.Stop();
                _visibilityCheck.Dispose();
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
