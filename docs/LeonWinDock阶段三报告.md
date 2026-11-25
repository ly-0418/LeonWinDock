# LeonWinDock 阶段三报告：Dock 基础窗口与交互原型

- 日期：2026-11-25
- 仓库：`D:\MyProjects\LeonWinDock`
- 分支与基线：`main`，基线提交 `165d25b`（本阶段未提交任何内容）
- 技术路线：C# + Win32 + Windows Composition（Windows App SDK），未改动
- 验证环境：Windows 11（10.0.26300），主显示器 2560×1600，工作区 2560×1540，缩放 125%，32 逻辑核

## 1. 本阶段实现目标

用阶段二已验证的 `NativeWindowHost` 与 `CompositionHost`，做出第一个可显示、可交互的 Dock 原型：

1. 在主显示器底部中央显示 Dock 面板。
2. 展示一组临时图标占位项。
3. 实现鼠标悬停放大与基础点击反馈。
4. 保证窗口生命周期与资源释放可靠。
5. 为后续应用图标、启动、预览建立清晰结构。

本阶段只做 Dock，没有开始 TopBar，没有隐藏或修改任务栏，没有实现应用启动、窗口预览、托盘接管、系统功能与设置中心通信。

## 2. 结论概览

| 项目 | 状态 | 依据 |
| --- | --- | --- |
| Dock 窗口创建、定位、DPI 换算 | 真实验证 | 实测窗口矩形 (892,1425)–(1667,1525)，即 775×100 px = 620×80 DIP × 1.25 |
| 面板与图标渲染 | 真实验证 | 真实屏幕截图；底板高度实测 58 px（理论 60 px，边缘抗锯齿） |
| 悬停放大、恢复、切换 | 真实验证 | 注入鼠标 + 截图像素对比 + 日志；实体鼠标日志 |
| 快速扫过不留错误状态 | 真实验证 | 8 个图标间隔 30 ms 扫过，结束后面板像素与空闲态一致 |
| 点击命中与事件传递 | 真实验证 | 点击图标 5 → `ItemInvoked(5)` → Shell 收到 |
| 关闭后进程退出 | 真实验证 | 右键关闭后 5 秒内退出，退出码 0，无残留进程 |
| 原生任务栏不受影响 | 真实验证 | `StuckRects3` 与基线逐字节相同；任务栏截图完整；explorer 正常 |
| 空闲 CPU / GPU | 真实验证（一次干净样本） | 空闲 5 s：CPU 累计 0 ms，GPU 引擎占用合计 0% |
| 动画帧时间、FPS、是否掉帧 | **未测量** | 没有逐帧采集工具；截图无法反映流畅度 |
| Release 配置实跑 | **未验证** | Release 只做了构建；实跑使用的是 Debug 构建 |
| 其他缩放比例、多显示器 | **未验证** | 只在 125% 单显示器上运行 |
| 背景模糊、亚克力材质 | 未实现 | 本阶段只使用半透明纯色，按计划不引入 |

## 3. 实际新增和修改的文件

### 3.1 Dock 模块（新增，`src/LeonWinDock.Dock/`）

| 文件 | 职责 |
| --- | --- |
| `DockItem.cs`、`DockItemCatalog.cs`、`DockItemInvokedEventArgs.cs` | Dock 项目模型、占位项目目录、点击事件参数 |
| `DockOptions.cs` | 面板尺寸、主题、动画时长等配置（`DockOptions`、`DockTheme`、`DockAnimationTiming`） |
| `DockLayout.cs` | 布局计算与命中测试（`DockLayout`、`DockLayoutOptions`、`DockRect`） |
| `DockPlacement.cs` | 工作区定位与 DPI 换算（`DockPlacement`、`DipScale`、`DockWorkArea`、`DockWindowPlacement`） |
| `DockInteractionState.cs` | 交互状态机（悬停、按下、拖出、右键） |
| `DockVisualTree.cs` | Composition 视觉树创建与缩放目标 |
| `DockInteractionController.cs` | 把输入换算为命中结果并驱动状态机与动画 |
| `DockWindow.cs` | HWND 窗口生命周期 |
| `DockModule.cs` | 模块协调，实现 `IModule` |
| `DockDiagnostics.cs` | 运行状态快照 |
| `LeonWinDock.Dock.csproj` | 引用 Core 与 Platform.Windows |

