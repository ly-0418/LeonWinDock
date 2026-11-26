namespace LeonWinDock.Platform.Windows.Composition;

/// <summary>
/// 单个视觉节点一次 Jelly 动画的完整属性值：ScaleX、ScaleY 与水平/垂直偏移。
/// 纯数据，不引用 Composition 对象。
/// </summary>
internal readonly record struct JellyVisualState(
    float ScaleX,
    float ScaleY,
    float OffsetX,
    float OffsetY)
{
    public static JellyVisualState Identity { get; } = new(1f, 1f, 0f, 0f);
}

/// <summary>
/// Jelly 动画的时间线计算：用同一缓动进度同时推进 ScaleX、ScaleY、OffsetX 与 OffsetY。
/// <para>
/// 动画被替换时，用它把新动画的 0f 关键帧显式写成替换瞬间的当前显示值。
/// 所有属性共用一次 Ease 计算，保证重定向时不会出现某一个属性已经回弹、另一个属性仍在前进。
/// </para>
/// 纯函数，不接触合成对象，可在任意线程调用。
/// </summary>
internal static class JellyAnimationTimeline
{
    public static JellyVisualState Evaluate(
        JellyVisualState from,
        JellyVisualState to,
        double elapsedMilliseconds,
        double durationMilliseconds)
    {
        if (durationMilliseconds <= 0)
        {
            return to;
        }

        var progress = elapsedMilliseconds / durationMilliseconds;
        if (progress <= 0)
        {
            return from;
        }

        if (progress >= 1)
        {
            return to;
        }

        var eased = ScaleAnimationTimeline.Ease(progress);
        return new JellyVisualState(
            (float)(from.ScaleX + ((to.ScaleX - from.ScaleX) * eased)),
            (float)(from.ScaleY + ((to.ScaleY - from.ScaleY) * eased)),
            (float)(from.OffsetX + ((to.OffsetX - from.OffsetX) * eased)),
            (float)(from.OffsetY + ((to.OffsetY - from.OffsetY) * eased)));
    }
}
