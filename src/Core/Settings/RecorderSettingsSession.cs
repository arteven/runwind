using Microsoft.Extensions.Logging;
using Runwind.Core.Locations;
using Runwind.Core.Recording;
using Runwind.Core.Threading;

namespace Runwind.Core.Settings;

/// <summary>What changing a recorder setting came to.</summary>
/// <param name="Problem">Why the new value was refused, in a line for the screen; null when it was taken.</param>
/// <param name="Saved">False when it was taken but could not be saved: it then lasts until the app closes.</param>
public readonly record struct SettingChange(string? Problem, bool Saved)
{
    public static SettingChange Refused(string problem) => new(problem, true);
}

/// <summary>
/// The recorder settings the running app goes by: read once at start, changed from Settings or the Library bar and
/// saved as they change. A change applies at once, whether or not it can be saved. Used from one thread, the UI's, and
/// its events are raised on it; the one change the Recorder makes from its own thread (<see cref="RememberWowLogsFolderAsync"/>)
/// is handed to that thread first.
/// </summary>
public sealed class RecorderSettingsSession(IRecorderSettingsStore store, AppLocations locations, ILogger<RecorderSettingsSession> logger) : IUiLoopBound
{
    // One save at a time: each writes the whole file.
    private readonly SemaphoreSlim _saving = new(1, 1);

    private RecorderSettings _settings = new();

    // The context the session was loaded on (the UI's), where a change from another thread is made.
    private static readonly TimeSpan ContextWait = TimeSpan.FromSeconds(2);

    private SynchronizationContext? _context;

    // Set once the UI's loop has ended: nothing runs what is posted to the context any more, so nothing is posted.
    private volatile bool _loopEnded;

    /// <inheritdoc/>
    public void UiLoopEnded() => _loopEnded = true;

    /// <summary>Whether Runwind records every key it sees start.</summary>
    public bool AutoRecord => _settings.AutoRecord ?? false;

    /// <summary>Where recordings go: the folder the user chose, else <see cref="DefaultRecordingsFolder"/>.</summary>
    public string RecordingsFolder => _settings.RecordingsFolder ?? DefaultRecordingsFolder;

    /// <summary>The game's <c>Logs</c> folder the combat log is followed in; null until the user has chosen the game's folder.</summary>
    public string? WowLogsFolder => _settings.WowLogsFolder;

    /// <summary>The characters the user added by hand, in the order they were added. The ones recorded Runs give are not kept here.</summary>
    public IReadOnlyList<string> AddedCharacters => _settings.YourCharacters ?? [];

    /// <summary>What the Temporary recordings may take, and the free space to keep on the recordings disk.</summary>
    public StorageLimits Storage => new(SizeCapGb * StorageLimits.Gigabyte, FreeSpaceFloorGb * StorageLimits.Gigabyte);

    /// <summary>The most the Temporary recordings may take, in GB.</summary>
    public int SizeCapGb => _settings.SizeCapGb ?? StorageLimits.DefaultCapGb;

    /// <summary>The free space to keep on the recordings disk, in GB.</summary>
    public int FreeSpaceFloorGb => _settings.FreeSpaceFloorGb ?? StorageLimits.DefaultFloorGb;

    /// <summary>The video and audio settings the capture engine starts with. A change applies from the next key.</summary>
    public CaptureFormat Format { get; private set; } = new();

    public string DefaultRecordingsFolder => locations.DefaultRecordingsDir;

    /// <summary>The times the start/stop rules wait.</summary>
    public RecordingRulesSettings Rules { get; private set; } = new();

    /// <summary>Raised when any recorder setting takes a new value.</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Raised once in the life of the settings, when Auto-record is turned on for the first time: setup is not a wizard, so the
    /// Status popover opens by itself to show what still needs fixing.
    /// </summary>
    public event EventHandler? AutoRecordFirstTurnedOn;

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        _context = SynchronizationContext.Current;
        var saved = await store.LoadAsync(cancellationToken);
        var folder = saved.RecordingsFolder;
        if (folder is not null && !Path.IsPathRooted(folder))
        {
            logger.LogWarning("The saved recordings folder is not a full path, using the default");
            folder = null;
        }

        var logs = saved.WowLogsFolder;
        if (logs is not null && !Path.IsPathRooted(logs))
        {
            logger.LogWarning("The saved WoW logs folder is not a full path, ignoring it");
            logs = null;
        }

        if (saved.SizeCapGb is { } cap && CapProblem(cap) is not null)
        {
            logger.LogWarning("The saved size cap of {Cap} GB is not usable, using the default", cap);
            saved = saved with { SizeCapGb = null };
        }

