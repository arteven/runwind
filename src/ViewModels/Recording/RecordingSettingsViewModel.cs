using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.Library;
using Runwind.Core.Locations;
using Runwind.Core.Recording;
using Runwind.Core.Settings;

namespace Runwind.ViewModels.Recording;

/// <summary>
/// The recorder's settings: the Auto-record switch on the Library bar and the same setting as the first line of
/// Settings → Recording, with the recordings folder and the start/stop times beneath it. With Auto-record off nothing
/// else of the recorder shows.
/// </summary>
public sealed partial class RecordingSettingsViewModel : ObservableObject
{
    private readonly RecorderSettingsSession _settings;
    private readonly IRecordingsFolder _folder;
    private readonly IFolderOpener _opener;
    private readonly IFolderPicker _picker;
    private readonly AppLocations _locations;
    private readonly YourCharacters _yourCharacters;
    private readonly IRecorderStatusSource _status;
    private SynchronizationContext? _context;

    // The recordings folder last looked at, so that a folder saved with Auto-record already on is checked once at launch.
    private string? _checkedFolder;

    public RecordingSettingsViewModel(RecorderSettingsSession settings, IRecordingsFolder folder, IFolderOpener opener, IFolderPicker picker, AppLocations locations, YourCharacters yourCharacters, IRecorderStatusSource status)
    {
        _status = status;
        _context = SynchronizationContext.Current;
        status.Changed += (_, _) => UsageChangedOnItsContext();
        _yourCharacters = yourCharacters;
        yourCharacters.Changed += (_, _) =>
        {
            OnPropertyChanged(nameof(CharactersText));
            OnPropertyChanged(nameof(HasNoCharacters));
        };
        _settings = settings;
        _folder = folder;
        _opener = opener;
        _picker = picker;
        _locations = locations;
        settings.Changed += (_, _) => OnSettingsChanged();
    }

    /// <summary>Whether Runwind records every key it sees start. The switch and the Settings line are this one setting.</summary>
    public bool AutoRecord
    {
        get => _settings.AutoRecord;
        set
        {
            if (value != _settings.AutoRecord)
            {
                SaveTask = SetAutoRecordAsync(value);
            }
        }
    }

    /// <summary>The switch's tooltip.</summary>
    public string AutoRecordTooltip => AutoRecord ? "Auto-record on" : "Auto-record off";

    /// <summary>Where recordings go, the home folder as <c>~</c>.</summary>
    public string FolderShown => _locations.Shorten(_settings.RecordingsFolder);

    /// <summary>Where recordings go, in full.</summary>
    public string FolderPath => _settings.RecordingsFolder;

    /// <summary>Tail after the end, in seconds.</summary>
    public int TailSeconds
    {
        get => (int)_settings.Rules.Tail.TotalSeconds;
        set => SaveTask = ChangeTimeAsync(token => _settings.SetTailAsync(TimeSpan.FromSeconds(value), token));
    }

    /// <summary>Grace after leaving, in minutes.</summary>
    public int GraceMinutes
    {
        get => (int)_settings.Rules.Grace.TotalMinutes;
        set => SaveTask = ChangeTimeAsync(token => _settings.SetGraceAsync(TimeSpan.FromMinutes(value), token));
    }

    /// <summary>Stop after silence, in minutes.</summary>
    public int SilenceMinutes
    {
        get => (int)_settings.Rules.Silence.TotalMinutes;
        set => SaveTask = ChangeTimeAsync(token => _settings.SetSilenceAsync(TimeSpan.FromMinutes(value), token));
    }

    /// <summary>Size cap for temporary recordings, in GB.</summary>
    public int SizeCapGb
    {
        get => _settings.SizeCapGb;
        set => SaveTask = ChangeStorageAsync(token => _settings.SetSizeCapAsync(value, token));
    }

    /// <summary>Free-space floor, in GB.</summary>
    public int FreeSpaceFloorGb
    {
        get => _settings.FreeSpaceFloorGb;
        set => SaveTask = ChangeStorageAsync(token => _settings.SetFreeSpaceFloorAsync(value, token));
    }

    /// <summary>What the Temporary recordings take, "63 GB used", beside the cap; empty until the pruner has looked.</summary>
    public string UsedText => _status.Storage is { } storage ? $"{StorageText.Gb(storage.TemporaryBytes)} GB used" : string.Empty;

