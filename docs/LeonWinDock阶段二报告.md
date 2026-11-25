# LeonWinDock 阶段二报告

**阶段主题**：Win32 窗口宿主与 Windows Composition 基础设施
**仓库**：`D:\MyProjects\LeonWinDock`
**分支 / 基线**：`main` / `165d25b`
**完成日期**：2026-11-24

---

## 一、本阶段实际实现的功能

1. **可复用的原生窗口宿主**（`LeonWinDock.Platform.Windows.Windowing`）
   - 窗口类注册 / 注销采用进程内引用计数，同名类只注册一次；
   - `NativeWindow` 封装 HWND 生命周期：创建、显示、隐藏、设置标题、设置位置尺寸、请求关闭、同步销毁；
   - `MessageLoop` 提供阻塞式 `GetMessage` / `TranslateMessage` / `DispatchMessage` 循环；
   - `NativeWindowHost` 组合三者，负责按序创建与释放，并在窗口关闭时结束消息循环。

2. **Windows Composition 基础设施**（`LeonWinDock.Platform.Windows.Composition`）
   - `CompositionHost`：初始化合成器、把根容器视觉树绑定到 HWND、解除绑定、按客户区尺寸同步、创建 ContainerVisual / SpriteVisual；
   - `CompositionVisualNode`：统一的尺寸、位置、透明度、纯色画刷操作，容器支持添加 / 移除 / 递归释放子节点；
   - `RgbaColor`、`CompositionInitializationException`、`ICompositionHost` 契约；
   - `DispatcherQueueScope`：保证合成线程先具备 `DispatcherQueue`；
   - `WindowsAppRuntimeBootstrap`：非打包进程显式引导 Windows App Runtime。

3. **Shell 最小验证入口**（`LeonWinDock.Shell/Program.cs`）
   - 创建 960×600 原生窗口，标题为「LeonWinDock 阶段二技术验证窗口」；
   - 绑定合成视觉树，绘制 360×180、位置 (64, 64)、半透明蓝色矩形；
   - 关闭窗口后依序释放窗口、合成资源与窗口类。

4. **桌面集成测试**
   - 新增 `tests/LeonWinDock.Platform.Windows.IntegrationTests`（x64、xunit、独立 STA 线程执行、20 秒超时、按桌面会话可用性跳过）；
   - 覆盖窗口宿主创建/关闭、重复销毁、跨线程拒绝、视觉树增删、重复绑定幂等、无效句柄失败后复用、零句柄拒绝。

本阶段**未实现**：Dock 实际动画、TopBar、任务栏隐藏、托盘接管、注册表与开机启动修改。

---

## 二、新增与修改的文件

### 新增

| 文件 | 说明 |
| --- | --- |
| `src/LeonWinDock.Platform.Windows/Interop/Win32Constants.cs` | Win32 常量、窗口样式、结构体、窗口过程委托 |
| `src/LeonWinDock.Platform.Windows/Interop/NativeMethods.Window.cs` | user32 / kernel32 / dwmapi P/Invoke（窗口、消息、类注册、DWM） |
| `src/LeonWinDock.Platform.Windows/Windowing/WindowOptions.cs` | 窗口创建参数与校验 |
| `src/LeonWinDock.Platform.Windows/Windowing/WindowClassRegistration.cs` | 窗口类引用计数注册 / 注销 |
| `src/LeonWinDock.Platform.Windows/Windowing/NativeWindow.cs` | HWND 生命周期、消息处理、线程约束 |
| `src/LeonWinDock.Platform.Windows/Windowing/MessageLoop.cs` | Win32 消息循环 |
| `src/LeonWinDock.Platform.Windows/Windowing/NativeWindowHost.cs` | 窗口宿主装配与消息循环生命周期 |
| `src/LeonWinDock.Platform.Windows/Composition/CompositionHost.cs` | 合成器、绑定目标、视觉树根、资源释放 |
| `src/LeonWinDock.Platform.Windows/Composition/CompositionVisualNode.cs` | 视觉对象封装 |
| `src/LeonWinDock.Platform.Windows/Composition/DispatcherQueueScope.cs` | 线程 DispatcherQueue 保障 |
| `src/LeonWinDock.Platform.Windows/Composition/RgbaColor.cs` | 平台无关 RGBA 颜色 |
| `src/LeonWinDock.Platform.Windows/Composition/CompositionInitializationException.cs` | 初始化失败专用异常 |
| `src/LeonWinDock.Platform.Windows/WindowsAppRuntimeBootstrap.cs` | Windows App Runtime 2.7 引导 |
| `tests/LeonWinDock.Platform.Windows.IntegrationTests/*` | 集成测试项目与三份测试源码 |

