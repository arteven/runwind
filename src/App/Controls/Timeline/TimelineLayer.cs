using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Runwind.Core.Replay;
using Runwind.ViewModels.Replay;

namespace Runwind.App.Controls.Timeline;

/// <summary>
/// The timeline's static render layer: the rows, the axis ticks, the Pulls, the Lust windows, the deaths' lines, and the
/// Enemy rows' and party lanes' marks in the visible window, and nothing else. It draws only what is in view and
/// is redrawn only when the view, the model or the selection changes, never on a playhead tick: the
/// playhead is a separate visual.
/// </summary>
public sealed class TimelineLayer : Control
{
    private ReplayViewModel? _replay;

    // The icons are 56 px, drawn at a fraction of that.
    public TimelineLayer() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);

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
        new(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width, double.IsInfinity(availableSize.Height) ? Layout.Height : availableSize.Height);

    private TimelineLayout Layout => _replay?.Layout ?? TimelineLayout.Empty;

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

        DrawTrackedGround(context);
        DrawRowLines(context);
        DrawSpikeBands(context, viewport);
        DrawAxis(context, typeface, viewport);
        DrawSpikeChips(context, viewport);
        DrawPulls(context, typeface, viewport);
        DrawLustWindows(context, typeface, viewport);
        DrawDeathLines(context, viewport);
        DrawEnemies(context, typeface, viewport);
        DrawLanes(context, typeface, viewport);
        DrawTrackedRows(context, typeface, viewport);
    }

    private void DrawTrackedGround(DrawingContext context)
    {
        var top = 0.0;
        foreach (var row in Layout.Rows)
        {
            if (row.IsTracked())
            {
                context.FillRectangle(TimelinePalette.TrackedGround, new Rect(0, top, Bounds.Width, row.Height));
            }

            top += row.Height;
        }
    }

    private void DrawRowLines(DrawingContext context)
    {
        var rows = Layout.Rows;
        var top = 0.0;
        for (var index = 0; index < rows.Length; index++)
        {
            var height = rows[index].Height;

            // Within a Tracked lane the rows are told apart by a fainter line.
            var pen = index + 1 < rows.Length && rows[index + 1].IsUnderLane() ? TimelinePalette.SubRowPen : TimelinePalette.LinePen;
            context.DrawLine(pen, new Point(0, top + height - 0.5), new Point(Bounds.Width, top + height - 0.5));
            top += height;
        }
    }

    // A Spike is a faint red band across the rows under the axis, behind everything drawn on them.
    private void DrawSpikeBands(DrawingContext context, TimelineViewport viewport)
    {
        var top = Layout.TopOf(TimelineRow.Pulls);
        foreach (var spike in _replay!.Spikes.Visible(viewport.Start, viewport.End))
        {
            var left = Math.Round(viewport.XOf(spike.Start));
            var right = Math.Round(viewport.XOf(spike.End));
            context.FillRectangle(TimelinePalette.SpikeBand, new Rect(left, top, Math.Max(right - left, 2), Bounds.Height - top));
        }
    }

    // And a chip on the axis, which seeks to just before it.
    private void DrawSpikeChips(DrawingContext context, TimelineViewport viewport)
    {
        // A chip is never narrower than it can be pointed at, so one just past the left edge still reaches in.
        var margin = viewport.LengthOf(MarkSizes.Chip);
        foreach (var spike in _replay!.Spikes.Visible(viewport.Start - margin, viewport.End))
        {
            var left = Math.Round(viewport.XOf(spike.Start));
            TimelineMarks.DrawSpikeChip(context, left, Math.Round(viewport.XOf(spike.End)) - left);
        }
    }

    // Ticks are a hairline from the axis down through every row, with the time beside it. Zoomed in far enough,
    // the axis also has a short faint tick for each frame of 60 fps video.
    private void DrawAxis(DrawingContext context, Typeface typeface, TimelineViewport viewport)
    {
        var bottom = Layout.Of(TimelineRow.Axis).Height - 1;
        foreach (var frame in TimelineAxis.FrameTicks(viewport))
        {
            var x = Math.Round(viewport.XOf(frame)) + 0.5;
            context.DrawLine(TimelinePalette.FrameTickPen, new Point(x, bottom - 4), new Point(x, bottom));
        }

        foreach (var tick in TimelineAxis.Ticks(viewport))
        {
            var x = Math.Round(viewport.XOf(tick.Time)) + 0.5;
            context.DrawLine(TimelinePalette.TickPen, new Point(x, 0), new Point(x, Bounds.Height));

            var label = new FormattedText(tick.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, TimelinePalette.Muted);
            context.DrawText(label, new Point(x + 5, (Layout.Of(TimelineRow.Axis).Height - label.Height) / 2));
        }
    }

    private void DrawPulls(DrawingContext context, Typeface typeface, TimelineViewport viewport)
    {
        var top = Layout.TopOf(TimelineRow.Pulls);
        var height = Layout.Of(TimelineRow.Pulls).Height;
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
                var label = new FormattedText(PullStrip.DisplayName(pull), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, TimelinePalette.Ink);

                // A Lust window's tag is drawn over the strip, so the name keeps clear of it.
                var (from, to) = _replay.Lust.NameRoom(block.X + 6, block.Right - 6, label.Width, viewport);
                if (to - from > 12)
                {
                    label.MaxTextWidth = to - from;
                    label.MaxLineCount = 1;
                    label.Trimming = TextTrimming.CharacterEllipsis;
                    context.DrawText(label, new Point(from, block.Y + ((block.Height - label.Height) / 2)));
                }
            }
        }
    }

    // A Lust window is the party's: hatching across the rows under the axis, over the Pull strip and behind the marks,
    // with its tag on the strip. Where the tag goes is the ViewModel's to say, as it is what the pointer is over there.
    private void DrawLustWindows(DrawingContext context, Typeface typeface, TimelineViewport viewport)
    {
        var top = Layout.TopOf(TimelineRow.Pulls);
        var bold = new Typeface(typeface.FontFamily, FontStyle.Normal, FontWeight.SemiBold);
        foreach (var window in _replay!.Lust.Visible(viewport.Start, viewport.End))
        {
            var left = Math.Round(viewport.XOf(window.Start));
            var right = Math.Max(Math.Round(viewport.XOf(window.End)), left + 2);
            context.FillRectangle(TimelinePalette.LustHatching, new Rect(left, top, right - left, Bounds.Height - top));
            context.DrawLine(TimelinePalette.LustEdgePen, new Point(left + 0.5, top), new Point(left + 0.5, Bounds.Height));
            context.DrawLine(TimelinePalette.LustEdgePen, new Point(right - 0.5, top), new Point(right - 0.5, Bounds.Height));

            var label = new FormattedText(LustTimeline.TagOf(window), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, bold, 10, TimelinePalette.Lust);
            var tag = new Rect(Math.Round(LustTimeline.TagLeft(window, viewport)), top + 3, MarkSizes.LustTag, Math.Ceiling(label.Height) + 2);
            context.DrawRectangle(TimelinePalette.LustTagGround, null, tag, 3, 3);
            context.DrawText(label, new Point(tag.X + ((tag.Width - label.Width) / 2), tag.Y + ((tag.Height - label.Height) / 2)));
        }
    }

    // A death is the party's, not only the player's: a dashed line from under the axis to the bottom.
    private void DrawDeathLines(DrawingContext context, TimelineViewport viewport)
    {
        var top = Layout.TopOf(TimelineRow.Pulls);
        foreach (var time in _replay!.Party.DeathTimes(viewport.Start, viewport.End))
        {
            var x = Math.Round(viewport.XOf(time)) + 0.5;
            context.DrawLine(TimelinePalette.DeathLinePen, new Point(x, top), new Point(x, Bounds.Height));
        }
    }

    // Compact, every cast is on the Enemy row itself; expanded, those of the Pull in view are on a row per ability
    // below it, and the rest stay on it.
    private void DrawEnemies(DrawingContext context, Typeface typeface, TimelineViewport viewport)
    {
        var top = 0.0;
        foreach (var row in Layout.Rows)
        {
            if (row.Row is TimelineRow.Enemy or TimelineRow.EnemyAbility)
            {
                // The marks a little above the middle, so their cast bars fit under them.
                var icon = Sized(TimelineMarks.IconHeight);
                var marksTop = top + Math.Floor((row.Height - icon) / 2) - Sized(row.Row == TimelineRow.Enemy ? 2 : 1);
                var marks = _replay!.MarksOn(row, viewport);
                foreach (var bar in marks.Bars)
                {
                    TimelineMarks.DrawCastBar(context, Math.Round(viewport.XOf(bar.Start)), Math.Round(viewport.XOf(bar.End)), marksTop + icon + Sized(1), Sized(TimelineMarks.CastBarHeight), bar.IsFaint);
                }

                DrawItems(context, typeface, viewport, marks, marksTop, icon);

                // Expanded with no ability rows and nothing on the row itself, it would look broken blank.
                if (row.Row == TimelineRow.Enemy && marks.Items.IsEmpty && marks.Bars.IsEmpty && _replay.IsEnemyRowExpanded && _replay.Enemies.Abilities.IsEmpty)
                {
                    var none = new FormattedText("None in view", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, TimelinePalette.Muted);
                    context.DrawText(none, new Point(6, top + ((row.Height - none.Height) / 2)));
                }

                DrawHidden(context, typeface, marks, top, row.Height);
            }

            top += row.Height;
        }
    }

    // A size on the boards, as large as this window draws marks, on whole pixels.
    private double Sized(double pixels) => Math.Round(pixels * Layout.MarkScale);

    private Bitmap? ArtOf(PointMark mark) => IconBitmaps.Of(_replay!.IconOf(mark));

    // A row's point marks as the look has them, in a line `height` tall from `top`.
    private void DrawItems(DrawingContext context, Typeface typeface, TimelineViewport viewport, RowMarks marks, double top, double height)
    {
        foreach (var item in marks.Items)
        {
            var left = Math.Round(viewport.XOf(item.Start));
            var width = Math.Max(Math.Round(viewport.XOf(item.End) - viewport.XOf(item.Start)), 1);
            var line = new Rect(left, top, width, height);
            switch (item)
            {
                case RowItem.Single { Mark: { Subject: PlayerPress or ReceivedCooldown } mark }:
                    // A press is centred on the pixel of its moment, so that a narrow mark stays on whole pixels.
                    var centred = line.WithX(Math.Round(viewport.XOf(mark.Time)) - Math.Floor(width / 2));
                    if (marks.AsIcons)
                    {
                        TimelineMarks.DrawPressIcon(context, centred, ArtOf(mark), mark.Kind, mark.IsFaint);
                    }
                    else
                    {
                        TimelineMarks.DrawPress(context, TimelinePalette.Of(mark.Kind), centred, mark.IsFaint);
                    }

                    break;
                case RowItem.Single { Mark: var mark }:
                    TimelineMarks.DrawCast(context, line, marks.AsIcons, marks.AsIcons ? ArtOf(mark) : null, mark.IsFaint);
                    break;
                case RowItem.Group group:
                    TimelineMarks.DrawGroup(context, typeface, TimelinePalette.Of(group.Kind), line, group.Casts);
                    break;
                case RowItem.Column column:
                    var tall = Math.Max(3, Math.Round(height * column.Fill));
                    context.FillRectangle(TimelinePalette.Of(column.Kind), new Rect(left, top + Math.Floor((height - tall) / 2), width, tall));
                    break;
                default:
                    throw new InvalidOperationException($"Unhandled row item {item.GetType().Name}");
            }
        }
    }

    // What the Thin look left out, said at the row's right end over its marks.
    private void DrawHidden(DrawingContext context, Typeface typeface, RowMarks marks, double top, double height)
    {
        if (marks.Hidden == 0)
        {
            return;
        }

        var text = new FormattedText(string.Create(CultureInfo.InvariantCulture, $"+{marks.Hidden} hidden"), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 10, TimelinePalette.Muted);
        var ground = new Rect(Bounds.Width - text.Width - 8, top + 1, text.Width + 8, height - 2);
        context.FillRectangle(TimelinePalette.Surface, ground);
        context.DrawText(text, new Point(ground.X + 4, top + ((height - text.Height) / 2)));
    }

    private void DrawLanes(DrawingContext context, Typeface typeface, TimelineViewport viewport)
    {
        var top = 0.0;
        foreach (var row in Layout.Rows)
        {
            var laneTop = top;
            var middle = top + Math.Floor(row.Height / 2);
            top += row.Height;
            if (row.Row != TimelineRow.Lane)
            {
                continue;
            }

            // The cooldowns of a lane that isn't expanded, under the deaths and Near-deaths: icons over their effect bars.
            var marks = _replay!.MarksOn(row, viewport);
            foreach (var bar in marks.Bars)
            {
                var left = Math.Max(Math.Round(viewport.XOf(bar.Start)), 0);
                var right = Math.Min(Math.Round(viewport.XOf(bar.End)), Bounds.Width);
                TimelineMarks.DrawPressBar(context, left, right, laneTop + Sized(TimelineMarks.LaneCooldownBar), Sized(TimelineMarks.PressBarHeight), bar.Kind, bar.IsFaint);
            }

            DrawItems(
                context,
                typeface,
                viewport,
                marks with { Items = [.. marks.Items.Where(item => !IsPartyEvent(item))] },
                laneTop + Sized(TimelineMarks.LaneCooldownTop),
                Sized(MarkSizes.RowIcon));

            // Deaths and Near-deaths are each drawn whatever the look, centred on their moment.
            foreach (var item in marks.Items.Where(IsPartyEvent))
            {
                var mark = ((RowItem.Single)item).Mark;
                var happened = (PartyEvent)mark.Subject;

                var centre = new Point(Math.Round(viewport.XOf(mark.Time)) + 0.5, middle);
                if (mark.Kind == MarkKind.Death)
                {
                    TimelineMarks.DrawDeath(context, centre, Layout.MarkScale);
                }
                else
                {
                    TimelineMarks.DrawNearDeath(context, centre, Layout.MarkScale);
                }

                if (happened.Equals(_replay.Selected))
                {
                    TimelineMarks.DrawSelection(context, centre, Layout.MarkScale);
                }
            }
        }
    }

    // What a lane's own events are: its deaths and Near-deaths. Anything else on it is a cooldown.
    private static bool IsPartyEvent(RowItem item) => item is RowItem.Single { Mark.Subject: PartyEvent };

    // The rows under a Tracked lane: the presses, debuffs and mana in view, or the words for why there are none.
    private void DrawTrackedRows(DrawingContext context, Typeface typeface, TimelineViewport viewport)
    {
        var top = 0.0;
        foreach (var row in Layout.Rows)
        {
            if (row.IsUnderLane())
            {
                if (row.Note.Length > 0)
                {
                    DrawNote(context, typeface, row.Note, top, row.Height);
                }
                else if (row.Row == TimelineRow.Mana)
                {
                    DrawMana(context, viewport, row, top);
                }
                else if (row.Row == TimelineRow.DamageTaken)
                {
                    DrawDamage(context, typeface, viewport, row, top);
                }
                else
                {
                    var marks = _replay!.MarksOn(row, viewport);
                    var inset = Sized(TimelineMarks.RowMarkInset);
                    foreach (var bar in marks.Bars)
                    {
                        var left = Math.Max(Math.Round(viewport.XOf(bar.Start)), 0);
                        var right = Math.Min(Math.Round(viewport.XOf(bar.End)), Bounds.Width);
                        if (row.Row == TimelineRow.Debuffs)
                        {
                            TimelineMarks.DrawDebuff(context, typeface, bar.Name, left, right, top + inset, row.Height - (2 * inset));
                        }
                        else
                        {
                            // Under the marks, at the row's foot.
                            TimelineMarks.DrawPressBar(context, left, right, top + row.Height - inset, Sized(TimelineMarks.PressBarHeight), bar.Kind, bar.IsFaint);
                        }
                    }

                    DrawItems(context, typeface, viewport, marks, top + inset, row.Height - (2 * inset));
                    if (marks.Items.IsEmpty && marks.Bars.IsEmpty)
                    {
                        DrawNote(context, typeface, "None in view", top, row.Height);
                    }

                    DrawHidden(context, typeface, marks, top, row.Height);
                }
            }

            top += row.Height;
        }
    }

    // Muted words where marks would be, on the row's ground so no axis tick runs through them.
    private static void DrawNote(DrawingContext context, Typeface typeface, string note, double top, double height)
    {
        var text = new FormattedText(note, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, TimelinePalette.Note);
        context.FillRectangle(TimelinePalette.TrackedGround, new Rect(2, top + 1, text.Width + 8, height - 2));
        context.DrawText(text, new Point(6, top + ((height - text.Height) / 2)));
    }

    // Columns standing on the row's foot, the Run's tallest to its top.
    private void DrawDamage(DrawingContext context, Typeface typeface, TimelineViewport viewport, TimelineRowLayout row, double top)
    {
        var foot = top + row.Height - 1;
        var columns = _replay!.DamageColumns(row.Lane, viewport);
        foreach (var column in columns)
        {
            // Whole pixels, with a pixel of ground between columns where there is room for it.
            var left = Math.Round(viewport.XOf(column.Start));
            var width = Math.Max(Math.Round(viewport.XOf(column.End)) - left, 1);
            var tall = Math.Max(1, Math.Round((row.Height - 2) * column.Fill));
            context.FillRectangle(TimelinePalette.DamageTaken, new Rect(left, foot - tall, width > 2 ? width - 1 : width, tall));
        }

        if (columns.Count == 0)
        {
            DrawNote(context, typeface, "None in view", top, row.Height);
        }
    }

    // Full mana at the top of the row, none at the bottom, with a hairline at half.
    private void DrawMana(DrawingContext context, TimelineViewport viewport, TimelineRowLayout row, double top)
    {
        var (full, empty) = (top + 2, top + row.Height - 2);
        context.DrawLine(TimelinePalette.ManaMiddlePen, new Point(0, (full + empty) / 2), new Point(Bounds.Width, (full + empty) / 2));

        Point? last = null;
        foreach (var point in _replay!.Party.Mana(row.Lane, viewport.Start, viewport.End))
        {
            var at = new Point(viewport.XOf(point.Time), empty - (point.Fraction * (empty - full)));
            if (last is { } from)
            {
                context.DrawLine(TimelinePalette.ManaPen, from, at);
            }

            last = at;
        }
    }
}
