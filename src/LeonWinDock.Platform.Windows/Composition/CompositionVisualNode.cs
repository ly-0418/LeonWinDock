using Microsoft.UI.Composition;
using System.Diagnostics;
using System.Numerics;

namespace LeonWinDock.Platform.Windows.Composition;

/// <summary>
/// 对 Composition 视觉对象的封装：统一处理尺寸、位置、透明度、颜色与缩放动画，
/// 并在释放时从父节点移除、释放动画、画刷、几何体与原生对象。
/// 所有成员必须在宿主线程上使用。尺寸与位置的单位和窗口 DPI 感知一致：由 DesktopAttachedSiteBridge
/// 托管的视觉树使用 DIP。
/// </summary>
public sealed class CompositionVisualNode : IDisposable
{
    private readonly Compositor _compositor;
    private readonly Visual _visual;
    private readonly SpriteVisual? _sprite;
    private readonly ContainerVisual? _container;
    private readonly CompositionSpriteShape? _shape;
    private readonly int _ownerThreadId;
    private readonly List<CompositionVisualNode> _children = [];
    private readonly List<CompositionObject> _ownedResources = [];
    private CompositionColorBrush? _brush;
    private CompositionEasingFunction? _scaleEasing;
    private Vector3KeyFrameAnimation? _scaleAnimation;
    private long _scaleAnimationStartedAt;
    private float _scaleAnimationFrom = 1f;
    private float _scaleAnimationTo = 1f;
    private double _scaleAnimationDurationMilliseconds;
    private CompositionVisualNode? _parent;
    private bool _disposed;

    internal CompositionVisualNode(Compositor compositor, SpriteVisual visual, int ownerThreadId)
    {
        _compositor = compositor;
        _visual = visual;
        _sprite = visual;
        _ownerThreadId = ownerThreadId;
    }

    internal CompositionVisualNode(Compositor compositor, ContainerVisual container, int ownerThreadId)
    {
        _compositor = compositor;
        _visual = container;
        _container = container;
        _ownerThreadId = ownerThreadId;
    }

    private CompositionVisualNode(
        Compositor compositor,
        ShapeVisual shapeVisual,
        CompositionSpriteShape shape,
        CompositionColorBrush brush,
        int ownerThreadId)
    {
        _compositor = compositor;
        _visual = shapeVisual;
        _container = shapeVisual;
        _shape = shape;
        _brush = brush;
        _ownerThreadId = ownerThreadId;
    }

    /// <summary>是否为容器视觉对象，只有容器可以添加子节点。</summary>
    public bool IsContainer => _container is not null;

    /// <summary>子节点数量。</summary>
    public int ChildCount => _children.Count;

    /// <summary>缩放动画是否已启动且尚未被停止或替换。</summary>
    public bool IsScaleAnimating => _scaleAnimation is not null;

    internal Visual Native => _visual;

    internal ContainerVisual NativeContainer => _container
        ?? throw new InvalidOperationException("当前视觉对象不是容器，无法执行该操作。");

    /// <summary>
    /// 创建圆角矩形节点。几何尺寸在创建时固定，之后只调整位置或做缩放动画，
    /// 适合 Dock 面板、图标底板这类形状固定的元素。
    /// </summary>
    internal static CompositionVisualNode CreateRoundedRectangle(
        Compositor compositor,
        int ownerThreadId,
        float width,
        float height,
        float radius,
        RgbaColor color)
    {
        if (width <= 0f || height <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "圆角矩形宽高必须为正数。");
        }

        if (radius < 0f || (radius * 2f) > MathF.Min(width, height))
        {
            throw new ArgumentOutOfRangeException(nameof(radius), "圆角半径必须介于 0 与短边一半之间。");
        }

        var geometry = compositor.CreateRoundedRectangleGeometry();
        geometry.Size = new Vector2(width, height);
        geometry.CornerRadius = new Vector2(radius, radius);

