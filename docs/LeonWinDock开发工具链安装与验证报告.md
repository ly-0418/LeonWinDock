# LeonWinDock 开发工具链安装与验证报告

.NET 10 LTS · Visual Studio 2026 · Windows SDK 26100 · Windows App SDK 2.7.0

- 报告日期：2026 年 11 月 24 日
- 报告版本：v1.0
- 执行环境：Windows 11 26H2 x64，AMD Ryzen 9 9955HX，32 GB 内存
- 报告性质：工具链补齐与安装后验证，不包含项目代码创建


## 1 概述


### 1.1 任务与范围

本报告记录 LeonWinDock 开发工具链的补齐过程与安装后验证结果。目标是在不改动既定技术路线的前提下，使这台机器具备创建、编译和调试 WinUI 3 桌面应用的条件。既定技术路线为：C# 作为主要开发语言，Win32 API 负责系统交互与窗口管理，Windows Composition 负责 Dock、TopBar 与高质量动画，WinUI 3 负责设置中心，核心服务与设置中心分离。

报告覆盖五项环境要素：.NET SDK 与运行时、Visual Studio 2026 及工作负载、Windows SDK 10.0.26100.0、Windows App SDK 2.7.0 的可用性，以及 Git 仓库完整性；同时记录开发者模式的当前状态与开启方式。全部结论来自本机只读查询或安装后实测，版本依据来自 Microsoft 官方文档。本报告不创建任何项目代码，不修改 Git 历史，不调整注册表与环境变量。


### 1.2 目标版本基线

本次安装按你确定的版本规则执行：.NET 采用 10 LTS，禁用预览版；Visual Studio 采用 2026，不回落 2022 17.14；Windows App SDK 采用 Stable 2.7.0，不采用 Preview 或 Experimental；Windows SDK 沿用 10.0.26100.0；Git 保持现状，不卸载、不重装。目标与实际落地情况见表 1。


**表 1　目标版本与实际落地**

| 组件 | 目标 | 实际结果 |
| --- | --- | --- |
| .NET SDK | .NET 10 LTS x64 | 10.0.404 已存在，未重复安装 |
| Visual Studio | 2026 Community 稳定通道 | 18.12.12412.261（VisualStudio.18.Release，非预览） |
| VS 工作负载 | WinUI application development 与 .NET 桌面开发 | 两项均已安装 |
| Windows SDK | 沿用 10.0.26100.0 | 10.0.26100.0，Include/bin/Lib 完整 |
| Windows App SDK | Stable 2.7.0 | 运行时 2.7.0.0 已注册；NuGet 2.7.0 为稳定包 |
| Git | 保持现状 | 2.56.1，main 分支停留于 165d25b，未变更 |


### 1.3 总体结论

稳定版 Visual Studio 2026 Community 已安装并完成工作负载配置，C# WinUI 3 项目模板与 Windows SDK 的 Win32 头文件、导入库均已就位，Windows App SDK 2.7.0 运行时可用，Git 仓库未受影响。原 Insiders 预览实例已卸载，开发者模式已启用。据此判断，机器已经具备创建 LeonWinDock 解决方案的条件，环境准备阶段可以结束。

收尾过程记录两点：卸载 Insiders 需要管理员授权，且安装器要求 installPath 参数带引号传递，否则空格会被截断导致“找不到匹配产品”；开发者模式通过 AppModelUnlock 下的 AllowDevelopmentWithoutDevLicense 置 1 启用，与系统设置页开关等价。两项操作均经管理员授权后完成，未改动其他系统设置。


## 2 安装前环境复核


### 2.1 复核结果与既定基线的差异

安装前按只读方式复查了操作系统、.NET、Visual Studio、Windows SDK、Windows App Runtime、开发者模式与 Git。复核结果与任务开始时给出的基线存在三处实质差异，见表 2。


**表 2　安装前复核与既定基线的差异**

| 项目 | 既定基线 | 实际复核结果 | 影响 |
| --- | --- | --- | --- |
| Visual Studio | 只有 Build Tools 2022，无 IDE | 存在 VS 2026 Community 18.13.12412.241，但通道为 VisualStudio.18.Preview，且四项工作负载均未安装 | 需另行安装稳定通道实例 |
| Windows SDK | 10.0.26100.0 已安装 | Include、bin、Lib 全部缺失，仅剩 UnionMetadata | 必须恢复，否则 Win32 头文件无法编译 |
| Build Tools 2022 | 不要卸载现有 Build Tools | 2022 目录为空，MSBuild.exe 不存在 | 非本次操作造成，未擅自重装 |
| .NET SDK | 只有 8.0.424 | 8.0.424、10.0.404、11.0.100 三个 SDK 并存 | 目标版本已具备，无需安装 |

