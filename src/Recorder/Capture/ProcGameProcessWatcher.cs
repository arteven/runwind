using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Runwind.Core.Recording;

namespace Runwind.Recorder.Capture;

/// <summary>
/// Watches for the retail game on Linux by reading <c>/proc</c> (the game runs under Wine, so its process is
/// <c>Wow.exe</c>). The game's <c>_retail_</c> folder comes from the process's memory map, then its working folder, then its
/// command line. Other game versions, which run from <c>_ptr_</c> or <c>_classic_</c> folders, are ignored.
/// </summary>
public sealed class ProcGameProcessWatcher(string procRoot, TimeSpan every, TimeProvider time, ILogger<ProcGameProcessWatcher> logger) : IGameProcessWatcher
{
    private const string Executable = "Wow.exe";
    private static readonly string[] OtherVersions = ["_ptr", "_xptr", "_classic", "_beta"];

    public ProcGameProcessWatcher(TimeProvider time, ILogger<ProcGameProcessWatcher> logger)
        : this("/proc", TimeSpan.FromSeconds(2), time, logger)
    {
    }

    public async IAsyncEnumerable<GameProcessChange> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var tracked = 0;
        using var timer = new PeriodicTimer(every, time);
        do
        {
            var found = Find();
            if (found is { } game && game.ProcessId != tracked)
            {
                if (tracked != 0)
                {
                    yield return new GameProcessChange.Gone();
                }

                tracked = game.ProcessId;
                logger.LogInformation("The game is running: process {ProcessId} in {GameFolder}", game.ProcessId, game.GameFolder ?? "(an unknown folder)");
                yield return game;
            }
            else if (found is null && tracked != 0)
            {
                tracked = 0;
                logger.LogInformation("The game is gone");
                yield return new GameProcessChange.Gone();
            }
        }
        while (await timer.WaitForNextTickAsync(cancellationToken));
    }

    // The retail game with the lowest process id: Wine runs a few processes with Wow.exe on their command line.
    private GameProcessChange.Appeared? Find()
    {
        if (!Directory.Exists(procRoot))
        {
            return null;
        }

        var ids = new List<int>();
        foreach (var directory in Directory.EnumerateDirectories(procRoot))
        {
            if (int.TryParse(Path.GetFileName(directory), out var id))
            {
                ids.Add(id);
            }
        }

        ids.Sort();
        foreach (var id in ids)
        {
            var directory = Path.Combine(procRoot, id.ToString());
            var arguments = ReadArguments(directory);
            if (arguments.FirstOrDefault(IsGame) is not { } command)
            {
                continue;
            }

            var folder = FolderOf(directory, command);
            if (folder is not null && IsOtherVersion(Path.GetFileName(folder)))
            {
                logger.LogDebug("Ignoring process {ProcessId}: it runs from {GameFolder}", id, folder);
                continue;
            }

            return new GameProcessChange.Appeared(id, folder);
        }

        return null;
    }

    private static bool IsGame(string argument) =>
        LastSegment(argument).Equals(Executable, StringComparison.OrdinalIgnoreCase);

    private static bool IsOtherVersion(string folderName) =>
        OtherVersions.Any(prefix => folderName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    private static string LastSegment(string path) => path.Split('/', '\\')[^1];

    private string[] ReadArguments(string directory)
    {
        try
        {
            return File.ReadAllText(Path.Combine(directory, "cmdline")).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(ex, "The command line in {Directory} can't be read: the process ended, or is not ours", directory);
            return [];
        }
    }

    // The folder Wow.exe is in. A Windows path on the command line (Z:\games\wow\_retail_\Wow.exe) is read the way Wine maps it.
    private string? FolderOf(string directory, string command)
    {
        try
        {
            foreach (var line in File.ReadLines(Path.Combine(directory, "maps")))
            {
                var path = line.IndexOf('/') is var slash and >= 0 ? line[slash..].Trim() : null;
                if (path is not null && IsGame(path))
                {
                    return Path.GetDirectoryName(path);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(ex, "The folder of the game can't be read from {Directory}: trying the next place", directory);
        }

        var current = TryLink(Path.Combine(directory, "cwd"));
        if (current is not null && Path.GetFileName(current).StartsWith('_'))
        {
            return current;
        }

        var normalised = command.Replace('\\', '/');
        if (normalised.Length > 1 && normalised[1] == ':')
        {
            normalised = normalised[2..]; // Wine maps Z: to the root
        }

        return Path.GetDirectoryName(normalised) is { Length: > 0 } fromCommand ? fromCommand : current;
    }

    private string? TryLink(string path)
    {
        try
        {
            return new FileInfo(path).ResolveLinkTarget(returnFinalTarget: false)?.FullName;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(ex, "The link {Path} can't be read", path);
            return null;
        }
    }
}
