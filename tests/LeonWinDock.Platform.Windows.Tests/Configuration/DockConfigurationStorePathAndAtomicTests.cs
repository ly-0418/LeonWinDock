using LeonWinDock.Core.Configuration;
using LeonWinDock.Platform.Windows.Configuration;
using Xunit;

namespace LeonWinDock.Platform.Windows.Tests.Configuration;

public sealed class DockConfigurationStorePathAndAtomicTests
{
    [Fact]
    public void DefaultConfigurationPathUsesLocalApplicationData()
    {
        var localApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var expected = Path.Combine(
            localApplicationData,
            "LeonWinDock",
            DockConfigurationStore.DefaultConfigurationFileName);

        var actual = DockConfigurationStore.GetDefaultConfigurationPath();

        Assert.Equal(expected, actual);
        Assert.True(Path.IsPathFullyQualified(actual));
        Assert.Contains("LeonWinDock", actual);
    }

    [Fact]
    public void InjectedConfigurationPathIsAbsoluteAndBackupUsesSuffix()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        Assert.Equal(context.ConfigurationPath, store.ConfigurationPath);
        Assert.Equal(context.BackupPath, store.BackupPath);
        Assert.True(Path.IsPathFullyQualified(store.ConfigurationPath));
        Assert.True(Path.IsPathFullyQualified(store.BackupPath));
        Assert.Equal(
            DockConfigurationStore.DefaultConfigurationFileName,
            Path.GetFileName(store.ConfigurationPath));
        Assert.Equal(
            DockConfigurationStore.DefaultConfigurationFileName + ".bak",
            Path.GetFileName(store.BackupPath));
    }

    [Fact]
    public void RelativeConfigurationPathIsRejected()
    {
        Assert.Throws<ArgumentException>(
            () => new DockConfigurationStore("DockConfiguration.json"));
    }

    [Fact]
    public async Task LoadWhenDirectoryDoesNotExistReturnsNotFoundWithoutCreatingIt()
    {
        var rootPath = Path.Combine(
            Path.GetTempPath(),
            "LeonWinDock.Tests",
            "Stage343",
            Guid.NewGuid().ToString("N"));
        var configurationPath = Path.Combine(rootPath, "DockConfiguration.json");
        var store = new DockConfigurationStore(configurationPath);

        var result = await store.LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.NotFound, result.Status);
        Assert.False(Directory.Exists(rootPath));
    }

    [Fact]
    public async Task SaveCreatesConfigurationDirectoryWhenMissing()
    {
        var rootPath = Path.Combine(
            Path.GetTempPath(),
            "LeonWinDock.Tests",
            "Stage343",
            Guid.NewGuid().ToString("N"));
        var configurationPath = Path.Combine(rootPath, "DockConfiguration.json");
        var store = new DockConfigurationStore(configurationPath);

        try
        {
            var saveResult = await store.SaveAsync(
                ConfigurationTestContext.CreateEmptyConfiguration(),
                expectedRevision: 0);

            Assert.Equal(DockConfigurationSaveStatus.Saved, saveResult.Status);
            Assert.True(Directory.Exists(rootPath));
            Assert.True(File.Exists(configurationPath));
        }
        finally
        {
            if (Directory.Exists(rootPath))
            {
                Directory.Delete(rootPath, recursive: true);
            }
        }
    }

    [Fact]
    public async Task SuccessfulSaveLeavesNoTemporaryFiles()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        var result = await store.SaveAsync(
            ConfigurationTestContext.CreateTwoAppConfiguration(),
            expectedRevision: 0);

        Assert.Equal(DockConfigurationSaveStatus.Saved, result.Status);
        Assert.Empty(context.GetTemporaryFiles());
        Assert.True(File.Exists(context.ConfigurationPath));
    }

    [Fact]
    public void TestContextUsesTempDirectoryOnly()
    {
        using var context = new ConfigurationTestContext();

        Assert.StartsWith(Path.GetTempPath(), context.RootPath, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(
            "D:\\MyProjects\\LeonWinDock",
            context.RootPath,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DirectoryAtConfigurationPathIsReportedAsStorageFailure()
    {
        using var context = new ConfigurationTestContext();
        Directory.CreateDirectory(context.ConfigurationPath);

        var result = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Failed, result.Status);
        Assert.Null(result.Configuration);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public async Task CancelledSaveDoesNotWriteAConfigurationFile()
    {
        using var context = new ConfigurationTestContext();
        using var cancellationSource = new CancellationTokenSource();
        cancellationSource.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            context.CreateStore().SaveAsync(
                ConfigurationTestContext.CreateEmptyConfiguration(),
                expectedRevision: 0,
                cancellationToken: cancellationSource.Token));

        Assert.False(File.Exists(context.ConfigurationPath));
        Assert.Empty(context.GetTemporaryFiles());
    }

    [Fact]
    public async Task CancelledLoadIsNotConvertedIntoFailureResult()
    {
        using var context = new ConfigurationTestContext();
        using var cancellationSource = new CancellationTokenSource();
        cancellationSource.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            context.CreateStore().LoadAsync(cancellationSource.Token));
    }

    [Fact]
    public async Task BackupWriteFailureLeavesNoTemporaryFile()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        await store.SaveAsync(ConfigurationTestContext.CreateEmptyConfiguration(), 0);
        Directory.CreateDirectory(context.BackupPath);

        var result = await store.SaveAsync(
            ConfigurationTestContext.CreateOrphanAppConfiguration(),
            expectedRevision: 1);

        Assert.Equal(DockConfigurationSaveStatus.Failed, result.Status);
        Assert.Empty(context.GetTemporaryFiles());
    }
}
