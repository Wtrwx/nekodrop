# Windows：nekodrop 与 sing-box / reF1nd 共存

[返回常见问题](SUPPORT.zh-CN.md) · [reF1nd 源码](https://github.com/reF1nd/sing-box)

适用于 Windows 10 / 11、sing-box 1.12 及以上版本（包括 reF1nd）的 TUN 配置。共存工具随 nekodrop Windows 安装包提供，也可从本 fork 的 `singbox-compat` Actions 下载独立的 `nekodrop-singbox-compat-win-x64` 构建。

## 生成共存配置

在 PowerShell 中运行。输入文件应为**实际交给 sing-box 内核的完整 JSON / JSONC 配置**；输出必须是尚不存在的新文件。GUI 客户端请先导出内核配置，生成后再通过客户端支持的自定义配置或覆写功能加载，避免订阅更新覆盖修改。

```powershell
& 'C:\Program Files\nekodrop\nekodrop-singbox-compat.exe' `
  'C:\Users\yourname\proxy\config.json' `
  'C:\Users\yourname\proxy\config.nekodrop.json' `
  --check 'C:\Users\yourname\proxy\sing-box.exe'
```

使用独立构建时，将第一行换成解压目录下的 `nekodrop-singbox-compat.exe`。独立构建自带运行时，不需要安装 .NET。

工具会另外保存一份配置，支持注释、尾逗号和单字符串形式的地址列表。`--check` 使用指定内核执行 `check -c`，校验成功才保存输出；内核路径含空格也可以。相对路径的规则文件、证书等资源仍按启动时的工作目录解析，请在平时启动内核的目录下运行工具。`--check` 不启动 TUN、不修改 Windows 网络，也不重启代理。

生成后在代理客户端中加载新配置并**重启内核**。独立内核可以继续使用原来的启动参数，将 `-c` 后的配置文件换成新文件，例如以管理员权限运行：

```powershell
& '.\sing-box.exe' run -c '.\config.nekodrop.json'
```

保留原配置即可回退：重新加载原文件并重启内核。工具不会覆盖原文件，也不会修改注册表、系统防火墙或节点订阅。生成文件包含原配置中的节点和密钥，请按原配置的方式保存。

## 自动调整的内容

- 保留 `strict_route`、DNS 劫持方式、节点、分流规则、端口和 TUN 栈。
- 避免与 nekodrop 的网卡同名：如果代理 TUN 名称误设为 `awdl0`、`nekodrop`、`nekodrop-tap` 或 `nekodrop-tap-backup`，改用未被配置内其他 TUN 占用的 `sing-box-nekodrop` 名称。
- 对 `auto_route: true`、`strict_route: true` 且只有 IPv4 的 TUN，补充一个 ULA IPv6 `/126` 地址。已有的 IPv6 地址保留；分配时避开配置中其他 TUN 和 endpoint 的地址段。非严格路由的 IPv4-only TUN 不额外开启 IPv6。
- 合并 `route_exclude_address`，加入 `fe80::/10`、`ff00::/8`、`169.254.0.0/16`、`224.0.0.0/4`，让 AirDrop 链路本地通信和局域网组播留在原接口。
- 设置 `route.auto_detect_interface: true` 并移除 `route.default_interface`，让内核随 Windows 默认联网网卡切换，涵盖 nekodrop station TAP、Windows 原生 Wi-Fi 和有线网络。

补充 IPv6 的严格 TUN 会承载公网 IPv6 流量；其 DNS 与出站处理继续遵循原来的规则和节点能力。仅在 sing-box 内部添加 `direct` 分流不足以解决 Windows 对链路本地流量的过滤，必须同时处理 TUN 地址与系统路由排除。

如果工具提示 `outbounds[n].bind_interface`、`inet4_bind_address`、`inet6_bind_address` 等绑定，说明这些单独的出站设置会优先于自动检测。需要让这些出站也随联网网卡切换时，用另一个新的输出文件并显式加上 `--reset-bindings`：

```powershell
& 'C:\Program Files\nekodrop\nekodrop-singbox-compat.exe' `
  '.\config.json' '.\config.nekodrop-auto.json' `
  --reset-bindings --check '.\sing-box.exe'
```

此选项清除 outbound、endpoint 和 DNS server 上显式设置的上述三种绑定。原本有意指定其他网络出口的用户应保留绑定，按具体网络自行选择。

## 为什么需要这些改动

本实现对照了 reF1nd 稳定分支 [`b9c4caa0`](https://github.com/reF1nd/sing-box/tree/b9c4caa04833dd24df4f03eca3a25d0a34825b55) 与测试分支 [`9a4ee7e6`](https://github.com/reF1nd/sing-box/tree/9a4ee7e6bdd918bcd6faedf64ce468a78dc87321)，并检查了它们通过 `go.mod replace` 实际使用的 reF1nd/sing-tun 提交 [`dd0f899962bd`](https://github.com/reF1nd/sing-tun/tree/dd0f899962bd) 与 [`6ba2b41fb95d`](https://github.com/reF1nd/sing-tun/tree/6ba2b41fb95d)：

1. [`tun_windows.go`](https://github.com/reF1nd/sing-tun/blob/dd0f899962bd/tun_windows.go) 在严格路由开启且 `Inet6Address` 为空时，添加 WFP `ALE_AUTH_CONNECT_V6` 的全局 IPv6 阻断规则。除内核自身和少数 NDP 报文外，其他程序的 IPv6 连接都会受影响，包含依赖 `awdl0` 的 AirDrop。只增加 `route_exclude_address` 无法绕过这个过滤条件。
2. [`monitor_windows.go`](https://github.com/reF1nd/sing-tun/blob/dd0f899962bd/monitor_windows.go) 会根据 IPv4 默认路由及接口 metric 自动更新联网接口。nekodrop 的 station TAP 是以太网类型，可以参与此检测。硬编码已被接管的 Windows Wi-Fi 接口则无法跟随切换。
3. [`experimental/clashapi/configs.go`](https://github.com/reF1nd/sing-box/blob/9a4ee7e6bdd918bcd6faedf64ce468a78dc87321/experimental/clashapi/configs.go) 的 `PATCH /configs` 仅更新 Clash 模式，不能像 mihomo 那样设置 `interface-name`。因此不能复用 nekodrop 的 Clash 联动程序来修改 sing-box 的出口；共存配置使用内核本身的自动检测机制。

不应把 Linux 的 `exclude_interface` 当作 Windows 的网卡排除功能，也不需要关闭系统 IPv6、结束 sing-box 进程或禁用 Windows 防火墙。

## 验证与限制

离线回归测试：

```powershell
dotnet run --project app\singbox-compat\SingBoxCompat.csproj -- --selftest
```

`singbox-compat` workflow 在 Windows 上执行这些测试、使用真实 reF1nd 核心校验生成配置并发布独立工具。它还在隔离测试路由、禁用 DNS 改动的条件下同时启动两块独立的 Wintun 网卡，分别承担代理 TUN 与 IPv6-only 本地接口的角色，检查原 IPv4-only 严格配置会创建全局 IPv6 阻断过滤器、生成的配置不再创建该过滤器。第二块接口只验证多 Wintun 实例共存，不模拟 AWDL 无线电或真实 AirDrop。完整安装包构建也会执行工具的离线自检。

实际收发还需要支持的无线网卡与苹果设备。用新配置在 Windows 上分别验证：

| 场景 | 应检查 |
|---|---|
| sing-box 先启动，再开启 nekodrop 同时模式 | 日志出口变为 station TAP，代理网页可访问，AirDrop 双向发现和收发成功 |
| nekodrop 先联网，再启动 sing-box TUN | 代理与 AirDrop 同时可用 |
| 退出同时模式、归还原生 Wi-Fi | 原生 Wi-Fi 重连后，sing-box 的新连接跟随新接口 |
| 接入有线网络、拔掉网线 | 出口按 Windows 默认路由切换，无硬编码 TAP |
| IPv4-only 严格 TUN 与已有双栈 TUN | 前者生成 IPv6 地址，后者保持原地址，均保留严格路由 |

在“按需接管”模式下，传文件时无线网卡无法同时通过原厂 Wi-Fi 上网；此时若没有其他联网接口，代理也没有可用出口。这是该模式的硬件使用方式。

工具处理单个完整配置文件。使用多个 `-c` / `-C` 合并配置时，应先整理出完整有效配置；旧的 `inet4_address` / `inet6_address` 等字段需先按内核文档迁移。第三方防火墙、其他 VPN 的全局 IPv6 阻断与 GUI 自行重写配置，需要在对应软件中处理。配置校验和离线测试不能代替上述 Windows 无线硬件实测。
