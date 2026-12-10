using System;
using System.Drawing;

namespace DeviceBattery
{
    /// <summary>任务栏挂件使用的品牌色。按参考项目 brands.cpp 的 15 套配色移植。</summary>
    internal enum TaskbarAccent
    {
        None,
        Razer,
        Logitech,
        SteelSeries,
        Corsair,
        HyperX,
        Rog,
        Zowie,
        PlayStation,
        Xbox,
        Galaxy,
        Apple,
        Jabra,
        Jbl,
        CoolerMaster,
        Steam,
    }

    internal static class TaskbarBrand
    {
        private sealed class Style
        {
            public TaskbarAccent Accent;
            public string Name;
            public Color Dark;
            public Color Light;
        }

        // 深色任务栏用原色；浅色任务栏用同色系加深，保证在 #F3F3F3 上看得清。
        private static readonly Style[] Styles = new Style[]
        {
            StyleOf(TaskbarAccent.None, "", 255, 255, 255, 0, 0, 0),
            StyleOf(TaskbarAccent.Razer, "Razer", 68, 214, 44, 22, 140, 20),
            StyleOf(TaskbarAccent.Logitech, "Logitech", 0, 184, 252, 0, 120, 180),
            StyleOf(TaskbarAccent.SteelSeries, "SteelSeries", 255, 82, 0, 204, 65, 0),
            StyleOf(TaskbarAccent.Corsair, "Corsair", 245, 228, 26, 150, 122, 0),
            StyleOf(TaskbarAccent.HyperX, "HyperX", 232, 35, 63, 200, 16, 46),
            StyleOf(TaskbarAccent.Rog, "ROG", 255, 46, 77, 208, 0, 42),
            StyleOf(TaskbarAccent.Zowie, "ZOWIE", 240, 60, 50, 192, 32, 26),
            StyleOf(TaskbarAccent.PlayStation, "PlayStation", 31, 139, 255, 0, 98, 196),
            StyleOf(TaskbarAccent.Xbox, "Xbox", 34, 168, 34, 16, 124, 16),
            StyleOf(TaskbarAccent.Galaxy, "Samsung", 91, 123, 255, 20, 40, 160),
            StyleOf(TaskbarAccent.Apple, "Apple", 199, 199, 204, 110, 110, 115),
            StyleOf(TaskbarAccent.Jabra, "Jabra", 255, 200, 0, 140, 106, 0),
            StyleOf(TaskbarAccent.Jbl, "JBL", 255, 61, 0, 204, 52, 0),
            StyleOf(TaskbarAccent.CoolerMaster, "Cooler Master", 157, 107, 255, 106, 43, 217),
            StyleOf(TaskbarAccent.Steam, "Steam", 26, 159, 255, 11, 111, 191),
        };

        private static Style StyleOf(TaskbarAccent accent, string name,
            int dr, int dg, int db, int lr, int lg, int lb)
        {
            Style style = new Style();
            style.Accent = accent;
            style.Name = name;
            style.Dark = Color.FromArgb(dr, dg, db);
            style.Light = Color.FromArgb(lr, lg, lb);
            return style;
        }

        internal static string NameOf(TaskbarAccent accent)
        {
            for (int i = 0; i < Styles.Length; i++)
            {
                if (Styles[i].Accent == accent) return Styles[i].Name;
            }
            return "";
        }

        internal static Color ColorFor(TaskbarAccent accent, bool light)
        {
            for (int i = 0; i < Styles.Length; i++)
            {
                if (Styles[i].Accent == accent)
                {
                    return light ? Styles[i].Light : Styles[i].Dark;
                }
            }
            return light ? Color.Black : Color.White;
        }

