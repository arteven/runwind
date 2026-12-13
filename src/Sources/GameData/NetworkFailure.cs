namespace Runwind.Sources.GameData;

/// <summary>The words for a request that didn't get through.</summary>
internal static class NetworkFailure
{
    /// <summary>A few words on why, or null for anything else, which is not ours to catch.</summary>
    /// <param name="caller">The caller's own token: a cancellation of theirs is no failure.</param>
    public static string? ReasonOf(Exception exception, CancellationToken caller) => exception switch
    {
        OperationCanceledException when !caller.IsCancellationRequested => "timed out",
        HttpIOException => "the download broke off",
        HttpRequestException
        {
            HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError
                or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError,
        } => "offline",
        HttpRequestException => "the download broke off",
        _ => null,
    };
}