### 修改

| 文件 | 变更 |
| --- | --- |
| `src/LeonWinDock.Platform.Windows/LeonWinDock.Platform.Windows.csproj` | 新增 `Microsoft.WindowsAppSDK` 包引用 |
| `src/LeonWinDock.Platform.Windows/Composition/ICompositionHost.cs` | 更新接口注释为已实现状态 |
| `src/LeonWinDock.Shell/Program.cs` | 由空入口改为阶段二验证入口（保留原文件路径，非破坏性替换占位实现） |
| `LeonWinDock.sln` | 新增集成测试项目与 x64 配置映射 |

原有 `docs/` 内既有文档、`AGENTS.md`、`Directory.Build.props`、`Directory.Packages.props`、`global.json`、`resources/` 未改动。

---

## 三、Win32 窗口宿主设计

### 结构分层

```
WindowOptions          参数与校验
WindowClassRegistration 进程内窗口类注册表（引用计数 + 静态 WNDPROC 指针）
NativeWindow           单个 HWND 的生命周期与消息处理
MessageLoop            阻塞消息循环
NativeWindowHost       组装 + 释放顺序 + 消息循环退出
```

### 关键设计

- **窗口类**：同名类在进程内只注册一次；注册时保存 `WNDCLASSEX`、模块句柄与原子；最后一个使用者释放时才 `UnregisterClass`。`HbrBackground` 使用 `COLOR_WINDOW` 系统画刷，不申请额外 GDI 资源。
- **实例关联**：`CreateWindowEx` 的 `lpParam` 传入 `GCHandle`，窗口过程在 `WM_NCCREATE` 时把它写入 `GWLP_USERDATA`；`WM_NCDESTROY` 时释放 `GCHandle`。不使用静态字典保存 HWND，避免句柄泄漏与静态引用。
- **消息处理**：`WM_CLOSE` 转为 `DestroyWindow`；`WM_DESTROY` 清空句柄并触发 `Closed`，由宿主 `PostQuitMessage`；其余交给 `DefWindowProc`。
- **线程约束**：窗口创建线程即拥有线程，所有窗口操作在错误线程调用时抛 `InvalidOperationException`；只有 `RequestClose` 允许跨线程（内部 `PostMessage(WM_CLOSE)`）。
- **关闭与退出**：`Dispose` 顺序为窗口 → 窗口类；`RunMessageLoop` 在 `WM_QUIT` 返回后不再重复投递退出消息。

---

## 四、Composition 初始化与视觉树设计

### 方案选择与验证过程（重要）

最初按 `Windows.UI.Composition`（系统 WinRT）+ 手工 `ICompositorDesktopInterop` 绑定 HWND 实现。实际运行时报：

> `The caller must initialize DispatcherQueue on this thread before this operation.`

实测结论（均为本机实跑，不是推测）：

1. 在 Win32 线程上创建 `Microsoft.UI.Dispatching.DispatcherQueueController` 后：
   - `Microsoft.UI.Composition.Compositor` 创建成功；
   - `Windows.UI.Composition.Compositor` 仍失败（它依赖 UWP `CoreDispatcher` / `Windows.System.DispatcherQueue`，桌面线程无法创建）。