### 3.2 Platform.Windows（扩展，`src/LeonWinDock.Platform.Windows/`）

| 文件 | 变更 |
| --- | --- |
| `Interop/Win32Constants.cs`、`Interop/NativeMethods.Display.cs` | 新增显示器、DPI、光标位置等 P/Invoke 与常量 |
| `Windowing/WindowOptions.cs`、`Windowing/NativeWindow.cs`、`Windowing/WindowMouseMessage.cs` | 窗口样式选项、鼠标离开跟踪、光标位置、消息解码 |
| `Display/DpiAwareness.cs`、`Display/DisplayMetrics.cs` | Per-Monitor V2 声明、主显示器工作区与 DPI |
| `Composition/CompositionVisualNode.cs` | 边界、缩放、缩放动画 |
| `Composition/CompositionHost.cs` | 圆角矩形创建等；**新增 `PointerInput` 事件**（见 7.2） |
| `Composition/IslandPointerEventArgs.cs` | **新增**：指针事件参数与种类 |
| `Windowing/WindowClassRegistration.cs` | **缺陷修正**：注销被拒绝时保留登记项（见 8.2） |

### 3.3 Shell 与解决方案

- `src/LeonWinDock.Shell/Program.cs`：装配 Dock 模块，支持 `--log-file`，原型阶段右键面板即退出。
- `LeonWinDock.sln`：新增 `LeonWinDock.Dock.Tests` 项目条目。

### 3.4 测试

- **新增** `tests/LeonWinDock.Dock.Tests/`：`DockLayoutTests.cs`、`DockHitTestTests.cs`、`DockPlacementTests.cs`、`DockInteractionStateTests.cs` 及项目文件。
- **新增** `tests/LeonWinDock.Platform.Windows.IntegrationTests/DockIntegrationTests.cs`。
- **修改** 该集成测试项目文件：增加对 `LeonWinDock.Dock` 的项目引用。

### 3.5 本轮会话修改的既有文件

上一轮同任务会话中断前已写入 Dock 主体与 Platform.Windows 扩展。本轮在其基础上做了以下修改，未重写既有实现：

- `CompositionHost.cs`：新增 `PointerInput` 事件；修正 `Cleanup` 中一行格式问题。
- `DockInteractionController.cs`：新增 `HandlePointerInput`，接入岛的指针事件。
- `DockModule.cs`：订阅与退订指针事件；`StartAsync` 改为启动成功后才标记已启动。
- `DockInteractionState.cs`：按住拖到另一项时，同步发布新悬停项的目标缩放。
- `WindowClassRegistration.cs`：修正同进程二次创建失败。

## 4. Dock 窗口创建与定位

- 窗口类型：`WS_POPUP`，扩展样式 `TopMost | ToolWindow | NoActivate | NoRedirectionBitmap`。窗口自身不绘制背景，画面全部来自 Composition，面板之外为透明。
- 定位：读取主显示器**工作区**（不含任务栏），面板水平居中，底边距工作区底边 12 DIP。
- DPI：创建任何窗口前声明 Per-Monitor V2。日志确认感知级别为 PerMonitor。
- 实测：`x = (2560 − 775) / 2 = 892`，`y = 1540 − 15 − 100 = 1425`，与实测矩形完全一致。
- 单位约定：Composition 坐标全程使用 DIP（桥接层按窗口 DPI 自动光栅化），只在窗口定位和物理像素换算两处使用像素。
- 本阶段只处理主显示器，没有多显示器管理。