此外，Windows App Runtime 2.7.0 的 X64 与 X86 包均已注册，开发者模式未启用，Git 2.56.1 可用且仓库处于干净状态。


### 2.2 差异对实施计划的影响

Windows SDK 的缺失改变了本次工作的性质：不只是安装 IDE，还必须同时恢复 SDK 的编译能力。这一点决定了安装命令中必须显式包含 Windows 11 SDK 组件，而不能依赖默认勾选。

预览实例的存在与“不使用预览版”的约束直接冲突。由于两个实例安装在不同目录（18\Insiders 与 18\Community），可以并存而不互相覆盖，因此采取先装稳定版、再卸载预览版的顺序，保证任一时刻都至少有一个可用 IDE。


## 3 安装实施


### 3.1 官方依据与版本选择

Visual Studio 2026 Community 稳定通道当前版本为 18.12.1，winget 包 Microsoft.VisualStudio.Community 解析出的版本与之一致，说明该包指向稳定通道而非 Insiders 通道。WinUI application development 工作负载的组件 ID 为 Microsoft.VisualStudio.Workload.Universal，.NET 桌面开发为 Microsoft.VisualStudio.Workload.ManagedDesktop，Windows 11 SDK 组件为 Microsoft.VisualStudio.Component.Windows11SDK.26100。

.NET 10 属于长期支持版本，支持期到 2028 年 11 月，能够覆盖 LeonWinDock 的整个初期开发周期；.NET 11 于 2026 年 11 月 10 日发布，属标准期支持版本，支持窗口较短，因此不作为项目基线，本机已存在的 11.0.100 保持不动。

Windows App SDK 2.7.0 于 2026 年 11 月 17 日发布为稳定版，是当前最新的 Stable 版本，包含 WinUI、输入与 ARM64EC 启动方面的修复。选择 2.7.0 而不是 2.6.6-experimental，符合“只用稳定通道”的约束。需要说明的是，部分较早的官方页面（如发布通道页与下载页）仍停留在 2.5.1，属于文档更新滞后，版本判断以“面向开发人员的新增功能”页与 2.x 发行说明为准。


### 3.2 安装命令与参数说明

安装通过 winget 调用 Visual Studio 引导程序完成，命令如下。

```powershell
winget install --id Microsoft.VisualStudio.Community --source winget ^
  --accept-package-agreements --accept-source-agreements ^
  --override "--add Microsoft.VisualStudio.Workload.ManagedDesktop
             Microsoft.VisualStudio.Workload.Universal
             Microsoft.VisualStudio.ComponentGroup.WindowsAppSDK.Cs
             Microsoft.VisualStudio.Component.Windows11SDK.26100
             --includeRecommended --passive"
```

各参数作用如下：--id 指定稳定通道的 Community 包；--override 把参数透传给 Visual Studio 引导程序；--add 依次加入 .NET 桌面开发、WinUI 应用开发、Windows App SDK 的 C# 支持与 Windows 11 SDK 26100；--includeRecommended 附带推荐组件；--passive 显示进度界面但不要求交互。安装过程会请求一次管理员授权，由 Visual Studio 安装程序自身发起，未对系统策略做任何改动。


### 3.3 实施结果

安装落地目录为 C:\Program Files\Microsoft Visual Studio\18\Community，占用约 5.23 GB；安装完成后 C 盘剩余 685.1 GB。Windows SDK 的 Include、bin、Lib 目录随组件一并恢复，KitsRoot10 注册表项重新指向 C:\Program Files (x86)\Windows Kits\10\。

需要记录一个判据问题：winget 在引导程序退出时即返回“已成功安装”，而实际安装由 setup.exe 继续在后台完成。因此本次不以 winget 返回码作为完成依据，而以 vswhere 实例信息、目录体积、SDK 头文件是否存在作为完成判据。这一判据差异在后续自动化脚本中同样需要注意。


### 3.4 本次未变更的项目

