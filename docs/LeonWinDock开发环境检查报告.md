# LeonWinDock 开发环境检查报告

| 项目 | 内容 |
| --- | --- |
| 检查日期 | 2026 年 11 月 24 日 |
| 报告版本 | v1.0 |
| 检查对象 | `D:\MyProjects\LeonWinDock` 开发机 |
| 检查性质 | 只读环境评估，不涉及任何安装、配置或代码变更 |

## 1 检查概述

### 1.1 检查目的与范围

本报告针对 LeonWinDock 的开发机进行完整的开发条件评估。LeonWinDock 是面向 Windows 11 的桌面美化工具，既定技术路线为：以 C# 为主要开发语言，系统交互使用 Win32 API，动画与视觉合成使用 Windows Composition，设置中心使用 WinUI 3，核心服务与设置中心分离。检查覆盖操作系统、.NET 开发环境、Visual Studio 开发环境、Windows 开发组件、版本管理、硬件与图形环境六个方面。

评估目标只有一个：判断当前机器能否直接进入编码阶段；若不能，指出缺口并给出最小补齐路径。

### 1.2 检查方法与约束

全部检测通过 PowerShell 7 只读命令完成，版本与兼容性结论以 Microsoft Learn 官方文档为依据。本次检查未安装、卸载或更新任何软件，未修改注册表、系统设置或环境变量，未使用管理员权限，未创建或修改项目代码与配置文件。系统安装日期与 Direct3D 特性等级因接口限制未取得，已标注为待实测。

### 1.3 总体结论

硬件与操作系统满足要求，Windows SDK 与 Git 已经就绪，具备 C# 基础构建能力与桌面合成运行环境。但当前工具链不足以创建 WinUI 3 项目：机器上只有 Visual Studio 生成工具而无 IDE 及对应工作负载，WinUI 3 模板在 Visual Studio 与 dotnet CLI 两侧均不存在，.NET SDK 仍停留在支持末期的 8.0.424，Windows App SDK 稳定包版本落后于官方稳定版。

结论：先补齐工具链，再进入编码。三处核心缺口均属环境层面，不涉及技术路线调整。

## 2 电脑环境概况

### 2.1 操作系统与硬件配置

| 项目 | 实测值 |
| --- | --- |
| 操作系统 | Microsoft Windows 11 家庭版 中文版（EditionID：CoreCountrySpecific） |
| 版本与内部版本 | 10.0.26300；DisplayVersion 26H2；UBR 9974 |
| 系统架构 | x64（PROCESSOR_ARCHITECTURE = AMD64，.NET RID 为 win-x64） |
| 设备型号 | ASUSTeK COMPUTER INC. TX Gaming FA608FM |
| 处理器 | AMD Ryzen 9 9955HX，16 核 32 线程 |
| 内存 | 31.2 GB |
| 项目位置 | `D:\MyProjects\LeonWinDock`（已初始化的 Git 仓库） |

操作系统内部版本 26300（26H2）明显高于 Windows App SDK 的最低要求 Windows 10 版本 1809（内部版本 17763）。家庭版在 Hyper-V 等虚拟化能力上受限，但本项目所需的 Win32 调用、DWM 合成与 MSIX 打包均不受影响。

### 2.2 图形与显示环境

| 项目 | 实测值 |
| --- | --- |
| 主显示适配器 | NVIDIA GeForce RTX 5060 Laptop GPU |
| 驱动版本与日期 | 32.0.16.2124，2026-11-07 |
| 第二适配器 | AMD Radeon 610M，驱动 32.0.21045.16010（2026-10-16） |
| 分辨率与刷新率 | 2560 × 1600 @ 165 Hz |
| 显示面板 | BOE0D16，34 × 22 cm（约 15.6 英寸） |
| 桌面窗口管理器 | dwm.exe 运行中 |
| 硬件加速判断 | 具备基础条件；Direct3D 特性等级待实测 |

双显卡驱动日期均在 2026 年 10—11 月，DWM 运行正常，具备硬件加速的基础条件。需要明确边界：`Win32_VideoController` 不返回 Direct3D 特性等级，报告不据此断言"已完全满足"，应在工具链补齐后用 `dxdiag` 读取特性等级并运行 WinUI 3 采样程序实测帧时间。

### 2.3 磁盘与运行环境

C 盘可用 645.4 GB（总容量 924.4 GB），D 盘可用 1557.4 GB（总容量 1907.7 GB）。Visual Studio 完整安装加 Windows App SDK 与 NuGet 缓存通常占用数十 GB，现有余量充足。项目位于 D 盘，与系统盘分离，便于把构建缓存、MSIX 输出与诊断日志做独立目录管理。

## 3 已安装开发工具清单

### 3.1 .NET SDK 与运行时

