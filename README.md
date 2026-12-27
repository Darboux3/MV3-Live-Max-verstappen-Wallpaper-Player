<p align="center"><img src="assets/MV3.png" width="88" alt="MV3 Live"></p>

<h1 align="center">MV3 Live</h1>
<p align="center">Max Verstappen · 2026 &nbsp; / &nbsp; macOS + Windows</p>
<p align="center"><a href="https://github.com/Darboux3/MV3-Live-Max-verstappen-Wallpaper-Player/releases/latest/download/MV3-Live-macOS.zip"><strong>下载 macOS 版</strong></a>　 · 　<a href="https://github.com/Darboux3/MV3-Live-Max-verstappen-Wallpaper-Player/releases/latest/download/MV3-Live-Windows-x64.zip"><strong>下载 Windows x64 版</strong></a>　 · 　<a href="https://github.com/Darboux3/MV3-Live-Max-verstappen-Wallpaper-Player/releases/latest">版本说明与校验值</a></p>

一款离线动态壁纸播放器。五张 3 号车主题壁纸可以自动轮播，也可以点选一张持续循环。画面在桌面图标下播放，隐藏或退出时就能看到原桌面。

![MV3 Live 本地预览页，右侧可选择壁纸与轮播模式](docs/preview.jpg)

## 快速开始

| 平台 | 下载并完整解压后 | 打开菜单 |
| --- | --- | --- |
| macOS 14+ · Apple 芯片与 Intel | 打开 `MV3 Live.app`，也可以先移至“应用程序” | 菜单栏方格旗 |
| Windows 10 / 11 x64 | 打开 `MV3 Live` 文件夹，双击 `MV3 Live.exe`，保留两个资源目录 | 任务栏通知区域的数字 3 |

从旧版升级时先退出旧播放器。Mac 版保留了原有设置标识，继续使用上次选择的壁纸和轮播偏好。播放器不改写系统壁纸，也不会自行添加登录项。

macOS 版使用本地签名，未经 Apple 公证。Windows 版未做商业代码签名。请核对下载来源和 [SHA-256 清单](https://github.com/Darboux3/MV3-Live-Max-verstappen-Wallpaper-Player/releases/latest/download/SHA256SUMS.txt)，仅在确认信任程序后运行。

## 选择播放方式

- **自动轮播**默认在每段结束后切换。打开“轮播设置”可只选喜欢的几张，至少保留两张。
- **固定单张**只需直接点一张缩略图。要恢复轮播，重新勾选“自动轮播”。
- **定时切换**支持 1、5、15、30 分钟和 1 小时。半速播放会把一段延长至 48 秒，定时间隔保持不变。
- **暂停与节能**支持暂停、隐藏和节能模式下自动暂停。暂停期间不计入轮播时间。

| 银蓝晨光 | 午夜蓝调 | 铃鹿春日 | 展厅掠影 | 红胎风洞 |
| :---: | :---: | :---: | :---: | :---: |
| [![晨光](assets/Covers/day.jpg)](assets/Wallpapers/day.mp4) | [![夜色](assets/Covers/night.jpg)](assets/Wallpapers/night.mp4) | [![铃鹿](assets/Covers/suzuka.jpg)](assets/Wallpapers/suzuka.mp4) | [![展厅](assets/Covers/studio.jpg)](assets/Wallpapers/studio.mp4) | [![风洞](assets/Covers/rb22.jpg)](assets/Wallpapers/rb22.mp4) |

五段 H.264 视频均为 2560 × 1664、30 fps、24 秒，无音轨。等比填满单块屏幕，其他屏幕比例会裁去部分边缘。macOS 优先选择内建屏幕，Windows 使用主屏幕。在下载的完整源码目录中双击 [preview.html](preview.html) 即可在浏览器本地预览，预览操作不会影响桌面。

## Windows 使用提示

Windows 版使用 .NET Framework 4.8、WPF 和系统媒体组件。Windows N 用户若遇到解码问题，请检查 [Microsoft 媒体功能包](https://support.microsoft.com/zh-cn/windows/experience/platform-variants/media-feature-pack-for-windows-10-11-n-february-2023)。若系统资源管理器重启或桌面未显示，请退出其他动态壁纸工具，再从托盘菜单选择“重新连接桌面”。

桌面挂载使用 Explorer 的窗口层级。系统更新可能改变这一层级，播放器找不到合适的背景窗口时会等待重连。偏好设置位于 `%LOCALAPPDATA%\MV3 Live\settings.ini`。退出后可直接删除解压目录，需要重置时再删除偏好文件。

## 构建与验证

仓库包含完整视频和封面。请在仓库根目录运行命令。构建产物集中放在 `dist/`，可执行文件也随 [Releases](https://github.com/Darboux3/MV3-Live-Max-verstappen-Wallpaper-Player/releases) 提供。

**macOS** 需要带 macOS SDK 的 Xcode 命令行工具。下面的命令会打包通用应用、运行离屏测试，再用约两分钟完成一次自然轮播。

```sh
MV3_SELF_TEST=1 ./scripts/build-mac.sh
"dist/MV3 Live.app/Contents/MacOS/MV3Live" --self-test --natural-loop
```

**Windows** 的构建和逻辑测试使用 .NET 10 SDK。编译时会从 NuGet 获取 .NET Framework 4.8 参考程序集。运行已打包的播放器无需安装开发 SDK。

```sh
dotnet build windows/MV3Live.csproj -c Release -t:Package
dotnet run --project tests/PlaylistTests.csproj -c Release -- --windows
```

如已生成两个 ZIP，在测试参数后追加 `--mac` 可同时校验两个包的资源。要在 Windows 交互式桌面检查本机能否挂载和解码，请在解压后有 EXE 的目录中运行 PowerShell 命令。

```powershell
$test = Start-Process -FilePath ".\MV3 Live.exe" -ArgumentList "--self-test" -Wait -PassThru
$test.ExitCode
```

自检创建隐藏的桌面子窗口，依次检查五段视频。返回 0 代表通过，2 表示缺少资源，3 表示无法连接桌面。10–14 表示解码失败，20–24 表示播放超时，30–34 表示视频格式不符，个位数字按表格顺序从 0 起算。最后请实际打开播放器，确认图标可点击、壁纸可见且退出后桌面恢复。

---

非官方车迷项目，与车手、车队、赛事及赞助商无隶属或代言关系。图片、标志和商标的权利归各自权利人所有。