        var brush = compositor.CreateColorBrush(color.ToWindowsColor());
        var shape = compositor.CreateSpriteShape(geometry);
        shape.FillBrush = brush;

        var shapeVisual = compositor.CreateShapeVisual();
        shapeVisual.Size = new Vector2(width, height);
        shapeVisual.Shapes.Add(shape);

        var node = new CompositionVisualNode(compositor, shapeVisual, shape, brush, ownerThreadId);
        node._ownedResources.Add(shape);
        node._ownedResources.Add(geometry);
        return node;
    }

    /// <summary>设置位置与尺寸。</summary>
    public void SetBounds(float x, float y, float width, float height)
    {
        ThrowIfDisposed();
        ThrowIfWrongThread();
        if (width <= 0f || height <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "视觉对象宽高必须为正数。");
        }

        _visual.Size = new Vector2(width, height);
        _visual.Offset = new Vector3(x, y, 0f);
    }

    /// <summary>设置透明度，取值范围 0 到 1。</summary>
    public void SetOpacity(float opacity)
    {
        ThrowIfDisposed();
        ThrowIfWrongThread();
        if (opacity is < 0f or > 1f)
        {
            throw new ArgumentOutOfRangeException(nameof(opacity), "透明度必须介于 0 与 1 之间。");
        }

        _visual.Opacity = opacity;
    }

    /// <summary>设置纯色背景；SpriteVisual 设置画刷，圆角矩形节点设置填充画刷。</summary>
    public void SetColor(RgbaColor color)
    {
        ThrowIfDisposed();
        ThrowIfWrongThread();

        var brush = _compositor.CreateColorBrush(color.ToWindowsColor());
        if (_sprite is not null)
        {
            _sprite.Brush = brush;
        }
        else if (_shape is not null)
        {
            _shape.FillBrush = brush;
        }
        else
        {
            brush.Dispose();
            throw new InvalidOperationException("只有 SpriteVisual 与圆角矩形节点可以设置纯色背景。");
        }

        _brush?.Dispose();
        _brush = brush;
    }

    /// <summary>直接设置缩放系数，不经过动画；会停止正在进行的缩放动画。</summary>
    public void SetScale(float scaleX, float scaleY)
    {
        ThrowIfDisposed();
        ThrowIfWrongThread();
        if (scaleX <= 0f || scaleY <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(scaleX), "缩放系数必须为正数。");
        }

        ReleaseScaleAnimation();
        _visual.Scale = new Vector3(scaleX, scaleY, 1f);
    }

    /// <summary>设置缩放与旋转的中心点。</summary>
    public void SetCenterPoint(float x, float y)
    {
        ThrowIfDisposed();
        ThrowIfWrongThread();
        _visual.CenterPoint = new Vector3(x, y, 0f);
    }

    /// <summary>
    /// 以缓出曲线把缩放动画过渡到目标值，X、Y 同比例。动画由合成器驱动，不占用调用线程。
    /// <para>
    /// 动画被替换时，合成器会从属性上“上一次提交的值”重新开始新动画，实测会出现一帧画面不变化
    /// （阶段三点二最小实验：每次替换恰好一个停顿帧，且与是否释放旧动画对象无关）。
    /// 因此这里先按同一缓动曲线推算替换瞬间的当前缩放，并把它写成新动画的起始关键帧，
    /// 让新动画从正在显示的状态连续过渡。最后一个关键帧仍是目标值，动画结束后保持该值。
    /// </para>
    /// </summary>
    public void StartScaleAnimation(float targetScale, TimeSpan duration)
    {
        ThrowIfDisposed();
        ThrowIfWrongThread();
        if (targetScale <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(targetScale), "缩放系数必须为正数。");
        }

        if (duration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(duration), "动画时长必须为正数。");
        }

        _scaleEasing ??= _compositor.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0.9f), new Vector2(0.3f, 1f));

        var currentScale = CurrentScale();
        var animation = _compositor.CreateVector3KeyFrameAnimation();
        animation.Duration = duration;
        animation.InsertKeyFrame(0f, new Vector3(currentScale, currentScale, 1f));
        animation.InsertKeyFrame(1f, new Vector3(targetScale, targetScale, 1f), _scaleEasing);

        var previous = _scaleAnimation;
        _scaleAnimation = animation;
        _visual.StartAnimation("Scale", animation);
        previous?.Dispose();

        _scaleAnimationStartedAt = Stopwatch.GetTimestamp();
        _scaleAnimationFrom = currentScale;
        _scaleAnimationTo = targetScale;
        _scaleAnimationDurationMilliseconds = duration.TotalMilliseconds;
    }

    /// <summary>停止缩放动画并把缩放恢复为 1。</summary>
    public void StopScaleAnimation()
    {
        ThrowIfDisposed();
        ThrowIfWrongThread();
        ReleaseScaleAnimation();
        _visual.Scale = Vector3.One;
    }

    /// <summary>把子节点添加到容器顶部。</summary>
    public void AddChild(CompositionVisualNode child)
    {
        ArgumentNullException.ThrowIfNull(child);
        ThrowIfDisposed();
        ThrowIfWrongThread();

        ObjectDisposedException.ThrowIf(child._disposed, child);

        if (child._parent is not null)
        {
            throw new InvalidOperationException("该视觉对象已属于另一个父节点。");
        }

        NativeContainer.Children.InsertAtTop(child.Native);
        child._parent = this;
        _children.Add(child);
    }

    /// <summary>从容器中移除子节点。</summary>
    public bool RemoveChild(CompositionVisualNode child)
    {
        ArgumentNullException.ThrowIfNull(child);
        ThrowIfDisposed();
        ThrowIfWrongThread();

        if (!_children.Remove(child))
        {
            return false;
        }

        NativeContainer.Children.Remove(child.Native);
        child._parent = null;
        return true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        ThrowIfWrongThread();
        _disposed = true;

        if (_parent is not null)
        {
            var parent = _parent;
            _parent = null;
            parent.RemoveChild(this);
        }

        if (_container is not null)
        {
            foreach (var child in _children.ToArray())
            {
                child._parent = null;
                child.Dispose();
            }

            _children.Clear();
            _container.Children.RemoveAll();
        }

        ReleaseScaleAnimation();
        _scaleEasing?.Dispose();
        _scaleEasing = null;

        _brush?.Dispose();
        _brush = null;

        foreach (var resource in _ownedResources)
        {
            resource.Dispose();
        }

        _ownedResources.Clear();
        _visual.Dispose();
    }

    /// <summary>替换动画时推算当前显示值：没有动画在运行时就是属性上的基础缩放。</summary>
    private float CurrentScale()
    {
        if (_scaleAnimation is null)
        {
            return _visual.Scale.X;
        }

        var elapsedMilliseconds = (Stopwatch.GetTimestamp() - _scaleAnimationStartedAt) * 1000.0 / Stopwatch.Frequency;
        return ScaleAnimationTimeline.Evaluate(
            _scaleAnimationFrom,
            _scaleAnimationTo,
            elapsedMilliseconds,
            _scaleAnimationDurationMilliseconds);
    }

    private void ReleaseScaleAnimation()
    {
        _scaleAnimationDurationMilliseconds = 0;
        if (_scaleAnimation is null)
        {
            return;
        }

        _visual.StopAnimation("Scale");
        _scaleAnimation.Dispose();
        _scaleAnimation = null;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    private void ThrowIfWrongThread()
    {
        if (_ownerThreadId != Environment.CurrentManagedThreadId)
        {
            throw new InvalidOperationException(
                $"Composition 对象只能在创建线程（{_ownerThreadId}）上操作，当前线程为 {Environment.CurrentManagedThreadId}。");
        }
    }
}
