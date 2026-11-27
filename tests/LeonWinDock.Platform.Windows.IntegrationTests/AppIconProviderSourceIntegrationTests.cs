using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using LeonWinDock.Core.Apps;
using LeonWinDock.Platform.Windows.Apps;
using Xunit;

namespace LeonWinDock.Platform.Windows.IntegrationTests;

public sealed class AppIconProviderSourceIntegrationTests
{
    [DesktopFact]
    public void ShortcutIconLocationAndIndexAreResolved()
    {
        DesktopTestRunner.Run(() => RunProviderTest(provider =>
        {
            var target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");
            var iconPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "shell32.dll");
            var index3 = CreateShortcut(target, iconPath, 3);
            var index0 = CreateShortcut(target, iconPath, 0);
            try
            {
                var result3 = provider.GetIconAsync(Request(
                    AppItemKind.Shortcut,
                    index3,
                    64)).GetAwaiter().GetResult();
                var result0 = provider.GetIconAsync(Request(
                    AppItemKind.Shortcut,
                    index0,
                    64)).GetAwaiter().GetResult();

                Assert.True(result3.IsSuccess, Describe(result3));
                Assert.True(result0.IsSuccess, Describe(result0));
                Assert.False(result3.Asset!.EncodedImage.Span.SequenceEqual(result0.Asset!.EncodedImage.Span));
                AssertPngSignature(result3.Asset.EncodedImage.Span);
            }
            finally
            {
                File.Delete(index3);
                File.Delete(index0);
            }
        }));
    }

    [DesktopFact]
    public void CorruptedPngReturnsDecodeFailedWithWicHResult()
    {
        DesktopTestRunner.Run(() => RunProviderTest(provider =>
        {
            var path = Path.Combine(Path.GetTempPath(), "leonwindock-corrupt-" + Guid.NewGuid().ToString("N") + ".png");
            File.WriteAllBytes(path, [0, 1, 2, 3, 4, 5, 6, 7, 8, 9]);
            try
            {
                var result = provider.GetIconAsync(new AppIconRequest
                {
                    ItemKind = AppItemKind.FileSystemItem,
                    Icon = new AppIconDescriptor
                    {
                        Kind = AppIconSourceKind.File,
                        Reference = path,
                    },
                    LaunchTarget = path,
                    TargetPixelSize = 64,
                }).GetAwaiter().GetResult();

                Assert.False(result.IsSuccess);
                Assert.Equal(AppIconFailureKind.DecodeFailed, result.Failure!.Kind);
                Assert.Contains("88982F50", result.Failure.Message, StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                File.Delete(path);
            }
        }));
    }

    [DesktopFact]
    public void AccessDeniedSourceReturnsAccessDenied()
    {
        DesktopTestRunner.Run(() => RunProviderTest(provider =>
        {
            var deniedPath = @"C:\Windows\System32\config\SAM";
            var result = provider.GetIconAsync(new AppIconRequest
            {
                ItemKind = AppItemKind.FileSystemItem,
                Icon = new AppIconDescriptor
                {
                    Kind = AppIconSourceKind.File,
                    Reference = deniedPath,
                },
                LaunchTarget = deniedPath,
                TargetPixelSize = 64,
            }).GetAwaiter().GetResult();

            // 普通用户通常无法打开 SAM；若系统策略允许该文件存在，也必须被明确拒绝。
            Assert.False(result.IsSuccess);
            Assert.Contains(
                result.Failure!.Kind,
                new[] { AppIconFailureKind.AccessDenied, AppIconFailureKind.SourceNotFound });
        }));
    }

    private static AppIconRequest Request(AppItemKind itemKind, string target, int size) =>
        new()
        {
            ItemKind = itemKind,
            Icon = new AppIconDescriptor(),
            LaunchTarget = target,
            TargetPixelSize = size,
        };

    private static void AssertPngSignature(ReadOnlySpan<byte> bytes)
    {
        Assert.True(bytes.Length > 8);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, bytes[..8].ToArray());
    }

    private static string Describe(AppIconResult result) =>
        result.Failure is null
            ? "success without asset?"
            : $"{result.Failure.Kind}: {result.Failure.Message}";

    private static void RunProviderTest(Action<WindowsAppIconProvider> action)
    {
        var provider = new WindowsAppIconProvider();
        try
        {
            action(provider);
        }
        finally
        {
            provider.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static string CreateShortcut(string targetPath, string iconPath, int iconIndex)
    {
        var shortcutPath = Path.Combine(
            Path.GetTempPath(),
            "leonwindock-shortcut-" + Guid.NewGuid().ToString("N") + ".lnk");
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("WScript.Shell 不可用。");
        object? shell = null;
        object? shortcut = null;
        try
        {
            shell = Activator.CreateInstance(shellType);
            shortcut = shellType.InvokeMember(
                "CreateShortcut",
                BindingFlags.InvokeMethod,
                null,
                shell,
                [shortcutPath],
                CultureInfo.InvariantCulture);
            var shortcutType = shortcut!.GetType();
            shortcutType.InvokeMember(
                "TargetPath",
                BindingFlags.SetProperty,
                null,
                shortcut,
                [targetPath],
                CultureInfo.InvariantCulture);
            shortcutType.InvokeMember(
                "IconLocation",
                BindingFlags.SetProperty,
                null,
                shortcut,
                [$"{iconPath},{iconIndex}"],
                CultureInfo.InvariantCulture);
            shortcutType.InvokeMember(
                "Save",
                BindingFlags.InvokeMethod,
                null,
                shortcut,
                null,
                CultureInfo.InvariantCulture);
            return shortcutPath;
        }
        finally
        {
            if (shortcut is not null)
            {
                Marshal.FinalReleaseComObject(shortcut);
            }

            if (shell is not null)
            {
                Marshal.FinalReleaseComObject(shell);
            }
        }
    }
}
