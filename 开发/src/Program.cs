using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DeviceBattery
{
    internal static class Program
    {
        public static bool ShowPanelOnStart;
        public static bool ShowSettingsOnStart;

        [STAThread]
        private static void Main()
        {
            string[] arguments = Environment.GetCommandLineArgs();

            if (HasArgument(arguments, "--once") || HasArgument(arguments, "--snapshot"))
            {
                Environment.ExitCode = RunOnce();
                return;
            }

            if (HasArgument(arguments, "--autostart"))
            {
                string mode = ValueAfter(arguments, "--autostart");
                Environment.ExitCode = AutoStart.RunFromCommandLine(string.IsNullOrEmpty(mode) ? "on" : mode);
                return;
            }

            if (HasArgument(arguments, "--listen"))
            {
                Environment.ExitCode = RunListen(ValueAfter(arguments, "--listen"));
                return;
            }

            if (HasArgument(arguments, "--help") || HasArgument(arguments, "/?"))
            {
                ShowHelp();
                return;
            }

            if (Native.IsLowIntegrity())
            {
                ShowRestrictedStartupHelp();
                return;
            }

            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs args)
            {
                Log.Error("Unhandled: " + args.ExceptionObject);
            };
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs args)
            {
                Log.Error("ThreadException: " + args.Exception);
            };
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            ShowPanelOnStart = HasArgument(arguments, "--panel");
            ShowSettingsOnStart = HasArgument(arguments, "--settings");

            bool createdNew;
            using (Mutex mutex = new Mutex(true, SingleInstance.MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    // 拿不到锁说明已有实例在跑：不能改便携标记，否则会把正在运行的
                    // 实例和下一次启动的配置文件路径一起改掉。给出提示并非零退出。
                    SingleInstance.SignalExisting();
                    Console.Error.WriteLine("已有 VoltPick 实例在运行，本次参数未生效。");
                    Environment.ExitCode = 4;
                    return;
                }

                // 便携标记会改变配置文件位置，必须在拿到单实例锁之后再写。
                ApplyPortableArgument(arguments);

                SingleInstance.Listen();
                Native.EnableDpiAwareness();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try
                {
                    Application.Run(new TrayApp());
                }
                catch (Exception ex)
                {
                    Log.Error("Fatal: " + ex);
                    throw;
                }
                GC.KeepAlive(mutex);
            }
        }

        private static void ApplyPortableArgument(string[] arguments)
        {
            try
            {
                if (HasArgument(arguments, "--portable"))
                {
                    File.WriteAllText(AppSettings.PortableMarker, "portable", Encoding.UTF8);
                }
                else if (HasArgument(arguments, "--no-portable"))
                {
                    if (File.Exists(AppSettings.PortableMarker))
                    {
                        File.Delete(AppSettings.PortableMarker);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warn("处理便携模式参数失败：" + ex.Message);
            }
        }

        private static bool HasArgument(string[] arguments, string name)
        {
            for (int i = 1; i < arguments.Length; i++)
            {
                if (string.Equals(arguments[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string ValueAfter(string[] arguments, string name)
        {
            for (int i = 1; i < arguments.Length - 1; i++)
            {
                if (string.Equals(arguments[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return arguments[i + 1];
                }
            }
            return null;
        }

        private static int RunOnce()
        {
            // 控制台默认按系统代码页编码；这里尝试切到 UTF-8，失败时保持系统代码页。
            // 文件本身一直是 UTF-8，不受这里影响。
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch (Exception) { }

            // 主实例在跑时，--once 会和它抢同一批 HID 设备：打不开或超时会被误报成
            // “设备没响应”，还会把调试日志写进用户的主日志。这里直接说清楚，不启动服务。
            if (SingleInstance.IsRunning())
            {
                string message = "已有 VoltPick 实例在运行，请先退出托盘程序再执行 --once。";
                try
                {
                    Dictionary<string, object> error = new Dictionary<string, object>();
                    error["error"] = message;
                    string ignoredText;
                    WriteOnceJson(error, out ignoredText);
                }
                catch (Exception)
                {
                }
                Console.Error.WriteLine(message);
                return 4;
            }

            // 已确认没有实例在跑，此时才允许改便携标记，再加载对应目录的配置。
            ApplyPortableArgument(Environment.GetCommandLineArgs());

            BatteryService service = null;
            try
            {
                AppSettings.Load();
                service = new BatteryService();
                // Start() 会主动唤醒线程并完成首轮发现/读取；这里不要再排一次手动查询，
                // 否则 --once 会对同一设备读两次。
                service.Start(false);

                DateTime deadline = DateTime.Now.AddSeconds(10);
                BatterySnapshot snapshot = service.GetSnapshot();
                while (DateTime.Now < deadline)
                {
                    Thread.Sleep(250);
                    snapshot = service.GetSnapshot();
                    if (service.HasDiscovered)
                    {
                        // 启动时已经请求过一次；这里只等首轮查询完成，避免同一设备被连读两次。
                        // 等到「每台设备都已经有结论」：读到值、终态（不支持/未连接/蓝牙关），
                        // 或者已经至少查过一次。以前这里对“还没轮到查询”的设备（比如未连接的
                        // 蓝牙耳机要拖满 9 秒超时）空等到 15 秒，--once 因此要 17 秒才返回。
                        DateTime queryDeadline = DateTime.Now.AddSeconds(8);
                        while (DateTime.Now < queryDeadline)
                        {
                            Thread.Sleep(150);
                            snapshot = service.GetSnapshot();
                            if (AllSettledForOnce(snapshot))
                            {
                                break;
                            }
                        }

                        // 只有“在线但还没读出数字”的设备才值得再等一轮（鼠标刚被唤醒时常见）；
                        // 其它情况立刻收工。
                        if (HasPendingOnline(snapshot))
                        {
                            Thread.Sleep(900);
                            snapshot = service.GetSnapshot();
                            if (!HasAnyPercent(snapshot) && HasPendingOnline(snapshot))
                            {
                                service.RequestRefreshAll();
                                Thread.Sleep(1200);
                                snapshot = service.GetSnapshot();
                            }
                        }
                        snapshot = service.GetSnapshot();
                        break;
                    }
                }

                Dictionary<string, object> root = new Dictionary<string, object>();
                root["timestamp"] = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
                root["bluetoothRadioKnown"] = snapshot.BluetoothRadioKnown;
                root["bluetoothRadioOn"] = snapshot.BluetoothRadioOn;
                root["bluetoothError"] = snapshot.BluetoothError;
                List<object> devices = new List<object>();
                bool anyPercent = false;
                for (int i = 0; i < snapshot.Devices.Count; i++)
                {
                    DeviceState device = snapshot.Devices[i];
                    Dictionary<string, object> item = new Dictionary<string, object>();
                    item["id"] = device.Id;
                    item["name"] = device.DisplayName;
                    item["category"] = device.CategoryText;
                    item["transport"] = device.TransportText;
                    item["status"] = device.StatusText;
                    item["connected"] = device.Connected;
                    item["batterySupported"] = device.BatterySupported;
                    item["percent"] = device.HasValue ? (object)device.PercentOrZero : null;
                    item["charging"] = device.LastReading != null && device.LastReading.Charging.HasValue
                        ? (object)device.LastReading.Charging.Value : null;
                    item["millivolts"] = device.LastReading != null && device.LastReading.Millivolts.HasValue
                        ? (object)device.LastReading.Millivolts.Value : null;
                    item["leftPercent"] = device.LastReading != null && device.LastReading.LeftPercent.HasValue
                        ? (object)device.LastReading.LeftPercent.Value : null;
                    item["rightPercent"] = device.LastReading != null && device.LastReading.RightPercent.HasValue
                        ? (object)device.LastReading.RightPercent.Value : null;
                    item["casePercent"] = device.LastReading != null && device.LastReading.CasePercent.HasValue
                        ? (object)device.LastReading.CasePercent.Value : null;
                    item["source"] = device.SourceText;
                    item["timestamp"] = device.LastReading == null || device.LastReading.Timestamp == DateTime.MinValue
                        ? null
                        : device.LastReading.Timestamp.ToString("o", CultureInfo.InvariantCulture);
                    item["error"] = device.LastError;
                    item["unsupportedReason"] = device.UnsupportedReason;
                    item["queryCount"] = device.QueryCount;
                    item["successCount"] = device.SuccessCount;
                    if (device.HasValue)
                    {
                        anyPercent = true;
                    }
                    devices.Add(item);
                }
                root["devices"] = devices;

                string text;
                string path = WriteOnceJson(root, out text);
                Console.WriteLine(text);
                if (string.IsNullOrEmpty(path))
                {
                    Console.Error.WriteLine("--once 结果无法写盘（exe 目录和配置目录都不可写）。");
                    return 3;
                }
                return anyPercent ? 0 : (snapshot.Devices.Count > 0 ? 1 : 2);
            }
            catch (Exception ex)
            {
                Log.Error("--once 失败：" + ex);
                try
                {
                    Dictionary<string, object> error = new Dictionary<string, object>();
                    error["error"] = ex.ToString();
                    string ignoredText;
                    WriteOnceJson(error, out ignoredText);
                }
                catch (Exception)
                {
                }
                return 3;
            }
            finally
            {
                if (service != null)
                {
                    service.Dispose();
                }
            }
        }

        /// <summary>
        /// --once 的 JSON 默认写 exe 同目录；安装在 Program Files 这类只读位置时
        /// 回退到配置目录，避免“读到了电量却因为写不了文件而失败”。
        /// </summary>
        private static string WriteOnceJson(Dictionary<string, object> root, out string text)
        {
            text = new JavaScriptSerializer().Serialize(root);
            string primary = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "device-battery-once.json");
            try
            {
                File.WriteAllText(primary, text, new UTF8Encoding(false));
                return primary;
            }
            catch (Exception ex)
            {
                Log.Warn("--once 写 exe 目录失败，改试配置目录：" + ex.Message);
            }
            try
            {
                string folder = AppSettings.ConfigDirectory;
                Directory.CreateDirectory(folder);
                string fallback = Path.Combine(folder, "device-battery-once.json");
                File.WriteAllText(fallback, text, new UTF8Encoding(false));
                return fallback;
            }
            catch (Exception ex)
            {
                Log.Error("--once 写配置目录失败：" + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// --once 的收工条件：所有设备都已有结论（读到值、终态，或至少查过一次）。
        /// 只要还有“在线却既没值也没查过”的设备就继续等。
        /// </summary>
        internal static bool AllSettledForOnce(BatterySnapshot snapshot)
        {
            if (snapshot == null || snapshot.Devices == null || snapshot.Devices.Count == 0)
            {
                return true;
            }
            for (int i = 0; i < snapshot.Devices.Count; i++)
            {
                DeviceState device = snapshot.Devices[i];
                if (device.HasValue || device.QueryCount > 0)
                {
                    continue;
                }
                if (!device.BatterySupported)
                {
                    continue;
                }
                if (device.Status == DeviceStatus.Unsupported ||
                    device.Status == DeviceStatus.BluetoothOff ||
                    device.Status == DeviceStatus.Offline)
                {
                    continue;
                }
                return false;
            }
            return true;
        }

        /// <summary>还有没有“在线但没读到数字”的设备（这种才值得再补一次查询）。</summary>
        internal static bool HasPendingOnline(BatterySnapshot snapshot)
        {
            if (snapshot == null || snapshot.Devices == null)
            {
                return false;
            }
            for (int i = 0; i < snapshot.Devices.Count; i++)
            {
                DeviceState device = snapshot.Devices[i];
                if (device.HasValue)
                {
                    continue;
                }
                if (device.Status == DeviceStatus.Online || device.Status == DeviceStatus.Charging)
                {
                    return true;
                }
            }
            return false;
        }
        private static bool HasAnyPercent(BatterySnapshot snapshot)
        {
            for (int i = 0; i < snapshot.Devices.Count; i++)
            {
                if (snapshot.Devices[i].HasValue)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// --listen VID:PID：只读地探测某个设备的 HID 报文，结果写到 exe 同目录的
        /// listen-VID-PID.txt 并用记事本打开。这一步只被动读取，不向设备写任何字节。
        /// </summary>
        private static int RunListen(string target)
        {
            int vid;
            int pid;
            if (!ListenTool.TryParseVidPid(target, out vid, out pid))
            {
                MessageBox.Show("用法：VoltPick.exe --listen VID:PID\\n\\n例如：VoltPick.exe --listen 1D57:FA60",
                    "VoltPick", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 1;
            }

            const int listenMs = 15000;
            MessageBox.Show("即将只读探测 " + ListenTool.Hex4(vid) + ":" + ListenTool.Hex4(pid) +
                " 共 15 秒。\\n\\n点确定后请持续操作这个设备（动鼠标、按键、插拔充电线），" +
                "程序只读取报告、不会向设备写入任何内容。",
                "VoltPick · 报文探测", MessageBoxButtons.OK, MessageBoxIcon.Information);

            try
            {
                string text = ListenTool.Run(vid, pid, listenMs);
                string writeError;
                string path = ListenTool.SaveReport(vid, pid, text, out writeError);
                if (string.IsNullOrEmpty(path))
                {
                    MessageBox.Show("探测结果写盘失败：" + (writeError ?? "未知错误"),
                        "VoltPick", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return 3;
                }
                try
                {
                    Process.Start(new ProcessStartInfo("notepad.exe", "\"" + path + "\"")
                    {
                        UseShellExecute = true
                    });
                }
                catch (Exception)
                {
                    MessageBox.Show("探测结果已写到：\\n" + path, "VoltPick",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return 0;
            }
            catch (Exception ex)
            {
                Log.Error("--listen 失败：" + ex);
                MessageBox.Show("探测失败：" + ex.Message, "VoltPick",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 3;
            }
        }

        private static void ShowHelp()
        {
            MessageBox.Show(
                AppInfo.DisplayName + "\n\n" +
                "用法：\n" +
                "  VoltPick.exe                 启动托盘程序\n" +
                "  VoltPick.exe --panel         启动并显示面板\n" +
                "  VoltPick.exe --settings      启动并打开设置\n" +
                    "  VoltPick.exe --once          读取一次，写出 device-battery-once.json（需先退出托盘实例）\n" +
                "  VoltPick.exe --snapshot      同 --once\n" +
                "  VoltPick.exe --autostart on|off\n" +
                "  VoltPick.exe --listen VID:PID 只读探测设备报文（如 --listen 1D57:FA60）\n" +
                "  VoltPick.exe --portable      使用 exe 同目录的 settings.json\n" +
                "  VoltPick.exe --no-portable   使用 %APPDATA%\\VoltPick\\settings.json\n",
                "VoltPick", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static void ShowRestrictedStartupHelp()
        {
            string folder = Path.GetDirectoryName(Application.ExecutablePath);
            MessageBox.Show(
                "这个程序是以「受限权限」启动的，Windows 会拦截托盘图标。\n\n" +
                "请打开资源管理器，进入这个文件夹：\n" + folder + "\n\n" +
                "在资源管理器里双击「VoltPick.exe」运行，不要从聊天窗口/网页直接点开。",
                "VoltPick", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