2. 非打包进程若不引导 Windows App Runtime，`Microsoft.UI.Dispatching.DispatcherQueue` 激活直接返回 `REGDB_E_CLASSNOTREG (0x80040154)`。
3. Windows App SDK 2.7 的 `Microsoft.UI.Content` 提供 `ContentIsland.Create(Visual)` 与 `DesktopAttachedSiteBridge.CreateFromWindowId(DispatcherQueue, WindowId)`，这是官方把 Composition 视觉树挂到既有 HWND 的路径；`Microsoft.UI.Composition` 本身不含桌面窗口目标类型。

因此最终实现为：**Microsoft.UI.Composition（视觉树与画刷）+ ContentIsland + DesktopAttachedSiteBridge（HWND 绑定）**，并显式引导 Windows App Runtime 2.7。

### 初始化流程（`CompositionHost.Attach`）

1. 校验句柄非 0、线程一致性、未重复绑定其他窗口；
2. `WindowsAppRuntimeBootstrap.EnsureInitialized()`（进程级幂等）；
3. `DispatcherQueueScope.Ensure()`（线程已有队列则复用，否则 `CreateOnCurrentThread`）；
4. `new Compositor()` → 创建根 `ContainerVisual`；
5. `ContentIsland.Create(根视觉)`；
6. `Win32Interop.GetWindowIdFromWindow(hwnd)` → `DesktopAttachedSiteBridge.CreateFromWindowId(queue, windowId)` → `Connect(island)`；
7. 记录合成器、Island、Bridge、根节点、窗口句柄与拥有线程。

任一步失败都在本地清理（根节点 → Bridge → Island → Compositor）后包装为 `CompositionInitializationException`，不留下无法关闭的窗口或长期资源。

### 视觉树能力

- `CreateContainerVisual` / `CreateSpriteVisual(RgbaColor)`；
- 节点支持 `SetBounds`（尺寸 + 偏移）、`SetOpacity`、`SetColor`（SpriteVisual 画刷）、`AddChild`（`InsertAtTop`）、`RemoveChild`、递归 `Dispose`；
- `Resize(width, height)` 同步设置根节点尺寸与 Island 请求尺寸。

### 资源释放顺序

`CompositionHost.Detach/Dispose`：根视觉 → Bridge → Island → Compositor →（Dispose 时）DispatcherQueueScope。

顺序经过实测修正：先释放 Island 再释放根容器会使其 `Children` 访问失败；当前顺序已在失败路径与正常路径统一。

---

## 五、线程模型与资源释放策略

- **单线程模型**：窗口创建、消息处理、合成对象创建与更新全部在同一个线程（Shell 使用 `[STAThread]` 主线程；测试使用独立 STA 线程）。
- **不引入额外线程**：没有后台轮询、没有 `DispatcherTimer` 动画循环；消息循环阻塞等待，无空转。
- **跨线程保护**：`NativeWindow` / `CompositionHost` / `CompositionVisualNode` 均校验拥有线程；唯一允许跨线程的是 `RequestClose`（异步投递 `WM_CLOSE`）。
- **失败清理**：窗口创建失败释放 `GCHandle` 与窗口类引用；合成初始化失败逐级释放本地对象；重复 `Attach` 同窗口为幂等，异窗口抛异常并要求先 `Detach`。
- **可重复释放**：`Dispose` / `Detach` / `Destroy` 均可重复调用且不抛异常；`DispatcherQueueScope` 在进程退出时异步关闭队列，不阻塞退出路径。

---

## 六、新增 NuGet 依赖及理由

| 包 | 版本 | 使用项目 | 理由 |
| --- | --- | --- | --- |
| `Microsoft.WindowsAppSDK` | 2.7.0（集中版本，稳定版） | `LeonWinDock.Platform.Windows`（`Settings` 原有） | 提供 `Microsoft.UI.Composition`、`Microsoft.UI.Dispatching`、`Microsoft.UI.Content` 与 Windows App Runtime 引导；这是把 Composition 视觉树绑定到 HWND 的官方受支持路径 |

其余依赖不变（`Microsoft.Windows.SDK.BuildTools` 10.0.26100.9457、`Microsoft.NET.Test.Sdk`、`xunit`、`xunit.runner.visualstudio`）。未引入任何第三方窗口管理或动画框架。

