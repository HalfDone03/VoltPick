using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace DeviceBattery
{
    /// <summary>
    /// 电量历史的 CSV 导出。纯格式化，不弹窗、不读写文件，便于测试；
    /// 文件写入和选择路径由历史页负责（用 UTF-8 BOM，Excel 直接打开中文不乱码）。
    /// </summary>
    internal static class BatteryHistoryExport
    {
        public const string Header = "time,percent,charging";

        /// <summary>按时间升序导出 [from, to] 内的采样；rows 是实际写出的行数。</summary>
        public static string BuildCsv(BatteryHistorySeries series, DateTime from, DateTime to, out int rows)
        {
            rows = 0;
            StringBuilder text = new StringBuilder(4096);
            text.AppendLine(Header);
            if (series == null || series.Samples == null || series.Samples.Count == 0)
            {
                return text.ToString();
            }

            long start = BatteryHistory.ToUnixSeconds(from);
            long end = BatteryHistory.ToUnixSeconds(to);
            for (int i = 0; i < series.Samples.Count; i++)
            {
                BatteryHistorySample sample = series.Samples[i];
                if (sample == null || sample.Time < start || sample.Time > end)
                {
                    continue;
                }
                text.Append(BatteryHistory.FromUnixSeconds(sample.Time)
                        .ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
                    .Append(',')
                    .Append(sample.Percent.ToString(CultureInfo.InvariantCulture))
                    .Append(',')
                    .AppendLine(ChargingText(sample.Charging));
                rows++;
            }
            return text.ToString();
        }

        /// <summary>历史采样里 1=充电、0=放电、其它=未知；写出可读文本，方便直接用表格筛选。</summary>
        public static string ChargingText(int charging)
        {
            if (charging == 1)
            {
                return "charging";
            }
            if (charging == 0)
            {
                return "discharging";
            }
            return "unknown";
        }

        /// <summary>去掉 Windows 文件名非法字符，空名称回退 device，最长 40 字符。</summary>
        public static string SanitizeFileName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return "device";
            }
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder safe = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length && safe.Length < 40; i++)
            {
                char c = name[i];
                bool bad = false;
                for (int j = 0; j < invalid.Length; j++)
                {
                    if (c == invalid[j])
                    {
                        bad = true;
                        break;
                    }
                }
                if (bad || c == '\r' || c == '\n' || c == '\t')
                {
                    safe.Append('_');
                }
                else
                {
                    safe.Append(c);
                }
            }
            string result = safe.ToString().Trim();
            return result.Length == 0 ? "device" : result;
        }

        public static string SuggestFileName(string deviceName, DateTime now)
        {
            return "VoltPick-" + SanitizeFileName(deviceName) + "-" +
                   now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".csv";
        }
    }
}
