using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Runwind.Core.Replay;
using Runwind.Core.Time;
using Runwind.ViewModels.Replay;

namespace Runwind.App.Controls.Timeline;

/// <summary>
/// The Run overview in the play bar: the whole Run as one strip, with its Pulls, its deaths and the window
/// the timeline shows. Dragging the window pans, dragging its edges zooms, and a click elsewhere seeks.
/// What a press takes hold of is <see cref="OverviewGesture"/>'s; this class draws and passes it on.
/// </summary>
public sealed class RunOverviewStrip : Control
{
    /// <summary>The height of the strip, in pixels.</summary>
    public const double StripHeight = 16;

    // The window is never drawn narrower than this: 5 s of a Run is under a pixel or two.
    private const double SmallestWindowPx = 3;

    private static readonly Cursor EdgeCursor = new(StandardCursorType.SizeWestEast);
    private static readonly Cursor WindowCursor = new(StandardCursorType.SizeAll);

    private readonly OverviewGesture _gesture = new();
    private ReplayViewModel? _replay;
    private bool _pressed;

    public RunOverviewStrip()
    {
        Height = StripHeight;
        ClipToBounds = true;
    }

    // The whole Run across the strip's width.
    private TimelineViewport? Strip => _replay?.Model is { } model
        ? new TimelineViewport(LogTime.Zero, model.End - LogTime.Zero, Bounds.Width)
        : null;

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

        InvalidateVisual();
    }

    private void OnReplayChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ReplayViewModel.View):
            case nameof(ReplayViewModel.Model):
            case nameof(ReplayViewModel.Pulls):
            case nameof(ReplayViewModel.Party):
                InvalidateVisual();
                break;
        }
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);

        // Drawn all over, so the whole strip takes the pointer.
        context.DrawRectangle(TimelinePalette.OverviewGround, null, bounds, 3, 3);
        if (Strip is not { } strip)
        {
            return;
        }

        foreach (var pull in _replay!.Pulls.Visible(strip.Start, strip.End))
        {
            var left = strip.XOf(pull.Start);
            var block = new Rect(left, 4, Math.Max(strip.XOf(pull.End) - left, 1), bounds.Height - 8);
            context.DrawRectangle(pull.Kind == PullKind.Boss ? TimelinePalette.OverviewBoss : TimelinePalette.OverviewTrash, null, block, 1, 1);
        }

        foreach (var death in _replay.Party.DeathTimes(strip.Start, strip.End))
        {
            context.FillRectangle(TimelinePalette.Death, new Rect(Math.Round(strip.XOf(death)) - 1, 2, 2, bounds.Height - 4));
        }

        // A view zoomed all the way out is wider than the Run: its window stops at the strip's ends.
        var from = Math.Clamp(strip.XOf(_replay.View.Start), 0, bounds.Width);
        var to = Math.Clamp(strip.XOf(_replay.View.End), 0, bounds.Width);
        var width = Math.Max(to - from, SmallestWindowPx);
        var window = new Rect(Math.Min(from, bounds.Width - width), 0, width, bounds.Height);
        context.DrawRectangle(TimelinePalette.ViewWindowFill, TimelinePalette.ViewWindowPen, window.Deflate(0.75), 3, 3);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Strip is not { } strip || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _gesture.Press(e.GetPosition(this).X, strip, _replay!.View);
        _pressed = true;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var x = e.GetPosition(this).X;
        if (_pressed)
        {
            // The cursor stays that of what was pressed, wherever the drag takes the pointer.
            if (_gesture.Move(x) is { } drag)
            {
                _replay?.DragView(drag);
            }

            return;
        }

        Cursor = Strip is { } strip ? CursorOf(OverviewGesture.PartAt(x, strip, _replay!.View)) : null;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_pressed)
        {
            return;
        }

        // The gesture ends before the capture is let go: losing the capture cancels a press.
        var seek = _gesture.Release(e.GetPosition(this).X);
        _pressed = false;
        e.Pointer.Capture(null);
        if (seek is { } time)
        {
            _replay?.SeekTo(time);
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _gesture.Cancel();
        _pressed = false;
    }

    private static Cursor? CursorOf(OverviewPart part) => part switch
    {
        OverviewPart.StartEdge or OverviewPart.EndEdge => EdgeCursor,
        OverviewPart.Window => WindowCursor,
        _ => null,
    };
}
