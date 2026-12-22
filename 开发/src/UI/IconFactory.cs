using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;

namespace DeviceBattery
{
    internal static class IconFactory
    {
        /// <summary>图标外观参数：色块留白、圆角比例、数字可用高度/宽度；无底块样式另有字高/字重。</summary>
        internal struct IconSpec
        {
            public float Margin;
            public float Radius;
            public float DigitHeight;
            public float DigitWidth;
            /// <summary>无底块时的字体键（见 DigitFont；空表示按样式查表）。</summary>
            public string Font;
        }

        /// <summary>按设置里的样式名取参数；未知值按“柔和”处理。</summary>
        internal static IconSpec SpecFor(string style)
        {
            IconSpec spec = new IconSpec();
            if (string.Equals(style, "classic", StringComparison.OrdinalIgnoreCase))
            {
                // 经典：铺满 16px 槽位的一整块，方一点，数字尽量高。
                spec.Margin = 0f;
                spec.Radius = 0.18f;
                spec.DigitHeight = 0.77f;
                spec.DigitWidth = 0.86f;
            }
            else if (string.Equals(style, "rounded", StringComparison.OrdinalIgnoreCase))
            {
                // 圆润：同样铺满槽位，圆角更大，看着更软。
                spec.Margin = 0f;
                spec.Radius = 0.34f;
                spec.DigitHeight = 0.75f;
                spec.DigitWidth = 0.86f;
            }
            else
            {
                // 柔和：铺满槽位（16px 槽位里再留边，图标就比系统图标小一圈）；
                // 靠圆角和描边和系统图标区分，而不是靠缩小自己。
                spec.Margin = 0f;
                spec.Radius = 0.24f;
                spec.DigitHeight = 0.77f;
                spec.DigitWidth = 0.86f;
            }
            return spec;
        }

        /// <summary>样式 + 字体键：字体键为空或 "auto" 时沿用该样式的默认字体。</summary>
        internal static IconSpec SpecFor(string style, string font)
        {
            IconSpec spec = SpecFor(style);
            if (!string.IsNullOrEmpty(font) && !string.Equals(font, "auto", StringComparison.OrdinalIgnoreCase))
            {
                spec.Font = font;
            }
            return spec;
        }

        public static Icon Build(int size, string text, Color background, bool dim, int digitPercent)
        {
            return Build(size, text, background, dim, digitPercent, false, null);
        }

        public static Icon Build(int size, string text, Color background, bool dim, int digitPercent, bool charging)
        {
            return Build(size, text, background, dim, digitPercent, charging, null);
        }

        /// <summary>
        /// 托盘用的「只有数字」图标：不画底色块，数字直接用图标颜色画在透明背景上，
        /// 并按长方形的比例铺满槽位（宽优先），16px 下比带底块时更宽、更清楚。
        /// </summary>
        public static Icon BuildDigits(int size, string text, Color color, bool dim, int digitPercent,
            bool charging, string style)
        {
            return Render(size, text, color, dim, digitPercent, charging, style, true, null);
        }

        /// <summary>同上，并指定数字字体键（auto 表示跟随样式）。</summary>
        public static Icon BuildDigits(int size, string text, Color color, bool dim, int digitPercent,
            bool charging, string style, string font)
        {
            return Render(size, text, color, dim, digitPercent, charging, style, true, font);
        }

        public static Icon Build(int size, string text, Color background, bool dim, int digitPercent,
            bool charging, string style)
        {
            return Render(size, text, background, dim, digitPercent, charging, style, false, null);
        }

        /// <summary>
        /// 托盘用「电量数字 + 类别角标」：数字保持原来的完整大小，只在右下角叠一个约 5px 的
        /// 类别小符号（鼠标/键盘/耳机/手柄）。16px 以下或未知类别直接回落成纯数字图标。
        /// </summary>
        public static Icon BuildDigitsWithCategory(int size, string text, Color color, bool dim,
            int digitPercent, bool charging, string style, string font, DeviceCategory category)
        {
            if (!CanDrawCategoryGlyph(size, category))
            {
                return BuildDigits(size, text, color, dim, digitPercent, charging, style, font);
            }
            try
            {
                // 数字走和原来完全相同的管线，占满整个槽位，不再被类别图挤小。
                using (Icon plain = BuildDigits(size, text, color, dim, digitPercent, charging, style, font))
                using (Bitmap source = plain.ToBitmap())
                using (Bitmap direct = new Bitmap(source))
                {
                    using (Graphics graphics = Graphics.FromImage(direct))
                    {
                        graphics.SmoothingMode = SmoothingMode.AntiAlias;
                        graphics.PixelOffsetMode = PixelOffsetMode.Half;
                        // 右下角的一小块：数字一般落在中上部，角标放在这里不会盖住笔画。
                        // 左上角：16px 数字居中后左上角通常留有一点空隙。
                        // 4px 的小角标，画在一块半透明底上，和数字笔画区分开。
                        float badge = Math.Max(4f, size * 0.25f);
                        RectangleF area = new RectangleF(0.5f, 0.5f, badge, badge);
                        using (SolidBrush plate = new SolidBrush(Color.FromArgb(150,
                            Theme.ContrastText(color))))
                        using (GraphicsPath platePath = RoundedRect(area, badge * 0.3f))
                        {
                            graphics.FillPath(plate, platePath);
                        }
                        // 角标用数字色的反色画在底板上，对比清楚。
                        DrawCategoryGlyph(graphics, size, area, category,
                            Theme.ContrastText(color), dim);
                    }
                    return FromBitmap(direct);
                }
            }
            catch (Exception)
            {
                // 类别角标是装饰：任何绘制异常都要回落到原来的纯数字图标，托盘不能变空白。
                return BuildDigits(size, text, color, dim, digitPercent, charging, style, font);
            }
        }

        /// <summary>
        /// 托盘主图标：左边画电量数字，右边画设备图形（鼠标/键盘/耳机/手柄）。
        /// 24px 以下用遮罩拼接的紧凑版，24px 及以上用宽版；两套都是数字左、图形右。
        /// </summary>
        public static Icon BuildDevice(int size, string text, Color color, bool dim,
            int digitPercent, bool charging, string style, string font, DeviceCategory category)
        {
            int percent = 0;
            bool known = int.TryParse(text, out percent);
            if (!known)
            {
                percent = 0;
            }

            try
            {
                if (size >= 24)
                {
                    return BuildDeviceWide(size, text, color, dim, digitPercent, charging,
                        style, font, category, percent);
                }
                if (size >= 14)
                {
                    // 占位文本（—、…）表示读不到电量：只画图形，不画电量条。
                    bool hasValue = known && !IsPlaceholderText(text);
                    return BuildDeviceCompact(size, text, color, dim, charging, category, hasValue);
                }
            }
            catch (Exception)
            {
                // 新图标是装饰：任何绘制异常都回落纯数字，托盘不能变空白。
            }
            return BuildDigits(size, text, color, dim, digitPercent, charging, style, font);
        }

        /// <summary>
        /// 大图标（面板/预览/高 DPI）：左边数字占 42% 宽，右边设备图形占 58%。
        /// 数字用窄体正体，24px 下两位数字只要 10px，稳稳落在左区；图形靠右不压数字。
        /// </summary>
        private static Icon BuildDeviceWide(int size, string text, Color color, bool dim, int digitPercent,
            bool charging, string style, string font, DeviceCategory category, int percent)
        {
            using (Bitmap direct = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (Graphics graphics = Graphics.FromImage(direct))
                {
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    graphics.PixelOffsetMode = PixelOffsetMode.Half;
                    graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    graphics.Clear(Color.Transparent);

                    int digitWidth = (int)Math.Round(size * 0.42f);
                    if (digitWidth < 1)
                    {
                        digitWidth = 1;
                    }
                    int glyphWidth = size - digitWidth;
                    DrawDeviceGlyph(graphics, category,
                        new RectangleF(digitWidth, 0f, glyphWidth, size),
                        Math.Max(8, (int)Math.Round(size * 0.72f)), color, dim);

                    if (digitPercent > 0 && !string.IsNullOrEmpty(text))
                    {
                        DrawWideDigits(graphics, size, 0, digitWidth, text, color, dim, charging,
                            IsFullPercent(text));
                    }
                    else if (charging)
                    {
                        DrawDeviceBolt(graphics, size, 0, digitWidth,
                            Math.Max(6, (int)Math.Round(size * 0.34f)), dim, IsFullPercent(text));
                    }
                }
                return FromBitmap(direct);
            }
        }

        /// <summary>大图标左侧的数字区：窄体粗字垂直居中，装不下时逐档降字号；充电闪电画在数字区上方。</summary>
        private static void DrawWideDigits(Graphics graphics, int size, int left, int width, string text,
            Color color, bool dim, bool charging, bool full)
        {
            float avail = width;
            int boltBand = 0;
            if (charging)
            {
                // 充电时给闪电单独留出顶部一条，数字只在下方绘制，避免闪电压在数字笔画上。
                boltBand = Math.Max(6, (int)Math.Round(size * 0.34f));
                avail = width * 0.86f;
            }

            // 和紧凑版用同一套窄体回落链，避免大图标与小图标的数字风格割裂。
            string family = DigitTextFamily();
            FontStyle weight = FontStyle.Bold;
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(dim ? 170 : 255, color)))
            {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                format.FormatFlags |= StringFormatFlags.NoClip;

                int best = Math.Max(6, (int)Math.Round(size * 0.62f));
                for (int px = best; px >= 6; px--)
                {
                    using (Font probe = new Font(family, px, weight, GraphicsUnit.Pixel))
                    {
                        SizeF measured = graphics.MeasureString(text, probe, int.MaxValue, format);
                        if (measured.Width > avail)
                        {
                            continue;
                        }
                        graphics.DrawString(text, probe, brush,
                            new RectangleF(left, boltBand, avail, size - boltBand), format);
                        break;
                    }
                }
            }

