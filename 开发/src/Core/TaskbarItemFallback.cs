using System;
using System.Collections.Generic;

namespace DeviceBattery
{
    /// <summary>
    /// 任务栏挂件该画哪些设备的判定，独立成纯函数便于断言。
    /// <para>
    /// 背景：设备休眠或暂时不响应时 <see cref="BatteryService"/> 会把状态降级成
    /// Sleeping，而 <see cref="DeviceVisibility.IsConnected"/> 明确排除 Sleeping，
    /// 于是挂件拿到空列表、退化成占位符——用户看到的就是「电量只闪一下就不见了」。
    /// </para>
    /// <para>
    /// 这里允许把「最近还读到过电量」的设备继续画出来，但必须变淡，
    /// 表达的是「这是最后一次成功读数，不是最新的」。超过陈旧窗口才真的放弃。
    /// </para>
    /// </summary>
    internal static class TaskbarItemFallback
    {
        /// <summary>默认陈旧窗口：超过这个时长没有新读数就不再显示。</summary>
        internal const int DefaultStaleWindowMinutes = 30;

        /// <summary>
        /// 选出挂件要画的设备。
        /// </summary>
        /// <param name="all">快照里的全部设备。</param>
        /// <param name="now">当前时间。</param>
        /// <param name="staleWindowMinutes">陈旧窗口（分钟）；小于等于 0 时用默认值。</param>
        internal static List<DeviceState> Select(IList<DeviceState> all, DateTime now, int staleWindowMinutes)
        {
            List<DeviceState> result = new List<DeviceState>();
            if (all == null || all.Count == 0)
            {
                return result;
            }

            // 第一优先：当前就可见、且这次真的读到了电量的设备。
            // 用户「强制显示」的无读数设备不进挂件：它留在面板里并写明原因，
            // 否则单设备模式下会把真正有电量的设备挤掉、挂件只剩一个 ?。
            for (int i = 0; i < all.Count; i++)
            {
                DeviceState device = all[i];
                if (device != null && device.HasValue && DeviceVisibility.IsDisplayable(device))
                {
                    result.Add(device);
                }
            }
            if (result.Count > 0)
            {
                return result;
            }

            // 第二优先：全都不可见了，退回「最近还读到过电量」的设备。
            // 只收睡眠/过期/离线这几种「设备还在、只是这次没读到」的状态；
            // 不支持读取的设备和蓝牙关闭的设备不该借这条路复活。
            int window = staleWindowMinutes > 0 ? staleWindowMinutes : DefaultStaleWindowMinutes;
            DateTime cutoff = now.AddMinutes(-window);
            for (int i = 0; i < all.Count; i++)
            {
                DeviceState device = all[i];
                if (device == null || !device.HasValue || !device.BatterySupported)
                {
                    continue;
                }
                if (device.Status == DeviceStatus.Unsupported ||
                    device.Status == DeviceStatus.BluetoothOff)
                {
                    continue;
                }
                if (device.LastSeen != DateTime.MinValue && device.LastSeen < cutoff)
                {
                    continue;
                }
                result.Add(device);
            }
            return result;
        }

        /// <summary>
        /// 这台设备是不是「借上次读数」显示出来的——是的话挂件要变淡。
        /// 只有当前状态本来就不该显示时才算变淡，正常在线的设备保持原样。
        /// </summary>
        internal static bool IsStale(DeviceState device)
        {
            if (device == null)
            {
                return false;
            }
            return !DeviceVisibility.IsDisplayable(device);
        }
    }
}
