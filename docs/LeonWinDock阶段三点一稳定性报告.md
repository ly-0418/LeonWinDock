# LeonWinDock 阶段三点一稳定性报告：Dock 输入路径与动画性能稳定化

- 日期：2026-11-25
- 仓库：`D:\MyProjects\LeonWinDock`
- 分支与基线：`main`，基线提交 `165d25b`（本阶段未提交任何内容）
- 技术路线：C# + Win32 + Windows Composition（Windows App SDK），未改动；Dock 仍使用 `NativeWindowHost`、`CompositionHost` 与 `ContentIsland`
- 验证环境：Windows 11（10.0.26300），主显示器 2560×1600 @ 165 Hz，单屏，缩放 125%，32 逻辑核，.NET SDK 10.0.404，Windows App SDK 2.7.0
- 性能与实机数据对应的二进制：由本阶段最后一次逻辑改动（14:26）之后的源码构建，其后的源码改动只有注释

## 1. 结论概览

| 目标 | 状态 | 依据 |
| --- | --- | --- |
| 输入路径收敛为统一指针事件模型 | 已完成并验证 | 状态机只有一个入口；默认模式只订阅指针源；新增 34 个单元测试、3 个桌面集成测试；Debug 与 Release 实机交互均通过 |
| 首次指针事件异常 | **已定位原因，未修复** | 桥接连接后约 180～240 ms 内内容区收不到指针输入；最小探针 30 次运行与 Dock 实测一致 |
| 动画性能测量方法 | 已建立，数据已采集 | DwmFlush 节拍 + 屏幕捕获差分；Release 五个场景各 3 次，Debug 对照各 1 次 |
| Release 实机运行 | 实机验证通过（一轮干净记录） | 悬停、离开、切换、点击、关闭、进程退出、任务栏不受影响 |
| 动画中途重定向的一帧停顿 | **新发现，已定位，未修复** | 每次替换在途缩放动画产生一帧画面不变；反向场景占间隔的约 5.8% |
| CPU 提交时间、GPU 执行时间 | **未测量** | 现有工具只能测到显示侧可见更新；ETW 能录制但本机没有分析工具 |
| 其他刷新率、缩放比例、多显示器 | **未验证** | 只在 165 Hz、125%、单屏上运行 |

本阶段带来一处相对阶段三的行为变化，需要你决定如何处理：默认输入模式下，Dock 出现后约 200 ms 内到达的鼠标输入不会被处理（见 2.4 与 8.1）。

## 2. 输入路径

### 2.1 原有结构（阶段三）

阶段三的 `DockInteractionController` 同时接着两条输入路径，共用同一个状态机：

| 路径 | 入口 | 进入这条路径的输入 |
| --- | --- | --- |
| A. 内容区指针源 | `InputPointerSource.GetForIsland` 的 `PointerEntered / Moved / Exited / Pressed / Released` → `CompositionHost.PointerInput` | 真实鼠标；自动化用 `SendInput` 注入的移动（连接稳定后） |
| B. 窗口消息 | `NativeWindow.MessageInterceptor` → 控制器的 `HandleMessage`（`WM_MOUSEMOVE`、左/右键按下抬起、`WM_MOUSELEAVE`） | `PostMessage` 投递的消息；以及连接刚完成那一小段时间内的真实鼠标（推断，见 3） |
| 合成测试输入 | 直接调用状态机的公开方法 | 单元测试 |

两条路径默认同时挂着。路径 B 自己负责登记 `TrackMouseLeave` 和取光标位置，路径 A 直接带来 DIP 坐标，两边各带一点自己的状态。当时没有订阅 `PointerCaptureLost`，状态机里也没有独立的右键按下状态。

### 2.2 最终采用的输入路径及原因

**默认模式（公开构造函数）：只订阅内容区指针源。** 理由有三条：

1. 连接稳定后，真实鼠标和 `SendInput` 注入的输入只进入指针源，窗口消息过程收不到，它本来就是唯一能收到真实输入的入口。
2. 连接稳定之后，窗口消息路径只被 `PostMessage` 测试触达，把它留在默认模式里没有收益，却带来同一移动被处理两次的可能。
3. 任务要求桥接窗口以 `InputPointerSource` 为权威来源。

**测试模式（internal 构造函数，`DockInputMode.IslandPointerAndWindowMessages`）：两条路径都接。** 供 `PostMessage` 注入的桌面集成测试使用。

**三类输入现在明确区分**（`DockPointerOrigin`）：

| 来源 | 含义 | 是否经过系统输入通道 |
| --- | --- | --- |
| `IslandPointerSource` | 内容区指针源，真实输入的权威来源 | 是 |
| `WindowMessage` | 窗口消息，只在没有桥接的窗口上承载真实鼠标，或由测试投递 | 是（仅测试模式订阅） |
| `Synthetic` | 测试直接构造事件送入控制器 | 否 |

来源只用于区分与诊断，不参与状态判定：同一个动作无论从哪里来，状态机结果相同。

### 2.3 统一输入模型