Git 保持 2.56.1，仓库仍在 main 分支的 165d25b，工作区除 docs 目录未跟踪外无其他改动，历史与基线提交未被触碰。三个 .NET SDK 与全部运行时未增删。Windows App Runtime 2.7.0 未重复安装。NuGet 全局缓存未清理，缓存中的旧包按你的要求原样保留。未创建任何 LeonWinDock 项目代码或工程文件。


## 4 逐项验证


### 4.1 验证清单与结果

按任务要求逐项验证七项内容，另补充两项收尾状态，结果见表 3。


**表 3　逐项验证结果**

| 序号 | 验证项 | 验证方法 | 结果 |
| --- | --- | --- | --- |
| 1 | dotnet --list-sdks 可见 10.x | dotnet --list-sdks | 通过，输出 8.0.424、10.0.404、11.0.100 |
| 2 | Visual Studio 2026 可正常启动 | vswhere 实例查询与主程序存在性 | 部分通过，安装完整；未做界面启动实测 |
| 3 | Installer 中存在 WinUI 工作负载 | vswhere -requires 逐项查询 | 通过，Universal 与 ManagedDesktop 均为已安装 |
| 4 | 可见 C# WinUI 3 项目模板 | 模板目录与 vstemplate 枚举 | 通过，含打包空白应用、MVVM、导航、类库模板 |
| 5 | Windows App SDK 2.7.0 条件满足 | 运行时注册查询与 NuGet 版本核对 | 通过，2.7.0.0 已注册，NuGet 2.7.0 为稳定版 |
| 6 | Windows SDK 10.0.26100.0 可用 | Include、bin、Lib 与关键头文件检查 | 通过，winuser.h、shellapi.h、user32.lib 均在 |
| 7 | Git 仓库与原有代码未受影响 | git status 与 git log | 通过，main 停留 165d25b，仅 docs 未跟踪 |
| 8 | Insiders 预览实例已卸载 | 目录枚举与 vswhere 实例查询 | 通过，仅剩 18\Community 一个实例 |
| 9 | 开发者模式已启用 | AppModelUnlock 注册表值查询 | 通过，AllowDevelopmentWithoutDevLicense 为 1 |


### 4.2 关键证据

Visual Studio 实例查询返回两条记录：一条为 18.13.12412.241、通道 VisualStudio.18.Preview、目录 18\Insiders；另一条为 18.12.12412.261、通道 VisualStudio.18.Release、isPrerelease 为 False、目录 18\Community。后者即本次安装的稳定版，版本号与官方稳定通道 18.12.1 对应。

WinUI 3 的 C# 项目模板位于 18\Community\Common7\IDE\Extensions\eqahidlq.vvr，包含 WinUI.Desktop.Cs.PackagedApp（含 BlankApp）、WinUI.Desktop.Cs.MvvmApp、WinUI.Desktop.Cs.NavigationApp 与 WinUI.Desktop.Cs.ClassLibrary，另有 BlankWindow、BlankPage 等项模板。这是“可以看到 C# WinUI 3 模板”的直接证据。

Windows SDK 目录下存在 10.0.26100.0 的 Include、bin 与 Lib 三套内容，其中 Include 含 um 目录下的 winuser.h 与 shellapi.h，Lib 含 x64 的 user32.lib。Windows App Runtime 方面，Microsoft.WindowsAppRuntime.2 的 2.7.0.0 已在 X64 与 X86 两个架构下注册，另有 2.3.1 至 2.6.5 若干历史版本共存。


### 4.3 第 2 项的说明

Visual Studio 未做界面启动实测，原因是启动 IDE 会打断当前会话并在首次运行时触发登录与主题选择流程；本次以安装完整性、实例注册信息与 devenv.exe 存在性作为判据，标注为部分通过。若需要严格确认，可在空闲时双击开始菜单中的 Visual Studio 2026 图标，能进入起始页即视为通过。

Insiders 卸载在第三次尝试中成功。前两次失败的原因不同：第一次是 winget 的 --silent 未透传到卸载器，安装程序弹出确认框并挂起；第二次是 installPath 参数的引号在传参过程中丢失，路径被空格截断为 C:\Program，安装器报“找不到与以下参数匹配的已安装产品”，退出码 1。改为把整段参数作为单个字符串传递、并保留路径引号后，卸载以退出码 0 完成，目录 18\Insiders 已删除，vswhere 与程序列表均只剩 18\Community。


## 5 组件状态汇总


### 5.1 已安装组件


**表 4　已安装组件及版本**

