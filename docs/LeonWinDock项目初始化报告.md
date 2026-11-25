# LeonWinDock 项目初始化报告

解决方案与基础项目结构落地

- 文档版本：v1.0
- 编制日期：2026 年 11 月 24 日
- 适用仓库：`D:\MyProjects\LeonWinDock`

## 目录


# 1 项目初始化概览

本报告记录 LeonWinDock 从环境准备阶段转入项目初始化阶段的落地结果。全部操作在既有 Git 仓库 D:\MyProjects\LeonWinDock 内完成，未更换目录、未新建平行仓库。


## 1.1 任务目标与边界

本阶段目标是建立可编译、可测试、职责清晰的解决方案骨架，为 Dock、TopBar、Controls 与设置中心的后续开发提供稳定基线。骨架遵循既定技术路线：C# 与 .NET 10 LTS 承载主体代码，Win32 API 承担系统交互，Windows Composition 承担合成动画，WinUI 3 仅用于独立设置中心，Windows App SDK 固定 Stable 2.7.0。

本阶段未实现 Dock 实际动画，未隐藏 Windows 原生任务栏，未改动注册表与开机启动项，未注入任何第三方进程，未安装新组件，也未执行 Git 提交。以上边界均按任务约束执行，仓库历史与既有文件保持不变。


## 1.2 完成情况

**表 1 本阶段检查项与结果**

| 检查项 | 结果 |
| --- | --- |
| 仓库路径 | 存在，分支 main，基线提交 165d25b |
| Visual Studio 2026 启动 | 正常启动，进程可响应，验证后正常关闭 |
| 最小 WinUI 3 应用构建 | 成功，目标框架 net10.0-windows10.0.26100.0 |
| 解决方案与项目骨架 | 已创建 1 个解决方案，src 下 8 个项目，tests 下 2 个项目 |
| 统一构建属性 | Directory.Build.props、Directory.Packages.props、global.json 已配置 |
| dotnet restore 与 build | 10 个项目全部构建成功，0 错误 |
| 单元测试 | 2 个测试全部通过 |
| Git 提交 | 未提交，工作区仅新增未跟踪文件 |


## 1.3 结论

解决方案结构、编译链路与测试链路均已可用，可以支撑后续功能开发。唯一需要跟进的是 MSIX 打包目标在命令行未暴露，属于工具链组件范围，不影响当前编译、调试与结构演进。


# 2 环境与版本基线


## 2.1 操作系统与硬件

**表 2 本机环境**

| 项目 | 实际值 |
| --- | --- |
| 操作系统 | Windows 11 家庭中文版 10.0.26300（26H2），x64 |
| 设备 | ASUS TX Gaming FA608FM |
| 处理器 | AMD Ryzen 9 9955HX，16 核 32 线程 |
| 内存 | 31.2 GB |
| 独立显卡 | NVIDIA GeForce RTX 5060 Laptop GPU，驱动 32.0.16.2124 |
| 集成显卡 | AMD Radeon 610M |
| 显示 | 2560×1600，165 Hz |


## 2.2 开发工具链版本

**表 3 工具链版本基线**

| 组件 | 版本与状态 |
| --- | --- |
| Visual Studio | Community 2026，18.12.12412.261，Release 通道 |
| 工作负载 | WinUI application development、.NET 桌面开发 |
| .NET SDK | 10.0.404（机器另存 8.0.424 与 11.0.100，本项目由 global.json 固定） |
| Windows SDK | 10.0.26100.0 |
| Windows App Runtime | 2.7.0（X64 与 X86 已注册） |
| Windows App SDK（NuGet） | 2.7.0，Stable 通道 |
| Windows SDK BuildTools（NuGet） | 10.0.26100.9457 |
| Git | 2.56.1.windows.1 |


## 2.3 版本选择依据

.NET 采用 10 LTS 而非更高主版本：LTS 具备更长的支持周期，且当前 Windows App SDK 2.7.0 与 WinUI 3 稳定通道面向 .NET 10 提供受支持的目标框架组合。global.json 固定 sdk 版本为 10.0.404，并设置 rollForward 为 latestFeature，使 10.x 内部小版本可以平滑升级，但不会跨到 11.x，避免开发机上的其他 SDK 影响本项目构建结果。