| 类型 | 职责 |
| --- | --- |
| `DockPointerAction` | `Enter / Move / Leave / LeftPress / LeftRelease / RightPress / RightRelease / CaptureLost` |
| `DockPointerEvent` | 只读记录：动作、`X / Y`（面板左上角原点，DIP；无坐标时为 NaN）、来源、`HitIndex`；构造函数私有，只能经 `At()` / `WithoutPosition()` 创建 |
| `DockInteractionState.Process(in DockPointerEvent)` | 状态机的**唯一输入入口**；`HoveredIndex / PressedIndex / IsRightPressed / IsDragging` |
| `DockInteractionController` | 统一做命中测试并填 `HitIndex`；适配器不自行命中测试；释放后一律返回 false |
| `IslandPointerAdapter.Translate` | 纯函数，把指针源事件翻译成规范事件；按下时记录按键归属，抬起时据此区分左右键 |
| `WindowMessagePointerAdapter.Translate` | 纯函数，把窗口消息解码；客户区像素除以窗口缩放得到 DIP |
| `DockButtonTracker` | 按键归属跟踪 |

约束的落实方式：

- **同一移动不重复处理**：控制器记住上一次处理的坐标，位置相同的 `Move` 直接返回；离开或捕获丢失之后的下一次移动不算重复。
- **坐标空间**：面板左上角原点、DIP。面板、合成内容区、窗口客户区原点重合，内容区坐标直接使用。
- **捕获丢失**：`CompositionHost` 新增订阅 `PointerCaptureLost`，状态机收到后复位按下、拖动、悬停和待触发的右键。
- **窗口关闭后忽略事件**：`DockModule` 释放时先释放适配器再释放控制器，控制器释放后拒绝一切事件。
- **右键**：状态机新增右键按下状态；左键按下、离开、捕获丢失都会取消待触发的右键菜单。

### 2.4 相对阶段三的行为变化

阶段三的窗口消息路径默认挂着，按探针证据推断，它恰好盖住了连接后的输入空窗（见第 3 节）。收敛之后默认模式只订阅指针源，于是**Dock 出现后约 200 ms 内到达的鼠标输入不再被处理**，直到下一次指针事件到达。

- 对真实鼠标：人很难在 Dock 出现 200 ms 内把鼠标移进去；即使光标原本就在 Dock 区域内，空窗内的移动被忽略后，紧接着的任何一次移动都会正常处理。
- 对自动化：注入前需要等待窗口可见 ≥ 250 ms。本阶段的验证脚本都满足这一点，只有专门探测该问题的脚本例外。
- “阶段三的窗口消息路径确实处理过空窗内的输入”是推断，没有用阶段三的代码实测。

我没有擅自恢复这条路径。是否增加启动期回退见 8.1，留给你决定。

## 3. 首次指针事件异常：调查与结论

### 3.1 结论

**`DesktopAttachedSiteBridge.Connect` 返回之后，Island 的输入通道还要约 180～240 ms 才生效（随运行有波动）。** 这段时间里，真实鼠标和注入的移动不会进入 `InputPointerSource`，而是以普通窗口消息（`WM_NCHITTEST`、`WM_SETCURSOR`、`WM_MOUSEMOVE`、`WM_MOUSELEAVE`）到达顶层窗口的消息过程。空窗结束后，顶层窗口不再收到这些消息，输入全部由指针源接收。

- 这不是 Dock 代码造成的：最小探针（只有窗口、桥接、Island、指针源）复现了同样的空窗。
- 这与 Debug / Release 无关：两种构建表现一致。
- 空窗从**连接**算起，不是从**显示窗口**算起。
- `ContentIsland.IsConnected` 在空窗内已经是 true，不能作为输入是否就绪的判据。
- Dock 在 `CompositionHost.Attach` 里连接完立即显示窗口，所以空窗正好落在 Dock 出现后的头 200 ms 左右。

### 3.2 证据

**最小探针**：窗口显示后不同时刻注入一次移动，每组 3 次。

| 注入时刻（显示窗口后） | 结果 |
| --- | --- |
| 59～70 ms | 丢失 3/3 |
| 136～144 ms | 丢失 3/3 |
| 178～186 ms | 丢失 3/3 |
| 228～238 ms | 正常 3/3，首个事件比注入晚 13～15 ms |
| 278～290 ms | 正常 3/3 |
| 382～394 ms | 正常 3/3 |

**空窗的起点**：在连接之后、显示之前先等待不同时间，再于显示后约 60 ms 注入。

| 连接后、显示前的等待 | 结果 |
| --- | --- |
| 0 ms | 丢失 3/3 |
| 500 ms | 正常 3/3 |
| 1500 ms | 正常 3/3 |

**探针的逐事件时间线**（写报告前复跑的一次，探针在连接后立即显示，显示后 60 ms 注入；数值为探针输出原文，略去无关行）：

```
[   9.9 ms] window created
[  70.3 ms] bridge.Connect returned
[  85.9 ms] InputPointerSource subscribed        ← 早于显示窗口
[  93.7 ms] ShowWindow
[ 155.9 ms] after show: IsConnected=True         ← 已连接，但输入通道还没生效
[ 233.1 ms] SendInput #1 -> (1279,1475)          ← 连接后 163 ms；没有产生任何指针事件
[ 308.4 ms]     PointerEntered (288,40)          ← 连接后 238 ms，第一个指针事件
[ 308.9 ms]     PointerMoved (288,40)
[ 322.5 ms]     PointerMoved (273,42)
[ ...     ]     （此后每约 15 ms 一条 PointerMoved）
[ 651.4 ms] after #1: wndProc deltas=[0x0084(+5) 0x0020(+5) 0x0200(+5) 0x02A3(+1)]
[ 652.2 ms] SendInput #2 (+8 px)
[ 664.8 ms]     PointerEntered (315,40)          ← 12.6 ms 后送达
[1053.9 ms] after #2: wndProc deltas=[]          ← 顶层窗口不再收到任何消息
```

