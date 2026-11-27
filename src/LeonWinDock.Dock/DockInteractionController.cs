namespace LeonWinDock.Dock;

/// <summary>
/// Dock 交互的唯一入口：所有输入来源先把原始输入换算成 <see cref="DockPointerEvent"/>，再交给这里。
/// 这里统一做命中测试、把事件转给状态机，并用连续的指针 X 计算整场 Jelly 目标。
/// <para>
/// 不接触窗口与 Win32，因此可以在没有桌面的测试中直接构造；只在窗口拥有线程上运行，
/// 不含定时器，也不逐帧计算，目标变化由合成动画平滑推进。
/// </para>
/// </summary>
internal sealed class DockInteractionController : IDisposable
{
    private const float ScaleTolerance = 0.004f;
    private const float OffsetTolerance = 0.25f;

    private readonly DockLayout _layout;
    private readonly DockInteractionState _state;
    private readonly DockAnimationTiming _timing;
    private readonly DockJellyModel _jelly;
    private readonly Action<int, DockJellyTarget, TimeSpan> _applyTarget;
    private readonly DockJellyTarget[] _targets;
    private readonly DockJellyTarget[] _applied;
    private float _lastX;
    private float _lastY;
    private int _lastHitIndex = -1;
    private bool _hasLastPosition;
    private bool _pointerLost;
    private bool _disposed;
#if DEBUG
    private int _pointerMoveCount;
    private int _duplicateMoveCount;
    private int _modelEvaluationCount;
    private int _changedTargetCount;
    private int _skippedTargetCount;
    private int _verticalOnlySkipCount;
#endif

    /// <param name="layout">布局结果，提供命中区域与图标基础位置。</param>
    /// <param name="state">交互状态机。</param>
    /// <param name="timing">动画时长。</param>
    /// <param name="applyTarget">收到新的目标状态时调用：项目下标、Jelly 目标、动画时长。</param>
    /// <param name="jelly">Jelly 数学模型；未指定时使用默认参数。</param>
    public DockInteractionController(
        DockLayout layout,
        DockInteractionState state,
        DockAnimationTiming timing,
        Action<int, DockJellyTarget, TimeSpan> applyTarget,
        DockJellyModel? jelly = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(timing);
        ArgumentNullException.ThrowIfNull(applyTarget);

        _layout = layout;
        _state = state;
        _timing = timing;
        _applyTarget = applyTarget;
        _jelly = jelly ?? new DockJellyModel(layout);
        if (_jelly.ItemCount != layout.ItemCount)
        {
            throw new ArgumentException("Jelly 模型的项目数量必须与布局一致。", nameof(jelly));
        }

        _targets = new DockJellyTarget[layout.ItemCount];
        _applied = new DockJellyTarget[layout.ItemCount];
        Array.Fill(_targets, DockJellyTarget.Default);
        Array.Fill(_applied, DockJellyTarget.Default);
    }

    /// <summary>
    /// 整场目标数组已经更新（或恢复默认）后触发。窗口区域根据该数组重新计算，
    /// 只在越过条体顶边的项目集合变化时调用 SetWindowRgn。
    /// </summary>
    internal event Action? TargetsChanged;

    /// <summary>当前计算出的目标状态；指针离开后全部回到默认值。</summary>
    internal DockJellyTarget[] CurrentTargets => _targets;

    /// <summary>当前是否仍存在非默认的 Jelly 目标。</summary>
    internal bool IsJellyActive => Array.Exists(_targets, static target => !target.IsDefault);

#if DEBUG
    /// <summary>Debug 诊断：收到的 Move 事件总数。</summary>
    internal int PointerMoveCount => _pointerMoveCount;

    /// <summary>Debug 诊断：因 X/Y 完全相同而直接忽略的 Move 事件数。</summary>
    internal int DuplicateMoveCount => _duplicateMoveCount;

    /// <summary>Debug 诊断：实际执行 Jelly 数学计算的次数。</summary>
    internal int ModelEvaluationCount => _modelEvaluationCount;

    /// <summary>Debug 诊断：向视觉层提交目标变化的次数。</summary>
    internal int ChangedTargetCount => _changedTargetCount;

    /// <summary>Debug 诊断：目标在容差内被跳过的图标次数。</summary>
    internal int SkippedTargetCount => _skippedTargetCount;

    /// <summary>Debug 诊断：因为 X 与命中上下文未变而跳过模型计算的次数。</summary>
    internal int VerticalOnlySkipCount => _verticalOnlySkipCount;
#endif

    /// <summary>最近一次有效指针事件的 X 坐标，DIP；没有坐标时为 NaN。</summary>
    internal float PointerXDip => _hasLastPosition ? _lastX : float.NaN;

