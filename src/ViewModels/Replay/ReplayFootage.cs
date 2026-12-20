using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Runwind.Core.Library;
using Runwind.Core.Runs;

namespace Runwind.ViewModels.Replay;

/// <summary>One piece of Footage as the Footage bar and its picker show it.</summary>
public sealed partial class FootageItem : ObservableObject
{
    // What the last check of its availability found, and what went wrong playing it on this screen.
    private string? _checkProblem;
    private string? _playProblem;
    private bool _checkNeedsTool;
    private bool _playNeedsTool;

    /// <param name="keptProblem">What an earlier check found, shown until this opening's check answers.</param>
    internal FootageItem(RunFootage footage, string? classSlug, ICommand selectCommand, ICommand setPathCommand, string? keptProblem)
    {
        Footage = footage;
        ClassSlug = classSlug;
        SelectCommand = selectCommand;
        SetPathCommand = setPathCommand;
        _checkProblem = keptProblem;
    }

    /// <summary>The Footage as the Library has it: a Sync set on this screen is here at once.</summary>
    internal RunFootage Footage { get; set; }

    /// <summary>The character whose point of view it is.</summary>
    public string Pov => Footage.Pov;

    public string Platform => FootagePlatformName.Of(Footage.Platform);

    /// <summary>The class of the POV character, for the bar beside the name; null when it isn't in the roster.</summary>
    public string? ClassSlug { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCheck))]
    public partial bool IsSelected { get; internal set; }

    /// <summary>Why it can't play, one line for the tooltip; null while nothing says it can't.</summary>
    public string? Problem => _playProblem ?? _checkProblem;

    public bool IsUnavailable => Problem is not null;

    /// <summary>The picker ticks the chosen Footage, unless it can't play: then the red mark is there.</summary>
    public bool ShowsCheck => IsSelected && !IsUnavailable;

    /// <summary>"Pookiexo POV": whose point of view it is, as the video window's picker says it.</summary>
    public string PovCaption => $"{Pov} POV";

    /// <summary>Chooses this Footage, with the item as its parameter.</summary>
    public ICommand SelectCommand { get; }

    /// <summary>"Set path": to Settings → Tools.</summary>
    public ICommand SetPathCommand { get; }

    /// <summary>True when a missing or too old tool is what stands in the way: "Set path" is offered, and the tool coming back brings the Footage back.</summary>
    public bool NeedsTool => Problem is not null && (_playProblem is not null ? _playNeedsTool : _checkNeedsTool);

    /// <summary>Takes what a refresh says of the Footage.</summary>
    internal void Update(RunFootage footage, string? classSlug)
    {
        var (pov, slug) = (Pov, ClassSlug);
        Footage = footage;
        ClassSlug = classSlug;
        if (pov != Pov || slug != ClassSlug)
        {
            OnPropertyChanged(nameof(Pov));
            OnPropertyChanged(nameof(PovCaption));
            OnPropertyChanged(nameof(ClassSlug));
        }
    }

    /// <summary>What a check just found: null when the video is there. A tool problem is not the video's, and a tool back clears it.</summary>
    internal void Checked(string? problem, bool needsTool)
    {
        _checkProblem = problem;
        _checkNeedsTool = needsTool && problem is not null;
        if (_playNeedsTool && !_checkNeedsTool)
        {
            _playProblem = null;
            _playNeedsTool = false;
        }

        OnProblemChanged();
    }

    /// <summary>Playing it failed: it stays unavailable for this Replay, whatever a check says, unless a tool was to blame and is back.</summary>
    internal void Failed(string problem, bool needsTool)
    {
        _playProblem = problem;
        _playNeedsTool = needsTool;
        OnProblemChanged();
    }

    /// <summary><paramref name="reason"/> as <see cref="Problem"/> says it.</summary>
    internal string Unplayable(string reason) => FootageProblemText.Unplayable(Platform, reason);

    private void OnProblemChanged()
    {
        OnPropertyChanged(nameof(Problem));
        OnPropertyChanged(nameof(IsUnavailable));
        OnPropertyChanged(nameof(ShowsCheck));
        OnPropertyChanged(nameof(NeedsTool));
        OnPropertyChanged(nameof(ShowsPlainProblem));
    }

    /// <summary>True when the red ! stands alone: the Footage is unavailable, and no tool is to blame.</summary>
    public bool ShowsPlainProblem => IsUnavailable && !NeedsTool;
}

/// <summary>The Footage bar: the Run's Footage that Runwind can play, and the one that is chosen.</summary>
public sealed partial class ReplayFootage : ObservableObject
{
    private readonly ObservableCollection<FootageItem> _items = [];
    private readonly Func<RunFootage, ImmutableArray<RosterMember>, FootageItem> _newItem;
    private readonly string? _healer;

