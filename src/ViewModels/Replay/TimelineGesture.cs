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
    private double _lastX;
    private bool _isPressed;

    public bool IsDragging { get; private set; }

    public void Press(double x)
    {
        _pressedAt = x;
        _lastX = x;
        _isPressed = true;
        IsDragging = false;
    }

    /// <summary>How far to pan, in pixels, for this move: 0 until the press has become a drag.</summary>
    public double Move(double x)
    {
        if (!_isPressed)
        {
            return 0;
        }

        if (!IsDragging)
        {
            if (Math.Abs(x - _pressedAt) < ClickThresholdPx)
            {
                return 0;
            }

            IsDragging = true;

            // The first pan catches up with everything moved since the press.
            _lastX = _pressedAt;
        }

        var moved = x - _lastX;
        _lastX = x;
        return moved;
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
