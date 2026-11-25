namespace LeonWinDock.Dock;

/// <summary>Dock 项目被点击时的事件参数。</summary>
public sealed class DockItemInvokedEventArgs : EventArgs
{
    internal DockItemInvokedEventArgs(int index, DockItem item)
    {
        Index = index;
        Item = item;
    }

    /// <summary>被点击项目的下标，与启动时传入的项目列表一致。</summary>
    public int Index { get; }

    /// <summary>被点击的项目。</summary>
    public DockItem Item { get; }
}
