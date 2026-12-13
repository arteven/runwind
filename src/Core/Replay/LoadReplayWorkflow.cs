using System.Collections.Immutable;
using Microsoft.Extensions.Logging;
using Runwind.Core.GameData;
using Runwind.Core.Library;
using Runwind.Core.Logs;
using Runwind.Core.Runs;

namespace Runwind.Core.Replay;

/// <summary>
/// "Open a Run's Replay": reads what the Library kept for the Run, has the Log parser turn its Log
/// into combat events and builds the <see cref="RunModel"/>. The reading is async I/O; the parsing
/// and the build run on a thread-pool thread, never the caller's, and the finished model comes back
/// whole. Every way it can fail is a <see cref="ReplayLoadOutcome"/>.
/// </summary>
public sealed class LoadReplayWorkflow(
    ILibraryStore store,
    RunOriginRegistry origins,
    LogParserRegistry parsers,
    IEnumerable<IDangerRule> dangerRules,
    TimeProvider timeProvider,
    ILogger<LoadReplayWorkflow> logger)
{
    /// <param name="nearDeathAt">The Near-death threshold to build with. A new one needs a new load.</param>
    /// <param name="cooldownFrom">The cooldown threshold to build with. A new one needs a new load.</param>
    /// <param name="catalog">The game data there is now, or null. A new catalog needs a new load.</param>
    public async Task<ReplayLoadOutcome> LoadAsync(RunRecord run, NearDeathThreshold nearDeathAt, CooldownThreshold cooldownFrom, GameDataCatalog? catalog, CancellationToken cancellationToken)
    {
        if (run.Log is not { } log)
        {
            logger.LogInformation("{RunId} has no Log to replay", run.Id);
            return new ReplayLoadOutcome.NoLog(await FindLinksAsync(run, cancellationToken));
        }

        try
        {
            var files = await store.ReadLogAsync(run, cancellationToken);
            var outcome = await BuildAsync(run, log, files, nearDeathAt, cooldownFrom, catalog, cancellationToken);
            return outcome;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "The Log of {RunId} can't be read from the Library", run.Id);
            return new ReplayLoadOutcome.Unreadable("The Library's copy of the Log can't be read");
        }
        catch (Exception ex)
        {
            // The edge of the replay workflow: whatever went wrong ends as a message, not a crash.
            logger.LogError(ex, "Opening the Replay of {RunId} failed", run.Id);
            return new ReplayLoadOutcome.NotLoaded();
        }
    }

    /// <summary>
    /// Builds the model of <paramref name="run"/> from Log responses that are not in the Library yet, to
    /// see that they can be: a new copy of a Log is only kept once this says <see cref="ReplayLoadOutcome.Loaded"/>.
    /// The parsing and the build run on a thread-pool thread. Reading the Raider.IO snapshot is the only I/O.
    /// </summary>
    internal async Task<ReplayLoadOutcome> BuildAsync(
        RunRecord run,
        LogLocator log,
        IReadOnlyList<LogFile> files,
        NearDeathThreshold nearDeathAt,
        CooldownThreshold cooldownFrom,
        GameDataCatalog? catalog,
        CancellationToken cancellationToken)
    {
        var snapshot = await store.ReadSnapshotAsync(run.Id, cancellationToken);
        return await BuildAsync(run, log, snapshot, files, nearDeathAt, cooldownFrom, catalog, cancellationToken);
    }

    /// <summary>
    /// The same from a Raider.IO snapshot that is not in the Library yet either: a new one is only kept once this says
    /// <see cref="ReplayLoadOutcome.Loaded"/>. No I/O.
    /// </summary>
    internal async Task<ReplayLoadOutcome> BuildAsync(
        RunRecord run,
        LogLocator log,
        byte[] snapshot,
        IReadOnlyList<LogFile> files,
        NearDeathThreshold nearDeathAt,
        CooldownThreshold cooldownFrom,
        GameDataCatalog? catalog,
        CancellationToken cancellationToken)
    {
        var started = timeProvider.GetTimestamp();

        // Off the caller's thread, which is the UI's: nothing past this point touches it.
        var outcome = await Task.Run(() => Build(run, log, snapshot, files, nearDeathAt, cooldownFrom, catalog), cancellationToken);
        switch (outcome)
        {
            case ReplayLoadOutcome.Loaded loaded:
                foreach (var warning in loaded.Model.Warnings)
                {
                    logger.LogWarning("Building the Replay of {RunId}: {Warning} ({Count})", run.Id, warning.Message, warning.Count);
                }

                logger.LogInformation(
                    "Built the Replay of {RunId}: {PullCount} Pulls, {EnemyCastCount} enemy casts ({DangerousCastCount} dangerous), {SpikeCount} Spikes, {LustWindowCount} Lust windows, {DeathCount} deaths and {NearDeathCount} Near-deaths at {Percent}%, {CooldownCount} cooldown presses of {CooldownSeconds} s or longer, in {ElapsedMs} ms",
                    run.Id,
                    loaded.Model.Pulls.Length,
                    loaded.Model.EnemyCasts.Length,
                    loaded.Model.EnemyCasts.Count(cast => cast.IsDangerous),
                    loaded.Model.Spikes.Length,
                    loaded.Model.LustWindows.Length,
                    loaded.Model.Party.Sum(lane => lane.Events.Count(item => item is PartyEvent.Death)),
                    loaded.Model.Party.Sum(lane => lane.Events.Count(item => item is PartyEvent.NearDeath)),
                    nearDeathAt.Percent,
                    loaded.Model.Party.Sum(lane => lane.Presses.Count(press => press.Cooldown is not null)),
                    (int)cooldownFrom.Length.TotalSeconds,
                    (long)timeProvider.GetElapsedTime(started).TotalMilliseconds);
                break;
            case ReplayLoadOutcome.Unreadable unreadable:
                logger.LogError("The Replay of {RunId} can't be built: {Reason}", run.Id, unreadable.Reason);
                break;
        }

        return outcome;
    }

    // Only a help for finding the Log: a snapshot that can't be read leaves the links out and nothing else.
    private async Task<ImmutableArray<LogSearchLink>> FindLinksAsync(RunRecord run, CancellationToken cancellationToken)
    {
        try
        {
            var snapshot = await store.ReadSnapshotAsync(run.Id, cancellationToken);
            if (origins.Parse(run.Origin, snapshot) is RunFactsResult.Parsed { Facts: var facts })
            {
                return [.. facts.CharactersToSearch().Select(character => new LogSearchLink(character.Name, LogLinks.CharacterPage(character)))];
            }

            logger.LogWarning("The Raider.IO snapshot of {RunId} can't be read, so there is nobody to search for", run.Id);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The Raider.IO snapshot of {RunId} can't be read, so there is nobody to search for", run.Id);
        }

        return [];
    }

    private ReplayLoadOutcome Build(RunRecord run, LogLocator log, byte[] snapshot, IReadOnlyList<LogFile> files, NearDeathThreshold nearDeathAt, CooldownThreshold cooldownFrom, GameDataCatalog? catalog)
    {
        if (origins.Parse(run.Origin, snapshot) is not RunFactsResult.Parsed { Facts: var facts })
        {
            return new ReplayLoadOutcome.Unreadable("The Raider.IO snapshot can't be read");
        }

        return parsers.ParserFor(log).Parse(files) switch
        {
            LogParseResult.Parsed parsed => new ReplayLoadOutcome.Loaded(RunModel.Build(facts, parsed.Events, catalog, nearDeathAt, dangerRules, cooldownFrom)),
            LogParseResult.Unreadable unreadable => new ReplayLoadOutcome.Unreadable(unreadable.Reason),
            var other => throw new InvalidOperationException($"Unhandled parse result {other.GetType().Name}"),
        };
    }
}

/// <summary>What opening a Replay came to. A closed type.</summary>
public abstract record ReplayLoadOutcome
{
    private ReplayLoadOutcome() { }

    public sealed record Loaded(RunModel Model) : ReplayLoadOutcome;

    /// <summary>The Run has no Log: there is nothing to replay yet. <paramref name="FindOn"/> is where to look for one.</summary>
    public sealed record NoLog(ImmutableArray<LogSearchLink> FindOn) : ReplayLoadOutcome;

    /// <summary>What the Library kept can't be read. <paramref name="Reason"/> is for the log.</summary>
    public sealed record Unreadable(string Reason) : ReplayLoadOutcome;

    /// <summary>Something unexpected went wrong. The log has the detail.</summary>
    public sealed record NotLoaded : ReplayLoadOutcome;
}
