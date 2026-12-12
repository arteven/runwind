namespace Runwind.ViewModels;

/// <summary>
/// Reports where the work is, on the spot. <see cref="Progress{T}"/> posts to the thread that made it,
/// and a download's progress already arrives on the UI thread.
/// </summary>
internal sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
