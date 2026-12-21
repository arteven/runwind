using System.Collections.Immutable;
using System.Reflection;
using Microsoft.Extensions.Logging;
using Runwind.Core.Recording;

namespace Runwind.Sources.Files;

/// <summary>
/// The Runwind addon on disk: Runwind carries the addon's files (<c>addon/Runwind</c> in the repo, embedded in the assembly) and copies them
/// to <c>_retail_/Interface/AddOns/Runwind</c>. Nothing else in the game's folder is written, and only folder names and the addon's own
/// TOC are read: <c>WTF</c> never is.
/// </summary>
public sealed class FileRunwindAddon : IRunwindAddon
{
    private const string ResourcePrefix = "Runwind.Addon.";
    private const string TocName = "Runwind.toc";

    private readonly ILogger<FileRunwindAddon> _logger;
    private readonly IReadOnlyDictionary<string, byte[]> _files;

    public FileRunwindAddon(ILogger<FileRunwindAddon> logger)
        : this(logger, EmbeddedFiles(typeof(FileRunwindAddon).Assembly))
    {
    }

    /// <summary>An addon made of <paramref name="files"/> (name to bytes), one of them <c>Runwind.toc</c>.</summary>
    public FileRunwindAddon(ILogger<FileRunwindAddon> logger, IReadOnlyDictionary<string, byte[]> files)
    {
        _logger = logger;
        _files = files;
        Shipped = _files.TryGetValue(TocName, out var toc) && AddonToc.TryRead(System.Text.Encoding.UTF8.GetString(toc)) is { } read
            ? read
            : throw new InvalidOperationException($"The addon Runwind carries has no readable {TocName}.");
    }

    public AddonToc Shipped { get; }

    public async Task<AddonState> CheckAsync(string logsFolder, CancellationToken cancellationToken)
    {
        var state = await CheckCoreAsync(logsFolder, cancellationToken);
        _logger.LogDebug("The addon folder next to {Logs}: {Install}, conflicts {Conflicts}", logsFolder, state.Install, string.Join(", ", state.Conflicts));
        return state;
    }

    public async Task<AddonInstallResult> InstallAsync(string logsFolder, CancellationToken cancellationToken)
    {
        var state = await CheckCoreAsync(logsFolder, cancellationToken);
        if (state.Install == AddonInstall.NotInstalled && state.HasConflict)
        {
            return new AddonInstallResult.Refused(state.Conflicts);
        }

        if (RunwindAddonFacts.AddonsFolderOf(logsFolder) is not { } addons || Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(logsFolder)) is not { } retail || !Directory.Exists(retail))
        {
            return new AddonInstallResult.Failed("The game's _retail_ folder isn't there. Choose the WoW folder again.");
        }

        var target = Path.Combine(addons, RunwindAddonFacts.Folder);
        var temps = new List<string>();
        try
        {
            Directory.CreateDirectory(target);

            // The TOC last: until it is in, an update is not seen as done.
            foreach (var (name, bytes) in _files.OrderBy(file => file.Key == TocName))
            {
                var temp = Path.Combine(target, name + ".runwind-tmp");
                temps.Add(temp);
                await File.WriteAllBytesAsync(temp, bytes, cancellationToken);
                File.Move(temp, Path.Combine(target, name), overwrite: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "The Runwind addon could not be copied to {Folder}", target);
            return new AddonInstallResult.Failed($"The addon couldn't be copied to {target}: {ex.Message}");
        }
        finally
        {
            // What a copy that failed or was cancelled left behind, in the addon's own folder.
            foreach (var temp in temps.Where(File.Exists))
            {
                TryDelete(temp);
            }
        }

        _logger.LogInformation("The Runwind addon {Version} was copied to {Folder}", Shipped.Version, target);
        return new AddonInstallResult.Installed(state.Install != AddonInstall.NotInstalled);
    }

    private async Task<AddonState> CheckCoreAsync(string logsFolder, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (RunwindAddonFacts.AddonsFolderOf(logsFolder) is not { } addons || !Directory.Exists(addons))
        {
            return new AddonState(AddonInstall.NotInstalled, []);
        }

        var folders = Directory.EnumerateDirectories(addons).Select(Path.GetFileName).OfType<string>().ToList();
        var conflicts = RunwindAddonFacts.ConflictingFolders
            .Where(conflict => folders.Contains(conflict, StringComparer.OrdinalIgnoreCase))
            .ToImmutableArray();
        cancellationToken.ThrowIfCancellationRequested();
        return new AddonState(await InstallOfAsync(Path.Combine(addons, RunwindAddonFacts.Folder), cancellationToken), conflicts);
    }

    private async Task<AddonInstall> InstallOfAsync(string folder, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(folder))
        {
            return AddonInstall.NotInstalled;
        }

        try
        {
            var toc = Path.Combine(folder, TocName);
            var installed = File.Exists(toc) ? AddonToc.TryRead(await File.ReadAllTextAsync(toc, cancellationToken)) : null;
            return installed is not null && installed.Version >= Shipped.Version && installed.Interface >= Shipped.Interface ? AddonInstall.Current : AddonInstall.Older;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "The addon's TOC in {Folder} can't be read, taking the addon as older", folder);
            return AddonInstall.Older;
        }
    }

    private void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "The temporary file {File} could not be removed", file);
        }
    }

    private static Dictionary<string, byte[]> EmbeddedFiles(Assembly assembly)
    {
        var files = new Dictionary<string, byte[]>();
        foreach (var resource in assembly.GetManifestResourceNames().Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            files[resource[ResourcePrefix.Length..]] = memory.ToArray();
        }

        return files;
    }
}