        if (saved.FreeSpaceFloorGb is { } floor && FloorProblem(floor) is not null)
        {
            logger.LogWarning("The saved free-space floor of {Floor} GB is not usable, using the default", floor);
            saved = saved with { FreeSpaceFloorGb = null };
        }

        saved = ReadFormat(saved, out var format);
        var rules = RulesOf(saved);
        if (rules.Problem() is { } problem)
        {
            logger.LogWarning("The saved recording times are not usable ({Problem}), using the defaults", problem);
            rules = new RecordingRulesSettings();
            saved = saved with { TailSeconds = null, GraceMinutes = null, SilenceMinutes = null };
        }

        // A name that is blank, or listed twice, is one the page could not have added.
        var characters = saved.YourCharacters?.Select(name => name.Trim()).Where(name => name.Length > 0).Distinct(CharacterNames.Comparer).ToList();
        _settings = saved with { RecordingsFolder = folder, WowLogsFolder = logs, YourCharacters = characters is { Count: > 0 } ? characters : null };
        Rules = rules;
        Format = format;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Turns Auto-record on or off and saves it.</summary>
    /// <returns>False when it could not be saved.</returns>
    public async Task<bool> SetAutoRecordAsync(bool on, CancellationToken cancellationToken)
    {
        if (on == AutoRecord)
        {
            return true;
        }

        // The switch has never been touched: null, not off.
        var first = on && _settings.AutoRecord is null;
        logger.LogInformation("Auto-record turned {State}", on ? "on" : "off");
        _settings = _settings with { AutoRecord = on };
        Changed?.Invoke(this, EventArgs.Empty);
        if (first)
        {
            logger.LogInformation("Auto-record was turned on for the first time");
            AutoRecordFirstTurnedOn?.Invoke(this, EventArgs.Empty);
        }

        return await SaveAsync(cancellationToken);
    }

    /// <summary>Points recordings at <paramref name="folder"/> (the default one clears the choice) and saves it.</summary>
    /// <returns>False when it could not be saved.</returns>
    public async Task<bool> SetRecordingsFolderAsync(string folder, CancellationToken cancellationToken)
    {
        if (folder == RecordingsFolder)
        {
            return true;
        }

        logger.LogInformation("Recordings folder set to {Folder}", folder);
        _settings = _settings with { RecordingsFolder = folder == DefaultRecordingsFolder ? null : folder };
        Changed?.Invoke(this, EventArgs.Empty);
        return await SaveAsync(cancellationToken);
    }

    /// <summary>Follows the combat log in <paramref name="logsFolder"/> (the game's <c>Logs</c> folder) and saves it.</summary>
    /// <returns>False when it could not be saved.</returns>
    public async Task<bool> SetWowLogsFolderAsync(string logsFolder, CancellationToken cancellationToken)
    {
        if (logsFolder == WowLogsFolder)
        {
            return true;
        }

        logger.LogInformation("WoW logs folder set to {Folder}", logsFolder);
        _settings = _settings with { WowLogsFolder = logsFolder };
        Changed?.Invoke(this, EventArgs.Empty);
        return await SaveAsync(cancellationToken);
    }

    /// <summary>
    /// Follows the combat log in the <c>Logs</c> folder the Recorder found from the running game, replacing the one kept (the game now
    /// runs from another folder), and saves it. Called from the Recorder's own thread: the change is made on the UI's.
    /// </summary>
    /// <returns>False when it could not be saved.</returns>
    public Task<bool> RememberWowLogsFolderAsync(string logsFolder, CancellationToken cancellationToken)
    {
        if (_context is null || _loopEnded || SynchronizationContext.Current == _context)
        {
            return SetWowLogsFolderAsync(logsFolder, cancellationToken);
        }

        var claimed = 0;
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _context.Post(
            _ =>
            {
                if (Interlocked.Exchange(ref claimed, 1) != 0)
                {
                    return; // the wait gave up and set it here
                }

                SetWowLogsFolderAsync(logsFolder, cancellationToken).ContinueWith(
                    finished =>
                    {
                        if (finished.IsFaulted)
                        {
                            done.SetException(finished.Exception.InnerExceptions);
                        }
                        else if (finished.IsCanceled)
                        {
                            done.SetCanceled(cancellationToken);
                        }
                        else
                        {
                            done.SetResult(finished.Result);
                        }
                    },
                    TaskScheduler.Default);
            },
            null);

        return RememberOnThisThreadWhenTheLoopIsGoneAsync(done, () => Interlocked.Exchange(ref claimed, 1) == 0, logsFolder, cancellationToken);
    }

