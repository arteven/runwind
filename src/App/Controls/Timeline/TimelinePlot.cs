using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Runwind.Core.Time;
using Runwind.ViewModels.Replay;

namespace Runwind.App.Controls.Timeline;

/// <summary>
/// The plot of the timeline: the static <see cref="TimelineLayer"/> with the <see cref="PlayheadVisual"/>
/// over it, and the pointer. A click (under 4 px of movement) seeks, selecting the mark under it, a drag pans and the wheel
/// zooms or pans; the one tooltip follows the mark under the pointer, and a right-click on it offers to hide its spell. What a pixel means and what a mark says come from the
/// ViewModels' pure queries; this class only turns pointer events into calls on them.
/// </summary>
public sealed class TimelinePlot : Panel
{
    private readonly TimelineLayer _layer = new();
    private readonly PlayheadVisual _playhead = new() { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, IsHitTestVisible = false };
    private readonly TranslateTransform _playheadTransform = new();
    private readonly TimelineGesture _gesture = new();

    // The time under the pointer as it was pressed: a drag keeps it there.
    private LogTime _grabbed;
    private ReplayViewModel? _replay;
    private MarkTooltip? _shownTip;
    private static readonly Cursor ChipCursor = new(StandardCursorType.Hand);

    public TimelinePlot()
    {
        ClipToBounds = true;
        Background = Brushes.Transparent;
        _playhead.RenderTransform = _playheadTransform;
        Children.Add(_layer);
        Children.Add(_playhead);
        ContextRequested += OnContextRequested;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_replay is not null)
        {
            _replay.PropertyChanged -= OnReplayChanged;
        }

        _replay = DataContext as ReplayViewModel;
        _layer.Replay = _replay;
        if (_replay is not null)
        {
            _replay.PropertyChanged += OnReplayChanged;
        }

        UpdatePlayhead();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var size = base.ArrangeOverride(finalSize);

        // The layer has its width now, so the view maps to pixels.
        _layer.InvalidateVisual();
        UpdatePlayhead();
        return size;
    }

    // What changed decides what is redrawn: the layer for the view and the model, the playhead's
    // transform and tag for the position. A tick changes only the second.
    private void OnReplayChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ReplayViewModel.View):
                _layer.InvalidateVisual();
                UpdatePlayhead();
                break;
            case nameof(ReplayViewModel.Model):
            case nameof(ReplayViewModel.Pulls):
            case nameof(ReplayViewModel.Party):
            case nameof(ReplayViewModel.Spikes):
            case nameof(ReplayViewModel.Lust):
            case nameof(ReplayViewModel.Enemies):
            case nameof(ReplayViewModel.IsEnemyRowExpanded):
            case nameof(ReplayViewModel.Layout):
                // The rows' height is the layer's, so the scrolling around the timeline hears of it.
                _layer.InvalidateMeasure();
                _layer.InvalidateVisual();
                UpdatePlayhead();
                break;
            case nameof(ReplayViewModel.ZoomedOut):
            case nameof(ReplayViewModel.IconsUpTo):
            case nameof(ReplayViewModel.Selected):

            // An icon took a glyph's place: the marks are drawn again, nothing is laid out or built.
            case nameof(ReplayViewModel.IconsArrived):
                _layer.InvalidateVisual();
                break;
            case nameof(ReplayViewModel.Position):
            case nameof(ReplayViewModel.IsResyncing):
                UpdatePlayhead();
                break;
        }
    }

    private void UpdatePlayhead()
    {
        if (_replay is not { ShowsTimeline: true })
        {
            _playhead.IsVisible = false;
            return;
        }

        var viewport = _layer.Viewport;
        var x = viewport.XOf(_replay.Position);
        _playhead.IsVisible = true;
        _playhead.TimeText = _replay.PositionText;
        _playhead.IsUnlinked = _replay.IsResyncing;
        _playheadTransform.X = x - (PlayheadVisual.VisualWidth / 2);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_replay is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var x = e.GetPosition(this).X;
        _gesture.Press(x);
        _grabbed = _layer.Viewport.TimeAt(x);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_replay is null)
        {
            return;
        }

        var position = e.GetPosition(this);
        _gesture.Move(position.X);
        if (_gesture.IsDragging)
        {
            // Dragging the plot right brings earlier time into view. Measured from the grabbed time, not move by
            // move: zoomed in, a move is a few milliseconds, and their roundings would add up.
            _replay.Pan(_grabbed - _layer.Viewport.TimeAt(position.X));
            ShowTip(null);
            return;
        }

        var tip = MarkAt(position);
        ShowTip(tip);

        // A tip over the axis is a Spike's chip, which is a button.
        Cursor = tip is not null && position.Y < TimelineMarks.ChipBand ? ChipCursor : null;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_replay is null)
        {
            return;
        }

        // The gesture ends before the capture is let go: losing the capture cancels a press.
        var wasClick = _gesture.Release();
        e.Pointer.Capture(null);
        if (wasClick)
        {
            var position = e.GetPosition(this);
            var row = _replay.Layout.RowAt(position.Y);
            var viewport = _layer.Viewport;
            if (OnChipBand(row, position) && _replay.ClickSpikeChip(viewport.TimeAt(position.X), viewport.LengthOf(MarkSizes.Chip)))
            {
                return;
            }

            // Only a lane's marks can be selected, so the slack is theirs.
            _replay.Click(viewport.TimeAt(position.X), row?.Row, row?.Lane ?? 0, viewport.LengthOf(_replay.Layout.Reach));
        }
    }

    // The wheel over the plot is the timeline's, also when rows that don't fit would scroll with it.
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_replay is not { ShowsTimeline: true })
        {
            return;
        }

        var at = _layer.Viewport.TimeAt(e.GetPosition(this).X);
        _replay.Wheel(at, e.Delta.X, e.Delta.Y, e.KeyModifiers.HasFlag(KeyModifiers.Shift), e.KeyModifiers.HasFlag(KeyModifiers.Control));

        // What was under the pointer has moved.
        ShowTip(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _gesture.Cancel();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        ShowTip(null);
        Cursor = null;
    }

    // A right-click on a spell offers to hide it. The keyboard's menu key names no place, so it opens nothing.
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (_replay is null || _gesture.IsDragging || !e.TryGetPosition(this, out var position) || _replay.Layout.RowAt(position.Y) is not { } row)
        {
            return;
        }

        var viewport = _layer.Viewport;
        var spells = _replay.SpellsAt(row.Row, viewport, viewport.TimeAt(position.X), row.Lane, row.Ability);
        if (spells.IsEmpty)
        {
            return;
        }

        ShowTip(null);
        SpellMenu.Show(this, _replay, spells);
        e.Handled = true;
    }

    // Only the top of the axis row is Spike chips. Under it the axis is an ordinary place to seek.
    private static bool OnChipBand(TimelineRowLayout? row, Point position) => row?.Row == TimelineRow.Axis && position.Y < TimelineMarks.ChipBand;

    private MarkTooltip? MarkAt(Point position)
    {
        if (_replay is null || _replay.Layout.RowAt(position.Y) is not { } row || (row.Row == TimelineRow.Axis && !OnChipBand(row, position)))
        {
            return null;
        }

        var viewport = _layer.Viewport;
        return _replay.HitTest(row.Row, viewport, viewport.TimeAt(position.X), row.Lane, row.Ability);
    }

    // One tooltip for the whole plot: its words change with the mark, and it closes when there is none.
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
}
