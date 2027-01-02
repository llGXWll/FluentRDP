<p align="center"><img src="App.png" width="82" alt="FluentRDP"></p>
<h1 align="center">FluentRDP</h1>
<p align="center">适用于 Windows 11 的轻量远程桌面客户端</p>
<p align="center">Windows x64 · C# / WPF · .NET Framework 4.8 · <a href="LICENSE">MIT</a></p>

FluentRDP 在 Windows 自带的 RDP 控件上提供中文连接界面、全屏连接栏和显示菜单。拖动窗口时，默认只在本地缩放画面，远端分辨率保持不变。无需在远程电脑安装额外软件。

<p align="center">
  <img src="docs/main.png" width="48%" alt="浅色连接窗口">
  <img src="docs/dark.png" width="48%" alt="深色连接窗口">
</p>

## 1.4.9 更新

调整内置 RDP 的断线重连处理与原生重连提示，完善系统组合键处理和连接偏好。真实远端连接、文件传输及多显示器需在实际环境验证。

## 1.4.4 断线重连

内置模式下，网络中断并触发 RDP 自动重连时，提示框会显示远端地址、重试次数和倒计时。点击「立即重试」可跳过等待。点击「取消重连」或按 Esc 会结束本次连接并返回主界面。恢复连接后，提示框自动关闭。使用系统 MSTSC 时仍显示系统提示框。

## 1.4.3 文件传输

内置连接栏的「文件」菜单使用 Windows RDP 共享剪贴板。请在「本地资源」启用共享剪贴板，仅连接可信主机。选中的文件会放入系统剪贴板，其他共享剪贴板的应用或会话也可能访问它们。

- 本机到远端：选择「发送文件」或「发送文件夹」，在远端目标目录按 Ctrl+V。
- 远端到本机：在远端选中文件按 Ctrl+C，点击「打开本机接收目录」，在打开的「文档／FluentRDP 接收」中按 Ctrl+V。

文件在粘贴时开始复制。请保持连接，等复制结束后再复制其他内容。远端策略可能限制文件传输。此功能不会映射磁盘。

## 1.4.2 更新

修复单屏全屏时可能少一行像素的问题。保持布局或固定分辨率下，显示区域与远端像素尺寸一致时按 1:1 显示，退出全屏后恢复窗口缩放。高清优先支持自动检测带宽。内置客户端会尝试启用硬件解码和 UDP 速率控制，实际效果取决于设备和网络。

## 快速开始

1. 从 [GitHub Releases](https://github.com/llGXWll/FluentRDP/releases) 下载 Windows x64 安装包或免安装版，也可以按下方步骤从源码构建。安装版会创建开始菜单快捷方式，免安装版请解压后运行 `FluentRDP.exe`。两者都不会替换系统的 `mstsc.exe`。
2. 输入计算机名、域名、IPv4 或 IPv6 地址，也可以拖入已有的 `.rdp` 文件。带自定义端口的 IPv6 地址写作 `[2001:db8::1]:43389`。
3. 在「显示选项 → 显示」中设置分辨率、缩放、画质和显示器。单屏与多屏默认使用内嵌客户端。多屏连接时先选主屏，再选相邻屏幕，多屏模式不单独调整远端分辨率或 DPI。
4. 核对目标和用户名，再点击「连接」。遇到证书警告时，请通过可信渠道核实证书指纹。

详见[使用说明](使用说明.md)和[显示设置截图](docs/display.png)。

发布包未做数字签名。可运行 `Get-FileHash .\FluentRDP-1.4.9-x64.msi -Algorithm SHA256` 与随附的 `SHA256SUMS.txt` 核对。安装版仅供当前用户使用，可在 Windows「设置 → 应用 → 已安装的应用」卸载，默认保留连接记录。

## 连接中的显示设置

<p align="center">
  <img src="docs/menu.png" width="44%" alt="全屏连接栏中的显示菜单">
  <img src="docs/quality.png" width="44%" alt="自动、高清优先、均衡和流畅优先">
</p>

| 想要的效果 | 设置 |
| --- | --- |
| 拖动窗口时保持远端桌面布局 | 保留「仅缩放画面」。窗口比例不同时可能留边 |
| 调整远程工作区大小 | 选择固定或动态分辨率。远端 Windows 可能重新排列图标 |
| 在文字清晰度和带宽之间取舍 | 选择自动、高清优先、均衡或流畅优先。更改在下次连接时生效 |
| 使用系统界面 | 在「体验」勾选「使用系统 MSTSC 打开」 |

## 从源码构建

在装有微软远程桌面控件的 Windows 11 x64 上，用 Windows PowerShell 5.1 在仓库根目录执行以下命令。构建使用 .NET Framework 自带的编译器，无需下载 NuGet 包。

```powershell
.\Build.ps1
.\FluentRDP.exe
```

运行离线自检时请使用可写的测试目录。测试使用示例数据，不会登录远程电脑。

```powershell
$run = New-Item -ItemType Directory -Path ("qa-" + [guid]::NewGuid().ToString("N"))
Copy-Item -LiteralPath .\FluentRDP.exe -Destination $run.FullName
$test = Start-Process -FilePath (Join-Path $run.FullName 'FluentRDP.exe') -WorkingDirectory $run.FullName -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
if ($test.ExitCode -ne 0) { throw (Get-Content (Join-Path $run.FullName 'test-error.txt') -Raw) }
Get-Content (Join-Path $run.FullName 'test-ok.txt')
```

可选的 IPv6 回环测试和构建细节见 [BUILD.md](BUILD.md)。1.4.9 已通过本地离线自检，实际断线重连、跨电脑文件传输和多屏体验仍需在目标环境验证。

## 隐私和兼容性

- FluentRDP 不将密码保存到配置文件。启用连接记忆时，地址、用户名和显示设置以明文保存在 `%LOCALAPPDATA%\FluentRDP\profiles.xml`。可在「常规」清空记录。
- 默认共享剪贴板。连接不受信任的电脑前，请在「本地资源」关闭共享。反馈问题时请隐去地址和账号，避免附带真实的连接文件。
- 仅支持部分 `.rdp` 字段。使用 RD 网关、RemoteApp 或复杂策略时，请用系统 MSTSC 打开原文件。
- 自行构建的程序没有数字签名。建议通过可信网络或 VPN 访问远程电脑。

## 许可证

项目使用 [MIT 许可证](LICENSE)。Windows 及其原生远程桌面控件由微软提供，适用各自的许可条款。仓库不包含 `mstscax.dll`。
