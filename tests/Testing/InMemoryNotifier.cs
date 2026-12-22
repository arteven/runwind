using Runwind.Core.Recording;

namespace Runwind.Testing;

/// <summary>A notifier that shows nothing: it notes what it was asked to show, and a test clicks the notification by hand.</summary>
public sealed class InMemoryNotifier : INotifier
{
    /// <summary>Every notification shown, in order: its heading and its text.</summary>
    public List<(string Summary, string Body)> Shown { get; } = [];

    public event EventHandler? Clicked;

    public Task NotifyAsync(string summary, string body, CancellationToken cancellationToken)
    {
        Shown.Add((summary, body));
        return Task.CompletedTask;
    }

    /// <summary>The user clicks the notification.</summary>
    public void Click() => Clicked?.Invoke(this, EventArgs.Empty);
}
