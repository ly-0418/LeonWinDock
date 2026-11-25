namespace LeonWinDock.Themes;

/// <summary>可用主题标识。视觉资源与 ResourceDictionary 在后续阶段接入。</summary>
public enum ThemeKind
{
    Light,
    Dark,
    Mica,
}

/// <summary>主题清单，供设置中心与 Dock 共享。</summary>
public static class ThemeCatalog
{
    public static IReadOnlyList<ThemeKind> All { get; } =
    [
        ThemeKind.Light,
        ThemeKind.Dark,
        ThemeKind.Mica,
    ];
}
