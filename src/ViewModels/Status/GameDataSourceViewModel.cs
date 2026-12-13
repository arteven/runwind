using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Runwind.Core.GameData;

namespace Runwind.ViewModels.Status;

/// <summary>
/// One source of game data: its icon, its version, a second line when something is up, and the whole
/// of it for a tooltip.
/// </summary>
public sealed partial class GameDataSourceViewModel(string name, string settingsName) : ObservableObject
{
    public string Name { get; } = name;

    public string SettingsName { get; } = settingsName;

    [ObservableProperty]
    public partial StatusState State { get; private set; }

    /// <summary>The version in the status list, with when it was last checked while all is well. Empty with no copy.</summary>
    [ObservableProperty]
    public partial string Copy { get; private set; } = string.Empty;

    /// <summary>The version as Settings writes it.</summary>
    [ObservableProperty]
    public partial string SettingsVersion { get; private set; } = string.Empty;

    /// <summary>The second line, for what is under way or wrong; null when nothing is.</summary>
    [ObservableProperty]
    public partial string? Line { get; private set; }

    /// <summary>True when <see cref="Line"/> says something needs seeing to: amber.</summary>
    [ObservableProperty]
    public partial bool IsWarning { get; private set; }

    /// <summary>True when <see cref="Line"/> says something failed: red.</summary>
    [ObservableProperty]
    public partial bool IsError { get; private set; }

    /// <summary>True when <see cref="Line"/> only says what is under way: muted.</summary>
    [ObservableProperty]
    public partial bool IsQuiet { get; private set; }

    [ObservableProperty]
    public partial string TooltipTitle { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string? TooltipDetail { get; private set; }

    /// <summary>
    /// What this source puts on the overall icon. A failed update with a copy still in use is something
    /// to see to, not an error; no copy at all is one.
    /// </summary>
    public StatusState Overall => State switch
    {
        StatusState.Missing => StatusState.Error,
        StatusState.Error => StatusState.Warning,
        var other => other,
    };

    /// <summary>The spell icons' line: amber when downloads failed this session, and at no other time.</summary>
    internal void Show(SpellIconStatus status, string sourceName, string host)
    {
        // Icons have no version: Settings names whose they are.
        SettingsVersion = sourceName;
        if (status.IsDownloading)
        {
            var doing = string.Create(CultureInfo.InvariantCulture, $"Downloading {status.Done} of {status.Wanted}");
            Show(StatusState.Busy, doing, "Downloading", detail: null);
        }
        else if (status.Failed > 0)
        {
            var (icons, show, they) = status.Failed == 1 ? ("icon", "shows", "It is") : ("icons", "show", "They are");
            var count = string.Create(CultureInfo.InvariantCulture, $"{status.Failed} {icons}");
            Show(
                StatusState.Warning,
                $"{count} failed: {status.Reason}",
                "Downloads failed",
                $"{count} from {host} {show} a generic glyph. {they} asked for again at the next start.");
        }
        else
        {
            Show(StatusState.Ok, line: null, "Up to date", "Downloaded as Runs open");
        }
    }

    internal void Show(GameDataStatus status, TimeProvider timeProvider)
    {
        var source = status.Source;
        var copy = status.Copy;
        SettingsVersion = copy is null ? "not downloaded" : source.VersionPrefix + copy.Version;
        Copy = copy?.Version ?? string.Empty;
        if (status.Activity != GameDataActivity.Idle)
        {
            var doing = status.Activity switch
            {
                GameDataActivity.Queued => "Queued",
                GameDataActivity.Checking => "Checking",
                GameDataActivity.Downloading => string.Create(CultureInfo.InvariantCulture, $"Downloading {status.Progress * 100:0}%"),
                _ => throw new InvalidOperationException($"Unhandled activity {status.Activity}"),
            };
            Show(StatusState.Busy, doing, doing, detail: null);
        }
        else if (copy is null)
        {
            var problem = status.Problem;
            Show(
                StatusState.Missing,
                problem is null || problem.Reason.Length == 0 ? "Not downloaded" : $"Not downloaded: {problem.Reason}",
                "Missing",
                problem is null ? null : What(source, problem));
        }
        else if (status.Problem is { } problem)
        {
            var kept = $"the {TimeZoneInfo.ConvertTime(copy.DownloadedAt, timeProvider.LocalTimeZone).ToString("MMM d", CultureInfo.InvariantCulture)} copy";
            var detail = $"{What(source, problem)} Using {kept}.";

            // Out of reach, the copy is only old; anything else is an update that failed.
            if (problem.Kind == GameDataProblemKind.Unreachable)
            {
                Show(StatusState.Warning, $"Outdated: {problem.Reason}", "Outdated", detail);
            }
            else
            {
                Show(StatusState.Error, $"Update failed: using {kept}", "Update failed", detail);
            }
        }
        else
        {
            var when = When(copy.CheckedAt, timeProvider);
            Copy = $"{copy.Version} · checked {when}";
            Show(StatusState.Ok, line: null, "Up to date", $"Checked {when}");
        }
    }

    private void Show(StatusState state, string? line, string title, string? detail)
    {
        State = state;
        Line = line;
        IsQuiet = state == StatusState.Busy;
        IsWarning = state == StatusState.Warning;
        IsError = state is StatusState.Error or StatusState.Missing;
        TooltipTitle = title;
        TooltipDetail = detail;
    }

    private static string What(GameDataSourceId source, GameDataProblem problem) => problem.Kind switch
    {
        GameDataProblemKind.Unreachable => $"{source.Host} couldn't be reached: {problem.Reason}.",
        GameDataProblemKind.FailedCheck => $"The new copy failed its check: {problem.Reason}.",
        GameDataProblemKind.NotSaved => "The new copy couldn't be saved.",
        GameDataProblemKind.Broke => "Something went wrong. Details are in the log.",
        _ => throw new InvalidOperationException($"Unhandled problem {problem.Kind}"),
    };

    private static string When(DateTimeOffset checkedAt, TimeProvider timeProvider)
    {
        DateTime Day(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, timeProvider.LocalTimeZone).Date;
        var days = (Day(timeProvider.GetUtcNow()) - Day(checkedAt)).Days;
        return days switch
        {
            <= 0 => "today",
            1 => "yesterday",
            _ => string.Create(CultureInfo.InvariantCulture, $"{days} days ago"),
        };
    }
}
