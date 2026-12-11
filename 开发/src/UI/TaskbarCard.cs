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
                parameters.ExStyle |= 0x00000080;  // WS_EX_TOOLWINDOW：不进 Alt+Tab
                // WS_EX_NOACTIVATE：悬停卡片不能抢焦点，否则挂件一失焦就触发收起，
                // 卡片刚出来就被自己关掉。
                parameters.ExStyle |= 0x08000000;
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
            height += 20;                  // 设备名（单行，过长用省略号）
            height += 6;
            height += 40;                  // 大号电量
            height += 8;
            height += 8;                   // 进度条
            height += 12;
            height += 16;                  // 状态行
            height += 14;                  // 分隔
            height += 52;                  // 曲线
            height += 10;                  // 图表刻度
            int extra = ExtraRows();
            if (extra > 0)
            {
                height += 8 + extra * 18;
            }
            height += DesignPad;           // 底部留白
            return height;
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
            return BatteryStats.Compute(series.Samples,
                _device.HasValue ? (int?)_device.PercentOrZero : null,
                _device.Status == DeviceStatus.Charging ? (bool?)true : null);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;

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
            TextRenderer.DrawText(g, _device.DisplayName, fittedName,
                new Rectangle(pad, y, nameW, nameH), fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis);
            if (!ReferenceEquals(fittedName, nameFont))
            {
                fittedName.Dispose();
            }
            DrawCategoryGlyph(g, new Rectangle(pad + inner - glyphW, y, glyphW, nameH), fg);
            y += nameH + UiScale.Px(this, 6);

            // ── 大号电量 + 充电闪电
            string levelText = _device.HasValue
                ? _device.PercentOrZero.ToString(CultureInfo.CurrentCulture) + "%"
                : "—";
            SizeF levelSize;
            using (SolidBrush brush = new SolidBrush(low ? accent : fg))
            {
                g.DrawString(levelText, bigFont, brush, pad, y);
                levelSize = g.MeasureString(levelText, bigFont);
            }
            if (_device.Status == DeviceStatus.Charging)
            {
                using (Font boltFont = Theme.PaintFont(Theme.FontTitle, FontStyle.Regular))
                using (SolidBrush brush = new SolidBrush(accent))
                {
                    g.DrawString("\uE945", boltFont, brush,
                        pad + levelSize.Width + UiScale.Px(this, 4), y + UiScale.Px(this, 2));
                }
            }
            y += UiScale.Px(this, 40);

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
            y += barH + UiScale.Px(this, 12);

            // ── 状态行：传输方式 · 状态
            TextRenderer.DrawText(g, BuildStatusLine(), smallFont,
                new Rectangle(pad, y, inner, UiScale.Px(this, 16)), dim,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            y += UiScale.Px(this, 16) + UiScale.Px(this, 14);

            // ── 分隔线
            using (Pen pen = new Pen(hair, 1f))
            {
                g.DrawLine(pen, pad, y, pad + inner, y);
            }
            y += UiScale.Px(this, 10);

            // ── 24 小时曲线
            Rectangle chart = new Rectangle(pad, y, inner, UiScale.Px(this, 52));
            DrawSparkline(g, chart, accent, dim, tinyFont);
            y += UiScale.Px(this, 52) + UiScale.Px(this, 10);

            // ── 数据行：续航、最后更新、电压、双耳
            int extra = ExtraRows();
            if (extra > 0)
            {
                y += UiScale.Px(this, 8);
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

        /// <summary>一行「标签    值」：标签靠左、值靠右，右对齐看起来才整齐。</summary>
        private int DrawKeyValue(Graphics g, int pad, int y, int inner, Font font,
            Color labelColor, Color valueColor, string label, string value)
        {
            int rowH = UiScale.Px(this, 18);
            TextRenderer.DrawText(g, label, font,
                new Rectangle(pad, y, inner / 2, rowH), labelColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, value, font,
                new Rectangle(pad + inner / 2, y, inner / 2, rowH), valueColor,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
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

        /// <summary>右上角画设备类别字形，让卡片一眼看出是鼠标还是键盘。</summary>
        private void DrawCategoryGlyph(Graphics g, Rectangle rect, Color color)
        {
            string glyph = TaskbarStripStyle.GlyphFor(_device.Category);
            if (string.IsNullOrEmpty(glyph)) return;
            try
            {
                using (Font iconFont = Theme.PaintFont(Theme.FontTitle, FontStyle.Regular))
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
                TextRenderer.DrawText(g, "暂无 24 小时数据", font, rect, dim,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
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
