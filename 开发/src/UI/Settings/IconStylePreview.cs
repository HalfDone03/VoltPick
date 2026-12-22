using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DeviceBattery
{
    /// <summary>
    /// 设置页里的托盘图标预览：把当前「样式 + 字体 + 数字大小 + 充电标记」按
    /// 16 / 24 / 32 / 48 四个真实像素尺寸并排画出来。
    ///
    /// 以前改这几个下拉框只能选完再回头看托盘，来回切窗口才能比较，
    /// 三个样式名字（柔和/经典/圆润）也看不出到底差在哪。
    ///
    /// 这里**直接调 IconFactory 的正式接口**，画出来的每一档就是托盘要用的那张位图，
    /// 不存在「预览一套、实际另一套」的偏差；尺寸也是按当前缩放系数实算的，
    /// 125%/150% DPI 下预览里的小图就是托盘真实大小。
    ///
    /// 槽位条底色和图标颜色都跟着系统任务栏明暗走：Windows 支持浅色任务栏，
    /// 固定深色条会让浅色任务栏上的深绿数字和深蓝闪电在预览里几乎看不见。
    /// </summary>
    internal sealed class IconStylePreview : Control
    {
        private static readonly int[] DesignSizes = new int[] { 16, 24, 32, 48 };

        private readonly Icon[] _icons = new Icon[DesignSizes.Length];
        private readonly int[] _pixels = new int[DesignSizes.Length];
        private float _factor = 1f;
        private string _style = "soft";
        private string _font = "auto";
        private string _layout = "device";
        private DeviceCategory _category = DeviceCategory.Mouse;
        private int _digitPercent = 80;
        private bool _charging;
        private bool _dirty = true;
        private bool _light = !Theme.IsSystemTaskbarDark();
        private bool? _autoColorOverride;
        private int? _customColorOverride;

        public IconStylePreview()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            Height = UiScale.Scale(DesignHeight, 1f);
        }

        /// <summary>
        /// 整块预览的基准高度（未缩放）：槽位条 64 + 标注间距 4 + 标注行 16 + 余量 4。
        /// 原来给 74，标注正好被控件下沿切掉一半，看着像发虚。
        /// </summary>
        private const int DesignHeight = 88;

        /// <summary>换样式/字体/数字大小/图标内容时调用，下次绘制前重建位图。</summary>
        public void SetState(string style, string font, int digitPercent, bool charging)
        {
            SetState(style, font, digitPercent, charging, "device", DeviceCategory.Mouse);
        }

        /// <summary>同上，并指定图标内容（device/digits）与要画哪类设备图形。</summary>
        public void SetState(string style, string font, int digitPercent, bool charging,
            string layout, DeviceCategory category)
        {
            SetState(style, font, digitPercent, charging, layout, category, null, null);
        }

        /// <summary>同上，并允许传入尚未点「应用」的自动配色/固定色，让预览即时反映待保存设置。</summary>
        public void SetState(string style, string font, int digitPercent, bool charging,
            string layout, DeviceCategory category, bool? autoColor, int? customArgb)
        {
            _style = string.IsNullOrEmpty(style) ? "soft" : style;
            _font = string.IsNullOrEmpty(font) ? "auto" : font;
            _digitPercent = digitPercent;
            _charging = charging;
            _layout = string.IsNullOrEmpty(layout) ? "device" : layout;
            _category = category;
            _autoColorOverride = autoColor;
            _customColorOverride = customArgb;
            _dirty = true;
            DropIcons();
            Invalidate();
        }

        /// <summary>
        /// 跟着设置页的缩放系数走：图标按缩放后的真实像素重建，
        /// 高度也一起缩放，排版时才能拿到正确高度。
        /// </summary>
        public void ApplyScale(float factor)
        {
            if (factor <= 0.1f)
            {
                factor = 1f;
            }
            if (Math.Abs(factor - _factor) > 0.001f)
            {
                _factor = factor;
                _dirty = true;
                DropIcons();
            }
            Height = UiScale.Scale(DesignHeight, _factor);
        }

        /// <summary>预览槽位底色：与真实任务栏底色一致。</summary>
        internal static Color PreviewStrip(bool light)
        {
            return Theme.TaskbarPlate(light);
        }

        /// <summary>预览数字颜色：与挂件/托盘共用同一套取色；充电态由闪电表达，数字色不变。</summary>
        internal static Color PreviewColor(bool light, bool charging)
        {
            return TaskbarStripStyle.DigitColor(light, false, false,
                AppSettings.Current.AutoColor, AppSettings.Current.CustomColorArgb);
        }

        /// <summary>按显式自动配色/固定色取预览数字色，与挂件/托盘共用同一套纯函数。</summary>
        internal static Color PreviewColor(bool light, bool charging, bool autoColor, int customArgb)
        {
            return TaskbarStripStyle.DigitColor(light, false, false, autoColor, customArgb);
        }

        private void DropIcons()
        {
            for (int i = 0; i < _icons.Length; i++)
            {
                if (_icons[i] != null)
                {
                    try { _icons[i].Dispose(); } catch (Exception) { }
                    _icons[i] = null;
                }
            }
        }

        private void EnsureIcons()
        {
            bool light = !Theme.IsSystemTaskbarDark();
            if (light != _light)
            {
                _light = light;
                _dirty = true;
                DropIcons();
            }
            if (!_dirty)
            {
                return;
            }
            _dirty = false;
            for (int i = 0; i < DesignSizes.Length; i++)
            {
                int px = UiScale.Scale(DesignSizes[i], _factor);
                if (px < 8)
                {
                    px = 8;
                }
                if (_icons[i] != null && _pixels[i] == px)
                {
                    continue;
                }
                if (_icons[i] != null)
                {
                    try { _icons[i].Dispose(); } catch (Exception) { }
                    _icons[i] = null;
                }
                try
                {
                    // 用真实接口和真实托盘配色画，保证「预览里什么样、托盘里就什么样」。
                    Color previewColor = PreviewColor(_light, _charging,
                        _autoColorOverride.HasValue ? _autoColorOverride.Value : AppSettings.Current.AutoColor,
                        _customColorOverride.HasValue ? _customColorOverride.Value : AppSettings.Current.CustomColorArgb);
                    string previewText = _digitPercent > 0 ? "88" : "";
                    _icons[i] = string.Equals(_layout, "digits", StringComparison.Ordinal)
                        ? IconFactory.BuildDigits(px, previewText, previewColor,
                            false, _digitPercent, _charging, _style, _font)
                        : IconFactory.BuildDevice(px, previewText, previewColor,
                            false, _digitPercent, _charging, _style, _font, _category);
                    _pixels[i] = px;
                }
                catch (Exception)
                {
                    _icons[i] = null;
                    _pixels[i] = px;
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            EnsureIcons();

            int padX = UiScale.Scale(14, _factor);
            int padY = UiScale.Scale(8, _factor);
            int gap = UiScale.Scale(12, _factor);
            int captionGap = UiScale.Scale(4, _factor);
            int slot = UiScale.Scale(48, _factor);
            int stripH = slot + padY * 2;
            int width = Math.Max(1, Width - 1);

            Rectangle strip = new Rectangle(0, 0, width, stripH);
            using (GraphicsPath path = Surface.Rounded(this, strip, UiScale.Scale(8, _factor)))
            {
                using (SolidBrush fill = new SolidBrush(PreviewStrip(_light)))
                {
                    g.FillPath(fill, path);
                }
                using (Pen border = new Pen(_light
                    ? Color.FromArgb(208, 212, 218)
                    : Color.FromArgb(63, 63, 70), 1f))
                {
                    g.DrawPath(border, path);
                }
            }

            Font caption = Theme.PaintFont(Math.Max(7.5f, 8f * _factor), FontStyle.Regular);
            int x = padX;
            for (int i = 0; i < DesignSizes.Length; i++)
            {
                Icon icon = _icons[i];
                int px = icon == null ? UiScale.Scale(DesignSizes[i], _factor) : _pixels[i];
                if (px < 8)
                {
                    px = 8;
                }
                int top = (stripH - px) / 2;
                if (icon != null)
                {
                    g.DrawIconUnstretched(icon, new Rectangle(x, top, px, px));
                }
                string label = DesignSizes[i].ToString(System.Globalization.CultureInfo.InvariantCulture);
                Size labelSize = TextRenderer.MeasureText(label, caption);
                TextRenderer.DrawText(g, label, caption,
                    new Rectangle(x + (px - labelSize.Width) / 2, stripH + captionGap,
                        labelSize.Width + 2, labelSize.Height),
                    Theme.Text, TextFormatFlags.NoPadding);
                x += px + gap;
            }

            // 右侧补一行说明，避免用户以为这是「放大的示意图」。
            string hint = _digitPercent > 0 ? "实际大小" : "不显示数字";
            Size hintSize = TextRenderer.MeasureText(hint, caption);
            int hintX = width - padX - hintSize.Width;
            if (hintX > x)
            {
                TextRenderer.DrawText(g, hint, caption,
                    new Rectangle(hintX, stripH + captionGap,
                        hintSize.Width + 2, hintSize.Height),
                    Theme.Muted, TextFormatFlags.NoPadding);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DropIcons();
            }
            base.Dispose(disposing);
        }
    }
}
