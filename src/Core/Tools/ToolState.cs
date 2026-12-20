namespace Runwind.Core.Tools;

/// <summary>What looking for a tool and asking its version found. A closed type.</summary>
public abstract record ToolState
{
    private ToolState() { }

    /// <param name="Location">The path it was found at; for a library found by name, that name.</param>
    public sealed record Found(string Location, string Version) : ToolState
    {
        /// <summary>True when the running app has another copy loaded, so this one is used from the next start.</summary>
        public bool AfterRestart { get; init; }

        /// <summary>What gpu-screen-recorder said it can do; null for every other tool, and when it said nothing readable.</summary>
        public GpuScreenRecorderInfo? RecorderInfo { get; init; }
    }

    /// <param name="Reason">One sentence: what was looked for and what went wrong.</param>
    public sealed record Missing(string Reason) : ToolState;

    /// <param name="Minimum">The oldest version Runwind can use.</param>
    public sealed record TooOld(string Location, string Version, string Minimum) : ToolState;
}

/// <summary>Why something that needs a tool can't have it.</summary>
/// <param name="TooOld">True when the tool is there and too old; false when it isn't usable at all.</param>
public sealed record ToolProblem(Tool Tool, bool TooOld = false);
