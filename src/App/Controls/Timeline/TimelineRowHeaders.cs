using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Runwind.Core.Time;
using Runwind.ViewModels.Replay;

namespace Runwind.App.Controls.Timeline;

/// <summary>
/// The row-header column of the timeline. It draws from <see cref="TimelineLayout"/>, the same row
/// list the plot draws from, so the labels and the rows can't drift apart. What a header can do is a
/// real button on it: the Enemy row's "Show all casts" and expand, and the whole header of a lane that expands. Every
/// header explains its row in a tooltip.
/// </summary>
public sealed class TimelineRowHeaders : Control
{
    private const double IconSize = 14;
    private const double ButtonSize = 20;
    private const double ButtonsRight = 6;
    private const double TrackedDot = 6;

    private readonly Button _showAll = HeaderButton("EnemyShowAll");
    private readonly Button _expand = HeaderButton("EnemyExpand");

    // One over each lane header, which tracks its player or no longer does, by the lane's place.
    private readonly Dictionary<int, Button> _lanes = [];
    private ReplayViewModel? _replay;
    private MarkTooltip? _shownTip;

    public TimelineRowHeaders()
    {
        foreach (var button in new[] { _showAll, _expand })
        {
            LogicalChildren.Add(button);
            VisualChildren.Add(button);
        }

        ContextRequested += OnContextRequested;
        UpdateButtons();
    }

    // An ability's name, under the Enemy row or as a tank's cooldown row, is its spell as much as its marks are.
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (_replay is null || !e.TryGetPosition(this, out var position) || Layout.RowAt(position.Y) is not { Ability.Length: > 0 } row)
        {
            return;
        }

        var spells = row.Row == TimelineRow.Cooldown ? _replay.SpellsOfCooldownRow(row.Lane, row.Ability) : _replay.SpellsOfAbility(row.Ability);
        if (spells.IsEmpty)
        {
            return;
        }

        ShowTip(null);
        SpellMenu.Show(this, _replay, spells);
        e.Handled = true;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _showAll.Measure(new Size(ButtonSize, ButtonSize));
        _expand.Measure(new Size(ButtonSize, ButtonSize));
        foreach (var button in _lanes.Values)
        {
            button.Measure(new Size(TimelineLayout.LabelWidth, TimelineLayout.LaneHeight));
        }

