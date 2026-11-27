using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LeonWinDock.Core.Apps;
using LeonWinDock.Platform.Windows.Configuration;

namespace LeonWinDock.Platform.Windows.Tests.Configuration;

internal sealed class ConfigurationTestContext : IDisposable
{
    public static readonly AppItemId FirstAppId = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    public static readonly AppItemId SecondAppId = new(Guid.Parse("22222222-2222-2222-2222-222222222222"));
    public static readonly AppItemId ThirdAppId = new(Guid.Parse("33333333-3333-3333-3333-333333333333"));

    public ConfigurationTestContext()
    {
        RootPath = Path.Combine(
            Path.GetTempPath(),
            "LeonWinDock.Tests",
            "Stage343",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(RootPath);
        ConfigurationPath = Path.Combine(RootPath, DockConfigurationStore.DefaultConfigurationFileName);
    }

    public string RootPath { get; }

    public string ConfigurationPath { get; }

    public string BackupPath => ConfigurationPath + ".bak";

    public DockConfigurationStore CreateStore() => new(ConfigurationPath);

    public void WriteConfigurationFile(string content) =>
        File.WriteAllText(ConfigurationPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

    public void WriteBackupFile(string content) =>
        File.WriteAllText(BackupPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

    public string ReadConfigurationFile() => File.ReadAllText(ConfigurationPath);

    public string ReadBackupFile() => File.ReadAllText(BackupPath);

    public static string CreateEnvelopeJson(
        long revision,
        int envelopeVersion = 1,
        int schemaVersion = 1)
    {
        var root = new JsonObject
        {
            ["envelopeVersion"] = JsonValue.Create(envelopeVersion),
            ["revision"] = JsonValue.Create(revision),
            ["configuration"] = new JsonObject
            {
                ["schemaVersion"] = JsonValue.Create(schemaVersion),
                ["apps"] = new JsonArray(),
                ["entries"] = new JsonArray(),
            },
        };

        return root.ToJsonString();
    }

    public void WriteConfigurationEnvelope(
        long revision,
        int envelopeVersion = 1,
        int schemaVersion = 1) =>
        WriteConfigurationFile(CreateEnvelopeJson(revision, envelopeVersion, schemaVersion));

    public void WriteBackupEnvelope(
        long revision,
        int envelopeVersion = 1,
        int schemaVersion = 1) =>
        WriteBackupFile(CreateEnvelopeJson(revision, envelopeVersion, schemaVersion));

    public static long ReadRevision(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty("revision").GetInt64();
    }

    public string[] GetTemporaryFiles() => Directory.GetFiles(RootPath, "*.tmp");

    public static DockConfiguration CreateEmptyConfiguration() =>
        new()
        {
            Apps = [],
            Entries = [],
        };

    public static DockConfiguration CreateTwoAppConfiguration()
    {
        var first = CreateWin32App(
            FirstAppId,
            "  Visual Studio Code  ",
            arguments: ["--profile", "", @"C:\Path With Space"],
            workingDirectory: @"C:\Apps",
            icon: new AppIconDescriptor
            {
                Kind = AppIconSourceKind.File,
                Reference = @"C:\Icons\code.png",
            },
            isSystemPreset: true);

        var second = CreateShortcutApp(SecondAppId, "Tool Shortcut");

        return new DockConfiguration
        {
            Apps = [first, second],
            Entries =
            [
                new DockEntry { AppId = SecondAppId },
                new DockEntry { AppId = FirstAppId },
            ],
        };
    }

    public static DockConfiguration CreateOrphanAppConfiguration() =>
        new()
        {
            Apps = [CreateWin32App(FirstAppId, "Orphan App")],
            Entries = [],
        };

    public static AppItem CreateWin32App(
        AppItemId id,
        string displayName = "Test App",
        IReadOnlyList<string>? arguments = null,
        string? workingDirectory = null,
        AppIconDescriptor? icon = null,
        bool isSystemPreset = false) =>
        new()
        {
            Id = id,
            DisplayName = displayName,
            Kind = AppItemKind.Win32Application,
            Launch = new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.Executable,
                Target = @"C:\Apps\test.exe",
                Arguments = arguments ?? [],
                WorkingDirectory = workingDirectory,
            },
            Icon = icon ?? new AppIconDescriptor(),
            IsSystemPreset = isSystemPreset,
        };

    public static AppItem CreateShortcutApp(AppItemId id, string displayName = "Shortcut App") =>
        new()
        {
            Id = id,
            DisplayName = displayName,
            Kind = AppItemKind.Shortcut,
            Launch = new AppLaunchDescriptor
            {
                Kind = AppLaunchKind.ShortcutFile,
                Target = @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Tool.lnk",
                Arguments = [],
            },
            Icon = new AppIconDescriptor(),
        };

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(RootPath))
            {
                Directory.Delete(RootPath, recursive: true);
            }
        }
        catch (IOException)
        {
            // 测试清理失败不应掩盖实际断言结果。
        }
        catch (UnauthorizedAccessException)
        {
            // 测试清理失败不应掩盖实际断言结果。
        }
    }
}
