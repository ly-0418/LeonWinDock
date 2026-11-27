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
/// Jelly 目标场的可调参数。默认值面向 48 DIP 图标、54 DIP 中心距、8 项 Dock；
/// 模型本身不依赖项目数量。
/// </summary>
public sealed record DockJellyParameters
{
    /// <summary>指针正好位于图标中心时的 X 缩放。</summary>
    public float CenterScaleX { get; init; } = 1.30f;

    /// <summary>指针正好位于图标中心时的 Y 缩放。</summary>
    public float CenterScaleY { get; init; } = 1.35f;

    /// <summary>
    /// 影响半径 R，单位为相邻图标中心距的倍数。高斯标准差按 sigma = pitch × R / 2 计算；
    /// 标准候选取 1.6，即 sigma = 0.8 × pitch。
    /// </summary>
    public float InfluenceRadiusInPitches { get; init; } = 1.6f;

    /// <summary>单个邻居的最大水平让位，DIP。</summary>
    public float MaxOffsetDip { get; init; } = 6f;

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

        if (!float.IsFinite(InfluenceRadiusInPitches) || InfluenceRadiusInPitches <= 0f)
        {
            throw new ArgumentException("影响半径必须为正数。", nameof(InfluenceRadiusInPitches));
        }

        if (!float.IsFinite(MaxOffsetDip) || MaxOffsetDip < 0f)
        {
            throw new ArgumentException("最大水平偏移不能为负数。", nameof(MaxOffsetDip));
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
/// 纯数学的 Jelly 作用场：把连续的指针 X 坐标换算成每个图标的 ScaleX、ScaleY、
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
        var sigmaDip = MathF.Max(0.001f, pitch * _parameters.InfluenceRadiusInPitches / 2f);
        var pressed = (uint)pressedIndex < (uint)_layout.ItemCount ? pressedIndex : -1;

        for (var index = 0; index < _layout.ItemCount; index++)
        {
            var bounds = _layout.ItemBounds(index);
            var centerX = bounds.CenterX;
            var deltaX = pointerX - centerX;
            var normalizedDistance = MathF.Abs(deltaX) / sigmaDip;
            var influence = MathF.Exp(-0.5f * normalizedDistance * normalizedDistance);
            if (influence < _parameters.MinimumInfluence)
            {
                influence = 0f;
            }

            // 统一权重直接作用到 X/Y 的放大增量上，保持固定的增量比，峰值严格锁定。
            var scaleX = 1f + ((_parameters.CenterScaleX - 1f) * influence);
            var scaleY = 1f + ((_parameters.CenterScaleY - 1f) * influence);

            if (index == pressed)
            {
                // 按下只在 Jelly 目标上再收缩，且不会低于基础尺寸或超过峰值。
                scaleX = Math.Clamp(scaleX * _parameters.PressScale, 1f, _parameters.CenterScaleX);
                scaleY = Math.Clamp(scaleY * _parameters.PressScale, 1f, _parameters.CenterScaleY);
            }

            // g(w)=4w(1-w) 在中心与远端为 0，在波坡最大；邻居由此向波峰外侧让位。
            var offsetWeight = 4f * influence * (1f - influence);
            var offsetX = -MathF.Sign(deltaX) * _parameters.MaxOffsetDip * offsetWeight;

            var target = new DockJellyTarget(scaleX, scaleY, offsetX, 0f, influence);
            targets[index] = KeepInsideWindow(target, bounds, itemSize);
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

    /// <summary>
    /// 窗口边界防御：正常 454 DIP 几何下首/末项完整放大不会触发；只有极端布局才把
    /// 可见矩形推回窗口内。它不重新引入 RowLeft/RowRight 的边缘夹紧。
    /// </summary>
    private DockJellyTarget KeepInsideWindow(DockJellyTarget target, DockRect bounds, float itemSize)
    {
        var halfWidth = itemSize * target.ScaleX / 2f;
        var left = bounds.CenterX + target.OffsetX - halfWidth;
        var right = bounds.CenterX + target.OffsetX + halfWidth;
        var offset = target.OffsetX;

        if (left < 0f)
        {
            offset += -left;
        }

        if (right > _layout.WindowWidth)
        {
            offset -= right - _layout.WindowWidth;
        }

        return target with { OffsetX = offset };
    }
}
