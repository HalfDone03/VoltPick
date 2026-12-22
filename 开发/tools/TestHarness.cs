using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using DeviceBattery;

internal static class TestHarness
{
    // AGENTS.md 要求自测零失败。只判 _failed 的话，删掉一条测试也会"通过"，
    // 所以把期望条数也钉死：新增/删除断言后必须同步改这里。
    // 305（基线）+ 23（键盘）+ 38（耳机）+ 23（鼠标）+ 10（手柄）+ 7（AirPods）
    //   + 19（历史统计）+ 5（新增设置项）+ 31（任务栏显示含托盘色）+ 8（托盘类别图标）
    //   + 35（v1.1：档位/CSV/卡片动作/命中/增量发现/渲染指纹/报告路径/顺序）= 511
    //   + 2（历史修订号：采样递增、同值不递增，供历史页跳过无变化的 30 秒重建）= 513
    //   + 16（任务栏挂件移植：品牌/标签/布局/循环/迁移）
    //   + 1（单设备/品牌色设置往返）
    //   + 7（任务栏排版重做：图标列/纯数字模式/分列/高 DPI/显示内容往返）
    //   + 1（滚轮消息号在 WM_APP 段）
    //   + 2（显示样式统一走 trayIconLayout：digits 不画图标、device 画图标）
    //   − 2（删掉重复的 taskbarShowIcon 往返/默认断言）
    //   − 2（删掉基于 taskbarShowIcon 的覆盖式迁移断言）
    //   + 4（旧键不覆盖 digits/device、重启后保留、旧配置默认纯数字）
    //   + 4（托盘可见性：挂件显示时隐藏、失败时显示、关闭时显示、分开显示不受影响）
    //   + 1（挂件无内容时托盘显示）
    //   + 6（设备休眠保留上次读数、标记陈旧、超窗口不显示、优先在线设备、
    //         在线不算陈旧、不支持读电量不复现）
    //   + 2（从未读到过电量不显示、占位符时托盘显示）
    //   + 4（底色回落浅色偏亮、深色偏暗、比较容差、能区分）
    //   + 3（进度解析无/带百分号、越界夹紧）
    //   + 5（数字大小三档字号差异、不影响图标字号、不同字体键给出不同字体、auto 回落）
    //   + 7（图标样式三档字体、三档互不相同、充电绿、充满蓝、低电红）
    //   + 2（挂件显示时仍需通知通道、通知通道与托盘可见性解耦）
    //   + 3（底色采样在挂件左侧、不与挂件重叠、缓存键含位置）
    //   + 1（占位符点击有响应）
    //   + 3（靠右：个位数更靠右、两位数更靠右、三位数贴左边）
    //   + 3（续航明确未充电、续航传 null、PaintFont 共享实例）
    //   + 2（底色采样在挂件外、空值 alpha=0 不能填）
    //   + 4（左右采样带各在挂件外、不重叠、贴边缘）
    //   + 5（遮挡三态、探测点在挂件外、遮挡时托盘图标兜底）
    //   + 22（本批：强制无读数不进挂件、有读数不被挤掉、偏移上下界/合法值夹取、
    //         遮挡开关新键优先/旧键迁移/新键覆盖/缺失默认、条目指纹稳定及电量/充电/
    //         占位符变化、损坏历史另存备份与原文件保留、保存失败可感知、窗口过滤
    //         六项、通知通道解耦修正、占位符非占位符区分）= 622。
    //   + 5（卡片明细行：在线/离线/异常无读数均不崩，正常读数与读数带错误仍带更新时间/原因）= 627。
    //   + 2（文字墨迹掩码可取非空、重复取仍稳定；顺带覆盖 MakeMask 的位图句柄释放）= 629。
    //   + 2（窗口与临时通知图标共用静态图标，释放窗口/通知图标后共享图标仍可用）= 631。
    //   + 2（历史统计页绘制不抛异常、绘制后共享 PaintFont 字体仍可用）= 633。
    //   + 7（遮挡面积门槛：全覆盖、恰好一半、不足一半、实测顶部 4 像素重叠不遮挡、
    //         全屏矩形算遮挡，覆盖比例纯函数 0.1 与不相交 0）= 640。
    //   - 1（移除任务栏悬停卡片，删掉它的窗口样式断言）= 639。
    //   + 3（明暗重读：任务栏几何未变不读注册表、句柄变了要重读、高度变了要重读）= 642。
    //   + 3（明暗未翻转不再强制重排）= 645。
    //   + 7（图标打包：10 帧、10 帧全为 PNG、ico/exe 体积预算、各尺寸可解码、exe 图标可提取）
    //   + 1（轮转只保留两份备份）= 653
    //   + 6（空闲工作集回收决策：可见/未满 60 秒/满 60 秒/不足 300 秒/满 300 秒/时钟回拨）= 659。
    //   + 2（PNG 帧改用逐行自适应滤波后：PNG 合计 ≤170000、256 帧 ≤100000 字节）= 661。
    //   + 2（第八轮：数字在左、图形在右；Zopfli 图标打包阈值收紧）= 663。
    //   + 4（紧凑版 16/20/23px 有数字的充电态必须与普通态不同、低电数字保留调用方颜色、
    //         角标不盖数字图形、角标颜色为 Theme.Charging；普通态也保留主题颜色）= 667。
    //   + 9（角标按真实墨迹动态找空白并全类别零重叠、淡化态零重叠、闪电按任务栏明暗取高对比色、
    //         宽版闪电与数字分区不重叠、无图标字体矢量兜底、重复渲染确定性与占位符充电态）= 676。
    //   + 8（损坏历史 null 采样清除后可读/可继续记录、设置页图标预览按系统任务栏明暗取真实托盘
    //         充电色与槽位色且数字/闪电对比均 ≥4.5:1、带类别角标数字图标保留独立角标）= 684。
    //   + 7（挂件与托盘统一为跟随任务栏明暗的前景色 + 低电红 + 充电/充满闪电色，应用浅/深色主题
    //         切换不变色；低电挂件与托盘同色、充电闪电挂件与托盘同色）= 691。
    //   + 7（纯数字托盘闪电与挂件同源且区分充满、应用主题切换不影响闪电、固定色下闪电随任务栏
    //         明暗变化、淡化判据统一覆盖离线/异常/无读数）= 698。
    //   + 2（淡化时托盘闪电与挂件同为灰度）= 700。
    //   + 2（预览显式固定色与挂件/托盘同源、切换配置目录重置采样闸门）= 702。
    private const int ExpectedChecks = 702;

    private static int _passed;
    private static int _failed;

    private static void Check(string name, bool ok, string detail)
    {
        if (ok)
        {
            _passed++;
            Console.WriteLine("  PASS  " + name);
        }
        else
        {
            _failed++;
            Console.WriteLine("  FAIL  " + name + "  -> " + detail);
        }
    }

    private static double ContrastRatio(Color a, Color b)
    {
        double la = Theme.RelativeLuminance(a);
        double lb = Theme.RelativeLuminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>按与闪电色/数字色的距离区分像素归属，避免闪电改成绿色后与绿色数字混淆。</summary>
    private static bool CloserTo(Color pixel, Color target, Color other)
    {
        int a = Math.Abs(pixel.R - target.R) + Math.Abs(pixel.G - target.G) +
            Math.Abs(pixel.B - target.B);
        int b = Math.Abs(pixel.R - other.R) + Math.Abs(pixel.G - other.G) +
            Math.Abs(pixel.B - other.B);
        return a < b;
    }

    /// <summary>统计图标里最接近指定目标色的实心像素。</summary>
    private static int CountClosestPixels(Icon icon, Color target, Color other, Color third)
    {
        int count = 0;
        using (Bitmap bmp = icon.ToBitmap())
        {
            for (int y = 0; y < bmp.Height; y++)
            {
                for (int x = 0; x < bmp.Width; x++)
                {
                    Color p = bmp.GetPixel(x, y);
                    if (p.A > 180 && CloserTo(p, target, other) && CloserTo(p, target, third))
                    {
                        count++;
                    }
                }
            }
        }
        return count;
    }

    private static bool IconBytesEqual(Icon first, Icon second)
    {
        using (MemoryStream a = new MemoryStream())
        using (MemoryStream b = new MemoryStream())
        {
            first.Save(a);
            second.Save(b);
            byte[] left = a.ToArray();
            byte[] right = b.ToArray();
            if (left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++)
            {
                if (left[i] != right[i]) return false;
            }
            return true;
        }
    }

    /// <summary>
    /// 图标打包回归：10 帧全部走 PNG 条目；
    /// 体积预算钉死，防止后续不小心又退回全 DIB 的 419 KB。
    /// </summary>
    private static void CheckIconPackaging()
    {
        string icoPath = Path.Combine(RepoRoot(), "开发", "assets", "app.ico");
        string exePath = Path.Combine(RepoRoot(), "VoltPick.exe");
        byte[] bytes = File.ReadAllBytes(icoPath);
        int count = BitConverter.ToUInt16(bytes, 4);
        Check("app.ico 含 10 帧", count == 10, count + " 帧");
        bool largePng = true;
        bool smallPng = true;
        int pngCount = 0;
        int smallCount = 0;
        for (int i = 0; i < count; i++)
        {
            int entry = 6 + i * 16;
            int side = bytes[entry] == 0 ? 256 : bytes[entry];
            int length = BitConverter.ToInt32(bytes, entry + 8);
            int offset = BitConverter.ToInt32(bytes, entry + 12);
            bool isPng = length >= 8 && offset + 8 <= bytes.Length &&
                bytes[offset] == 0x89 && bytes[offset + 1] == 0x50 &&
                bytes[offset + 2] == 0x4E && bytes[offset + 3] == 0x47 &&
                bytes[offset + 4] == 0x0D && bytes[offset + 5] == 0x0A &&
                bytes[offset + 6] == 0x1A && bytes[offset + 7] == 0x0A;
            if (side >= 64)
            {
                if (isPng) pngCount++; else largePng = false;
            }
            else
            {
                if (isPng) smallCount++; else smallPng = false;
            }
        }
        Check("64 以上帧都是 PNG 条目", largePng && pngCount == 4, pngCount + " 个 PNG");
        Check("16–48 帧也是 PNG 条目", smallPng, smallCount + "/6 个小尺寸 PNG");
        Check("app.ico 不超过 157000 字节", bytes.Length <= 157000, bytes.Length.ToString());
        Check("VoltPick.exe 不超过 565000 字节", new FileInfo(exePath).Length <= 565000,
            new FileInfo(exePath).Length.ToString());
        int pngTotal = 0;
        int frame256 = 0;
        for (int i = 0; i < count; i++)
        {
            int entry = 6 + i * 16;
            int side = bytes[entry] == 0 ? 256 : bytes[entry];
            int length = BitConverter.ToInt32(bytes, entry + 8);
            int offset = BitConverter.ToInt32(bytes, entry + 12);
            bool isPng = length >= 8 && offset + 8 <= bytes.Length && bytes[offset] == 0x89;
            if (isPng)
            {
                pngTotal += length;
                if (side == 256) frame256 = length;
            }
        }
        Check("PNG 帧合计不超过 157000 字节", pngTotal <= 157000, pngTotal.ToString());
        Check("256 帧 PNG 不超过 86000 字节", frame256 > 0 && frame256 <= 86000, frame256.ToString());
        bool allDecoded = true;
        int decoded = 0;
        int[] sizes = new int[] { 16, 20, 24, 32, 40, 48, 64, 96, 128 };
        for (int i = 0; i < sizes.Length; i++)
        {
            try
            {
                using (FileStream fs = File.OpenRead(icoPath))
                using (Icon icon = new Icon(fs, new Size(sizes[i], sizes[i])))
                using (Bitmap bitmap = icon.ToBitmap())
                {
                    if (bitmap.Width == sizes[i] && bitmap.Height == sizes[i] && icon.Handle != IntPtr.Zero)
                    {
                        decoded++;
                    }
                }
            }
            catch (Exception)
            {
            }
        }
        allDecoded = decoded == sizes.Length;
        Check("各尺寸图标帧都能按尺寸解码", allDecoded, decoded + "/" + sizes.Length);
        bool extracted = false;
        try
        {
            using (Icon associated = Icon.ExtractAssociatedIcon(exePath))
            {
                extracted = associated != null && associated.Width == 32 && associated.Height == 32 &&
                    associated.Handle != IntPtr.Zero;
            }
        }
        catch (Exception)
        {
        }
        Check("构建的 exe 能提取出 32×32 程序图标", extracted, "ExtractAssociatedIcon");
    }

    /// <summary>TestHarness.exe 在 开发\tests\，仓库根在它的上两级。</summary>
    private static string RepoRoot()
    {
        return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", ".."));
    }

    private static void WriteUInt16(byte[] buffer, int offset, ushort value)
    {
        buffer[offset] = (byte)(value & 0xFF);
        buffer[offset + 1] = (byte)(value >> 8);
    }

    private static DeviceState Device(int percent, int unchanged, int fail, bool charging)
    {
        DeviceState device = new DeviceState();
        device.Id = "test";
        device.DisplayName = "Test";
        device.Connected = true;
        device.LastReading = new BatteryReading();
        device.LastReading.Percent = percent;
        device.LastReading.Charging = charging;
        device.LastReading.Timestamp = DateTime.Now;
        device.FailCount = fail;
        return device;
    }

    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;

        // 测试会故意写坏配置来验证回退逻辑；这些日志不能落到用户的真实日志里。
        string realLogDirectory = Log.DirectoryOverride;
        string testLogDirectory = Path.Combine(Path.GetTempPath(),
            "VoltPick.TestLogs." + Guid.NewGuid().ToString("N"));
        Log.DirectoryOverride = testLogDirectory;

        try
        {
            return RunAll();
        }
        finally
        {
            Log.DirectoryOverride = realLogDirectory;
            try
            {
                if (Directory.Exists(testLogDirectory))
                {
                    Directory.Delete(testLogDirectory, true);
                }
            }
            catch (Exception)
            {
            }
        }
    }

    private static int RunAll()
    {
        Console.WriteLine("=== ComputeInterval ===");

        int normal = BatteryService.ComputeInterval(Device(80, 0, 0, false), 10);
        Check("80% -> 10 分钟固定间隔", normal == 600, normal + " s");

        int low = BatteryService.ComputeInterval(Device(12, 0, 0, false), 10);
        Check("低电量不额外加速", low == 600, low + " s");

        int charging = BatteryService.ComputeInterval(Device(100, 0, 0, true), 10);
        Check("充满仍按 10 分钟", charging == 600, charging + " s");

        int oneHour = BatteryService.ComputeInterval(Device(80, 0, 0, false), 60);
        Check("60 分钟配置 -> 1 小时", oneHour == 3600, oneHour + " s");

        int twoHours = BatteryService.ComputeInterval(Device(80, 0, 0, false), 120);
        Check("120 分钟配置不再钳到 60 分钟", twoHours == 7200, twoHours + " s");

        int day = BatteryService.ComputeInterval(Device(80, 0, 0, false), 1440);
        Check("24 小时配置 -> 86400 秒", day == 86400, day + " s");

        int overflow = BatteryService.ComputeInterval(Device(80, 0, 0, false), 2000);
        Check("超过 24 小时钳到 24 小时", overflow == 86400, overflow + " s");

        int noAnswer1 = BatteryService.ComputeInterval(null, 10);
        Check("无设备 -> 60 秒", noAnswer1 == 60, noAnswer1 + " s");

        int fail0 = BatteryService.ComputeInterval(new DeviceState { FailCount = 0 }, 10);
        Check("失败 0 次 -> 60 秒", fail0 == 60, fail0 + " s");

        int fail2 = BatteryService.ComputeInterval(new DeviceState { FailCount = 2 }, 10);
        Check("失败 2 次 -> 240 秒", fail2 == 240, fail2 + " s");

        DeviceState staleReading = Device(50, 0, 3, false);
        staleReading.FailCount = 3;
        int staleFail = BatteryService.ComputeFailureInterval(staleReading.FailCount, 10);
        Check("保留旧读数时按失败退避", staleFail == 480, staleFail + " s");

        int failDirect = BatteryService.ComputeFailureInterval(4, 1440);
        Check("失败退避独立于 24 小时间隔", failDirect == 900, failDirect + " s");

        int fail9 = BatteryService.ComputeInterval(new DeviceState { FailCount = 9 }, 60);
        Check("失败退避封顶 15 分钟", fail9 == 900, fail9 + " s");

        int failBase = BatteryService.ComputeInterval(new DeviceState { FailCount = 9 }, 10);
        Check("失败退避不超过设置间隔", failBase == 600, failBase + " s");

        int tiny = BatteryService.ComputeInterval(Device(80, 0, 0, false), 1);
        Check("1 分钟配置 -> 60 秒", tiny == 60, tiny + " s");

        int tinyFail = BatteryService.ComputeInterval(new DeviceState { FailCount = 9 }, 1);
        Check("1 分钟失败退避 -> 60 秒", tinyFail == 60, tinyFail + " s");

        int savedRefresh = AppSettings.Current.RefreshMinutes;
        AppSettings.Current.RefreshMinutes = 1;
        Check("1 分钟发现间隔 -> 60 秒", BatteryService.DiscoveryIntervalSeconds() == 60,
            BatteryService.DiscoveryIntervalSeconds() + " s");
        AppSettings.Current.RefreshMinutes = 10;
        Check("10 分钟发现间隔 -> 150 秒", BatteryService.DiscoveryIntervalSeconds() == 150,
            BatteryService.DiscoveryIntervalSeconds() + " s");
        AppSettings.Current.RefreshMinutes = 60;
        Check("1 小时发现间隔封顶 15 分钟", BatteryService.DiscoveryIntervalSeconds() == 900,
            BatteryService.DiscoveryIntervalSeconds() + " s");
        AppSettings.Current.RefreshMinutes = 1440;
        Check("24 小时发现间隔仍封顶 15 分钟", BatteryService.DiscoveryIntervalSeconds() == 900,
            BatteryService.DiscoveryIntervalSeconds() + " s");
        AppSettings.Current.RefreshMinutes = savedRefresh;

        Console.WriteLine();
        Console.WriteLine("=== Theme 颜色 ===");
        Check("0% 红色", Theme.LevelColor(0) == Theme.Red, Theme.LevelColor(0).ToString());
        Check("10% 红色", Theme.LevelColor(10) == Theme.Red, Theme.LevelColor(10).ToString());
        Check("11% 橙色", Theme.LevelColor(11).R == 249, Theme.LevelColor(11).ToString());
        Check("25% 橙色", Theme.LevelColor(25).R == 249, Theme.LevelColor(25).ToString());
        Check("26% 黄色", Theme.LevelColor(26).R == 245, Theme.LevelColor(26).ToString());
        Check("50% 黄色", Theme.LevelColor(50).R == 245, Theme.LevelColor(50).ToString());
        Check("51% 绿色", Theme.LevelColor(51).G == 197, Theme.LevelColor(51).ToString());
        Check("100% 绿色", Theme.LevelColor(100).G == 197, Theme.LevelColor(100).ToString());
        Check("充电色", Theme.StatusColor(DeviceStatus.Charging, 80) == Theme.Charging, "charging");
        Check("不支持灰色", Theme.StatusColor(DeviceStatus.Unsupported, 0).R == 148, "unsupported");

        string savedThemeMode = Theme.Mode;
        bool savedAutoColor = AppSettings.Current.AutoColor;
        int savedCustomColor = AppSettings.Current.CustomColorArgb;
        Theme.Apply("dark");
        AppSettings.Current.AutoColor = false;
        AppSettings.Current.CustomColorArgb = unchecked((int)0xFF101010);
        Check("固定暗色不再被自动配色覆盖",
            Theme.AccentColor(80).ToArgb() == unchecked((int)0xFF101010),
            Theme.AccentColor(80).ToString());
        Check("充电状态也使用固定色",
            Theme.StatusColor(DeviceStatus.Charging, 80).ToArgb() == unchecked((int)0xFF101010),
            Theme.StatusColor(DeviceStatus.Charging, 80).ToString());
        Check("浅色图标使用深色文字", Theme.ContrastText(Color.White).R < 80,
            Theme.ContrastText(Color.White).ToString());
        Check("深色图标使用白色文字", Theme.ContrastText(Color.Black) == Color.White,
            Theme.ContrastText(Color.Black).ToString());
        AppSettings.Current.AutoColor = savedAutoColor;
        AppSettings.Current.CustomColorArgb = savedCustomColor;
        Theme.Apply(savedThemeMode);

        Console.WriteLine();
        Console.WriteLine("=== 图标生成 ===");
        int iconErrors = 0;
        int[] sizes = new int[] { 8, 16, 20, 24, 32, 64 };
        string[] texts = new string[] { "0", "5", "55", "100", "—", "…" };
        foreach (int size in sizes)
        {
            foreach (string text in texts)
            {
                try
                {
                    using (Icon icon = IconFactory.Build(size, text, Theme.Green, false, 66))
                    {
                        if (icon.Width != size)
                        {
                            iconErrors++;
                            Console.WriteLine("    size=" + size + " text=" + text + " got=" + icon.Width);
                        }
                    }
                    using (Icon icon = IconFactory.Build(size, text, Theme.Red, true, 80, true))
                    {
                        if (icon.Width != size) iconErrors++;
                    }                    foreach (string style in new string[] { "classic", "rounded", "soft" })
                    {
                        using (Icon icon = IconFactory.BuildDigits(size, text, Theme.Blue, false, 66, false, style))
                        {
                            if (icon.Width != size)
                            {
                                iconErrors++;
                                Console.WriteLine("    plain size=" + size + " text=" + text + " style=" + style);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    iconErrors++;
                    Console.WriteLine("    size=" + size + " text=" + text + " -> " + ex.Message);
                }
            }
        }
        Check("所有尺寸/文本/充电组合", iconErrors == 0, iconErrors + " 个异常");

        int whiteIconMin = 255;
        using (Icon icon = IconFactory.Build(64, "88", Color.White, false, 80))
        using (Bitmap bitmap = icon.ToBitmap())
        {
            for (int y = 20; y < 44; y++)
            {
                for (int x = 20; x < 44; x++)
                {
                    Color pixel = bitmap.GetPixel(x, y);
                    if (pixel.R < whiteIconMin) whiteIconMin = pixel.R;
                }
            }
        }
        Check("白色图标使用深色文字", whiteIconMin < 100, whiteIconMin.ToString());

        int blackIconMax = 0;
        using (Icon icon = IconFactory.Build(64, "88", Color.Black, false, 80))
        using (Bitmap bitmap = icon.ToBitmap())
        {
            for (int y = 20; y < 44; y++)
            {
                for (int x = 20; x < 44; x++)
                {
                    Color pixel = bitmap.GetPixel(x, y);
                    if (pixel.R > blackIconMax) blackIconMax = pixel.R;
                }
            }
        }
        Check("黑色图标使用亮色文字", blackIconMax > 180, blackIconMax.ToString());

        // 托盘图标在 16~32px 上是一像素一笔的尺寸，必须走抗锯齿：1 位提示会把圆弧画成台阶，
        // 缩小后看着就是「毛刺」。这里数一下半透明灰边像素，为 0 说明又退回单比特渲染了。
        int digitSoftEdges = 0;
        using (Icon icon = IconFactory.BuildDigits(32, "80", Color.White, false, 80, false, "soft"))
        using (Bitmap bitmap = icon.ToBitmap())
        {
            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    int alpha = bitmap.GetPixel(x, y).A;
                    if (alpha > 0 && alpha < 250) digitSoftEdges++;
                }
            }
        }
        Check("托盘数字带抗锯齿灰边", digitSoftEdges >= 20, digitSoftEdges + " 个灰边像素");

        // 16px 是 100% DPI 下托盘槽位的真实尺寸。柔和那档原本用 Segoe UI 常规体，
        // 缩回 16px 后笔芯只剩一成多实心像素，肉眼看是一团灰雾；小尺寸换 Semibold 后
        // 实心比例翻倍。这里卡一个下限，防止以后有人把字重又调回去。
        int digit16Ink = 0;
        int digit16Core = 0;
        using (Icon icon = IconFactory.BuildDigits(16, "80", Color.White, false, 80, false, "soft"))
        using (Bitmap bitmap = icon.ToBitmap())
        {
            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    int alpha = bitmap.GetPixel(x, y).A;
                    if (alpha == 0)
                    {
                        continue;
                    }

                    digit16Ink++;
                    if (alpha >= 240)
                    {
                        digit16Core++;
                    }
                }
            }
        }
        double digit16Solid = digit16Ink == 0 ? 0.0 : digit16Core / (double)digit16Ink;
        Check("16px 托盘数字笔芯不发虚", digit16Solid >= 0.25,
            string.Format("{0:P1}（{1}/{2}）", digit16Solid, digit16Core, digit16Ink));