Windows App SDK 固定 2.7.0，是官方 Stable 通道的当前版本，未使用 Preview 或 Experimental。Windows SDK BuildTools 选择 10.0.26100.9457，属于已安装 Windows SDK 10.0.26100 系列的最新稳定包，与系统 SDK 版本一致，便于打包工具与清单生成保持一致行为。


# 3 解决方案结构


## 3.1 目录结构

解决方案文件位于仓库根目录，源码按模块拆分到 src，测试独立放在 tests，静态资源统一放入 resources，报告等文档保留在 docs。构建产物目录已由既有 .gitignore 排除。

```text
LeonWinDock/
├── docs/
│   ├── LeonWinDock开发工具链安装与验证报告.docx
│   ├── LeonWinDock开发工具链安装与验证报告.md
│   ├── LeonWinDock开发环境检查报告.docx
│   ├── LeonWinDock开发环境检查报告.md
│   └── LeonWinDock项目初始化报告.docx
├── LeonWinDock_Doubao_AI_Kit/
│   ├── mcp/
│   │   ├── mcp-config-template.json
│   │   └── README-MCP.md
│   ├── skills/
│   │   ├── 01-project-architect/
│   │   │   └── SKILL.md
│   │   ├── 02-csharp-dotnet/
│   │   │   └── SKILL.md
│   │   ├── 03-win32-api/
│   │   │   └── SKILL.md
│   │   ├── 04-windows-composition/
│   │   │   └── SKILL.md
│   │   ├── 05-winui3-settings/
│   │   │   └── SKILL.md
│   │   ├── 06-macos-visual-design/
│   │   │   └── SKILL.md
│   │   ├── 07-performance/
│   │   │   └── SKILL.md
│   │   └── 08-testing-security-recovery/
│   │       └── SKILL.md
│   ├── AGENTS.md
│   ├── INSTALL-豆包电脑版.md
│   └── README.md
├── resources/
│   └── README.md
├── src/
│   ├── LeonWinDock.Controls/
│   │   ├── ControlsModule.cs
│   │   └── LeonWinDock.Controls.csproj
│   ├── LeonWinDock.Core/
│   │   ├── Configuration/
│   │   │   └── IAppSettingsStore.cs
│   │   ├── Diagnostics/
│   │   │   └── ILogSink.cs
│   │   ├── Modules/
│   │   │   ├── IModule.cs
│   │   │   └── ModuleState.cs
│   │   ├── LeonProductInfo.cs
│   │   └── LeonWinDock.Core.csproj
│   ├── LeonWinDock.Dock/
│   │   ├── DockModule.cs
│   │   └── LeonWinDock.Dock.csproj
│   ├── LeonWinDock.Platform.Windows/
│   │   ├── Composition/
│   │   │   └── ICompositionHost.cs
│   │   ├── Interop/
│   │   │   └── NativeMethods.cs
│   │   ├── LeonWinDock.Platform.Windows.csproj
│   │   └── WindowsPlatformInfo.cs
│   ├── LeonWinDock.Settings/
│   │   ├── Assets/
│   │   │   ├── AppIcon.ico
│   │   │   ├── LockScreenLogo.scale-200.png
│   │   │   ├── SplashScreen.scale-200.png
│   │   │   ├── Square150x150Logo.scale-200.png
│   │   │   ├── Square44x44Logo.scale-200.png
│   │   │   ├── Square44x44Logo.targetsize-24_altform-unplated.png
│   │   │   ├── Square44x44Logo.targetsize-48_altform-lightunplated.png
│   │   │   ├── StoreLogo.png
│   │   │   └── Wide310x150Logo.scale-200.png
│   │   ├── Properties/
│   │   │   ├── PublishProfiles/
│   │   │   │   ├── win-arm64.pubxml
│   │   │   │   ├── win-x64.pubxml
│   │   │   │   └── win-x86.pubxml
│   │   │   └── launchSettings.json
│   │   ├── app.manifest
│   │   ├── App.xaml
│   │   ├── App.xaml.cs
│   │   ├── LeonWinDock.Settings.csproj
│   │   ├── MainPage.xaml
│   │   ├── MainPage.xaml.cs
│   │   ├── MainWindow.xaml
│   │   ├── MainWindow.xaml.cs
│   │   └── Package.appxmanifest
│   ├── LeonWinDock.Shell/
│   │   ├── LeonWinDock.Shell.csproj
│   │   └── Program.cs
│   ├── LeonWinDock.Themes/
│   │   ├── LeonWinDock.Themes.csproj
│   │   └── ThemeCatalog.cs
│   └── LeonWinDock.TopBar/
│       ├── LeonWinDock.TopBar.csproj
│       └── TopBarModule.cs
├── tests/
│   ├── LeonWinDock.Core.Tests/
│   │   ├── LeonProductInfoTests.cs
│   │   └── LeonWinDock.Core.Tests.csproj
│   └── LeonWinDock.Platform.Windows.Tests/
│       ├── LeonWinDock.Platform.Windows.Tests.csproj
│       └── WindowsPlatformInfoTests.cs
├── .gitignore
├── AGENTS.md
├── Directory.Build.props
├── Directory.Packages.props
├── global.json
└── LeonWinDock.sln
```


