namespace DeviceBattery
{
    /// <summary>
    /// 托盘图标的可见性规则，独立成纯函数便于断言。
    /// 任务栏挂件正常显示时隐藏托盘图标，否则同一个电量会在任务栏和通知区各出现一次。
    /// </summary>
    internal static class TrayIconPolicy
    {
        /// <summary>
        /// 是否显示托盘图标。
        /// <para>displayMode 为 "separate" 时按设备分别出图标，挂件不参与，托盘照旧显示。</para>
        /// <para>widgetEnabled 表示用户在设置里开着挂件；widgetFailed 表示挂件定位/合成失败。</para>
        /// <para>
        /// widgetHasContent 表示挂件真的画出了电量。挂件退化成空占位符时必须把托盘图标放回来，
        /// 否则任务栏和通知区两边都看不到电量，用户会以为程序挂了。
        /// </para>
        /// <para>
        /// widgetSuppressed 表示挂件正被全屏应用临时隐藏。这时要把托盘图标放回来，
        /// 否则全屏期间两边都看不到电量；全屏时任务栏本身也被游戏盖住，
        /// 多出来的托盘图标不会干扰游戏，退出全屏后挂件恢复、托盘图标再自动隐藏。
        /// </para>
        /// </summary>
        internal static bool ShowTrayIcon(string displayMode, bool widgetEnabled, bool widgetFailed,
            bool widgetHasContent, bool widgetSuppressed)
        {
            if (string.Equals(displayMode, "separate", System.StringComparison.Ordinal))
            {
                return true;
            }
            if (!widgetEnabled || widgetFailed)
            {
                return true;
            }
            if (widgetSuppressed)
            {
                return true;
            }
            return !widgetHasContent;
        }
    }
}
