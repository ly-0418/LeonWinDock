using LeonWinDock.Core.Apps;

namespace LeonWinDock.Platform.Windows.Apps;

/// <summary>provider 内部解析后的来源类型；不进入 Core 请求。</summary>
internal enum ResolvedIconKind
{
    ShellItem,
    ImageFile,
    IconResource,
    PackageLogo,
    StockIcon,
}

/// <summary>一次图标提取的不可变来源描述。</summary>
internal sealed record IconSource
{
    public required ResolvedIconKind Kind { get; init; }

    public required string CanonicalReference { get; init; }

    public int IconIndex { get; init; }

    public required string SourceFingerprint { get; init; }

    public string? ShellItemPath { get; init; }

    public string? FilePath { get; init; }

    public string? IconResourcePath { get; init; }

    public int StockIconId { get; init; }

    public string? PackageAumid { get; init; }
}

/// <summary>来源解析失败；携带可直接映射到 Core 的分类。</summary>
internal sealed class IconSourceException : Exception
{
    public IconSourceException(AppIconFailureKind kind, string message, int hresult = 0)
        : base(message)
    {
        Kind = kind;
        HResult = hresult;
    }

    public AppIconFailureKind Kind { get; }
}

/// <summary>
/// 把 Core 请求解析成受控来源。所有路径在这里规范化，快捷方式在这里解析，
/// 不把任何 Shell 对象传给上层。
/// </summary>
internal static class IconSourceResolver
{
    public static IconSource Resolve(AppIconRequest request)
    {
        return request.Icon.Kind switch
        {
            AppIconSourceKind.Automatic => ResolveAutomatic(request),
            AppIconSourceKind.Executable => ResolveExecutable(request.Icon.Reference!),
            AppIconSourceKind.Shortcut => ResolveShortcut(request.Icon.Reference!, request.TargetPixelSize),
            AppIconSourceKind.PackagedApplication => ResolvePackaged(request.Icon.Reference!),
            AppIconSourceKind.File => ResolveFile(request.Icon.Reference!),
            AppIconSourceKind.BuiltIn => ResolveBuiltIn(request.Icon.Reference!),
            _ => throw new IconSourceException(AppIconFailureKind.InvalidRequest, "未知图标来源。"),
        };
    }

    private static IconSource ResolveAutomatic(AppIconRequest request) =>
        request.ItemKind switch
        {
            AppItemKind.Win32Application => ResolveExecutable(request.LaunchTarget),
            AppItemKind.Shortcut => ResolveShortcut(request.LaunchTarget, request.TargetPixelSize),
            AppItemKind.PackagedApplication => ResolvePackaged(request.LaunchTarget),
            AppItemKind.FileSystemItem => ResolveShellItem(request.LaunchTarget),
            AppItemKind.BuiltInSystemItem => ResolveBuiltIn(request.LaunchTarget),
            _ => throw new IconSourceException(AppIconFailureKind.InvalidRequest, "未知应用类型。"),
        };

    private static IconSource ResolveExecutable(string reference)
    {
        var path = RequireExistingPath(reference, "可执行文件");
        return new IconSource
        {
            Kind = ResolvedIconKind.ShellItem,
            CanonicalReference = CanonicalPath(path),
            ShellItemPath = path,
            SourceFingerprint = FileFingerprint(path),
        };
    }

    private static IconSource ResolveFile(string reference)
    {
        var path = RequireExistingPath(reference, "图像文件");
        return new IconSource
        {
            Kind = ResolvedIconKind.ImageFile,
            CanonicalReference = CanonicalPath(path),
            FilePath = path,
            SourceFingerprint = FileFingerprint(path),
        };
    }

    private static IconSource ResolveShellItem(string reference)
    {
        var path = RequireExistingPath(reference, "文件系统项");
        return new IconSource
        {
            Kind = ResolvedIconKind.ShellItem,
            CanonicalReference = CanonicalPath(path),
            ShellItemPath = path,
            SourceFingerprint = FileFingerprint(path),
        };
    }

