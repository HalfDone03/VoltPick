using System;

namespace DeviceBattery
{
    /// <summary>单设备挂件的滚轮循环；独立成纯函数便于断言。</summary>
    internal static class TaskbarCycle
    {
        internal static int Next(int index, int count, int direction)
        {
            if (count <= 0) return -1;
            if (direction == 0) return index < 0 || index >= count ? 0 : index;
            if (index < 0 || index >= count) index = 0;
            int next = index + direction;
            while (next < 0) next += count;
            while (next >= count) next -= count;
            return next;
        }
    }
}
