# LeonWinDock 阶段三点二修复报告



* 日期：2026-11-25

* 分支：`main`

* 基准提交：`165d25b`

* 项目路径：`D:\MyProjects\LeonWinDock`

* 报告文件：`docs/LeonWinDock阶段三点二修复报告.md`

* 本阶段性质：定点修复，不扩展功能



***

## 1. 阶段概述

### 1.1 本阶段目标

阶段三点一留下两个问题，本阶段只处理这两个：



1. **启动输入丢失**：Dock 创建并连接 `DesktopAttachedSiteBridge` 后，内容区指针源尚未就绪，启动初期约 180～240 ms 的鼠标输入丢失。

2. **动画替换停顿帧**：运行中的 Composition 缩放动画被新动画替换时，可能出现一帧画面不变化，快速切换 Hover 图标时最明显。

要求是先检查、再设计、再修改、再测试；以实际代码和实测为依据，不根据旧报告推断。

### 1.2 实际完成内容

**任务 A：启动期输入回退**



* 检查了输入适配器、统一状态机、Island 订阅与生命周期、桥接连接时机、窗口显示顺序。

* 新增纯状态机 `DockInputRoutingState` + 接线协同器 `DockInputCoordinator`：


  * `Show()` 后、首个内容区指针事件之前，安装窗口消息临时回退；

  * 首个内容区事件到达时先停用回退，再处理该事件；

  * 超时采用**无定时器、事件驱动**策略（1000 ms，`FallbackHeld`），任意时刻只有一个路径在处理输入；

  * `Hide()` / 关闭复位并停用回退；关闭后迟到事件被 `_disposed` 拦截。

* 两个适配器只做解码 / 换算，新增共享按键归属容器，保证回退期按下的键在接管后仍能正确抬起；离开 / 捕获丢失时清空。

* 新增 9 个路由状态单测、9 个交接单测（其中 3 个在最终复核时补充）、3 个桌面集成测试。

**任务 B：动画连续性**



* 检查了 `CompositionVisualNode.StartScaleAnimation`、动画取消 / 替换 / 释放方式，确认原实现只写入 1f 目标关键帧，替换时合成器会从旧值重新起步，产生一帧不变化。

* 在仓库外最小探针中，除 baseline 外对比四种策略（不释放旧动画、隐式动画集合、显式起点关键帧、显式起点且不释放旧动画），证明停顿与旧动画对象释放无关，显式起点关键帧可以消除。

* 正式实现新增 `ScaleAnimationTimeline`（与 `CubicBezier(0.2, 0.9, 0.3, 1)` 一致的纯函数求值），`StartScaleAnimation` 先推算当前显示值，写入 0f 关键帧，再写 1f 目标关键帧；时长、缓动与由合成器驱动的机制不变。

* 新增 7 个时间线单测、1 个桌面集成测试（60 次连续重定向、同目标重复、1 ms 极短时长、停止与直接设置缩放）。

**构建、测试与实机验证**



* `dotnet restore` 成功（12 个项目中 11 个已是最新，`LeonWinDock.Settings` 完成还原）。

* Debug、Release 构建均为 0 警告、0 错误。

* Debug、Release 测试均为 **118 passed / 0 failed / 0 skipped**；17 个 `[DesktopFact]` 桌面集成测试在真实桌面会话中全部执行（0 skipped）。

* Release 启动输入实机测试：30 次分档注入 + 5 次立即右键 + 5 次立即关闭；30/30 首次输入被处理、30/30 一次正确点击、0 重复点击、0 错误下标、0 退出失败、0 残留进程。

* 跨路径按键专项：左 / 右键各 5 次（按下在回退期、抬起在 250 ms 后），10/10 一次正确动作、0 错误动作、0 残留；另做 3 次 700 ms 长按诊断，行为一致。

* 性能复测：Release 与 Debug 各六场景 ×3 次（idle/hover/sweep8/sweep/reverse/jitter）。Release reverse 的长帧从阶段三点一的 45/45/45 降为 **0/0/0**，P95 从 11.59～11.90 ms 降到 6.61～6.64 ms，P99 从 12.57～12.72 ms 降到 6.83～6.87 ms；Debug reverse 同样为 0 长帧。

### 1.3 未完成内容（按范围要求主动不做）



* 未实现 Jelly 果冻动画、相邻图标弹性联动、动画样式 / 强度设置。

* 未修改 TopBar、Windows 原生任务栏、注册表、系统文件、开机启动。

* 未增加真实应用启动、窗口预览、托盘接管、模糊 / Acrylic、图标替换。

* 未升级 .NET/ Windows App SDK /xUnit，未引入第三方动画库。

* 未执行 `git add` / `git commit` / `reset` / `clean` / `stash`，未改变目录结构。

### 1.4 遗留风险与限制



1. **超时分支未在真实桌面触发**：`FallbackHeld` 由 9 个单测覆盖（含只转换一次、超时后迟到事件仍能接管），但 30 次实机运行中首个内容区事件都在 1000 ms 内到达（或窗口直接关闭），因此实机只观察到 `StartupFallback → IslandOnly`，没有观察到超时 Warning。该分支的正确性目前是单测级证据，不是实机级证据。

2. **跨路径 “右键按下在回退期、抬起在接管后” 未在实机自然发生**：专项测试中，按住按键期间内容区指针源不产生任何事件（250 ms、700 ms 两组都没有接管），按下与抬起都由窗口消息回退处理，因此真实跨路径抬起没有出现。共享按键归属是防御性措施，由 3 个适配器级单测 + 2 个状态级单测覆盖。

3. **最终缩放值无法通过 Composition API 读回**：`visual.Scale` getter 只返回基础值，动画中的值不可读。最终状态用像素采样与截图确认，未做 API 断言。

4. **性能数据只覆盖单机单屏**：2560×1600、165 Hz、125% DPI、单显示器；未验证多显示器、不同刷新率、不同 DPI、核显输出等组合。

5. **个别孤立长帧**：Release sweep8 第 3 次出现 1 个 12.09 ms 间隔；Debug hover 第 2 次 12.60 ms、sweep8 第 3 次 9.17 ms、jitter 第 3 次 9.53 ms。均为单帧、非重复模式，reverse 在 6 次运行中全部为 0；未进一步归因（可能是调度 / GC / 采样抖动），但不能据此宣称 “所有场景绝对无长帧”。



***

## 2. 启动输入问题

### 2.1 检查结果（代码事实）



