using Runwind.Core.Recording;

namespace Runwind.Testing;

/// <summary>A WoW folder finder over a list of folders that "exist": the chosen folder is the WoW folder, <c>_retail_</c> or <c>Logs</c>.</summary>
public sealed class InMemoryWowLogsLocator : IWowLogsLocator
{
    /// <summary>What a folder chosen from the picker is found to be: its <c>Logs</c> folder. A folder not here is not a WoW folder.</summary>
    public Dictionary<string, string> LogsFolders { get; } = [];

    public Task<string?> FindLogsFolderAsync(string chosen, CancellationToken cancellationToken) =>
        Task.FromResult(LogsFolders.TryGetValue(chosen, out var logs) ? logs : null);
}
