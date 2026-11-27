using System.Text.Json;
using LeonWinDock.Core.Apps;
using LeonWinDock.Core.Configuration;

namespace LeonWinDock.Platform.Windows.Configuration;

/// <summary>
/// Windows 用户级 Dock 配置存储。JSON 与文件系统实现只存在于 Platform.Windows，Core 仅依赖存储契约。
/// </summary>
public sealed class DockConfigurationStore : IDockConfigurationStore
{
    /// <summary>默认配置文件名。</summary>
    public const string DefaultConfigurationFileName = "DockConfiguration.json";

    private const string BackupFileSuffix = ".bak";
    private const string LockFileSuffix = ".lock";
    private const string CorruptFileMarker = ".corrupt-";
    private const int LockRetryDelayMilliseconds = 10;

    private readonly string _configurationPath;
    private readonly string _backupPath;
    private readonly string _lockPath;
    private readonly string _directoryPath;

    /// <summary>使用当前 Windows 用户的本地应用数据目录创建存储。</summary>
    public DockConfigurationStore()
        : this(GetDefaultConfigurationPath())
    {
    }

    /// <summary>
    /// 使用指定的绝对配置文件路径创建存储。测试必须传入临时目录中的绝对路径。
    /// </summary>
    public DockConfigurationStore(string configurationPath)
    {
        if (string.IsNullOrWhiteSpace(configurationPath))
        {
            throw new ArgumentException("配置路径不能为空。", nameof(configurationPath));
        }

        if (!Path.IsPathFullyQualified(configurationPath))
        {
            throw new ArgumentException("配置路径必须是绝对路径。", nameof(configurationPath));
        }

        var fullPath = Path.GetFullPath(configurationPath);
        var directoryPath = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrEmpty(directoryPath))
        {
            throw new ArgumentException("配置路径必须包含目录。", nameof(configurationPath));
        }

