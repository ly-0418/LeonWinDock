using System.Runtime.InteropServices;
using LeonWinDock.Core.Apps;

namespace LeonWinDock.Platform.Windows.Apps;

/// <summary>
/// Windows 启动器：调用线程只做纯内存结构校验并入队，所有文件系统、Shell、COM
/// 和进程创建都在唯一的持久 STA worker 上执行。
/// </summary>
public sealed class WindowsAppLauncher : IAppLauncher, IAsyncDisposable
{
    private const uint CoinitApartmentThreaded = 0x2;
    private const uint CoinitDisableOle1dde = 0x4;

    private readonly IWindowsLaunchChannel _channel;
    private readonly object _queueLock = new();
    private readonly Queue<LaunchJob> _queue = [];
    private readonly SemaphoreSlim _signal = new(0);
    private readonly Thread _workerThread;
    private readonly TaskCompletionSource _workerReady =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _workerCompleted =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private volatile bool _stopping;
    private volatile bool _comAvailable;
    private int _workerThreadId = -1;
    private int _disposed;

    /// <summary>创建真实 Windows 启动器。</summary>
    public WindowsAppLauncher()
        : this(new WindowsLaunchChannel())
    {
    }

    /// <summary>测试注入通道；生产代码使用默认构造。</summary>
    internal WindowsAppLauncher(IWindowsLaunchChannel channel)
    {
        ArgumentNullException.ThrowIfNull(channel);
        _channel = channel;
        _workerThread = new Thread(RunWorker)
        {
            IsBackground = true,
            Name = "LeonWinDock.AppLauncher",
        };
        _workerThread.SetApartmentState(ApartmentState.STA);
        _workerThread.Start();
    }

    /// <summary>仅供同程序集测试读取 worker 线程 ID；不是运行状态 API。</summary>
    internal int WorkerThreadId => Volatile.Read(ref _workerThreadId);

    /// <summary>worker 完成 COM 初始化（或初始化失败）后完成，仅供测试同步。</summary>
    internal Task WorkerReady => _workerReady.Task;

    /// <summary>COM 是否在当前 worker 上可用；仅供测试与诊断。</summary>
    internal bool ComAvailable => _comAvailable;

    /// <inheritdoc />
    public Task<AppLaunchResult> LaunchAsync(
        AppLaunchDescriptor descriptor,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<AppLaunchResult>(cancellationToken);
        }

        var validation = ValidateDescriptor(descriptor);
        if (validation is not null)
        {
            return Task.FromResult(validation);
        }

        if (descriptor.Kind == AppLaunchKind.BuiltInCommand)
        {
            return Task.FromResult(
                AppLaunchResult.Unsupported("BuiltInCommand 尚未实现，当前不执行任何内置命令。"));
        }

        var completion = new TaskCompletionSource<AppLaunchResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var job = new LaunchJob(descriptor, completion, cancellationToken);

        lock (_queueLock)
        {
            if (Volatile.Read(ref _disposed) != 0 || _stopping)
            {
                completion.TrySetException(new ObjectDisposedException(nameof(WindowsAppLauncher)));
                return completion.Task;
            }

            _queue.Enqueue(job);
        }

