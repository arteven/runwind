using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.Locations;
using Runwind.Core.Replay;
using Runwind.Core.Settings;
using Runwind.Core.WarcraftLogs;
using Runwind.ViewModels.Recording;
using Runwind.ViewModels.Status;
using Runwind.ViewModels.Tools;

namespace Runwind.ViewModels;

/// <summary>
/// Settings, a full page. Its sections are stacked; later tickets add theirs as their settings arrive.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    /// <summary>What a setting that could not be written says, here and on the Replay.</summary>
    public const string CouldNotSave = "Couldn't save this. It lasts until Runwind closes.";

    private readonly WarcraftLogsSession _session;
    private readonly ViewSettingsSession _viewSettings;

    public SettingsViewModel(WarcraftLogsSession session, ViewSettingsSession viewSettings, GameDataViewModel gameData, ToolsViewModel tools, RecordingSettingsViewModel recording, VideoAudioSettingsViewModel videoAudio, AppLocations locations, IFolderOpener folders)
    {
        Recording = recording;
        VideoAudio = videoAudio;
        _session = session;
        StorageFolders =
        [
            new StorageFolder("Library", locations.LibraryDir, locations.Shorten(locations.LibraryDir), folders),
            new StorageFolder("Settings", locations.ConfigDir, locations.Shorten(locations.ConfigDir), folders),
            new StorageFolder("Game data cache", locations.GameDataDir, locations.Shorten(locations.GameDataDir), folders),
        ];
        _viewSettings = viewSettings;
        GameData = gameData;
        Tools = tools;
        viewSettings.Changed += (_, _) =>
        {
            OnPropertyChanged(nameof(NearDeathAt));
            OnPropertyChanged(nameof(CooldownFrom));
        };
        viewSettings.FollowModeChanged += (_, _) => OnPropertyChanged(nameof(FollowPlayhead));
        viewSettings.MarkLookChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(ZoomedOut));
            OnPropertyChanged(nameof(IconsUpTo));
        };
        viewSettings.FiltersChanged += (_, _) => RefreshHiddenSpells();
        viewSettings.WasReset += (_, _) => OnViewSettingsReset();
        RefreshHiddenSpells();
        WarcraftLogsForm = new ClientFormViewModel(session, changesSavedClient: true);
        WarcraftLogsStatus = new StatusComponentViewModel("Warcraft Logs");
        session.StatusChanged += (_, _) => Refresh();
        Refresh();
    }

    /// <summary>Raised when the user asks to go back (the arrow).</summary>
    public event EventHandler? BackRequested;

    /// <summary>The Warcraft Logs section: the client form.</summary>
    public ClientFormViewModel WarcraftLogsForm { get; }

    /// <summary>The Warcraft Logs section's status icon, with the reason behind it for the tooltip.</summary>
    public StatusComponentViewModel WarcraftLogsStatus { get; }

    /// <summary>The Recording section: Auto-record, the recordings folder and the start/stop times. Not part of the view settings, so a reset leaves it be.</summary>
    public RecordingSettingsViewModel Recording { get; }

    /// <summary>The video and audio lines of the Recording section: Resolution, Frame rate, Codec, Quality, Record sound from and Microphone.</summary>
    public VideoAudioSettingsViewModel VideoAudio { get; }

    /// <summary>The Tools section: a line per tool with its path, version and "Change…".</summary>
    public ToolsViewModel Tools { get; }

    /// <summary>The Game data section: a line per source, and "Update now".</summary>
    public GameDataViewModel GameData { get; }

    /// <summary>What "Near-death at" offers.</summary>
    public IReadOnlyList<NearDeathThreshold> NearDeathChoices => NearDeathThreshold.Choices;

    /// <summary>What "Cooldown rows from" offers.</summary>
    public IReadOnlyList<CooldownThreshold> CooldownChoices => CooldownThreshold.Choices;

    /// <summary>What "Follow playhead" offers.</summary>
    public IReadOnlyList<FollowChoice> FollowChoices => FollowChoice.All;

    /// <summary>Timeline → Follow playhead. Choosing one applies it at once and saves it.</summary>
    public FollowChoice? FollowPlayhead
    {
        get => FollowChoice.Of(_viewSettings.FollowMode);
        set
        {
            // A dropdown clears its selection as it goes away: that is no choice.
            if (value is not null && value.Mode != _viewSettings.FollowMode)
            {
                SaveTask = SaveAsync(value);
            }
        }
    }

    /// <summary>Why the last follow choice could not be saved, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsFollowSaveError))]
    public partial string? FollowSaveError { get; private set; }

    public bool ShowsFollowSaveError => FollowSaveError is not null;

    /// <summary>What "Zoomed out" offers.</summary>
    public IReadOnlyList<ZoomedOutChoice> ZoomedOutChoices => ZoomedOutChoice.All;

    /// <summary>Timeline → Zoomed out. Choosing one applies it at once and saves it.</summary>
    public ZoomedOutChoice? ZoomedOut
    {
        get => ZoomedOutChoice.Of(_viewSettings.ZoomedOut);
        set
        {
            // A dropdown clears its selection as it goes away: that is no choice.
            if (value is not null && value.Look != _viewSettings.ZoomedOut)
            {
                SaveTask = SaveAsync(value);
            }
        }
    }

    /// <summary>Why the last zoomed-out choice could not be saved, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsZoomedOutSaveError))]
    public partial string? ZoomedOutSaveError { get; private set; }

    public bool ShowsZoomedOutSaveError => ZoomedOutSaveError is not null;

    /// <summary>What "Icons up to" offers.</summary>
    public IReadOnlyList<IconThresholdChoice> IconsUpToChoices => IconThresholdChoice.All;

    /// <summary>Timeline → Icons up to. Choosing one applies it at once and saves it.</summary>
    public IconThresholdChoice? IconsUpTo
    {
        get => IconsUpToChoices.Single(choice => choice.Threshold == _viewSettings.IconsUpTo);
        set
        {
            // A dropdown clears its selection as it goes away: that is no choice.
            if (value is not null && value.Threshold != _viewSettings.IconsUpTo)
            {
                SaveTask = SaveAsync(value);
            }
        }
    }

    /// <summary>Why the last icon threshold could not be saved, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsIconsUpToSaveError))]
    public partial string? IconsUpToSaveError { get; private set; }

    public bool ShowsIconsUpToSaveError => IconsUpToSaveError is not null;

    /// <summary>What "Mouse wheel" offers.</summary>
    public IReadOnlyList<MouseWheelChoice> MouseWheelChoices => MouseWheelChoice.All;

    /// <summary>Timeline → Mouse wheel. Choosing one applies it at once and saves it.</summary>
    public MouseWheelChoice? MouseWheel
    {
        get => MouseWheelChoices.Single(choice => choice.Mode == _viewSettings.MouseWheel);
        set
        {
            // A dropdown clears its selection as it goes away: that is no choice.
            if (value is not null && value.Mode != _viewSettings.MouseWheel)
            {
                SaveTask = SaveAsync(value);
            }
        }
    }

    /// <summary>Why the last mouse wheel choice could not be saved, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsMouseWheelSaveError))]
    public partial string? MouseWheelSaveError { get; private set; }

    public bool ShowsMouseWheelSaveError => MouseWheelSaveError is not null;

    /// <summary>Timeline → Near-death at. Choosing one applies it at once and saves it.</summary>
    public NearDeathThreshold? NearDeathAt
    {
        get => _viewSettings.NearDeathAt;
        set
        {
            // A dropdown clears its selection as it goes away: that is no choice.
            if (value is not null && value != _viewSettings.NearDeathAt)
            {
                SaveTask = SaveAsync(value);
            }
        }
    }

    /// <summary>Timeline → Cooldown rows from. Choosing one applies it at once and saves it.</summary>
    public CooldownThreshold? CooldownFrom
    {
        get => _viewSettings.CooldownFrom;
        set
        {
            // A dropdown clears its selection as it goes away: that is no choice.
            if (value is not null && value != _viewSettings.CooldownFrom)
            {
                SaveTask = SaveAsync(value);
            }
        }
    }

    /// <summary>Why the last cooldown choice could not be saved, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCooldownSaveError))]
    public partial string? CooldownSaveError { get; private set; }

    public bool ShowsCooldownSaveError => CooldownSaveError is not null;

    /// <summary>Settings → Hidden spells: the spells hidden everywhere, in the order they were hidden.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHiddenSpells))]
    public partial IReadOnlyList<HiddenSpellRow> HiddenSpells { get; private set; } = [];

    public bool HasHiddenSpells => HiddenSpells.Count > 0;

    /// <summary>Why the last "Show" could not be saved, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsHiddenSpellsSaveError))]
    public partial string? HiddenSpellsSaveError { get; private set; }

    public bool ShowsHiddenSpellsSaveError => HiddenSpellsSaveError is not null;

    /// <summary>Settings → Storage: where the files are.</summary>
    public IReadOnlyList<StorageFolder> StorageFolders { get; }

    /// <summary>Why the last reset could not be saved, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsResetSaveError))]
    public partial string? ResetSaveError { get; private set; }

    public bool ShowsResetSaveError => ResetSaveError is not null;

    /// <summary>The save of the last choice.</summary>
    public Task SaveTask { get; private set; } = Task.CompletedTask;

    /// <summary>Why the last choice could not be saved, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSaveError))]
    public partial string? SaveError { get; private set; }

    public bool ShowsSaveError => SaveError is not null;

    private async Task SaveAsync(NearDeathThreshold threshold) =>
        SaveError = await _viewSettings.SetNearDeathAtAsync(threshold, CancellationToken.None) ? null : CouldNotSave;

    private async Task SaveAsync(CooldownThreshold threshold) =>
        CooldownSaveError = await _viewSettings.SetCooldownFromAsync(threshold, CancellationToken.None) ? null : CouldNotSave;

    private async Task SaveAsync(FollowChoice choice) =>
        FollowSaveError = await _viewSettings.SetFollowModeAsync(choice.Mode, CancellationToken.None) ? null : CouldNotSave;

    private async Task SaveAsync(ZoomedOutChoice choice) =>
        ZoomedOutSaveError = await _viewSettings.SetZoomedOutAsync(choice.Look, CancellationToken.None) ? null : CouldNotSave;

    private async Task SaveAsync(IconThresholdChoice choice) =>
        IconsUpToSaveError = await _viewSettings.SetIconsUpToAsync(choice.Threshold, CancellationToken.None) ? null : CouldNotSave;

    private async Task SaveAsync(MouseWheelChoice choice) =>
        MouseWheelSaveError = await _viewSettings.SetMouseWheelAsync(choice.Mode, CancellationToken.None) ? null : CouldNotSave;

    [RelayCommand]
    private void ShowSpell(SpellKey spell) => SaveTask = ShowSpellAsync(spell);

    private async Task ShowSpellAsync(SpellKey spell) =>
        HiddenSpellsSaveError = await _viewSettings.ShowSpellAsync(spell, CancellationToken.None) ? null : CouldNotSave;

    [RelayCommand]
    private void ResetViewSettings() => SaveTask = ResetAsync();

    private async Task ResetAsync()
    {
        var saved = await _viewSettings.ResetAsync(CancellationToken.None);
        ResetSaveError = saved ? null : CouldNotSave;
    }

    private void RefreshHiddenSpells() =>
        HiddenSpells = [.. _viewSettings.HiddenSpells.Select(spell => new HiddenSpellRow(spell, ShowSpellCommand))];

    // What the page said could not be saved is of choices that are gone now.
    private void OnViewSettingsReset()
    {
        SaveError = null;
        CooldownSaveError = null;
        FollowSaveError = null;
        ZoomedOutSaveError = null;
        IconsUpToSaveError = null;
        MouseWheelSaveError = null;
        HiddenSpellsSaveError = null;
        OnPropertyChanged(nameof(MouseWheel));
    }

    /// <summary>The section the page was last opened at; null for wherever it was.</summary>
    [ObservableProperty]
    public partial SettingsSection? Section { get; private set; }

    /// <summary>Called as the page opens, so it shows the client as saved rather than what was half-typed last time.</summary>
    /// <param name="section">The section to show, or null to leave the page as it was.</param>
    public void Opened(SettingsSection? section = null)
    {
        // Set afresh even when it is the one of last time: the page is to go there again.
        Section = null;
        Section = section;
        WarcraftLogsForm.Reset();
        GameData.Refresh();
        Tools.Recheck();
        Recording.Opened();
        foreach (var tool in Tools.Items)
        {
            tool.ClearError();
        }

        ResetSaveError = null;
        foreach (var folder in StorageFolders)
        {
            folder.ClearError();
        }

        OnPropertyChanged(nameof(FollowPlayhead));
        OnPropertyChanged(nameof(ZoomedOut));
        OnPropertyChanged(nameof(MouseWheel));
        OnPropertyChanged(nameof(IconsUpTo));
        OnPropertyChanged(nameof(CooldownFrom));
    }

    [RelayCommand]
    private void Back() => BackRequested?.Invoke(this, EventArgs.Empty);

    private void Refresh() => WarcraftLogsStatus.Show(StatusDescription.Of(_session.Status));
}
