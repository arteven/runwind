using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Runwind.Core.Replay;
using Runwind.ViewModels.Replay;

namespace Runwind.App.Controls.Timeline;

/// <summary>
/// The timeline's static render layer: the rows, the axis ticks and the Pulls in the visible window,
/// and nothing else. It draws only what is in view and is redrawn only when the view or the model
/// changes, never on a playhead tick: the playhead is a separate visual.
/// </summary>
public sealed class TimelineLayer : Control
{
    private ReplayViewModel? _replay;

    public ReplayViewModel? Replay
    {
        get => _replay;
        set
        {
            _replay = value;
            InvalidateVisual();
        }
    }

    /// <summary>The window the layer shows, at its current width.</summary>
    public TimelineViewport Viewport => _replay is null ? default : new TimelineViewport(_replay.ViewStart, _replay.ViewSpan, Bounds.Width);

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, double.IsInfinity(availableSize.Height) ? TimelineLayout.Rows.Sum(row => row.Height) : availableSize.Height);

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(TimelinePalette.Surface, new Rect(Bounds.Size));
        if (_replay is not { ShowsTimeline: true })
        {
            return;
        }

        using var clip = context.PushClip(new Rect(Bounds.Size));
        var typeface = new Typeface(TextElement.GetFontFamily(this));
        var viewport = Viewport;

        DrawRowLines(context);
        DrawAxis(context, typeface, viewport);
        DrawPulls(context, typeface, viewport);
    }

    private void DrawRowLines(DrawingContext context)
    {
        var top = 0.0;
        foreach (var row in TimelineLayout.Rows)
        {
            context.DrawLine(TimelinePalette.LinePen, new Point(0, top + row.Height - 0.5), new Point(Bounds.Width, top + row.Height - 0.5));
            top += row.Height;
        }
    }

    // Ticks are a hairline from the axis down through every row, with the time beside it.
    private void DrawAxis(DrawingContext context, Typeface typeface, TimelineViewport viewport)
    {
        foreach (var tick in TimelineAxis.Ticks(viewport))
        {
            var x = Math.Round(viewport.XOf(tick.Time)) + 0.5;
            context.DrawLine(TimelinePalette.TickPen, new Point(x, 0), new Point(x, Bounds.Height));

            var label = new FormattedText(tick.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, TimelinePalette.Muted);
            context.DrawText(label, new Point(x + 5, (TimelineLayout.Of(TimelineRow.Axis).Height - label.Height) / 2));
        }
    }

    private void DrawPulls(DrawingContext context, Typeface typeface, TimelineViewport viewport)
    {
        var top = TimelineLayout.TopOf(TimelineRow.Pulls);
        var height = TimelineLayout.Of(TimelineRow.Pulls).Height;
        foreach (var pull in _replay!.Pulls.Visible(viewport.Start, viewport.End))
        {
            var left = Math.Max(viewport.XOf(pull.Start), 0);
            var right = Math.Min(viewport.XOf(pull.End), Bounds.Width);
            if (right - left < 1)
            {
                right = left + 1;
            }

            var block = new Rect(left, top + 3, right - left, height - 6);
            var boss = pull.Kind == PullKind.Boss;
            context.DrawRectangle(boss ? TimelinePalette.BossFill : TimelinePalette.TrashFill, null, block, 2, 2);
            context.FillRectangle(boss ? TimelinePalette.BossEdge : TimelinePalette.TrashEdge, new Rect(block.X, block.Y, Math.Min(2, block.Width), block.Height));

            if (block.Width > 24)
            {
                var label = new FormattedText(PullStrip.DisplayName(pull), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, TimelinePalette.Ink)
                {
                    MaxTextWidth = block.Width - 12,
                    MaxLineCount = 1,
                    Trimming = TextTrimming.CharacterEllipsis,
                };
                context.DrawText(label, new Point(block.X + 6, block.Y + ((block.Height - label.Height) / 2)));
            }
        }
    }
}
