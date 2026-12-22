using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Runwind.Core.Recording;

namespace Runwind.Testing;

/// <summary>A game process watcher a test tells when the game appears and goes. Each call returns once the Recorder has taken the change.</summary>
public sealed class ScriptedGameProcessWatcher : IGameProcessWatcher
{
    // What the game is doing now: each watching begins with it, as the real watcher's first item says whether the game is running.
    private GameProcessChange.Appeared? _running;

    private readonly Channel<(GameProcessChange Change, TaskCompletionSource Handled)> _changes = Channel.CreateUnbounded<(GameProcessChange, TaskCompletionSource)>();

    public async Task AppearAsync(int processId = 31337, string? gameFolder = "/games/wow/_retail_") =>
        await Enqueue(new GameProcessChange.Appeared(processId, gameFolder));

    public async Task GoAwayAsync() => await Enqueue(new GameProcessChange.Gone());

    public async IAsyncEnumerable<GameProcessChange> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (_running is { } already)
        {
            yield return already;
        }

        await foreach (var (change, handled) in _changes.Reader.ReadAllAsync(cancellationToken))
        {
            _running = change as GameProcessChange.Appeared;
            try
            {
                yield return change;
            }
            finally
            {
                handled.TrySetResult(); // the Recorder asked for the next one, or stopped watching: it has handled this
            }
        }
    }

    private async Task Enqueue(GameProcessChange change)
    {
        var handled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await _changes.Writer.WriteAsync((change, handled));
        await handled.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
}
