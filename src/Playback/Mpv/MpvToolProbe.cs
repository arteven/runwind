using Microsoft.Extensions.Logging;
using Runwind.Core.Tools;

namespace Runwind.Playback.Mpv;

/// <summary>
/// Looks for libmpv by loading it for a moment: at the file the user set, or else under the platform's usual
/// names. What the player has loaded is not touched, so a new path applies from the next start.
/// </summary>
public sealed class MpvToolProbe(MpvPlayerOptions options, ILogger<MpvToolProbe> logger) : IToolProbe
{
    // The oldest client API major version there is; the binding is written against 2.x.
    private const string Minimum = "2.0";

    public Tool Tool => Tool.Libmpv;

    // Loading a library reads it from disk and runs its initializers, and the caller is the UI's thread.
    public Task<ToolState> ProbeAsync(string? userPath, CancellationToken cancellationToken) =>
        Task.Run(() => Probe(userPath), cancellationToken);

    private ToolState Probe(string? userPath)
    {
        var path = userPath ?? options.LibraryPath;
        // A path the user set is the only one tried: another copy would hide that theirs is wrong.
        var inspection = MpvLibrary.Inspect(path, options.SearchUsualNames && path is null);
        ToolState state;
        switch (inspection)
        {
            case MpvInspection.Found found when found.Major == found.SupportedMajorVersion:
                var loaded = MpvLibrary.Loaded;
                state = new ToolState.Found(found.Candidate, $"{found.Major}.{found.Minor}")
                {
                    // The copy in use stays until the app restarts, whichever the user chose since.
                    AfterRestart = loaded is not null && !string.Equals(loaded, found.Candidate, StringComparison.Ordinal),
                };
                logger.LogInformation("libmpv {Candidate} has client API {Major}.{Minor}", found.Candidate, found.Major, found.Minor);
                break;
            case MpvInspection.Found found when found.Major < found.SupportedMajorVersion:
                state = new ToolState.TooOld(found.Candidate, $"{found.Major}.{found.Minor}", Minimum);
                logger.LogWarning("libmpv {Candidate} has client API {Major}.{Minor}, which is too old", found.Candidate, found.Major, found.Minor);
                break;
            case MpvInspection.Found found:
                state = new ToolState.Missing($"{found.Candidate} has client API {found.Major}.{found.Minor}, and Runwind needs {found.SupportedMajorVersion}.x.");
                logger.LogWarning("libmpv {Candidate} has client API {Major}.{Minor}, which is too new", found.Candidate, found.Major, found.Minor);
                break;
            case MpvInspection.NotFound notFound:
                state = new ToolState.Missing(path is not null ? $"libmpv was not found at {path}." : $"libmpv was not found (tried {string.Join(", ", notFound.Tried)}).");
                logger.LogWarning("libmpv was not found (tried {Tried})", string.Join(", ", notFound.Tried));
                break;
            default:
                throw new InvalidOperationException($"Unhandled inspection {inspection.GetType().Name}");
        }

        return state;
    }
}
