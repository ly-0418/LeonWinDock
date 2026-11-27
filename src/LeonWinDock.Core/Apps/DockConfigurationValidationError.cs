namespace LeonWinDock.Core.Apps;

/// <summary>
/// 一条结构化的配置验证错误。
/// </summary>
/// <param name="Code">稳定的错误代码，供调用方和测试断言。</param>
/// <param name="FieldPath">稳定的字段路径，例如 <c>apps[0].launch.arguments[1]</c>。</param>
/// <param name="Message">面向开发者或调用方的说明，不作为稳定协议。</param>
public sealed record DockConfigurationValidationError(
    string Code,
    string FieldPath,
    string Message);