## 5. Composition 视觉树

```
根容器（岛根，620×80 DIP）
└─ 面板：圆角矩形，620×80，圆角 26 DIP，颜色 (246,246,248,184)
   ├─ 项目 0：容器视觉（缩放中心为底边中点）
   │   ├─ 底板：圆角矩形，48×48，项目色
   │   └─ 符号：圆或圆角方形，白色
   ├─ 项目 1 …
   └─ 项目 7
```

- 8 个占位项用不同颜色区分，符号为圆形与圆角方形交替，全部由代码生成，没有复制任何第三方素材。
- 缩放动画作用于**项目容器**，缩放中心是底边中点，所以放大时向上生长，底边保持在面板内。
- 动画：`Vector3KeyFrameAnimation` 作用于 `Scale`，三次贝塞尔缓动 (0.2, 0.9)–(0.3, 1)。进入 220 ms，离开 180 ms，按下 90 ms，抬起 160 ms。动画由合成器执行，UI 线程只在目标变化时提交一次。
- 没有使用 `DispatcherTimer` 或任何逐帧计算。

## 6. Dock 布局与命中测试

- 布局：整行水平居中，图标底边对齐到面板底部内边距。默认 8 × 48 DIP + 7 × 16 DIP 间距 = 496，左右各留 62。
- 宽度不足时按比例收缩图标，高度不足时由高度限制图标尺寸，放不下则抛出异常。
- 命中：每个项目的命中格从自身左边界外扩半个间距到右边界外扩半个间距，相邻格子无缝衔接。纵向覆盖到面板底边，上方留 12 DIP 悬停余量。因此图标间隙与下方内边距都不会丢失悬停。
- 默认布局下图标 i 的屏幕中心 X = 892 + (86 + 64i) × 1.25，即 999、1080、1160、1240、1319、1399、1480、1560 px，Y = 1480 px。

## 7. 鼠标交互与动画

### 7.1 状态机

`DockInteractionState` 保存悬停项、按下项和拖动标志，并向外发布“某项目是否悬停、目标缩放”的变化。控制器只在目标变化时启动动画，目标不变时不打断进行中的动画，因此快速移动时动画可以被取消、反向或重新触发。

### 7.2 本轮发现并修复的输入缺陷（重要）

**现象**：用 `PostMessage` 投递鼠标消息时悬停正常，但真实鼠标移到图标上没有任何反应。

**排查过程与结论**（均由探针程序实测）：

1. 注入的鼠标移动能到达普通窗口，也能到达与 Dock 相同样式的窗口，且与屏幕位置无关。
2. 带有 `DesktopAttachedSiteBridge` 的窗口收不到：`bridge.Connect` 之后，顶层窗口的窗口过程地址已被替换；再装一层外层子类也收不到任何鼠标消息。
3. 真实输入进入的是**岛的指针源**：`InputPointerSource.GetForIsland` 能稳定收到 `PointerEntered`、`PointerMoved`、`PointerExited`、`PointerPressed`、`PointerReleased`，坐标是相对岛的 DIP。
4. 官方的 `ProcessesPointerInput` 开关在本机不可用：连接前设置直接快速失败（0xC0000409），连接后设置抛 COM 异常。
5. 排除的方向：不是鼠标转指针消息模式（`IsMouseInPointerEnabled = False`）。

**结论**：桥接层接管了窗口的指针输入，窗口消息过程只能收到投递的消息。这是当前架构下的固有行为，不是代码错误触发的偶发问题。

**修复**：

- `CompositionHost` 新增 `PointerInput` 事件，转发岛的指针输入，坐标为 DIP，附带按键状态。纯新增，原有成员不变。
- `DockInteractionController` 新增 `HandlePointerInput`，与原有窗口消息路径共用同一个状态机。
- 右键在抬起时触发上下文菜单（抬起事件不携带是哪个键，因此在按下时记录）。