    /// <summary>The room left on the recordings disk, "412 GB free", beside the floor; empty until the pruner has looked.</summary>
    public string FreeText => _status.Storage is { } storage ? $"{StorageText.Gb(storage.FreeBytes)} GB free" : string.Empty;

    /// <summary>Why the cap or floor just typed was refused, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsStorageError))]
    public partial string? StorageError { get; private set; }

    public bool ShowsStorageError => StorageError is not null;

    /// <summary>Your characters, as one line: "Pookiexo, Brannox"; "None yet" before a key is recorded or one is added.</summary>
    public string CharactersText => _yourCharacters.Names is { Count: > 0 } names ? string.Join(", ", names) : "None yet";

    /// <summary>True when Your characters has none to show: its line is then muted.</summary>
    public bool HasNoCharacters => _yourCharacters.Names.Count == 0;

    /// <summary>True while the field for a character's name is up beside Add….</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsAddLink))]
    public partial bool IsAddingCharacter { get; private set; }

    public bool ShowsAddLink => !IsAddingCharacter;

    /// <summary>What is in the field for a new character.</summary>
    [ObservableProperty]
    public partial string NewCharacter { get; set; } = string.Empty;

    /// <summary>Why the character just typed was refused, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCharacterError))]
    public partial string? CharacterError { get; private set; }

    public bool ShowsCharacterError => CharacterError is not null;

    /// <summary>Whether the recorder's lines show: only with Auto-record on.</summary>
    public bool ShowsDetails => AutoRecord;

    /// <summary>
    /// What is wrong with the recordings folder, "Can't write to ~/Videos/Runwind", or why it could not be opened or
    /// chosen. Null when nothing is, and always null for the screen with Auto-record off.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsFolderError))]
    public partial string? FolderError { get; private set; }

    public bool ShowsFolderError => AutoRecord && FolderError is not null;

    /// <summary>Why the start/stop times just typed were refused, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsTimesError))]
    public partial string? TimesError { get; private set; }

    public bool ShowsTimesError => TimesError is not null;

    /// <summary>Why the last change could not be saved, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSaveError))]
    public partial string? SaveError { get; private set; }

    public bool ShowsSaveError => SaveError is not null;

    /// <summary>The save of the last change.</summary>
    public Task SaveTask { get; private set; } = Task.CompletedTask;

    /// <summary>The check of the recordings folder last started.</summary>
    public Task CheckTask { get; private set; } = Task.CompletedTask;