| 项目              | 实际实现                                                                                                                                                                                                                                                                                        |
| --------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Dock 输入 Adapter | `DockPointerAdapters.cs`：`IslandPointerAdapter` 订阅 `CompositionHost.PointerInput`，纯函数 `Translate` 把 Enter/Move/Exited/CaptureLost/Pressed/Released 换算为 `DockPointerEvent`；`WindowMessagePointerAdapter` 构造即设置 `window.MessageInterceptor`，处理 WM\_MOUSE\*，按键消息返回 0 以吞掉默认处理，`Dispose` 时清空拦截器。 |
| 统一状态机           | `DockInteractionState.Process(in DockPointerEvent)` 是唯一入口；`DockInteractionController.Process` 先判 `_disposed`，对同坐标 Move 去重，做 `HitTest` 填 `HitIndex`，`OnHoverChanged` 按目标缩放去重，并按目标变化选择 90/160/180/220 ms 时长。                                                                                  |
| 装配顺序            | `DockModule.StartCore`：创建窗口 → `CompositionHost.Attach`（内部 `DesktopAttachedSiteBridge.Connect` 后立刻 `InputPointerSource.GetForIsland` 并订阅 6 个事件）→ Resize → 视觉树 → 状态机 → 控制器 → 适配器。`Shell`：`dock.StartAsync` → `dock.Show()` → `dock.RunMessageLoop()`。                                         |
| 显示与输入           | `CompositionHost.Attach` 之后立即可显示；`ContentIsland.IsConnected` 在输入空窗内已经为 true，不是输入就绪判据。                                                                                                                                                                                                       |
| 定时器             | `NativeMethods` 没有 `SetTimer/KillTimer`；`NativeWindow` 仅 `RequestClose` 用 `PostMessage`。因此没有现成定时器机制，也不应为此引入线程。                                                                                                                                                                              |
| 动画原实现           | `CompositionVisualNode.StartScaleAnimation` 只 `InsertKeyFrame(1f, target, easing)`，立即 `StartAnimation("Scale", animation)` 并 `previous?.Dispose()`；`ReleaseScaleAnimation` 执行 `StopAnimation` + Dispose。                                                                                    |

**启动空窗的复现条件**（沿用阶段三点一结论，并用本阶段 30 次日志间接确认）：



* 空窗从 `Connect` 返回后开始，持续约 180～240 ms；窗口在这段时间内已经可见。

* 空窗内真实鼠标以 `WM_NCHITTEST`、`WM_SETCURSOR`、`WM_MOUSEMOVE`、`WM_MOUSELEAVE` 到达顶层窗口，内容区 `InputPointerSource` 没有事件。

* 空窗结束后，顶层窗口不再收到这些鼠标消息，输入全部由指针源接收。

* 本阶段没有重新运行阶段三点一的最小探针去重测空窗秒数；30 次启动日志与 3.1 的数据一致：0～160 ms 的注入全部由回退路径处理，200/240 ms 的注入在 199～256 ms 之间出现首个内容区事件（个别略早于注入，因为新窗口出现时光标已经在 Dock 内）。

### 2.2 修改方案

新增 `src/LeonWinDock.Dock/DockInputRouting.cs`：



* `DockInputPhase`：`IslandOnly = 0`、`StartupFallback = 1`、`FallbackHeld = 2`。

* `DockInputRoutingState`：纯状态机，不含窗口、控制器、定时器，仅持有阶段与 “是否观测过内容区输入”。

* `DockInputCoordinator`：在拥有线程上安装 / 停用窗口消息回退，持有 `Stopwatch` 与共享按键容器，两个入口 `HandleIslandInput` / `HandleWindowInput` 都只调用同一个 `DockInteractionController.Process`。

* `DockModule` 新增 `_inputRouting` 字段；默认模式把 `IslandPointerAdapter` 的 sink 指向 `inputRouting.HandleIslandInput`，`Show()` 在 `_window.Show()` 之后调用 `OnWindowShown()`，`Hide()` 在 `Reset()` 之后、`_window.Hide()` 之前调用 `OnWindowHidden()`；释放顺序为 islandAdapter → coordinator → 测试用 messageAdapter → controller → state → visuals → composition。

* `DockDiagnostics` 新增 `InputPhase`、`IsWindowMessageFallbackActive`、`IslandInputObserved` 三个诊断字段。

* 原有 2 参适配器构造保留；新增 internal 委托构造重载，适配器不决定路由。

### 2.3 输入路径状态转换



| 时点 / 事件                     | 阶段                                            | 实际处理路径   | 适配器状态                                             |
| --------------------------- | --------------------------------------------- | -------- | ------------------------------------------------- |
| `StartAsync` 完成、`Show()` 之前 | `IslandOnly`                                  | 无（窗口不可见） | 只订阅内容区指针源，尚未安装窗口消息回退                              |
| `Show()` 返回后                | `StartupFallback`                             | 窗口消息     | 安装 `WindowMessagePointerAdapter`；内容区仍订阅，但回退期收不到事件 |
| 首个内容区指针事件                   | 切换为 `IslandOnly`                              | 内容区指针源   | **先**停用并释放窗口消息回退，**再**用同一个控制器处理该事件                |
| 回退期发生窗口消息、且距显示 ≥ 1000 ms    | `FallbackHeld`                                | 窗口消息     | 回退继续安装；写一条 Warning；内容区仅作就绪探测                      |
| `FallbackHeld` 后内容区首个事件     | `IslandOnly`                                  | 内容区指针源   | 停用回退并处理该事件                                        |
| `Hide()`                    | `IslandOnly`                                  | 无        | 先 `controller.Reset()`，再停用回退、清空共享按键归属             |
| 再次 `Show()`                 | 若从未观测过内容区输入：`StartupFallback`；否则 `IslandOnly` | 同首行      | 重新安装回退（仅当从未观测）                                    |
| `Dispose` / 窗口关闭            | —                                             | 无        | 置 `_disposed`、停表、清空按键、停用回退；迟到事件被忽略                |

要点：



* **任意时刻只有一个路径在 “处理” 输入**。回退期窗口消息是唯一处理器；接管后内容区是唯一处理器；超时后窗口消息仍是唯一处理器，内容区只保留 “就绪探测” 订阅。物理上存在两路订阅，但不存在两路同时处理、各自维护交互状态的情况。

* **切换先停用、后处理**：`HandleIslandInput` 先调用 `_state.OnIslandInput()`，若要切换则 `DetachWindowFallback()`，再 `_controller.Process(input)`。因此切换事件本身不会被窗口消息再处理一遍。

* `Show`**&#x20;时立即安装回退**，而不是 “等多少毫秒后才认为就绪”。没有固定 `Thread.Sleep`，也没有用延迟伪装就绪。

