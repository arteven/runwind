namespace Runwind.Core.Recording;

/// <summary>
/// Finds the game's <c>Logs</c> folder from a folder the user chose. The user may choose the WoW folder, its <c>_retail_</c>
/// folder or the <c>Logs</c> folder itself.
/// </summary>
public interface IWowLogsLocator
{
    /// <summary>
    /// The <c>Logs</c> folder of retail for <paramref name="chosen"/>, or null when it is none of the three. A <c>_retail_</c> folder
    /// that has no <c>Logs</c> folder yet counts: the game makes it when it first logs.
    /// </summary>
    Task<string?> FindLogsFolderAsync(string chosen, CancellationToken cancellationToken);
}