**运行时前提**：目标机器需安装 Windows App Runtime 2.7（本机已安装 `Microsoft.WindowsAppRuntime.2` 2.7.0.0）。非打包进程由 `WindowsAppRuntimeBootstrap` 自动引导，缺失时抛出带 HRESULT 的明确错误。

---

## 七、构建、测试与实际运行结果

### 构建

```
dotnet restore  → All projects are up-to-date for restore.
dotnet build -c Debug → Build succeeded. 0 Warning(s), 0 Error(s)
```

### 测试

```
LeonWinDock.Core.Tests                     Passed 1 / Failed 0
LeonWinDock.Platform.Windows.Tests         Passed 1 / Failed 0
LeonWinDock.Platform.Windows.IntegrationTests Passed 7 / Failed 0
合计 9 个测试全部通过
```

集成测试覆盖：窗口创建/显示/关闭并退出消息循环、`Destroy` 幂等、跨线程 `SetTitle`/`Show` 拒绝、视觉树添加/移除、重复绑定幂等、无效句柄失败后可重新绑定、零句柄拒绝。

### 实际运行验证（桌面会话内实跑）

- 启动 `LeonWinDock.Shell.exe`：
  - 进程存活、响应正常；
  - `MainWindowTitle` = `LeonWinDock 阶段二技术验证窗口`；
  - `IsWindowVisible = true`，窗口矩形 `(120,120)-(1080,720)`，客户区随 DPI 为 944×561；
  - `PrintWindow(PW_RENDERFULLCONTENT)` 抓取窗口位图成功，确认标题栏文字与蓝色矩形（位置、尺寸、颜色正确）真实渲染；
- 投递 `WM_CLOSE`：窗口销毁（`IsWindow = false`），进程退出，**退出码 0**。

**环境限制说明**：本机桌面级截屏（`cu.screenshot`）只返回壁纸与任务栏层，未包含任何应用窗口，因此窗口内容改用 `PrintWindow` 直接从 HWND 抓取并逐像素确认；这不影响窗口真实存在于桌面（`IsWindowVisible`、窗口矩形、DWM `cloaked=0`、窗口站 `WinSta0`、会话 1 均已核对）。

---

## 八、未解决问题与风险

1. **桌面截屏环境限制**：截图工具无法捕获应用窗口层（系统级问题，与项目代码无关）；后续 UI 验收建议统一使用 `PrintWindow` 或应用内截图。
2. **Windows App Runtime 依赖**：`Microsoft.UI.Composition` 与 `DispatcherQueue` 依赖 Windows App Runtime 2.7；若目标机器未安装，Shell 会以明确异常退出。发布策略需在阶段三决定（引导安装或使用 self-contained 部署）。
3. **`DesktopAttachedSiteBridge` 的适用窗口类型**：当前为普通顶层窗口验证通过；后续无边框、点击穿透、置顶 Dock 窗口需要额外样式（`WS_EX_NOREDIRECTIONBITMAP`、`WS_EX_TOOLWINDOW` 等）再验证。
4. **`IsSupported` 判定偏弱**：目前只检查 DWM 合成是否启用，未检查 `DesktopAttachedSiteBridge`/`ContentIsland` 的运行时可用性；建议后续补 `DesktopSiteBridge.IsSupported()` 组合判断。
5. **跨线程 `Dispose`**：窗口跨线程释放只投递 `WM_CLOSE` 异步关闭，调用方无法同步等待完成；后续可提供明确的关闭完成回调。
6. **测试在非交互会话静默跳过**：`DesktopSessionAvailable` 为假时测试直接返回（计为通过），CI 上会掩盖未执行；后续可改为 `Skip` 标记。
7. **MSIX 打包目标缺失**（阶段一遗留）：`dotnet msbuild -t:Package` 与 VS MSBuild 均报 `MSB4057`；本阶段未处理。

---

## 九、下一阶段建议

