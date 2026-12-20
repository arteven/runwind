using Microsoft.Extensions.Logging;
using Runwind.Core.Recording;

namespace Runwind.Sources.Files;

/// <summary>Finds retail's <c>Logs</c> folder on disk from the WoW folder, its <c>_retail_</c> folder or the <c>Logs</c> folder itself.</summary>
public sealed class FileWowLogsLocator(ILogger<FileWowLogsLocator> logger) : IWowLogsLocator
{
    private const string Retail = "_retail_";
    private const string Logs = "Logs";

    public Task<string?> FindLogsFolderAsync(string chosen, CancellationToken cancellationToken)
    {
        var folder = Find(chosen);
        if (folder is null)
        {
            logger.LogInformation("{Folder} is not a WoW folder: it holds no {Retail} folder and is not one, or a {Logs} folder", chosen, Retail, Logs);
        }
        else
        {
            logger.LogInformation("The combat log is in {Folder}", folder);
        }

        return Task.FromResult(folder);
    }

    private static string? Find(string chosen)
    {
        if (string.IsNullOrWhiteSpace(chosen) || !Path.IsPathRooted(chosen) || !Directory.Exists(chosen))
        {
            return null;
        }

        var path = Path.TrimEndingDirectorySeparator(chosen);
        var name = Path.GetFileName(path);
        if (name.Equals(Logs, StringComparison.OrdinalIgnoreCase))
        {
            return path;
        }

        if (name.Equals(Retail, StringComparison.OrdinalIgnoreCase))
        {
            return Path.Combine(path, Logs);
        }

        return Directory.Exists(Path.Combine(path, Retail)) ? Path.Combine(path, Retail, Logs) : null;
    }
}
