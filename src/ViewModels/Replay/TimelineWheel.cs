using Runwind.Core.Settings;

namespace Runwind.ViewModels.Replay;

/// <summary>What a turn of the wheel asks for: to zoom or to pan, and by how many notches (positive is up: in, or earlier).</summary>
public readonly record struct WheelStep(bool Zooms, double Notches);

/// <summary>Reads a turn of the mouse wheel over the timeline, by the "Mouse wheel" setting. Pure.</summary>
public static class TimelineWheel
{
    public static WheelStep Read(double deltaX, double deltaY, bool shift, bool ctrl, MouseWheelMode mode)
    {
        var sideways = Math.Abs(deltaX) > Math.Abs(deltaY);
        var notches = sideways ? deltaX : deltaY;

        // A horizontal wheel pans in either mode. With Shift it is a vertical wheel some platforms have turned sideways.
        if (sideways && !shift)
        {
            return new WheelStep(Zooms: false, notches);
        }

        var zooms = mode switch
        {
            MouseWheelMode.Zooms => !shift,
            MouseWheelMode.Pans => shift || ctrl,
            _ => throw new InvalidOperationException($"Unhandled mouse wheel mode {mode}"),
        };
        return new WheelStep(zooms, notches);
    }
}
