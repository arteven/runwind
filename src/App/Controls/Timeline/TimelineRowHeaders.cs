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
    private const double RowButtonSize = 16;
    private const double RowIconSize = 12;
    private const double TrackedDot = 6;

    private readonly Button _showAll = HeaderButton("EnemyShowAll");
    private readonly Button _expand = HeaderButton("EnemyExpand");

    // One over each lane header, which tracks its player or no longer does, by the lane's place.
    private readonly Dictionary<int, Button> _lanes = [];

    // The row chooser at the right of each Tracked lane's header, and the Casts filter on each Casts row's, by the lane's place.
    private readonly Dictionary<int, Button> _choosers = [];
    private readonly Dictionary<int, Button> _castFilters = [];

    // The ⊘ shared by the rows: it is on the one the pointer is over.
    private readonly Button _hide = RowButton("HideRow", "Icon.Prohibited");

    private ReplayViewModel? _replay;
    private MarkTooltip? _shownTip;

    // Where the pointer is on the header, and the row under it; null when it isn't on the header.
    private double? _pointerY;
    private TimelineRowLayout? _hovered;

    // The row whose popover is open: it stays the hovered one, and no row explains itself, until the popover closes.
    private (TimelineRow Row, int Lane)? _held;

    public TimelineRowHeaders()
    {
        foreach (var button in new[] { _showAll, _expand, _hide })
        {
            LogicalChildren.Add(button);
            VisualChildren.Add(button);
        }

        _hide.IsVisible = false;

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

        foreach (var button in _choosers.Values)
        {
            button.Measure(new Size(ButtonSize, ButtonSize));
        }

        foreach (var button in _castFilters.Values.Append(_hide))
        {
            button.Measure(new Size(RowButtonSize, RowButtonSize));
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

        foreach (var (lane, button) in _choosers)
        {
            var row = Layout.Of(TimelineRow.Lane, lane);
            button.Arrange(new Rect(ChooserLeft(row, finalSize.Width), Layout.TopOf(TimelineRow.Lane, lane) + ((TimelineLayout.LaneHeight - ButtonSize) / 2), ButtonSize, ButtonSize));
        }

        // A sub-row's buttons sit at its right end, the ⊘ outermost.
        foreach (var (lane, button) in _castFilters)
        {
            var row = Layout.Of(TimelineRow.Casts, lane);
            button.Arrange(RowButtonAt(row, finalSize.Width, fromRight: Equals(row, _hovered) ? 1 : 0));
        }

        if (_hovered is { Key: not null } hovered)
        {
            _hide.Arrange(RowButtonAt(hovered, finalSize.Width, fromRight: 0));
        }

        return finalSize;
    }

    private Rect RowButtonAt(TimelineRowLayout row, double width, int fromRight) =>
        new(width - ButtonsRight - ((fromRight + 1) * RowButtonSize), TopOf(row) + ((row.Height - RowButtonSize) / 2), RowButtonSize, RowButtonSize);

    // The left edge of a lane header's row chooser: left of the warning and of the teal dot.
    private static double ChooserLeft(TimelineRowLayout row, double width)
    {
        var right = width - 10 - (row.Warning is null ? 0 : IconSize + 6) - (row.IsExpanded ? TrackedDot + 6 : 0);
        return right - ButtonSize;
    }

    // Where a row starts, counted from its own place in the layout, so that a cooldown row is told from the others.
    private double TopOf(TimelineRowLayout row)
    {
        var top = 0.0;
        foreach (var layout in Layout.Rows)
        {
            if (ReferenceEquals(layout, row))
            {
                break;
            }

            top += layout.Height;
        }

        return top;
    }

    // A small muted icon on a sub-row's header, one that fits its height.
    private static Button RowButton(string name, string icon)
    {
        var button = HeaderButton(name);
        button.Padding = new Thickness(2);
        button.Width = button.Height = RowButtonSize;
        button.ZIndex = 1;
        button.Content = new PathIcon { Width = RowIconSize, Height = RowIconSize };
        SetIcon(button, icon);
        return button;
    }

    // Whether the ⊘ is on a row now: while the pointer is over it.
    private bool ShowsHide(TimelineRowLayout row) => row.Key is not null && Equals(row, _hovered);

    // The Casts filter stays, muted, while the categories are not the defaults.
    private bool ShowsFilter(TimelineRowLayout row) => row.HasCastFilter && (row.IsCastsFiltered || Equals(row, _hovered));

    // How much of a sub-row's right end its buttons take.
    private double ButtonsWidth(TimelineRowLayout row) =>
        ((ShowsHide(row) ? 1 : 0) + (ShowsFilter(row) ? 1 : 0)) * RowButtonSize;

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
        UpdateRowButtons();
    }

    // The row the pointer is over, or the one an open popover holds, found again in a layout that may have changed under it.
    private void UpdateRowButtons()
    {
        _hovered = _replay is null ? null
            : _held is { } held ? Layout.Rows.FirstOrDefault(row => row.Row == held.Row && row.Lane == held.Lane)
            : _pointerY is { } y ? Layout.RowAt(y)
            : null;

        _hide.Command = _replay?.HideRowCommand;
        _hide.CommandParameter = _hovered;
        _hide.IsVisible = _hovered is { Key: not null };
        ToolTip.SetTip(_hide, _hovered?.HideHint);

        UpdateKeyed(_choosers, Layout.Rows.Where(row => row.Row == TimelineRow.Lane && row.HasRowChooser), "RowChooser", "Icon.RowChooser", "RowChooserMenu", lane => _replay!.RowMenuOf(lane), row => row.ChooserHint, ButtonSize);
        UpdateKeyed(_castFilters, Layout.Rows.Where(row => row.HasCastFilter), "CastFilter", "Icon.Filter", "CastFilterMenu", lane => _replay!.CastMenuOf(lane), row => row.FilterHint, RowButtonSize);
        foreach (var (lane, button) in _castFilters)
        {
            var row = Layout.Of(TimelineRow.Casts, lane);
            button.IsVisible = ShowsFilter(row);

            // Visible only because the categories are not the defaults: dimmer than when the pointer is on the row.
            button.Classes.Set("dim", !Equals(row, _hovered));
        }
    }

    // A button for each of these rows, by its lane, kept from one layout to the next.
    private void UpdateKeyed(
        Dictionary<int, Button> buttons,
        IEnumerable<TimelineRowLayout> rows,
        string name,
        string icon,
        string menuName,
        Func<int, LaneMenu> menuOf,
        Func<TimelineRowLayout, string> hint,
        double size)
    {
        var wanted = rows.ToDictionary(row => row.Lane);
        foreach (var lane in buttons.Keys.Except(wanted.Keys).ToList())
        {
            LogicalChildren.Remove(buttons[lane]);
            VisualChildren.Remove(buttons[lane]);
            buttons.Remove(lane);
        }

        foreach (var (lane, row) in wanted)
        {
            if (!buttons.TryGetValue(lane, out var button))
            {
                buttons[lane] = button = size == ButtonSize ? NewChooser(name, icon) : RowButton(name, icon);
                var kind = row.Row;
                button.Click += (_, _) => OpenMenu(button, (kind, lane), menuOf(lane), menuName);
                LogicalChildren.Add(button);
                VisualChildren.Add(button);
            }

            ToolTip.SetTip(button, hint(row));
            AutomationProperties.SetName(button, hint(row));
        }
    }

    // The popover covers or sits beside its button, which must not move or vanish as the pointer goes into it.
    private void OpenMenu(Button button, (TimelineRow Row, int Lane) row, LaneMenu menu, string name)
    {
        _held = row;
        ShowTip(null);
        Hover(_pointerY);
        LaneMenuPopover.Show(button, menu, name).Closed += (_, _) =>
        {
            _held = null;
            Hover(_pointerY);
        };
    }

    private static Button NewChooser(string name, string icon)
    {
        var button = HeaderButton(name);
        button.ZIndex = 1;
        SetIcon(button, icon);
        return button;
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
        var onButton = new[] { _showAll, _expand, _hide }.Concat(_lanes.Values).Concat(_choosers.Values).Concat(_castFilters.Values)
            .Any(button => button.IsVisible && button.Bounds.Contains(position));
        ShowTip(onButton || _held is not null ? null : Layout.RowAt(position.Y)?.Tip);
        Hover(position.Y);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        ShowTip(null);
        Hover(null);
    }

    // The ⊘ and the Casts filter are on the row under the pointer, and off every other.
    private void Hover(double? y)
    {
        var before = _hovered;
        _pointerY = y;
        UpdateRowButtons();
        if (!Equals(before, _hovered))
        {
            InvalidateArrange();
            InvalidateVisual();
        }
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
            MaxTextWidth = Bounds.Width - 20 - 7 - role.Width - 10 - (row.Warning is null ? 0 : IconSize + 6) - (row.IsExpanded ? TrackedDot + 6 : 0) - (row.HasRowChooser ? ButtonSize + 4 : 0),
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
        var buttons = ButtonsWidth(row);
        var words = new FormattedText(row.Sublabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 10, TimelinePalette.Note);
        if (row.Sublabel.Length > 0)
        {
            context.DrawText(words, new Point(Bounds.Width - 8 - buttons - words.Width, top + ((row.Height - words.Height) / 2)));
        }

        var name = new FormattedText(row.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, TimelinePalette.Muted)
        {
            MaxTextWidth = Bounds.Width - 20 - 10 - buttons - (row.Sublabel.Length > 0 ? words.Width + 4 : 0),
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
