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
/// over it, and the pointer. A click (under 4 px of movement) seeks and a drag pans; the one tooltip
/// follows the mark under the pointer. What a pixel means and what a mark says come from the
/// ViewModels' pure queries; this class only turns pointer events into calls on them.
/// </summary>
public sealed class TimelinePlot : Panel
{
    private readonly TimelineLayer _layer = new();
    private readonly PlayheadVisual _playhead = new() { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, IsHitTestVisible = false };
    private readonly TranslateTransform _playheadTransform = new();
    private readonly TimelineGesture _gesture = new();
    private ReplayViewModel? _replay;
    private MarkTooltip? _shownTip;

    public TimelinePlot()
    {
        ClipToBounds = true;
        Background = Brushes.Transparent;
        _playhead.RenderTransform = _playheadTransform;
        Children.Add(_layer);
        Children.Add(_playhead);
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
            case nameof(ReplayViewModel.ViewStart):
                _layer.InvalidateVisual();
                UpdatePlayhead();
                break;
            case nameof(ReplayViewModel.Model):
            case nameof(ReplayViewModel.Pulls):
                _layer.InvalidateVisual();
                UpdatePlayhead();
                break;
            case nameof(ReplayViewModel.Position):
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
        _playheadTransform.X = x - (PlayheadVisual.VisualWidth / 2);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_replay is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _gesture.Press(e.GetPosition(this).X);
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
        var moved = _gesture.Move(position.X);
        if (_gesture.IsDragging)
        {
            // Dragging the plot right brings earlier time into view.
            _replay.Pan(-_layer.Viewport.LengthOf(moved));
            ShowTip(null);
            return;
        }

        ShowTip(MarkAt(position));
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
            _replay.SeekTo(_layer.Viewport.TimeAt(e.GetPosition(this).X));
        }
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
    }

    // The mark under the pointer: a few pixels of slack, so a thin Pull can still be hit.
    private MarkTooltip? MarkAt(Point position)
    {
        if (_replay is null || TimelineLayout.RowAt(position.Y) is not { } row)
        {
            return null;
        }

        var viewport = _layer.Viewport;
        return _replay.HitTest(row.Row, viewport.TimeAt(position.X), viewport.LengthOf(3));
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
        ToolTip.SetTip(this, new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = tip.Title, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = tip.Detail, Foreground = TimelinePalette.Muted },
            },
        });
        ToolTip.SetIsOpen(this, true);
    }
}
