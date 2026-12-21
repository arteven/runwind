using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Runwind.Core.Locations;
using Runwind.Core.Tools;
using Runwind.ViewModels.Status;

namespace Runwind.ViewModels.Tools;

/// <summary>One tool: its icon, where it is and its version, for the status list and for Settings.</summary>
public sealed partial class ToolViewModel : ObservableObject
{
    private const string None = "—";

    private readonly AppLocations _locations;
    private readonly ToolsSession _session;
    private readonly IFilePicker _files;

    internal ToolViewModel(Tool tool, ToolsSession session, AppLocations locations, IFilePicker files)
    {
        Tool = tool;
        Name = tool.Name();
        _session = session;
        _locations = locations;
        _files = files;
    }

    public Tool Tool { get; }

    public string Name { get; }

    /// <summary>A ring while it is first looked for, then a check, or a red cross for a tool that can't be used.</summary>
    [ObservableProperty]
    public partial StatusState State { get; private set; } = StatusState.Busy;

    /// <summary>Where it is, the home folder as <c>~</c>; "—" for nowhere.</summary>
    [ObservableProperty]
    public partial string Path { get; private set; } = None;

    /// <summary>"2026.12.06"; empty with no tool.</summary>
    [ObservableProperty]
    public partial string Version { get; private set; } = string.Empty;

    /// <summary>The second line in the status list, for what is wrong; null when nothing is.</summary>
    [ObservableProperty]
    public partial string? Line { get; private set; }

    /// <summary>What to do about a tool that isn't there: it is installed by the user's package manager, never by Runwind. Null for a tool that is found or too old.</summary>
    [ObservableProperty]
    public partial string? InstallHint { get; private set; }

    [ObservableProperty]
    public partial string TooltipTitle { get; private set; } = "Looking for it";

    [ObservableProperty]
    public partial string? TooltipDetail { get; private set; }

    /// <summary>True when the path is one the user set: "Use default" goes back to looking the tool up.</summary>
    [ObservableProperty]
    public partial bool HasUserPath { get; private set; }

    /// <summary>Why the last change of path did not take, or could not be kept; null when it did.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsError))]
    public partial string? Error { get; private set; }

    public bool ShowsError => Error is not null;

    public void ClearError() => Error = null;

    /// <summary>"Change…": asks for the program or library file, and uses that one from then on.</summary>
    [RelayCommand]
    private async Task ChangeAsync()
    {
        Error = null;
        var current = _session.LocationOf(Tool);
        var startIn = current is not null && System.IO.Path.IsPathRooted(current) ? System.IO.Path.GetDirectoryName(current) : null;
        switch (await _files.PickFileAsync($"Choose {Name}", startIn, CancellationToken.None))
        {
            case FilePick.Chosen chosen:
                await SetAsync(chosen.Path);
                break;
            case FilePick.Unavailable unavailable:
                Error = unavailable.Reason;
                break;
        }
    }

    /// <summary>Forgets the path the user set: the tool is looked up again.</summary>
    [RelayCommand]
    private Task UseDefaultAsync()
    {
        Error = null;
        return SetAsync(null);
    }

    private async Task SetAsync(string? path)
    {
        if (!await _session.SetPathAsync(Tool, path, CancellationToken.None))
        {
            Error = SettingsViewModel.CouldNotSave;
        }
    }

    internal void Show(ToolState? state, string? userPath)
    {
        HasUserPath = userPath is not null;
        InstallHint = state is ToolState.Missing ? $"Install {Name} with your package manager, or choose where it is." : null;
        var shownPath = userPath is null ? None : _locations.Shorten(userPath);
        switch (state)
        {
            case null:
                (State, Path, Version, Line) = (StatusState.Busy, shownPath, string.Empty, null);
                (TooltipTitle, TooltipDetail) = ("Looking for it", null);
                break;
            case ToolState.Found found:
                (State, Path, Version, Line) = (StatusState.Ok, _locations.Shorten(found.Location), found.Version, null);
                (TooltipTitle, TooltipDetail) = found.AfterRestart
                    ? ("Found", "Used from the next start: the copy already loaded stays until then.")
                    : ("Found", null);
                break;
            case ToolState.TooOld old:
                var needed = $"{old.Minimum} or newer is needed";
                (State, Path, Version, Line) = (StatusState.Missing, _locations.Shorten(old.Location), old.Version, $"Too old: {needed}");
                (TooltipTitle, TooltipDetail) = ("Too old", $"{needed}.");
                break;
            case ToolState.Missing missing:
                (State, Path, Version, Line) = (StatusState.Missing, shownPath, string.Empty, "Not found");
                (TooltipTitle, TooltipDetail) = ("Not found", missing.Reason);
                break;
        }
    }
}
