using LeonWinDock.Core.Apps;
using LeonWinDock.Core.Diagnostics;
using LeonWinDock.Platform.Windows.Composition;

namespace LeonWinDock.Dock;

/// <summary>
/// 单个 Dock 项目的图标 presenter。负责目标桶、请求代次、glyph/plate 切换、
/// 旧节点保留到新节点 Ready、迟到结果丢弃和节点释放。只在 Dock owner thread 操作。
/// </summary>
internal sealed class DockIconPresenter : IDisposable
{
    private CompositionPngRenderer? _renderer;
    private readonly IAppIconProvider? _provider;
    private readonly Func<Action, bool> _scheduleOwnerThread;
    private readonly CompositionVisualNode _deform;
    private readonly CompositionVisualNode _plate;
    private readonly CompositionVisualNode _glyph;
    private readonly DockIconBinding _binding;
    private readonly int _ownerThreadId;
    private readonly ILogSink? _log;
    private readonly float _hoverScale;
    private readonly CancellationTokenSource _lifetime = new();

    private CompositionIconNode? _node;
    private int _targetPixelSize;
    private float _displaySizeDip;
    private float _dpiScale;
    private int _iconGeneration;
    private int _layoutGeneration;
    private int _dpiGeneration;
    private int _renderGeneration;
    private bool _glyphVisible = true;
    private bool _plateVisible = true;
    private bool _isPending;
    private bool _disposed;

    internal DockIconPresenter(
        CompositionPngRenderer? renderer,
        IAppIconProvider? provider,
        Func<Action, bool> scheduleOwnerThread,
        int ownerThreadId,
        DockIconBinding binding,
        int layoutGeneration,
        int dpiGeneration,
        int targetPixelSize,
        float displaySizeDip,
        float dpiScale,
        float hoverScale,
        CompositionVisualNode deform,
        CompositionVisualNode plate,
        CompositionVisualNode glyph,
        ILogSink? log)
    {
        _renderer = renderer;
        _renderGeneration = renderer?.Generation ?? 0;
        _provider = provider;
        _scheduleOwnerThread = scheduleOwnerThread;
        _ownerThreadId = ownerThreadId;
        _binding = binding;
        _layoutGeneration = layoutGeneration;
        _dpiGeneration = dpiGeneration;
        _targetPixelSize = targetPixelSize;
        _displaySizeDip = displaySizeDip;
        _dpiScale = dpiScale;
        _hoverScale = hoverScale;
        _deform = deform;
        _plate = plate;
        _glyph = glyph;
        _log = log;
    }

    internal bool HasNode => _node is not null;

    internal bool IsGlyphVisible => _glyphVisible;

    internal bool IsPlateVisible => _plateVisible;

    internal bool IsPending => _isPending;

    internal int TargetPixelSize => _targetPixelSize;

    /// <summary>可见图标的 DIP 画布尺寸；口径 A 下等于布局 ItemSize，而非桶/scale。</summary>
    internal float DisplaySizeDip => _displaySizeDip;

    internal int PixelWidth => _node?.PixelWidth ?? 0;

    internal int IconNodeCount => _node is null ? 0 : 1;

    internal void Start()
    {
        if (_provider is null || _renderer is null)
        {
            return;
        }

        _ = LoadAsync();
    }

    /// <summary>DPI 变化；桶不变只更新 Sprite DIP，桶变化时保留旧节点到新节点 Ready。</summary>
    internal void UpdateDpi(float dpiScale, float displaySizeDip, int dpiGeneration)
    {
        ThrowIfDisposed();
        ThrowIfWrongThread();
        if (!float.IsFinite(dpiScale) || dpiScale <= 0f
            || !float.IsFinite(displaySizeDip) || displaySizeDip <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(dpiScale), "DPI 与显示尺寸必须为正数。");
        }

        _dpiGeneration = dpiGeneration;
        _dpiScale = dpiScale;
        _displaySizeDip = displaySizeDip;
        var newTargetPixelSize = DockIconTarget.Resolve(
            displaySizeDip,
            _hoverScale,
            dpiScale);
        if (newTargetPixelSize == _targetPixelSize)
        {
            _node?.SetDisplaySizeDip(displaySizeDip);
            return;
        }

