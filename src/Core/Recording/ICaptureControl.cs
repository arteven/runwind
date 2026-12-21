namespace Runwind.Core.Recording;

/// <summary>
/// What the user can ask of the Recorder's capture from the Screen capture row. Both act only on the running game: with the game
/// closed, capture starts by itself when it opens.
/// </summary>
public interface ICaptureControl
{
    /// <summary>Whether the system's window picker has been answered and remembered: Runwind's own token file is there.</summary>
    bool HasChosenWindow { get; }

    /// <summary>Starts capture of the running game again, after the picker was declined. The picker comes again.</summary>
    Task TryAgainAsync(CancellationToken cancellationToken);

    /// <summary>Forgets the chosen window (deletes Runwind's token file) and, with the game running, starts capture again so the system asks now.</summary>
    Task ChooseWindowAgainAsync(CancellationToken cancellationToken);
}