## 3.2 项目职责

**表 4 项目职责划分**

| 项目 | 职责 | 目标框架 |
| --- | --- | --- |
| LeonWinDock.Core | 配置模型、模块生命周期、日志与公共服务接口，不依赖任何 UI 框架 | net10.0 |
| LeonWinDock.Platform.Windows | Win32 API 封装、Composition 宿主抽象、窗口与系统交互基础设施 | net10.0-windows10.0.26100.0 |
| LeonWinDock.Shell | 主程序入口与核心生命周期，后续负责 Dock 与 TopBar 的宿主装配 | net10.0-windows10.0.26100.0 |
| LeonWinDock.Settings | WinUI 3 独立设置中心，与常驻核心分离 | net10.0-windows10.0.26100.0 |
| LeonWinDock.Dock | 底部 Dock 的窗口与交互模块 | net10.0-windows10.0.26100.0 |
| LeonWinDock.TopBar | 顶部状态栏模块 | net10.0-windows10.0.26100.0 |
| LeonWinDock.Controls | 网络、蓝牙、音量、电池、亮度等系统控制组件 | net10.0-windows10.0.26100.0 |
| LeonWinDock.Themes | 浅色、深色、毛玻璃与图标等视觉主题资源 | net10.0-windows10.0.26100.0 |
| LeonWinDock.Core.Tests | Core 的单元测试 | net10.0 |
| LeonWinDock.Platform.Windows.Tests | Windows 平台封装的单元测试 | net10.0-windows10.0.26100.0 |

本阶段各项目只包含最小骨架：Core 定义 IModule、ModuleState、IAppSettingsStore、ILogSink 与产品常量；Platform.Windows 提供 NativeMethods 的 P/Invoke 入口、平台信息与 ICompositionHost 抽象；Dock、TopBar、Controls 各自实现 IModule 的空实现；Themes 提供主题枚举与清单；Shell 为主程序入口占位；Settings 由官方单项目 MSIX 模板落地，仅保留模板页面结构。以上内容不包含动画、窗口创建与系统控制逻辑。


## 3.3 项目引用关系

引用关系按依赖方向组织，Core 处于最底层，不反向依赖任何项目；平台层只依赖 Core；功能模块依赖 Core 与 Platform.Windows；主程序汇总各模块；设置中心与测试项目按需引用。当前不存在循环引用。

```text
LeonWinDock.Core
  ├── LeonWinDock.Platform.Windows
  │     ├── LeonWinDock.Dock
  │     ├── LeonWinDock.TopBar
  │     ├── LeonWinDock.Controls
  │     └── LeonWinDock.Settings
  └── LeonWinDock.Themes
LeonWinDock.Shell -> Core + Platform.Windows + Dock + TopBar + Controls + Themes
tests -> 对应被测项目
```


## 3.4 统一构建配置

Directory.Build.props 统一语言版本、可空引用、隐式 using、确定性构建与代码分析级别，各项目仍自行声明目标框架，避免为了统一版本而强行改动模板生成的工程配置。Directory.Packages.props 启用集中包版本管理，所有 NuGet 版本只在根目录维护一处。global.json 固定 SDK 为 10.0.404。

