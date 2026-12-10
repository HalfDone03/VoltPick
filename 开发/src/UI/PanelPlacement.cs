using System;
using System.Drawing;

namespace DeviceBattery
{
    internal static class PanelPlacement
    {
        /// <summary>
        /// 把面板内的 Y 坐标换算成卡片序号；落在卡片间隙、内容区上方或列表末尾之后返回 -1。
        /// 卡片绘制、命中测试和右键菜单必须共用这一条规则，避免出现“看得到却点不到”。
        /// </summary>
        public static int CardIndexAt(int y, int contentTop, int scrollOffset, int cardHeight, int cardGap, int count)
        {
            if (count <= 0 || cardHeight <= 0)
            {
                return -1;
            }
            if (y < contentTop)
            {
                return -1;
            }
            int stride = cardHeight + Math.Max(0, cardGap);
            if (stride <= 0)
            {
                return -1;
            }
            int offset = y - contentTop + Math.Max(0, scrollOffset);
            if (offset < 0)
            {
                return -1;
            }
            int index = offset / stride;
            int within = offset % stride;
            if (index < 0 || index >= count || within >= cardHeight)
            {
                return -1;
            }
            return index;
        }

        /// <summary>把面板左上角限制在当前屏幕工作区内，避免记忆位置落到屏幕外。</summary>
        public static Point ClampToWorkArea(Point desired, Size size, Rectangle workArea, int margin)
        {
            if (workArea.Width <= 0 || workArea.Height <= 0)
            {
                return desired;
            }
            if (margin < 0) margin = 0;

            int minX = workArea.Left + margin;
            int minY = workArea.Top + margin;
            int maxX = workArea.Right - Math.Max(1, size.Width) - margin;
            int maxY = workArea.Bottom - Math.Max(1, size.Height) - margin;

            int x = desired.X;
            int y = desired.Y;
            if (maxX < minX) x = minX;
            else x = Math.Max(minX, Math.Min(x, maxX));
            if (maxY < minY) y = minY;
            else y = Math.Max(minY, Math.Min(y, maxY));
            return new Point(x, y);
        }
    }
}
