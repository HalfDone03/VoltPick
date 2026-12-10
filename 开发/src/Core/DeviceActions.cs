using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DeviceBattery
{
    /// <summary>设备卡片上可以执行的动作。纯模型，不碰 UI，便于测试。</summary>
    internal enum DeviceActionKind
    {
        Refresh = 0,
        History = 1,
        PinToTray = 2,
        Hide = 3,
        CopyInfo = 4
    }

    internal sealed class DeviceActionItem
    {
        public string Text;
        public DeviceActionKind Kind;
        public bool Enabled = true;
        public bool SeparatorBefore;
    }

    /// <summary>
    /// 设备卡片右键菜单的内容规则：哪些项出现、哪些可用、固定文案怎么变。
    /// 只依赖 DeviceState，不读写设置，也不弹菜单；设置里的“是否已固定”由调用方传入。
    /// </summary>
    internal static class DeviceActions
    {
        public static List<DeviceActionItem> Build(DeviceState device, bool pinnedToTray)
        {
            List<DeviceActionItem> items = new List<DeviceActionItem>();
            if (device == null)
            {
                return items;
            }

            DeviceActionItem refresh = new DeviceActionItem();
            refresh.Text = "刷新这台设备";
            refresh.Kind = DeviceActionKind.Refresh;
            refresh.Enabled = device.Connected && device.BatterySupported;
            items.Add(refresh);

            DeviceActionItem history = new DeviceActionItem();
            history.Text = "查看电量历史";
            history.Kind = DeviceActionKind.History;
            items.Add(history);

            DeviceActionItem pin = new DeviceActionItem();
            pin.Text = pinnedToTray ? "取消固定到托盘" : "固定到托盘";
            pin.Kind = DeviceActionKind.PinToTray;
            items.Add(pin);

            if (device.ForceVisible)
            {
                // 普通设备本来就按“读不到不显示”的规则自动管理，没有“隐藏”这一说；
                // 只有用户显式放开的设备才需要恢复自动隐藏。
                DeviceActionItem hide = new DeviceActionItem();
                hide.Text = "恢复自动隐藏";
                hide.Kind = DeviceActionKind.Hide;
                items.Add(hide);
            }

            DeviceActionItem copy = new DeviceActionItem();
            copy.Text = "复制设备信息";
            copy.Kind = DeviceActionKind.CopyInfo;
            copy.SeparatorBefore = true;
            items.Add(copy);

            return items;
        }

        /// <summary>
        /// 复制到剪贴板的设备摘要。硬件 ID 里的 MAC 用 Log.Redact 抹掉，
        /// 和诊断文本保持同一套脱敏口径。
        /// </summary>
        public static string BuildCopyText(DeviceState device)
        {
            if (device == null)
            {
                return "";
            }

            StringBuilder text = new StringBuilder(256);
            text.AppendLine("VoltPick 设备信息");
            text.Append("名称：").AppendLine(device.DisplayName ?? "");
            text.Append("类型：").AppendLine(device.CategoryText);
            text.Append("连接：").AppendLine(device.TransportText);
            text.Append("状态：").AppendLine(device.StatusText);
            if (device.HasValue)
            {
                text.Append("电量：").Append(device.PercentOrZero.ToString(CultureInfo.InvariantCulture)).AppendLine("%");
            }
            else
            {
                text.AppendLine("电量：读不到");
            }
            if (device.LastReading != null && device.LastReading.Millivolts.HasValue)
            {
                text.Append("电压：").Append(
                    (device.LastReading.Millivolts.Value / 1000.0).ToString("0.00", CultureInfo.InvariantCulture))
                    .AppendLine(" V");
            }
            if (!string.IsNullOrEmpty(device.Id))
            {
                text.Append("ID：").AppendLine(device.Id);
            }
            if (!string.IsNullOrEmpty(device.HardwareId))
            {
                text.Append("硬件：").AppendLine(Log.Redact(device.HardwareId));
            }
            if (device.LastReading != null && device.LastReading.Timestamp != DateTime.MinValue)
            {
                text.Append("更新：").AppendLine(
                    device.LastReading.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            }
            if (!string.IsNullOrEmpty(device.UnsupportedReason))
            {
                text.Append("读不到原因：").AppendLine(device.UnsupportedReason);
            }
            return text.ToString();
        }
    }
}
