using Xunit;

namespace LeonWinDock.Platform.Windows.IntegrationTests;

/// <summary>
/// 仅在可交互桌面会话中执行的测试。
/// xUnit 2.9.3 自带的执行引擎不支持运行时动态跳过（测试体内抛出 SkipException 会被记为 Failed），
/// 因此在特性构造阶段（测试发现时）根据桌面会话可用性设置 <see cref="FactAttribute.Skip"/>，
/// 让测试被框架明确标记为 Skipped，而不是在测试体内直接 return 伪装成通过。
/// </summary>
internal sealed class DesktopFactAttribute : FactAttribute
{
    /// <summary>桌面会话不可用时写入测试报告的跳过原因。</summary>
    internal const string UnavailableSkipReason = "需要可交互桌面会话（当前为非交互环境或会话 0）。";

    public DesktopFactAttribute()
    {
        if (!DesktopTestRunner.DesktopSessionAvailable)
        {
            Skip = UnavailableSkipReason;
        }
    }
}