    private static IconSource ResolveShortcut(string reference, int targetPixelSize)
    {
        var shortcutPath = RequireExistingPath(reference, "快捷方式");
        var link = ShellLinkReader.Read(shortcutPath);

        if (!string.IsNullOrWhiteSpace(link.IconLocation))
        {
            var iconPath = ExpandAndNormalize(link.IconLocation);
            if (!File.Exists(iconPath))
            {
                throw new IconSourceException(
                    AppIconFailureKind.InvalidShortcut,
                    $"快捷方式图标资源不存在：0x{unchecked((int)0x80070002):X8}。",
                    unchecked((int)0x80070002));
            }

            return new IconSource
            {
                Kind = ResolvedIconKind.IconResource,
                CanonicalReference = CanonicalPath(iconPath) + "#" + link.IconIndex,
                IconResourcePath = iconPath,
                IconIndex = link.IconIndex,
                SourceFingerprint = FileFingerprint(iconPath) + "|" + link.IconIndex,
            };
        }

        if (string.IsNullOrWhiteSpace(link.TargetPath))
        {
            throw new IconSourceException(
                AppIconFailureKind.InvalidShortcut,
                $"快捷方式既没有图标位置，也没有可解析目标。",
                unchecked((int)0x8007007B));
        }

        var targetPath = ExpandAndNormalize(link.TargetPath);
        if (!File.Exists(targetPath))
        {
            throw new IconSourceException(
                AppIconFailureKind.SourceNotFound,
                $"快捷方式目标不存在：0x{unchecked((int)0x80070002):X8}。",
                unchecked((int)0x80070002));
        }

        // 图标位置为空时，用快捷方式目标本身，而不是 .lnk 的 Shell 图标，避免快捷方式箭头。
        return new IconSource
        {
            Kind = ResolvedIconKind.IconResource,
            CanonicalReference = CanonicalPath(targetPath) + "#0",
            IconResourcePath = targetPath,
            IconIndex = 0,
            SourceFingerprint = FileFingerprint(targetPath) + "|0",
        };
    }

    private static IconSource ResolvePackaged(string aumid)
    {
        var normalizedAumid = aumid.Trim();
        if (normalizedAumid.Length == 0)
        {
            throw new IconSourceException(AppIconFailureKind.InvalidRequest, "打包应用 AUMID 不能为空。");
        }

        return new IconSource
        {
            Kind = ResolvedIconKind.PackageLogo,
            CanonicalReference = normalizedAumid.ToLowerInvariant(),
            PackageAumid = normalizedAumid,
            SourceFingerprint = normalizedAumid.ToLowerInvariant() + "|v1",
        };
    }

    private static IconSource ResolveBuiltIn(string reference)
    {
        var value = reference.Trim();
        if (!value.StartsWith("stock:", StringComparison.OrdinalIgnoreCase))
        {
            throw new IconSourceException(
                AppIconFailureKind.NoIcon,
                "v1 内置图标只支持 stock:<name>；默认图标 catalog 尚未实现。");
        }

        var stockName = value["stock:".Length..].Trim().ToLowerInvariant();
        var stockId = StockIconCatalog.Resolve(stockName)
            ?? throw new IconSourceException(AppIconFailureKind.NoIcon, $"未知系统图标：{stockName}。");

        return new IconSource
        {
            Kind = ResolvedIconKind.StockIcon,
            CanonicalReference = "stock:" + stockName,
            StockIconId = stockId,
            SourceFingerprint = "stock:" + stockName + ":v1",
        };
    }

    private static string RequireExistingPath(string reference, string description)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            throw new IconSourceException(AppIconFailureKind.InvalidRequest, $"{description}路径不能为空。");
        }

        var expanded = ExpandAndNormalize(reference);
        if (!File.Exists(expanded) && !Directory.Exists(expanded))
        {
            throw new IconSourceException(
                AppIconFailureKind.SourceNotFound,
                $"{description}不存在：0x{unchecked((int)0x80070002):X8}。",
                unchecked((int)0x80070002));
        }

        return expanded;
    }

    private static string ExpandAndNormalize(string path) =>
        Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim()));

    private static string CanonicalPath(string path) =>
        Path.GetFullPath(path).ToLowerInvariant();

    private static string FileFingerprint(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? $"{info.Length}|{info.LastWriteTimeUtc.Ticks}" : "missing";
        }
        catch (IOException)
        {
            return "unreadable";
        }
        catch (UnauthorizedAccessException)
        {
            return "denied";
        }
    }
}

/// <summary>v1 最小系统图标目录；仅用于 BuiltIn stock: 引用。</summary>
internal static class StockIconCatalog
{
    private static readonly Dictionary<string, int> Values = new(StringComparer.OrdinalIgnoreCase)
    {
        ["document"] = 0,
        ["application"] = 2,
        ["folder"] = 3,
        ["settings"] = 110,
    };

    public static int? Resolve(string name) => Values.TryGetValue(name, out var id) ? id : null;
}
