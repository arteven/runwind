namespace Runwind.ViewModels.Replay;

/// <summary>
/// Tells a click from a drag on the timeline. A press that moves less than <see cref="ClickThresholdPx"/>
/// before it is released is a click (it seeks); once it moves that far it is a drag (it pans) and
/// stays one. Pure: the control feeds it x positions.
/// </summary>
public sealed class TimelineGesture
{
    /// <summary>Movement under this many pixels is still a click.</summary>
    public const double ClickThresholdPx = 4;

    private double _pressedAt;
    private bool _isPressed;

    public bool IsDragging { get; private set; }

    public void Press(double x)
    {
        _pressedAt = x;
        _isPressed = true;
        IsDragging = false;
    }

    /// <summary>The pointer is at <paramref name="x"/>: a press that has moved far enough becomes a drag.</summary>
    public void Move(double x)
    {
        if (_isPressed && Math.Abs(x - _pressedAt) >= ClickThresholdPx)
        {
            IsDragging = true;
        }
    }

    /// <summary>Ends the press. True when it was a click.</summary>
    public bool Release()
    {
        var wasClick = _isPressed && !IsDragging;
        _isPressed = false;
        IsDragging = false;
        return wasClick;
    }

    /// <summary>The press was cancelled (focus lost): it is neither a click nor a drag.</summary>
    public void Cancel()
    {
        _isPressed = false;
        IsDragging = false;
    }
}