    // The UI's loop may have ended, as when the app quits: nothing then runs what was posted, and the Recorder's stop would wait on it for
    // good. After a short wait the change is made here instead; a stop of the Recorder lets go of the wait at once.
    private async Task<bool> RememberOnThisThreadWhenTheLoopIsGoneAsync(TaskCompletionSource<bool> done, Func<bool> claim, string logsFolder, CancellationToken cancellationToken)
    {
        var first = await Task.WhenAny(done.Task, Task.Delay(ContextWait, cancellationToken));
        cancellationToken.ThrowIfCancellationRequested();
        if (first != done.Task && claim())
        {
            logger.LogWarning("The thread the settings were loaded on did not answer within {Seconds} s: setting the WoW logs folder here", ContextWait.TotalSeconds);
            return await SetWowLogsFolderAsync(logsFolder, cancellationToken);
        }

        return await done.Task.WaitAsync(cancellationToken);
    }

    /// <summary>Adds a character to the ones added by hand and saves it. A name already there changes nothing.</summary>
    /// <returns>False when it could not be saved.</returns>
    public async Task<bool> AddCharacterAsync(string name, CancellationToken cancellationToken)
    {
        if (AddedCharacters.Contains(name, CharacterNames.Comparer))
        {
            return true;
        }

        logger.LogInformation("Character {Character} added to Your characters", name);
        _settings = _settings with { YourCharacters = [.. AddedCharacters, name] };
        Changed?.Invoke(this, EventArgs.Empty);
        return await SaveAsync(cancellationToken);
    }

    /// <summary>The most the Temporary recordings may take, in whole GB. A change is acted on by the pruner at once.</summary>
    public async Task<SettingChange> SetSizeCapAsync(int gb, CancellationToken cancellationToken)
    {
        if (CapProblem(gb) is { } problem)
        {
            return SettingChange.Refused(problem);
        }

        if (gb == SizeCapGb)
        {
            return new SettingChange(null, true);
        }

        logger.LogInformation("Size cap for temporary recordings set to {Cap} GB", gb);
        _settings = _settings with { SizeCapGb = gb == StorageLimits.DefaultCapGb ? null : gb };
        Changed?.Invoke(this, EventArgs.Empty);
        return new SettingChange(null, await SaveAsync(cancellationToken));
    }

    /// <summary>The free space to keep on the recordings disk, in whole GB. A change is acted on by the pruner at once.</summary>
    public async Task<SettingChange> SetFreeSpaceFloorAsync(int gb, CancellationToken cancellationToken)
    {
        if (FloorProblem(gb) is { } problem)
        {
            return SettingChange.Refused(problem);
        }

        if (gb == FreeSpaceFloorGb)
        {
            return new SettingChange(null, true);
        }

        logger.LogInformation("Free-space floor set to {Floor} GB", gb);
        _settings = _settings with { FreeSpaceFloorGb = gb == StorageLimits.DefaultFloorGb ? null : gb };
        Changed?.Invoke(this, EventArgs.Empty);
        return new SettingChange(null, await SaveAsync(cancellationToken));
    }

    /// <summary>
    /// The video and audio settings the capture engine records with, saved. Whatever a Recording is doing, it goes on with what it
    /// started with: the Recorder takes the change up at the next key.
    /// </summary>
    /// <returns>False when it could not be saved.</returns>
    public async Task<bool> SetFormatAsync(CaptureFormat format, CancellationToken cancellationToken)
    {
        if (format == Format)
        {
            return true;
        }

        logger.LogInformation(
            "Video and audio settings set to {Resolution}, {FrameRate} fps, {Codec}, {Quality}, sound from {Sound}, microphone {Microphone}",
            format.Resolution, format.FrameRate, format.Codec, format.Quality, format.Sound, format.Microphone);
        Format = format;
        var defaults = new CaptureFormat();
        _settings = _settings with
        {
            Resolution = format.Resolution == defaults.Resolution ? null : format.Resolution.ToString(),
            FrameRate = format.FrameRate == defaults.FrameRate ? null : format.FrameRate,
            Codec = format.Codec == defaults.Codec ? null : format.Codec.ToString(),
            Quality = format.Quality == defaults.Quality ? null : format.Quality.ToString(),
            SoundFrom = format.Sound == defaults.Sound ? null : format.Sound.ToString(),
            Microphone = format.Microphone == defaults.Microphone ? null : format.Microphone,
        };
        Changed?.Invoke(this, EventArgs.Empty);
        return await SaveAsync(cancellationToken);
    }