读法：

- `0x0084` 是 `WM_NCHITTEST`，`0x0020` 是 `WM_SETCURSOR`，`0x0200` 是 `WM_MOUSEMOVE`，`0x02A3` 是 `WM_MOUSELEAVE`。空窗期间这些消息到达的是顶层窗口，指针源没有任何事件。
- 这次运行时实体鼠标恰好在 Dock 区域内从右向左移动，所以第一个指针事件带来的位置 (288,40) 是当时实体鼠标的位置，而不是注入的 (309,40)。这不影响结论：注入发生在空窗内，被丢弃。
- 这次第一个指针事件出现在连接后 238 ms，比下表其他样本略晚，所以结论写的是 180～240 ms。

**Dock 本体**（Release，4 次）：窗口可见后每 25 ms 在图标 1、2 之间交替注入，共 16 次。

```
注入序号   #0  #1  #2  #3  #4  #5  #6  #7  #8  #9 … #15
时刻(ms)    0   25  50  75 100 125 150 175 200 225 … 375
结果       丢失 丢失 丢失 丢失 丢失 丢失 丢失 丢失 │ 之后每一次都被处理
                                            3 次从 #8 开始，1 次从 #7 开始
```

**Dock 本体，单次注入的边界**：

| 配置 | 窗口可见后等待 | 结果 |
| --- | --- | --- |
| Release | 0 ms | 丢失 6/6 |
| Release | 10 / 30 / 60 / 100 ms | 各丢失 3/3 |
| Release | 200 / 400 ms | 各正常 3/3 |
| Debug | 0 ms | 丢失 3/3 |
| Debug | 150 ms | 1 次正常，2 次丢失（处在边界上） |
| Debug | 250 ms | 正常 3/3 |

**交付前用探针复跑 3 次**：显示后 139 ms 注入 → 丢失（即上面的时间线）；另两次分别在连接后 254 ms、401 ms 注入 → 正常，延迟 14.0 ms、14.5 ms。

每次注入后都核对过光标实际位置与目标一致，该位置下的窗口就是探针窗口或 Dock 窗口。

### 3.3 被推翻的中间结论

| 中间结论 | 现状 |
| --- | --- |
| 阶段三报告里“第一次注入不产生事件”的原因是探针在注入前约 1 ms 才首次调用 `GetForIsland` | 仍然成立，但这是另一个更短的窗口：在连接已稳定的前提下，`GetForIsland` 创建后约 3 ms 内到达的事件丢失（6 次），16 ms 起正常（2 次）。探针当时的注入都在显示 300 ms 之后，没有覆盖到连接后的空窗 |
| “Dock 在显示窗口之前就取指针源并订阅，所以不受影响” | **不成立**。该结论来自 Debug 下 3 次“立即出现悬停”的观察，当时有实体鼠标在 Dock 区域活动；同样的脚本现在在两种配置下都是确定性丢失，那 3 次观察不予采信 |
| 探针输出中“连接后约 3 ms 内丢失”就是问题的全部 | 不成立，主导 Dock 的是连接后约 200 ms 的空窗 |

### 3.4 本阶段的处理

- 没有添加任何固定延时，没有修改输入时序，没有声称问题已解决。
- `CompositionHost` 中“绑定窗口后真实鼠标输入不再经过窗口消息过程”和“订阅早于显示即可”两处注释与实测不符，已改成与实测一致的说法；`DockPointerOrigin` 的两处来源说明同步修订。只改注释，不改逻辑。
- 订阅早于显示仍然保留，并由 `PointerSourceIsSubscribedBeforeTheWindowIsShown` 守护：它是必要条件（避开 `GetForIsland` 的短窗口），但不是充分条件。
- 没有可以为空窗写回归测试的断言方式：系统在空窗内就是不投递，测试只能记录这个事实。

## 4. 输入顺序、拖动与捕获丢失

全部为纯逻辑测试，不依赖桌面会话；结果是 Debug 与 Release 各 90 个测试全部通过。