        return new(TimelineLayout.LabelWidth, Layout.Height);
    }

    // The Enemy row's buttons sit at the right end of its header, expand outermost; a lane's covers its header.
    protected override Size ArrangeOverride(Size finalSize)
    {
        var top = Layout.Rows.Any(row => row.Row == TimelineRow.Enemy)
            ? Layout.TopOf(TimelineRow.Enemy) + ((TimelineLayout.EnemyHeight - ButtonSize) / 2)
            : 0;
        var right = finalSize.Width - ButtonsRight;
        _expand.Arrange(new Rect(right - ButtonSize, top, ButtonSize, ButtonSize));
        _showAll.Arrange(new Rect(right - (2 * ButtonSize), top, ButtonSize, ButtonSize));
        foreach (var (lane, button) in _lanes)
        {
            button.Arrange(new Rect(0, Layout.TopOf(TimelineRow.Lane, lane), finalSize.Width - 1, TimelineLayout.LaneHeight - 1));
        }

        return finalSize;
    }

    private static Button HeaderButton(string name) => new()
    {
        Name = name,
        Classes = { "plain", "row-header" },
        Content = new PathIcon { Width = IconSize, Height = IconSize },
        Focusable = false,
    };

    // Each button's icon, tooltip and whether it is on, from the ViewModel.
    private void UpdateButtons()
    {
        var shows = _replay is not null && Layout.Rows.Any(row => row.Row == TimelineRow.Enemy);
        _showAll.IsVisible = shows;
        _expand.IsVisible = shows;
        _showAll.Command = _replay?.ToggleShowAllCastsCommand;
        _expand.Command = _replay?.ToggleEnemyRowCommand;

        var showsAll = _replay?.ShowAllCasts == true;
        var expanded = _replay?.IsEnemyRowExpanded == true;
        _showAll.Classes.Set("on", showsAll);
        SetIcon(_showAll, "Icon.Eye");
        SetIcon(_expand, expanded ? "Icon.ChevronDown" : "Icon.ChevronRight");
        ToolTip.SetTip(_showAll, "Show all casts");
        ToolTip.SetTip(_expand, expanded ? "One row" : "A row per ability");
        UpdateLaneButtons();
    }

    // Kept from one layout to the next: a button that is replaced under the pointer loses its tooltip and its press.
    private void UpdateLaneButtons()
    {
        var expandable = _replay is null
            ? []
            : Layout.Rows.Where(row => row.Row == TimelineRow.Lane && row.CanExpand).ToDictionary(row => row.Lane);
        foreach (var lane in _lanes.Keys.Except(expandable.Keys).ToList())
        {
            LogicalChildren.Remove(_lanes[lane]);
            VisualChildren.Remove(_lanes[lane]);
            _lanes.Remove(lane);
        }

        foreach (var (lane, row) in expandable)
        {
            if (!_lanes.TryGetValue(lane, out var button))
            {
                _lanes[lane] = button = new Button
                {
                    Name = "LaneToggle",
                    Classes = { "plain", "lane-header" },
                    Focusable = false,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch,
                    CommandParameter = lane,
                };
                LogicalChildren.Add(button);
                VisualChildren.Add(button);
            }

            button.Command = _replay!.ToggleTrackedCommand;
            AutomationProperties.SetName(button, row.Label);
            ToolTip.SetTip(button, row.Tip is { } tip ? TimelineTip.Panel(tip) : null);
        }
    }

    private static void SetIcon(Button button, string key)
    {
        if (button.Content is PathIcon icon)
        {
            icon[!PathIcon.DataProperty] = new DynamicResourceExtension(key);
        }
    }

    private TimelineLayout Layout => _replay?.Layout ?? TimelineLayout.Empty;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_replay is not null)
        {
            _replay.PropertyChanged -= OnReplayChanged;
        }

        _replay = DataContext as ReplayViewModel;
        if (_replay is not null)
        {
            _replay.PropertyChanged += OnReplayChanged;
        }

        UpdateButtons();
        InvalidateMeasure();
        InvalidateArrange();
        InvalidateVisual();
    }

    // The axis row's header says which stretch of the Run the plot shows.
    private void OnReplayChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ReplayViewModel.Layout):
            case nameof(ReplayViewModel.ShowAllCasts):
            case nameof(ReplayViewModel.IsEnemyRowExpanded):
                UpdateButtons();
                InvalidateMeasure();
                InvalidateArrange();
                InvalidateVisual();
                break;
            case nameof(ReplayViewModel.View):
                InvalidateVisual();
                break;
        }
    }

    // A header explains its row from anywhere on it, not only from a warning icon.
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        // Over a button the tooltip is the button's own.
        var position = e.GetPosition(this);
        var onButton = new[] { _showAll, _expand }.Concat(_lanes.Values).Any(button => button.IsVisible && button.Bounds.Contains(position));
        ShowTip(onButton ? null : Layout.RowAt(position.Y)?.Tip);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        ShowTip(null);
    }

    private void ShowTip(MarkTooltip? tip)
    {
        if (Equals(tip, _shownTip))
        {
            return;
        }

        _shownTip = tip;
        if (tip is null)
        {
            ToolTip.SetIsOpen(this, false);
            ToolTip.SetTip(this, null);
            return;
        }

        ToolTip.SetPlacement(this, PlacementMode.Pointer);
        ToolTip.SetTip(this, TimelineTip.Panel(tip));
        ToolTip.SetIsOpen(this, true);
    }

    public override void Render(DrawingContext context)
    {
        var typeface = new Typeface(TextElement.GetFontFamily(this));
        context.FillRectangle(TimelinePalette.Surface, new Rect(Bounds.Size));

        var rows = Layout.Rows;
        var top = 0.0;
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            if (row.IsTracked())
            {
                context.FillRectangle(TimelinePalette.TrackedGround, new Rect(0, top, Bounds.Width, row.Height));
            }

            switch (row.Row)
            {
                case TimelineRow.Axis when _replay is not null:
                    DrawViewRange(context, typeface, top, row.Height, _replay);
                    break;
                case TimelineRow.Lane:
                    DrawPlayer(context, typeface, top, row);
                    break;
                case TimelineRow.Enemy:
                    DrawEnemyHeader(context, typeface, top, row);
                    break;
                case TimelineRow.EnemyAbility:
                    DrawIndented(context, typeface, top, row);
                    break;
                case var _ when row.IsUnderLane():
                    DrawIndented(context, typeface, top, row);
                    break;
                default:
                    if (row.Label.Length > 0)
                    {
                        var text = new FormattedText(row.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 12, TimelinePalette.Ink);
                        context.DrawText(text, new Point(10, top + ((row.Height - text.Height) / 2)));
                    }

                    break;
            }

            // A Tracked lane and its rows read as one block: no line inside it.
            if (index + 1 >= rows.Length || !rows[index + 1].IsUnderLane())
            {
                context.DrawLine(TimelinePalette.LinePen, new Point(0, top + row.Height - 0.5), new Point(Bounds.Width, top + row.Height - 0.5));
            }

            top += row.Height;
        }

        // The edge between the headers and the plot.
        context.DrawLine(TimelinePalette.LinePen, new Point(Bounds.Width - 0.5, 0), new Point(Bounds.Width - 0.5, Bounds.Height));
    }

    // A lane's header: a bar in the class colour, then the name and the role. The colour is never the text's.
    private void DrawPlayer(DrawingContext context, Typeface typeface, double top, TimelineRowLayout row)
    {
        var bar = (IBrush)ClassColors.Brush.Convert(row.ClassSlug, typeof(IBrush), null, CultureInfo.InvariantCulture);
        context.DrawRectangle(bar, null, new Rect(10, top + ((row.Height - 14) / 2), 3, 14), 1.5, 1.5);

        var role = new FormattedText(row.Sublabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, TimelinePalette.Muted);
        var name = new FormattedText(row.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, FontWeight.SemiBold), 12, TimelinePalette.Ink)
        {
            MaxTextWidth = Bounds.Width - 20 - 7 - role.Width - 10 - (row.Warning is null ? 0 : IconSize + 6) - (row.IsExpanded ? TrackedDot + 6 : 0),
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        context.DrawText(name, new Point(20, top + ((row.Height - name.Height) / 2)));
        context.DrawText(role, new Point(20 + name.Width + 7, top + ((row.Height - role.Height) / 2)));

        var right = Bounds.Width - 10;
        if (row.Warning is not null)
        {
            DrawWarning(context, new Point(right - IconSize, top + ((row.Height - IconSize) / 2)));
            right -= IconSize + 6;
        }

        // The teal dot of a Tracked player whose rows are open.
        if (row.IsExpanded)
        {
            context.DrawEllipse(TimelinePalette.Accent, null, new Point(right - (TrackedDot / 2), top + (row.Height / 2)), TrackedDot / 2, TrackedDot / 2);
        }
    }

    // "Enemy abilities" over the muted words for which casts it shows, clear of the two buttons.
    private void DrawEnemyHeader(DrawingContext context, Typeface typeface, double top, TimelineRowLayout row)
    {
        var name = new FormattedText(row.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, FontWeight.Medium), 12, TimelinePalette.Ink);
        var shows = new FormattedText(row.Sublabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, TimelinePalette.Muted);
        var textTop = top + ((row.Height - name.Height - shows.Height) / 2);
        context.DrawText(name, new Point(10, textTop));
        context.DrawText(shows, new Point(10, textTop + name.Height));

        if (row.Warning is not null)
        {
            DrawWarning(context, new Point(Bounds.Width - ButtonsRight - (2 * ButtonSize) - IconSize - 1, top + ((row.Height - IconSize) / 2)));
        }
    }

    // A row under another, an ability's under the Enemy row or one of a Tracked player's: its name, indented and muted,
    // and at the right what else it says of it, as a cooldown's length and uptime.
    private void DrawIndented(DrawingContext context, Typeface typeface, double top, TimelineRowLayout row)
    {
        var words = new FormattedText(row.Sublabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 10, TimelinePalette.Note);
        if (row.Sublabel.Length > 0)
        {
            context.DrawText(words, new Point(Bounds.Width - 8 - words.Width, top + ((row.Height - words.Height) / 2)));
        }

        var name = new FormattedText(row.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, TimelinePalette.Muted)
        {
            MaxTextWidth = Bounds.Width - 20 - 10 - (row.Sublabel.Length > 0 ? words.Width + 4 : 0),
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        context.DrawText(name, new Point(20, top + ((row.Height - name.Height) / 2)));
    }

    // The amber "!" in a circle: something is wrong with this row, and its tooltip says what.
    private void DrawWarning(DrawingContext context, Point corner)
    {
        if (!this.TryFindResource("Icon.ErrorCircle", out var resource) || resource is not Geometry icon)
        {
            throw new InvalidOperationException("The warning icon is missing from the app's resources");
        }

        var scale = IconSize / icon.Bounds.Width;
        using var placed = context.PushTransform(
            Matrix.CreateTranslation(-icon.Bounds.X, -icon.Bounds.Y) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(corner.X, corner.Y));
        context.DrawGeometry(TimelinePalette.Warning, null, icon);
    }

    // "9:00 – 12:00" with how much that is, in teal, at the right. A narrow view's times carry tenths, as the axis's do.
    private void DrawViewRange(DrawingContext context, Typeface typeface, double top, double height, ReplayViewModel replay)
    {
        Func<LogTime, string> written = TimelineAxis.ShowsTenths(replay.ViewSpan) ? ReplayTime.Clock : ReplayTime.Axis;
        var range = new FormattedText($"{written(replay.View.Start)} \u2013 {written(replay.View.End)}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, TimelinePalette.Muted);
        context.DrawText(range, new Point(10, top + ((height - range.Height) / 2)));

        var span = new FormattedText(ReplayTime.Length(replay.ViewSpan), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, FontWeight.SemiBold), 11, TimelinePalette.Accent);
        context.DrawText(span, new Point(Bounds.Width - 10 - span.Width, top + ((height - span.Height) / 2)));
    }
}
