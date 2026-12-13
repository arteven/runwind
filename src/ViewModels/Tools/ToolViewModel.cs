using CommunityToolkit.Mvvm.ComponentModel;
using Runwind.Core.Locations;
using Runwind.Core.Tools;
using Runwind.ViewModels.Status;

namespace Runwind.ViewModels.Tools;

/// <summary>One tool: its icon, where it is and its version, for the status list and for Settings.</summary>
public sealed partial class ToolViewModel : ObservableObject
{
    private const string None = "—";

    private readonly AppLocations _locations;

    internal ToolViewModel(Tool tool, AppLocations locations)
    {
        Tool = tool;
        Name = tool.Name();
        _locations = locations;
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

    [ObservableProperty]
    public partial string TooltipTitle { get; private set; } = "Looking for it";

    [ObservableProperty]
    public partial string? TooltipDetail { get; private set; }

    internal void Show(ToolState? state, string? userPath)
    {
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