            if (charging)
            {
                DrawDeviceBolt(graphics, size, left, width, boltBand, dim, full);
            }
        }

        /// <summary>
        /// 一个字形渲染出来的 alpha 遮罩，带墨迹包围盒。
        /// 照参考项目（Wireless-Device-Battery-Monitor）的做法：先把每块内容渲染成遮罩，
        /// 再按「宽度累加 + 各自垂直居中」拼成一行，最后一次性贴到画布上。
        /// 这样字形不会被画布边缘裁掉，抗锯齿也一致。
        /// </summary>
        private sealed class GlyphMask : IDisposable
        {
            public Bitmap Bitmap;
            /// <summary>墨迹包围盒（相对遮罩左上角）。</summary>
            public Rectangle Ink;

            public int Width
            {
                get { return Ink.Width; }
            }

            public int Height
            {
                get { return Ink.Height; }
            }

            public void Dispose()
            {
                if (Bitmap != null)
                {
                    Bitmap.Dispose();
                    Bitmap = null;
                }
            }
        }

        /// <summary>
        /// 把一段文字渲染成遮罩：先画到足够大的临时位图（字形的行高/溢出都不裁），
        /// 再裁到墨迹包围盒。字号超画布时 GDI+ 会整张空白，这里靠留足空间规避。
        /// </summary>
        private static GlyphMask RenderMask(string text, string family, FontStyle weight,
            int pixelSize, bool dim)
        {
            int pad = Math.Max(8, pixelSize);
            int canvas = pixelSize * 3 + pad * 2;
            Bitmap layer = new Bitmap(canvas, canvas, PixelFormat.Format32bppArgb);
            try
            {
                using (Graphics g = Graphics.FromImage(layer))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (Font font = new Font(family, pixelSize, weight, GraphicsUnit.Pixel))
                    using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
                    using (SolidBrush brush = new SolidBrush(Color.FromArgb(dim ? 170 : 255, Color.White)))
                    {
                        format.Alignment = StringAlignment.Center;
                        format.LineAlignment = StringAlignment.Center;
                        format.FormatFlags |= StringFormatFlags.NoClip;
                        g.DrawString(text, font, brush,
                            new RectangleF(0, 0, canvas, canvas), format);
                    }
                }

                Rectangle ink = InkBounds(layer);
                if (ink.Width <= 0 || ink.Height <= 0)
                {
                    layer.Dispose();
                    return null;
                }

                Bitmap cropped = new Bitmap(ink.Width, ink.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(cropped))
                {
                    g.DrawImage(layer, new Rectangle(0, 0, ink.Width, ink.Height), ink, GraphicsUnit.Pixel);
                }
                layer.Dispose();
                return new GlyphMask { Bitmap = cropped, Ink = new Rectangle(0, 0, ink.Width, ink.Height) };
            }
            catch (Exception)
            {
                layer.Dispose();
                return null;
            }
        }

        /// <summary>遮罩里 alpha 超过阈值的包围盒。</summary>
        private static Rectangle InkBounds(Bitmap bitmap)
        {
            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            byte[] alpha = ReadAlpha(bitmap);
            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    if (alpha[y * bitmap.Width + x] > 24)
                    {
                        if (x < minX) minX = x;
                        if (y < minY) minY = y;
                        if (x > maxX) maxX = x;
                        if (y > maxY) maxY = y;
                    }
                }
            }
            return maxX < 0 ? Rectangle.Empty
                : new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        /// <summary>充电闪电颜色：与任务栏挂件共用一套配色，充满蓝、充电中绿。</summary>
        internal static Color ChargingBoltColor()
        {
            return ChargingBoltColor(Theme.IsSystemTaskbarDark(), false);
        }

        /// <summary>按任务栏明暗选闪电色；dark=true 表示深色任务栏。</summary>
        internal static Color ChargingBoltColor(bool dark)
        {
            return ChargingBoltColor(dark, false);
        }

        /// <summary>按任务栏明暗与是否充满取闪电色，与 TaskbarStripStyle.BoltColor 同源。</summary>
        internal static Color ChargingBoltColor(bool dark, bool full)
        {
            return ChargingBoltColor(dark, full, false);
        }

        /// <summary>按任务栏明暗、充满和淡化取闪电色；淡化时与挂件同为灰度。</summary>
        internal static Color ChargingBoltColor(bool dark, bool full, bool dim)
        {
            Color color = TaskbarStripStyle.BoltColor(!dark, full, dim);
            return dim ? Theme.Alpha(color, 170) : color;
        }

        private static bool IsFullPercent(string text)
        {
            int percent;
            return int.TryParse(text, out percent) && percent >= 100;
        }

        /// <summary>读取已绘制画布的 alpha 通道，供角标寻找透明留白。</summary>
        private static byte[] ReadAlpha(Bitmap bitmap)
        {
            int size = bitmap.Width;
            byte[] alpha = new byte[size * size];
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, size, size),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] row = new byte[size * 4];
                for (int y = 0; y < size; y++)
                {
                    Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride),
                        row, 0, row.Length);
                    for (int x = 0; x < size; x++)
                    {
                        alpha[y * size + x] = row[x * 4 + 3];
                    }
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
            return alpha;
        }

        /// <summary>
        /// 在已绘制的画布上找角标位置：先按「离左上角距离」枚举所有合法位置，
        /// 优先选与已有墨迹零重叠的位置；没有零重叠位置时返回重叠最少的一处。
        /// </summary>
        private static bool FindBadgeSpot(byte[] occupied, int size, int badgeW, int badgeH,
            out int bestX, out int bestY, out int bestOverlap)
        {
            bestX = 0;
            bestY = 0;
            bestOverlap = int.MaxValue;
            int maxX = size - badgeW;
            int maxY = size - badgeH;
            if (maxX < 0 || maxY < 0)
            {
                return false;
            }
            int count = (maxX + 1) * (maxY + 1);
            // 按 x+y 对角线递增枚举，先左上后右下；同对角线优先更靠左的位置。
            for (int sum = 0; sum <= maxX + maxY; sum++)
            {
                int x0 = Math.Max(0, sum - maxY);
                int x1 = Math.Min(maxX, sum);
                for (int x = x0; x <= x1; x++)
                {
                    int y = sum - x;
                    int overlap = 0;
                    for (int by = 0; by < badgeH && overlap < bestOverlap; by++)
                    {
                        for (int bx = 0; bx < badgeW; bx++)
                        {
                            if (occupied[(y + by) * size + x + bx] > 24)
                            {
                                overlap++;
                                if (overlap >= bestOverlap) break;
                            }
                        }
                    }
                    if (overlap < bestOverlap)
                    {
                        bestOverlap = overlap;
                        bestX = x;
                        bestY = y;
                        if (overlap == 0) return true;
                    }
                }
            }
            return bestOverlap < int.MaxValue;
        }

        /// <summary>最近一次紧凑充电角标与已有墨迹的重叠像素数（供回归断言核对）。</summary>
        internal static int LastBadgeOverlap;

        /// <summary>无图标字体或遮罩时的矢量闪电兜底：保证充电态仍与普通态不同。</summary>
        private static void DrawVectorBolt(Graphics g, int x, int y, int w, int h, Color color, bool dim)
        {
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(dim ? 170 : 255, color)))
            using (GraphicsPath bolt = new GraphicsPath())
            {
                bolt.AddPolygon(new PointF[]
                {
                    new PointF(x + w * 0.62f, y),
                    new PointF(x + w * 0.10f, y + h * 0.56f),
                    new PointF(x + w * 0.46f, y + h * 0.56f),
                    new PointF(x + w * 0.32f, y + h),
                    new PointF(x + w * 0.92f, y + h * 0.40f),
                    new PointF(x + w * 0.56f, y + h * 0.40f)
                });
                bolt.CloseFigure();
                g.FillPath(brush, bolt);
            }
        }

        /// <summary>
        /// 托盘紧凑图标：电量数字在左、设备图形在右，两者并排。
        /// 数字在左（和用户要求一致），图形在右；充电时闪电跟在数字后、图形前，
        /// 放不下时按「数字+图形+闪电 → 数字+图形 → 图形 → 数字」降级，不裁切不互相压；
        /// 有数字但闪电整块让位时，把主行下移并在左上角透明留白补一个小闪电角标，
        /// 角标位置按实际已绘制墨迹动态查找，保证不压数字和设备图形。
        /// </summary>
        private static Icon BuildDeviceCompact(int size, string text, Color color, bool dim, bool charging,
            DeviceCategory category, bool hasValue)
        {
            LastBadgeOverlap = 0;
            float scale = size / 16f;
            // 参考项目图标 16px / 数字 13px（比例 1.23）。16px 槽位按同比例缩：
            // 图标 12px、数字 10px，图标略大让图形更饱满。
            int iconPx = Math.Max(8, (int)Math.Round(12f * scale));
            int gap = Math.Max(1, (int)Math.Round(1f * scale));
            int digitPx = Math.Max(7, (int)Math.Round(10f * scale));

            GlyphMask icon = null;
            GlyphMask digits = null;
            GlyphMask bolt = null;
            GlyphMask chargeBadge = null;
            // 最终兜底只返回数字图标，避免异常路径把装饰图形也带出去。
            try
            {
                string glyphText = DeviceGlyphFor(category);
                string glyphFamily = IconGlyphFamily();

                bool wantsDigits = hasValue && !string.IsNullOrEmpty(text);
                // 紧凑版（<24px）同时显示数字和设备图形时必须一起缩：
                // 16px 槽位里 12px 图形 + 10px 数字两位数字约 11px 宽，放不下，
                // 所以有图形时数字降 1~2 档、图形按剩余宽度选最大档，保证两者都完整在槽内。
                int[] digitSizes = text != null && text.Length >= 3
                    ? new int[] { digitPx - 2, digitPx - 3, digitPx - 4 }
                    : new int[] { digitPx - 2, digitPx - 3, digitPx - 4, digitPx - 5 };
                if (wantsDigits)
                {
                    for (int di = 0; di < digitSizes.Length && digits == null; di++)
                    {
                        GlyphMask d = RenderMask(text, DigitTextFamily(), FontStyle.Bold, Math.Max(6, digitSizes[di]), dim);
                        if (d == null) continue;
                        digits = d;
                    }
                }
                if (icon == null && !string.IsNullOrEmpty(glyphText) && glyphFamily != null)
                {
                    icon = RenderMask(glyphText, glyphFamily, FontStyle.Regular, Math.Max(6, iconPx - 3), dim);
                }
                // 有图形又有数字时，按剩余宽度把图形再缩到能放下为止；数字优先保持可读，不再把图形丢掉。
                if (icon != null && digits != null)
                {
                    int budget = Math.Max(4, size - digits.Width - gap);
                    for (int tryPx = iconPx - 3; icon.Width > budget && tryPx > 6; tryPx--)
                    {
                        if (icon.Width <= budget) break;
                        GlyphMask next = RenderMask(glyphText, glyphFamily, FontStyle.Regular, tryPx - 1, dim);
                        if (next == null) continue;
                        if (next.Width <= budget)
                        {
                            icon.Dispose();
                            icon = next;
                            break;
                        }
                        next.Dispose();
                    }
                }
                // 数字和图形加起来还超过槽宽（极窄字体环境）：保留数字，图形缩到 5px 以内兜底。
                if (icon != null && digits != null && icon.Width + gap + digits.Width > size)
                {
                    icon.Dispose();
                    icon = RenderMask(glyphText, glyphFamily, FontStyle.Regular, 5, dim);
                }
                if (charging && glyphFamily != null)
                {
                    // 照参考项目：数字后面再跟一个闪电，而不是拿闪电替换数字。
                    bolt = RenderMask("\uE945", glyphFamily,
                        FontStyle.Regular, Math.Max(6, (int)Math.Round(8f * scale)), dim);
                }

                // 横向累加宽度，逐块按墨迹高度垂直居中；顺序：数字 → 闪电 → 图形（数字在左）。
                // 充电闪电是附加信息，放不下时先让位；数字和设备图形保留（前面已按剩余宽度选好尺寸）。
                int totalWidth = MeasureRow(icon, digits, bolt, gap);
                bool useBadge = false;
                if (totalWidth > size && bolt != null)
                {
                    // 闪电遮罩复用为左上角角标，不再重新渲染一次。
                    chargeBadge = bolt;
                    bolt = null;
                    useBadge = true;
                    totalWidth = MeasureRow(icon, digits, null, gap);
                }
                // 紧凑槽位通常连「数字 + 设备」都已经占满；闪电让位后别让充电态和普通态一样。
                // 小角标放在左上角留白，作为最后兜底；不和数字、设备图形抢横向像素。
                if (charging && bolt == null && digits != null) useBadge = true;
                if (totalWidth <= 0)
                {
                    return BuildDigits(size, text, color, dim, 80, charging, "soft", null);
                }

                using (Bitmap direct = new Bitmap(size, size, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(direct))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.Clear(Color.Transparent);

                        // 整行居中；超出槽位时左右各裁掉一点（保持视觉居中）。
                        int x = (size - totalWidth) / 2;
                        int rowHeight = Math.Max(digits == null ? 0 : digits.Height,
                            icon == null ? 0 : icon.Height);
                        // 需要角标时让主行尽量贴底，给左上角留出干净的透明带。
                        int rowY = useBadge
                            ? Math.Max(0, size - rowHeight)
                            : (size - rowHeight) / 2;
                        Color iconColor = dim ? Theme.Alpha(color, 200) : color;
                        if (digits != null)
                        {
                            // 颜色由调用方给出（自动配色 / 固定色 / 主题），不能把充电和固定色盖成红。
                            Color digitColor = color;
                            if (dim) digitColor = Theme.Alpha(digitColor, 200);
                            DrawMask(g, digits, x, rowY + (rowHeight - digits.Height) / 2, digitColor);
                            x += digits.Width + (icon != null || bolt != null ? gap : 0);
                        }
                        if (bolt != null)
                        {
                            // 充电闪电与任务栏挂件同色；排在数字之后、图形之前。
                            DrawMask(g, bolt, x, rowY + (rowHeight - bolt.Height) / 2,
                                ChargingBoltColor(Theme.IsSystemTaskbarDark(), IsFullPercent(text), dim));
                            x += bolt.Width + (icon != null ? gap : 0);
                        }
                        if (useBadge)
                        {
                            Color boltColor = ChargingBoltColor(Theme.IsSystemTaskbarDark(),
                                IsFullPercent(text), dim);
                            int badgeW = chargeBadge == null ? Math.Max(4, (int)Math.Round(5f * scale))
                                : chargeBadge.Width;
                            int badgeH = chargeBadge == null ? Math.Max(5, (int)Math.Round(7f * scale))
                                : chargeBadge.Height;
                            byte[] occupied = ReadAlpha(direct);
                            int badgeX, badgeY, overlap;
                            // 有字形遮罩且能找到零重叠位置时直接用它；否则退到更小的矢量闪电。
                            if (chargeBadge != null &&
                                FindBadgeSpot(occupied, size, badgeW, badgeH,
                                    out badgeX, out badgeY, out overlap) && overlap == 0)
                            {
                                DrawMask(g, chargeBadge, badgeX, badgeY, boltColor);
                            }
                            else
                            {
                                badgeW = Math.Max(3, (int)Math.Round(4f * scale));
                                badgeH = Math.Max(4, (int)Math.Round(5f * scale));
                                FindBadgeSpot(occupied, size, badgeW, badgeH,
                                    out badgeX, out badgeY, out overlap);
                                DrawVectorBolt(g, badgeX, badgeY, badgeW, badgeH, boltColor, dim);
                            }
                            LastBadgeOverlap = overlap;
                        }
                        if (icon != null)
                        {
                            DrawMask(g, icon, x, rowY + (rowHeight - icon.Height) / 2, iconColor);
                        }
                    }
                    return FromBitmap(direct);
                }
            }
            catch (Exception)
            {
                return BuildDigits(size, text, color, dim, 80, charging, "soft", null);
            }
            finally
            {
                if (icon != null) icon.Bitmap.Dispose();
                if (digits != null) digits.Bitmap.Dispose();
                if (bolt != null) bolt.Bitmap.Dispose();
                if (chargeBadge != null && chargeBadge != bolt) chargeBadge.Bitmap.Dispose();
            }
        }

        /// <summary>一行遮罩的总宽度（数字 + 间距 + 闪电 + 间距 + 图标，数字在左）。</summary>
        private static int MeasureRow(GlyphMask icon, GlyphMask digits, GlyphMask bolt, int gap)
        {
            int width = 0;
            bool hasBefore = false;
            if (digits != null)
            {
                width += digits.Width;
                hasBefore = true;
            }
            if (bolt != null)
            {
                width += (hasBefore ? gap : 0) + bolt.Width;
                hasBefore = true;
            }
            if (icon != null)
            {
                width += (hasBefore ? gap : 0) + icon.Width;
            }
            return width;
        }

        /// <summary>把遮罩按指定颜色画到目标画布（遮罩用白色渲染，这里上色）。</summary>
        private static void DrawMask(Graphics g, GlyphMask mask, int x, int y, Color color)
        {
            using (ImageAttributes attributes = new ImageAttributes())
            {
                ColorMatrix matrix = new ColorMatrix(new float[][]
                {
                    new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, 0, 0 },
                    new float[] { 0, 0, 0, 1, 0 },
                    new float[] { color.R / 255f, color.G / 255f, color.B / 255f, 0, 1 }
                });
                attributes.SetColorMatrix(matrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);
                g.DrawImage(mask.Bitmap,
                    new Rectangle(x, y, mask.Bitmap.Width, mask.Bitmap.Height),
                    0, 0, mask.Bitmap.Width, mask.Bitmap.Height,
                    GraphicsUnit.Pixel, attributes);
            }
        }

        /// <summary>数字用正常字体：Segoe UI 半粗，缺字体退回 Segoe UI 粗体 / Tahoma。</summary>
        private static string DigitTextFamily()
        {
            if (HasFamily("Segoe UI Semibold")) { return "Segoe UI Semibold"; }
            if (HasFamily("Segoe UI")) { return "Segoe UI"; }
            return "Tahoma";
        }

        /// <summary>设备类别图形的统一绘制入口，字体按可用性逐级回落。</summary>
        private static void DrawDeviceGlyph(Graphics graphics, DeviceCategory category,
            RectangleF area, int fontPx, Color color, bool dim)
        {
            string glyph = DeviceGlyphFor(category);
            if (string.IsNullOrEmpty(glyph))
            {
                return;
            }
            DrawGlyphString(graphics, glyph, area, fontPx, color, dim ? 170 : 255);
        }

        private static void DrawGlyphString(Graphics graphics, string glyph, RectangleF area,
            int fontPx, Color color, int alpha)
        {
            string family = IconGlyphFamily();
            if (family == null)
            {
                return;
            }
            using (Font font = new Font(family, fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(alpha, color)))
            {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                format.FormatFlags |= StringFormatFlags.NoClip;
                graphics.DrawString(glyph, font, brush, area, format);
            }
        }

        /// <summary>
        /// 系统可用的图标字体；三个都没有时返回 null，调用方跳过图形只画电量。
        /// 不回落到 Segoe UI Symbol：它带一批旧版 PUA 码位，Segoe Fluent Icons / MDL2 Assets 的
        /// 鼠标、键盘、耳机、手柄在这里会被画成同一个方框，设备类别就分不开了。
        /// </summary>
        private static string IconGlyphFamily()
        {
            if (ForceNoIconFont) return null;
            if (HasFamily("Segoe Fluent Icons")) { return "Segoe Fluent Icons"; }
            if (HasFamily("Segoe MDL2 Assets")) { return "Segoe MDL2 Assets"; }
            return null;
        }

        /// <summary>仅供回归测试模拟「系统没有图标字体」；正常运行时保持 false。</summary>
        internal static bool ForceNoIconFont = false;

        /// <summary>设备类别对应的图标字形；未知类别用电池轮廓，表示"读不到/未识别"。</summary>
        private static string DeviceGlyphFor(DeviceCategory category)
        {
            switch (category)
            {
                case DeviceCategory.Mouse: return "\uE962";
                case DeviceCategory.Keyboard: return "\uE765";
                case DeviceCategory.Headset: return "\uE7F6";
                case DeviceCategory.Gamepad: return "\uE7FC";
                default: return "\uE996";
            }
        }

        /// <summary>充电标记：画在数字区顶部预留带内（电量数字在左、设备图形在右），不压住数字和图形。</summary>
        private static void DrawDeviceBolt(Graphics graphics, int size, int left, int width, int band,
            bool dim, bool full)
        {
            Color boltColor = ChargingBoltColor(Theme.IsSystemTaskbarDark(), full, dim);
            if (IconGlyphFamily() == null)
            {
                int vw = Math.Max(4, (int)Math.Round(band * 0.65f));
                int vh = Math.Max(5, (int)Math.Round(band * 0.90f));
                DrawVectorBolt(graphics, left + (width - vw) / 2, (band - vh) / 2, vw, vh, boltColor, false);
                return;
            }
            DrawGlyphString(graphics, "\uE945",
                new RectangleF(left, 0f, width, band),
                Math.Max(6, (int)Math.Round(band * 0.85f)), boltColor, 255);
        }

        private static void DrawCategoryGlyphFont(Graphics graphics, int size, RectangleF area,
            DeviceCategory category, Color color, bool dim)
        {
            string glyph = TaskbarStripStyleGlyph(category);
            if (string.IsNullOrEmpty(glyph)) return;
            string family = HasFamily("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
            int fontPx = Math.Max(8, (int)Math.Round(size * 0.72f));
            using (Font font = new Font(family, fontPx, FontStyle.Regular, GraphicsUnit.Pixel))
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(dim ? 170 : 255, color)))
            {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                format.FormatFlags |= StringFormatFlags.NoClip;
                graphics.DrawString(glyph, font, brush, area, format);
            }
        }

        private static string TaskbarStripStyleGlyph(DeviceCategory category)
        {
            switch (category)
            {
                case DeviceCategory.Mouse: return "\uE962";
                case DeviceCategory.Headset: return "\uE7F6";
                case DeviceCategory.Keyboard: return "\uE765";
                case DeviceCategory.Gamepad: return "\uE7FC";
                default: return null;
            }
        }

        /// <summary>16px 以上且类别已知时才画得清；更小槽位画两样东西只会糊成一团。</summary>
        internal static bool CanDrawCategoryGlyph(int size, DeviceCategory category)
        {
            return size >= 16 && category != DeviceCategory.Unknown;
        }

        private static void DrawCategoryGlyph(Graphics graphics, int size, RectangleF area,
            DeviceCategory category, Color color, bool dim)
        {
            const int factor = 4;
            int badgePixels = Math.Max(1, (int)Math.Ceiling(area.Width));
            using (Bitmap supersampled = new Bitmap(badgePixels * factor, badgePixels * factor, PixelFormat.Format32bppArgb))
            {
                using (Graphics paint = Graphics.FromImage(supersampled))
                {
                    paint.SmoothingMode = SmoothingMode.AntiAlias;
                    paint.PixelOffsetMode = PixelOffsetMode.Half;
                    paint.Clear(Color.Transparent);
                    Color ink = Color.FromArgb(dim ? 165 : 255, color);
                    // 4~5px 的角标里画不出鼠标/键盘的线稿。改成四种**实心剪影**：
                    // 圆=鼠标、方=键盘、半圆=耳机、菱形=手柄。形状差异在 4px 下仍能分辨。
                    using (SolidBrush brush = new SolidBrush(ink))
                    {
                        float w = badgePixels * factor;
                        float h = badgePixels * factor;
                        float m = w * 0.10f;
                        RectangleF box = new RectangleF(m, m, w - m * 2f, h - m * 2f);
                        if (category == DeviceCategory.Mouse)
                        {
                            // 竖椭圆 = 鼠标
                            paint.FillEllipse(brush, box.Left + box.Width * 0.18f, box.Top,
                                box.Width * 0.64f, box.Height);
                        }
                        else if (category == DeviceCategory.Keyboard)
                        {
                            // 扁矩形 = 键盘
                            paint.FillRectangle(brush, box.Left, box.Top + box.Height * 0.22f,
                                box.Width, box.Height * 0.56f);
                        }
                        else if (category == DeviceCategory.Headset)
                        {
                            // 上半圆 = 耳机头梁
                            using (GraphicsPath arch = new GraphicsPath())
                            {
                                arch.AddArc(box, 180f, 180f);
                                arch.CloseFigure();
                                paint.FillPath(brush, arch);
                            }
                        }
                        else // Gamepad
                        {
                            // 菱形 = 手柄
                            using (GraphicsPath diamond = new GraphicsPath())
                            {
                                float cx = box.Left + box.Width / 2f;
                                float cy = box.Top + box.Height / 2f;
                                diamond.AddPolygon(new PointF[]
                                {
                                    new PointF(cx, box.Top),
                                    new PointF(box.Right, cy),
                                    new PointF(cx, box.Bottom),
                                    new PointF(box.Left, cy)
                                });
                                paint.FillPath(brush, diamond);
                            }
                        }
                    }
                }
                using (Bitmap small = DownscaleAlpha(supersampled, badgePixels, factor))
                {
                    graphics.DrawImageUnscaled(small, (int)area.Left, (int)area.Top);
                }
            }
        }

        private static Icon Render(int size, string text, Color color, bool dim, int digitPercent,
            bool charging, string style, bool plain, string font)
        {
            IconSpec spec = plain ? SpecFor(style, font) : SpecFor(style);
            if (size < 8) size = 8;
            // 0 表示「不显示数字」，100 表示最大档；两端都不再被压回 40..90。
            if (digitPercent < 0) digitPercent = 0;
            if (digitPercent > 100) digitPercent = 100;

            if (plain)
            {
                // 无底块时不再「大图缩小」：16px 托盘槽位下将大图重采样，笔画边一定发毛。
                // 改成直接在最终尺寸上让 GDI+ 做网格适配抗锯齿（AntiAliasGridFit），
                // 笔画落在整像素上，看起来才像系统图标那样干净。
                using (Bitmap direct = new Bitmap(size, size, PixelFormat.Format32bppArgb))
                {
                    using (Graphics graphics = Graphics.FromImage(direct))
                    {
                        graphics.SmoothingMode = SmoothingMode.AntiAlias;
                        graphics.PixelOffsetMode = PixelOffsetMode.Half;
                        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        graphics.Clear(Color.Transparent);
                        Draw(graphics, size, text, color, dim, digitPercent,
                            charging && size >= 20, spec, true, style);
                    }

                    return FromBitmap(direct);
                }
            }

            const int factor = 4;
            int big = size * factor;

            using (Bitmap canvas = new Bitmap(big, big, PixelFormat.Format32bppArgb))
            {
                using (Graphics graphics = Graphics.FromImage(canvas))
                {
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
                    graphics.Clear(Color.Transparent);
                    Draw(graphics, big, text, color, dim, digitPercent, charging && size >= 20, spec, plain, style);
                }

                using (Bitmap bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb))
                {
                    using (Graphics graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;

                        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        using (ImageAttributes attributes = new ImageAttributes())
                        {
                            attributes.SetWrapMode(WrapMode.TileFlipXY);
                            graphics.DrawImage(canvas, new Rectangle(0, 0, size, size),
                                0, 0, big, big, GraphicsUnit.Pixel, attributes);
                        }
                    }

                    return FromBitmap(bitmap);
                }
            }
        }

        /// <summary>
        /// 把「数字大小」档位换算成占图标边长的比例。锚点取自设置页的三档：66=较小、80=标准、100=较大；
        /// 40 以下按最小档处理，这样手工改 settings.json 写成 55 之类也不会画出半个数字。
        /// </summary>
        private static float DigitSizeFactor(int digitPercent)
        {
            // 托盘图标只有 16x16，档位之间的差别必须拉到看得见：
            // 较小 0.74、标准 0.90、较大 1.00，两档相差约 1.5~2 像素。
            if (digitPercent <= 40) { return 0.60f; }
            if (digitPercent <= 66) { return 0.60f + (digitPercent - 40) * 0.14f / 26f; }
            if (digitPercent <= 80) { return 0.74f + (digitPercent - 66) * 0.16f / 14f; }
            if (digitPercent >= 100) { return 1.0f; }
            return 0.90f + (digitPercent - 80) * 0.10f / 20f;
        }

        /// <summary>系统里有没有这个字体族；结果缓存，避免每次画图标都枚举字体。</summary>
        private static bool HasFamily(string name)
        {
            lock (_fontCache)
            {
                bool known;
                if (_fontCache.TryGetValue(name, out known))
                {
                    return known;
                }
                bool found = false;
                using (InstalledFontCollection fonts = new InstalledFontCollection())
                {
                    for (int i = 0; i < fonts.Families.Length; i++)
                    {
                        if (string.Equals(fonts.Families[i].Name, name, StringComparison.OrdinalIgnoreCase))
                        {
                            found = true;
                            break;
                        }
                    }
                }
                _fontCache[name] = found;
                return found;
            }
        }

        private static readonly Dictionary<string, bool> _fontCache = new Dictionary<string, bool>();

        /// <summary>
        /// 托盘数字的字体键 -> 具体字体族 / 字重。16px 上要够粗才醒目，所以默认给 Black；
        /// 系统里没有这个字体就按下面的顺序退，最后一定落到 Segoe UI，不会画出空白图标。
        /// 键值同时用于 settings.json，改动要和 AppSettings.NormalizeIconFont / 设置页下拉框保持一致。
        /// </summary>
        internal static void DigitFont(string key, out string family, out FontStyle weight)
        {
            if (string.IsNullOrEmpty(key) || string.Equals(key, "auto", StringComparison.OrdinalIgnoreCase))
            {
                key = "black";
            }
            key = key.Trim().ToLowerInvariant();

            if (key == "black")
            {
                if (Pick("Segoe UI Black", FontStyle.Regular, out family, out weight)) { return; }
                Pick("Segoe UI", FontStyle.Bold, out family, out weight);
                return;
            }
            if (key == "semibold")
            {
                if (Pick("Segoe UI Semibold", FontStyle.Regular, out family, out weight)) { return; }
                Pick("Segoe UI", FontStyle.Regular, out family, out weight);
                return;
            }
            if (key == "bold")
            {
                Pick("Segoe UI", FontStyle.Bold, out family, out weight);
                return;
            }
            if (key == "yahei")
            {
                if (Pick("Microsoft YaHei UI", FontStyle.Bold, out family, out weight)) { return; }
                if (Pick("Microsoft YaHei", FontStyle.Bold, out family, out weight)) { return; }
                Pick("Segoe UI", FontStyle.Bold, out family, out weight);
                return;
            }
            if (key == "verdana")
            {
                if (Pick("Verdana", FontStyle.Bold, out family, out weight)) { return; }
                Pick("Segoe UI", FontStyle.Bold, out family, out weight);
                return;
            }
            if (key == "tahoma")
            {
                if (Pick("Tahoma", FontStyle.Regular, out family, out weight)) { return; }
                Pick("Segoe UI", FontStyle.Bold, out family, out weight);
                return;
            }
            if (key == "arialblack")
            {
                if (Pick("Arial Black", FontStyle.Regular, out family, out weight)) { return; }
                Pick("Arial", FontStyle.Bold, out family, out weight);
                return;
            }
            if (key == "bahnschrift")
            {
                if (Pick("Bahnschrift SemiBold", FontStyle.Regular, out family, out weight)) { return; }
                if (Pick("Bahnschrift", FontStyle.Bold, out family, out weight)) { return; }
                Pick("Segoe UI", FontStyle.Bold, out family, out weight);
                return;
            }
            if (key == "impact")
            {
                if (Pick("Impact", FontStyle.Regular, out family, out weight)) { return; }
                Pick("Segoe UI", FontStyle.Bold, out family, out weight);
                return;
            }

            // 未知键：当成字体族名试一下，不行就退回默认。
            if (Pick(key, FontStyle.Regular, out family, out weight)) { return; }
            Pick("Segoe UI", FontStyle.Bold, out family, out weight);
        }

        private static bool Pick(string name, FontStyle style, out string family, out FontStyle weight)
        {
            if (HasFamily(name))
            {
                family = name;
                weight = style;
                return true;
            }
            family = "Segoe UI";
            weight = style;
            return false;
        }

        private static void Draw(Graphics graphics, float s, string text, Color color, bool dim,
            int digitPercent, bool bolt, IconSpec spec, bool plain, string style)
        {
            if (plain)
            {
                DrawPlain(graphics, s, text, color, dim, digitPercent, bolt, spec, style);
                return;
            }

            // 任务栏的图标槽位就是 16x16，再往里留白只会让自己的图标比系统图标小一圈；
            // 所以色块铺满整个槽位，只把描边的一半内缩，保证轮廓不被裁掉。
            float stroke = Math.Max(1f, s * 0.019f);
            float margin = spec.Margin > 0f ? Math.Max(0.5f, s * spec.Margin) : stroke * 0.5f;
            RectangleF bounds = new RectangleF(margin, margin, s - margin * 2f, s - margin * 2f);
            float radius = Math.Max(2f, bounds.Width * spec.Radius);
            int alpha = dim ? 115 : 255;

            // 轻微的上亮下暗渐变，让纯色块更有体积感；同时保持外轮廓和数字的高对比。
            Color top = Mix(color, Color.White, dim ? 0.05f : 0.10f);
            Color bottom = Mix(color, Color.Black, dim ? 0.06f : 0.10f);
            using (GraphicsPath path = RoundedRect(bounds, radius))
            using (LinearGradientBrush brush = new LinearGradientBrush(
                bounds, Color.FromArgb(alpha, top), Color.FromArgb(alpha, bottom), 90f))
            {
                graphics.FillPath(brush, path);
            }
            // 任务栏可能是浅色或深色；给图标加一圈对比描边，固定颜色偏黑/偏白时也不会消失。
            using (GraphicsPath path = RoundedRect(bounds, radius))
            using (Pen border = new Pen(Theme.IconBorder(color, dim), stroke))
            {
                graphics.DrawPath(border, path);
            }

            // 「不显示数字」时连数字一起跳过，只留色块；占位符（—、…）照画，表示这款设备暂时读不到。
            if (digitPercent > 0 || IsPlaceholderText(text))
            {
                DrawText(graphics, s, text, color, dim, digitPercent, bolt, spec);
            }

            if (bolt)
            {
                DrawBolt(graphics, s, dim);
            }
        }

        /// <summary>
        /// 无底块样式（托盘用）：透明背景上只有数字本身，颜色就是设置里的图标颜色。
        /// 「不显示数字」时留一个小圆点当把手，否则托盘上会是一块抓不到的透明空格。
        /// </summary>
        private static void DrawPlain(Graphics graphics, float s, string text, Color color, bool dim,
            int digitPercent, bool bolt, IconSpec spec, string style, RectangleF? content = null)
        {
            if (IsPlaceholderText(text))
            {
                DrawPlaceholderShape(graphics, s, text, color, dim, bolt);
            }
            else if (digitPercent > 0 && !string.IsNullOrEmpty(text))
            {
                DrawPlainText(graphics, s, text, color, dim, digitPercent, bolt, spec, style, content);
            }
            else if (!bolt)
            {
                DrawPlainDot(graphics, s, color, dim);
            }

            if (bolt)
            {
                // 纯数字托盘（默认 digits 布局）的闪电也必须和挂件同源，
                // 不能再按数字反色画黑/白，也不能把 100% 充满画成普通充电绿。
                DrawBoltShape(graphics, s,
                    ChargingBoltColor(Theme.IsSystemTaskbarDark(), IsFullPercent(text), dim), dim);
            }
        }

        /// <summary>
        /// 无底块时的数字：先按「样式 + 档位」查表拿到字形和基准字号，再在最终像素尺寸上直接
        /// 栅格化——不缩放位图也不缩放字形，只用整数像素把墨迹摆正。表里的字号是在 16px 槽位上
        /// 逐像素量出来的：挑「宽度铺满槽位、笔画全落整像素」的那个字号，所以既保住原来铺满
        /// 槽位的体积感，又不会像缩放那样糊边。
        /// </summary>
        private static void DrawPlainText(Graphics graphics, float s, string text, Color color,
            bool dim, int digitPercent, bool bolt, IconSpec spec, string style, RectangleF? content = null)
        {
            int canvas = (int)s;
            // RenderDigits 内部已经在按 2 倍画布超采样后再缩回 layerSize，所以这里给的就是最终
            // 尺寸——再乘 2 会让字形溢出 16px 画布被裁掉一圈。
            // 临时画布比图标大一圈：字号试探时溢出部分不被裁掉，量的才是真实字形。
            // 三位数（100）在显式字体下比两位数宽得多：24px 层里画微软雅黑 Bold 16px
            // 的 "100" 会被裁成两位的残片，MeasureInk 量到残片宽度反而"塞得下"，
            // 于是把缺一位的图标贴出去。三位数把层加大到 canvas+16，让真实字形
            // 完整落在层里，字号下探循环才能挑到三个字符都塞得下的档位。
            int layerSize = canvas + (text.Length >= 3 ? 16 : 8);
            float slotScale = s / 16f;
            // 类别图标模式：数字只画在右侧区域里，宽度与中心都按该区域算。
            float contentLeft = content.HasValue ? content.Value.Left : 0f;
            float contentWidth = content.HasValue ? content.Value.Width : s;
            float contentCenterX = contentLeft + contentWidth / 2f;
            float maxWidth = contentWidth * (bolt ? 0.58f : (content.HasValue ? 0.94f : 1f));

            string digitFamily;
            FontStyle digitWeight;
            int top;
            if (!string.IsNullOrEmpty(spec.Font))
            {
                // 用户在设置里显式选了字体：以它为准，从最大可用字号往下试。
                // 三位数收一档起试，避免一上来就给一个注定放不下的字号（16px 下
                // "100" 用 16px 字肯定超宽，直接降到 12px 起步更快也更稳）。
                DigitFont(spec.Font, out digitFamily, out digitWeight);
                top = text.Length >= 3 ? Math.Max(6, canvas - 4) : canvas;
            }
            else
            {
                int baseSize;
                PlainDigitFont(style, digitPercent, text.Length >= 3, canvas, out digitFamily, out digitWeight, out baseSize);
                top = (int)Math.Round(baseSize * slotScale);

            }

            if (top > canvas)
            {
                top = canvas;
            }

            if (top < 6)
            {
                top = 6;
            }

            if (canvas >= 32)
            {
                // 大图标（面板/预览）不需要逐像素挑字号：按基准字号等比放大就行。要是也走下面的
                // 「宽度塞得下」筛选，三个档位会被同一个宽度上限压成同一号字，档位就看不出来了。
                Bitmap first = RenderDigits(text, digitFamily, digitWeight, top, color, dim, layerSize);
                Rectangle firstBox;
                MeasureInk(first, out firstBox);
                if (firstBox.Width > maxWidth && firstBox.Width > 0)
                {
                    int shrunk = (int)Math.Round(top * (maxWidth / firstBox.Width));
                    if (shrunk < 6)
                    {
                        shrunk = 6;
                    }

                    first.Dispose();
                    first = RenderDigits(text, digitFamily, digitWeight, shrunk, color, dim, layerSize);
                    MeasureInk(first, out firstBox);
                }

                using (first)
                {
                    int directX = (int)Math.Round(contentCenterX - firstBox.Width / 2f) - firstBox.X;
                    int directY = (int)Math.Round((canvas - firstBox.Height) / 2f) - firstBox.Y;
                    graphics.DrawImageUnscaled(first, directX, directY);
                }

                return;
            }

            // 字号从上往下试，取第一个宽度塞得下的：1 位提示下字形宽度随字号跳变，只有这一档
            // 能保证两位数字都完整落在槽位里。
            Bitmap chosen = null;
            Rectangle chosenBox = Rectangle.Empty;
            for (int pixelSize = top; pixelSize >= 6; pixelSize--)
            {
                Bitmap layer = RenderDigits(text, digitFamily, digitWeight, pixelSize, color, dim, layerSize);
                Rectangle box;
                MeasureInk(layer, out box);
                if (box.Width <= 0 || box.Width > maxWidth || box.Height > canvas)
                {
                    // 空盒不能算「塞得下」：字号超过画布时 GDI+ 画成整张空白，
                    // 空盒宽高都是 0，会被误判成最合适的一档，最后贴上去什么都没有。
                    layer.Dispose();
                    continue;
                }

                chosen = layer;
                chosenBox = box;
                break;
            }

            if (chosen == null)
            {
                return;
            }
            using (chosen)
            {
                int offsetX = (int)Math.Round(contentCenterX - chosenBox.Width / 2f) - chosenBox.X;
                int offsetY = (int)Math.Round((canvas - chosenBox.Height) / 2f) - chosenBox.Y;
                graphics.DrawImageUnscaled(chosen, offsetX, offsetY);
            }
        }

        /// <summary>
        /// 无底块数字的字体表：按样式、字数和档位给出字体与基准字号（都是 16px 槽位实测值）。
        /// 单比特提示下字形宽度会随字号整像素跳变，所以每一档都挑「宽度正好铺满、高度按档递增」
        /// 的那一款，既保住原来的大小，也不会因为缩放出现灰边。
        /// </summary>
        private static void PlainDigitFont(string style, int digitPercent, bool longText, int canvas, out string family,
            out FontStyle weight, out int baseSize)
        {
            int level = digitPercent <= 66 ? 1 : (digitPercent <= 80 ? 2 : 3);
            family = "Tahoma";
            weight = FontStyle.Bold;
            baseSize = 12;

            if (longText)
            {
                // 三位数时三张字形挤在 16px 里：字腔宽的常规体、再各降一档字号才分得开。
                if (string.Equals(style, "classic", StringComparison.OrdinalIgnoreCase)
                    && Pick("Impact", FontStyle.Bold, out family, out weight))
                {
                    baseSize = 12;
                    return;
                }

                if (string.Equals(style, "rounded", StringComparison.OrdinalIgnoreCase)
                    && Pick("Tahoma", FontStyle.Bold, out family, out weight))
                {
                    baseSize = 12;
                    return;
                }

                if (Pick("Segoe UI", FontStyle.Regular, out family, out weight))
                {
                    baseSize = 12;
                    return;
                }

                Pick("Tahoma", FontStyle.Regular, out family, out weight);
                baseSize = 12;
                return;
            }

            if (string.Equals(style, "classic", StringComparison.OrdinalIgnoreCase))
            {
                // 经典：厚实的三档——Verdana Bold 16x9 / Arial Black Bold 16x10 / Impact Bold 16x12。
                if (level == 1 && Pick("Verdana", FontStyle.Bold, out family, out weight))
                {
                    baseSize = 12;
                    return;
                }

                if (level == 2 && Pick("Arial Black", FontStyle.Bold, out family, out weight))
                {
                    baseSize = 13;
                    return;
                }

                if (Pick("Impact", FontStyle.Bold, out family, out weight))
                {
                    baseSize = 15;
                    return;
                }
            }

            if (string.Equals(style, "rounded", StringComparison.OrdinalIgnoreCase))
            {
                // 圆润：Arial，小档粗、大档常规，三档 13x9 / 13x10 / 16x12。
                if (level == 1 && Pick("Arial", FontStyle.Bold, out family, out weight))
                {
                    baseSize = 12;
                    return;
                }

                if (level == 2 && Pick("Arial", FontStyle.Bold, out family, out weight))
                {
                    baseSize = 13;
                    return;
                }

                if (Pick("Arial", FontStyle.Regular, out family, out weight))
                {
                    baseSize = 16;
                    return;
                }
            }

            // 柔和：Segoe UI 常规体，笔画细、字腔大，和另外两档的粗黑感拉开。
            // 但 16/20px 的槽位缩回去后笔芯只剩一成多实心像素，看着发虚；小尺寸换成
            // Semibold 把笔画加厚一档，24px 以上仍保持常规体的轻盈。
            if (canvas <= 20 && Pick("Segoe UI Semibold", FontStyle.Regular, out family, out weight))
            {
                baseSize = level == 1 ? 12 : (level == 2 ? 14 : 16);
                return;
            }

            if (Pick("Segoe UI", FontStyle.Regular, out family, out weight))
            {
                baseSize = level == 1 ? 12 : (level == 2 ? 14 : 17);
                return;
            }

            Pick("Tahoma", FontStyle.Regular, out family, out weight);
            baseSize = level == 1 ? 12 : (level == 2 ? 14 : 16);
        }

        /// <summary>
        /// 只按「图标样式」挑数字字体（字体设置为 auto 时用）。
        /// 柔和 = Segoe UI 细体、经典 = 粗黑体、圆润 = Arial，和托盘 PlainDigitFont 同取向。
        /// </summary>
        internal static void StyleDigitFont(string style, int size, out string family, out FontStyle weight)
        {
            if (string.Equals(style, "classic", StringComparison.OrdinalIgnoreCase))
            {
                // 经典要"厚实"，但挂件文字只有 12~14px：Impact 在这个尺寸下字腔糊成一块黑，
                // 数字根本认不出。改用 Verdana/Arial Black 这类厚实但字腔开阔的字体。
                if (Pick("Verdana", FontStyle.Bold, out family, out weight)) { return; }
                if (Pick("Arial Black", FontStyle.Regular, out family, out weight)) { return; }
                Pick("Segoe UI", FontStyle.Bold, out family, out weight);
                return;
            }
            if (string.Equals(style, "rounded", StringComparison.OrdinalIgnoreCase))
            {
                if (Pick("Arial", size >= 20 ? FontStyle.Regular : FontStyle.Bold, out family, out weight)) { return; }
                Pick("Segoe UI", FontStyle.Regular, out family, out weight);
                return;
            }
            // 柔和：小尺寸用 Semibold 把笔画加厚，大尺寸保持常规体的轻盈。
            if (size <= 20 && Pick("Segoe UI Semibold", FontStyle.Regular, out family, out weight)) { return; }
            Pick("Segoe UI", FontStyle.Regular, out family, out weight);
        }

        /// <summary>托盘纯数字的超采样倍数：16px 槽位放大到 64px 画、再按面积平均缩回去。</summary>
        private const int DigitSupersample = 4;

        /// <summary>
        /// 画托盘数字：先按 <see cref="DigitSupersample"/> 倍画布用灰度抗锯齿绘制，
        /// 再按面积平均缩回目标尺寸。原来用 SingleBitPerPixelGridFit 直接画在最终尺寸上，
        /// 笔画只落在整像素、没有灰边，字圆和斜线全是硬台阶——放大看就是「毛刺」。
        /// </summary>
        private static Bitmap RenderDigits(string text, string family, FontStyle weight, int pixelSize,
            Color color, bool dim, int layerSize)
        {
            // GDI+ 在字号超过 220 左右时干脆一个像素都不画（实测 220 正常、240 全空），
            // 所以超采样倍数要按最终字号收一收：小图标照旧 4 倍，大图标降到 3/2 倍。
            int factor = DigitSupersample;
            while (factor > 1 && pixelSize * factor > 200)
            {
                factor--;
            }

            int big = layerSize * factor;

            // 字形行高必须落在画布内：一旦超出去，GDI+ 不是裁一刀，而是整张画布一个像素都不画
            // （实测 288px 画布画 240px 字全空、220px 正常）。各字体的行高与字号比例差得很远
            // （Arial Black 就比 Impact 高一大截），所以这里实测一个比例再折算，不能写死系数。
            int fontSize = pixelSize * factor;
            using (Font probe = new Font(family, pixelSize, weight, GraphicsUnit.Pixel))
            {
                float ratio = probe.Height / (float)pixelSize;
                int limit = (int)Math.Floor(big / ratio);
                if (fontSize > limit)
                {
                    fontSize = limit;
                }
            }

            if (fontSize < 6)
            {
                fontSize = 6;
            }
            using (Bitmap canvas = new Bitmap(big, big, PixelFormat.Format32bppArgb))
            {
                using (Graphics paint = Graphics.FromImage(canvas))
                {
                    paint.SmoothingMode = SmoothingMode.AntiAlias;
                    paint.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    // 灰度抗锯齿：托盘图标尺寸固定，ClearType 的彩色子像素边在深色托盘上会发彩
                    paint.TextRenderingHint = TextRenderingHint.AntiAlias;
                    paint.Clear(Color.Transparent);
                    using (Font font = new Font(family, fontSize, weight, GraphicsUnit.Pixel))
                    using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
                    using (SolidBrush brush = new SolidBrush(dim ? Mix(color, Color.Black, 0.45f) : color))
                    {
                        format.Alignment = StringAlignment.Center;
                        format.LineAlignment = StringAlignment.Center;
                        format.FormatFlags |= StringFormatFlags.NoClip;
                        RectangleF box = new RectangleF(0f, 0f, big, big);
                        paint.DrawString(text, font, brush, box, format);
                    }
                }

                return DownscaleAlpha(canvas, layerSize, factor);
            }
        }

        /// <summary>
        /// 整数倍面积平均缩小：按 alpha 预乘后累加，边缘不会因为权重不同而发黑或发白；
        /// 缩小倍数是整数，所以每个目标像素正好吃掉 factor² 个源像素。
        /// 缩完再按「覆盖率 95 分位」反解一次 gamma：细字体缩到 16px 时笔芯只有一百出头的 alpha，
        /// 看着发虚；这一步把笔芯提到接近不透明，同时保留边缘的渐变（不是硬阈值截断）。
        /// </summary>
        private static Bitmap DownscaleAlpha(Bitmap source, int size, int factor)
        {
            Bitmap target = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            BitmapData srcData = source.LockBits(new Rectangle(0, 0, source.Width, source.Height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            BitmapData dstData = target.LockBits(new Rectangle(0, 0, size, size),
                ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int srcStride = srcData.Stride;
                byte[] srcBytes = new byte[srcStride * source.Height];
                Marshal.Copy(srcData.Scan0, srcBytes, 0, srcBytes.Length);

                int dstStride = dstData.Stride;
                byte[] dstBytes = new byte[dstStride * size];
                int area = factor * factor;
                int[] coverage = new int[size * size];
                int[] colorR = new int[size * size];
                int[] colorG = new int[size * size];
                int[] colorB = new int[size * size];
                int[] histogram = new int[256];
                int ink = 0;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        int sumA = 0;
                        int sumB = 0;
                        int sumG = 0;
                        int sumR = 0;
                        for (int sy = 0; sy < factor; sy++)
                        {
                            int row = (y * factor + sy) * srcStride + x * factor * 4;
                            for (int sx = 0; sx < factor; sx++)
                            {
                                int index = row + sx * 4;
                                int alpha = srcBytes[index + 3];
                                sumA += alpha;
                                sumB += srcBytes[index] * alpha;
                                sumG += srcBytes[index + 1] * alpha;
                                sumR += srcBytes[index + 2] * alpha;
                            }
                        }

                        if (sumA == 0)
                        {
                            continue;
                        }

                        int slot = y * size + x;
                        int value = sumA / area;
                        coverage[slot] = value;
                        colorR[slot] = sumR / sumA;
                        colorG[slot] = sumG / sumA;
                        colorB[slot] = sumB / sumA;
                        histogram[value]++;
                        ink++;
                    }
                }

                double gamma = CoverageGamma(histogram, ink);
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        int slot = y * size + x;
                        int offset = y * dstStride + x * 4;
                        int value = coverage[slot];
                        if (value == 0)
                        {
                            dstBytes[offset] = 0;
                            dstBytes[offset + 1] = 0;
                            dstBytes[offset + 2] = 0;
                            dstBytes[offset + 3] = 0;
                            continue;
                        }

                        dstBytes[offset] = (byte)colorB[slot];
                        dstBytes[offset + 1] = (byte)colorG[slot];
                        dstBytes[offset + 2] = (byte)colorR[slot];
                        dstBytes[offset + 3] = (byte)Math.Round(255.0 * Math.Pow(value / 255.0, gamma));
                    }
                }

                Marshal.Copy(dstBytes, 0, dstData.Scan0, dstBytes.Length);
            }
            finally
            {
                source.UnlockBits(srcData);
                target.UnlockBits(dstData);
            }

            return target;
        }

        /// <summary>
        /// 由覆盖率直方图反解 gamma，让 95 分位的覆盖率正好落到接近不透明的 0.96：
        /// 粗体笔画本来就有大片全满像素（p95≈255），gamma 自动接近 1、等于不改；
        /// 细体只有一百出头的覆盖率，gamma 会降到 0.5 附近，笔芯被提实而边缘仍是渐变。
        /// </summary>
        private static double CoverageGamma(int[] histogram, int ink)
        {
            if (ink == 0)
            {
                return 1.0;
            }

            int target = (int)Math.Ceiling(ink * 0.95);
            int seen = 0;
            int level = 255;
            for (int value = 255; value >= 1; value--)
            {
                seen += histogram[value];
                if (seen >= target)
                {
                    level = value;
                    break;
                }
            }

            if (level >= 245)
            {
                return 1.0;
            }

            double gamma = Math.Log(0.96) / Math.Log(level / 255.0);
            // 下限决定「最细的字体在 16px 上有多实」：0.34 时 soft 档的笔芯能压到接近全不透明，
            // 只留边缘一两个灰阶；再往上抬（0.5）16px 会整体发虚，看着像蒙了一层雾。
            if (gamma < 0.34)
            {
                return 0.34;
            }

            return gamma > 1.0 ? 1.0 : gamma;
        }
        /// <summary>量墨迹包围盒，并返回「硬像素占比」（alpha≥250 占全部非透明像素的比例）。</summary>
        private static float MeasureInk(Bitmap layer, out Rectangle box)
        {
            int minX = int.MaxValue;
            int minY = int.MaxValue;
            int maxX = -1;
            int maxY = -1;
            int ink = 0;
            int hard = 0;
            for (int y = 0; y < layer.Height; y++)
            {
                for (int x = 0; x < layer.Width; x++)
                {
                    int alpha = layer.GetPixel(x, y).A;
                    if (alpha == 0)
                    {
                        continue;
                    }

                    ink++;
                    if (alpha >= 250)
                    {
                        hard++;
                    }

                    if (alpha <= 24)
                    {
                        continue;
                    }

                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;
                }
            }

            if (maxX < 0 || ink == 0)
            {
                box = Rectangle.Empty;
                return -1f;
            }

            box = new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
            return (float)hard / ink;
        }

        private static void DrawPlainDot(Graphics graphics, float s, Color color, bool dim)
        {
            float size = Math.Max(2f, s * 0.34f);
            RectangleF bounds = new RectangleF((s - size) / 2f, (s - size) / 2f, size, size);
            using (GraphicsPath path = RoundedRect(bounds, size * 0.5f))
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(dim ? 140 : 255, color)))
            {
                graphics.FillPath(brush, path);
            }
        }

        private static void DrawText(Graphics graphics, float s, string text, Color background,
            bool dim, int digitPercent, bool bolt, IconSpec spec)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }
            if (IsPlaceholderText(text))
            {
                DrawPlaceholder(graphics, s, text, background, dim, bolt);
                return;
            }

            float fontSize = s * (digitPercent / 100f);
            float minimum = s * 0.28f;
            if (fontSize < minimum)
            {
                fontSize = minimum;
            }

            using (Font font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel))
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            using (GraphicsPath textPath = new GraphicsPath())
            {
                format.Alignment = StringAlignment.Center;
                format.LineAlignment = StringAlignment.Center;
                format.FormatFlags |= StringFormatFlags.NoClip;
                textPath.AddString(text, font.FontFamily, (int)font.Style, font.Size,
                    PointF.Empty, format);

                RectangleF ink = textPath.GetBounds();
                if (ink.Width <= 0f || ink.Height <= 0f)
                {
                    return;
                }

                // 按实际字形外框缩放并居中，而不是按行高居中：数字会更饱满、上下左右更对称。
                // 三档「数字大小」按 40/66/80/100 四个锚点分段放大：较小约 72%、标准约 88%、较大 100%。
                // 之前用 (digitPercent-40)/50 直接线性，三档只差 2~3 个百分点，16px 托盘下完全看不出来。
                float sizeFactor = DigitSizeFactor(digitPercent);
                // 宽高都乘以档位系数：小档是等比的小数字，大档吃满整个槽位。
                float maxWidth = s * (bolt ? 0.50f : spec.DigitWidth) * sizeFactor;
                float maxHeight = s * (bolt ? 0.62f : spec.DigitHeight) * sizeFactor;

                // 先按“整体等比”定一个安全尺寸，再允许最多 1.25 倍横向压缩换取高度。
                // 这样 8、88、100 的字高彼此接近，不会出现个位数巨大、三位数缩成一条。
                float uniform = Math.Min(maxWidth / ink.Width, maxHeight / ink.Height);
                if (uniform > 1.35f)
                {
                    uniform = 1.35f;
                }
                float heightScale = maxHeight / ink.Height;
                if (heightScale > 1.35f)
                {
                    heightScale = 1.35f;
                }
                float squeeze = uniform > 0.01f ? heightScale / uniform : 1f;
                if (squeeze > 1.30f)
                {
                    squeeze = 1.30f;
                }
                float scaleY = Math.Min(heightScale, uniform * squeeze);
                float scaleX = Math.Min(scaleY, maxWidth / ink.Width);

                float centerX = s * (bolt ? 0.34f : 0.5f);
                float centerY = s * 0.5f;
                using (Matrix transform = new Matrix())
                {
                    // Matrix 的 Translate/Scale 是后乘；顺序写成“目标中心 → 缩放 → 移到原点”，
                    // 最终才是 target + scale * (point - inkCenter)。
                    transform.Translate(centerX, centerY);
                    transform.Scale(scaleX, scaleY);
                    transform.Translate(-(ink.X + ink.Width * 0.5f), -(ink.Y + ink.Height * 0.5f));
                    textPath.Transform(transform);
                }

                Color foreground = Theme.ContrastText(background);
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(dim ? 175 : 255, foreground)))
                {
                    graphics.FillPath(brush, textPath);
                }
            }
        }

        private static bool IsPlaceholderText(string text)
        {
            return string.Equals(text, "—", StringComparison.Ordinal) ||
                   string.Equals(text, "-", StringComparison.Ordinal) ||
                   string.Equals(text, "…", StringComparison.Ordinal) ||
                   string.Equals(text, "...", StringComparison.Ordinal);
        }

        /// <summary>
        /// 空态图标（当前没有可读电量的设备）不要走字形缩放：把“—”的墨迹拉到 82% 宽后
        /// 会变成一根很粗的横条，看着像电量条；“…”则会变成三个巨大的圆点。
        /// 这里固定线宽、居中画一个小横条或三个小圆点，16px 下也能一眼认出是“无数据”。
        /// </summary>
        private static void DrawPlaceholder(Graphics graphics, float s, string text, Color background,
            bool dim, bool bolt)
        {
            DrawPlaceholderShape(graphics, s, text, Theme.ContrastText(background), dim, bolt);
        }

        private static void DrawPlaceholderShape(Graphics graphics, float s, string text, Color foreground,
            bool dim, bool bolt)
        {
            float centerX = s * (bolt ? 0.34f : 0.5f);
            float centerY = s * 0.5f;
            float thickness = Math.Max(1.2f, s * 0.08f);
            int alpha = dim ? 175 : 255;
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(alpha, foreground)))
            {
                if (string.Equals(text, "—", StringComparison.Ordinal) ||
                    string.Equals(text, "-", StringComparison.Ordinal))
                {
                    float width = s * 0.42f;
                    RectangleF bar = new RectangleF(centerX - width / 2f, centerY - thickness / 2f,
                        width, thickness);
                    using (GraphicsPath path = RoundedRect(bar, thickness / 2f))
                    {
                        graphics.FillPath(brush, path);
                    }
                    return;
                }

                float dot = Math.Max(1.5f, s * 0.10f);
                float step = dot * 1.9f;
                for (int i = -1; i <= 1; i++)
                {
                    float x = centerX + i * step - dot / 2f;
                    graphics.FillEllipse(brush, x, centerY - dot / 2f, dot, dot);
                }
            }
        }

        private static Color Mix(Color color, Color target, float amount)
        {
            if (amount < 0f) amount = 0f;
            if (amount > 1f) amount = 1f;
            return Color.FromArgb(
                (int)Math.Round(color.R + (target.R - color.R) * amount),
                (int)Math.Round(color.G + (target.G - color.G) * amount),
                (int)Math.Round(color.B + (target.B - color.B) * amount));
        }

        private static void DrawBolt(Graphics graphics, float s, bool dim)
        {
            DrawBoltShape(graphics, s, ChargingBoltColor(), dim);
        }

        private static void DrawBoltShape(Graphics graphics, float s, Color foreground, bool dim)
        {
            float x = s * 0.66f;
            float y = s * 0.02f;
            float w = s * 0.30f;
            float h = s * 0.40f;
            PointF[] points = new PointF[]
            {
                new PointF(x + w * 0.56f, y),
                new PointF(x + w * 0.06f, y + h * 0.55f),
                new PointF(x + w * 0.44f, y + h * 0.55f),
                new PointF(x + w * 0.26f, y + h),
                new PointF(x + w * 0.96f, y + h * 0.38f),
                new PointF(x + w * 0.54f, y + h * 0.38f)
            };

            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(dim ? 110 : 190, 0, 0, 0)))
            {
                graphics.FillPolygon(shadow, points);
            }
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(dim ? 190 : 255, foreground)))
            using (Pen outline = new Pen(Color.FromArgb(dim ? 120 : 220, 24, 24, 27), Math.Max(1f, s * 0.035f)))
            {
                graphics.FillPolygon(fill, points);
                graphics.DrawPolygon(outline, points);
            }
        }

        private static Icon FromBitmap(Bitmap bitmap)
        {
            int size = bitmap.Width;
            byte[] ico = BuildIco(bitmap);

            using (MemoryStream stream = new MemoryStream(ico))
            using (Icon raw = new Icon(stream, new Size(size, size)))
            {
                return (Icon)raw.Clone();
            }
        }

        private static GraphicsPath RoundedRect(RectangleF bounds, float radius)
        {
            float diameter = radius * 2f;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180f, 90f);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270f, 90f);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0f, 90f);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        private static byte[] BuildIco(Bitmap bitmap)
        {
            int width = bitmap.Width;
            int height = bitmap.Height;

            BitmapData data = bitmap.LockBits(
                new Rectangle(0, 0, width, height),
                ImageLockMode.ReadOnly,
                PixelFormat.Format32bppArgb);
            byte[] pixels = new byte[width * height * 4];
            try
            {
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), pixels, y * width * 4, width * 4);
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }

            int maskStride = ((width + 31) / 32) * 4;
            int xorSize = width * height * 4;
            int maskSize = maskStride * height;
            int imageSize = 40 + xorSize + maskSize;

            byte[] ico = new byte[6 + 16 + imageSize];
            WriteUInt16(ico, 0, 0);
            WriteUInt16(ico, 2, 1);
            WriteUInt16(ico, 4, 1);

            ico[6] = (byte)(width >= 256 ? 0 : width);
            ico[7] = (byte)(height >= 256 ? 0 : height);
            ico[8] = 0;
            ico[9] = 0;
            WriteUInt16(ico, 10, 1);
            WriteUInt16(ico, 12, 32);
            WriteUInt32(ico, 14, (uint)imageSize);
            WriteUInt32(ico, 18, 22);

            int header = 22;
            WriteUInt32(ico, header + 0, 40);
            WriteInt32(ico, header + 4, width);
            WriteInt32(ico, header + 8, height * 2);
            WriteUInt16(ico, header + 12, 1);
            WriteUInt16(ico, header + 14, 32);
            WriteUInt32(ico, header + 16, 0);
            WriteUInt32(ico, header + 20, (uint)(xorSize + maskSize));

            int xorOffset = header + 40;
            for (int y = 0; y < height; y++)
            {
                Buffer.BlockCopy(pixels, y * width * 4, ico, xorOffset + (height - 1 - y) * width * 4, width * 4);
            }

            return ico;
        }

        private static void WriteUInt16(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)(value & 0xFF);
            buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
        }

        private static void WriteUInt32(byte[] buffer, int offset, uint value)
        {
            buffer[offset] = (byte)(value & 0xFF);
            buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
            buffer[offset + 2] = (byte)((value >> 16) & 0xFF);
            buffer[offset + 3] = (byte)((value >> 24) & 0xFF);
        }

        private static void WriteInt32(byte[] buffer, int offset, int value)
        {
            WriteUInt32(buffer, offset, (uint)value);
        }
    }
}
