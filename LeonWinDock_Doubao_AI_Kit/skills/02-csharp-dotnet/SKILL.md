---
name: csharp-dotnet-desktop
description: CSharp and .NET desktop engineering for LeonWinDock, including async code, concurrency, dependency injection, logging, and resource lifetime.
---

# C# 与 .NET 桌面工程

## 目标
编写稳定、可维护的 C# 桌面应用代码。

## 规则
- 先检查目标框架、SDK、Nullable、ImplicitUsings 和现有编码风格。
- 使用 async/await 处理真正异步的工作；避免 `.Result`、`.Wait()` 阻塞 UI 线程。
- 正确处理 CancellationToken、异常传播和应用关闭。
- 对 IDisposable/IAsyncDisposable、事件订阅、句柄和 COM 对象明确所有权与释放时机。
- 避免无必要的后台轮询、忙等待和高频分配。
- 使用结构化日志；日志不得包含密钥或敏感用户数据。
- 对并发共享状态明确线程安全策略。

## 工作流程
1. 阅读调用方和被调用方。
2. 给出最小实现。
3. 添加边界条件和错误处理。
4. 编译并运行相关测试。
5. 汇报线程模型、资源生命周期和未覆盖场景。

不得为了“现代化”而无理由引入复杂框架或第三方依赖。