1. 在 `LeonWinDock.Dock` 中基于 `NativeWindowHost` + `CompositionHost` 建立无边框、始终置顶、不抢焦点的 Dock 窗口，先做静态图标布局。
2. 用 Composition 原生动画（`ScalarKeyFrameAnimation` / `Vector3KeyFrameAnimation`，由合成器驱动）实现悬停放大，避免 `DispatcherTimer` 逐帧改位置。
3. 为 Dock/TopBar 窗口补充 DPI 变更、多显示器、显示器热插拔处理与窗口重新定位。
4. 补齐 `window.Close` 的同步完成语义与关闭原因枚举，供 Shell 生命周期统一管理。
5. 在阶段三开始前确认发布形态（依赖 Windows App Runtime vs self-contained），避免运行环境差异。

---

## 十、Git 状态与文件保护检查

```
分支：main（HEAD 165d25b）
git diff --stat：无 tracked 修改
git status --short：
?? Directory.Build.props   ?? Directory.Packages.props   ?? LeonWinDock.sln
?? docs/                   ?? global.json                 ?? resources/
?? src/                    ?? tests/
```

- 未执行 `git add`、`git commit`、`git reset`、`git clean`；
- `docs/` 内既有 4 份文档未被修改或删除，本报告为新增文件；
- `AGENTS.md`、`global.json`、`Directory.Build.props`、`Directory.Packages.props` 内容未改动；
- 本阶段新增与修改均落在 `src/`、`tests/`（原本即为未跟踪目录）与 `LeonWinDock.sln`。

**结论**：阶段二基础设施已完成并通过构建、单元测试、桌面集成测试与实际运行验证；未触碰任务栏、注册表、开机启动、系统文件，未提权、未提交 Git。

---

## 十一、后续修正：Visual Studio 解决方案配置映射（2026-11-24）

**现象**：用 VS 打开 `LeonWinDock.sln` 提示「当前解决方案包含未映射的项目配置」，`VSProjectConfig_v2nd1bt.txt` 指出 `LeonWinDock.sln` 为某些项目声明了项目内不存在的配置。

**根因**：
1. sln 存在 `Debug|Any CPU`、`Debug|x86`、`Debug|x64` 三种解决方案配置；
2. `Core / Platform.Windows / Dock / TopBar / Controls / Themes / Core.Tests` 仅支持 `Any CPU`，却被映射到 `Debug|x64` / `Release|x64`；
3. `Settings`（`x86;x64;ARM64`）的部分配置被映射到不存在的 `Any CPU`；`Shell`、`Platform.Windows.Tests` 的 x86 配置也被映射到不存在的 `Any CPU`。

**修正**：按各项目真实支持的平台重建整段 `ProjectConfigurationPlatforms` 映射（共 11 个项目 × 6 个解决方案配置 × ActiveCfg/Build.0 = 132 条），规则为：

- 仅 AnyCPU 的项目：solution 三种平台均映射到 `Any CPU`；
- `x64` 项目：`x64` → `x64`；`Any CPU` / `x86` → `x64`；
- `Settings`：`x64` → `x64`，`x86` → `x86`，`Any CPU` → `x64`。

映射校验：132 条全部指向项目真实存在的配置，0 条非法。

**顺带修复**：`src/LeonWinDock.Settings/LeonWinDock.Settings.csproj` 中 Release 配置原为 `PublishTrimmed=true` 但未采用 self-contained 发布，导致 Release 构建报 `NETSDK1102`。已统一改为 `PublishTrimmed=false`（WinUI 3 裁剪需 self-contained 前提，本阶段不需要）。

**修正后验证**：
- `dotnet build -c Debug`：0 警告 0 错误；
- `dotnet build -c Release`：0 警告 0 错误；
- `dotnet build -c Debug -p:Platform=x64`：0 警告 0 错误；
- 测试仍为 9/9 通过。

**使用提示**：修正后需关闭并重新打开解决方案（或右键解决方案 → 配置管理器确认）才会刷新 VS 缓存；如仍提示，可关闭 VS 后删除可再生的 `.vs` 缓存目录再打开。
