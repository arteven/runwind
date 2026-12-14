using Microsoft.Extensions.Logging;
using Runwind.Core.Settings;

namespace Runwind.Sources.Files;

/// <summary>Keeps the view settings in a JSON file of their own, created for the user only.</summary>
public sealed class FileViewSettingsStore(string path, ILogger<FileViewSettingsStore> logger) : IViewSettingsStore
{
    public async Task<ViewSettings> LoadAsync(CancellationToken cancellationToken)
    {
        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            logger.LogDebug("No view settings file, using the defaults");
            return new ViewSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not read the view settings file, using the defaults");
            return new ViewSettings();
        }

        var settings = ViewSettings.TryParse(bytes);
        if (settings is null)
        {
            logger.LogWarning("The view settings file is not valid, using the defaults");
            return new ViewSettings();
        }

        return settings;
    }

    public async Task SaveAsync(ViewSettings settings, CancellationToken cancellationToken)
    {
        await PrivateFile.WriteAsync(path, settings.ToJson(), cancellationToken);
        logger.LogDebug("Saved the view settings file");
    }
}
