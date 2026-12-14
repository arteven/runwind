using CommunityToolkit.Mvvm.ComponentModel;

namespace Runwind.ViewModels.Replay;

/// <summary>
/// A short muted note that fades by itself, for a key press the screen wouldn't otherwise answer. It
/// isn't a toast: there is no panel and nothing to dismiss. Showing it again starts its time over.
/// </summary>
public sealed partial class FadingNote(TimeProvider timeProvider) : ObservableObject, IDisposable
{
    /// <summary>How long the note stays before it fades.</summary>
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(1.5);

    private CancellationTokenSource? _fade;

    /// <summary>What the note says, kept while it fades out.</summary>
    [ObservableProperty]
    public partial string Text { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsShown { get; private set; }

    public void Show(string text)
    {
        Dispose();
        _fade = new CancellationTokenSource();
        Text = text;
        IsShown = true;
        _ = FadeAsync(_fade.Token);
    }

    /// <summary>Stops the running fade, if any.</summary>
    public void Dispose()
    {
        _fade?.Cancel();
        _fade?.Dispose();
        _fade = null;
    }

    private async Task FadeAsync(CancellationToken cancellationToken)
    {
        // A note shown again cancels this wait: that is not a failure, and the newer wait takes over.
        await Task.Delay(Duration, timeProvider, cancellationToken)
            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (!cancellationToken.IsCancellationRequested)
        {
            IsShown = false;
        }
    }
}
