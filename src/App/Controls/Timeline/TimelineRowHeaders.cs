using System.ComponentModel;
using System.Globalization;
using Avalonia;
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
/// real button on it: the Enemy row's "Show all casts" and expand.
/// </summary>
public sealed class TimelineRowHeaders : Control
{
    private const double IconSize = 14;
    private const double ButtonSize = 20;
    private const double ButtonsRight = 6;

    private readonly Button _showAll = HeaderButton("EnemyShowAll");
    private readonly Button _expand = HeaderButton("EnemyExpand");
    private ReplayViewModel? _replay;
    private MarkTooltip? _shownTip;

    public TimelineRowHeaders()
    {
        foreach (var button in new[] { _showAll, _expand })
        {
            LogicalChildren.Add(button);
            VisualChildren.Add(button);
        }

        UpdateButtons();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _showAll.Measure(new Size(ButtonSize, ButtonSize));
        _expand.Measure(new Size(ButtonSize, ButtonSize));
        return new(TimelineLayout.LabelWidth, Layout.Height);
    }

    // The buttons sit at the right end of the Enemy row's header, expand outermost.
    protected override Size ArrangeOverride(Size finalSize)
    {
        var top = Layout.Rows.Any(row => row.Row == TimelineRow.Enemy)
            ? Layout.TopOf(TimelineRow.Enemy) + ((TimelineLayout.EnemyHeight - ButtonSize) / 2)
            : 0;
        var right = finalSize.Width - ButtonsRight;
        _expand.Arrange(new Rect(right - ButtonSize, top, ButtonSize, ButtonSize));
        _showAll.Arrange(new Rect(right - (2 * ButtonSize), top, ButtonSize, ButtonSize));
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

    // A lane with a warning explains it from anywhere on its header, not only from the icon.
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        // Over a button the tooltip is the button's own.
        var position = e.GetPosition(this);
        var onButton = new[] { _showAll, _expand }.Any(button => button.IsVisible && button.Bounds.Contains(position));
        ShowTip(onButton ? null : Layout.RowAt(position.Y)?.Warning);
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

        var top = 0.0;
        foreach (var row in Layout.Rows)
        {
            if (row.Row == TimelineRow.Axis && _replay is not null)
            {
                DrawViewRange(context, typeface, top, row.Height, _replay);
            }

            if (row.Row == TimelineRow.Lane)
            {
                DrawPlayer(context, typeface, top, row);
            }
            else if (row.Row == TimelineRow.Enemy)
            {
                DrawEnemyHeader(context, typeface, top, row);
            }
            else if (row.Row == TimelineRow.EnemyAbility)
            {
                DrawAbility(context, typeface, top, row);
            }
            else if (row.Label.Length > 0)
            {
                var text = new FormattedText(row.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 12, TimelinePalette.Ink);
                context.DrawText(text, new Point(10, top + ((row.Height - text.Height) / 2)));
            }

            context.DrawLine(TimelinePalette.LinePen, new Point(0, top + row.Height - 0.5), new Point(Bounds.Width, top + row.Height - 0.5));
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
            MaxTextWidth = Bounds.Width - 20 - 7 - role.Width - 10 - (row.Warning is null ? 0 : IconSize + 6),
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        context.DrawText(name, new Point(20, top + ((row.Height - name.Height) / 2)));
        context.DrawText(role, new Point(20 + name.Width + 7, top + ((row.Height - role.Height) / 2)));

        if (row.Warning is not null)
        {
            DrawWarning(context, new Point(Bounds.Width - 10 - IconSize, top + ((row.Height - IconSize) / 2)));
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

    // An ability's row under the expanded Enemy row: its name, indented and muted.
    private void DrawAbility(DrawingContext context, Typeface typeface, double top, TimelineRowLayout row)
    {
        var name = new FormattedText(row.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 11, TimelinePalette.Muted)
        {
            MaxTextWidth = Bounds.Width - 20 - 10,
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
