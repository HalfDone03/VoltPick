using System;
using System.Runtime.InteropServices;

namespace DeviceBattery
{
    /// <summary>
    /// 空闲时把工作集交给系统回收。
    ///
    /// 说明：EmptyWorkingSet 只把可换出的页面移出工作集，任务管理器里的“内存”显示会明显变小，
    /// 但私有提交内存不变；下次交互时这些页面会按需换回来。所以只在所有界面都隐藏、
    /// 且已经长时间没有操作时才做，并且限频，避免频繁缺页拖慢界面。
    /// 失败一律静默：拿不到进程句柄或系统拒绝回收都不影响主程序。
    /// </summary>
    internal static class WorkingSetTrim
    {
        [DllImport("psapi.dll", SetLastError = true)]
        private static extern bool EmptyWorkingSet(IntPtr process);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        /// <summary>所有界面隐藏后至少空闲这么久才回收。</summary>
        internal static readonly TimeSpan IdleThreshold = TimeSpan.FromSeconds(60);
        /// <summary>两次回收之间至少间隔这么久，防止刚换回页面又被立刻换出。</summary>
        internal static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(300);

        /// <summary>
        /// 是否应该做一次空闲回收。纯函数，不碰进程状态，方便回归测试。
        /// 条件：没有任何界面可见；距上次看到界面可见 ≥ IdleThreshold；
        /// 从未回收过，或距上次回收 ≥ MinInterval。时钟回拨时返回 false。
        /// </summary>
        internal static bool ShouldTrimIdle(bool anyWindowVisible, DateTime lastActivityUtc,
            DateTime lastTrimUtc, DateTime nowUtc)
        {
            if (anyWindowVisible) return false;
            if (nowUtc < lastActivityUtc) return false;
            if (nowUtc - lastActivityUtc < IdleThreshold) return false;
            if (lastTrimUtc != DateTime.MinValue)
            {
                if (nowUtc < lastTrimUtc) return false;
                if (nowUtc - lastTrimUtc < MinInterval) return false;
            }
            return true;
        }

        /// <summary>执行一次工作集回收。成功返回 true；任何失败都静默返回 false。</summary>
        internal static bool Trim()
        {
            try
            {
                return EmptyWorkingSet(GetCurrentProcess());
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
