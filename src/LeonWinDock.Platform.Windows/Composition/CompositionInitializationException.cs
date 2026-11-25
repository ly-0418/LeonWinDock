namespace LeonWinDock.Platform.Windows.Composition;

/// <summary>Composition 初始化或绑定失败时抛出。</summary>
public sealed class CompositionInitializationException : Exception
{
    public CompositionInitializationException(string message)
        : base(message)
    {
    }

    public CompositionInitializationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