| 任务要求 | 对应测试 |
| --- | --- |
| 统一输入事件模型 | `EventCarriesDipCoordinatesAndSource`、`ControllerHitTestsDipCoordinatesAgainstTheLayout`、`StateMachineAcceptsEveryNormalizedAction` |
| 不同适配器产生相同语义事件 | `BothAdaptersProduceTheSameLeftClickInteraction`、`BothAdaptersProduceTheSameRightClickInteraction`，以及 5 个指针源适配器映射测试、3 个窗口消息适配器测试和 1 组 6 例的消息解码 Theory |
| 重复输入不产生重复点击 | `DuplicateClickInputInvokesOnce`、`SameClickFromTwoOriginsInvokesOnce`、`EnterFollowedByMoveAtTheSamePositionIsProcessedOnce`、`MoveAfterLeaveAtTheSamePositionIsProcessedAgain` |
| `PointerExited` 前的陈旧 `PointerMoved` | `StaleMoveBeforeLeaveIsIgnoredAndLeaveClearsHover`、`StaleMoveToAnotherItemBeforeLeaveIsClearedByLeave` |
| `PointerCaptureLost` 状态复位 | `CaptureLostResetsPressDragAndHover`、`CaptureLostCancelsPendingRightClick`、`IslandAdapterMapsExitedAndCaptureLostAndClearsButtons` |
| 窗口关闭后忽略事件 | `EventsAfterControllerDisposalAreIgnored` |
| 右键输入顺序 | `RightClickRequestsMenuOnceOnRelease`、`RightReleaseWithoutRightPressDoesNotRequestMenu`、`LeftPressCancelsPendingRightClick`、`LeaveCancelsPendingRightClick` |
| 按下后拖动 | `DragToAnotherItemThenReleaseThereDoesNotInvoke`、`DragOutOfThePanelThenReleaseThereDoesNotInvoke`、`ReleaseWithoutPressDoesNotInvoke` |

桌面集成测试（`[DesktopFact]`）新增 3 个：`PointerSourceIsSubscribedBeforeTheWindowIsShown`、`PostedWindowMessagesDriveInteractionOnlyWhenExplicitlyEnabled`、`PostedWindowMessagesAreIgnoredInTheDefaultInputMode`；后两个不显示窗口。

实机上“离开前出现位置陈旧的 `PointerMoved`”确实存在：探针把光标移出窗口时记录到先来一条位置仍是 (315,40) 的 `PointerMoved`，0.2 ms 后才是 `PointerExited`。现在这种事件由“同位置重复移动不处理”的规则消化，不会留下错误的悬停状态。

## 5. 动画性能测量

### 5.1 工具调查与适用性

| 工具 | 采集的是什么 | 本机情况 | 适用性 |
| --- | --- | --- | --- |
| ETW / WPR | CPU 侧带时间戳的事件（DWM、DXGI、输入等提供程序） | `wpr.exe`、`logman.exe` 在 System32 中；WPA、xperf、GPUView 均未安装 | 能录，不能分析。用 `logman -ets` 启动 `Microsoft-Windows-Dwm-Core` 与 `Microsoft-Windows-DXGI` 会话各一次，均成功并已停止，生成 96 KB 和 136 KB 的 ETL；**未分析**，文件不属于交付物，已从仓库根目录删除 |
| PresentMon | 各进程自己的 DXGI Present 调用与呈现时间 | 未安装 | 原理上不适用：Dock 进程没有交换链，不调用 Present，内容由系统合成器合成。未安装，未验证 |
| `DwmGetCompositionTimingInfo(hwnd)` | DWM 帧计数、刷新计数、丢帧计数 | 对 Dock 窗口调用返回 `0x88980090` | 不能按窗口使用。系统级（`hwnd = NULL`）采样**未测量** |
| `CompositionTarget.Rendering` | XAML 树的逐帧回调 | — | 不适用：Dock 窗口没有 XAML 树。名称里有 Rendering 不代表能用 |
| **DwmFlush + 屏幕捕获差分（采用）** | 显示侧：Dock 窗口矩形内画面发生可见变化的时刻 | 无需安装 | 不改动 Dock 动画架构即可完成 |

### 5.2 采用的方法测到了什么

- 独立线程连续调用 `DwmFlush`，每次返回（即一次垂直同步）后立刻用 GDI `BitBlt` 抓取 Dock 窗口矩形（775×100 px，32 位）并与上一帧逐字节比较，记录每次“画面发生变化”的时间戳。
- 刺激由另一个线程按时间表用 `SendInput` 注入，与抓帧线程无关。
- Dock 进程 CPU 时间在测量窗口前后读取；GPU 用 `\GPU Engine(*)\Utilization Percentage` 按 pid 过滤，1 秒采样并行采集。
- 节拍核对：1 秒内 `DwmFlush` 返回 165 次，最小 5.74 ms、中位 6.06 ms、最大 6.53 ms，与 165 Hz 一致。各场景的抓帧数等于满帧率（如 5 秒 824～825 帧），说明采样器没有漏拍。
- 污染检查：每个场景结束后用 Dock 日志里的悬停/恢复条数与注入次数核对，Release 的 15 次运行全部吻合，没有实体鼠标混入。

**它测的是显示侧可见更新的时间间隔，不是 CPU 提交时间，也不是 GPU 执行时间。** 画面没有可见变化的帧它看不到；像素量化可能把亚像素级的变化算作“没有变化”。

术语：帧间隔 = 相邻两次可见更新的间隔（只统计 ≤ 120 ms 的间隔）；长帧 = 间隔 ≥ 1.5 倍帧间隔（≥ 9.09 ms）。

### 5.3 测试场景

