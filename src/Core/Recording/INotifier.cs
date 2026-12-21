namespace Runwind.Core.Recording;

/// <summary>
/// The desktop notification: the one way Runwind reaches the user while the game covers its window. An extension point with one
/// production adapter, the Recorder's <c>notify-send</c> one (the KDE notification), and an in-memory one for tests.
/// </summary>
/// <remarks>
/// Only the Recorder notifies, once per capture failure, and nothing else in Runwind does. Showing a notification never throws for
/// the desktop having no way to show one: that is logged by the adapter and the call returns.
/// </remarks>
public interface INotifier
{
    /// <summary>Shows a notification under Runwind's name and returns once it has been handed to the desktop, not when it is closed.</summary>
    /// <param name="summary">The notification's heading.</param>
    /// <param name="body">What it says under the heading.</param>
    Task NotifyAsync(string summary, string body, CancellationToken cancellationToken);

    /// <summary>
    /// Raised, on whatever thread the adapter works on, when the user clicks a notification this notifier showed. The app answers by
    /// bringing its window forward.
    /// </summary>
    event EventHandler? Clicked;
}
