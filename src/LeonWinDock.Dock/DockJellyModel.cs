namespace LeonWinDock.Dock;

/// <summary>
/// 单个 Dock 项目在某一时刻的 Jelly 目标状态。所有数值均为相对基础布局的增量：
/// 基础缩放为 1，基础水平偏移为 0。纯数据，不引用任何 Composition 或 Win32 对象。
/// </summary>
public readonly record struct DockJellyTarget(
    float ScaleX,
    float ScaleY,
    float OffsetX,
    float OffsetY,
    float Influence)
{
    /// <summary>无 Jelly 作用时的状态。</summary>
    public static DockJellyTarget Default { get; } = new(1f, 1f, 0f, 0f, 0f);

    /// <summary>是否已经回到基础状态。</summary>
    public bool IsDefault =>
        ScaleX == 1f
        && ScaleY == 1f
        && OffsetX == 0f
        && OffsetY == 0f
        && Influence == 0f;

    /// <summary>在给定容差内是否与另一个目标状态相同。</summary>
    public bool IsCloseTo(DockJellyTarget other, float scaleTolerance, float offsetTolerance)
    {
        return MathF.Abs(ScaleX - other.ScaleX) <= scaleTolerance
            && MathF.Abs(ScaleY - other.ScaleY) <= scaleTolerance
            && MathF.Abs(OffsetX - other.OffsetX) <= offsetTolerance
            && MathF.Abs(OffsetY - other.OffsetY) <= offsetTolerance;
    }
}

/// <summary>
/// Jelly 目标场的可调参数。默认值面向 48 DIP 图标、64 DIP 中心距的 8 项 Dock，
/// 但模型本身不依赖项目数量。
/// </summary>
public sealed record DockJellyParameters
{
    /// <summary>指针正好位于图标中心时的 X 缩放。</summary>
    public float CenterScaleX { get; init; } = 1.30f;

    /// <summary>指针正好位于图标中心时的 Y 缩放。</summary>
    public float CenterScaleY { get; init; } = 1.35f;

    /// <summary>高斯影响半径，单位为相邻图标中心距的倍数。</summary>
    public float SigmaInPitches { get; init; } = 0.72f;

    /// <summary>X 缩放的权重幂次；1 表示与权重同阶衰减。</summary>
    public float ScaleXFalloffPower { get; init; } = 1f;

    /// <summary>Y 缩放的权重幂次；2 让邻居在垂直方向更克制，形成非等比拉伸。</summary>
    public float ScaleYFalloffPower { get; init; } = 2f;

    /// <summary>水平牵引的权重幂次。</summary>
    public float OffsetFalloffPower { get; init; } = 1f;

    /// <summary>
    /// 中心稳定幂次。权重越接近 1，图标自身的水平偏移越接近 0；
    /// 这样中心图标保持视觉锚点，邻居承担主要的牵引位移。
    /// </summary>
    public float CenterStabilizationPower { get; init; } = 4f;

    /// <summary>单个邻居朝指针方向的最大水平位移，DIP。</summary>
    public float MaxOffsetDip { get; init; } = 5f;

    /// <summary>缩放后相邻图标之间至少保留的间隙，DIP。</summary>
    public float MinimumGapDip { get; init; } = 1.2f;

    /// <summary>图标可见区域与可命中行边界之间保留的间隙，DIP。</summary>
    public float EdgePaddingDip { get; init; } = 0.5f;

    /// <summary>按下时在 Jelly 缩放基础上再乘的系数。</summary>
    public float PressScale { get; init; } = 0.9f;

    /// <summary>低于该权重的项目视为没有影响，避免无意义的远端动画。</summary>
    public float MinimumInfluence { get; init; } = 0.0001f;

    /// <summary>默认参数。</summary>
    public static DockJellyParameters Default { get; } = new();

