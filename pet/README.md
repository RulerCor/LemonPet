# LemonPet · 乐柠桌宠

<p align="center"><img src="https://raw.githubusercontent.com/RulerCor/LemonPet/main/pet/art/11.png" width="132" alt="乐柠"><img src="https://raw.githubusercontent.com/RulerCor/LemonPet/main/pet/art/28.png" width="132" alt="猫爪眨眼"><img src="https://raw.githubusercontent.com/RulerCor/LemonPet/main/pet/art/30.png" width="132" alt="抱猫"></p>

乐柠是一个 Windows 桌宠。把她拖到屏幕一角，摸摸头、送朵花，或者让她安静陪着你。桌面互动可独立使用。连接兼容的 Lemon 主机后，可以在多台电脑上继续同一段对话。

LemonPet is a Windows desktop companion. Drag her to a corner, give her a pat or a flower, or switch to quiet mode. Desktop interactions work offline. Pair trusted PCs with a compatible Lemon host to continue the same conversation across devices.

**[下载 Windows 版 · Download](https://github.com/RulerCor/LemonPet/releases/latest/download/LemonPet-Windows.zip)**　·　[Releases](https://github.com/RulerCor/LemonPet/releases)　·　[Protocol](https://github.com/RulerCor/LemonPet/blob/main/PROTOCOL.md)

## 使用

在 Windows 10 或 11 上解压后运行 `LemonPet.exe`，需要 .NET Framework 4.8。单击互动，拖动换位置，滚轮缩放。右键可以送花、抱猫、设置置顶、选择安静陪伴或收进托盘。双击打开聊天或配对。

聊天需要另行提供兼容主机。本仓库提供桌宠客户端和协议说明，安装包不含模型、聊天服务、账号或配对码。主机在线时，客户端可同步生活状态、短暂的互动表情和最近 60 条本人消息。

1. 在已接入兼容主机的管理端打开「设备与配对」。选局域网或私有组网地址，确认另一台电脑可访问该地址和端口。
2. 生成配对码，五分钟内在另一台电脑粘贴使用。只通过可信渠道交给自己的设备。若经 TCP 转发，使用 TLS 透传。
3. 给每台电脑填一个便于辨认的名称。为下一台电脑生成新的配对码。配对设备共用同一段主人私聊，在「设备与配对」可以测试连接或更换主机。
4. 主机可以单独撤销任一设备。设备丢失时，在主机的设备列表撤销它的授权。

自行实现兼容主机时，可以用仓库中的 `host/pairing.py` 接入一次性配对码、设备名册、独立令牌及撤销功能。主机继续负责会话、模型和历史。 [接口与集成说明](https://github.com/RulerCor/LemonPet/blob/main/PROTOCOL.md)

## 更新与隐私

官方版启动后及每六小时检查一次 GitHub Releases。更新清单使用 RSA-SHA256 签名，客户端校验版本和程序的 SHA-256，再把新版保存到当前用户的更新目录。退出桌宠并重新打开后生效。右键可手动检查或关闭自动检查。校验失败保留原版。使用 `LemonPet.exe --original` 可直接运行手上的原版文件。

检查更新会向 GitHub 请求公开发行文件，不发送聊天或配对凭据。聊天使用 TLS 和配对时固定的证书指纹。设备令牌由 Windows DPAPI 按当前用户保护。请勿把应用数据目录复制给其他人。

## Quick start

Extract the ZIP on Windows 10 or 11 with .NET Framework 4.8 and run `LemonPet.exe`. Click to interact, drag to move, scroll to resize and right-click for quiet mode, tray controls and updates. Double-click to pair or chat. The interface is in Chinese.

Chat requires a separately provided compatible host. This repository provides the client and protocol documentation. The download contains no model, chat service, account or invitation. Choose a reachable LAN or private network address on the host, then enter its single-use code on the other PC within five minutes. TCP tunnels must pass TLS through unchanged.

Give each device a distinct name and generate a fresh code for each PC. Paired devices share the latest 60 owner messages and can request actions as the owner. Use Devices and Pairing to test a connection or switch hosts. The host can revoke each device separately. The client pins the TLS certificate and protects credentials with Windows DPAPI. Compatible hosts can reuse the pairing module in `host/pairing.py`. [Protocol and integration](https://github.com/RulerCor/LemonPet/blob/main/PROTOCOL.md)

Official builds check GitHub Releases after launch and every six hours. They verify the RSA-SHA256 manifest signature, version and executable SHA-256 before staging an update for the next launch. Checks send no chat content or pairing secrets. Use the right-click menu to check manually or disable automatic checks. Run `LemonPet.exe --original` to bypass the staged version.

## 构建 · Build

在 64 位 Windows 的仓库根目录执行以下命令。使用系统自带的 .NET Framework 编译器。源码构建默认关闭官方自动更新，便于自行修改。

Run from the repository root on 64-bit Windows. The build uses the .NET Framework compiler included with Windows. Local builds disable automatic switching to official binaries.

```powershell
powershell.exe -NoProfile -File .\pet\build.ps1
```

输出 · Output   `dist/LemonPet-Windows.zip`

## 许可 · License

代码使用 [MIT](https://github.com/RulerCor/LemonPet/blob/main/LICENSE) 许可。角色图和名称不包含在此代码许可中。请在再分发前确认素材使用权，或替换为自己的图片。

Source code is licensed under MIT. The code license excludes character artwork and branding. Check rights before redistributing the art or replace it with your own images.