        _targetPixelSize = newTargetPixelSize;
        if (_provider is not null && _renderer is not null)
        {
            _ = LoadAsync();
        }
    }

    /// <summary>布局代次变化或图标显示尺寸变化。</summary>
    internal void UpdateLayout(int layoutGeneration, float displaySizeDip)
    {
        ThrowIfDisposed();
        ThrowIfWrongThread();
        _layoutGeneration = layoutGeneration;
        if (!float.IsFinite(displaySizeDip) || displaySizeDip <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(displaySizeDip), "显示尺寸必须为正数。");
        }

        _displaySizeDip = displaySizeDip;
        _node?.SetDisplaySizeDip(displaySizeDip);
    }

    /// <summary>
    /// 设备丢失恢复：丢弃当前节点并恢复 glyph。旧 renderer 的完成续体由代次检查丢弃。
    /// </summary>
    internal void ReleaseIconNodeForRecovery()
    {
        ThrowIfDisposed();
        ThrowIfWrongThread();
        _iconGeneration++;
        _isPending = false;
        var node = _node;
        _node = null;
        try
        {
            node?.Dispose();
        }
        catch (Exception exception)
        {
            _log?.Write(LogLevel.Warning, nameof(DockIconPresenter), $"设备丢失恢复时释放节点失败：{exception.Message}");
        }

        if (!_glyphVisible)
        {
            try
            {
                _glyph.SetOpacity(1f);
                _glyphVisible = true;
            }
            catch (Exception exception)
            {
                _log?.Write(LogLevel.Warning, nameof(DockIconPresenter), $"设备丢失恢复时显示 glyph 失败：{exception.Message}");
            }
        }

        SetPlateVisible(true);
    }

    /// <summary>切换到重建后的 renderer，并重新请求当前桶的图标。</summary>
    internal void ReplaceRenderer(CompositionPngRenderer? renderer)
    {
        ThrowIfDisposed();
        ThrowIfWrongThread();
        if (ReferenceEquals(_renderer, renderer))
        {
            return;
        }

        ReleaseIconNodeForRecovery();
        _renderer = renderer;
        _renderGeneration = renderer?.Generation ?? 0;
        if (_provider is not null && renderer is not null)
        {
            _ = LoadAsync();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        ThrowIfWrongThread();
        _disposed = true;
        _lifetime.Cancel();
        _lifetime.Dispose();
        _isPending = false;

        var node = _node;
        _node = null;
        try
        {
            node?.Dispose();
        }
        catch (Exception exception)
        {
            _log?.Write(LogLevel.Warning, nameof(DockIconPresenter), $"释放图标节点失败：{exception.Message}");
        }
    }

    private async Task LoadAsync()
    {
        var generation = Interlocked.Increment(ref _iconGeneration);
        _isPending = true;
        var layoutGeneration = _layoutGeneration;
        var dpiGeneration = _dpiGeneration;
        var renderGeneration = _renderer?.Generation ?? 0;
        var request = new AppIconRequest
        {
            ItemKind = _binding.ItemKind,
            Icon = _binding.Icon,
            LaunchTarget = _binding.LaunchTarget,
            TargetPixelSize = _targetPixelSize,
        };

        AppIconResult result;
        try
        {
            result = await _provider!.GetIconAsync(request, _lifetime.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (generation == _iconGeneration)
            {
                _isPending = false;
            }

            return;
        }
        catch (Exception exception)
        {
            if (generation == _iconGeneration)
            {
                _isPending = false;
            }

            _log?.Write(LogLevel.Warning, nameof(DockIconPresenter), $"图标请求异常：{exception.Message}");
            return;
        }

        var scheduled = _scheduleOwnerThread(() =>
        {
            ApplyResult(result, generation, layoutGeneration, dpiGeneration, renderGeneration);
        });
        if (!scheduled)
        {
            _log?.Write(LogLevel.Debug, nameof(DockIconPresenter), "Composition 已 detach，丢弃迟到图标结果。");
        }
    }

    private void ApplyResult(
        AppIconResult result,
        int generation,
        int requestLayoutGeneration,
        int requestDpiGeneration,
        int requestRenderGeneration)
    {
        if (_disposed
            || generation != _iconGeneration
            || requestLayoutGeneration != _layoutGeneration
            || requestDpiGeneration != _dpiGeneration
            || requestRenderGeneration != _renderGeneration
            || _renderer?.Generation != requestRenderGeneration)
        {
            return;
        }

        _isPending = false;

        if (result.Asset is null)
        {
            _log?.Write(
                LogLevel.Warning,
                nameof(DockIconPresenter),
                $"图标加载失败：{result.Failure?.Kind.ToString() ?? "Unknown"}，保留当前视觉。");
            RestoreGlyphIfNoNode();
            return;
        }

        if (_renderer is null)
        {
            RestoreGlyphIfNoNode();
            return;
        }

        CompositionIconNode? newNode = null;
        try
        {
            newNode = _renderer.CreateIconNode(
                result.Asset.EncodedImage,
                result.Asset.PixelWidth,
                result.Asset.PixelHeight,
                _displaySizeDip);
            if (!newNode.IsReady)
            {
                _log?.Write(
                    LogLevel.Warning,
                    nameof(DockIconPresenter),
                    "图标节点绘制完成但未 Ready，保留当前视觉。");
                RestoreGlyphIfNoNode();
                return;
            }

            newNode.AttachTo(_deform);
            newNode.SetOpacity(1f);

            var oldNode = _node;
            _node = newNode;
            newNode = null;

            if (_glyphVisible)
            {
                _glyph.SetOpacity(0f);
                _glyphVisible = false;
            }

            SetPlateVisible(false);

            try
            {
                oldNode?.Dispose();
            }
            catch (Exception exception)
            {
                _log?.Write(LogLevel.Warning, nameof(DockIconPresenter), $"释放旧图标节点失败：{exception.Message}");
            }
        }
        catch (CompositionDeviceLostException exception)
        {
            _log?.Write(LogLevel.Warning, nameof(DockIconPresenter), $"图标设备丢失：0x{exception.HResult:X8}");
            var oldNode = _node;
            _node = null;
            try
            {
                oldNode?.Dispose();
            }
            catch (Exception disposeException)
            {
                _log?.Write(LogLevel.Warning, nameof(DockIconPresenter), $"设备丢失后释放节点失败：{disposeException.Message}");
            }

            try
            {
                _glyph.SetOpacity(1f);
                _glyphVisible = true;
            }
            catch (Exception glyphException)
            {
                _log?.Write(LogLevel.Warning, nameof(DockIconPresenter), $"恢复 glyph 失败：{glyphException.Message}");
            }

            SetPlateVisible(true);
        }
        catch (Exception exception)
        {
            _log?.Write(LogLevel.Warning, nameof(DockIconPresenter), $"创建图标节点失败：0x{exception.HResult:X8} {exception.Message}");
            RestoreGlyphIfNoNode();
        }
        finally
        {
            newNode?.Dispose();
        }
    }

    /// <summary>没有可用图标节点时恢复 glyph；已有旧节点则保持旧节点的真实图标，避免 glyph 覆盖。</summary>
    private void RestoreGlyphIfNoNode()
    {
        if (_node is not null)
        {
            return;
        }

        SetPlateVisible(true);
        if (_glyphVisible)
        {
            return;
        }

        try
        {
            _glyph.SetOpacity(1f);
            _glyphVisible = true;
        }
        catch (Exception exception)
        {
            _log?.Write(LogLevel.Warning, nameof(DockIconPresenter), $"恢复 glyph 失败：{exception.Message}");
        }
    }

    /// <summary>真实图标覆盖后隐藏 plate；失败或设备丢失时恢复 plate，避免 glyph 悬空。</summary>
    private void SetPlateVisible(bool visible)
    {
        if (_plateVisible == visible)
        {
            return;
        }

        try
        {
            _plate.SetOpacity(visible ? 1f : 0f);
            _plateVisible = visible;
        }
        catch (Exception exception)
        {
            _log?.Write(LogLevel.Warning, nameof(DockIconPresenter), $"{(visible ? "显示" : "隐藏")} plate 失败：{exception.Message}");
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private void ThrowIfWrongThread()
    {
        if (_ownerThreadId != Environment.CurrentManagedThreadId)
        {
            throw new InvalidOperationException(
                $"Dock 图标 presenter 只能在窗口拥有线程（{_ownerThreadId}）上操作，当前线程为 {Environment.CurrentManagedThreadId}。");
        }
    }
}