### 7.3 动画正确性说明

- “动画中途重定向连续无跳变”是上一轮在**独立探针窗口**上采样的结果（158→154→151 px），不是在 Dock 本体上采样的。
- Dock 本体只验证了**终态**：悬停项放大、其余项恢复、离开后全部恢复。中间过渡是否平滑属于**未测量**。

## 8. 资源释放与窗口生命周期

### 8.1 释放顺序

窗口关闭（本模块发起或外部投递 `WM_CLOSE`）后，在拥有线程上依次：

1. 退订指针事件，释放交互控制器并复位状态。
2. 释放视觉树。
3. 释放合成宿主（桥接、岛、合成器）。
4. 释放窗口宿主。

`StopAsync` 可重复调用。启动失败时按相同顺序释放已创建的资源。

### 8.2 本轮发现并修复的缺陷：同进程二次创建失败

集成测试“同进程先后创建、关闭两次 Dock”第一次运行即失败：`注册窗口类失败：LeonWinDock.NativeWindow`。

原因：关闭流程在 `WM_DESTROY` 处理过程中释放窗口类，此时窗口尚未完成销毁，系统拒绝注销；但原实现忽略了返回值并直接移除登记项，下一次注册因“类已存在”而失败。

修正（`WindowClassRegistration.cs`，4 行）：注销成功才移除登记项；被拒绝时保留登记项，下次直接复用仍然存在的窗口类。注销成功时行为与原来完全一致。

修正后该测试通过，窗口句柄在两轮中均不同且关闭后均失效。

### 8.3 其他生命周期修正

- `StartAsync` 改为启动成功后才标记已启动。启动失败后模块不会被误判为已启动或已停止，由集成测试覆盖。
- 实机验证：右键关闭后 5 秒内退出，退出码 0，日志记录“Dock 窗口已关闭，资源已释放”。

## 9. 构建结果

| 命令 | 结果 |
| --- | --- |
| `dotnet restore LeonWinDock.sln` | 成功 |
| `dotnet build LeonWinDock.sln -c Debug` | 成功，0 警告 0 错误 |
| `dotnet build LeonWinDock.sln -c Release` | 成功，0 警告 0 错误 |

NuGet 包版本与 .NET SDK 均未改动，没有新增第三方包。

## 10. 测试结果

`dotnet test LeonWinDock.sln -c Debug`：**Passed 53，Failed 0，Skipped 0**。

| 测试项目 | 数量 | 类型 |
| --- | --- | --- |
| `LeonWinDock.Core.Tests` | 1 | 单元测试（既有） |
| `LeonWinDock.Platform.Windows.Tests` | 1 | 单元测试（既有） |
| `LeonWinDock.Dock.Tests` | 40 | 单元测试（本阶段新增，不依赖桌面） |
| `LeonWinDock.Platform.Windows.IntegrationTests` | 11 | 桌面集成测试（既有 7 + 本阶段新增 4） |

- 实际执行的桌面集成测试：**11 个**，因桌面会话不可用而跳过的：**0 个**。当前机器处于可交互桌面会话，测试实际执行而不是跳过。
- 新增的 4 个 Dock 集成测试：窗口与合成的创建、显示、隐藏、销毁与释放；同进程重复创建；启动失败后模块未被标记为已启动；合成宿主接受每个布局项对应的视觉节点。
- 40 个单元测试覆盖：默认布局、不同面板宽度与项目数量、宽度不足收缩、高度不足限制、放不下抛出异常；每个项目中心与边界命中、间隙归属、悬停余量、区域外不命中、收缩后的布局；125% / 100% / 150% / 200% 缩放下的定位、带偏移的工作区、放不下抛出异常；状态机的悬停、切换、点击、拖出、复位、右键。
- 没有删除断言或缩小既有测试范围。

测试过程中修正的三处问题：