| 组件 | 版本 | 说明 |
| --- | --- | --- |
| .NET SDK | 8.0.424（唯一） | feature band 8.0.4xx，MSBuild 17.11.48 |
| dotnet Host | 8.0.30（x64） | 宿主正常，RID 为 win-x64 |
| 核心运行时 | 6.0.16 / 8.0.21 / 8.0.30 | 无 9.x 与 10.x 运行时 |
| 桌面运行时 | Microsoft.WindowsDesktop.App 8.0.30 | WPF 与 WinForms 运行基础 |
| CLI 模板 | 无 WinUI 模板 | 可用模板为 console、classlib、wpf、winforms 等 |

本机仅安装一个 .NET SDK，即 8.0.424，属于 8.0.4xx 特性带。控制台、类库、WPF 与 WinForms 项目的创建与构建链路完整，但 dotnet CLI 模板列表中不存在 WinUI 模板。

### 3.2 Visual Studio 与 Windows SDK

| 项目 | 实测结果 | 说明 |
| --- | --- | --- |
| Visual Studio 实例 | Build Tools 2022 17.14.42 | 仅生成工具，无 IDE |
| .NET 桌面开发工作负载 | 未安装 | vswhere 查询结果为空 |
| Windows App SDK C# 组件 | 未安装 | 无模板，无法新建 WinUI 3 项目 |
| MSBuild / Roslyn / VC 工具 | 17.14.60 / 存在 / 存在 | 可命令行构建 .NET 项目 |
| Windows SDK | 10.0.26100.0 | 含 winuser.h 与 x64 的 user32.lib |
| 打包与签名工具 | makeappx、makepri、signtool | x64 与 arm64 版本均存在 |

本机只有 Build Tools 形态，具备 MSBuild、Roslyn 与 VC 工具，能完成命令行构建；但没有 IDE、桌面开发工作负载与 Windows App SDK 的 C# 组件，安装目录中也不存在任何 WinUI 模板目录，因此当前无法通过官方流程创建 WinUI 3 项目。

Windows SDK 侧条件完整：10.0.26100.0 提供 winuser.h、x64 的 user32.lib 及打包签名工具，满足官方"Windows SDK 2004（19041）或更高"的要求。

### 3.3 Windows App SDK 运行时与包缓存

| 项目 | 实测结果 | 说明 |
| --- | --- | --- |
| 已注册运行时 | 1.4、1.5、1.6、1.7、1.8、2.3.1、2.4.0、2.5.1、2.6.4、2.6.5、2.7.0 | 框架依赖型应用的运行基础具备 |
| NuGet 缓存 | Microsoft.WindowsAppSDK 2.4.0、1.6.250205002 | 低于官方稳定版 2.5.1 |
| WinUI 包缓存 | microsoft.windowsappsdk.winui 2.3.6 | 仅缓存，非本阶段目标版本 |

运行时覆盖 1.4 至 2.7，框架依赖型应用具备运行条件；但开发侧 NuGet 包停留在 2.4.0，与稳定版 2.5.1 不一致，包与运行时错配会在调试阶段引入噪声。

### 3.4 项目模板与版本管理

| 项目 | 实测结果 |
| --- | --- |
| WinUI 3 模板（Visual Studio） | 不存在 |
| WinUI 3 模板（dotnet new） | 不存在 |
| Git | 2.56.1.windows.1，位于 `D:\DevTools\Git\cmd\git.exe` |
| 项目仓库 | main 分支，基线提交 165d25b，工作区干净 |

Git 可用，仓库已初始化并存在基线提交，diff、回滚与分支管理能力可用。

## 4 已满足的开发条件

### 4.1 可立即支撑的开发能力

| 条件 | 实测依据 | 结论 |
| --- | --- | --- |
| 操作系统版本达标 | Windows 11 build 26300 | 高于官方最低要求 17763 |
| 系统架构匹配 | x64（AMD64） | 无跨架构问题 |
| Windows SDK 完整 | 10.0.26100.0 及配套工具 | 满足 Win32 与 MSIX 需求 |
| C# 基础构建链 | SDK 8.0.424、MSBuild、Roslyn | 可构建常规 .NET 项目 |
| 框架依赖运行时 | Windows App Runtime 1.4—2.7 | 应用具备运行基础 |
| 桌面合成环境 | dwm.exe 运行、双 GPU 驱动正常 | 具备硬件加速基础 |
| 版本管理 | Git 2.56.1、仓库已初始化 | 具备回滚与分支能力 |
| 磁盘余量 | C 盘 645.4 GB、D 盘 1557.4 GB | 满足工具链与缓存需求 |

### 4.2 条件评估说明