        _configurationPath = fullPath;
        _directoryPath = directoryPath;
        _backupPath = fullPath + BackupFileSuffix;
        _lockPath = fullPath + LockFileSuffix;
    }

    /// <summary>当前主配置文件绝对路径。</summary>
    public string ConfigurationPath => _configurationPath;

    /// <summary>当前备份文件绝对路径。</summary>
    public string BackupPath => _backupPath;

    /// <summary>
    /// 返回 <c>%LOCALAPPDATA%\LeonWinDock\DockConfiguration.json</c>。
    /// 不依赖当前工作目录或程序安装目录。
    /// </summary>
    public static string GetDefaultConfigurationPath()
    {
        var localApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localApplicationData))
        {
            throw new InvalidOperationException("无法获取当前用户的 LocalApplicationData 目录。");
        }

        return Path.Combine(localApplicationData, "LeonWinDock", DefaultConfigurationFileName);
    }

    /// <inheritdoc />
    public async Task<DockConfigurationLoadResult> LoadAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!Directory.Exists(_directoryPath))
        {
            return DockConfigurationLoadResult.NotFound();
        }

        try
        {
            await using var lockHandle = await AcquireFileLockAsync(cancellationToken).ConfigureAwait(false);
            return await LoadCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (UnauthorizedAccessException exception)
        {
            return DockConfigurationLoadResult.Failed(CreateAccessError(exception));
        }
        catch (IOException exception)
        {
            return DockConfigurationLoadResult.Failed(CreateIoError(exception));
        }
    }

    /// <inheritdoc />
    public async Task<DockConfigurationSaveResult> SaveAsync(
        DockConfiguration configuration,
        long expectedRevision,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (expectedRevision < 0)
        {
            return DockConfigurationSaveResult.Failed(new DockConfigurationStoreError(
                DockConfigurationStoreErrorCodes.RevisionInvalid,
                "expectedRevision 不能为负数。"));
        }

        if (configuration is null)
        {
            return DockConfigurationSaveResult.ValidationFailed(
                DockConfigurationValidator.Validate(null));
        }

        if (configuration.SchemaVersion != DockConfiguration.CurrentSchemaVersion)
        {
            return DockConfigurationSaveResult.UnsupportedSchemaVersion(new DockConfigurationStoreError(
                DockConfigurationStoreErrorCodes.UnsupportedSchema,
                $"SchemaVersion 必须为 {DockConfiguration.CurrentSchemaVersion}。"));
        }

        // 在第一次真正异步等待前建立快照，避免保存期间调用方修改集合影响序列化结果。
        var snapshot = CreateSnapshot(configuration);
        var validationErrors = DockConfigurationValidator.Validate(snapshot);
        if (validationErrors.Count > 0)
        {
            return DockConfigurationSaveResult.ValidationFailed(validationErrors);
        }

        try
        {
            Directory.CreateDirectory(_directoryPath);
            await using var lockHandle = await AcquireFileLockAsync(cancellationToken).ConfigureAwait(false);
            return await SaveCoreAsync(snapshot, expectedRevision, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (JsonException exception)
        {
            return DockConfigurationSaveResult.Failed(CreateSerializationError(exception));
        }
        catch (NotSupportedException exception)
        {
            return DockConfigurationSaveResult.Failed(CreateSerializationError(exception));
        }
        catch (UnauthorizedAccessException exception)
        {
            return DockConfigurationSaveResult.Failed(CreateAccessError(exception));
        }
        catch (IOException exception)
        {
            return DockConfigurationSaveResult.Failed(CreateIoError(exception));
        }
    }

    private async Task<DockConfigurationLoadResult> LoadCoreAsync(CancellationToken cancellationToken)
    {
        var primary = await ReadEnvelopeAsync(_configurationPath, cancellationToken).ConfigureAwait(false);

        switch (primary.Status)
        {
            case EnvelopeReadStatus.Success:
                return DockConfigurationLoadResult.Loaded(primary.Configuration!, primary.Revision);

            case EnvelopeReadStatus.NotFound:
                return await LoadWhenPrimaryMissingAsync(cancellationToken).ConfigureAwait(false);

            case EnvelopeReadStatus.UnsupportedEnvelope:
                return DockConfigurationLoadResult.UnsupportedEnvelopeVersion(primary.Error!);

            case EnvelopeReadStatus.UnsupportedSchema:
                return DockConfigurationLoadResult.UnsupportedSchemaVersion(primary.Error!);

            case EnvelopeReadStatus.Failed:
                return DockConfigurationLoadResult.Failed(primary.Error!);

            case EnvelopeReadStatus.InvalidJson:
            case EnvelopeReadStatus.InvalidData:
            case EnvelopeReadStatus.RevisionInvalid:
                return await LoadWhenPrimaryInvalidAsync(primary, cancellationToken).ConfigureAwait(false);

            default:
                return DockConfigurationLoadResult.Failed(CreateUnavailableError());
        }
    }

    private async Task<DockConfigurationLoadResult> LoadWhenPrimaryMissingAsync(
        CancellationToken cancellationToken)
    {
        var backup = await ReadEnvelopeAsync(_backupPath, cancellationToken).ConfigureAwait(false);

        return backup.Status switch
        {
            EnvelopeReadStatus.Success =>
                DockConfigurationLoadResult.RecoveredFromBackup(backup.Configuration!, backup.Revision),

            EnvelopeReadStatus.NotFound => DockConfigurationLoadResult.NotFound(),

            EnvelopeReadStatus.UnsupportedEnvelope =>
                DockConfigurationLoadResult.UnsupportedEnvelopeVersion(backup.Error!),

            EnvelopeReadStatus.UnsupportedSchema =>
                DockConfigurationLoadResult.UnsupportedSchemaVersion(backup.Error!),

            EnvelopeReadStatus.Failed => DockConfigurationLoadResult.Failed(backup.Error!),

            _ => DockConfigurationLoadResult.Invalid(
                backup.ValidationErrors,
                new DockConfigurationStoreError(
                    DockConfigurationStoreErrorCodes.BackupUnavailable,
                    "主配置不存在，备份配置也不可用。")),
        };
    }

    private async Task<DockConfigurationLoadResult> LoadWhenPrimaryInvalidAsync(
        EnvelopeReadResult primary,
        CancellationToken cancellationToken)
    {
        var backup = await ReadEnvelopeAsync(_backupPath, cancellationToken).ConfigureAwait(false);

        return backup.Status switch
        {
            EnvelopeReadStatus.Success =>
                DockConfigurationLoadResult.RecoveredFromBackup(backup.Configuration!, backup.Revision),

            EnvelopeReadStatus.NotFound => DockConfigurationLoadResult.Invalid(
                primary.ValidationErrors,
                primary.Error ?? CreateInvalidDataError()),

            EnvelopeReadStatus.UnsupportedEnvelope =>
                DockConfigurationLoadResult.UnsupportedEnvelopeVersion(backup.Error!),

            EnvelopeReadStatus.UnsupportedSchema =>
                DockConfigurationLoadResult.UnsupportedSchemaVersion(backup.Error!),

            EnvelopeReadStatus.Failed => DockConfigurationLoadResult.Failed(backup.Error!),

            _ => DockConfigurationLoadResult.Invalid(
                primary.ValidationErrors,
                new DockConfigurationStoreError(
                    DockConfigurationStoreErrorCodes.RecoveryFailed,
                    "主配置与备份配置均无法安全加载。")),
        };
    }

    private async Task<DockConfigurationSaveResult> SaveCoreAsync(
        DockConfiguration snapshot,
        long expectedRevision,
        CancellationToken cancellationToken)
    {
        var inspection = await InspectForSaveAsync(cancellationToken).ConfigureAwait(false);
        if (inspection.Failure is not null)
        {
            return inspection.Failure;
        }

        var currentRevision = inspection.Revision;
        if (currentRevision == long.MaxValue)
        {
            return DockConfigurationSaveResult.Failed(new DockConfigurationStoreError(
                DockConfigurationStoreErrorCodes.RevisionOverflow,
                "Revision 已达到 long.MaxValue，不能继续增加。"));
        }

        if (expectedRevision != currentRevision)
        {
            return DockConfigurationSaveResult.RevisionConflict(currentRevision);
        }

        var newRevision = currentRevision + 1;
        var temporaryPath = CreateTemporaryPath(_configurationPath);

        try
        {
            var envelope = new StorageEnvelope(
                DockConfigurationJson.EnvelopeVersion,
                newRevision,
                snapshot);

            await WriteEnvelopeAsync(temporaryPath, envelope, cancellationToken).ConfigureAwait(false);

            var verification = await ReadEnvelopeAsync(temporaryPath, cancellationToken).ConfigureAwait(false);
            if (verification.Status != EnvelopeReadStatus.Success ||
                verification.Revision != newRevision)
            {
                return DockConfigurationSaveResult.Failed(new DockConfigurationStoreError(
                    DockConfigurationStoreErrorCodes.SerializationFailed,
                    "写入临时配置后无法重新读取或验证。"));
            }

            if (inspection.MainValid)
            {
                try
                {
                    await UpdateBackupAsync(currentRevision, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception) when (
                    exception is IOException or UnauthorizedAccessException or NotSupportedException)
                {
                    return DockConfigurationSaveResult.Failed(CreateBackupWriteError(exception));
                }
            }
            else if (inspection.MainExists)
            {
                try
                {
                    await QuarantineCorruptPrimaryAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception) when (
                    exception is IOException or UnauthorizedAccessException or NotSupportedException)
                {
                    return DockConfigurationSaveResult.Failed(CreateRecoveryError(exception));
                }
            }

            try
            {
                ReplaceFile(temporaryPath, _configurationPath);
            }
            catch (UnauthorizedAccessException exception)
            {
                return DockConfigurationSaveResult.Failed(CreateAccessError(exception));
            }
            catch (IOException exception)
            {
                return DockConfigurationSaveResult.Failed(CreateIoError(exception));
            }
            catch (NotSupportedException exception)
            {
                return DockConfigurationSaveResult.Failed(CreateIoError(exception));
            }

            return DockConfigurationSaveResult.Saved(newRevision);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (JsonException exception)
        {
            return DockConfigurationSaveResult.Failed(CreateSerializationError(exception));
        }
        catch (NotSupportedException exception)
        {
            return DockConfigurationSaveResult.Failed(CreateSerializationError(exception));
        }
        catch (UnauthorizedAccessException exception)
        {
            return DockConfigurationSaveResult.Failed(CreateAccessError(exception));
        }
        catch (IOException exception)
        {
            return DockConfigurationSaveResult.Failed(CreateIoError(exception));
        }
        finally
        {
            TryDeleteFile(temporaryPath);
        }
    }

    private async Task<SaveInspection> InspectForSaveAsync(CancellationToken cancellationToken)
    {
        var primary = await ReadEnvelopeAsync(_configurationPath, cancellationToken).ConfigureAwait(false);

        switch (primary.Status)
        {
            case EnvelopeReadStatus.Success:
                return new SaveInspection(primary.Revision, MainExists: true, MainValid: true, Failure: null);

            case EnvelopeReadStatus.NotFound:
                return await InspectWhenPrimaryMissingAsync(cancellationToken).ConfigureAwait(false);

            case EnvelopeReadStatus.UnsupportedEnvelope:
                return SaveInspection.Failed(
                    DockConfigurationSaveResult.UnsupportedEnvelopeVersion(primary.Error!));

            case EnvelopeReadStatus.UnsupportedSchema:
                return SaveInspection.Failed(
                    DockConfigurationSaveResult.UnsupportedSchemaVersion(primary.Error!));

            case EnvelopeReadStatus.Failed:
                return SaveInspection.Failed(DockConfigurationSaveResult.Failed(primary.Error!));

            case EnvelopeReadStatus.InvalidJson:
            case EnvelopeReadStatus.InvalidData:
            case EnvelopeReadStatus.RevisionInvalid:
                return await InspectWhenPrimaryInvalidAsync(primary, cancellationToken).ConfigureAwait(false);

            default:
                return SaveInspection.Failed(DockConfigurationSaveResult.Failed(CreateUnavailableError()));
        }
    }

    private async Task<SaveInspection> InspectWhenPrimaryMissingAsync(
        CancellationToken cancellationToken)
    {
        var backup = await ReadEnvelopeAsync(_backupPath, cancellationToken).ConfigureAwait(false);

        return backup.Status switch
        {
            EnvelopeReadStatus.Success =>
                new SaveInspection(backup.Revision, MainExists: false, MainValid: false, Failure: null),

            EnvelopeReadStatus.NotFound =>
                new SaveInspection(0, MainExists: false, MainValid: false, Failure: null),

            EnvelopeReadStatus.UnsupportedEnvelope =>
                SaveInspection.Failed(DockConfigurationSaveResult.UnsupportedEnvelopeVersion(backup.Error!)),

            EnvelopeReadStatus.UnsupportedSchema =>
                SaveInspection.Failed(DockConfigurationSaveResult.UnsupportedSchemaVersion(backup.Error!)),

            EnvelopeReadStatus.Failed =>
                SaveInspection.Failed(DockConfigurationSaveResult.Failed(backup.Error!)),

            _ => SaveInspection.Failed(DockConfigurationSaveResult.Failed(new DockConfigurationStoreError(
                DockConfigurationStoreErrorCodes.BackupUnavailable,
                "主配置不存在，备份配置不可用或损坏，无法确认当前 Revision。"))),
        };
    }

    private async Task<SaveInspection> InspectWhenPrimaryInvalidAsync(
        EnvelopeReadResult primary,
        CancellationToken cancellationToken)
    {
        var backup = await ReadEnvelopeAsync(_backupPath, cancellationToken).ConfigureAwait(false);

        return backup.Status switch
        {
            EnvelopeReadStatus.Success =>
                new SaveInspection(backup.Revision, MainExists: true, MainValid: false, Failure: null),

            EnvelopeReadStatus.UnsupportedEnvelope =>
                SaveInspection.Failed(DockConfigurationSaveResult.UnsupportedEnvelopeVersion(backup.Error!)),

            EnvelopeReadStatus.UnsupportedSchema =>
                SaveInspection.Failed(DockConfigurationSaveResult.UnsupportedSchemaVersion(backup.Error!)),

            EnvelopeReadStatus.Failed =>
                SaveInspection.Failed(DockConfigurationSaveResult.Failed(backup.Error!)),

            _ => SaveInspection.Failed(DockConfigurationSaveResult.Failed(new DockConfigurationStoreError(
                DockConfigurationStoreErrorCodes.RecoveryFailed,
                $"主配置损坏且没有可用备份，无法安全保存。主配置错误：{primary.Error?.Code ?? DockConfigurationStoreErrorCodes.InvalidData}。"))),
        };
    }

    private async Task UpdateBackupAsync(long expectedRevision, CancellationToken cancellationToken)
    {
        var temporaryPath = CreateTemporaryPath(_backupPath);

        try
        {
            await CopyFileAsync(_configurationPath, temporaryPath, cancellationToken).ConfigureAwait(false);

            var verification = await ReadEnvelopeAsync(temporaryPath, cancellationToken).ConfigureAwait(false);
            if (verification.Status != EnvelopeReadStatus.Success ||
                verification.Revision != expectedRevision)
            {
                throw new IOException("备份候选文件无法重新读取或验证。");
            }

            ReplaceFile(temporaryPath, _backupPath);
        }
        finally
        {
            TryDeleteFile(temporaryPath);
        }
    }

    private async Task QuarantineCorruptPrimaryAsync(CancellationToken cancellationToken)
    {
        var quarantinePath = _configurationPath + CorruptFileMarker + Guid.NewGuid().ToString("N");
        await CopyFileAsync(_configurationPath, quarantinePath, cancellationToken).ConfigureAwait(false);
    }

    private static async Task WriteEnvelopeAsync(
        string path,
        StorageEnvelope envelope,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.WriteThrough);

        await JsonSerializer.SerializeAsync(
            stream,
            envelope,
            DockConfigurationJson.Options,
            cancellationToken).ConfigureAwait(false);

        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        stream.Flush(flushToDisk: true);
    }

    private static async Task CopyFileAsync(
        string sourcePath,
        string destinationPath,
        CancellationToken cancellationToken)
    {
        await using var source = new FileStream(
            sourcePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

        await using var destination = new FileStream(
            destinationPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.WriteThrough);

        await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
        await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
        destination.Flush(flushToDisk: true);
    }

    private async Task<FileStream> AcquireFileLockAsync(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_directoryPath);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                return new FileStream(
                    _lockPath,
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None,
                    bufferSize: 1,
                    FileOptions.Asynchronous);
            }
            catch (IOException exception) when (IsSharingViolation(exception))
            {
                await Task.Delay(LockRetryDelayMilliseconds, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static bool IsSharingViolation(IOException exception) =>
        exception.HResult is unchecked((int)0x80070020) or unchecked((int)0x80070021);

    private static void ReplaceFile(string sourcePath, string destinationPath)
    {
        if (File.Exists(destinationPath))
        {
            File.Replace(
                sourcePath,
                destinationPath,
                destinationBackupFileName: null,
                ignoreMetadataErrors: true);
            return;
        }

        File.Move(sourcePath, destinationPath);
    }

    private static string CreateTemporaryPath(string targetPath)
    {
        var directoryPath = Path.GetDirectoryName(targetPath)
            ?? throw new InvalidOperationException("目标文件必须具有目录。");
        var fileName = Path.GetFileName(targetPath);
        return Path.Combine(directoryPath, $"{fileName}.{Guid.NewGuid():N}.tmp");
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // 清理失败不应覆盖已经确定的保存/加载结果。
        }
        catch (UnauthorizedAccessException)
        {
            // 清理失败不应覆盖已经确定的保存/加载结果。
        }
    }

    private static DockConfiguration CreateSnapshot(DockConfiguration configuration)
    {
        var apps = configuration.Apps is null
            ? null!
            : configuration.Apps.Select(CloneApp).ToArray();

        var entries = configuration.Entries is null
            ? null!
            : configuration.Entries.Select(CloneEntry).ToArray();

        return new DockConfiguration
        {
            SchemaVersion = configuration.SchemaVersion,
            Apps = apps,
            Entries = entries,
        };
    }

    private static AppItem CloneApp(AppItem app)
    {
        if (app is null)
        {
            return null!;
        }

        var launch = app.Launch is null
            ? null!
            : new AppLaunchDescriptor
            {
                Kind = app.Launch.Kind,
                Target = app.Launch.Target,
                Arguments = app.Launch.Arguments is null
                    ? null!
                    : app.Launch.Arguments.ToArray(),
                WorkingDirectory = app.Launch.WorkingDirectory,
            };

        var icon = app.Icon is null
            ? null!
            : new AppIconDescriptor
            {
                Kind = app.Icon.Kind,
                Reference = app.Icon.Reference,
            };

        return new AppItem
        {
            Id = app.Id,
            DisplayName = app.DisplayName,
            Kind = app.Kind,
            Launch = launch,
            Icon = icon,
            IsSystemPreset = app.IsSystemPreset,
        };
    }

    private static DockEntry CloneEntry(DockEntry entry)
    {
        if (entry is null)
        {
            return null!;
        }

        return new DockEntry { AppId = entry.AppId };
    }

    private static async Task<EnvelopeReadResult> ReadEnvelopeAsync(
        string path,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 4096,
                FileOptions.Asynchronous | FileOptions.SequentialScan);

            var envelope = await JsonSerializer.DeserializeAsync<StorageEnvelopeDto>(
                stream,
                DockConfigurationJson.Options,
                cancellationToken).ConfigureAwait(false);

            if (envelope is null)
            {
                return EnvelopeReadResult.InvalidData(
                    [],
                    new DockConfigurationStoreError(
                        DockConfigurationStoreErrorCodes.InvalidData,
                        "配置存储根对象不能为 null。"));
            }

            if (envelope.EnvelopeVersion is null)
            {
                return EnvelopeReadResult.InvalidData(
                    [],
                    new DockConfigurationStoreError(
                        DockConfigurationStoreErrorCodes.InvalidData,
                        "存储信封缺少 envelopeVersion。"));
            }

            if (envelope.EnvelopeVersion != DockConfigurationJson.EnvelopeVersion)
            {
                return EnvelopeReadResult.UnsupportedEnvelope(new DockConfigurationStoreError(
                    DockConfigurationStoreErrorCodes.UnsupportedEnvelope,
                    $"EnvelopeVersion {envelope.EnvelopeVersion} 不受支持，当前只支持 {DockConfigurationJson.EnvelopeVersion}。"));
            }

            if (envelope.Revision is null)
            {
                return EnvelopeReadResult.InvalidData(
                    [],
                    new DockConfigurationStoreError(
                        DockConfigurationStoreErrorCodes.InvalidData,
                        "存储信封缺少 revision。"));
            }

            if (envelope.Revision < 0)
            {
                return EnvelopeReadResult.RevisionInvalid(new DockConfigurationStoreError(
                    DockConfigurationStoreErrorCodes.RevisionInvalid,
                    "Revision 不能为负数。"));
            }

            if (envelope.Configuration is null)
            {
                return EnvelopeReadResult.InvalidData(
                    [],
                    new DockConfigurationStoreError(
                        DockConfigurationStoreErrorCodes.InvalidData,
                        "存储信封缺少 configuration 或其为 null。"));
            }

            var configurationDto = envelope.Configuration;
            if (configurationDto.SchemaVersion is null)
            {
                return EnvelopeReadResult.InvalidData(
                    [],
                    new DockConfigurationStoreError(
                        DockConfigurationStoreErrorCodes.InvalidData,
                        "configuration 缺少 schemaVersion。"));
            }

            if (configurationDto.SchemaVersion != DockConfiguration.CurrentSchemaVersion)
            {
                return EnvelopeReadResult.UnsupportedSchema(new DockConfigurationStoreError(
                    DockConfigurationStoreErrorCodes.UnsupportedSchema,
                    $"SchemaVersion {configurationDto.SchemaVersion} 不受支持，当前只支持 {DockConfiguration.CurrentSchemaVersion}。"));
            }

            var configuration = new DockConfiguration
            {
                SchemaVersion = configurationDto.SchemaVersion.Value,
                Apps = configurationDto.Apps is null
                    ? null!
                    : (IReadOnlyList<AppItem>)configurationDto.Apps,
                Entries = configurationDto.Entries is null
                    ? null!
                    : (IReadOnlyList<DockEntry>)configurationDto.Entries,
            };

            var validationErrors = DockConfigurationValidator.Validate(configuration);
            if (validationErrors.Count > 0)
            {
                return EnvelopeReadResult.InvalidData(
                    validationErrors,
                    CreateInvalidDataError());
            }

            return EnvelopeReadResult.Success(configuration, envelope.Revision.Value);
        }
        catch (FileNotFoundException)
        {
            return EnvelopeReadResult.NotFound();
        }
        catch (DirectoryNotFoundException)
        {
            return EnvelopeReadResult.NotFound();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (JsonException exception)
        {
            return EnvelopeReadResult.InvalidJson(new DockConfigurationStoreError(
                DockConfigurationStoreErrorCodes.InvalidJson,
                $"配置文件不是合法 JSON 或字段格式无效：{exception.Message}"));
        }
        catch (NotSupportedException exception)
        {
            return EnvelopeReadResult.InvalidData(
                [],
                new DockConfigurationStoreError(
                    DockConfigurationStoreErrorCodes.InvalidData,
                    $"配置文件包含不支持的数据：{exception.Message}"));
        }
        catch (UnauthorizedAccessException exception)
        {
            return EnvelopeReadResult.Failed(CreateAccessError(exception));
        }
        catch (IOException exception)
        {
            return EnvelopeReadResult.Failed(CreateIoError(exception));
        }
    }

    private static DockConfigurationStoreError CreateInvalidDataError() =>
        new(
            DockConfigurationStoreErrorCodes.InvalidData,
            "配置内容未通过结构验证。");

    private static DockConfigurationStoreError CreateUnavailableError() =>
        new(
            DockConfigurationStoreErrorCodes.InvalidData,
            "配置存储暂时不可用。");

    private static DockConfigurationStoreError CreateAccessError(Exception exception) =>
        new(
            DockConfigurationStoreErrorCodes.AccessDenied,
            $"无法访问配置文件：{exception.Message}");

    private static DockConfigurationStoreError CreateIoError(Exception exception) =>
        new(
            DockConfigurationStoreErrorCodes.IoError,
            $"配置读写 I/O 错误：{exception.Message}");

    private static DockConfigurationStoreError CreateSerializationError(Exception exception) =>
        new(
            DockConfigurationStoreErrorCodes.SerializationFailed,
            $"配置序列化或临时文件校验失败：{exception.Message}");

    private static DockConfigurationStoreError CreateBackupWriteError(Exception exception) =>
        new(
            DockConfigurationStoreErrorCodes.BackupWriteFailed,
            $"更新备份文件失败：{exception.Message}");

    private static DockConfigurationStoreError CreateRecoveryError(Exception exception) =>
        new(
            DockConfigurationStoreErrorCodes.RecoveryFailed,
            $"保存前保留损坏主配置失败：{exception.Message}");

    private enum EnvelopeReadStatus
    {
        Success,
        NotFound,
        InvalidJson,
        InvalidData,
        UnsupportedEnvelope,
        UnsupportedSchema,
        RevisionInvalid,
        Failed,
    }

    private sealed record EnvelopeReadResult(
        EnvelopeReadStatus Status,
        DockConfiguration? Configuration,
        long Revision,
        IReadOnlyList<DockConfigurationValidationError> ValidationErrors,
        DockConfigurationStoreError? Error)
    {
        public static EnvelopeReadResult Success(DockConfiguration configuration, long revision) =>
            new(EnvelopeReadStatus.Success, configuration, revision, [], null);

        public static EnvelopeReadResult NotFound() =>
            new(EnvelopeReadStatus.NotFound, null, 0, [], null);

        public static EnvelopeReadResult InvalidJson(DockConfigurationStoreError error) =>
            new(EnvelopeReadStatus.InvalidJson, null, 0, [], error);

        public static EnvelopeReadResult InvalidData(
            IReadOnlyList<DockConfigurationValidationError> validationErrors,
            DockConfigurationStoreError error) =>
            new(EnvelopeReadStatus.InvalidData, null, 0, validationErrors, error);

        public static EnvelopeReadResult UnsupportedEnvelope(DockConfigurationStoreError error) =>
            new(EnvelopeReadStatus.UnsupportedEnvelope, null, 0, [], error);

        public static EnvelopeReadResult UnsupportedSchema(DockConfigurationStoreError error) =>
            new(EnvelopeReadStatus.UnsupportedSchema, null, 0, [], error);

        public static EnvelopeReadResult RevisionInvalid(DockConfigurationStoreError error) =>
            new(EnvelopeReadStatus.RevisionInvalid, null, 0, [], error);

        public static EnvelopeReadResult Failed(DockConfigurationStoreError error) =>
            new(EnvelopeReadStatus.Failed, null, 0, [], error);
    }

    private sealed record SaveInspection(
        long Revision,
        bool MainExists,
        bool MainValid,
        DockConfigurationSaveResult? Failure)
    {
        public static SaveInspection Failed(DockConfigurationSaveResult result) =>
            new(0, MainExists: false, MainValid: false, result);
    }
}
