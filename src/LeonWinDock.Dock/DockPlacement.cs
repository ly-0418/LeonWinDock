namespace LeonWinDock.Dock;

/// <summary>DIP 与物理像素之间的换算。所有换算集中在这里，保证布局、窗口定位和鼠标坐标使用同一规则。</summary>
public static class DipScale
{
    /// <summary>DIP 换算为物理像素，四舍五入到最近的整数。</summary>
    public static int ToPixels(float dip, float scale)
    {
        if (scale <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "缩放系数必须为正数。");
        }

        return (int)MathF.Round(dip * scale, MidpointRounding.AwayFromZero);
    }

    /// <summary>物理像素换算为 DIP。</summary>
    public static float ToDip(float pixels, float scale)
    {
        if (scale <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "缩放系数必须为正数。");
        }

        return pixels / scale;
    }
}

/// <summary>显示器工作区，物理像素。</summary>
public readonly record struct DockWorkArea(int Left, int Top, int Width, int Height);

/// <summary>Dock 窗口在屏幕上的位置与尺寸，物理像素。</summary>
public readonly record struct DockWindowPlacement(int X, int Y, int Width, int Height);

/// <summary>根据显示器工作区计算 Dock 窗口位置。</summary>
public static class DockPlacement
{
    /// <summary>
    /// 把面板水平居中、底部留出指定间距地放在工作区内。
    /// 使用工作区而不是整块屏幕，因此不会压住任务栏；间距与尺寸按 DPI 换算成物理像素。
    /// </summary>
    public static DockWindowPlacement Compute(
        DockWorkArea workArea,
        float scale,
        float panelWidthDip,
        float panelHeightDip,
        float bottomMarginDip)
    {
        if (workArea.Width <= 0 || workArea.Height <= 0)
        {
            throw new ArgumentException("工作区尺寸必须为正数。", nameof(workArea));
        }

        if (panelWidthDip <= 0f || panelHeightDip <= 0f)
        {
            throw new ArgumentException("面板宽高必须为正数。", nameof(panelWidthDip));
        }

        if (bottomMarginDip < 0f)
        {
            throw new ArgumentException("底部间距不能为负数。", nameof(bottomMarginDip));
        }

        var width = DipScale.ToPixels(panelWidthDip, scale);
        var height = DipScale.ToPixels(panelHeightDip, scale);
        var margin = DipScale.ToPixels(bottomMarginDip, scale);
        if (width > workArea.Width || (height + margin) > workArea.Height)
        {
            throw new ArgumentException(
                $"工作区 {workArea.Width}×{workArea.Height} 像素放不下 {width}×{height} 像素的 Dock 面板。", nameof(workArea));
        }

        var x = workArea.Left + ((workArea.Width - width) / 2);
        var y = workArea.Top + workArea.Height - margin - height;
        return new DockWindowPlacement(x, y, width, height);
    }
}
