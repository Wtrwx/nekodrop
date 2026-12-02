# 常见问题、一键回退与诊断报告

[English](SUPPORT.md) · 简体中文 · [返回 README](../README.md)

## 常见问题

| 现象 | 试试 |
|---|---|
| iPhone 搜不到电脑 | 把 iPhone 的 AirDrop 设为“所有人（10 分钟）”（这台电脑有 Apple ID 身份时也可以用“仅限联系人”），关掉再打开（清掉缓存的旧记录），手机解锁并放在附近 |
| 电脑找 iPhone 很慢 | 确认蓝牙是开着的：电脑靠蓝牙信标叫醒 iPhone。发不出信标时，诊断报告的引擎日志里会有 `beacon: false` 和原因 |
| 发给 iPhone 很慢 | nekodrop 连的 5 GHz Wi-Fi 和 AirDrop（44 或 149）不在同一信道时会变慢；在 nekodrop 里断开 Wi-Fi，或者把路由器改到那个信道会好很多 |
| nekodrop 连上 Wi-Fi 后 AirDrop 就不行了 | 路由器的 5 GHz 信道和 AirDrop（44 或 149）不一样：打开 *设置 → 实验性功能 →「Wi-Fi 和 AirDrop 不在同一信道时按苹果的方式分时」*；电脑插着网线的话，也可以在 nekodrop 里断开 Wi-Fi（[#35](../../../issues/35)） |
| iPhone 上出现两个电脑 | 之前运行留下的缓存记录，在 iPhone 上把 AirDrop 关掉再打开 |
| 没网 | 托盘 → **Wi-Fi…**，确认已连接。网络可能需要网页登录，或者是纯 WPA3 / 企业网（见上表） |
| 打开 FlClash 或 mihomo 的 TUN 后网页连不上 | [将出站网卡设为 nekodrop](#flclash-与-mihomo-tun) |
| sing-box / reF1nd 开启 TUN 后 AirDrop 失败，或接管 Wi-Fi 后代理断网 | [生成 Windows 共存配置](SINGBOX.zh-CN.md) |
| Windows 的 Wi-Fi 图标没了 | 同时模式下是正常的：网卡归 nekodrop 管。用 **Wi-Fi…**，或者切到“按需” |
| 同时模式下某些软件或游戏登录不了、不显示二维码 | 有些软件要求系统里有 Windows 的无线网卡，而同时模式下没有（nekodrop 的网卡是有线类型）。用这类软件时请切到“按需”（[#33](../../../issues/33)） |
| 其他问题 | 提 [Issue](../../../issues)，并附上[诊断报告](#反馈问题诊断报告) |

### FlClash 与 mihomo TUN

如果 FlClash 或 mihomo 已成功启动 TUN，但原本能打开的网站连不上了，请检查出站网卡。在「同时联网和 AirDrop」模式下，如果只通过 nekodrop 上网，客户端自动选择网卡时可能跳过它的 TAP 接口。先关闭 TUN，在 PowerShell 中运行以下命令，从 `InterfaceAlias` 一列找到 nekodrop 网卡的名称。

```powershell
Get-NetRoute -AddressFamily IPv4 -DestinationPrefix '0.0.0.0/0' | Format-Table InterfaceAlias, NextHop
```

如果默认路由列表里没有这块网卡，先在 nekodrop 的 **Wi-Fi…** 窗口检查连接。

- 使用 **Windows 版 FlClash（v0.9.5）** 时，在 **网络 → 选项** 中将 **出站网卡** 设为 **自定义**，在 **网卡名称** 中填入上面查到的名称（通常是 `nekodrop`）。
- 使用 **mihomo** 时，将 `interface-name: "nekodrop"` 写在当前 YAML 配置的顶层，网卡名称以上一步的结果为准，然后重新加载配置。[mihomo 出站接口设置](https://wiki.metacubex.one/config/general/#outbound-interface)

手动指定的出站网卡优先于 `tun.auto-detect-interface`。打开 TUN，再次访问刚才的网站。以后改用其他网卡上网时，恢复原来的出站网卡设置（如果是新加的 YAML 配置行，删除该行），然后重新加载客户端配置。

#### 自动跟随 nekodrop 的联网方式

启用 TUN 后，如果 nekodrop 接管 Wi-Fi 时代理上不了网，在 Windows 安装器中勾选 **TUN 模式下自动选择 Clash 出站网卡（需要时启用）**。也可以从开始菜单的 nekodrop 快捷方式一键启用或关闭。联动程序随 Windows 登录启动，并自动查找支持的代理内核。

联动根据服务报告的 TAP 标识、有效 IPv4 地址和默认网关选择出站网卡，各型号使用同一套判断。

| nekodrop 模式 | 代理出站网卡 |
|---|---|
| 同时上网和传文件 | 有已连接的 station TAP 时，绑定该 TAP。 |
| 传文件时临时接管网卡 | Wi-Fi 交还给 Windows 后，恢复先前的设置。 |
| 暂停 AirDrop | TAP 保持在线时沿用该出口。TAP 下线后恢复先前的设置。 |

不提供 station TAP 的网卡会沿用代理原来的设置。出站调整作用于新连接。涉及驱动交接时，Windows 原生 Wi-Fi 仍需重新联网。

| 客户端 | 可自动发现的控制接口 |
|---|---|
| Windows 版 FlClash | 从现有偏好读取带密钥的本机控制器。如果尚未开启，可在 FlClash 里开启一次，并将地址设为 `127.0.0.1`。 |
| Clash Verge Rev | 使用客户端已有的 mihomo 本机命名管道，可保持外部 HTTP 控制器关闭。 |
| 使用兼容内核的 Clash 客户端或独立 mihomo | 读取内核配置里已有的本机命名管道或带密钥的本机控制器，支持绝对路径的 `-f`、`-d`、程序目录及常见配置目录。 |

内核需能通过 `/configs` 读取和更新 `interface-name`。原版 Dreamacro Clash v1.18.0 缺少这一能力。各客户端的联动状态保存在 `%LOCALAPPDATA%\nekodrop\flclash-link`。

### sing-box / reF1nd TUN

Windows 的 IPv4-only 严格 TUN 会阻断 AirDrop 所需的 IPv6 连接。安装目录里的 `nekodrop-singbox-compat.exe` 可以生成独立的共存配置：保留严格路由与 DNS 设置，补齐所需的 TUN IPv6 地址、排除链路本地和组播路由，并启用联网网卡自动检测。详见 [共存配置、使用命令与回退](SINGBOX.zh-CN.md)。Clash 出站网卡联动不适用于 sing-box 的控制 API。

## 出问题了？一键回退

开始菜单 → **nekodrop - restore Windows Wi-Fi**（或双击 `C:\Program Files\nekodrop` 里的 `restore.cmd`）。它是独立脚本（即使安装目录损坏也能运行），会停掉 nekodrop，解除 Intel 硬编码、按网卡厂商归还原厂驱动（Intel 网卡行为保持不变），删除 nekodrop 的驱动包并恢复 Windows 自带的 Wi-Fi，不管 nekodrop 把网卡留在什么状态。nekodrop 本身不会被卸载。想再用时，先重新运行安装程序，再在 Windows「服务」中把 **nekodrop AirDrop** 的启动类型改为「自动」并启动。日志见 `C:\ProgramData\nekodrop\restore.log`。

## 反馈问题：诊断报告

日志是我们修问题的依据，尤其是我们手上没有的网卡。提 [Issue](../../../issues) 时请务必附上。

1. 开始菜单 → **nekodrop - diagnostic report**（或托盘图标 → **生成诊断报告…**，或主窗口底部的 **诊断报告**）。会弹出管理员权限提示，请允许，因为日志和驱动状态只有管理员能读。
2. 桌面上会生成两个文件，报告会用记事本打开：
   - `nekodrop-report-<时间>.md`：摘要、最近一次 radio 启动的逐步检查（驱动绑定 → 固件 → PNVM → 初始化 → 就绪）、系统、网卡、驱动、网络和蓝牙信息、发现设备的时间线（含发现过程每一步用了多少秒），以及关键日志行。它也已经复制到剪贴板，**直接粘贴到 issue 里**即可。
   - `nekodrop-logs-<时间>.txt`：完整日志，**拖进 issue 作为附件**。
3. SSID、MAC 地址、内网 IP、用户名和电脑名都会替换成 `<SSID-1>`、`<MAC-2>` 这样的占位符，不会上传任何东西。发出前请先看一眼报告内容。

**旧版本没有这个入口时**，可以下载 [`installer/report.ps1`](../installer/report.ps1)，在命令提示符里运行：`powershell -ExecutionPolicy Bypass -File report.ps1`。也可以手动收集日志：

| 文件 | 内容 |
|---|---|
| `C:\ProgramData\nekodrop\service.log`（以及 `service.log.1`） | 服务、radio（固件、AWDL、Wi-Fi）和 awdld 的日志，需要管理员权限才能读 |
| `%LocalAppData%\nekodrop\engine.log`（以及 `engine.log.old`） | AirDrop 引擎：发现设备、蓝牙信标、收发文件 |
| `%LocalAppData%\nekodrop\appleid\appleid.log` | Apple ID 登录与 Anisette 辅助日志（`report.ps1` 自动脱敏收录，亦可在 设置 → Apple ID 一键导出） |
| `C:\ProgramData\nekodrop\install.log` | 安装过程：驱动、TAP 网卡、防火墙、服务 |
| `C:\ProgramData\nekodrop\restore.log` | 一键回退 |
