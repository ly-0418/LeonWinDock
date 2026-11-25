# LeonWinDock 阶段二测试修正报告

**修正主题**：集成测试 Skip 机制规范化
**仓库**：`D:\MyProjects\LeonWinDock`
**分支 / 基线**：`main` / `165d25b`
**修正日期**：2026-11-25
**修正范围**：仅 `tests/LeonWinDock.Platform.Windows.IntegrationTests` 的测试源码（新增 1 个文件，修改 2 个文件）

---

## 一、原有问题及原因

### 现象

`LeonWinDock.Platform.Windows.IntegrationTests` 中的 7 个桌面集成测试，方法体开头都是同一段守卫：

```csharp
[Fact]
public void HostCreatesWindowAndClosesThroughMessageLoop()
{
    if (!DesktopTestRunner.DesktopSessionAvailable)
    {
        return;
    }

    DesktopTestRunner.Run(() => { /* 原测试逻辑 */ });
}
```

涉及方法共 7 个：

| 测试类 | 方法 |
| --- | --- |
| `NativeWindowIntegrationTests` | `HostCreatesWindowAndClosesThroughMessageLoop` |
| `NativeWindowIntegrationTests` | `DestroyIsIdempotent` |
| `NativeWindowIntegrationTests` | `WindowRejectsAccessFromAnotherThread` |
| `CompositionIntegrationTests` | `AttachesVisualTreeAndDetaches` |
| `CompositionIntegrationTests` | `RepeatedAttachToSameWindowIsIdempotent` |
| `CompositionIntegrationTests` | `InvalidHandleFailsAndLeavesHostReusable` |
| `CompositionIntegrationTests` | `ZeroHandleIsRejected` |

### 问题

桌面会话不可用时，测试方法直接 `return`，方法正常结束、没有任何断言失败，xUnit 把它统计为 **Passed**。结果是：

- CI 或测试报告里 7 个测试显示全部通过，但实际一条用例都没有执行；
- 无法从统计数字上区分“真正执行并通过”与“未执行”；
- 该问题已记录在 `docs/LeonWinDock阶段二报告.md`「八、未解决问题与风险」第 6 条，本次修正即处理该条。

### 原因

xUnit 2.x 的执行引擎没有内置的运行时动态跳过能力，原实现为了在没有桌面会话的 CI 上不报错，用了最简单的提前返回，从而把“未执行”伪装成了“通过”。

---

## 二、采用的 xUnit Skip 实现方式及原因

### 当前版本

| 包 | 版本 | 来源 |
| --- | --- | --- |
| `xunit` | 2.9.3 | `Directory.Packages.props` 集中管理 |
| `xunit.runner.visualstudio` | 2.8.2 | 同上 |
| `Microsoft.NET.Test.Sdk` | 18.12.0 | 同上 |

本次**未升级** xUnit，**未引入**任何第三方测试框架或 `SkippableFact` 之类的包。

### 可选写法核实

在仓库外建了一个临时探针项目（`%TEMP%\LeonSkipProbe`，包版本与 SDK 固定方式和仓库一致：xunit 2.9.3 / runner 2.8.2 / Test.Sdk 18.12.0 / SDK 10.0.404），对两种候选写法做了反射、编译和实跑：

| 候选写法 | 探针实跑结果 | 结论 |
| --- | --- | --- |
| 自定义 `FactAttribute` 子类，在构造函数里设置 `Skip` | **Skipped**（测试体未执行，体内故意放的 `Assert.Fail` 没有触发） | 可用 |
| 测试体内 `throw Xunit.Sdk.SkipException.ForSkip(...)` | **Failed** | 不可用 |
| 普通测试 | Passed | 基线正常 |

探针统计：Total 3 / Passed 1 / Failed 1 / Skipped 1。

说明：`Xunit.Sdk.SkipException` 在 xunit.assert 2.9.3 中是 public 类型（命名空间为 `Xunit.Sdk`），但随包自带的 v2 执行引擎不把它当作跳过，而是当作测试失败；`Xunit.Sdk.DynamicSkipToken` 则是 internal。所以**运行时抛异常的方式在当前版本不可行**。

### 采用方案

新增自定义特性 `DesktopFactAttribute`，继承 `FactAttribute`，在构造阶段判断桌面会话是否可用，不可用时设置 `Skip`：

```csharp
internal sealed class DesktopFactAttribute : FactAttribute
{
    internal const string UnavailableSkipReason = "需要可交互桌面会话（当前为非交互环境或会话 0）。";

    public DesktopFactAttribute()
    {
        if (!DesktopTestRunner.DesktopSessionAvailable)
        {
            Skip = UnavailableSkipReason;
        }
    }
}
```

选择原因：