上表说明的是"基础资源可用"，不等于"WinUI 3 可以开工"。判断是否可开工应以官方建项目流程能否完整走通为标准：在新建项目对话框中按 C#、Windows、WinUI 筛选，能看到 "Blank App, Packaged (WinUI 3 in Desktop)" 模板并成功创建、编译、运行。按此标准，当前状态尚未达标。

瓶颈完全在工具链完整性上，与硬件实力无关。

## 5 缺失或需要升级的组件

| 序号 | 问题 | 检查证据 | 影响 |
| --- | --- | --- | --- |
| 1 | 没有 Visual Studio IDE | vswhere 仅返回 Product.BuildTools | 缺少模板、设计器、热重载与诊断工具 |
| 2 | 缺桌面开发工作负载与 Windows App SDK C# 组件 | 两项 vswhere 查询均为空 | 即使有 IDE 也无法新建 WinUI 3 项目 |
| 3 | .NET 8 已进入支持末期 | 官方：.NET 8 支持至 2026 年 11 月 | 新项目不宜以 8.0 作为主 SDK |
| 4 | 缺 .NET 10 SDK 与运行时 | sdk 目录仅 8.0.424 | 无法使用当前 LTS 版本构建 |
| 5 | WinUI 3 模板双缺 | Visual Studio 目录与 dotnet new 均无 | 无法按官方流程创建项目 |
| 6 | Windows App SDK 包版本落后 | 缓存 2.4.0，稳定版 2.5.1 | 包与运行时错配，调试噪声增加 |
| 7 | Windows SDK 版本低于系统版本 | 26100 对 26300 | 非阻塞项，本次不建议为此升级 |

上述缺口全部属于工具链补齐。第 7 项需说明：Windows SDK 版本一贯低于操作系统版本属正常状态，本项目所需接口在 10.0.26100.0 中均已提供，只有后续确实需要 26H2 专有接口时才需升级。

## 6 建议安装的组件及官方链接

| 优先级 | 组件 | 官方入口 |
| --- | --- | --- |
| P0 | .NET 10 SDK（LTS）与 .NET 10 桌面运行时 | <https://dotnet.microsoft.com/download/dotnet/10.0> |
| P0 | Visual Studio 2022 Community 17.14 及以上，安装 WinUI 应用开发工作负载 | <https://visualstudio.microsoft.com/vs/community/> |
| P0 | Windows App SDK 2.5.1：x64 运行时安装器与 2.5.1 NuGet 包 | <https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/downloads> |
| P1 | Windows SDK（若 Visual Studio 安装时未勾选） | <https://developer.microsoft.com/windows/downloads/windows-sdk/> |

官方给出的 C# 安装命令（本次未执行）：

```powershell
winget install "Visual Studio Community 2022" --override "--add Microsoft.VisualStudio.Workload.ManagedDesktop Microsoft.VisualStudio.ComponentGroup.WindowsAppSDK.Cs" -s msstore
```

工作负载名称存在版本差异：17.10—17.12 为 "Windows application development"，17.1—17.9 为 ".NET 桌面开发" + "Windows App SDK C# 模板"。本机 Build Tools 为 17.14，安装 IDE 应保持同版本或更高，避免模板与 MSBuild 版本错配。

## 7 推荐的 .NET 与 Windows App SDK 版本

### 7.1 .NET 版本：.NET 10 LTS

| 版本 | 支持类型 | 支持截止 | 判断 |
| --- | --- | --- | --- |
| .NET 10 | LTS | 2028 年 11 月 | 推荐，作为主 SDK |
| .NET 9 | STS | 2026 年 11 月 | 已到期，不采用 |
| .NET 8 | LTS | 2026 年 11 月 | 已到期，仅保留兼容运行 |

理由有三点：其一，支持周期最长，官方明确 .NET 10 支持至 2028 年 11 月，而 .NET 8 与 .NET 9 均在 2026 年 11 月结束支持；其二，客户端分发场景更看重稳定，官方建议面向消费者分发的客户端应用优先选择长期支持版本；其三，升级成本可控，安装 .NET 10 SDK 后仍可编译 net8.0 与 net9.0 目标，不必立即整体抬到 net10.0。

Windows App SDK 官方最低要求为 .NET 6 或更高，因此 .NET 10 满足前提。实际目标框架应以官方模板生成的工程文件为准，先用模板默认值跑通，再评估统一到 net10.0。

### 7.2 Windows App SDK 版本：2.5.1 稳定版

官方稳定通道当前版本为 2.5.1（2026 年 9 月 16 日发布），属于 2.0 版本线，状态 Current，服务至 2027 年 4 月 29 日；1.8 已转入 Maintenance 且服务期于 2026 年 9 月 24 日结束。因此稳定版选择唯一：2.5.1。