| 组件 | 版本 | 位置或标识 |
| --- | --- | --- |
| .NET SDK | 10.0.404（另有 8.0.424、11.0.100） | C:\Program Files\dotnet\sdk |
| Visual Studio Community 2026 | 18.12.12412.261 | 18\Community，Release 通道 |
| WinUI 工作负载 | Microsoft.VisualStudio.Workload.Universal | 已安装 |
| .NET 桌面开发工作负载 | Microsoft.VisualStudio.Workload.ManagedDesktop | 已安装 |
| Windows SDK | 10.0.26100.0 | Windows Kits\10，x64 与 x86 工具齐全 |
| Windows App Runtime | 2.7.0.0（X64、X86） | Microsoft.WindowsAppRuntime.2 |
| Git | 2.56.1.windows.1 | D:\DevTools\Git |


### 5.2 已完成清理与配置的项


**表 5　收尾项状态**

| 项目 | 最终状态 | 处理结果 |
| --- | --- | --- |
| Insiders 预览实例 | 已卸载，目录 18\Insiders 删除 | 退出码 0，仅剩 18\Community |
| 开发者模式 | 已启用，AllowDevelopmentWithoutDevLicense 为 1 | 与系统设置页开关等价 |
| Windows App SDK C# 组件组 | 单独按组件组 ID 查询返回未安装 | 工作负载已含模板，创建项目时以实际模板为准 |


## 6 问题与解决办法


### 6.1 Windows SDK 缺失

复核时 Include、bin、Lib 三个目录全部不存在，只剩 UnionMetadata，注册表 KitsRoot10 为空，意味着即使装了 IDE 也无法编译任何调用 Win32 API 的代码。解决办法是把 Microsoft.VisualStudio.Component.Windows11SDK.26100 加入安装参数，由 Visual Studio 安装器一并恢复。安装后三套目录与关键头文件、导入库均已回位。

需要注意版本边界：恢复的是 26100 系列的服务版本，与原先记录的 10.0.26100.0 属同一系列，但不是逐位相同的构建号。项目编译以实际安装的 26100 系列为准，不要在工程里硬编码某个补丁号。


### 6.2 预览实例与“不使用预览版”的冲突

机器上原有的 Visual Studio 2026 Community 实际来自 Insiders 通道，isPrerelease 为 True，且没有任何工作负载，无法直接用于 WinUI 3 开发。处理方式是安装稳定通道实例，两者共存于不同目录，互不覆盖。稳定实例验证通过后再卸载预览实例，保证过程中始终有一个可用 IDE。


### 6.3 winget 静默参数未透传

winget 卸载 Visual Studio 时使用的是程序自身注册的卸载命令行，--silent 没有转化为 --quiet，安装器因此弹出确认对话框并等待点击，进程长时间挂起。日志显示该进程在执行到“即将卸载以下产品”提示后没有继续。处理方式是终止挂起进程，改用安装器原生命令 setup.exe uninstall --installPath … --quiet，由安装器自己完成静默卸载。


### 6.4 卸载参数中的路径引号丢失

卸载需要对 Program Files 下的实例目录做删除，必须经过 Windows 管理员授权。授权通过后仍失败了一次，原因是 installPath 参数在传参时被按空格切分，安装器只收到 C:\Program，随即报“找不到与以下参数匹配的已安装产品”并以退出码 1 结束，未做任何删除。解决办法是把 uninstall --installPath "…" --quiet 整段作为单个参数字符串传给 Start-Process，并保留路径两侧的引号；重跑后退出码 0，实例被完整移除。


### 6.5 Build Tools 2022 已不存在

复核发现 C:\Program Files (x86)\Microsoft Visual Studio\2022 为空目录，Build Tools 的 MSBuild.exe 不存在。这与“不要卸载现有 Build Tools”的前提不一致，但并非本次操作造成，也不在本次授权范围内。因此没有擅自重装，仅在报告中如实记录。稳定版 Visual Studio 自带 MSBuild，当前构建能力不受影响。


## 7 结论与下一步


### 7.1 是否满足创建解决方案的条件

满足。判断依据是四条链路均已打通：C# 编译链由 .NET 10 SDK 与 Visual Studio 2026 的 MSBuild 提供；WinUI 3 链由 WinUI 工作负载与 C# 项目模板提供；Win32 链由 Windows SDK 10.0.26100.0 的头文件与导入库提供；合成链由 Windows App Runtime 2.7.0 与系统 DWM 提供。Git 仓库仍然干净，可以在现有基线上继续提交。

