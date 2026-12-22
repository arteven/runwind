using Microsoft.Extensions.Logging;
using Runwind.Core.Settings;

namespace Runwind.Sources.Files;

/// <summary>Keeps the recorder settings in a JSON file of their own, created for the user only.</summary>
public sealed class FileRecorderSettingsStore(string path, ILogger<FileRecorderSettingsStore> logger) : IRecorderSettingsStore
{
    public async Task<RecorderSettings> LoadAsync(CancellationToken cancellationToken)
    {
        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            logger.LogDebug("No recorder settings file, using the defaults");
            return new RecorderSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not read the recorder settings file, using the defaults");
            return new RecorderSettings();
        }

        var settings = RecorderSettings.TryParse(bytes);
        if (settings is null)
        {
            logger.LogWarning("The recorder settings file is not valid, using the defaults");
            return new RecorderSettings();
        }

        return settings;
    }

    public async Task SaveAsync(RecorderSettings settings, CancellationToken cancellationToken)
    {
        await PrivateFile.WriteAsync(path, settings.ToJson(), cancellationToken);
        logger.LogDebug("Saved the recorder settings file");
    }
}
