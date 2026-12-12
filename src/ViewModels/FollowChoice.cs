using Runwind.Core.Settings;

namespace Runwind.ViewModels;

/// <summary>
/// One follow mode as the View settings menu and Settings → Timeline ("Follow playhead") write it.
/// </summary>
/// <param name="Tip">What the mode does, in one line.</param>
public sealed record FollowChoice(FollowMode Mode, string Label, string Tip)
{
    public static IReadOnlyList<FollowChoice> All { get; } =
    [
        new(FollowMode.Page, "Page", "The view jumps a window when the playhead nears its edge"),
        new(FollowMode.Scroll, "Scroll", "The playhead stays put and the timeline scrolls under it"),
        new(FollowMode.EdgeScroll, "Edge scroll", "The view scrolls once the playhead nears the right edge"),
        new(FollowMode.StayPut, "Stay put", "The view never moves on its own"),
    ];

    public static FollowChoice Of(FollowMode mode) => All.Single(choice => choice.Mode == mode);

    public override string ToString() => Label;
}