1. 同进程二次创建失败（真实缺陷，见 8.2）。
2. 状态机在按住拖到另一项时未发布新悬停项的目标缩放，导致状态与画面不一致（已修正，并补充断言）。
3. 定位测试中 100% 缩放的期望值是笔误（1540 − 12 − 80 应为 1448），属测试自身的错误，实现无误。

## 11. 真实桌面运行验证

运行方式：启动 `LeonWinDock.Shell.exe --log-file <日志>`，用 `SendInput` 注入真实鼠标输入，同时截取真实屏幕并读取日志。共完整运行 3 次，另有若干次调试运行。

| 检查项 | 结果 | 证据 |
| --- | --- | --- |
| 出现在屏幕底部中央 | 通过 | 窗口矩形 (892,1425)–(1667,1525) |
| 面板与图标正常显示 | 通过 | 截图：浅色半透明圆角面板、8 个彩色图标，可透出背后内容 |
| 悬停放大 | 通过 | 图标 0 顶带像素由面板色变为图标色 (255,95,86)；日志“项目 0 悬停，目标缩放 1.3” |
| 切换到其他图标 | 通过 | 图标 0 恢复面板色，图标 3 变为 (40,175,200) |
| 移出后恢复 | 通过 | 两处像素均回到面板色；日志“恢复，目标缩放 1” |
| 快速扫过（间隔 30 ms） | 通过 | 8 个图标依次悬停/恢复，无残留 |
| 扫过并停在图标 6 | 通过 | 仅图标 6 处于放大态 (175,82,222)，其余正常 |
| 点击命中 | 通过 | 点击图标 5：按下缩放 1.17 → 抬起 → “被点击” → Shell 事件 |
| 右键面板空白 | 通过 | “请求右键菜单” → 关闭 → 退出码 0 |
| 关闭后进程退出 | 通过 | 5 秒内退出，无残留 `LeonWinDock.Shell` 进程 |
| 任务栏不受影响 | 通过 | `StuckRects3` 设置与基线逐字节相同；`TaskbarSi` 仍为空；任务栏截图完整 |

需要说明的两点：

- 第 1 次运行全程无干扰，上表每一项都有干净数据。
- 第 2、3 次运行期间有**实体鼠标**同时在 Dock 上移动（日志中出现非脚本产生的连续悬停/恢复，例如图标 4→3→2→1→0 再返回）。这从侧面说明实体鼠标的悬停同样生效，但第 2 次的“悬停图标 0”截图步骤被随即打断，该次这一项不能作为证据。

## 12. CPU、GPU 与动画流畅度

| 场景 | CPU | GPU | 说明 |
| --- | --- | --- | --- |
| 静止空闲 5 s | 累计 0 ms（单核 0%） | 引擎占用合计 0% | 第 1 次运行，无鼠标干扰，期间无日志输出 |
| 实体鼠标在 Dock 上来回移动 5 s | 累计 891 ms（单核 15.4%） | 1.25% | 第 2 次运行，悬停动画持续触发 |
| 实体鼠标在 Dock 上来回移动 8 s | 累计 297 ms（单核 3.2%） | 0.27% | 第 3 次运行 |
| 脚本交互 4.7 s（含截图） | 累计 312 ms（单核 6.6%） | 未单独采样 | 第 1 次运行 |

- 进程数据：工作集约 90–102 MB，私有内存约 67–71 MB，线程 31–33。
- GPU 数据来自“GPU Engine”性能计数器中该进程各引擎利用率之和，是 1 秒采样的平均值，不是精确的帧级占用。
- **未测量**：帧时间、FPS、掉帧数、动画卡顿、GPU 显存、合成器提交耗时。
- 没有观察到明显的 CPU 异常，但“动画是否流畅”没有量化数据，不能据此下结论。

## 13. 已知问题与下一阶段建议

### 已知问题

