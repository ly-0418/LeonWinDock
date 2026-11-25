using System.Diagnostics;

namespace LeonWinDock.Dock;

/// <summary>
/// 单个项目的交互状态。拖动期间锁定为 Dragging，直到鼠标松开或重新回到该项目。
/// </summary>
public enum DockItemState
{
    /// <summary>未悬停。</summary>
    Normal = 0,

    /// <summary>鼠标悬停中，目标缩放为 HoverScale。</summary>
    Hovered = 1,

    /// <summary>鼠标在悬停状态下按下，目标缩放为 HoverScale × PressScale。</summary>
    Pressed = 2,

    /// <summary>按下后拖出项目范围。视觉上保持按下尺寸，直到鼠标松开。</summary>
    Dragging = 3,
}

/// <summary>
/// Dock 的交互状态机：只保存逻辑状态并对外发布变化，不接触视觉对象和 Win32。
/// <para>
/// 只接收规范化后的输入事件（<see cref="Process"/>）；悬停、按下、拖动、右键与捕获丢失的全部状态只在这里维护，
/// 各输入适配器不得各自保存一份。状态不读取动画中的属性值，因此在动画被反复打断时仍保持准确。
/// </para>
/// <para>所有成员只在窗口拥有线程上调用。</para>
/// </summary>
public sealed class DockInteractionState
{
    private readonly DockLayoutOptions _options;
    private int _hoveredIndex = -1;
    private int _pressedIndex = -1;
    private bool _dragging;
    private bool _rightPressed;

    public DockInteractionState(DockLayoutOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;
    }

    /// <summary>
    /// 某个项目的悬停状态或目标缩放发生变化。
    /// 参数依次为项目下标、该项目当前是否为悬停项、新的目标缩放系数；调用方据此启动或停止动画。
    /// </summary>
    public event Action<int, bool, float>? HoverChanged;

    /// <summary>在项目上完成了一次完整的左键点击（按下与抬起落在同一项目，且中途没有拖出）。</summary>
    public event Action<int>? ItemInvoked;

    /// <summary>在面板上点击了右键。</summary>
    public event Action? ContextMenuRequested;

    /// <summary>当前悬停的项目下标，没有则为 -1。</summary>
    public int HoveredIndex => _hoveredIndex;

    /// <summary>当前按下的项目下标，没有则为 -1。</summary>
    public int PressedIndex => _pressedIndex;

    /// <summary>右键是否处于按下状态且尚未抬起。</summary>
    public bool IsRightPressed => _rightPressed;

    /// <summary>按下后是否拖出了项目范围。</summary>
    public bool IsDragging => _dragging;

    /// <summary>返回某个项目的状态。</summary>
    public DockItemState GetState(int index)
    {
        if (index == _pressedIndex)
        {
            return _dragging ? DockItemState.Dragging : DockItemState.Pressed;
        }

        return index == _hoveredIndex ? DockItemState.Hovered : DockItemState.Normal;
    }

    /// <summary>返回某个项目的目标缩放系数。</summary>
    public float GetTargetScale(int index)
    {
        return GetState(index) switch
        {
            DockItemState.Normal => 1f,
            DockItemState.Hovered => _options.HoverScale,
            _ => _options.HoverScale * _options.PressScale,
        };
    }