| 场景 | 时长 | 刺激 |
| --- | --- | --- |
| idle | 10 s | 光标停在 Dock 上方 200 px，不动 |
| hover | 6 s | 图标 3 中心与 Dock 上方 200 px 之间交替，700 ms 一次 |
| sweep8 | 5 s | 在 8 个图标中心间依次跳变，40 ms 一跳 |
| sweep | 6 s | 沿图标行每 8 ms 前进 6 px，到两端折返 |
| reverse | 5 s | 图标 1 与图标 6 之间交替，110 ms 一跳（动画中途反向） |

### 5.4 Release 测量数据（每场景 3 次）

| 场景 | 可见帧 | 帧间隔 P50 | P95 | P99 | 最大 | 长帧（≥1.5×） | ≥2.5× | CPU（占单核） | GPU 引擎合计 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| idle ×3 | 0 / 0 / 0 | — | — | — | — | 0 | 0 | 0 / 31 / 31 ms（0～0.31%） | 0% |
| hover ×3 | 301 / 301 / 301 | 6.04 / 6.04 / 6.04 | 6.68 / 6.61 / 6.59 | 6.98 / 6.83 / 6.80 | 7.21 / 7.16 / 6.98 | 0 / 0 / 0 | 0 | 297 / 219 / 234 ms（4.95 / 3.64 / 3.90%） | 0.42% |
| sweep8 ×3 | 822 / 823 / 822 | 6.06 / 6.05 / 6.04 | 6.66 / 6.69 / 6.64 | 6.94 / 6.92 / 6.83 | 12.24 / 12.61 / 11.69 | 2 / 1 / 1 | 0 | 875 / 859 / 859 ms（17.5 / 17.2 / 17.2%） | 2.98 / 3.03 / 3.04% |
| sweep ×3 | 979 / 979 / 980 | 6.05 / 6.04 / 6.05 | 6.67 / 6.67 / 6.62 | 7.18 / 7.07 / 6.95 | 13.02 / 12.62 / 12.71 | 8 / 7 / 7 | 0 | 1016 / 1078 / 1016 ms（16.9 / 18.0 / 16.9%） | 1.81 / 1.81 / 1.82% |
| reverse ×3 | 779 / 778 / 778 | 6.09 / 6.06 / 6.06 | **11.64 / 11.90 / 11.59** | **12.72 / 12.68 / 12.57** | 13.41 / 12.97 / 12.81 | **45 / 45 / 45** | 0 | 672 / 703 / 625 ms（13.4 / 14.1 / 12.5%） | 2.72 / 2.77 / 2.78% |

单位均为毫秒。读法：

- **空闲**：10 秒内画面没有任何可见变化，Dock 进程 CPU 累计 0～31 ms。
- **单图标悬停/离开**：每次进入约 36 帧、离开约 30 帧，与 220 ms、180 ms × 165 Hz 的理论帧数一致，没有长帧。（第 10 次注入落在 6 s 测量窗口之外，窗口内实际是 5 次进入、4 次离开。）
- **8 图标快速移动、持续扫过**：几乎每一帧都有可见变化，P50 等于刷新间隔，每次运行只有 1～8 个长帧。
- **动画中途反向**：47 次切换对应 45 个长帧，占全部间隔的约 5.8%，P95 约为两个帧间隔。原因见 5.6。

### 5.5 Debug 对照（每场景 1 次，仅作对比）

| 场景 | 可见帧 | P50 | P95 | P99 | 最大 | 长帧 | CPU（占单核） | GPU |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| idle | 0 | — | — | — | — | 0 | 0 ms | 0% |
| hover | 301 | 6.05 | 6.71 | 6.88 | 7.06 | 0 | 297 ms（4.95%） | 0.43% |
| sweep8 | 822 | 6.04 | 6.63 | 6.89 | 12.24 | 1 | 1078 ms（21.55%） | 3.08% |
| sweep | 979 | 6.06 | 6.67 | 6.92 | 12.79 | 7 | 875 ms（14.58%） | 1.73% |
| reverse | 779 | 6.07 | 11.72 | 12.54 | 12.78 | 45 | 703 ms（14.05%） | 2.67% |

帧行为与 Release 逐项相同，说明帧节奏由合成器决定，与托管构建配置无关。CPU 单次样本有涨有落（8 图标场景 Debug 更高，持续扫过场景 Debug 更低），样本量不足以比较两种配置的 CPU 差异。

与阶段三的对照：阶段三空闲 5 s CPU 0 ms；实体鼠标来回移动 5 s CPU 891 ms、GPU 1.25%；当时的帧时间未测量，无法比较流畅度。

### 5.6 附加实验：动画中途重定向的一帧停顿

reverse 场景的长帧可稳定复现，我做了几组判别实验：

| 实验 | 结果 | 排除的解释 |
| --- | --- | --- |
| 切换周期改为 60 ms / 190 ms | 85 次切换对应 82～83 个长帧；28 次对应 26 个 | 与动画所处阶段（缓出尾部）无关 |
| 图标对改为相邻的 2 与 3、中距的 1 与 4 | 都是 47 次切换对应 45 个长帧 | 与光标跳变距离无关 |
| 切换之间让指针每 8 ms 抖动 3 px | 625 次指针事件、45 次切换，长帧仍是 45 个 | 与指针事件节奏无关，与输入路径无关 |
| 单图标进出，周期 150 / 90 / 60 / 40 / 30 ms | 长帧数为 37～38 / 66～67 / 99～100 / 149 / 199，对应窗口内 40 / 67 / 100 / 150 / 200 次进入或离开 | 与“是否同时启动新动画”无关；替换很年轻的动画同样会产生 |

