using Runwind.Core.Runs;

namespace Runwind.Testing;

/// <summary>
/// A Run origin source that lives in memory: it knows the Runs added with <see cref="Add"/> and
/// answers every other as not found. Set <see cref="Forced"/> to make every request answer the same.
/// </summary>
public sealed class InMemoryRunOriginSource : IRunOriginSource
{
    private readonly Dictionary<RunOrigin, byte[]> _responses = [];

    /// <summary>While set, every request answers this (rate limited, unavailable, …).</summary>
    public RunOriginResponse? Forced { get; set; }

    /// <summary>Thrown by every request while set, to test what happens when something unexpected breaks.</summary>
    public Exception? Failure { get; set; }

    /// <summary>While set, a request waits for this task before it answers, so a test can look at the app mid-request.</summary>
    public Task? Gate { get; set; }

    /// <summary>The origins asked for, in order.</summary>
    public List<RunOrigin> Requests { get; } = [];

    public void Add(RunOrigin origin, byte[] body) => _responses[origin] = body;

    public bool Handles(RunOrigin origin) => origin is RunOrigin.RaiderIo;

    public async Task<RunOriginResponse> FetchAsync(RunOrigin origin, CancellationToken cancellationToken)
    {
        Requests.Add(origin);
        if (Gate is not null)
        {
            await Gate;
        }

        if (Failure is not null)
        {
            throw Failure;
        }

        if (Forced is not null)
        {
            return Forced;
        }

        return _responses.TryGetValue(origin, out var body) ? new RunOriginResponse.Fetched(body) : new RunOriginResponse.NotFound();
    }
}