    internal void Validate()
    {
        if (!float.IsFinite(CenterScaleX) || CenterScaleX < 1f)
        {
            throw new ArgumentException("中心 X 缩放必须是不小于 1 的有限值。", nameof(CenterScaleX));
        }

        if (!float.IsFinite(CenterScaleY) || CenterScaleY < 1f)
        {
            throw new ArgumentException("中心 Y 缩放必须是不小于 1 的有限值。", nameof(CenterScaleY));
        }

        if (!float.IsFinite(SigmaInPitches) || SigmaInPitches <= 0f)
        {
            throw new ArgumentException("影响半径必须为正数。", nameof(SigmaInPitches));
        }

        if (!float.IsFinite(ScaleXFalloffPower) || ScaleXFalloffPower <= 0f
            || !float.IsFinite(ScaleYFalloffPower) || ScaleYFalloffPower <= 0f
            || !float.IsFinite(OffsetFalloffPower) || OffsetFalloffPower <= 0f)
        {
            throw new ArgumentException("衰减幂次必须为正数。", nameof(ScaleXFalloffPower));
        }

        if (!float.IsFinite(CenterStabilizationPower) || CenterStabilizationPower <= 0f)
        {
            throw new ArgumentException("中心稳定幂次必须为正数。", nameof(CenterStabilizationPower));
        }

        if (!float.IsFinite(MaxOffsetDip) || MaxOffsetDip < 0f)
        {
            throw new ArgumentException("最大水平偏移不能为负数。", nameof(MaxOffsetDip));
        }

        if (!float.IsFinite(MinimumGapDip) || MinimumGapDip < 0f)
        {
            throw new ArgumentException("最小间隙不能为负数。", nameof(MinimumGapDip));
        }

        if (!float.IsFinite(EdgePaddingDip) || EdgePaddingDip < 0f)
        {
            throw new ArgumentException("边缘间隙不能为负数。", nameof(EdgePaddingDip));
        }

        if (!float.IsFinite(PressScale) || PressScale <= 0f)
        {
            throw new ArgumentException("按下缩放系数必须为正数。", nameof(PressScale));
        }

        if (!float.IsFinite(MinimumInfluence) || MinimumInfluence < 0f || MinimumInfluence > 1f)
        {
            throw new ArgumentException("最小影响必须介于 0 与 1 之间。", nameof(MinimumInfluence));
        }
    }
}

/// <summary>
/// 纯数学的 Jelly 作用场：把连续的指针 X 坐标换算成每个图标的目标 ScaleX、ScaleY、
/// 水平偏移与影响权重。模型不读取 HoverIndex 来决定放大谁，因此鼠标跨越图标边界时目标连续；
/// 影响权重使用按中心距归一化的高斯衰减，左右对称，Dock 两端自然退化。
/// <para>纯函数，不接触 Composition、窗口或输入状态，可在任意线程调用。</para>
/// </summary>
public sealed class DockJellyModel
{
    private readonly DockLayout _layout;
    private readonly DockJellyParameters _parameters;

    public DockJellyModel(DockLayout layout, DockJellyParameters? parameters = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        parameters ??= DockJellyParameters.Default;
        parameters.Validate();

        _layout = layout;
        _parameters = parameters;
    }

    /// <summary>项目数量，与布局一致。</summary>
    public int ItemCount => _layout.ItemCount;

    /// <summary>当前参数。</summary>
    public DockJellyParameters Parameters => _parameters;

    /// <summary>把所有目标写回基础状态。</summary>
    public void EvaluateDefault(Span<DockJellyTarget> targets)
    {
        if (targets.Length != _layout.ItemCount)
        {
            throw new ArgumentException("目标数组长度必须与项目数量一致。", nameof(targets));
        }

        targets.Fill(DockJellyTarget.Default);
    }