逐帧追踪给出的形态每次一致：停顿前一帧每帧约 400～750 个像素在变，停顿帧变化为 0，之后每帧约 1100～1400 个像素在变；停顿帧结束于注入后 9～14.5 ms。

**结论：每次用一个新动画替换仍在运行的缩放动画，合成器都会输出一帧“交接帧”，新动画在这一帧进度为 0，画面与上一帧完全相同。** 只有当那一帧没有别的动画在改变像素时，它才表现为一个约 12 ms 的可见长帧。这解释了全部数据：

- 单图标进出：那一帧没有别的动画在动，所以约 91%～99% 的进入/离开都显现为一个长帧。
- 两图标反向：两个动画在同一帧交接，所以约 93%～97% 的切换显现为一个长帧。
- 8 图标快速移动：前一个图标的离开动画还在快速段，掩盖了这一帧，所以 126 次注入只出现 1～2 个。
- 持续扫过：同理，6 秒内约 105～111 次悬停切换只出现 7～8 个。

这是阶段三 `CompositionVisualNode.StartScaleAnimation` 的既有行为（只声明终点关键帧，起点取当前动画值），本阶段没有改动它，Debug 与 Release 表现一致。合成器内部为何产生这一帧，我没有从系统层面证实，以上是基于外部测量的定位。

按任务要求，本阶段没有调整动画时长、缓动曲线或实现方式，只保留基线数据。

### 5.7 限制与未测量项

- **未测量**：CPU 提交时间、GPU 执行时间、逐帧 GPU 时间、呈现延迟、从输入到显示的端到端延迟。
- **未分析**：ETW 录制的数据。
- **未测量**：其他刷新率（尤其 60 Hz）、其他缩放比例、多显示器。
- **未测量**：长时间运行（超过 10 秒窗口）的内存趋势。
- hover 周期 150 ms 的一组里，有一次出现 2 个 ≥ 2.5 倍帧长的间隔，最大 60.4 ms；同组另一次和其他所有场景都没有复现。原因**未定位**。
- 连续交互时 Dock 进程 CPU 约占单核 17%～18%，GPU 引擎合计不超过 3.1%。注入的指针频率（最高每 8 ms 一次）高于常见鼠标，数值偏保守，未做优化。

## 6. 构建、测试与实机运行

### 6.1 Debug

| 项目 | 结果 |
| --- | --- |
| `dotnet restore LeonWinDock.sln` | 成功，退出码 0 |
| `dotnet build LeonWinDock.sln -c Debug` | 成功，0 警告 0 错误 |
| `dotnet test LeonWinDock.sln -c Debug` | 90 通过，0 失败，0 跳过（Core 1、Platform.Windows.Tests 1、Dock.Tests 74、IntegrationTests 14） |
| 实机运行（最终二进制，一轮干净记录） | 实机验证通过，见 6.3 |

### 6.2 Release

| 项目 | 结果 |
| --- | --- |
| `dotnet build LeonWinDock.sln -c Release` | 成功，0 警告 0 错误 |
| `dotnet test LeonWinDock.sln -c Release` | 90 通过，0 失败，0 跳过（构成同上） |
| 实机运行（最终二进制，一轮干净记录） | 实机验证通过，见 6.3 |

测试数变化：Dock.Tests 40 → 74（新增 34），IntegrationTests 11 → 14（新增 3）。原有测试与断言未删减。

### 6.3 实机运行结果（Debug 与 Release 分开记录）

直接启动 `LeonWinDock.Shell.exe`，用 `SendInput` 注入，配合截图像素采样与 Dock 日志逐项核对。

| 步骤 | Debug | Release |
| --- | --- | --- |
| 窗口位置 | (892,1425)–(1667,1525)，775×100 px | 同左 |
| 空闲 5 s | CPU 0 ms，GPU 0%，期间日志 0 条 | CPU 0 ms，GPU 0%，期间日志 0 条 |
| 悬停图标 0 | 日志“项目 0 悬停”，采样点为图标 0 的红色 | 同左 |
| 切换到图标 3 | 日志“项目 0 恢复”“项目 3 悬停”，采样点为图标 3 的青色 | 同左 |
| 离开 Dock | 日志“项目 3 恢复”，采样点回到面板底色 | 同左 |
| 快速扫过 8 个图标（结束在面板外） | 0→7 依次悬停并恢复，共 16 条 | 同左 |
| 快速扫过后停在图标 6 | 共 17 条，最后停在图标 6，采样点为紫色 | 同左 |
| 点击图标 5 | 缩放 1.3 → 1.17 → 1.3，`项目 5 被点击`，Shell 收到 `5` | 同左 |
| 面板留白处右键 | “请求右键菜单”“Dock 窗口已关闭，资源已释放” | 同左 |
| 进程退出 | 5 秒内退出，退出码 0，残留进程 0 | 5 秒内退出，退出码 0，残留进程 0 |
| 交互段（约 4.7～4.8 s，含截图）CPU | 359 ms，占单核 7.55% | 391 ms，占单核 8.24% |

说明：

