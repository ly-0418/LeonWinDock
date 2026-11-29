namespace LeonWinDock.Core.Apps;

/// <summary>
/// 不可变的启动结果。成功、失败、Unsupported 三种状态互斥，外部只能通过静态工厂创建，
/// 不能借由 <c>with</c> 改变不变量。
/// </summary>
public sealed record AppLaunchResult
{
    private AppLaunchResult()
    {
    }

    /// <summary>结果状态。</summary>
    public AppLaunchStatus Status { get; private init; }

    /// <summary>
    /// 平台返回的进程 ID，仅供诊断/清理，不是运行状态监控契约；3.4.7 之前不得据此做运行状态 UI。
    /// </summary>
    public int? ProcessId { get; private init; }

    /// <summary>失败或 Unsupported 时的结构化说明；Started 时为 null。</summary>
    public AppLaunchFailure? Failure { get; private init; }

    /// <summary>是否已实际发起启动。</summary>
    public bool IsSuccess => Status == AppLaunchStatus.Started;

    /// <summary>创建成功结果。PID 可为 null；非 null 时必须大于 0。</summary>
    public static AppLaunchResult Started(int? processId = null)
    {
        if (processId is <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(processId),
                processId,
                "ProcessId 必须为正整数或 null。");
        }

        return new AppLaunchResult
        {
            Status = AppLaunchStatus.Started,
            ProcessId = processId,
        };
    }

    /// <summary>创建失败结果；Failure 的 Kind 不能是 Unsupported。</summary>
    public static AppLaunchResult Failed(AppLaunchFailure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        ValidateFailure(failure);
        if (failure.Kind == AppLaunchFailureKind.Unsupported)
        {
            throw new ArgumentException("Unsupported 必须通过 Unsupported 工厂创建。", nameof(failure));
        }

        return new AppLaunchResult
        {
            Status = AppLaunchStatus.Failed,
            Failure = failure,
        };
    }

    /// <summary>创建明确不支持的启动结果。</summary>
    public static AppLaunchResult Unsupported(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            throw new ArgumentException("Unsupported 消息不能为空。", nameof(message));
        }

        return new AppLaunchResult
        {
            Status = AppLaunchStatus.Unsupported,
            Failure = new AppLaunchFailure
            {
                Kind = AppLaunchFailureKind.Unsupported,
                Message = message,
            },
        };
    }

    private static void ValidateFailure(AppLaunchFailure failure)
    {
        if (!Enum.IsDefined(failure.Kind))
        {
            throw new ArgumentException("Failure.Kind 必须是已定义的 AppLaunchFailureKind。", nameof(failure));
        }

        if (string.IsNullOrWhiteSpace(failure.Message))
        {
            throw new ArgumentException("Failure.Message 不能为空。", nameof(failure));
        }
    }
}
