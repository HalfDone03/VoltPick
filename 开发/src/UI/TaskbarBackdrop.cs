using System;
using System.Drawing;

namespace DeviceBattery
{
    /// <summary>
    /// 任务栏挂件的底色：直接采样任务栏紧邻挂件那一段的真实颜色，做成不透明背景。
    /// <para>
    /// 为什么不用分层窗口：分层窗口按 alpha 做命中测试，透明像素会把鼠标事件
    /// 透传给下面的任务栏，挂件点不到；而且临时改窗口样式弹菜单会把
    /// WS_EX_LAYERED 一起抹掉，画面直接消失。改用不透明底色后，
    /// 命中测试正常、文字还能吃到 GDI 的 ClearType 亚像素抗锯齿。
    /// </para>
    /// <para>
    /// 关键：任务栏背景是<b>水平渐变</b>，不是纯色。Win11 任务栏是毛玻璃，
    /// 壁纸是什么色调它就跟着偏什么色（绿壁纸左边就偏绿）。实测同一行上
    /// x=2160 是 (219,224,218) 偏绿、x=2340 是 (240,242,244) 偏蓝，中间差 20 多。
    /// 所以采样点必须紧贴挂件左右边缘，并且左右各采一个、中间画渐变，
    /// 否则挂件会在任务栏上露出一块颜色不同的矩形。
    /// </para>
    /// </summary>
    internal static class TaskbarBackdrop
    {
        private static Color _cachedLeft = Color.Empty;
        private static Color _cachedRight = Color.Empty;
        private static DateTime _cachedAt = DateTime.MinValue;
        private static int _cachedWidth;
        private static int _cachedHeight;
        private static int _cachedLeftX;

        /// <summary>缓存有效期：主题切换或任务栏换色后要能跟上。</summary>
        private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(20);

        /// <summary>丢弃缓存，下次重新采样。</summary>
        internal static void Invalidate()
        {
            _cachedLeft = Color.Empty;
            _cachedRight = Color.Empty;
            _cachedAt = DateTime.MinValue;
        }

        /// <summary>
        /// 取挂件位置对应的任务栏底色（左右两端）。
        /// </summary>
        /// <param name="left">挂件左边界（屏幕坐标）。</param>
        /// <param name="top">挂件上边界。</param>
        /// <param name="width">挂件宽度。</param>
        /// <param name="height">挂件高度。</param>
        /// <param name="light">系统任务栏是否为浅色，采样失败时用来回落。</param>
        /// <param name="leftColor">挂件左端的底色。</param>
        /// <param name="rightColor">挂件右端的底色。</param>
        internal static void SampleSpan(int left, int top, int width, int height, bool light,
            out Color leftColor, out Color rightColor)
        {
            Color fallback = Theme.TaskbarPlate(light);
            if (width <= 0 || height <= 0)
            {
                leftColor = fallback;
                rightColor = fallback;
                return;
            }
            if (_cachedLeft != Color.Empty && CacheMatchesPosition(left, width, height) &&
                (DateTime.Now - _cachedAt) < CacheLifetime)
            {
                leftColor = _cachedLeft;
                rightColor = _cachedRight;
                return;
            }

            // 紧贴挂件左右两侧各采一条窄带：越靠近挂件，渐变误差越小。
            // 左边那 4px 空隙是挂件自身的描边留白，跳过它更干净。
            int band = ProbeWidthFor(width);
            Color sampleLeft;
            Color sampleRight;
            bool hasLeft = TrySample(ProbeLeftFor(left, width), top, band, height, out sampleLeft);
            bool hasRight = TrySample(ProbeRightFor(left, width), top, band, height, out sampleRight);

            if (!hasLeft && !hasRight)
            {
                leftColor = fallback;
                rightColor = fallback;
                return;
            }
            if (!hasLeft) sampleLeft = sampleRight;
            if (!hasRight) sampleRight = sampleLeft;

            _cachedLeft = sampleLeft;
            _cachedRight = sampleRight;
            _cachedAt = DateTime.Now;
            _cachedWidth = width;
            _cachedHeight = height;
            _cachedLeftX = left;
            leftColor = sampleLeft;
            rightColor = sampleRight;
        }

