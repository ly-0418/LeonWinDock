namespace LeonWinDock.Core.Apps;

/// <summary>
/// 图标契约的纯验证规则。Core 与 Platform 共用同一套边界，避免 provider 和测试
/// 对“非法请求”的定义漂移。
/// </summary>
public static class AppIconRequestValidator
{
    /// <summary>v1 允许的最大正方形画布边长。</summary>
    public const int MaxTargetPixelSize = 256;

    /// <summary>验证请求；合法时返回 null，否则返回结构化失败。</summary>
    public static AppIconFailure? ValidateRequest(AppIconRequest? request)
    {
        if (request is null)
        {
            return Invalid("图标请求不能为 null。");
        }

        if (!Enum.IsDefined(request.ItemKind))
        {
            return Invalid("ItemKind 不是已定义的 AppItemKind。");
        }

        if (request.Icon is null)
        {
            return Invalid("Icon 不能为 null。");
        }

        if (!Enum.IsDefined(request.Icon.Kind))
        {
            return Invalid("Icon.Kind 不是已定义的 AppIconSourceKind。");
        }

        if (request.Icon.Kind == AppIconSourceKind.Automatic)
        {
            if (request.Icon.Reference is not null)
            {
                return Invalid("Automatic 图标的 Reference 必须为 null。");
            }
        }
        else if (string.IsNullOrWhiteSpace(request.Icon.Reference))
        {
            return Invalid("非 Automatic 图标的 Reference 不能为 null 或纯空白。");
        }

        if (string.IsNullOrWhiteSpace(request.LaunchTarget))
        {
            return Invalid("LaunchTarget 不能为 null 或纯空白。");
        }

        if (request.TargetPixelSize <= 0)
        {
            return Invalid("TargetPixelSize 必须为正数。");
        }

        if (request.TargetPixelSize > MaxTargetPixelSize)
        {
            return Invalid($"TargetPixelSize 不能超过 {MaxTargetPixelSize}。");
        }

        if (request.Icon.Kind != AppIconSourceKind.Automatic
            && request.Icon.Kind != ExpectedIconKind(request.ItemKind))
        {
            return Invalid("Icon.Kind 与 ItemKind 不匹配。");
        }

        return null;
    }

    /// <summary>验证结果的成功/失败互斥和资产基本约束。</summary>
    public static AppIconFailure? ValidateResult(AppIconResult? result)
    {
        if (result is null)
        {
            return Invalid("图标结果不能为 null。");
        }

        if (result.Asset is null && result.Failure is null)
        {
            return Invalid("图标结果必须包含 Asset 或 Failure。");
        }

        if (result.Asset is not null && result.Failure is not null)
        {
            return Invalid("图标结果不能同时包含 Asset 和 Failure。");
        }

        return result.Asset is not null
            ? ValidateAsset(result.Asset)
            : ValidateFailure(result.Failure!);
    }

    /// <summary>验证编码资产；v1 要求 PNG、非空字节和正正方形画布。</summary>
    public static AppIconFailure? ValidateAsset(AppIconAsset? asset)
    {
        if (asset is null)
        {
            return Invalid("AppIconAsset 不能为 null。");
        }

        if (asset.Format != AppIconImageFormat.Png)
        {
            return new AppIconFailure
            {
                Kind = AppIconFailureKind.UnsupportedFormat,
                Message = "v1 只支持 PNG 图标资产。",
            };
        }

        if (asset.EncodedImage.IsEmpty)
        {
            return new AppIconFailure
            {
                Kind = AppIconFailureKind.DecodeFailed,
                Message = "PNG 资产字节不能为空。",
            };
        }

        if (asset.PixelWidth <= 0 || asset.PixelHeight <= 0)
        {
            return Invalid("图标画布尺寸必须为正数。");
        }

        if (asset.PixelWidth != asset.PixelHeight)
        {
            return Invalid("v1 图标画布必须是正方形。");
        }

        return null;
    }

    /// <summary>验证失败分类、消息和取消边界。</summary>
    public static AppIconFailure? ValidateFailure(AppIconFailure? failure)
    {
        if (failure is null)
        {
            return Invalid("AppIconFailure 不能为 null。");
        }

        if (!Enum.IsDefined(failure.Kind))
        {
            return Invalid("AppIconFailureKind 不是已定义的分类。");
        }

        if (string.IsNullOrWhiteSpace(failure.Message))
        {
            return Invalid("失败消息不能为空。");
        }

        return null;
    }

    private static AppIconSourceKind ExpectedIconKind(AppItemKind itemKind) =>
        itemKind switch
        {
            AppItemKind.Win32Application => AppIconSourceKind.Executable,
            AppItemKind.Shortcut => AppIconSourceKind.Shortcut,
            AppItemKind.PackagedApplication => AppIconSourceKind.PackagedApplication,
            AppItemKind.FileSystemItem => AppIconSourceKind.File,
            AppItemKind.BuiltInSystemItem => AppIconSourceKind.BuiltIn,
            _ => AppIconSourceKind.Automatic,
        };

    private static AppIconFailure Invalid(string message) =>
        new()
        {
            Kind = AppIconFailureKind.InvalidRequest,
            Message = message,
        };
}