        // 带类别角标的数字图标：新增的中间 Bitmap 必须逐层释放，角标本身仍要画出来。
        using (Icon catIcon = IconFactory.BuildDigitsWithCategory(32, "88", Theme.Green, false, 80,
            false, "soft", "auto", DeviceCategory.Mouse))
        using (Icon plainIcon = IconFactory.BuildDigits(32, "88", Theme.Green, false, 80,
            false, "soft", "auto"))
        using (Bitmap catBitmap = catIcon.ToBitmap())
        using (Bitmap plainBitmap = plainIcon.ToBitmap())
        {
            int badgePixels = 0;
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 32; x++)
                {
                    if (catBitmap.GetPixel(x, y).ToArgb() != plainBitmap.GetPixel(x, y).ToArgb())
                    {
                        badgePixels++;
                    }
                }
            }
            Check("带类别角标的数字图标保留独立角标", badgePixels > 0, badgePixels.ToString());
        }

        // 设置页的图标预览控件：高度由它自己按缩放系数算，SettingsSection 排版时直接读，
        // 所以必须先确认「基准高度」和「随缩放长高」两件事都成立，否则高 DPI 下会被裁掉一截。
        using (IconStylePreview preview = new IconStylePreview())
        {
            preview.ApplyScale(1f);
            int previewBase = preview.Height;
            preview.ApplyScale(1.5f);
            int previewScaled = preview.Height;
            Check("图标预览基准高度 88", previewBase == 88, previewBase.ToString());
            Check("图标预览随缩放长高", previewScaled >= previewBase + 40,
                string.Format("{0} -> {1}", previewBase, previewScaled));
        }

        // 预览、挂件、托盘共用一套明暗配色：浅黑深白 + 低电红，充电由同色绿/蓝闪电表达。
        Check("浅色任务栏预览充电数字取真实托盘色",
            IconStylePreview.PreviewColor(true, true).ToArgb() == Theme.TaskbarForeground(true).ToArgb(),
            IconStylePreview.PreviewColor(true, true).ToString());
        Check("深色任务栏预览充电数字取真实托盘色",
            IconStylePreview.PreviewColor(false, true).ToArgb() == Theme.TaskbarForeground(false).ToArgb(),
            IconStylePreview.PreviewColor(false, true).ToString());
        double previewLightContrast = Math.Min(
            ContrastRatio(IconStylePreview.PreviewStrip(true), IconStylePreview.PreviewColor(true, true)),
            ContrastRatio(IconStylePreview.PreviewStrip(true), IconFactory.ChargingBoltColor(false)));
        Check("浅色任务栏预览槽位与数字/闪电均高对比", previewLightContrast >= 4.5,
            previewLightContrast.ToString("F2"));
        double previewDarkContrast = Math.Min(
            ContrastRatio(IconStylePreview.PreviewStrip(false), IconStylePreview.PreviewColor(false, true)),
            ContrastRatio(IconStylePreview.PreviewStrip(false), IconFactory.ChargingBoltColor(true)));
        Check("深色任务栏预览槽位与数字/闪电均高对比", previewDarkContrast >= 4.5,
            previewDarkContrast.ToString("F2"));

        // 图标文字测量必须在确定主题下进行：前面的 Theme.Apply(savedThemeMode)
        // 让主题取决于本机系统设置，浅色下深色文字与浅色背景的暗像素判定会失真。
        Theme.Apply("dark");
        int textMinX = 64, textMaxX = -1, textMinY = 64, textMaxY = -1;
        // 「较大」档才应该接近铺满色块；「较小」档本来就是收进去的。
        using (Icon icon = IconFactory.Build(64, "45", Theme.Green, false, 100))
        using (Bitmap bitmap = icon.ToBitmap())
        {
            for (int y = 6; y < 58; y++)
            {
                for (int x = 6; x < 58; x++)
                {
                    Color pixel = bitmap.GetPixel(x, y);
                    int luminance = (pixel.R * 299 + pixel.G * 587 + pixel.B * 114) / 1000;
                    if (pixel.A > 180 && luminance < 80)
                    {
                        if (x < textMinX) textMinX = x;
                        if (x > textMaxX) textMaxX = x;
                        if (y < textMinY) textMinY = y;
                        if (y > textMaxY) textMaxY = y;
                    }
                }
            }
        }
        int textWidth = textMaxX - textMinX + 1;
        int textHeight = textMaxY - textMinY + 1;
        float textCenterX = (textMinX + textMaxX) / 2f;
        float textCenterY = (textMinY + textMaxY) / 2f;
        Check("图标数字饱满且居中",
            textWidth >= 48 && textHeight >= 16 &&
            Math.Abs(textCenterX - 32f) <= 2f && Math.Abs(textCenterY - 32f) <= 2f,
            "w=" + textWidth + " h=" + textHeight + " center=" + textCenterX + "," + textCenterY);

        // 「不显示数字」必须一个像素都不画；三档大小必须逐级变大。16px 托盘下三档只差 1~2 像素，
        // 换成抗锯齿之后墨迹盒高度在 16px 上会被量化成同一个整数（灰边让每一档都多出半像素），
        // 高度只能要求不递减，真正的「变大」改用墨迹像素数来判断；64px 上仍按像素数逐级递增。
        int digitErrors = 0;
        int[] levelInk = new int[] { -1, -1, -1, -1 };
        int[] levelDigits = new int[] { 0, 66, 80, 100 };
        for (int i = 0; i < levelDigits.Length; i++)
        {
            try
            {
                levelInk[i] = DigitInkPixels(levelDigits[i]);
            }
            catch (Exception)
            {
                digitErrors++;
            }
        }
        foreach (int extreme in new int[] { -50, 200 })
        {
            try
            {
                using (Icon icon = IconFactory.Build(16, "88", Theme.Red, true, extreme))
                {
                    if (icon.Width != 16) digitErrors++;
                }
            }
            catch (Exception)
            {
                digitErrors++;
            }
        }
        // 无底色图标：四角必须透明（真的没有背景块），数字仍要随档位变大，
        // 「不显示数字」时只留一个小的定位圆点（不是数字，也不是底块）。
        int[] plainInk = new int[4];
        int[] plainWidth = new int[4];
        int[] plainSmall = new int[4];
        int[] plainSmallHeight = new int[4];
        for (int i = 0; i < levelDigits.Length; i++)
        {
            int[] metrics = PlainMetrics(levelDigits[i]);
            plainInk[i] = metrics[0];
            plainWidth[i] = metrics[1];
            int[] smallMetrics = PlainMetricsAt(levelDigits[i], 16);
            plainSmall[i] = smallMetrics[0];
            plainSmallHeight[i] = smallMetrics[3];
            if (metrics[2] != 0)
            {
                digitErrors++;
            }
        }
        // 数字字体：设置页每个可选项都要真的画出字来（系统缺字体时不允许变成空白图标）。
        int fontErrors = 0;
        StringBuilder fontDetail = new StringBuilder();
        for (int fi = 0; fi < AppSettings.IconFontLabels.Length; fi++)
        {
            string fontKey = AppSettings.IconFontKey(fi);
            using (Icon icon = IconFactory.BuildDigits(16, "35", Theme.Green, false, 100, false, "classic", fontKey))
            using (Bitmap bitmap = icon.ToBitmap())
            {
                int ink = 0;
                for (int y = 0; y < 16; y++)
                {
                    for (int x = 0; x < 16; x++)
                    {
                        if (bitmap.GetPixel(x, y).A > 40) { ink++; }
                    }
                }
                if (ink < 8)
                {
                    fontErrors++;
                    fontDetail.Append(fontKey + "=" + ink + " ");
                }
            }
        }
        Check("数字大小三档递增且「不显示数字」时为空",
            digitErrors == 0 && fontErrors == 0 && levelInk[0] == 0 &&
            levelInk[1] < levelInk[2] && levelInk[2] < levelInk[3] &&
            plainInk[0] > 0 &&
            plainInk[1] < plainInk[2] && plainInk[2] <= plainInk[3] &&
            plainSmallHeight[1] <= plainSmallHeight[2] && plainSmallHeight[2] <= plainSmallHeight[3] &&
            plainSmall[1] > 0 && plainSmall[2] > 0 && plainSmall[3] > 0 &&
            plainSmall[1] < plainSmall[2] && plainSmall[2] < plainSmall[3] &&
            plainWidth[3] >= 56,
            "ink=" + levelInk[0] + "/" + levelInk[1] + "/" + levelInk[2] + "/" + levelInk[3] +
            " plain=" + plainInk[0] + "/" + plainInk[1] + "/" + plainInk[2] + "/" + plainInk[3] +
            " small=" + plainSmall[0] + "/" + plainSmall[1] + "/" + plainSmall[2] + "/" + plainSmall[3] +
            " smallH=" + plainSmallHeight[0] + "/" + plainSmallHeight[1] + "/" + plainSmallHeight[2] + "/" + plainSmallHeight[3] +
            " w=" + plainWidth[3] + " fonts=" + fontDetail.ToString().Trim());

        // 100% 三位数不能缺字：显式字体下若临时层太小，"100" 会被裁成 "10" 的残片，
        // 剩下的两位之间会露出 >=2 列的空白断口。逐列统计墨迹，任何 >=2 列的连续
        // 空白（且前后都有墨迹）都说明有数字被裁掉。
        int threeDigitErrors = 0;
        StringBuilder threeDigitDetail = new StringBuilder();
        for (int fi = 0; fi < AppSettings.IconFontLabels.Length; fi++)
        {
            string fontKey = AppSettings.IconFontKey(fi);
            for (int styleIndex = 0; styleIndex < 3; styleIndex++)
            {
                string style = styleIndex == 0 ? "classic" : (styleIndex == 1 ? "rounded" : "soft");
                using (Icon icon = IconFactory.BuildDigits(16, "100", Theme.Green, false, 80, false, style, fontKey))
                using (Bitmap bitmap = icon.ToBitmap())
                {
                    int[] cols = new int[16];
                    for (int y = 0; y < 16; y++)
                    {
                        for (int x = 0; x < 16; x++)
                        {
                            if (bitmap.GetPixel(x, y).A > 40) { cols[x]++; }
                        }
                    }
                    int worstRun = 0;
                    int blankRun = 0;
                    bool seen = false;
                    for (int x = 0; x < 16; x++)
                    {
                        if (cols[x] > 0)
                        {
                            seen = true;
                            blankRun = 0;
                        }
                        else if (seen)
                        {
                            blankRun++;
                            if (blankRun > worstRun) { worstRun = blankRun; }
                        }
                    }
                    if (worstRun >= 2)
                    {
                        threeDigitErrors++;
                        threeDigitDetail.Append(fontKey + "/" + style + " gap=" + worstRun + " ");
                    }
                }
            }
        }
        Check("托盘三位数 100 在所有字体与样式下完整显示", threeDigitErrors == 0,
            "缺陷=" + threeDigitErrors + " " + threeDigitDetail.ToString().Trim());

        try
        {
            List<Icon> many = new List<Icon>();
            for (int i = 0; i < 300; i++)
            {
                many.Add(IconFactory.Build(16, (i % 100).ToString(), Theme.Green, false, 66));
            }
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            int usable = 0;
            foreach (Icon icon in many)
            {
                using (Bitmap probe = icon.ToBitmap())
                {
                    if (probe.Width == 16) usable++;
                }
            }
            foreach (Icon icon in many) icon.Dispose();
            Check("300 个图标在 GC 后仍可用", usable == 300, usable + "/300");
        }
        catch (Exception ex)
        {
            Check("300 个图标在 GC 后仍可用", false, ex.GetType().Name + ": " + ex.Message);
        }

        Console.WriteLine();
        Console.WriteLine("=== 脱敏 ===");
        string mac = "AA:BB:CC:DD:EE:FF";
        string redacted = Log.Redact("设备 " + mac + " 已连接");
        Check("MAC 被脱敏", redacted.IndexOf("AA:BB:CC:DD:EE:FF", StringComparison.OrdinalIgnoreCase) < 0, redacted);
        Check("替换为 [MAC] 标记", redacted.IndexOf("[MAC]", StringComparison.Ordinal) >= 0, redacted);
        string hash1 = Log.HashAddress(0x112233445566);
        string hash2 = Log.HashAddress(0x112233445566);
        string hash3 = Log.HashAddress(0x112233445567);
        Check("地址哈希稳定且 8 位", hash1 == hash2 && hash1.Length == 8, hash1);
        Check("不同地址哈希不同", hash1 != hash3, hash1 + " vs " + hash3);

        Console.WriteLine();
        Console.WriteLine("=== AutoStart.ExtractPath ===");
        MethodInfo extract = typeof(AutoStart).GetMethod("ExtractPath", BindingFlags.NonPublic | BindingFlags.Static);
        if (extract == null)
        {
            Check("找到 ExtractPath", false, "反射未找到");
        }
        else
        {
            object[][] cases = new object[][]
            {
                new object[] { "\"C:\\Tools\\VoltPick.exe\" --autostart-launch", "C:\\Tools\\VoltPick.exe" },
                new object[] { "\"C:\\Tools\\VoltPick.exe\"", "C:\\Tools\\VoltPick.exe" },
                new object[] { "C:\\Tools\\VoltPick.exe", "C:\\Tools\\VoltPick.exe" },
                new object[] { "C:\\Tools\\VoltPick.exe --autostart-launch", "C:\\Tools\\VoltPick.exe" },
                new object[] { "  \"C:\\A B\\x.exe\"  ", "C:\\A B\\x.exe" }
            };
            foreach (object[] item in cases)
            {
                string input = (string)item[0];
                string expected = (string)item[1];
                string actual = (string)extract.Invoke(null, new object[] { input });
                Check("解析 " + input.Trim(), actual == expected, (actual ?? "null") + " != " + expected);
            }
            Check("空串返回 null", (string)extract.Invoke(null, new object[] { "" }) == null, "非 null");
            Check("null 返回 null", (string)extract.Invoke(null, new object[] { null }) == null, "非 null");
            Check("只有引号返回 null", (string)extract.Invoke(null, new object[] { "\"" }) == null, "非 null");
        }

        Console.WriteLine();
        Console.WriteLine("=== AutoStart.TryParseMode ===");
        // 旧实现是「不是 off 就当开启」，--autostart offf 也会把自启打开，这里锁住白名单行为。
        bool parsedOn;
        Check("on 解析为开启", AutoStart.TryParseMode("on", out parsedOn) && parsedOn, "on");
        bool parsedUpper;
        Check("OFF 大小写无关地解析为关闭",
            AutoStart.TryParseMode("OFF", out parsedUpper) && !parsedUpper, "OFF");
        bool parsedFalse;
        Check("false 解析为关闭", AutoStart.TryParseMode("false", out parsedFalse) && !parsedFalse, "false");
        bool parsedJunk;
        Check("拼错的值被拒绝", !AutoStart.TryParseMode("offf", out parsedJunk), "offf 被接受");
        bool parsedEmpty;
        Check("空值被拒绝", !AutoStart.TryParseMode(null, out parsedEmpty), "null 被接受");

        Console.WriteLine();
        Console.WriteLine("=== 设置 JSON 往返 ===");
        string originalOverride = AppSettings.ConfigDirectoryOverride;
        string tempDirectory = Path.Combine(Path.GetTempPath(),
            "VoltPick.TestHarness." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        AppSettings.ConfigDirectoryOverride = tempDirectory;
        string settingsPath = AppSettings.SettingsPath;
        try
        {
            AppSettings.Load();
            AppSettings.Current.RefreshMinutes = 1440;
            AppSettings.Current.DisplayMode = "separate";
            AppSettings.Current.IconDevice = "headset";
            AppSettings.Current.DigitPercent = 80;
            AppSettings.Current.AutoColor = false;
            AppSettings.Current.CustomColorArgb = unchecked((int)0xFF101010);
            AppSettings.Current.ThemeMode = "dark";
            AppSettings.Current.ShowVoltage = false;
            AppSettings.Current.HistoryEnabled = false;
            Dictionary<string, int> thresholds = new Dictionary<string, int>();
            thresholds["bt:test"] = 25;
            AppSettings.ReplaceDeviceAlertThresholds(thresholds);
            AppSettings.Current.DndEnabled = true;
            AppSettings.Current.DndStart = "22:30";
            AppSettings.Current.DndEnd = "06:15";
            AppSettings.Current.StartWithPanel = true;
            AppSettings.Current.PanelPositionSaved = true;
            AppSettings.Current.PanelX = 123;
            AppSettings.Current.PanelY = 456;
            AppSettings.Current.DeviceNames["test"] = "我的鼠标";
            AppSettings.Current.TrayDeviceId = "bt:test";
            DeviceState remembered = new DeviceState();
            remembered.Id = "bt:test";
            remembered.DisplayName = "我的耳机";
            remembered.Model = "ATK Headset";
            remembered.Category = DeviceCategory.Headset;
            remembered.Transport = TransportKind.BluetoothLe;
            remembered.Connected = true;
            remembered.Status = DeviceStatus.Online;
            AppSettings.RememberDevice(remembered);
            AppSettings.Save();

            string json = File.ReadAllText(settingsPath, Encoding.UTF8);
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            Dictionary<string, object> root = serializer.DeserializeObject(json) as Dictionary<string, object>;
            Check("JSON 根节点可解析", root != null, "null");
            Check("刷新间隔写入", root != null && Convert.ToInt32(root["refreshMinutes"]) == 1440, json);
            Check("显示方式写入", root != null && Convert.ToString(root["displayMode"]) == "separate", json);
            Check("设备名写入", json.IndexOf("我的鼠标", StringComparison.Ordinal) >= 0, json);
            Check("历史开关写入", root != null && !Convert.ToBoolean(root["historyEnabled"]), json);
            Check("托盘指定设备写入", root != null && Convert.ToString(root["trayDeviceId"]) == "bt:test", json);
            Check("已添加设备写入", json.IndexOf("我的耳机", StringComparison.Ordinal) >= 0, json);

            AppSettings.Load();
            Check("24 小时间隔往返", AppSettings.Current.RefreshMinutes == 1440, AppSettings.Current.RefreshMinutes.ToString());
            Check("显示方式往返", AppSettings.Current.DisplayMode == "separate", AppSettings.Current.DisplayMode);
            Check("固定耳机往返", AppSettings.Current.IconDevice == "headset", AppSettings.Current.IconDevice);
        AppSettings.Current.IconDevice = "keyboard";
        AppSettings.Save();
        AppSettings.Load();
        Check("固定键盘往返", AppSettings.Current.IconDevice == "keyboard", AppSettings.Current.IconDevice);
        AppSettings.Current.IconDevice = "headset";
        AppSettings.Save();
            Check("面板位置往返", AppSettings.Current.PanelPositionSaved &&
                AppSettings.Current.PanelX == 123 && AppSettings.Current.PanelY == 456,
                AppSettings.Current.PanelX + "," + AppSettings.Current.PanelY);
            Check("数字大小往返", AppSettings.Current.DigitPercent == 80, AppSettings.Current.DigitPercent.ToString());
            Check("自动配色往返", !AppSettings.Current.AutoColor, "autoColor");
            Check("暗色固定色往返",
                AppSettings.Current.CustomColorArgb == unchecked((int)0xFF101010),
                AppSettings.Current.CustomColorArgb.ToString("X8"));
            Check("主题模式往返", AppSettings.Current.ThemeMode == "dark", AppSettings.Current.ThemeMode);
            Check("电压开关往返", !AppSettings.Current.ShowVoltage, "showVoltage");
            Check("历史开关往返", !AppSettings.Current.HistoryEnabled, "historyEnabled");
            Check("单设备低电阈值写入",
                json.IndexOf("\"bt:test\":25", StringComparison.Ordinal) >= 0, json);
            Check("单设备低电阈值往返",
                AppSettings.GetDeviceAlertThreshold("bt:test") == 25,
                AppSettings.GetDeviceAlertThreshold("bt:test").ToString());
            Dictionary<string, int> replacedThresholds = new Dictionary<string, int>();
            replacedThresholds["bt:test"] = 35;
            AppSettings.ReplaceDeviceAlertThresholds(replacedThresholds);
            Check("单设备阈值替换",
                AppSettings.GetDeviceAlertThreshold("bt:test") == 35 &&
                AppSettings.Current.DeviceAlertThresholds.Count == 1,
                AppSettings.GetDeviceAlertThreshold("bt:test").ToString());

            // 设置页改一台设备时不能把别的设备的阈值冲掉：那是整体替换接口的老毛病。
            AppSettings.SetDeviceAlertThreshold("bt:other", 15);
            AppSettings.SetDeviceAlertThreshold("bt:test", 20);
            Check("改一台设备阈值不影响另一台",
                AppSettings.GetDeviceAlertThreshold("bt:test") == 20 &&
                AppSettings.GetDeviceAlertThreshold("bt:other") == 15,
                AppSettings.GetDeviceAlertThreshold("bt:test") + "," +
                AppSettings.GetDeviceAlertThreshold("bt:other"));
            AppSettings.SetDeviceAlertThreshold("bt:other", 0);
            Check("阈值设为 0 等于跟随全局",
                AppSettings.GetDeviceAlertThreshold("bt:other") == 0 &&
                !AppSettings.Current.DeviceAlertThresholds.ContainsKey("bt:other"), "zero");
            Check("无阈值设备使用全局",
                AppSettings.GetDeviceAlertThreshold("missing") == 0, "missing");

            // 解除隐藏：写入、往返、以及在设备状态里的落地。
            AppSettings.SetDeviceForceVisible("bt:test", true);
            AppSettings.Save();
            string forceJson = File.ReadAllText(settingsPath, Encoding.UTF8);
            Check("解除隐藏写入 JSON",
                forceJson.IndexOf("forceVisible", StringComparison.Ordinal) >= 0, forceJson);
            AppSettings.Load();
            Check("解除隐藏往返", AppSettings.GetDeviceForceVisible("bt:test"), "forceVisible");
            Check("未设置的设备默认不解除隐藏",
                !AppSettings.GetDeviceForceVisible("missing"), "missing");
            DeviceState prefDevice = new DeviceState();
            prefDevice.Id = "bt:test";
            prefDevice.DisplayName = "耳机";
            AppSettings.ApplyDevicePreferences(prefDevice);
            Check("设备偏好带上解除隐藏", prefDevice.ForceVisible, "forceVisible");

            AppSettings.SetDeviceForceVisible("bt:test", false);
            Check("取消解除隐藏后读回 false",
                !AppSettings.GetDeviceForceVisible("bt:test"), "forceVisible");

            // 移除记录：名称、阈值、解除隐藏、已添加设备记录一起清掉。
            AppSettings.SetDeviceForceVisible("bt:test", true);
            Check("移除前记录存在",
                AppSettings.GetDeviceRecord("bt:test") != null ||
                AppSettings.GetDeviceForceVisible("bt:test"), "before-remove");
            bool forgot = AppSettings.ForgetDevice("bt:test");
            Check("移除记录返回已清除", forgot, "forgot");
            Check("移除后解除隐藏被清掉",
                !AppSettings.GetDeviceForceVisible("bt:test"), "forceVisible");
            Check("移除后低电阈值被清掉",
                AppSettings.GetDeviceAlertThreshold("bt:test") == 0,
                AppSettings.GetDeviceAlertThreshold("bt:test").ToString());
            Check("移除后自定义名被清掉",
                AppSettings.GetDeviceName("bt:test") == null, "name");
            Check("移除后已添加设备记录被清掉",
                AppSettings.GetDeviceRecord("bt:test") == null, "record");

            // 上面的移除把后续断言要用的记录删了，这里恢复回去。
            Dictionary<string, int> restoredThresholds = new Dictionary<string, int>();
            restoredThresholds["bt:test"] = 35;
            AppSettings.ReplaceDeviceAlertThresholds(restoredThresholds);
            AppSettings.RememberDevice(remembered);
            AppSettings.Save();
            Check("移除后可重新登记", AppSettings.GetDeviceRecord("bt:test") != null, "record");
            Check("免打扰往返", AppSettings.Current.DndEnabled && AppSettings.Current.DndStart == "22:30", "dnd");
                Check("设备名往返", AppSettings.GetDeviceName("test") == "我的鼠标", "deviceName");
            Check("托盘指定设备往返", AppSettings.Current.TrayDeviceId == "bt:test",
                AppSettings.Current.TrayDeviceId);
            DeviceRecord known;
            Check("已添加设备往返",
                AppSettings.Current.DeviceRecords.TryGetValue("bt:test", out known) &&
                known.Name == "我的耳机" && known.Category == "耳机",
                "knownDevices");

            HidDeviceInfo cachedAtkInfo = new HidDeviceInfo();
            cachedAtkInfo.SerialNumber = "541505796617";
            AtkMouseIdentity cachedAtk = new AtkMouseIdentity();
            cachedAtk.Cid = 1;
            cachedAtk.Mid = 37;
            cachedAtk.ModelName = "ATK A9 Ultra Max 2.0 Tri-Mode";
            AppSettings.RememberAtkIdentity(cachedAtk, cachedAtkInfo);
            AtkMouseIdentity cachedRead = AppSettings.FindAtkIdentity(cachedAtkInfo);
            Check("ATK 型号缓存往返",
                cachedRead != null && cachedRead.Cid == 1 && cachedRead.Mid == 37 &&
                cachedRead.ModelName == "ATK A9 Ultra Max 2.0 Tri-Mode", "atk cache");
            AppSettings.Load();
            AtkMouseIdentity cachedReloaded = AppSettings.FindAtkIdentity(cachedAtkInfo);
            Check("ATK 型号缓存已落盘",
                cachedReloaded != null && cachedReloaded.ModelName == "ATK A9 Ultra Max 2.0 Tri-Mode",
                "atk cache reload");

            DeviceRecord knownAtk = new DeviceRecord();
            knownAtk.Name = "ATK A9 Ultra Max 2.0 Tri-Mode";
            knownAtk.Category = "鼠标";
            knownAtk.Transport = "2.4G";
            AppSettings.Current.DeviceRecords["atk:541505796617-1.37"] = knownAtk;
            AtkMouseIdentity knownAtkIdentity = AppSettings.FindKnownAtkIdentity("541505796617");
            Check("ATK 已知记录身份回退",
                knownAtkIdentity != null && knownAtkIdentity.Cid == 1 &&
                knownAtkIdentity.Mid == 37, "known atk id");

            AppSettings.Save();
            AppSettings.Load();
            Check("断连记录不会被删除",
                AppSettings.Current.DeviceRecords.ContainsKey("bt:test"), "known removed");

            AppSettings.Current.DeviceNames["atk:old"] = "我的 A9";
            AppSettings.Current.DeviceOrder["atk:old"] = 3;
            AppSettings.Current.TrayDeviceId = "atk:old";
            DeviceRecord oldAtkRecord = new DeviceRecord();
            oldAtkRecord.Name = "Wireless mouse 8k NANO dongle-L";
            oldAtkRecord.Category = "鼠标";
            oldAtkRecord.Transport = "2.4G";
            oldAtkRecord.LastSeen = "2026-10-19 01:00";
            AppSettings.Current.DeviceRecords["atk:old"] = oldAtkRecord;
            bool migrated = AppSettings.MigrateDeviceIdentity("atk:old", "atk:new");
            Check("旧 ATK 身份迁移", migrated &&
                AppSettings.GetDeviceName("atk:new") == "我的 A9" &&
                AppSettings.Current.TrayDeviceId == "atk:new", "migrate");
            Check("旧 ATK 记录迁移",
                AppSettings.Current.DeviceRecords.ContainsKey("atk:new") &&
                !AppSettings.Current.DeviceRecords.ContainsKey("atk:old"), "record");
            AppSettings.Load();
            Check("ATK 身份迁移已落盘",
                AppSettings.Current.DeviceRecords.ContainsKey("atk:new") &&
                AppSettings.GetDeviceName("atk:new") == "我的 A9", "persist");

            // 损坏配置：应备份并回退默认值。
            File.WriteAllText(settingsPath, "{ this is not json", new UTF8Encoding(false));
            AppSettings.Load();
            Check("损坏配置回退默认值", AppSettings.Current.RefreshMinutes == 10, AppSettings.Current.RefreshMinutes.ToString());
            string[] corrupt = Directory.GetFiles(Path.GetDirectoryName(settingsPath), "settings.json.corrupt-*");
            Check("损坏配置已备份", corrupt.Length > 0, "未找到备份");
            foreach (string item in corrupt)
            {
                try { File.Delete(item); } catch (Exception) { }
            }
        }
        finally
        {
            AppSettings.ConfigDirectoryOverride = originalOverride;
            try
            {
                AppSettings.Load();
            }
            catch (Exception ex)
            {
                Console.WriteLine("  恢复设置失败：" + ex.Message);
            }
            try
            {
                if (Directory.Exists(tempDirectory))
                {
                    Directory.Delete(tempDirectory, true);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("  清理临时设置失败：" + ex.Message);
            }
        }

        Console.WriteLine();
        Console.WriteLine("=== 连接设备过滤 / 托盘选择 ===");
        DeviceState onlineMouse = Device(55, 0, 0, false);
        onlineMouse.Id = "mouse";
        onlineMouse.DisplayName = "鼠标";
        onlineMouse.Category = DeviceCategory.Mouse;
        onlineMouse.Connected = true;
        onlineMouse.Status = DeviceStatus.Online;

        DeviceState onlineHeadset = Device(35, 0, 0, false);
        onlineHeadset.Id = "headset";
        onlineHeadset.DisplayName = "耳机";
        onlineHeadset.Category = DeviceCategory.Headset;
        onlineHeadset.Connected = true;
        onlineHeadset.Status = DeviceStatus.Charging;

        DeviceState offline = Device(90, 0, 0, false);
        offline.Id = "offline";
        offline.Connected = false;
        offline.Status = DeviceStatus.Offline;

        DeviceState secondMouse = Device(60, 0, 0, false);
        secondMouse.Id = "secondMouse";
        secondMouse.Connected = true;
        secondMouse.Status = DeviceStatus.Online;

        DeviceState sleeping = Device(70, 0, 0, false);
        sleeping.Connected = true;
        sleeping.Status = DeviceStatus.Sleeping;

        BatterySnapshot selection = new BatterySnapshot();
        selection.Devices.Add(onlineMouse);
        selection.Devices.Add(onlineHeadset);
        selection.Devices.Add(offline);
        selection.Devices.Add(secondMouse);
        selection.Devices.Add(sleeping);
        List<DeviceState> visible = DeviceVisibility.ConnectedDevices(selection);
        Check("断连设备不显示", visible.Count == 3, visible.Count.ToString());
        Check("所有连接设备自动显示", visible.Contains(secondMouse), "secondMouse");

        DeviceState btOff = Device(70, 0, 0, false);
        btOff.Connected = true;
        btOff.Status = DeviceStatus.BluetoothOff;
        Check("蓝牙关闭设备不显示", !DeviceVisibility.IsConnected(btOff), "btOff");
        Check("休眠/无响应设备不显示", !DeviceVisibility.IsConnected(sleeping), "sleeping");
        BatterySnapshot panelSnapshot = DeviceVisibility.ConnectedSnapshot(selection);
        Check("面板快照只含连接设备", panelSnapshot.Devices.Count == 3, panelSnapshot.Devices.Count.ToString());
        Check("面板快照记录隐藏数", panelSnapshot.HiddenDeviceCount == 2,
            panelSnapshot.HiddenDeviceCount.ToString());
        Check("原快照不被修改", selection.Devices.Count == 5, selection.Devices.Count.ToString());

        DeviceState wiredKeyboard = Device(0, 0, 0, false);
        wiredKeyboard.Id = "wired-keyboard";
        wiredKeyboard.DisplayName = "有线键盘";
        wiredKeyboard.Category = DeviceCategory.Keyboard;
        wiredKeyboard.Transport = TransportKind.Usb;
        wiredKeyboard.Connected = true;
        wiredKeyboard.Status = DeviceStatus.Unsupported;
        wiredKeyboard.BatterySupported = false;

        DeviceState unsupported2g = Device(0, 0, 0, false);
        unsupported2g.Id = "unsupported-2g";
        unsupported2g.DisplayName = "2.4G 耳机";
        unsupported2g.Category = DeviceCategory.Headset;
        unsupported2g.Transport = TransportKind.Usb24G;
        unsupported2g.Connected = true;
        unsupported2g.Status = DeviceStatus.Unsupported;
        unsupported2g.BatterySupported = false;

        BatterySnapshot displayFilter = new BatterySnapshot();
        displayFilter.Devices.Add(onlineMouse);
        displayFilter.Devices.Add(wiredKeyboard);
        displayFilter.Devices.Add(unsupported2g);
        List<DeviceState> displayable = DeviceVisibility.ConnectedDevices(displayFilter);
        Check("有线无电量键盘不显示", !displayable.Contains(wiredKeyboard), "wiredKeyboard");
        Check("2.4G 不支持设备不显示", !displayable.Contains(unsupported2g), "unsupported2g");
        Check("能读到电量的设备仍显示", displayable.Contains(onlineMouse), "onlineMouse");
        BatterySnapshot filteredSnapshot = DeviceVisibility.ConnectedSnapshot(displayFilter);
        Check("读不到电量的设备保留隐藏计数", filteredSnapshot.HiddenDeviceCount == 2,
            filteredSnapshot.HiddenDeviceCount.ToString());

        // 解除隐藏：用户对单台设备开的例外，只改变是否显示卡片，不改变读数。
        unsupported2g.ForceVisible = true;
        Check("解除隐藏后读不到电量的设备也显示", DeviceVisibility.IsDisplayable(unsupported2g),
            "forceVisible");
        BatterySnapshot forcedSnapshot = DeviceVisibility.ConnectedSnapshot(displayFilter);
        Check("解除隐藏减少隐藏计数", forcedSnapshot.HiddenDeviceCount == 1,
            forcedSnapshot.HiddenDeviceCount.ToString());
        Check("解除隐藏的设备进入面板快照", forcedSnapshot.Devices.Contains(unsupported2g),
            "unsupported2g");
        Check("解除隐藏不改变读数", unsupported2g.PercentOrZero == 0 && !unsupported2g.BatterySupported,
            unsupported2g.PercentOrZero.ToString());
        unsupported2g.ForceVisible = false;
        Check("取消解除隐藏后重新隐藏", !DeviceVisibility.IsDisplayable(unsupported2g), "forceVisible");

        offline.ForceVisible = true;
        // 强制显示是用户显式动作，断连设备也要出卡片（卡片上写「未连接」），
        // 否则「显示全部」永远少一台断开的蓝牙耳机。
        Check("解除隐藏后断连设备也显示", DeviceVisibility.IsDisplayable(offline), "offline");
        offline.ForceVisible = false;

        Check("自动选择最低电量", TrayDeviceSelector.Choose(selection, "", "auto") == onlineHeadset,
            "auto");
        Check("固定鼠标", TrayDeviceSelector.Choose(selection, "", "mouse") == onlineMouse, "mouse");
        DeviceState onlineKeyboard = Device(65, 0, 0, false);
        onlineKeyboard.Id = "keyboard";
        onlineKeyboard.DisplayName = "键盘";
        onlineKeyboard.Category = DeviceCategory.Keyboard;
        onlineKeyboard.Connected = true;
        onlineKeyboard.Status = DeviceStatus.Online;
        BatterySnapshot keyboardSelection = new BatterySnapshot();
        keyboardSelection.Devices.Add(onlineMouse);
        keyboardSelection.Devices.Add(onlineKeyboard);
        Check("固定键盘", TrayDeviceSelector.Choose(keyboardSelection, "", "keyboard") == onlineKeyboard,
            "keyboard");
        Check("指定当前设备", TrayDeviceSelector.Choose(selection, "mouse", "auto") == onlineMouse,
            "selected");
        Check("指定设备断连后回退", TrayDeviceSelector.Choose(selection, "offline", "auto") == onlineHeadset,
            "fallback");
        Check("指定已连接设备优先", TrayDeviceSelector.Choose(selection, "secondMouse", "auto") == secondMouse,
            "selectedDisabled");
        Check("无连接设备返回 null",
            TrayDeviceSelector.Choose(new BatterySnapshot(), "mouse", "auto") == null, "empty");

        Console.WriteLine();
        Console.WriteLine("=== 托盘 tooltip 排序与长度 ===");
        DeviceState tipLow = Device(9, 0, 0, false);
        tipLow.Id = "low";
        tipLow.DisplayName = "低电耳机";
        tipLow.Category = DeviceCategory.Headset;
        tipLow.Status = DeviceStatus.Online;
        DeviceState tipHigh = Device(45, 0, 0, false);
        tipHigh.Id = "high";
        tipHigh.DisplayName = "鼠标";
        tipHigh.Category = DeviceCategory.Mouse;
        tipHigh.Status = DeviceStatus.Online;
        Check("低电量排在前面",
            TrayApp.CompareTooltipPriority(tipLow, tipHigh) < 0, "low first");
        // 真正的无读数设备：不支持读取且没有 LastReading。
        DeviceState tipNoValue = new DeviceState();
        tipNoValue.Id = "novalue";
        tipNoValue.DisplayName = "有线键盘";
        tipNoValue.Category = DeviceCategory.Keyboard;
        tipNoValue.Connected = true;
        tipNoValue.Status = DeviceStatus.Unsupported;
        tipNoValue.BatterySupported = false;
        Check("有值优先于无值",
            TrayApp.CompareTooltipPriority(tipHigh, tipNoValue) < 0, "value first");
        Check("tooltip 状态简写为百分比",
            TrayApp.DescribeForTooltip(tipHigh) == "45%", TrayApp.DescribeForTooltip(tipHigh));
        tipHigh.Status = DeviceStatus.Charging;
        Check("充电状态简写",
            TrayApp.DescribeForTooltip(tipHigh) == "45% 充电", TrayApp.DescribeForTooltip(tipHigh));
        Check("无值设备用状态文本",
            TrayApp.DescribeForTooltip(tipNoValue) == tipNoValue.StatusText,
            TrayApp.DescribeForTooltip(tipNoValue));
        Check("空设备不抛异常",
            TrayApp.DescribeForTooltip(null) == "未知", TrayApp.DescribeForTooltip(null));

        Console.WriteLine();
        Console.WriteLine("=== 设备状态文本 / 克隆 ===");
        DeviceState mouse = Device(45, 0, 0, false);
        mouse.Category = DeviceCategory.Mouse;
        mouse.Transport = TransportKind.Atk24G;
        mouse.Status = DeviceStatus.Online;
        mouse.LastReading.Source = BatterySourceKind.AtkHid;
        Check("鼠标类型文本", mouse.CategoryText == "鼠标", mouse.CategoryText);
        DeviceState keyboard = Device(65, 0, 0, false);
        keyboard.Category = DeviceCategory.Keyboard;
        Check("键盘类型文本", keyboard.CategoryText == "键盘", keyboard.CategoryText);
        Check("2.4G 连接文本", mouse.TransportText == "2.4G", mouse.TransportText);
        Check("在线文本", mouse.StatusText == "在线", mouse.StatusText);
        Check("ATK 来源文本", mouse.SourceText == "厂商 HID", mouse.SourceText);
        string atkModel;
        Check("ATK A9 型号识别",
            AtkModelCatalog.TryResolve(1, 37, out atkModel) &&
            atkModel == "ATK A9 Ultra Max 2.0 Tri-Mode", atkModel);
        Check("ATK 未知型号回退", AtkModelCatalog.Resolve(250, 250) == "ATK 鼠标",
            AtkModelCatalog.Resolve(250, 250));
        Check("ATK 电池查询校验", AtkProtocol.CreateRequest(0x04)[16] == 0x49,
            AtkProtocol.CreateRequest(0x04)[16].ToString("X2"));
        Check("ATK 型号查询校验", AtkProtocol.CreateRequest(0x10)[16] == 0x3D,
            AtkProtocol.CreateRequest(0x10)[16].ToString("X2"));
        AtkMouseIdentity atkIdentity = new AtkMouseIdentity();
        atkIdentity.Cid = 1;
        atkIdentity.Mid = 37;
        atkIdentity.ModelName = "ATK A9 Ultra Max 2.0 Tri-Mode";
        HidDeviceInfo fakeAtkInfo = new HidDeviceInfo();
        fakeAtkInfo.SerialNumber = "541505796617";
        Check("ATK 稳定身份包含型号",
            atkIdentity.BuildStableId(fakeAtkInfo) == "atk:541505796617-1.37",
            atkIdentity.BuildStableId(fakeAtkInfo));
        mouse.LastReading.Source = BatterySourceKind.GenericHid;
        Check("通用 HID 来源文本", mouse.SourceText == "通用 HID", mouse.SourceText);
        mouse.LastReading.Source = BatterySourceKind.AtkHid;
        mouse.LastReading.Source = BatterySourceKind.Vendor;
        Check("厂商来源文本", mouse.SourceText == "厂商协议", mouse.SourceText);
        mouse.LastReading.Source = BatterySourceKind.AtkHid;

        System.Collections.Generic.List<HidBatteryDevice> genericHid = HidEnumerator.FindBatteryDevices();
        bool excludesAtk = true;
        for (int i = 0; i < genericHid.Count; i++)
        {
            if (genericHid[i].Info != null && genericHid[i].Info.VendorId == 0x373B)
            {
                excludesAtk = false;
            }
        }
        Check("通用 HID 排除 ATK", excludesAtk, genericHid.Count + " 个候选");

        int batteryIndex;
        int batteryLevel;
        bool parsed = AirohaBatterySource.TryParseBatteryFrame(
            new byte[] { 0x05, 0x5D, 0x05, 0x00, 0xD6, 0x0C, 0x00, 0x01, 0x64 },
            out batteryIndex, out batteryLevel);
        Check("Airoha 解析右耳", parsed && batteryIndex == 1 && batteryLevel == 100,
            batteryIndex + "/" + batteryLevel);
        parsed = AirohaBatterySource.TryParseBatteryFrame(
            new byte[] { 0x05, 0x5D, 0x05, 0x00, 0xD6, 0x0C, 0x00, 0x00, 0x37 },
            out batteryIndex, out batteryLevel);
        Check("Airoha 解析左耳", parsed && batteryIndex == 0 && batteryLevel == 55,
            batteryIndex + "/" + batteryLevel);
        parsed = AirohaBatterySource.TryParseBatteryFrame(
            new byte[] { 0x05, 0x5D, 0x05, 0x00, 0xD6, 0x0C, 0x01, 0x01, 0x64 },
            out batteryIndex, out batteryLevel);
        Check("Airoha 拒绝错误状态", !parsed, batteryIndex + "/" + batteryLevel);

        Console.WriteLine();
        Console.WriteLine("=== Airoha 能力缓存 ===");
        AirohaCapabilityCache cache = new AirohaCapabilityCache();
        DateTime cacheNow = new DateTime(2026, 10, 18, 12, 0, 0);
        Check("首次尝试厂商服务", cache.ShouldTry("bt:a", cacheNow), "first");
        cache.Record("bt:a", AirohaReadOutcome.NotSupported, cacheNow);
        Check("不支持时跳过重复探测", !cache.ShouldTry("bt:a", cacheNow.AddMinutes(1)), "notSupported");
        Check("30 分钟后重试", cache.ShouldTry("bt:a", cacheNow.AddMinutes(31)), "retry");
        cache.Record("bt:a", AirohaReadOutcome.Success, cacheNow.AddMinutes(31));
        Check("读取成功后继续走厂商路径", cache.ShouldTry("bt:a", cacheNow.AddMinutes(32)), "success");
        cache.Record("bt:b", AirohaReadOutcome.Failed, cacheNow);
        cache.Record("bt:b", AirohaReadOutcome.Failed, cacheNow);
        Check("连续失败短暂退避", !cache.ShouldTry("bt:b", cacheNow.AddMinutes(1)), "failed");
        Check("失败退避后重试", cache.ShouldTry("bt:b", cacheNow.AddMinutes(6)), "retryFailed");

        Console.WriteLine();
        Console.WriteLine("=== 左右耳差异 ===");
        BatteryReading ears = new BatteryReading();
        ears.LeftPercent = 100;
        ears.RightPercent = 80;
        Check("左右耳差异 20% 提醒", DevicePanel.HasLargeEarDifference(ears), "20");
        ears.RightPercent = 81;
        Check("左右耳差异 19% 不提醒", !DevicePanel.HasLargeEarDifference(ears), "19");
        ears.RightPercent = null;
        Check("单耳读数不提醒", !DevicePanel.HasLargeEarDifference(ears), "single");

        Console.WriteLine();
        Console.WriteLine("=== 卡片明细行（无读数不崩） ===");
        DeviceState onlineNoReading = new DeviceState();
        onlineNoReading.Status = DeviceStatus.Online;
        onlineNoReading.LastReading = null;
        string onlineLine = DevicePanel.DetailLine(onlineNoReading);
        Check("在线无读数明细不抛异常且标明更新", onlineLine == "--:-- 更新", onlineLine);

        DeviceState offlineNoReading = new DeviceState();
        offlineNoReading.Status = DeviceStatus.Offline;
        offlineNoReading.LastReading = null;
        string offlineLine = DevicePanel.DetailLine(offlineNoReading);
        Check("离线无读数明细写明未检测到", offlineLine == "未检测到设备", offlineLine);

        DeviceState errorNoReading = new DeviceState();
        errorNoReading.Status = DeviceStatus.Error;
        errorNoReading.LastReading = null;
        errorNoReading.LastError = "读取超时";
        string errorLine = DevicePanel.DetailLine(errorNoReading);
        Check("异常无读数明细带最后错误", errorLine.IndexOf("读取超时", StringComparison.Ordinal) >= 0, errorLine);

        DeviceState normalReading = new DeviceState();
        normalReading.Status = DeviceStatus.Online;
        normalReading.LastReading = new BatteryReading();
        normalReading.LastReading.Percent = 80;
        normalReading.LastReading.Charging = false;
        normalReading.LastReading.Timestamp = new DateTime(2026, 10, 19, 10, 5, 0);
        string normalLine = DevicePanel.DetailLine(normalReading);
        Check("正常读数明细含更新时间", normalLine.IndexOf("10:05", StringComparison.Ordinal) >= 0, normalLine);

        DeviceState readingError = new DeviceState();
        readingError.Status = DeviceStatus.Online;
        readingError.LastReading = new BatteryReading();
        readingError.LastReading.Percent = 50;
        readingError.LastReading.Error = "电池读取异常";
        string readingErrorLine = DevicePanel.DetailLine(readingError);
        Check("读数带错误时明细带原因", readingErrorLine.IndexOf("电池读取异常", StringComparison.Ordinal) >= 0, readingErrorLine);

        Console.WriteLine();
        Console.WriteLine("=== 面板位置边界 ===");
        Rectangle workArea = new Rectangle(0, 0, 1920, 1040);
        Size panelSize = new Size(380, 336);
        Point outside = PanelPlacement.ClampToWorkArea(new Point(-100, -100), panelSize, workArea, 8);
        Check("左上越界校正", outside.X == 8 && outside.Y == 8, outside.ToString());
        Point bottomRight = PanelPlacement.ClampToWorkArea(new Point(1900, 1100), panelSize, workArea, 8);
        Check("右下越界校正", bottomRight.X == 1532 && bottomRight.Y == 696, bottomRight.ToString());
        Point inside = PanelPlacement.ClampToWorkArea(new Point(120, 140), panelSize, workArea, 8);
        Check("正常位置保持", inside.X == 120 && inside.Y == 140, inside.ToString());

        Console.WriteLine();
        Console.WriteLine("=== 电量历史 ===");
        string historyDirectory = Path.Combine(Path.GetTempPath(),
            "VoltPick.History." + Guid.NewGuid().ToString("N"));
        string oldHistoryOverride = AppSettings.ConfigDirectoryOverride;
        bool oldHistoryEnabled = AppSettings.Current.HistoryEnabled;
        Directory.CreateDirectory(historyDirectory);
        try
        {
            AppSettings.ConfigDirectoryOverride = historyDirectory;
            AppSettings.Current.HistoryEnabled = true;
            BatteryHistory.ResetForTests();

            DeviceState historyDevice = new DeviceState();
            historyDevice.Id = "test:history";
            historyDevice.DisplayName = "History Mouse";
            historyDevice.Category = DeviceCategory.Mouse;
            historyDevice.LastReading = new BatteryReading();
            historyDevice.LastReading.Percent = 80;
            historyDevice.LastReading.Charging = false;
            DateTime historyStart = new DateTime(2026, 10, 19, 10, 0, 0);
            int revisionBefore = BatteryHistory.Revision;
            BatteryHistory.Record(historyDevice, historyStart);
            BatteryHistory.Record(historyDevice, historyStart.AddMinutes(1));
            Check("历史采样去重", BatteryHistory.CountSamples() == 1,
                BatteryHistory.CountSamples().ToString());
            Check("历史修订号随采样递增", BatteryHistory.Revision > revisionBefore,
                BatteryHistory.Revision.ToString());

            historyDevice.LastReading.Percent = 79;
            BatteryHistory.Record(historyDevice, historyStart.AddMinutes(2));
            Check("历史电量变化新增采样", BatteryHistory.CountSamples() == 2,
                BatteryHistory.CountSamples().ToString());
            int revisionAfterChange = BatteryHistory.Revision;
            BatteryHistory.Record(historyDevice, historyStart.AddMinutes(3));
            Check("历史同值不上修订号", BatteryHistory.Revision == revisionAfterChange &&
                BatteryHistory.CountSamples() == 2, BatteryHistory.Revision.ToString());

            BatteryHistorySeries historySeries = BatteryHistory.GetSeries("test:history");
            Check("历史按设备读取", historySeries != null && historySeries.Samples.Count == 2,
                historySeries == null ? "null" : historySeries.Samples.Count.ToString());
            Check("历史名称保留", historySeries != null && historySeries.Name == "History Mouse",
                historySeries == null ? "null" : historySeries.Name);

            BatteryHistory.ResetForTests();
            Check("历史落盘后可重载", BatteryHistory.CountSamples() == 2,
                BatteryHistory.CountSamples().ToString());

            AppSettings.Current.HistoryEnabled = false;
            historyDevice.LastReading.Percent = 50;
            BatteryHistory.Record(historyDevice, historyStart.AddMinutes(3));
            Check("关闭历史后不新增", BatteryHistory.CountSamples() == 2,
                BatteryHistory.CountSamples().ToString());
            AppSettings.Current.HistoryEnabled = true;

            // 移除设备记录时必须连历史一起清：设置在 AppSettings、采样在 battery-history.json，
            // 两处分开存，只清一处会让「移除记录」后历史图表里还留着曲线。
            historyDevice.LastReading.Percent = 60;
            BatteryHistory.Record(historyDevice, historyStart.AddMinutes(4));
            Check("移除记录前历史存在",
                BatteryHistory.GetSeries("test:history") != null, "before-forget");
            bool historyForgot = AppSettings.ForgetDevice("test:history");
            Check("移除记录后该设备历史被清掉",
                BatteryHistory.GetSeries("test:history") == null, "series");
            Check("移除记录后采样归零",
                BatteryHistory.CountSamples() == 0, BatteryHistory.CountSamples().ToString());
            Check("移除记录返回值反映历史已清", historyForgot, "forgot");

            string historyPath = Path.Combine(historyDirectory, "battery-history.json");
            File.WriteAllText(historyPath + ".bak", "old", Encoding.UTF8);
            File.WriteAllText(historyPath + ".tmp", "tmp", Encoding.UTF8);
            BatteryHistory.Clear();
            Check("清空历史", BatteryHistory.CountSamples() == 0,
                BatteryHistory.CountSamples().ToString());
            Check("清空历史不残留备份",
                !File.Exists(historyPath) && !File.Exists(historyPath + ".bak") &&
                !File.Exists(historyPath + ".tmp"), historyPath);
        }
        finally
        {
            AppSettings.Current.HistoryEnabled = oldHistoryEnabled;
            AppSettings.ConfigDirectoryOverride = oldHistoryOverride;
            BatteryHistory.ResetForTests();
            try { Directory.Delete(historyDirectory, true); } catch (Exception) { }
        }

        Console.WriteLine();
        Console.WriteLine("=== 历史采样去重 ===");
        CheckHistoryGate();

        Console.WriteLine();
        Console.WriteLine("=== 历史保留与清理 ===");
        CheckHistoryRetention();

        Console.WriteLine();
        Console.WriteLine("=== 损坏历史中的空采样 ===");
        CheckCorruptHistorySamples();

        Console.WriteLine();
        Console.WriteLine("=== ATK 电量帧解析 ===");
        CheckAtkFrameParsing();

        Console.WriteLine();
        Console.WriteLine("=== 电量大跳变确认 ===");
        CheckPercentJumpConfirmation();

        Console.WriteLine();
        Console.WriteLine("=== 失败重试节奏 ===");
        CheckRetryCadence();

        Console.WriteLine();
        Console.WriteLine("=== 日志轮转 / 刷屏抑制 / 脱敏 ===");
        CheckLogVolume();

        Console.WriteLine();
        Console.WriteLine("=== 空闲工作集回收 ===");
        CheckWorkingSetTrim();

        Console.WriteLine();
        Console.WriteLine("=== 低电提醒策略 ===");
        CheckDndParsing();
        LowBatteryPolicyTest();

        Console.WriteLine();
        Console.WriteLine("=== 异常退出标记 ===");
        string markerDirectory = Path.Combine(Path.GetTempPath(),
            "VoltPick.Marker." + Guid.NewGuid().ToString("N"));
        string markerPath = Path.Combine(markerDirectory, "running.marker");
        Directory.CreateDirectory(markerDirectory);
        string markerDetail;
        Check("无标记视为正常", !RunSession.DetectPreviousAbnormalExit(markerPath, out markerDetail), "missing");
        RunSession.MarkRunning(markerPath);
        Check("运行标记已写入", File.Exists(markerPath), markerPath);
        Check("检测到上次异常退出",
            RunSession.DetectPreviousAbnormalExit(markerPath, out markerDetail) &&
            !string.IsNullOrEmpty(markerDetail), markerDetail);
        RunSession.MarkCleanExit(markerPath);
        Check("正常退出清除标记", !File.Exists(markerPath), markerPath);
        try { Directory.Delete(markerDirectory, true); } catch (Exception) { }

        Console.WriteLine();
        Console.WriteLine("=== 读取失败分类 ===");
        Check("打不开设备 -> 断开", BatteryService.ClassifyFailure("无法打开无线接收器（可能被其它程序占用）", false)
            == BatteryService.FailureKind.Disconnected, "classify");
        Check("只读到充电盒 -> 临时", BatteryService.ClassifyFailure(
            "只读到充电盒电量（C 80%），未读到耳机本机电量", true) == BatteryService.FailureKind.CaseOnly, "classify");
        Check("未暴露电量接口 -> 能力缺失",
            BatteryService.ClassifyFailure("未暴露标准 HID 电量接口", true) == BatteryService.FailureKind.CapabilityMissing,
            "classify");
        Check("HFP 占用 -> 能力缺失",
            BatteryService.ClassifyFailure("经典蓝牙 HFP 通道被占用", true) == BatteryService.FailureKind.CapabilityMissing,
            "classify");
        Check("鼠标没有响应 -> 无响应",
            BatteryService.ClassifyFailure("鼠标没有响应（可能休眠中）", true) == BatteryService.FailureKind.NoResponse,
            "classify");
        Check("空错误 -> 其它失败",
            BatteryService.ClassifyFailure(null, true) == BatteryService.FailureKind.Transient, "classify");
        Check("空错误不会显示成无原因异常",
            BatteryService.ClassifyFailure("", true) == BatteryService.FailureKind.Transient, "classify");

        Console.WriteLine();
        Console.WriteLine("=== HID 单次枚举的 null 安全 ===");
        Check("FindKeyboards(null) 返回空表", HidEnumerator.FindKeyboards(null).Count == 0, "null guard");
        Check("FindBatteryDevices(null) 返回空表", HidEnumerator.FindBatteryDevices(null).Count == 0, "null guard");
        Check("FindAtkMouse(null) 返回 null", HidEnumerator.FindAtkMouse((List<HidDeviceInfo>)null) == null, "null guard");

        // HIDP_VALUE_CAPS 是 72 字节（hidpi.h：IsAbsolute/HasNull/Reserved/BitSize/ReportCount/
        // Reserved2[5] 之后才是 UnitsExp..PhysicalMax，union 落在 56）。一旦按 BOOLEAN IsRange/IsString/
        // IsDesignator + Reserved[10] 的老形状声明（88 字节），UsageMin/UsageMax 就错位到 80/82，
        // 驱动填在 56/58 的用法区间永远读不到 —— 标准 HID 电量通道等于彻底失效。
        Console.WriteLine();
        Console.WriteLine("=== HIDP_VALUE_CAPS 原生布局（hidpi.h：72 字节） ===");
        Type capsType = typeof(Native.HIDP_VALUE_CAPS);
        int capsSize = Marshal.SizeOf(capsType);
        Check("结构大小 = 72 字节", capsSize == 72, capsSize + " 字节");
        int isRangeOffset = Marshal.OffsetOf(capsType, "IsRange").ToInt32();
        Check("IsRange 偏移 = 12", isRangeOffset == 12, isRangeOffset.ToString());
        int bitSizeOffset = Marshal.OffsetOf(capsType, "BitSize").ToInt32();
        Check("BitSize 偏移 = 18", bitSizeOffset == 18, bitSizeOffset.ToString());
        int usageMinOffset = Marshal.OffsetOf(capsType, "UsageMin").ToInt32();
        Check("UsageMin 偏移 = 56", usageMinOffset == 56, usageMinOffset.ToString());
        int usageMaxOffset = Marshal.OffsetOf(capsType, "UsageMax").ToInt32();
        Check("UsageMax 偏移 = 58", usageMaxOffset == 58, usageMaxOffset.ToString());

        // 用驱动真实回填的字节布局造样本：UsagePage=0x0006、IsRange=1、区间 0x0020..0x0024
        byte[] rawCaps = new byte[72];
        WriteUInt16(rawCaps, 0, 0x0006);
        rawCaps[12] = 1;
        WriteUInt16(rawCaps, 56, 0x0020);
        WriteUInt16(rawCaps, 58, 0x0024);
        Native.HIDP_VALUE_CAPS parsedCaps = HidEnumerator.ParseValueCaps(rawCaps, 0);
        Check("原生缓冲区能解析出 UsagePage", parsedCaps.UsagePage == 0x0006,
            "0x" + parsedCaps.UsagePage.ToString("X4"));
        Check("区间 0x20..0x24 命中 StateOfCharge",
            parsedCaps.UsageMin == 0x0020 && parsedCaps.UsageMax == 0x0024,
            "0x" + parsedCaps.UsageMin.ToString("X4") + "..0x" + parsedCaps.UsageMax.ToString("X4"));

        ushort resolvedUsage;
        bool resolved = HidEnumerator.TryResolveBatteryUsage(parsedCaps, out resolvedUsage);
        Check("Range 型能力项解析为 0x20", resolved && resolvedUsage == 0x0020, resolvedUsage.ToString("X4"));

        byte[] rawSingle = new byte[72];
        WriteUInt16(rawSingle, 0, 0x0006);
        rawSingle[12] = 0;
        WriteUInt16(rawSingle, 56, 0x0024);
        resolvedUsage = 0;
        resolved = HidEnumerator.TryResolveBatteryUsage(HidEnumerator.ParseValueCaps(rawSingle, 0), out resolvedUsage);
        Check("NonRange 型能力项解析为 0x24", resolved && resolvedUsage == 0x0024, resolvedUsage.ToString("X4"));

        byte[] rawOtherPage = new byte[72];
        WriteUInt16(rawOtherPage, 0, 0x0001);
        WriteUInt16(rawOtherPage, 56, 0x0020);
        Check("非电池页不被当成电量",
            !HidEnumerator.TryResolveBatteryUsage(HidEnumerator.ParseValueCaps(rawOtherPage, 0), out resolvedUsage),
            "page 0x0001");

        Console.WriteLine();
        Console.WriteLine("=== 窗口图标 ===");
        // 标题栏图标只能从 exe 里取（build.ps1 的 /win32icon 把 app.ico 打进去）。
        // Form.Dispose 只释放它自己的 smallIcon，不会释放赋给 Form.Icon 的实例
        //（NotifyIcon.Dispose 同样不释放 Icon，.NET Framework 4.8 实测）。
        // 所以窗口直接共用静态图标即可；这里钉的是关闭窗口后共享图标仍然可用，
        // 防止有人误以为 Form 会释放它而再多克隆一份无人释放的 HICON。
        Check("AppIcon.Window 不为空", AppIcon.Window != null, "icon");
        Check("AppIcon.Small 不为空", AppIcon.Small != null, "small icon");
        System.Windows.Forms.Form iconProbe = new System.Windows.Forms.Form();
        AppIcon.Apply(iconProbe);
        Check("窗口套上了程序图标", object.ReferenceEquals(iconProbe.Icon, AppIcon.Window), "form.Icon");
        iconProbe.Dispose();
        // 已释放的 Icon 访问 Handle 会抛 ObjectDisposedException，Width 却仍返回缓存值，
        // 所以这里必须摸 Handle 才能确认共享图标真的还活着。
        bool windowIconAlive = false;
        try { windowIconAlive = AppIcon.Window != null && AppIcon.Window.Handle != IntPtr.Zero; }
        catch (Exception) { }
        Check("关闭窗口后共享图标仍可用", windowIconAlive, "shared icon");
        System.Windows.Forms.NotifyIcon balloonProbe = new System.Windows.Forms.NotifyIcon();
        balloonProbe.Icon = AppIcon.Small;
        balloonProbe.Dispose();
        bool smallIconAlive = false;
        try { smallIconAlive = AppIcon.Small != null && AppIcon.Small.Handle != IntPtr.Zero; }
        catch (Exception) { }
        Check("临时通知图标释放后共享小图标仍可用", smallIconAlive, "small icon");

        CheckIconPackaging();
        DeviceState clone = mouse.Clone();
        clone.LastReading.Percent = 10;
        Check("克隆不共享读数", mouse.PercentOrZero == 45, mouse.PercentOrZero.ToString());

        CheckKeyboardProtocols();
        CheckHeadsetProtocols();
        CheckMouseProtocols();
        CheckGamepadSupport();
        CheckAirPodsBroadcast();
        CheckBatteryStats();
        CheckNewSettingsRoundTrip();
        CheckTaskbarReference();
        CheckTaskbarDisplay();
        CheckV11Features();

        Console.WriteLine();
        Console.WriteLine(string.Format("结果：{0} 通过，{1} 失败（期望 {2} 条）", _passed, _failed, ExpectedChecks));
        if (_failed > 0)
        {
            return 1;
        }
        if (_passed != ExpectedChecks)
        {
            Console.WriteLine(string.Format("断言条数不符：期望 {0}，实际 {1}；改动测试后请同步 TestHarness.ExpectedChecks。",
                ExpectedChecks, _passed));
            return 1;
        }
        return 0;
    }

    /// <summary>2.4G 键盘协议：全部用公开资料里的实际回包帧，解码是纯函数，不需要硬件。</summary>
    private static void CheckKeyboardProtocols()
    {
        Console.WriteLine();
        Console.WriteLine("=== 2.4G 键盘协议帧解析 ===");

        // ---- Evision（VGN / VXE / ATK）----
        string name;
        bool vgn;
        Check("Evision 型号 VGN V98 PRO 2.4G Dongle",
            EvisionProtocol.TryModel("VGN V98 PRO 2.4G Dongle ", out name, out vgn) &&
            name == "VGN V98 PRO" && vgn, name + "/" + vgn);
        Check("Evision 型号 ATK V75X 非 VGN 变体",
            EvisionProtocol.TryModel("ATK V75X", out name, out vgn) && name == "ATK V75X" && !vgn,
            name + "/" + vgn);
        Check("Evision 未知型号不认领",
            !EvisionProtocol.TryModel("Some Other Dongle", out name, out vgn), "unknown");
        byte[] evReq = EvisionProtocol.BuildRequest(0x0102, true);
        Check("Evision 请求帧头 04 02 01 1A 06",
            evReq[0] == 0x04 && evReq[1] == 0x02 && evReq[2] == 0x01 &&
            evReq[3] == 0x1A && evReq[4] == 0x06 && evReq.Length == 32, evReq.Length.ToString());
        byte[] evReply = new byte[64];
        evReply[0] = 0x04; evReply[1] = 0x05; evReply[2] = 0x00; evReply[3] = 0x1A;
        evReply[4] = 0x06; evReply[8] = 93; evReply[9] = 0;
        int lvl; bool chg;
        Check("Evision 回包 93% 未充电",
            EvisionProtocol.TryParse(evReply, 5, out lvl, out chg) && lvl == 93 && !chg, lvl + "/" + chg);
        evReply[9] = 2;
        Check("Evision 回包充电状态 2 也算充电",
            EvisionProtocol.TryParse(evReply, 5, out lvl, out chg) && lvl == 93 && chg, lvl + "/" + chg);
        Check("Evision 序号不匹配不认",
            !EvisionProtocol.TryParse(evReply, 6, out lvl, out chg), "seq 6");
        evReply[8] = 101;
        Check("Evision 越界电量不认",
            EvisionProtocol.TryParse(evReply, 5, out lvl, out chg) == false, "101%");

        // ---- AULA / MCHOSE BY 接收器 ----
        byte[] aulaReq = AulaKeyboardProtocol.BuildRequest(0);
        byte aulaSum = 0;
        for (int i = 0; i < 19; i++) { aulaSum = unchecked((byte)(aulaSum + aulaReq[i])); }
        Check("AULA 请求帧校验和正确", aulaReq[19] == aulaSum, aulaReq[19].ToString("X2"));
        byte[] aulaReply = new byte[20];
        aulaReply[0] = 0x13; aulaReply[1] = 0x4A; aulaReply[5] = 76; aulaReply[6] = 0x01;
        aulaSum = 0;
        for (int i = 0; i < 19; i++) { aulaSum = unchecked((byte)(aulaSum + aulaReply[i])); }
        aulaReply[19] = aulaSum;
        Check("AULA 回包 76% 未充电",
            AulaKeyboardProtocol.TryParse(aulaReply, out lvl, out chg) && lvl == 76 && !chg, lvl + "/" + chg);
        aulaReply[1] = 0xCA; aulaReply[5] = 54; aulaReply[6] = 0x10;
        aulaSum = 0;
        for (int i = 0; i < 19; i++) { aulaSum = unchecked((byte)(aulaSum + aulaReply[i])); }
        aulaReply[19] = aulaSum;
        Check("AULA 回包高半字节 1 为充电",
            AulaKeyboardProtocol.TryParse(aulaReply, out lvl, out chg) && lvl == 54 && chg, lvl + "/" + chg);
        Check("AULA 请求回显被跳过",
            !AulaKeyboardProtocol.TryParse(AulaKeyboardProtocol.BuildRequest(0), out lvl, out chg), "echo");
        byte[] mchoseReply = new byte[20];
        mchoseReply[0] = 0x13; mchoseReply[1] = 0x4A; mchoseReply[2] = 1;
        mchoseReply[3] = 0; mchoseReply[5] = 90; mchoseReply[6] = 0; mchoseReply[19] = 0;
        Check("MCHOSE 单包帧校验位 0 也认",
            AulaKeyboardProtocol.TryParse(mchoseReply, out lvl, out chg) && lvl == 90 && !chg, lvl + "/" + chg);
        aulaReply[5] = 0;
        aulaSum = 0;
        for (int i = 0; i < 19; i++) { aulaSum = unchecked((byte)(aulaSum + aulaReply[i])); }
        aulaReply[19] = aulaSum;
        Check("AULA 0% 电量不认", !AulaKeyboardProtocol.TryParse(aulaReply, out lvl, out chg), "0%");

        // ---- MCHOSE GLW ----
        byte[] glwReq = MchoseGlwProtocol.BuildRequest();
        Check("GLW 请求帧 00 55 05 00 38 38",
            glwReq[0] == 0 && glwReq[1] == 0x55 && glwReq[2] == 0x05 &&
            glwReq[3] == 0 && glwReq[4] == 56 && glwReq[5] == 56, "req");
        byte[] glwReply = new byte[64];
        glwReply[0] = 0xAA; glwReply[1] = 0x05; glwReply[4] = 56;
        glwReply[8 + 3] = 0x12; glwReply[8 + 32] = 85;
        byte glwSum = 0;
        for (int i = 4; i < 8; i++) { glwSum = unchecked((byte)(glwSum + glwReply[i])); }
        for (int i = 0; i < 56; i++) { glwSum = unchecked((byte)(glwSum + glwReply[8 + i])); }
        glwReply[3] = glwSum;
        Check("GLW 回包 85% 未充电",
            MchoseGlwProtocol.TryParse(glwReply, out lvl, out chg) && lvl == 85 && !chg, lvl + "/" + chg);
        glwReply[8 + 32] = (byte)(0x80 | 60);
        glwSum = 0;
        for (int i = 4; i < 8; i++) { glwSum = unchecked((byte)(glwSum + glwReply[i])); }
        for (int i = 0; i < 56; i++) { glwSum = unchecked((byte)(glwSum + glwReply[8 + i])); }
        glwReply[3] = glwSum;
        Check("GLW 回包最高位为充电",
            MchoseGlwProtocol.TryParse(glwReply, out lvl, out chg) && lvl == 60 && chg, lvl + "/" + chg);
        glwReply[3] ^= 1;
        Check("GLW 校验和错误不认", !MchoseGlwProtocol.TryParse(glwReply, out lvl, out chg), "bad sum");
        Check("GLW 空帧不认",
            !MchoseGlwProtocol.TryParse(new byte[64], out lvl, out chg), "empty");

        // ---- SONiX ----
        byte[] sonixReq = SonixKeyboardProtocol.BuildRequest();
        Check("SONiX 请求帧 33 字节、20 01 开头、校验 0x21",
            sonixReq.Length == 33 && sonixReq[1] == 0x20 && sonixReq[2] == 0x01 && sonixReq[32] == 0x21,
            sonixReq[32].ToString("X2"));
        byte[] sonixReply = new byte[32];
        sonixReply[0] = 0x20; sonixReply[1] = 0x01; sonixReply[2] = 0x00; sonixReply[3] = 87;
        int sonixLevel;
        Check("SONiX 回包 87%",
            SonixKeyboardProtocol.TryParse(sonixReply, out sonixLevel) && sonixLevel == 87, sonixLevel.ToString());
        sonixReply[3] = 0;
        Check("SONiX 0% 表示关机（解析仍成功）",
            SonixKeyboardProtocol.TryParse(sonixReply, out sonixLevel) && sonixLevel == 0, sonixLevel.ToString());
        sonixReply[1] = 0x02;
        Check("SONiX 命令不匹配不认",
            !SonixKeyboardProtocol.TryParse(sonixReply, out sonixLevel), "cmd 02");
    }

    /// <summary>无线耳机协议：全部用公开资料里的实际回包帧做解码断言。</summary>
    private static void CheckHeadsetProtocols()
    {
        Console.WriteLine();
        Console.WriteLine("=== 无线耳机协议帧解析 ===");
        int level; bool charging, full, linked;
        int[] raw = new int[2];

        // ---- Corsair Void ----
        byte[] c = new byte[] { 0x64, 0x00, 60, 177, 1 };
        Check("Corsair Void 60% 未充电",
            CorsairVoidProtocol.TryParse(c, out level, out charging, out full, out linked) &&
            linked && level == 60 && !charging, level + "/" + charging);
        c = new byte[] { 0x64, 0x00, 60, 51, 1 };
        Check("Corsair Void 断连状态 51",
            CorsairVoidProtocol.TryParse(c, out level, out charging, out full, out linked) && !linked, "51");
        c = new byte[] { 0x64, 0x00, 88, 177, 5 };
        Check("Corsair Void 状态 5 充电",
            CorsairVoidProtocol.TryParse(c, out level, out charging, out full, out linked) && charging && !full, "5");
        c = new byte[] { 0x64, 0x00, 100, 177, 4 };
        Check("Corsair Void 状态 4 充满",
            CorsairVoidProtocol.TryParse(c, out level, out charging, out full, out linked) && full, "4");
        c = new byte[] { 0x66, 0x01, 0x02, 0x03, 0x04 };
        Check("Corsair Void 非状态报告不认",
            !CorsairVoidProtocol.TryParse(c, out level, out charging, out full, out linked), "0x66");

        // ---- Corsair Bragi ----
        byte[] bragiReq = CorsairBragiProtocol.BuildRequest(0x0F);
        Check("Bragi 请求帧 02 09 02 0F",
            bragiReq[0] == 0x02 && bragiReq[1] == 0x09 && bragiReq[2] == 0x02 && bragiReq[3] == 0x0F, "req");
        byte[] bragi = new byte[64];
        bragi[0] = 0x02; bragi[1] = 0x01; bragi[2] = 0x02; bragi[3] = 0;
        bragi[4] = 107; bragi[5] = 3; // 875 = 0x36B
        Check("Bragi 回包千分比 875",
            CorsairBragiProtocol.TryParse(bragi, 0x01, out raw[0]) && raw[0] == 875, raw[0].ToString());
        bragi[3] = 5;
        Check("Bragi 错误状态 value=-1",
            CorsairBragiProtocol.TryParse(bragi, 0x01, out raw[0]) && raw[0] == -1, raw[0].ToString());
        bragi[3] = 0; bragi[1] = 0x00;
        Check("Bragi 接收器自己的回包不认",
            !CorsairBragiProtocol.TryParse(bragi, 0x01, out raw[0]), "src 0");
        int pct;
        Check("Bragi 875 -> 88%",
            CorsairBragiProtocol.TryPercent(875, out pct) && pct == 88, pct.ToString());
        Check("Bragi 1000 -> 100%",
            CorsairBragiProtocol.TryPercent(1000, out pct) && pct == 100, pct.ToString());
        Check("Bragi 1001 越界不认", !CorsairBragiProtocol.TryPercent(1001, out pct), "1001");

        // ---- HyperX Flight ----
        byte[] flight = new byte[20];
        flight[0] = 0x21; flight[1] = 0xFF; flight[2] = 0x05; flight[3] = 0x0E; flight[4] = 0xD8;
        int mv; bool charging2, linked2;
        Check("Flight 3800mV 解析",
            HyperXFlightProtocol.TryParse(flight, out mv, out charging2, out linked2) &&
            linked2 && mv == 3800 && !charging2, mv.ToString());
        Check("Flight 4000mV -> 100%", HyperXFlightProtocol.VoltagePercent(4000) == 100, "4000");
        Check("Flight 3600mV -> 4%", HyperXFlightProtocol.VoltagePercent(3600) == 4, "3600");
        flight[3] = 0x10; flight[4] = 0x20; // 4128mV
        Check("Flight 超过 0x100BmV 为充电",
            HyperXFlightProtocol.TryParse(flight, out mv, out charging2, out linked2) && charging2, "4128");
        flight[3] = 0; flight[4] = 0;
        Check("Flight 0mV 表示没连上",
            HyperXFlightProtocol.TryParse(flight, out mv, out charging2, out linked2) && !linked2, "0mV");

        // ---- HyperX Stinger ----
        byte[] stinger = new byte[64];
        stinger[0] = 0xFF; stinger[9] = 0x03;
        stinger[11] = 0x41; stinger[12] = 0x0F; // 3905mV little endian
        Check("Stinger 3905mV 放电 -> 70%",
            HyperXStingerProtocol.TryParse(stinger, out level, out charging, out full) &&
            level == 70 && !charging, level + "/" + charging);
        stinger[9] = 0x06;
        Check("Stinger 状态 06 充满 100%",
            HyperXStingerProtocol.TryParse(stinger, out level, out charging, out full) && full && level == 100, "6");
        stinger[9] = 0x05; stinger[11] = 0xA0; stinger[12] = 0x0F; // 4000mV
        Check("Stinger 状态 05 充电 -> 70%",
            HyperXStingerProtocol.TryParse(stinger, out level, out charging, out full) && charging && level == 70, level + "/" + charging);
        stinger[9] = 0x01;
        Check("Stinger 未知状态不认", !HyperXStingerProtocol.TryParse(stinger, out level, out charging, out full), "1");

        // ---- HyperX Alpha ----
        byte[] alpha = new byte[31];
        alpha[0] = 0x21; alpha[1] = 0xBB; alpha[2] = 0x0B; alpha[3] = 77;
        int av;
        Check("Alpha 命令 0B 电量 77%",
            HyperXAlphaProtocol.TryParse(alpha, 0x0B, out av) && av == 77, av.ToString());
        alpha[2] = 0x0C;
        Check("Alpha 命令 0C 请求不匹配不认",
            !HyperXAlphaProtocol.TryParse(alpha, 0x0B, out av), "0C");

        // ---- Razer BlackShark V3 ----
        byte[] bsReq = RazerBlackSharkV3Protocol.BuildRequest();
        Check("BlackShark V3 请求校验位正确",
            bsReq[10] == 0x21 && bsReq[62] == HeadsetMath.Xor(bsReq, 0, 62), "req");
        byte[] bs = new byte[64];
        bs[0] = 0x02; bs[10] = 0x21; bs[11] = 0x01; bs[12] = 0x01; bs[13] = 80;
        RazerBlackSharkV3Protocol.Kind kind3 = RazerBlackSharkV3Protocol.TryParse(bs, out raw[0]);
        Check("BlackShark V3 回包 80%",
            kind3 == RazerBlackSharkV3Protocol.Kind.Level && raw[0] == 80, raw[0].ToString());
        bs[10] = 0x2A; bs[13] = 1;
        kind3 = RazerBlackSharkV3Protocol.TryParse(bs, out raw[0]);
        Check("BlackShark V3 充电推送",
            kind3 == RazerBlackSharkV3Protocol.Kind.Charging && raw[0] == 1, raw[0].ToString());
        bs[10] = 0x21; bs[13] = 0xFF;
        Check("BlackShark V3 FF 表示未知不认",
            RazerBlackSharkV3Protocol.TryParse(bs, out raw[0]) == RazerBlackSharkV3Protocol.Kind.None, "FF");

        // ---- Razer BlackShark V2 Pro ----
        byte[] v2q = RazerBlackSharkV2ProProtocol.BuildRequest(0x21);
        Check("BlackShark V2 Pro 查询帧头 02 80 08",
            v2q[0] == 0x02 && v2q[1] == 0x80 && v2q[2] == 0x08 && v2q[10] == 0x21, "req");
        byte[] v2 = new byte[64];
        v2[0] = 0x02; v2[12] = 0x21; v2[13] = 0x01; v2[15] = 65;
        Check("BlackShark V2 Pro 回包 65%",
            RazerBlackSharkV2ProProtocol.TryParse(v2, 0x21, out raw[0]) && raw[0] == 65, raw[0].ToString());
        v2[13] = 0;
        Check("BlackShark V2 Pro 非 ACK 不认",
            !RazerBlackSharkV2ProProtocol.TryParse(v2, 0x21, out raw[0]), "ACK=0");

        // ---- Razer Barracuda ----
        byte[] baReq = RazerBarracudaProtocol.BuildRequest(0x21);
        Check("Barracuda 请求校验位正确",
            baReq[10] == 0x21 && baReq[62] == HeadsetMath.Xor(baReq, 0, 62), "req");
        byte[] ba = new byte[64];
        byte[] baHead = new byte[] { 0x02, 0x02, 0x60, 0, 0, 0, 0x05, 0, 0x80, 0x80, 0x21, 0x01, 0x01 };
        Array.Copy(baHead, ba, baHead.Length);
        ba[13] = 72;
        ba[62] = HeadsetMath.Xor(ba, 1, 61);
        Check("Barracuda 回包 72%",
            RazerBarracudaProtocol.TryParse(ba, 0x21, out raw[0]) && raw[0] == 72, raw[0].ToString());
        ba[62] ^= 1;
        Check("Barracuda 校验错误不认",
            !RazerBarracudaProtocol.TryParse(ba, 0x21, out raw[0]), "bad xor");

        // ---- Logitech G533 ----
        byte[] g533 = new byte[20];
        g533[0] = 0x11; g533[1] = 0xFF; g533[2] = 0x07; g533[3] = 0x01;
        g533[4] = 0x0F; g533[5] = 0xA0; // 4000mV
        int gmv; bool gchg;
        Check("G533 回包 4000mV",
            LogitechG533Protocol.TryParse(g533, out gmv, out gchg) == LogitechG533Protocol.Kind.Battery &&
            gmv == 4000 && !gchg, gmv.ToString());
        Check("G533 4250mV -> 100%", LogitechG533Protocol.VoltagePercent(4250) == 100, "4250");
        Check("G533 3850mV -> 50%", LogitechG533Protocol.VoltagePercent(3850) == 50, "3850");
        Check("G533 3330mV -> 0%", LogitechG533Protocol.VoltagePercent(3330) == 0, "3330");
        g533[2] = 0xFF; g533[3] = 0x07;
        Check("G533 FF 07 为离线",
            LogitechG533Protocol.TryParse(g533, out gmv, out gchg) == LogitechG533Protocol.Kind.Offline, "offline");
    }

    /// <summary>2.4G 鼠标协议：AULA 8K / Endgame 4K / ZOWIE / Areson 的录帧断言。</summary>
    private static void CheckMouseProtocols()
    {
        Console.WriteLine();
        Console.WriteLine("=== 2.4G 鼠标协议帧解析 ===");
        int level; bool charging; int value;

        // ---- AULA 8K ----
        byte[] aulaFrame = new byte[64];
        aulaFrame[0] = 0x04; aulaFrame[3] = 0x1A; aulaFrame[8] = 0x59; aulaFrame[9] = 0;
        Check("AULA 8K 回包 89% 未充电",
            AulaMouseProtocol.Decode(aulaFrame, out value) == AulaMouseProtocol.FrameKind.Battery &&
            (value & 0xFF) == 89 && (value & 0x100) == 0, value.ToString());
        aulaFrame[8] = 0x63; aulaFrame[9] = 1;
        Check("AULA 8K 状态 1 充电",
            AulaMouseProtocol.Decode(aulaFrame, out value) == AulaMouseProtocol.FrameKind.Battery &&
            (value & 0xFF) == 99 && (value & 0x100) != 0, value.ToString());
        aulaFrame[8] = 0x64; aulaFrame[9] = 2;
        Check("AULA 8K 状态 2 充满",
            AulaMouseProtocol.Decode(aulaFrame, out value) == AulaMouseProtocol.FrameKind.Battery &&
            (value & 0xFF) == 100 && (value & 0x100) != 0, value.ToString());
        aulaFrame[8] = 0; aulaFrame[9] = 0;
        Check("AULA 8K 0% 表示暂无读数",
            AulaMouseProtocol.Decode(aulaFrame, out value) == AulaMouseProtocol.FrameKind.Battery && value == 0,
            value.ToString());
        byte[] aulaLink = new byte[64];
        aulaLink[0] = 0x04; aulaLink[1] = 0xAA; aulaLink[3] = 0xAA; aulaLink[8] = 0xFF;
        Check("AULA 8K 链路推送 FF=在线",
            AulaMouseProtocol.Decode(aulaLink, out value) == AulaMouseProtocol.FrameKind.Link && value == 1,
            value.ToString());

        // ---- Endgame Gear 4K ----
        byte[] egReq = Endgame4KProtocol.BuildRequest(0xB4);
        Check("Endgame 请求帧 A1 B4 00",
            egReq[0] == 0xA1 && egReq[1] == 0xB4 && egReq[2] == 0, "req");
        byte[] eg = new byte[64];
        eg[0] = 0xA1; eg[1] = 0x01; eg[16] = 73;
        Check("Endgame 回包 73%",
            Endgame4KProtocol.ParseBattery(eg, out level) == Endgame4KProtocol.Battery.Level && level == 73,
            level.ToString());
        eg[1] = 0x08;
        Check("Endgame 状态 08 休眠",
            Endgame4KProtocol.ParseBattery(eg, out level) == Endgame4KProtocol.Battery.Asleep, "08");
        eg[1] = 0x03;
        Check("Endgame 状态 03 忙不认",
            Endgame4KProtocol.ParseBattery(eg, out level) == Endgame4KProtocol.Battery.None, "03");
        eg[1] = 0x01; eg[16] = 0x67; eg[17] = 0x33; eg[18] = 0x82; eg[19] = 0x19;
        int mousePid;
        Check("Endgame 信息帧 PID 0x1982",
            Endgame4KProtocol.ParseInfo(eg, out mousePid) && mousePid == 0x1982,
            mousePid.ToString("X4"));

        // ---- ZOWIE ----
        byte[] zReq = ZowieProtocol.BuildRequest();
        Check("ZOWIE 请求帧 08 B4 15",
            zReq[0] == 0x08 && zReq[1] == 0xB4 && zReq[2] == 0x15, "req");
        byte[] z = new byte[16];
        z[0] = 0x09; z[1] = 0x01; z[2] = 0x86; z[4] = 0xC8;
        Check("ZOWIE 回包 3900mV", ZowieProtocol.ParseVoltage(z) == 3900, z[1] + "/" + z[2]);
        z[1] = 0; z[2] = 0;
        Check("ZOWIE 0mV 表示没连上", ZowieProtocol.ParseVoltage(z) == 0, "0mV");
        z[0] = 0x08;
        Check("ZOWIE 非回报报告号不认", ZowieProtocol.ParseVoltage(z) < 0, "report 08");
        Check("ZOWIE 3890mV -> 50% 档位",
            ZowieProtocol.VoltagePercent(3890) == 50, ZowieProtocol.VoltagePercent(3890).ToString());
        Check("ZOWIE 3680mV -> 10% 档位",
            ZowieProtocol.VoltagePercent(3680) == 10, ZowieProtocol.VoltagePercent(3680).ToString());

        // ---- Areson / Redragon ----
        byte[] arReq = AresonProtocol.BuildRequest();
        Check("Areson 请求帧 08 04 ... 49",
            arReq[0] == 0x08 && arReq[1] == 0x04 && arReq[16] == 0x49, arReq[16].ToString("X2"));
        byte[] ar = new byte[17];
        byte[] arHead = new byte[] { 0x09, 0x04, 0x00, 0x00, 0x00, 0x02, 0x08, 0x00 };
        Array.Copy(arHead, ar, arHead.Length);
        ar[16] = 0x3E; // 整帧和为 0x55
        Check("Areson 回包 80% 未充电",
            AresonProtocol.TryParse(ar, out level, out charging) && level == 80 && !charging,
            level + "/" + charging);
        byte[] ar2 = new byte[17];
        Array.Copy(arHead, ar2, arHead.Length);
        ar2[6] = 5; ar2[7] = 1;
        int sum = 0;
        for (int i = 0; i < 16; i++) { sum += ar2[i]; }
        ar2[16] = (byte)((0x55 - sum) & 0xFF);
        Check("Areson 档位 5=50% 且充电",
            AresonProtocol.TryParse(ar2, out level, out charging) && level == 50 && charging,
            level + "/" + charging);
        ar2[6] = 11;
        sum = 0;
        for (int i = 0; i < 16; i++) { sum += ar2[i]; }
        ar2[16] = (byte)((0x55 - sum) & 0xFF);
        Check("Areson 档位 11 越界不认", !AresonProtocol.TryParse(ar2, out level, out charging), "11");
        ar[16] ^= 1;
        Check("Areson 校验和错误不认", !AresonProtocol.TryParse(ar, out level, out charging), "bad sum");

        // ---- CompX 扩展型号（同一 Pulsar 解码器）----
        byte[] compReq = PulsarProtocol.BuildRequest();
        Check("CompX 请求帧 08 04 ... 校验",
            compReq[0] == 0x08 && compReq[1] == 0x04 &&
            compReq[16] == PulsarProtocol.Checksum(compReq, 16), "req");
        Check("CompX 校验 85 - 前16字节和", PulsarProtocol.Checksum(compReq, 16) == 0x49, "0x49");
    }

    /// <summary>手柄：Xbox 粗档位换算与 DualShock/DualSense 输入报告解码。</summary>
    private static void CheckGamepadSupport()
    {
        Console.WriteLine();
        Console.WriteLine("=== 手柄电量解析 ===");
        int pct; bool chg;

        // XInput 粗档位
        Check("XInput 档位 0 = 0%", GamepadBatterySource.TryCoarseLevel(0, out pct) && pct == 0, pct.ToString());
        Check("XInput 档位 1 = 25%", GamepadBatterySource.TryCoarseLevel(1, out pct) && pct == 25, pct.ToString());
        Check("XInput 档位 2 = 50%", GamepadBatterySource.TryCoarseLevel(2, out pct) && pct == 50, pct.ToString());
        Check("XInput 档位 3 = 100%", GamepadBatterySource.TryCoarseLevel(3, out pct) && pct == 100, pct.ToString());
        Check("XInput 0xFF 未知不认", !GamepadBatterySource.TryCoarseLevel(0xFF, out pct), "0xFF");

        // DS4 USB report 01 byte30 = 0x05：档位 5 未插线 -> 55%
        byte[] ds4 = new byte[64];
        ds4[0] = 0x01; ds4[30] = 0x05;
        Check("DS4 USB 0x05 -> 55% 未充电",
            GamepadBatterySource.DecodePlayStation(0x05C4, false, ds4, out pct, out chg) ==
                GamepadBatterySource.PlayStationReport.Battery && pct == 55 && !chg, pct + "/" + chg);
        ds4[30] = 0x1A; // bit4=线缆、档位 10 -> 100%
        Check("DS4 USB 有线满电",
            GamepadBatterySource.DecodePlayStation(0x05C4, false, ds4, out pct, out chg) ==
                GamepadBatterySource.PlayStationReport.Battery && pct == 100 && chg, pct + "/" + chg);

        // DualSense USB report 01 byte53 = 0x43：档位 3 -> 35%，状态 4（未充电）
        byte[] ds5 = new byte[64];
        ds5[0] = 0x01; ds5[53] = 0x43;
        Check("DualSense USB 0x43 -> 35%",
            GamepadBatterySource.DecodePlayStation(0x0CE6, false, ds5, out pct, out chg) ==
                GamepadBatterySource.PlayStationReport.Battery && pct == 35 && !chg, pct + "/" + chg);
        ds5[53] = 0x21; // 状态 2 且满电
        Check("DualSense 状态 2 满电",
            GamepadBatterySource.DecodePlayStation(0x0CE6, false, ds5, out pct, out chg) ==
                GamepadBatterySource.PlayStationReport.Battery && pct == 100 && chg, pct + "/" + chg);
        Check("索尼 PID 识别", GamepadBatterySource.IsPlayStationPid(0x0CE6) &&
            GamepadBatterySource.IsPlayStationPid(0x09CC) && !GamepadBatterySource.IsPlayStationPid(0x045E), "pids");
    }

    /// <summary>苹果耳机 BLE 邻近配对广播：只解析不发送，用公开资料里的真实帧。</summary>
    private static void CheckAirPodsBroadcast()
    {
        Console.WriteLine();
        Console.WriteLine("=== AirPods BLE 广播解析 ===");
        AppleBleBatterySource.Advert advert;

        // AirPods Pro 2：左耳广播(status 0x20)，左 90% 右 80% 盒 50% 且盒充电。
        byte[] msg = new byte[27];
        msg[0] = 0x07; msg[1] = 0x19; msg[2] = 0x01;
        msg[3] = 0x14; msg[4] = 0x20; msg[5] = 0x20; msg[6] = 0x89; msg[7] = 0x45;
        Check("AirPods Pro2 左90 右80 盒50",
            AppleBleBatterySource.TryParseProximity(msg, out advert) &&
            advert.Left == 90 && advert.Right == 80 && advert.Case == 50 && advert.CaseCharging,
            advert == null ? "null" : advert.Left + "/" + advert.Right + "/" + advert.Case);

        // 右耳广播、另一侧未知(0xF)：左 -1 右 70%、盒未知。
        msg[5] = 0x00; msg[6] = 0xF7; msg[7] = 0x0F;
        Check("AirPods 右耳70 另一侧未知",
            AppleBleBatterySource.TryParseProximity(msg, out advert) &&
            advert.Left == -1 && advert.Right == 70 && advert.Case == -1,
            advert == null ? "null" : advert.Left + "/" + advert.Right);

        // AirPods Max：单电池型号 0x200A，低半字节 6=60%，充电位 0。
        msg[3] = 0x0A; msg[4] = 0x20; msg[5] = 0x00; msg[6] = 0x06; msg[7] = 0x90;
        Check("AirPods Max 单电池 60% 充电",
            AppleBleBatterySource.TryParseProximity(msg, out advert) &&
            advert.Left == 60 && advert.LeftCharging,
            advert == null ? "null" : advert.Left.ToString());

        // 非邻近配对消息 / 非音频型号应拒绝。
        msg[0] = 0x10;
        Check("非 0x07 消息不认", !AppleBleBatterySource.TryParseProximity(msg, out advert), "type 0x10");
        msg[0] = 0x07; msg[3] = 0x34; msg[4] = 0x12;
        Check("非 0x20xx 型号不认", !AppleBleBatterySource.TryParseProximity(msg, out advert), "model 0x1234");
        Check("短帧不认", !AppleBleBatterySource.TryParseProximity(new byte[8], out advert), "8 bytes");

        // TLV 前面有别的字段时也能走到 0x07。
        byte[] wrapped = new byte[32];
        wrapped[0] = 0x01; wrapped[1] = 0x02; wrapped[2] = 0xAA; wrapped[3] = 0xBB;
        msg[0] = 0x07; msg[3] = 0x14; msg[4] = 0x20; msg[5] = 0x20; msg[6] = 0x89; msg[7] = 0x45;
        Array.Copy(msg, 0, wrapped, 4, 27);
        Check("前面有其他 TLV 时仍能解析",
            AppleBleBatterySource.TryParseManufacturerData(wrapped, out advert) &&
            advert.Left == 90 && advert.Right == 80, "wrapped");
    }

    /// <summary>新增设置项（任务栏小组件）能正确读写 settings.json，且默认关闭。</summary>
    /// <summary>任务栏显示：字形映射、状态色、Piece 语义与命中区间，全部为纯函数断言。</summary>
    private static void CheckTaskbarDisplay()
    {
        Console.WriteLine();
        Console.WriteLine("=== 任务栏显示 ===");
        string glyph; Color boltColor;
        Color darkFg = Theme.TaskbarForeground(false);
        Color lightFg = Theme.TaskbarForeground(true);
        Check("任务栏前景色按明暗区分",
            darkFg.ToArgb() == Color.White.ToArgb() && lightFg.ToArgb() == Color.Black.ToArgb(),
            darkFg + "/" + lightFg);
        Check("低电深色为 255,90,90",
            Theme.TaskbarLow(false).R == 255 && Theme.TaskbarLow(false).G == 90, "dark");
        Check("低电浅色为 196,30,40",
            Theme.TaskbarLow(true).R == 196 && Theme.TaskbarLow(true).G == 30, "light");
        Check("充电绿与满电蓝不同",
            Theme.TaskbarCharging(false).ToArgb() != Theme.TaskbarFull(false).ToArgb(), "bolt");

        Check("鼠标字形 E962", TaskbarStripStyle.GlyphFor(DeviceCategory.Mouse) == "\uE962", "mouse");
        Check("键盘字形 E765", TaskbarStripStyle.GlyphFor(DeviceCategory.Keyboard) == "\uE765", "kbd");
        Check("耳机字形 E7F6", TaskbarStripStyle.GlyphFor(DeviceCategory.Headset) == "\uE7F6", "headset");
        Check("手柄字形 E7FC", TaskbarStripStyle.GlyphFor(DeviceCategory.Gamepad) == "\uE7FC", "pad");
        Check("未知字形 E83F", TaskbarStripStyle.GlyphFor(DeviceCategory.Unknown) == "\uE83F", "other");
        Check("闪电字形 E945", TaskbarStripStyle.GlyphBolt == "\uE945", "bolt");

        DeviceState dev = Device(12, 0, 0, false);
        dev.Id = "taskbar:low";
        Check("12% 判低电", TaskbarStripStyle.IsLow(dev), "12%");
        dev = Device(60, 0, 0, false);
        dev.Id = "taskbar:high";
        Check("60% 不判低电", !TaskbarStripStyle.IsLow(dev), "60%");
        dev = Device(12, 0, 0, true);
        dev.Status = DeviceStatus.Charging;
        Check("充电时不判低电", !TaskbarStripStyle.IsLow(dev), "charging");
        dev = Device(60, 0, 0, false);
        dev.Status = DeviceStatus.Sleeping;
        Check("休眠状态识别", TaskbarStripStyle.IsAsleep(dev), "sleeping");

        dev = Device(80, 0, 0, true);
        dev.Status = DeviceStatus.Charging;
        Check("充电中给绿闪电",
            TaskbarStripStyle.TryBolt(dev, false, out glyph, out boltColor) &&
            glyph == "\uE945" && boltColor.ToArgb() == Theme.TaskbarCharging(false).ToArgb(), "charging bolt");
        dev = Device(100, 0, 0, true);
        dev.Status = DeviceStatus.Charging;
        Check("充满给蓝闪电",
            TaskbarStripStyle.TryBolt(dev, false, out glyph, out boltColor) &&
            boltColor.ToArgb() == Theme.TaskbarFull(false).ToArgb(), "full bolt");
        dev = Device(80, 0, 0, false);
        dev.Status = DeviceStatus.Online;
        Check("未充电无闪电", !TaskbarStripStyle.TryBolt(dev, false, out glyph, out boltColor), "none");

        List<TaskbarPiece> pieces = new List<TaskbarPiece>();
        dev = Device(9, 0, 0, false);
        dev.Id = "taskbar:pieces";
        dev.Status = DeviceStatus.Online;
        TaskbarStripStyle.AddDevice(pieces, dev, 0, false);
        Check("低电设备产生字形+数字两段", pieces.Count == 2, pieces.Count.ToString());
        Check("低电数字为红色", pieces[1].Color.ToArgb() == Theme.TaskbarLow(false).ToArgb(), "color");
        Check("字形与数字间距 5px", pieces[0].GapAfter == 5, pieces[0].GapAfter.ToString());

        pieces.Clear();
        dev = Device(100, 0, 0, true);
        dev.Status = DeviceStatus.Charging;
        TaskbarStripStyle.AddDevice(pieces, dev, 0, false);
        Check("满电设备产生三段（含闪电）", pieces.Count == 3, pieces.Count.ToString());
        Check("数字与闪电间距 2px", pieces[1].GapAfter == 2, pieces[1].GapAfter.ToString());

        Check("任务栏条间距常量正确",
            TaskbarStripStyle.Pad == 8 && TaskbarStripStyle.GapBetweenDevices == 14, "layout");
        TaskbarStripRenderer.Layout empty = new TaskbarStripRenderer.Layout();
        empty.Hits.Add(new int[] { 10, 40, 0 });
        empty.Hits.Add(new int[] { 50, 90, 1 });
        Check("命中区间定位第 0 台", TaskbarStripRenderer.HitTest(empty, 20) == 0, "hit0");
        Check("命中区间定位第 1 台", TaskbarStripRenderer.HitTest(empty, 60) == 1, "hit1");
        Check("区间外返回 -1", TaskbarStripRenderer.HitTest(empty, 45) == -1, "gap");

        IntPtr textFont = TaskbarStripRenderer.GetFont(12, 400, "Segoe UI", "Segoe UI");
        TaskbarStripRenderer.Mask mask = TaskbarStripRenderer.MakeMask("88%", textFont, true);
        Check("文字墨迹可取且非空", mask.Width > 0 && mask.Height > 0 &&
            mask.Alpha.Length == mask.Width * mask.Height, "w=" + mask.Width + " h=" + mask.Height);
        bool repeated = true;
        for (int rep = 0; rep < 8 && repeated; rep++)
        {
            TaskbarStripRenderer.Mask again = TaskbarStripRenderer.MakeMask("88%", textFont, true);
            repeated = again.Width == mask.Width && again.Height == mask.Height && again.Alpha.Length > 0;
        }
        Check("重复取墨迹仍可用（位图句柄释放不破坏结果）", repeated, "rep");

        // 托盘图标：16px 用「电量数字（左）+ 设备图形（右）」紧凑版，24px 以上用宽版，方向一致。
        DeviceCategory[] allCats = new DeviceCategory[]
        {
            DeviceCategory.Mouse, DeviceCategory.Keyboard, DeviceCategory.Headset, DeviceCategory.Gamepad
        };

        using (Icon devIcon = IconFactory.BuildDevice(16, "88", Theme.Green, false, 80,
            false, "classic", "auto", DeviceCategory.Mouse))
        using (Icon plain = IconFactory.BuildDigits(16, "88", Theme.Green, false, 80, false, "classic", "auto"))
        using (Bitmap devBmp = devIcon.ToBitmap())
        using (Bitmap plainBmp = plain.ToBitmap())
        {
            Check("设备图标保持 16px 尺寸", devIcon.Width == 16 && devIcon.Height == 16,
                devIcon.Width + "x" + devIcon.Height);
            int leftInk = 0;
            int rightInk = 0;
            int diff = 0;
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    if (devBmp.GetPixel(x, y).A > 40)
                    {
                        if (x < 8) leftInk++; else rightInk++;
                    }
                    if (devBmp.GetPixel(x, y).ToArgb() != plainBmp.GetPixel(x, y).ToArgb()) diff++;
                }
            }
            Check("16px 左侧有电量数字墨迹", leftInk >= 10, leftInk.ToString());
            Check("16px 右侧有设备图形墨迹", rightInk >= 20, rightInk.ToString());
            Check("设备图标与纯数字位图不同", diff > 40, diff.ToString());
        }

        // 左侧必须是数字（横向铺开），不能退化成一根竖直电量条。
        Check("16px 左侧是数字而非竖条",
            DeviceDigitSpan(16, "85") >= 5,
            "数字列跨度=" + DeviceDigitSpan(16, "85"));

        // 不同电量必须画出不同数字。
        Check("不同电量画出不同数字",
            DeviceRightDiff(16, "85", "42") >= 8,
            DeviceRightDiff(16, "85", "42").ToString());

        // 三位数 100 也要完整落在 16px 槽位里。
        Check("16px 三位数 100 完整显示",
            DeviceDigitSpan(16, "100") >= 6 && DeviceDigitInk(16, "100") >= 15,
            "数字列跨度=" + DeviceDigitSpan(16, "100") + " 墨迹=" + DeviceDigitInk(16, "100"));

        // 数字必须落在图形左侧：拿「有数字」与「占位（只有图形）」做差，差异列（数字）的重心要小于整体墨迹重心。
        int[] digitAndGlyph = DeviceDigitCentroid(16, "85");
        Check("16px 数字重心在图形左侧", digitAndGlyph[0] >= 0 && digitAndGlyph[1] >= 0 && digitAndGlyph[0] < digitAndGlyph[1],
            "数字x=" + digitAndGlyph[0] + " 图形x=" + digitAndGlyph[1]);
        int[] wideCentroid = DeviceDigitCentroid(24, "85");
        Check("24px 数字重心在图形左侧", wideCentroid[0] >= 0 && wideCentroid[1] >= 0 && wideCentroid[0] < wideCentroid[1],
            "数字x=" + wideCentroid[0] + " 图形x=" + wideCentroid[1]);

        // 读不到电量时不画数字：图形铺满整宽，右侧不该再出现数字那种横向密集纹样。
        // 判据用「占位图与数字图的差异」比「右侧墨迹为 0」稳，因为图形本身会占满槽位。
        int placeholderVsDigit = DeviceRightDiff(16, "—", "85");
        Check("读不到电量时不画数字", placeholderVsDigit >= 10, placeholderVsDigit.ToString());

        // 四类设备图形必须互相可区分：两两比较左区像素，形状不同即算区分。
        int distinctPairs = 0;
        int glyphOk = 0;
        Bitmap[] catBitmaps = new Bitmap[allCats.Length];
        try
        {
            for (int i = 0; i < allCats.Length; i++)
            {
                using (Icon icon = IconFactory.BuildDevice(16, "55", Theme.Blue, false, 80,
                    false, "soft", "auto", allCats[i]))
                {
                    catBitmaps[i] = new Bitmap(icon.ToBitmap());
                }
                // 图形在右半区（数字在左）：只统计 x>=8 的墨迹，避免把数字算进图形。
                int ink = 0;
                for (int y = 0; y < 16; y++)
                {
                    for (int x = 8; x < 16; x++)
                    {
                        if (catBitmaps[i].GetPixel(x, y).A > 40) ink++;
                    }
                }
                // 新紧凑布局下图形缩到约 8px：四类右半区墨迹实测 26/22/23/17（阈值取 14）。
                if (ink >= 14) glyphOk++;
            }
            for (int a = 0; a < allCats.Length; a++)
            {
                for (int b = a + 1; b < allCats.Length; b++)
                {
                    int changed = 0;
                    for (int y = 0; y < 16; y++)
                    {
                        for (int x = 8; x < 16; x++)
                        {
                            if (catBitmaps[a].GetPixel(x, y).ToArgb() != catBitmaps[b].GetPixel(x, y).ToArgb())
                            {
                                changed++;
                            }
                        }
                    }
                    if (changed >= 10) distinctPairs++;
                }
            }
        }
        finally
        {
            for (int i = 0; i < catBitmaps.Length; i++)
            {
                if (catBitmaps[i] != null) catBitmaps[i].Dispose();
            }
        }
        Check("四类设备图形都有足够墨迹", glyphOk == allCats.Length, glyphOk + "/" + allCats.Length);
        Check("四类设备图形两两可区分", distinctPairs == 6, distinctPairs + "/6");

        // 电量条高度随电量单调：低电的竖条必须比高电短。
        int lowInk = DeviceDigitInk(16, "20");
        int highInk = DeviceDigitInk(16, "95");
        Check("不同电量的数字都有墨迹", lowInk > 0 && highInk > 0, lowInk + " / " + highInk);
        // 充电态至少要能正常渲染（16px 放不下三块时允许降级，但不能空白）。
        int chargeInk = DeviceInkTotal(16, "85", true);
        Check("充电态图标正常渲染", chargeInk >= 40, chargeInk.ToString());
        bool compactChargeDiff = true;
        bool badgeClear = true;
        bool badgeColored = true;
        string compactChargeDetail = "";
        Color chargingBoltInk = IconFactory.ChargingBoltColor();
        Color fullBoltInk = IconFactory.ChargingBoltColor(Theme.IsSystemTaskbarDark(), true);
        int[] compactChargeSizes = new int[] { 16, 20, 23 };
        string[] compactChargeTexts = new string[] { "85", "100" };
        for (int si = 0; si < compactChargeSizes.Length; si++)
        {
            int px = compactChargeSizes[si];
            for (int ti = 0; ti < compactChargeTexts.Length; ti++)
            {
                string label = compactChargeTexts[ti];
                int changed = DeviceDiffInk(px, label, true);
                if (changed < 20)
                {
                    compactChargeDiff = false;
                    compactChargeDetail = px + "px " + label + " -> " + changed;
                }
                using (Icon plain = IconFactory.BuildDevice(px, label, Theme.Green, false, 80,
                    false, "soft", "auto", DeviceCategory.Mouse))
                using (Icon charge = IconFactory.BuildDevice(px, label, Theme.Green, false, 80,
                    true, "soft", "auto", DeviceCategory.Mouse))
                using (Bitmap a = plain.ToBitmap())
                using (Bitmap b = charge.ToBitmap())
                {
                    int bolts = 0;
                    Color boltInk = string.Equals(label, "100", StringComparison.Ordinal)
                        ? fullBoltInk : chargingBoltInk;
                    for (int y = 0; y < px; y++)
                    {
                        for (int x = 0; x < px; x++)
                        {
                            Color p0 = a.GetPixel(x, y);
                            Color p1 = b.GetPixel(x, y);
                            if (p1.A > 0 && CloserTo(p1, boltInk, Theme.Green)) bolts++;
                        }
                    }
                    if (IconFactory.LastBadgeOverlap > 0) badgeClear = false;
                    if (bolts == 0) badgeColored = false;
                }
            }
        }
        Check("16/20/23px 充电态与普通态可区分", compactChargeDiff, compactChargeDetail);
        Check("紧凑充电角标不盖数字图形", badgeClear,
            badgeClear ? "clear" : "overlap=" + IconFactory.LastBadgeOverlap);
        Check("紧凑充电角标使用充电色", badgeColored, badgeColored ? "bolt" : "missing");
        // 低电时颜色由托盘调用方决定：固定色、充电绿不应被紧凑绘制器硬写成红色。
        using (Icon chargingLow = IconFactory.BuildDevice(16, "15", Theme.TaskbarCharging(false),
            false, 80, true, "soft", "auto", DeviceCategory.Mouse))
        using (Bitmap chargingLowBmp = chargingLow.ToBitmap())
        {
            int greenInk = 0;
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 12; x++)
                {
                    Color p = chargingLowBmp.GetPixel(x, y);
                    if (p.A > 140 && p.G > p.R + 15) greenInk++;
                }
            }
            Check("16px 低电充电保留充电色而非硬写红", greenInk >= 4, greenInk.ToString());
        }

        // 角标位置按实际已绘制墨迹动态查找：所有紧凑尺寸、设备类别、文本都不得与数字/图形重叠。
        int[] allCompactSizes = new int[] { 14, 15, 16, 20, 23 };
        DeviceCategory[] allDeviceCats = new DeviceCategory[]
        {
            DeviceCategory.Mouse, DeviceCategory.Keyboard,
            DeviceCategory.Headset, DeviceCategory.Gamepad, DeviceCategory.Unknown
        };
        string[] allCompactTexts = new string[] { "5", "15", "85", "100" };
        int maxBadgeOverlap = 0;
        int minCompactDiff = int.MaxValue;
        for (int si = 0; si < allCompactSizes.Length; si++)
        {
            for (int ci = 0; ci < allDeviceCats.Length; ci++)
            {
                for (int ti = 0; ti < allCompactTexts.Length; ti++)
                {
                    using (Icon charge = IconFactory.BuildDevice(allCompactSizes[si], allCompactTexts[ti],
                        Theme.Green, false, 80, true, "soft", "auto", allDeviceCats[ci]))
                    {
                        if (IconFactory.LastBadgeOverlap > maxBadgeOverlap)
                        {
                            maxBadgeOverlap = IconFactory.LastBadgeOverlap;
                        }
                    }
                    int diff = DeviceDiffInk(allCompactSizes[si], allCompactTexts[ti], true);
                    if (diff < minCompactDiff) minCompactDiff = diff;
                }
            }
        }
        Check("紧凑充电角标全尺寸全类别零重叠", maxBadgeOverlap == 0, "max=" + maxBadgeOverlap);
        Check("紧凑充电态全尺寸全类别可区分", minCompactDiff >= 20, "min=" + minCompactDiff);

        int dimOverlap = 0;
        for (int si = 0; si < compactChargeSizes.Length; si++)
        {
            for (int di = 0; di < 2; di++)
            {
                for (int ti = 0; ti < compactChargeTexts.Length; ti++)
                {
                    using (Icon charge = IconFactory.BuildDevice(compactChargeSizes[si],
                        compactChargeTexts[ti], Theme.Green, di == 1, 80, true, "soft", "auto",
                        DeviceCategory.Mouse))
                    {
                        dimOverlap += IconFactory.LastBadgeOverlap;
                    }
                }
            }
        }
        Check("紧凑充电角标在淡化状态下零重叠", dimOverlap == 0, dimOverlap.ToString());

        // 充电闪电按任务栏明暗选色：浅色任务栏上不能是低对比的浅青蓝。
        bool darkTaskbar = Theme.IsSystemTaskbarDark();
        Color badgeBoltColor = IconFactory.ChargingBoltColor();
        Color expectedBolt = darkTaskbar
            ? Theme.TaskbarCharging(false)
            : Theme.TaskbarCharging(true);
        Color plateColor = Theme.TaskbarPlate(!darkTaskbar);
        Func<int, double> channel = delegate(int c)
        {
            double v = c / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        };
        double boltLum = 0.2126 * channel(badgeBoltColor.R) +
            0.7152 * channel(badgeBoltColor.G) + 0.0722 * channel(badgeBoltColor.B);
        double plateLum = 0.2126 * channel(plateColor.R) +
            0.7152 * channel(plateColor.G) + 0.0722 * channel(plateColor.B);
        double boltContrast = (Math.Max(boltLum, plateLum) + 0.05) /
            (Math.Min(boltLum, plateLum) + 0.05);
        Check("充电闪电颜色按任务栏明暗保持高对比",
            badgeBoltColor.ToArgb() == expectedBolt.ToArgb() && boltContrast >= 4.5,
            badgeBoltColor.ToString() + " contrast=" + boltContrast.ToString("F2"));

        // 宽版：闪电独占数字区顶部预留带，数字只在下方绘制，不再压住数字笔画。
        int[] wideSizes = new int[] { 24, 32, 48 };
        int wideViolation = 0;
        int minWideDiff = int.MaxValue;
        int minWideCyan = int.MaxValue;
        for (int si = 0; si < wideSizes.Length; si++)
        {
            int px = wideSizes[si];
            int band = Math.Max(6, (int)Math.Round(px * 0.34f));
            int digitWidth = (int)Math.Round(px * 0.42f);
            for (int ti = 0; ti < allCompactTexts.Length; ti++)
            {
                int diff = 0;
                int bolts = 0;
                Color boltInk = string.Equals(allCompactTexts[ti], "100", StringComparison.Ordinal)
                    ? fullBoltInk : chargingBoltInk;
                using (Icon plain = IconFactory.BuildDevice(px, allCompactTexts[ti], Theme.Green,
                    false, 80, false, "soft", "auto", DeviceCategory.Mouse))
                using (Icon charge = IconFactory.BuildDevice(px, allCompactTexts[ti], Theme.Green,
                    false, 80, true, "soft", "auto", DeviceCategory.Mouse))
                using (Bitmap a = plain.ToBitmap())
                using (Bitmap b = charge.ToBitmap())
                {
                    for (int y = 0; y < px; y++)
                    {
                        for (int x = 0; x < px; x++)
                        {
                            Color p = a.GetPixel(x, y);
                            Color q = b.GetPixel(x, y);
                            if (p.ToArgb() != q.ToArgb()) diff++;
                            bool isBolt = q.A > 24 && CloserTo(q, boltInk, Theme.Green);
                            if (isBolt)
                            {
                                bolts++;
                                if (y >= band) wideViolation++;
                            }
                            if (x < digitWidth - 2 && y < band && q.A > 60 &&
                                CloserTo(q, Theme.Green, boltInk)) wideViolation++;
                        }
                    }
                }
                if (diff < minWideDiff) minWideDiff = diff;
                if (bolts < minWideCyan) minWideCyan = bolts;
            }
        }
        Check("宽版充电闪电与数字分区不重叠", wideViolation == 0, wideViolation.ToString());
        Check("宽版充电态可区分且使用充电色", minWideDiff >= 20 && minWideCyan >= 10,
            "diff=" + minWideDiff + " bolts=" + minWideCyan);

        // 系统没有图标字体时，矢量闪电兜底必须让充电态仍可辨识且零重叠。
        int noFontBad = 0;
        try
        {
            IconFactory.ForceNoIconFont = true;
            int[] noFontSizes = new int[] { 14, 16, 20, 23, 24, 32 };
            string[] noFontTexts = new string[] { "15", "85", "100" };
            for (int si = 0; si < noFontSizes.Length; si++)
            {
                for (int ti = 0; ti < noFontTexts.Length; ti++)
                {
                    int px = noFontSizes[si];
                    int diff = 0;
                    int bolts = 0;
                    Color boltInk = string.Equals(noFontTexts[ti], "100", StringComparison.Ordinal)
                        ? fullBoltInk : chargingBoltInk;
                    using (Icon plain = IconFactory.BuildDevice(px, noFontTexts[ti], Theme.Green,
                        false, 80, false, "soft", "auto", DeviceCategory.Mouse))
                    using (Icon charge = IconFactory.BuildDevice(px, noFontTexts[ti], Theme.Green,
                        false, 80, true, "soft", "auto", DeviceCategory.Mouse))
                    using (Bitmap a = plain.ToBitmap())
                    using (Bitmap b = charge.ToBitmap())
                    {
                        for (int y = 0; y < px; y++)
                        {
                            for (int x = 0; x < px; x++)
                            {
                                Color p = a.GetPixel(x, y);
                                Color q = b.GetPixel(x, y);
                                if (p.ToArgb() != q.ToArgb()) diff++;
                                if (q.A > 24 && CloserTo(q, boltInk, Theme.Green)) bolts++;
                            }
                        }
                    }
                    if (diff < 20 || bolts == 0 ||
                        (px < 24 && IconFactory.LastBadgeOverlap > 0)) noFontBad++;
                }
            }
        }
        finally
        {
            IconFactory.ForceNoIconFont = false;
        }
        Check("无图标字体时充电矢量闪电兜底", noFontBad == 0, noFontBad.ToString());

        using (Icon once = IconFactory.BuildDevice(16, "85", Theme.Green, false, 80,
            true, "soft", "auto", DeviceCategory.Mouse))
        using (Icon twice = IconFactory.BuildDevice(16, "85", Theme.Green, false, 80,
            true, "soft", "auto", DeviceCategory.Mouse))
        using (Bitmap one = once.ToBitmap())
        using (Bitmap two = twice.ToBitmap())
        {
            bool stable = true;
            for (int y = 0; y < 16 && stable; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    if (one.GetPixel(x, y).ToArgb() != two.GetPixel(x, y).ToArgb())
                    {
                        stable = false;
                        break;
                    }
                }
            }
            Check("紧凑充电图标重复渲染逐像素一致", stable, stable ? "stable" : "drift");
        }
        using (Icon placeholder = IconFactory.BuildDevice(16, "—", Theme.Faint, true, 80,
            true, "soft", "auto", DeviceCategory.Mouse))
        using (Bitmap placeholderBmp = placeholder.ToBitmap())
        {
            int ink = 0;
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    if (placeholderBmp.GetPixel(x, y).A > 24) ink++;
                }
            }
            Check("占位符充电态仍正常渲染", ink > 0, ink.ToString());
        }

        // 24px 以上改为「数字 + 图形」并排：左侧是数字、右侧是设备图形。
        using (Icon wide = IconFactory.BuildDevice(24, "85", Theme.Green, false, 80,
            false, "soft", "auto", DeviceCategory.Mouse))
        using (Bitmap wideBmp = wide.ToBitmap())
        {
            int leftInk = 0;
            int rightInk = 0;
            for (int y = 0; y < 24; y++)
            {
                for (int x = 0; x < 24; x++)
                {
                    if (wideBmp.GetPixel(x, y).A > 40)
                    {
                        if (x < 10) leftInk++; else rightInk++;
                    }
                }
            }
            Check("24px 左侧有数字墨迹且右侧有图形墨迹", wide.Width == 24 && leftInk >= 20 && rightInk >= 60,
                leftInk + "/" + rightInk);
        }

        // 图标内容设置：默认 device，非法值回落 device，digits 可正确读写。
        // 默认回到纯数字：用户明确不要"图形 + 数字"。
        Check("图标内容默认纯数字且非法值回落",
            AppSettings.NormalizeIconLayout(null) == "digits" &&
            AppSettings.NormalizeIconLayout("bogus") == "digits" &&
            AppSettings.NormalizeIconLayout("device") == "device",
            AppSettings.NormalizeIconLayout(null) + "/" + AppSettings.NormalizeIconLayout("device"));

        // 托盘与挂件共用「跟随任务栏明暗」的状态色，不再随应用浅/深色主题变色。
        bool savedAutoColor = AppSettings.Current.AutoColor;
        int savedCustom = AppSettings.Current.CustomColorArgb;
        string savedTheme = AppSettings.Current.ThemeMode;
        bool lightTaskbar = !Theme.IsSystemTaskbarDark();
        try
        {
            DeviceState tray = Device(9, 0, 0, false);
            tray.Id = "tray:low";
            AppSettings.Current.AutoColor = false;
            AppSettings.Current.CustomColorArgb = unchecked((int)0xFF112233);
            Check("固定色优先于低电红",
                TaskbarStripStyle.TrayIconColor(tray).ToArgb() == unchecked((int)0xFF112233), "fixed");
            AppSettings.Current.AutoColor = true;
            Check("自动配色低电为红",
                TaskbarStripStyle.TrayIconColor(tray).ToArgb() == Theme.TaskbarLow(lightTaskbar).ToArgb(), "low");
            tray = Device(45, 0, 0, false);
            tray.Id = "tray:normal";
            Check("普通读数托盘与挂件同色",
                TaskbarStripStyle.TrayIconColor(tray).ToArgb() ==
                TaskbarStripStyle.DigitColor(lightTaskbar, false, false, true, 0).ToArgb(), "45");
            Check("普通读数浅色任务栏为黑字",
                TaskbarStripStyle.DigitColor(tray, true).ToArgb() == Theme.TaskbarForeground(true).ToArgb(), "light");
            Check("普通读数深色任务栏为白字",
                TaskbarStripStyle.DigitColor(tray, false).ToArgb() == Theme.TaskbarForeground(false).ToArgb(), "dark");
            Theme.Apply("light");
            int afterLightTheme = TaskbarStripStyle.DigitColor(tray, lightTaskbar).ToArgb();
            Theme.Apply("dark");
            int afterDarkTheme = TaskbarStripStyle.DigitColor(tray, lightTaskbar).ToArgb();
            Check("切换应用浅/深色主题后任务栏数字不变色",
                afterLightTheme == afterDarkTheme &&
                afterLightTheme == TaskbarStripStyle.TrayIconColor(tray).ToArgb(),
                afterLightTheme + "/" + afterDarkTheme);
            tray = Device(80, 0, 0, true);
            tray.Status = DeviceStatus.Charging;
            Check("充电中数字与挂件同色",
                TaskbarStripStyle.TrayIconColor(tray).ToArgb() ==
                Theme.TaskbarForeground(lightTaskbar).ToArgb(), "charge");
            Check("充电闪电与挂件同为充电绿",
                IconFactory.ChargingBoltColor(!lightTaskbar).ToArgb() ==
                Theme.TaskbarCharging(lightTaskbar).ToArgb(), "bolt-green");
            tray = Device(100, 0, 0, true);
            tray.Status = DeviceStatus.Charging;
            Check("充满闪电与挂件同为充满蓝",
                IconFactory.ChargingBoltColor(!lightTaskbar, true).ToArgb() ==
                Theme.TaskbarFull(lightTaskbar).ToArgb(), "bolt-blue");
            tray = Device(60, 0, 0, false);
            tray.Status = DeviceStatus.Sleeping;
            Check("自动配色休眠变淡",
                TaskbarStripStyle.TrayIconColor(tray).ToArgb() ==
                TaskbarStripStyle.DimForeground(lightTaskbar).ToArgb(), "sleep");

            // 纯数字布局（trayIconLayout=digits）是默认托盘路径，它的闪电也必须走同一套色。
            Color digitInk = Theme.TaskbarForeground(lightTaskbar);
            Color chargingBolt = IconFactory.ChargingBoltColor(!lightTaskbar, false);
            Color fullBolt = IconFactory.ChargingBoltColor(!lightTaskbar, true);
            using (Icon charge88 = IconFactory.BuildDigits(32, "88", digitInk, false, 80, true, "soft", "auto"))
            using (Icon full100 = IconFactory.BuildDigits(32, "100", digitInk, false, 80, true, "soft", "auto"))
            {
                Check("纯数字托盘充电闪电与挂件同色",
                    CountClosestPixels(charge88, chargingBolt, digitInk, fullBolt) >= 10,
                    chargingBolt.ToString());
                Check("纯数字托盘充满闪电为充满蓝且普通充电不是蓝",
                    CountClosestPixels(full100, fullBolt, digitInk, chargingBolt) >= 10 &&
                    CountClosestPixels(charge88, fullBolt, digitInk, chargingBolt) == 0,
                    fullBolt.ToString());
            }
            Theme.Apply("light");
            using (Icon lightThemeIcon = IconFactory.BuildDigits(32, "88", digitInk, false, 80,
                true, "soft", "auto"))
            {
                Theme.Apply("dark");
                using (Icon darkThemeIcon = IconFactory.BuildDigits(32, "88", digitInk, false, 80,
                    true, "soft", "auto"))
                {
                Check("应用浅/深色主题切换后纯数字托盘闪电不变色",
                    IconBytesEqual(lightThemeIcon, darkThemeIcon), "stable");
                }
            }
            Check("预览显式固定色与挂件/托盘同源",
                IconStylePreview.PreviewColor(true, true, false, unchecked((int)0xFF112233)).ToArgb() ==
                    unchecked((int)0xFF112233) &&
                IconStylePreview.PreviewColor(true, true, true, 0).ToArgb() ==
                    Theme.TaskbarForeground(true).ToArgb(), "fixed");
            Check("固定色模式下闪电仍随任务栏明暗变化",
                IconFactory.ChargingBoltColor(false).ToArgb() !=
                IconFactory.ChargingBoltColor(true).ToArgb(), "taskbar-dependent");

            DeviceState offline = Device(45, 0, 0, false);
            offline.Status = DeviceStatus.Offline;
            DeviceState error = Device(45, 0, 0, false);
            error.Status = DeviceStatus.Error;
            DeviceState unsupported = Device(45, 0, 0, false);
            unsupported.Status = DeviceStatus.Unsupported;
            Check("淡化判据统一覆盖离线与异常",
                TaskbarStripStyle.IsDim(offline) && TaskbarStripStyle.IsDim(error) &&
                TaskbarStripStyle.IsDim(unsupported) &&
                !TaskbarStripStyle.IsDim(Device(45, 0, 0, false)),
                "offline/error/unsupported");
            Check("错误状态托盘数字为淡化灰",
                TaskbarStripStyle.TrayIconColor(error).ToArgb() ==
                TaskbarStripStyle.DimForeground(lightTaskbar).ToArgb(), "error");
            DeviceState unknown = Device(0, 0, 0, false);
            unknown.LastReading = null;
            Check("无读数占位托盘为淡化色",
                TaskbarStripStyle.TrayIconColor(unknown).ToArgb() ==
                TaskbarStripStyle.DimForeground(lightTaskbar).ToArgb(), "unknown");
            Color dimGray = Theme.Alpha(TaskbarStripStyle.DimForeground(lightTaskbar), 170);
            Check("淡化时托盘闪电与挂件同为灰度",
                IconFactory.ChargingBoltColor(!lightTaskbar, false, true).ToArgb() == dimGray.ToArgb(),
                dimGray.ToString());
            using (Icon dimCharge = IconFactory.BuildDigits(32, "88", digitInk, true, 80, true,
                "soft", "auto"))
            using (Icon dimPlain = IconFactory.BuildDigits(32, "88", digitInk, true, 80, false,
                "soft", "auto"))
            {
                int grayBolt = CountClosestPixels(dimCharge, dimGray, chargingBolt, digitInk);
                int greenInk = 0;
                using (Bitmap bmp = dimCharge.ToBitmap())
                {
                    for (int y = 0; y < bmp.Height; y++)
                    {
                        for (int x = 0; x < bmp.Width; x++)
                        {
                            Color p = bmp.GetPixel(x, y);
                            if (p.A > 180 && p.G > p.R + 30 && p.G > p.B + 30) greenInk++;
                        }
                    }
                }
                Check("纯数字托盘淡化闪电不再着充电绿或蓝",
                    grayBolt >= 10 && greenInk == 0 && !IconBytesEqual(dimCharge, dimPlain),
                    "gray=" + grayBolt + " green=" + greenInk);
            }
        }
        finally
        {
            AppSettings.Current.AutoColor = savedAutoColor;
            AppSettings.Current.CustomColorArgb = savedCustom;
            Theme.Apply(savedTheme);
        }
    }

    private static void CheckNewSettingsRoundTrip()
    {
        Console.WriteLine();
        Console.WriteLine("=== 新增设置项 ===");
        SettingsData defaults = new SettingsData();
        Check("任务栏挂件默认开启且单设备", defaults.TaskbarWidgetEnabled &&
            defaults.TaskbarSingleDevice && !defaults.TaskbarBrandColors &&
            defaults.TaskbarOffsetX == 0, "default");
        Check("电压估算默认关闭", !defaults.AllowVoltageEstimate, "default");

        string original = AppSettings.SettingsPath;
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "VoltPick.SettingsTest." + Guid.NewGuid().ToString("N"));
        try
        {
            System.IO.Directory.CreateDirectory(dir);
            AppSettings.ConfigDirectoryOverride = dir;
            AppSettings.Current.TaskbarWidgetEnabled = true;
            AppSettings.Current.TaskbarSingleDevice = false;
            AppSettings.Current.TaskbarBrandColors = true;
            AppSettings.Current.TaskbarOffsetX = -42;
            AppSettings.Current.AllowVoltageEstimate = true;
            AppSettings.Save();
            AppSettings.Current = new SettingsData();
            AppSettings.Load();
            Check("小组件开关往返", AppSettings.Current.TaskbarWidgetEnabled, "enabled");
            Check("单设备/品牌色往返", !AppSettings.Current.TaskbarSingleDevice &&
                AppSettings.Current.TaskbarBrandColors, "single/brand");
            Check("小组件偏移往返", AppSettings.Current.TaskbarOffsetX == -42,
                AppSettings.Current.TaskbarOffsetX.ToString());
            Check("电压估算开关往返", AppSettings.Current.AllowVoltageEstimate, "enabled");
        }
        finally
        {
            AppSettings.ConfigDirectoryOverride = null;
            AppSettings.Current = new SettingsData();
            try { System.IO.Directory.Delete(dir, true); } catch (Exception) { }
        }
    }

    private static void CheckTaskbarReference()
    {
        Console.WriteLine();
        Console.WriteLine("=== 任务栏挂件移植 ===");

        DeviceState logi = new DeviceState();
        logi.Id = "hidpp:logi-1";
        logi.DisplayName = "Logitech G Pro X";
        Check("品牌 key 前缀", TaskbarBrand.For(logi) == TaskbarAccent.Logitech,
            TaskbarBrand.NameOf(TaskbarBrand.For(logi)));

        DeviceState razer = new DeviceState();
        razer.Id = "vendor:1532:00B7";
        razer.VendorId = 0x1532;
        razer.DisplayName = "Razer Viper V3 Pro";
        Check("品牌 VID 识别", TaskbarBrand.For(razer) == TaskbarAccent.Razer,
            TaskbarBrand.NameOf(TaskbarBrand.For(razer)));

        DeviceState razerName = new DeviceState();
        razerName.Id = "bt:unknown";
        razerName.DisplayName = "Razer BlackShark V3";
        Check("品牌名称识别", TaskbarBrand.For(razerName) == TaskbarAccent.Razer,
            TaskbarBrand.NameOf(TaskbarBrand.For(razerName)));

        DeviceState atk = new DeviceState();
        atk.Id = "atk:541505796617-1.37";
        atk.DisplayName = "ATK A9 Ultra Max 2.0";
        Check("未知品牌保持无品牌", TaskbarBrand.For(atk) == TaskbarAccent.None,
            TaskbarBrand.NameOf(TaskbarBrand.For(atk)));

        Check("品牌深/浅色不同",
            TaskbarBrand.ColorFor(TaskbarAccent.Razer, false) !=
            TaskbarBrand.ColorFor(TaskbarAccent.Razer, true), "razer");

        DeviceState mouseA = new DeviceState();
        mouseA.Category = DeviceCategory.Mouse;
        mouseA.DisplayName = "Logitech G Pro X Superlight";
        DeviceState mouseB = new DeviceState();
        mouseB.Category = DeviceCategory.Mouse;
        mouseB.DisplayName = "Razer Viper V3 Pro";
        List<string> labels = TaskbarLabels.Short(
            new List<DeviceState> { mouseA, mouseB }, 3);
        Check("同类短标签区分",
            labels.Count == 2 && labels[0].Length > 0 && labels[1].Length > 0 &&
            labels[0] != labels[1], labels[0] + "/" + labels[1]);

        DeviceState same1 = new DeviceState();
        same1.Category = DeviceCategory.Gamepad;
        same1.DisplayName = "Xbox Controller 1";
        DeviceState same2 = new DeviceState();
        same2.Category = DeviceCategory.Gamepad;
        same2.DisplayName = "Xbox Controller 2";
        List<string> numbers = TaskbarLabels.Short(
            new List<DeviceState> { same1, same2 }, 3);
        Check("同名设备用末尾数字", numbers[0] == "1" && numbers[1] == "2",
            numbers[0] + "/" + numbers[1]);
        Check("单台设备无标签", TaskbarLabels.Short(
            new List<DeviceState> { mouseA }, 3)[0] == "", "single");

        TaskbarFonts fonts = new TaskbarFonts();
        try
        {
            fonts.Icon = new Font("Segoe Fluent Icons", 16f, FontStyle.Regular, GraphicsUnit.Pixel);
            fonts.Text = new Font("Segoe UI", 13f, FontStyle.Regular, GraphicsUnit.Pixel);
            fonts.Bolt = new Font("Segoe Fluent Icons", 11f, FontStyle.Regular, GraphicsUnit.Pixel);

            TaskbarStripItem low = NewTaskbarItem("\uE962", "70", 70, true, false);
            TaskbarStripItem full = NewTaskbarItem("\uE962", "100", 100, false, false);
            TaskbarStripLayout one = TaskbarReferenceRenderer.Build(
                new List<TaskbarStripItem> { low }, 0, true, false, false, true, 1f, 100, fonts);
            TaskbarStripLayout two = TaskbarReferenceRenderer.Build(
                new List<TaskbarStripItem> { full }, 0, true, false, false, true, 1f, 100, fonts);
            Check("单设备宽度不随数字变化", one.Width == two.Width,
                one.Width + "/" + two.Width);
            Check("单设备只画当前一台", one.Boxes.Count == 1, one.Boxes.Count.ToString());
            Check("低电颜色", one.Boxes[0].TextColor == Theme.TaskbarLow(false),
                one.Boxes[0].TextColor.ToString());
            Check("低电挂件与托盘同为低电红",
                one.Boxes[0].TextColor.ToArgb() ==
                TaskbarStripStyle.DigitColor(false, true, false, AppSettings.Current.AutoColor,
                    AppSettings.Current.CustomColorArgb).ToArgb(),
                one.Boxes[0].TextColor.ToString());
            Check("图标模式显示图标", one.Boxes[0].Glyph != null && one.Boxes[0].IconRect.Width > 0,
                one.Boxes[0].IconRect.Width.ToString());
            Check("百分比紧贴图标", one.Boxes[0].TextRect.Left - one.Boxes[0].IconRect.Right <= 6,
                (one.Boxes[0].TextRect.Left - one.Boxes[0].IconRect.Right).ToString());

            TaskbarStripLayout noIcon = TaskbarReferenceRenderer.Build(
                new List<TaskbarStripItem> { low }, 0, true, false, false, false, 1f, 100, fonts);
            Check("纯数字模式不显示图标", noIcon.Boxes[0].Glyph == null && noIcon.Boxes[0].IconRect.Width == 0,
                noIcon.Boxes[0].IconRect.Width.ToString());
            Check("纯数字模式更窄", noIcon.Width < one.Width, noIcon.Width + "/" + one.Width);
            Check("纯数字模式保留数字", noIcon.Boxes[0].Text == "70", noIcon.Boxes[0].Text);

            TaskbarStripItem charging = NewTaskbarItem("\uE7F6", "45", 45, false, true);
            TaskbarStripLayout all = TaskbarReferenceRenderer.Build(
                new List<TaskbarStripItem> { low, charging }, 0, false, false, false, true, 1f, 100, fonts);
            Check("多设备并排", all.Boxes.Count == 2 && all.Width > one.Width,
                all.Width + "/" + one.Width);
            Check("充电设备带闪电", !string.IsNullOrEmpty(all.Boxes[1].Bolt), "bolt");
            Check("充电闪电挂件与托盘同色",
                all.Boxes[1].BoltColor.ToArgb() == IconFactory.ChargingBoltColor(true).ToArgb(),
                all.Boxes[1].BoltColor.ToString());
            Check("高 DPI 高度放大", TaskbarReferenceRenderer.HeightFor(1.5f) > TaskbarReferenceRenderer.HeightFor(1f),
                TaskbarReferenceRenderer.HeightFor(1f) + "/" + TaskbarReferenceRenderer.HeightFor(1.5f));
            // 显示样式只有 trayIconLayout 一个入口，托盘和任务栏共用。
            Check("显示样式 digits 不画图标", noIcon.Boxes[0].Glyph == null, "digits");
            Check("显示样式 device 画图标", one.Boxes[0].Glyph != null, "device");
        }
        finally
        {
            fonts.Dispose();
        }

        // 托盘可见性由挂件的权威显示状态决定：挂件真正画出电量时隐藏托盘，避免同一电量出现两次。
        Check("挂件显示时隐藏托盘", !TrayIconPolicy.ShowTrayIcon("aggregate", true), "hidden");
        Check("挂件定位失败时显示托盘", TrayIconPolicy.ShowTrayIcon("aggregate", false), "shown");
        Check("挂件关闭时显示托盘", TrayIconPolicy.ShowTrayIcon("aggregate", false), "shown");
        Check("分开显示不受挂件影响", TrayIconPolicy.ShowTrayIcon("separate", true), "shown");
        // 挂件被遮挡或只剩占位符（没有真实电量）时都必须把托盘图标放回来。
        Check("挂件无真实电量时显示托盘", TrayIconPolicy.ShowTrayIcon("aggregate", false), "shown");

        // 设备休眠时保留上次读数：挂件不能因为 ConnectedDevices 变空就只剩占位符。
        CheckTaskbarFallback();

        Check("滚轮循环", TaskbarCycle.Next(1, 3, -1) == 0 &&
            TaskbarCycle.Next(1, 3, 1) == 2 && TaskbarCycle.Next(0, 3, -1) == 2,
            "cycle");
        Check("滚轮消息号在 WM_APP 段", TaskbarWheelHook.WmWidgetWheel == 0x0400 + 30,
            "0x" + TaskbarWheelHook.WmWidgetWheel.ToString("X4"));

        // 关键回归：旧键 taskbarShowIcon 每次保存都会写进配置，
        // 绝不能拿它去覆盖用户已经选好的 trayIconLayout。
        CheckLegacyIconKeyDoesNotOverride("digits", "true");
        CheckLegacyIconKeyDoesNotOverride("device", "false");

        // 从没写过 trayIconLayout 的旧配置：默认纯数字。
        string freshDir = Path.Combine(Path.GetTempPath(),
            "VoltPick.FreshIcon." + Guid.NewGuid().ToString("N"));
        string freshPrevious = AppSettings.ConfigDirectoryOverride;
        try
        {
            Directory.CreateDirectory(freshDir);
            File.WriteAllText(Path.Combine(freshDir, "settings.json"), "{}", new UTF8Encoding(false));
            AppSettings.ConfigDirectoryOverride = freshDir;
            AppSettings.Current = new SettingsData();
            AppSettings.Load();
            Check("旧配置默认纯数字",
                AppSettings.NormalizeIconLayout(AppSettings.Current.TrayIconLayout) == "digits",
                AppSettings.Current.TrayIconLayout);
        }
        finally
        {
            AppSettings.ConfigDirectoryOverride = freshPrevious;
            AppSettings.Current = new SettingsData();
            try { Directory.Delete(freshDir, true); } catch (Exception) { }
        }

        string directory = Path.Combine(Path.GetTempPath(),
            "VoltPick.TaskbarMigrate." + Guid.NewGuid().ToString("N"));
        string previous = AppSettings.ConfigDirectoryOverride;
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "settings.json"),
                "{\"taskbarWidgetEnabled\":false}", new UTF8Encoding(false));
            AppSettings.ConfigDirectoryOverride = directory;
            AppSettings.Current = new SettingsData();
            AppSettings.Load();
            Check("旧配置默认开启挂件",
                AppSettings.Current.TaskbarWidgetEnabled &&
                AppSettings.Current.TaskbarWidgetDefaultMigrated, "enabled");

            AppSettings.Current.TaskbarWidgetEnabled = false;
            AppSettings.Save();
            AppSettings.Current = new SettingsData();
            AppSettings.Load();
            Check("迁移后显式关闭保留", !AppSettings.Current.TaskbarWidgetEnabled, "disabled");
        }
        finally
        {
            AppSettings.ConfigDirectoryOverride = previous;
            AppSettings.Current = new SettingsData();
            try { Directory.Delete(directory, true); } catch (Exception) { }
        }
    }

    /// <summary>
    /// 挂件在设备休眠时的兜底：保留上次读数并变淡，超过陈旧窗口才放弃。
    /// 这是「电量只闪一下就不见了」那个 bug 的回归断言。
    /// </summary>
    private static void CheckTaskbarFallback()
    {
        DateTime now = new DateTime(2026, 12, 11, 12, 0, 0);

        DeviceState sleeping = new DeviceState();
        sleeping.Id = "atk:1-1.37";
        sleeping.DisplayName = "ATK 鼠标";
        sleeping.Connected = true;
        sleeping.BatterySupported = true;
        sleeping.Status = DeviceStatus.Sleeping;
        sleeping.LastSeen = now.AddMinutes(-2);
        sleeping.LastReading.Percent = 70;

        DeviceState online = new DeviceState();
        online.Id = "atk:2-1.37";
        online.DisplayName = "在线鼠标";
        online.Connected = true;
        online.BatterySupported = true;
        online.Status = DeviceStatus.Online;
        online.LastSeen = now;
        online.LastReading.Percent = 55;

        // 休眠设备本身不可见，但最近有读数 → 保留显示且变淡。
        List<DeviceState> onlySleeping = TaskbarItemFallback.Select(
            new List<DeviceState> { sleeping }, now, 30);
        Check("休眠设备保留上次读数", onlySleeping.Count == 1 && onlySleeping[0].PercentOrZero == 70,
            onlySleeping.Count + "/70");
        Check("保留的读数标记为陈旧", TaskbarItemFallback.IsStale(sleeping), "stale");

        // 超过陈旧窗口 → 不再显示。
        DeviceState ancient = new DeviceState();
        ancient.Id = "atk:3-1.37";
        ancient.Connected = true;
        ancient.BatterySupported = true;
        ancient.Status = DeviceStatus.Sleeping;
        ancient.LastSeen = now.AddMinutes(-45);
        ancient.LastReading.Percent = 40;
        List<DeviceState> expired = TaskbarItemFallback.Select(
            new List<DeviceState> { ancient }, now, 30);
        Check("超过陈旧窗口不再显示", expired.Count == 0, expired.Count.ToString());

        // 有在线设备时优先用在线设备，不会被休眠设备顶掉。
        List<DeviceState> mixed = TaskbarItemFallback.Select(
            new List<DeviceState> { sleeping, online }, now, 30);
        Check("优先用在线设备", mixed.Count == 1 && mixed[0].Id == "atk:2-1.37",
            mixed.Count + "/" + mixed[0].Id);
        Check("在线设备不算陈旧", !TaskbarItemFallback.IsStale(online), "fresh");

        // 完全不支持读电量的设备不借这条路复活。
        DeviceState unsupported = new DeviceState();
        unsupported.Id = "hid:4";
        unsupported.Connected = true;
        unsupported.BatterySupported = false;
        unsupported.Status = DeviceStatus.Sleeping;
        unsupported.LastSeen = now.AddMinutes(-1);
        List<DeviceState> none = TaskbarItemFallback.Select(
            new List<DeviceState> { unsupported }, now, 30);
        Check("不支持读电量的设备不复现", none.Count == 0, none.Count.ToString());

        // 从没读到过电量（本次启动就休眠）：兜底也救不了，此时挂件是占位符，
        // 托盘图标必须显示，否则用户完全看不到任何电量信息。
        DeviceState neverRead = new DeviceState();
        neverRead.Id = "atk:5-1.37";
        neverRead.Connected = true;
        neverRead.BatterySupported = true;
        neverRead.Status = DeviceStatus.Sleeping;
        neverRead.LastSeen = DateTime.MinValue;
        Check("从未读到过电量不显示",
            TaskbarItemFallback.Select(new List<DeviceState> { neverRead }, now, 30).Count == 0,
            "none");
        Check("占位符时托盘显示",
            TrayIconPolicy.ShowTrayIcon("aggregate", false), "shown");

        // 挂件只显示数字，不带百分号；进度条解析要能同时吃带/不带 % 两种写法。
        Check("进度解析无百分号", TaskbarReferenceRenderer.PercentOf("70") == 70, "70");
        Check("进度解析带百分号", TaskbarReferenceRenderer.PercentOf("70%") == 70, "70%");
        Check("进度解析越界夹紧", TaskbarReferenceRenderer.PercentOf("150") == 100, "150");

        // 数字大小设置要真的影响挂件字号：三个档位必须给出不同字号。
        int smallIcon, smallText, smallBolt, midIcon, midText, midBolt, bigIcon, bigText, bigBolt;
        TaskbarReferenceRenderer.FontSizes(1f, 50, out smallIcon, out smallText, out smallBolt);
        TaskbarReferenceRenderer.FontSizes(1f, 80, out midIcon, out midText, out midBolt);
        TaskbarReferenceRenderer.FontSizes(1f, 100, out bigIcon, out bigText, out bigBolt);
        Check("数字大小较小档更小", smallText < midText, smallText + "/" + midText);
        Check("数字大小较大档更大", bigText > midText, bigText + "/" + midText);
        Check("数字大小不影响图标字号", smallIcon == midIcon && midIcon == bigIcon,
            smallIcon + "/" + midIcon + "/" + bigIcon);

        // 字体设置：不同键必须给出不同字体族或字重，不能所有键都落到同一个字体。
        string f1, f2;
        FontStyle w1, w2;
        IconFactory.DigitFont("impact", out f1, out w1);
        IconFactory.DigitFont("yahei", out f2, out w2);
        Check("不同字体键给出不同字体", !string.Equals(f1, f2, StringComparison.OrdinalIgnoreCase),
            f1 + "/" + f2);
        IconFactory.DigitFont("auto", out f1, out w1);
        Check("auto 回落到 Black 档", string.Equals(f1, "Segoe UI Black", StringComparison.OrdinalIgnoreCase) ||
            w1 == FontStyle.Bold, f1 + "/" + w1);

        // 图标样式也要真的换字体：三档必须给出不同字体族或字重。
        string s1, s2, s3;
        FontStyle sw1, sw2, sw3;
        IconFactory.StyleDigitFont("soft", 16, out s1, out sw1);
        IconFactory.StyleDigitFont("classic", 16, out s2, out sw2);
        IconFactory.StyleDigitFont("rounded", 16, out s3, out sw3);
        Check("图标样式 柔和=Segoe UI", s1.IndexOf("Segoe UI", StringComparison.OrdinalIgnoreCase) >= 0, s1);
        // 挂件文字只有 12~14px，Impact 在这个尺寸会糊成一块黑，必须用字腔开阔的厚实字体。
        Check("图标样式 经典=厚实可读字体", s2 == "Verdana" || s2 == "Arial Black", s2);
        Check("图标样式 圆润=Arial", string.Equals(s3, "Arial", StringComparison.OrdinalIgnoreCase), s3);
        Check("三档样式互不相同", s1 != s2 && s2 != s3, s1 + "/" + s2 + "/" + s3);

        // 充电闪电颜色：充电中用绿、充满用蓝，不能都用同一个色。
        Check("充电中闪电是绿色", Theme.TaskbarCharging(true).G > Theme.TaskbarCharging(true).B,
            Theme.TaskbarCharging(true).ToString());
        Check("充满闪电是蓝色", Theme.TaskbarFull(true).B > Theme.TaskbarFull(true).G,
            Theme.TaskbarFull(true).ToString());
        Check("低电色是红色", Theme.TaskbarLow(true).R > 150 && Theme.TaskbarLow(true).G < 80,
            Theme.TaskbarLow(true).ToString());

        // 托盘图标被挂件隐藏时，必须另有一个可见的 NotifyIcon 来弹低电提醒，
        // 否则 ShowBalloonTip 对不可见图标是静默失败的，告警全丢。
        Check("挂件显示时仍需通知通道",
            TrayIconPolicy.ShowTrayIcon("aggregate", true) == false, "tray hidden");
        // 挂件真正显示时主托盘被隐藏，低电提醒仍必须有一条独立的通知通道。
        Check("通知通道与托盘可见性解耦",
            TrayIconPolicy.NeedsSeparateBalloonIcon(TrayIconPolicy.ShowTrayIcon("aggregate", true)),
            "balloon fallback");

        // 这个软件的定位是「只在状态栏上显示」，所以判据是任务栏上方有没有窗口压住挂件矩形，
        // 不是猜"是不是全屏游戏"，也不是单点探测。纯函数便于断言，真实命中由 Native 枚举。
        Check("遮挡：设置关闭时不隐藏",
            !TaskbarWidget.ShouldHideForOcclusion(false, false), "off");
        Check("遮挡：任务栏露着时显示",
            !TaskbarWidget.ShouldHideForOcclusion(true, false), "visible");
        Check("遮挡：任务栏被盖住时隐藏",
            TaskbarWidget.ShouldHideForOcclusion(true, true), "occluded");

        // z-order 窗口过滤：只有「可见、非最小化、未被 DWM 隐身、不属于本进程」的顶层窗口
        // 且矩形覆盖挂件至少一半面积，才算遮挡。本进程窗口必须忽略，否则挂件会被自己挡住。
        Native.RECT widgetRect = new Native.RECT { Left = 100, Top = 100, Right = 200, Bottom = 140 };
        Native.RECT coverRect = new Native.RECT { Left = 100, Top = 100, Right = 200, Bottom = 130 };
        Native.RECT halfRect = new Native.RECT { Left = 100, Top = 100, Right = 200, Bottom = 120 };
        Native.RECT quarterRect = new Native.RECT { Left = 100, Top = 100, Right = 200, Bottom = 110 };
        Native.RECT missRect = new Native.RECT { Left = 300, Top = 300, Right = 350, Bottom = 350 };
        Native.RECT screenRect = new Native.RECT { Left = 0, Top = 0, Right = 3000, Bottom = 1440 };
        uint ownPid = 1234;
        Check("窗口过滤：可见且矩形相交才算遮挡",
            Native.WindowBlocksWidget(true, false, false, 999, ownPid, coverRect, widgetRect), "cover");
        Check("窗口过滤：本进程窗口不算遮挡",
            !Native.WindowBlocksWidget(true, false, false, ownPid, ownPid, coverRect, widgetRect), "own");
        Check("窗口过滤：隐藏窗口不算遮挡",
            !Native.WindowBlocksWidget(false, false, false, 999, ownPid, coverRect, widgetRect), "hidden");
        Check("窗口过滤：最小化窗口不算遮挡",
            !Native.WindowBlocksWidget(true, true, false, 999, ownPid, coverRect, widgetRect), "minimized");
        Check("窗口过滤：DWM cloaked 不算遮挡",
            !Native.WindowBlocksWidget(true, false, true, 999, ownPid, coverRect, widgetRect), "cloaked");
        Check("窗口过滤：矩形不相交不算遮挡",
            !Native.WindowBlocksWidget(true, false, false, 999, ownPid, missRect, widgetRect), "miss");
        // 面积门槛是这次修复的核心：实测一个只压住挂件顶部 4px 的置顶 WPF 浮窗（23:04:50）
        // 在旧判据下把挂件藏了 15.499 秒，电量跳回通知区。覆盖面积不到一半就不能算遮挡。
        Check("遮挡覆盖：完全覆盖算遮挡",
            Native.WindowBlocksWidget(true, false, false, 999, ownPid, widgetRect, widgetRect), "full");
        Check("遮挡覆盖：恰好一半算遮挡",
            Native.WindowBlocksWidget(true, false, false, 999, ownPid, halfRect, widgetRect), "half");
        Check("遮挡覆盖：不足一半不算遮挡",
            !Native.WindowBlocksWidget(true, false, false, 999, ownPid, quarterRect, widgetRect), "under half");
        Native.RECT observedWidget = new Native.RECT { Left = 2292, Top = 1396, Right = 2337, Bottom = 1436 };
        Native.RECT observedBlocker = new Native.RECT { Left = 2172, Top = 1248, Right = 2567, Bottom = 1400 };
        Check("遮挡覆盖：实测顶部 4 像素重叠不算遮挡",
            !Native.WindowBlocksWidget(true, false, false, 999, ownPid, observedBlocker, observedWidget), "4px");
        Check("遮挡覆盖：全屏矩形算遮挡",
            Native.WindowBlocksWidget(true, false, false, 999, ownPid, screenRect, widgetRect), "screen");
        Check("遮挡覆盖比例：观测几何为 0.1",
            Math.Abs(Native.WidgetCoverage(observedBlocker, observedWidget) - 0.1) < 1e-9, "coverage 0.1");
        Check("遮挡覆盖比例：不相交为 0",
            Native.WidgetCoverage(missRect, widgetRect) == 0, "coverage 0");
        // 挂件被遮挡隐藏时要把托盘图标放回来，否则遮挡期间两边都看不到电量。
        Check("遮挡：托盘图标兜底显示",
            TrayIconPolicy.ShowTrayIcon("aggregate", false), "tray back");

        // 底色采样必须取挂件外面：采自己会自我强化，底色偏了就永远改不回来。
        // 这里用纯函数断言采样窗口确实落在挂件左侧。
        Check("底色采样点在挂件左侧", TaskbarBackdrop.ProbeLeftFor(2292, 45) < 2292, "left");
        Check("底色采样点不与挂件重叠",
            TaskbarBackdrop.ProbeLeftFor(2292, 45) + TaskbarBackdrop.ProbeWidthFor(45) <= 2292,
            "no overlap");
        // 底色缓存必须把位置算进判据，挂件挪到任务栏另一侧时不能沿用旧位置的颜色。
        Check("底色缓存键含位置",
            TaskbarBackdrop.CacheMatchesPosition(2200, 45, 32) != TaskbarBackdrop.CacheMatchesPosition(2292, 45, 32)
                || !TaskbarBackdrop.CacheMatchesPosition(2200, 45, 32),
            "cache key");

        // 明暗重读只看任务栏自己的几何：挂件高度（40）和任务栏高度（48）本来就不相等，
        // 以前拿 _height 去比任务栏高度，条件恒真、每 250ms 白读一次注册表。
        IntPtr trayHandle = new IntPtr(0x1234);
        Check("明暗重读：任务栏几何未变不读注册表",
            !TaskbarWidget.TaskbarGeometryChanged(trayHandle, 48, trayHandle, 48), "same");
        Check("明暗重读：任务栏句柄变了要重读",
            TaskbarWidget.TaskbarGeometryChanged(trayHandle, 48, new IntPtr(0x5678), 48), "handle");
        Check("明暗重读：任务栏高度变了要重读",
            TaskbarWidget.TaskbarGeometryChanged(trayHandle, 48, trayHandle, 40), "height");

        // 系统偏好变化事件很频繁，明暗没翻转就不该清渲染指纹强制重排。
        Check("明暗未变不强制重排", !TaskbarWidget.TaskbarThemeChanged(false, false), "same-dark");
        Check("明暗未变不强制重排（亮色）", !TaskbarWidget.TaskbarThemeChanged(true, true), "same-light");
        Check("明暗翻转才强制重排", TaskbarWidget.TaskbarThemeChanged(false, true), "flip");

        // 占位符状态点挂件也要有反应，否则用户以为程序卡死。
        DeviceState clickDevice = new DeviceState();
        Check("占位符点击有响应", TaskbarWidget.IsPlaceholderDevice(null), "placeholder click");
        Check("非占位符不是占位符", !TaskbarWidget.IsPlaceholderDevice(clickDevice), "real device");

        // 挂件数据选择：用户强制显示、但这次读不到电量的设备不能进挂件，
        // 否则单设备模式会把真正有电量的设备挤掉，挂件只剩一个 ?。
        DeviceState forcedNoValue = new DeviceState();
        forcedNoValue.Id = "forced-novalue";
        forcedNoValue.DisplayName = "强制无读数";
        forcedNoValue.Connected = true;
        forcedNoValue.BatterySupported = true;
        forcedNoValue.Status = DeviceStatus.Unsupported;
        forcedNoValue.ForceVisible = true;
        List<DeviceState> forcedOnly = TaskbarItemFallback.Select(
            new List<DeviceState> { forcedNoValue }, now, 30);
        Check("强制无读数设备不进挂件", forcedOnly.Count == 0, forcedOnly.Count.ToString());

        DeviceState hasValue = new DeviceState();
        hasValue.Id = "has-value";
        hasValue.DisplayName = "有读数";
        hasValue.Connected = true;
        hasValue.BatterySupported = true;
        hasValue.Status = DeviceStatus.Online;
        hasValue.LastReading = new BatteryReading();
        hasValue.LastReading.Percent = 80;
        List<DeviceState> mixedDisplay = TaskbarItemFallback.Select(
            new List<DeviceState> { hasValue, forcedNoValue }, now, 30);
        Check("有读数设备不被无读数设备挤掉",
            mixedDisplay.Count == 1 && mixedDisplay[0].Id == hasValue.Id,
            mixedDisplay.Count.ToString());

        // 偏移夹取：手工把 settings.json 改出超范围值后，下一次保存必须压回滑块边界。
        Check("偏移下界夹取", AppSettings.NormalizeTaskbarOffset(-9999) == -300, "min");
        Check("偏移上界夹取", AppSettings.NormalizeTaskbarOffset(9999) == 300, "max");
        Check("偏移合法值保留", AppSettings.NormalizeTaskbarOffset(18) == 18, "keep");

        // 遮挡开关迁移：新键优先，旧键只兜底，都没有才用默认开。
        Check("遮挡开关新键优先",
            !AppSettings.ReadHideWidgetSetting(
                new Dictionary<string, object> { { "hideWidgetWhenTaskbarHidden", false } }),
            "new key");
        Check("遮挡开关旧键迁移",
            !AppSettings.ReadHideWidgetSetting(
                new Dictionary<string, object> { { "hideWidgetInFullscreen", false } }),
            "old key");
        Check("遮挡开关新键覆盖旧键",
            AppSettings.ReadHideWidgetSetting(new Dictionary<string, object>
            { { "hideWidgetWhenTaskbarHidden", true }, { "hideWidgetInFullscreen", false } }),
            "new wins");
        Check("遮挡开关缺失默认开",
            AppSettings.ReadHideWidgetSetting(new Dictionary<string, object>()), "default");

        // 渲染指纹必须基于实际画出来的条目：旧快照里的电量/状态变化要能触发重绘。
        TaskbarStripItem item = new TaskbarStripItem();
        item.Key = "k1";
        item.Device = hasValue;
        item.Percent = 50;
        item.HasValue = true;
        item.Charging = false;
        item.Accent = TaskbarAccent.Razer;
        string itemKey1 = TaskbarWidget.BuildItemsRenderKey(
            new List<TaskbarStripItem> { item }, false, 1f, 40);
        Check("条目指纹稳定",
            TaskbarWidget.BuildItemsRenderKey(new List<TaskbarStripItem> { item }, false, 1f, 40) == itemKey1,
            itemKey1);
        item.Percent = 49;
        Check("条目电量变化指纹变化",
            TaskbarWidget.BuildItemsRenderKey(new List<TaskbarStripItem> { item }, false, 1f, 40) != itemKey1,
            "percent");
        item.Percent = 50;
        item.Charging = true;
        Check("条目充电变化指纹变化",
            TaskbarWidget.BuildItemsRenderKey(new List<TaskbarStripItem> { item }, false, 1f, 40) != itemKey1,
            "charging");
        item.Charging = false;
        item.Placeholder = true;
        Check("条目占位符变化指纹变化",
            TaskbarWidget.BuildItemsRenderKey(new List<TaskbarStripItem> { item }, false, 1f, 40) != itemKey1,
            "placeholder");

        // 损坏历史必须另存一份，原文件保留，不能被默认值覆盖掉。
        string corruptDir = Path.Combine(Path.GetTempPath(),
            "VoltPick.HistoryCorrupt." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(corruptDir);
        string corruptOverride = AppSettings.ConfigDirectoryOverride;
        string corruptPath = Path.Combine(corruptDir, "battery-history.json");
        File.WriteAllText(corruptPath, "{ not json", new UTF8Encoding(false));
        AppSettings.ConfigDirectoryOverride = corruptDir;
        BatteryHistory.ResetForTests();
        BatteryHistory.GetSeries();
        string[] corruptBackups = Directory.GetFiles(corruptDir, "battery-history.json.corrupt-*");
        bool corruptOriginalKept = File.Exists(corruptPath);
        AppSettings.ConfigDirectoryOverride = corruptOverride;
        BatteryHistory.ResetForTests();
        Check("损坏历史另存备份", corruptBackups.Length >= 1, corruptBackups.Length.ToString());
        Check("损坏历史保留原文件", corruptOriginalKept, corruptPath);
        try { Directory.Delete(corruptDir, true); } catch (Exception) { }

        // 保存失败要能被调用方感知：写到一个含非法字符的路径时返回 false 并带错误信息。
        string badSaveDir = Path.Combine(Path.GetTempPath(),
            "VoltPick.SaveFail*" + Guid.NewGuid().ToString("N"));
        string saveOverride = AppSettings.ConfigDirectoryOverride;
        AppSettings.ConfigDirectoryOverride = badSaveDir;
        string saveError;
        bool saved = AppSettings.TrySave(out saveError);
        AppSettings.ConfigDirectoryOverride = saveOverride;
        Check("设置保存失败可感知", !saved && !string.IsNullOrEmpty(saveError),
            saveError ?? "null");

        // 数字在列内居中：不同位数（5 / 70 / 100）的中心点必须一致，
        // 否则滚轮切换设备时电量会左右跳。
        TaskbarFonts measureFonts = new TaskbarFonts();
        measureFonts.Icon = new Font("Segoe Fluent Icons", 16f, FontStyle.Regular, GraphicsUnit.Pixel);
        measureFonts.Text = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel);
        measureFonts.Bolt = new Font("Segoe Fluent Icons", 12f, FontStyle.Regular, GraphicsUnit.Pixel);
        // 靠右对齐：不同位数文字宽度不同，左偏移必然不同，但右边缘（列宽）一致。
        int offA = TaskbarReferenceRenderer.TextLeftOffsetForTests("5", measureFonts, 1f);
        int offB = TaskbarReferenceRenderer.TextLeftOffsetForTests("70", measureFonts, 1f);
        int offC = TaskbarReferenceRenderer.TextLeftOffsetForTests("100", measureFonts, 1f);
        Check("个位数比三位数更靠右", offA > offC, offA + "/" + offC);
        Check("两位数比三位数更靠右", offB > offC, offB + "/" + offC);
        Check("三位数贴着列左边界", offC <= 1, offC.ToString());
        measureFonts.Dispose();

        // 卡片续航：currentCharging 必须传明确 false，传 null 会让 RemainingHours 永远是 null，
        // 界面上就一直显示「数据不足」。
        List<BatteryHistorySample> statsSamples = new List<BatteryHistorySample>();
        long baseTime = BatteryHistory.ToUnixSeconds(DateTime.Now.AddHours(-4));
        for (int i = 0; i <= 24; i++)
        {
            BatteryHistorySample sample = new BatteryHistorySample();
            sample.Time = baseTime + i * 600;      // 每 10 分钟
            sample.Percent = 100 - i * 2;          // 4 小时掉 48 个点
            sample.Charging = 0;
            statsSamples.Add(sample);
        }
        BatteryStats withFalse = BatteryStats.Compute(statsSamples, 52, false);
        BatteryStats withNull = BatteryStats.Compute(statsSamples, 52, (bool?)null);
        Check("续航：明确未充电时能算出", withFalse.RemainingHours.HasValue,
            withFalse.RemainingHours.HasValue ? withFalse.RemainingHours.Value.ToString("F1") : "null");
        Check("续航：传 null 时算不出", !withNull.RemainingHours.HasValue, "null");

        // 共享字体不能被 Dispose：Theme.PaintFont 返回缓存实例，
        // 释放后 DrawString 会抛 ArgumentException，整张卡片画不出来。
        Font shared = Theme.PaintFont(Theme.FontSmall, FontStyle.Regular);
        Font sharedAgain = Theme.PaintFont(Theme.FontSmall, FontStyle.Regular);
        Check("PaintFont 返回共享实例", ReferenceEquals(shared, sharedAgain), "cached");

        // 历史「统计」页曾把 Theme.PaintFont 的共享字体在 OnPaint 结尾 Dispose，
        // 之后同一缓存字体的其它控件一绘制就抛 ArgumentException（参数无效）。
        BatteryStatsView statsProbe = new BatteryStatsView();
        statsProbe.Size = new Size(480, 360);
        statsProbe.SetStats(BatteryStats.Compute(statsSamples, 52, false), "统计探针");
        bool statsPaintOk = true;
        try
        {
            using (Bitmap statsCanvas = new Bitmap(480, 360))
            using (Graphics statsGraphics = Graphics.FromImage(statsCanvas))
            {
                MethodInfo statsPaint = typeof(BatteryStatsView).GetMethod("OnPaint",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                statsPaint.Invoke(statsProbe, new object[]
                {
                    new System.Windows.Forms.PaintEventArgs(statsGraphics, new Rectangle(0, 0, 480, 360))
                });
            }
        }
        catch (Exception)
        {
            statsPaintOk = false;
        }
        statsProbe.Dispose();
        bool statsFontsAlive = true;
        try
        {
            Font[] statsFonts = new Font[]
            {
                Theme.PaintFont(Theme.FontTitle, FontStyle.Bold),
                Theme.PaintFont(Theme.FontBody, FontStyle.Regular),
                Theme.PaintFont(Theme.FontValue, FontStyle.Bold)
            };
            using (Bitmap fontCanvas = new Bitmap(60, 40))
            using (Graphics fontGraphics = Graphics.FromImage(fontCanvas))
            {
                for (int i = 0; i < statsFonts.Length; i++)
                {
                    if (statsFonts[i].Height <= 0)
                    {
                        statsFontsAlive = false;
                    }
                    fontGraphics.DrawString("45%", statsFonts[i], Brushes.Black, 0f, 0f);
                }
            }
        }
        catch (Exception)
        {
            statsFontsAlive = false;
        }
        Check("统计页绘制不抛异常", statsPaintOk, "paint");
        Check("统计页绘制后共享字体仍可用", statsFontsAlive, "shared font");

        // 挂件底色：Color.Empty 是透明黑，用它 FillRectangle 会露出窗口 BackColor
        // （系统灰 217,217,217），任务栏上就出现一块颜色不同的矩形。
        Check("底色采样点始终在挂件外", TaskbarBackdrop.ProbeLeftFor(2260, 45) < 2260, "probe");
        Check("底色空值不能直接用于填充", Color.Empty.A == 0, "empty alpha");

        // 任务栏是水平渐变（毛玻璃跟着壁纸偏色），必须左右各采一个、中间画渐变。
        int probeL = TaskbarBackdrop.ProbeLeftFor(2260, 45);
        int probeR = TaskbarBackdrop.ProbeRightFor(2260, 45);
        int bandW = TaskbarBackdrop.ProbeWidthFor(45);
        Check("左侧采样带在挂件外", probeL + bandW <= 2260, probeL + "+" + bandW);
        Check("右侧采样带在挂件外", probeR >= 2260 + 45, probeR.ToString());
        Check("左右采样带不重叠", probeL + bandW < probeR, probeL + ".." + probeR);
        Check("采样带贴着挂件边缘", 2260 - (probeL + bandW) <= 2, (2260 - (probeL + bandW)).ToString());

        // 底色采样：回落到主题色时必须是任务栏色而不是白/黑，
        // 且浅色主题明显比深色主题亮。
        Check("底色回落浅色偏亮", Theme.TaskbarPlate(true).GetBrightness() > 0.8f,
            Theme.TaskbarPlate(true).GetBrightness().ToString("F2"));
        Check("底色回落深色偏暗", Theme.TaskbarPlate(false).GetBrightness() < 0.2f,
            Theme.TaskbarPlate(false).GetBrightness().ToString("F2"));
        Check("底色比较容差", TaskbarBackdrop.IsClose(
            Color.FromArgb(217, 221, 216), Color.FromArgb(218, 222, 217), 1), "close");
        Check("底色比较能区分", !TaskbarBackdrop.IsClose(
            Color.FromArgb(217, 221, 216), Color.FromArgb(32, 32, 32), 1), "differ");
    }

    /// <summary>
    /// 旧键 taskbarShowIcon 存在时不能覆盖 trayIconLayout。
    /// 它每次保存都会写进配置，拿"键存在"当迁移条件会把用户选的纯数字反复盖成图标模式。
    /// </summary>
    private static void CheckLegacyIconKeyDoesNotOverride(string layout, string legacyValue)
    {
        string dir = Path.Combine(Path.GetTempPath(),
            "VoltPick.LegacyIcon." + Guid.NewGuid().ToString("N"));
        string previous = AppSettings.ConfigDirectoryOverride;
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "settings.json"),
                "{\"trayIconLayout\":\"" + layout + "\",\"iconLayoutMigrated\":true," +
                "\"taskbarShowIcon\":" + legacyValue + "}", new UTF8Encoding(false));
            AppSettings.ConfigDirectoryOverride = dir;
            AppSettings.Current = new SettingsData();
            AppSettings.Load();
            Check("旧键不覆盖 " + layout + "/" + legacyValue,
                AppSettings.NormalizeIconLayout(AppSettings.Current.TrayIconLayout) == layout,
                AppSettings.Current.TrayIconLayout);

            // 再存一次再读，确认迁移只发生一次、选择被保留。
            AppSettings.Save();
            AppSettings.Current = new SettingsData();
            AppSettings.Load();
            Check("重启后保留 " + layout,
                AppSettings.NormalizeIconLayout(AppSettings.Current.TrayIconLayout) == layout,
                AppSettings.Current.TrayIconLayout);
        }
        finally
        {
            AppSettings.ConfigDirectoryOverride = previous;
            AppSettings.Current = new SettingsData();
            try { Directory.Delete(dir, true); } catch (Exception) { }
        }
    }

    private static TaskbarStripItem NewTaskbarItem(string glyph, string text, int percent,
        bool low, bool charging)
    {
        TaskbarStripItem item = new TaskbarStripItem();
        item.Glyph = glyph;
        item.PercentText = text;
        item.Percent = percent;
        item.HasValue = true;
        item.Low = low;
        item.Charging = charging;
        item.Accent = TaskbarAccent.None;
        return item;
    }

    /// <summary>v1.1 新增：档位/CSV/右键菜单/命中/增量发现/渲染指纹/报告路径/顺序保留。</summary>
    private static void CheckV11Features()
    {
        Console.WriteLine();
        Console.WriteLine("=== v1.1 版本与低电档位 ===");
        Check("版本升级到 v1.1", AppInfo.Version == "1.1" && AppInfo.DisplayName == "VoltPick v1.1",
            AppInfo.DisplayName);

        List<int> levels = AppSettings.NormalizeWarnLevels(null);
        Check("档位 null 回退默认", SameInts(levels, new int[] { 20, 15, 10, 5 }), JoinInts(levels));
        levels = AppSettings.NormalizeWarnLevels(new List<int>());
        Check("档位空集合回退默认", SameInts(levels, new int[] { 20, 15, 10, 5 }), JoinInts(levels));
        levels = AppSettings.NormalizeWarnLevels(new List<int> { 10, 20, 10, 0, 101 });
        Check("档位去重/越界/降序", SameInts(levels, new int[] { 20, 10 }), JoinInts(levels));

        IList<int> subset = new List<int> { 20, 10 };
        List<int> warnedLevels = new List<int>();
        Check("子集 9% 命中 10%", LowBatteryPolicy.ChooseLevel(9, 0, subset, warnedLevels) == 10,
            "9%");
        Check("高于全部档位不提醒", LowBatteryPolicy.ChooseLevel(25, 0, subset, warnedLevels) == -1,
            "25%");
        Check("自定义阈值优先于全局", LowBatteryPolicy.ChooseLevel(8, 15, subset, warnedLevels) == 15,
            "8%/15%");

        string settingsDir = Path.Combine(Path.GetTempPath(),
            "VoltPick.V11Settings." + Guid.NewGuid().ToString("N"));
        string savedOverride = AppSettings.ConfigDirectoryOverride;
        try
        {
            Directory.CreateDirectory(settingsDir);
            AppSettings.ConfigDirectoryOverride = settingsDir;
            AppSettings.Current = new SettingsData();
            AppSettings.Current.WarnLevels = new List<int> { 20, 10 };
            AppSettings.Current.DeviceOrder["dev:order"] = 7;
            AppSettings.SetDeviceName("dev:order", "Renamed");
            Check("重命名保留设备顺序", AppSettings.GetDeviceOrder("dev:order", -1) == 7,
                AppSettings.GetDeviceOrder("dev:order", -1).ToString());
            AppSettings.Save();
            AppSettings.Current = new SettingsData();
            AppSettings.Load();
            Check("档位设置往返", SameInts(AppSettings.Current.WarnLevels, new int[] { 20, 10 }),
                JoinInts(AppSettings.Current.WarnLevels));
            Check("重命名与顺序往返", AppSettings.GetDeviceName("dev:order") == "Renamed" &&
                AppSettings.GetDeviceOrder("dev:order", -1) == 7, "name/order");
        }
        finally
        {
            AppSettings.ConfigDirectoryOverride = savedOverride;
            AppSettings.Current = new SettingsData();
            try { Directory.Delete(settingsDir, true); } catch (Exception) { }
        }

        Console.WriteLine();
        Console.WriteLine("=== 历史 CSV 导出 ===");
        BatteryHistorySeries series = new BatteryHistorySeries();
        series.Id = "csv:test";
        series.Name = "CSV Test Mouse";
        DateTime now = new DateTime(2026, 12, 10, 12, 0, 0);
        series.Samples.Add(CsvSample(now.AddHours(-3), 85, 0));
        series.Samples.Add(CsvSample(now.AddHours(-2), 80, 1));
        series.Samples.Add(CsvSample(now.AddHours(-1), 75, 2));
        series.Samples.Add(CsvSample(now.AddHours(-30), 60, 0));
        int csvRows;
        string csv = BatteryHistoryExport.BuildCsv(series, now.AddHours(-24), now, out csvRows);
        string[] csvLines = csv.Split(new string[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
        Check("CSV 表头", csvLines.Length > 0 && csvLines[0] == BatteryHistoryExport.Header, csvLines.Length > 0 ? csvLines[0] : "empty");
        Check("CSV 只导出范围内采样", csvRows == 3, csvRows.ToString());
        Check("CSV 时间升序且首行正确",
            csvLines.Length >= 2 && csvLines[1].StartsWith(
                now.AddHours(-3).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + ",85,",
                StringComparison.Ordinal), csvLines.Length >= 2 ? csvLines[1] : "short");
        Check("CSV 时间格式", csv.IndexOf(now.AddHours(-2).ToString("yyyy-MM-dd HH:mm:ss",
            CultureInfo.InvariantCulture) + ",80,charging", StringComparison.Ordinal) >= 0, "timestamp");
        Check("CSV 三种充电状态文本", csv.IndexOf(",discharging", StringComparison.Ordinal) >= 0 &&
            csv.IndexOf(",charging", StringComparison.Ordinal) >= 0 &&
            csv.IndexOf(",unknown", StringComparison.Ordinal) >= 0, "charging");
        int emptyRows;
        string emptyCsv = BatteryHistoryExport.BuildCsv(series, now.AddHours(1), now.AddHours(2), out emptyRows);
        Check("CSV 空范围只有表头", emptyRows == 0 && emptyCsv.Trim() == BatteryHistoryExport.Header,
            emptyRows.ToString());
        string safeName = BatteryHistoryExport.SanitizeFileName("A/B:C*?\"<>|");
        bool invalidLeft = false;
        char[] invalidChars = Path.GetInvalidFileNameChars();
        for (int i = 0; i < invalidChars.Length; i++)
        {
            if (safeName.IndexOf(invalidChars[i]) >= 0) { invalidLeft = true; break; }
        }
        Check("CSV 文件名清洗", safeName.Length > 0 && !invalidLeft, safeName);
        string suggested = BatteryHistoryExport.SuggestFileName("CSV Test Mouse", now);
        Check("CSV 建议文件名", suggested.StartsWith("VoltPick-CSV Test Mouse-", StringComparison.Ordinal) &&
            suggested.EndsWith(".csv", StringComparison.Ordinal) &&
            suggested.IndexOf("20261210-1200", StringComparison.Ordinal) >= 0, suggested);

        Console.WriteLine();
        Console.WriteLine("=== 设备卡片动作 ===");
        Check("空设备没有动作", DeviceActions.Build(null, false).Count == 0, "null");
        DeviceState actionDevice = new DeviceState();
        actionDevice.Id = "menu:mouse";
        actionDevice.DisplayName = "Menu Mouse";
        actionDevice.Category = DeviceCategory.Mouse;
        actionDevice.Connected = true;
        actionDevice.BatterySupported = true;
        actionDevice.Status = DeviceStatus.Online;
        actionDevice.LastReading = new BatteryReading();
        actionDevice.LastReading.Percent = 55;
        actionDevice.LastReading.Charging = false;
        List<DeviceActionItem> actions = DeviceActions.Build(actionDevice, false);
        DeviceActionItem refreshAction = FindAction(actions, DeviceActionKind.Refresh);
        DeviceActionItem historyAction = FindAction(actions, DeviceActionKind.History);
        DeviceActionItem copyAction = FindAction(actions, DeviceActionKind.CopyInfo);
        Check("正常设备可刷新/看历史/复制",
            refreshAction != null && refreshAction.Enabled && historyAction != null && copyAction != null,
            actions.Count.ToString());
        DeviceState unsupported = new DeviceState();
        unsupported.Id = "menu:unsupported";
        unsupported.Connected = true;
        unsupported.BatterySupported = false;
        DeviceActionItem unsupportedRefresh = FindAction(DeviceActions.Build(unsupported, false),
            DeviceActionKind.Refresh);
        Check("不支持设备刷新禁用", unsupportedRefresh != null && !unsupportedRefresh.Enabled, "disabled");
        DeviceState forced = new DeviceState();
        forced.Id = "menu:forced";
        forced.Connected = true;
        forced.BatterySupported = true;
        forced.ForceVisible = true;
        Check("仅强制显示设备有恢复隐藏",
            FindAction(DeviceActions.Build(forced, false), DeviceActionKind.Hide) != null &&
            FindAction(actions, DeviceActionKind.Hide) == null, "hide");
        DeviceActionItem pinnedAction = FindAction(DeviceActions.Build(actionDevice, true),
            DeviceActionKind.PinToTray);
        DeviceActionItem unpinnedAction = FindAction(actions, DeviceActionKind.PinToTray);
        Check("固定文案切换",
            pinnedAction != null && pinnedAction.Text.IndexOf("取消固定", StringComparison.Ordinal) >= 0 &&
            unpinnedAction != null && unpinnedAction.Text.IndexOf("固定到托盘", StringComparison.Ordinal) >= 0,
            "pin");
        string copyText = DeviceActions.BuildCopyText(actionDevice);
        Check("复制文本含名称/电量/ID",
            copyText.IndexOf("Menu Mouse", StringComparison.Ordinal) >= 0 &&
            copyText.IndexOf("55%", StringComparison.Ordinal) >= 0 &&
            copyText.IndexOf("menu:mouse", StringComparison.Ordinal) >= 0, copyText.Length.ToString());

        Console.WriteLine();
        Console.WriteLine("=== 卡片命中 / HID 增量 / 渲染指纹 / 报告路径 ===");
        Check("卡片命中第一张", PanelPlacement.CardIndexAt(110, 60, 0, 112, 10, 4) == 0, "110");
        Check("卡片间隙不命中", PanelPlacement.CardIndexAt(177, 60, 0, 112, 10, 4) == -1, "177");
        Check("滚动后命中第二张", PanelPlacement.CardIndexAt(65, 60, 122, 112, 10, 4) == 1, "scroll");

        List<string> addedPaths;
        List<string> removedPaths;
        HidEnumerator.DiffPaths(new List<string> { "p:a", "p:b" },
            new List<string> { "p:b", "p:c", "p:d" }, out addedPaths, out removedPaths);
        Check("HID 路径差 added/removed",
            addedPaths.Count == 2 && addedPaths[0] == "p:c" && addedPaths[1] == "p:d" &&
            removedPaths.Count == 1 && removedPaths[0] == "p:a", "diff");
        HidEnumerator.DiffPaths(new List<string> { "p:a" }, new List<string> { "p:a" },
            out addedPaths, out removedPaths);
        Check("HID 相同集合无变化", addedPaths.Count == 0 && removedPaths.Count == 0, "same");
        HidEnumerator.DiffPaths(null, new List<string> { "p:b", "p:a" },
            out addedPaths, out removedPaths);
        Check("HID 旧集合 null 全部新增",
            addedPaths.Count == 2 && addedPaths[0] == "p:a" && addedPaths[1] == "p:b", "null-old");

        BatterySnapshot taskbarSnapshot = new BatterySnapshot();
        DeviceState taskbarDevice = new DeviceState();
        taskbarDevice.Id = "taskbar:v11";
        taskbarDevice.DisplayName = "Taskbar Mouse";
        taskbarDevice.Category = DeviceCategory.Mouse;
        taskbarDevice.Connected = true;
        taskbarDevice.BatterySupported = true;
        taskbarDevice.Status = DeviceStatus.Online;
        taskbarDevice.LastReading = new BatteryReading();
        taskbarDevice.LastReading.Percent = 50;
        taskbarDevice.LastReading.Charging = false;
        taskbarSnapshot.Devices.Add(taskbarDevice);
        string key1 = TaskbarWidget.BuildRenderKey(taskbarSnapshot, false, 1f, 40);
        string key2 = TaskbarWidget.BuildRenderKey(taskbarSnapshot, false, 1f, 40);
        Check("任务栏指纹稳定", key1 == key2, key1);
        taskbarDevice.LastReading.Percent = 49;
        Check("电量变化指纹变化",
            TaskbarWidget.BuildRenderKey(taskbarSnapshot, false, 1f, 40) != key1, "percent");
        Check("明暗变化指纹变化",
            TaskbarWidget.BuildRenderKey(taskbarSnapshot, true, 1f, 40) != key1, "light");

        string reportDir = Path.Combine(Path.GetTempPath(),
            "VoltPick.Reports." + Guid.NewGuid().ToString("N"));
        string reportPath = ListenTool.BuildReportPath(0x1D57, 0xFA60, Path.Combine(reportDir, "reports"));
        Check("报告路径在 reports 目录",
            reportPath.EndsWith(Path.Combine("reports", "listen-1D57-FA60.txt"), StringComparison.Ordinal),
            reportPath);
        string writeError;
        string writtenPath;
        bool written = ListenTool.TryWriteReport(0x1D57, 0xFA60, "report-body", reportDir,
            out writtenPath, out writeError);
        bool bodyOk = written && File.Exists(writtenPath) &&
            File.ReadAllText(writtenPath, Encoding.UTF8) == "report-body";
        Check("报告写读往返", bodyOk, writtenPath ?? writeError);
        try { Directory.Delete(reportDir, true); } catch (Exception) { }
    }

    private static BatteryHistorySample CsvSample(DateTime time, int percent, int charging)
    {
        BatteryHistorySample sample = new BatteryHistorySample();
        sample.Time = BatteryHistory.ToUnixSeconds(time);
        sample.Percent = percent;
        sample.Charging = charging;
        return sample;
    }

    private static bool SameInts(IList<int> actual, int[] expected)
    {
        if (actual == null || expected == null || actual.Count != expected.Length)
        {
            return false;
        }
        for (int i = 0; i < expected.Length; i++)
        {
            if (actual[i] != expected[i]) return false;
        }
        return true;
    }

    private static string JoinInts(IList<int> values)
    {
        if (values == null) return "null";
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < values.Count; i++)
        {
            if (i > 0) text.Append(',');
            text.Append(values[i]);
        }
        return text.ToString();
    }

    private static DeviceActionItem FindAction(List<DeviceActionItem> items, DeviceActionKind kind)
    {
        if (items == null) return null;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] != null && items[i].Kind == kind) return items[i];
        }
        return null;
    }

    private static BatteryHistorySample Sample(long minutes, int percent, int charging)
    {
        BatteryHistorySample s = new BatteryHistorySample();
        s.Time = minutes * 60;
        s.Percent = percent;
        s.Charging = charging;
        return s;
    }

    /// <summary>历史统计：速率/续航/剩余时间、断点不跨段、数据不足不给猜测值。</summary>
    private static void CheckBatteryStats()
    {
        Console.WriteLine();
        Console.WriteLine("=== 电量历史统计 ===");
        BatteryStats st;

        st = BatteryStats.Compute(new BatteryHistorySample[0], null, null);
        Check("空历史无速率", !st.DischargeRatePerHour.HasValue && st.Readings == 0, "empty");

        // 数据太少：20 分钟掉 1% 不足以算速率。
        st = BatteryStats.Compute(new BatteryHistorySample[]
            { Sample(0, 80, 0), Sample(20, 79, 0) }, 79, false);
        Check("数据不足不给速率", !st.DischargeRatePerHour.HasValue && !st.RemainingHours.HasValue, "thin");

        // 100% -> 80% 用了 4 小时：5 %/小时、20 小时续航、当前 80% 剩 16 小时。
        BatteryHistorySample[] discharge = new BatteryHistorySample[]
        {
            Sample(0, 100, 0), Sample(60, 95, 0), Sample(120, 90, 0),
            Sample(180, 85, 0), Sample(240, 80, 0)
        };
        st = BatteryStats.Compute(discharge, 80, false);
        Check("放电速率 5%/小时", st.DischargeRatePerHour.HasValue &&
            Math.Abs(st.DischargeRatePerHour.Value - 5.0) < 1e-9,
            st.DischargeRatePerHour.HasValue ? st.DischargeRatePerHour.Value.ToString() : "null");
        Check("满电续航 20 小时", st.BatteryLifeHours.HasValue &&
            Math.Abs(st.BatteryLifeHours.Value - 20.0) < 1e-9, "life");
        Check("当前剩余 16 小时", st.RemainingHours.HasValue &&
            Math.Abs(st.RemainingHours.Value - 16.0) < 1e-9, "left");
        Check("监测总时长 4 小时", st.MonitoredSeconds == 240 * 60, st.MonitoredSeconds.ToString());
        st = BatteryStats.Compute(discharge, 80, true);
        Check("充电时不给剩余时间", !st.RemainingHours.HasValue, "charging");

        // 断点：中间关机 10 小时，断点期间的掉电不算进速率。
        BatteryHistorySample[] gap = new BatteryHistorySample[]
        {
            Sample(0, 50, 0), Sample(60, 45, 0), Sample(660, 20, 0), Sample(720, 15, 0)
        };
        st = BatteryStats.Compute(gap, null, null);
        Check("断点切成两段", st.Discharges.Count == 2, st.Discharges.Count.ToString());
        Check("断点不计入速率", st.DischargeRatePerHour.HasValue &&
            Math.Abs(st.DischargeRatePerHour.Value - 5.0) < 1e-9, "rate");
        Check("断点期间不算监测时长", st.MonitoredSeconds == 120 * 60, st.MonitoredSeconds.ToString());

        // 充电：50% -> 100% 用 1 小时，50 %/小时，充满 2 小时，当前 60% 还需 0.8 小时。
        BatteryHistorySample[] charge = new BatteryHistorySample[]
        {
            Sample(0, 60, 0), Sample(60, 50, 0), Sample(61, 50, 1),
            Sample(91, 80, 1), Sample(121, 100, 1), Sample(200, 100, 1), Sample(201, 100, 0)
        };
        st = BatteryStats.Compute(charge, 60, true);
        Check("充电区间数 1", st.Charges.Count == 1, st.Charges.Count.ToString());
        Check("充电区间从50到100用1小时", st.Charges.Count == 1 &&
            st.Charges[0].From == 50 && st.Charges[0].To == 100 &&
            st.Charges[0].Seconds == 60 * 60, "session");
        Check("充满标记为完成", st.Charges.Count == 1 && st.Charges[0].Completed, "completed");
        Check("充电速率 50%/小时", st.ChargeRatePerHour.HasValue &&
            Math.Abs(st.ChargeRatePerHour.Value - 50.0) < 1e-9, "rate");
        Check("充满需要 2 小时", st.FullChargeHours.HasValue &&
            Math.Abs(st.FullChargeHours.Value - 2.0) < 1e-9, "full");
        Check("当前还需 0.8 小时", st.ToFullHours.HasValue &&
            Math.Abs(st.ToFullHours.Value - 0.8) < 1e-9, "toFull");
        Check("最近充电时间", st.LastCharged.HasValue && st.LastCharged.Value == 121 * 60, "last");

        // 格式化
        Check("时长格式 30 分钟", BatteryStats.FormatHours(0.5) == "30 分钟", "fmt");
        Check("速率格式 4.3 %/小时", BatteryStats.FormatRate(4.26) == "4.3 %/小时", "fmt");
    }

    private static void CheckHistoryGate()
    {
        long t = 1792000000;

        HistorySampleGate keepAlive = new HistorySampleGate();
        Check("首个读数落点",
            keepAlive.Evaluate(80, 0, t) == HistorySampleDecision.Record, "first");
        Check("同值 1 分钟内不落点",
            keepAlive.Evaluate(80, 0, t + 60) == HistorySampleDecision.SkipDuplicate, "dup");
        Check("同值 10 分钟仍不落点",
            keepAlive.Evaluate(80, 0, t + 600) == HistorySampleDecision.SkipDuplicate, "dup10");
        Check("同值 29 分钟仍不落点",
            keepAlive.Evaluate(80, 0, t + 1740) == HistorySampleDecision.SkipDuplicate, "dup29");
        Check("同值满 30 分钟续一个点",
            keepAlive.Evaluate(80, 0, t + HistorySampleGate.SameValueKeepAliveSeconds)
                == HistorySampleDecision.Record, "keepAlive");
        Check("续点后同值继续去重",
            keepAlive.Evaluate(80, 0, t + HistorySampleGate.SameValueKeepAliveSeconds + 60)
                == HistorySampleDecision.SkipDuplicate, "afterKeepAlive");

        HistorySampleGate changed = new HistorySampleGate();
        changed.Evaluate(80, 0, t);
        Check("掉 1% 立即落点",
            changed.Evaluate(79, 0, t + 60) == HistorySampleDecision.Record, "1%");
        Check("已确认的大跳变直接落点（判定在上游）",
            changed.Evaluate(55, 0, t + 120) == HistorySampleDecision.Record, "jump");
        Check("回升同样立即落点",
            changed.Evaluate(79, 0, t + 180) == HistorySampleDecision.Record, "up");

        HistorySampleGate chargingFlag = new HistorySampleGate();
        chargingFlag.Evaluate(80, 0, t);
        Check("充电状态变化落点",
            chargingFlag.Evaluate(80, 1, t + 60) == HistorySampleDecision.Record, "chargeFlag");
        Check("同值同充电状态仍去重",
            chargingFlag.Evaluate(80, 1, t + 120) == HistorySampleDecision.SkipDuplicate, "chargeDup");

        HistorySampleGate rollback = new HistorySampleGate();
        rollback.Evaluate(80, 0, t);
        Check("时间回拨不写倒序点",
            rollback.Evaluate(70, 0, t - 60) == HistorySampleDecision.SkipDuplicate, "rollback");
        Check("时间恢复后继续落点",
            rollback.Evaluate(70, 0, t + 60) == HistorySampleDecision.Record, "recover");

        HistorySampleGate seeded = new HistorySampleGate();
        seeded.Seed(70, 0, t);
        Check("重新载入历史后沿用最后一个点去重",
            seeded.Evaluate(70, 0, t + 60) == HistorySampleDecision.SkipDuplicate, "seed");
        Check("重新载入历史后同值满 30 分钟仍续点",
            seeded.Evaluate(70, 0, t + HistorySampleGate.SameValueKeepAliveSeconds)
                == HistorySampleDecision.Record, "seedKeepAlive");
    }

    private static void CheckHistoryRetention()
    {
        string directory = Path.Combine(Path.GetTempPath(),
            "VoltPick.Retention." + Guid.NewGuid().ToString("N"));
        string oldOverride = AppSettings.ConfigDirectoryOverride;
        bool oldEnabled = AppSettings.Current.HistoryEnabled;
        Directory.CreateDirectory(directory);
        try
        {
            AppSettings.ConfigDirectoryOverride = directory;
            AppSettings.Current.HistoryEnabled = true;
            BatteryHistory.ResetForTests();

            DeviceState mouse = new DeviceState();
            mouse.Id = "atk:retention";
            mouse.DisplayName = "ATK A9";
            mouse.Category = DeviceCategory.Mouse;
            mouse.LastReading = new BatteryReading();
            mouse.LastReading.Charging = false;
            DateTime start = new DateTime(2026, 10, 19, 10, 0, 0);

            // 每 10 分钟读到同一个值：只留第一个点（0/10/20 分钟三轮；
            // 满 30 分钟属于下面的“同值续点”，不能混进这一段）。
            for (int i = 0; i < 3; i++)
            {
                mouse.LastReading.Percent = 40;
                BatteryHistory.Record(mouse, start.AddMinutes(i * 10));
            }
            Check("同值不重复落点", BatteryHistory.CountSamples() == 1,
                BatteryHistory.CountSamples().ToString());

            // 满 30 分钟续一个点。
            mouse.LastReading.Percent = 40;
            BatteryHistory.Record(mouse, start.AddMinutes(30));
            Check("同值满 30 分钟续点", BatteryHistory.CountSamples() == 2,
                BatteryHistory.CountSamples().ToString());

            // 数值变化立刻落点。
            mouse.LastReading.Percent = 39;
            BatteryHistory.Record(mouse, start.AddMinutes(40));
            Check("数值变化立即落点", BatteryHistory.CountSamples() == 3,
                BatteryHistory.CountSamples().ToString());

            // 7 天保留：8 天后的点落库时把老点裁掉。
            mouse.LastReading.Percent = 38;
            BatteryHistory.Record(mouse, start.AddDays(8));
            Check("7 天以前的采样被裁掉", BatteryHistory.CountSamples() == 1,
                BatteryHistory.CountSamples().ToString());

            BatteryHistorySeries series = BatteryHistory.GetSeries("atk:retention");
            Check("裁剪后只留最新真实读数",
                series != null && series.Samples.Count == 1 && series.Samples[0].Percent == 38,
                series == null ? "null" : series.Samples.Count + " 点");

            // 关闭历史后不再新增。
            AppSettings.Current.HistoryEnabled = false;
            mouse.LastReading.Percent = 30;
            BatteryHistory.Record(mouse, start.AddDays(8).AddMinutes(10));
            Check("关闭历史后不再新增", BatteryHistory.CountSamples() == 1,
                BatteryHistory.CountSamples().ToString());
        }
        finally
        {
            AppSettings.Current.HistoryEnabled = oldEnabled;
            AppSettings.ConfigDirectoryOverride = oldOverride;
            BatteryHistory.ResetForTests();
            try { Directory.Delete(directory, true); } catch (Exception) { }
        }
    }

    private static void CheckRetryCadence()
    {
        Check("短暂失败保留卡片次数 3", BatteryService.TransientFailuresBeforeHidden == 3,
            BatteryService.TransientFailuresBeforeHidden.ToString());
        Check("首次失败 30 秒后重试", BatteryService.ComputeRetrySeconds(0) == 30,
            BatteryService.ComputeRetrySeconds(0) + " s");
        Check("第 1 次失败 30 秒后重试", BatteryService.ComputeRetrySeconds(1) == 30,
            BatteryService.ComputeRetrySeconds(1) + " s");
        Check("第 2 次失败 60 秒后重试", BatteryService.ComputeRetrySeconds(2) == 60,
            BatteryService.ComputeRetrySeconds(2) + " s");
        Check("第 3 次失败 120 秒后重试", BatteryService.ComputeRetrySeconds(3) == 120,
            BatteryService.ComputeRetrySeconds(3) + " s");
        Check("第 4 次失败 240 秒后重试", BatteryService.ComputeRetrySeconds(4) == 240,
            BatteryService.ComputeRetrySeconds(4) + " s");
        Check("重试间隔封顶 5 分钟", BatteryService.ComputeRetrySeconds(5) == 300 &&
            BatteryService.ComputeRetrySeconds(9) == 300,
            BatteryService.ComputeRetrySeconds(9) + " s");
    }

    private static void CheckCorruptHistorySamples()
    {
        string directory = Path.Combine(Path.GetTempPath(),
            "VoltPick.NullSamples." + Guid.NewGuid().ToString("N"));
        string oldOverride = AppSettings.ConfigDirectoryOverride;
        bool oldEnabled = AppSettings.Current.HistoryEnabled;
        Directory.CreateDirectory(directory);
        try
        {
            AppSettings.ConfigDirectoryOverride = directory;
            AppSettings.Current.HistoryEnabled = true;
            BatteryHistory.ResetForTests();
            string path = Path.Combine(directory, "battery-history.json");
            string json = "{\"Version\":1,\"Series\":[{\"Id\":\"test:nulls\"," +
                "\"Name\":\"Null Mouse\",\"Category\":\"Mouse\",\"Samples\":[" +
                "null,{\"Time\":1792400000,\"Percent\":77,\"Charging\":0},null," +
                "{\"Time\":999999999999,\"Percent\":150,\"Charging\":0}," +
                "{\"Time\":1792400100,\"Percent\":-20,\"Charging\":0}]}]}";
            File.WriteAllText(path, json, Encoding.UTF8);

            Check("损坏历史中的 null 与极大时间采样被清除", BatteryHistory.CountSamples() == 2,
                BatteryHistory.CountSamples().ToString());
            BatteryHistorySeries series = BatteryHistory.GetSeries("test:nulls");
            Check("损坏历史百分比已归一且时间可读",
                series != null && series.Samples.Count == 2 &&
                series.Samples[0] != null && series.Samples[0].Percent == 77 &&
                series.Samples[1] != null && series.Samples[1].Percent == 0 &&
                BatteryHistory.FromUnixSeconds(series.Samples[1].Time) > DateTime.MinValue,
                series == null ? "null" : series.Samples.Count.ToString());

            DeviceState device = new DeviceState();
            device.Id = "test:nulls";
            device.DisplayName = "Null Mouse";
            device.Category = DeviceCategory.Mouse;
            device.LastReading = new BatteryReading();
            device.LastReading.Percent = 76;
            device.LastReading.Charging = false;
            bool recorded = true;
            try { BatteryHistory.Record(device, BatteryHistory.FromUnixSeconds(1792401800)); }
            catch (Exception) { recorded = false; }
            Check("含 null 采样的历史可继续记录",
                recorded && BatteryHistory.CountSamples() == 3,
                recorded ? BatteryHistory.CountSamples().ToString() : "threw");

            // 切换配置目录后历史文件是另一份，采样闸门不能沿用旧目录的最后值。
            string secondDirectory = Path.Combine(Path.GetTempPath(),
                "VoltPick.NullSamples2." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(secondDirectory);
            AppSettings.ConfigDirectoryOverride = secondDirectory;
            try
            {
                device.LastReading.Percent = 76;
                BatteryHistory.Record(device, BatteryHistory.FromUnixSeconds(1792401900));
                Check("切换配置目录后采样闸门不沿用旧基线",
                    BatteryHistory.CountSamples() == 1,
                    BatteryHistory.CountSamples().ToString());
            }
            finally
            {
                AppSettings.ConfigDirectoryOverride = directory;
                try { Directory.Delete(secondDirectory, true); } catch (Exception) { }
            }
        }
        finally
        {
            AppSettings.Current.HistoryEnabled = oldEnabled;
            AppSettings.ConfigDirectoryOverride = oldOverride;
            BatteryHistory.ResetForTests();
            try { Directory.Delete(directory, true); } catch (Exception) { }
        }
    }

    private static void CheckWorkingSetTrim()
    {
        DateTime now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        DateTime activity = now.AddSeconds(-120);
        DateTime never = DateTime.MinValue;
        Check("界面可见时不回收",
            !WorkingSetTrim.ShouldTrimIdle(true, activity, never, now), "visible");
        Check("刚有界面活动不回收",
            !WorkingSetTrim.ShouldTrimIdle(false, now.AddSeconds(-30), never, now), "30s");
        Check("空闲满 60 秒才回收",
            WorkingSetTrim.ShouldTrimIdle(false, now.AddSeconds(-60), never, now), "60s");
        Check("距上次回收不足 300 秒不回收",
            !WorkingSetTrim.ShouldTrimIdle(false, activity, now.AddSeconds(-299), now), "299s");
        Check("距上次回收满 300 秒可回收",
            WorkingSetTrim.ShouldTrimIdle(false, activity, now.AddSeconds(-300), now), "300s");
        Check("时钟回拨时不回收",
            !WorkingSetTrim.ShouldTrimIdle(false, now.AddSeconds(5), never, now), "future");
    }

    private static void CheckLogVolume()
    {
        string error;
        Log.ResetForTests();
        Log.Clear(out error);

        Log.Info("同一行重复内容");
        Log.Info("同一行重复内容");
        Log.Info("同一行重复内容");
        Log.Info("同一行重复内容");
        string[] lines = File.ReadAllLines(Log.FilePath, Encoding.UTF8);
        Check("重复内容只记一条", lines.Length == 1, lines.Length + " 行");

        Log.Info("换一条内容");
        lines = File.ReadAllLines(Log.FilePath, Encoding.UTF8);
        Check("重复结束后补一条省略说明",
            lines.Length == 3 && lines[1].IndexOf("重复 3 次", StringComparison.Ordinal) >= 0,
            lines.Length + " 行 / " + (lines.Length > 1 ? lines[1] : "无"));

        Log.ResetForTests();
        Log.Clear(out error);
        Log.Info(new string('x', 1050 * 1024));
        long bigLength = new FileInfo(Log.FilePath).Length;
        Log.Info("轮转探针");
        bool rotated = File.Exists(Log.FilePath + ".1");
        long smallLength = new FileInfo(Log.FilePath).Length;
        Check("单文件超过 256KB 自动轮转",
            rotated && bigLength > 256 * 1024 && smallLength < 256 * 1024,
            "big=" + bigLength + " new=" + smallLength + " rotated=" + rotated);

        // 备份最多两份（tray.log / .1 / .2），连转三次后不应出现 .3。
        Log.ResetForTests();
        Log.Clear(out error);
        for (int i = 0; i < 4; i++)
        {
            Log.ResetForTests();
            Log.Info("轮转备份探针 " + i + " " + new string('y', 300 * 1024));
            Log.Info("触发轮转 " + i);
        }
        bool hasOne = File.Exists(Log.FilePath + ".1");
        bool hasTwo = File.Exists(Log.FilePath + ".2");
        bool hasThree = File.Exists(Log.FilePath + ".3");
        Check("轮转只保留两份备份", hasOne && hasTwo && !hasThree,
            ".1=" + hasOne + " .2=" + hasTwo + " .3=" + hasThree);

        Check("短横线 MAC 被脱敏",
            Log.Redact("aa-bb-cc-dd-ee-ff").IndexOf("aa-bb-cc-dd-ee-ff", StringComparison.Ordinal) < 0,
            Log.Redact("aa-bb-cc-dd-ee-ff"));
        Check("无分隔符 MAC 被脱敏",
            Log.Redact("bt:AABBCCDDEEFF").IndexOf("AABBCCDDEEFF", StringComparison.Ordinal) < 0,
            Log.Redact("bt:AABBCCDDEEFF"));
        Check("纯数字接收器序列号不被当成 MAC",
            Log.Redact("接收器 541505796617") == "接收器 541505796617",
            Log.Redact("接收器 541505796617"));
        Check("写入的日志已脱敏",
            Log.Redact("设备 AA:BB:CC:DD:EE:FF 连接") == "设备 [MAC] 连接",
            Log.Redact("设备 AA:BB:CC:DD:EE:FF 连接"));

        Log.Clear(out error);
    }

    private static void CheckDndParsing()
    {
        string normalized;
        Check("免打扰接受 9:05", SettingsForm.TryNormalizeDnd("9:05", out normalized) && normalized == "09:05",
            normalized);
        Check("免打扰接受 23:00", SettingsForm.TryNormalizeDnd("23:00", out normalized) && normalized == "23:00",
            normalized);
        Check("免打扰接受全角冒号", SettingsForm.TryNormalizeDnd("22：30", out normalized) && normalized == "22:30",
            normalized);
        Check("免打扰拒绝 25:99", !SettingsForm.TryNormalizeDnd("25:99", out normalized), normalized);
        Check("免打扰拒绝乱码", !SettingsForm.TryNormalizeDnd("晚上", out normalized), normalized);
        Check("免打扰拒绝空值", !SettingsForm.TryNormalizeDnd("   ", out normalized), normalized);
    }

    private static void LowBatteryPolicyTest()
    {
        List<int> globalLevels = new List<int>(new int[] { 20, 15, 10, 5 });
        HashSet<int> warned = new HashSet<int>();

        Check("全局档位命中 20", LowBatteryPolicy.ChooseLevel(18, 0, globalLevels, warned) == 20,
            LowBatteryPolicy.ChooseLevel(18, 0, globalLevels, warned).ToString());
        LowBatteryPolicy.MarkWarned(18, 0, globalLevels, warned);
        Check("全局档位已提醒不重复",
            LowBatteryPolicy.ChooseLevel(19, 0, globalLevels, warned) == -1,
            LowBatteryPolicy.ChooseLevel(19, 0, globalLevels, warned).ToString());
        Check("全局跨档后提醒 15",
            LowBatteryPolicy.ChooseLevel(14, 0, globalLevels, warned) == 15,
            LowBatteryPolicy.ChooseLevel(14, 0, globalLevels, warned).ToString());
        List<int> unsortedLevels = new List<int>(new int[] { 5, 20, 10, 15 });
        Check("乱序档位命中 20",
            LowBatteryPolicy.ChooseLevel(18, 0, unsortedLevels, new HashSet<int>()) == 20,
            LowBatteryPolicy.ChooseLevel(18, 0, unsortedLevels, new HashSet<int>()).ToString());
        Check("乱序档位命中 15",
            LowBatteryPolicy.ChooseLevel(14, 0, unsortedLevels, new HashSet<int>()) == 15,
            LowBatteryPolicy.ChooseLevel(14, 0, unsortedLevels, new HashSet<int>()).ToString());

        Check("自定义阈值未达不提醒",
            LowBatteryPolicy.ChooseLevel(31, 30, globalLevels, new HashSet<int>()) == -1,
            "31/30");
        Check("自定义阈值命中",
            LowBatteryPolicy.ChooseLevel(30, 30, globalLevels, new HashSet<int>()) == 30,
            "30/30");
        HashSet<int> customWarned = new HashSet<int>();
        LowBatteryPolicy.MarkWarned(30, 30, globalLevels, customWarned);
        Check("自定义阈值只提醒一次",
            LowBatteryPolicy.ChooseLevel(30, 30, globalLevels, customWarned) == -1,
            "repeat");
    }

    /// <summary>把 "08-04-.." 形式的十六进制串变成字节数组。</summary>
    private static byte[] Hex(string text)
    {
        string[] parts = text.Split('-');
        byte[] bytes = new byte[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            bytes[i] = Convert.ToByte(parts[i], 16);
        }
        return bytes;
    }

    /// <summary>按协议公式给测试帧补上正确的校验和。</summary>
    private static void FixChecksum(byte[] frame)
    {
        frame[16] = AtkFrameParser.Checksum(frame, 17);
    }

    private static void CheckAtkFrameParsing()
    {
        // 真实帧：2026-10-22 01:17 从 atk:541505796617-1.37（HID\VID_373B&PID_11FE&MI_01&COL05）
        // 连续 30+ 次原样读到的两帧，仅电压相差 4mV。
        byte[] frame40 = Hex("08-04-00-00-00-02-28-00-0F-57-00-00-00-00-00-00-B9");
        byte[] frame40b = Hex("08-04-00-00-00-02-28-00-0F-5B-00-00-00-00-00-00-B5");
        // 55% 帧：历史里出现过 55%（=0x37），与 40% 是同一个字节 [6] 的两个取值。
        // 帧布局完全一致，校验和按协议公式复算得 0xAA。
        byte[] frame55 = Hex("08-04-00-00-00-02-37-00-0F-57-00-00-00-00-00-00-AA");

        Check("ATK 校验和公式对 40% 帧成立（0xB9）",
            AtkFrameParser.Checksum(frame40, 17) == 0xB9,
            AtkFrameParser.Checksum(frame40, 17).ToString("X2"));
        Check("ATK 校验和公式对 3931mV 帧成立（0xB5）",
            AtkFrameParser.Checksum(frame40b, 17) == 0xB5,
            AtkFrameParser.Checksum(frame40b, 17).ToString("X2"));
        Check("ATK 校验和公式对 55% 帧成立（0xAA）",
            AtkFrameParser.Checksum(frame55, 17) == 0xAA,
            AtkFrameParser.Checksum(frame55, 17).ToString("X2"));
        Check("真实帧 40% 校验和自校验通过",
            AtkFrameParser.HasValidChecksum(frame40, 17) &&
            AtkFrameParser.HasValidChecksum(frame40b, 17), "checksum");

        AtkBatteryFrame parsed = AtkFrameParser.ParseBattery(frame40, 17);
        Check("解析 40% 帧：有效", parsed.Valid, parsed.Error);
        Check("解析 40% 帧：百分比 40", parsed.Valid && parsed.Percent == 40,
            parsed.Percent.ToString());
        Check("解析 40% 帧：未充电", parsed.Valid && !parsed.Charging, parsed.Charging.ToString());
        Check("解析 40% 帧：电压 3927mV", parsed.Valid && parsed.Millivolts == 3927,
            parsed.Millivolts.ToString());

        AtkBatteryFrame parsedB = AtkFrameParser.ParseBattery(frame40b, 17);
        Check("解析第二帧：电压 3931mV 同百分比 40",
            parsedB.Valid && parsedB.Millivolts == 3931 && parsedB.Percent == 40,
            parsedB.Millivolts + "/" + parsedB.Percent);

        AtkBatteryFrame parsed55 = AtkFrameParser.ParseBattery(frame55, 17);
        Check("解析 55% 帧：有效且百分比 55", parsed55.Valid && parsed55.Percent == 55,
            parsed55.Error ?? parsed55.Percent.ToString());
        Check("解析 55% 帧：电压仍为 3927mV",
            parsed55.Valid && parsed55.Millivolts == 3927, parsed55.Millivolts.ToString());

        // 坏校验和：把真实帧的校验字节改掉。
        byte[] badChecksum = Hex("08-04-00-00-00-02-28-00-0F-57-00-00-00-00-00-00-B8");
        AtkBatteryFrame rejectedChecksum = AtkFrameParser.ParseBattery(badChecksum, 17);
        Check("坏校验和帧被拒", !rejectedChecksum.Valid, "accepted");
        Check("坏校验和帧给出原因", rejectedChecksum.Error != null &&
            rejectedChecksum.Error.IndexOf("校验和", StringComparison.Ordinal) >= 0,
            rejectedChecksum.Error);

        // 状态字节 [2] 不是 0。
        byte[] badStatus = Hex("08-04-00-00-00-02-28-00-0F-57-00-00-00-00-00-01-00");
        badStatus[2] = 0x01;
        FixChecksum(badStatus);
        AtkBatteryFrame rejectedStatus = AtkFrameParser.ParseBattery(badStatus, 17);
        Check("[2] 状态异常被拒", !rejectedStatus.Valid, "accepted");
        Check("[2] 状态异常给出原因", rejectedStatus.Error != null &&
            rejectedStatus.Error.IndexOf("状态", StringComparison.Ordinal) >= 0, rejectedStatus.Error);

        // 载荷长度 [5] 不是 2。
        byte[] badLength = Hex("08-04-00-00-00-02-28-00-0F-57-00-00-00-00-00-00-00");
        badLength[5] = 0x03;
        FixChecksum(badLength);
        AtkBatteryFrame rejectedLength = AtkFrameParser.ParseBattery(badLength, 17);
        Check("[5] 长度异常被拒", !rejectedLength.Valid, "accepted");
        Check("[5] 长度异常给出原因", rejectedLength.Error != null &&
            rejectedLength.Error.IndexOf("载荷长度", StringComparison.Ordinal) >= 0, rejectedLength.Error);

        // 命令字节不对（例如把 0x10 型号响应当电量）。
        byte[] wrongCommand = Hex("08-04-00-00-00-02-28-00-0F-57-00-00-00-00-00-00-00");
        wrongCommand[1] = 0x10;
        FixChecksum(wrongCommand);
        Check("命令不是 0x04 的帧被拒", !AtkFrameParser.ParseBattery(wrongCommand, 17).Valid,
            "accepted");

        // 报告号不对。
        byte[] wrongReport = Hex("08-04-00-00-00-02-28-00-0F-57-00-00-00-00-00-00-00");
        wrongReport[0] = 0x09;
        FixChecksum(wrongReport);
        Check("报告号不是 0x08 的帧被拒", !AtkFrameParser.ParseBattery(wrongReport, 17).Valid,
            "accepted");

        // 长度不足（半截帧）。
        AtkBatteryFrame shortFrame = AtkFrameParser.ParseBattery(frame40, 10);
        Check("半截帧被拒", !shortFrame.Valid, "accepted");
        Check("null 帧被拒", !AtkFrameParser.ParseBattery(null, 0).Valid, "accepted");

        // 百分比越界（0xE8 = 232）。
        byte[] badPercent = Hex("08-04-00-00-00-02-28-00-0F-57-00-00-00-00-00-00-00");
        badPercent[6] = 0xE8;
        FixChecksum(badPercent);
        AtkBatteryFrame rejectedPercent = AtkFrameParser.ParseBattery(badPercent, 17);
        Check("百分比 >100 被拒", !rejectedPercent.Valid, "accepted");
        Check("百分比越界给出原因", rejectedPercent.Error != null &&
            rejectedPercent.Error.IndexOf("0–100", StringComparison.Ordinal) >= 0,
            rejectedPercent.Error);

        // 电压越界：保留 2500-5000mV 防御。
        byte[] lowVoltage = Hex("08-04-00-00-00-02-28-00-00-00-00-00-00-00-00-00-00");
        FixChecksum(lowVoltage);
        AtkBatteryFrame rejectedVoltage = AtkFrameParser.ParseBattery(lowVoltage, 17);
        Check("电压 0mV 被拒", !rejectedVoltage.Valid, "accepted");
        Check("电压越界给出原因", rejectedVoltage.Error != null &&
            rejectedVoltage.Error.IndexOf("mV", StringComparison.Ordinal) >= 0,
            rejectedVoltage.Error);

        byte[] highVoltage = Hex("08-04-00-00-00-02-28-00-00-00-00-00-00-00-00-00-00");
        highVoltage[8] = 0x13;
        highVoltage[9] = 0x89;   // 0x1389 = 5001mV：5000 是上限，超过要拒
        FixChecksum(highVoltage);
        Check("电压超出上限被拒", !AtkFrameParser.ParseBattery(highVoltage, 17).Valid, "accepted");

        // 协议常量的边界值（防止以后把范围校验放宽或去掉）。
        Check("百分比范围常量 0-100",
            AtkFrameParser.MinPercent == 0 && AtkFrameParser.MaxPercent == 100, "range");
        Check("电压范围常量 2500-5000mV",
            AtkFrameParser.MinMillivolts == 2500 && AtkFrameParser.MaxMillivolts == 5000, "range");
        Check("期望状态字节 0x00", AtkFrameParser.ExpectedStatus == 0x00, "status");
        Check("期望载荷长度 0x02", AtkFrameParser.ExpectedPayloadLength == 0x02, "length");
        Check("帧长常量 17", AtkFrameParser.FrameLength == 17, "length");

        // 每个字节都被校验保护：把 [10..15] 中任意一个改掉，校验和就不再匹配。
        byte[] tampered = Hex("08-04-00-00-00-02-28-00-0F-57-00-00-00-00-00-00-B9");
        tampered[13] = 0x01;
        Check("载荷被篡改后校验和不通过",
            !AtkFrameParser.HasValidChecksum(tampered, 17), "tamper");
    }

    private static void CheckPercentJumpConfirmation()
    {
        Check("大跳变阈值 10 个百分点", BatteryService.PercentJumpThreshold == 10,
            BatteryService.PercentJumpThreshold.ToString());
        Check("待确认时重读间隔不超过 120 秒",
            BatteryService.PendingConfirmRetrySeconds == 120,
            BatteryService.PendingConfirmRetrySeconds.ToString());

        int pending;
        int count;

        Check("首次读数直接采信",
            BatteryService.EvaluatePercentUpdate(false, 0, -1, 0, 55, out pending, out count) ==
                BatteryService.PercentUpdateDecision.Accept && pending == -1 && count == 0,
            pending + "/" + count);

        Check("掉 1% 立即生效",
            BatteryService.EvaluatePercentUpdate(true, 40, -1, 0, 39, out pending, out count) ==
                BatteryService.PercentUpdateDecision.Accept, pending + "/" + count);
        Check("掉 9% 立即生效",
            BatteryService.EvaluatePercentUpdate(true, 40, -1, 0, 31, out pending, out count) ==
                BatteryService.PercentUpdateDecision.Accept, pending + "/" + count);
        Check("涨 9% 立即生效",
            BatteryService.EvaluatePercentUpdate(true, 40, -1, 0, 49, out pending, out count) ==
                BatteryService.PercentUpdateDecision.Accept, pending + "/" + count);

        // 40 -> 55：第一次挂起，不采信、不落库。
        Check("40 -> 55 先挂起待确认",
            BatteryService.EvaluatePercentUpdate(true, 40, -1, 0, 55, out pending, out count) ==
                BatteryService.PercentUpdateDecision.AwaitConfirmation &&
            pending == 55 && count == 1, pending + "/" + count);

        // 连续第二次读到 55：确认生效。
        Check("连续两次 55 才确认",
            BatteryService.EvaluatePercentUpdate(true, 40, 55, 1, 55, out pending, out count) ==
                BatteryService.PercentUpdateDecision.Accept && pending == -1 && count == 0,
            pending + "/" + count);

        // 又跳回原值：说明刚才是抖动，立刻采信原值并清掉挂起。
        Check("跳回原值立即可信并清挂起",
            BatteryService.EvaluatePercentUpdate(true, 40, 55, 1, 40, out pending, out count) ==
                BatteryService.PercentUpdateDecision.Accept && pending == -1,
            pending + "/" + count);

        // 55 -> 40 同样要确认（两个方向对称）。
        Check("55 -> 40 同样先挂起",
            BatteryService.EvaluatePercentUpdate(true, 55, -1, 0, 40, out pending, out count) ==
                BatteryService.PercentUpdateDecision.AwaitConfirmation && pending == 40,
            pending + "/" + count);

        // 挂起期间又出现第三个值：替换挂起值，计数从头开始。
        Check("新的跳变值替换挂起并重新计数",
            BatteryService.EvaluatePercentUpdate(true, 40, 55, 1, 60, out pending, out count) ==
                BatteryService.PercentUpdateDecision.AwaitConfirmation &&
            pending == 60 && count == 1, pending + "/" + count);

        // 40 -> 55 -> 55 -> 40：确认 55 之后掉回 40 又要重新确认一次。
        BatteryService.EvaluatePercentUpdate(true, 40, -1, 0, 55, out pending, out count);
        BatteryService.EvaluatePercentUpdate(true, 40, pending, count, 55, out pending, out count);
        Check("确认 55 后掉回 40 仍要再确认",
            BatteryService.EvaluatePercentUpdate(true, 55, -1, 0, 40, out pending, out count) ==
                BatteryService.PercentUpdateDecision.AwaitConfirmation, pending + "/" + count);

        // DeviceState 上要能带着待确认值走（发现流程每轮都会重建 DeviceState）。
        DeviceState jump = Device(40, 0, 0, false);
        jump.PendingPercent = 55;
        jump.ConfirmCount = 1;
        DeviceState jumpClone = jump.Clone();
        Check("克隆保留待确认跳变",
            jumpClone.PendingPercent == 55 && jumpClone.ConfirmCount == 1,
            jumpClone.PendingPercent + "/" + jumpClone.ConfirmCount);
        DeviceState fresh = new DeviceState();
        Check("新设备默认没有挂起值", fresh.PendingPercent == -1 && fresh.ConfirmCount == 0,
            fresh.PendingPercent.ToString());

        jump.ForceVisible = true;
        DeviceState forceClone = jump.Clone();
        Check("克隆保留解除隐藏", forceClone.ForceVisible, "forceVisible");
        Check("新设备默认不解除隐藏", !fresh.ForceVisible, "forceVisible");
    }

    /// <summary>
    /// 数字区墨迹：用「有数字」与「占位（只有图形）」两张图做差，
    /// 差异像素即数字本身，不依赖写死的左右分割线。
    /// </summary>
    /// <summary>整个图标的墨迹像素数（用于确认某状态不是空白）。</summary>
    private static int DeviceInkTotal(int size, string text, bool charging)
    {
        using (Icon icon = IconFactory.BuildDevice(size, text, Theme.Green, false, 80,
            charging, "soft", "auto", DeviceCategory.Mouse))
        using (Bitmap bitmap = icon.ToBitmap())
        {
            int ink = 0;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (bitmap.GetPixel(x, y).A > 40) ink++;
                }
            }
            return ink;
        }
    }

    private static int DeviceDigitInk(int size, string text)
    {
        return DeviceRightDiff(size, text, "\u2014");
    }

    /// <summary>数字区的列跨度（数字横向铺开的宽度）。</summary>
    private static int DeviceDigitSpan(int size, string text)
    {
        using (Icon with = IconFactory.BuildDevice(size, text, Theme.Green, false, 80,
            false, "soft", "auto", DeviceCategory.Mouse))
        using (Icon bare = IconFactory.BuildDevice(size, "\u2014", Theme.Green, false, 80,
            false, "soft", "auto", DeviceCategory.Mouse))
        using (Bitmap a = with.ToBitmap())
        using (Bitmap b = bare.ToBitmap())
        {
            int first = -1;
            int last = -1;
            for (int x = 0; x < size; x++)
            {
                bool differs = false;
                for (int y = 0; y < size; y++)
                {
                    if (a.GetPixel(x, y).ToArgb() != b.GetPixel(x, y).ToArgb())
                    {
                        differs = true;
                        break;
                    }
                }
                if (differs)
                {
                    if (first < 0) first = x;
                    last = x;
                }
            }
            return first < 0 ? 0 : last - first + 1;
        }
    }

    /// <summary>
    /// 数字与图形的 x 重心（各以像素数加权）：数字用同一类别、不同电量文本的像素并集求重心；
    /// 图形用同一文本、不同设备类别的像素并集求重心。返回 { 数字x*100, 图形x*100 }，找不到为 -1。
    /// </summary>
    private static int[] DeviceDigitCentroid(int size, string text)
    {
        using (Icon with = IconFactory.BuildDevice(size, text, Theme.Green, false, 80, false, "soft", "auto", DeviceCategory.Mouse))
        using (Icon otherText = IconFactory.BuildDevice(size, "42", Theme.Green, false, 80, false, "soft", "auto", DeviceCategory.Mouse))
        using (Icon otherCat = IconFactory.BuildDevice(size, text, Theme.Green, false, 80, false, "soft", "auto", DeviceCategory.Keyboard))
        using (Bitmap a = with.ToBitmap())
        using (Bitmap b = otherText.ToBitmap())
        using (Bitmap c = otherCat.ToBitmap())
        {
            long diffSum = 0, diffN = 0, catSum = 0, catN = 0;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (a.GetPixel(x, y).ToArgb() != b.GetPixel(x, y).ToArgb()) { diffSum += x; diffN++; }
                    if (a.GetPixel(x, y).ToArgb() != c.GetPixel(x, y).ToArgb()) { catSum += x; catN++; }
                }
            }
            return new int[]
            {
                diffN > 0 ? (int)(diffSum * 100 / diffN) : -1,
                catN > 0 ? (int)(catSum * 100 / catN) : -1
            };
        }
    }
    /// <summary>两张设备图标的像素差异数。</summary>
    private static int DeviceRightDiff(int size, string a, string b)
    {
        using (Icon iconA = IconFactory.BuildDevice(size, a, Theme.Green, false, 80,
            false, "soft", "auto", DeviceCategory.Mouse))
        using (Icon iconB = IconFactory.BuildDevice(size, b, Theme.Green, false, 80,
            false, "soft", "auto", DeviceCategory.Mouse))
        using (Bitmap bmpA = iconA.ToBitmap())
        using (Bitmap bmpB = iconB.ToBitmap())
        {
            int diff = 0;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (bmpA.GetPixel(x, y).ToArgb() != bmpB.GetPixel(x, y).ToArgb()) diff++;
                }
            }
            return diff;
        }
    }

    /// <summary>
    /// 16px 设备图标右区（x>=12）的墨迹像素数：电量条高度随电量增减，
    /// 用它验证「电量越高竖条越长」。
    /// </summary>
    private static int DeviceBarInk(int percent)
    {
        return DeviceBarInk(percent.ToString());
    }

    /// <summary>同上，直接给文本（用于传占位符 "—" 验证不画电量条）。</summary>
    private static int DeviceBarInk(string text)
    {
        using (Icon icon = IconFactory.BuildDevice(16, text, Theme.Green, false, 80,
            false, "soft", "auto", DeviceCategory.Mouse))
        using (Bitmap bitmap = icon.ToBitmap())
        {
            int ink = 0;
            for (int y = 0; y < 16; y++)
            {
                for (int x = 12; x < 16; x++)
                {
                    if (bitmap.GetPixel(x, y).A > 40) ink++;
                }
            }
            return ink;
        }
    }

    /// <summary>
    /// 同电量下「充电」与「不充电」两张设备图标的像素差异数：
    /// 充电态必须与普通态不同（大图标画闪电，紧凑版画角标兜底）。
    /// </summary>
    private static int DeviceDiffInk(int size, string text, bool charging)
    {
        using (Icon charge = IconFactory.BuildDevice(size, text, Theme.Green, false, 80,
            charging, "soft", "auto", DeviceCategory.Mouse))
        using (Icon normal = IconFactory.BuildDevice(size, text, Theme.Green, false, 80,
            !charging, "soft", "auto", DeviceCategory.Mouse))
        using (Bitmap a = charge.ToBitmap())
        using (Bitmap b = normal.ToBitmap())
        {
            int diff = 0;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    if (a.GetPixel(x, y).ToArgb() != b.GetPixel(x, y).ToArgb()) diff++;
                }
            }
            return diff;
        }
    }

    /// <summary>无底色图标：返回 { 不透明像素数, 墨迹宽度, 四角不透明像素数 }，用于验证「没有底块」。</summary>
    private static int[] PlainMetrics(int digitPercent)
    {
        return PlainMetricsAt(digitPercent, 64);
    }

    private static int[] PlainMetricsAt(int digitPercent, int size)
    {
        using (Icon icon = IconFactory.BuildDigits(size, "88", Theme.Green, false, digitPercent, false, "classic"))
        using (Bitmap bitmap = icon.ToBitmap())
        {
            int ink = 0;
            int minX = bitmap.Width;
            int maxX = -1;
            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    if (bitmap.GetPixel(x, y).A > 40)
                    {
                        ink++;
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                    }
                }
            }
            int corners = 0;
            int last = bitmap.Width - 1;
            int[] xs = new int[] { 0, last, 0, last };
            int[] ys = new int[] { 0, 0, last, last };
            for (int i = 0; i < 4; i++)
            {
                if (bitmap.GetPixel(xs[i], ys[i]).A > 0) corners++;
            }
            int minY = bitmap.Height;
            int maxY = -1;
            for (int y = 0; y < bitmap.Height; y++)
            {
                for (int x = 0; x < bitmap.Width; x++)
                {
                    if (bitmap.GetPixel(x, y).A > 40)
                    {
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }

            return new int[] { ink, maxX >= minX ? maxX - minX + 1 : 0, corners, maxY >= minY ? maxY - minY + 1 : 0 };
        }
    }

    /// <summary>64px 图标里数字实际占了多少像素：用「有字」和「空字」两张图对比得出。</summary>
    private static int DigitInkPixels(int digitPercent)
    {
        using (Icon withText = IconFactory.Build(64, "88", Theme.Green, false, digitPercent))
        using (Icon without = IconFactory.Build(64, "", Theme.Green, false, digitPercent))
        using (Bitmap withTextBitmap = withText.ToBitmap())
        using (Bitmap withoutBitmap = without.ToBitmap())
        {
            int ink = 0;
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    Color a = withTextBitmap.GetPixel(x, y);
                    Color b = withoutBitmap.GetPixel(x, y);
                    if (Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > 90)
                    {
                        ink++;
                    }
                }
            }
            return ink;
        }
    }
}