解决方案文件按 x64 平台配置 Debug 与 Release 两套映射，与 WinUI 3 项目要求的具体平台一致，避免在解决方案级构建时因 Any CPU 映射失败。


# 4 依赖与目标框架


## 4.1 目标框架划分

**表 5 目标框架划分**

| 类别 | 项目 | 目标框架 |
| --- | --- | --- |
| 纯逻辑层 | LeonWinDock.Core | net10.0 |
| 平台与功能模块 | Platform.Windows、Dock、TopBar、Controls、Themes、Shell | net10.0-windows10.0.26100.0 |
| 设置中心 | LeonWinDock.Settings | net10.0-windows10.0.26100.0，UseWinUI 与单项目 MSIX 工具链 |
| 测试 | Core.Tests、Platform.Windows.Tests | 与各自被测项目一致的框架 |

Core 保持 net10.0，确保业务抽象不绑定 Windows 平台；其余模块统一使用 Windows 10.0.26100 目标框架，与已安装 SDK 对齐，并为 Win32 与 Composition 提供平台类型支持。


## 4.2 NuGet 依赖清单

**表 6 NuGet 依赖**

| 包 | 版本 | 引用项目 | 用途 |
| --- | --- | --- | --- |
| Microsoft.WindowsAppSDK | 2.7.0 | Settings | WinUI 3 运行时与项目系统 |
| Microsoft.Windows.SDK.BuildTools | 10.0.26100.9457 | Settings | 清单生成与打包工具 |
| Microsoft.NET.Test.Sdk | 18.12.0 | 两个测试项目 | 测试宿主 |
| xunit | 2.9.3 | 两个测试项目 | 测试框架 |
| xunit.runner.visualstudio | 2.8.2 | 两个测试项目 | 测试发现与执行 |

依赖总量保持在必要范围：除 WinUI 3 运行时与测试框架外，未引入任何第三方库，未引入日志、依赖注入或 MVVM 框架，避免为结构完整而增加维护面。


## 4.3 未引入的组件

官方模板中另含 Microsoft.Windows.SDK.BuildTools.WinApp，用于打包应用的 dotnet run 调试支持。本项目当前不使用该能力，且其属于新工具链的预览范围，按不使用 Preview 类依赖的约束未予引用，后续如需可在版本稳定后评估。

Windows Composition 相关的托管封装尚未以包形式引入 Platform.Windows。本阶段只保留 ICompositionHost 抽象，待阶段二实现合成器与视觉树时，再按官方要求补充 Windows App SDK 引用，并同步评估对模块体积与启动耗时的影响。


# 5 构建与测试结果


## 5.1 还原与构建

首次构建失败于 Platform.Windows 项目，原因是 AllowUnsafeBlocks 被写在 PropertyGroup 之外，MSBuild 报 MSB4067。将该属性移入 PropertyGroup 后重新构建，10 个项目全部成功，0 错误。

构建初期出现两处 CA1707 告警，指向测试方法名含下划线。按代码分析规范将方法重命名为 ProductNameIsNotEmpty 与 DescribeNonEmptyText 后，告警清零，最终构建无告警。

```text
LeonWinDock.Core            -> net10.0
LeonWinDock.Themes          -> net10.0-windows10.0.26100.0
LeonWinDock.Platform.Windows-> net10.0-windows10.0.26100.0
LeonWinDock.Dock            -> net10.0-windows10.0.26100.0
LeonWinDock.TopBar          -> net10.0-windows10.0.26100.0
LeonWinDock.Controls        -> net10.0-windows10.0.26100.0
LeonWinDock.Shell           -> net10.0-windows10.0.26100.0
LeonWinDock.Settings        -> net10.0-windows10.0.26100.0 / win-x64
Build succeeded. 0 Warning(s). 0 Error(s).
```


## 5.2 单元测试

使用 xUnit 建立两个测试项目，当前各含一个冒烟测试：Core 校验产品名非空，Platform.Windows 校验平台描述可正常生成。dotnet test 执行结果为 2 个测试全部通过，失败 0，跳过 0。测试目前只覆盖最基础的契约，尚未覆盖 Win32 封装与合成路径。


## 5.3 WinUI 3 构建验证