    /// <summary>Reads the saved settings, and checks the folder when Auto-record is on.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        await _settings.LoadAsync(cancellationToken);
        if (AutoRecord)
        {
            await CheckFolderAsync(cancellationToken);
        }
    }

    /// <summary>Called as Settings opens: what the page said is of a time gone by, and the folder is checked again.</summary>
    public void Opened()
    {
        TimesError = null;
        StorageError = null;
        SaveError = null;
        CancelAddCharacter();
        OnPropertyChanged(nameof(SizeCapGb));
        OnPropertyChanged(nameof(FreeSpaceFloorGb));
        OnPropertyChanged(nameof(TailSeconds));
        OnPropertyChanged(nameof(GraceMinutes));
        OnPropertyChanged(nameof(SilenceMinutes));
        if (AutoRecord)
        {
            CheckTask = CheckFolderAsync(CancellationToken.None);
        }
    }

    /// <summary>Add…: puts up the field for a character's name.</summary>
    [RelayCommand]
    private void BeginAddCharacter()
    {
        NewCharacter = string.Empty;
        CharacterError = null;
        IsAddingCharacter = true;
    }

    /// <summary>Adds the typed character to Your characters. The field stays, with the reason, if it is refused.</summary>
    [RelayCommand]
    private async Task AddCharacterAsync()
    {
        switch (await _yourCharacters.AddAsync(NewCharacter, CancellationToken.None))
        {
            case AddCharacterOutcome.Refused refused:
                CharacterError = refused.Reason;
                break;
            case AddCharacterOutcome.Added added:
                SaveError = added.Saved ? null : SettingsViewModel.CouldNotSave;
                CancelAddCharacter();
                break;
        }
    }

    [RelayCommand]
    private void CancelAddCharacter()
    {
        IsAddingCharacter = false;
        NewCharacter = string.Empty;
        CharacterError = null;
    }

    [RelayCommand]
    private void ToggleAutoRecord() => AutoRecord = !AutoRecord;

    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        if (!await _opener.OpenAsync(_settings.RecordingsFolder, CancellationToken.None))
        {
            FolderError = "Couldn't open this folder.";
        }
    }

    [RelayCommand]
    private Task ChangeFolderAsync() => SaveTask = PickFolderAsync();

    private async Task PickFolderAsync()
    {
        var start = _settings.RecordingsFolder;
        switch (await _picker.PickFolderAsync("Choose the recordings folder", start, CancellationToken.None))
        {
            case FolderPick.Chosen chosen:
                SaveError = await _settings.SetRecordingsFolderAsync(chosen.Path, CancellationToken.None) ? null : SettingsViewModel.CouldNotSave;
                await CheckFolderAsync(CancellationToken.None);
                break;
            case FolderPick.Unavailable unavailable:
                FolderError = unavailable.Reason;
                break;
        }
    }

    // Turning it on makes the folder, as the first Recording will need it; a folder that can't be written is told now, not at a key.
    private async Task SetAutoRecordAsync(bool on)
    {
        var saved = await _settings.SetAutoRecordAsync(on, CancellationToken.None);
        SaveError = saved ? null : SettingsViewModel.CouldNotSave;
        if (on)
        {
            await CheckFolderAsync(CancellationToken.None);
        }
        else
        {
            FolderError = null;
        }
    }

    private async Task CheckFolderAsync(CancellationToken cancellationToken)
    {
        var folder = _settings.RecordingsFolder;
        _checkedFolder = folder;
        var check = await _folder.EnsureWritableAsync(folder, cancellationToken);

        // The folder or the switch changed while it was being checked: that answer is of something else.
        if (folder != _settings.RecordingsFolder || !AutoRecord)
        {
            return;
        }

        FolderError = check is FolderCheck.Writable ? null : $"Can't write to {_locations.Shorten(folder)}";
    }

    private async Task ChangeTimeAsync(Func<CancellationToken, Task<SettingChange>> change)
    {
        var result = await change(CancellationToken.None);
        TimesError = result.Problem;
        if (result.Problem is null)
        {
            SaveError = result.Saved ? null : SettingsViewModel.CouldNotSave;
        }
    }

    private async Task ChangeStorageAsync(Func<CancellationToken, Task<SettingChange>> change)
    {
        var result = await change(CancellationToken.None);
        StorageError = result.Problem;
        if (result.Problem is null)
        {
            SaveError = result.Saved ? null : SettingsViewModel.CouldNotSave;
        }
        else
        {
            // What the box holds is not what is kept: it goes back to the value in use.
            OnPropertyChanged(nameof(SizeCapGb));
            OnPropertyChanged(nameof(FreeSpaceFloorGb));
        }
    }

    // The pruner works on its own thread; what it found is shown on the one the screen was made on.
    private void UsageChangedOnItsContext()
    {
        _context ??= SynchronizationContext.Current;
        if (_context is null || SynchronizationContext.Current == _context)
        {
            OnUsageChanged();
        }
        else
        {
            _context.Post(_ => OnUsageChanged(), null);
        }
    }

    private void OnUsageChanged()
    {
        OnPropertyChanged(nameof(UsedText));
        OnPropertyChanged(nameof(FreeText));
    }

    private void OnSettingsChanged()
    {
        if (AutoRecord && _checkedFolder != _settings.RecordingsFolder)
        {
            // Turning it on, or the settings being read at launch with it on: the folder is made and checked now, not at a key.
            _ = CheckFolderAsync(CancellationToken.None);
        }

        OnPropertyChanged(nameof(SizeCapGb));
        OnPropertyChanged(nameof(FreeSpaceFloorGb));
        OnPropertyChanged(nameof(AutoRecord));
        OnPropertyChanged(nameof(AutoRecordTooltip));
        OnPropertyChanged(nameof(ShowsDetails));
        OnPropertyChanged(nameof(ShowsFolderError));
        OnPropertyChanged(nameof(FolderShown));
        OnPropertyChanged(nameof(FolderPath));
        OnPropertyChanged(nameof(TailSeconds));
        OnPropertyChanged(nameof(GraceMinutes));
        OnPropertyChanged(nameof(SilenceMinutes));
    }
}