    /// <summary>
    /// 计算指针位于 <paramref name="pointerX"/> 时的整场目标状态。
    /// <paramref name="pressedIndex"/> 只影响该项目的缩放，不改变影响场。
    /// </summary>
    public void Evaluate(float pointerX, int pressedIndex, Span<DockJellyTarget> targets)
    {
        if (targets.Length != _layout.ItemCount)
        {
            throw new ArgumentException("目标数组长度必须与项目数量一致。", nameof(targets));
        }

        if (_layout.ItemCount == 0)
        {
            return;
        }

        if (!float.IsFinite(pointerX))
        {
            targets.Fill(DockJellyTarget.Default);
            return;
        }

        var itemSize = _layout.ItemSize;
        var pitch = itemSize + _layout.ItemSpacing;
        var sigmaDip = MathF.Max(0.001f, pitch * _parameters.SigmaInPitches);
        var pressed = (uint)pressedIndex < (uint)_layout.ItemCount ? pressedIndex : -1;

        // 第一遍：只计算连续权重、缩放和未受相邻间隙约束的水平偏移。
        for (var index = 0; index < _layout.ItemCount; index++)
        {
            var bounds = _layout.ItemBounds(index);
            var centerX = bounds.CenterX;
            var deltaX = pointerX - centerX;
            var distance = MathF.Abs(deltaX);
            var normalizedDistance = distance / sigmaDip;
            var influence = MathF.Exp(-0.5f * normalizedDistance * normalizedDistance);
            if (influence < _parameters.MinimumInfluence)
            {
                influence = 0f;
            }

            var scaleX = 1f + ((_parameters.CenterScaleX - 1f) * MathF.Pow(influence, _parameters.ScaleXFalloffPower));
            var scaleY = 1f + ((_parameters.CenterScaleY - 1f) * MathF.Pow(influence, _parameters.ScaleYFalloffPower));

            if (index == pressed)
            {
                // 按下只在 Jelly 目标上再收缩，且不会低于基础尺寸。
                scaleX = MathF.Max(1f, scaleX * _parameters.PressScale);
                scaleY = MathF.Max(1f, scaleY * _parameters.PressScale);
            }

            // 单侧可用空间：图标放大后不能越出可命中行的左右边界。
            var edgeDistance = MathF.Max(0f, MathF.Min(centerX - _layout.RowLeft, _layout.RowRight - centerX) - _parameters.EdgePaddingDip);
            var maxScaleX = MathF.Max(1f, (2f * edgeDistance) / itemSize);
            scaleX = Math.Clamp(scaleX, 1f, maxScaleX);

            var bottom = bounds.Bottom;
            var maxScaleY = MathF.Max(1f, (bottom - _parameters.EdgePaddingDip) / itemSize);
            scaleY = Math.Clamp(scaleY, 1f, maxScaleY);

            var stabilization = 1f - MathF.Pow(influence, _parameters.CenterStabilizationPower);
            var desiredOffset = _parameters.MaxOffsetDip
                * MathF.Pow(influence, _parameters.OffsetFalloffPower)
                * stabilization
                * MathF.Sign(deltaX);

            targets[index] = new DockJellyTarget(scaleX, scaleY, desiredOffset, 0f, influence);
        }

        // 第二遍：按缩放后的实际间隙限制水平牵引，避免相邻图标重叠。
        for (var index = 0; index < _layout.ItemCount; index++)
        {
            var current = targets[index];
            var maxOffset = _parameters.MaxOffsetDip;

            if (index > 0)
            {
                var left = targets[index - 1];
                var available = pitch
                    - ((_layout.ItemSize * left.ScaleX / 2f) + (_layout.ItemSize * current.ScaleX / 2f))
                    - _parameters.MinimumGapDip;
                maxOffset = MathF.Min(maxOffset, MathF.Max(0f, available / 2f));
            }

            if (index + 1 < _layout.ItemCount)
            {
                var right = targets[index + 1];
                var available = pitch
                    - ((_layout.ItemSize * current.ScaleX / 2f) + (_layout.ItemSize * right.ScaleX / 2f))
                    - _parameters.MinimumGapDip;
                maxOffset = MathF.Min(maxOffset, MathF.Max(0f, available / 2f));
            }

            current = current with { OffsetX = Math.Clamp(current.OffsetX, -maxOffset, maxOffset) };
            targets[index] = ClampToRow(current, index, itemSize);
        }
    }

    /// <summary>计算单个项目的目标状态，便于测试和诊断；不修改任何共享状态。</summary>
    public DockJellyTarget EvaluateItem(int index, float pointerX, int pressedIndex = -1)
    {
        if ((uint)index >= (uint)_layout.ItemCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        var targets = new DockJellyTarget[_layout.ItemCount];
        Evaluate(pointerX, pressedIndex, targets);
        return targets[index];
    }

    private DockJellyTarget ClampToRow(DockJellyTarget target, int index, float itemSize)
    {
        var bounds = _layout.ItemBounds(index);
        var halfWidth = itemSize * target.ScaleX / 2f;
        var minCenter = _layout.RowLeft + _parameters.EdgePaddingDip + halfWidth;
        var maxCenter = _layout.RowRight - _parameters.EdgePaddingDip - halfWidth;

        if (minCenter > maxCenter)
        {
            // 极端窄面板下缩放已经超出可用行宽：保持图标收在行中心附近，不再水平移动。
            return target with { OffsetX = 0f };
        }

        var center = bounds.CenterX + target.OffsetX;
        var offset = Math.Clamp(center, minCenter, maxCenter) - bounds.CenterX;
        return target with { OffsetX = offset };
    }
}
