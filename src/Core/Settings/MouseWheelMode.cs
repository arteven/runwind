namespace Runwind.Core.Settings;

/// <summary>What the mouse wheel does on the timeline. A view setting, saved globally.</summary>
public enum MouseWheelMode
{
    /// <summary>The wheel zooms at the cursor, and Shift+wheel pans.</summary>
    Zooms,

    /// <summary>The wheel pans, and Ctrl+wheel zooms (Shift+wheel too: the two swap).</summary>
    Pans,
}