* **超时策略**：1000 ms（约为实测空窗 180～240 ms 的 4 倍余量）。超时不是 “放弃输入”，而是把回退标记为长期路径并记录；Dock 不会进入无法交互状态。超时判定只在窗口消息真正到达时执行（事件驱动），因此不需要定时器、不需要跨线程访问窗口，也不会每帧轮询。

* **超时后为什么不拆掉回退**：如果 1000 ms 后内容区仍无事件，拆掉回退会让 Dock 只剩一个尚未就绪的路径，直接变成不可交互。保留回退、仅把内容区当成就绪探测，是 “不能永久无法交互” 和 “不能无限期两路处理” 之间的最小可靠折中；一旦内容区产生首个事件，仍然立即切换。

* **诊断**：`DockDiagnostics.InputPhase` 通过 `GetDisplayPhase` 只读换算，超过 1000 ms 时对外显示 `FallbackHeld`，但不会从其他线程改状态。

### 2.4 重复处理与事件顺序分析



| 风险                               | 处理方式                                                                                    | 证据                                                                                                                        |
| -------------------------------- | --------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------- |
| 同一次输入被两条路径各处理一次                  | 空窗内只有窗口消息到达，空窗后只有内容区到达；切换时已排队的窗口消息命中已清空的拦截器，不再进入状态机                                     | 阶段三点一消息跟踪 + 本阶段桌面集成测试（切换后 PostMessage 不再改变状态）                                                                             |
| 切换瞬间鼠标在 Dock 内                   | 首个内容区事件可能是 `Entered` 或 `Moved`；状态机都走 `MoveTo`，按坐标命中重建悬停                                 | `FirstIslandEventBeingMoveEstablishesHoverWithoutEnter`；30 次实机中接管发生在指针位于面板或留白内                                            |
| 切换瞬间按键按下                         | 两条路径共享 `DockButtonTrackerHolder`：回退期 `WM_*BUTTONDOWN` 写入归属，接管后的 `Released` 依据同一份归属判断左右键 | 3 个适配器级单测（右键按下→右键抬起、左键按下→左键抬起、离开清空后仍是左键）                                                                                  |
| 漏掉 Leave / Release / CaptureLost | 两个适配器都产生 `Leave` / `CaptureLost`；状态机 `Reset` 统一清空悬停、按下、拖动、右键；离开时同时清空共享归属                | `LeaveDuringHandoffCancelsPressAndLaterReleaseDoesNotInvoke`、`CaptureLostThroughIslandAfterFallbackPressResetsEverything` |
| 右键 / 左键顺序错误                      | 窗口消息路径直接由 `WM_*BUTTONDOWN/UP` 判键；内容区路径用 “按下时记录、抬起时按记录判断”，两键同时按下时以已松开的键为准                | `RightPressOnFallbackThenReleaseThroughIslandRequestsMenuOnce`、适配器级右键 / 左键单测                                              |
| 首个事件是 Move 而不是 Enter             | `DockInteractionState.MoveTo` 直接设置悬停并发布目标缩放                                             | `FirstIslandEventBeingMoveEstablishesHoverWithoutEnter`；实机 30 次均由 Move 接管                                                 |
| 关闭 / Dispose 后迟到事件               | `HandleIslandInput` / `HandleWindowInput` 先判 `_disposed`；释放顺序先退订内容区适配器，再停用回退            | 代码路径 + `Dispose` 单测 / 集成多次启动关闭                                                                                            |
| 切换时重复点击或错误 Hover                 | 一个控制器、一个状态机；`Process` 对同坐标 Move 去重；`OnHoverChanged` 按目标缩放去重；切换先停回退再处理事件                 | 30 次实机 0 重复点击；`MoveRepeatedAcrossPathsAtTheSamePositionIsProcessedOnce`                                                   |

**一个检查中发现的真实缺口（已修复）**：如果右键在回退期按下、抬起由内容区送达，原实现中内容区适配器的按键记录是空的，会把右键抬起当成左键抬起，导致菜单不出现且右键状态滞留。最终实现让两条路径共享按键归属，并在离开时清空；这属于本阶段范围内的输入一致性修复。

**实机对这个缺口的补充观察**：专项测试中，回退期按住左 / 右键后，即使 250 ms 或 700 ms 后在同一图标内微移，内容区指针源都没有产生事件，接管没有发生；按下与抬起都由回退路径完成，所以 “跨路径抬起” 在本机桥接行为下没有自然出现。共享按键归属是对未来桥接行为的防御，不代表已经在实机复现过该路径。

### 2.5 新增测试及结果



| 测试文件                                                                          | 数量       | 覆盖                                                                                                                                                                                                                                                                                                                                                                |
| ----------------------------------------------------------------------------- | -------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `tests/LeonWinDock.Dock.Tests/DockInputRoutingStateTests.cs`                  | 9        | Show 前只接受内容区事件；Show 启用回退；首个事件切换；超时只转换一次；超时后迟到事件仍能接管；Hide 复位并可重新启用；已观测后不再启用；诊断换算不改状态；Show 前超时无效                                                                                                                                                                                                                                                                    |
| `tests/LeonWinDock.Dock.Tests/DockInputHandoffTests.cs`                       | 9        | 跨路径同位置 Move 只处理一次；回退按下 + 内容区抬起只点击一次；右键同理只请求一次菜单；切换时离开取消按下且迟到抬起不点击；CaptureLost 复位；首个事件是 Move；右键 / 左键共享归属翻译；离开清空归属后仍是左键                                                                                                                                                                                                                                             |
| `tests/LeonWinDock.Platform.Windows.IntegrationTests/DockIntegrationTests.cs` | 3（本阶段新增） | `ShowingTheDockArmsTheStartupInputFallback`：Show 前无回退，Show 后回退安装、阶段为 `StartupFallback`，Hide 复位。`StartupFallbackHandlesWindowMessagesUntilIslandInputArrives`：真实窗口 + `PostMessage`，回退期移动 / 按下 / 抬起进入状态机，`HandleIslandInput` 后阶段变 `IslandOnly`、适配器卸下、后续投递消息不再处理。`ScaleAnimationCanBeRetargetedRepeatedlyAndStopsCleanly`：60 次连续替换 + 同目标 + 1 ms + 停止 + `SetScale` 收敛 |

Debug/Release 全量测试结果见第 5 节。

### 2.6 30 次真实启动测试

**方法**：每次启动 Release Shell，窗口一可见即在 0/40/80/120/160/200/240 ms 七个档位注入 “移动到图标 3 中心 + 物理点击”，统计首次悬停是否被处理、点击下标、重复点击、退出码、残留进程。随后单独做 5 次立即右键、5 次立即关闭。结果文件：`startup-Release.txt`，逐次日志 `startup-Release-1..30.log`。



