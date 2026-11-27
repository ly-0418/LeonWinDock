using LeonWinDock.Core.Configuration;
using LeonWinDock.Platform.Windows.Configuration;
using Xunit;

namespace LeonWinDock.Platform.Windows.Tests.Configuration;

public sealed class DockConfigurationStoreRecoveryTests
{
    [Fact]
    public async Task FirstSaveDoesNotCreateBackup()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        var result = await store.SaveAsync(
            ConfigurationTestContext.CreateEmptyConfiguration(),
            expectedRevision: 0);

        Assert.Equal(DockConfigurationSaveStatus.Saved, result.Status);
        Assert.False(File.Exists(context.BackupPath));
    }

    [Fact]
    public async Task SecondSaveUpdatesBackupWithPreviousRevision()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        await store.SaveAsync(ConfigurationTestContext.CreateEmptyConfiguration(), 0);
        var second = await store.SaveAsync(ConfigurationTestContext.CreateOrphanAppConfiguration(), 1);

        Assert.Equal(DockConfigurationSaveStatus.Saved, second.Status);
        Assert.True(File.Exists(context.BackupPath));
        Assert.Equal(1L, ConfigurationTestContext.ReadRevision(context.BackupPath));
        Assert.Equal(2L, ConfigurationTestContext.ReadRevision(context.ConfigurationPath));
    }

    [Fact]
    public async Task PrimaryConfigurationIsPreferredOverOlderBackup()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        await store.SaveAsync(ConfigurationTestContext.CreateEmptyConfiguration(), 0);
        await store.SaveAsync(ConfigurationTestContext.CreateOrphanAppConfiguration(), 1);

        var loaded = await store.LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Loaded, loaded.Status);
        Assert.Equal(2L, loaded.Revision);
        Assert.Single(loaded.Configuration!.Apps);
    }

    [Fact]
    public async Task RecoversFromBackupWhenPrimaryIsCorrupt()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        await store.SaveAsync(ConfigurationTestContext.CreateEmptyConfiguration(), 0);
        await store.SaveAsync(ConfigurationTestContext.CreateOrphanAppConfiguration(), 1);
        context.WriteConfigurationFile("{");

        var loaded = await store.LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.RecoveredFromBackup, loaded.Status);
        Assert.Equal(1L, loaded.Revision);
        Assert.Empty(loaded.Configuration!.Apps);
        Assert.Equal("{", context.ReadConfigurationFile());
    }

    [Fact]
    public async Task RecoversFromBackupWhenPrimaryIsMissing()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        await store.SaveAsync(ConfigurationTestContext.CreateEmptyConfiguration(), 0);
        await store.SaveAsync(ConfigurationTestContext.CreateOrphanAppConfiguration(), 1);
        File.Delete(context.ConfigurationPath);

        var loaded = await store.LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.RecoveredFromBackup, loaded.Status);
        Assert.Equal(1L, loaded.Revision);
        Assert.Empty(loaded.Configuration!.Apps);
        Assert.False(File.Exists(context.ConfigurationPath));
    }

    [Fact]
    public async Task PrimaryCorruptWithoutBackupReturnsInvalid()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        await store.SaveAsync(ConfigurationTestContext.CreateEmptyConfiguration(), 0);
        context.WriteConfigurationFile("{");

        var loaded = await store.LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, loaded.Status);
        Assert.Null(loaded.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.InvalidJson, loaded.Error!.Code);
    }

    [Fact]
    public async Task MissingPrimaryWithCorruptBackupReturnsInvalid()
    {
        using var context = new ConfigurationTestContext();
        context.WriteConfigurationFile("{");
        context.WriteBackupFile("}");

        var loaded = await context.CreateStore().LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, loaded.Status);
        Assert.Null(loaded.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.RecoveryFailed, loaded.Error!.Code);
    }

    [Fact]
    public async Task BothPrimaryAndBackupCorruptReturnsInvalidRecoveryFailed()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        await store.SaveAsync(ConfigurationTestContext.CreateEmptyConfiguration(), 0);
        await store.SaveAsync(ConfigurationTestContext.CreateOrphanAppConfiguration(), 1);
        context.WriteConfigurationFile("{");
        context.WriteBackupFile("}");

        var loaded = await store.LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Invalid, loaded.Status);
        Assert.Null(loaded.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.RecoveryFailed, loaded.Error!.Code);
    }

    [Fact]
    public async Task CorruptBackupDoesNotAffectValidPrimary()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        await store.SaveAsync(ConfigurationTestContext.CreateEmptyConfiguration(), 0);
        await store.SaveAsync(ConfigurationTestContext.CreateOrphanAppConfiguration(), 1);
        context.WriteBackupFile("{");

        var loaded = await store.LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.Loaded, loaded.Status);
        Assert.Equal(2L, loaded.Revision);
        Assert.Single(loaded.Configuration!.Apps);
    }

    [Fact]
    public async Task UnsupportedPrimarySchemaDoesNotFallbackToBackup()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        await store.SaveAsync(ConfigurationTestContext.CreateEmptyConfiguration(), 0);
        await store.SaveAsync(ConfigurationTestContext.CreateOrphanAppConfiguration(), 1);
        context.WriteConfigurationEnvelope(revision: 2, schemaVersion: 2);

        var loaded = await store.LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.UnsupportedSchemaVersion, loaded.Status);
        Assert.Null(loaded.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.UnsupportedSchema, loaded.Error!.Code);
        Assert.Equal(1L, ConfigurationTestContext.ReadRevision(context.BackupPath));
    }

    [Fact]
    public async Task UnsupportedPrimaryEnvelopeDoesNotFallbackToBackup()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        await store.SaveAsync(ConfigurationTestContext.CreateEmptyConfiguration(), 0);
        await store.SaveAsync(ConfigurationTestContext.CreateOrphanAppConfiguration(), 1);
        context.WriteConfigurationEnvelope(revision: 2, envelopeVersion: 2);

        var loaded = await store.LoadAsync();

        Assert.Equal(DockConfigurationLoadStatus.UnsupportedEnvelopeVersion, loaded.Status);
        Assert.Null(loaded.Configuration);
        Assert.Equal(DockConfigurationStoreErrorCodes.UnsupportedEnvelope, loaded.Error!.Code);
    }

    [Fact]
    public async Task RecoveryLeavesCorruptPrimaryAndSubsequentSaveSucceeds()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        await store.SaveAsync(ConfigurationTestContext.CreateEmptyConfiguration(), 0);
        await store.SaveAsync(ConfigurationTestContext.CreateOrphanAppConfiguration(), 1);
        context.WriteConfigurationFile("{");

        var recovered = await store.LoadAsync();
        Assert.Equal(DockConfigurationLoadStatus.RecoveredFromBackup, recovered.Status);
        Assert.Equal(1L, recovered.Revision);

        var saveResult = await store.SaveAsync(
            recovered.Configuration!,
            expectedRevision: recovered.Revision);
        Assert.Equal(DockConfigurationSaveStatus.Saved, saveResult.Status);
        Assert.Equal(2L, saveResult.Revision);

        var corruptCopies = Directory.GetFiles(
            context.RootPath,
            DockConfigurationStore.DefaultConfigurationFileName + ".corrupt-*");
        Assert.Single(corruptCopies);

        var loaded = await store.LoadAsync();
        Assert.Equal(DockConfigurationLoadStatus.Loaded, loaded.Status);
        Assert.Equal(2L, loaded.Revision);
    }

    [Fact]
    public async Task MissingPrimaryWithValidBackupCanContinueSaving()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        await store.SaveAsync(ConfigurationTestContext.CreateEmptyConfiguration(), 0);
        await store.SaveAsync(ConfigurationTestContext.CreateOrphanAppConfiguration(), 1);
        File.Delete(context.ConfigurationPath);

        var recovered = await store.LoadAsync();
        Assert.Equal(DockConfigurationLoadStatus.RecoveredFromBackup, recovered.Status);
        Assert.Equal(1L, recovered.Revision);

        var saveResult = await store.SaveAsync(
            recovered.Configuration!,
            expectedRevision: recovered.Revision);
        Assert.Equal(DockConfigurationSaveStatus.Saved, saveResult.Status);
        Assert.Equal(2L, saveResult.Revision);

        var loaded = await store.LoadAsync();
        Assert.Equal(DockConfigurationLoadStatus.Loaded, loaded.Status);
        Assert.Equal(2L, loaded.Revision);
    }

    [Fact]
    public async Task BackupWriteFailureLeavesPrimaryAndRevisionUnchanged()
    {
        using var context = new ConfigurationTestContext();
        var store = context.CreateStore();

        await store.SaveAsync(ConfigurationTestContext.CreateEmptyConfiguration(), 0);
        var originalText = context.ReadConfigurationFile();
        Directory.CreateDirectory(context.BackupPath);

        var result = await store.SaveAsync(
            ConfigurationTestContext.CreateOrphanAppConfiguration(),
            expectedRevision: 1);

        Assert.Equal(DockConfigurationSaveStatus.Failed, result.Status);
        Assert.Equal(DockConfigurationStoreErrorCodes.BackupWriteFailed, result.Error!.Code);
        Assert.Equal(originalText, context.ReadConfigurationFile());

        var loaded = await store.LoadAsync();
        Assert.Equal(DockConfigurationLoadStatus.Loaded, loaded.Status);
        Assert.Equal(1L, loaded.Revision);
    }
}
