using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace DeviceBattery
{
    /// <summary>
    /// 任务栏悬浮卡片：设备名 + 大号电量 + 进度条 + 关键数据 + 最近 24 小时曲线。
    /// <para>
    /// 视觉要点：
    /// 1. 完全不透明。之前用 Opacity=0.95 做淡入，整个窗口半透明，桌面壁纸会透进来
    ///    在卡片下半部分形成明显的色块和条纹——这就是「背景有另外的颜色」。
    ///    现在改成只在出现/消失时短暂透明，稳定后固定 1.0，底色实心。
    /// 2. 高度按内容算，不留空白。原来固定 232px，内容只排到 190，下面 40px 是空的。
    /// 3. 数据取真实值：充电状态、续航估算、最后更新、电压、左右耳/充电盒电量；
    ///    没有数据就写「数据不足」，不给猜测值。
    /// </para>
    /// </summary>
    internal sealed class TaskbarCard : Form
    {
        private const int DesignWidth = 344;
        private const int DesignPad = 14;
        private const int DesignRadius = 10;
        /// <summary>卡片的扩展窗口样式：工具窗口 + 不抢焦点，两者缺一不可。</summary>
        internal static int NoActivateToolStyle
        {
            get { return 0x08000000 | 0x00000080; }
        }
        /// <summary>标签列宽度：按最长的标签实测，避免「最后更新」被截成「最后...」。</summary>
        private static readonly string[] KeyValueLabels = new string[]
        {
            "预计续航", "最后更新", "电压", "左右耳"
        };

        private readonly Timer _fade = new Timer();
        private DeviceState _device;
        private bool _light;
        private float _targetOpacity;
        private float _opacity;

        public TaskbarCard()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            // 任务栏本身是 TopMost，卡片不设 TopMost 会被它盖住，鼠标一悬停什么都看不到。
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            ClientSize = new Size(DesignWidth, UiScale.Px(this, 200));
            _fade.Interval = 16;
            _fade.Tick += delegate
            {
                // ease-out：每帧靠近目标 25%，约 12 帧（200ms）收敛。
                _opacity += (_targetOpacity - _opacity) * 0.25f;
                if (Math.Abs(_targetOpacity - _opacity) < 0.02f)
                {
                    _opacity = _targetOpacity;
                    _fade.Stop();
                    if (_opacity <= 0f) { Hide(); return; }
                }
                try
                {
                    // 只在过渡期用透明度；一旦完全显示就锁 1.0，
                    // 否则壁纸会从半透明卡片下面透出来。
                    Opacity = _opacity >= 0.99f ? 1.0 : _opacity;
                }
                catch (Exception) { }
                Invalidate();
            };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams parameters = base.CreateParams;
                // WS_EX_TOOLWINDOW：不进 Alt+Tab；WS_EX_NOACTIVATE：不抢焦点，
                // 否则挂件一失焦就触发收起，卡片刚出来就被自己关掉。
                parameters.ExStyle |= NoActivateToolStyle;
                parameters.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                return parameters;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        public void ShowFor(DeviceState device, int anchorX, int anchorY, bool light)
        {
            if (device == null) return;
            _device = device;
            _light = light;
            BackColor = Theme.TaskbarPlate(light);
            ForeColor = Theme.TaskbarForeground(light);

            // 先按内容算高度，再定位，避免卡片比内容高一截留出空白。
            int height = UiScale.Px(this, MeasureContentHeight());
            if (ClientSize.Height != height)
            {
                ClientSize = new Size(UiScale.Px(this, DesignWidth), height);
            }

            Screen screen = Screen.FromPoint(new Point(anchorX, anchorY));
            int width = Width;
            int x = Math.Max(screen.WorkingArea.Left + 8,
                Math.Min(anchorX - width / 2, screen.WorkingArea.Right - width - 8));
            int y = anchorY - height - 8;
            if (y < screen.WorkingArea.Top + 8)
            {
                y = anchorY + 48; // 上方放不下就放到任务栏上方更远处
            }
            Location = new Point(x, y);

            _targetOpacity = 1f;
            if (!Visible)
            {
                _opacity = 0f;
                Opacity = 0f;
                Show();
            }
            _fade.Start();
            Invalidate();
        }

        public void HideCard()
        {
            if (!Visible) return;
            _targetOpacity = 0f;
            _fade.Start();
        }

        /// <summary>
        /// 找一个能把设备名完整放下的字号：从当前字号往下试，最多降 3px。
        /// 都放不下就返回原字号，由 EndEllipsis 收尾。
        /// </summary>
        private Font FitNameFont(Font baseFont, string text, int maxWidth, int maxHeight)
        {
            if (string.IsNullOrEmpty(text) || maxWidth <= 0)
            {
                return baseFont;
            }
            Size size = TextRenderer.MeasureText(text, baseFont, new Size(int.MaxValue, maxHeight),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            if (size.Width <= maxWidth)
            {
                return baseFont;
            }
            for (int shrink = 1; shrink <= 3; shrink++)
            {
                float px = baseFont.Size - shrink;
                if (px < 9f) break;
                Font candidate;
                try { candidate = new Font(baseFont.FontFamily, px, baseFont.Style, GraphicsUnit.Pixel); }
                catch (Exception) { break; }
                Size fit = TextRenderer.MeasureText(text, candidate, new Size(int.MaxValue, maxHeight),
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                if (fit.Width <= maxWidth)
                {
                    return candidate;
                }
                candidate.Dispose();
            }
            return baseFont;
        }

        /// <summary>按当前设备实际要画的行数算卡片高度（设计像素）。</summary>
        private int MeasureContentHeight()
        {
            int height = DesignPad;        // 顶部留白
            height += 20;                  // 设备名
            height += 4;
            height += BigPercentHeight();  // 大号电量（实测，不写死 40）
            height += 8;
            height += 8;                   // 进度条
            height += 10;
            height += 16;                  // 状态行
            height += 12;
            height += 1;                   // 分隔线
            height += 10;
            // 有历史才留出曲线高度；没数据就只占一行提示，别空一大片。
            height += HasSparkline() ? ChartHeight() + 8 : 20;
            int extra = ExtraRows();
            if (extra > 0)
            {
                height += 10 + extra * KeyValueRowHeight();
            }
            height += DesignPad;           // 底部留白
            return height;
        }

        /// <summary>大号电量的实际行高：按字体实测，避免写死 40 造成大空隙。</summary>
        private int BigPercentHeight()
        {
            // Theme.PaintFont 返回的是缓存共享字体，绝对不能 Dispose，
            // 否则后续 DrawString 会抛 ArgumentException、整张卡片画不出来。
            Font font = Theme.PaintFont(Theme.FontPanelValue, FontStyle.Bold);
            return Math.Max(24, (int)Math.Ceiling(font.GetHeight() * 0.82f));
        }

        private int ChartHeight()
        {
            return 48;
        }

        private int KeyValueRowHeight()
        {
            return 19;
        }

        /// <summary>这台设备 24 小时内是否有足够的采样画曲线。</summary>
        private bool HasSparkline()
        {
            if (_device == null) return false;
            BatteryHistorySeries series = BatteryHistory.GetSeries(_device.Id);
            if (series == null || series.Samples == null) return false;
            long from = BatteryHistory.ToUnixSeconds(DateTime.Now.AddHours(-24));
            int count = 0;
            for (int i = 0; i < series.Samples.Count; i++)
            {
                if (series.Samples[i].Time >= from) count++;
                if (count >= 2) return true;
            }
            return false;
        }

        /// <summary>曲线下方还要补几行数据（续航、最后更新、电压、双耳电量）。</summary>
        private int ExtraRows()
        {
            int rows = 0;
            if (BatteryStatsForDevice() != null) rows++;   // 续航估算
            if (_device.LastSeen != DateTime.MinValue) rows++;
            if (_device.LastReading != null && _device.LastReading.Millivolts.HasValue) rows++;
            if (HasEarbudBreakdown()) rows++;
            return rows;
        }

        private bool HasEarbudBreakdown()
        {
            BatteryReading reading = _device == null ? null : _device.LastReading;
            if (reading == null) return false;
            return reading.LeftPercent.HasValue || reading.RightPercent.HasValue ||
                   reading.CasePercent.HasValue;
        }

        private BatteryStats BatteryStatsForDevice()
        {
            if (_device == null) return null;
            BatteryHistorySeries series = BatteryHistory.GetSeries(_device.Id);
            if (series == null || series.Samples == null || series.Samples.Count < 2)
            {
                return null;
            }
            // currentCharging 必须给出明确的 true/false：BatteryStats 只在
            // 「明确未充电」时才计算 RemainingHours，传 null 会永远显示「数据不足」。
            bool charging = _device.Status == DeviceStatus.Charging;
            return BatteryStats.Compute(series.Samples,
                _device.HasValue ? (int?)_device.PercentOrZero : null,
                charging);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            PaintCard(e.Graphics);
        }

        /// <summary>
        /// 把整张卡片画到任意 Graphics 上。抽出来是为了让预览/断言能直接渲染，
        /// 不必依赖 DrawToBitmap（它对这个窗体只会画出一个红叉占位符）。
        /// </summary>
        internal void PaintCard(Graphics g)
        {
            if (g == null) return;
            // 先把整块底填满实色再画。TextRenderer.DrawText 走 GDI，
            // 在未初始化（透明）的位图上做 ClearType 会退化成二值硬边，字全是锯齿。
            using (SolidBrush backdrop = new SolidBrush(Theme.TaskbarPlate(_light)))
            {
                g.FillRectangle(backdrop, new Rectangle(0, 0, Width, Height));
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // 圆角实底卡片：完全不透明，壁纸不会透进来。
            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Surface.Rounded(this, bounds, DesignRadius))
            {
                Color plate = Theme.TaskbarPlate(_light);
                Color stroke = _light ? Color.FromArgb(206, 206, 206) : Color.FromArgb(72, 72, 72);
                using (SolidBrush fill = new SolidBrush(plate))
                {
                    g.FillPath(fill, path);
                }
                using (Pen pen = new Pen(stroke, 1f))
                {
                    g.DrawPath(pen, path);
                }
            }

            if (_device == null) return;

            Color fg = Theme.TaskbarForeground(_light);
            Color dim = _light ? Color.FromArgb(104, 104, 104) : Color.FromArgb(168, 168, 168);
            Color track = _light ? Color.FromArgb(212, 212, 212) : Color.FromArgb(84, 84, 84);
            Color hair = _light ? Color.FromArgb(228, 228, 228) : Color.FromArgb(64, 64, 64);
            bool low = TaskbarStripStyle.IsLow(_device);
            // 休眠/数据过期时整体变淡，和任务栏挂件的行为保持一致：
            // 用户一眼就能看出"这个数字是上次读到的，不是实时的"。
            bool stale = _device.Status == DeviceStatus.Sleeping ||
                         _device.Status == DeviceStatus.Stale ||
                         _device.Status == DeviceStatus.Offline ||
                         TaskbarItemFallback.IsStale(_device);
            Color accent = low ? Theme.TaskbarLow(_light) : Theme.TaskbarCharging(_light);
            if (!low && _device.Status != DeviceStatus.Charging)
            {
                accent = _light ? Color.FromArgb(16, 124, 16) : Color.FromArgb(108, 203, 95);
            }

            Font nameFont = Theme.PaintFont(Theme.FontTitle, FontStyle.Bold);
            Font bigFont = Theme.PaintFont(Theme.FontPanelValue, FontStyle.Bold);
            Font smallFont = Theme.PaintFont(Theme.FontSmall, FontStyle.Regular);
            Font tinyFont = Theme.PaintFont(Theme.FontSmall, FontStyle.Regular);
            int pad = UiScale.Px(this, DesignPad);
            int inner = Width - pad * 2;
            int y = pad;

            // ── 设备名：右侧留出类别图标的位置；长名字折两行，不粗暴截断
            int glyphW = UiScale.Px(this, 20);
            int nameH = UiScale.Px(this, 20);
            int nameW = inner - glyphW - 6;
            // 名称放不下时先降一档字号，尽量把完整型号显示出来；
            // 直接 EndEllipsis 会把「Tri-Mode」这种关键后缀切掉，用户分不清是哪台设备。
            Font fittedName = FitNameFont(nameFont, _device.DisplayName, nameW, nameH);
            DrawClipped(g, _device.DisplayName, fittedName,
                new Rectangle(pad, y, nameW, nameH), fg, StringAlignment.Near);
            if (!ReferenceEquals(fittedName, nameFont))
            {
                fittedName.Dispose();
            }
            DrawCategoryGlyph(g, new Rectangle(pad + inner - glyphW, y, glyphW, nameH), fg);
            y += nameH + UiScale.Px(this, 4);

            // ── 大号电量 + 充电闪电
            string levelText = _device.HasValue
                ? _device.PercentOrZero.ToString(CultureInfo.CurrentCulture) + "%"
                : "—";
            SizeF levelSize;
            Color levelColor = low ? accent : fg;
            if (stale && !low)
            {
                levelColor = dim;
            }
            using (SolidBrush brush = new SolidBrush(levelColor))
            {
                g.DrawString(levelText, bigFont, brush, pad, y);
                levelSize = g.MeasureString(levelText, bigFont);
            }
            if (_device.Status == DeviceStatus.Charging)
            {
                // 闪电码点只在图标字体里有，普通 UI 字体画出来是方块。
                Font boltFont = IconGlyphFont();
                // 满电用蓝色、充电中用绿色，和任务栏挂件保持一致。
                Color boltColor = _device.HasValue && _device.PercentOrZero >= 100
                    ? Theme.TaskbarFull(_light)
                    : Theme.TaskbarCharging(_light);
                using (SolidBrush brush = new SolidBrush(boltColor))
                {
                    g.DrawString("\uE945", boltFont, brush,
                        pad + levelSize.Width + UiScale.Px(this, 4), y + UiScale.Px(this, 2));
                }
            }
            y += UiScale.Px(this, BigPercentHeight());

            // ── 进度条
            int barH = UiScale.Px(this, 8);
            Rectangle bar = new Rectangle(pad, y, inner, barH);
            using (GraphicsPath trackPath = Surface.Rounded(this, bar, 4))
            using (SolidBrush brush = new SolidBrush(track))
            {
                g.FillPath(brush, trackPath);
            }
            if (_device.HasValue && _device.PercentOrZero > 0)
            {
                int fillWidth = Math.Max(bar.Height,
                    bar.Width * Math.Min(100, _device.PercentOrZero) / 100);
                Rectangle fill = new Rectangle(bar.Left, bar.Top, fillWidth, bar.Height);
                using (GraphicsPath fillPath = Surface.Rounded(this, fill, 4))
                using (SolidBrush brush = new SolidBrush(accent))
                {
                    g.FillPath(brush, fillPath);
                }
            }
            y += barH + UiScale.Px(this, 10);

            // ── 状态行：传输方式 · 状态
            DrawClipped(g, BuildStatusLine(), smallFont,
                new Rectangle(pad, y, inner, UiScale.Px(this, 16)), dim, StringAlignment.Near);
            y += UiScale.Px(this, 16) + UiScale.Px(this, 12);

            // ── 分隔线
            using (Pen pen = new Pen(hair, 1f))
            {
                g.DrawLine(pen, pad, y, pad + inner, y);
            }
            y += UiScale.Px(this, 10);

            // ── 24 小时曲线：没数据就只写一行提示，不占一大片空白
            if (HasSparkline())
            {
                Rectangle chart = new Rectangle(pad, y, inner, UiScale.Px(this, ChartHeight()));
                DrawSparkline(g, chart, accent, dim, tinyFont);
                y += UiScale.Px(this, ChartHeight()) + UiScale.Px(this, 8);
            }
            else
            {
                DrawClipped(g, "最近 24 小时还没有采样", tinyFont,
                    new Rectangle(pad, y, inner, UiScale.Px(this, 20)), dim, StringAlignment.Near);
                y += UiScale.Px(this, 20);
            }

            // ── 数据行：续航、最后更新、电压、双耳
            int extra = ExtraRows();
            if (extra > 0)
            {
                y += UiScale.Px(this, 10);
                BatteryStats stats = BatteryStatsForDevice();
                if (stats != null)
                {
                    y = DrawKeyValue(g, pad, y, inner, smallFont, dim, fg,
                        "预计续航", stats.RemainingHours.HasValue
                            ? BatteryStats.FormatHours(stats.RemainingHours.Value)
                            : "数据不足");
                }
                if (_device.LastSeen != DateTime.MinValue)
                {
                    y = DrawKeyValue(g, pad, y, inner, smallFont, dim, fg,
                        "最后更新", DescribeLastSeen(_device.LastSeen));
                }
                BatteryReading reading = _device.LastReading;
                if (reading != null && reading.Millivolts.HasValue)
                {
                    y = DrawKeyValue(g, pad, y, inner, smallFont, dim, fg,
                        "电压", reading.Millivolts.Value.ToString(CultureInfo.CurrentCulture) + " mV");
                }
                if (HasEarbudBreakdown())
                {
                    y = DrawKeyValue(g, pad, y, inner, smallFont, dim, fg,
                        "左右耳", DescribeEarbuds(reading));
                }
            }
        }

        /// <summary>标签列宽度：所有标签里最宽的那个 + 一点余量。</summary>
        private int LabelColumnWidth(Font font)
        {
            int widest = 0;
            for (int i = 0; i < KeyValueLabels.Length; i++)
            {
                Size size = TextRenderer.MeasureText(KeyValueLabels[i], font,
                    new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                if (size.Width > widest) widest = size.Width;
            }
            return widest + UiScale.Px(this, 6);
        }

        /// <summary>
        /// 单行文字：垂直居中 + 超出用省略号 + 按 alignment 对齐。
        /// 用 GDI+ 的 DrawString（配合 AntiAliasGridFit）而不是 TextRenderer：
        /// TextRenderer 走 GDI，画到内存位图上时 ClearType 会退化成二值硬边，字全是锯齿。
        /// </summary>
        private static void DrawClipped(Graphics g, string text, Font font, Rectangle bounds,
            Color color, StringAlignment alignment)
        {
            if (string.IsNullOrEmpty(text) || bounds.Width <= 0 || bounds.Height <= 0) return;
            using (StringFormat format = new StringFormat(StringFormatFlags.NoWrap))
            {
                format.Alignment = alignment;
                format.LineAlignment = StringAlignment.Center;
                format.Trimming = StringTrimming.EllipsisCharacter;
                format.FormatFlags |= StringFormatFlags.NoClip;
                using (SolidBrush brush = new SolidBrush(color))
                {
                    g.DrawString(text, font, brush, bounds, format);
                }
            }
        }

        /// <summary>
        /// 一行「标签    值」：标签靠左、值靠右。
        /// 标签按固定宽度排（不是各占一半），否则「左右耳 左 85% 右 82% 盒 90%」
        /// 这种长值会被右边那半格切掉。
        /// </summary>
        private int DrawKeyValue(Graphics g, int pad, int y, int inner, Font font,
            Color labelColor, Color valueColor, string label, string value)
        {
            int rowH = UiScale.Px(this, KeyValueRowHeight());
            int labelW = LabelColumnWidth(font);
            DrawClipped(g, label, font, new Rectangle(pad, y, labelW, rowH),
                labelColor, StringAlignment.Near);
            int valueX = pad + labelW + UiScale.Px(this, 8);
            int valueW = pad + inner - valueX;
            if (valueW < UiScale.Px(this, 60))
            {
                valueW = UiScale.Px(this, 60);
            }
            DrawClipped(g, value, font, new Rectangle(valueX, y, valueW, rowH),
                valueColor, StringAlignment.Far);
            return y + rowH;
        }

        private string BuildStatusLine()
        {
            string state = _device.TransportText;
            if (_device.Status == DeviceStatus.Charging) state += " · 充电中";
            else if (_device.Status == DeviceStatus.Sleeping) state += " · 等待响应";
            else if (_device.Status == DeviceStatus.Stale) state += " · 数据过期";
            else if (_device.Status == DeviceStatus.Offline) state += " · 未连接";
            else if (_device.Status == DeviceStatus.BluetoothOff) state += " · 蓝牙已关闭";
            else if (_device.Status == DeviceStatus.Unsupported) state += " · 无法读取电量";
            return state;
        }

        private static string DescribeLastSeen(DateTime lastSeen)
        {
            TimeSpan age = DateTime.Now - lastSeen;
            if (age.TotalSeconds < 60) return "刚刚";
            if (age.TotalMinutes < 60)
            {
                return ((int)age.TotalMinutes).ToString(CultureInfo.CurrentCulture) + " 分钟前";
            }
            if (age.TotalHours < 24)
            {
                return ((int)age.TotalHours).ToString(CultureInfo.CurrentCulture) + " 小时前";
            }
            return lastSeen.ToString("M月d日 HH:mm", CultureInfo.CurrentCulture);
        }

        private static string DescribeEarbuds(BatteryReading reading)
        {
            if (reading == null) return "数据不足";
            List<string> parts = new List<string>();
            if (reading.LeftPercent.HasValue)
            {
                parts.Add("左 " + reading.LeftPercent.Value.ToString(CultureInfo.CurrentCulture) + "%");
            }
            if (reading.RightPercent.HasValue)
            {
                parts.Add("右 " + reading.RightPercent.Value.ToString(CultureInfo.CurrentCulture) + "%");
            }
            if (reading.CasePercent.HasValue)
            {
                parts.Add("盒 " + reading.CasePercent.Value.ToString(CultureInfo.CurrentCulture) + "%");
            }
            return parts.Count == 0 ? "数据不足" : string.Join("  ", parts.ToArray());
        }

        /// <summary>图标字体（Segoe Fluent Icons，缺失时回落 MDL2），缓存复用不释放。</summary>
        private static Font _glyphFont;

        private static Font IconGlyphFont()
        {
            if (_glyphFont != null)
            {
                return _glyphFont;
            }
            string[] candidates = new string[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" };
            for (int i = 0; i < candidates.Length; i++)
            {
                try
                {
                    _glyphFont = new Font(candidates[i], Theme.FontTitle,
                        FontStyle.Regular, GraphicsUnit.Pixel);
                    return _glyphFont;
                }
                catch (Exception) { }
            }
            _glyphFont = Theme.PaintFont(Theme.FontTitle, FontStyle.Regular);
            return _glyphFont;
        }

        /// <summary>右上角画设备类别字形，让卡片一眼看出是鼠标还是键盘。</summary>
        private void DrawCategoryGlyph(Graphics g, Rectangle rect, Color color)
        {
            string glyph = TaskbarStripStyle.GlyphFor(_device.Category);
            if (string.IsNullOrEmpty(glyph)) return;
            try
            {
                // 类别字形必须用图标字体，普通 UI 字体里没有这些码点，只会画成方块。
                Font iconFont = IconGlyphFont();
                using (StringFormat format = new StringFormat(StringFormatFlags.NoWrap))
                {
                    format.Alignment = StringAlignment.Far;
                    format.LineAlignment = StringAlignment.Center;
                    using (SolidBrush brush = new SolidBrush(color))
                    {
                        g.DrawString(glyph, iconFont, brush, rect, format);
                    }
                }
            }
            catch (Exception) { }
        }

        private void DrawSparkline(Graphics g, Rectangle rect, Color accent, Color dim, Font font)
        {
            BatteryHistorySeries series = BatteryHistory.GetSeries(_device.Id);
            long from = BatteryHistory.ToUnixSeconds(DateTime.Now.AddHours(-24));
            List<PointF> points = new List<PointF>();
            List<long> gaps = new List<long>();
            long previous = 0;
            if (series != null && series.Samples != null)
            {
                for (int i = 0; i < series.Samples.Count; i++)
                {
                    BatteryHistorySample s = series.Samples[i];
                    if (s.Time < from) continue;
                    float x = rect.Left + (float)(s.Time - from) / (24 * 3600f) * rect.Width;
                    float y = rect.Bottom - s.Percent / 100f * rect.Height;
                    gaps.Add(previous == 0 ? 0 : s.Time - previous);
                    previous = s.Time;
                    points.Add(new PointF(x, y));
                }
            }
            if (points.Count < 2)
            {
                DrawClipped(g, "暂无 24 小时数据", font, rect, dim, StringAlignment.Center);
                return;
            }
            // 100% / 50% 两条淡参考线，让曲线有刻度感。
            using (Pen guide = new Pen(Color.FromArgb(_light ? 40 : 52, dim), 1f))
            {
                for (int i = 0; i <= 2; i++)
                {
                    int gy = rect.Top + rect.Height * i / 2;
                    g.DrawLine(guide, rect.Left, gy, rect.Right, gy);
                }
            }
            using (Pen pen = new Pen(accent, 1.6f))
            {
                pen.LineJoin = LineJoin.Round;
                for (int i = 1; i < points.Count; i++)
                {
                    // 断点按真实时间判断（超过 2 小时没采样才断），不能按宽度比例：
                    // 刷新间隔大时相邻点本来就稀疏，按宽度断会把整条曲线切碎成几段。
                    if (gaps[i] > 2 * 3600) continue;
                    g.DrawLine(pen, points[i - 1], points[i]);
                }
            }
            // 曲线末端画一个小圆点，标出「当前」。
            using (SolidBrush brush = new SolidBrush(accent))
            {
                PointF last = points[points.Count - 1];
                float r = UiScale.Px(this, 3);
                g.FillEllipse(brush, last.X - r, last.Y - r, r * 2, r * 2);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _fade.Dispose();
            base.Dispose(disposing);
        }
    }
}