    internal ReplayFootage(IEnumerable<RunFootage> footage, ImmutableArray<RosterMember> roster, ICommand selectCommand, ICommand setPathCommand, Func<RunFootage, string?> keptProblem)
    {
        _newItem = (item, members) => new FootageItem(item, ClassOf(item, members), selectCommand, setPathCommand, keptProblem(item));
        foreach (var item in footage)
        {
            _items.Add(_newItem(item, roster));
        }

        _healer = roster.FirstOrDefault(member => member.Role == PartyRole.Healer)?.Name;
        SelectDefault();
    }

    public IReadOnlyList<FootageItem> Items => _items;

    public bool HasFootage => Items.Count > 0;

    [ObservableProperty]
    public partial FootageItem? Selected { get; private set; }

    /// <summary>True while the chosen Footage's stream is being resolved and opened.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsRing))]
    public partial bool IsResolving { get; internal set; }

    /// <summary>True while the chosen Footage, whose stream died, is being resolved and opened again.</summary>
    [ObservableProperty]
    public partial bool IsReconnecting { get; internal set; }

    /// <summary>True while any of the Footage's availability is being checked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsRing))]
    public partial bool IsChecking { get; internal set; }

    /// <summary>The bar's ring: a video is on its way, or a check that may yet bring one on.</summary>
    public bool ShowsRing => IsResolving || IsChecking;

    /// <summary>True when there is a picture to show: the chosen Footage plays, or is about to.</summary>
    public bool ShowsVideo => Selected is { IsUnavailable: false };

    /// <summary>True while the video is in its own window.</summary>
    public bool IsDetached { get; private set; }

    /// <summary>This while there is a picture to show in the main window, else null: what the docked video panel is made from.</summary>
    public ReplayFootage? DockedVideo => ShowsVideo && !IsDetached ? this : null;

    /// <summary>This while there is a picture to show in the video window, else null: what that window's panel is made from.</summary>
    public ReplayFootage? DetachedVideo => ShowsVideo && IsDetached ? this : null;

    /// <summary>"Twitch", or "Twitch · 1 of 3" where the Run has more Footage than this one, as the video window's picker says it.</summary>
    public string SelectedDetail => Selected is not { } selected
        ? string.Empty
        : Items.Count > 1 ? $"{selected.Platform} · {Items.ToList().IndexOf(selected) + 1} of {Items.Count}" : selected.Platform;

    /// <summary>
    /// Moves the video between the windows. mpv draws into one surface at a time, so the window that loses the video
    /// is told first, and the surface in it is gone before the next one asks for the player.
    /// </summary>
    internal void SetDetached(bool detached)
    {
        IsDetached = detached;
        if (detached)
        {
            OnPropertyChanged(nameof(DockedVideo));
            OnPropertyChanged(nameof(DetachedVideo));
        }
        else
        {
            OnPropertyChanged(nameof(DetachedVideo));
            OnPropertyChanged(nameof(DockedVideo));
        }
    }

    /// <summary>
    /// Takes the Run's Footage as it is after a refresh: what is already here takes its new record, and the new pieces
    /// join the end of the picker. The choice is left as it was.
    /// </summary>
    internal void Update(IEnumerable<RunFootage> footage, ImmutableArray<RosterMember> roster)
    {
        foreach (var now in footage)
        {
            if (_items.FirstOrDefault(item => item.Footage.IsSameVideo(now)) is { } known)
            {
                known.Update(now, ClassOf(now, roster));
            }
            else
            {
                _items.Add(_newItem(now, roster));
            }
        }

        OnPropertyChanged(nameof(HasFootage));
        OnPropertyChanged(nameof(SelectedDetail));
    }

    private static string? ClassOf(RunFootage footage, ImmutableArray<RosterMember> roster) =>
        roster.FirstOrDefault(member => string.Equals(member.Name, footage.Pov, StringComparison.OrdinalIgnoreCase))?.ClassSlug;

    internal void Select(FootageItem? item)
    {
        if (Selected is { } old)
        {
            old.IsSelected = false;
        }

        if (item is not null)
        {
            item.IsSelected = true;
        }

        Selected = item;
        OnPropertyChanged(nameof(SelectedDetail));
        OnShowsVideoChanged();
    }

    /// <summary>
    /// Chooses as the screen does by itself: Footage that can play before Footage that can't, then the
    /// healer's view first, as it is what the Replay is for, and then Footage that has a Sync before Footage
    /// that waits for its first.
    /// </summary>
    internal void SelectDefault() => Select(Items
        .OrderBy(item => item.IsUnavailable)
        .ThenBy(item => !string.Equals(item.Pov, _healer, StringComparison.OrdinalIgnoreCase))
        .ThenBy(item => item.Footage.Sync is null)
        .FirstOrDefault());

    internal void Checked(FootageItem item, string? problem, bool needsTool)
    {
        item.Checked(problem, needsTool);
        OnShowsVideoChanged();
    }

    internal void Failed(FootageItem item, string problem, bool needsTool = false)
    {
        item.Failed(problem, needsTool);
        OnShowsVideoChanged();
    }

    private void OnShowsVideoChanged()
    {
        OnPropertyChanged(nameof(ShowsVideo));
        OnPropertyChanged(nameof(DockedVideo));
        OnPropertyChanged(nameof(DetachedVideo));
    }
}
