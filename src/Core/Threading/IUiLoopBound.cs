namespace Runwind.Core.Threading;

/// <summary>
/// Something that hands work to the UI's thread and waits for it. Told when that thread's loop has ended (the app is quitting), after
/// which nothing would run what it posts: it does the work on the calling thread at once instead of waiting out its fallback.
/// </summary>
public interface IUiLoopBound
{
    /// <summary>The UI's loop has ended: nothing will run what is posted to it again.</summary>
    void UiLoopEnded();
}
