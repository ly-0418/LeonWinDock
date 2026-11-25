namespace LeonWinDock.Platform.Windows.Composition;

/// <summary>
/// 缩放动画的时间线计算：按“起点值、目标值、时长、已过时间”求出当前显示值。
/// <para>
/// 与合成动画使用的 CubicBezier(0.2, 0.9, 0.3, 1) 保持一致。缩放动画被替换时，
/// 用它把新动画的起始关键帧显式写成替换瞬间的当前值，避免合成器把新动画从旧值重新开始时
/// 产生一帧画面不变化（阶段三点二在仓库外最小实验里复现并对比过，见阶段三点二报告）。
/// </para>
/// 纯函数，不接触合成对象，可在任意线程调用。
/// </summary>
internal static class ScaleAnimationTimeline
{
    private const double Control1X = 0.2;
    private const double Control1Y = 0.9;
    private const double Control2X = 0.3;
    private const double Control2Y = 1.0;

    /// <summary>按已经过的时间求当前缩放值；进度超出 [0,1] 时钳制到端点。</summary>
    public static float Evaluate(float from, float to, double elapsedMilliseconds, double durationMilliseconds)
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

        return (float)(from + ((to - from) * Ease(progress)));
    }

    /// <summary>缓动曲线的纵向分量：输入时间进度，输出已缓动的数值进度。</summary>
    public static double Ease(double progress)
    {
        if (progress <= 0)
        {
            return 0;
        }

        if (progress >= 1)
        {
            return 1;
        }

        // 该曲线的 x(t) 在 [0,1] 上严格单调：二分反解参数 t，再取 y(t)。
        var low = 0.0;
        var high = 1.0;
        for (var i = 0; i < 40; i++)
        {
            var middle = (low + high) / 2;
            if (Bezier(middle, Control1X, Control2X) < progress)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        return Bezier((low + high) / 2, Control1Y, Control2Y);
    }

    private static double Bezier(double t, double p1, double p2)
    {
        var u = 1 - t;
        return (3 * u * u * t * p1) + (3 * u * t * t * p2) + (t * t * t);
    }
}
