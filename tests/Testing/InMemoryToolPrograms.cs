using Runwind.Core.Tools;

namespace Runwind.Testing;

/// <summary>The tool paths a test sets, with no settings file and no session behind them.</summary>
public sealed class InMemoryToolPrograms : IToolPrograms
{
    /// <summary>The path the user set for each tool.</summary>
    public Dictionary<Tool, string> User { get; } = [];

    /// <summary>Where each tool was found, when no path was set.</summary>
    public Dictionary<Tool, string> Found { get; } = [];

    public string? UserPathOf(Tool tool) => User.GetValueOrDefault(tool);

    public string? LocationOf(Tool tool) => UserPathOf(tool) ?? Found.GetValueOrDefault(tool);
}