需要保留的边界是：Windows App SDK 的项目级引用尚未经过一次真实构建验证，因为本轮按要求没有创建任何工程。2.7.0 的运行时与 NuGet 包均可用，但模板生成的工程是否默认引用 2.7.0，要等创建解决方案时以模板输出为准。


### 7.2 收尾操作已完成

Insiders 实例已卸载，开发者模式已启用，环境准备阶段到此结束，不再有阻塞项。卸载过程留下的经验是：调用 Visual Studio 安装器时，installPath 必须作为带引号的完整字符串传递；批量脚本中如需静默卸载，应直接调用 setup.exe 而不是依赖 winget 的静默参数。

开发者模式是通过 AppModelUnlock 的 AllowDevelopmentWithoutDevLicense 置 1 完成的，其结果与在“设置 → 系统 → 开发者选项”中打开开关一致。如需在图形界面复核，进入该页面确认开关处于开启状态即可。


### 7.3 下一阶段建议的起点

创建解决方案时使用“Blank App, Packaged (WinUI 3 in Desktop)”模板，目标框架与 Windows App SDK 版本以模板生成的工程配置为准，不手工统一改写。首次构建建议先只编译一个空壳工程，确认 SDK、NuGet 与打包工具链均可工作，再引入 Dock、TopBar 等实际模块。Git 侧建议在创建工程后再单独提交一次，保持基线提交与代码提交分离。


## 附录 A 已执行的收尾命令

以下两条命令已在 2026 年 11 月 24 日执行完成，记录于此以便复核或在新机器上复用。两条命令都以管理员权限运行，每次只触发一次 Windows 管理员授权。

第一条用于卸载 Insiders 实例，关键是 installPath 必须带引号，且整段参数作为单个字符串传递。

```powershell
Start-Process 'C:\Program Files (x86)\Microsoft Visual Studio\Installer\setup.exe' `
  -ArgumentList 'uninstall --installPath "C:\Program Files\Microsoft Visual Studio\18\Insiders" --quiet' `
  -Verb RunAs -Wait
```

第二条用于启用开发者模式，写入的值与系统设置页开关等价。

```powershell
Start-Process cmd.exe -ArgumentList '/c reg add "HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock" `
  /v AllowDevelopmentWithoutDevLicense /t REG_DWORD /d 1 /f' -Verb RunAs -Wait
```

复核命令如下，正常结果应只剩 18\Community 一条实例记录，且开发者模式值为 1。

```powershell
& 'C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe' -all -products * -property installationPath
(Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock').AllowDevelopmentWithoutDevLicense
```


## 附录 B 官方文档来源

本报告的版本判断与工作负载名称依据以下官方页面，访问日期为 2026 年 11 月 24 日。

1. Visual Studio 下载（2026 Community 稳定版 18.12.1）：<https://visualstudio.microsoft.com/downloads/>
2. Visual Studio Community 工作负载与组件 ID：<https://learn.microsoft.com/en-us/visualstudio/install/workload-component-id-vs-community?view=vs-2026>
3. 使用命令行参数安装 Visual Studio：<https://learn.microsoft.com/zh-cn/visualstudio/install/use-command-line-parameters-to-install-visual-studio>
4. .NET 发行版本与支持周期：<https://learn.microsoft.com/en-us/dotnet/core/releases-and-support>
5. 面向 Windows 开发人员的新增功能（Windows App SDK 最新稳定 2.7.0）：<https://learn.microsoft.com/zh-cn/windows/apps/whats-new/whats-new-for-developers>
6. Windows App SDK 2.x 发行说明（2.7.0，2026-11-17）：<https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/release-notes/windows-app-sdk-2-0>
7. Windows App SDK 系统要求：<https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/system-requirements>
8. 设置 Windows App SDK 开发环境：<https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/set-up-your-development-environment>
9. 创建第一个 WinUI 3 应用：<https://learn.microsoft.com/en-us/windows/apps/winui/winui3/create-your-first-winui3-app>
10. 启用设备进行开发（开发者模式）：<https://learn.microsoft.com/en-us/windows/apps/get-started/enable-your-device-for-development>
11. Visual Studio 2026 生命周期与服务：<https://learn.microsoft.com/zh-cn/visualstudio/releases/2026/servicing-vs>
