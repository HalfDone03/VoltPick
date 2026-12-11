using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace DeviceBattery
{
    /// <summary>挂件里一台设备的绘制数据。字段对应参考项目 main.cpp 的 WidgetItem。</summary>
    internal sealed class TaskbarStripItem
    {
        public DeviceState Device;
        public string Key;
        public string Glyph;
        public string PercentText;
        public int Percent;
        public bool HasValue;
        public bool Charging;
        public bool Dim;
        public bool Low;
        public bool Bluetooth;
        public bool Placeholder;
        public TaskbarAccent Accent;
    }

    /// <summary>
    /// 一个设备槽位的排版结果。图标占一列，百分比整段占一个等宽列并左对齐：
    /// 这样 70 紧贴图标、5 和 100 又不会让整条挂件改宽度。
    /// </summary>
    internal sealed class TaskbarStripBox
    {
        public int ItemIndex;
        public string Glyph;
        public string Text;
        public string Bolt;
        public Color GlyphColor;
        public Color TextColor;
        public Color BoltColor;
        public bool ShowBar;
        public Color BarColor;
        public Color BarTrack;
        public int HitLeft;
        public int HitRight;
        public Rectangle IconRect;
        public Rectangle TextRect;
        public Rectangle BoltRect;
        public Rectangle BarRect;
    }

    internal sealed class TaskbarStripLayout
    {
        public int Width;
        public int Height;
        public int CurrentIndex;
        public bool Single;
        public bool ShowIcon;
        public List<TaskbarStripBox> Boxes = new List<TaskbarStripBox>();

        internal int HitTest(int x)
        {
            if (Single)
            {
                return Boxes.Count == 0 ? -1 : CurrentIndex;
            }
            for (int i = 0; i < Boxes.Count; i++)
            {
                TaskbarStripBox box = Boxes[i];
                if (x >= box.HitLeft && x < box.HitRight)
                {
                    return box.ItemIndex;
                }
            }
            return -1;
        }
    }

    internal sealed class TaskbarFonts
    {
        public Font Icon;
        public Font Text;
        public Font Bolt;

        internal void Dispose()
        {
            if (Icon != null) { Icon.Dispose(); Icon = null; }
            if (Text != null) { Text.Dispose(); Text = null; }
            if (Bolt != null) { Bolt.Dispose(); Bolt = null; }
        }
    }

    /// <summary>
    /// 任务栏挂件的排版与绘制。每个设备固定占「图标 + 百分比 + 充电标记」三段，
    /// 百分比按最宽的「100」量宽并左对齐，所以电量变化或滚轮换设备时整条宽度不跳。
    /// showIcon=false 时去掉图标段，只显示百分比，间距单独收紧。
    /// 绘制走 GDI 文本（TransparencyKey 路径），不依赖逐像素 alpha。
    /// </summary>
    internal static class TaskbarReferenceRenderer
    {
        private const int DesignHeight = 40;
        private const int DesignIconCell = 20;
        private const int DesignInnerGap = 3;
        private const int DesignBoltGap = 3;
        private const int DesignPadLeft = 6;
        private const int DesignPadRight = 6;
        private const int DesignDeviceGap = 16;

        private const int DesignIconFont = 16;
        private const int DesignTextFont = 13;
        private const int DesignBoltFont = 12;

        private const TextFormatFlags LeftFlags =
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        private const TextFormatFlags CenterFlags =
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        // 电量数字靠右：紧贴闪电/右侧留白，和任务栏原生图标的视觉重心一致。
        private const TextFormatFlags RightFlags =
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        /// <summary>
        /// 文字在数字列内实际绘制时的左边缘（相对列左边界）。
        /// 靠右对齐时它等于「列宽 - 文字宽」，不同位数的右边缘因此完全一致。
        /// </summary>
        internal static int TextLeftOffsetForTests(string text, TaskbarFonts fonts, float scale)
        {
            int cell = TextCell(fonts, scale);
            int width = Measure(text, fonts.Text).Width;
            return Math.Max(0, cell - width);
        }

        /// <summary>整条挂件的高度（像素）：按 DPI 放大，最少 24，最多 72。</summary>
        internal static int HeightFor(float scale)
        {
            int height = (int)Math.Round(DesignHeight * scale);
            if (height < 24) return 24;
            if (height > 72) return 72;
            return height;
        }

        /// <summary>
        /// 数字列宽度：按「100」量一次，保证所有读数等宽、滚轮换设备时整条宽度不跳。
        /// 数字在列内居中，所以两位数和三位数的视觉重心都在列中央。
        /// </summary>
        internal static int TextCell(TaskbarFonts fonts, float scale)
        {
            int width = Measure("100", fonts.Text).Width;
            int minimum = Px(26, scale);
            return Math.Max(minimum, width);
        }

        internal static TaskbarStripLayout Build(List<TaskbarStripItem> items, int currentIndex,
            bool single, bool light, bool brandColors, bool showIcon, float scale, int height, TaskbarFonts fonts)
        {
            TaskbarStripLayout layout = new TaskbarStripLayout();
            layout.Single = single;
            layout.ShowIcon = showIcon;
            if (height < 24) height = HeightFor(scale);
            if (height > 72) height = 72;
            layout.Height = height;
            if (items == null || items.Count == 0)
            {
                return layout;
            }
            if (currentIndex < 0 || currentIndex >= items.Count)
            {
                currentIndex = 0;
            }
            layout.CurrentIndex = currentIndex;

            int iconCell = showIcon ? Px(DesignIconCell, scale) : 0;
            int innerGap = showIcon ? Px(DesignInnerGap, scale) : 0;
            int textCell = TextCell(fonts, scale);
            bool anyCharging = false;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Charging && !items[i].Placeholder)
                {
                    anyCharging = true;
                }
            }
            int boltGap = anyCharging ? Px(DesignBoltGap, scale) : 0;
            int boltCell = anyCharging
                ? Math.Max(Px(10, scale), Measure("\uE945", fonts.Bolt).Width + Px(1, scale))
                : 0;

            int slot = iconCell + innerGap + textCell + boltGap + boltCell;
            int padLeft = Px(DesignPadLeft, scale);
            int padRight = Px(DesignPadRight, scale);
            int deviceGap = Px(DesignDeviceGap, scale);

            int count = single ? 1 : items.Count;
            layout.Width = padLeft + slot * count + deviceGap * (count - 1) + padRight;

            for (int i = 0; i < count; i++)
            {
                int index = single ? currentIndex : i;
                int left = padLeft + (slot + deviceGap) * i;
                AddBox(layout, items[index], index, left, iconCell, innerGap, textCell,
                    boltGap, boltCell, light, brandColors, height, scale);
            }
            return layout;
        }

        private static void AddBox(TaskbarStripLayout layout, TaskbarStripItem item, int index, int left,
            int iconCell, int innerGap, int textCell, int boltGap, int boltCell,
            bool light, bool brandColors, int height, float scale)
        {
            TaskbarStripBox box = new TaskbarStripBox();
            box.ItemIndex = index;
            box.Glyph = layout.ShowIcon ? item.Glyph : null;
            box.Text = string.IsNullOrEmpty(item.PercentText) ? string.Empty : item.PercentText;
            box.Bolt = item.Charging && !item.Placeholder ? "\uE945" : null;

            // 颜色统一走 Theme.Taskbar*，不要在渲染器里另写一套字面量：
            // 之前这里把充电色硬编码成蓝色，而主题里"充电中"是绿色、"已充满"才是蓝色，
            // 结果绿闪电永远不出现。
            Color foreground = Theme.TaskbarForeground(light);
            Color low = Theme.TaskbarLow(light);
            Color dim = light ? Color.FromArgb(120, 120, 120) : Color.FromArgb(185, 185, 185);
            Color brand = TaskbarBrand.ColorFor(item.Accent, light);

            // 充电标记：充满用蓝色、充电中用绿色；其它状态没有标记。
            Color boltColor = foreground;
            if (item.Charging && !item.Placeholder)
            {
                boltColor = item.HasValue && item.Percent >= 100
                    ? Theme.TaskbarFull(light)
                    : Theme.TaskbarCharging(light);
            }

            box.GlyphColor = brandColors && item.Accent != TaskbarAccent.None ? brand : foreground;
            box.TextColor = item.Low ? low : foreground;
            box.BoltColor = boltColor;
            if (item.Dim)
            {
                // 变淡只压图标和闪电；低电红色要留住，否则"休眠 + 低电"看不出告警。
                box.GlyphColor = dim;
                box.BoltColor = dim;
                if (!item.Low)
                {
                    box.TextColor = dim;
                }
            }

            int x = left;
            box.IconRect = new Rectangle(x, 0, iconCell, height);
            x += iconCell + innerGap;
            box.TextRect = new Rectangle(x, 0, textCell, height);
            x += textCell + boltGap;
            box.BoltRect = new Rectangle(x, 0, boltCell, height);

            box.HitLeft = left;
            box.HitRight = left + iconCell + innerGap + textCell + boltGap + boltCell;

            if (brandColors && item.Accent != TaskbarAccent.None && item.HasValue && !item.Placeholder)
            {
                box.ShowBar = true;
                box.BarColor = item.Charging ? boltColor : (item.Low ? low : brand);
                box.BarTrack = light ? Color.FromArgb(196, 196, 196) : Color.FromArgb(88, 88, 88);
                int barHeight = Math.Max(2, Px(2, scale));
                box.BarRect = new Rectangle(box.TextRect.Left, height - barHeight, textCell, barHeight);
            }
            else
            {
                box.ShowBar = false;
                box.BarRect = Rectangle.Empty;
            }
            layout.Boxes.Add(box);
        }

        /// <summary>
        /// 在离屏 32bpp 位图上绘制。文字走 GDI+ 的 AntiAliasGridFit：
        /// 色键窗口只能画二值硬边，逐像素 alpha 才能得到平滑边缘。
        /// </summary>
        internal static void Draw(Graphics graphics, TaskbarStripLayout layout, TaskbarFonts fonts)
        {
            if (graphics == null || layout == null || fonts == null)
            {
                return;
            }
            // 不透明背景上 TextRenderer 走 GDI ClearType，亚像素抗锯齿比 GDI+ 更锐利，
            // 而且和任务栏其它图标（同样 GDI 画的）风格一致。
            DrawCore(graphics, layout, fonts);
        }

        private static void DrawCore(Graphics graphics, TaskbarStripLayout layout, TaskbarFonts fonts)
        {
            for (int i = 0; i < layout.Boxes.Count; i++)
            {
                TaskbarStripBox box = layout.Boxes[i];
                if (!string.IsNullOrEmpty(box.Glyph))
                {
                    DrawCentered(graphics, box.Glyph, fonts.Icon, box.IconRect, box.GlyphColor);
                }
                if (!string.IsNullOrEmpty(box.Text))
                {
                    // 数字列按「100」预留宽度，靠右对齐：个位数和三位数的右边缘都对齐，
                    // 整条挂件右边界稳定，读数看起来是"贴在右边"的。
                    DrawRight(graphics, box.Text, fonts.Text, box.TextRect, box.TextColor);
                }
                if (!string.IsNullOrEmpty(box.Bolt))
                {
                    DrawCentered(graphics, box.Bolt, fonts.Bolt, box.BoltRect, box.BoltColor);
                }
                if (box.ShowBar)
                {
                    using (SolidBrush track = new SolidBrush(box.BarTrack))
                    {
                        graphics.FillRectangle(track, box.BarRect);
                    }
                    int percent = PercentOf(box.Text);
                    int fillWidth = Math.Max(percent > 0 ? 1 : 0, box.BarRect.Width * percent / 100);
                    if (fillWidth > 0)
                    {
                        using (SolidBrush fill = new SolidBrush(box.BarColor))
                        {
                            graphics.FillRectangle(fill, new Rectangle(box.BarRect.Left,
                                box.BarRect.Top, fillWidth, box.BarRect.Height));
                        }
                    }
                }
            }
        }

        private static void DrawLeft(Graphics graphics, string text, Font font, Rectangle bounds, Color color)
        {
            TextRenderer.DrawText(graphics, text, font, bounds, color, LeftFlags);
        }

        private static void DrawCentered(Graphics graphics, string text, Font font, Rectangle bounds, Color color)
        {
            TextRenderer.DrawText(graphics, text, font, bounds, color, CenterFlags);
        }

        private static void DrawRight(Graphics graphics, string text, Font font, Rectangle bounds, Color color)
        {
            TextRenderer.DrawText(graphics, text, font, bounds, color, RightFlags);
        }

        /// <summary>从「95%」里取出 0..100；读不到时按 0 处理，不画进度。</summary>
        internal static int PercentOf(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }
            // 兼容带与不带百分号的两种写法："70" 和 "70%" 都算 70。
            string digits = text.Trim();
            int end = digits.IndexOf('%');
            if (end >= 0)
            {
                digits = digits.Substring(0, end);
            }
            int percent;
            if (!int.TryParse(digits, out percent))
            {
                return 0;
            }
            if (percent < 0) return 0;
            if (percent > 100) return 100;
            return percent;
        }

        private static Size Measure(string text, Font font)
        {
            if (string.IsNullOrEmpty(text) || font == null)
            {
                return Size.Empty;
            }
            return TextRenderer.MeasureText(text, font, Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        private static int Px(int design, float scale)
        {
            int value = (int)Math.Round(design * scale);
            return value < 1 ? 1 : value;
        }

        /// <summary>挂件用到的字体尺寸，供 TaskbarWidget 建字体时复用。</summary>
        /// <summary>
        /// 按 DPI 和设置里的「数字大小」算三套字号。
        /// digitPercent 沿用托盘那档语义：≤66 较小、≤80 标准、&gt;80 较大，
        /// 这样用户在托盘上选的档位，挂件也跟着变。
        /// </summary>
        internal static void FontSizes(float scale, out int icon, out int text, out int bolt)
        {
            FontSizes(scale, 100, out icon, out text, out bolt);
        }

        internal static void FontSizes(float scale, int digitPercent, out int icon, out int text, out int bolt)
        {
            // 0 表示「不显示数字」：文字降到最小，靠图标表达。
            int textDesign = DesignTextFont;
            if (digitPercent <= 0)
            {
                textDesign = 9;
            }
            else if (digitPercent <= 66)
            {
                textDesign = DesignTextFont - 2;
            }
            else if (digitPercent <= 80)
            {
                textDesign = DesignTextFont - 1;
            }
            else if (digitPercent > 90)
            {
                textDesign = DesignTextFont + 1;
            }
            icon = Px(DesignIconFont, scale);
            text = Px(textDesign, scale);
            bolt = Px(DesignBoltFont, scale);
        }
    }
}