| 注入延迟   | 次数     | 首次悬停被处理   | 一次正确点击（下标 3） | 悬停延迟范围        |
| ------ | ------ | --------- | ------------ | ------------- |
| 0 ms   | 5      | 5/5       | 5/5          | 0.6～12.2 ms   |
| 40 ms  | 5      | 5/5       | 5/5          | 0.6～1.2 ms    |
| 80 ms  | 5      | 5/5       | 5/5          | 0.2～0.6 ms    |
| 120 ms | 5      | 5/5       | 5/5          | 0.3～1.3 ms    |
| 160 ms | 5      | 5/5       | 5/5          | 0.4～0.9 ms    |
| 200 ms | 5      | 5/5       | 5/5          | 4.2～5.1 ms    |
| 240 ms | 5      | 5/5       | 5/5          | 4.3～4.9 ms    |
| **合计** | **30** | **30/30** | **30/30**    | 中位 **0.9 ms** |



* 重复点击：0；错误下标：0；退出失败：0；残留进程：0。

* 立即右键 5/5：每次 “请求右键菜单” 恰好 1 次，退出码 0，无残留。

* 立即关闭 5/5：退出码 0，无残留。

* 30 份日志全部出现 “已启用窗口消息临时回退”（30/30）；没有一次 “等待内容区指针输入已超过 1000 ms” 的 Warning（`FallbackHeld` 未在实机出现）。

* 接管时间（从窗口可见算起）：最小 199 ms、最大 941 ms、中位 818 ms。按档位看：


  * 0～160 ms 组：接管在 758～941 ms，即注入早已完成，接管实际由之后移出面板 / 点击留白产生；

  * 200 ms 组：接管 199～212 ms（个别略早于注入，因为光标本就在新窗口内）；

  * 240 ms 组：接管 237～256 ms。

    这说明 “接管时间” 是**首个内容区事件到达时间**，不是输入通道就绪时间；后者只能由首个事件观测。

**跨路径按键专项**（`crosshandoff.ps1`，结果 `crosshandoff-Release.txt`）：



* 左键 5 次、右键 5 次：启动瞬间按下，250 ms 时在同一图标内微移，330 ms 抬起。

* 结果：10/10 恰好一次正确动作（左键点击 5 或右键菜单 1 次），0 次错误动作，0 次重复，退出码 0，无残留。

* 10 次中均未出现 “接管早于动作” 的日志，说明按下与抬起都由回退处理；内容区在按住期间没有事件。

* 补充 3 次右键长按（700 ms 后微移、800 ms 抬起）：3/3 菜单恰好 1 次，同样没有接管（`crosshandoff-Release-hold700.txt`）。

### 2.7 小结

启动输入问题的主路径已在实机达成：窗口出现后 0～240 ms 内的移动、点击、右键、关闭都能被处理，且没有重复点击或状态残留。超时分支与真实跨路径抬起只有单测级证据，因此第 8 节把该项标为 “有条件通过”，不是 “完全通过”。



***

## 3. 动画连续性问题

### 3.1 原始实现的问题

阶段三点一的逐帧追踪显示：每次用一个新动画替换仍在运行的缩放动画，都会出现形态一致的 “交接帧”：前一帧约 400～750 个像素在变，停顿帧变化为 0，之后约 1100～1400 个像素在变。原实现：



```
var animation = _compositor.CreateVector3KeyFrameAnimation();
animation.Duration = duration;
animation.InsertKeyFrame(1f, new Vector3(targetScale, targetScale, 1f), _scaleEasing);
_visual.StartAnimation("Scale", animation);
previous?.Dispose();
```

只有 1f 关键帧，新动画的 0% 位置取合成器属性上的旧值 / 基础值；替换发生的这一帧里旧动画不再求值、新动画进度仍为 0，于是画面与上一帧完全相同。这不是 “Composition 系统必然产生停顿帧” 的证明，而是**替换时起点未显式定义**的结果。

### 3.2 试验过的方案（仓库外最小探针）

探针：`LeonDockProbe\AnimExperiment.cs`，两个色块在 1.0 / 1.3 之间交替缩放，时长 220/180 ms，窗口 TopMost 620×80 DIP；测量脚本 `animprobe.ps1`，与阶段三点一相同的 DwmFlush + GDI BitBlt 差分（stall = 前后都有变化但本帧差值为 0）。



| 方案                                                     | 60 ms 周期      | 110 ms 周期                        | 190 ms 周期                  | 结论              |
| ------------------------------------------------------ | ------------- | -------------------------------- | -------------------------- | --------------- |
| baseline（原实现，立即释放旧动画）                                  | 83 / 84 stall | 27 stall（3 s 窗口）；46 / 45（5 s 窗口） | 26 / 26 stall              | 每次替换一个停顿帧，稳定复现  |
| keep（不释放旧动画）                                           | —             | 46 / 45 stall                    | —                          | 与释放无关，无效        |
| implicit（`ImplicitAnimationCollection` + `FinalValue`） | —             | 45 / 46 stall                    | —                          | 无效              |
| **explicit（按自身时钟和缓动推算当前值，写入 0f 起点关键帧）**                | **0 / 0**     | **0 / 0**，P95 6.66/6.70 ms       | **0 / 0**，P95 6.69/6.72 ms | 稳定消除停顿          |
| explicitkeep（显式起点 + 不释放旧动画）                            | —             | 0 / 0，P95 6.76/6.68 ms           | —                          | 进一步证明停顿与旧对象释放无关 |

补充：190 ms 周期下 baseline 与 explicit 都会出现与切换次数相同的 `jumpFrames`（差值形态约 `[410,698,412]`）。这是动画已经结束、下一次切换从静止重新起步的正常快速段，不是停顿帧；显式方案没有把它变成停顿。

### 3.3 最终采用的方案

采用 **explicit（显式起点关键帧 + 时间线推算）**：

新增 `src/LeonWinDock.Platform.Windows/Composition/ScaleAnimationTimeline.cs`：



* `Evaluate(from, to, elapsedMs, durationMs)`：`progress <= 0` 返回 `from`；`>= 1` 返回 `to`；零时长直接返回 `to`。

* `Ease(progress)`：对 `CubicBezier(0.2, 0.9, 0.3, 1)` 的 x (t) 做 40 次二分反解，再取 y (t)；与合成器使用的曲线一致。

`CompositionVisualNode.StartScaleAnimation` 改为：



1. `CurrentScale()`：没有动画时取 `_visual.Scale.X`；有动画时按 `Stopwatch` 时间戳、`_scaleAnimationFrom/To/Duration` 用时间线求值。