    /// <summary>
    /// 处理一个规范化后的指针事件：命中测试后交给状态机，再计算连续 Jelly 作用场。
    /// 返回 false 表示事件被忽略——控制器已释放，或者这是一次与上一位置完全相同的重复移动。
    /// </summary>
    public bool Process(in DockPointerEvent input)
    {
        if (_disposed)
        {
            return false;
        }

        var hasPosition = input.HasPosition;
#if DEBUG
        if (input.Action == DockPointerAction.Move && hasPosition)
        {
            _pointerMoveCount++;
        }
#endif
        if (input.Action == DockPointerAction.Move && hasPosition && _hasLastPosition
            && input.X == _lastX && input.Y == _lastY)
        {
            // 同一位置的移动不重复处理：进入事件之后紧随的首个移动、离开之前位置陈旧的移动都属于这种情况。
#if DEBUG
            _duplicateMoveCount++;
#endif
            return false;
        }

        var previousX = _lastX;
        var previousHitIndex = _lastHitIndex;
        var previousPressedIndex = _state.PressedIndex;
        var previousHoveredIndex = _state.HoveredIndex;
        var previousDragging = _state.IsDragging;
        var hadLastPosition = _hasLastPosition;
        var wasPointerLost = _pointerLost;

        if (hasPosition)
        {
            // 移动/进入会重新建立指针跟踪；离开/捕获丢失则明确进入“无跟踪”状态。
            if (input.Action is DockPointerAction.Move or DockPointerAction.Enter)
            {
                _pointerLost = false;
            }
            else if (input.Action is DockPointerAction.Leave or DockPointerAction.CaptureLost)
            {
                _pointerLost = true;
            }

            _lastX = input.X;
            _lastY = input.Y;
            _hasLastPosition = true;
        }
        else
        {
            // 离开或捕获丢失之后，即使位置与之前相同，下一次移动也是一次新的进入。
            _lastHitIndex = -1;
            _hasLastPosition = false;
            _pointerLost = true;
        }

        var insideWindow = hasPosition && IsInsideWindow(input.X, input.Y);
        if (hasPosition && !insideWindow)
        {
            _pointerLost = true;
        }

        // 命中必须看可见几何。先用当前指针 X（以及上一状态中的按下项）刷新目标数组，
        // 再交给布局做“可见矩形优先、条体内部回退基础列”的命中。
        if (hasPosition && (!hadLastPosition || input.X != previousX || wasPointerLost))
        {
#if DEBUG
            _modelEvaluationCount++;
#endif
            _jelly.Evaluate(input.X, previousPressedIndex, _targets);
        }

        var hitIndex = hasPosition ? _layout.HitTestVisible(input.X, input.Y, _targets) : -1;
        _lastHitIndex = hitIndex;

        _state.Process(input with { HitIndex = hitIndex });

        // 同一 X、同一命中上下文时，鼠标只是在本项/头部内上下抖动：
        // 整场目标和状态机都没有变化，不重复启动动画。
        var sameJellyContext = input.Action == DockPointerAction.Move
            && hasPosition
            && hadLastPosition
            && input.X == previousX
            && hitIndex == previousHitIndex
            && _state.PressedIndex == previousPressedIndex
            && _state.HoveredIndex == previousHoveredIndex
            && _state.IsDragging == previousDragging;
        if (sameJellyContext && !wasPointerLost && !_pointerLost && insideWindow)
        {
#if DEBUG
            _verticalOnlySkipCount++;
#endif
            return true;
        }

        if (!hasPosition || !insideWindow || _pointerLost)
        {
            ApplyDefaultTargets(_timing.JellyReturn);
            return true;
        }

        // 水平位置变化、按下项变化、从窗口外重新进入，才需要重新计算整场。
        // 同一 X 下从条体移动到头部（命中变化但作用场不变）时只更新状态机。
        var needsFieldUpdate = !hadLastPosition
            || wasPointerLost
            || input.X != previousX
            || _state.PressedIndex != previousPressedIndex;
        if (needsFieldUpdate)
        {
#if DEBUG
            _modelEvaluationCount++;
#endif
            _jelly.Evaluate(input.X, _state.PressedIndex, _targets);
            ApplyChangedTargets(SelectDuration(input.Action));
        }

        return true;
    }

    /// <summary>清空交互状态，并把全部项目平滑恢复为原始尺寸和位置。</summary>
    public void Reset()
    {
        if (_disposed)
        {
            return;
        }

        _hasLastPosition = false;
        _lastHitIndex = -1;
        _pointerLost = true;
        _state.Reset();
        ApplyDefaultTargets(_timing.JellyReturn);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _state.Reset();
    }

    private void ApplyDefaultTargets(TimeSpan duration)
    {
#if DEBUG
        _modelEvaluationCount++;
#endif
        _jelly.EvaluateDefault(_targets);
        ApplyChangedTargets(duration);
    }

    private void ApplyChangedTargets(TimeSpan duration)
    {
        var changed = false;
        for (var index = 0; index < _targets.Length; index++)
        {
            var target = _targets[index];
            if (_applied[index].IsCloseTo(target, ScaleTolerance, OffsetTolerance))
            {
                // 目标几乎不变时不打断正在进行的合成动画。
#if DEBUG
                _skippedTargetCount++;
#endif
                continue;
            }

            _applied[index] = target;
            changed = true;
#if DEBUG
            _changedTargetCount++;
#endif
            _applyTarget(index, target, duration);
        }

        if (changed)
        {
            TargetsChanged?.Invoke();
        }
    }

    private bool IsInsideWindow(float x, float y)
        => x >= 0f && x <= _layout.WindowWidth && y >= 0f && y <= _layout.WindowHeight;

    private TimeSpan SelectDuration(DockPointerAction action)
    {
        return action switch
        {
            DockPointerAction.LeftPress or DockPointerAction.RightPress => _timing.Press,
            DockPointerAction.LeftRelease or DockPointerAction.RightRelease => _timing.Release,
            DockPointerAction.Leave or DockPointerAction.CaptureLost => _timing.JellyReturn,
            _ => _timing.JellyTracking,
        };
    }
}
