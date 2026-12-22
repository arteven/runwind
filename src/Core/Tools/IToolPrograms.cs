namespace Runwind.Core.Tools;

/// <summary>Which copy of a tool to use, for the adapters that run or load one.</summary>
public interface IToolPrograms
{
    /// <summary>The path the user set for the tool, or null.</summary>
    string? UserPathOf(Tool tool);

    /// <summary>What to run or load: the user's path, else where it was last found. Null when neither.</summary>
    string? LocationOf(Tool tool);

    /// <summary>What the found gpu-screen-recorder said it can do (<c>--info</c>); null when it isn't found or said nothing readable.</summary>
    GpuScreenRecorderInfo? RecorderInfo { get; }

    /// <summary>Raised when where a tool is may have changed: it was found, or its path was set.</summary>
    event EventHandler? Changed;
}
