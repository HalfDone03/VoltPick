using System;
using System.Drawing;

namespace DeviceBattery
{
    /// <summary>
    /// 任务栏挂件的底色：直接采样任务栏那一段的真实颜色，做成不透明背景。
    /// <para>
    /// 为什么不用分层窗口：分层窗口按 alpha 做命中测试，透明像素会把鼠标事件
    /// 透传给下面的任务栏，挂件点不到；而且临时改窗口样式弹菜单会把
    /// WS_EX_LAYERED 一起抹掉，画面直接消失。改用不透明底色后，
    /// 命中测试正常、文字还能吃到 GDI 的 ClearType 亚像素抗锯齿。
    /// </para>
    /// <para>
    /// 任务栏背景实测是均匀的（1200x48 区域里前 5 种颜色占绝大多数，极差 1~2），
    /// 所以一块纯色矩形在视觉上看不出边界。
    /// </para>
    /// </summary>
    internal static class TaskbarBackdrop
    {
        private static Color _cached = Color.Empty;
        private static DateTime _cachedAt = DateTime.MinValue;
        private static int _cachedWidth;
        private static int _cachedHeight;
        private static int _cachedLeft;

        /// <summary>缓存有效期：主题切换或任务栏换色后要能跟上。</summary>
        private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(20);

        /// <summary>丢弃缓存，下次重新采样。</summary>
        internal static void Invalidate()
        {
            _cached = Color.Empty;
            _cachedAt = DateTime.MinValue;
        }

        /// <summary>
        /// 取挂件位置对应的任务栏底色。
        /// </summary>
        /// <param name="left">挂件左边界（屏幕坐标）。</param>
        /// <param name="top">挂件上边界。</param>
        /// <param name="width">挂件宽度。</param>
        /// <param name="height">挂件高度。</param>
        /// <param name="light">系统任务栏是否为浅色，采样失败时用来回落。</param>
        internal static Color Sample(int left, int top, int width, int height, bool light)
        {
            if (width <= 0 || height <= 0)
            {
                return Theme.TaskbarPlate(light);
            }
            if (_cached != Color.Empty &&
                _cachedWidth == width && _cachedHeight == height &&
                _cachedLeft == left &&
                (DateTime.Now - _cachedAt) < CacheLifetime)
            {
                return _cached;
            }

            // 关键：必须采样挂件「外面」的任务栏，不能采样挂件自己的矩形。
            // 挂件是不透明窗口，CopyFromScreen 截到的是它自己画的内容；
            // 一旦底色偏了就会自我强化，永远改不回真实任务栏色。
            // 取挂件左侧一段空白任务栏，垂直方向用挂件的高度带。
            int probeWidth = ProbeWidthFor(width);
            int probeLeft = ProbeLeftFor(left, width);
            Color sampled;
            if (TrySample(probeLeft, top, probeWidth, height, out sampled) ||
                TrySample(left, top, width, height, out sampled))
            {
                _cached = sampled;
                _cachedAt = DateTime.Now;
                _cachedWidth = width;
                _cachedHeight = height;
                _cachedLeft = left;
                return sampled;
            }
            return Theme.TaskbarPlate(light);
        }

        /// <summary>采样窗口宽度：跟着挂件宽度走，但限制在 16~48 之间。</summary>
        internal static int ProbeWidthFor(int widgetWidth)
        {
            return Math.Min(Math.Max(16, widgetWidth), 48);
        }

        /// <summary>
        /// 采样窗口左边界：始终在挂件左侧，绝不和挂件自己重叠。
        /// 挂件是不透明窗口，采到自己会让底色自我强化、再也改不回真实值。
        /// </summary>
        internal static int ProbeLeftFor(int widgetLeft, int widgetWidth)
        {
            return widgetLeft - ProbeWidthFor(widgetWidth) - 6;
        }

        /// <summary>
        /// 在挂件将要占据的那块区域里取中位色。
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
