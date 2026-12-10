using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DeviceBattery
{
    /// <summary>挂件里一台设备的绘制数据。字段对应参考项目 main.cpp 的 WidgetItem。</summary>
    internal sealed class TaskbarStripItem
    {
        public DeviceState Device;
        public string Key;
        public string Glyph;
        public string Label;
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

    internal sealed class TaskbarStripBox
    {
        public int ItemIndex;
        public string Glyph;
        public string Percent;
        public string Bolt;
        public string Label;
        public Color GlyphColor;
        public Color PercentColor;
        public Color BoltColor;
        public bool ShowBar;
        public Color BarColor;
        public Color BarTrack;
        public int HitLeft;
        public int HitRight;
        public Rectangle IconRect;
        public Rectangle TextRect;
        public Rectangle BoltRect;
        public Rectangle LabelRect;
        public Rectangle BarRect;
    }

    internal sealed class TaskbarStripLayout
    {
        public int Width;
        public int Height;
        public int CurrentIndex;
        public bool Single;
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
        public Font Label;

        internal void Dispose()
        {
            if (Icon != null) { Icon.Dispose(); Icon = null; }
            if (Text != null) { Text.Dispose(); Text = null; }
            if (Bolt != null) { Bolt.Dispose(); Bolt = null; }
            if (Label != null) { Label.Dispose(); Label = null; }
        }
    }

    /// <summary>
    /// 参考项目 widget.cpp LayoutOf/PaintStrip 的移植：
    /// 图标 16px、百分比 13px、固定数字格、图标间距 3px、低电/充电/休眠颜色、
    /// 单设备固定宽度、品牌色图标 + 百分比下进度条。
    /// 使用 GDI 文本绘制（TransparencyKey 路径），不依赖逐像素 alpha。
    /// </summary>
    internal static class TaskbarReferenceRenderer
    {
        private const int DesignPadLeft = 6;
        private const int DesignPadRight = 3;
        private const int DesignIconGap = 3;
        private const int DesignBoltGap = 2;
        private const int DesignDeviceGap = 14;
        private const int DesignBarRoom = 5;

        private const TextFormatFlags CenterFlags =
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        private const TextFormatFlags RightFlags =
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        internal static TaskbarStripLayout Build(List<TaskbarStripItem> items, int currentIndex,
            bool single, bool light, bool brandColors, float scale, int height, TaskbarFonts fonts)
        {
            TaskbarStripLayout layout = new TaskbarStripLayout();
            layout.Single = single;
            if (height < 24) height = 24;
            if (height > 64) height = 64;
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

            int padLeft = Px(DesignPadLeft, scale);
            int padRight = Px(DesignPadRight, scale);
            int iconGap = Px(DesignIconGap, scale);
            int boltGap = Px(DesignBoltGap, scale);
            int deviceGap = Px(DesignDeviceGap, scale);
            int barRoom = Px(DesignBarRoom, scale);

            int iconCell = Px(16, scale);
            bool anyCharging = false;
            for (int i = 0; i < items.Count; i++)
            {
                TaskbarStripItem item = items[i];
                Size glyph = Measure(item.Glyph, fonts.Icon);
                iconCell = Math.Max(iconCell, glyph.Width);
                if (item.Charging && !item.Placeholder)
                {
                    anyCharging = true;
                }
            }
            int textCell = Math.Max(Measure("100%", fonts.Text).Width, Measure("?", fonts.Text).Width);
            if (textCell < Px(24, scale))
            {
                textCell = Px(24, scale);
            }
            int boltWidth = anyCharging ? Measure("\uE945", fonts.Bolt).Width : 0;
            int itemWidth = iconCell + iconGap + textCell +
                (anyCharging ? boltGap + boltWidth : 0);

            if (single)
            {
                layout.Width = padLeft + itemWidth + padRight;
                AddBox(layout, items, currentIndex, padLeft, iconCell, textCell,
                    anyCharging, boltWidth, boltGap, light, brandColors, height, barRoom, fonts, scale);
            }
            else
            {
                layout.Width = padLeft + itemWidth * items.Count + deviceGap * (items.Count - 1) + padRight;
                int x = padLeft;
                for (int i = 0; i < items.Count; i++)
                {
                    AddBox(layout, items, i, x, iconCell, textCell,
                        anyCharging, boltWidth, boltGap, light, brandColors, height, barRoom, fonts, scale);
                    x += itemWidth + deviceGap;
                }
            }
            return layout;
        }

        private static void AddBox(TaskbarStripLayout layout, List<TaskbarStripItem> items, int index,
            int x, int iconCell, int textCell, bool anyCharging, int boltWidth, int boltGap,
            bool light, bool brandColors, int height, int barRoom, TaskbarFonts fonts, float scale)
        {
            TaskbarStripItem item = items[index];
            TaskbarStripBox box = new TaskbarStripBox();
            box.ItemIndex = index;
            box.Glyph = item.Glyph;
            box.Percent = item.PercentText;
            box.Label = item.Label;
            box.Bolt = item.Charging && !item.Placeholder ? "\uE945" : null;

            Color foreground = light ? Color.Black : Color.White;
            Color low = light ? Color.FromArgb(196, 30, 40) : Color.FromArgb(255, 90, 90);
            Color charging = light ? Color.FromArgb(0, 120, 212) : Color.FromArgb(96, 205, 255);
            Color dim = light ? Color.FromArgb(120, 120, 120) : Color.FromArgb(185, 185, 185);
            Color brand = TaskbarBrand.ColorFor(item.Accent, light);

            box.GlyphColor = brandColors && item.Accent != TaskbarAccent.None ? brand : foreground;
            box.PercentColor = item.Low ? low : foreground;
            box.BoltColor = item.Percent >= 100 ? charging : charging;
            if (item.Dim)
            {
                box.GlyphColor = dim;
                box.PercentColor = dim;
                box.BoltColor = dim;
            }

            box.IconRect = new Rectangle(x, 0, iconCell, height);
            box.TextRect = new Rectangle(x + iconCell + Px(DesignIconGap, scale), 0, textCell, height);
            box.BoltRect = new Rectangle(box.TextRect.Right + boltGap, 0,
                Math.Max(0, boltWidth), height);
            box.LabelRect = new Rectangle(box.IconRect.Right - Px(22, scale),
                height - Px(11, scale), Px(21, scale), Px(10, scale));
            box.HitLeft = x;
            box.HitRight = anyCharging ? box.BoltRect.Right : box.TextRect.Right;

            if (brandColors && item.Accent != TaskbarAccent.None && item.HasValue && !item.Placeholder)
            {
                box.ShowBar = true;
                box.BarColor = item.Charging ? charging : (item.Low ? low : brand);
                box.BarTrack = light ? Color.FromArgb(210, 210, 210) : Color.FromArgb(80, 80, 80);
                int barHeight = Math.Max(1, Px(1, scale));
                int barY = Math.Max(0, height - Px(2, scale) - barHeight);
                box.BarRect = new Rectangle(box.TextRect.Left, barY, textCell, barHeight);
            }
            else
            {
                box.ShowBar = false;
                box.BarRect = new Rectangle(box.TextRect.Left, height - barRoom, textCell, 0);
            }
            layout.Boxes.Add(box);
        }

        internal static void Draw(Graphics graphics, TaskbarStripLayout layout, TaskbarFonts fonts)
        {
            if (graphics == null || layout == null || fonts == null)
            {
                return;
            }
            for (int i = 0; i < layout.Boxes.Count; i++)
            {
                TaskbarStripBox box = layout.Boxes[i];
                if (!string.IsNullOrEmpty(box.Glyph))
                {
                    TextRenderer.DrawText(graphics, box.Glyph, fonts.Icon, box.IconRect,
                        box.GlyphColor, CenterFlags);
                }
                if (!string.IsNullOrEmpty(box.Percent))
                {
                    TextRenderer.DrawText(graphics, box.Percent, fonts.Text, box.TextRect,
                        box.PercentColor, RightFlags);
                }
                if (!string.IsNullOrEmpty(box.Bolt))
                {
                    TextRenderer.DrawText(graphics, box.Bolt, fonts.Bolt, box.BoltRect,
                        box.BoltColor, CenterFlags);
                }
                if (!string.IsNullOrEmpty(box.Label))
                {
                    TextRenderer.DrawText(graphics, box.Label, fonts.Label, box.LabelRect,
                        box.PercentColor, RightFlags);
                }
                if (box.ShowBar)
                {
                    using (SolidBrush track = new SolidBrush(box.BarTrack))
                    {
                        graphics.FillRectangle(track, box.BarRect);
                    }
                    int fillWidth = box.BarRect.Width;
                    int percent = 0;
                    if (layout.Boxes[i].Percent != null)
                    {
                        int end = box.Percent.IndexOf('%');
                        string digits = end < 0 ? box.Percent : box.Percent.Substring(0, end);
                        int.TryParse(digits, out percent);
                    }
                    if (percent < 0) percent = 0;
                    if (percent > 100) percent = 100;
                    fillWidth = Math.Max(percent > 0 ? 1 : 0, box.BarRect.Width * percent / 100);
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
    }
}