    // What a hand-edited file can't be read as is the default, with a line in the log, and is dropped from what is kept.
    private RecorderSettings ReadFormat(RecorderSettings saved, out CaptureFormat format)
    {
        var defaults = new CaptureFormat();
        var resolution = ReadName(saved.Resolution, "resolution", defaults.Resolution);
        var codec = ReadName(saved.Codec, "codec", defaults.Codec);
        var quality = ReadName(saved.Quality, "quality", defaults.Quality);
        var sound = ReadName(saved.SoundFrom, "sound source", defaults.Sound);
        var frameRate = defaults.FrameRate;
        if (saved.FrameRate is { } rate)
        {
            if (CaptureFormat.FrameRates.Contains(rate))
            {
                frameRate = rate;
            }
            else
            {
                logger.LogWarning("The saved frame rate of {FrameRate} is not one of {Rates}, using the default", rate, CaptureFormat.FrameRates);
            }
        }

        format = new CaptureFormat(resolution, frameRate, codec, quality, sound, saved.Microphone ?? defaults.Microphone);
        return saved with
        {
            Resolution = resolution == defaults.Resolution ? null : saved.Resolution,
            Codec = codec == defaults.Codec ? null : saved.Codec,
            Quality = quality == defaults.Quality ? null : saved.Quality,
            SoundFrom = sound == defaults.Sound ? null : saved.SoundFrom,
            FrameRate = frameRate == defaults.FrameRate ? null : saved.FrameRate,
        };
    }

    private T ReadName<T>(string? name, string what, T fallback) where T : struct, Enum
    {
        if (name is null)
        {
            return fallback;
        }

        if (Enum.TryParse<T>(name, ignoreCase: true, out var value) && Enum.IsDefined(value))
        {
            return value;
        }

        logger.LogWarning("The saved {What} {Name} is not one Runwind knows, using the default", what, name);
        return fallback;
    }

    private const int MostGb = 100_000;

    private static string? CapProblem(int gb) =>
        gb is >= 1 and <= MostGb ? null : $"The size cap is between 1 and {MostGb} GB.";

    // Never under where a Recording stops for want of room: the floor would mean nothing there.
    private static string? FloorProblem(int gb) =>
        gb >= StorageLimits.StopBytes / StorageLimits.Gigabyte && gb <= MostGb
            ? null
            : $"The free-space floor is between {StorageLimits.StopBytes / StorageLimits.Gigabyte} and {MostGb} GB: a Recording stops at {StorageLimits.StopBytes / StorageLimits.Gigabyte} GB free anyway.";

    public Task<SettingChange> SetTailAsync(TimeSpan tail, CancellationToken cancellationToken) =>
        SetRulesAsync(Rules with { Tail = tail }, cancellationToken);

    public Task<SettingChange> SetGraceAsync(TimeSpan grace, CancellationToken cancellationToken) =>
        SetRulesAsync(Rules with { Grace = grace }, cancellationToken);

    public Task<SettingChange> SetSilenceAsync(TimeSpan silence, CancellationToken cancellationToken) =>
        SetRulesAsync(Rules with { Silence = silence }, cancellationToken);

    private async Task<SettingChange> SetRulesAsync(RecordingRulesSettings rules, CancellationToken cancellationToken)
    {
        if (rules.Problem() is { } problem)
        {
            return SettingChange.Refused(problem);
        }

        if (rules == Rules)
        {
            return new SettingChange(null, true);
        }

        logger.LogInformation("Recording times set to tail {Tail} s, grace {Grace} min, silence {Silence} min", rules.Tail.TotalSeconds, rules.Grace.TotalMinutes, rules.Silence.TotalMinutes);
        Rules = rules;
        var defaults = new RecordingRulesSettings();
        _settings = _settings with
        {
            TailSeconds = rules.Tail == defaults.Tail ? null : (int)rules.Tail.TotalSeconds,
            GraceMinutes = rules.Grace == defaults.Grace ? null : (int)rules.Grace.TotalMinutes,
            SilenceMinutes = rules.Silence == defaults.Silence ? null : (int)rules.Silence.TotalMinutes,
        };
        Changed?.Invoke(this, EventArgs.Empty);
        return new SettingChange(null, await SaveAsync(cancellationToken));
    }

    private static RecordingRulesSettings RulesOf(RecorderSettings saved)
    {
        var defaults = new RecordingRulesSettings();
        return new RecordingRulesSettings
        {
            Tail = saved.TailSeconds is { } tail ? TimeSpan.FromSeconds(tail) : defaults.Tail,
            Grace = saved.GraceMinutes is { } grace ? TimeSpan.FromMinutes(grace) : defaults.Grace,
            Silence = saved.SilenceMinutes is { } silence ? TimeSpan.FromMinutes(silence) : defaults.Silence,
        };
    }

    // Each save writes every setting as it is by then, so one that succeeds leaves nothing unsaved.
    private async Task<bool> SaveAsync(CancellationToken cancellationToken)
    {
        await _saving.WaitAsync(cancellationToken);
        try
        {
            await store.SaveAsync(_settings, cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "The recorder settings can't be saved");
            return false;
        }
        finally
        {
            _saving.Release();
        }
    }
}