设置中心项目由 Visual Studio 官方单项目 MSIX 模板落地，保留模板的 TargetFramework、TargetPlatformMinVersion、RuntimeIdentifier 与 EnableMsixTooling 设置，仅将包版本改为集中管理、补充 Core 与 Platform.Windows 引用、调整显示名称与窗口标题，并移除模板自带的 AI 模型受限能力声明。

构建输出目录中已生成 LeonWinDock.Settings.exe、AppxManifest.xml 与 LeonWinDock.Settings.build.appxrecipe，说明 WinUI 3 编译、XAML 编译与清单生成链路完整可用。这是本阶段最关键的能力验证：真实项目而非示意代码通过了 .NET 10 与 Windows App SDK 2.7.0 的构建。


## 5.4 MSIX 打包链路现状

在命令行分别以 dotnet msbuild 与 Visual Studio 自带 MSBuild 执行 Package 目标，均返回 MSB4057，说明 Package 目标不存在。编译与清单生成正常，缺失的是单项目 MSIX 的命令行打包目标，对应 Visual Studio 的打包工具组件或扩展能力。

该问题不影响编译、调试与结构推进，但会影响生成可分发的 msix 包。按本阶段不擅自安装组件的约束，未做任何安装尝试。后续可在 Visual Studio 中以发布流程验证，或经确认后补充对应组件。


# 6 Git 状态与文件保护


## 6.1 仓库状态

仓库仍位于 main 分支，HEAD 指向基线提交 165d25b，历史未改写，未产生新的提交。工作区状态如下，全部为新增未跟踪文件，没有对既有文件的修改或删除。

```text
## main
?? Directory.Build.props
?? Directory.Packages.props
?? LeonWinDock.sln
?? docs/
?? global.json
?? resources/
?? src/
?? tests/
```


## 6.2 原有文件保护

开始时逐一核对了仓库顶层内容与 docs 目录，AGENTS.md、.gitignore、LeonWinDock_Doubao_AI_Kit 以及 docs 下的四份既有报告均未修改、未移动、未删除，文件大小与内容保持原样。生成本报告前未对 docs 做任何写入，本报告为新增文件。

骨架生成脚本对每个目标路径先做存在性判断，已存在的文件一律跳过并打印清单，本次执行结果为创建 29 个文本文件、跳过 0 个，未发生覆盖。


## 6.3 新增文件

根目录新增解决方案、两个构建属性文件与 global.json；src 下新增 8 个项目，其中 Settings 由官方模板落地并含 Assets 资源；tests 下新增 2 个测试项目；resources 新增说明文件；docs 新增本报告的 docx 与 md 两个版本。全部新增内容均处于未跟踪状态，等待确认后再决定是否提交。


# 7 遗留问题与下一步


## 7.1 待解决问题

第一，MSIX 命令行打包目标缺失，需要确认 Visual Studio 打包组件是否必须补充，或改用非打包方式分发设置中心。第二，Settings 与常驻核心的进程边界、单实例策略与通信方式尚未定稿，本阶段只完成物理分离。第三，Composition 仅在 Platform.Windows 中定义接口，合成器初始化、视觉树与动画时钟尚未实现。第四，配置持久化实现与存储位置未确定，需明确用户配置目录与迁移策略。第五，Shell 入口尚未建立消息循环与窗口宿主。第六，测试覆盖仅到占位级别。

此外，Dock 与 TopBar 的窗口形态仍需设计评审，包括分层窗口、点击穿透、多显示器与 DPI 切换行为。这些问题在进入实现阶段前需要形成明确方案，避免边写边改。


## 7.2 下一阶段建议

建议阶段二先在 Platform.Windows 完成 Composition 基础设施与 Win32 窗口宿主，保持不触碰任务栏状态；随后实现 Dock 的基础窗口与静态视觉，验证分层窗口与输入命中；再接入 TopBar 与系统状态。设置中心保持独立进程，先完成配置读写与主题切换的最小闭环。任务栏隐藏等高影响能力应放到独立阶段，并配套可验证的恢复路径。


## 7.3 是否具备正式开发条件

结论是具备。解决方案、项目分层、统一构建属性、依赖版本与测试链路均已落地并通过验证，可以开始功能开发。未完成的是 MSIX 打包与运行时行为验证，二者属于发布与集成环节，不阻塞阶段二的开发工作。