2. 新动画写入 `InsertKeyFrame(0f, current)` 和 `InsertKeyFrame(1f, target, _scaleEasing)`。

3. `StartAnimation("Scale", animation)`；旧动画仍立即 `Dispose`（实验已证明释放不是停顿原因）。

4. 记录新的起始时间、起止值与时长；`ReleaseScaleAnimation` 清零时长。

公开签名、动画时长选择（90/160/180/220 ms）、缓动曲线、由合成器驱动的方式都没有改变；没有引入 UI 线程逐帧更新，也没有新增每帧对象。

### 3.4 为什么选择该方案



* **视觉连续性**：新动画第一帧就是替换瞬间正在显示的值，不再重复旧值。

* **高频切换稳定**：60/110/190 ms 三种周期均为 0 stall；正式 Dock reverse 场景 Release/Debug 各 3 次，长帧均为 0。

* **开销最小**：每次启动只多一个 0f 关键帧和一次纯函数求值（40 次二分），不增加每帧回调、不增加合成对象数量；旧动画仍然立即释放，不会积累。

* **不影响输入状态机**：时间线只在 `CompositionVisualNode` 内使用，不读输入状态、不改状态机。

* **不破坏最终状态**：1f 仍是目标关键帧，动画结束后保持目标值；`StopScaleAnimation` 仍把缩放设为 1。

### 3.5 资源释放与生命周期



* 旧动画：`StartAnimation` 后立即 `previous?.Dispose()`；实验证明这与停顿无关，保留立即释放可以避免高频重定向时对象堆积。

* 缓动对象：每个节点惰性创建一个 `_scaleEasing`，`Dispose` 时释放并置空。

* 关键帧动画：`ReleaseScaleAnimation` 统一 `StopAnimation("Scale")` + `Dispose`；`StopScaleAnimation`、`SetScale`、`Dispose` 都走这条路径。

* 时间线状态：`_scaleAnimationStartedAt`、`_scaleAnimationFrom/To/Duration` 只描述当前动画；停止时清零时长，`CurrentScale()` 在没有动画时回落到属性基础值，不会读到过期时间线。

### 3.6 新增测试及结果



| 测试                                                                            | 数量          | 覆盖                                                                                                   |
| ----------------------------------------------------------------------------- | ----------- | ---------------------------------------------------------------------------------------------------- |
| `tests/LeonWinDock.Platform.Windows.Tests/ScaleAnimationTimelineTests.cs`     | 7           | 两端端点；超出区间钳制；区间内单调；`Ease` 端点；`Ease` 单调且缓出；半程值落在 0.75～0.98；零时长直达目标                                     |
| `DockIntegrationTests.ScaleAnimationCanBeRetargetedRepeatedlyAndStopsCleanly` | 1（桌面）       | 真实合成对象上 60 次交替替换（220/180 ms），每次替换后仍有动画；同目标重复、1 ms 极短时长；`StopScaleAnimation` 后不再有动画；`SetScale` 后不残留动画 |
| 仓库外探针                                                                         | 5 组策略 × 多周期 | 见 3.2                                                                                                |

**最终视觉状态**：`verify.ps1` 在 Release/Debug 各跑一轮，悬停 700 ms 后截图（`shots/v-hover3.png`：仅图标 3 放大，其余 7 个原尺寸；`v-sweep-6.png`：仅图标 6 放大），离开后 `v-leave.png` 全部恢复。由于 `visual.Scale` getter 只返回基础值，最终状态是像素 / 截图证据，不是 API 读回断言。



***

## 4. 性能测试

### 4.1 测试环境



| 项目              | 值                                                                    |
| --------------- | -------------------------------------------------------------------- |
| 机器              | AMD Ryzen 9 9955HX，16 核 / 32 逻辑核                                     |
| GPU             | NVIDIA GeForce RTX 5060 Laptop GPU（驱动 32.0.16.2124）+ AMD Radeon 610M |
| 显示器             | 2560×1600，165 Hz，单屏                                                  |
| DPI             | 125%（Dock 窗口 775×100 像素 = 620×80 DIP）                                |
| 系统              | Windows 11 家庭版 10.0.26300                                            |
| .NET SDK        | 10.0.404                                                             |
| Windows App SDK | 2.7.0                                                                |
| 测试框架            | xUnit 2.9.3                                                          |
| 配置              | Release 与 Debug 分开测量                                                 |

### 4.2 测量工具与限制



* 工具：`perf.ps1`（临时工具，仓库外）使用 `DwmFlush` 节拍循环，每拍对 Dock 窗口整块做 32bpp GDI `BitBlt`，逐像素差分，记录 “有可见像素变化” 的时间戳。

* 帧间隔：相邻两次可见更新的间隔（只统计 ≤ 120 ms）；长帧：间隔 ≥ 1.5 倍刷新间隔（165 Hz 下 ≥ 9.09 ms）。

* CPU：进程累计 CPU 毫秒 / 场景时长，换算为 “占单核百分比”。

* GPU：`\GPU Engine(*)\Utilization Percentage` 按进程 pid 实例求和，1 秒采样；它是引擎利用率合计，不是 GPU 执行时间。

* 工作集 / 私有内存 / 线程数：场景结束时读取。

* **限制**：


  * 只测 “窗口区域可见像素变化” 的时间间隔，不等于 GPU 实际执行时间，也不等于显示器 Present 延迟；

  * 像素量化可能把亚像素变化算作 “无变化”；没有可见变化的帧测不到；

  * 单屏、单机、单一次运行序列；CPU/GPU 为单次采样，不适合做小幅差异的显著性比较；

  * Debug 日志量更大，Debug 数据只作对照，不能代替 Release。

一次 Release 批量测量在 hover 阶段因临时探针采样线程的 `ObjectDisposedException` 退出（产品进程未崩溃；残留的 Dock 已通过右键正常关闭），随后按 “两场景一批” 重跑。最终表格全部来自重跑后的 `stage32-Release-a/b/c` 与 `stage32-Debug-a/b/c`、`stage32-Debug-idle`。

### 4.3 Release 测量数据（每场景 3 次）



