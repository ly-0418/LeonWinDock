using Xunit;

// 这些测试共享同一个桌面会话、窗口句柄和进程级句柄计数；并行执行会让
// IconNodeReleaseSoakTests 的基线在别的测试窗口出现时漂移。串行执行桌面测试。
[assembly: CollectionBehavior(DisableTestParallelization = true)]