- 实机验证是在连接完成并等待之后进行的，**没有覆盖**第 3 节的输入空窗。空窗内的表现是“输入不被处理”，不计为验证通过。
- 本阶段有三轮实机运行被同时在动的实体鼠标干扰，均已作废并重跑：Release 一轮（空闲段出现脚本未注入的“项目 7 / 项目 6 悬停”，悬停图标 0 的截图失效），Debug 两轮（悬停图标 0 的截图失效，其中一轮日志里出现了脚本未注入的“项目 1 悬停”）。上表只采用干净的记录。
- “实机验证通过”指上表这些步骤；真实应用图标、启动应用、窗口预览本阶段没有实现，也没有验证。

### 6.4 Windows 原生任务栏

| 检查 | 结果 |
| --- | --- |
| `HKCU\...\Explorer\StuckRects3\Settings` | 与阶段开始时记录的基线逐字节相同 |
| `TaskbarSi` | 不存在（与基线一致） |
| `TaskbarAutoHideInTabletMode` | 0 |
| `Shell_TrayWnd` | 可见，位于屏幕最底部（物理坐标 0,1540–2560,1600） |
| 截图 | Release 运行结束后拍摄，任务栏完整，开始按钮、应用图标、系统托盘、时钟都在 |

检查全部是只读查询，本阶段没有写入任何注册表项。

## 7. CPU、GPU 与内存

| 状态 | 来源 | CPU | GPU 引擎合计 | 工作集 | 提交（私有） | 线程 |
| --- | --- | --- | --- | --- | --- | --- |
| 空闲 10 s | Release 性能测量 ×3 | 0～31 ms | 0% | 91.2 MB | 66.9～67.1 MB | 27～31 |
| 空闲 5 s | Debug 实机 | 0 ms | 0% | 90.0 MB | 67.3 MB | 31 |
| 空闲 5 s | Release 实机 | 0 ms | 0% | 89.7 MB | 66.4 MB | 31 |
| 单图标悬停 6 s | Release ×3 | 219～297 ms（单核 3.6%～5.0%） | 0.42% | 93.1～95.7 MB | 67.6～69.6 MB | 28 |
| 8 图标快速移动 5 s | Release ×3 | 859～875 ms（单核 17.2%～17.5%） | 2.98%～3.04% | 97.0～98.2 MB | 70.5～71.2 MB | 26～27 |
| 持续扫过 6 s | Release ×3 | 1016～1078 ms（单核 16.9%～18.0%） | 1.81%～1.82% | 95.7～99.2 MB | 68.9～72.6 MB | 26～27 |
| 动画中途反向 5 s | Release ×3 | 625～703 ms（单核 12.5%～14.1%） | 2.72%～2.78% | 96.2～96.3 MB | 69.8 MB | 25～26 |

“占单核”是 Dock 进程 CPU 时间除以测量时长，机器有 32 个逻辑核。GPU 是该进程各引擎利用率之和，1 秒采样。所有窗口都在 10 秒以内，长时间内存趋势**未测量**。

## 8. 尚未解决的问题

### 8.1 连接后的输入空窗（已定位，未修复）

Dock 出现后约 200 ms 内的鼠标输入在默认模式下不被处理。候选方案：

- 维持现状，接受这段空窗；自动化脚本注入前等待 ≥ 250 ms。
- 启动期回退：默认模式在收到第一个指针源事件之前临时启用窗口消息适配器，收到后立即停用。探针数据显示两条路径在时间上不重叠（空窗内只有窗口消息，之后只有指针源事件），所以不会重复处理。需要为回退设定有界的结束条件并补测试。
- 提前连接、延后显示：会推迟 Dock 出现，属于用时间换行为，不建议。

我倾向于第二个方案，但它改变了默认输入模式的权威规则，没有擅自实施，等你决定。

### 8.2 其余问题

1. **动画交接帧（已定位，未修复）。** 每次替换在途缩放动画产生一帧画面不变。165 Hz 下是 12 ms 代替 6 ms，单次切换不易感知；连续快速切换时会周期性出现。候选方向是为重定向显式提供起点关键帧，或改用不替换动画的写法；都需要先验证哪一种不产生交接帧。
2. hover 周期 150 ms 那一组里出现过的 60.4 ms 间隔，原因未定位。
3. CPU 提交时间、GPU 执行时间、呈现延迟未测量；ETW 数据未分析。
4. 离开前的陈旧 `PointerMoved` 仍然存在，目前靠去重规则消化。
5. 其他刷新率、缩放比例、多显示器未验证。
6. 连续交互时 CPU 约占单核 17%～18%，未做优化。

## 9. 修改文件清单

共 13 个源码与测试文件，另加本报告。源码的最后一次逻辑改动在 14:26，之后只有注释修订。

