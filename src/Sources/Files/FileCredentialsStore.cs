using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Runwind.Core.WarcraftLogs;

namespace Runwind.Sources.Files;

/// <summary>Keeps the Warcraft Logs client in a JSON file only the user can read.</summary>
public sealed class FileCredentialsStore(string path, ILogger<FileCredentialsStore> logger) : ICredentialsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public async Task<WarcraftLogsCredentials?> LoadAsync(CancellationToken cancellationToken)
    {
        byte[] bytes;
        try
        {
            bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        }
        catch (FileNotFoundException)
        {
            logger.LogDebug("No credentials file");
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            logger.LogDebug("No credentials file");
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not read the credentials file");
            return null;
        }

        try
        {
            var file = JsonSerializer.Deserialize<CredentialsFile>(bytes, Options);
            if (file is { ClientId.Length: > 0, ClientSecret.Length: > 0 })
            {
                logger.LogDebug("Read the credentials file");
                return new WarcraftLogsCredentials(file.ClientId, file.ClientSecret);
            }
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "The credentials file is not valid JSON");
            return null;
        }

        logger.LogWarning("The credentials file has no client id and secret");
        return null;
    }

    public async Task SaveAsync(WarcraftLogsCredentials credentials, CancellationToken cancellationToken)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new CredentialsFile(credentials.ClientId, credentials.ClientSecret), Options);
        await PrivateFile.WriteAsync(path, bytes, cancellationToken);
        logger.LogDebug("Saved the credentials file");
    }

    private sealed record CredentialsFile(
        [property: JsonPropertyName("clientId")] string ClientId,
        [property: JsonPropertyName("clientSecret")] string ClientSecret);
}
