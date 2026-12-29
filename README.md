# SlideIsland 放映岛

为 **PowerPoint / WPS 放映**而生的灵动岛式倒计时。无需 Office 插件或宏，纯本地运行；放映开始自动出现，结束自动隐藏并把下一轮复位到完整时长。

> **开发声明：本项目使用 DeepSeek Harness 完成，使用的模型为 DeepSeek-V4.1-Flash。**

![SlideIsland 界面预览](docs/assets/hero.png)

> 悬浮岛来自实际运行的界面截图，背景为示意；真实放映画面上的位置由程序自动定位。

## 立即使用

完整步骤、录音方法和常见问题请见 **[USAGE.md](USAGE.md)**。快速开始：

1. 在 [Releases](https://github.com/jhiae/slide-island/releases/latest) 下载最新的 `SlideIsland-portable-win-x64.zip`。
2. 解压到任意可写目录，双击其中的 **`SlideIsland.exe`**。不需要另装 .NET 或 Office 插件。
3. 首次启动会打开“放映设置”。先调整时长和提醒，再点击“保存并应用”或“开始试运行”。
4. 关闭设置窗口后程序仍驻留在系统托盘。打开 PowerPoint 或 WPS 演示并按正常方式开始放映，悬浮岛会自动出现在放映屏顶部居中。
5. 用鼠标左键按住悬浮岛即可拖到任何位置；右键可“重新开始本轮 / 打开设置 / 停止试运行 / 退出”。
6. 结束放映约 0.65 秒后，悬浮岛自动隐藏，计时复位；下一次放映重新从完整时长开始。

> 本程序尚未做代码签名。如果 Windows 提示“未知发布者”，请确认文件来源后运行。首次运行若没有看到设置窗口，可在系统托盘中找到 SlideIsland 图标。

## 功能

| 需求 | 实现 |
| --- | --- |
| 放映时自动启动 | 自动识别 PowerPoint 的 `screenClass` 放映窗口，以及 WPS 的无边框全屏放映窗口；默认跟随放映所在屏幕 |
| 小巧且可拖动 | 基础尺寸 184×56 DIP 的紧凑黑色胶囊（仅进度环 + 时间，无“距离结束”等文字）；70%–160% 可调；悬浮置顶、不抢放映键盘焦点；拖动位置自动保存 |
| 结束后恢复 | 放映窗口消失约 0.65 秒后隐藏悬浮岛并复位；下一轮从完整时长开始 |
| 自定义时长 | 5 秒–12 小时，支持分/秒输入和 5/10/15/30/45/60 分钟快捷预设 |
| 自定义提醒 | 结束前 / 开始后均可；多条提醒；可选“分钟”或“秒”；到达时界面红灯闪动，无提示文字；声音可选静音 / 系统提示音 / 自定义 WAV / 麦克风录音；最多 12 条 |

额外细节：

- **时间提醒示例**：`开始后 9 分钟`、`结束前 1 分钟`、`结束前 30 秒`。到达触发时刻时，悬浮岛边框、光晕和内部红灯像警示灯一样平滑闪动数次，**不显示任何提醒文字**；提醒时间必须落在倒计时内，超出范围时保存会给出明确错误。
- **提醒声音**：可在“提醒声音”中选择“静音”“系统提示音”或“自定义声音”。自定义声音既可点击“● 录音”用麦克风录制（最长 20 秒，录制中可看到计时，支持停止保存或取消），也可点击“选择 WAV…”使用已有 WAV 文件；两者都会保存为数据目录下的 `custom-alert.wav`，可“试听”。每次提醒只触发一次。
- **悬浮岛大小**：在“显示与行为”中用 − / + 按钮按 10% 一档调节，范围 70%–160%；默认 100% 时窗口仅 208×80 DIP（胶囊本体 184×56 DIP）。大小更改从下一轮试运行/放映开始生效。
- **设置窗口可拖动**：按住设置窗口顶部标题区或左侧品牌/提示区拖动即可移动窗口；关闭按钮仍可正常点击。
- **睡眠/休眠保护**：使用绝对时间计时；若程序暂停超过 2 秒，恢复后不会补放已经过期的提醒。
- **多屏**：默认把悬浮岛放到放映窗口所在屏幕；取消“跟随放映屏幕”后保留在上次位置。右键拖动后的相对位置会保存。
- **试运行**：不需要开始放映也能测试完整流程；试运行期间自动检测暂停，结束后恢复。
- **托盘**：关闭设置窗口不退出程序；托盘菜单可打开设置、试运行、重新开始、退出。
- **开机自启**（可选）：在设置中打开即可写入当前用户的开机启动项。
- **位置复位**：点击“恢复顶部居中”会立即把本轮悬浮岛移回顶部居中并保存；拖动只改位置，不会打断正在进行的计时。
- **任务栏图标**：使用多分辨率时钟图标（16–256 px），并设置独立的 Windows AppUserModelID；即使程序由 `dotnet` 宿主启动，任务栏也不再显示紫色“.NET”图标。
- **纯本地**：没有联网请求，不上传任何数据。

![设置界面](docs/assets/settings.png)

![悬浮岛](docs/assets/island.png)

![红灯闪动提示](docs/assets/island-flash.png)

![大小与行为设置](docs/assets/settings-size.png)

## 兼容性与检测方式

检测完全在 Windows 顶层窗口层面完成，不依赖 Office COM、VBA 宏或加载项，因此不需要修改演示文稿，也不受“禁用宏”影响。

- **PowerPoint**：识别 PowerPoint 的典型放映窗口类 `screenClass`；也支持无边框、覆盖整个显示器的全屏窗口作为后备路径。
- **WPS 演示**：识别 `wps.exe` / `wpp.exe` / `kwpp.exe`（以及 `POWERPNT` / PPT 查看器进程）中的无边框全屏放映窗口；带标题栏的全屏窗口需要标题明确包含“幻灯片放映 / Slide Show / 放映”等标记，以避免把普通编辑界面当作放映。
- **排除误触发**：浏览器全屏、普通 Office 编辑窗口、WPS 后台服务等不会被识别为放映窗口。

**验证边界（请先阅读）**

- 已通过自动化端到端测试：使用进程名为 `POWERPNT`、无边框、全屏置顶的模拟放映窗口，验证了自动出现、开始后/结束前提醒、倒计时归零、退出隐藏、下一轮复位，以及悬浮岛位于模拟放映窗口之上。
- WPS 的实际放映未在本次环境中完成实机验证；WPS 进程/窗口判据已纳入单元测试。真实 Microsoft PowerPoint 放映的自动化也受本机 Office 环境限制未完成，`screenClass` 判据已纳入单元测试。
- 详细测试记录、可复现命令和未验证项见 [docs/VERIFICATION.md](docs/VERIFICATION.md)。

如果某个版本的 WPS / PowerPoint 没有触发倒计时，请打开实际数据目录下的 `logs\app.log`，把最近一次放映附近的日志（通常只有进程名、窗口类、屏幕信息和时间）保留下来，可据此补充识别规则。实际数据目录可能是 `%LOCALAPPDATA%\SlideIsland`，也可能因启动提示而回退到解压目录的 `data`、程序目录的 `data` 或 `%TEMP%\SlideIsland`；启动提示和日志开头都会写明本次使用的位置。

## 常见问题

**为什么必须退出放映，悬浮岛才会消失？**  
这是有意的：倒计时归零后会保持红色“时间到”，直到放映真正结束；这样演讲者不会因为计时结束而看不到提示。结束放映后约 0.65 秒自动隐藏并复位。

**如何暂停自动检测？**  
点击托盘菜单“开始试运行”会进入手动模式；点击“停止试运行”后若检测到正在放映，会自动恢复自动模式。

**提醒声音如何选择或自行录制？**  
在“时间提醒”卡片的“提醒声音”下拉框选择“静音”“系统提示音”或“自定义声音”。点击“● 录音”会立即开始用默认麦克风录音，最长 20 秒；点击“停止并保存”后自动保存为数据目录下的 `custom-alert.wav` 并设为当前提醒声音，点击“取消”则丢弃。也可以点击“选择 WAV…”使用已有 WAV 文件。若电脑没有可用的麦克风，界面会提示无法开始录音，但系统提示音、静音和选择 WAV 仍可使用。

**设置窗口/悬浮岛如何移动，悬浮岛怎么调大小？**  
设置窗口可按住顶部标题区或左侧品牌/提示区拖动；悬浮岛可按住本体拖到任意位置。悬浮岛大小在“显示与行为 → 悬浮岛大小”中通过 − / + 调整（70%–160%，每档 10%，更改后从下一轮开始生效）。

**设置在哪里保存？**  
程序会自动选择一个可写的数据目录，其中包含 `settings.json` 与 `logs\app.log`：

- 便携包（通过外层 `SlideIsland.exe` 启动）优先使用解压目录的 `data`；
- 直接运行程序时优先使用 `%LOCALAPPDATA%\SlideIsland`，不可写时回退到程序目录的 `data`，再回退到 `%TEMP%\SlideIsland`；
- 如果首位候选不可写，程序会自动改用后面的目录，在设置窗口底部提示实际位置，并在日志中记录失败原因；不会因此无法启动；
- 可用 `--data-dir <目录>` 或环境变量 `SLIDEISLAND_DATA_DIR` 强制指定数据目录（指定的目录不可写时会明确报错，不再自动回退）。

**启动时报 `Access to the path '...\AppData\Local\SlideIsland' is denied`？**  
这是旧版本默认写 `%LOCALAPPDATA%` 失败导致的，新版已改为自动回退。请重新下载最新便携包。如果暂时使用旧副本，可以在命令行运行 `SlideIsland.exe --data-dir .\data`（或任意可写目录）绕过；在受限环境/沙箱中运行时也建议使用这种方式或新版自动回退。

**便携包真的不需要安装 .NET 吗？**  
是。`SlideIsland-portable-win-x64.zip` 内含 Windows x64 的 .NET 10 运行时副本，由 `SlideIsland.exe` 启动器加载，因此压缩包会明显大于普通小程序（解压约 173 MB）。无需管理员权限；从压缩包解压到普通文件夹即可。

**如何卸载？**  
在托盘点“退出 SlideIsland”；删除解压目录；若要清除设置，同时删除解压目录内的 `data`，以及可能用到的 `%LOCALAPPDATA%\SlideIsland` 和 `%TEMP%\SlideIsland`；如果打开过“开机自启”，请先在设置中关闭它（或删除注册表 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 下的 `SlideIsland` 值）。

## 开发与构建

需要：

- Windows 10/11 x64
- .NET 10 SDK（含 Windows Desktop 工作负载）
- Rust stable（仅用于编译便携启动器；不依赖任何 crate）
- PowerShell 5.1 或更高版本

```powershell
# 运行 18 项单元测试并构建 Release 版本
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1

# 运行测试、构建应用、编译启动器、组装内置运行时并生成 zip
powershell -ExecutionPolicy Bypass -File .\scripts\publish-portable.ps1

# 只跑单元测试
dotnet run --project .\tests\SlideIsland.Tests\SlideIsland.Tests.csproj -c Release
```

`publish-portable.ps1` 会从本机 `C:\Program Files\dotnet` 复制与 `-RuntimeVersion`（默认 `10.0.10`）匹配的 .NET 运行时，不访问 NuGet；离线环境也能重建便携包。若本机运行时版本不同，请传入对应版本，例如：

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\publish-portable.ps1 -RuntimeVersion 10.0.10
```

项目结构：

| 路径 | 内容 |
| --- | --- |
| `src/SlideIsland.Core` | 纯 C# 倒计时状态机、提醒调度、设置模型/校验/持久化、放映窗口判据 |
| `src/SlideIsland.App` | WPF 设置窗口、透明悬浮岛、托盘、Win32 放映检测、多屏定位 |
| `tests/SlideIsland.Tests` | 不依赖第三方测试框架的核心逻辑测试（当前 18 项） |
| `tests/SlideIsland.TestPresentation` | 模拟 PowerPoint 放映窗口的端到端测试辅助程序 |
| `launcher/launcher.rs` | 便携启动器：加载随包运行时、转发参数、设置图标与自启入口 |
| `scripts/` | 构建和便携打包脚本 |
| `docs/` | 界面截图、验证记录、调研与优化建议 |

## 调研与进一步优化

GitHub 上已有多个相邻项目（PowerPoint 内嵌 VBA、插件、网页管理的放映计时器、Python/C# 悬浮计时器等）。它们解决了一部分问题，但没有一个项目在本轮能够确认同时覆盖“WPS + PowerPoint、可自由拖动、自定义多条相对开始/结束提醒、结束后复位”这五项，因此本项目实现并验证了这组需求。

详细的 GitHub 调研、对比、引用来源与优化路线见 **[docs/RESEARCH.md](docs/RESEARCH.md)**。其中重点建议包括：

1. 用 PowerPoint COM / WPS COM 或 UI Automation 精确读取放映状态，窗口启发式保留为后备，以支持放映窗口切换和更多 WPS 版本；
2. 增加暂停/续计、音量控制、语音播报、每条提醒独立选择声音、分阶段提醒、多套配置；
3. 增加边缘吸附、每屏独立位置、透明度、截图隐藏、鼠标穿透锁定；
4. 做真实 PowerPoint/WPS 多版本、多屏混合 DPI 测试矩阵，补代码签名、安装包和自动更新。

## 许可

本仓库源代码采用 MIT 许可，见 [LICENSE](LICENSE)。便携包内附带的 .NET 运行时适用其自身许可，许可与第三方声明位于 `runtime/LICENSE.txt` 和 `runtime/ThirdPartyNotices.txt`。
