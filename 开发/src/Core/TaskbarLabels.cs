using System;
using System.Collections.Generic;
using System.Text;

namespace DeviceBattery
{
    /// <summary>
    /// 同类设备短标签：两只鼠标/两个手柄时在图标角上标最多 3 个字符，
    /// 让挂件切换时能分清是哪一台。逻辑照参考项目 labels.cpp 的 ShortLabels 移植。
    /// </summary>
    internal static class TaskbarLabels
    {
        private static readonly string[] SkipWords = new string[]
        {
            "logitech", "logi", "razer", "steelseries", "corsair", "hyperx", "glorious",
            "keychron", "microsoft", "sony", "asus", "lamzu", "pulsar", "zowie", "rapoo",
            "wireless", "gaming", "mouse", "headset", "headphones", "keyboard", "controller",
            "gamepad", "receiver", "bluetooth", "usb",
        };

        internal static List<string> Short(List<DeviceState> devices, int maxChars)
        {
            List<string> result = new List<string>();
            if (devices == null)
            {
                return result;
            }
            for (int i = 0; i < devices.Count; i++)
            {
                result.Add("");
            }
            Dictionary<DeviceCategory, List<int>> groups = new Dictionary<DeviceCategory, List<int>>();
            for (int i = 0; i < devices.Count; i++)
            {
                DeviceCategory category = devices[i] == null ? DeviceCategory.Unknown : devices[i].Category;
                List<int> group;
                if (!groups.TryGetValue(category, out group))
                {
                    group = new List<int>();
                    groups[category] = group;
                }
                group.Add(i);
            }

            foreach (KeyValuePair<DeviceCategory, List<int>> pair in groups)
            {
                List<int> indexes = pair.Value;
                if (indexes.Count < 2)
                {
                    continue;
                }
                List<List<string>> words = new List<List<string>>();
                int most = 1;
                for (int i = 0; i < indexes.Count; i++)
                {
                    List<string> list = Words(NameOf(devices[indexes[i]]));
                    words.Add(list);
                    most = Math.Max(most, list.Count);
                }

                List<string> chosen = null;
                for (int k = 1; k <= most && chosen == null; k++)
                {
                    List<string> candidates = new List<string>();
                    for (int i = 0; i < words.Count; i++)
                    {
                        candidates.Add(Clip(FirstWords(words[i], k), maxChars));
                    }
                    if (AllDistinct(candidates))
                    {
                        chosen = candidates;
                    }
                }
                if (chosen == null)
                {
                    List<string> numbers = new List<string>();
                    for (int i = 0; i < words.Count; i++)
                    {
                        string last = words[i].Count == 0 ? "" : words[i][words[i].Count - 1];
                        numbers.Add(IsNumber(last) ? Clip(last, maxChars) : "");
                    }
                    if (AllDistinct(numbers))
                    {
                        chosen = numbers;
                    }
                    else
                    {
                        chosen = new List<string>();
                        for (int i = 0; i < indexes.Count; i++)
                        {
                            chosen.Add((i + 1).ToString());
                        }
                    }
                }
                for (int i = 0; i < indexes.Count; i++)
                {
                    result[indexes[i]] = chosen[i];
                }
            }
            return result;
        }

        private static string NameOf(DeviceState device)
        {
            if (device == null) return "";
            return string.IsNullOrEmpty(device.DisplayName) ? device.CategoryText : device.DisplayName;
        }

        private static List<string> Words(string name)
        {
            List<string> all = new List<string>();
            List<string> kept = new List<string>();
            if (string.IsNullOrEmpty(name))
            {
                return all;
            }
            string[] parts = name.Split(new char[] { ' ', '\t', '\r', '\n' },
                StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                all.Add(parts[i]);
                if (!Skipped(parts[i]))
                {
                    kept.Add(parts[i]);
                }
            }
            return kept.Count == 0 ? all : kept;
        }

        private static bool Skipped(string word)
        {
            for (int i = 0; i < SkipWords.Length; i++)
            {
                if (string.Equals(word, SkipWords[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string Clip(string text, int maxChars)
        {
            if (maxChars < 1) maxChars = 1;
            if (text.Length > maxChars) text = text.Substring(0, maxChars);
            return text.Trim();
        }

        private static string FirstWords(List<string> words, int count)
        {
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < count && i < words.Count; i++)
            {
                if (i > 0) text.Append(' ');
                text.Append(words[i]);
            }
            return text.ToString();
        }

        private static bool AllDistinct(List<string> values)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < values.Count; i++)
            {
                if (string.IsNullOrEmpty(values[i]) || !seen.Add(values[i]))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool IsNumber(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] < '0' || text[i] > '9') return false;
            }
            return true;
        }
    }
}
