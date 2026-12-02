# Troubleshooting, restore and diagnostic report

English · [简体中文](SUPPORT.zh-CN.md) · [Back to README](../README.en.md)

## Troubleshooting

| Symptom | Try |
|---|---|
| iPhone doesn't see the PC | Set the iPhone's AirDrop to *Everyone for 10 Minutes* (or *Contacts Only*, if this PC has an Apple ID identity), turn it off and on (this clears a cached record), and keep the phone unlocked nearby |
| The PC takes long to find the iPhone | Check that Bluetooth is on: the PC wakes iPhones with a Bluetooth beacon. The diagnostic report's engine lines say `beacon: false` and why when it cannot send one |
| Sending to the iPhone is slow | If nekodrop's Wi-Fi is on a different 5 GHz channel than AirDrop (44 or 149), speed drops; disconnecting Wi-Fi in nekodrop or moving the router to that channel helps |
| AirDrop stops working once nekodrop joins Wi-Fi | The router's 5 GHz channel differs from AirDrop's (44 or 149): turn on *Settings → Experimental → Time sharing when Wi-Fi and AirDrop use different channels*, or disconnect Wi-Fi in nekodrop if the PC is wired ([#35](../../../issues/35)) |
| The PC shows up twice on the iPhone | A cached record from an earlier run. Toggle AirDrop on the iPhone |
| No internet | Tray → **Wi-Fi…**: check you're connected. The network may need a sign-in page or be WPA3-only/802.1X (see above) |
| Sites stop loading when you enable Clash TUN | [Try automatic outbound interface switching](#follow-nekodrops-connection-automatically) |
| AirDrop fails with sing-box / reF1nd TUN, or the proxy loses its uplink when nekodrop takes Wi-Fi | [Windows coexistence configuration tool (Chinese guide)](SINGBOX.zh-CN.md) |
| The Windows Wi-Fi icon disappeared | Expected in *together* mode: nekodrop owns the card. Use **Wi-Fi…**, or switch to *on demand* |
| An app or game refuses to log in / shows no QR code in *together* mode | Some apps want to see a Windows Wi-Fi adapter, and in *together* mode there is none (nekodrop's adapter is a wired-type one). Switch to *on demand* for those apps ([#33](../../../issues/33)) |
| Something else | Open an [issue](../../../issues) with the [diagnostic report](#reporting-a-problem-the-diagnostic-report) |

### FlClash and mihomo TUN

If FlClash or mihomo starts TUN successfully but sites that worked with TUN off stop loading, check the outbound interface. In *Wi-Fi and AirDrop together* mode, nekodrop may be your only internet connection, and automatic interface selection can skip its TAP adapter. With TUN off, run this in PowerShell and look for the nekodrop adapter in the `InterfaceAlias` column.

```powershell
Get-NetRoute -AddressFamily IPv4 -DestinationPrefix '0.0.0.0/0' | Format-Table InterfaceAlias, NextHop
```

If the adapter has no default route, check the connection in nekodrop’s **Wi-Fi…** window first.

- In **FlClash for Windows (v0.9.5)**, open **Network → Options**, set **Outbound interface** to **Custom** and enter the alias in **Interface name** (normally `nekodrop`).
- In **mihomo**, set `interface-name: "nekodrop"` at the top level of the active YAML configuration, using the alias shown above. Reload the configuration. [mihomo outbound interface setting](https://wiki.metacubex.one/en/config/general/#outbound-interface)

An explicit outbound interface takes precedence over `tun.auto-detect-interface`. Enable TUN and retry the same site. When you switch to another internet connection, restore the previous interface setting (remove the YAML entry if you added it) and reload the client configuration.

#### Follow nekodrop's connection automatically

If you use TUN and sites stop loading when nekodrop takes over Wi-Fi, select **Follow nekodrop Wi-Fi in Clash clients (optional for TUN)** in the Windows installer. You can also enable or disable it from the nekodrop Start menu shortcuts. The watcher starts at sign-in and discovers compatible running proxy cores. You can leave the option off if your TUN connection already works.

The same rules apply to every adapter supported by nekodrop. The watcher uses the exact TAP ID reported by the service with a live IPv4 address and gateway.

| nekodrop mode | Proxy outbound interface |
|---|---|
| Wi-Fi and AirDrop together | Select the connected station TAP when the card provides one. |
| Take the card when sharing | Restore the original setting when Wi-Fi goes back to Windows. |
| Pause AirDrop | Keep the TAP while Wi-Fi stays connected through it. Restore the original setting if the TAP goes away. |

Cards without a station TAP keep the proxy's existing setting. Changes to the core's runtime `interface-name` apply to new connections. A native driver handoff can still interrupt Wi-Fi until Windows reconnects.

| Client | What the installer option can discover |
|---|---|
| FlClash for Windows | Its existing authenticated IPv4 loopback controller via FlClash preferences. Turn on **External Controller** once in FlClash if it is disabled, with an address on `127.0.0.1` and a secret. |
| Clash Verge Rev | Its existing local mihomo named pipe. The external HTTP controller can stay disabled. |
| Clash clients with a compatible core, including standalone mihomo | A local named pipe or authenticated IPv4 loopback controller configured in the core's active YAML. The watcher checks the core's absolute `-f` or `-d`, its installation folder, and the standard Clash and mihomo config folders. |

The core must support reading and updating `interface-name` via `/configs`. Original Dreamacro Clash v1.18.0 lacks that API support. The watcher writes per-client status in `%LOCALAPPDATA%\nekodrop\flclash-link`.

## Something went wrong? One-click restore

Start menu → **nekodrop - restore Windows Wi-Fi** (or double-click `restore.cmd` in `C:\Program Files\nekodrop`). It is standalone (works even if nekodrop's install folder is damaged), stops nekodrop, gives the card back to its vendor driver without hardcoding Intel (keeping Intel rollback behaviour unchanged), removes nekodrop's driver packages and brings Windows Wi-Fi back, whatever state nekodrop left the card in. nekodrop stays installed. To use it again, rerun the installer, then set **nekodrop AirDrop** to **Automatic** and start it in Windows Services. See `C:\ProgramData\nekodrop\restore.log` for the recovery log.

## Reporting a problem: the diagnostic report

Logs are what let us fix things, especially on cards we don't have. Please attach them to every [issue](../../../issues).

1. Start menu → **nekodrop - diagnostic report** (or tray icon → **Diagnostic report…**, or **Diagnostic report** at the bottom of the main window). Allow the administrator prompt; the logs and driver state are readable by administrators only.
2. Two files appear on your Desktop and the report opens in Notepad:
   - `nekodrop-report-<time>.md`: a summary, a step-by-step check of the last radio start (driver bind → firmware → PNVM → init → ready), system, card, driver, network and Bluetooth details, a discovery timeline (with how many seconds each step of discovery took) and the key log lines. It is also copied to the clipboard: **paste it into the issue**.
   - `nekodrop-logs-<time>.txt`: the full logs. **Drag it into the issue** as an attachment.
3. SSIDs, MAC and private IP addresses, your user name and the computer name are replaced by placeholders such as `<SSID-1>` and `<MAC-2>`. Nothing is uploaded. Please look the report over before posting.

**On an older nekodrop without this entry**, download [`installer/report.ps1`](../installer/report.ps1) and run it from a command prompt: `powershell -ExecutionPolicy Bypass -File report.ps1`. Or collect the logs by hand:

| File | What's in it |
|---|---|
| `C:\ProgramData\nekodrop\service.log` (and `service.log.1`) | the service, the radio (firmware, AWDL, Wi-Fi) and awdld; readable by administrators |
| `%LocalAppData%\nekodrop\engine.log` (and `engine.log.old`) | the AirDrop engine: discovery, Bluetooth beacon, transfers |
| `%LocalAppData%\nekodrop\appleid\appleid.log` | Apple ID sign-in & Anisette helper log (auto-redacted in `report.ps1` and exportable from Settings → Apple ID) |
| `C:\ProgramData\nekodrop\install.log` | the installer: driver, TAP adapter, firewall, service |
| `C:\ProgramData\nekodrop\restore.log` | the one-click restore |