        /// <summary>
        /// 底色缓存是否命中当前挂件位置/尺寸。缓存必须把位置和尺寸都算进判据，
        /// 否则挂件挪到任务栏另一侧时还会沿用旧位置的颜色，色块对不上。
        /// </summary>
        internal static bool CacheMatchesPosition(int left, int width, int height)
        {
            return _cachedWidth == width && _cachedHeight == height && _cachedLeftX == left;
        }

        /// <summary>兼容旧调用：取一个代表色（左右两端的中位）。</summary>
        internal static Color Sample(int left, int top, int width, int height, bool light)
        {
            Color a;
            Color b;
            SampleSpan(left, top, width, height, light, out a, out b);
            return Color.FromArgb((a.R + b.R) / 2, (a.G + b.G) / 2, (a.B + b.B) / 2);
        }

        /// <summary>
        /// 采样带宽度：跟着挂件宽度走，但限制在 8~24 之间。
        /// 带子越窄，采到的颜色越贴近挂件边缘那一列，渐变误差越小。
        /// </summary>
        internal static int ProbeWidthFor(int widgetWidth)
        {
            return Math.Min(Math.Max(8, widgetWidth), 24);
        }

        /// <summary>左侧采样带起点：紧贴挂件左边（留 3px 避开自身描边）。</summary>
        internal static int ProbeLeftFor(int widgetLeft, int widgetWidth)
        {
            return widgetLeft - ProbeWidthFor(widgetWidth) - 1;
        }

        /// <summary>右侧采样带起点：紧贴挂件右边（留 3px 避开自身描边）。</summary>
        internal static int ProbeRightFor(int widgetLeft, int widgetWidth)
        {
            return widgetLeft + widgetWidth + 1;
        }

        /// <summary>
        /// 在指定区域取中位色。
        /// 用中位而不是平均：万一采样点落到图标或文字上，中位色不会被拉偏。
        /// </summary>
        private static bool TrySample(int left, int top, int width, int height, out Color color)
        {
            color = Color.Empty;
            try
            {
                // 只取一条水平带：避开上下边缘的描边和阴影。
                int bandTop = top + Math.Max(1, height / 4);
                int bandHeight = Math.Max(1, height / 2);
                using (Bitmap bitmap = new Bitmap(width, bandHeight))
                {
                    using (Graphics graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.CopyFromScreen(left, bandTop, 0, 0,
                            new Size(width, bandHeight), CopyPixelOperation.SourceCopy);
                    }
                    int[] reds = new int[width * bandHeight];
                    int[] greens = new int[width * bandHeight];
                    int[] blues = new int[width * bandHeight];
                    int count = 0;
                    for (int y = 0; y < bandHeight; y++)
                    {
                        for (int x = 0; x < width; x++)
                        {
                            Color pixel = bitmap.GetPixel(x, y);
                            reds[count] = pixel.R;
                            greens[count] = pixel.G;
                            blues[count] = pixel.B;
                            count++;
                        }
                    }
                    if (count == 0)
                    {
                        return false;
                    }
                    Array.Sort(reds, 0, count);
                    Array.Sort(greens, 0, count);
                    Array.Sort(blues, 0, count);
                    int mid = count / 2;
                    color = Color.FromArgb(reds[mid], greens[mid], blues[mid]);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Log.Warn("任务栏底色采样失败，回落到主题色：" + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// 判断两个颜色是否足够接近（用于决定是否需要重画）。
        /// </summary>
        internal static bool IsClose(Color a, Color b, int tolerance)
        {
            return Math.Abs(a.R - b.R) <= tolerance &&
                   Math.Abs(a.G - b.G) <= tolerance &&
                   Math.Abs(a.B - b.B) <= tolerance;
        }
    }
}
