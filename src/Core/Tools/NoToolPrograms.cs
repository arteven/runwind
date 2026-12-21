namespace Runwind.Core.Tools;

/// <summary>No path set for any tool and none found: everything is looked up by its usual name.</summary>
public sealed class NoToolPrograms : IToolPrograms
{
    public static readonly NoToolPrograms Instance = new();

    private NoToolPrograms() { }

    // Nothing ever changes.
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    public GpuScreenRecorderInfo? RecorderInfo => null;

    public string? UserPathOf(Tool tool) => null;

    public string? LocationOf(Tool tool) => null;
}