1. 这是当前版本下经实测能被框架记为 Skipped 的写法，不需要升级或引入依赖；
2. 判定条件仍复用 `DesktopTestRunner.DesktopSessionAvailable`，没有新增第二套“桌面是否可用”的判断；
3. 桌面会话可用时不设置 `Skip`，测试按原逻辑执行，覆盖范围不变。

### 固有限制（如实说明）

`Skip` 的求值时机是**测试发现阶段**（每个测试程序集发现时求值一次），不是测试体内。发现与执行由同一个 testhost 进程完成，继承相同的会话和窗口站，因此判定结果一致。它不能处理“发现之后进程才失去桌面会话”的情况，这种情形在 `dotnet test` 与 VS 测试资源管理器的实际运行方式下不会出现。

---

## 三、修改的文件

| 文件 | 变更类型 | 内容 |
| --- | --- | --- |
| `tests/LeonWinDock.Platform.Windows.IntegrationTests/DesktopFactAttribute.cs` | 新增 | 自定义 `DesktopFactAttribute`（见上文代码） |
| `tests/LeonWinDock.Platform.Windows.IntegrationTests/NativeWindowIntegrationTests.cs` | 修改 | 3 处 `[Fact]` → `[DesktopFact]`；删除 3 处 `if (!DesktopSessionAvailable) return;` 守卫；测试体与断言未改 |
| `tests/LeonWinDock.Platform.Windows.IntegrationTests/CompositionIntegrationTests.cs` | 修改 | 4 处 `[Fact]` → `[DesktopFact]`；删除 4 处同样的守卫；测试体与断言未改 |

**未修改**（逐一核对过修改时间）：

- `DesktopTestRunner.cs`（2026-11-24 21:47，未动）——`DesktopSessionAvailable` 仍是唯一的判定来源；
- `LeonWinDock.Platform.Windows.IntegrationTests.csproj`（2026-11-24 21:47，未动）——无需任何项目配置改动；
- `Directory.Packages.props`、`Directory.Build.props`、`global.json`、`LeonWinDock.sln`；
- `src/` 下的 Windowing、Composition、Shell、Dock、TopBar、Settings 等全部项目；
- `docs/` 下已有的 7 份文档。

---

## 四、修改前后的行为区别

| 场景 | 修改前 | 修改后 |
| --- | --- | --- |
| 桌面会话可用 | 7 个测试执行，Passed | **完全相同**：7 个测试执行，Passed，Skipped 0 |
| 桌面会话不可用 | 方法体立即 `return`，统计为 Passed 7 / Skipped 0（实际未执行） | 发现阶段设置 `Skip`，统计为 Passed 0 / Skipped 7，并带跳过原因 |
| 测试体逻辑与断言 | — | 未改动 |
| 测试覆盖范围 | — | 未降低：可用时执行的测试与修改前一致 |
| 窗口 / Composition 被测代码 | — | 未涉及 |

---

## 五、构建与测试结果

### 环境

- Windows 11 10.0.26300 x64，.NET SDK 10.0.404（由 `global.json` 固定），Windows SDK 10.0.26100.0；
- 本机处于**可交互桌面会话**：`Environment.UserInteractive = True`，`SessionId = 1`。因此本次运行验证的是“桌面会话可用”分支，桌面集成测试应当实际执行而不是跳过。

### 构建

| 命令 | 结果 |
| --- | --- |
| `dotnet restore LeonWinDock.sln` | 11 个项目全部还原成功 |
| `dotnet build LeonWinDock.sln -c Debug`（`--no-restore`） | 成功，**0 警告 0 错误**，耗时 7.55 s |
| `dotnet build LeonWinDock.sln -c Release`（`--no-restore`） | 成功，**0 警告 0 错误**，耗时 6.16 s |

说明：构建命令带了 `--no-restore`，因为上一步已对整个解决方案执行还原；两步合计等价于依次执行 `dotnet restore` 与两个配置的 `dotnet build`。

### 测试（`dotnet test`，解决方案级别）

| 测试项目 | Passed | Failed | Skipped | Total |
| --- | --- | --- | --- | --- |
| `LeonWinDock.Core.Tests` | 1 | 0 | 0 | 1 |
| `LeonWinDock.Platform.Windows.Tests` | 1 | 0 | 0 | 1 |
| `LeonWinDock.Platform.Windows.IntegrationTests` | 7 | 0 | 0 | 7 |
| **合计** | **9** | **0** | **0** | **9** |

退出码 0。

### 测试（`dotnet test -v normal`）逐项结果

