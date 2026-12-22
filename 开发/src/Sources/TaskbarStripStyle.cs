using System;
using System.Drawing;

namespace DeviceBattery
{
    /// <summary>
    /// 任务栏显示的一段内容：字形 / 数字 / 闪电，各自带颜色与透明度。
    /// 规则集中在这里做纯函数，方便断言；渲染只管把 Piece 画到分层窗口上。
    /// 只借鉴 BatteryHub 的视觉事实（字形码点、颜色、状态语义），不复制其源码。
    /// </summary>
    internal sealed class TaskbarPiece
    {
        public string Text;
        public Color Color;
        public int Alpha = 255;
        /// <summary>这段属于哪台设备，-1 表示与设备无关的占位（如无设备字形）。</summary>
        public int DeviceIndex = -1;
        /// <summary>这段之后留多少设计像素（96dpi）。</summary>
        public int GapAfter;
    }

    internal static class TaskbarStripStyle
    {
        // Segoe Fluent Icons / MDL2 的码点，属于字形标识，不是源码。
        internal const string GlyphMouse = "\uE962";
        internal const string GlyphHeadset = "\uE7F6";
        internal const string GlyphKeyboard = "\uE765";
        internal const string GlyphGamepad = "\uE7FC";
        internal const string GlyphOther = "\uE83F";
        internal const string GlyphBolt = "\uE945";
        internal const string GlyphBatteryUnknown = "\uE996";
        internal const string GlyphRefresh = "\uE72C";

        // 设计坐标下的间距（96dpi）。
        internal const int Pad = 8;
        internal const int GapGlyphToNumber = 5;
        internal const int GapNumberToBolt = 2;
        internal const int GapBetweenDevices = 14;

        internal static string GlyphFor(DeviceCategory category)
        {
            switch (category)
            {
                case DeviceCategory.Mouse: return GlyphMouse;
                case DeviceCategory.Headset: return GlyphHeadset;
                case DeviceCategory.Keyboard: return GlyphKeyboard;
                case DeviceCategory.Gamepad: return GlyphGamepad;
                default: return GlyphOther;
            }
        }

        /// <summary>没有单独设置时用的默认低电阈值（与参考项目一致）。</summary>
        internal const int DefaultLowThreshold = 15;

        /// <summary>
        /// 设备是否处于低电：有读数、未充电、且电量不高于这台设备自己的阈值。
        /// 设置里没给这台设备设过阈值时用默认 15%。
        /// </summary>
        internal static bool IsLow(DeviceState device)
        {
            if (device == null || !device.HasValue || device.Status == DeviceStatus.Charging)
            {
                return false;
            }
            int threshold = AppSettings.GetDeviceAlertThreshold(device.Id);
            if (threshold <= 0)
            {
                threshold = DefaultLowThreshold;
            }
            return device.PercentOrZero <= threshold;
        }

        /// <summary>设备是否休眠/过期（任务栏上整体变淡）。</summary>
        internal static bool IsAsleep(DeviceState device)
        {
            return device != null &&
                   (device.Status == DeviceStatus.Sleeping || device.Status == DeviceStatus.Stale);
        }

        /// <summary>充电标记：未充满是绿闪电，充满是蓝闪电；其它状态没有标记。</summary>
        internal static bool TryBolt(DeviceState device, bool light, out string glyph, out Color color)
        {
            glyph = null;
            color = Color.Transparent;
            if (device == null || device.Status != DeviceStatus.Charging)
            {
                return false;
            }
            glyph = GlyphBolt;
            color = BoltColor(light, device != null && device.HasValue &&
                device.PercentOrZero >= 100, false);
            return true;
        }

        /// <summary>挂件与托盘共用的淡化前景色：只按系统任务栏明暗取，不随应用主题变。</summary>
        internal static Color DimForeground(bool light)
        {
            return light ? Color.FromArgb(120, 120, 120) : Color.FromArgb(185, 185, 185);
        }

        /// <summary>
        /// 挂件与托盘共用的数字色：自动配色时黑/白 + 低电红（低电优先于淡化），
        /// 关闭自动配色时统一用显式固定色。这是同一个读数不会在左/右变色、也不会随应用主题变色的唯一依据。
        /// </summary>
        internal static Color DigitColor(bool light, bool low, bool dim, bool autoColor, int customArgb)
        {
            if (!autoColor)
            {
                return Color.FromArgb(255, Color.FromArgb(customArgb));
            }
            if (low)
            {
                return Theme.TaskbarLow(light);
            }
            return dim ? DimForeground(light) : Theme.TaskbarForeground(light);
        }

