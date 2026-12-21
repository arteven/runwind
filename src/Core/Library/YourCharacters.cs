using Runwind.Core.Runs;
using Runwind.Core.Settings;

namespace Runwind.Core.Library;

/// <summary>What adding a character to Your characters came to. A closed type.</summary>
public abstract record AddCharacterOutcome
{
    private AddCharacterOutcome() { }

    /// <summary>The character is one of Your characters now; <paramref name="Saved"/> is false when it could not be saved and lasts until the app closes.</summary>
    public sealed record Added(bool Saved) : AddCharacterOutcome;

    /// <summary>It was refused, for <paramref name="Reason"/>, in a line for the screen.</summary>
    public sealed record Refused(string Reason) : AddCharacterOutcome;
}

/// <summary>
/// Your characters: the ones your own game flagged as yours in the Runs the Recorder recorded, and the ones added by hand
/// in Settings. The first are read from the Library each time, so they need no saving and follow the Runs; the others are
/// kept with the recorder settings. Characters are told apart by name alone, ignoring case: a recorded Run's roster has a
/// realm only where two names repeat.
/// </summary>
public sealed class YourCharacters
{
    private readonly RunLibrary _library;
    private readonly RecorderSettingsSession _settings;

    public YourCharacters(RunLibrary library, RecorderSettingsSession settings)
    {
        _library = library;
        _settings = settings;
        library.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        settings.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Raised when the Library or the added characters change: what <see cref="Of"/> answers may be different.</summary>
    public event EventHandler? Changed;

    /// <summary>Every one of them once: those recorded Runs give, oldest Run first, then those added, in the order they were added.</summary>
    public IReadOnlyList<string> Names => [.. Recorded().Concat(_settings.AddedCharacters).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Whether the user played <paramref name="run"/>, and as whom. Every recorded Run is theirs, as the character their game
    /// flagged, or none when it flagged none. A Run of another origin is theirs when its roster holds one of Your characters.
    /// </summary>
    /// <returns>Null when it isn't theirs; a <see cref="Played"/> with a null <see cref="Played.Character"/> when it is, as whom unknown.</returns>
    public Played? Of(RunRecord run)
    {
        if (run.Origin is RunOrigin.Recorded)
        {
            return new Played(run.PlayedAs);
        }

        var names = Names;
        return run.Summary.Roster.FirstOrDefault(member => names.Contains(member.Name, StringComparer.OrdinalIgnoreCase)) is { } mine
            ? new Played(mine.Name)
            : null;
    }

    /// <summary>Adds a character by hand and saves it.</summary>
    public async Task<AddCharacterOutcome> AddAsync(string name, CancellationToken cancellationToken)
    {
        name = name.Trim();
        if (name.Length == 0)
        {
            return new AddCharacterOutcome.Refused("Type the character's name.");
        }

        if (Names.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return new AddCharacterOutcome.Refused($"{name} is already one of your characters.");
        }

        return new AddCharacterOutcome.Added(await _settings.AddCharacterAsync(name, cancellationToken));
    }

    // Oldest first, so the list doesn't reorder as keys are recorded.
    private IEnumerable<string> Recorded() =>
        _library.Runs.Reverse().Where(run => run.Origin is RunOrigin.Recorded && !string.IsNullOrEmpty(run.PlayedAs)).Select(run => run.PlayedAs!);
}

/// <summary>That the user played a Run, and as <paramref name="Character"/> when that is known.</summary>
public sealed record Played(string? Character);