| 场景      | 次数 | 可见变化帧 | P50  | P95  | P99  | 最大    | 长帧 | CPU ms（占单核）  | GPU 引擎合计 | 工作集     |
| ------- | -- | ----- | ---- | ---- | ---- | ----- | -- | ------------ | -------- | ------- |
| idle    | 1  | 0     | —    | —    | —    | —     | 0  | 16（0.16%）    | 0%       | 90.7 MB |
| idle    | 2  | 0     | —    | —    | —    | —     | 0  | 0（0%）        | 0%       | 90.7 MB |
| idle    | 3  | 0     | —    | —    | —    | —     | 0  | 0（0%）        | 0%       | 90.6 MB |
| hover   | 1  | 301   | 6.04 | 6.62 | 6.99 | 7.13  | 0  | 234（3.90%）   | 0.41%    | 92.5 MB |
| hover   | 2  | 301   | 6.07 | 6.62 | 6.86 | 7.30  | 0  | 203（3.38%）   | 0.41%    | 93.5 MB |
| hover   | 3  | 301   | 6.05 | 6.62 | 6.92 | 7.96  | 0  | 297（4.94%）   | 0.42%    | 95.4 MB |
| sweep8  | 1  | 822   | 6.04 | 6.63 | 6.85 | 7.71  | 0  | 969（19.37%）  | 3.05%    | 96.6 MB |
| sweep8  | 2  | 824   | 6.05 | 6.61 | 6.89 | 7.23  | 0  | 859（17.17%）  | 3.06%    | 97.2 MB |
| sweep8  | 3  | 823   | 6.05 | 6.62 | 6.93 | 12.09 | 1  | 859（17.17%）  | 3.00%    | 98.2 MB |
| sweep   | 1  | 987   | 6.05 | 6.64 | 6.94 | 7.56  | 0  | 1156（19.27%） | 1.76%    | 98.7 MB |
| sweep   | 2  | 987   | 6.05 | 6.68 | 6.88 | 8.41  | 0  | 1250（20.83%） | 1.73%    | 95.6 MB |
| sweep   | 3  | 987   | 6.04 | 6.72 | 6.90 | 7.31  | 0  | 1000（16.66%） | 1.74%    | 95.7 MB |
| reverse | 1  | 822   | 6.05 | 6.64 | 6.87 | 8.88  | 0  | 859（17.18%）  | 2.70%    | 96.2 MB |
| reverse | 2  | 823   | 6.05 | 6.61 | 6.84 | 7.25  | 0  | 688（13.75%）  | 2.65%    | 96.5 MB |
| reverse | 3  | 824   | 6.04 | 6.62 | 6.83 | 8.21  | 0  | 641（12.80%）  | 2.75%    | 96.8 MB |
| jitter  | 1  | 823   | 6.03 | 6.77 | 6.91 | 7.12  | 0  | 922（18.42%）  | 1.53%    | 98.9 MB |
| jitter  | 2  | 823   | 6.03 | 6.74 | 6.92 | 7.40  | 0  | 828（16.56%）  | 1.51%    | 96.0 MB |
| jitter  | 3  | 824   | 6.05 | 6.74 | 7.08 | 8.16  | 0  | 1141（22.79%） | 1.52%    | 95.3 MB |

DwmFlush 节拍：三次批次的调用数均为 165 / 秒，中位 6.04～6.07 ms。

### 4.4 Debug 对照（每场景 3 次）



| 场景      | 次数 | 可见变化帧 | P50  | P95  | P99  | 最大    | 长帧 | CPU ms（占单核）  | GPU 引擎合计 | 工作集     |
| ------- | -- | ----- | ---- | ---- | ---- | ----- | -- | ------------ | -------- | ------- |
| idle    | 1  | 0     | —    | —    | —    | —     | 0  | 0（0%）        | 0%       | 90.0 MB |
| idle    | 2  | 0     | —    | —    | —    | —     | 0  | 0（0%）        | 0%       | 90.0 MB |
| idle    | 3  | 0     | —    | —    | —    | —     | 0  | 0（0%）        | 0%       | 90.0 MB |
| hover   | 1  | 301   | 6.05 | 6.62 | 6.94 | 7.08  | 0  | 219（3.65%）   | 0.41%    | 96.9 MB |
| hover   | 2  | 300   | 6.05 | 6.70 | 6.96 | 12.60 | 1  | 219（3.64%）   | 0.41%    | 97.0 MB |
| hover   | 3  | 301   | 6.05 | 6.63 | 6.82 | 6.95  | 0  | 219（3.64%）   | 0.40%    | 97.1 MB |
| sweep8  | 1  | 822   | 6.04 | 6.59 | 6.79 | 7.16  | 0  | 953（19.05%）  | 3.01%    | 96.3 MB |
| sweep8  | 2  | 823   | 6.04 | 6.59 | 6.80 | 7.73  | 0  | 812（16.25%）  | 3.01%    | 97.1 MB |
| sweep8  | 3  | 823   | 6.05 | 6.62 | 6.92 | 9.17  | 1  | 922（18.43%）  | 2.96%    | 98.1 MB |
| sweep   | 1  | 988   | 6.05 | 6.71 | 7.04 | 7.73  | 0  | 1031（17.17%） | 1.72%    | 98.5 MB |
| sweep   | 2  | 987   | 6.04 | 6.69 | 6.90 | 7.81  | 0  | 891（14.84%）  | 1.73%    | 95.5 MB |
| sweep   | 3  | 988   | 6.04 | 6.68 | 6.88 | 8.47  | 0  | 1188（19.77%） | 1.74%    | 95.5 MB |
| reverse | 1  | 822   | 6.03 | 6.65 | 6.96 | 8.56  | 0  | 812（16.25%）  | 2.74%    | 95.7 MB |
| reverse | 2  | 823   | 6.04 | 6.61 | 6.80 | 8.48  | 0  | 672（13.44%）  | 2.73%    | 96.3 MB |
| reverse | 3  | 823   | 6.05 | 6.59 | 6.75 | 8.45  | 0  | 688（13.74%）  | 2.75%    | 96.5 MB |
| jitter  | 1  | 824   | 6.05 | 6.71 | 6.90 | 7.27  | 0  | 1250（24.98%） | 1.51%    | 98.6 MB |
| jitter  | 2  | 824   | 6.05 | 6.79 | 6.97 | 9.00  | 0  | 938（18.73%）  | 1.53%    | 95.4 MB |
| jitter  | 3  | 823   | 6.03 | 6.79 | 7.01 | 9.53  | 1  | 891（17.81%）  | 1.51%    | 94.8 MB |

说明：Debug 第一次空闲批次的首个 run 捕获了 Dock 启动后的初始渲染 / 输入过渡（292 个变化帧、65 次悬停转换、P99 24.25 ms、最大 117 ms），不能代表稳态空闲；随后单独做了 4 次干净空闲测量（均 0 变化帧），表中取前 3 次。Release 的 3 次空闲均为 0 变化帧。

### 4.5 与阶段三点一数据的比较（Release reverse）



