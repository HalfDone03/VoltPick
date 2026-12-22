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
        /// <para>
        /// 挂件没被遮挡、没被移出屏幕、窗口确实可见时隐藏托盘，避免同一电量出现两次。</para>
        internal static bool ShowTrayIcon(string displayMode, bool widgetActuallyShowing)
        {
            if (string.Equals(displayMode, "separate", System.StringComparison.Ordinal))
            {
                return true;
            }
            return !widgetActuallyShowing;
        }

        /// <summary>
        /// 主托盘图标被隐藏时（挂件真正显示），低电提醒仍要有独立通知通道：
        /// NotifyIcon.ShowBalloonTip 对不可见图标是静默失败的，不能靠同一个图标。
        /// </summary>
        internal static bool NeedsSeparateBalloonIcon(bool trayVisible)
        {
            return !trayVisible;
        }
    }
}
