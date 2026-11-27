namespace LeonWinDock.Core.Apps;

/// <summary>
/// 对 <see cref="DockConfiguration"/> 做纯结构验证，不修改输入、不访问文件系统或平台资源。
/// </summary>
public static class DockConfigurationValidator
{
    /// <summary>
    /// 验证完整配置。返回顺序固定的错误集合；没有错误时返回空集合。
    /// </summary>
    public static IReadOnlyList<DockConfigurationValidationError> Validate(
        DockConfiguration? configuration)
    {
        var errors = new List<DockConfigurationValidationError>();

        if (configuration is null)
        {
            errors.Add(new DockConfigurationValidationError(
                "CONFIG_NULL",
                "$",
                "DockConfiguration 不能为 null。"));
            return errors;
        }

        if (configuration.SchemaVersion != DockConfiguration.CurrentSchemaVersion)
        {
            errors.Add(new DockConfigurationValidationError(
                "SCHEMA_VERSION_UNSUPPORTED",
                "schemaVersion",
                $"SchemaVersion 必须为 {DockConfiguration.CurrentSchemaVersion}。"));
        }

        var apps = configuration.Apps;
        var appsAvailable = apps is not null;
        if (!appsAvailable)
        {
            errors.Add(new DockConfigurationValidationError(
                "APPS_NULL",
                "apps",
                "Apps 不能为 null。"));
        }

        var entries = configuration.Entries;
        var entriesAvailable = entries is not null;
        if (!entriesAvailable)
        {
            errors.Add(new DockConfigurationValidationError(
                "ENTRIES_NULL",
                "entries",
                "Entries 不能为 null。"));
        }

        var knownAppIds = new HashSet<AppItemId>();
        var knownEntries = new List<(int Index, DockEntry Entry)>();

        if (apps is not null)
        {
            for (var index = 0; index < apps.Count; index++)
            {
                var app = apps[index];
                if (app is null)
                {
                    errors.Add(new DockConfigurationValidationError(
                        "APPS_ITEM_NULL",
                        $"apps[{index}]",
                        "Apps 不能包含 null 元素。"));
                    continue;
                }

                knownAppIds.Add(app.Id);
                AppendPrefixedErrors(errors, AppItemValidator.Validate(app), $"apps[{index}]");
            }

            var seenAppIds = new HashSet<AppItemId>();
            for (var index = 0; index < apps.Count; index++)
            {
                var app = apps[index];
                if (app is null)
                {
                    continue;
                }

                if (!seenAppIds.Add(app.Id))
                {
                    errors.Add(new DockConfigurationValidationError(
                        "APP_ID_DUPLICATE",
                        $"apps[{index}].id",
                        "Apps 中 AppItemId 不能重复。"));
                }
            }
        }

        if (entries is not null)
        {
            for (var index = 0; index < entries.Count; index++)
            {
                var entry = entries[index];
                if (entry is null)
                {
                    errors.Add(new DockConfigurationValidationError(
                        "ENTRY_NULL",
                        $"entries[{index}]",
                        "Entries 不能包含 null 元素。"));
                    continue;
                }

                if (entry.AppId.IsEmpty)
                {
                    errors.Add(new DockConfigurationValidationError(
                        "ENTRY_APP_ID_EMPTY",
                        $"entries[{index}].appId",
                        "Entry.AppId 不能为空 Guid。"));
                    continue;
                }

                knownEntries.Add((index, entry));
            }

            var seenEntryIds = new HashSet<AppItemId>();
            foreach (var item in knownEntries)
            {
                if (!seenEntryIds.Add(item.Entry.AppId))
                {
                    errors.Add(new DockConfigurationValidationError(
                        "ENTRY_APP_ID_DUPLICATE",
                        $"entries[{item.Index}].appId",
                        "Entries 不能重复引用同一个 AppItemId。"));
                }
            }

            if (apps is not null)
            {
                foreach (var item in knownEntries)
                {
                    if (!knownAppIds.Contains(item.Entry.AppId))
                    {
                        errors.Add(new DockConfigurationValidationError(
                            "ENTRY_APP_ID_MISSING",
                            $"entries[{item.Index}].appId",
                            "Entry.AppId 必须存在于 Apps 中。"));
                    }
                }
            }
        }

        return errors;
    }

    private static void AppendPrefixedErrors(
        List<DockConfigurationValidationError> target,
        IReadOnlyList<DockConfigurationValidationError> source,
        string prefix)
    {
        foreach (var error in source)
        {
            var fieldPath = error.FieldPath is "$" or ""
                ? prefix
                : $"{prefix}.{error.FieldPath}";
            target.Add(error with { FieldPath = fieldPath });
        }
    }

}
