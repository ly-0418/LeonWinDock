namespace LeonWinDock.Core.Apps;

/// <summary>
/// 对单个 <see cref="AppItem"/> 做纯结构验证，不修改输入、不访问平台资源。
/// </summary>
public static class AppItemValidator
{
    /// <summary>
    /// 验证一个应用定义。返回顺序固定的错误集合；没有错误时返回空集合。
    /// </summary>
    public static IReadOnlyList<DockConfigurationValidationError> Validate(AppItem? item)
    {
        var errors = new List<DockConfigurationValidationError>();

        if (item is null)
        {
            errors.Add(new DockConfigurationValidationError(
                "APP_ITEM_NULL",
                "$",
                "AppItem 不能为 null。"));
            return errors;
        }

        if (item.Id.IsEmpty)
        {
            errors.Add(new DockConfigurationValidationError(
                "APP_ID_EMPTY",
                "id",
                "AppItemId 不能为空 Guid。"));
        }

        if (string.IsNullOrWhiteSpace(item.DisplayName))
        {
            errors.Add(new DockConfigurationValidationError(
                "APP_DISPLAY_NAME_EMPTY",
                "displayName",
                "DisplayName 不能为 null 或纯空白。"));
        }

        if (!Enum.IsDefined<AppItemKind>(item.Kind))
        {
            errors.Add(new DockConfigurationValidationError(
                "APP_KIND_INVALID",
                "kind",
                "Kind 必须是已定义的 AppItemKind。"));
        }

        if (item.Launch is null)
        {
            errors.Add(new DockConfigurationValidationError(
                "APP_LAUNCH_NULL",
                "launch",
                "Launch 不能为 null。"));
        }
        else
        {
            ValidateLaunch(item.Kind, item.Launch, errors);
        }

        if (item.Icon is null)
        {
            errors.Add(new DockConfigurationValidationError(
                "APP_ICON_NULL",
                "icon",
                "Icon 不能为 null。"));
        }
        else
        {
            ValidateIcon(item.Icon, errors);
        }

        return errors;
    }

    private static void ValidateLaunch(
        AppItemKind itemKind,
        AppLaunchDescriptor launch,
        List<DockConfigurationValidationError> errors)
    {
        var launchKindIsValid = Enum.IsDefined<AppLaunchKind>(launch.Kind);

        if (!launchKindIsValid)
        {
            errors.Add(new DockConfigurationValidationError(
                "APP_LAUNCH_KIND_INVALID",
                "launch.kind",
                "Launch.Kind 必须是已定义的 AppLaunchKind。"));
        }
        else if (Enum.IsDefined<AppItemKind>(itemKind) && !IsCompatible(itemKind, launch.Kind))
        {
            errors.Add(new DockConfigurationValidationError(
                "APP_KIND_LAUNCH_MISMATCH",
                "launch.kind",
                "AppItemKind 与 AppLaunchKind 不兼容。"));
        }

        if (string.IsNullOrWhiteSpace(launch.Target))
        {
            errors.Add(new DockConfigurationValidationError(
                "APP_TARGET_EMPTY",
                "launch.target",
                "Launch.Target 不能为 null 或纯空白。"));
        }

        if (launch.Arguments is null)
        {
            errors.Add(new DockConfigurationValidationError(
                "APP_ARGUMENTS_NULL",
                "launch.arguments",
                "Arguments 不能为 null。"));
        }
        else
        {
            for (var index = 0; index < launch.Arguments.Count; index++)
            {
                if (launch.Arguments[index] is null)
                {
                    errors.Add(new DockConfigurationValidationError(
                        "APP_ARGUMENT_NULL",
                        $"launch.arguments[{index}]",
                        "Arguments 不能包含 null 元素。"));
                }
            }

            if (launchKindIsValid)
            {
                ValidateArgumentCount(launch.Kind, launch.Arguments.Count, errors);
            }
        }

        if (launchKindIsValid)
        {
            ValidateWorkingDirectory(launch.Kind, launch.WorkingDirectory, errors);
        }
    }

    private static void ValidateArgumentCount(
        AppLaunchKind launchKind,
        int argumentCount,
        List<DockConfigurationValidationError> errors)
    {
        switch (launchKind)
        {
            case AppLaunchKind.ShortcutFile:
            case AppLaunchKind.FileSystemItem:
            case AppLaunchKind.BuiltInCommand:
                if (argumentCount > 0)
                {
                    errors.Add(new DockConfigurationValidationError(
                        "APP_ARGUMENTS_NOT_ALLOWED",
                        "launch.arguments",
                        "当前启动方式不允许携带参数。"));
                }

                break;
            case AppLaunchKind.PackagedApplication:
                if (argumentCount > 1)
                {
                    errors.Add(new DockConfigurationValidationError(
                        "APP_ARGUMENTS_COUNT",
                        "launch.arguments",
                        "PackagedApplication 最多允许一个激活参数字符串。"));
                }

                break;
            case AppLaunchKind.Executable:
            default:
                break;
        }
    }

    private static void ValidateWorkingDirectory(
        AppLaunchKind launchKind,
        string? workingDirectory,
        List<DockConfigurationValidationError> errors)
    {
        if (launchKind != AppLaunchKind.Executable)
        {
            if (workingDirectory is not null)
            {
                errors.Add(new DockConfigurationValidationError(
                    "APP_WORKING_DIRECTORY_NOT_ALLOWED",
                    "launch.workingDirectory",
                    "当前启动方式不允许设置 WorkingDirectory。"));
            }

            return;
        }

        if (workingDirectory is not null && string.IsNullOrWhiteSpace(workingDirectory))
        {
            errors.Add(new DockConfigurationValidationError(
                "APP_WORKING_DIRECTORY_EMPTY",
                "launch.workingDirectory",
                "WorkingDirectory 不能为 null 或纯空白。"));
        }
    }

    private static void ValidateIcon(
        AppIconDescriptor icon,
        List<DockConfigurationValidationError> errors)
    {
        if (!Enum.IsDefined<AppIconSourceKind>(icon.Kind))
        {
            errors.Add(new DockConfigurationValidationError(
                "APP_ICON_KIND_INVALID",
                "icon.kind",
                "Icon.Kind 必须是已定义的 AppIconSourceKind。"));
            return;
        }

        if (icon.Kind == AppIconSourceKind.Automatic)
        {
            if (icon.Reference is not null)
            {
                errors.Add(new DockConfigurationValidationError(
                    "APP_ICON_REFERENCE_NOT_NULL",
                    "icon.reference",
                    "Automatic 图标来源的 Reference 必须为 null。"));
            }

            return;
        }

        if (string.IsNullOrWhiteSpace(icon.Reference))
        {
            errors.Add(new DockConfigurationValidationError(
                "APP_ICON_REFERENCE_EMPTY",
                "icon.reference",
                "非 Automatic 图标来源的 Reference 不能为 null 或纯空白。"));
        }
    }

    private static bool IsCompatible(AppItemKind itemKind, AppLaunchKind launchKind) =>
        itemKind switch
        {
            AppItemKind.Win32Application => launchKind == AppLaunchKind.Executable,
            AppItemKind.Shortcut => launchKind == AppLaunchKind.ShortcutFile,
            AppItemKind.PackagedApplication => launchKind == AppLaunchKind.PackagedApplication,
            AppItemKind.FileSystemItem => launchKind == AppLaunchKind.FileSystemItem,
            AppItemKind.BuiltInSystemItem => launchKind == AppLaunchKind.BuiltInCommand,
            _ => false,
        };
}
