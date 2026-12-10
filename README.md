# VoltPick

**A Windows system-tray battery monitor for wireless mice, keyboards, headsets and gamepads.**

VoltPick reads each device's own battery interface - standard HID, the Bluetooth Battery Service, Logitech HID++ 2.0 and selected vendor protocols. It shows one tray icon, a device panel, a 7-day history and low-battery alerts. No installer, no admin rights, no network access. Devices that cannot report battery stay hidden instead of showing a guess.

Version **v1.1** · Windows 10/11 (x64) · .NET Framework 4.8 · single exe

[简体中文](#中文说明)

| 深色 | 浅色 |
| --- | --- |
| ![设备面板（深色）](开发/assets/screenshots/panel-dark.png) | ![设备面板（浅色）](开发/assets/screenshots/panel-light.png) |

## 中文说明

VoltPick 是一个只在本地运行的 Windows 托盘电量工具，用来查看鼠标、键盘、耳机和手柄的电量。它不安装驱动、不联网、不需要管理员权限，只读取设备自己上报的数据；读不到就不显示，不用估计值凑数。

### 目录

- [快速开始](#快速开始)
- [功能](#功能)
- [支持范围](#支持范围)
- [命令行](#命令行)
- [配置与数据](#配置与数据)
- [系统要求](#系统要求)
- [常见问题](#常见问题)
- [当前边界](#当前边界)
- [更新日志](#更新日志)
- [开发与构建](#开发与构建)
- [反馈与作者](#反馈与作者)

## 快速开始

1. 双击 `VoltPick.exe`。不需要安装，也不会写入系统目录。
2. 托盘会出现一个 VoltPick 图标：左键打开设备面板，右键打开菜单，鼠标悬停可以直接看各设备电量。
3. Windows 11 如果找不到图标：打开「任务栏设置 → 其他系统托盘图标」，把「VoltPick」打开。程序无法可靠检测图标是否被系统收进了 `^`。
4. 默认配置在 `%APPDATA%\VoltPick\settings.json`。想放 exe 同目录，运行一次 `VoltPick.exe --portable`。

首次启动会读取设备，并在托盘弹出一条提示；之后不再重复。低电量提醒默认开启，可在设置 → 通知调整。

## 功能

### 托盘图标

- 托盘只显示**一个** VoltPick 图标，默认显示电量最低的设备；多台设备的内容在悬停提示和面板里看。
- 默认图标内容是「仅电量数字」，可在设置 → 显示 → 图标内容切换成「设备图形 + 电量」。
- 数字大小、图标样式、数字字体和颜色都可调；低电自动变红，充电时切换到充电色。
- 托盘右键 →「状态栏显示」可以固定到某台设备，或固定到鼠标/键盘/耳机/手柄类别；设备断开后自动回退。
- 悬停提示会按「电量最低优先」排列所有设备。Windows 对提示文字有 63 字符上限，超出的设备概括成「另 N 台」，无法显示全时以面板为准。

### 设备面板

- 左键托盘打开，显示已连接设备的电量、状态和更新时间；最多显示 4 张卡片，更多设备用滚轮/滚动条查看。
- 卡片上点右键可以：单独刷新这台设备、查看它的电量历史、固定/取消固定到托盘、恢复自动隐藏、复制设备信息。
- 面板右上角有「刷新」；底部有「设置」「诊断」「历史」，以及设备和蓝牙状态提示。
- 读不到电量的设备默认不占卡片。已识别的设备记录仍保留在设置 → 设备里，可在那里重命名、单独设低电阈值，或显式选择「读不到电量也显示」。

### 电量历史

- 默认保留最近 7 天的本地采样；每台设备最多 1200 个采样点。
- 采样规则：读数变化时记录；数值不变时最多每 30 分钟补一个点，所以曲线既能反映变化，也不会无限膨胀。
- 可看最近 24 小时、最近 7 天趋势，以及「统计」页的放电速率、续航估算、剩余时间、充电速率等；鼠标悬停在曲线上可查看该时刻的具体电量。
- 支持把当前设备、当前范围导出为 CSV（UTF-8 BOM，Excel 直接打开中文不乱码），也可以清空全部历史。
- 历史文件和设置分开存放，不联网；超过 2 小时的间隔会画成断点，不做插值。

### 低电提醒

- 20% / 15% / 10% / 5% 四档可自选，至少保留一档；同一档位只提醒一次。
- 单台设备可在设置 → 设备里单独设阈值（关闭 / 5% / 10% / 15% / 20% / 25% / 30%），自定义阈值优先于全局档位。
- 支持免打扰时段和「全屏时也不弹提醒」。
- 电量回升 5% 或开始充电后，提醒状态会重置。

### 主题与任务栏

- 主题支持跟随系统 / 浅色 / 深色，作用于面板、设置、历史和诊断窗口。
- 任务栏挂件默认开启：在通知区左侧显示「设备类型图标 + 百分比」，默认一次只显示一个设备，悬停滚轮切换；低电变红，充电带蓝色闪电，休眠/过期变淡。显示样式只有一处设置——托盘图标的「显示样式」，托盘和任务栏同时跟随；另有单设备并排与品牌色开关。
- 任务栏挂件按「图标 + 百分比 + 充电标记」等宽槽位排版：百分比整段左对齐紧贴图标，切换设备或电量变化时宽度不跳动，高 DPI 下整体等比放大。文字用分层窗口逐像素 alpha 绘制，边缘抗锯齿（实测灰度层次从 10 级提升到 65 级以上）；提交失败会自动退回色键绘制，功能不中断。布局颜色参考项目 `widget.cpp` / `brands.cpp`；任务栏条布局失败会在 3 秒内自动回退托盘图标，托盘仍然保留。只支持 Win10/11 底部横向任务栏。
- 滚轮钩子只负责把「光标在挂件上」的滚轮事件投递成一条消息，真正的切换回到正常消息循环里做：低级鼠标钩子回调有系统强制的时间预算，在里面建窗口或改窗口位置会被摘钩甚至让进程退出。快照没变化时也不重建布局，每秒轮询几乎零开销。
- ZOWIE 等只回报电压的设备，只有在设置里显式开启「按电压估算」后才按厂商标定档位显示电量，卡片会标注来源。

### 诊断与报文探测

- 面板 → 诊断 可以查看版本、系统、配置/日志路径、蓝牙状态和每台设备的读数原因。
- 支持复制诊断文本、导出文本、打开日志目录、清空日志。
- 「报文探测…」或命令行 `--listen VID:PID` 会只读监听设备 15 秒，记录 HID 集合和主动上报的报文；不会向设备写入任何字节。报告默认写到 `%APPDATA%\VoltPick\reports\`，便携模式写到 exe 同目录。

## 支持范围

### 读取原则

VoltPick 读取设备自己上报的电量，不猜测、不插值、不伪造 0%。读不到电量的设备不会出现在托盘/面板；记录仍保留在设置 → 设备，方便以后识别或手动放开显示。

支持的通道包括：标准 HID 电池页、蓝牙 LE 标准电池服务、蓝牙厂商服务、罗技 HID++ 2.0、部分 2.4G 接收器厂商协议、Windows.Gaming.Input / XInput 手柄电量，以及 AirPods/Beats 的 BLE 广播。

### 已支持的品牌与通道

协议表按仓库当前实现整理，截至 v1.1。没有实机验证的型号仍按「读不到就不显示」回退。

| 品牌 / 通道 | 覆盖设备 | 实现方式 |
| --- | --- | --- |
| **罗技 Logitech** | Lightspeed / Unifying / Bolt 接收器后面的无线鼠标、键盘、耳机 | HID++ 2.0，Feature `0x1000` BATTERY_STATUS |
| **雷蛇 Razer** | 无线鼠标、键盘、BlackShark 耳机 | 90 字节 HID 特征报文（同 Synapse / OpenRazer），命令类 `0x07` 的 `0x80` 电量 / `0x84` 充电 |
| **赛睿 SteelSeries** | Arctis Nova / Arctis 7+ / GameBuds 耳机，Rival 3 / Aerox 3·5·9 无线鼠标 | `0xFFC0` 配置集合：耳机 `B0` 交换、鼠标 `AA` / `D2` 交换 |
| **WLmouse / Lamzu / G-Wolves** | Beast X 系列、Maya X、G-Wolves 无线鼠标 | `0x83` 查询（旧固件回退 `0x8F`），电压/电量帧逐字节校验 |
| **MCHOSE** | M7 / A7 / L7 / K7（0x5253）、A5 Pro Max（0x2023）、G7（0xA8A5） | 取反载荷的 `0x11` / `0x12` 特征报文，以及 `0x83`、`AA 30` 两种回包 |
| **Pulsar / VXE / Hitscan** | X2 系列、VXE R1 系列、Hyperlight | 17 字节 `08 04` 帧，校验 `85 - 前16字节之和` |
| **华硕 ROG / TUF** | Gladius III、Harpe Ace、Keris、Chakram、Spatha X、Strix Impact II 等无线鼠标 | 厂商集合上发 65 字节 `00 12 07`，回显 `12 07`，电量在 `+4`、充电在 `+9`；老型号档位 ×25 |
| **HyperX** | Cloud II Wireless（`0696` / `018B` 两种接收器） | 厂商集合 `FF90:0305` 上发 52 字节 `06 FF BB <命令>`，电量在 `[7]`、充电在 `[4]` |
| **JBL** | Quantum 910 Wireless | 耳机主动推送报告 `0x08`，电量在第 1 字节（无请求可发，也没有充电标志） |
| **ATK** | ATK 无线鼠标（如 A9 系列） | 厂商 HID，自动读鼠标本体型号 |
| **Airoha 方案** | 用该方案的部分 TWS 耳机（如部分 REDMI Buds） | 蓝牙 GATT 厂商服务 |
| **标准 HID 电池页** | 多数蓝牙键鼠、部分 2.4G 接收器（不限品牌） | HID 使用页 `0x06` 的 `0x20` StateOfCharge / `0x24` RelativeStateOfCharge，Feature 优先、Input 回退 |
| **蓝牙 LE 标准电量服务** | 提供 `0x180F` 的耳机、键鼠 | GATT `0x180F` / `0x2A19` |
| **VGN / VXE / ATK 键盘**（Evision） | S99、V98 PRO、N75 PRO、VXE75、V87、ATK V75X | FF1C:0092 集合的 `04 … 1A` 问答，接收器最多每 10 分钟问一次 |
| **AULA / MCHOSE 键盘**（BY 接收器） | AULA F75/F87/F99、MCHOSE G75 V2/K99 V3 | `3554:FA09/FB40`、`41E4:2001`，20 字节 `13 4A` 帧 |
| **MCHOSE GLW** | G75 V2、G87 V2、K99 V3（`3837:3033`） | 65 字节 GLW 功能配置读 `55 05`，payload[32] 是电量+充电位 |
| **SONiX 键盘** | AULA F108 Pro、AJAZZ AK820 MAX / AK980 V2 | 接口 3 的 FF60:0061 集合，`20 01 00 LL` 回包 |
| **Corsair** | Void / HS70 系列（18 个 PID）、Virtuoso XT / HS80 MAX（Bragi） | Void 的 `C9 64` 状态报告；Bragi 的 `02 09 02` 属性 GET |
| **HyperX 旧款** | Cloud Flight、Stinger Core Wireless、Cloud Alpha Wireless | 电压报告 + HeadsetControl 标定曲线（Flight/Alpha），feature FF 问答（Stinger） |
| **Razer 耳机** | BlackShark V3 / V2 Pro (2023)、Barracuda X Chroma | FF14 属性协议；V3 限每 30 分钟问一次，避免耳机重启 |
| **罗技 G533** | G533 无线耳机（`046D:0A66`） | 固定 HID++ 请求读电压，按 HeadsetControl 曲线换算 |
| **Scyrox / ATK 8K / LAMZU / Kysona** | Scyrox V6/V8、ATK Fire X 8K、LAMZU 4K、Kysona M600 | CompX report 8 的 17 字节 `08 04` 帧（与 Pulsar 同族） |
| **AULA 8K 鼠标** | X9 Ultra、V9 / V9 Max+（`320F:22A0`） | START→电量→END 三段式事务，64 字节 report 04 |
| **Endgame Gear 4K** | OP1w 4k / XM2w 4k 各版本（`3367:1970`） | feature A1 问答，B4 读电量、0E 读鼠标型号 |
| **ZOWIE DW** | FK2-DW、U2-DW、S2-DW、EC-DW（`04A5:800A/8008`） | 输出 FF03 / 输入 FF04 双集合；只回报电压，设置里开启「按电压估算」后才显示档位电量 |
| **Redragon / Areson** | M913 Impact Elite、M915RGB-WL（`25A7:FA07/FA08`） | feature 请求 + input 回包，17 字节帧整帧和 `0x55` |
| **Xbox 手柄** | Xbox One / Series、GameSir（部分） | Windows.Gaming.Input 精确毫瓦时读数，回退 XInput 粗档位 |
| **PlayStation 手柄** | DualShock 4、DualSense、DualSense Edge | USB/BT 输入报告里的电量位，BT 下先读 feature 05 切完整报告 |
| **AirPods / Beats** | 支持邻近配对广播的型号 | BLE 厂商数据（公司 `0x004C`，类型 `0x07`）里的左右耳/充电盒电量，被动监听、不发送报文 |

### 按设备类型

| 设备类型 | 连接方式 | 电量 |
| --- | --- | --- |
| 鼠标 | 标准 HID 电量接口 | ✅ Feature 优先、Input 回退 |
| 鼠标 | 蓝牙 LE 标准电池服务 | ✅ |
| 鼠标 | 罗技接收器（Lightspeed / Unifying / Bolt） | ✅ HID++ 2.0 |
| 鼠标 | ATK 接收器 | ✅ 厂商 HID，可显示鼠标本体型号 |
| 鼠标 | 其它厂商私有 2.4G 接收器 | ⚠️ 未实现协议时读不到，按规则不显示 |
| 键盘 | 标准 HID 电量接口 | ✅ 不绑定 VID/PID 或品牌 |
| 键盘 | 蓝牙 LE | ✅ 含 HID over GATT 发现 |
| 键盘 | 罗技 HID++ 2.0 | ✅ 读设备名后自动归类为键盘 |
| 键盘 | 有线且无电量接口 | ⚠️ 自动忽略，记录保留 |
| 耳机 | 蓝牙 LE 标准电池服务 | ✅ 单总值；固件提供实例时显示 L/R/充电盒 |
| 耳机 | 蓝牙 LE 厂商私有服务 | ✅ 部分型号可读到左右耳分别的电量 |
| 耳机 | 罗技 HID++ 2.0 | ✅ G 系列无线耳机 |
| 耳机 | 其它 2.4G 接收器 | ❌ 通常只传音频和按键，不传电量；按「读不到就不显示」规则不出现在面板 |
| 耳机 | 经典蓝牙（仅 HFP） | ❌ 通道被 Windows 音频独占，程序不抢占音频 |
| 耳机 | AirPods / Beats 的 BLE 邻近广播 | ✅ 被动监听厂商广播，左右耳/充电盒分别显示 |
| 手柄 | Xbox One / Series、GameSir | ✅ Windows.Gaming.Input 精确电量；回退 XInput 粗档位 |
| 手柄 | DualShock 4 / DualSense / Edge | ✅ USB 与蓝牙输入报告，蓝牙先读 feature 05 |
| 手柄 | 其它 XInput 手柄 | ⚠️ 只有粗档位（0/25/50/100%），卡片会标注 |

### 读不到电量时

Keychron 等厂商的私有 HID 协议，以及多数国产 2.4G 接收器（名字形如 `2.4G Receiver`、且不暴露标准电池页的设备），目前读不到电量。Corsair Void 耳机与 Bragi 接收器已经支持，但 Bragi 无线鼠标和部分冷门型号仍未实现。这些设备按「读不到就不显示」的规则不出现在面板，记录保留在设置 → 设备里。

新设备协议靠公开逆向资料实现；没有实机样本的型号一律按「读不到就不显示」回退。如果你手上的设备没出现：

1. 打开面板 → 诊断 →「报文探测…」，或运行 `VoltPick.exe --listen VID:PID`。
2. 按提示操作设备 15 秒（动鼠标、按键、插拔线），程序只读记录，不写入。
3. 把报告、设备型号、连接方式和 VID:PID 一起反馈。

想确认某台设备走的是哪条通道：打开 **设置 → 关于 → 支持范围**，或看日志里的「设备发现」一行；面板 → 诊断里也有每台设备的来源。

## 命令行

除双击启动外，`VoltPick.exe` 支持以下参数：

| 参数 | 作用 |
| --- | --- |
| `--panel` / `--settings` | 首次启动时直接打开设备面板 / 设置。已有托盘实例时只会唤醒/切换面板 |
| `--once` / `--snapshot` | 读取一次所有设备，写出 `device-battery-once.json` 后退出。已有托盘实例时直接返回 4 |
| `--listen VID:PID` | **只读**探测某设备的 HID 报文 15 秒，报告写到 `%APPDATA%\VoltPick\reports\listen-VID-PID.txt` 并用记事本打开；不会向设备写入任何字节。例如 `--listen 1D57:FA60` |
| `--autostart on/off` | 设置开机自启（当前用户，HKCU） |
| `--portable` / `--no-portable` | 切换便携模式（配置/历史/报告放 exe 同目录 / `%APPDATA%`） |
| `--help` | 显示参数帮助 |

`--once` 的退出码：

- `0`：至少一台读出电量。
- `1`：发现了设备，但都没有读到电量。
- `2`：没发现设备。
- `3`：运行异常，或结果无法写盘。
- `4`：已有托盘实例在运行，先退出托盘程序再执行。

结果默认写 exe 同目录的 `device-battery-once.json`；exe 目录只读时会自动改写到配置目录。探测报告优先写配置目录的 `reports`，失败回退 exe 同目录的 `reports`。

```powershell
.\VoltPick.exe --once
.\VoltPick.exe --listen 1D57:FA60
.\VoltPick.exe --autostart on
.\VoltPick.exe --portable
```

`--listen` 建议先退出托盘实例：两个进程同时访问同一台 HID 设备可能让读数超时，虽然不会写入任何配置。

## 配置与数据

| 内容 | 默认位置 | 便携模式 |
| --- | --- | --- |
| 设置 | `%APPDATA%\VoltPick\settings.json` | exe 同目录 `settings.json` |
| 电量历史 | `%APPDATA%\VoltPick\battery-history.json` | exe 同目录 |
| 探测报告 | `%APPDATA%\VoltPick\reports\` | exe 同目录 `reports\` |
| 日志 | `%LOCALAPPDATA%\VoltPick\logs\tray.log` | 仍是 LocalAppData（不跟便携模式） |
| `--once` 结果 | exe 同目录，只读时配置目录 | 同左 |
| 便携标记 | exe 同目录 `portable.txt` | - |

- 程序只在本地运行：不联网、不上传数据、没有遥测。
- 不需要管理员权限；开机自启写在当前用户的 `HKCU\...\Run`。
- 电量查询只读设备上报的电池/型号信息，不修改 DPI、灯光、宏或配对状态。`--listen` 更严格，只读取，不发送任何字节。
- 日志会把 MAC 地址脱敏；配置和历史都留在本机，删除对应文件即可重置。
- 设置页「关于」里有配置目录和「打开目录」按钮；「恢复默认」只重置设置，不删除历史文件（历史可在历史页单独清空）。

## 系统要求

- Windows 10 / Windows 11（x64）。
- .NET Framework 4.8。Windows 10 1903+ 和 Windows 11 通常自带；旧系统需要先安装。
- 不需要安装 SDK、不需要管理员权限；运行只需要一个 `VoltPick.exe`。
- 蓝牙设备需要系统有可用的蓝牙适配器；蓝牙关闭时相关设备会显示明确原因，不会伪造 0%。

少数纯外观 API 缺失时只会降级，不影响读取电量：

| 依赖 | 最低系统 | 缺失时 |
| --- | --- | --- |
| `SetProcessDpiAwarenessContext` | Win10 1703 | 回退 `SetProcessDPIAware` |
| `DwmSetWindowAttribute`（标题栏明暗） | Win10 1809 | 标题栏保持系统默认色 |
| `DwmSetWindowAttribute`（窗口圆角） | Win11 22000 | 回退 `Region` 裁剪，圆角有锯齿 |
| 蓝牙 LE（WinRT） | Win10 1703+ 且有 BLE 适配器 | 蓝牙设备显示「蓝牙已关闭」或读取失败原因 |

版本显示使用注册表真实版本：`Environment.OSVersion` 在 Win10/11 上会返回兼容性伪装值 `6.2.9200`，不能用来区分系统版本。Windows 11 的 `ProductName` 也可能仍是 "Windows 10"，程序按 build ≥ 22000 自动纠正。

## 常见问题

**托盘里找不到图标？**

Windows 11 把新图标收进了 `^`。打开「任务栏设置 → 其他系统托盘图标」，把 VoltPick 打开。程序无法可靠检测这一状态，所以不会自动提示第二次。

**设备没有出现在面板？**

先看设置 → 设备里的记录和状态。读不到电量的设备按规则不占卡片；确认设备已连接、蓝牙已打开，或在该设备上勾选「读不到电量也显示」。耳机放进充电盒、2.4G 接收器不提供电量、经典蓝牙 HFP 被音频占用，都会导致暂时读不到。

**蓝牙显示已关闭？**

打开系统蓝牙后程序会自动重查；也可以点面板「刷新」或设置里的查询间隔等待下一轮。蓝牙关闭不会影响 HID/2.4G 设备。

**历史是空的？**

需要先成功读取一次电量才会开始记录；确认设置 → 常规里的「记录电量历史」开启。历史只保留最近 7 天，清空后不可恢复。

**`--once` 返回 4？**

已有托盘实例在运行。先右键托盘 → 退出，再运行 `--once`；两个进程同时查询同一批 HID 设备会互相干扰。

**任务栏条不显示？**

任务栏挂件默认开启，只支持 Win10/11 底部横向任务栏。布局失败会在 3 秒后回退托盘图标；可在设置 → 显示里关掉，不影响托盘功能。默认一次只显示一个设备，悬停挂件滚动滚轮即可切换。

**怎么迁移到便携模式？**

运行 `VoltPick.exe --portable` 后，设置/历史/报告写到 exe 同目录。迁移前把旧的 `settings.json` 和 `battery-history.json` 复制过去；日志仍在 `%LOCALAPPDATA%`。

**电量数字会跳来跳去吗？**

设备电量计可能在两个稳定状态之间切换。读数与上次确认值相差 ≥10 个百分点时会先挂起，需连续两次读到同一新值才生效；挂起期间显示旧值，最多 2 分钟再确认一次。

## 当前边界

- **不伪造读数**：读不到就不显示。托盘和面板只列出当前连接且能真正读出电量的设备；默认不显示 0%、不插值、不做电压换算。只有 ZOWIE 等只回报电压的设备，在用户显式开启「按电压估算」后才按厂商标定档位换算，卡片会标注来源。
- **大跳变需确认**：设备侧电量计会在两个稳定状态之间切换（实测某 2.4G 鼠标在 40% 与 55% 之间来回）。读数与上次确认值相差 ≥10 个百分点时会挂起，连续两次读到同一新值才生效，避免历史曲线被画成锯齿。
- **托盘是单图标模式**：默认自动选最低电量设备，也可在托盘右键固定某台设备/类别；多台设备同时查看请用悬停提示或面板。
- **经典蓝牙 HFP**：Windows 音频占用 HFP 通道时无法并行读取，Classic 设备明确降级。
- **键盘电量**：标准 HID / 蓝牙 LE 路径已实现；开发环境没有无线键盘样本，只验证了无键盘时枚举不崩溃和按设备名归类，实际读数仍以真机为准。
- **Windows 11 托盘**：新图标可能被收进 `^`，需要手动固定；程序无法可靠检测。
- **任务栏挂件**：默认开启，单设备 + 滚轮切换；失败回退托盘。品牌色默认关闭，开启后显示品牌色和百分比下进度条；受 TransparencyKey 路径限制，柔光和滑动动画不可用。
- **AirPods / Beats**：只被动监听 BLE 邻近广播，不发送配对/查询报文；不支持广播的型号读不到。
- **协议表**：按仓库当前实现整理；没有实机样本的型号按「读不到就不显示」回退，不代表一定支持。

## 更新日志

### v1.1

- 任务栏挂件默认开启，按参考项目移植并重做排版：图标 + 百分比分列、百分比左对齐紧贴图标、切换不跳宽，高 DPI 自适应；改用分层窗口逐像素 alpha 绘制，文字抗锯齿不再有硬边毛刺。
- 合并重复设置：托盘和任务栏共用同一个「显示样式」（仅电量数字 / 设备图标 + 电量），旧的双开关配置会自动迁移。
- 低电提醒的 20% / 15% / 10% / 5% 四档改为可自选，至少保留一档；单台设备的自定义阈值仍优先。
- 设备卡片支持右键菜单：单独刷新这台设备、查看该设备历史、固定/取消固定到托盘、恢复自动隐藏、复制设备信息。
- 电量历史支持 CSV 导出（当前设备、当前 24 小时或 7 天范围，UTF-8 BOM）。
- 修复历史「统计」页使用打开窗口时旧快照的问题；剩余时间/充满时间改用当前读数。
- 修复重命名设备会重置设备顺序。
- 修复主实例运行时 `--once` 误报「设备没响应」并污染主日志：现在明确返回 4。
- 修复探测报告写在只读 exe 目录失败：改写到配置目录 `reports`。
- 优化任务栏小组件：按渲染指纹缓存、legacy 字体按缩放复用、只改任务栏明暗时也刷新。
- 优化面板/托盘空闲重绘和提示文字写入；HID 热插拔只探测新增接口，结果不完整会回退完整扫描。
- 优化历史页 30 秒刷新：采样没变化时不重建设备下拉；ATK 型号按接收器序列号缓存，发现时不再每轮唤醒鼠标。
- 修复 `--once` 在只读 exe 目录时的输出回退。

### v1.0

初版：托盘电量、设备面板、7 天历史、低电提醒和多种厂商协议的只读读取。

## 开发与构建

```text
VoltPick/
├─ VoltPick.exe          开发版成品，双击即用
├─ README.md             本文件（程序帮助里也会打开它）
├─ AGENTS.md             开发约定
└─ 开发/
   ├─ src/               源码（C# 5，.NET Framework 4.8）
   ├─ tools/             测试与图标工具源码
   ├─ tests/             真机布局核对脚本
   ├─ lib/winmd/         编译所需的 WinRT 引用
   ├─ assets/            图标、源图、截图
   ├─ build.ps1          重新编译 exe（输出到上一层目录）
   └─ test.ps1           重建 exe 并跑全部自测
```

在 `开发/` 目录里执行：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
powershell -ExecutionPolicy Bypass -File .\test.ps1
```

- `build.ps1` 用系统自带的 .NET Framework 4.8 `csc.exe`，不需要安装 SDK；源码在 `src/**`，新增 `.cs` 放进 `src` 即参与编译，没有 csproj。
- `test.ps1` 会先重建 exe，再跑 **541 条断言 + 5 个冒烟程序**（托盘、历史、面板滚动、报文探测）；断言条数由 `tools/TestHarness.cs` 的 `ExpectedChecks` 核对，少跑一条也算失败。
- 编译使用 `/warn:4 /warnaserror+`：零警告是交付门槛。
- 手动工具：`tools/MakeIcon.cs` 生成 `assets/app.ico`，`tools/PerfCheck.cs` 量页面耗时，`tools/CompatCheck.cs` 查运行环境；它们不参与 `build.ps1`/`test.ps1`。
- 构建前先结束正在运行的 `VoltPick`，否则 exe 被锁会报 `error CS0016`：

```powershell
Get-Process -Name 'VoltPick' -ErrorAction SilentlyContinue | ForEach-Object { $_.Kill() }
```

- 版本策略：当前 v1.1；功能增强随小版本，补丁不升小版本号；每次功能变更同步更新 README 与断言条数。
- 不做正式版打包/zip，只保留仓库根目录的 exe；临时测试文件只放 `开发/tests/`，交付时清理。
- 源码统一 LF、UTF-8 无 BOM；`.ps1` 必须带 UTF-8 BOM。

## 反馈与作者

**HalfDone** · 邮箱：3494384883@qq.com · GitHub：<https://github.com/HalfDone03/VoltPick>

遇到问题时按下面步骤收集信息：

1. 左键托盘打开面板，点右上角「诊断」。
2. 点「复制诊断文本」，把内容粘进邮件；如需更多上下文，再点「导出…」或「打开日志目录」。
3. 按模板补充：
   - 你做了什么（操作步骤）
   - 实际看到什么（现象或报错）
   - 你期望是什么
   - 能否稳定复现
   - 设备型号和连接方式（USB / 2.4G / 蓝牙 LE / 经典蓝牙）

诊断文本已经包含版本、系统、蓝牙状态、配置路径和每台设备的读数状态，能省掉大部分来回确认。日志默认在 `%LOCALAPPDATA%\VoltPick\logs\tray.log`；如果设备完全读不到，可以用诊断里的「报文探测…」或 `--listen VID:PID` 附一份只读报告。