| 文件 | 改动 |
| --- | --- |
| `src/LeonWinDock.Platform.Windows/Composition/IslandPointerEventArgs.cs` | `PointerInputKind` 增加 `CaptureLost` |
| `src/LeonWinDock.Platform.Windows/Composition/CompositionHost.cs` | 订阅与退订 `PointerCaptureLost`；新增 `IsPointerInputAttached`；注释改为与实测一致 |
| `src/LeonWinDock.Dock/DockPointerInput.cs`（新增） | `DockPointerAction`、`DockPointerOrigin`、`DockPointerEvent` |
| `src/LeonWinDock.Dock/DockPointerAdapters.cs`（新增） | `DockInputMode`、`DockButtonTracker`、`IslandPointerAdapter`、`WindowMessagePointerAdapter` |
| `src/LeonWinDock.Dock/DockInteractionController.cs` | 重写：统一命中测试、同位置去重、释放后拒绝事件、不再接触 `NativeWindow` |
| `src/LeonWinDock.Dock/DockInteractionState.cs` | `Process` 入口、右键状态、`Reset` 同时清右键 |
| `src/LeonWinDock.Dock/DockModule.cs` | 输入模式与适配器接线；创建与释放顺序 |
| `src/LeonWinDock.Dock/DockDiagnostics.cs` | `IsPointerInputAttached` |
| `src/LeonWinDock.Dock/LeonWinDock.Dock.csproj` | 向两个测试项目开放 internal |
| `tests/LeonWinDock.Dock.Tests/DockPointerInputTests.cs`（新增） | 19 个测试 |
| `tests/LeonWinDock.Dock.Tests/DockPointerAdapterTests.cs`（新增） | 9 个测试、1 组 6 例 Theory |
| `tests/LeonWinDock.Dock.Tests/DockInputHarness.cs`（新增） | 共用夹具 |
| `tests/LeonWinDock.Platform.Windows.IntegrationTests/DockIntegrationTests.cs` | 新增 3 个 `[DesktopFact]` |
| `docs/LeonWinDock阶段三点一稳定性报告.md`（新增） | 本报告 |

没有改动：`NativeWindowHost` / `NativeWindow`、合成宿主的连接与呈现逻辑、动画时长与缓动、NuGet 包、.NET SDK、全局构建配置。

## 10. Git 状态与原有文件保护

| 项目 | 结果 |
| --- | --- |
| HEAD | `165d25b`，`main`，与本阶段开始时相同 |
| `git status --short -b` | `## main` 加 8 项未跟踪条目（`Directory.Build.props`、`Directory.Packages.props`、`LeonWinDock.sln`、`docs/`、`global.json`、`resources/`、`src/`、`tests/`），与阶段开始时逐项相同 |
| `git diff --stat` | 空。仓库自初始化以来没有提交过这些文件，Git 无法逐文件显示本阶段的差异；改动范围以第 9 节和修改时间核对为准 |
| `git reset / clean / stash / commit` | 均未执行 |
| `docs/` 原有 9 份文档 | 13:25 之后没有任何文件被写入；本阶段只新增本报告 |
| 阶段中产生的临时文件 | 两个 ETL 跟踪文件（我启动 `logman` 会话时生成在仓库根目录）已删除，删除后状态与阶段开始时一致 |

## 11. 约束遵守情况与需要说明的操作

没有做的：接入真实应用图标、启动外部应用、窗口预览、最近使用应用、托盘接管、TopBar、隐藏或修改任务栏、写注册表、改启动项或系统文件、进程注入、默认提权、重写窗口宿主或合成宿主、升级 NuGet、改 SDK 或全局构建配置、Git 写操作、覆盖已有文档、用 `DispatcherTimer` 或 UI 线程循环模拟动画、在交互热路径同步写日志、未经测量调整动画参数。

本阶段做过的、超出仓库范围的操作，如实列出：

- 多次用 `SendInput` 移动系统鼠标光标并注入点击；部分脚本在结束时把光标放回原位，其余脚本把光标留在最后一步的位置。
- 启动并停止了两次 ETW 跟踪会话（`logman ... -ets`），没有残留会话。
- 用 GDI 抓取 Dock 窗口矩形和屏幕底部的截图。
- 只读查询了任务栏相关的注册表项和 `Shell_TrayWnd`。
- 在 `%TEMP%\LeonDockProbe\` 下编写并编译了探针与测量脚本，它们不属于交付物，也没有放进仓库；其中的原始数据文件（`perf-Release.txt`、`perf-Debug.txt`、各次实机日志与截图）同样只在那里，系统清理临时目录后会丢失。

## 12. 临时工具与数据位置（非交付物）

| 文件 | 用途 |
| --- | --- |
| `LeonDockProbe.exe` / `Program.cs` | 最小探针，`--first-input` 模式；本阶段增加了 `--preshow=N` |
| `verify.ps1` | 实机功能验证（空闲、悬停、离开、两次扫过、点击、右键退出） |
| `firstinput.ps1` | 窗口可见后单次注入，`-AfterWindowMs` 控制等待 |
| `firstinput2.ps1` | 窗口可见后每 25 ms 注入一次，找出第一个被处理的注入 |
| `perf.ps1` | 帧级性能测量；`-Scenarios`、`-Runs`、`-ReversePeriod`、`-ReverseIcons`、`-HoverPeriod`、`-Trace` |
| `DockProbe.ps1` | 窗口查找、光标、注入、矩形等共用函数 |

路径：`C:\Users\10704\AppData\Local\Temp\LeonDockProbe\`。

本阶段到此为止。没有进入真实应用图标与启动功能的开发，没有隐藏 Windows 原生任务栏，等待你检查后再安排下一阶段。