    /// <summary>
    /// 状态机唯一的输入入口：处理一个规范化后的指针事件。项目下标由调用方用当前布局对事件坐标做命中测试得到。
    /// </summary>
    public void Process(in DockPointerEvent input)
    {
        switch (input.Action)
        {
            case DockPointerAction.Enter:
            case DockPointerAction.Move:
                MoveTo(input.HitIndex);
                break;

            case DockPointerAction.Leave:
            case DockPointerAction.CaptureLost:
                Reset();
                break;

            case DockPointerAction.LeftPress:
                Press(input.HitIndex);
                break;

            case DockPointerAction.LeftRelease:
                Release(input.HitIndex);
                break;

            case DockPointerAction.RightPress:
                RightPress(input.HitIndex);
                break;

            case DockPointerAction.RightRelease:
                RightRelease();
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(input), input.Action, "未知的指针动作。");
        }
    }

    /// <summary>处理鼠标移动：根据命中结果更新悬停项，拖动中的按下项保持锁定。</summary>
    public void MoveTo(int hitIndex)
    {
        if (hitIndex == _hoveredIndex)
        {
            return;
        }

        var previous = _hoveredIndex;
        _hoveredIndex = hitIndex;

        if (_pressedIndex >= 0 && hitIndex != _pressedIndex)
        {
            // 拖出按下项：旧悬停项若不是按下项则恢复，按下项保持缩小。
            if (previous >= 0 && previous != _pressedIndex)
            {
                Publish(previous);
            }

            _dragging = true;
            Publish(_pressedIndex);
            if (hitIndex >= 0)
            {
                // 新的悬停项同步到它的目标缩放，保持状态与画面一致。
                Publish(hitIndex);
            }

            return;
        }

        if (hitIndex == _pressedIndex)
        {
            // 拖动后回到按下项：恢复为普通按下状态。
            _dragging = false;
        }

        if (previous >= 0)
        {
            Publish(previous);
        }

        if (_hoveredIndex >= 0)
        {
            Publish(_hoveredIndex);
        }
    }

    /// <summary>处理左键按下。左键按下会取消尚未抬起的右键，之后的右键抬起不再请求菜单。</summary>
    public void Press(int hitIndex)
    {
        _rightPressed = false;
        _pressedIndex = hitIndex;
        if (hitIndex < 0)
        {
            return;
        }

        if (_hoveredIndex != hitIndex)
        {
            var previous = _hoveredIndex;
            _hoveredIndex = hitIndex;
            if (previous >= 0)
            {
                Publish(previous);
            }
        }

        Publish(hitIndex);
    }

    /// <summary>处理左键抬起：落在按下项上且中途没有拖出才算一次点击。</summary>
    public void Release(int hitIndex)
    {
        var pressed = _pressedIndex;
        _pressedIndex = -1;
        if (pressed < 0)
        {
            return;
        }

        var wasDragging = _dragging;
        _dragging = false;

        if (_hoveredIndex != pressed)
        {
            // 已拖离按下项：松开后该项目的缩小状态结束，恢复默认尺寸。
            Publish(pressed);
            return;
        }

        Publish(pressed);
        if (hitIndex == pressed && !wasDragging)
        {
            ItemInvoked?.Invoke(pressed);
        }
    }

    /// <summary>处理右键按下：只记录右键处于按下状态（并让悬停跟随指针），右键菜单在抬起时才请求。</summary>
    public void RightPress(int hitIndex)
    {
        if (hitIndex >= 0)
        {
            MoveTo(hitIndex);
        }

        _rightPressed = true;
    }

    /// <summary>处理右键抬起：此前的右键按下仍然有效时才请求右键菜单。</summary>
    public void RightRelease()
    {
        var wasPressed = _rightPressed;
        _rightPressed = false;
        if (wasPressed)
        {
            RequestContextMenu();
        }
    }

    /// <summary>请求右键菜单。拖动中不响应。</summary>
    public void RequestContextMenu()
    {
        if (_pressedIndex < 0)
        {
            ContextMenuRequested?.Invoke();
        }
    }

    /// <summary>窗口失去鼠标（离开窗口或捕获被取消）：清空全部状态并恢复默认缩放。</summary>
    public void Reset()
    {
        var hovered = _hoveredIndex;
        var pressed = _pressedIndex;
        _hoveredIndex = -1;
        _pressedIndex = -1;
        _dragging = false;
        _rightPressed = false;

        if (hovered >= 0)
        {
            Publish(hovered);
        }

        if (pressed >= 0 && pressed != hovered)
        {
            Publish(pressed);
        }
    }

    private void Publish(int index)
    {
        Debug.Assert(index >= 0);
        HoverChanged?.Invoke(index, index == _hoveredIndex, GetTargetScale(index));
    }
}