| 指标        | 阶段三点一                                   | 阶段三点二                                      |
| --------- | --------------------------------------- | ------------------------------------------ |
| 切换次数      | 47 / 47 / 47                            | 47 / 47 / 47                               |
| P50       | 6.09 / 6.06 / 6.06 ms                   | 6.05 / 6.05 / 6.04 ms                      |
| P95       | **11.64 / 11.90 / 11.59 ms**            | **6.64 / 6.61 / 6.62 ms**                  |
| P99       | **12.72 / 12.68 / 12.57 ms**            | **6.87 / 6.84 / 6.83 ms**                  |
| 最大        | 13.41 / 12.97 / 12.81 ms                | 8.88 / 7.25 / 8.21 ms                      |
| 长帧（≥1.5×） | **45 / 45 / 45**                        | **0 / 0 / 0**                              |
| CPU       | 672 / 703 / 625 ms（13.4 / 14.1 / 12.5%） | 859 / 688 / 641 ms（17.18 / 13.75 / 12.80%） |
| GPU 引擎合计  | 2.72 / 2.77 / 2.78%                     | 2.70 / 2.65 / 2.75%                        |

其他场景对照：



* hover：3.1 P95 6.68/6.61/6.59，长帧 0；3.2 P95 6.62/6.62/6.62，长帧 0。

* sweep8：3.1 长帧 2/1/1，P95 6.66/6.69/6.64；3.2 长帧 0/0/1（第 3 次 1 个 12.09 ms 孤立帧），P95 6.63/6.61/6.62。

* sweep：3.1 长帧 8/7/7；3.2 长帧 0/0/0，P95 6.64/6.68/6.72。

* Debug reverse：3.1 P95 11.72、P99 12.54、长帧 45；3.2 P95 6.65/6.61/6.59、P99 6.96/6.80/6.75、长帧 0/0/0。

**解读**：



* reverse 的 P95 从约两个帧间隔降到一个帧间隔，P99 和最大间隔也回到刷新节拍附近，长帧从每次 45 个降为 0，且 Release/Debug 一致。这不是 “采样变快”，可见变化帧数量与阶段三点一相近（约 822～824），说明每个切换仍然产生了可见变化，只是不再有交接停帧。

* sweep8/sweep 的小幅长帧下降与阶段三点一 “交接帧被其他动画掩盖” 的解释一致；3.2 仍有个别孤立长帧（非系统性）。

* CPU 单次样本有涨有落（reverse 641～859 ms，3.1 为 625～703 ms），没有稳定的方向性上升；GPU 基本持平（2.65～2.75% vs 2.72～2.78%）。

* 线程数在 25～33 之间波动（空闲收尾为 27～31），未观察到跨场景单调增长；30 次连续启动关闭后无残留进程。

### 4.6 性能结论

Release/Debug reverse 各 3 次均为 0 长帧，P95/P99 回到单帧节拍，未观察到系统性停顿帧；其他场景保持阶段三点一的水平，个别单帧超出 1.5× 阈值，但不成模式。就 “动画被新动画替换时的连续帧” 这一目标，性能证据支持通过。测量方法的限制见 4.2，不能把这些数字解释为 GPU 执行时间或显示器 Present 延迟。



***

## 5. 构建和测试结果



| 步骤                                       | 结果                                          |
| ---------------------------------------- | ------------------------------------------- |
| `dotnet restore LeonWinDock.sln`         | 成功；11/12 项目已是最新，`LeonWinDock.Settings` 完成还原 |
| Debug Build（`dotnet build -c Debug`）     | **成功，0 Warning，0 Error**                    |
| Release Build（`dotnet build -c Release`） | **成功，0 Warning，0 Error**                    |
| Debug Tests（解决方案构建产物，`--no-build`）       | **118 passed / 0 failed / 0 skipped**       |
| Release Tests（同上）                        | **118 passed / 0 failed / 0 skipped**       |

分项目：



| 测试程序集                                           | Debug           | Release         |
| ----------------------------------------------- | --------------- | --------------- |
| `LeonWinDock.Core.Tests`                        | 1 passed        | 1 passed        |
| `LeonWinDock.Platform.Windows.Tests`            | 8 passed        | 8 passed        |
| `LeonWinDock.Dock.Tests`                        | 92 passed       | 92 passed       |
| `LeonWinDock.Platform.Windows.IntegrationTests` | 17 passed       | 17 passed       |
| **合计**                                          | **118 / 0 / 0** | **118 / 0 / 0** |



* 实际执行的桌面集成测试：**17 个**，全部为 `[DesktopFact]`，在真实桌面会话执行，0 skipped（IntegrationTests 总耗时约 2 秒）。

* 测试数量变化：阶段三点一 90 个 → 本阶段 118 个。Dock.Tests 74 → 92（+9 路由、+9 交接），Platform.Windows.Tests 1 → 8（+7 时间线），IntegrationTests 14 → 17（+3 桌面）。

* 未删除、未跳过、未弱化任何原有测试；未升级测试框架。

说明：解决方案构建为 x64 平台，测试产物在 `tests\<项目>\bin\x64\<配置>\...`；`dotnet test --no-build` 必须先执行解决方案构建，否则会跑到旧二进制。



***

## 6. 文件修改清单

### 6.1 新增文件



| 文件                                                                        | 目的                                                                       |
| ------------------------------------------------------------------------- | ------------------------------------------------------------------------ |
| `src/LeonWinDock.Dock/DockInputRouting.cs`                                | 启动期输入阶段（`IslandOnly/StartupFallback/FallbackHeld`）、纯状态机、协同器、超时与日志、共享按键归属 |
| `src/LeonWinDock.Platform.Windows/Composition/ScaleAnimationTimeline.cs`  | 缩放动画时间线求值（与 `CubicBezier(0.2,0.9,0.3,1)` 一致）                             |
| `tests/LeonWinDock.Dock.Tests/DockInputRoutingStateTests.cs`              | 9 个路由状态单测                                                                |
| `tests/LeonWinDock.Dock.Tests/DockInputHandoffTests.cs`                   | 9 个交接语义单测（含 3 个共享按键归属测试）                                                 |
| `tests/LeonWinDock.Platform.Windows.Tests/ScaleAnimationTimelineTests.cs` | 7 个时间线单测                                                                 |

### 6.2 修改文件