| 结果 | 测试 | 耗时 |
| --- | --- | --- |
| Passed | `LeonWinDock.Core.Tests.LeonProductInfoTests.ProductNameIsNotEmpty` | 2 ms |
| Passed | `LeonWinDock.Platform.Windows.Tests.WindowsPlatformInfoTests.DescribeReturnsNonEmptyText` | 4 ms |
| Passed | `NativeWindowIntegrationTests.HostCreatesWindowAndClosesThroughMessageLoop` | 34 ms |
| Passed | `NativeWindowIntegrationTests.DestroyIsIdempotent` | 5 ms |
| Passed | `NativeWindowIntegrationTests.WindowRejectsAccessFromAnotherThread` | 8 ms |
| Passed | `CompositionIntegrationTests.AttachesVisualTreeAndDetaches` | 307 ms |
| Passed | `CompositionIntegrationTests.InvalidHandleFailsAndLeavesHostReusable` | 361 ms |
| Passed | `CompositionIntegrationTests.RepeatedAttachToSameWindowIsIdempotent` | 183 ms |
| Passed | `CompositionIntegrationTests.ZeroHandleIsRejected` | 1 ms |

汇总：Passed 9 / Failed 0 / Skipped 0。

### 桌面集成测试实际执行情况

- **实际执行的桌面集成测试数量：7**（全部 7 个，均为 Passed，且有真实耗时，不是跳过后立即返回）；
- **因桌面会话不可用而跳过的数量：0**。

### 跳过分支的验证情况

| 验证方式 | 结果 |
| --- | --- |
| 仓库内测试在真实非交互会话下运行 | **未执行**——本机是可交互会话，无法自然触发 |
| 仓库外同版本探针验证“构造期设置 Skip”的机制 | 已验证，记为 Skipped |
| 用不可见窗口站模拟非交互环境，对**真实测试程序集**做端到端验证 | **未验证**——`CreateWindowStation` 返回 `ERROR_ACCESS_DENIED (5)`，当前执行进程无此权限，未尝试绕过 |

因此，结论是：跳过机制在相同包版本下经探针验证有效；真实集成测试程序集在非交互会话下显示为 Skipped 7 这一点属于**按机制推断，未做端到端实测**。两条路径共用的判定表达式是同一个 `DesktopTestRunner.DesktopSessionAvailable`。

---

## 六、Git 状态及修改范围

`git status --short -b`（修正后）：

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

- 分支 `main`，HEAD 仍为 `165d25b chore: 初始化仓库并导入项目规则与 AI 开发助手配置包 (2026-11-24 15:51:19 +0800)`，未产生新提交；
- 未执行 `git commit` / `reset` / `clean` / `stash`：已跟踪文件的 `git diff` 与暂存区均为 0 行，stash 为空；
- 未跟踪条目与修正前完全相同（8 项）。`tests/`、`src/` 等目录自建立以来尚未纳入版本库，所以 `git diff` 不会显示本次改动内容，改用文件修改时间核对范围；
- 最近 120 分钟内仓库内（排除 `bin/`、`obj/`、`.git/`、`.vs/`）发生变化的源文件只有 3 个，全部在集成测试项目内：
  - `DesktopFactAttribute.cs`（10:20:44，新增）
  - `CompositionIntegrationTests.cs`（10:20:59）
  - `NativeWindowIntegrationTests.cs`（10:21:06）
- `docs/` 下原有 7 份文档的修改时间均停留在 2026-11-24，没有被覆盖或删除；本次只新增本报告一个文件；
- 没有修改注册表、开机启动项或任务栏。

---

## 七、未解决问题及风险

1. **真实程序集的跳过分支未做端到端实测**（见第五节）。风险低：判定条件唯一、机制经同版本探针验证。建议在非交互的 CI 环境运行一次 `dotnet test`，确认统计为 Skipped 7。
2. **Skip 在发现阶段求值**是 xUnit 2.x 的固有限制；只有将来升级到 xUnit 3 才能使用运行时 `SkipException`，本次按要求未升级。
3. **`dotnet test -v normal` 日志中会出现若干行 `Failed to load prune package data from PrunePackageData folder, loading from targeting packs instead`**。这是 .NET SDK 在该详细度下输出的工具类消息，不是测试失败，也不影响构建与测试结果；不在本次修正范围内，未处理。
4. **阶段二报告原文未改**：`docs/LeonWinDock阶段二报告.md` 第 200 行的未解决问题第 6 条仍保持原样（按要求不覆盖已有文档），其处理情况以本报告为准。

---

## 八、后续建议

1. 由项目所有者决定何时把当前未跟踪的文件纳入版本库并提交；
2. 在无桌面会话的 CI 环境跑一次集成测试，预期 Passed 0 / Failed 0 / Skipped 7，作为跳过分支的端到端证据；
3. 后续若升级 xUnit 3，可把 `DesktopFactAttribute` 改为测试体内的运行时跳过，届时再评估。

---

本次修正到此为止，未开始 Dock 开发，未隐藏或修改 Windows 原生任务栏，未提交 Git。