        /// <summary>挂件与托盘共用的设备字形色（品牌色由挂件另行叠加）。</summary>
        internal static Color GlyphColor(bool light, bool dim, bool autoColor, int customArgb)
        {
            if (!autoColor)
            {
                return Color.FromArgb(255, Color.FromArgb(customArgb));
            }
            return dim ? DimForeground(light) : Theme.TaskbarForeground(light);
        }

        /// <summary>挂件与托盘共用的闪电色：充满蓝、充电中绿、淡化时压灰。</summary>
        internal static Color BoltColor(bool light, bool full, bool dim)
        {
            if (dim)
            {
                return DimForeground(light);
            }
            return full ? Theme.TaskbarFull(light) : Theme.TaskbarCharging(light);
        }

        /// <summary>按设备状态取统一数字色（供托盘图标与预览直接调用）。</summary>
        internal static Color DigitColor(DeviceState device, bool light)
        {
            if (device == null || !device.HasValue)
            {
                return GlyphColor(light, true, AppSettings.Current.AutoColor,
                    AppSettings.Current.CustomColorArgb);
            }
            return DigitColor(light, IsLow(device), IsDim(device),
                AppSettings.Current.AutoColor, AppSettings.Current.CustomColorArgb);
        }

        /// <summary>设备是否休眠/过期/离线/异常（挂件与托盘统一淡化）。</summary>
        internal static bool IsDim(DeviceState device)
        {
            return device == null || !device.HasValue ||
                   !DeviceVisibility.IsDisplayable(device) ||
                   device.Status == DeviceStatus.Sleeping || device.Status == DeviceStatus.Stale ||
                   device.Status == DeviceStatus.Offline || device.Status == DeviceStatus.Error;
        }

        /// <summary>把一台设备变成 2~3 段 Piece（字形 + 数字 + 可选闪电）。</summary>
        internal static void AddDevice(System.Collections.Generic.List<TaskbarPiece> pieces,
            DeviceState device, int index, bool light)
        {
            bool asleep = IsAsleep(device);
            int alpha = asleep ? 120 : 255;
            bool low = IsLow(device);
            Color glyph = GlyphColor(light, asleep,
                AppSettings.Current.AutoColor, AppSettings.Current.CustomColorArgb);
            Color digit = DigitColor(light, low, asleep,
                AppSettings.Current.AutoColor, AppSettings.Current.CustomColorArgb);

            pieces.Add(new TaskbarPiece
            {
                Text = GlyphFor(device == null ? DeviceCategory.Unknown : device.Category),
                Color = glyph,
                Alpha = alpha,
                DeviceIndex = index,
                GapAfter = GapGlyphToNumber
            });

            string text = device != null && device.HasValue
                ? device.PercentOrZero.ToString() + "%"
                : "?";
            pieces.Add(new TaskbarPiece
            {
                Text = text,
                Color = digit,
                Alpha = alpha,
                DeviceIndex = index,
                GapAfter = 0
            });

            string boltGlyph;
            Color boltColor;
            if (TryBolt(device, light, out boltGlyph, out boltColor))
            {
                pieces[pieces.Count - 1].GapAfter = GapNumberToBolt;
                pieces.Add(new TaskbarPiece
                {
                    Text = boltGlyph,
                    Color = boltColor,
                    Alpha = alpha,
                    DeviceIndex = index,
                    GapAfter = 0
                });
            }
        }

        /// <summary>
        /// 托盘数字图标颜色：与任务栏挂件走同一套状态语义（跟随系统任务栏明暗的黑白字 +
        /// 低电红 + 淡化），不再按电量分级取色，也不随应用浅/深色主题变化。
        /// 关掉「按电量自动配色」时显式固定色优先。
        /// </summary>
        internal static Color TrayIconColor(DeviceState device)
        {
            return DigitColor(device, !Theme.IsSystemTaskbarDark());
        }

        /// <summary>无设备时也给一个淡色电池字形，保证任务栏条有可点的目标。</summary>
        internal static TaskbarPiece UnknownDevicePiece(bool light)
        {
            return new TaskbarPiece
            {
                Text = GlyphBatteryUnknown,
                Color = Theme.TaskbarForeground(light),
                Alpha = 110,
                DeviceIndex = -1,
                GapAfter = 0
            };
        }
    }
}
