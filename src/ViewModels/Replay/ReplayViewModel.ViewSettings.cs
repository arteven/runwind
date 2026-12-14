using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.Settings;
using Runwind.Core.Time;

namespace Runwind.ViewModels.Replay;

// What the View settings menu at the play bar's right end holds besides zoom (speed, follow mode and the way
// to Settings), and Jump to playhead.
public sealed partial class ReplayViewModel
{
    /// <summary>Raised when the menu's "Timeline settings…" is chosen.</summary>
    public event EventHandler? SettingsRequested;

    /// <summary>The menu's Speed segments.</summary>
    public IReadOnlyList<SpeedOption> SpeedChoices { get; }

    /// <summary>"2×" for the play bar, or null at 1×, where it says nothing.</summary>
    public string? SpeedText => _viewSettings.Speed == PlaybackSpeed.Default ? null : _viewSettings.Speed.ToString();

    /// <summary>Why the video isn't playing at the chosen speed, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSpeedError))]
    public partial string? SpeedError { get; private set; }

    public bool ShowsSpeedError => SpeedError is not null;

    /// <summary>"3:00": how much of the Run the view shows, between the menu's zoom steps.</summary>
    public string ZoomText => ReplayTime.Length(ViewSpan);

    /// <summary>The menu's Follow lines.</summary>
    public IReadOnlyList<FollowOption> FollowChoices { get; }

    /// <summary>The menu's Zoomed out lines.</summary>
    public IReadOnlyList<ZoomedOutOption> ZoomedOutChoices { get; }

    /// <summary>What marks that would overlap become.</summary>
    public ZoomedOutLook ZoomedOut => _viewSettings.ZoomedOut;

    /// <summary>True while the playhead is out of view: the play bar then offers to jump to it.</summary>
    public bool ShowsJumpToPlayhead => Model is not null && !View.Contains(Position);

    /// <summary>Jump to playhead (F): recentres it as the follow mode has it.</summary>
    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void JumpToPlayhead()
    {
        if (Model is { } model)
        {
            View = _follow.Jump(View, Position, model.End);
        }
    }

    [RelayCommand]
    private void SetSpeed(PlaybackSpeed speed)
    {
        // Choosing the speed in use is no change, and must not clear what the last save said.
        if (speed != _viewSettings.Speed)
        {
            SaveViewSetting(_viewSettings.SetSpeedAsync(speed, CancellationToken.None));
        }
    }

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void SpeedUp() => SetSpeed(_viewSettings.Speed.Faster);

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void SlowDown() => SetSpeed(_viewSettings.Speed.Slower);

    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void ResetSpeed() => SetSpeed(PlaybackSpeed.Default);

    [RelayCommand]
    private void SetFollow(FollowMode mode)
    {
        // Choosing the mode in use is no change, and must not clear what the last save said.
        if (mode != _viewSettings.FollowMode)
        {
            SaveViewSetting(_viewSettings.SetFollowModeAsync(mode, CancellationToken.None));
        }
    }

    // ⇧F: nothing else on screen shows the mode, so a note says which it is now.
    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void NextFollowMode()
    {
        var next = (FollowMode)(((int)_viewSettings.FollowMode + 1) % FollowChoice.All.Count);
        SetFollow(next);
        Note.Show($"Follow: {FollowChoice.Of(next).Label}");
    }

    [RelayCommand]
    private void SetZoomedOut(ZoomedOutLook look)
    {
        // Choosing the look in use is no change, and must not clear what the last save said.
        if (look != _viewSettings.ZoomedOut)
        {
            SaveViewSetting(_viewSettings.SetZoomedOutAsync(look, CancellationToken.None));
        }
    }

    // M: the marks may look alike zoomed in, so a note says which look it is now.
    [RelayCommand(CanExecute = nameof(ShowsTimeline))]
    private void NextZoomedOutLook()
    {
        var next = (ZoomedOutLook)(((int)_viewSettings.ZoomedOut + 1) % ZoomedOutChoice.All.Count);
        SetZoomedOut(next);
        Note.Show($"Zoomed out: {ZoomedOutChoice.Of(next).Label}");
    }

    // The look or the icon threshold, changed here or in Settings.
    private void OnMarkLookChanged(object? sender, EventArgs e)
    {
        foreach (var choice in ZoomedOutChoices)
        {
            choice.IsSelected = choice.Look == _viewSettings.ZoomedOut;
        }

        OnPropertyChanged(nameof(ZoomedOut));
        OnPropertyChanged(nameof(IconsUpTo));
    }

    /// <summary>The widest window that draws marks as icons.</summary>
    public IconThreshold IconsUpTo => _viewSettings.IconsUpTo;

    [RelayCommand]
    private void OpenTimelineSettings() => SettingsRequested?.Invoke(this, EventArgs.Empty);

    // A setting changed here or in Settings, which the screen stays open behind.
    private void OnFollowModeChanged(object? sender, EventArgs e)
    {
        var mode = _viewSettings.FollowMode;
        _follow.Use(mode);
        foreach (var choice in FollowChoices)
        {
            choice.IsSelected = choice.Mode == mode;
        }

        if (Model is { } model)
        {
            View = _follow.Pinned(View, Position, model.End);
        }
    }

    // "Reset view settings": each setting's own change has been seen to. What is left is what this screen keeps of
    // them: the zoom, and what it said could not be saved.
    private void OnViewSettingsReset(object? sender, EventArgs e)
    {
        _showAllCastsUnsaved = false;
        _laneFiltersUnsaved.Clear();
        ShowsViewSettingUnsaved = false;
        _viewSaves++;
        // A Run still being built takes the span as it is by the time the model is in.
        var view = View with { Span = DefaultSpan };
        View = Model is { } model ? _follow.Pinned(TimelineZoom.Clamp(view, model.End), Position, model.End) : view;
        RefreshLayout();
    }

    // Both clocks of a Resync go at the one speed.
    private void OnSpeedChanged(object? sender, EventArgs e)
    {
        var speed = _viewSettings.Speed;
        if (_clock is { } clock)
        {
            clock.Speed = speed;
        }

        Unlinked?.SetSpeed(speed);
        foreach (var choice in SpeedChoices)
        {
            choice.IsSelected = choice.Speed == speed;
        }

        OnPropertyChanged(nameof(SpeedText));
        RefreshSpeedError();
    }

    // Of a Resync's two clocks only the video's talks to the player.
    private void RefreshSpeedError()
    {
        var refused = Unlinked?.IsSpeedRefused ?? (_clock as IFootagePlayheadClock)?.IsSpeedRefused ?? false;
        SpeedError = refused ? $"The video couldn't play at {_viewSettings.Speed}." : null;
    }

    partial void OnUnlinkedChanged(UnlinkedVideo? oldValue, UnlinkedVideo? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnUnlinkedSpeedChanged;
        }

        if (newValue is not null)
        {
            newValue.PropertyChanged += OnUnlinkedSpeedChanged;
        }

        RefreshSpeedError();
    }

    private void OnUnlinkedSpeedChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UnlinkedVideo.IsSpeedRefused))
        {
            RefreshSpeedError();
        }
    }

    private void SaveViewSetting(Task<bool> save) => SaveTask = SaveViewSettingAsync(save);

    private async Task SaveViewSettingAsync(Task<bool> save)
    {
        var number = ++_viewSaves;
        var saved = await save;

        // Only the last change's save says whether what is on screen is kept.
        if (!_disposed && number == _viewSaves)
        {
            ShowsViewSettingUnsaved = !saved;
        }
    }
}
