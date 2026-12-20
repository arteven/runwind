using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Runwind.Core.Recording;

namespace Runwind.Testing;

/// <summary>A game process watcher a test tells when the game appears and goes. Each call returns once the Recorder has taken the change.</summary>
public sealed class ScriptedGameProcessWatcher : IGameProcessWatcher
{
    private readonly Channel<(GameProcessChange Change, TaskCompletionSource Handled)> _changes = Channel.CreateUnbounded<(GameProcessChange, TaskCompletionSource)>();

    public async Task AppearAsync(int processId = 31337, string? gameFolder = "/games/wow/_retail_") =>
        await Enqueue(new GameProcessChange.Appeared(processId, gameFolder));

    public async Task GoAwayAsync() => await Enqueue(new GameProcessChange.Gone());

    public async IAsyncEnumerable<GameProcessChange> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var (change, handled) in _changes.Reader.ReadAllAsync(cancellationToken))
        {
            yield return change;
            handled.TrySetResult(); // the Recorder asked for the next one: it has handled this
        }
    }

    private async Task Enqueue(GameProcessChange change)
    {
        var handled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await _changes.Writer.WriteAsync((change, handled));
        await handled.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
}
