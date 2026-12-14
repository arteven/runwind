using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Runwind.ViewModels.Replay;

namespace Runwind.App.Controls.Video;

/// <summary>
/// The video's own scrubber during a Resync: a thin track filled as far as <see cref="Progress"/>. A press or a
/// drag moves the video there. Its data context is the <see cref="UnlinkedVideo"/> it moves.
/// </summary>
public sealed class VideoScrubber : Control
{
    private const double TrackHeight = 4;

    public static readonly StyledProperty<double> ProgressProperty = AvaloniaProperty.Register<VideoScrubber, double>(nameof(Progress));

    private static readonly IBrush Track = new SolidColorBrush(Color.Parse("#2a3237"));
    private static readonly IBrush Fill = new SolidColorBrush(Color.Parse("#e4e9ec"));

    private bool _pressed;

    static VideoScrubber() => AffectsRender<VideoScrubber>(ProgressProperty);

    public VideoScrubber()
    {
        // Higher than its track, so that it is easy to take hold of.
        Height = 16;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    /// <summary>How far through the video the frame on screen is, from 0 to 1.</summary>
    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        // Drawn all over, so the whole height takes the pointer.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var track = new Rect(0, (Bounds.Height - TrackHeight) / 2, Bounds.Width, TrackHeight);
        context.DrawRectangle(Track, null, track, 2, 2);
        context.DrawRectangle(Fill, null, track.WithWidth(Bounds.Width * Progress), 2, 2);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _pressed = true;
        e.Pointer.Capture(this);
        SeekTo(e);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_pressed)
        {
            SeekTo(e);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _pressed = false;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pressed = false;
    }

    private void SeekTo(PointerEventArgs e)
    {
        if (Bounds.Width > 0)
        {
            (DataContext as UnlinkedVideo)?.SeekToFraction(e.GetPosition(this).X / Bounds.Width);
        }
    }
}
