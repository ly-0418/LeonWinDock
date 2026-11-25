namespace LeonWinDock.Dock;

/// <summary>
/// Dock 交互的唯一入口：所有输入来源先把原始输入换算成 <see cref="DockPointerEvent"/>，再交给这里。
/// 这里统一做命中测试、把事件转给状态机，并按状态机给出的目标缩放驱动视觉动画。
/// <para>
/// 不接触窗口与 Win32，因此可以在没有桌面的测试中直接构造；只在窗口拥有线程上运行，
/// 不含定时器，也不逐帧计算，动画全部交给合成器。
/// </para>
/// </summary>
internal sealed class DockInteractionController : IDisposable
{
    private readonly DockLayout _layout;
    private readonly DockInteractionState _state;
    private readonly DockAnimationTiming _timing;
    private readonly Action<int, float, TimeSpan> _applyScale;
    private readonly float[] _targetScales;
    private float _lastX;
    private float _lastY;
    private bool _hasLastPosition;
    private bool _disposed;

    /// <param name="layout">布局结果，提供命中区域。</param>
    /// <param name="state">交互状态机。</param>
    /// <param name="timing">动画时长。</param>
    /// <param name="applyScale">收到新的目标缩放时调用：项目下标、目标缩放、动画时长。</param>
    public DockInteractionController(
        DockLayout layout,
        DockInteractionState state,
        DockAnimationTiming timing,
        Action<int, float, TimeSpan> applyScale)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(timing);
        ArgumentNullException.ThrowIfNull(applyScale);

        _layout = layout;
        _state = state;
        _timing = timing;
        _applyScale = applyScale;
        _targetScales = new float[layout.ItemCount];
        Array.Fill(_targetScales, 1f);

        state.HoverChanged += OnHoverChanged;
    }

    /// <summary>
    /// 处理一个规范化后的指针事件：命中测试后交给状态机。
    /// 返回 false 表示事件被忽略——控制器已释放，或者这是一次与上一位置完全相同的重复移动。
    /// </summary>
    public bool Process(in DockPointerEvent input)
    {
        if (_disposed)
        {
            return false;
        }

        var hasPosition = input.HasPosition;
        if (input.Action == DockPointerAction.Move && hasPosition && _hasLastPosition
            && input.X == _lastX && input.Y == _lastY)
        {
            // 同一位置的移动不重复处理：进入事件之后紧随的首个移动、离开之前位置陈旧的移动都属于这种情况。
            return false;
        }

        var hitIndex = hasPosition ? _layout.HitTest(input.X, input.Y) : -1;
        if (hasPosition)
        {
            _lastX = input.X;
            _lastY = input.Y;
            _hasLastPosition = true;
        }
        else
        {
            // 离开或捕获丢失之后，即使位置与之前相同，下一次移动也是一次新的进入。
            _hasLastPosition = false;
        }

        _state.Process(input with { HitIndex = hitIndex });
        return true;
    }

    /// <summary>清空交互状态，并把有缩放的项目恢复为原始尺寸。</summary>
    public void Reset()
    {
        if (_disposed)
        {
            return;
        }

        _hasLastPosition = false;
        _state.Reset();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _state.HoverChanged -= OnHoverChanged;
        _state.Reset();
    }

    private void OnHoverChanged(int index, bool isHovered, float targetScale)
    {
        // 状态机可能重复发布同一目标；目标不变时不打断正在进行的动画。
        var previous = _targetScales[index];
        if (MathF.Abs(previous - targetScale) < 0.001f)
        {
            return;
        }

        _targetScales[index] = targetScale;
        _applyScale(index, targetScale, SelectDuration(previous, targetScale));
    }

    private TimeSpan SelectDuration(float previous, float target)
    {
        if (IsNormal(target))
        {
            return _timing.HoverLeave;
        }

        if (IsNormal(previous))
        {
            return _timing.HoverEnter;
        }

        return target < previous ? _timing.Press : _timing.Release;
    }

    private static bool IsNormal(float scale) => MathF.Abs(scale - 1f) < 0.001f;
}
