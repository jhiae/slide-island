# GitHub 倒计时软件调研与优化建议

调研日期：2026-12-29。检索入口为 GitHub 仓库搜索（关键词包括 `powerpoint countdown timer`、`slideshow countdown timer`、`presentation timer overlay`、`WPS slideshow countdown` 等）。以下星标和更新时间为当日搜索结果的快照，会随时间变化。

> 说明：GitHub API 在本轮后续请求中触发了共享 IP 的速率限制，部分项目的 README 无法完整获取；表中“公开简介显示的重点”严格依据搜索返回的仓库描述和元数据。未列出的功能不代表项目一定没有，需要逐项实测或做代码审计。

## 找到的相邻项目

| 项目 | 语言 / 平台 | 星标 | 最近推送 | 公开简介显示的重点与可能差距 |
| --- | --- | ---: | --- | --- |
| [gotoweb/pptcountdown](https://github.com/gotoweb/pptcountdown) | Visual Basic / PowerPoint | 4 | 2017-02 | 以 VBA 写在演示文稿里的倒计时，“服务开始时间”风格；不是独立桌面悬浮窗，修改演示文稿已有限制 |
| [CXuesong/PowerPointCountdown](https://github.com/CXuesong/PowerPointCountdown) | C# | 1 | 2016-01 | “简单的 PowerPoint 倒计时”，长期未更新，定位偏早期 PowerPoint 专用工具 |
| [sunnybluesea/PPT-Timer](https://github.com/sunnybluesea/PPT-Timer) | Python | 2 | 2026-05 | 宣称终身免费的 PowerPoint 倒计时软件；简介没有说明 WPS 与拖动/多提醒细节 |
| [ITsPro-CN/TimerPro](https://github.com/ITsPro-CN/TimerPro) | Python | 1 | 2025-11 | “幻灯片开始后自动计时 + 局域网网页管理”；更偏会场/多端管理，非轻量本地悬浮岛 |
| [shaou77/ppt-timer](https://github.com/shaou77/ppt-timer) | C# | 0 | 2026-07 | “PowerPoint 放映上的小型半透明倒计时叠层”，与视觉需求接近，但简介只提 PowerPoint |
| [darajoukar/PresentationTimer](https://github.com/darajoukar/PresentationTimer) | C# / WinForms | 1 | 2026-12 | “PowerPoint 放映上方静音倒计时，由另一台电脑网络控制”；偏演讲者远程控制场景 |
| [NewbieVillage/PPTCountdown](https://github.com/NewbieVillage/PPTCountdown) | C | 0 | 2026-12 | **最接近的项目**：“在 PowerPoint / WPS 放映画面上叠加轻量倒计时，本地、单文件、无依赖”；公开简介没有逐项展开自定义多提醒、拖动位置、多屏跟随等细节 |
| [ningunoclub/SlideTimer](https://github.com/ningunoclub/SlideTimer) | Swift / macOS | 0 | 2026-03 | 面向 macOS 的 PowerPoint 叠层计时器，不适用于 Windows/WPS |
| [Area-53-Website/slide-timer](https://github.com/Area-53-Website/slide-timer) | HTML 加载项 | 0 | 2026-12 | PowerPoint add-in，依赖插件入口而非通用桌面悬浮层 |
| [mmachenry/powerpoint-club-countdown](https://github.com/mmachenry/powerpoint-club-countdown) | Elm / Web | 0 | 2018-02 | 早期网页倒计时实验，非桌面自动检测工具 |

另外还检索到通用桌面倒计时叠层，例如 [AmirhosseinDotZip/focus-timer](https://github.com/AmirhosseinDotZip/focus-timer)（Python，支持透明叠层、多屏、点击穿透和托盘，但核心是番茄钟/焦点计时，并非自动感知 PowerPoint/WPS 放映）。它们适合借鉴叠层交互，不直接满足“放映自动开始/退出复位”的工作流。

DeskGlaze 在本轮没有获得可靠的 GitHub 源码页核验，因此这里只把它作为用户提出的**视觉与交互参考**：黑色胶囊、圆角、紧凑的信息层级、低干扰的“灵动岛”观感。SlideIsland 的界面由原生 WPF 绘制，没有复用 DeskGlaze 的代码或素材。

## 结论

1. **有相近实现，但没有可确认的“完全同款”**：TimerPro 解决自动计时但带网页管理；shaou77/ppt-timer 是 PowerPoint 半透明叠层；NewbieVillage/PPTCountdown 同时面向 PowerPoint 与 WPS，是最接近的候选，但公开描述未确认全部自定义规则与位置/复位行为。由于无法逐个项目完成实机安装对比，本项目不能声称“市面上完全没有类似软件”。
2. **差异化的组合点**正是用户列出的五项：双办公套件、灵动岛大小与可自由拖动、结束后自动隐藏/复位、自定义时长、按“开始后/结束前”配置多条提醒。SlideIsland 把这组需求做成了一个可独立运行、无 Office 插件依赖的完整成品，并给出了可复现的验证记录。
3. 如果只需要 PowerPoint 且希望最轻量，可以同时试用 NewbieVillage/PPTCountdown 或 shaou77/ppt-timer 做对照；如果只需要会场网页远程控制，TimerPro 的描述更贴近。SlideIsland 的定位是 **本地、免插件、Windows 双套件、配置和复位都完整**。

## SlideIsland 的实现选择

- **窗口检测而非 Office COM**：每 120 ms 枚举 Windows 顶层窗口，结合进程名、窗口类、窗口样式、是否全屏、是否带标题栏、是否被 DWM 隐蔽等条件判断，并做启动 160 ms / 结束 650 ms 去抖。优点是无需 Office 自动化权限、无需插件，PowerPoint 与 WPS 可以共用一套逻辑；代价是极端 WPS 版本的窗口类/样式仍需补充规则。
- **纯逻辑与系统解耦**：`SlideIsland.Core` 的倒计时引擎和设置校验不依赖 WPF/Win32，可独立测试；PowerPoint `screenClass`、WPS 进程名、无边框全屏和排除规则均纳入单元测试。
- **多提醒调度**：把每条规则换算为“本轮开始后的触发秒数”，按顺序执行；每条只触发一次；处理同秒提醒的合并与休眠后的过期提醒过滤。
- **透明置顶与不抢焦点**：WPF 透明无边框窗口；Win32 `WM_MOUSEACTIVATE` 返回 `MA_NOACTIVATE`，拖动或右键时不会把键盘焦点从放映抢走；500 ms 重新抬升顶层顺序。
- **多屏坐标**：启动时用 `MonitorFromWindow` / `GetMonitorInfo` 定位放映窗口所在显示器，在物理像素坐标系中计算位置；`WM_DPICHANGED` 后二次校正。默认映射到放映显示器；拖动后的相对坐标与屏幕设备名持久化。

## 进一步优化路线

按投入产出排序：

### 近期（高收益、低风险）

1. **更精确的放映状态读取**：PowerPoint 可用 COM 读取 `SlideShowWindows.Count` / `View.State`，或读取窗口类与放映窗口的 UIA 状态；WPS 若提供 COM（不同版本 ProgID 可能不同）可作为增强探测，窗口启发式保留为后备。这样能降低把全屏视频播放、WPS 全屏阅读视图误判为放映的风险。
2. **可配置检测白名单/自检面板**：设置中显示“最近一次识别结果（进程、窗口类、是否全屏）”，并允许用户为特定 WPS 版本手动补充进程或窗口类。对兼容现场版本特别有用。
3. **暂停/续计与超时显示**：当前归零后停在 00:00 并保持红色警示；可增加归零后显示 `+00:12` 的超时计数、颜色渐进、进度环反向计时，以及演讲者主动暂停/继续（可选）。
4. **位置和外观细节**：边缘吸附、按屏幕记忆独立位置、透明度、字体大小、明暗主题；悬浮岛已支持 70%–160% 缩放与紧凑无文字布局。
5. **提醒渠道增强**：每条提醒单独选择静音/系统音/自定义 WAV、录音裁剪与音量控制、语音播报（Windows SAPI `System.Speech`）、不同提醒使用不同闪动节奏；对嘈杂会场提供“仅视觉”模式。

### 中期（可靠性和兼容性）

6. **真实设备测试矩阵**：PowerPoint 2016/2019/2021/365、WPS 2019/2021/12、Windows 10/11、不同缩放比例（100%/125%/150%/200%）、双屏/三屏混合 DPI、投影仪热插拔、切换“交换演讲者视图与幻灯片放映”。当前代码对这些场景做了设计，但本轮只完成了已披露的环境验证。
7. **事件驱动替代纯轮询**：使用 `SetWinEventHook`（窗口显示/隐藏/位置变化/前台切换）+ 低频兜底轮询，降低空转并让开始/结束更及时。
8. **崩溃恢复与看门狗**：保存当前轮状态到临时文件（可选），进程崩溃重启后提示是否恢复；对 UI 定时器异常进行自恢复；把日志轮转与可导出诊断包做好。
9. **多配置/议程模式**：保存“路演 10 分钟”“答辩 15 分钟”“报告 30 分钟”等预设；分阶段提醒（开始后 9 分钟黄色、结束前 1 分钟红色、最后 10 秒闪动）；可导出每场计时报告。

### 发布与工程化

10. **签名与安装器**：用 EV/OV 代码签名证书签署可执行文件，提供 MSIX 或安装程序，减少 SmartScreen 提示；Windows 开机启动改为使用安装器/启动项最佳实践。
11. **CI 与开源发布**：把核心测试、模拟放映端到端测试、XAML 构建放到 CI；发布 Release 时附带 SHA-256；欢迎社区提交 WPS/PowerPoint 版本的窗口日志以扩充检测规则库。
12. **可选辅助功能**：键盘方向键微调位置、快捷键暂停/重开、屏幕阅读器可读状态、色盲友好的高对比状态；这些不增加普通用户的界面复杂度。
13. **可选远程/Web 控制**：若面向会场管理，可增加局域网控制页（借鉴 TimerPro），但必须默认关闭、需显式开启并加口令/配对，避免默认扩大攻击面。

## 引用

- [gotoweb/pptcountdown](https://github.com/gotoweb/pptcountdown)
- [CXuesong/PowerPointCountdown](https://github.com/CXuesong/PowerPointCountdown)
- [sunnybluesea/PPT-Timer](https://github.com/sunnybluesea/PPT-Timer)
- [ITsPro-CN/TimerPro](https://github.com/ITsPro-CN/TimerPro)
- [shaou77/ppt-timer](https://github.com/shaou77/ppt-timer)
- [darajoukar/PresentationTimer](https://github.com/darajoukar/PresentationTimer)
- [NewbieVillage/PPTCountdown](https://github.com/NewbieVillage/PPTCountdown)
- [ningunoclub/SlideTimer](https://github.com/ningunoclub/SlideTimer)
- [Area-53-Website/slide-timer](https://github.com/Area-53-Website/slide-timer)
- [mmachenry/powerpoint-club-countdown](https://github.com/mmachenry/powerpoint-club-countdown)
- [AmirhosseinDotZip/focus-timer](https://github.com/AmirhosseinDotZip/focus-timer)