配套运行时安装器同样安装 2.5.1 的 x64 版本。本机已注册到 2.7.0，仍建议显式安装 2.5.1 并让 NuGet 包与其对齐，避免调试时出现包与运行时版本不一致。

不采用 Preview 与 Experimental：官方定位为早期预览与试验，明确不面向生产，API 可能破坏性变更，与稳定性目标不符。

### 7.3 配套工具与版本一致性

Visual Studio 建议 2022 17.14 或更高，与现有 Build Tools 一致或略高；Windows SDK 保持 10.0.26100.0；Git 保持 2.56.1。版本一致性可减少"同一份代码在不同机器构建结果不同"的问题。

## 8 环境准备完成后的下一步

### 8.1 工具链验证

| 验证点 | 判定标准 |
| --- | --- |
| SDK 列表 | `dotnet --list-sdks` 出现 10.x 版本 |
| 模板可见性 | 新建项目对话框按 C#/Windows/WinUI 筛选可见 Blank App, Packaged (WinUI 3 in Desktop) |
| 项目可编译 | 模板项目能成功还原、编译并启动，无 XAML 编译错误 |
| 包版本一致 | 工程引用 Microsoft.WindowsAppSDK 2.5.1，运行时安装器同为 2.5.1 |

### 8.2 解决方案骨架与最小可行验证

模块划分沿用既有架构口径：Core 负责配置、日志、系统服务抽象与恢复机制；Dock 与 TopBar 是常驻 UI；Controls 与 Themes 承载控件与设计令牌；Settings 为 WinUI 3 设置中心，与常驻核心分离；Recovery 独立负责系统状态回滚；Tests 覆盖核心逻辑与 Win32 封装。依赖方向单向：Core 不依赖任何 UI 项目，Settings 关闭不得影响 Dock 与 TopBar。

建议在仓库根目录加入 `global.json` 固定 SDK 版本，加入 `Directory.Build.props` 统一语言版本、可空引用、目标框架与分析器规则，避免配置漂移。

最小可行验证分两条并行推进。第一条是合成动画：创建 WinUI 3 空窗口，用 Microsoft.UI.Composition 实现可中断、可反向的位移或弹簧动画，采集 165 Hz 下的帧时间分布。第二条是工作区占用：先用 SHAppBarMessage 的注册与注销跑通最小闭环，优先验证 ABM_REMOVE 恢复路径，确认正常退出、崩溃与资源管理器重启三种场景下工作区都能恢复，再讨论让 Dock 长期占用边缘区域。

### 8.3 性能基线与版本管理收尾

先记录一组空闲基线：空闲 CPU 占用、工作集与私有内存、句柄数量、启动耗时、GPU 占用。后续每个涉及动画或系统钩子的改动都在同一场景下复测并与基线比较。

版本管理方面，建议补充 `.gitattributes` 统一换行策略，并把 `global.json`、`Directory.Build.props` 与解决方案文件纳入首次骨架提交；每个可验证的小任务单独提交，提交信息说明改动范围与验证方式。

## 附录 A 检查命令

以下命令均为只读操作，可在 PowerShell 7 中直接复检当前状态。

```powershell
# 系统版本与架构
Get-ComputerInfo | Select-Object WindowsProductName, WindowsVersion, OsBuildNumber, OsArchitecture
# Visual Studio 实例与工作负载
& 'C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe' -all -products * -property installationPath
& 'C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe' -all -products * -requires Microsoft.VisualStudio.Workload.ManagedDesktop -property installationPath
# .NET
& 'C:\Program Files\dotnet\dotnet.exe' --list-sdks
& 'C:\Program Files\dotnet\dotnet.exe' --list-runtimes
# Windows App SDK 运行时
Get-AppxPackage -Name 'Microsoft.WindowsAppRuntime*' | Select-Object Name, Version
# 显卡与刷新率
Get-CimInstance Win32_VideoController | Select-Object Name, DriverVersion, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate
```

## 附录 B 官方文档来源

| 编号 | 文档 | 链接 |
| --- | --- | --- |
| [1] | .NET releases, patches, and support | <https://learn.microsoft.com/en-us/dotnet/core/releases-and-support> |
| [2] | Windows App SDK release channels | <https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/release-channels> |
| [3] | System requirements for Windows app development | <https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/system-requirements> |
| [4] | Install tools for the Windows App SDK | <https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/set-up-your-development-environment> |
| [5] | Latest Windows App SDK downloads | <https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/downloads> |
| [6] | Create your first WinUI 3 project | <https://learn.microsoft.com/en-us/windows/apps/winui/winui3/create-your-first-winui3-app> |

版本要求与支持周期结论均以上述官方文档为准；本机实测数据来源于本次只读检查，未经真机运行验证的项目已在正文中标注。