1. **流畅度未量化**。建议下一阶段先补上帧时间采集手段（如 `CompositionTarget.Rendering` 或 ETW/ PresentMon），再调动画参数。
2. **窗口消息路径已基本失效**。`DockInteractionController` 里的 `WM_MOUSEMOVE` 处理只对投递的消息有效，真实鼠标不再经过。建议下一阶段决定保留（兼容无桥接场景）还是移除，避免两套路径并存造成误解。
3. **窗口创建后的第一次注入移动可能不产生指针事件**。探针中多次观察到，原因未分析。真实用户鼠标持续移动时不受影响，但自动化测试脚本需要先做一次预热移动。
4. **离开事件前会先收到一条位置陈旧的移动事件**。当前实现不受影响（命中结果不变），后续若增加基于坐标的逻辑需注意。
5. **拖出后回到按下项再抬起算作一次点击**。这是状态机的现有语义，已由测试固化；是否需要改成“拖出即取消点击”待定。
6. **窗口类在关闭路径上不会被注销**（系统拒绝时保留）。一个进程内最多多保留一个窗口类注册，无害。
7. 视觉只有半透明纯色，没有背景模糊或亚克力；面板颜色是固定浅色，没有深色主题。
8. 只有 8 个占位项，没有真实应用图标、启动、窗口预览、运行指示。
9. Dock 集成测试放在 `Platform.Windows.IntegrationTests` 项目里（为了复用现有的 `DesktopFact` 与 `DesktopTestRunner`），项目名与内容不完全对应。
10. 悬停日志为 Debug 级别，鼠标移动时会频繁写日志；仅在指定 `--log-file` 时落盘。

### 下一阶段建议

1. 先建立帧时间与掉帧的测量手段，用数据而不是目测来评估动画。
2. 决定输入路径的取舍，把指针输入相关逻辑收敛到一处。
3. 接入真实应用图标与启动，复用现有的项目模型、布局、视觉树分层。
4. 评估是否需要背景模糊；如需要，先单独验证 API 稳定性与性能再接入。
5. 补充 100%、150%、200% 缩放和双显示器的实机验证。

## 14. Git 状态与修改范围

- `git status --short -b`：`## main`，未跟踪条目 8 项（`Directory.Build.props`、`Directory.Packages.props`、`LeonWinDock.sln`、`docs/`、`global.json`、`resources/`、`src/`、`tests/`），与阶段三开始前一致。
- `HEAD` 仍为 `165d25b`，分支 `main`。
- 没有执行 `git reset`、`git clean`、`git stash`、`git commit`。
- 没有修改 NuGet 版本、.NET SDK 或全局构建配置；新增的 `Dock.Tests` 使用与既有测试项目相同的集中化包版本。
- 没有修改注册表、开机启动项或任务栏；没有请求管理员权限；没有注入其他进程。
- **原有文档**：`docs/` 下 8 份既有文档的修改时间均早于本轮工作，没有任何一份被覆盖、删除或重写。本报告是 `docs/` 下唯一新增的文件。
- 因整个解决方案尚未提交，`git diff` 无法给出文件级差异；修改范围以本报告第 3 节为准。

## 15. 对 Platform.Windows 既有代码的改动说明

按“先确认必要性，再做最小兼容扩展”的原则，本阶段对阶段二代码的改动如下：

| 改动 | 必要性 | 兼容性 |
| --- | --- | --- |
| `CompositionHost.PointerInput` 事件与 `IslandPointerEventArgs` | 真实鼠标输入不经过窗口过程，必须从岛的指针源取得（见 7.2） | 纯新增，既有成员与行为不变 |
| `WindowClassRegistration` 注销失败处理 | 同进程二次创建必然失败（见 8.2） | 注销成功时行为不变 |
| 显示器、DPI、窗口样式、视觉节点缩放等扩展 | Dock 定位、DPI 换算与动画需要 | 新增成员为主，既有测试全部通过 |

既有 7 个桌面集成测试与 2 个单元测试全部通过，没有为了通过测试而修改断言。
