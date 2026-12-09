using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using VisualCheck.ViewModels;

namespace VisualCheck.Controls;

/// <summary>Custom-drawn control (Render override): ticks, event markers, gradient, text, playhead.</summary>
public sealed class TimelineControl : Control
{
    public static readonly StyledProperty<double> DurationProperty =
        AvaloniaProperty.Register<TimelineControl, double>(nameof(Duration), 1);
    public static readonly StyledProperty<double> PositionProperty =
        AvaloniaProperty.Register<TimelineControl, double>(nameof(Position));
    public static readonly StyledProperty<IEnumerable<PullEvent>?> EventsProperty =
        AvaloniaProperty.Register<TimelineControl, IEnumerable<PullEvent>?>(nameof(Events));

    static TimelineControl() => AffectsRender<TimelineControl>(DurationProperty, PositionProperty, EventsProperty);

    public double Duration { get => GetValue(DurationProperty); set => SetValue(DurationProperty, value); }
    public double Position { get => GetValue(PositionProperty); set => SetValue(PositionProperty, value); }
    public IEnumerable<PullEvent>? Events { get => GetValue(EventsProperty); set => SetValue(EventsProperty, value); }

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width; var h = Bounds.Height;
        if (w <= 0 || Duration <= 0) return;
        double X(double t) => t / Duration * w;

        var bg = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.Parse("#2a3442"), 0), new GradientStop(Color.Parse("#151b23"), 1) },
        };
        ctx.DrawRectangle(bg, null, new RoundedRect(new Rect(0, 0, w, h), 6));

        var tick = new Pen(new SolidColorBrush(Color.Parse("#506070")), 1);
        for (var t = 0.0; t <= Duration; t += 60)
        {
            var major = t % 300 == 0;
            ctx.DrawLine(tick, new Point(X(t), h - (major ? 18 : 8)), new Point(X(t), h));
            if (major && t > 0)
            {
                var ft = new FormattedText(TimeSpan.FromSeconds(t).ToString(@"mm\:ss"), CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, Typeface.Default, 11, Brushes.Gray);
                ctx.DrawText(ft, new Point(X(t) + 3, h - 18));
            }
        }

        foreach (var e in Events ?? [])
        {
            var brush = e.IsDeath ? Brushes.OrangeRed : Brushes.SteelBlue;
            ctx.DrawRectangle(brush, null, new Rect(X(e.Time) - 3, 8, 6, 22), 2, 2);
        }

        ctx.DrawRectangle(new SolidColorBrush(Color.Parse("#4000c8ff")), null, new Rect(0, 0, X(Position), h), 6, 6);
        ctx.DrawLine(new Pen(Brushes.White, 2), new Point(X(Position), 0), new Point(X(Position), h));
        ctx.DrawGeometry(Brushes.White, null, new PolylineGeometry(
            [new Point(X(Position) - 6, 0), new Point(X(Position) + 6, 0), new Point(X(Position), 8)], true));
    }
}

public static class Converters
{
    public static readonly Avalonia.Data.Converters.FuncValueConverter<bool, IBrush> DeathBrush =
        new(d => d ? Brushes.OrangeRed : Brushes.SteelBlue);
}