| 文件                                                                            | 修改目的                                                                                          |
| ----------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------- |
| `src/LeonWinDock.Dock/DockPointerAdapters.cs`                                 | 新增共享按键归属容器；两个适配器新增 internal 委托构造重载，只解码 / 换算不决定路由；离开时清空按键归属                                    |
| `src/LeonWinDock.Dock/DockModule.cs`                                          | 新增 `_inputRouting`；默认模式接线协同器与内容区适配器；`Show/Hide` 钩子；释放顺序；诊断字段填充                                |
| `src/LeonWinDock.Dock/DockDiagnostics.cs`                                     | 新增 `InputPhase`、`IsWindowMessageFallbackActive`、`IslandInputObserved`                         |
| `src/LeonWinDock.Platform.Windows/Composition/CompositionVisualNode.cs`       | `StartScaleAnimation` 显式 0f 起点关键帧 + 时间线跟踪；`ReleaseScaleAnimation` 清零时长                        |
| `src/LeonWinDock.Platform.Windows/LeonWinDock.Platform.Windows.csproj`        | 增加 `<InternalsVisibleTo Include="LeonWinDock.Platform.Windows.Tests" />`，供时间线单测访问 internal 类型 |
| `tests/LeonWinDock.Platform.Windows.IntegrationTests/DockIntegrationTests.cs` | 新增 3 个桌面测试；补 `GetDpiForWindow` P/Invoke                                                       |

### 6.3 文档与依赖



* 文档变化：**新增本报告**；`docs/` 下既有 10 个文件未修改、未覆盖、未重命名。

* 依赖变化：**无**。未改 `Directory.Packages.props`、未升级 .NET/ Windows App SDK /xUnit、未引入第三方动画库。

* 仓库外临时工具（非交付物）：`LeonDockProbe\AnimExperiment.cs`、`Program.cs`（`--anim`）、`animprobe.ps1`、`startup30.ps1`、`crosshandoff.ps1`、`perf.ps1`（新增 jitter）、`DockProbe.ps1`（新增按键注入）、`taskbar-shot.ps1`、`analyze-startup.ps1`。



***

## 7. Git 状态



* 当前分支：`main`

* HEAD：`165d25b chore: 初始化仓库并导入项目规则与 AI 开发助手配置包`

* 开始前与结束后的 `git status --short -b` 一致：



```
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



* 本阶段没有执行 `git add`、`git commit`、`git reset`、`git clean`、`git stash`，没有提交。

* 由于源码、测试和文档都处于未跟踪状态，`git diff` 为空**不代表**没有改动。仓库没有为本阶段提供可区分的已跟踪基线，因此无法用 Git 精确统计 “本阶段新增 / 修改行数”；第 6 节的文件清单来自实际操作记录，不是 Git 差异统计。

* 工作区未被覆盖或删除的文件：`docs/` 下阶段二、阶段二修正、阶段三、阶段三点一以及工具链 / 环境 / 初始化报告均保留；`.NET SDK`、NuGet 版本、`Directory.Build.props`、`Directory.Packages.props` 未改。



***

## 8. 阶段结论

### 8.1 启动输入问题：**有条件通过**



* 主路径实机达成：30/30 首次输入被处理、30/30 一次正确点击、0 重复点击、0 错误下标、0 退出失败、0 残留；5/5 立即右键、5/5 立即关闭正常；窗口出现后 0～240 ms 的注入全部被处理。

* 统一状态机仍是唯一入口；回退只用于启动阶段；首个内容区事件后回退被停用；切换后投递的窗口消息不再进入状态机（桌面集成测试）。

* 条件：`FallbackHeld`（1000 ms 超时）只在单测中覆盖，30 次实机没有触发；真实 “回退期按下、接管后抬起” 的跨路径事件没有出现（按住期间内容区不产生事件），共享按键归属的实机级证据缺失。

### 8.2 动画连续性问题：**通过**



* 最小实验：显式起点关键帧在 60/110/190 ms 周期均 0 stall；“不释放旧动画”“隐式动画集合” 仍为 45～46 stall，说明停顿与旧对象释放无关。

* 正式 Dock：Release reverse 3 次长帧 0/0/0（阶段三点一 45/45/45），P95 6.61～6.64 ms（阶段三点一 11.59～11.90 ms），P99 6.83～6.87 ms；Debug reverse 同样 0/0/0。

* 最终状态：悬停截图显示仅目标图标放大，离开后恢复；`StopScaleAnimation`/`SetScale` 有单测。限制是 Composition getter 不提供动画中 / 结束后的实际 Scale，因此没有 API 读回断言。

### 8.3 性能验证：**通过**



* Release/Debug 六场景各 3 次完整采集，数据可追溯；reverse 达到目标，其他场景无系统性退化。

* 条件性说明：个别非 reverse 场景出现 1 个孤立长帧（12.09/12.60/9.17/9.53 ms），不成模式；CPU 单次样本波动，未做统计显著性检验；只覆盖单机单屏。

### 8.4 阶段三点二整体：**有条件通过**

两个目标的核心行为都已在真实桌面达成，且没有引入新的重复输入、错误点击、动画对象泄漏或可测量的性能退化。扣留 “完全通过” 的原因只有验证边界：超时分支与真实跨路径按键抬起仅单测覆盖，最终缩放值没有 API 读回手段，性能只覆盖单机单屏。若这些边界在后续阶段需要实机级证据，应优先补做，而不是继续扩展功能。



***

## 附录：数据与工具路径



* 启动输入：`C:\Users\10704\AppData\Local\Temp\LeonDockProbe\startup-Release.txt`，逐次日志 `startup-Release-1..30.log`。

* 跨路径按键：`crosshandoff-Release.txt`、`crosshandoff-Release-hold700.txt`。

* Release 性能：`stage32-Release-a`（idle/hover）、`stage32-Release-b`（sweep8/sweep）、`stage32-Release-c`（reverse/jitter）。

* Debug 性能：`stage32-Debug-a`（idle/hover）、`stage32-Debug-b`（sweep8/sweep）、`stage32-Debug-c`（reverse/jitter）、`stage32-Debug-idle`（干净空闲补充）。

* 动画策略实验：`anim-screen1.txt`、`anim-p60.txt`、`anim-p190.txt`、`anim-smoke.txt`。

* 动画修复后的 Debug 冒烟：`fix-smoke`（reverse 长帧 0，早于最终按键归属加固，仅作补充）。

* 截图：`shots\v-idle.png`、`v-hover0.png`、`v-hover3.png`、`v-leave.png`、`v-sweep-out.png`、`v-sweep-6.png`、`v32-taskbar.png`。

* 脚本：`perf.ps1`、`startup30.ps1`、`crosshandoff.ps1`、`animprobe.ps1`、`DockProbe.ps1`、`taskbar-shot.ps1`、`analyze-startup.ps1`。

* 路径根：`C:\Users\10704\AppData\Local\Temp\LeonDockProbe\`（仓库外临时工具，不属于交付物）。