        _signal.Release();
        return completion.Task;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            await _workerCompleted.Task.ConfigureAwait(false);
            return;
        }

        LaunchJob[] pending;
        lock (_queueLock)
        {
            _stopping = true;
            pending = _queue.ToArray();
            _queue.Clear();
        }

        foreach (var job in pending)
        {
            job.Completion.TrySetCanceled(new CancellationToken(canceled: true));
        }

        _signal.Release();
        await _workerCompleted.Task.ConfigureAwait(false);
        _signal.Dispose();
    }

    private void RunWorker()
    {
        var comInitialized = false;
        try
        {
            var hr = Native.CoInitializeEx(
                IntPtr.Zero,
                CoinitApartmentThreaded | CoinitDisableOle1dde);
            comInitialized = hr >= 0;
            _comAvailable = hr >= 0;
            Volatile.Write(ref _workerThreadId, Environment.CurrentManagedThreadId);
            _workerReady.TrySetResult();

            while (true)
            {
                _signal.Wait();
                LaunchJob? job = null;
                lock (_queueLock)
                {
                    if (_queue.Count > 0)
                    {
                        job = _queue.Dequeue();
                    }
                    else if (_stopping)
                    {
                        break;
                    }
                }

                if (job is null)
                {
                    continue;
                }

                if (_stopping || job.CancellationToken.IsCancellationRequested)
                {
                    job.Completion.TrySetCanceled(new CancellationToken(canceled: true));
                    continue;
                }

                AppLaunchResult result;
                try
                {
                    result = Execute(job.Descriptor);
                }
                catch (OperationCanceledException)
                {
                    // 启动 API 开始后不再响应取消；通道本身不接收 token。
                    job.Completion.TrySetCanceled(new CancellationToken(canceled: true));
                    continue;
                }
                catch (Exception exception)
                {
                    result = LaunchFailureMapper.MapUnexpected(exception, job.Descriptor.Kind);
                }

                job.Completion.TrySetResult(result);
            }
        }
        catch (Exception)
        {
            _workerReady.TrySetResult();
        }
        finally
        {
            if (comInitialized)
            {
                Native.CoUninitialize();
            }

            CancelPendingJobs();
            _workerCompleted.TrySetResult();
        }
    }

    private void CancelPendingJobs()
    {
        LaunchJob[] remaining;
        lock (_queueLock)
        {
            remaining = _queue.ToArray();
            _queue.Clear();
        }

        foreach (var job in remaining)
        {
            job.Completion.TrySetCanceled(new CancellationToken(canceled: true));
        }
    }

    private AppLaunchResult Execute(AppLaunchDescriptor descriptor)
    {
        switch (descriptor.Kind)
        {
            case AppLaunchKind.Executable:
            {
                var target = Environment.ExpandEnvironmentVariables(descriptor.Target);
                if (!File.Exists(target))
                {
                    return NotFound("Executable source was not found.");
                }

                var workingDirectory = descriptor.WorkingDirectory is null
                    ? null
                    : Environment.ExpandEnvironmentVariables(descriptor.WorkingDirectory);
                return _channel.LaunchExecutable(
                    new ExecutableLaunchRequest(target, descriptor.Arguments, workingDirectory));
            }

            case AppLaunchKind.ShortcutFile:
            {
                if (!ComAvailable)
                {
                    return ComFailure("COM is not available for Shell launch.");
                }

                var target = Environment.ExpandEnvironmentVariables(descriptor.Target);
                if (!File.Exists(target))
                {
                    return NotFound("Shortcut source was not found.");
                }

                return _channel.LaunchShell(AppLaunchKind.ShortcutFile, target);
            }

            case AppLaunchKind.FileSystemItem:
            {
                if (!ComAvailable)
                {
                    return ComFailure("COM is not available for Shell launch.");
                }

                var target = Environment.ExpandEnvironmentVariables(descriptor.Target);
                if (!File.Exists(target) && !Directory.Exists(target))
                {
                    return NotFound("File system source was not found.");
                }

                return _channel.LaunchShell(AppLaunchKind.FileSystemItem, target);
            }

            case AppLaunchKind.PackagedApplication:
            {
                if (!ComAvailable)
                {
                    return ComFailure("COM is not available for package activation.");
                }

                var argument = descriptor.Arguments.Count == 1 ? descriptor.Arguments[0] : null;
                return _channel.LaunchPackaged(descriptor.Target, argument);
            }

            case AppLaunchKind.BuiltInCommand:
                return AppLaunchResult.Unsupported("BuiltInCommand 尚未实现，当前不执行任何内置命令。");

            default:
                return InvalidRequest("Launch kind is not supported.");
        }
    }

    private static AppLaunchResult? ValidateDescriptor(AppLaunchDescriptor? descriptor)
    {
        if (descriptor is null)
        {
            return InvalidRequest("Launch descriptor is null.");
        }

        if (!Enum.IsDefined(descriptor.Kind))
        {
            return InvalidRequest("Launch kind is undefined.");
        }

        if (string.IsNullOrWhiteSpace(descriptor.Target))
        {
            return InvalidRequest("Launch target is empty.");
        }

        if (descriptor.Arguments is null)
        {
            return InvalidRequest("Launch arguments are null.");
        }

        for (var index = 0; index < descriptor.Arguments.Count; index++)
        {
            if (descriptor.Arguments[index] is null)
            {
                return InvalidRequest("Launch arguments contain null.");
            }
        }

        switch (descriptor.Kind)
        {
            case AppLaunchKind.Executable:
                if (descriptor.WorkingDirectory is not null
                    && string.IsNullOrWhiteSpace(descriptor.WorkingDirectory))
                {
                    return InvalidRequest("Working directory is empty.");
                }

                break;

            case AppLaunchKind.PackagedApplication:
                if (descriptor.Arguments.Count > 1)
                {
                    return InvalidRequest("PackagedApplication allows at most one argument.");
                }

                if (descriptor.WorkingDirectory is not null)
                {
                    return InvalidRequest("PackagedApplication does not allow a working directory.");
                }

                break;

            case AppLaunchKind.ShortcutFile:
            case AppLaunchKind.FileSystemItem:
            case AppLaunchKind.BuiltInCommand:
                if (descriptor.Arguments.Count > 0)
                {
                    return InvalidRequest("This launch kind does not allow arguments.");
                }

                if (descriptor.WorkingDirectory is not null)
                {
                    return InvalidRequest("This launch kind does not allow a working directory.");
                }

                break;
        }

        return null;
    }

    private static AppLaunchResult InvalidRequest(string message) =>
        AppLaunchResult.Failed(new AppLaunchFailure
        {
            Kind = AppLaunchFailureKind.InvalidRequest,
            Message = message,
        });

    private static AppLaunchResult NotFound(string message) =>
        AppLaunchResult.Failed(new AppLaunchFailure
        {
            Kind = AppLaunchFailureKind.SourceNotFound,
            Message = message,
        });

    private static AppLaunchResult ComFailure(string message) =>
        AppLaunchResult.Failed(new AppLaunchFailure
        {
            Kind = AppLaunchFailureKind.ComFailure,
            Message = message,
        });

    private sealed class LaunchJob
    {
        internal LaunchJob(
            AppLaunchDescriptor descriptor,
            TaskCompletionSource<AppLaunchResult> completion,
            CancellationToken cancellationToken)
        {
            Descriptor = descriptor;
            Completion = completion;
            CancellationToken = cancellationToken;
        }

        internal AppLaunchDescriptor Descriptor { get; }

        internal CancellationToken CancellationToken { get; }

        internal TaskCompletionSource<AppLaunchResult> Completion { get; }
    }

    private static class Native
    {
        [DllImport("ole32.dll", PreserveSig = true)]
        internal static extern int CoInitializeEx(IntPtr reserved, uint apartmentType);

        [DllImport("ole32.dll")]
        internal static extern void CoUninitialize();
    }
}