        /// <summary>
        /// 先看我们自己的设备 id 前缀，再看 VID，最后看名称。匹配顺序按参考项目。
        /// </summary>
        internal static TaskbarAccent For(DeviceState device)
        {
            if (device == null) return TaskbarAccent.None;
            string id = device.Id ?? "";
            if (StartsWith(id, "hidpp:")) return TaskbarAccent.Logitech;
            if (StartsWith(id, "razer:") || StartsWith(id, "blackshark:") ||
                StartsWith(id, "barracuda:")) return TaskbarAccent.Razer;
            if (StartsWith(id, "logi:") || StartsWith(id, "g435:")) return TaskbarAccent.Logitech;
            if (StartsWith(id, "steelseries:")) return TaskbarAccent.SteelSeries;
            if (StartsWith(id, "corsair:")) return TaskbarAccent.Corsair;
            if (StartsWith(id, "hyperx:")) return TaskbarAccent.HyperX;
            if (StartsWith(id, "rog:")) return TaskbarAccent.Rog;
            if (StartsWith(id, "zowie:")) return TaskbarAccent.Zowie;
            if (StartsWith(id, "ps:") || StartsWith(id, "inzone:")) return TaskbarAccent.PlayStation;
            if (StartsWith(id, "xbox:") || StartsWith(id, "xinput:")) return TaskbarAccent.Xbox;
            if (StartsWith(id, "galaxybuds:")) return TaskbarAccent.Galaxy;
            if (StartsWith(id, "airpods:")) return TaskbarAccent.Apple;
            if (StartsWith(id, "jabra:")) return TaskbarAccent.Jabra;
            if (StartsWith(id, "jbl:")) return TaskbarAccent.Jbl;
            if (StartsWith(id, "coolermaster:")) return TaskbarAccent.CoolerMaster;
            if (StartsWith(id, "steam:")) return TaskbarAccent.Steam;

            TaskbarAccent byVid = FromVendor(device.VendorId);
            if (byVid != TaskbarAccent.None) return byVid;

            string name = (device.DisplayName ?? "") + " " + (device.Model ?? "");
            TaskbarAccent byName = FromName(name);
            if (byName != TaskbarAccent.None) return byName;
            return TaskbarAccent.None;
        }

        private static TaskbarAccent FromVendor(ushort vid)
        {
            switch (vid)
            {
                case 0x1532: return TaskbarAccent.Razer;
                case 0x046D: return TaskbarAccent.Logitech;
                case 0x1038: return TaskbarAccent.SteelSeries;
                case 0x1B1C: return TaskbarAccent.Corsair;
                case 0x0B05: return TaskbarAccent.Rog;
                case 0x054C: return TaskbarAccent.PlayStation;
                case 0x045E: return TaskbarAccent.Xbox;
                case 0x04E8: return TaskbarAccent.Galaxy;
                case 0x004C:
                case 0x05AC: return TaskbarAccent.Apple;
                case 0x0B0E: return TaskbarAccent.Jabra;
                case 0x28DE: return TaskbarAccent.Steam;
                default: return TaskbarAccent.None;
            }
        }

        private static TaskbarAccent FromName(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (Has(n, "razer") || Has(n, "blackshark") || Has(n, "barracuda")) return TaskbarAccent.Razer;
            if (Has(n, "logitech") || Has(n, "logi ") || Has(n, "g pro") || Has(n, "g435")) return TaskbarAccent.Logitech;
            if (Has(n, "steelseries") || Has(n, "arctis")) return TaskbarAccent.SteelSeries;
            if (Has(n, "corsair") || Has(n, "virtuoso") || Has(n, "hs70") || Has(n, "hs80")) return TaskbarAccent.Corsair;
            if (Has(n, "hyperx") || Has(n, "cloud ii") || Has(n, "cloud alpha") || Has(n, "cloud flight")) return TaskbarAccent.HyperX;
            if (Has(n, "rog ") || Has(n, "asus") || Has(n, "tuf ")) return TaskbarAccent.Rog;
            if (Has(n, "zowie")) return TaskbarAccent.Zowie;
            if (Has(n, "playstation") || Has(n, "dualsense") || Has(n, "dualshock") || Has(n, "sony")) return TaskbarAccent.PlayStation;
            if (Has(n, "xbox")) return TaskbarAccent.Xbox;
            if (Has(n, "galaxy buds") || Has(n, "samsung")) return TaskbarAccent.Galaxy;
            if (Has(n, "airpods") || Has(n, "beats") || Has(n, "apple")) return TaskbarAccent.Apple;
            if (Has(n, "jabra")) return TaskbarAccent.Jabra;
            if (Has(n, "jbl")) return TaskbarAccent.Jbl;
            if (Has(n, "cooler master")) return TaskbarAccent.CoolerMaster;
            if (Has(n, "steam controller")) return TaskbarAccent.Steam;
            return TaskbarAccent.None;
        }

        private static bool StartsWith(string value, string prefix)
        {
            return value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        private static bool Has(string text, string word)
        {
            return text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
